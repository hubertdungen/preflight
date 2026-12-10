using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Preflight.Core
{
    /// <summary>How a game receives head tracking from OpenTrack.</summary>
    public enum HeadTrack
    {
        None,
        TrackIR,   // the game reads TrackIR natively: OpenTrack "freetrack 2.0 Enhanced" output
        Udp,       // a bridge listens on UDP 127.0.0.1:4242 (SB2 HOTAS)
        Mouse,     // no native support: OpenTrack moves the mouse (free-look games, experimental)
        CameraMod, // optional, version-checked camera mod receives OpenTrack UDP
    }

    /// <summary>
    /// OpenTrack: installs it (silent Inno Setup, one Windows permission prompt), keeps one profile per game
    /// and uses OpenTrack's own game detection, so tracking starts and stops with the game by itself.
    /// Preflight never edits a profile it did not create.
    /// </summary>
    public static class OpenTrack
    {
        public const string Repo = "opentrack/opentrack";
        public const string Download = "https://github.com/opentrack/opentrack/releases";
        private const string GlobalKey = @"Software\opentrack-2.3\OrganizationDefaults";
        private const char RS = (char)0x1e, US = (char)0x1f;

        public static string Exe
        {
            get
            {
                foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
                {
                    if (string.IsNullOrEmpty(pf)) continue;
                    var p = Path.Combine(pf, "opentrack", "opentrack.exe");
                    if (File.Exists(p)) return p;
                }
                foreach (var e in GameCatalog.UninstallEntries())
                    if ((e.Name ?? "").StartsWith("opentrack", StringComparison.OrdinalIgnoreCase) && e.Location != null)
                    {
                        var p = Path.Combine(e.Location, "opentrack.exe");
                        if (File.Exists(p)) return p;
                    }
                return null;
            }
        }

        public static bool Installed => Exe != null;
        public static bool Running => Process.GetProcessesByName("opentrack").Length > 0;

        public static string ProfileDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "opentrack-2.3");
        public static List<string> Profiles() =>
            Directory.Exists(ProfileDir) ? Directory.GetFiles(ProfileDir, "*.ini").Select(Path.GetFileName).OrderBy(n => n).ToList() : new List<string>();

        public static string CurrentProfile => ReadGlobal("settings-filename");

        public static void Start()
        {
            if (Running) { Log.Info("OpenTrack is already running."); return; }
            var exe = Exe;
            if (exe == null) { Log.Warn("OpenTrack is not installed."); return; }
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            Log.Info("OpenTrack started.");
        }

        public static string PrepareAndStart(GameDef g)
        {
            // OpenTrack caches its profile list and game-detection settings.
            // Reload gracefully only at an explicit camera-mod game launch.
            var detection = ReadDetection();
            bool needsReload = CurrentProfile != ProfileName(g) || !File.Exists(Path.Combine(ProfileDir, ProfileName(g)))
                || g.Processes.Any(p => !detection.TryGetValue(p + ".exe", out var profile) || profile != ProfileName(g));
            if (g.Tracking == HeadTrack.CameraMod && Running && needsReload)
            {
                var other = GameCatalog.All.FirstOrDefault(x => x.Id != g.Id && x.HeadTracking && x.IsRunning());
                if (other != null) throw new InvalidOperationException($"{other.Name} is using head tracking. Close it before starting SnowRunner's camera profile.");
                foreach (var p in Process.GetProcessesByName("opentrack"))
                {
                    if (!p.CloseMainWindow() || !p.WaitForExit(4000)) throw new InvalidOperationException("Finish or close OpenTrack's options dialog, then restart the game to load its camera profile. OpenTrack was not force-closed.");
                }
            }
            var note = Prepare(g);
            if (!Running) Start();
            return note;
        }

        // ---------- per-game profile + game detection ----------

        public static string ProfileName(GameDef g) => Regex.Replace(g.Name, @"[\\/:*?""<>|]+", "").Trim() + (g.Tracking == HeadTrack.CameraMod ? " - Camera mod.ini" : ".ini");

        /// <summary>
        /// Makes sure the game has a profile with the right output and that OpenTrack starts tracking
        /// when the game's exe appears. Returns a short note for the session log.
        /// </summary>
        public static string Prepare(GameDef g)
        {
            if (g.Tracking == HeadTrack.None) return null;
            Directory.CreateDirectory(ProfileDir);
            var name = ProfileName(g);
            var path = Path.Combine(ProfileDir, name);
            string note;
            if (File.Exists(path)) note = $"OpenTrack profile \"{name}\" (yours, left as it is).";
            else
            {
                var text = BaseProfileText(out var from);
                if (g.Tracking == HeadTrack.CameraMod)
                {
                    var legacy = Path.Combine(ProfileDir, g.Name + ".ini");
                    if (File.Exists(legacy)) { text = File.ReadAllText(legacy); from = Path.GetFileName(legacy); }
                }
                text = SetOutput(text, g.Tracking);
                File.WriteAllText(path, text, new UTF8Encoding(false));
                note = $"Created the OpenTrack profile \"{name}\"" + (from != null ? $" from your \"{from}\" camera settings." : " (webcam tracker).");
            }

            var map = ReadDetection();
            bool changed = false;
            foreach (var p in g.Processes)
            {
                var exe = p + ".exe";
                if (!map.ContainsKey(exe) || (g.Tracking == HeadTrack.CameraMod && map[exe] == g.Name + ".ini")) { map[exe] = name; changed = true; }
            }
            if (changed) WriteGlobal("executable-list", string.Concat(map.Select(kv => $"{RS}{kv.Key}{US}{kv.Value}")));
            if (!string.Equals(ReadGlobal("executable-detector-enabled"), "true", StringComparison.OrdinalIgnoreCase))
                WriteGlobal("executable-detector-enabled", "true");
            if (!Running) WriteGlobal("settings-filename", name);
            return note + " Tracking starts by itself when the game runs.";
        }

        private static Dictionary<string, string> ReadDetection()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in (ReadGlobal("executable-list") ?? "").Split(new[] { RS }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = pair.Split(US);
                if (t.Length == 2 && t[0].Length > 0 && t[1].Length > 0) d[t[0]] = t[1];
            }
            return d;
        }

        // Remove only this game's known Preflight association; preserve custom profiles and other games.
        internal static bool RemoveGameDetection(GameDef g, IDictionary<string, string> map)
        {
            bool changed = false;
            foreach (var process in g.Processes)
            {
                var exe = process + ".exe";
                if (map.TryGetValue(exe, out var profile) && (profile == ProfileName(g)
                    || (g.Tracking == HeadTrack.CameraMod && profile == g.Name + ".ini")))
                { map.Remove(exe); changed = true; }
            }
            return changed;
        }

        public static void DisableGameDetection(GameDef g)
        {
            var map = ReadDetection();
            if (!RemoveGameDetection(g, map)) return;
            WriteGlobal("executable-list", string.Concat(map.Select(kv => $"{RS}{kv.Key}{US}{kv.Value}")));
            Log.Info($"Removed {g.Name}'s automatic OpenTrack association; other games and profiles were preserved.");
            if (Running) Log.Warn("OpenTrack is already open and may cache game detection. Exit it normally before the next test; no app was restarted automatically.");
        }

        /// <summary>Copies the camera/tracker part from the profile people already use, so the new one just works.</summary>
        private static string BaseProfileText(out string from)
        {
            var candidates = new[] { CurrentProfile, "default.ini" }.Concat(Profiles());
            foreach (var c in candidates)
            {
                if (string.IsNullOrEmpty(c)) continue;
                var p = Path.Combine(ProfileDir, c);
                if (!File.Exists(p)) continue;
                try { var t = File.ReadAllText(p); if (t.Contains("tracker-dll=")) { from = c; return t; } } catch { }
            }
            from = null;
            // Fresh OpenTrack: the neural-net tracker works with any webcam, no hardware needed.
            return "[modules]\r\ntracker-dll=neuralnet\r\nprotocol-dll=freetrack\r\nfilter-dll=accela\r\n";
        }

        public static string SetOutput(string text, HeadTrack kind)
        {
            switch (kind)
            {
                case HeadTrack.Udp:
                case HeadTrack.CameraMod:
                    text = IniSet(text, "modules", "protocol-dll", "udp");
                    text = IniSet(text, "udp-proto", "ip1", "127");
                    text = IniSet(text, "udp-proto", "ip2", "0");
                    text = IniSet(text, "udp-proto", "ip3", "0");
                    text = IniSet(text, "udp-proto", "ip4", "1");
                    return IniSet(text, "udp-proto", "port", "4242");
                case HeadTrack.Mouse:
                    return IniSet(text, "modules", "protocol-dll", "win32-mouse");
                default:
                    return IniSet(text, "modules", "protocol-dll", "freetrack");
            }
        }

        /// <summary>Sets key=value inside [section] of a Qt ini text, adding the section or key when missing.</summary>
        public static string IniSet(string text, string section, string key, string value)
        {
            var nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            int start = lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
            if (start < 0)
            {
                while (lines.Count > 0 && lines[lines.Count - 1].Trim() == "") lines.RemoveAt(lines.Count - 1);
                lines.Add(""); lines.Add($"[{section}]"); lines.Add($"{key}={value}"); lines.Add("");
                return string.Join(nl, lines);
            }
            int end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith("["));
            if (end < 0) end = lines.Count;
            for (int i = start + 1; i < end; i++)
                if (lines[i].StartsWith(key + "=", StringComparison.Ordinal)) { lines[i] = $"{key}={value}"; return string.Join(nl, lines); }
            lines.Insert(start + 1, $"{key}={value}");
            return string.Join(nl, lines);
        }

        private static string ReadGlobal(string name)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(GlobalKey)) return k?.GetValue(name) as string; }
            catch { return null; }
        }

        private static void WriteGlobal(string name, string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(GlobalKey)) k.SetValue(name, value, RegistryValueKind.String);
        }

        // ---------- install ----------

        /// <summary>Downloads the latest stable OpenTrack from GitHub (SHA-256 checked) and installs it silently.</summary>
        public static async Task Install(Action<string> status, CancellationToken ct)
        {
            status("Looking up the latest OpenTrack release on GitHub…");
            var rel = await Tools.LatestFor(Repo, @"^opentrack-[\d.]+-win(64|32)-setup\.exe$", ct, allowPrerelease: false).ConfigureAwait(false);
            var file = Path.Combine(Paths.Downloads, rel.AssetName);
            await Tools.DownloadToFile(rel, file, status, ct).ConfigureAwait(false);
            status("Installing OpenTrack. Windows asks for permission once…");
            await Installers.RunElevated(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", ct).ConfigureAwait(false);
            try { File.Delete(file); } catch { }
            if (!Installed) throw new InvalidOperationException("The OpenTrack installer finished, but opentrack.exe was not found.");
            status($"OpenTrack {rel.Tag.Replace("opentrack-", "")} installed.");
        }
    }

    /// <summary>Runs third-party installers. A declined Windows permission prompt becomes a clear message.</summary>
    public static class Installers
    {
        public static async Task<int> RunElevated(string file, string args, CancellationToken ct)
        {
            Process p;
            try { p = Process.Start(new ProcessStartInfo(file, args ?? "") { UseShellExecute = true, Verb = "runas" }); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            { throw new OperationCanceledException("The Windows permission prompt was declined, so nothing was installed."); }
            if (p == null) return 0;
            using (p)
            {
                // Cancelling stops waiting; an installer that already started is never killed halfway.
                await Task.Run(() => { while (!p.WaitForExit(500)) ct.ThrowIfCancellationRequested(); }).ConfigureAwait(false);
                return p.ExitCode;
            }
        }
    }
}
