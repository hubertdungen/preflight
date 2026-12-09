using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    public sealed class ForceGainProfile
    {
        public string Mode { get; set; } = "Off";
        public int Percent { get; set; } = 100;
    }
    public sealed class ForceGainReport
    {
        public int Schema { get; set; }
        public string Source { get; set; }
        public string Session { get; set; }
        public string Exe { get; set; }
        public string ExeHash { get; set; }
        public string Wheel { get; set; }
        public int AppliedPercent { get; set; }
        public double Seconds { get; set; }
        public long Samples { get; set; }
        public long ActiveSamples { get; set; }
        public double ActiveSeconds { get; set; }
        public long UnknownSamples { get; set; }
        public long HighSamples { get; set; }
        public long OutputHighSamples { get; set; }
        public double Peak { get; set; }
        public double OutputPeak { get; set; }
        public long Updates { get; set; }
        public int Devices { get; set; }
        public int Types { get; set; }
        public bool Opaque { get; set; }
        public bool Fault { get; set; }
    }
    public sealed class ForceGainLease
    {
        public string Game { get; set; }
        public string Exe { get; set; }
        public string DllHash { get; set; }
        public string Session { get; set; }
        public string Report { get; set; }
        public string ExeHash { get; set; }
        public string Wheel { get; set; }
        public int Percent { get; set; }
    }
    /// <summary>Opt-in native FFB interception. Never opens a wheel or changes vendor settings.</summary>
    public static class ForceGain
    {
        public const string Marker = "PreflightGain-DLForge-1";
        private static readonly Dictionary<string, string> Games = new Dictionary<string, string>
        {
            ["snowrunner"] = "SnowRunner.exe", ["roadcraft"] = "RoadCraft.exe",
            ["ets2"] = "eurotrucks2.exe", ["ats"] = "amtrucks.exe", ["assetto-corsa"] = "acs.exe"
        };
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Watching = new HashSet<string>();
        public static bool Offered(GameDef g) => g != null && Games.ContainsKey(g.Id);
        public static ForceGainProfile Profile(GameDef g) => Settings.Current.ForceGain != null && Settings.Current.ForceGain.TryGetValue(g.Id, out var p) && p != null ? p : new ForceGainProfile();
        public static string CurrentWheel() => WheelForce.ShortId(WheelForce.Base(HidHide.Controllers())?.VidPid);
        public static string Exe(GameDef g)
        {
            if (!Offered(g)) return null;
            var root = g.InstallDir(); if (root == null) return null;
            var chosen = Settings.Current.GameExe(g.Id);
            if (chosen != null && File.Exists(chosen) && string.Equals(Path.GetFileName(chosen), Games[g.Id], StringComparison.OrdinalIgnoreCase)) return chosen;
            foreach (var sub in new[] { "", "bin\\x64", "Sources\\Bin", "en_us\\Sources\\Bin" })
            { var p = Path.Combine(root, sub, Games[g.Id]); if (File.Exists(p) && ImportsDirectInput(p)) return p; }
            // Restricted file name; do not scan arbitrary executables or unknown games.
            try { return Directory.EnumerateFiles(root, Games[g.Id], SearchOption.AllDirectories).OrderBy(p => p.Length).FirstOrDefault(ImportsDirectInput); }
            catch { return null; }
        }
        public static string Hash(string file) { using (var s = File.OpenRead(file)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
        private static string BytesHash(byte[] bytes) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        public static byte[] Embedded()
        { using (var s = typeof(ForceGain).Assembly.GetManifestResourceStream("PreflightGain.dll")) using (var m = new MemoryStream()) { if (s == null) throw new InvalidOperationException("FFB helper is missing."); s.CopyTo(m); return m.ToArray(); } }

        /// <summary>Require an x64 PE with a normal dinput8!DirectInput8Create import. COM-only and delay imports stay unavailable.</summary>
        public static bool ImportsDirectInput(string file)
        {
            try
            {
                using (var stream = File.OpenRead(file)) using (var r = new BinaryReader(stream))
                {
                    if (r.ReadUInt16() != 0x5a4d) return false;
                    stream.Position = 0x3c; uint pe = r.ReadUInt32(); if (pe > stream.Length - 256) return false;
                    stream.Position = pe; if (r.ReadUInt32() != 0x4550 || r.ReadUInt16() != 0x8664) return false;
                    int sections = r.ReadUInt16(); stream.Position = pe + 20; int optionalSize = r.ReadUInt16();
                    stream.Position = pe + 24; if (r.ReadUInt16() != 0x20b || optionalSize < 128) return false;
                    stream.Position = pe + 24 + 120; uint importRva = r.ReadUInt32();
                    var maps = new List<uint[]>(); stream.Position = pe + 24 + optionalSize;
                    for (int i = 0; i < sections && i < 96; i++) { r.ReadBytes(8); uint size = r.ReadUInt32(), va = r.ReadUInt32(), rawSize = r.ReadUInt32(), raw = r.ReadUInt32(); maps.Add(new[] { va, Math.Max(size, rawSize), raw, rawSize }); stream.Position += 16; }
                    long Offset(uint va)
                    {
                        foreach (var m in maps) if (va >= m[0] && (ulong)va - m[0] < m[3]) { long o = (long)va - m[0] + m[2]; if (o < stream.Length) return o; }
                        throw new InvalidDataException("Invalid PE address.");
                    }
                    string Ascii(uint va) { stream.Position = Offset(va); var b = new List<byte>(); for (int n = 0; n < 256; n++) { byte c = r.ReadByte(); if (c == 0) return Encoding.ASCII.GetString(b.ToArray()); b.Add(c); } return ""; }
                    long descriptors = Offset(importRva);
                    for (int i = 0; i < 1024; i++)
                    {
                        stream.Position = descriptors + i * 20; uint thunk = r.ReadUInt32(); r.ReadUInt32(); r.ReadUInt32(); uint name = r.ReadUInt32(), first = r.ReadUInt32();
                        if (name == 0) return false;
                        if (!Ascii(name).Equals("dinput8.dll", StringComparison.OrdinalIgnoreCase)) continue;
                        long table = Offset(thunk == 0 ? first : thunk);
                        for (int j = 0; j < 65536; j++) { stream.Position = table + j * 8; ulong item = r.ReadUInt64(); if (item == 0) break; if ((item & 0x8000000000000000) == 0 && item < uint.MaxValue - 2 && Ascii((uint)item + 2) == "DirectInput8Create") return true; }
                    }
                }
            }
            catch { }
            return false;
        }
        public static int AllowedPercent(ForceGainReport r, string hash, string wheel, DateTime measuredUtc, DateTime nowUtc, out string why)
        {
            why = "Measure a representative drive first (at least 30 seconds with active FFB).";
            if (r == null) return 100;
            if (r.Schema != 1 || r.Source != Marker || r.AppliedPercent != 100 || r.ExeHash != hash || r.Wheel != wheel || string.IsNullOrEmpty(wheel) || string.IsNullOrEmpty(r.Session) || r.Session.Length != 32 || (nowUtc - measuredUtc).TotalDays > 7 || measuredUtc > nowUtc.AddMinutes(1))
            { why = "A fresh measurement is needed for this game version and wheel."; return 100; }
            if (r.Opaque || r.Fault || r.UnknownSamples != 0 || r.Types < 1 || r.Types > 15 || r.Devices != 1)
            { why = "The complete force path could not be verified. Amplification stays off."; return 100; }
            if (r.Samples < r.ActiveSamples || r.ActiveSamples < 10 || r.Updates < 1 || r.ActiveSeconds < 30 || r.ActiveSeconds > r.Seconds || double.IsNaN(r.ActiveSeconds) || double.IsInfinity(r.ActiveSeconds) || double.IsNaN(r.Seconds) || double.IsInfinity(r.Seconds)) return 100;
            if (double.IsNaN(r.Peak) || double.IsInfinity(r.Peak) || r.Peak <= .001 || r.HighSamples != 0 || r.Peak >= .9)
            { why = "The signal is already near its limit, or no usable force was captured. Increasing gain is unavailable."; return 100; }
            int limit = Math.Max(100, Math.Min(200, (int)Math.Floor(.9 / r.Peak * 20) * 5));
            why = $"Measured command peak {r.Peak:P0}; suggested ceiling {limit}%. This is a conservative signal bound, not wheel torque in Nm.";
            return limit;
        }
        private static string Record(string id) => Path.Combine(Paths.Root, "ffb-" + id + "-session.json");
        public static string Measurement(string id) => Path.Combine(Paths.Logs, "ffb-" + id + "-measurement.json");
        public static ForceGainReport Last(GameDef g) => Json.ReadFile<ForceGainReport>(Measurement(g.Id));
        public static int Limit(GameDef g, string exe, string wheel, out string why)
        {
            if (exe == null) { why = "A supported x64 game executable with DirectInput is needed."; return 100; }
            if (wheel == null) { why = "Connect a recognised force-feedback wheel to measure its signal."; return 100; }
            var path = Measurement(g.Id);
            return AllowedPercent(Last(g), Hash(exe), wheel, File.GetLastWriteTimeUtc(path), DateTime.UtcNow, out why);
        }
        private static bool OurIni(string path, string session) => File.Exists(path) && File.ReadAllText(path).Contains("session=" + session + "\r\n");
        public static ForceGainLease Install(string game, string exe, string wheel, int percent, string report, string record)
        {
            if (!Games.TryGetValue(game, out var name) || !string.Equals(Path.GetFileName(exe), name, StringComparison.OrdinalIgnoreCase) || !ImportsDirectInput(exe)) throw new InvalidOperationException("This executable is outside the supported DirectInput path.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(wheel ?? "", "^[0-9A-F]{4}:[0-9A-F]{4}$")) throw new InvalidOperationException("A recognised wheel is needed.");
            if (percent < 100 || percent > 200) throw new ArgumentOutOfRangeException(nameof(percent));
            var dir = Path.GetDirectoryName(exe); var dll = Path.Combine(dir, "dinput8.dll"); var ini = Path.Combine(dir, "preflight-gain.ini");
            if (File.Exists(dll) || File.Exists(ini) || File.Exists(record)) throw new InvalidOperationException("An existing DirectInput mod or an unfinished session is present. Preflight left it untouched.");
            var bytes = Embedded();
            var lease = new ForceGainLease { Game = game, Exe = Path.GetFullPath(exe), DllHash = BytesHash(bytes), Session = Guid.NewGuid().ToString("N"), Report = report, ExeHash = Hash(exe), Wheel = wheel, Percent = percent };
            Json.WriteFile(record, lease); // Ownership is durable before deployment.
            try
            {
                using (var f = new FileStream(dll, FileMode.CreateNew, FileAccess.Write)) f.Write(bytes, 0, bytes.Length);
                var text = $"; {Marker}\r\n[PreflightGain]\r\nexe={Path.GetFileName(exe)}\r\nexe-hash={lease.ExeHash}\r\nwheel={wheel}\r\nsession={lease.Session}\r\npercent={percent}\r\nowner={Process.GetCurrentProcess().Id}\r\nreport={report}\r\n";
                using (var f = new FileStream(ini, FileMode.CreateNew, FileAccess.Write)) { var b = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray(); f.Write(b, 0, b.Length); }
                return lease;
            }
            catch { Remove(lease, record); throw; }
        }
        public static bool Remove(ForceGainLease lease, string record)
        {
            if (lease == null) return true;
            var dir = Path.GetDirectoryName(lease.Exe); var ini = Path.Combine(dir, "preflight-gain.ini"); var dll = Path.Combine(dir, "dinput8.dll");
            try
            {
                if (OurIni(ini, lease.Session)) File.Delete(ini);
                if (File.Exists(ini)) return false;
                var old = dll + ".preflight-old";
                if (File.Exists(old) && Hash(old) == lease.DllHash) File.Delete(old);
                if (File.Exists(dll))
                {
                    if (Hash(dll) != lease.DllHash) return false;
                    try { File.Delete(dll); }
                    catch (IOException) { if (!File.Exists(old)) File.Move(dll, old); return false; }
                }
                File.Delete(record); return true;
            }
            catch (Exception ex) { Log.Warn("FFB helper cleanup: " + ex.Message); return false; }
        }
        public static void Recover()
        {
            foreach (var id in Games.Keys)
            {
                lock (Gate) if (Watching.Contains(id)) continue;
                var record = Record(id); var lease = Json.ReadFile<ForceGainLease>(record); if (lease == null) continue;
                // A stale record can only point at the executable currently detected for this allowlisted game.
                var g = GameCatalog.Find(id); var exe = Exe(g);
                if (exe == null || !string.Equals(Path.GetFullPath(exe), lease.Exe, StringComparison.OrdinalIgnoreCase) || g.IsRunning()) continue;
                Archive(lease); Remove(lease, record);
            }
        }
        private static void Archive(ForceGainLease lease)
        {
            if (lease.Percent != 100 || !File.Exists(lease.Report)) return;
            var r = Json.ReadFile<ForceGainReport>(lease.Report);
            if (r != null && r.Session == lease.Session && r.ExeHash == lease.ExeHash && r.Wheel == lease.Wheel && r.AppliedPercent == 100 && r.Source == Marker)
                File.Copy(lease.Report, Measurement(lease.Game), true);
        }
        public static void Prepare(GameDef g, Action<string> say)
        {
            if (!Offered(g)) return;
            var p = Profile(g); if (p.Mode == "Off") return;
            Recover();
            if (g.IsRunning()) { say("FFB: restart the game through Preflight to measure or amplify."); return; }
            var exe = Exe(g); var wheel = CurrentWheel();
            if (exe == null || wheel == null) { say("FFB skipped: connect a recognised wheel and locate a supported x64 DirectInput game."); return; }
            lock (Gate) { if (!Watching.Add(g.Id)) return; }
            bool watching = false;
            try
            {
                int percent = 100;
                if (p.Mode == "Boost") { int max = Limit(g, exe, wheel, out var why); if (max <= 100) { say("FFB boost unavailable: " + why); return; } percent = Math.Max(100, Math.Min(max, p.Percent)); }
                else if (p.Mode != "Measure") return;
                var path = Path.Combine(Paths.Logs, "ffb-" + g.Id + "-" + Guid.NewGuid().ToString("N") + ".json");
                var lease = Install(g.Id, exe, wheel, percent, path, Record(g.Id));
                say(percent == 100 ? "FFB measurement ready. Drive through corners and rough surfaces; no forces are changed." : $"Optional FFB boost ready: {percent}%. Vendor strength limits stay unchanged.");
                Task.Run(() => Watch(g, lease));
                watching = true;
                return;
            }
            catch (Exception ex) { say("FFB skipped: " + ex.Message); }
            finally { if (!watching) lock (Gate) Watching.Remove(g.Id); }
        }
        private static void Watch(GameDef g, ForceGainLease lease)
        {
            try
            {
                // Allow slow launchers five minutes. AC may return to its launcher between drives.
                bool seen = false; var deadline = DateTime.UtcNow.AddMinutes(5); var gone = DateTime.UtcNow;
                while (DateTime.UtcNow < deadline)
                {
                    bool running = g.IsRunning() || (g.AgainFromLauncher && g.Launchers.Any(p => Process.GetProcessesByName(p).Length > 0));
                    if (running) { seen = true; gone = DateTime.UtcNow; deadline = DateTime.UtcNow.AddMinutes(5); }
                    else if (seen && (DateTime.UtcNow - gone).TotalSeconds > 5) break;
                    Thread.Sleep(1000);
                }
            }
            catch (Exception ex) { Log.Warn("FFB session watch: " + ex.Message); }
            finally
            {
                try { Archive(lease); Remove(lease, Record(g.Id)); }
                catch (Exception ex) { Log.Warn("FFB report: " + ex.Message); }
                lock (Gate) Watching.Remove(g.Id);
            }
        }
    }
}
