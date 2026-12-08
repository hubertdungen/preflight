using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Preflight.Core
{
    public static class AppInfo
    {
        public const string Name = "Preflight";
        public const string Repo = "hubertdungen/preflight";
        public static string Version
        {
            get
            {
                var a = typeof(AppInfo).Assembly;
                var attr = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(a, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                var v = attr?.InformationalVersion ?? a.GetName().Version.ToString();
                int plus = v.IndexOf('+');
                return plus > 0 ? v.Substring(0, plus) : v;
            }
        }
        public static string ExePath => Process.GetCurrentProcess().MainModule.FileName;
    }

    /// <summary>Everything Preflight writes lives under %LOCALAPPDATA%\Preflight.</summary>
    public static class Paths
    {
        public static string Root => Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Preflight"));
        public static string Tools => Ensure(Path.Combine(Root, "tools"));
        public static string Art => Ensure(Path.Combine(Root, "art"));
        public static string Logs => Ensure(Path.Combine(Root, "logs"));
        public static string Backups => Ensure(Path.Combine(Root, "backups"));
        public static string Downloads => Ensure(Path.Combine(Root, "downloads"));
        public static string Settings => Path.Combine(Root, "settings.json");
        public static string DisplayState => Path.Combine(Root, "display-restore-state.json");
        public static string SessionState => Path.Combine(Root, "session.json");
        public static string UserGames => Path.Combine(Root, "games.json");
        public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Preflight");
        public static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        public static string Ensure(string dir) { Directory.CreateDirectory(dir); return dir; }
    }

    public static class Json
    {
        private static JavaScriptSerializer S() => new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        public static string Write(object value) => Pretty(S().Serialize(value));
        public static T Read<T>(string text) => S().Deserialize<T>(text);
        public static object Parse(string text) => S().DeserializeObject(text);

        public static T ReadFile<T>(string path) where T : class
        {
            try { return File.Exists(path) ? Read<T>(File.ReadAllText(path, Encoding.UTF8)) : null; }
            catch (Exception ex) { Log.Warn($"Could not read {path}: {ex.Message}"); return null; }
        }

        /// <summary>Write through a temporary file so a crash never leaves half a file behind.</summary>
        public static void WriteFile(string path, object value) => Files.WriteAtomic(path, Write(value));

        private static string Pretty(string json)
        {
            var sb = new StringBuilder(); int indent = 0; bool quoted = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\' || (i > 1 && json[i - 2] == '\\'))) quoted = !quoted;
                if (quoted) { sb.Append(c); continue; }
                switch (c)
                {
                    case '{': case '[': sb.Append(c).Append('\n').Append(' ', ++indent * 2); break;
                    case '}': case ']': sb.Append('\n').Append(' ', --indent * 2).Append(c); break;
                    case ',': sb.Append(c).Append('\n').Append(' ', indent * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    public static class Files
    {
        public static void WriteAtomic(string path, string text, Encoding encoding = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".preflight-tmp";
            File.WriteAllText(tmp, text, encoding ?? new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        /// <summary>Reads a text file and reports the encoding and newline style so edits can keep them.</summary>
        public static string ReadText(string path, out Encoding encoding)
        {
            var bytes = File.ReadAllBytes(path);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            encoding = new UTF8Encoding(bom);
            return bom ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3) : Encoding.UTF8.GetString(bytes);
        }

        public static string Backup(string path, string gameId)
        {
            var dir = Paths.Ensure(Path.Combine(Paths.Backups, gameId));
            var dest = Path.Combine(dir, $"{Path.GetFileName(path)}.{DateTime.Now:yyyyMMdd-HHmmss}.bak");
            File.Copy(path, dest, true);
            return dest;
        }
    }

    /// <summary>
    /// One log file per Preflight run (logs\preflight-yyyyMMdd-HHmmss.log). Old runs are deleted when Preflight starts,
    /// so the folder stays small; "Report a problem" zips the recent ones for sending.
    /// </summary>
    public static class Log
    {
        public const int KeepDays = 14;                  // runs older than this are deleted at start
        public const int KeepRuns = 40;                  // and never more than this many files
        private const long MaxFolderBytes = 20L << 20;   // nor more than 20 MB together
        private const long MaxRunBytes = 4L << 20;       // one run stops logging at 4 MB (something is looping)

        private static readonly object Gate = new object();
        private static string _file;
        private static bool _full;
        public static event Action<string, string> Line;   // level, text

        public static string File
        {
            get
            {
                if (_file == null) _file = Path.Combine(Paths.Logs, $"preflight-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                return _file;
            }
        }

        public static void Info(string text) => Write("INFO", text);
        public static void Warn(string text) => Write("WARN", text);
        public static void Error(string text) => Write("ERROR", text);

        public static void Write(string level, string text)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] [{level}] {text}";
            lock (Gate)
            {
                try
                {
                    if (!_full)
                    {
                        var f = new FileInfo(File);
                        if (f.Exists && f.Length > MaxRunBytes)
                        {
                            _full = true;
                            line = $"[{DateTime.Now:HH:mm:ss}] [WARN] This log reached {MaxRunBytes >> 20} MB; the rest of this run is not written.";
                        }
                        System.IO.File.AppendAllText(File, $"[{DateTime.Now:yyyy-MM-dd}] " + line + Environment.NewLine, Encoding.UTF8);
                    }
                }
                catch { }
            }
            try { Line?.Invoke(level, line); } catch { }
        }

        /// <summary>Logs from earlier runs, newest first (this run's file included).</summary>
        public static List<FileInfo> Runs()
        {
            try { return new DirectoryInfo(Paths.Logs).GetFiles("preflight-*.log").OrderByDescending(f => f.LastWriteTimeUtc).ToList(); }
            catch { return new List<FileInfo>(); }
        }

        /// <summary>Deletes runs older than <see cref="KeepDays"/> days, then the oldest until the folder is small enough.</summary>
        public static int Tidy()
        {
            int deleted = 0;
            long total = 0; int kept = 0;
            foreach (var f in Runs())
            {
                bool mine = string.Equals(f.FullName, File, StringComparison.OrdinalIgnoreCase);
                bool old = DateTime.UtcNow - f.LastWriteTimeUtc > TimeSpan.FromDays(KeepDays);
                if (!mine && (old || kept >= KeepRuns || total + f.Length > MaxFolderBytes))
                {
                    try { f.Delete(); deleted++; } catch { }
                    continue;
                }
                kept++; total += f.Length;
            }
            return deleted;
        }
    }

    public static class Dict
    {
        public static string Str(this IDictionary<string, object> d, string key, string fallback = null) =>
            d != null && d.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : fallback;
    }

    public static class Shell
    {
        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error($"Could not open {target}: {ex.Message}"); }
        }

        public static void Reveal(string path)
        {
            try
            {
                if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
                else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
            }
            catch (Exception ex) { Log.Error($"Could not open {path}: {ex.Message}"); }
        }
    }
}
