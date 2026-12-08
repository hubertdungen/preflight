using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    /// <summary>
    /// "Report a problem": one zip on the Desktop with the recent run logs, Preflight's settings and a short
    /// description of the PC, with the Windows user name, PC name and Steam account number taken out.
    /// </summary>
    public static class Report
    {
        public const string IssuesUrl = "https://github.com/hubertdungen/preflight/issues/new";
        private const int Runs = 6;                      // the last few runs are enough to see what happened

        public static string Build(string folder = null)
        {
            folder = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var zip = Path.Combine(folder, $"Preflight-report-{DateTime.Now:yyyyMMdd-HHmm}.zip");
            if (File.Exists(zip)) File.Delete(zip);
            using (var a = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                Add(a, "system.txt", SystemText());
                foreach (var f in Log.Runs().Where(f => DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromDays(Log.KeepDays)).Take(Runs))
                    Add(a, "logs/" + f.Name, ReadShared(f.FullName));
                foreach (var f in new[] { Paths.Settings, Paths.UserGames, Paths.SessionState, Paths.DisplayState })
                    if (File.Exists(f)) Add(a, Path.GetFileName(f), ReadShared(f));
            }
            Log.Info($"Problem report saved: {Clean(zip)}");
            return zip;
        }

        private static void Add(ZipArchive a, string name, string text)
        {
            var e = a.CreateEntry(name, CompressionLevel.Optimal);
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(Clean(text));
        }

        // The log is still open for writing in this run.
        private static string ReadShared(string path)
        {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        private static string SystemText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Preflight {AppInfo.Version}");
            sb.AppendLine($"Windows {Environment.OSVersion.Version} ({(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")})");
            sb.AppendLine($"Graphics: {Gpu.Describe()}");
            sb.AppendLine($"Report made {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine();
            sb.AppendLine("Monitors now:");
            try { foreach (var m in Displays.Snapshot()) sb.AppendLine("  " + m); } catch (Exception ex) { sb.AppendLine("  (could not read: " + ex.Message + ")"); }
            sb.AppendLine();
            sb.AppendLine("Games found:");
            foreach (var g in GameCatalog.All)
            {
                string where;
                try { var w = g.Where(); where = w == null ? "not installed" : w.Platform; } catch (Exception ex) { where = "error: " + ex.Message; }
                sb.AppendLine($"  {g.Name}: {where}");
            }
            sb.AppendLine();
            sb.AppendLine("Tools:");
            foreach (var t in ToolCatalog.All)
            {
                string v;
                try { v = Tools.InstalledVersion(t) ?? (Tools.EntryPath(t) != null ? "installed" : "not installed"); } catch (Exception ex) { v = "error: " + ex.Message; }
                sb.AppendLine($"  {t.Name}: {v}");
            }
            sb.AppendLine($"  OpenTrack: {(OpenTrack.Installed ? "installed" : "not installed")}");
            return sb.ToString();
        }

        /// <summary>Takes out what identifies the person: profile folder, user and PC names, Steam account numbers.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(profile)) text = Regex.Replace(text, Regex.Escape(profile), "%USERPROFILE%", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"(?i)(userdata[\\/])\d+", "$1<steam-id>");
            text = Regex.Replace(text, @"(?i)(steamid\D{0,4})\d{5,}", "$1<steam-id>");
            foreach (var name in new[] { Environment.UserName, Environment.MachineName })
                if (!string.IsNullOrEmpty(name) && name.Length >= 3)
                    text = Regex.Replace(text, $@"(?i)(?<![\w]){Regex.Escape(name)}(?![\w])", name == Environment.UserName ? "<user>" : "<pc>");
            return text;
        }
    }
}
