using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    /// <summary>A controller maker's own app found on this PC (Pit House, the X56 Profiler, TARGET…).</summary>
    public sealed class DeviceApp
    {
        public string Name, What;
        public string Exe;       // the program (its icon, and whether it is running); null for a shortcut Preflight cannot read
        public string Launch;    // what Preflight opens: the Start menu shortcut when there is one (it keeps the app's own arguments), else Exe
        public DeviceApps.Def Def;

        public bool Running
        {
            get
            {
                if (Exe == null) return false;
                var ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe));
                foreach (var p in ps) p.Dispose();
                return ps.Length > 0;
            }
        }

        /// <summary>The connected controllers this app is for.</summary>
        public List<Device> For(IEnumerable<Device> connected) => (connected ?? new Device[0]).Where(d => Def.Fits(d)).ToList();
    }

    /// <summary>Finds the apps that come with common wheels, pedals, sticks and throttles, and opens them.</summary>
    public static class DeviceApps
    {
        public sealed class Def
        {
            public string Name, What;
            public string[] Paths = new string[0];   // likely places: %VARIABLES%, %Desktop%, %Documents%, and * in the last folder or the file name
            public Func<string> Find;                // another part of Preflight already knows where it is
            public string Shortcut;                  // regex on a Start menu shortcut, folder included ("Thrustmaster TM Flight Series\Firmware Update")
            public string Listed;                    // regex on the name in Windows' installed programs
            public string ExeName;                   // the program inside that entry's install folder
            public WheelBrand Brand;                 // wheel software for this brand
            public Func<Device, bool> Fits = d => false;
        }

        private static string Vid(Device d) => d.VidPid?.Length >= 8 ? d.VidPid.Substring(4, 4).ToUpperInvariant() : "";
        private static Func<Device, bool> Maker(string vids, string names = null) =>
            d => vids.Split(',').Contains(Vid(d)) || (names != null && Regex.IsMatch(d.Name ?? "", names, RegexOptions.IgnoreCase));

        public static readonly Def[] Known =
        {
            // ---- wheels and pedals ----
            new Def { Name = "MOZA Pit House", What = "Wheel base, pedals and force feedback settings, firmware", Brand = WheelBrand.Moza,
                      Paths = new[] { @"%ProgramFiles(x86)%\MOZA Pit House\MOZA Pit House.exe", @"%ProgramFiles%\MOZA Pit House\MOZA Pit House.exe" },
                      Shortcut = @"(^|\\)MOZA Pit ?House$", Listed = @"^MOZA Pit ?House", ExeName = "MOZA Pit House.exe", Fits = Maker("346E", "MOZA") },
            new Def { Name = "MOZA Racing Lab", What = "MOZA's AI coach: racing line, inputs and telemetry",
                      Paths = new[] { @"%LOCALAPPDATA%\Programs\MOZA Racing Lab\MOZA Racing Lab.exe" },
                      Shortcut = @"(^|\\)MOZA Racing Lab$", Listed = @"^MOZA Racing Lab", Fits = Maker("346E", "MOZA") },
            new Def { Name = "Logitech G HUB", What = "Logitech wheels: rotation, force feedback, profiles", Brand = WheelBrand.Logitech,
                      Paths = new[] { @"%ProgramFiles%\LGHUB\lghub.exe" },
                      Shortcut = @"(^|\\)Logitech G HUB$", Listed = @"^Logitech G HUB", ExeName = "lghub.exe", Fits = Maker("046D") },
            new Def { Name = "Logitech Gaming Software", What = "Older Logitech wheels: rotation, force feedback, profiles", Brand = WheelBrand.Logitech,
                      Paths = new[] { @"%ProgramFiles%\Logitech Gaming Software\LCore.exe" },
                      Shortcut = @"(^|\\)Logitech Gaming Software$", Listed = @"^Logitech Gaming Software", ExeName = "LCore.exe", Fits = Maker("046D") },
            new Def { Name = "Fanatec App", What = "Fanatec bases, wheels and pedals: tuning and firmware", Brand = WheelBrand.Fanatec,
                      Shortcut = @"(^|\\)Fanatec App$", Listed = @"^Fanatec App", Fits = Maker("0EB7", "Fanatec") },
            new Def { Name = "FanaLab", What = "Fanatec force feedback and LED profiles per game",
                      Shortcut = @"(^|\\)FanaLab$", Listed = @"^FanaLab", Fits = Maker("0EB7", "Fanatec") },
            new Def { Name = "Simucube Tuner", What = "Simucube bases: force feedback profiles and firmware",
                      Shortcut = @"(^|\\)Simucube.*Tuner$", Listed = @"^Simucube.*Tuner", Fits = Maker("16D0", "Simucube") },
            new Def { Name = "SimPro Manager", What = "Simagic bases and pedals: force feedback and firmware", Brand = WheelBrand.Simagic,
                      Shortcut = @"(^|\\)SimPro Manager$", Listed = @"^SimPro Manager", Fits = Maker("", "Simagic") },
            new Def { Name = "Cammus software", What = "Cammus bases and pedals", Brand = WheelBrand.Cammus,
                      Shortcut = @"(^|\\)Cammus[^\\]*$", Listed = @"^Cammus", Fits = Maker("3416", "Cammus") },
            new Def { Name = "Asetek RaceHub", What = "Asetek bases and pedals: force feedback and firmware",
                      Shortcut = @"(^|\\)RaceHub$", Listed = @"RaceHub", Fits = Maker("", "Asetek|Invicta|Forte|La Prima") },
            new Def { Name = "SimHub", What = "Dashboards, LEDs, bass shakers and wind for racing games",
                      Paths = new[] { @"%ProgramFiles(x86)%\SimHub\SimHubWPF.exe", @"%ProgramFiles%\SimHub\SimHubWPF.exe" },
                      Shortcut = @"(^|\\)SimHub$", Listed = @"^SimHub", ExeName = "SimHubWPF.exe" },

            // ---- sticks, throttles and rudders ----
            new Def { Name = "X56 H.O.T.A.S. Profiler", What = "X56 buttons, axes, curves and lights",
                      Paths = new[] { @"%ProgramFiles%\Logitech\X56\X56_Profiler.exe", @"%ProgramFiles(x86)%\Logitech\X56\X56_Profiler.exe" },
                      Shortcut = @"X56.*Profil", Fits = Maker("", @"X-?56\b") },
            new Def { Name = "X52 software", What = "X52 buttons, axes and display",
                      Paths = new[] { @"%ProgramFiles%\Logitech\X52*\*Profiler*.exe", @"%ProgramFiles(x86)%\Logitech\X52*\*Profiler*.exe" },
                      Shortcut = @"X52.*(Profil|Programming)", Fits = Maker("06A3", @"X-?52\b") },
            new Def { Name = "Thrustmaster TARGET", What = "Thrustmaster sticks and throttles: profiles, curves and macros",
                      Paths = new[] { @"%ProgramFiles(x86)%\Thrustmaster\TARGET\x64\TARGETGUI.exe", @"%ProgramFiles(x86)%\Thrustmaster\TARGET\TARGETGUI.exe" },
                      Shortcut = @"(^|\\)TARGET GUI$", Fits = d => Vid(d) == "044F" && d.Group == PadGroup.Flight },
            new Def { Name = "Thrustmaster Firmware Updater", What = "Firmware for Thrustmaster gear",
                      Paths = new[] { @"%ProgramFiles%\Guillemot\tmfwupdater\TMFirmwareUpdater.exe", @"%ProgramFiles(x86)%\Guillemot\tmfwupdater\TMFirmwareUpdater.exe" },
                      Shortcut = @"Thrustmaster[^\\]*\\Firmware Update", Fits = Maker("044F") },
            new Def { Name = "VKB DevCfg", What = "VKB sticks and throttles: buttons, axes, firmware",
                      Paths = new[] { @"%USERPROFILE%\Downloads\VKBDevCfg*.exe", @"%USERPROFILE%\Downloads\*\VKBDevCfg*.exe",
                                      @"%Desktop%\VKBDevCfg*.exe", @"%Desktop%\*\VKBDevCfg*.exe", @"%Documents%\VKBDevCfg*.exe", @"%Documents%\*\VKBDevCfg*.exe" },
                      Shortcut = @"VKB ?Dev ?Cfg", Fits = Maker("231D", @"\bVKB") },
            new Def { Name = "VPC Configuration Tool", What = "VIRPIL sticks and throttles: axes, buttons, LEDs, firmware",
                      Shortcut = @"VPC Configuration Tool|VPC Software Suite", Listed = @"VPC Configuration Tool|VPC Software Suite|VIRPIL", Fits = Maker("3344", @"\bVPC\b|Virpil") },
            new Def { Name = "WinWing SimAppPro", What = "WinWing sticks, throttles and panels",
                      Shortcut = @"(^|\\)SimAppPro$", Listed = @"SimAppPro", Fits = Maker("4098", "WinWing") },
            new Def { Name = "Honeycomb software", What = "Honeycomb yokes and throttles",
                      Shortcut = @"Honeycomb[^\\]*Config", Listed = @"Honeycomb", Fits = Maker("294B", @"Honeycomb|Alpha Flight|Bravo Throttle") },

            // ---- remapping and head tracking ----
            new Def { Name = "Joystick Gremlin", What = "Remaps and merges controllers (with vJoy)",
                      Shortcut = @"(^|\\)Joystick Gremlin$", Listed = @"^Joystick Gremlin", ExeName = "joystick_gremlin.exe" },
            new Def { Name = "vJoy", What = "Virtual joystick settings",
                      Paths = new[] { @"%ProgramFiles%\vJoy\x64\vJoyConf.exe" }, Shortcut = @"(^|\\)Configure vJoy$" },
            new Def { Name = "HidHide", What = "Hides controllers from games that would see them twice", Find = () => HidHide.Client },
            new Def { Name = "TrackIR 5", What = "Head tracking (NaturalPoint)",
                      Paths = new[] { @"%ProgramFiles(x86)%\NaturalPoint\TrackIR5\TrackIR5.exe" }, Shortcut = @"(^|\\)TrackIR 5$", Listed = @"^TrackIR" },
        };

        // ---------- finding them ----------

        private static List<DeviceApp> _cache;
        private static DateTime _cachedAt;
        private static readonly object Gate = new object();

        public static void Forget() { lock (Gate) _cache = null; }

        /// <summary>The apps installed on this PC, in the order of Known. Kept for a minute (Check again forgets it).</summary>
        public static List<DeviceApp> Installed()
        {
            lock (Gate)
            {
                if (_cache != null && DateTime.Now - _cachedAt < TimeSpan.FromMinutes(1)) return _cache;
                List<Link> links = null;
                List<GameCatalog.UninstallEntry> listed = null;
                var found = new List<DeviceApp>();
                foreach (var d in Known)
                {
                    DeviceApp a = null;
                    try { a = Detect(d, () => links ?? (links = StartMenu()), () => listed ?? (listed = Uninstall())); }
                    catch (Exception ex) { Log.Warn($"Looking for {d.Name}: {ex.Message}"); }
                    if (a != null) found.Add(a);
                }
                _cache = found; _cachedAt = DateTime.Now;
                return found;
            }
        }

        /// <summary>The wheel software for a brand, when installed.</summary>
        public static DeviceApp ForBrand(WheelBrand b) => b == WheelBrand.Other ? null : Installed().FirstOrDefault(a => a.Def.Brand == b);

        internal sealed class Link { public string Rel, Path, Target; }

        internal static DeviceApp Detect(Def d, Func<List<Link>> links, Func<List<GameCatalog.UninstallEntry>> listed)
        {
            DeviceApp App(string exe, string launch = null) => new DeviceApp { Name = d.Name, What = d.What, Def = d, Exe = exe, Launch = launch ?? exe };

            foreach (var p in d.Paths)
            {
                var hit = Expand(p);
                if (hit != null) return App(hit);
            }
            if (d.Find != null) { var f = d.Find(); if (f != null && File.Exists(f)) return App(f); }
            if (d.Shortcut != null)
            {
                var l = links().Where(x => Regex.IsMatch(x.Rel, d.Shortcut, RegexOptions.IgnoreCase)
                                           && (x.Target == null || !IsUninstaller(x.Target))
                                           && !Regex.IsMatch(x.Rel, @"uninstall|readme|manual|help|website", RegexOptions.IgnoreCase))
                               .OrderBy(x => x.Rel.Length).FirstOrDefault();
                if (l != null) return App(l.Target != null && File.Exists(l.Target) ? l.Target : null, l.Path);
            }
            if (d.Listed != null)
                foreach (var e in listed().Where(x => Regex.IsMatch(x.Name, d.Listed, RegexOptions.IgnoreCase)))
                {
                    if (d.ExeName != null && !string.IsNullOrEmpty(e.Location))
                    {
                        var exe = Path.Combine(e.Location.Trim('"'), d.ExeName);
                        if (File.Exists(exe)) return App(exe);
                    }
                    var icon = (e.Icon ?? "").Split(',')[0].Trim().Trim('"');
                    if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !IsUninstaller(icon)) return App(icon);
                }
            return null;
        }

        /// <summary>Uninstallers and installers are not the app (Pit House's entry points at its MaintenanceTool).</summary>
        internal static bool IsUninstaller(string exe) =>
            Regex.IsMatch(Path.GetFileName(exe ?? ""), @"^unins|uninstall|maintenancetool|^setup|^install", RegexOptions.IgnoreCase);

        /// <summary>The newest file a pattern names, or null. * may stand in the last folder and in the file name.</summary>
        internal static string Expand(string pattern)
        {
            var p = Environment.ExpandEnvironmentVariables(pattern
                .Replace("%Desktop%", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
                .Replace("%Documents%", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
            if (p.Contains("%")) return null;   // a variable this PC does not have (ProgramFiles(x86) on 32-bit Windows)
            var dir = Path.GetDirectoryName(p); var file = Path.GetFileName(p);
            if (string.IsNullOrEmpty(dir)) return null;
            var dirs = new List<string>();
            var leaf = Path.GetFileName(dir);
            if (leaf.Contains("*"))
            {
                var parent = Path.GetDirectoryName(dir);
                if (parent == null || !Directory.Exists(parent)) return null;
                try { dirs.AddRange(Directory.EnumerateDirectories(parent, leaf)); } catch { return null; }
            }
            else if (Directory.Exists(dir)) dirs.Add(dir);
            var files = new List<string>();
            foreach (var x in dirs)
            {
                if (!file.Contains("*")) { var f = Path.Combine(x, file); if (File.Exists(f)) files.Add(f); continue; }
                try { files.AddRange(Directory.EnumerateFiles(x, file)); } catch { }
            }
            return files.OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }

        private static List<GameCatalog.UninstallEntry> Uninstall()
        {
            try { return GameCatalog.UninstallEntries().ToList(); }
            catch (Exception ex) { Log.Warn("Installed programs: " + ex.Message); return new List<GameCatalog.UninstallEntry>(); }
        }

        /// <summary>Start menu shortcuts (everyone's and this user's), with the program each one starts.</summary>
        private static List<Link> StartMenu()
        {
            var list = new List<Link>();
            dynamic shell = null;
            try { shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); } catch { }
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".appref-ms", StringComparison.OrdinalIgnoreCase)).ToList(); }
                catch { continue; }
                foreach (var f in files)
                {
                    string target = null;
                    if (shell != null && f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                        try { target = (string)shell.CreateShortcut(f).TargetPath; } catch { }
                    var rel = f.Substring(root.Length).TrimStart('\\');
                    list.Add(new Link { Rel = rel.Substring(0, rel.Length - Path.GetExtension(rel).Length), Path = f, Target = string.IsNullOrEmpty(target) ? null : target });
                }
            }
            if (shell != null) try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); } catch { }
            return list;
        }

        // ---------- opening one ----------

        /// <summary>Brings the app's window forward when it is open, else starts it (apps that live in the tray show themselves).</summary>
        public static void Open(DeviceApp a)
        {
            if (a.Exe != null)
            {
                var ps = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Exe));
                try
                {
                    var w = ps.Select(p => { try { return p.MainWindowHandle; } catch { return IntPtr.Zero; } }).FirstOrDefault(h => h != IntPtr.Zero);
                    if (w != IntPtr.Zero)
                    {
                        if (Native.IsIconic(w)) Native.ShowWindow(w, Native.SW_RESTORE);
                        Native.SetForegroundWindow(w);
                        return;
                    }
                }
                finally { foreach (var p in ps) p.Dispose(); }
            }
            var psi = new ProcessStartInfo(a.Launch) { UseShellExecute = true };
            if (a.Exe != null && a.Launch == a.Exe) psi.WorkingDirectory = Path.GetDirectoryName(a.Exe);
            Process.Start(psi)?.Dispose();
            Log.Info($"Opened {a.Name}.");
        }
    }
}
