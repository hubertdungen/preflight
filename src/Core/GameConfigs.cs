using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>
    /// Writes a game's own settings for a wide window and puts back exactly the values it changed
    /// (other settings the game saves meanwhile are kept).
    /// </summary>
    public abstract class ConfigAdapter
    {
        public abstract string Describe { get; }
        public abstract string FindFile(GameDef g);
        public virtual string MissingHint => "Start the game once the normal way so it creates its settings file.";
        protected abstract IEnumerable<(string key, string value)> WideValues(Rect target);
        protected abstract Regex KeyPattern(string key);      // group 1 = value
        protected abstract string Format(string key, string value);
        protected abstract string Insert(string text, string key, string value);
        protected virtual string Tidy(string text) => text;

        public Dictionary<string, string> Read(string file, IEnumerable<string> keys)
        {
            var text = Files.ReadText(file, out _);
            var d = new Dictionary<string, string>();
            foreach (var k in keys) { var m = KeyPattern(k).Match(text); d[k] = m.Success ? m.Groups[1].Value : null; }
            return d;
        }

        /// <summary>Returns the previous values (null = the key did not exist).</summary>
        public Dictionary<string, string> PreviewOld(string file, Rect target) => Read(file, ValuesFor(file, target).Select(v => v.key));

        public void ApplyWide(string file, Rect target) { Note = null; Prepare(file, target); Set(file, ValuesFor(file, target).ToDictionary(v => v.key, v => v.value)); }

        /// <summary>The wide values, plus any that depend on what the file holds now (null value = key left out for the session).</summary>
        protected virtual IEnumerable<(string key, string value)> ValuesFor(string file, Rect target) => WideValues(target);

        /// <summary>Anything else the wide mode needs next to the settings file (e.g. a monitor-layout file of its own).</summary>
        protected virtual void Prepare(string file, Rect target) { }

        /// <summary>Takes away what <see cref="Prepare"/> added (after the game has closed, and after a crash too).</summary>
        public virtual void Unprepare(string file) { }

        /// <summary>A sentence for the user from the last <see cref="ApplyWide"/>, or null.</summary>
        public string Note { get; protected set; }

        public void Restore(string file, Dictionary<string, string> old) => Set(file, old);

        /// <summary>The game's launcher writes its own values over ours while it stays open (Assetto Corsa): guard the file.</summary>
        public virtual bool LauncherRewrites => false;

        /// <summary>
        /// For a game drawn wide by the PreflightSpan helper whose own setting decides the size it draws: what to pick
        /// in the game ({0} = the row's size). Preflight then spreads the window only once the game draws that wide
        /// (a one-monitor picture stretched over three looks wrong and puts the mouse off). Null: spread at once.
        /// </summary>
        public virtual string NarrowPictureHint => null;

        /// <summary>
        /// What the player still has to pick in the game itself before Triple screen looks right, said on the game's card
        /// and before the session starts (the status line is out of sight once the game is in front). Null: nothing left.
        /// </summary>
        public virtual string FirstStep(Rect target) => null;

        /// <summary>
        /// After Preflight moves the game's window, tell the game it lost and got back the focus, as Alt+Tab does. Wreckfest 2
        /// kept the mouse hidden after its window was spread until the player pressed Alt+Tab (2026-12-13).
        /// </summary>
        public bool RefocusAfterMove { get; set; }

        /// <summary>True when the file holds every wide value.</summary>
        public bool IsWide(string file, Rect target)
        {
            var want = ValuesFor(file, target).ToList();
            var now = Read(file, want.Select(v => v.key));
            return want.All(v => now[v.key] == v.value);
        }

        /// <summary>Writes the wide values again (no <see cref="Prepare"/>), after something else wrote over them.</summary>
        public void Reapply(string file, Rect target) => Set(file, ValuesFor(file, target).ToDictionary(v => v.key, v => v.value));

        private void Set(string file, Dictionary<string, string> values)
        {
            // Nothing to write: leave the file alone (WreckfestSpan's "file" is the game's exe, which must never be rewritten).
            if (values == null || values.Count == 0) return;
            SetValues(file, values);
        }

        private void SetValues(string file, Dictionary<string, string> values)
        {
            var text = Files.ReadText(file, out var enc);
            foreach (var kv in values)
            {
                var rx = KeyPattern(kv.Key);
                if (kv.Value == null) text = rx.Replace(text, "", 1);           // did not exist before: remove ours
                else if (rx.IsMatch(text)) text = rx.Replace(text, Format(kv.Key, kv.Value), 1);
                else text = Insert(text, kv.Key, kv.Value);
            }
            Files.WriteAtomic(file, Tidy(text), enc);
        }
    }

    /// <summary>
    /// Puts the wide values back whenever something else (the game's launcher) writes over them, until disposed.
    /// Dispose it before restoring the old values, or it would undo the restore.
    /// </summary>
    public sealed class ConfigGuard : IDisposable
    {
        private readonly ConfigAdapter _a;
        private readonly string _file;
        private readonly Rect _target;
        private readonly Action<string> _say;
        private readonly FileSystemWatcher _w;
        private readonly Timer _poll;
        private readonly object _gate = new object();
        private bool _done, _said;
        public int Fixes { get; private set; }

        public ConfigGuard(ConfigAdapter a, string file, Rect target, Action<string> say)
        {
            _a = a; _file = file; _target = target; _say = say ?? (s => { });
            _w = new FileSystemWatcher(Path.GetDirectoryName(file), Path.GetFileName(file))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };
            _w.Changed += (s, e) => Check(20);
            _w.Created += (s, e) => Check(20);
            _w.Renamed += (s, e) => Check(20);
            _w.EnableRaisingEvents = true;
            _poll = new Timer(_ => Check(0), null, 1000, 1000);   // in case an event is missed
        }

        private void Check(int settleMs)
        {
            if (settleMs > 0) Thread.Sleep(settleMs);                 // let the writer finish
            lock (_gate)
            {
                for (int i = 0; i < 10 && !_done; i++)
                {
                    try
                    {
                        if (!File.Exists(_file) || _a.IsWide(_file, _target)) return;
                        _a.Reapply(_file, _target);
                        Fixes++;
                        Log.Info($"{_a.Describe}: something wrote its own screen size; wide values put back ({Fixes}).");
                        if (!_said)
                        {
                            _said = true;
                            _say($"The launcher wrote its own screen size into {_a.Describe}. Preflight puts {_target.Width}x{_target.Height} back each time, as long as the launcher is open.");
                        }
                        return;
                    }
                    catch (IOException) { Thread.Sleep(30); }              // still being written
                    catch (UnauthorizedAccessException) { Thread.Sleep(30); }
                }
            }
        }

        public void Dispose()
        {
            lock (_gate) _done = true;
            _w.EnableRaisingEvents = false;
            _w.Dispose();
            _poll.Dispose();
        }
    }

    /// <summary>Elite Dangerous: %LOCALAPPDATA%\Frontier Developments\Elite Dangerous\Options\Graphics\DisplaySettings.xml (FullScreen 0 = windowed).</summary>
    public sealed class EliteDisplaySettings : ConfigAdapter
    {
        public override string Describe => "DisplaySettings.xml";
        public override string FindFile(GameDef g)
        {
            var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frontier Developments", "Elite Dangerous", "Options", "Graphics", "DisplaySettings.xml");
            return File.Exists(f) ? f : null;
        }
        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[] { ("ScreenWidth", t.Width.ToString()), ("ScreenHeight", t.Height.ToString()), ("FullScreen", "0") };
        protected override Regex KeyPattern(string key) => new Regex($@"[ \t]*<{key}>([^<]*)</{key}>\r?\n?");
        protected override string Format(string key, string value) => $"\t<{key}>{value}</{key}>\r\n";
        protected override string Insert(string text, string key, string value)
        {
            int i = text.IndexOf("</DisplayConfig>", StringComparison.Ordinal);
            return i < 0 ? text : text.Insert(i, Format(key, value));
        }
    }

    /// <summary>
    /// BeamNG.drive: settings\settings.json in its user folder (flat JSON the game writes again when it closes). In Borderless
    /// the game fits itself back to one monitor whatever size it is given (2026-12-13: Preflight moved it 24 times and gave up),
    /// while Window mode at the row's size spans all three. So the session runs in Window mode and the player's values come back after.
    /// </summary>
    public sealed class BeamNgSettingsJson : ConfigAdapter
    {
        public override string Describe => "BeamNG settings.json";
        public override string MissingHint => "Start BeamNG.drive once the normal way so it creates its settings file.";
        public override string FindFile(GameDef g)
        {
            var f = Path.Combine(BeamNg.UserDirectory, "settings", "settings.json");
            return File.Exists(f) ? f : null;
        }

        /// <summary>The middle monitor as Windows names it (\\.\DISPLAY1). The self-test sets its own.</summary>
        public Func<string> PrimaryDevice { get; set; } = () => Displays.Snapshot().FirstOrDefault(m => m.Primary)?.Device;

        // WindowPlacement is "flags showCmd minX minY maxX maxY left top bottom right": the game saved "... -2560 0 1440 0" on the left monitor.
        protected override IEnumerable<(string key, string value)> WideValues(Rect t)
        {
            var v = new List<(string key, string value)>
            {
                ("GraphicDisplayModes", "\"Window\""),
                ("GraphicDisplayResolutions", $"\"{t.Width} {t.Height}\""),
                ("WindowPlacement", $"\"0 1 -1 -1 -1 -1 {t.X} {t.Y} {t.Y + t.Height} {t.X + t.Width}\""),
            };
            string dev = null;
            try { dev = PrimaryDevice?.Invoke(); } catch { }
            if (!string.IsNullOrEmpty(dev)) v.Add(("GraphicDisplayDriver", "\"" + dev.Replace('\\', '/') + "\""));
            return v;
        }

        // The game saves the refresh rate it ran at when it closes (60 in the wide window): keep the player's own to put back.
        private const string RateKey = "GraphicDisplayRefreshRates";
        protected override IEnumerable<(string key, string value)> ValuesFor(string file, Rect t)
        {
            var v = WideValues(t).ToList();
            var rate = Read(file, new[] { RateKey })[RateKey];
            if (rate != null) v.Add((RateKey, rate));
            return v;
        }
        protected override Regex KeyPattern(string key) => new Regex($"\"{key}\"\\s*:\\s*(\"[^\"]*\"|-?[0-9.eE+-]+|true|false)");
        protected override string Format(string key, string value) => $"\"{key}\":{value}";
        protected override string Insert(string text, string key, string value)
        {
            int i = text.IndexOf('{');
            return i < 0 ? text : text.Insert(i + 1, Format(key, value) + ",");
        }
        // Inserting or removing keys may leave ",,", "{," or ",}" behind: keep the JSON valid.
        protected override string Tidy(string json) =>
            Regex.Replace(Regex.Replace(Regex.Replace(json, ",(\\s*,)+", ","), "\\{\\s*,", "{"), ",\\s*\\}", "}");
    }

    /// <summary>SnowRunner: Steam userdata\&lt;account&gt;\1465360\remote\video.cfg (JSON, keys under "Video").</summary>
    public sealed class SnowRunnerVideoCfg : ConfigAdapter
    {
        public override string Describe => "video.cfg";
        public override string MissingHint => "Start SnowRunner once and set Display mode to Windowed in Options so it saves video.cfg.";
        public override string FindFile(GameDef g)
        {
            var candidates = new List<string>();
            if (Steam.Installed)
            {
                var acct = Steam.ActiveAccountId();
                if (acct != null) candidates.Add(Path.Combine(Steam.Root, "userdata", acct, "1465360", "remote", "video.cfg"));
                try
                {
                    candidates.AddRange(Directory.GetDirectories(Path.Combine(Steam.Root, "userdata"))
                        .Select(d => Path.Combine(d, "1465360", "remote", "video.cfg")).Where(File.Exists)
                        .OrderByDescending(File.GetLastWriteTime));
                }
                catch { }
            }
            // Epic Games and Xbox app copies keep their settings under Documents.
            var mine = Path.Combine(Paths.Documents, "My Games", "SnowRunner", "base");
            candidates.Add(Path.Combine(mine, "Config", "video.cfg"));
            candidates.Add(Path.Combine(mine, "video.cfg"));
            return candidates.FirstOrDefault(File.Exists);
        }
        // WindowSize is the window; OutputSize is the resolution the game renders at. WindowMode 0 is Windowed
        // (the game writes 0 when you pick it). In Borderless, its default, SnowRunner renders at the monitor's
        // own size whatever the file says, and the wide window shows that picture stretched 3x.
        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[]
        {
            ("WindowMode", "0"),
            ("WindowSizeX", t.Width.ToString()), ("WindowSizeY", t.Height.ToString()),
            ("OutputSizeX", t.Width.ToString()), ("OutputSizeY", t.Height.ToString()),
        };

        // AntialiasingQuality: 4 is MSAA 8X; the key is left out for TAA, the default (both seen in the file the game
        // writes); 2 and 3 are taken to be MSAA 2X and 4X. SnowRunner's MSAA gets far heavier with the picture's width:
        // across 7680x1440, MSAA 8X ran at 3 fps on an RTX 3080 (GPU at 95%, only a third of its memory in use) and TAA
        // at a steady 60. So for the session MSAA becomes TAA; the player's own setting comes back when they quit.
        private const string AaKey = "AntialiasingQuality";
        private static bool HasMsaa(Dictionary<string, string> v) => int.TryParse(v[AaKey], out int q) && q >= 2;

        protected override IEnumerable<(string key, string value)> ValuesFor(string file, Rect t)
        {
            var v = WideValues(t).ToList();
            if (HasMsaa(Read(file, new[] { AaKey }))) v.Add((AaKey, null));
            return v;
        }
        protected override Regex KeyPattern(string key) => new Regex($"\"{key}\"\\s*:\\s*(-?[0-9.]+)");
        protected override string Format(string key, string value) => $"\"{key}\":{value}";
        protected override string Insert(string text, string key, string value)
        {
            var m = Regex.Match(text, "\"Video\"\\s*:\\s*\\{");
            return m.Success ? text.Insert(m.Index + m.Length, Format(key, value) + ",") : text;
        }
        // Inserting or removing keys may leave ",,", "{," or ",}" behind: keep the JSON valid.
        protected override string Tidy(string json) =>
            Regex.Replace(Regex.Replace(Regex.Replace(json, ",(\\s*,)+", ","), "\\{\\s*,", "{"), ",\\s*\\}", "}");

        // SnowRunner fits its window and picture to one monitor whatever video.cfg says, so the PreflightSpan
        // helper makes it see the whole row as that monitor. A failure here only leaves the picture stretched.
        protected override void Prepare(string file, Rect target)
        {
            var bin = TestExeDir ?? ExeDir();
            if (bin == null) { Note = "Could not find SnowRunner.exe, so the picture may stay stretched."; return; }
            try { Note = SpanHook.Install(bin, "SnowRunner.exe", target); }
            catch (Exception ex) { Note = ex.Message; Log.Warn("PreflightSpan: " + ex.Message); }
            if (HasMsaa(Read(file, new[] { AaKey })))
                Note += $" Anti-aliasing: MSAA is switched to TAA for this session. MSAA works on every pixel several times, and at {target.Width}x{target.Height} " +
                        "that is about three monitors' worth: it can drop the game to a few fps even on a fast graphics card. Your MSAA comes back when you quit.";
        }

        public override void Unprepare(string file) => SpanHook.Remove(TestExeDir ?? ExeDir());

        /// <summary>Self-test only: a temporary folder standing in for the game's exe folder.</summary>
        public string TestExeDir;

        /// <summary>The folder of SnowRunner.exe (Steam: Sources\Bin under the game folder).</summary>
        public static string ExeDir()
        {
            var root = GameCatalog.Find("snowrunner")?.InstallDir();
            if (root == null) return null;
            var usual = Path.Combine(root, "Sources", "Bin");
            if (File.Exists(Path.Combine(usual, "SnowRunner.exe"))) return usual;
            try
            {
                var exe = Directory.EnumerateFiles(root, "SnowRunner.exe", SearchOption.AllDirectories).FirstOrDefault();
                return exe == null ? null : Path.GetDirectoryName(exe);
            }
            catch { return null; }
        }
    }

    /// <summary>Arma 3: Documents\Arma 3\Arma3.cfg (displayMode=0 is a normal window).</summary>
    public sealed class Arma3Cfg : ConfigAdapter
    {
        public override string Describe => "Arma3.cfg";
        public override string FindFile(GameDef g)
        {
            var f = Path.Combine(Paths.Documents, "Arma 3", "Arma3.cfg");
            return File.Exists(f) ? f : null;
        }
        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[]
        {
            ("displayMode", "0"), ("winX", t.X.ToString()), ("winY", t.Y.ToString()),
            ("winWidth", t.Width.ToString()), ("winHeight", t.Height.ToString()),
            ("renderWidth", t.Width.ToString()), ("renderHeight", t.Height.ToString()),
        };
        protected override Regex KeyPattern(string key) => new Regex($@"(?m)^{key}=([^;\r\n]*);\r?\n?");
        protected override string Format(string key, string value) => $"{key}={value};\r\n";
        protected override string Insert(string text, string key, string value) => text.TrimEnd('\r', '\n') + "\r\n" + Format(key, value);
    }

    /// <summary>
    /// Assetto Corsa: Documents\Assetto Corsa\cfg\video.ini. [VIDEO] FULLSCREEN/WIDTH/HEIGHT and [CAMERA] MODE=TRIPLE (the game's own
    /// triple projection; keys from Content Manager's source). Keys are written as "SECTION/KEY" because names like ENABLED repeat.
    /// </summary>
    public sealed class AssettoCorsaVideoIni : ConfigAdapter
    {
        public override string Describe => "video.ini";
        public override bool LauncherRewrites => true;   // the launcher saves its own resolution (it can't list 7680x1440) over ours
        public override string FindFile(GameDef g)
        {
            var f = Path.Combine(Paths.Documents, "Assetto Corsa", "cfg", "video.ini");
            return File.Exists(f) ? f : null;
        }
        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[]
        {
            ("VIDEO/FULLSCREEN", "0"), ("VIDEO/WIDTH", t.Width.ToString()), ("VIDEO/HEIGHT", t.Height.ToString()), ("CAMERA/MODE", "TRIPLE"),
        };
        protected override void Prepare(string file, Rect target)
        {
            var aa = Read(file, new[] { "VIDEO/AASAMPLES" })["VIDEO/AASAMPLES"];
            if (int.TryParse(aa, out var n) && n >= 4)
                Note = $"Anti-aliasing is MSAA {n}x: heavy at {target.Width} wide. If it stutters, lower it to 2x in the launcher's Video options.";
        }
        /// <summary>
        /// The colour filter video.ini asks for, when the game doesn't have it (one from Pure or Custom Shaders Patch, after a
        /// reinstall). Saving the launcher's options then falls back to the first filter on its list, which is b&amp;w.
        /// </summary>
        public static (string title, string more)? MissingFilter(GameDef g)
        {
            var dir = g.InstallDir();
            return dir == null ? null : MissingFilter(dir, Path.Combine(Paths.Documents, "Assetto Corsa", "cfg", "video.ini"));
        }

        public static (string title, string more)? MissingFilter(string installDir, string videoIni)
        {
            var pp = Path.Combine(installDir, "system", "cfg", "ppfilters");
            if (!File.Exists(videoIni) || !Directory.Exists(pp)) return null;
            var filter = new AssettoCorsaVideoIni().Read(videoIni, new[] { "POST_PROCESS/FILTER" })["POST_PROCESS/FILTER"]?.Trim();
            if (string.IsNullOrEmpty(filter) || File.Exists(Path.Combine(pp, filter + ".ini"))) return null;
            var first = Directory.GetFiles(pp, "*.ini").Select(Path.GetFileNameWithoutExtension)
                                 .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            var fallback = first == null ? "" : first.Equals("b&w", StringComparison.OrdinalIgnoreCase)
                ? " (b&w, so the game turns black and white)" : $" ({first})";
            return ($"Colour filter \"{filter}\" is not installed",
                    $"video.ini asks for it, but the game doesn't have it (it usually comes with Pure or Custom Shaders Patch). " +
                    $"When you save the launcher's options, it falls back to the first filter on its list{fallback}. " +
                    "Pick a filter in the launcher under Options › Video › Effects, or install the mod again.");
        }

        private static (string section, string key) Split(string k) { var i = k.IndexOf('/'); return (k.Substring(0, i), k.Substring(i + 1)); }
        // the key line inside its own section only (.NET allows a lookbehind of any length)
        protected override Regex KeyPattern(string k)
        {
            var (s, key) = Split(k);
            return new Regex($@"(?m)(?<=^\[{Regex.Escape(s)}\][^\[]*)^{Regex.Escape(key)}=([^\r\n]*)\r?\n?");
        }
        protected override string Format(string k, string value) => $"{Split(k).key}={value}\r\n";
        protected override string Insert(string text, string k, string value)
        {
            var (s, _) = Split(k);
            var m = new Regex($@"(?m)^\[{Regex.Escape(s)}\][^\r\n]*\r?\n?").Match(text);
            if (!m.Success) return text.TrimEnd('\r', '\n') + $"\r\n\r\n[{s}]\r\n" + Format(k, value);
            var at = m.Index + m.Length;
            var head = text.Substring(0, at);
            if (!head.EndsWith("\n")) head += "\r\n";
            return head + Format(k, value) + text.Substring(at);
        }
    }

    /// <summary>
    /// Euro Truck Simulator 2 / American Truck Simulator: Documents\&lt;game&gt;\config.cfg, lines like <c>uset r_mode_width "7680"</c>.
    /// Borderless window the size of the three screens (SCS forum recipe); the console is switched on for g_mode.
    /// </summary>
    public sealed class TruckConfigCfg : ConfigAdapter
    {
        public override string Describe => "config.cfg";
        public override string FindFile(GameDef g)
        {
            var f = Path.Combine(IssueFixes.TruckDocs(g), "config.cfg");
            return File.Exists(f) ? f : null;
        }
        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[]
        {
            ("r_mode_width", t.Width.ToString()), ("r_mode_height", t.Height.ToString()),
            ("r_windowed_borderless", "1"), ("r_fullscreen", "0"),
            ("g_developer", "1"), ("g_console", "1"),
        };
        protected override Regex KeyPattern(string key) => new Regex($"(?m)^uset {key} \"([^\"]*)\"\\r?\\n?");
        protected override string Format(string key, string value) => $"uset {key} \"{value}\"\r\n";
        protected override string Insert(string text, string key, string value) => text.TrimEnd('\r', '\n') + "\r\n" + Format(key, value);

        /// <summary>Turns on the game's TrackIR input (g_trackir) so OpenTrack's freetrack output is read. Returns what changed, or null.</summary>
        public static string EnsureTrackIr(GameDef g)
        {
            var f = Path.Combine(IssueFixes.TruckDocs(g), "config.cfg");
            if (!File.Exists(f) || g.IsRunning()) return null;
            var text = Files.ReadText(f, out var enc);
            var rx = new Regex("(?m)^uset g_trackir \"([^\"]*)\"");
            var m = rx.Match(text);
            if (m.Success && m.Groups[1].Value == "1") return null;
            Files.Backup(f, g.Id);
            text = m.Success ? rx.Replace(text, "uset g_trackir \"1\"", 1) : text.TrimEnd('\r', '\n') + "\r\nuset g_trackir \"1\"\r\n";
            Files.WriteAtomic(f, text, enc);
            return "config.cfg: head tracking input (g_trackir) switched on for OpenTrack.";
        }
    }

    /// <summary>
    /// DCS World: Saved Games\DCS*\Config\options.lua (["graphics"] table) plus a monitor setup file of Preflight's own in
    /// Config\MonitorSetup, which puts the menus on the centre screen and gives each side its own view.
    /// </summary>
    public sealed class DcsOptionsLua : ConfigAdapter
    {
        public const string SetupName = "Preflight3";
        public override string Describe => "options.lua";
        public override string MissingHint => "Start DCS once and open Options so it saves options.lua.";
        public override string FindFile(GameDef g) =>
            IssueFixes.DcsUserDirs().Select(d => Path.Combine(d, "Config", "options.lua")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

        protected override IEnumerable<(string, string)> WideValues(Rect t) => new[]
        {
            ("width", t.Width.ToString()), ("height", t.Height.ToString()), ("fullScreen", "false"),
            ("aspect", (t.Width / (double)t.Height).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)),
            ("multiMonitorSetup", $"\"{SetupName}\""),
        };
        // Only inside the ["graphics"] table (other tables may have keys with the same names).
        protected override Regex KeyPattern(string key) => new Regex($"(?<=\\[\"graphics\"\\]\\s*=\\s*\\{{[^}}]*)\\[\"{key}\"\\]\\s*=\\s*([^,\\r\\n]+),");
        protected override string Format(string key, string value) => $"[\"{key}\"] = {value},";
        protected override string Insert(string text, string key, string value)
        {
            var m = Regex.Match(text, "\\[\"graphics\"\\]\\s*=\\s*\\{");
            return m.Success ? text.Insert(m.Index + m.Length, "\r\n\t\t" + Format(key, value)) : text;
        }

        protected override void Prepare(string file, Rect t)
        {
            var dir = Path.Combine(Path.GetDirectoryName(file), "MonitorSetup");
            Directory.CreateDirectory(dir);
            var lua =
                "-- Written by Preflight: three equal screens, menus and radio on the centre one.\r\n" +
                "_ = function(p) return p end\r\n" +
                $"name = _('Preflight 3 screens')\r\n" +
                "Description = 'Left, centre and right views; UI on the centre screen'\r\n" +
                "local w = screen.width / 3\r\n" +
                "local a = w / screen.height\r\n" +
                "Viewports = {\r\n" +
                "  Left   = { x = 0,     y = 0, width = w, height = screen.height, viewDx = -1, viewDy = 0, aspect = a },\r\n" +
                "  Center = { x = w,     y = 0, width = w, height = screen.height, viewDx =  0, viewDy = 0, aspect = a },\r\n" +
                "  Right  = { x = w * 2, y = 0, width = w, height = screen.height, viewDx =  1, viewDy = 0, aspect = a },\r\n" +
                "}\r\n" +
                "UIMainView = Viewports.Center\r\n" +
                "GU_MAIN_VIEWPORT = Viewports.Center\r\n";
            File.WriteAllText(Path.Combine(dir, SetupName + ".lua"), lua, new UTF8Encoding(false));
        }
    }

    // ---------- putting a companion tool's wide settings back before a normal Play ----------

    public abstract class SingleScreenReset
    {
        /// <summary>Returns a short description of what was reset, or null when nothing needed resetting.</summary>
        public abstract string ResetIfWide(GameDef g, Monitor primary);
    }

    /// <summary>War Thunder Triple Screen leaves config.blk at 7680x1440 windowed. Normal Play gets the main monitor back.</summary>
    public sealed class WarThunderReset : SingleScreenReset
    {
        public override string ResetIfWide(GameDef g, Monitor primary)
        {
            var dir = g.InstallDir(); if (dir == null) return null;
            var file = Path.Combine(dir, "config.blk"); if (!File.Exists(file)) return null;
            var text = Files.ReadText(file, out var enc);
            var m = Regex.Match(text, "(?m)^(\\s*)resolution:t=\"(\\d+) x (\\d+)\"");
            if (!m.Success || int.Parse(m.Groups[2].Value) <= primary.Width) return null;
            Files.Backup(file, g.Id);
            text = Regex.Replace(text, "(?m)^(\\s*)resolution:t=\"[^\"]*\"", $"$1resolution:t=\"{primary.Width} x {primary.Height}\"", RegexOptions.None);
            text = Regex.Replace(text, "(?m)^(\\s*)mode:t=\"windowed\"", "$1mode:t=\"fullscreen\"");
            text = Regex.Replace(text, "(?m)^(\\s*)windowed:b=yes", "$1windowed:b=no");
            Files.WriteAtomic(file, text, enc);
            return $"config.blk back to {primary.Width}x{primary.Height} fullscreen (it was {m.Groups[2].Value}x{m.Groups[3].Value} from triple screen).";
        }
    }

    /// <summary>Star Citizen Triple Screen writes r_Width/r_Height/r_WindowMode into USER.cfg. Normal Play removes them.</summary>
    public sealed class StarCitizenReset : SingleScreenReset
    {
        public override string ResetIfWide(GameDef g, Monitor primary)
        {
            var dir = g.InstallDir(); if (dir == null) return null;
            var file = Path.Combine(dir, "LIVE", "USER.cfg"); if (!File.Exists(file)) return null;
            var text = Files.ReadText(file, out var enc);
            var m = Regex.Match(text, @"(?mi)^\s*r_Width\s*=\s*(\d+)");
            if (!m.Success || int.Parse(m.Groups[1].Value) <= primary.Width) return null;
            Files.Backup(file, g.Id);
            text = Regex.Replace(text, @"(?mi)^\s*(r_Width|r_Height|r_WindowMode)\s*=.*(\r?\n)?", "");
            Files.WriteAtomic(file, text, enc);
            return "USER.cfg: removed the triple-screen size so Star Citizen uses its own display settings.";
        }
    }

    /// <summary>The same four USER.cfg lines Star Citizen Triple Screen writes (windowed; the wrapper removes the frame).</summary>
    public static class StarCitizenUserCfg
    {
        public static string Apply(GameDef g, Rect target)
        {
            var dir = g.InstallDir() ?? throw new InvalidOperationException("Star Citizen was not found.");
            var live = Path.Combine(dir, "LIVE");
            if (!Directory.Exists(live)) throw new InvalidOperationException($"The LIVE channel folder was not found in {dir}.");
            var file = Path.Combine(live, "USER.cfg");
            Encoding enc = new UTF8Encoding(false);
            var text = File.Exists(file) ? Files.ReadText(file, out enc) : "; Created by Preflight\r\n";
            if (File.Exists(file)) Files.Backup(file, g.Id);
            var values = new[] { ("Con_Restricted", "0"), ("r_WindowMode", "0"), ("r_Width", target.Width.ToString()), ("r_Height", target.Height.ToString()) };
            foreach (var (k, v) in values)
            {
                var rx = new Regex($@"(?mi)^\s*{k}\s*=.*$");
                text = rx.IsMatch(text) ? rx.Replace(text, $"{k} = {v}", 1) : text.TrimEnd('\r', '\n') + $"\r\n{k} = {v}";
            }
            Files.WriteAtomic(file, text.TrimEnd('\r', '\n') + "\r\n", enc);
            return $"USER.cfg: {target.Width}x{target.Height} windowed.";
        }
    }

    /// <summary>X4 Triple Screen keeps a backup beside config.xml; its --restore-config puts X4's display settings back.</summary>
    public sealed class X4Reset : SingleScreenReset
    {
        public override string ResetIfWide(GameDef g, Monitor primary)
        {
            var root = Path.Combine(Paths.Documents, "Egosoft", "X4");
            if (!Directory.Exists(root)) return null;
            bool wide = Directory.GetDirectories(root).Any(d =>
                File.Exists(Path.Combine(d, "config.x4-triple-screen.backup.xml")) && File.Exists(Path.Combine(d, "config.xml")) &&
                File.ReadAllText(Path.Combine(d, "config.xml")).Contains("<fullscreen>false</fullscreen>"));
            if (!wide || Tools.EntryPath(ToolCatalog.X4) == null) return null;
            var lines = new StringBuilder();
            int code = Tools.Run(ToolCatalog.X4, "--restore-config", l => lines.AppendLine(l), System.Threading.CancellationToken.None);
            return code == 0 ? "X4 display settings restored from X4 Triple Screen's backup." : $"X4 Triple Screen --restore-config exited with {code}.";
        }
    }
}
