using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Preflight.Core
{
    public sealed class Controller
    {
        public string VidPid, Name;
        public List<string> InstanceIds = new List<string>();
        public bool Flight;     // stick/throttle/pedals maker (hidden by default); gamepads are not
        public override string ToString() => $"{Name} ({VidPid})";
    }

    /// <summary>
    /// HidHide (Nefarius) hides controllers from games so only chosen apps see them. Only needed when a game
    /// misreads a HOTAS. Changing it needs administrator rights: Windows asks (UAC) for each change.
    /// </summary>
    public static class HidHide
    {
        public const string Download = "https://github.com/nefarius/HidHide/releases";

        public static string Cli => Find("HidHideCLI.exe");
        public static string Client => Find("HidHideClient.exe");
        public static bool Installed => Cli != null;

        private static string Find(string exe)
        {
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
            {
                if (string.IsNullOrEmpty(pf)) continue;
                var root = Path.Combine(pf, "Nefarius Software Solutions");
                if (!Directory.Exists(root)) continue;
                try
                {
                    var hit = Directory.EnumerateFiles(root, exe, SearchOption.AllDirectories)
                        .OrderByDescending(p => p.IndexOf(@"\x64\", StringComparison.OrdinalIgnoreCase) >= 0).FirstOrDefault();
                    if (hit != null) return hit;
                }
                catch { }
            }
            return null;
        }

        /// <summary>true = hiding is on, false = off, null = unknown (not installed or not readable).</summary>
        public static bool? Active
        {
            get
            {
                try
                {
                    var v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\HidHide\Parameters", "Active", null);
                    if (v is int i) return i != 0;
                }
                catch { }
                return null;
            }
        }

        // Makers of sticks, throttles and pedals (hidden by default). Gamepads are never preselected.
        private static readonly HashSet<string> FlightVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "0738", "06A3", "044F", "231D", "3344", "4098", "068E", "16D0", "1DD2", "0483", "03EB", "10F5", "346E" };

        public static List<Controller> Controllers()
        {
            var names = JoystickNames();
            var map = new Dictionary<string, Controller>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT DeviceID, Name, Present FROM Win32_PnPEntity WHERE PNPClass = 'HIDClass'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        var id = o["DeviceID"] as string ?? "";
                        if (o["Present"] is bool present && !present) continue;
                        var m = Regex.Match(id, @"^HID\\(VID_([0-9A-F]{4})&PID_([0-9A-F]{4}))", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        var key = m.Groups[1].Value.ToUpperInvariant();
                        bool joystick = names.ContainsKey(key) || Regex.IsMatch(o["Name"] as string ?? "", "game controller|controlador de jogo|jeu|Gamecontroller|joystick|xinput", RegexOptions.IgnoreCase);
                        if (!joystick) continue;
                        if (!map.TryGetValue(key, out var c))
                        {
                            var name = names.TryGetValue(key, out var n) ? n : (o["Name"] as string ?? key);
                            // Racing wheels and pedals are never preselected for hiding, even from makers that also build flight gear (MOZA, Thrustmaster).
                            c = new Controller { VidPid = key, Name = name, Flight = FlightVendors.Contains(m.Groups[2].Value) && !Wheels.IsRacing(key, name) };
                            map[key] = c;
                        }
                        c.InstanceIds.Add(id);
                    }
            }
            catch (Exception ex) { Log.Warn($"Could not list controllers: {ex.Message}"); }
            return map.Values.OrderByDescending(c => c.Flight).ThenBy(c => c.Name).ToList();
        }

        /// <summary>Names Windows' game controller panel uses (VID_xxxx&amp;PID_xxxx -> OEMName).</summary>
        private static Dictionary<string, string> JoystickNames()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (var k = hive.OpenSubKey(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM"))
                        if (k != null)
                            foreach (var sub in k.GetSubKeyNames())
                                using (var s = k.OpenSubKey(sub))
                                {
                                    var n = s?.GetValue("OEMName") as string;
                                    if (!string.IsNullOrWhiteSpace(n) && !d.ContainsKey(sub)) d[sub.ToUpperInvariant()] = n.Trim();
                                }
                }
                catch { }
            }
            return d;
        }

        /// <summary>Hides the controllers from games; the listed apps (e.g. the SB2 HOTAS bridge) still see them.</summary>
        public static bool Hide(IEnumerable<Controller> controllers, IEnumerable<string> allowedApps) =>
            RunElevated(allowedApps.Where(File.Exists).Select(a => $"--app-reg \"{a}\"")
                .Concat(controllers.SelectMany(c => c.InstanceIds).Select(i => $"--dev-hide \"{i}\""))
                .Concat(new[] { "--cloak-on" }));

        public static bool ShowAll() => RunElevated(new[] { "--cloak-off" });

        /// <summary>Downloads the latest HidHide from GitHub and opens its installer (it adds a driver, so it keeps its own wizard).</summary>
        public static async Task Install(Action<string> status, CancellationToken ct)
        {
            status("Looking up the latest HidHide release on GitHub…");
            var rel = await Tools.LatestFor("nefarius/HidHide", @"^HidHide_[\d.]+_x64\.exe$", ct, allowPrerelease: false).ConfigureAwait(false);
            var file = Path.Combine(Paths.Downloads, rel.AssetName);
            await Tools.DownloadToFile(rel, file, status, ct).ConfigureAwait(false);
            status("Opening the HidHide installer. It adds a driver, so Windows may ask to restart afterwards.");
            await Installers.RunElevated(file, "", ct).ConfigureAwait(false);
            try { File.Delete(file); } catch { }
            status(Installed ? "HidHide installed." : "The HidHide installer closed without installing.");
        }

        private static bool RunElevated(IEnumerable<string> cliArgs)
        {
            var cli = Cli ?? throw new InvalidOperationException("HidHide is not installed.");
            var script = new StringBuilder("$ErrorActionPreference='Continue'\r\n");
            foreach (var a in cliArgs) script.AppendLine($"& '{cli.Replace("'", "''")}' {a}");
            var file = Path.Combine(Path.GetTempPath(), $"preflight-hidhide-{Guid.NewGuid():N}.ps1");
            File.WriteAllText(file, script.ToString(), new UTF8Encoding(true));
            try
            {
                var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{file}\"")
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                p?.WaitForExit(60000);
                return p != null && p.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception) { Log.Warn("HidHide change cancelled at the Windows prompt."); return false; }
            finally { try { File.Delete(file); } catch { } }
        }
    }
}
