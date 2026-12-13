using System;
using System.Collections.Generic;
using System.IO;

namespace Preflight.Core
{
    /// <summary>User choices, saved in %LOCALAPPDATA%\Preflight\settings.json.</summary>
    public sealed class Settings
    {
        public Dictionary<string, string> GamePaths { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> ToolPaths { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> GameExes { get; set; } = new Dictionary<string, string>();   // program picked with Locate…
        public Dictionary<string, string> CoverArt { get; set; } = new Dictionary<string, string>();   // pictures picked with Change artwork
        public Dictionary<string, string> HeroArt { get; set; } = new Dictionary<string, string>();
        public List<string> ExperimentalOk { get; set; } = new List<string>();                          // games whose experimental mode was confirmed once
        public List<string> FirstStepOk { get; set; } = new List<string>();                             // games whose in-game Triple screen step was read ("don't show again")
        public string LastGame { get; set; }
        public bool CheckUpdates { get; set; } = true;
        public string LastUpdateCheck { get; set; }
        public bool MinimizeWhilePlaying { get; set; } = true;
        public Dictionary<string, bool> HeadTracking { get; set; } = new Dictionary<string, bool>();   // per game; missing = default
        public string Theme { get; set; } = "light";   // light | dark | system
        public bool InstalledOnly { get; set; }        // library filter: All or Installed
        public bool UseContentManager { get; set; }
        public string ContentManagerExe { get; set; }
        public List<string> HiddenNotices { get; set; } = new List<string>();  // known issues (and their banners) the user said not to show again

        public bool IsHidden(string key) => key != null && HiddenNotices != null && HiddenNotices.Contains(key);

        /// <summary>Remembers "don't show again" (the caller saves). Returns true when it was not hidden yet.</summary>
        public bool Hide(string key)
        {
            if (key == null) return false;
            if (HiddenNotices == null) HiddenNotices = new List<string>();
            if (HiddenNotices.Contains(key)) return false;
            HiddenNotices.Add(key);
            return true;
        }

        /// <summary>Shows these again (the caller saves).</summary>
        public void Unhide(IEnumerable<string> keys)
        {
            if (HiddenNotices == null || keys == null) return;
            foreach (var k in new List<string>(keys)) HiddenNotices.Remove(k);
        }

        private static Settings _current;
        public static Settings Current => _current ?? (_current = Json.ReadFile<Settings>(Paths.Settings) ?? new Settings());

        public string GamePath(string id) => GamePaths != null && GamePaths.TryGetValue(id, out var p) && !string.IsNullOrWhiteSpace(p) ? p : null;
        public static string Pick(Dictionary<string, string> d, string id) => d != null && d.TryGetValue(id, out var p) && File.Exists(p) ? p : null;
        public string GameExe(string id) => GameExes != null && GameExes.TryGetValue(id, out var p) && !string.IsNullOrWhiteSpace(p) ? p : null;
        public string ToolPath(string id) => ToolPaths != null && ToolPaths.TryGetValue(id, out var p) && !string.IsNullOrWhiteSpace(p) ? p : null;

        /// <summary>
        /// Head tracking is on by default for games that support it natively (or through the SB2 bridge) once
        /// OpenTrack is installed; mouse-look emulation stays opt-in because it is experimental.
        /// </summary>
        public bool StartsOpenTrack(GameDef g)
        {
            if (g == null || g.Tracking == HeadTrack.None) return false;
            if (HeadTracking != null && HeadTracking.TryGetValue(g.Id, out var on)) return on;
            return g.Tracking != HeadTrack.Mouse && g.Tracking != HeadTrack.CameraMod && OpenTrack.Installed;
        }
        public void SetOpenTrack(string id, bool on)
        {
            if (HeadTracking == null) HeadTracking = new Dictionary<string, bool>();
            HeadTracking[id] = on;
            Save();
        }

        public Dictionary<string, bool> StickKeys { get; set; } = new Dictionary<string, bool>();      // per game; missing = off
        public Dictionary<string, RudderProfile> RudderMix { get; set; } = new Dictionary<string, RudderProfile>();
        public bool StickKeysOn(GameDef g) => g != null && Core.StickKeys.HasProfile(g) && StickKeys != null && StickKeys.TryGetValue(g.Id, out var on) && on;
        public void SetStickKeys(string id, bool on)
        {
            if (StickKeys == null) StickKeys = new Dictionary<string, bool>();
            StickKeys[id] = on;
            Save();
        }

        public Dictionary<string, bool> WheelForce { get; set; } = new Dictionary<string, bool>();     // per game; missing = off
        public Dictionary<string, ForceGainProfile> ForceGain { get; set; } = new Dictionary<string, ForceGainProfile>();
        public Dictionary<string, List<DeviceProfileBinding>> DeviceProfiles { get; set; } = new Dictionary<string, List<DeviceProfileBinding>>();
        public string WheelForceLevel { get; set; } = "Medium";                                         // Light, Medium or Strong
        public bool WheelForceOn(GameDef g) => g != null && Core.WheelForce.Offered(g) && WheelForce != null && WheelForce.TryGetValue(g.Id, out var on) && on;
        public void SetWheelForce(string id, bool on)
        {
            if (WheelForce == null) WheelForce = new Dictionary<string, bool>();
            WheelForce[id] = on;
            Save();
        }

        public void Save()
        {
            try { Json.WriteFile(Paths.Settings, this); }
            catch (Exception ex) { Log.Warn($"Could not save settings: {ex.Message}"); }
        }
    }
}
