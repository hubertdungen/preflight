using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    /// <summary>
    /// Racing games that give force feedback only to wheels on their own list (Wreckfest's customWheels.json, DiRT Rally
    /// 2.0's device_defines.xml). Before each start Preflight adds the wheel bases connected now that are missing. It never
    /// removes or changes an entry, and it keeps a copy of the file as it was before the first change.
    /// </summary>
    public static class WheelLists
    {
        public const string BackupSuffix = ".preflight-original";
        private const string Tail = "-0000-0000-0000-504944564944}";   // DirectInput's "PIDVID" product GUID tail

        public static (ushort vid, ushort pid)? Ids(string vidPid)
        {
            var m = Regex.Match(vidPid ?? "", @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return (Convert.ToUInt16(m.Groups[1].Value, 16), Convert.ToUInt16(m.Groups[2].Value, 16));
        }

        /// <summary>
        /// DirectInput's product GUID: product id in the high word, vendor id in the low word. Wreckfest's DeviceOut prints
        /// it without leading zeros ({4346E-0000-...} for a MOZA R5); DiRT's list uses eight digits ({0004346E-0000-...}).
        /// </summary>
        public static string ProductGuid(string vidPid, bool eightDigits)
        {
            var ids = Ids(vidPid);
            if (ids == null) return null;
            uint data1 = ((uint)ids.Value.pid << 16) | ids.Value.vid;
            return "{" + data1.ToString(eightDigits ? "X8" : "X") + Tail;
        }

        /// <summary>The number a product GUID stands for, however many leading zeros it was written with (null = not one).</summary>
        public static uint? Key(string guid)
        {
            var m = Regex.Match(guid ?? "", @"^\{?([0-9A-F]{1,8})-0000-0000-0000-504944564944\}?$", RegexOptions.IgnoreCase);
            return m.Success ? Convert.ToUInt32(m.Groups[1].Value, 16) : (uint?)null;
        }

        /// <summary>Wheel bases a game may not know. Logitech, Thrustmaster and Fanatec bases are left to the game's own list.</summary>
        public static List<Wheel> Candidates(IEnumerable<Wheel> wheels) =>
            (wheels ?? Enumerable.Empty<Wheel>())
            .Where(w => w.IsBase && Ids(w.VidPid) != null
                        && w.Brand != WheelBrand.Logitech && w.Brand != WheelBrand.Thrustmaster && w.Brand != WheelBrand.Fanatec)
            .GroupBy(w => w.VidPid.ToUpperInvariant()).Select(g => g.First()).ToList();

        private static void Backup(string file)
        {
            var copy = file + BackupSuffix;
            if (!File.Exists(copy)) File.Copy(file, copy);
        }

        private static string Newline(string text) => text.Contains("\r\n") ? "\r\n" : "\n";
        private static string JsonText(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        private static string XmlText(string s) => System.Security.SecurityElement.Escape(s ?? "");

        /// <summary>Wreckfest: adds the missing bases to customWheels.json. Returns the names added.</summary>
        public static List<string> AddToWreckfest(string file, IEnumerable<Wheel> wheels)
        {
            var added = new List<string>();
            var text = Files.ReadText(file, out var enc);
            var open = Regex.Match(text, "\"customWheels\"\\s*:\\s*\\[");
            if (!open.Success) throw new InvalidDataException("customWheels.json has no customWheels list.");
            int close = FindClose(text, open.Index + open.Length - 1);
            if (close < 0) throw new InvalidDataException("customWheels.json is not complete.");
            var listed = new HashSet<uint>(Regex.Matches(text, "\"productGUID\"\\s*:\\s*\"([^\"]*)\"").Cast<Match>()
                                                .Select(m => Key(m.Groups[1].Value)).Where(k => k != null).Select(k => k.Value));
            var nl = Newline(text);
            var entries = new List<string>();
            foreach (var w in Candidates(wheels))
            {
                var guid = ProductGuid(w.VidPid, false);
                if (!listed.Add(Key(guid).Value)) continue;
                entries.Add(nl + "\t\t{" + nl +
                            $"\t\t\t\"productName\": \"{JsonText(w.Name)}\",{nl}" +
                            $"\t\t\t\"productGUID\": \"{guid}\",{nl}" +
                            $"\t\t\t\"comment\": \"Added by Preflight so the game treats it as a wheel\"{nl}" +
                            "\t\t}");
                added.Add(w.Name);
            }
            if (added.Count == 0) return added;
            // after the last entry (with a comma), or straight after "[" when the list is empty
            int start = open.Index + open.Length;
            int last = text.LastIndexOf('}', close);
            bool empty = last < start;
            int at = empty ? start : last + 1;
            Backup(file);
            Files.WriteAtomic(file, text.Insert(at, (empty ? "" : ",") + string.Join(",", entries)), enc);
            return added;
        }

        // the "]" that closes the "[" at index open (strings and nesting counted)
        private static int FindClose(string text, int open)
        {
            int depth = 0; bool str = false;
            for (int i = open; i < text.Length; i++)
            {
                char c = text[i];
                if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '[' || c == '{') depth++;
                else if ((c == ']' || c == '}') && --depth == 0) return c == ']' ? i : -1;
            }
            return -1;
        }

        /// <summary>DiRT Rally 2.0: adds the missing bases to device_defines.xml (inside device_list). Returns the names added.</summary>
        public static List<string> AddToDirtRally2(string file, IEnumerable<Wheel> wheels)
        {
            var added = new List<string>();
            var text = Files.ReadText(file, out var enc);
            int end = text.IndexOf("</device_list>", StringComparison.OrdinalIgnoreCase);
            if (end < 0) throw new InvalidDataException("device_defines.xml has no device_list.");
            var listed = new HashSet<uint>(Regex.Matches(text, "\\bid\\s*=\\s*\"([^\"]*)\"").Cast<Match>()
                                                .Select(m => Key(m.Groups[1].Value)).Where(k => k != null).Select(k => k.Value));
            var nl = Newline(text);
            var sb = new StringBuilder();
            foreach (var w in Candidates(wheels))
            {
                var guid = ProductGuid(w.VidPid, true);
                if (!listed.Add(Key(guid).Value)) continue;
                var ids = Ids(w.VidPid).Value;
                // MOZA's own guide names its wheels moza_wheel; other makers get a neutral name of their own.
                var name = w.Brand == WheelBrand.Moza ? "moza_wheel" : $"wheel_{ids.vid:x4}_{ids.pid:x4}";
                sb.Append($"\t\t<!-- {XmlText(w.Name)}: added by Preflight -->{nl}" +
                          $"\t\t<device name=\"{name}\" type=\"wheel\" official=\"false\" priority=\"100\" id=\"{guid}\" />{nl}");
                added.Add(w.Name);
            }
            if (added.Count == 0) return added;
            // at the start of the line that holds </device_list>
            int lineStart = text.LastIndexOf('\n', end) + 1;
            Backup(file);
            Files.WriteAtomic(file, text.Insert(lineStart, sb.ToString()), enc);
            return added;
        }
    }

    public static class CarGames
    {
        public const string WreckfestExe = "Wreckfest_x64.exe";
        public const string WreckfestHeadTracking = "https://github.com/itsloopyo/wreckfest-headtracking";
        public const string Wreckfest2HeadTracking = "https://github.com/itsloopyo/wreckfest-2-headtracking";
        /// <summary>Where the release for the current Wreckfest 2 build comes from until the author's own release supports it.</summary>
        public const string Wreckfest2Exe = "Wreckfest2.exe";

        /// <summary>The community camera mod that gives a game head tracking (installed by the player), or null.</summary>
        public static string CameraModUrl(GameDef g) => g?.Id == "wreckfest" ? WreckfestHeadTracking : g?.Id == "wreckfest-2" ? Wreckfest2HeadTracking : null;

        /// <summary>Before every start: Wreckfest only gives force feedback to bases it knows.</summary>
        public static void WreckfestBeforePlay(GameDef g, Action<string> say)
        {
            var dir = g.InstallDir();
            var file = dir == null ? null : Path.Combine(dir, "customWheels.json");
            if (file == null || !File.Exists(file)) return;
            var added = WheelLists.AddToWreckfest(file, Wheels.Connected(HidHide.Controllers()));
            if (added.Count > 0) say($"customWheels.json: added {string.Join(", ", added)}, so Wreckfest treats it as a wheel with force feedback.");
        }

        public static string DirtDeviceDefines(string installDir) => Path.Combine(installDir, "input", "devices", "device_defines.xml");

        /// <summary>Before every start: DiRT Rally 2.0 gives a wheel that isn't on its list no force feedback.</summary>
        public static void DirtRally2BeforePlay(GameDef g, Action<string> say)
        {
            var dir = g.InstallDir();
            var file = dir == null ? null : DirtDeviceDefines(dir);
            if (file == null || !File.Exists(file)) return;
            var added = WheelLists.AddToDirtRally2(file, Wheels.Connected(HidHide.Controllers()));
            if (added.Count > 0) say($"device_defines.xml: added {string.Join(", ", added)}, so DiRT Rally 2.0 gives it force feedback.");
        }
    }

    /// <summary>
    /// Wreckfest 2's display settings: %LOCALAPPDATA%\Wreckfest 2\settings.conf, a small binary file. After a 22-byte
    /// header ("fnoc", a version, 6 bytes Preflight leaves alone) come three length-prefixed strings (hardware id,
    /// display, graphics card) and then the size the game draws, as two 32-bit numbers. Worked out from the file itself
    /// (December 2026). Only read, for the log: the game refuses a file that was edited (the header holds a check).
    /// </summary>
    public static class Wreckfest2Settings
    {
        public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wreckfest 2", "settings.conf");

        /// <summary>Where the size sits in the file, or -1 when the file doesn't have the layout above.</summary>
        public static int SizeOffset(byte[] b)
        {
            if (b == null || b.Length < 0x20 || Encoding.ASCII.GetString(b, 4, 4) != "fnoc") return -1;
            int p = 0x16;
            for (int s = 0; s < 3; s++)
            {
                if (p + 4 > b.Length) return -1;
                int n = BitConverter.ToInt32(b, p);
                if (n < 0 || n > 512 || p + 4 + n > b.Length) return -1;
                p += 4 + n;
            }
            if (p + 8 > b.Length) return -1;
            int w = BitConverter.ToInt32(b, p), h = BitConverter.ToInt32(b, p + 4);
            return w >= 320 && w <= 32768 && h >= 200 && h <= 16384 ? p : -1;
        }

        public static Size? GetSize(byte[] b)
        {
            int p = SizeOffset(b);
            return p < 0 ? (Size?)null : new Size(BitConverter.ToInt32(b, p), BitConverter.ToInt32(b, p + 4));
        }

        public struct Size
        {
            public int W, H;
            public Size(int w, int h) { W = w; H = h; }
            public override string ToString() => $"{W}x{H}";
        }
    }

    /// <summary>
    /// Wreckfest and Wreckfest 2 only offer the sizes Windows reports for a monitor, and draw the size picked in the game.
    /// For a Triple screen session the PreflightSpan helper makes the exe see one monitor as wide as the row, and the player
    /// picks that size in the game. For Wreckfest 2 Preflight keeps the normal settings.conf aside, keeps what the game saves
    /// during a triple session for the next one, and puts the normal file back, so playing without Preflight stays as it was.
    /// The window is spread only once the game draws that wide (see <see cref="ConfigAdapter.NarrowPictureHint"/>).
    /// </summary>
    public sealed class WreckfestSpan : ConfigAdapter
    {
        private readonly string _exe, _firstTime;
        private readonly Func<string> _settings;
        /// <param name="exe">The game's exe, in its install folder.</param>
        /// <param name="firstTime">What to set in the game once; {0} is the row's size.</param>
        /// <param name="settings">The game's own display settings file, swapped for a triple copy during the session (null: none).</param>
        public WreckfestSpan(string exe = CarGames.WreckfestExe, string firstTime = WreckfestFirstTime, Func<string> settings = null)
        { _exe = exe; _firstTime = firstTime; _settings = settings; }
        public const string WreckfestFirstTime = "The first time, pick {0} and Windowed in Options › Display, and turn off Vignetting in Options › Graphics, or the side screens go dark.";
        public const string Wreckfest2FirstTime = "The first time, the window stays on the centre monitor until you pick {0} and Windowed in the game's settings; then it spreads by itself. In the game's Triple Screen menu, set the monitor width, bezels and side angle, and turn on HUD on centre monitor only. Since Content Update 10 the servers check for modified game clients, and whether this helper counts is unknown: try it offline first.";
        public override string NarrowPictureHint => "In the game's settings, pick {0} and Windowed." +
            (_settings != null ? " Preflight keeps that choice for Triple screen sessions only." : "");
        /// <summary>Wreckfest 2: until the game has saved its own triple settings once. Wreckfest: Preflight cannot tell, so always.</summary>
        public override string FirstStep(Rect target)
        {
            if (_settings != null && File.Exists(Store("triple"))) return null;
            var size = $"{target.Width}x{target.Height}";
            return _settings == null
                ? $"In Options › Display, pick {size} and Windowed, and turn off Vignetting in Options › Graphics, or the side screens go dark. " +
                  "Until the game draws that wide, its window stays on the centre monitor; then Preflight spreads it by itself."
                : $"In the game's video settings, pick Windowed and Resolution {size} (Preflight adds it to the list), then apply. Until then the " +
                  "game draws one monitor's worth and its window stays on the centre monitor; then Preflight spreads it over the three by itself. " +
                  "Needed once: Preflight keeps that choice for the next Triple screen sessions, and your normal settings stay as they are.";
        }
        public override string Describe => _exe;
        public override string MissingHint => $"{_exe} was not found in the game folder.";
        public override string FindFile(GameDef g)
        {
            var dir = TestExeDir ?? g?.InstallDir();
            var exe = dir == null ? null : Path.Combine(dir, _exe);
            return exe != null && File.Exists(exe) ? exe : null;
        }
        protected override IEnumerable<(string key, string value)> WideValues(Rect target) => Enumerable.Empty<(string, string)>();
        protected override Regex KeyPattern(string key) => new Regex("(?!)");
        protected override string Format(string key, string value) => "";
        protected override string Insert(string text, string key, string value) => text;

        protected override void Prepare(string file, Rect target)
        {
            try
            {
                var placed = SpanHook.Install(Path.GetDirectoryName(file), _exe, target);
                string swapped = null;
                try { swapped = SwapIn(target); }
                catch (Exception ex) { Log.Warn($"{Path.GetFileName(SettingsFile)}: not swapped ({ex.Message})."); }
                Note = placed + (swapped != null ? " " + swapped : "") + " " + string.Format(_firstTime, $"{target.Width}x{target.Height}");
            }
            catch (Exception ex)
            {
                Note = ex.Message + " If it is a mod loader you put there, remove it, or let Preflight install the head-tracking mod instead (switch head tracking on): with that loader the helper goes in beside it.";
                Log.Warn("PreflightSpan: " + ex.Message);
            }
        }

        public override void Unprepare(string file)
        {
            try { SwapOut(); }
            catch (Exception ex) { Log.Error($"Could not put {Path.GetFileName(SettingsFile)} back: {ex.Message} (the normal copy is kept in {Store("normal")})."); }
            SpanHook.Remove(file == null ? null : Path.GetDirectoryName(file));
        }

        private string SettingsFile => TestSettingsFile ?? _settings?.Invoke();
        private string Store(string kind) =>
            Path.Combine(TestStoreDir ?? Paths.Root, Path.GetFileNameWithoutExtension(_exe).ToLowerInvariant() + "-" + kind + "-settings.conf");

        /// <summary>
        /// Keeps the normal settings aside for the session and, when the game saved its own triple settings last time,
        /// puts those in place. Preflight never edits the file: the game checks it and refuses one that was changed
        /// (seen December 2026: "Bag IO Error: Can not Read File"). A copy already aside means the last session was
        /// never put back: that one stays the normal one.
        /// </summary>
        private string SwapIn(Rect t)
        {
            var file = SettingsFile;
            if (file == null || !File.Exists(file)) return null;
            string normal = Store("normal"), triple = Store("triple");
            Directory.CreateDirectory(Path.GetDirectoryName(normal));
            if (!File.Exists(normal)) File.Copy(file, normal);
            var name = Path.GetFileName(file);
            if (!File.Exists(triple))
            {
                Log.Info($"{name}: normal file kept aside; no triple settings saved yet.");
                return $"Your normal {name} is kept aside: what you pick in the game during this session is kept for Triple screen sessions only.";
            }
            File.Copy(triple, file, true);
            var size = Wreckfest2Settings.GetSize(File.ReadAllBytes(triple));
            Log.Info($"{name}: the game's own triple settings from last time in place ({(size?.ToString() ?? "size not read")}).");
            return $"The display settings the game saved in your last Triple screen session are in place ({name}): the normal ones come back when you quit.";
        }

        /// <summary>Keeps what the game itself saved during the session as the triple copy, and puts the normal file back.</summary>
        private void SwapOut()
        {
            var file = SettingsFile;
            string normal = Store("normal"), triple = Store("triple");
            if (file == null || !File.Exists(normal)) return;
            var put = File.Exists(triple) ? triple : normal;   // what the session started with
            bool saved = File.Exists(file) && !File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(put));
            if (saved) File.Copy(file, triple, true);
            File.Copy(normal, file, true);
            File.Delete(normal);
            Log.Info($"{Path.GetFileName(file)}: normal settings back" + (saved ? "; what the game saved in this session is kept for the next Triple screen session." : "."));
        }

        /// <summary>Self-test only: a temporary folder standing in for the game folder.</summary>
        public string TestExeDir;
        /// <summary>Self-test only: stand-ins for the game's settings file and for Preflight's own folder.</summary>
        public string TestSettingsFile, TestStoreDir;
    }

    /// <summary>
    /// DiRT Rally 2.0: Documents\My Games\DiRT Rally 2.0\hardwaresettings\hardware_settings_config.xml. Windowed at the row's
    /// size, and eyefinity force="3x1" so the HUD and rev counter stay on the centre screen (a player's fix, Feb 2021).
    /// </summary>
    public sealed class DirtRally2HardwareXml : ConfigAdapter
    {
        public static string DefaultFile => Path.Combine(Paths.Documents, "My Games", "DiRT Rally 2.0", "hardwaresettings", "hardware_settings_config.xml");
        public override string Describe => "hardware_settings_config.xml";
        public override string FindFile(GameDef g) => File.Exists(DefaultFile) ? DefaultFile : null;
        protected override IEnumerable<(string key, string value)> WideValues(Rect t) => new[]
        {
            ("resolution/width", t.Width.ToString()), ("resolution/height", t.Height.ToString()), ("resolution/fullscreen", "0"), ("eyefinity/force", "3x1"),
        };
        // Windowed in the file's own style: "false" where it says true/false, 0 where it says 1/0.
        protected override IEnumerable<(string key, string value)> ValuesFor(string file, Rect t)
        {
            var fs = Read(file, new[] { "resolution/fullscreen" })["resolution/fullscreen"];
            var windowed = fs != null && (fs.Equals("true", StringComparison.OrdinalIgnoreCase) || fs.Equals("false", StringComparison.OrdinalIgnoreCase)) ? "false" : "0";
            return WideValues(t).Select(v => v.key == "resolution/fullscreen" ? (v.key, windowed) : v).ToList();
        }
        private static (string element, string attribute) Split(string k) { var i = k.IndexOf('/'); return (k.Substring(0, i), k.Substring(i + 1)); }
        // the attribute inside its own element only, with the space before it (so taking it away leaves no gap)
        protected override Regex KeyPattern(string k)
        {
            var (el, attr) = Split(k);
            return new Regex($@"(?<=<{Regex.Escape(el)}\b[^>]*?)\s+{Regex.Escape(attr)}=""([^""]*)""");
        }
        protected override string Format(string k, string value) => $" {Split(k).attribute}=\"{value}\"";
        protected override string Insert(string text, string k, string value)
        {
            var m = new Regex($@"<{Regex.Escape(Split(k).element)}\b").Match(text);
            return m.Success ? text.Insert(m.Index + m.Length, Format(k, value)) : text;
        }
    }
}
