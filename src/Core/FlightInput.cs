using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Preflight.Core
{
    /// <summary>SDL2 joystick input, as used by SB2 HOTAS. No virtual driver and no in-game module.</summary>
    internal static class FlightInput
    {
        private static readonly object Gate = new object();
        private static IntPtr _module;
        private static bool _ready;
        private const string Dll = "SDL2.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_InitSubSystem(uint flags);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_SetHint([MarshalAs(UnmanagedType.LPStr)] string name, [MarshalAs(UnmanagedType.LPStr)] string value);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickEventState(int state);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_NumJoysticks();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickNameForIndex(int index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern ushort SDL_JoystickGetDeviceVendor(int index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern ushort SDL_JoystickGetDeviceProduct(int index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickOpen(int index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void SDL_JoystickClose(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickName(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickGetSerial(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickPath(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern ushort SDL_JoystickGetVendor(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern ushort SDL_JoystickGetProduct(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickNumAxes(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickNumButtons(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickNumHats(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte SDL_JoystickGetButton(IntPtr joystick, int button);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte SDL_JoystickGetHat(IntPtr joystick, int hat);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickGetAttached(IntPtr joystick);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern short SDL_JoystickGetAxis(IntPtr joystick, int axis);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void SDL_JoystickUpdate();
        private static string Str(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            int n = 0; while (n < 8192 && Marshal.ReadByte(ptr, n) != 0) n++;
            var bytes = new byte[n]; Marshal.Copy(ptr, bytes, 0, n); return Encoding.UTF8.GetString(bytes);
        }
        private static void Ready()
        {
            if (_ready) return;
            var folder = Paths.Ensure(Path.Combine(Paths.Tools, "rudder-input", "SDL2-2.32.10"));
            foreach (var name in new[] { "SDL2.dll", "README-SDL.txt" })
            {
                using (var stream = typeof(FlightInput).Assembly.GetManifestResourceStream(name))
                using (var memory = new MemoryStream())
                {
                    if (stream == null) throw new IOException("Bundled controller library missing: " + name);
                    stream.CopyTo(memory); var bytes = memory.ToArray(); var file = Path.Combine(folder, name);
                    if (!File.Exists(file) || !File.ReadAllBytes(file).SequenceEqual(bytes))
                    {
                        var temp = file + ".tmp-" + Guid.NewGuid().ToString("N");
                        File.WriteAllBytes(temp, bytes);
                        if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
                    }
                }
            }
            if (_module == IntPtr.Zero) _module = Native.LoadLibraryW(Path.Combine(folder, Dll));
            if (_module == IntPtr.Zero) throw new IOException("Could not load the bundled x64 controller library.");
            SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            // SDL's own thread takes the raw input and device messages. Without it they go to a hidden window on whichever thread
            // called this first, a pool thread that never reads its messages: each stick report then holds a window-manager handle
            // (an X-56 sends about a thousand a second), and after ~10 s the process is out of handles and Windows refuses it timers
            // and windows (2026-12-13, SnowRunner with Joystick → keys).
            SDL_SetHint("SDL_JOYSTICK_THREAD", "1");
            if (SDL_InitSubSystem(0x200) != 0) throw new IOException("Could not initialise controller input.");
            SDL_JoystickEventState(0); // Explicit polling, no window/event loop is needed.
            _ready = true;
        }
        internal sealed class Device : IDisposable
        {
            internal IntPtr Handle;
            public string Name, Kind, Key;
            public int AxisCount, ButtonCount, HatCount;
            public bool HasAxis(int axis) => axis >= 0 && axis < AxisCount;
            public bool Attached { get { lock (Gate) return Handle != IntPtr.Zero && SDL_JoystickGetAttached(Handle) != 0; } }
            public StickInput Read()
            {
                lock (Gate)
                {
                    if (Handle == IntPtr.Zero || SDL_JoystickGetAttached(Handle) == 0) return null;
                    SDL_JoystickUpdate(); var values = new double[AxisCount];
                    for (int i = 0; i < values.Length; i++) { short raw = SDL_JoystickGetAxis(Handle, i); values[i] = raw < 0 ? raw / 32768.0 : raw / 32767.0; }
                    uint buttons = 0;
                    for (int i = 0; i < Math.Min(32, ButtonCount); i++) if (SDL_JoystickGetButton(Handle, i) != 0) buttons |= 1u << i;
                    int hat = HatCount > 0 ? SDL_JoystickGetHat(Handle, 0) : 0;
                    return new StickInput { Name = Name, Kind = Kind, Axes = values, Buttons = buttons, Pov = HatAngle(hat) };
                }
            }
            public void Dispose() { lock (Gate) { if (Handle != IntPtr.Zero) { SDL_JoystickClose(Handle); Handle = IntPtr.Zero; } } }
        }
        internal static int HatAngle(int hat)
        {
            switch (hat) { case 1: return 0; case 3: return 4500; case 2: return 9000; case 6: return 13500;
                case 4: return 18000; case 12: return 22500; case 8: return 27000; case 9: return 31500; default: return -1; }
        }

        internal static bool Eligible(PadKind kind, bool includePanels, bool excludeRudder) =>
            kind == PadKind.FlightStick || kind == PadKind.Throttle || (kind == PadKind.Rudder && !excludeRudder)
            || (includePanels && (kind == PadKind.FarmStick || kind == PadKind.ButtonBox));

        public static List<Device> Find(bool includePanels = false, string onlyName = null, bool excludeRudder = false)
        {
            lock (Gate)
            {
                Ready(); SDL_JoystickUpdate(); var list = new List<Device>();
                try
                {
                    for (int i = 0; i < SDL_NumJoysticks(); i++)
                    {
                        // Filter metadata BEFORE opening/acquiring a device. A crane never needs pedals or a wheel.
                        var candidateName = Str(SDL_JoystickNameForIndex(i));
                        var candidateKind = Devices.Classify($"VID_{SDL_JoystickGetDeviceVendor(i):X4}&PID_{SDL_JoystickGetDeviceProduct(i):X4}", candidateName);
                        if (!Eligible(candidateKind, includePanels, excludeRudder)
                            || (!string.IsNullOrEmpty(onlyName) && !string.Equals(candidateName, onlyName, StringComparison.OrdinalIgnoreCase))) continue;
                        var handle = SDL_JoystickOpen(i); if (handle == IntPtr.Zero) continue;
                        var device = new Device { Handle = handle };
                        try
                        {
                            device.Name = Str(SDL_JoystickName(handle));
                            ushort vendor = SDL_JoystickGetVendor(handle), product = SDL_JoystickGetProduct(handle);
                            switch (Devices.Classify($"VID_{vendor:X4}&PID_{product:X4}", device.Name))
                            {
                                case PadKind.Rudder: device.Kind = "rudder"; break;
                                case PadKind.FlightStick: device.Kind = "stick"; break;
                                case PadKind.Throttle: device.Kind = "throttle"; break;
                                case PadKind.FarmStick: case PadKind.ButtonBox:
                                    if (includePanels) { device.Kind = "panel"; break; }
                                    device.Dispose(); continue;
                                default: device.Dispose(); continue;
                            }
                            device.AxisCount = Math.Min(32, Math.Max(0, SDL_JoystickNumAxes(handle)));
                            device.ButtonCount = Math.Max(0, SDL_JoystickNumButtons(handle));
                            device.HatCount = Math.Max(0, SDL_JoystickNumHats(handle));
                            if (device.AxisCount == 0 && (!includePanels || device.ButtonCount == 0)) { device.Dispose(); continue; }
                            var serial = Str(SDL_JoystickGetSerial(handle)); var path = Str(SDL_JoystickPath(handle));
                            device.Key = $"sdl2|{vendor:X4}:{product:X4}|{device.Name}|" + (serial.Length > 0 ? serial : path);
                            list.Add(device);
                        }
                        catch { device.Dispose(); throw; }
                    }
                    return list;
                }
                catch { foreach (var device in list) device.Dispose(); throw; }
            }
        }
    }
}
