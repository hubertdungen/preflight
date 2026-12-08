using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    /// <summary>A companion tool published on GitHub (the per-game triple-screen launchers and the SB2 HOTAS bridge).</summary>
    public sealed class ToolDef
    {
        public string Id, Name, Repo, Entry, ConfigFile, DisplayStateFile;
        public string AssetPattern = @"\.zip$";
        public string GameId;        // the game it belongs to (used to look for it beside the game)
        public bool SelfUpdating;    // the tool updates itself (SB2 HOTAS bridge): Preflight only installs it
        public string DryRunArgs;            // read-only diagnosis
        public string RestoreSettingsArgs;   // puts the game's own settings back from the tool's backup
    }

    public static class ToolCatalog
    {
        public static readonly ToolDef WarThunder = new ToolDef
        {
            Id = "war-thunder-triple-screen", Name = "War Thunder Triple Screen", Repo = "hubertdungen/war-thunder-triple-screen",
            Entry = "WarThunderTripleScreen.ps1", ConfigFile = "WarThunderTripleScreen.ini", DisplayStateFile = @"logs\display-restore-state.json", GameId = "war-thunder", DryRunArgs = "-DryRun", RestoreSettingsArgs = "-RestoreConfig",
        };
        public static readonly ToolDef X4 = new ToolDef
        {
            Id = "x4-triple-screen", Name = "X4 Triple Screen", Repo = "hubertdungen/x4-triple-screen",
            Entry = "X4TripleScreen.exe", ConfigFile = "x4-triple-screen.ini", GameId = "x4", DryRunArgs = "--dry-run", RestoreSettingsArgs = "--restore-config",
        };
        public static readonly ToolDef StarCitizen = new ToolDef
        {
            Id = "star-citizen-triple-screen", Name = "Star Citizen Triple Screen", Repo = "hubertdungen/star-citizen-triple-screen",
            Entry = "StarCitizenTripleScreen.ps1", ConfigFile = "StarCitizenTripleScreen.ini", GameId = "star-citizen", DryRunArgs = "-DryRun", RestoreSettingsArgs = "-RestoreUserCfg",
        };
        public static readonly ToolDef DoubtSpan = new ToolDef
        {
            Id = "doubtspan", Name = "DoubtSpan", Repo = "hubertdungen/doubtspan",
            Entry = "DoubtSpan.ps1", ConfigFile = "DoubtSpan.ini", DisplayStateFile = @"logs\display-restore-state.json", GameId = "shadows-of-doubt", DryRunArgs = "-DryRun", RestoreSettingsArgs = "-RestorePreferences",
        };
        public static readonly ToolDef Sb2Hotas = new ToolDef
        {
            Id = "sb2-hotas", Name = "SB2 HOTAS bridge", Repo = "hubertdungen/SpaceBourne2-HOTAS",
            Entry = "SB2-HOTAS.exe", AssetPattern = @"^SB2-HOTAS-.*\.zip$", GameId = "spacebourne-2", SelfUpdating = true,
        };
        public static readonly ToolDef[] All = { WarThunder, X4, StarCitizen, DoubtSpan, Sb2Hotas };
    }

    public sealed class ReleaseInfo { public string Tag, AssetName, AssetUrl, Sha256, Sha256Url, PageUrl; public DateTime Published; }

    public static class Tools
    {
        private static readonly HttpClient Http = CreateHttp();
        private static readonly Dictionary<string, string> RootCache = new Dictionary<string, string>();

        private static HttpClient CreateHttp()
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd($"Preflight/{AppInfo.Version.Split('-')[0]}");
            h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return h;
        }

        private static string ManagedDir(ToolDef t) => Path.Combine(Paths.Tools, t.Id);
        private static string ManifestPath(ToolDef t) => Path.Combine(ManagedDir(t), "installed.json");

        public static void Forget() { lock (RootCache) RootCache.Clear(); }

        /// <summary>Folder that holds the tool's entry file: user choice, Preflight's copy, or an existing copy beside the game.</summary>
        public static string InstalledRoot(ToolDef t)
        {
            lock (RootCache) if (RootCache.TryGetValue(t.Id, out var cached) && (cached == null || File.Exists(Path.Combine(cached, t.Entry)))) return cached;
            string found = null;
            var custom = Settings.Current.ToolPath(t.Id);
            if (custom != null && File.Exists(Path.Combine(custom, t.Entry))) found = custom;
            if (found == null)
            {
                var m = Json.ReadFile<Dictionary<string, object>>(ManifestPath(t));
                var root = m?.Str("Root");
                if (root != null && File.Exists(Path.Combine(root, t.Entry))) found = root;
            }
            if (found == null) found = FindBesideGame(t);
            lock (RootCache) RootCache[t.Id] = found;
            return found;
        }

        public static string InstalledTag(ToolDef t)
        {
            var root = InstalledRoot(t);
            if (root == null) return null;
            var m = Json.ReadFile<Dictionary<string, object>>(ManifestPath(t));
            return m != null && WindowSpan.SameFile(m.Str("Root") ?? "", root) ? m.Str("Tag") : "local copy";
        }

        public static string EntryPath(ToolDef t) { var r = InstalledRoot(t); return r == null ? null : Path.Combine(r, t.Entry); }

        /// <summary>The installed version: Preflight's own record, else the program's file version (copies extracted by hand).</summary>
        public static string InstalledVersion(ToolDef t)
        {
            var tag = InstalledTag(t);
            if (tag != null && tag != "local copy") return tag;
            var exe = EntryPath(t);
            if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            try { var v = FileVersionInfo.GetVersionInfo(exe).FileVersion; return string.IsNullOrWhiteSpace(v) ? null : v; }
            catch { return null; }
        }

        /// <summary>Copies people already extracted by hand: in the game folder, next to it, or one level below either.</summary>
        private static string FindBesideGame(ToolDef t)
        {
            // Where the tool's own installer or README puts it: Documents\<repo name>, optionally in a bridge folder.
            var repoName = t.Repo.Split('/').Last();
            var known = new List<string>();
            foreach (var name in new[] { repoName, repoName.Replace("SpaceBourne2-", "SB2-") }.Distinct())
                // Documents may be redirected to OneDrive while installers still use the profile's own Documents folder.
                foreach (var baseDir in new[] { Paths.Documents, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) }.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    known.Add(Path.Combine(baseDir, name));
                    known.Add(Path.Combine(baseDir, name, "bridge"));
                }
            var hit = known.FirstOrDefault(c => File.Exists(Path.Combine(c, t.Entry)));
            if (hit != null) return hit;

            var game = GameCatalog.Find(t.GameId);
            var dir = game?.InstallDir();
            if (dir == null) return null;
            var candidates = new List<string> { dir, Path.Combine(dir, "bridge") };
            var parent = Path.GetDirectoryName(dir.TrimEnd('\\'));
            try
            {
                if (parent != null)
                    foreach (var sub in Directory.EnumerateDirectories(parent))
                    {
                        candidates.Add(sub);
                        candidates.Add(Path.Combine(sub, "bridge"));
                    }
            }
            catch { }
            return candidates.FirstOrDefault(c => File.Exists(Path.Combine(c, t.Entry)));
        }

        // ---------- GitHub releases ----------

        public static async Task<ReleaseInfo> Latest(ToolDef t, CancellationToken ct = default) => await LatestFor(t.Repo, t.AssetPattern, ct).ConfigureAwait(false);

        public static async Task<ReleaseInfo> LatestFor(string repo, string assetPattern, CancellationToken ct = default, bool allowPrerelease = true)
        {
            using (var r = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases?per_page=10", ct).ConfigureAwait(false))
            {
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"GitHub answered {(int)r.StatusCode} for {repo}.");
                var list = Json.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)) as object[];
                foreach (var o in list ?? new object[0])
                {
                    var rel = o as Dictionary<string, object>;
                    if (rel == null || rel.Str("draft") == "True" || (!allowPrerelease && rel.Str("prerelease") == "True")) continue;
                    var assets = (rel["assets"] as object[] ?? new object[0]).OfType<Dictionary<string, object>>().ToList();
                    var asset = assets.FirstOrDefault(a => Regex.IsMatch(a.Str("name") ?? "", assetPattern, RegexOptions.IgnoreCase) && !(a.Str("name") ?? "").EndsWith(".sha256", StringComparison.OrdinalIgnoreCase));
                    if (asset == null) continue;
                    var info = new ReleaseInfo
                    {
                        Tag = rel.Str("tag_name"), PageUrl = rel.Str("html_url"),
                        AssetName = asset.Str("name"), AssetUrl = asset.Str("browser_download_url"),
                    };
                    DateTime.TryParse(rel.Str("published_at"), out info.Published);
                    var digest = asset.Str("digest");
                    if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) info.Sha256 = digest.Substring(7).ToLowerInvariant();
                    var sumAsset = assets.FirstOrDefault(a => string.Equals(a.Str("name"), info.AssetName + ".sha256", StringComparison.OrdinalIgnoreCase));
                    if (sumAsset != null) info.Sha256Url = sumAsset.Str("browser_download_url");
                    return info;
                }
            }
            throw new InvalidOperationException($"No downloadable release was found for {repo}.");
        }

        /// <summary>Downloads, verifies (SHA-256 when published) and extracts the latest release into Preflight's tools folder.</summary>
        public static async Task<string> Install(ToolDef t, Action<string> status, CancellationToken ct = default)
        {
            status($"Looking up the latest {t.Name} release on GitHub…");
            var rel = await Latest(t, ct).ConfigureAwait(false);
            var bytes = await Download(rel, status, ct).ConfigureAwait(false);

            var target = Path.Combine(ManagedDir(t), Sanitize(rel.Tag));
            var staging = target + ".partial";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            var zip = Path.Combine(Paths.Tools, $"{t.Id}-{Sanitize(rel.Tag)}.zip");
            File.WriteAllBytes(zip, bytes);
            try { ExtractSafely(zip, staging); } finally { File.Delete(zip); }

            var entry = Directory.EnumerateFiles(staging, t.Entry, SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault();
            if (entry == null) { Directory.Delete(staging, true); throw new InvalidOperationException($"The {rel.AssetName} download does not contain {t.Entry}."); }
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.Move(staging, target);
            var root = Path.GetDirectoryName(entry.Replace(staging, target));

            // Keep user settings when updating: copy the previous ini over the fresh default.
            var previous = InstalledRoot(t);
            if (previous != null && t.ConfigFile != null && File.Exists(Path.Combine(previous, t.ConfigFile)) && !WindowSpan.SameFile(previous, root))
            {
                File.Copy(Path.Combine(root, t.ConfigFile), Path.Combine(root, t.ConfigFile + ".default"), true);
                File.Copy(Path.Combine(previous, t.ConfigFile), Path.Combine(root, t.ConfigFile), true);
                status($"Kept your {t.ConfigFile} (the new default is beside it as {t.ConfigFile}.default).");
            }
            Json.WriteFile(ManifestPath(t), new Dictionary<string, object> { ["Tag"] = rel.Tag, ["Root"] = root, ["Installed"] = DateTime.Now.ToString("s") });
            lock (RootCache) RootCache.Remove(t.Id);
            status($"{t.Name} {rel.Tag} installed.");
            return root;
        }

        public static async Task<byte[]> Download(ReleaseInfo rel, Action<string> status, CancellationToken ct)
        {
            status($"Downloading {rel.AssetName}…");
            var bytes = await Http.GetByteArrayAsync(rel.AssetUrl).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            string expected = rel.Sha256;
            if (expected == null && rel.Sha256Url != null)
            {
                var text = await Http.GetStringAsync(rel.Sha256Url).ConfigureAwait(false);
                expected = Regex.Match(text, "[0-9a-fA-F]{64}").Value.ToLowerInvariant();
            }
            if (!string.IsNullOrEmpty(expected))
            {
                string actual;
                using (var sha = SHA256.Create()) actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (actual != expected) throw new InvalidOperationException($"{rel.AssetName} failed its SHA-256 check; nothing was installed.");
                status("SHA-256 verified.");
            }
            else status("This release publishes no checksum; downloaded over HTTPS from GitHub.");
            return bytes;
        }

        /// <summary>Streams a large download to disk with progress, checking SHA-256 when the release publishes one.</summary>
        public static async Task DownloadToFile(ReleaseInfo rel, string path, Action<string> status, CancellationToken ct)
        {
            string expected = rel.Sha256;
            if (expected == null && rel.Sha256Url != null)
                expected = Regex.Match(await Http.GetStringAsync(rel.Sha256Url).ConfigureAwait(false), "[0-9a-fA-F]{64}").Value.ToLowerInvariant();
            var partial = path + ".partial";
            using (var r = await Http.GetAsync(rel.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                r.EnsureSuccessStatusCode();
                long total = r.Content.Headers.ContentLength ?? 0, done = 0;
                int lastPct = -1;
                using (var sha = SHA256.Create())
                using (var src = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var dst = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
                {
                    var buf = new byte[1 << 16];
                    int n;
                    while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                        sha.TransformBlock(buf, 0, n, null, 0);
                        done += n;
                        int pct = total > 0 ? (int)(done * 100 / total) : -1;
                        if (pct >= 0 && pct / 10 != lastPct / 10) { lastPct = pct; status($"Downloading {rel.AssetName}: {pct}% of {total / 1048576} MB"); }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    var actual = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                    if (!string.IsNullOrEmpty(expected) && actual != expected)
                    {
                        dst.Close(); File.Delete(partial);
                        throw new InvalidOperationException($"{rel.AssetName} failed its SHA-256 check; nothing was installed.");
                    }
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(partial, path);
            status(string.IsNullOrEmpty(expected) ? "Downloaded over HTTPS from GitHub (no checksum published)." : "Download complete, SHA-256 verified.");
        }

        private static void ExtractSafely(string zip, string dest)
        {
            var root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
            using (var a = ZipFile.OpenRead(zip))
                foreach (var e in a.Entries)
                {
                    var path = Path.GetFullPath(Path.Combine(dest, e.FullName));
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"Refusing unsafe path in archive: {e.FullName}");
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(path); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    e.ExtractToFile(path, true);
                }
        }

        private static string Sanitize(string tag) => Regex.Replace(tag ?? "latest", @"[^\w.\-]", "_");

        public static bool IsNewer(string latestTag, string installedTag)
        {
            if (latestTag == null || installedTag == null || installedTag == "local copy") return false;
            return !string.Equals(latestTag.TrimStart('v'), installedTag.TrimStart('v'), StringComparison.OrdinalIgnoreCase)
                && Compare(latestTag, installedTag) > 0;
        }

        private static int Compare(string a, string b)
        {
            int[] Nums(string s) => Regex.Matches(s, @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).Concat(Enumerable.Repeat(0, 4)).Take(4).ToArray();
            var x = Nums(a); var y = Nums(b);
            for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
            return 0;
        }

        // ---------- running ----------

        /// <summary>Runs a tool hidden, streaming its output lines. Returns the exit code.</summary>
        public static int Run(ToolDef t, string args, Action<string> line, CancellationToken ct, Action<Process> started = null)
        {
            var entry = EntryPath(t) ?? throw new InvalidOperationException($"{t.Name} is not installed.");
            var psi = entry.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
                ? new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{entry}\" {args}")
                : new ProcessStartInfo(entry, args ?? "");
            psi.WorkingDirectory = Path.GetDirectoryName(entry);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            // Windows PowerShell 5.1 writes redirected output in the console (OEM) code page.
            var enc = entry.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
                ? Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage) : Encoding.UTF8;
            psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc;
            using (var p = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                p.OutputDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) line(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) line("[stderr] " + e.Data); };
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                started?.Invoke(p);
                while (!p.WaitForExit(500))
                {
                    if (ct.IsCancellationRequested) { try { p.Kill(); } catch { } p.WaitForExit(5000); throw new OperationCanceledException(); }
                }
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static void OpenConfig(ToolDef t)
        {
            var root = InstalledRoot(t);
            if (root == null) return;
            var ini = t.ConfigFile == null ? null : Path.Combine(root, t.ConfigFile);
            if (ini != null && File.Exists(ini)) Shell.Open(ini); else Shell.Reveal(root);
        }
    }
}
