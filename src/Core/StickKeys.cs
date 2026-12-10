using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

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
        public string Mode { get; set; }                // crane profiles start paused and never generate mouse look
        public string DeviceName { get; set; }          // exact chosen device, not every stick in the system
        public string DeviceKey { get; set; }           // SDL identity; stable across WinMM index changes
        public string ArmButton { get; set; } = "button 12";
        public string DeviceKind { get; set; } = "stick";
        public bool CraneMode => string.Equals(Mode, "crane", StringComparison.OrdinalIgnoreCase);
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
        private bool _armed, _waitingForNeutral, _armDown, _wasInFront;
        public string CraneState => !_armed ? "paused" : _waitingForNeutral ? "centre the stick" : "armed";

        public StickEngine(StickProfile p) { _p = p; _on = new bool[p.Binds.Count]; _wheelWait = new double[p.Binds.Count]; }

        /// <summary>Keys pressed or released this step, plus the mouse movement and wheel steps to send.</summary>
        public (List<KeyEvent> keys, int dx, int dy, int wheel) Step(IList<StickInput> inputs, double seconds, bool gameInFront)
        {
            var keys = new List<KeyEvent>();
            int wheel = 0;
            if (!string.IsNullOrEmpty(_p.DeviceName)) inputs = inputs.Where(s => string.Equals(s.Name, _p.DeviceName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (!gameInFront || (_p.CraneMode && inputs.Count == 0))
            {
                ReleaseAll(keys); _mx = _my = 0; _armed = _waitingForNeutral = _wasInFront = false;
                return (keys, 0, 0, 0);
            }
            if (_p.CraneMode)
            {
                bool down = Value(new StickBind { Device = _p.DeviceKind, Input = _p.ArmButton }, inputs) > 0.5;
                // A held button on focus return must be released/repressed, not treated as a fresh arm request.
                if (!_wasInFront) { _armDown = down; _wasInFront = true; }
                else if (down && !_armDown)
                {
                    _armed = !_armed; _waitingForNeutral = _armed;
                    ReleaseAll(keys);
                }
                _armDown = down;
                if (!_armed) { ReleaseAll(keys); return (keys, 0, 0, 0); }
                if (_waitingForNeutral)
                {
                    if (_p.Binds.Any(b => Value(b, inputs) > 0.2)) return (keys, 0, 0, 0);
                    _waitingForNeutral = false;
                }
            }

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
            for (int i = 0; i < _wheelWait.Length; i++) _wheelWait[i] = 0;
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
                    int axisIndex = "xyzruv".IndexOf(m.Groups[1].Value[0]);
                    double a = axisIndex < s.Axes.Length ? s.Axes[axisIndex] : 0;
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

        // Existing maps are preserved until the user saves a replacement.
        public static StickProfile Defaults(string gameId) => CraneProfiles.Offered(gameId) ? CraneProfiles.Create(gameId) : null;

        // ---------- running ----------

        private static readonly StickRunCoordinator Runner = new StickRunCoordinator();

        /// <summary>Starts mapping for the game in the background (waits for it to start; stops when it closes).</summary>
        public static void Start(GameDef g, Action<string> say)
        {
            Runner.Start(g.Id, ct => Run(g, say, ct));
        }

        public static Task Stop(string game = null) => Runner.Stop(game);

        private static void Run(GameDef g, Action<string> say, CancellationToken ct)
        {
            var profile = Load(g);
            if (profile == null) return;
            if (CraneProfiles.Offered(g.Id) && (CraneProfiles.Validate(profile) != null || profile.Binds.Any(b => Output.Scan(b.Key).scan == 0)))
            {
                say?.Invoke("Joystick controls need setup: choose Joystick crane controls in Preflight. Your previous map is preserved; no legacy camera/winch input was started.");
                return;
            }
            // wait up to 10 minutes for the game (launchers, updates)
            Process game = null;
            for (int i = 0; i < 600 && game == null; i++)
            {
                ct.ThrowIfCancellationRequested();
                game = g.Processes.SelectMany(Process.GetProcessesByName).FirstOrDefault();
                if (game == null && ct.WaitHandle.WaitOne(1000)) ct.ThrowIfCancellationRequested();
            }
            if (game == null) { Log.Info("Joystick → keys: the game did not start, so nothing was mapped."); return; }

            var engine = new StickEngine(profile);
            var sticks = new List<FlightInput.Device>();
            var clock = Stopwatch.StartNew(); double last = 0, lastScan = 0;
            string craneState = null;
            try
            {
                sticks = CraneDevices(profile);
                Report(sticks, profile, say);
                while (!game.HasExited)
                {
                    if (ct.WaitHandle.WaitOne(8)) break;
                    double now = clock.Elapsed.TotalSeconds;
                    if (now - lastScan > 3)
                    {
                        lastScan = now;
                        if (sticks.Count == 0 || sticks.Any(d => !d.Attached))
                        {
                            foreach (var device in sticks) device.Dispose();
                            sticks = CraneDevices(profile);
                        }
                    }
                    var inputs = sticks.Select(s => s.Read()).Where(s => s != null).ToList();
                    var (keys, dx, dy, wheel) = engine.Step(inputs, Math.Min(0.05, now - last), Output.InFront(game.Id));
                    if (profile.CraneMode && craneState != engine.CraneState)
                    {
                        craneState = engine.CraneState;
                        say?.Invoke("Joystick crane controls: " + craneState + ". Enter crane control in the game; " + profile.ArmButton + " arms/pauses. Pause before menus or rebinding.");
                    }
                    last = now;
                    Output.Send(keys, dx, dy, wheel);
                }
            }
            finally
            {
                Output.Send(engine.ReleaseAll(), 0, 0, 0);
                foreach (var device in sticks) device.Dispose();
                game.Dispose();
                Log.Info($"Joystick → keys stopped ({g.Name}: " + (ct.IsCancellationRequested ? "disabled or cancelled" : "game closed") + "); held keys released.");
            }
        }

        internal static List<FlightInput.Device> CraneDevices(StickProfile profile)
        {
            var devices = FlightInput.Find(true, profile.DeviceName, excludeRudder: true);
            foreach (var d in devices.ToList())
                if (d.Kind == "rudder" || (!string.IsNullOrEmpty(profile.Skip) && Regex.IsMatch(d.Name, profile.Skip, RegexOptions.IgnoreCase))
                    || (!string.IsNullOrEmpty(profile.DeviceKey) ? d.Key != profile.DeviceKey : !string.Equals(d.Name, profile.DeviceName, StringComparison.OrdinalIgnoreCase)))
                { d.Dispose(); devices.Remove(d); }
            return devices;
        }

        private static void Report(List<FlightInput.Device> sticks, StickProfile p, Action<string> say)
        {
            if (!string.IsNullOrEmpty(p.DeviceName)) sticks = sticks.Where(s => string.Equals(s.Name, p.DeviceName, StringComparison.OrdinalIgnoreCase)).ToList();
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
            if (list.Count > 0)
            {
                var accepted = SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
                var error = Marshal.GetLastWin32Error();
                if (accepted != list.Count)
                {
                    lock (SendWarningGate)
                        if ((DateTime.UtcNow - LastSendWarning).TotalSeconds >= 10)
                        {
                            LastSendWarning = DateTime.UtcNow;
                            Log.Warn($"Joystick → keys: Windows accepted {accepted}/{list.Count} input events (error {error}). Check whether game and Preflight have different elevation levels; no automatic retry was made.");
                        }
                }
            }
        }

        private static readonly object SendWarningGate = new object();
        private static DateTime LastSendWarning = DateTime.MinValue;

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
