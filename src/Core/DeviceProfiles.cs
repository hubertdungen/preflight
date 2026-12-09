using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    public sealed class DeviceProfileBinding
    {
        public bool Enabled { get; set; } // Missing/old settings remain off.
        public string Provider { get; set; } = "moza";
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public string PresetName { get; set; }
        public string PresetFile { get; set; }
        public string PresetHash { get; set; }
        public bool IsFallback { get; set; }
        public string SoftwareExe { get; set; }
        public bool StartSoftware { get; set; }
        public override string ToString() => (Enabled ? "On · " : "Off · ") + (DeviceName ?? "Choose a controller") + " · " + (PresetName ?? "Choose a preset");
    }
    public sealed class DevicePreset
    {
        public string Name, File, Model, Hash;
        public bool Official;
        public int GameId;
        public int? TorqueLimit;
        public override string ToString() => Name + (Official ? " · factory" : " · saved");
    }
    // Providers describe existing profiles and software. Only a documented,
    // separately hardware-verified adapter may later claim full-preset loading.
    public interface IDeviceProfileProvider
    {
        string Id { get; }
        string Name { get; }
        string FindSoftware();
        IEnumerable<DevicePreset> Presets();
        bool CanApplyCompletePreset { get; }
    }
    public sealed class MozaProfileProvider : IDeviceProfileProvider
    {
        public string Id => "moza";
        public string Name => "MOZA Pit House";
        public bool CanApplyCompletePreset => false;
        public static string PresetFolder => Path.Combine(Paths.Documents, "MOZA Pit House", "Presets", "Motor");
        public string FindSoftware()
        {
            var known = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MOZA Pit House", "bin", "MOZA Pit House.exe");
            return File.Exists(known) ? known : Wheels.Software(WheelBrand.Moza)?.Exe;
        }
        public IEnumerable<DevicePreset> Presets()
        {
            if (!Directory.Exists(PresetFolder)) return new DevicePreset[0];
            return Directory.EnumerateFiles(PresetFolder, "*.mzpreset").Select(DeviceProfiles.ReadMozaPreset).Where(p => p != null).OrderByDescending(p => p.Official).ThenBy(p => p.Name).ToList();
        }
    }
    public sealed class ManualProfileProvider : IDeviceProfileProvider
    {
        public string Id => "other";
        public string Name => "Other controller software";
        public bool CanApplyCompletePreset => false;
        public string FindSoftware() => null;
        public IEnumerable<DevicePreset> Presets() => new DevicePreset[0];
    }
    public static class DeviceProfiles
    {
        public static readonly IDeviceProfileProvider[] Providers = { new MozaProfileProvider(), new ManualProfileProvider() };
        public static IDeviceProfileProvider Provider(string id) => Providers.FirstOrDefault(p => p.Id == id) ?? Providers[1];
        public static List<DeviceProfileBinding> ForGame(GameDef g)
        {
            var map = Settings.Current.DeviceProfiles;
            return g != null && map != null && map.TryGetValue(g.Id, out var profiles) && profiles != null ? profiles.Where(p => p != null).ToList() : new List<DeviceProfileBinding>();
        }
        public static bool Enabled(GameDef g) => ForGame(g).Any(p => p.Enabled);
        public static bool ValidId(string id) => Regex.IsMatch(id ?? "", @"^VID_[0-9A-F]{4}&PID_[0-9A-F]{4}$", RegexOptions.IgnoreCase);
        public static bool Connected(DeviceProfileBinding p, IEnumerable<Controller> devices) => ValidId(p.DeviceId) && devices.Any(d => string.Equals(d.VidPid, p.DeviceId, StringComparison.OrdinalIgnoreCase));
        public static List<Controller> CurrentControllers()
        {
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var query = new ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode=0 AND Present=TRUE"))
                using (var rows = query.Get()) foreach (ManagementObject row in rows)
                {
                    var m = Regex.Match(row["PNPDeviceID"] as string ?? "", @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
                    if (m.Success) present.Add("VID_" + m.Groups[1].Value + "&PID_" + m.Groups[2].Value);
                }
                return HidHide.Controllers().Where(c => present.Contains(c.VidPid)).ToList();
            }
            catch { return new List<Controller>(); } // Unknown presence cannot confirm a profile target.
        }
        public static DevicePreset ReadMozaPreset(string file)
        {
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 8 * 1024 * 1024) return null;
                using (var z = ZipFile.OpenRead(file))
                {
                    var e = z.GetEntry("preset.json"); if (e == null || e.Length > 512 * 1024) return null;
                    string text;
                    using (var r = new StreamReader(e.Open())) { var b = new char[512 * 1024 + 1]; int count = 0, n; while (count < b.Length && (n = r.Read(b, count, b.Length - count)) > 0) count += n; if (count >= b.Length) return null; text = new string(b, 0, count); }
                    var row = Json.Parse(text) as Dictionary<string, object>; if (row == null) return null;
                    string Get(string k) => row.TryGetValue(k, out var v) ? Convert.ToString(v) : null;
                    var name = Get("name");
                    row.TryGetValue("devices", out var rawModels);
                    var model = rawModels is object[] models ? string.Join("/", models.Select(Convert.ToString)) : Convert.ToString(rawModels);
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || string.IsNullOrWhiteSpace(model)) return null;
                    int.TryParse(Get("gameId"), out var game);
                    var p = new DevicePreset { Name = name, Model = model, File = Path.GetFullPath(file), Official = Get("isOfficial") == "True", GameId = game, Hash = ForceGain.Hash(file) };
                    if (row.TryGetValue("deviceParams", out var raw) && raw is Dictionary<string, object> values && values.TryGetValue("maximumTorque", out var torque) && int.TryParse(Convert.ToString(torque), out var number)) p.TorqueLimit = number;
                    return p;
                }
            }
            catch { return null; }
        }
        public static string Software(DeviceProfileBinding p) => string.IsNullOrWhiteSpace(p.SoftwareExe) ? Provider(p.Provider).FindSoftware() : p.SoftwareExe;
        public static bool ValidSoftware(string file) => !string.IsNullOrWhiteSpace(file) && Path.IsPathRooted(file) && string.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(file);
        public static void OpenSoftware(DeviceProfileBinding p)
        {
            var file = Software(p);
            if (!ValidSoftware(file)) throw new InvalidOperationException("Locate the controller software's .exe first.");
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) }); // No preset argument or undocumented switch.
        }
        public static string Notice(DeviceProfileBinding p, IEnumerable<Controller> devices)
        {
            var expected = string.IsNullOrWhiteSpace(p.PresetName) ? "No preset selected" : "Expected preset: " + p.PresetName;
            var prefix = (p.DeviceName ?? "Controller") + " · " + expected + (p.IsFallback ? " (alternative from another game)" : "") + ". ";
            if (!Connected(p, devices)) return prefix + "Controller not detected. The game will still start.";
            if (string.IsNullOrWhiteSpace(p.PresetName)) return prefix + "Choose an existing preset in Controller profiles. The game will still start.";
            if (!string.IsNullOrWhiteSpace(p.PresetFile))
            {
                if (!File.Exists(p.PresetFile)) return prefix + "Preset file is missing. The game will still start.";
                try
                {
                    if (!string.IsNullOrEmpty(p.PresetHash) && ForceGain.Hash(p.PresetFile) != p.PresetHash) return prefix + "Preset changed since selection; review it in the manufacturer's software.";
                }
                catch { return prefix + "Preset could not be read. The game will still start."; }
            }
            return prefix + "Not confirmed as applied. Check the manufacturer's Auto-Load or select it in its software; Preflight leaves torque limits unchanged.";
        }
        public static string Summary(GameDef g, IEnumerable<Controller> devices) => string.Join("\n", ForGame(g).Where(p => p.Enabled).Select(p => Notice(p, devices)));
        public static void Prepare(GameDef g, Action<string> say)
        {
            var profiles = ForGame(g).Where(p => p.Enabled).ToList(); if (profiles.Count == 0) return;
            List<Controller> devices;
            try { devices = CurrentControllers(); }
            catch { devices = new List<Controller>(); }
            foreach (var p in profiles)
            {
                try
                {
                    var notice = Notice(p, devices); say("Controller profile: " + notice);
                    if (p.StartSoftware && Connected(p, devices))
                    {
                        try
                        {
                            var exe = Software(p);
                            if (!ValidSoftware(exe)) throw new InvalidOperationException("Controller software could not be located.");
                            if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length == 0) OpenSoftware(p);
                            say("Controller software is running; complete-preset application is not verified.");
                        }
                        catch (Exception ex) { say("Controller software could not open: " + ex.Message + " The game will still start."); }
                    }
                }
                catch (Exception ex) { say("Controller profile unavailable: " + ex.Message + " The game will still start."); }
            }
        }
    }
}
