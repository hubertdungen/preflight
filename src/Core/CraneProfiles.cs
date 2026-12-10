using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Preflight.Core
{
    public static class CraneProfiles
    {
        public static bool Offered(string game) => game == "snowrunner" || game == "roadcraft";
        public static StickProfile Create(string game)
        {
            if (!Offered(game)) throw new ArgumentException("No crane preset for this game.");
            var profile = new StickProfile
            {
                Game = game, Mode = "crane", ArmButton = "button 12", DeviceKind = "stick",
                Skip = game == "roadcraft" ? "farm ?stick|simtask" : "side ?panel|heavy equipment",
                About = "Optional crane keyboard mapping. Choose one joystick. Starts paused; enter crane control in the game and use the arm button. Alt-Tab or device loss pauses it again. Verify keys against your game settings. Digital keys, not native analogue FarmStick emulation."
            };
            void Bind(string input, string key, string note) => profile.Binds.Add(new StickBind { Device = "stick", Input = input, Key = key, Note = note, Threshold = 0.45 });
            Bind("x-", "A", "Rotate / move left"); Bind("x+", "D", "Rotate / move right");
            Bind("y-", "W", "Extend / move forward"); Bind("y+", "S", "Retract / move back");
            Bind("pov up", "R", "Raise boom"); Bind("pov down", "F", "Lower boom");
            Bind("r-", "Q", "Rotate load / secondary left"); Bind("r+", "E", "Rotate load / secondary right");
            Bind("button 1", game == "snowrunner" ? "C" : "T", "Pull crane winch");
            Bind("button 2", game == "snowrunner" ? "V" : "G", "Release crane winch");
            return profile;
        }

        public static bool ValidInput(string input) => Regex.IsMatch(input ?? "", @"^(?:[xyzruv][+-]|pov (?:up|down|left|right)|button (?:[1-9]|[12][0-9]|3[0-2]))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Setup suggestions only: never add physical bindings to a saved/running profile automatically.
        public static List<StickBind> SetupActions(StickProfile profile)
        {
            var actions = new List<StickBind>(profile.Binds);
            if (profile.Game != "snowrunner") return actions;
            void Offer(string note, string key)
            {
                if (!actions.Any(b => b.Note == note)) actions.Add(new StickBind { Note = note, Key = key, Input = null, Device = profile.DeviceKind });
            }
            // Confirmed by the user's logging-crane HUD, not assumed universal defaults.
            Offer("Anchor / stabilisers", "5");
            Offer("Grab / release claw", "Space");
            Offer("Exit crane mode", "Escape");
            Offer("Hide / show crane controls", "H");
            return actions;
        }

        public static string ActionLabel(string note) => note == "Pull crane winch" ? "Cable winch: pull (if fitted)"
            : note == "Release crane winch" ? "Cable winch: release (if fitted)" : note;

        public static string Validate(StickProfile profile)
        {
            if (profile == null || !Offered(profile.Game) || !profile.CraneMode) return "Choose a crane profile for this game.";
            if (profile.DeviceKind != "stick" && profile.DeviceKind != "throttle" && profile.DeviceKind != "panel") return "Choose a joystick, throttle or panel.";
            if (string.IsNullOrWhiteSpace(profile.DeviceName)) return "Choose one connected joystick.";
            if (!ValidInput(profile.ArmButton) || !profile.ArmButton.StartsWith("button ", StringComparison.OrdinalIgnoreCase)) return "Choose an arm/pause button between 1 and 32.";
            if (profile.Binds == null || profile.Binds.Count == 0) return "Keep at least one crane action.";
            if (profile.Binds.Any(b => b == null || !ValidInput(b.Input) || b.Mouse != null || string.IsNullOrWhiteSpace(b.Key)
                || double.IsNaN(b.Threshold) || double.IsInfinity(b.Threshold) || b.Threshold < 0.2 || b.Threshold > 0.95 || b.Device != profile.DeviceKind)) return "Check the input, key and activation threshold of each action.";
            if (profile.Binds.Any(b => string.Equals(b.Input, profile.ArmButton, StringComparison.OrdinalIgnoreCase))) return "Use an arm/pause button that is not also mapped to a crane action.";
            if (profile.Binds.GroupBy(b => b.Input, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) return "Map each physical input to one action.";
            return null;
        }

        public static string Save(StickProfile profile)
        {
            var error = Validate(profile); if (error != null) throw new InvalidOperationException(error);
            var file = StickKeys.FileFor(profile.Game);
            string backup = null;
            if (File.Exists(file))
            {
                backup = file + ".before-crane-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                File.Copy(file, backup, false);
            }
            Json.WriteFile(file, profile);
            return backup;
        }
    }
}
