using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Preflight.Core
{
    /// <summary>Where a game is installed and how to start it from there.</summary>
    public sealed class GameInstall
    {
        public string Dir;
        public string Platform;     // Steam, Epic Games, GOG, Xbox app, Standalone, Chosen by you
        public Action Launch;       // null = use the game's own PlayNormal (Steam and special launchers)
    }

    /// <summary>
    /// Finds games outside Steam: Epic Games Launcher manifests, GOG Galaxy's registry entries and Xbox app
    /// (Game Pass / Microsoft Store) installs in X:\XboxGames. Scans are cached until <see cref="Forget"/>.
    /// </summary>
    public static class Platforms
    {
        private sealed class Entry { public string Name, Dir; public Action Launch; }
        private static List<Entry> _epic, _gog, _xbox;
        private static readonly object Gate = new object();

        public static void Forget() { lock (Gate) { _epic = _gog = _xbox = null; } }

        public static string Norm(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");

        public static GameInstall Find(GameDef g)
        {
            var titles = (g.Titles ?? new[] { g.Name }).Select(Norm).Where(t => t.Length > 0).ToList();
            bool Match(string name) { var n = Norm(name); return n.Length > 0 && titles.Any(t => n == t || n.StartsWith(t)); }
            lock (Gate)
            {
                foreach (var (platform, list) in new[] { ("Epic Games", _epic ?? (_epic = Safe(Epic))), ("GOG", _gog ?? (_gog = Safe(Gog))), ("Xbox app", _xbox ?? (_xbox = Safe(Xbox))) })
                {
                    var hit = list.FirstOrDefault(e => Match(e.Name) && Directory.Exists(e.Dir));
                    if (hit != null) return new GameInstall { Dir = hit.Dir, Platform = platform, Launch = hit.Launch };
                }
            }
            return null;
        }

        private static List<Entry> Safe(Func<IEnumerable<Entry>> scan)
        {
            try { return scan().ToList(); }
            catch (Exception ex) { Log.Warn($"Platform scan: {ex.Message}"); return new List<Entry>(); }
        }

        // ---------- Epic Games Launcher ----------

        private static IEnumerable<Entry> Epic()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(dir)) yield break;
            foreach (var f in Directory.GetFiles(dir, "*.item"))
            {
                Dictionary<string, object> m = null;
                try { m = Json.Parse(File.ReadAllText(f)) as Dictionary<string, object>; } catch { }
                if (m == null || m.Str("bIsIncompleteInstall") == "True") continue;
                string app = m.Str("AppName"), ns = m.Str("CatalogNamespace"), item = m.Str("CatalogItemId");
                var uri = ns != null && item != null
                    ? $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(app)}?action=launch&silent=true"
                    : $"com.epicgames.launcher://apps/{Uri.EscapeDataString(app ?? "")}?action=launch&silent=true";
                yield return new Entry { Name = m.Str("DisplayName"), Dir = m.Str("InstallLocation"), Launch = () => Shell.Open(uri) };
            }
        }

        // ---------- GOG Galaxy ----------

        private static IEnumerable<Entry> Gog()
        {
            using (var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(@"SOFTWARE\GOG.com\Games"))
            {
                if (key == null) yield break;
                foreach (var id in key.GetSubKeyNames())
                    using (var k = key.OpenSubKey(id))
                    {
                        if (k == null) continue;
                        string name = k.GetValue("gameName") as string, path = k.GetValue("path") as string, exe = k.GetValue("exe") as string;
                        string work = k.GetValue("workingDir") as string ?? path;
                        yield return new Entry
                        {
                            Name = name, Dir = path,
                            Launch = () =>
                            {
                                if (exe != null && File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = work, UseShellExecute = true });
                                else Shell.Open($"goggalaxy://openGameView/{id}");
                            },
                        };
                    }
            }
        }

        // ---------- Xbox app (Game Pass / Microsoft Store, GDK installs in X:\XboxGames) ----------

        private static IEnumerable<Entry> Xbox()
        {
            var packages = PackageFullNames();
            foreach (var drive in DriveInfo.GetDrives())
            {
                string root;
                try { if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue; root = Path.Combine(drive.RootDirectory.FullName, "XboxGames"); }
                catch { continue; }
                if (!Directory.Exists(root)) continue;
                foreach (var game in Directory.GetDirectories(root))
                {
                    var content = Path.Combine(game, "Content");
                    var manifest = Path.Combine(content, "appxmanifest.xml");
                    string display = Path.GetFileName(game), aumid = null;
                    if (File.Exists(manifest))
                    {
                        var xml = File.ReadAllText(manifest);
                        var name = Regex.Match(xml, "<Identity[^>]*\\sName=\"([^\"]+)\"").Groups[1].Value;
                        var appId = Regex.Match(xml, "<Application[^>]*\\sId=\"([^\"]+)\"").Groups[1].Value;
                        var shown = Regex.Match(xml, "<DisplayName>([^<]+)</DisplayName>").Groups[1].Value;
                        if (shown.Length > 0 && !shown.StartsWith("ms-resource")) display = shown;
                        var full = packages.FirstOrDefault(p => p.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase));
                        if (full != null && appId.Length > 0)
                        {
                            var parts = full.Split('_');
                            aumid = $"{parts[0]}_{parts[parts.Length - 1]}!{appId}";
                        }
                    }
                    var id = aumid;
                    yield return new Entry
                    {
                        Name = display, Dir = Directory.Exists(content) ? content : game,
                        Launch = () =>
                        {
                            if (id != null) Process.Start("explorer.exe", $"shell:AppsFolder\\{id}");
                            else Shell.Open("xbox://");
                        },
                    };
                }
            }
        }

        private static List<string> PackageFullNames()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                    return k?.GetSubKeyNames().ToList() ?? new List<string>();
            }
            catch { return new List<string>(); }
        }

        // ---------- folders people choose themselves ----------

        /// <summary>Starts a game from a folder: its launcher if it has one, else the game program itself.</summary>
        public static Action FromFolder(GameDef g, string dir) => () =>
        {
            var chosen = Settings.Current.GameExe(g.Id);
            if (chosen != null && File.Exists(chosen)) { Process.Start(new ProcessStartInfo(chosen) { WorkingDirectory = Path.GetDirectoryName(chosen), UseShellExecute = true }); return; }
            foreach (var name in g.Launchers.Concat(g.Processes))
            {
                var exe = FindExe(dir, name + ".exe");
                if (exe != null) { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true }); return; }
            }
            if (g.SteamAppId > 0 && Steam.Installed) { Steam.Run(g.SteamAppId); return; }
            throw new InvalidOperationException($"Could not find the game's program in {dir}. Use Locate… and pick the .exe you normally start.");
        };

        private static string FindExe(string dir, string file)
        {
            try
            {
                var direct = Path.Combine(dir, file);
                if (File.Exists(direct)) return direct;
                return Directory.EnumerateFiles(dir, file, SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault();
            }
            catch { return null; }
        }
    }
}
