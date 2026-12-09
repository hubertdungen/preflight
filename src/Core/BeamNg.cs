using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    public static class BeamNg
    {
        public const string TripleGuide = "https://documentation.beamng.com/tutorials/triple_monitor/";
        public static string UserFolder(string iniFile)
        {
            var root = Path.GetDirectoryName(Path.GetFullPath(iniFile));
            var fallback = Path.Combine(root, "BeamNG.drive", "current");
            try
            {
                if (!File.Exists(iniFile)) return fallback;
                var match = Regex.Match(File.ReadAllText(iniFile), @"(?im)^[ \t]*userFolder[ \t]*=[ \t]*([^\r\n]*)");
                var value = match.Success ? match.Groups[1].Value.Trim().Trim('"') : "";
                return value.Length == 0 ? fallback : Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(root, value));
            }
            catch { return fallback; }
        }
        public static string UserDirectory => UserFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamNG", "BeamNG.drive.ini"));
        public static List<string> ControlFiles()
        {
            var files = new List<string>(); var root = UserDirectory;
            try
            {
                var maps = Path.Combine(root, "settings", "inputmaps");
                if (Directory.Exists(maps)) files.AddRange(Directory.GetFiles(maps, "*.json"));
                var vehicles = Path.Combine(root, "vehicles");
                if (Directory.Exists(vehicles)) files.AddRange(Directory.EnumerateFiles(vehicles, "*.json", SearchOption.AllDirectories).Where(p => p.IndexOf(Path.DirectorySeparatorChar + "inputmaps" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            catch (Exception ex) { Log.Warn("BeamNG control files: " + ex.Message); }
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static WheelGuide WheelGuide() => new WheelGuide
        {
            Source = "https://documentation.beamng.com/support/hardware/",
            SettingsFiles = ControlFiles,
            Fit = w => new WheelFit
            {
                Official = w.Brand == WheelBrand.Moza && w.Model == "R5",
                Status = "Native wheel and force-feedback support; check the game's Hardware view and steering binding.",
                Steps = new List<string>
                {
                    "Options → Controls → Hardware: verify steering and each pedal before binding. Use PC mode for force feedback.",
                    "Bind Steering with the direct filter, then configure the game's Force Feedback tab. Do not add a separate centring effect from Preflight.",
                    "The MOZA R5 (346E:0004) is listed by BeamNG; its bundled bindings may target a different rim. Verify your ES buttons manually.",
                    "Keep the hardware torque limit at your chosen value. Preflight does not set vendor strength or invent input bindings. Save a working setup after testing."
                }
            }
        };
    }
}
