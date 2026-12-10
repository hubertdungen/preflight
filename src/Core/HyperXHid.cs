using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Preflight.Core
{
    public sealed class HyperXStatus
    {
        public bool CloudIIIConnected, OtherHyperXConnected, SoftwareDetected;
        public bool DeviceScanSucceeded;
        public int Level => CloudIIIConnected ? 3 : OtherHyperXConnected ? 2 : SoftwareDetected ? 1 : 0;
        public bool Relevant => Level > 0;
        public string Notice => CloudIIIConnected
            ? "HyperX Cloud III USB detected. A local SnowRunner hang was traced to this headset's HID product-name query; the user reported improvement with its USB unplugged. Not every unit is affected. If you see slow startup or freezes, test without its USB connection with the game closed first. See Known issues for the native device-refresh option."
            : OtherHyperXConnected
                ? "HyperX device detected. A HID enumeration freeze was identified with Cloud III; this does not establish a fault in your model. If SnowRunner freezes, compare a launch without the suspected USB device. See Known issues."
                : SoftwareDetected
                    ? "HyperX/NGENUITY software detected. Software presence alone does not establish the Cloud III HID issue, a connected headset or a software fault. If SnowRunner freezes, check connected USB/HID devices and see Known issues."
                    : "";
    }

    /// <summary>Reads cached PnP/registration metadata only. Never opens HID handles or asks devices for strings.</summary>
    public static class HyperXHid
    {
        public const string IssueTitle = "HyperX / USB HID: very slow startup or game stops responding";
        public const string PatchNotes = "https://community.focus-entmt.com/focus-entertainment/snowrunner/blogs/414-patch-notes-42-season-18";
        internal sealed class InventoryDevice { public string Id, Name; }
        private static bool Contains(string text, string value) => (text ?? "").IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        private static bool SoftwareName(string name) => Contains(name, "HyperX") || Contains(name, "NGENUITY");
        private static readonly Regex CloudIII = new Regex(@"(?:^|[\\#])VID_03F0&PID_089D(?:[&\\#]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static HyperXStatus Classify(IEnumerable<InventoryDevice> devices, IEnumerable<string> software, bool deviceScanSucceeded)
        {
            var all = (devices ?? Enumerable.Empty<InventoryDevice>()).Where(d => d != null).ToList();
            return new HyperXStatus
            {
                CloudIIIConnected = all.Any(d => CloudIII.IsMatch(d.Id ?? "")),
                OtherHyperXConnected = all.Any(d => Contains(d.Name, "HyperX")),
                SoftwareDetected = (software ?? Enumerable.Empty<string>()).Any(SoftwareName),
                DeviceScanSucceeded = deviceScanSucceeded
            };
        }

        public static HyperXStatus Scan()
        {
            var devices = new List<InventoryDevice>();
            bool deviceScanSucceeded = false;
            try
            {
                using (var query = new ManagementObjectSearcher("SELECT Name,PNPDeviceID FROM Win32_PnPEntity WHERE Present=True"))
                {
                    query.Options.Timeout = TimeSpan.FromSeconds(4);
                    using (var rows = query.Get())
                        foreach (ManagementObject row in rows)
                            using (row)
                            {
                                var id = row["PNPDeviceID"] as string;
                                var name = row["Name"] as string;
                                if (CloudIII.IsMatch(id ?? "") || Contains(name, "HyperX"))
                                    devices.Add(new InventoryDevice { Id = id, Name = name });
                            }
                }
                deviceScanSucceeded = true;
            }
            catch (Exception ex) { Log.Warn("HyperX passive device check unavailable: " + ex.Message); }

            var software = new List<string>();
            try { software.AddRange(GameCatalog.UninstallEntries().Where(e => SoftwareName(e.Name)).Select(e => e.Name)); }
            catch (Exception ex) { Log.Warn("HyperX software registration check unavailable: " + ex.Message); }
            // Store apps need not have an Uninstall entry. Inspect registrations, without activating an app.
            foreach (var path in new[]
            {
                @"Software\Classes\ActivatableClasses\Package",
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
            })
                try { using (var key = Registry.CurrentUser.OpenSubKey(path)) if (key != null) software.AddRange(key.GetSubKeyNames().Where(SoftwareName)); }
                catch { }
            try
            {
                foreach (var process in Process.GetProcesses())
                    using (process)
                        try { if (SoftwareName(process.ProcessName)) software.Add(process.ProcessName); } catch { }
            }
            catch (Exception ex) { Log.Warn("HyperX process-name check unavailable: " + ex.Message); }
            return Classify(devices, software, deviceScanSucceeded);
        }
    }
}
