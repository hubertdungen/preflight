using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>
    /// "My normal screens": the layout and scaling you use on the desktop, saved once so Preflight can always put
    /// the monitors back, even after another app (or a crash) left them in a gaming layout.
    /// </summary>
    public static class ScreenHome
    {
        public sealed class HomeDisplay
        {
            public string Device { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
            public int Frequency { get; set; }
            public int Scale { get; set; }
        }

        private static string File_ => Path.Combine(Paths.Root, "home-layout.json");

        public static bool Saved => File.Exists(File_);
        public static DateTime? SavedAt => Saved ? File.GetLastWriteTime(File_) : (DateTime?)null;

        public static List<HomeDisplay> Read()
        {
            try { return Json.ReadFile<List<HomeDisplay>>(File_) ?? new List<HomeDisplay>(); }
            catch (Exception ex) { Log.Warn("Reading the saved screen layout: " + ex.Message); return new List<HomeDisplay>(); }
        }

        public static List<HomeDisplay> Current() =>
            Displays.Snapshot().Select(m => new HomeDisplay
            {
                Device = m.Device, X = m.X, Y = m.Y, Width = m.Width, Height = m.Height, Frequency = m.Frequency,
                Scale = DpiScale.Get(m.Device),
            }).ToList();

        public static void SaveCurrent()
        {
            var now = Current();
            Json.WriteFile(File_, now);
            Log.Info("Saved the normal screen layout: " + string.Join("; ", now.Select(Describe)));
        }

        /// <summary>Saves the layout the first time Preflight sees normal screens (no game session or leftover pending).</summary>
        public static void SaveFirstTime()
        {
            if (Saved) return;
            if (Displays.PendingRestoreFiles().Count > 0) return;
            try { SaveCurrent(); } catch (Exception ex) { Log.Warn("Saving the normal screen layout: " + ex.Message); }
        }

        public static string Describe(HomeDisplay d) =>
            $"{Displays.Pretty(d.Device)} {d.Width}×{d.Height}@{d.Frequency}" + (d.Scale > 0 && d.Scale != 100 ? $" {d.Scale}%" : "");

        /// <summary>True when the screens right now differ from the saved normal layout.</summary>
        public static bool Differs(out string what)
        {
            what = null;
            if (!Saved) return false;
            var home = Read();
            var now = Current().ToDictionary(d => d.Device, StringComparer.OrdinalIgnoreCase);
            var diff = new List<string>();
            foreach (var h in home)
            {
                if (!now.TryGetValue(h.Device, out var n)) { diff.Add($"{Displays.Pretty(h.Device)} is off"); continue; }
                if (n.Width != h.Width || n.Height != h.Height) diff.Add($"{Displays.Pretty(h.Device)} is {n.Width}×{n.Height} (normally {h.Width}×{h.Height})");
                else if (h.Frequency > 0 && n.Frequency != h.Frequency) diff.Add($"{Displays.Pretty(h.Device)} runs at {n.Frequency} Hz (normally {h.Frequency})");
                else if (n.X != h.X || n.Y != h.Y) diff.Add($"{Displays.Pretty(h.Device)} has moved");
                if (h.Scale > 0 && n.Scale > 0 && n.Scale != h.Scale) diff.Add($"{Displays.Pretty(h.Device)} scale is {n.Scale}% (normally {h.Scale}%)");
            }
            if (diff.Count == 0) return false;
            what = string.Join("\n", diff);
            return true;
        }

        /// <summary>Puts the screens back to the saved normal layout and scaling. Returns what was done.</summary>
        public static string Restore(Action<string> say)
        {
            var home = Read();
            if (home.Count == 0) throw new InvalidOperationException("No normal layout is saved yet.");
            var present = Displays.Snapshot().Select(m => m.Device).ToList();
            if (home.Any(h => !present.Contains(h.Device, StringComparer.OrdinalIgnoreCase)))
            {
                // A monitor is switched off in Windows (a "PC screen only" or Surround layout): turn extend back on first.
                say("Turning the other monitors back on…");
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "DisplaySwitch.exe"), "/extend") { UseShellExecute = false, CreateNoWindow = true }))
                        p?.WaitForExit(5000);
                    Thread.Sleep(3000);
                }
                catch (Exception ex) { Log.Warn("DisplaySwitch /extend: " + ex.Message); }
            }
            say("Putting the resolution and position back…");
            int n = Displays.ApplySaved(home.Select(h => new SavedDisplay { Device = h.Device, X = h.X, Y = h.Y, Width = h.Width, Height = h.Height, Frequency = h.Frequency }).ToList());
            int scales = 0;
            foreach (var h in home.Where(h => h.Scale > 0))
            {
                var now = DpiScale.Get(h.Device);
                if (now > 0 && now != h.Scale && DpiScale.Set(h.Device, h.Scale)) scales++;
            }
            return $"{n} screen{(n == 1 ? "" : "s")} back to normal" + (scales > 0 ? $", scaling fixed on {scales}" : "") + ".";
        }
    }

    /// <summary>DisplayMagician (free, open source): saved display profiles and game shortcuts, when it is installed.</summary>
    public static class DisplayMagician
    {
        public sealed class Item { public string Id, Name, Icon; }

        private static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayMagician");

        public static string Exe
        {
            get
            {
                foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
                {
                    if (string.IsNullOrEmpty(pf)) continue;
                    var p = Path.Combine(pf, "DisplayMagician", "DisplayMagician.exe");
                    if (File.Exists(p)) return p;
                }
                return null;
            }
        }

        public static bool Installed => Exe != null;

        public static List<Item> Profiles() => Read(Path.Combine(Data, "Profiles", "DisplayProfiles.json"), id => Path.Combine(Data, "Profiles", $"profile-{id}.ico"));

        public static List<Item> Shortcuts() => Read(Path.Combine(Data, "Shortcuts", "Shortcuts.json"), id => null);

        /// <summary>
        /// The files are large (NVIDIA and Windows display details per profile), so only each entry's UUID and the
        /// first Name after it are read: that is the profile's own name in DisplayMagician's format.
        /// </summary>
        private static List<Item> Read(string file, Func<string, string> icon)
        {
            var list = new List<Item>();
            try
            {
                if (!File.Exists(file)) return list;
                var text = File.ReadAllText(file);
                var ids = Regex.Matches(text, "\"UUID\"\\s*:\\s*\"([0-9a-fA-F-]{36})\"");
                foreach (Match m in ids)
                {
                    var name = Regex.Match(text.Substring(m.Index, Math.Min(4000, text.Length - m.Index)), "\"Name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (!name.Success) continue;
                    var id = m.Groups[1].Value;
                    if (list.Any(i => i.Id == id)) continue;
                    var ico = icon(id);
                    list.Add(new Item { Id = id, Name = Regex.Unescape(name.Groups[1].Value), Icon = ico != null && File.Exists(ico) ? ico : null });
                }
            }
            catch (Exception ex) { Log.Warn($"Reading DisplayMagician {Path.GetFileName(file)}: {ex.Message}"); }
            return list;
        }

        public static void ApplyProfile(Item p) => Start($"ChangeProfile \"{p.Id}\"");
        public static void RunShortcut(Item s) => Start($"RunShortcut \"{s.Id}\"");
        public static void Open() => Start("");

        private static void Start(string args)
        {
            var exe = Exe ?? throw new InvalidOperationException("DisplayMagician is not installed.");
            Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
            Log.Info($"DisplayMagician {args}".Trim());
        }
    }
}
