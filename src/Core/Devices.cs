using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    public enum PadKind { Xbox, PlayStation, Nintendo, Gamepad, Wheel, Pedals, Shifter, Handbrake, FlightStick, Throttle, Rudder, FarmStick, ButtonBox, Other }

    /// <summary>Groups a game's controller support is described by.</summary>
    public enum PadGroup { Gamepad, PlayStation, Wheel, Flight, Panel }

    /// <summary>How a game works with a kind of controller.</summary>
    public enum Compat { Native, Preflight, SteamInput, Partial, None, Unknown }

    public sealed class PadSupport
    {
        public Compat How;
        public string Note;
        public PadSupport(Compat how, string note) { How = how; Note = note; }

        public string Label
        {
            get
            {
                switch (How)
                {
                    case Compat.Native: return "supported by the game";
                    case Compat.Preflight: return "works through Preflight";
                    case Compat.SteamInput: return "works through Steam Input";
                    case Compat.Partial: return "partly supported";
                    case Compat.None: return "not used by this game";
                    default: return "support not confirmed yet";
                }
            }
        }
    }

    /// <summary>A controller connected right now (from the HID list, plus Xbox pads that only XInput reports).</summary>
    public sealed class Device
    {
        public string Name, VidPid;
        public PadKind Kind;
        public bool FromXInput;
        public Controller Hid;

        public PadGroup Group
        {
            get
            {
                switch (Kind)
                {
                    case PadKind.PlayStation: return PadGroup.PlayStation;
                    case PadKind.Wheel: case PadKind.Pedals: case PadKind.Shifter: case PadKind.Handbrake: return PadGroup.Wheel;
                    case PadKind.FlightStick: case PadKind.Throttle: case PadKind.Rudder: return PadGroup.Flight;
                    case PadKind.FarmStick: case PadKind.ButtonBox: return PadGroup.Panel;
                    default: return PadGroup.Gamepad;
                }
            }
        }

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case PadKind.Xbox: return "Xbox controller";
                    case PadKind.PlayStation: return "PlayStation controller";
                    case PadKind.Nintendo: return "Nintendo controller";
                    case PadKind.Gamepad: return "gamepad";
                    case PadKind.Wheel: return "steering wheel";
                    case PadKind.Pedals: return "pedals";
                    case PadKind.Shifter: return "shifter";
                    case PadKind.Handbrake: return "handbrake";
                    case PadKind.FlightStick: return "flight stick";
                    case PadKind.Throttle: return "throttle";
                    case PadKind.Rudder: return "rudder pedals";
                    case PadKind.FarmStick: return "side controller";
                    case PadKind.ButtonBox: return "button box";
                    default: return "game controller";
                }
            }
        }

        public override string ToString() => $"{Name} ({KindLabel})";
    }

    public static class Devices
    {
        // ---------- XInput (Xbox pads, including wireless ones that never appear as HID) ----------

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_CAPABILITIES
        {
            public byte Type, SubType; public ushort Flags;
            public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
            public ushort wLeftMotorSpeed, wRightMotorSpeed;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetCapabilities")] private static extern int Caps14(int index, int flags, out XINPUT_CAPABILITIES caps);
        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetCapabilities")] private static extern int Caps910(int index, int flags, out XINPUT_CAPABILITIES caps);

        /// <summary>XInput subtypes of the connected slots (1 gamepad, 2 wheel, 3 arcade stick, 4 flight stick…).</summary>
        public static List<int> XInputSlots()
        {
            var list = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                int r; XINPUT_CAPABILITIES c;
                try { r = Caps14(i, 0, out c); }
                catch (DllNotFoundException) { try { r = Caps910(i, 0, out c); } catch { return list; } }
                catch { return list; }
                if (r == 0) list.Add(c.SubType);
            }
            return list;
        }

        // ---------- classification ----------

        private static readonly HashSet<string> FlightVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "231D", "3344", "4098", "068E", "06A3", "16D0", "1DD2", "03EB", "10F5" };
        private static readonly HashSet<string> PadVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "2DC8", "24C6", "0E6F", "1532", "20D6", "0079", "2563", "11C0" };

        private static string Vid(string vidPid) => vidPid?.Length >= 8 ? vidPid.Substring(4, 4).ToUpperInvariant() : "";
        private static string Pid(string vidPid) => vidPid?.Length >= 17 ? vidPid.Substring(13, 4).ToUpperInvariant() : "";

        public static PadKind Classify(string vidPid, string name, IEnumerable<string> instanceIds = null)
        {
            name = name ?? "";
            string vid = Vid(vidPid), pid = Pid(vidPid);
            bool Is(string pattern) => Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase);

            if (Is(@"farm ?stick|simtask|side ?panel")) return PadKind.FarmStick;
            if (Is(@"button ?box|buttonbox|\bSBB\b")) return PadKind.ButtonBox;
            if (Wheels.IsRacing(vidPid, name))
            {
                if (Is(@"handbrake|\bHBP\b")) return PadKind.Handbrake;
                if (Is(@"pedal|SR-P|CRP")) return PadKind.Pedals;
                if (Is(@"shifter|TH8|TSS|\bHGP\b")) return PadKind.Shifter;
                return PadKind.Wheel;
            }
            if (Is(@"rudder|crosswind|TFRP|T-Rudder|TPR\b")) return PadKind.Rudder;
            if (Is(@"throttle|TWCS|\bTQS\b|quadrant|TCA Q")) return PadKind.Throttle;
            if (Is(@"stick|HOTAS|T\.?16000|T\.?Flight|X52|X56|Gladiator|Warthog|Hornet|Orion|VKB|Virpil|Winwing|AB9|Alpha Flight") || FlightVendors.Contains(vid) || vid == "044F" || vid == "346E")
                return PadKind.FlightStick;
            if (vid == "054C") return PadKind.PlayStation;
            if (vid == "057E") return PadKind.Nintendo;
            if (vid == "045E" || Is("xbox|xinput") || (instanceIds?.Any(i => i.IndexOf("IG_", StringComparison.OrdinalIgnoreCase) >= 0) ?? false)) return PadKind.Xbox;
            if (vid == "046D" && (pid == "C216" || pid == "C21D" || pid == "C21F" || pid == "C218" || pid == "C219")) return PadKind.Gamepad;
            if (PadVendors.Contains(vid) || vid == "0F0D" || Is(@"gamepad|game ?pad|controller|8bitdo|powera|\bpdp\b")) return PadKind.Gamepad;
            return PadKind.Other;
        }

        private static string NiceName(PadKind kind, string vidPid, string name)
        {
            string pid = Pid(vidPid);
            if (kind == PadKind.PlayStation)
                return pid == "0CE6" ? "DualSense" : pid == "0DF2" ? "DualSense Edge" : pid == "05C4" || pid == "09CC" ? "DualShock 4" : "PlayStation controller";
            if (kind == PadKind.Nintendo) return pid == "2009" ? "Switch Pro Controller" : "Nintendo controller";
            if (kind == PadKind.Xbox && (string.IsNullOrWhiteSpace(name) || Regex.IsMatch(name, @"^(VID_|HID|XINPUT)", RegexOptions.IgnoreCase))) return "Xbox controller";
            if (Regex.IsMatch(name ?? "", @"^VID_", RegexOptions.IgnoreCase)) return "Game controller";
            return name.Trim();
        }

        /// <summary>Every controller connected now, each once.</summary>
        public static List<Device> Now(List<Controller> hid)
        {
            var list = new List<Device>();
            foreach (var c in hid ?? new List<Controller>())
            {
                var kind = Classify(c.VidPid, c.Name, c.InstanceIds);
                list.Add(new Device { Name = NiceName(kind, c.VidPid, c.Name), VidPid = c.VidPid, Kind = kind, Hid = c });
            }
            // Xbox pads on the wireless adapter or Bluetooth may only be visible through XInput.
            var slots = XInputSlots();
            int hidXbox = list.Count(d => d.Kind == PadKind.Xbox);
            int extra = Math.Max(0, slots.Count(s => s == 1 || s == 0) - hidXbox);
            for (int i = 0; i < extra; i++) list.Add(new Device { Name = "Xbox controller", Kind = PadKind.Xbox, FromXInput = true });
            return list;
        }
    }
}
