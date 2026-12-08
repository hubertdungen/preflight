using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    /// <summary>
    /// File fixes behind the Known issues buttons. Each one runs with the game closed, copies every file it
    /// touches to %LOCALAPPDATA%\Preflight\backups\&lt;game&gt;\&lt;time&gt;\ first, and returns what it did.
    /// </summary>
    public static class IssueFixes
    {
        public static string Run(string key, GameDef g)
        {
            switch (key)
            {
                case "truck-mouse": return TruckMouse(g);
                case "dcs-trackir-column": return DcsTrackIrColumn();
                case "arma-triplehead": return ArmaTripleHeadOff();
                case "msfs-save-windows": return MsfsSaveWindows(g);
                default: throw new InvalidOperationException("Unknown fix: " + key);
            }
        }

        // ---------- shared ----------

        private static string BackupDir(string gameId) =>
            Paths.Ensure(Path.Combine(Paths.Root, "backups", gameId, DateTime.Now.ToString("yyyyMMdd-HHmmss")));

        private static void Backup(string file, string dir)
        {
            var target = Path.Combine(dir, Path.GetFileName(file));
            for (int n = 2; File.Exists(target); n++) target = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(file)}-{n}{Path.GetExtension(file)}");
            File.Copy(file, target);
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

        /// <summary>The user's Saved Games folder, wherever it was moved to.</summary>
        public static string SavedGames
        {
            get
            {
                try
                {
                    if (SHGetKnownFolderPath(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"), 0, IntPtr.Zero, out var p) == 0)
                    {
                        var s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p);
                        if (!string.IsNullOrEmpty(s)) return s;
                    }
                }
                catch { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games");
            }
        }

        // ---------- Euro Truck Simulator 2 / American Truck Simulator ----------

        /// <summary>The game's folder in Documents (where config.cfg and the profiles live).</summary>
        public static string TruckDocs(GameDef g) =>
            Path.Combine(Paths.Documents, g.Id == "ats" ? "American Truck Simulator" : "Euro Truck Simulator 2");

        /// <summary>Removes global_controls.sii, which keeps wheels and stalks bound as mouse devices. The game writes a clean one.</summary>
        private static string TruckMouse(GameDef g)
        {
            var file = Path.Combine(TruckDocs(g), "global_controls.sii");
            if (!File.Exists(file)) return $"There is no global_controls.sii in {TruckDocs(g)}, so nothing needed removing. If the cursor still moves, set Options › Controls › Alternate mouse cursor controller to Ignore.";
            var dir = BackupDir(g.Id);
            Backup(file, dir);
            File.Delete(file);
            Log.Info($"{g.Name}: global_controls.sii backed up to {dir} and removed.");
            return $"global_controls.sii is backed up and removed; the game makes a clean one next time. If the cursor still moves, set Options › Controls › Alternate mouse cursor controller to Ignore.\n\nBackup: {dir}";
        }

        // ---------- DCS World ----------

        /// <summary>Saved Games\DCS and DCS.&lt;variant&gt; folders that exist.</summary>
        public static List<string> DcsUserDirs()
        {
            try { return Directory.GetDirectories(SavedGames, "DCS*").Where(d => Directory.Exists(Path.Combine(d, "Config"))).ToList(); }
            catch { return new List<string>(); }
        }

        private static string DcsTrackIrColumn()
        {
            var files = DcsUserDirs().Select(d => Path.Combine(d, "Config", "Input", "disabled.lua")).Where(File.Exists).ToList();
            if (files.Count == 0) return "No disabled.lua was found in Saved Games\\DCS, so this isn't the cause. Start the tracker before DCS and check the TrackIR column again.";
            var dir = BackupDir("dcs");
            foreach (var f in files) { Backup(f, dir); File.Delete(f); Log.Info($"DCS: {f} backed up and removed."); }
            return $"Removed {files.Count} disabled.lua file(s); DCS lists all devices again, the TrackIR column included.\n\nBackup: {dir}";
        }

        // ---------- Arma 3 ----------

        private static IEnumerable<string> ArmaProfiles()
        {
            var docs = Paths.Documents;
            var dirs = new[] { Path.Combine(docs, "Arma 3"), Path.Combine(docs, "Arma 3 - Other Profiles") };
            foreach (var d in dirs.Where(Directory.Exists))
                foreach (var f in Directory.EnumerateFiles(d, "*.Arma3Profile", SearchOption.AllDirectories))
                    yield return f;
        }

        private static string ArmaTripleHeadOff()
        {
            var re = new Regex(@"(\btripleHead\s*=\s*)1(\s*;)");
            var hits = ArmaProfiles().Where(f => re.IsMatch(File.ReadAllText(f))).ToList();
            if (hits.Count == 0) return "None of your Arma 3 profiles has triple-head turned on, so nothing changed.";
            var dir = BackupDir("arma-3");
            foreach (var f in hits)
            {
                Backup(f, dir);
                File.WriteAllText(f, re.Replace(File.ReadAllText(f), "${1}0${2}"));
                Log.Info($"Arma 3: tripleHead set to 0 in {f}.");
            }
            return $"Triple-head is off in {hits.Count} profile(s): the menus use the whole screen again.\n\nBackup: {dir}";
        }

        // ---------- Microsoft Flight Simulator ----------

        public static IEnumerable<string> MsfsUserCfgs(GameDef g)
        {
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var list = g.Id == "msfs-2024"
                ? new[] { Path.Combine(roaming, "Microsoft Flight Simulator 2024", "UserCfg.opt"), Path.Combine(local, "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt") }
                : new[] { Path.Combine(roaming, "Microsoft Flight Simulator", "UserCfg.opt"), Path.Combine(local, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt") };
            return list.Where(File.Exists);
        }

        private static string SavedLayoutFile(GameDef g) => Path.Combine(Paths.Ensure(Path.Combine(Paths.Root, "backups", g.Id)), "multi-window-layout.txt");

        public static bool HasSavedLayout(GameDef g) => File.Exists(SavedLayoutFile(g));

        /// <summary>The whole {Video …} block of UserCfg.opt (window, monitor and side-window settings).</summary>
        private static bool FindVideoBlock(string text, out int start, out int length)
        {
            start = -1; length = 0;
            var m = Regex.Match(text, @"(?m)^\s*\{Video\b");
            if (!m.Success) return false;
            int depth = 0;
            for (int i = text.IndexOf('{', m.Index); i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}' && --depth == 0) { start = text.IndexOf('{', m.Index); length = i - start + 1; return true; }
            }
            return false;
        }

        private static string MsfsSaveWindows(GameDef g)
        {
            var cfg = MsfsUserCfgs(g).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (cfg == null) throw new InvalidOperationException($"UserCfg.opt was not found. Start {g.Name} once, set up your windows, close it and try again.");
            var text = File.ReadAllText(cfg);
            if (!FindVideoBlock(text, out var s, out var len)) throw new InvalidOperationException("UserCfg.opt has no {Video} section that Preflight understands.");
            var block = text.Substring(s, len);
            File.WriteAllText(SavedLayoutFile(g), block);
            int windows = Regex.Matches(block, @"WindowCustom\d+\.Monitor").Count;
            Log.Info($"{g.Name}: multi-window layout saved from {cfg} ({windows} extra window(s)).");
            return $"Saved your window layout ({(windows == 1 ? "1 extra window" : windows + " extra windows")}). From now on Preflight puts it back every time you press Play, before the sim starts.";
        }

        /// <summary>Puts the saved {Video} block back into UserCfg.opt (sim closed). Called before Play.</summary>
        public static bool MsfsRestoreWindows(GameDef g, Action<string> say)
        {
            if (!HasSavedLayout(g)) return false;
            var block = File.ReadAllText(SavedLayoutFile(g));
            bool changed = false;
            foreach (var cfg in MsfsUserCfgs(g))
            {
                var text = File.ReadAllText(cfg);
                if (!FindVideoBlock(text, out var s, out var len)) continue;
                if (text.Substring(s, len) == block) continue;
                File.Copy(cfg, cfg + ".preflight-backup", true);
                File.WriteAllText(cfg, text.Substring(0, s) + block + text.Substring(s + len));
                changed = true;
                Log.Info($"{g.Name}: saved multi-window layout put back in {cfg}.");
            }
            if (changed) say?.Invoke("Putting your multi-window layout back…");
            return changed;
        }
    }
}
