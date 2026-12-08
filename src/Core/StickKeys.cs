using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace Preflight.Core
{
    // ============================================================ key map (saved as JSON, editable)

    /// <summary>
    /// One input of a stick, throttle, rudder or panel turned into a key, a mouse movement or a mouse-wheel step.
    /// Input: "button 1".."button 32", "x+", "x-", "y+", "y-", "z±", "r±" (twist), "u±", "v±", "pov up|down|left|right".
    /// Key: a key name (W, Space, LShift, F1, Up, 1…). Mouse: "left", "right", "up", "down", "wheel up", "wheel down".
    /// </summary>
    public sealed class StickBind
    {
        public string Device { get; set; } = "stick";   // stick | throttle | rudder | panel | any
        public string Input { get; set; }
        public string Key { get; set; }
        public string Mouse { get; set; }
        public double Speed { get; set; } = 900;        // mouse: pixels per second at full deflection
        public double Threshold { get; set; } = 0.5;    // axis → key: pressed past this, released under it minus 0.15
        public double Deadzone { get; set; } = 0.12;    // axis → mouse
        public string Note { get; set; }
    }

    public sealed class StickProfile
    {
        public string Game { get; set; }
        public string About { get; set; }
        public string Skip { get; set; }                // devices the game reads itself (regex on the name): never mapped
        public List<StickBind> Binds { get; set; } = new List<StickBind>();
    }

    /// <summary>What one device reports at one moment (axes -1..1: X, Y, Z, R, U, V; POV in hundredths of a degree, -1 centred).</summary>
    public sealed class StickInput
    {
        public string Name, Kind;                       // Kind: stick | throttle | rudder | panel
        public double[] Axes = new double[6];
        public uint Buttons;
        public int Pov = -1;
    }

    // ============================================================ the mapping itself (no Windows calls: the self-test drives it)

    public sealed class StickEngine
    {
        public struct KeyEvent { public string Key; public bool Down; }

        private readonly StickProfile _p;
        private readonly bool[] _on;
        private readonly double[] _wheelWait;
        private readonly Dictionary<string, int> _held = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private double _mx, _my;

        public StickEngine(StickProfile p) { _p = p; _on = new bool[p.Binds.Count]; _wheelWait = new double[p.Binds.Count]; }

        /// <summary>Keys pressed or released this step, plus the mouse movement and wheel steps to send.</summary>
        public (List<KeyEvent> keys, int dx, int dy, int wheel) Step(IList<StickInput> inputs, double seconds, bool gameInFront)
        {
            var keys = new List<KeyEvent>();
            int wheel = 0;
            if (!gameInFront) { ReleaseAll(keys); _mx = _my = 0; return (keys, 0, 0, 0); }

            for (int i = 0; i < _p.Binds.Count; i++)
            {
                var b = _p.Binds[i];
                double v = Value(b, inputs);
                bool axis = IsAxis(b.Input);
                if (b.Key != null)
                {
                    bool want = axis ? (_on[i] ? v > b.Threshold - 0.15 : v > b.Threshold) : v > 0.5;
                    if (want != _on[i]) { _on[i] = want; Hold(b.Key, want, keys); }
                    continue;
                }
                var m = (b.Mouse ?? "").Trim().ToLowerInvariant();
                if (m.StartsWith("wheel"))
                {
                    if (v > 0.5)
                    {
                        _wheelWait[i] -= seconds;
                        if (_wheelWait[i] <= 0) { wheel += m.EndsWith("down") ? -1 : 1; _wheelWait[i] = 0.12; }
                    }
                    else _wheelWait[i] = 0;
                    continue;
                }
                if (axis) v = v <= b.Deadzone ? 0 : Math.Pow((v - b.Deadzone) / (1 - b.Deadzone), 1.5);
                if (v <= 0) continue;
                double d = v * b.Speed * seconds;
                switch (m)
                {
                    case "left": _mx -= d; break;
                    case "right": _mx += d; break;
                    case "up": _my -= d; break;
                    case "down": _my += d; break;
                }
            }
            int dx = (int)_mx, dy = (int)_my;
            _mx -= dx; _my -= dy;
            return (keys, dx, dy, wheel);
        }

        public List<KeyEvent> ReleaseAll()
        {
            var keys = new List<KeyEvent>();
            ReleaseAll(keys);
            return keys;
        }

        private void ReleaseAll(List<KeyEvent> keys)
        {
            foreach (var k in _held.Keys.ToList()) keys.Add(new KeyEvent { Key = k, Down = false });
            _held.Clear();
            for (int i = 0; i < _on.Length; i++) _on[i] = false;
        }

        // Two inputs can share a key: it goes up only when neither holds it.
        private void Hold(string key, bool down, List<KeyEvent> keys)
        {
            _held.TryGetValue(key, out int n);
            if (down) { if (n == 0) keys.Add(new KeyEvent { Key = key, Down = true }); _held[key] = n + 1; }
            else if (n > 0) { if (n == 1) { _held.Remove(key); keys.Add(new KeyEvent { Key = key, Down = false }); } else _held[key] = n - 1; }
        }

        private static bool IsAxis(string input) => Regex.IsMatch(input ?? "", @"^\s*[xyzruv]\s*[+-]\s*$", RegexOptions.IgnoreCase);

        /// <summary>0..1: how much the bound input is pushed (strongest of the matching devices).</summary>
        private static double Value(StickBind b, IList<StickInput> inputs)
        {
            double best = 0;
            var input = (b.Input ?? "").Trim().ToLowerInvariant();
            foreach (var s in inputs)
            {
                if (!string.Equals(b.Device ?? "stick", "any", StringComparison.OrdinalIgnoreCase) && !string.Equals(b.Device ?? "stick", s.Kind, StringComparison.OrdinalIgnoreCase)) continue;
                double v = 0;
                var m = Regex.Match(input, @"^button\s*(\d+)$");
                if (m.Success) { int n = int.Parse(m.Groups[1].Value); v = n >= 1 && n <= 32 && (s.Buttons & (1u << (n - 1))) != 0 ? 1 : 0; }
                else if ((m = Regex.Match(input, @"^([xyzruv])\s*([+-])$")).Success)
                {
                    double a = s.Axes["xyzruv".IndexOf(m.Groups[1].Value[0])];
                    v = m.Groups[2].Value == "+" ? a : -a;
                }
                else if ((m = Regex.Match(input, @"^pov\s*(up|right|down|left)$")).Success && s.Pov >= 0)
                {
                    int want = Array.IndexOf(new[] { "up", "right", "down", "left" }, m.Groups[1].Value) * 9000;
                    int diff = Math.Abs(s.Pov - want) % 36000;
                    if (diff > 18000) diff = 36000 - diff;
                    v = diff <= 4500 ? 1 : 0;   // diagonals press both neighbours
                }
                if (v > best) best = v;
            }
            return best;
        }
    }

    // ============================================================ profiles, reading the sticks, sending keys

    /// <summary>
    /// Optional "Joystick → keys" for games that do not read joysticks (SnowRunner, RoadCraft): while the game is in
    /// front, the stick, throttle, rudder or button box works as keys and mouse, per a key map the player can edit.
    /// Nothing is sent while another window is in front. Off unless switched on for the game.
    /// </summary>
    public static class StickKeys
    {
        public static string Folder => Paths.Ensure(Path.Combine(Paths.Root, "stick-maps"));
        public static string FileFor(string gameId) => Path.Combine(Folder, gameId + ".json");

        public static bool HasProfile(GameDef g) => g != null && Defaults(g.Id) != null;

        /// <summary>The player's key map (written from the default the first time).</summary>
        public static StickProfile Load(GameDef g)
        {
            var file = FileFor(g.Id);
            var p = Json.ReadFile<StickProfile>(file);
            if (p?.Binds != null && p.Binds.Count > 0) return p;
            p = Defaults(g.Id);
            if (p != null) Json.WriteFile(file, p);
            return p;
        }

        // Starting points. Keys follow the games' default keyboard layouts as published; the file says to check them.
        public static StickProfile Defaults(string gameId)
        {
            StickBind K(string input, string key, string note, string device = "stick") => new StickBind { Device = device, Input = input, Key = key, Note = note };
            StickBind M(string input, string mouse, string note, double speed = 900) => new StickBind { Input = input, Mouse = mouse, Speed = speed, Note = note };
            const string check = "Starting point: check each key against the game's Options > Controls and change Key here to match. " +
                                 "Inputs: button 1-32, x+/x-, y+/y- (y- = pushed forward), r+/r- (twist), z, u, v, pov up/down/left/right. " +
                                 "Device: stick, throttle, rudder, panel or any. Mouse: left, right, up, down, wheel up, wheel down.";
            switch (gameId)
            {
                case "snowrunner":
                    return new StickProfile
                    {
                        Game = "snowrunner",
                        About = "SnowRunner: the stick looks around (mouse) and its buttons run the winch, diff lock, AWD and the rest. Drive with the wheel. " + check,
                        Skip = "side ?panel|heavy equipment",   // the Logitech/Saitek side panel has its own preset in the game
                        Binds =
                        {
                            M("x-", "left", "Look left"), M("x+", "right", "Look right"),
                            M("y-", "up", "Look up"), M("y+", "down", "Look down"),
                            M("pov up", "wheel up", "Zoom in"), M("pov down", "wheel down", "Zoom out"),
                            K("button 1", "F", "Quick winch"),
                            K("button 2", "Q", "Differential lock"),
                            K("button 3", "E", "AWD"),
                            K("button 4", "Space", "Handbrake"),
                            K("button 5", "LShift", "Clutch / gearbox (hold)"),
                            K("button 6", "M", "Map"),
                            K("button 7", "L", "Headlights"),
                            K("button 8", "G", "Horn"),
                        },
                    };
                case "roadcraft":
                    return new StickProfile
                    {
                        Game = "roadcraft",
                        About = "RoadCraft: the stick runs the crane (move, rotate, raise, lower, winch). Drive with the wheel. " + check,
                        Skip = "farm ?stick|simtask",           // the FarmStick works in the game itself since update 7.1
                        Binds =
                        {
                            K("y-", "W", "Crane forward"), K("y+", "S", "Crane back"),
                            K("x-", "A", "Crane left"), K("x+", "D", "Crane right"),
                            K("r-", "Q", "Rotate the load left"), K("r+", "E", "Rotate the load right"),
                            K("pov up", "R", "Raise"), K("pov down", "F", "Lower"),
                            K("button 2", "T", "Winch up"),
                            K("button 3", "G", "Winch down"),
                            K("button 4", "Space", "Handbrake"),
                        },
                    };
            }
            return null;
        }

        // ---------- running ----------

        private static readonly object Gate = new object();
        private static string _running;

        /// <summary>Starts mapping for the game in the background (waits for it to start; stops when it closes).</summary>
        public static void Start(GameDef g, Action<string> say)
        {
            lock (Gate) { if (_running == g.Id) return; _running = g.Id; }
            var t = new Thread(() =>
            {
                try { Run(g, say); }
                catch (Exception ex) { Log.Warn($"Joystick → keys stopped: {ex.Message}"); }
                finally { lock (Gate) { if (_running == g.Id) _running = null; } }
            }) { IsBackground = true, Name = "Preflight stick keys" };
            t.Start();
        }

        private static void Run(GameDef g, Action<string> say)
        {
            var profile = Load(g);
            if (profile == null) return;
            // wait up to 10 minutes for the game (launchers, updates)
            Process game = null;
            for (int i = 0; i < 600 && game == null; i++)
            {
                game = g.Processes.SelectMany(Process.GetProcessesByName).FirstOrDefault();
                if (game == null) Thread.Sleep(1000);
            }
            if (game == null) { Log.Info("Joystick → keys: the game did not start, so nothing was mapped."); return; }

            var engine = new StickEngine(profile);
            var sticks = Sticks.Find(profile.Skip);
            int connected = Sticks.ConnectedCount();
            Report(sticks, profile, say);
            var clock = Stopwatch.StartNew(); double last = 0, lastScan = 0;
            try
            {
                while (!game.HasExited)
                {
                    Thread.Sleep(8);
                    double now = clock.Elapsed.TotalSeconds;
                    if (now - lastScan > 3)
                    {
                        lastScan = now;
                        int c = Sticks.ConnectedCount();
                        if (c != connected) { connected = c; sticks = Sticks.Find(profile.Skip); Report(sticks, profile, say); }
                    }
                    var inputs = sticks.Select(s => s.Read()).Where(s => s != null).ToList();
                    var (keys, dx, dy, wheel) = engine.Step(inputs, Math.Min(0.05, now - last), Output.InFront(game.Id));
                    last = now;
                    Output.Send(keys, dx, dy, wheel);
                }
            }
            finally { Output.Send(engine.ReleaseAll(), 0, 0, 0); Log.Info($"Joystick → keys stopped ({g.Name} closed)."); }
        }

        private static void Report(List<Sticks.Device> sticks, StickProfile p, Action<string> say)
        {
            if (sticks.Count == 0) { say?.Invoke("Joystick → keys is on, but Preflight sees no stick, throttle, rudder or button box to map (if HidHide hides it, allow Preflight in HidHide)."); return; }
            int used = p.Binds.Count(b => sticks.Any(s => string.Equals(b.Device, "any", StringComparison.OrdinalIgnoreCase) || string.Equals(b.Device, s.Kind, StringComparison.OrdinalIgnoreCase)));
            say?.Invoke($"Joystick → keys on: {string.Join(", ", sticks.Select(s => s.Name))} ({used} of {p.Binds.Count} bindings), only while the game is in front. Key map: {FileFor(p.Game)}");
        }
    }

    // ============================================================ reading sticks (WinMM: any DirectInput/HID game controller)

    internal static class Sticks
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct JOYCAPS
        {
            public ushort wMid, wPid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public uint wXmin, wXmax, wYmin, wYmax, wZmin, wZmax, wNumButtons, wPeriodMin, wPeriodMax, wRmin, wRmax, wUmin, wUmax, wVmin, wVmax, wCaps, wMaxAxes, wNumAxes, wMaxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szRegKey;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szOEMVxD;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOYINFOEX { public uint dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2; }

        [DllImport("winmm.dll")] private static extern uint joyGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint joyGetDevCapsW(UIntPtr id, out JOYCAPS caps, uint size);
        [DllImport("winmm.dll")] private static extern uint joyGetPosEx(uint id, ref JOYINFOEX info);

        private const uint JOY_RETURNALL = 0xFF, JOY_RETURNPOVCTS = 0x200, JOYCAPS_HASPOV = 0x10;

        public sealed class Device
        {
            public uint Id; public string Name, Kind; public JOYCAPS Caps;
            public StickInput Read()
            {
                var j = new JOYINFOEX { dwSize = (uint)Marshal.SizeOf(typeof(JOYINFOEX)), dwFlags = JOY_RETURNALL | JOY_RETURNPOVCTS };
                if (joyGetPosEx(Id, ref j) != 0) return null;
                double N(uint v, uint min, uint max) => max <= min ? 0 : Math.Max(-1, Math.Min(1, (v - (double)min) / (max - min) * 2 - 1));
                return new StickInput
                {
                    Name = Name, Kind = Kind, Buttons = j.dwButtons,
                    Axes = new[] { N(j.dwXpos, Caps.wXmin, Caps.wXmax), N(j.dwYpos, Caps.wYmin, Caps.wYmax), N(j.dwZpos, Caps.wZmin, Caps.wZmax),
                                   N(j.dwRpos, Caps.wRmin, Caps.wRmax), N(j.dwUpos, Caps.wUmin, Caps.wUmax), N(j.dwVpos, Caps.wVmin, Caps.wVmax) },
                    Pov = (Caps.wCaps & JOYCAPS_HASPOV) != 0 && j.dwPOV <= 35999 ? (int)j.dwPOV : -1,
                };
            }
        }

        /// <summary>How many game controllers answer right now (cheap: tells when something was plugged in or out).</summary>
        public static int ConnectedCount()
        {
            int count = 0;
            uint n = Math.Min(joyGetNumDevs(), 16);
            for (uint id = 0; id < n; id++)
            {
                var probe = new JOYINFOEX { dwSize = (uint)Marshal.SizeOf(typeof(JOYINFOEX)), dwFlags = JOY_RETURNALL };
                if (joyGetPosEx(id, ref probe) == 0) count++;
            }
            return count;
        }

        /// <summary>Connected sticks, throttles, rudders and button boxes (never wheels or gamepads: games read those themselves).</summary>
        public static List<Device> Find(string skip)
        {
            var list = new List<Device>();
            List<Controller> hid;
            try { hid = HidHide.Controllers(); } catch { hid = new List<Controller>(); }
            uint n = Math.Min(joyGetNumDevs(), 16);
            for (uint id = 0; id < n; id++)
            {
                if (joyGetDevCapsW((UIntPtr)id, out var caps, (uint)Marshal.SizeOf(typeof(JOYCAPS))) != 0) continue;
                var probe = new JOYINFOEX { dwSize = (uint)Marshal.SizeOf(typeof(JOYINFOEX)), dwFlags = JOY_RETURNALL };
                if (joyGetPosEx(id, ref probe) != 0) continue;   // not connected
                var vidPid = $"VID_{caps.wMid:X4}&PID_{caps.wPid:X4}";
                var name = hid.FirstOrDefault(c => string.Equals(c.VidPid, vidPid, StringComparison.OrdinalIgnoreCase))?.Name ?? caps.szPname;
                string kind;
                switch (Devices.Classify(vidPid, name))
                {
                    case PadKind.FlightStick: kind = "stick"; break;
                    case PadKind.Throttle: kind = "throttle"; break;
                    case PadKind.Rudder: kind = "rudder"; break;
                    case PadKind.FarmStick: case PadKind.ButtonBox: kind = "panel"; break;
                    default: continue;
                }
                if (!string.IsNullOrEmpty(skip) && Regex.IsMatch(name ?? "", skip, RegexOptions.IgnoreCase)) continue;
                list.Add(new Device { Id = id, Name = name, Kind = kind, Caps = caps });
            }
            return list;
        }
    }

    // ============================================================ sending keys and mouse (SendInput, scan codes)

    internal static class Output
    {
        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] private struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1, KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8,
                           MOUSEEVENTF_MOVE = 1, MOUSEEVENTF_WHEEL = 0x800;

        public static bool InFront(int pid)
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint p);
            return p == pid;
        }

        public static void Send(List<StickEngine.KeyEvent> keys, int dx, int dy, int wheel)
        {
            var list = new List<INPUT>();
            foreach (var k in keys)
            {
                var (scan, ext) = Scan(k.Key);
                if (scan == 0) continue;
                list.Add(new INPUT { type = INPUT_KEYBOARD, u = new UNION { ki = new KEYBDINPUT { wScan = scan, dwFlags = KEYEVENTF_SCANCODE | (ext ? KEYEVENTF_EXTENDEDKEY : 0) | (k.Down ? 0 : KEYEVENTF_KEYUP) } } });
            }
            if (dx != 0 || dy != 0) list.Add(new INPUT { type = INPUT_MOUSE, u = new UNION { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE } } });
            if (wheel != 0) list.Add(new INPUT { type = INPUT_MOUSE, u = new UNION { mi = new MOUSEINPUT { mouseData = unchecked((uint)(wheel * 120)), dwFlags = MOUSEEVENTF_WHEEL } } });
            if (list.Count > 0) SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        private static readonly Dictionary<string, (ushort, bool)> Cache = new Dictionary<string, (ushort, bool)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Scan code of a key name (games read scan codes), and whether it is an extended key. 0 = unknown name.</summary>
        public static (ushort scan, bool ext) Scan(string name)
        {
            if (name == null) return (0, false);
            lock (Cache) if (Cache.TryGetValue(name, out var hit)) return hit;
            int vk = VirtualKey(name.Trim());
            (ushort, bool) r = vk == 0 ? ((ushort)0, false)
                : ((ushort)MapVirtualKey((uint)vk, 0), new[] { 0xA3, 0xA5, 0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x6F, 0x90 }.Contains(vk));
            lock (Cache) Cache[name] = r;
            return r;
        }

        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Shift"] = "LeftShift", ["LShift"] = "LeftShift", ["RShift"] = "RightShift", ["Ctrl"] = "LeftCtrl", ["LCtrl"] = "LeftCtrl", ["RCtrl"] = "RightCtrl",
            ["Alt"] = "LeftAlt", ["LAlt"] = "LeftAlt", ["RAlt"] = "RightAlt", ["Esc"] = "Escape", ["Backspace"] = "Back", ["PgUp"] = "PageUp", ["PgDn"] = "PageDown",
            ["Del"] = "Delete", ["Ins"] = "Insert", ["Caps"] = "CapsLock", ["Comma"] = "OemComma", ["Period"] = "OemPeriod", ["Minus"] = "OemMinus", ["Plus"] = "OemPlus",
            ["Tilde"] = "OemTilde", ["Backquote"] = "OemTilde", ["Semicolon"] = "OemSemicolon", ["Quote"] = "OemQuotes", ["Slash"] = "OemQuestion", ["Backslash"] = "OemPipe",
            ["LBracket"] = "OemOpenBrackets", ["RBracket"] = "OemCloseBrackets",
        };

        private static int VirtualKey(string name)
        {
            if (Aliases.TryGetValue(name, out var real)) name = real;
            if (name.Length == 1 && char.IsDigit(name[0])) name = "D" + name;
            if (Regex.IsMatch(name, @"^Num\d$", RegexOptions.IgnoreCase)) name = "NumPad" + name.Substring(3);
            return Enum.TryParse(name, true, out System.Windows.Input.Key k) && k != System.Windows.Input.Key.None
                ? System.Windows.Input.KeyInterop.VirtualKeyFromKey(k) : 0;
        }
    }
}
