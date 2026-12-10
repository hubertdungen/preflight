using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Preflight.Core
{
    public enum WheelBrand { Other, Moza, Logitech, Thrustmaster, Fanatec, Simagic, Cammus, Hori }

    /// <summary>A steering wheel (or racing pedals / shifter) Windows sees right now.</summary>
    public sealed class Wheel
    {
        public string Name, VidPid;
        public WheelBrand Brand;
        public bool IsBase => !IsPedals && !IsShifter;
        public bool IsPedals => Regex.IsMatch(Name ?? "", @"pedal|SR-P|CRP|\bHBP\b", RegexOptions.IgnoreCase);
        public bool IsShifter => Regex.IsMatch(Name ?? "", @"shifter|TH8|TSS|\bHGP\b|handbrake", RegexOptions.IgnoreCase);
        /// <summary>The model, e.g. "R3", "G29", "T248", for matching official lists.</summary>
        public string Model
        {
            get
            {
                var m = Regex.Match(Name ?? "", @"\b(R(?:3|5|9|12|16|21)|G(?:29|920|923|27|25)|G PRO|T(?:150|248X?|300|500|128|818|598|GT)|TMX|TX|TS-PC|TS-XW|CSL DD|GT DD PRO|CSL Elite|ClubSport|Podium|Apex|Overdrive)\b", RegexOptions.IgnoreCase);
                return m.Success ? m.Value.ToUpperInvariant() : null;
            }
        }
        public override string ToString() => Name;
    }

    /// <summary>How well one game knows a wheel, and what to do about it.</summary>
    public sealed class WheelFit
    {
        public bool Official;     // on the game maker's supported list
        public string Status;     // one line for the check
        public List<string> Steps = new List<string>();
    }

    /// <summary>Per-game wheel knowledge: the maker's supported list, known problems and the files that hold the wheel setup.</summary>
    public sealed class WheelGuide
    {
        public string Source;                               // where the supported list comes from
        public Func<Wheel, WheelFit> Fit;
        public List<string> Problems = new List<string>();   // known problems and their fixes
        public Func<List<string>> SettingsFiles = () => new List<string>();
        public Func<Wheel, string> Preset;                   // preset Preflight can select in the game's settings (null = none)
        public Action<string> ApplyPreset;                   // writes that preset (game closed, backup made first)
        public bool SeparatePedalsUnsupported;
        public bool ShifterBreaksThrustmaster;
        public bool OtherControllersConfuse;
    }

    public static class Wheels
    {
        // Logitech racing wheels by product id (their names in Windows are often just "Logitech G29 Driving Force Racing Wheel").
        private static readonly HashSet<string> LogitechWheels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "C24F", "C260", "C262", "C266", "C267", "C26D", "C26E", "C268", "C272", "C294", "C298", "C29A", "C29B", "C24E", "CA03" };

        private const string WheelWords = @"wheel|racing|steering|volante|driving force|\bG(29|920|923|27|25)\b|G PRO|\bT(150|248X?|300|500|128|818|598|GT)\b|\bTMX\b|\bTX\b|TS-(PC|XW)|Fanatec|CSL|ClubSport|Podium|Simagic|Cammus|Simucube|MOZA R\d|\bR(3|5|9|12|16|21)\b|pedal|SR-P|CRP|shifter|TH8|handbrake";
        private const string FlightWords = @"rudder|crosswind|T\.?Flight|throttle|stick|HOTAS|joystick|warthog|AB9|MH16|X52|X56|Gladiator|VKB|Virpil|Winwing|TCA";

        /// <summary>True when a controller is racing gear (so HidHide never hides it as a flight control).</summary>
        public static bool IsRacing(string vidPid, string name)
        {
            name = name ?? "";
            if (Regex.IsMatch(name, FlightWords, RegexOptions.IgnoreCase)) return false;
            var vid = vidPid?.Length >= 8 ? vidPid.Substring(4, 4) : "";
            var pid = vidPid?.Length >= 17 ? vidPid.Substring(13, 4) : "";
            if (vid.Equals("046D", StringComparison.OrdinalIgnoreCase) && LogitechWheels.Contains(pid)) return true;
            if (vid.Equals("0EB7", StringComparison.OrdinalIgnoreCase)) return true;    // Fanatec: racing only
            return Regex.IsMatch(name, WheelWords, RegexOptions.IgnoreCase);
        }

        public static List<Wheel> Connected(IEnumerable<Controller> controllers) =>
            controllers.Where(c => IsRacing(c.VidPid, c.Name)).Select(c => new Wheel { Name = c.Name, VidPid = c.VidPid, Brand = BrandOf(c.VidPid, c.Name) }).ToList();

        private static WheelBrand BrandOf(string vidPid, string name)
        {
            var vid = vidPid?.Length >= 8 ? vidPid.Substring(4, 4).ToUpperInvariant() : "";
            switch (vid)
            {
                case "346E": return WheelBrand.Moza;
                case "046D": return WheelBrand.Logitech;
                case "044F": return WheelBrand.Thrustmaster;
                case "0EB7": return WheelBrand.Fanatec;
                case "3416": return WheelBrand.Cammus;
                case "0F0D": return WheelBrand.Hori;
            }
            if (Regex.IsMatch(name ?? "", "simagic", RegexOptions.IgnoreCase)) return WheelBrand.Simagic;
            if (Regex.IsMatch(name ?? "", "moza", RegexOptions.IgnoreCase)) return WheelBrand.Moza;
            return WheelBrand.Other;
        }

        // ---------- the maker's own wheel software ----------

        public sealed class App { public string Name, Exe; }

        /// <summary>Wheel software for a brand, when installed (Pit House, G HUB, Fanatec, Simagic, Cammus).</summary>
        public static App Software(WheelBrand b)
        {
            switch (b)
            {
                case WheelBrand.Moza: return Find("MOZA Pit House", @"Pit ?House", "MOZA Pit House.exe");
                case WheelBrand.Logitech: return Find("Logitech G HUB", @"G HUB", "lghub.exe", @"C:\Program Files\LGHUB\lghub.exe");
                case WheelBrand.Fanatec: return Find("Fanatec app", @"Fanatec", null);
                case WheelBrand.Simagic: return Find("SimPro Manager", @"SimPro|Simagic", null);
                case WheelBrand.Cammus: return Find("Cammus software", @"Cammus", null);
                default: return null;
            }
        }

        private static App Find(string label, string displayName, string exeName, string known = null)
        {
            if (known != null && File.Exists(known)) return new App { Name = label, Exe = known };
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (root == null) continue;
                            foreach (var sub in root.GetSubKeyNames())
                                using (var k = root.OpenSubKey(sub))
                                {
                                    var name = k?.GetValue("DisplayName") as string;
                                    if (name == null || !Regex.IsMatch(name, displayName, RegexOptions.IgnoreCase)) continue;
                                    var dir = k.GetValue("InstallLocation") as string;
                                    if (exeName != null && !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, exeName)))
                                        return new App { Name = label, Exe = Path.Combine(dir, exeName) };
                                    var icon = (k.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim('"');
                                    if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !Regex.IsMatch(Path.GetFileName(icon), "unins", RegexOptions.IgnoreCase))
                                        return new App { Name = label, Exe = icon };
                                }
                        }
                    }
                    catch { }
                }
            return null;
        }

        public static void OpenGameControllers() => Process.Start(new ProcessStartInfo("control.exe", "joy.cpl") { UseShellExecute = true });

        // ---------- backing up the wheel setup ----------

        private static string BackupDir(GameDef g) => Path.Combine(Paths.Root, "wheel-settings", g.Id);
        private static string Manifest(GameDef g) => Path.Combine(BackupDir(g), "files.json");

        public static DateTime? SavedAt(GameDef g) => File.Exists(Manifest(g)) ? File.GetLastWriteTime(Manifest(g)) : (DateTime?)null;

        /// <summary>Copies the game's control settings to Preflight's folder. Returns how many files were saved.</summary>
        public static int Save(GameDef g)
        {
            var files = g.Wheel?.SettingsFiles() ?? g.Controls?.Invoke() ?? new List<string>();
            if (files.Count == 0) throw new InvalidOperationException($"Preflight could not find {g.Name}'s control settings yet. Start the game once, set up your controls, close it, then try again.");
            var dir = BackupDir(g);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var map = new Dictionary<string, string>();
            int i = 0;
            foreach (var f in files)
            {
                var name = $"{i++:00}-{Path.GetFileName(f)}";
                File.Copy(f, Path.Combine(dir, name), true);
                map[name] = f;
            }
            Json.WriteFile(Manifest(g), map);
            Log.Info($"Saved {files.Count} wheel/control settings file(s) for {g.Name}.");
            return files.Count;
        }

        /// <summary>Puts the saved control settings back. The game must be closed. The current files are kept as .before-restore.</summary>
        public static int Restore(GameDef g)
        {
            if (g.IsRunning()) throw new InvalidOperationException($"Close {g.Name} first: it rewrites its settings when it exits.");
            var map = Json.ReadFile<Dictionary<string, string>>(Manifest(g)) ?? throw new InvalidOperationException("No saved wheel setup for this game yet.");
            int n = 0;
            foreach (var kv in map)
            {
                var src = Path.Combine(BackupDir(g), kv.Key);
                if (!File.Exists(src)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(kv.Value));
                if (File.Exists(kv.Value)) File.Copy(kv.Value, kv.Value + ".before-restore", true);
                File.Copy(src, kv.Value, true);
                n++;
            }
            Log.Info($"Restored {n} wheel/control settings file(s) for {g.Name}.");
            return n;
        }

        // ---------- what each game knows ----------

        internal static List<string> Existing(params string[] patterns)
        {
            var list = new List<string>();
            foreach (var p in patterns)
            {
                try
                {
                    var dir = Path.GetDirectoryName(p);
                    var file = Path.GetFileName(p);
                    if (dir.Contains("*"))
                    {
                        var parent = Path.GetDirectoryName(dir);
                        if (!Directory.Exists(parent)) continue;
                        foreach (var d in Directory.GetDirectories(parent, Path.GetFileName(dir)))
                            list.AddRange(Directory.GetFiles(d, file));
                    }
                    else if (Directory.Exists(dir)) list.AddRange(Directory.GetFiles(dir, file));
                }
                catch { }
            }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string SteamRemote(int appId, string file)
        {
            if (!Steam.Installed) return null;
            var acct = Steam.ActiveAccountId();
            return acct == null ? null : Path.Combine(Steam.Root, "userdata", acct, appId.ToString(), "remote", file);
        }

        private static readonly string[] SteamInputSteps =
        {
            "If the wheel does nothing: in Steam, right-click the game › Properties › Controller › Disable Steam Input.",
        };

        public static WheelGuide SnowRunner() => new WheelGuide
        {
            Source = "Saber's supported list",
            SeparatePedalsUnsupported = true,
            ShifterBreaksThrustmaster = true,
            Fit = w =>
            {
                var m = w.Model ?? "";
                bool official =
                    w.Brand == WheelBrand.Logitech && (m == "G29" || m == "G920" || m == "G923") ||
                    w.Brand == WheelBrand.Thrustmaster && (m == "TGT" || m == "T-GT" || m == "T150" || m == "TX" || m == "T300") ||
                    w.Brand == WheelBrand.Fanatec && (m == "CSL ELITE" || m == "PODIUM" || m == "CLUBSPORT") ||
                    w.Brand == WheelBrand.Hori ||
                    w.Brand == WheelBrand.Moza && m == "R5";
                var fit = new WheelFit { Official = official };
                fit.Steps.Add("In SnowRunner: Settings › Game › Steering Mode = Steering wheel (otherwise the wheel acts like a gamepad).");
                switch (w.Brand)
                {
                    case WheelBrand.Moza:
                        fit.Status = official ? "On Saber's list (MOZA R5, PC)." : $"MOZA {m} is not on Saber's list (only the R5 is), but it works as a DirectInput wheel.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset = Custom, Wheel Sensitivity 1.0 (MOZA's own guide).");
                        fit.Steps.Add("In the same screen turn on Invert for throttle, brake and clutch (MOZA's guide), or the truck brakes at rest.");
                        fit.Steps.Add("Plug the MOZA pedals into the wheel base, not into a USB port: SnowRunner does not read separate pedals.");
                        fit.Steps.Add("Pit House: rotation around 360-540°. If force feedback pulls to one side or loops, lower Force Feedback and Spring in the game.");
                        break;
                    case WheelBrand.Logitech:
                        fit.Status = official ? $"Logitech {m} is on Saber's list." : "Logitech wheel: works with the G29/G920 preset.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset = your Logitech model. Avoid Logitech Legacy / Trueforce if centering feels too heavy.");
                        fit.Steps.Add("G HUB: rotation 390° matches the truck's wheel animation (guides for G29/G920).");
                        break;
                    case WheelBrand.Thrustmaster:
                        fit.Status = official ? $"Thrustmaster {m} is on Saber's list." : $"Thrustmaster {m}: not listed, works with the T150 preset (T248, TMX reported working).";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset = your model, or T150 for the T248/T128/TMX.");
                        fit.Steps.Add("Rotation 360° on the wheel (T248 guides). Unplug a TH8A/TSS shifter: with it connected the wheel is not detected.");
                        break;
                    case WheelBrand.Fanatec:
                        fit.Status = official ? "Fanatec wheel on Saber's list." : "Fanatec: CSL Elite, Podium and ClubSport are listed; others work as DirectInput.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, Fanatec preset. CSL users report the steering axis needs Invert.");
                        break;
                    default:
                        fit.Status = official ? "On Saber's list." : "Not on Saber's list; most DirectInput wheels still work.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset = Custom, then bind steering, throttle and brake.");
                        break;
                }
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "Wheel settings sometimes stop saving after a game update: save your setup in Preflight and put it back when that happens.",
                "Separate USB pedals or shifters are not read; connect pedals through the wheel base.",
            },
            SettingsFiles = () =>
            {
                var files = new List<string>();
                var steam = SteamRemote(1465360, "user_settings.cfg");
                if (steam != null && File.Exists(steam)) files.Add(steam);
                files.AddRange(Existing(Path.Combine(Paths.Documents, "My Games", "SnowRunner", "base", "storage", "*", "user_settings*")));
                files.AddRange(Existing(Path.Combine(Paths.Documents, "My Games", "SnowRunner", "base", "storage", "user_settings*")));
                return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            },
            Preset = w => w.Brand == WheelBrand.Moza || w.Brand == WheelBrand.Other || w.Brand == WheelBrand.Simagic || w.Brand == WheelBrand.Cammus ? "Custom"
                        : w.Brand == WheelBrand.Logitech && (w.Model == "G29" || w.Model == "G920") ? "LogitechG920" : null,
            ApplyPreset = preset =>
            {
                // user_settings.cfg is JSON: {"UserSettings":{..., "steeringWheelCurrentPreset":"LogitechG920", ...}}
                var steam = SteamRemote(1465360, "user_settings.cfg");
                var files = new List<string>();
                if (steam != null && File.Exists(steam)) files.Add(steam);
                files.AddRange(Existing(Path.Combine(Paths.Documents, "My Games", "SnowRunner", "base", "storage", "*", "user_settings*")));
                if (files.Count == 0) throw new InvalidOperationException("Start SnowRunner once so it creates its settings, close it, then try again.");
                foreach (var f in files)
                {
                    // The game ends this file with a NUL byte; keep it when writing back.
                    var raw = File.ReadAllText(f);
                    bool endsWithNul = raw.EndsWith("\0", StringComparison.Ordinal);
                    var text = raw.TrimEnd('\0');
                    var re = new Regex("\"steeringWheelCurrentPreset\"\\s*:\\s*\"[^\"]*\"");
                    string updated;
                    if (re.IsMatch(text)) updated = re.Replace(text, $"\"steeringWheelCurrentPreset\":\"{preset}\"", 1);
                    else
                    {
                        var at = text.IndexOf("\"UserSettings\":{", StringComparison.Ordinal);
                        if (at < 0) throw new InvalidOperationException($"{Path.GetFileName(f)} does not look like SnowRunner's settings.");
                        at += "\"UserSettings\":{".Length;
                        updated = text.Insert(at, $"\"steeringWheelCurrentPreset\":\"{preset}\",");
                    }
                    if (updated == text) continue;
                    File.Copy(f, f + ".preflight-backup", true);
                    File.WriteAllText(f, endsWithNul ? updated + "\0" : updated);
                    Log.Info($"SnowRunner wheel preset set to {preset} in {f}.");
                }
            },
        };

        public static WheelGuide RoadCraft() => new WheelGuide
        {
            Source = "Saber's list and patch notes",
            SeparatePedalsUnsupported = true,
            Fit = w =>
            {
                var m = w.Model ?? "";
                bool official =
                    w.Brand == WheelBrand.Logitech && (m == "G29" || m == "G920" || m == "G923") ||
                    w.Brand == WheelBrand.Thrustmaster && (m == "T150" || m == "T248" || m == "T248X") ||
                    w.Brand == WheelBrand.Hori ||
                    w.Brand == WheelBrand.Fanatec && (m == "GT DD PRO" || m == "CSL ELITE") ||
                    w.Brand == WheelBrand.Moza && (m == "R5" || m == "R9");
                var fit = new WheelFit { Official = official };
                switch (w.Brand)
                {
                    case WheelBrand.Moza:
                        fit.Status = official ? $"MOZA {m} is supported since update 5.1 (December 2025)." : $"MOZA {m} is not named yet (R5 and R9 are, since update 5.1). Use the MOZA R5 preset.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset = MOZA R5 (or R9), Paired Pedals Off, Wheel Sensitivity 1.");
                        fit.Steps.Add("Plug the pedals into the wheel base: separate USB pedals are not detected yet.");
                        fit.Steps.Add("Pit House: high rotation (900°) works best, according to RoadCraft wheel guides.");
                        break;
                    case WheelBrand.Logitech:
                        fit.Status = official ? $"Logitech {m} is supported." : "Logitech: use the G29/G920 preset.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset G29/G920, Paired Pedals Off, Wheel Sensitivity 1.");
                        fit.Steps.Add("G HUB: rotation 900°, centering spring Off (the game makes its own).");
                        break;
                    case WheelBrand.Thrustmaster:
                        fit.Status = official ? $"Thrustmaster {m} is supported." : $"Thrustmaster {m}: try the T248 (Xbox) or T150 preset.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, preset T248 (Xbox) or T150, Paired Pedals Off, Wheel Sensitivity 1.");
                        fit.Steps.Add("Thrustmaster panel: rotation 900°.");
                        break;
                    default:
                        fit.Status = official ? "Supported." : "Not named in Saber's list; DirectInput wheels usually work.";
                        fit.Steps.Add("Settings › Steering wheel: Type = DirectInput, the closest preset, Paired Pedals Off, Wheel Sensitivity 1.");
                        break;
                }
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "Update 7.1 fixed swapped gas and brake pedals: update the game if they are reversed.",
                "The truck dead zone cannot be changed in steering-wheel mode.",
            },
            SettingsFiles = () => Existing(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saber", "RoadCraft", "storage", "platform", "config*"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saber", "RoadCraft", "storage", "*", "*settings*")),
        };

        public static WheelGuide Arma3() => new WheelGuide
        {
            Source = "Bohemia has no wheel list",
            OtherControllersConfuse = true,
            Fit = w =>
            {
                var fit = new WheelFit
                {
                    Official = false,
                    Status = $"{w.Name}: works as a generic DirectInput controller. Arma 3 has no real wheel force feedback; Preflight's optional Wheel centring force adds a light spring and damping.",
                };
                fit.Steps.Add("Options › Controls › Controllers: enable the wheel, then Customize › Show, and check the steering reaches ±100.");
                fit.Steps.Add("Bind exactly ONE axis to Car Left and Car Right (analog). Two bound axes shrink the steering lock.");
                fit.Steps.Add("Set the wheel's dead zone to the minimum there: Arma can wait up to 90° before it reacts.");
                fit.Steps.Add("In Steam, untick Generic Gamepad Configuration Support or disable Steam Input for Arma 3.");
                fit.Steps.Add("Avoid x360ce: it puts a DLL in the game folder, which BattlEye can block.");
                return fit;
            },
            Problems =
            {
                "Other controllers (HOTAS, gamepads) can take over the wheel's axes. Hide them from games with HidHide while you drive.",
                "If the wheel disappears after a mission loads, open Controllers and enable it again.",
            },
            SettingsFiles = () => Existing(
                Path.Combine(Paths.Documents, "Arma 3", "*.Arma3Profile"),
                Path.Combine(Paths.Documents, "Arma 3 - Other Profiles", "*", "*.Arma3Profile"))
                .Where(f => !f.EndsWith(".vars.Arma3Profile", StringComparison.OrdinalIgnoreCase)).ToList(),
        };

        /// <summary>Assetto Corsa: any DirectInput wheel with force feedback, set up in the launcher's Controls.</summary>
        public static WheelGuide AssettoCorsa() => new WheelGuide
        {
            Source = "Kunos (any DirectInput wheel)",
            Fit = w =>
            {
                var fit = new WheelFit { Official = true, Status = $"{w.Name}: Assetto Corsa supports any DirectInput wheel with force feedback." };
                fit.Steps.Add("Launcher › Options › Controls: input method Wheel, pick your wheel and calibrate steering, throttle, brake and clutch.");
                fit.Steps.Add("Set the same rotation (degrees) in the wheel software and in Controls (900° is common).");
                fit.Steps.Add("Force feedback strength: the gain in Controls › Force feedback; keep clipping low.");
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "Bindings follow the order Windows lists the devices in (controls.ini): after plugging something into another USB port they can swap. Save wheel setup in Preflight once it works, or let Content Manager fix the order.",
                "With Custom Shaders Patch installed, if force feedback acts up, turn off CSP's wheel extensions (e.g. the Logitech one) first.",
            },
            SettingsFiles = () => Existing(
                Path.Combine(Paths.Documents, "Assetto Corsa", "cfg", "controls.ini"),
                Path.Combine(Paths.Documents, "Assetto Corsa", "cfg", "controllers", "*.ini")),
        };

        // Logitech, Thrustmaster and Fanatec bases are left to the games' own lists (see WheelLists.Candidates).
        private static bool BigThree(Wheel w) => w.Brand == WheelBrand.Logitech || w.Brand == WheelBrand.Thrustmaster || w.Brand == WheelBrand.Fanatec;

        /// <summary>Wreckfest: DirectInput wheels with force feedback, but only bases the game recognises (customWheels.json).</summary>
        public static WheelGuide Wreckfest() => new WheelGuide
        {
            Source = "Bugbear (DirectInput; other bases go in customWheels.json)",
            Fit = w =>
            {
                var fit = new WheelFit
                {
                    Official = BigThree(w),
                    Status = BigThree(w)
                        ? $"{w.Name}: Wreckfest drives it with force feedback."
                        : $"{w.Name}: Wreckfest may not see it as a wheel (no force feedback). Preflight adds it to the game's customWheels.json before every start.",
                };
                fit.Steps.Add("Options › Controls: pick the wheel, then bind steering, throttle, brake, handbrake and gears: a wheel the game didn't know gets no ready-made bindings.");
                fit.Steps.Add("Force feedback: the strength slider in Options › Controls. Direct-drive bases can use the game's direct-drive profile: add \"ffOverride\": \"forcefeedback_dd.vffb\" to the wheel's entry in customWheels.json.");
                fit.Steps.Add("Set the same rotation in the wheel software and the game.");
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "A base the game doesn't know is read as a plain controller with no force feedback (the MOZA R5 reports itself as a \"first person\" device). Preflight lists it in customWheels.json before every start; a Steam file check takes it out again, and Preflight puts it back next time.",
                "Delayed force feedback has been reported on a Thrustmaster T248; the G29 and Driving Force GT are fine.",
            },
        };

        // Wreckfest 2 ships ready-made bindings for these (data\property\romu_input\config.json); everything else is bound by hand.
        private static readonly string[] Wreckfest2Mapped = { "G29", "T80", "T150", "DD Pro", "CSW", "Simucube" };

        /// <summary>Wreckfest 2 (early access): DirectInput wheels with force feedback; bases without a ready-made mapping are bound by hand.</summary>
        public static WheelGuide Wreckfest2() => new WheelGuide
        {
            Source = "Bugbear (DirectInput; early access, settings change between updates)",
            Fit = w =>
            {
                var mapped = Wreckfest2Mapped.Any(m => (w.Name ?? "").IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0);
                var fit = new WheelFit
                {
                    Official = mapped,
                    Status = mapped
                        ? $"{w.Name}: Wreckfest 2 has ready-made bindings for it, with force feedback."
                        : $"{w.Name}: force feedback works, but Wreckfest 2 has no ready-made bindings for it. Bind it by hand once; it ignores a wheel until something is bound.",
                };
                fit.Steps.Add("Settings › Bindings: centre the wheel, select Steering Right and turn right until it takes. Centre it again before Steering Left, then turn left. The game takes the wheel's position when a binding starts as the centre: an off-centre wheel leaves one side dead.");
                fit.Steps.Add("Then bind throttle, brake, clutch, handbrake and gears, and check Settings › Controller › Test steering: 0% straight ahead, -100% and 100% at full lock.");
                fit.Steps.Add("Force feedback: FFB Gain and Main Force, then Dynamic Damping and Low Force Boost to taste. Content Update 5 put the gain back to 50%, so check it after big updates.");
                fit.Steps.Add("Steering Lock, Dead Zone, Saturation and Sensitivity are in the same menu. Set the same rotation in the wheel software and the game.");
                fit.Steps.Add("Bugbear advise 10 Nm or less on the base: the game's crash forces are strong and sudden.");
                if (w.Brand == WheelBrand.Moza) fit.Steps.Add("MOZA: recentre the wheel in Pit House before binding. If steering isn't seen, or axes come out swapped or copied, turn off Steam Cloud for the game, delete controllers.riub in Documents\\My Games\\Wreckfest 2\\<your id>\\savegame, and bind again.");
                fit.Steps.Add("Dashes and motion: telemetry\\config.json in the same folder, \"enabled\": 1 (UDP port 23123). SimHub supports it.");
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "MOZA bases often weren't seen as a steering wheel in 2025 (axes acting like the D-pad, swapped or copied). Content Update 8 fixed devices with more than 32 buttons, which may be the cause; if it still happens, see the MOZA step.",
                "Steering works one way only (can't turn left, or 0% sits off-centre): the steering was bound with the wheel off-centre. Bind it again as in the first step (see Known issues).",
                "Steam Cloud puts controllers.riub back from the cloud: turn it off before deleting the file.",
            },
        };

        /// <summary>DiRT Rally 2.0: Codemasters' list in input\devices\device_defines.xml decides which wheels get force feedback.</summary>
        public static WheelGuide DirtRally2() => new WheelGuide
        {
            Source = "Codemasters (input\\devices\\device_defines.xml)",
            Fit = w =>
            {
                var fit = new WheelFit
                {
                    Official = BigThree(w),
                    Status = BigThree(w)
                        ? $"{w.Name}: check it is on Codemasters' list (Options & Extras › Input)."
                        : $"{w.Name}: not on Codemasters' list, which means no force feedback. Preflight adds it to device_defines.xml before every start.",
                };
                fit.Steps.Add("Options & Extras › Input: pick the wheel and bind steering, throttle, brake, clutch, handbrake and gears (a wheel off the list gets no ready-made bindings).");
                fit.Steps.Add("Advanced Settings: check every device type is right, and set the steering deadzone to 0 if the centre feels dead.");
                fit.Steps.Add("Force feedback: Options & Extras › Input › Vibration & Feedback. Logitech: try Force Feedback Override on Device Driver or Enabled.");
                if (w.Brand == WheelBrand.Moza) fit.Steps.Add("MOZA: Pit House 1.2.0.23 or later can add the wheel to the list too; Preflight's entry uses the same format.");
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "A wheel missing from device_defines.xml gets no force feedback, or only left and right. Preflight adds the base before every start; a Steam file check puts the original back, and Preflight adds it again next time.",
                "Telemetry for dashes and motion: the <udp> line in hardware_settings_config.xml (port 20777 for most tools). Only one program can listen on a port.",
            },
        };

        /// <summary>Euro Truck Simulator 2 / American Truck Simulator: every DirectInput wheel works; set up with the Input Wizard.</summary>
        public static WheelGuide TruckSim(string id) => new WheelGuide
        {
            Source = "SCS (any DirectInput wheel)",
            Fit = w =>
            {
                var fit = new WheelFit { Official = true, Status = $"{w.Name}: SCS games support any DirectInput wheel with force feedback." };
                fit.Steps.Add("Options › Controls › Input Wizard: choose Steering wheel and follow it once.");
                fit.Steps.Add("Use the same rotation in the wheel software and the game (Logitech's guide uses 2520° in both; 900° is common).");
                fit.Steps.Add("Pedals on one combined axis? Set constant c_jcombined 0.000000 in controls.sii (game closed).");
                fit.Steps.Add("If the wheel moves the mouse cursor: Options › Controls › Alternate mouse cursor controller = Ignore (Preflight's Known issues can fix it).");
                if (w.Brand == WheelBrand.Moza)
                {
                    fit.Steps.Add("MOZA dash and stalks: copy ETS2SharedMemoryMapPlugin64.dll into the game's bin\\win_x64\\plugins folder and turn on ETS2/ATS telemetry in Pit House.");
                    fit.Steps.Add("Strength: Pit House's Game Force Feedback Intensity; Maximum Output Torque Limit is the safety ceiling.");
                }
                fit.Steps.AddRange(SteamInputSteps);
                return fit;
            },
            Problems =
            {
                "Force feedback can't be raised above the game's maximum from its files (ffb_lut.sii is capped at 1.0): raise it in the wheel software.",
                "After an update or a device change the wheel may be lost: Restore wheel setup, or rename controls.sii and run the Input Wizard again.",
            },
            SettingsFiles = () =>
            {
                var docs = Path.Combine(Paths.Documents, id == "ats" ? "American Truck Simulator" : "Euro Truck Simulator 2");
                return Existing(Path.Combine(docs, "profiles", "*", "controls.sii"), Path.Combine(docs, "steam_profiles", "*", "controls.sii"),
                                Path.Combine(docs, "global_controls.sii"));
            },
        };
    }
}
