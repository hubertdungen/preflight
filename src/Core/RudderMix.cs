using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    public sealed class RudderProfile
    {
        public bool Enabled { get; set; } // Always opt-in, independently for each game.
        public string MainDevice { get; set; }
        public string FineDevice { get; set; }
        public int MainAxis { get; set; }
        public int FineAxis { get; set; } = 2;
        public bool MainInvert { get; set; }
        public bool FineInvert { get; set; }
        public double MainDeadzone { get; set; } = .03;
        public double FineDeadzone { get; set; } = .08;
        public double MainGain { get; set; } = 1;
        public double FineLimit { get; set; } = .15;
        public double FineRate { get; set; } = .2;
        public double ReturnRate { get; set; } = .3;
        public double FineCurve { get; set; } = 1.5;
        public string Mode { get; set; } = "Add"; // Add | RelativeHold | RelativeReturn
        public uint OutputDevice { get; set; } = 1;
        public uint OutputAxis { get; set; } = 0x33; // vJoy Rx, not the physical stick's X/Y flight axes.

        public string Validate()
        {
            if (string.IsNullOrEmpty(MainDevice) || string.IsNullOrEmpty(FineDevice)) return "Choose both physical devices.";
            if (MainDevice == FineDevice && MainAxis == FineAxis) return "Choose two different physical axes.";
            if (MainAxis < 0 || MainAxis > 31 || FineAxis < 0 || FineAxis > 31) return "Choose an available input axis.";
            if (Mode != "Add" && Mode != "RelativeHold" && Mode != "RelativeReturn") return "Choose a correction mode.";
            if (!Range(MainDeadzone, 0, .5) || !Range(FineDeadzone, 0, .5) || !Range(MainGain, 0, 1.5) ||
                !Range(FineLimit, 0, 1) || !Range(FineRate, .01, 2) || !Range(ReturnRate, .01, 2) || !Range(FineCurve, 1, 3))
                return "A sensitivity setting is outside its supported range.";
            if (OutputDevice < 1 || OutputDevice > 16 || OutputAxis < 0x30 || OutputAxis > 0x35) return "Choose vJoy device 1–16 and axis X–Rz.";
            return null;
        }
        private static bool Range(double v, double lo, double hi) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= lo && v <= hi;
        public RudderProfile Copy() => Json.Read<RudderProfile>(Json.Write(this));
    }

    /// <summary>Two continuous inputs become one bounded analogue axis. No keyboard pulses.</summary>
    public sealed class RudderEngine
    {
        private readonly RudderProfile _p;
        private double _correction;
        private bool _armed;
        public double Main { get; private set; }
        public double Correction => _correction;
        public bool Armed => _armed;
        public RudderEngine(RudderProfile p) { if (p.Validate() != null) throw new ArgumentException(p.Validate()); _p = p.Copy(); }
        public static double Clamp(double x, double limit = 1) => Math.Max(-limit, Math.Min(limit, x));
        public static double Shape(double v, double dz, bool invert, double curve = 1)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            v = Clamp(v) * (invert ? -1 : 1);
            return Math.Abs(v) <= dz ? 0 : Math.Sign(v) * Math.Pow((Math.Abs(v) - dz) / (1 - dz), curve);
        }
        public void Reset() { _correction = Main = 0; _armed = false; }
        public double Step(double main, double fine, double seconds, bool active, bool connected)
        {
            if (!active || !connected || double.IsNaN(main) || double.IsNaN(fine) || double.IsInfinity(main) || double.IsInfinity(fine)) { Reset(); return 0; }
            var a = Shape(main, _p.MainDeadzone, _p.MainInvert);
            var b = Shape(fine, _p.FineDeadzone, _p.FineInvert, _p.FineCurve);
            // After launch, disconnect or Alt-Tab, centre both controls before sending anything.
            if (!_armed) { if (a != 0 || b != 0) return 0; _armed = true; }
            double dt = double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0 : Math.Max(0, Math.Min(.05, seconds));
            Main = Clamp(a * _p.MainGain);
            if (_p.Mode == "Add") _correction = b * _p.FineLimit;
            else
            {
                double requested = b * _p.FineRate * dt;
                // Anti-windup: pushing against a saturated output does not store a hidden correction.
                if (!((Main + _correction >= 1 && requested > 0) || (Main + _correction <= -1 && requested < 0)))
                    _correction = Clamp(_correction + requested, _p.FineLimit);
                if (_p.Mode == "RelativeReturn" && b == 0)
                    _correction -= Math.Sign(_correction) * Math.Min(Math.Abs(_correction), _p.ReturnRate * dt);
            }
            return Clamp(Main + _correction);
        }
    }

    /// <summary>Loads the already installed x64 vJoy SDK. Never downloads or installs a driver.</summary>
    public sealed class VJoyAxis : IDisposable
    {
        public const string ProjectUrl = "https://github.com/jshafer817/vJoy";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int EnabledFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeviceFn(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ReleaseFn(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int AxisFn(uint id, uint axis);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int BoundFn(uint id, uint axis, out int value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetFn(int value, uint id, uint axis);
        private IntPtr _module;
        private uint _id, _axis;
        private int _min, _max;
        private bool _owned;
        private ReleaseFn _release;
        private SetFn _set;
        public static string LibraryPath
        {
            get
            {
                var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                return new[] { Path.Combine(pf, "vJoy", "x64", "vJoyInterface.dll"), Path.Combine(pf, "vJoy", "vJoyInterface.dll"),
                    Path.Combine(pf86, "vJoy", "x64", "vJoyInterface.dll") }.FirstOrDefault(File.Exists);
            }
        }
        private T Fn<T>(string name) where T : class
        {
            var ptr = Native.GetProcAddress(_module, name);
            if (ptr == IntPtr.Zero) throw new InvalidOperationException("Installed vJoy SDK is missing " + name + ".");
            return Marshal.GetDelegateForFunctionPointer(ptr, typeof(T)) as T;
        }
        public VJoyAxis(uint id, uint axis)
        {
            if (id < 1 || id > 16 || axis < 0x30 || axis > 0x35) throw new ArgumentException("Invalid vJoy device or axis.");
            try
            {
                var path = LibraryPath ?? throw new InvalidOperationException("vJoy is not installed. Preview works without it; analogue output needs an existing x64 vJoy installation.");
                _module = Native.LoadLibraryW(path);
                if (_module == IntPtr.Zero) throw new InvalidOperationException("Could not load the installed x64 vJoy SDK.");
                _id = id; _axis = axis;
                _release = Fn<ReleaseFn>("RelinquishVJD"); _set = Fn<SetFn>("SetAxis");
                if (Fn<EnabledFn>("vJoyEnabled")() == 0) throw new InvalidOperationException("The installed vJoy driver is not enabled.");
                // FREE=1. Never attach to a device already owned by another feeder (including this process).
                if (Fn<DeviceFn>("GetVJDStatus")(id) != 1) throw new InvalidOperationException("This vJoy device is missing or in use. Choose a free device in vJoy Configuration.");
                if (Fn<AxisFn>("GetVJDAxisExist")(id, axis) == 0 || Fn<BoundFn>("GetVJDAxisMin")(id, axis, out _min) == 0 ||
                    Fn<BoundFn>("GetVJDAxisMax")(id, axis, out _max) == 0 || _max <= _min) throw new InvalidOperationException("Enable the selected output axis in vJoy Configuration first.");
                if (Fn<DeviceFn>("AcquireVJD")(id) == 0) throw new InvalidOperationException("Could not acquire the vJoy device.");
                _owned = true; Write(0);
            }
            catch { Dispose(); throw; }
        }
        public void Write(double value)
        {
            int raw = (int)Math.Round(_min + (RudderEngine.Clamp(value) + 1) * .5 * ((double)_max - _min));
            if (!_owned || _set(raw, _id, _axis) == 0) throw new InvalidOperationException("vJoy stopped accepting the rudder axis. Output stopped.");
        }
        public void Dispose()
        {
            try { if (_owned) { try { Write(0); } finally { _owned = false; _release(_id); } } }
            finally { if (_module != IntPtr.Zero) { Native.FreeLibrary(_module); _module = IntPtr.Zero; } }
        }
    }

    public static class RudderMix
    {
        private static readonly object Gate = new object();
        private static CancellationTokenSource _stop;
        private static Task _task;
        private static string _game;
        public static bool Offered(GameDef g) => g != null && new[] { "war-thunder", "elite-dangerous", "star-citizen", "x4", "spacebourne-2", "dcs", "arma-3", "msfs-2020", "msfs-2024" }.Contains(g.Id);
        public static RudderProfile Profile(string id)
        {
            var map = Settings.Current.RudderMix;
            return map != null && map.TryGetValue(id, out var p) && p != null ? p.Copy() : new RudderProfile();
        }
        internal static string Key(FlightInput.Device d) => d.Key;
        internal static FlightInput.Device Resolve(IList<FlightInput.Device> devices, string key)
        {
            var matches = devices.Where(d => Key(d) == key).ToList();
            return matches.Count == 1 ? matches[0] : null; // No silent remapping when devices are ambiguous.
        }
        public static string Status { get; private set; } = "Off";
        public static void Stop()
        {
            Task running;
            lock (Gate) { _stop?.Cancel(); running = _task; }
            // Normal shutdown waits for the feeder's finally block to centre and relinquish its axis.
            if (running != null && Task.CurrentId != running.Id) { try { running.Wait(1500); } catch (AggregateException) { } }
        }
        public static void Start(GameDef g, Action<string> say)
        {
            var p = Profile(g.Id);
            if (!Offered(g) || !p.Enabled) return;
            lock (Gate)
            {
                if (_task != null && !_task.IsCompleted)
                {
                    if (_game != g.Id) say?.Invoke("Rudder mix is already running for another game. Stop it first.");
                    return;
                }
                _game = g.Id;
                _stop?.Dispose(); _stop = new CancellationTokenSource(); var ct = _stop.Token;
                _task = Task.Run(() =>
                {
                    try
                    {
                        if (p.Validate() != null) throw new InvalidOperationException(p.Validate());
                        Status = "Waiting for " + g.Name;
                        using (var output = new VJoyAxis(p.OutputDevice, p.OutputAxis))
                        {
                            var timer = Stopwatch.StartNew(); Process game = null;
                            while (game == null && timer.Elapsed.TotalMinutes < 10)
                            {
                                ct.ThrowIfCancellationRequested();
                                game = g.Processes.SelectMany(Process.GetProcessesByName).FirstOrDefault();
                                if (game == null && ct.WaitHandle.WaitOne(500)) ct.ThrowIfCancellationRequested();
                            }
                            if (game == null) return;
                            using (game)
                            {
                                var devices = FlightInput.Find(); var engine = new RudderEngine(p);
                                try
                                {
                                double previous = timer.Elapsed.TotalSeconds, scanned = previous;
                                say?.Invoke("Rudder mix on: centre both inputs, bind only the selected vJoy axis to yaw, and remove both physical yaw bindings. Other stick controls stay native.");
                                while (!game.HasExited)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    double now = timer.Elapsed.TotalSeconds;
                                    if (now - scanned > 2) { foreach (var d in devices) d.Dispose(); devices = FlightInput.Find(); scanned = now; }
                                    var ad = Resolve(devices, p.MainDevice); var bd = Resolve(devices, p.FineDevice);
                                    var a = ad?.Read(); var b = bd?.Read();
                                    var connected = a != null && b != null && ad.HasAxis(p.MainAxis) && bd.HasAxis(p.FineAxis);
                                    bool front = Output.InFront(game.Id);
                                    var value = engine.Step(connected ? a.Axes[p.MainAxis] : 0, connected ? b.Axes[p.FineAxis] : 0, now - previous, front, connected);
                                    output.Write(value); previous = now;
                                    Status = !connected ? "Input missing or ambiguous — output centred" : !front ? "Paused — game is in background" : !engine.Armed ? "Centre both inputs to resume" : "Active — " + g.Name;
                                    if (ct.WaitHandle.WaitOne(8)) ct.ThrowIfCancellationRequested();
                                }
                                }
                                finally { foreach (var d in devices) d.Dispose(); }
                            }
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { Status = "Stopped: " + ex.Message; say?.Invoke(Status); Log.Warn("Rudder mix: " + ex.Message); }
                    finally { if (!Status.StartsWith("Stopped:")) Status = "Off"; }
                });
            }
        }
    }
}
