using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Preflight.Core
{
    public static class Steam
    {
        private static string _root;
        private static List<string> _libraries;

        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                     ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
                _root = p != null && Directory.Exists(p) ? Path.GetFullPath(p.Replace('/', '\\')) : "";
                return _root;
            }
        }

        public static bool Installed => Root.Length > 0;

        public static List<string> Libraries
        {
            get
            {
                if (_libraries != null) return _libraries;
                var libs = new List<string>();
                if (Installed)
                {
                    libs.Add(Root);
                    var vdf = Path.Combine(Root, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        {
                            var path = m.Groups[1].Value.Replace(@"\\", @"\");
                            if (Directory.Exists(path) && !libs.Any(l => WindowSpan.SameFile(l, path))) libs.Add(path);
                        }
                }
                _libraries = libs;
                return libs;
            }
        }

        /// <summary>Install folder of a Steam game, or null when it is not installed.</summary>
        public static string GameDir(int appId)
        {
            foreach (var lib in Libraries)
            {
                var acf = Path.Combine(lib, "steamapps", $"appmanifest_{appId}.acf");
                if (!File.Exists(acf)) continue;
                var m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"");
                if (!m.Success) continue;
                var dir = Path.Combine(lib, "steamapps", "common", m.Groups[1].Value);
                if (Directory.Exists(dir)) return dir;
            }
            return null;
        }

        /// <summary>Steam's 32-bit account id of the signed-in (or most recent) user, for userdata\&lt;id&gt;.</summary>
        public static string ActiveAccountId()
        {
            try
            {
                var active = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0);
                if (active is int a && a != 0) return ((uint)a).ToString();
            }
            catch { }
            try
            {
                var vdf = Path.Combine(Root, "config", "loginusers.vdf");
                if (!File.Exists(vdf)) return null;
                var text = File.ReadAllText(vdf);
                foreach (Match m in Regex.Matches(text, "\"(7656\\d{13})\"\\s*\\{([^}]*)\\}"))
                    if (Regex.IsMatch(m.Groups[2].Value, "\"MostRecent\"\\s+\"1\""))
                        return (ulong.Parse(m.Groups[1].Value) - 76561197960265728UL).ToString();
            }
            catch { }
            return null;
        }

        public static void Run(int appId, string args = null)
        {
            var url = $"steam://rungameid/{appId}" + (string.IsNullOrWhiteSpace(args) ? "" : "//" + Uri.EscapeDataString(args).Replace("%20", " "));
            Shell.Open(url);
        }

        /// <summary>Opens the store page in the Steam client when Steam is installed, else in the browser.</summary>
        public static void Store(int appId) => Shell.Open(Installed ? $"steam://store/{appId}" : $"https://store.steampowered.com/app/{appId}/");

        /// <summary>Installs (or, for a game you don't own, shows it) through Steam's own install window.</summary>
        public static void Install(int appId) => Shell.Open($"steam://install/{appId}");

        private static string _localConfig;
        /// <summary>
        /// Best guess, offline: the game appears in the signed-in account's localconfig.vdf once it has been owned
        /// (installed or played) on this account. False means "unknown", not "not owned".
        /// </summary>
        public static bool ProbablyOwned(int appId)
        {
            try
            {
                if (_localConfig == null)
                {
                    var id = ActiveAccountId();
                    var f = id == null ? null : Path.Combine(Root, "userdata", id, "config", "localconfig.vdf");
                    _localConfig = f != null && File.Exists(f) ? File.ReadAllText(f) : "";
                }
                return Regex.IsMatch(_localConfig, "\"" + appId + "\"\\s*\\{");
            }
            catch { return false; }
        }

        // ---------- artwork ----------

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        /// <summary>Local Steam artwork first; otherwise a cached copy downloaded once from Steam's public CDN.</summary>
        public static string Art(int appId, string kind /* library_600x900.jpg | library_hero.jpg | logo.png */)
        {
            if (appId <= 0) return null;
            if (Installed)
            {
                var dir = Path.Combine(Root, "appcache", "librarycache", appId.ToString());
                if (Directory.Exists(dir))
                {
                    var hit = Directory.EnumerateFiles(dir, kind, SearchOption.AllDirectories).FirstOrDefault();
                    if (hit != null) return hit;
                }
                var flat = Path.Combine(Root, "appcache", "librarycache", $"{appId}_{kind}");
                if (File.Exists(flat)) return flat;
            }
            var cached = Path.Combine(Paths.Art, appId.ToString(), kind);
            return File.Exists(cached) && new FileInfo(cached).Length > 0 ? cached : null;
        }

        public static async Task<string> FetchArt(int appId, string kind)
        {
            var have = Art(appId, kind);
            if (have != null || appId <= 0) return have;
            var dest = Path.Combine(Paths.Ensure(Path.Combine(Paths.Art, appId.ToString())), kind);
            var missing = dest + ".missing";
            if (File.Exists(missing) && (DateTime.Now - File.GetLastWriteTime(missing)).TotalDays < 7) return null;
            foreach (var url in new[] {
                $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/{kind}",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/{kind}" })
            {
                try
                {
                    using (var r = await Http.GetAsync(url).ConfigureAwait(false))
                    {
                        if (!r.IsSuccessStatusCode) continue;
                        var bytes = await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (bytes.Length < 512) continue;
                        File.WriteAllBytes(dest, bytes);
                        return dest;
                    }
                }
                catch { }
            }
            try { File.WriteAllText(missing, ""); } catch { }
            return null;
        }
    }
}
