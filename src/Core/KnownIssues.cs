using System;
using System.Collections.Generic;
using System.Linq;

namespace Preflight.Core
{
    /// <summary>What Preflight does about a known problem.</summary>
    public enum IssueFix
    {
        Fixes,      // Preflight fixes it (automatically or with one button)
        Partial,    // Preflight does part of it; the rest are steps
        Steps,      // Preflight can't change it; these steps fix or avoid it
        NoFix,      // nobody has a fix yet
        Updated,    // fixed by a game or driver update
    }

    /// <summary>What is connected and switched on, so an issue can say "this affects you".</summary>
    public sealed class IssueContext
    {
        public List<Device> Devices = new List<Device>();
        public List<Wheel> Wheels = new List<Wheel>();
        public bool HeadTracking;          // Preflight starts OpenTrack for this game
        public bool OpenTrackInstalled;
        public HyperXStatus HyperX = new HyperXStatus();

        public bool HasWheel => Wheels.Any(w => w.IsBase);
        public bool Brand(WheelBrand b) => Wheels.Any(w => w.IsBase && w.Brand == b);
        public bool Has(PadKind k) => Devices.Any(d => d.Kind == k);
        public bool HasFlight => Devices.Any(d => d.Group == PadGroup.Flight);
        public int FlightCount => Devices.Count(d => d.Group == PadGroup.Flight);
        public bool HasPanel => Devices.Any(d => d.Group == PadGroup.Panel);
        public bool HasPad => Devices.Any(d => d.Group == PadGroup.Gamepad || d.Group == PadGroup.PlayStation);
        public bool HasTracker => HeadTracking || OpenTrackInstalled;
        /// <summary>Names of connected devices that match, for "Affects your …".</summary>
        public string Named(Func<Device, bool> match) => string.Join(", ", Devices.Where(match).Select(d => d.Name).Distinct().Take(2));
    }

    /// <summary>A problem players report with a game, and what Preflight does about it.</summary>
    public sealed class KnownIssue
    {
        public string[] Games;
        /// <summary>Remembered when the player says "don't show again" (a reworded issue shows again).</summary>
        public string Key => "issue:" + string.Join(",", Games) + "|" + Title;
        public string Title;
        public IssueFix Fix;
        public string Who;                 // which setups it affects
        public string State;               // still present? since when? fixed in which update?
        public string Preflight;           // what Preflight does about it (null = nothing)
        public Func<IssueContext, bool> Affects;          // null = anyone who plays the game
        public Func<IssueContext, string> AffectsWhat;    // optional: names the device it affects
        public List<string> Steps = new List<string>();
        public List<KeyValuePair<string, string>> Links = new List<KeyValuePair<string, string>>();
        public string FixKey;              // a fix Preflight can run (see MainWindow.RunIssueFix)
        public string FixLabel;

        public KnownIssue For(Func<IssueContext, bool> affects, Func<IssueContext, string> what = null) { Affects = affects; AffectsWhat = what; return this; }
        public KnownIssue Hits(string who) { Who = who; return this; }
        public KnownIssue Now(string state) { State = state; return this; }
        public KnownIssue Does(string preflight) { Preflight = preflight; return this; }
        public KnownIssue Do(params string[] steps) { Steps.AddRange(steps); return this; }
        public KnownIssue Link(string label, string url) { Links.Add(new KeyValuePair<string, string>(label, url)); return this; }
        public KnownIssue Button(string key, string label) { FixKey = key; FixLabel = label; return this; }

        public string Verdict
        {
            get
            {
                switch (Fix)
                {
                    case IssueFix.Fixes: return "Preflight fixes this";
                    case IssueFix.Partial: return "Preflight fixes part of this";
                    case IssueFix.Steps: return "Fix it in a few steps";
                    case IssueFix.NoFix: return "No fix known yet";
                    default: return "Fixed by an update";
                }
            }
        }
    }

    /// <summary>
    /// Problems players report, game by game, collected from Steam, the game makers' forums and support pages
    /// and wheel makers' guides (Reddit could not be read by the research tools). Sources are linked on each entry;
    /// the full notes are in docs/research.
    /// </summary>
    public static class KnownIssues
    {
        private static KnownIssue I(string games, IssueFix fix, string title) =>
            new KnownIssue { Games = games.Split(','), Fix = fix, Title = title };

        private static string Steam(string app, string thread) => $"https://steamcommunity.com/app/{app}/discussions/{thread}";

        /// <summary>This game's issues: the ones that affect what is connected first, then by how much Preflight can do.</summary>
        public static List<KnownIssue> For(GameDef g, IssueContext c) =>
            All.Where(i => i.Games.Contains(g.Id))
               .OrderBy(i => i.Fix == IssueFix.Updated ? 2 : (i.Affects != null && i.Affects(c)) ? 0 : 1)
               .ThenBy(i => (int)i.Fix)
               .ToList();

        /// <summary>True when the issue is worth showing without "Show all": it affects this setup and isn't fixed already.</summary>
        public static bool Relevant(KnownIssue i, IssueContext c) => i.Fix != IssueFix.Updated && (i.Affects == null || i.Affects(c));

        public static readonly List<KnownIssue> All = new List<KnownIssue>
        {
            // ============================== SnowRunner ==============================
            I("snowrunner", IssueFix.Steps, "Joystick emulation: duplicate actions and flickering input prompts")
                .Hits("A physical joystick read by the game and simultaneously translated to keyboard/mouse")
                .Now("Mixed native and emulated input can alternate prompts. Duplicate actions are a separate problem: one button may reach both an in-game binding and an emulated key. The legacy SnowRunner starter map is camera/winch shortcuts, not a dedicated crane profile.")
                .Does("Preflight's mapper now stops and releases held keys when switched off. Replacements wait for the previous sender to finish. Rejected Windows input events are logged; no automatic input retry or device hiding is performed.")
                .For(c => c.HasFlight || c.HasPanel)
                .Do("Pause/disable joystick emulation before assigning controls in the game. With installed 0.6.0, close the game before switching it off: that version does not stop a sender already running.",
                    "Assign each action through one input route: the physical joystick OR its emulated key. Clear only the conflicting joystick binding; keep the wheel and pedals available.",
                    "Settings → HUD → Force Wheel Input Prompts can stabilize the displayed icons, but does not stop double input or change bindings.",
                    "Crane mode and the gearbox selector need distinct mappings. Activate crane control in the game's function menu; the default camera/winch map does not provide crane-axis control. For keyboard/mouse, the gearbox selector uses the shift modifier plus mouse movement.")
                .Link("MOZA: wheel/mouse interaction", "https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner")
                .Link("SnowRunner: keyboard gearbox selector", "https://community.focus-entmt.com/focus-entertainment/snowrunner/ideas/343-mouse-cursor-re-centering-whenever-player-holds-lshift-to-change-gears"),

            I("snowrunner", IssueFix.Steps, HyperXHid.IssueTitle)
                .Hits("Observed with HyperX Cloud III USB (03F0:089D); other slow HID devices can trigger the same path. HyperX software alone is not proof.")
                .Now("A local dump identified a blocked Cloud III HID name query during DirectInput enumeration. The user reported improvement with the USB headset disconnected; longer driving and the native workaround remain to be validated. Not a blanket defect claim for HyperX products.")
                .Does("Preflight passively checks connected device metadata and HyperX/NGENUITY registrations, then shows a dismissible warning. It does not probe HID strings, disable devices, change drivers or edit the game's options.")
                .For(c => c.HyperX != null && c.HyperX.Relevant, c => c.HyperX.CloudIIIConnected ? "HyperX Cloud III USB" : c.HyperX.OtherHyperXConnected ? "HyperX device (model not confirmed affected)" : "HyperX/NGENUITY software (device not confirmed)")
                .Do("With the game closed, compare one launch without the suspected headset's USB connection. Keep other settings fixed; confirm menu and a stable drive, not only the title screen.",
                    "In Settings → Game, test 'Disable updating the list of used devices' ON. Connect the controls you want before launching. The option reduces device-change scans; initial enumeration may still occur.",
                    "Keep audio devices, drivers, firmware and wheel torque unchanged until the specific device is confirmed. A headset's audio interface and its HID controls are separate.",
                    "Software detection alone is a precaution. It does not prove that NGENUITY, Pit House or any other app caused a hang.")
                .Link("Developer: native device-refresh option", HyperXHid.PatchNotes)
                .Link("Community: matching SnowRunner HID wait", "https://www.reddit.com/r/snowrunner/comments/1xmhck4/pc_fixed_snowrunner_freezes_for_3060_seconds/"),

            I("snowrunner", IssueFix.Steps, "The wheel grabs the mouse cursor (map, winch, truck menus)")
                .Hits("MOZA R3, R5, R9, R12, Logitech G25 to G923, Thrustmaster T300RS and other wheels")
                .Now("Still reported in January 2025; no update has fixed it.")
                .Does("Preflight can't change this: SnowRunner treats tiny wheel and pedal movements as input and snaps the cursor back.")
                .For(c => c.HasWheel, c => c.Named(d => d.Kind == PadKind.Wheel))
                .Do("Take your hands off the wheel while you use the map or the winch menu.",
                    "On the map, press the brake pedal a few times: it gives the mouse back (worked for two players).",
                    "To winch: handbrake on, open the quick menu, right-click, press the throttle, then pick the winch point.",
                    "Bind menu navigation to buttons on the wheel (MOZA's advice), so you rarely need the mouse.",
                    "A small dead zone in the wheel software (Pit House, G HUB) may help; this is suggested, not confirmed.",
                    "Settings › Force Wheel Input Prompts = On only stops the button prompts flickering.")
                .Link("Steam: wheel takes the cursor", Steam("1465360", "0/5260781909051653689"))
                .Link("Steam: mouse stuck in menus", Steam("1465360", "0/3807281445021611552/"))
                .Link("Steam: cursor jumps to the centre", Steam("1465360", "0/595136540368188385/"))
                .Link("MOZA's SnowRunner guide", "https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner"),

            I("snowrunner", IssueFix.Partial, "Wheel settings and bindings are not saved")
                .Hits("All wheels")
                .Now("Since the June 2024 update; still reported in December 2025.")
                .Does("Save wheel setup keeps a copy of your settings; Restore wheel setup puts it back in one click.")
                .For(c => c.HasWheel)
                .Do("Once your wheel works, press Save wheel setup in Preflight. When the game forgets it, press Restore wheel setup (game closed).",
                    "Players' fix (worked for four): copy user_profile.cfg, user_settings.cfg and user_social_data.cfg from Steam's SnowRunner 'remote' folder into Documents\\My Games\\SnowRunner\\base\\storage, renaming .cfg to .dat.",
                    "Or switch the wheel on after the game has started.")
                .Button("save-wheel", "Save wheel setup")
                .Link("Steam: settings not saving", Steam("1465360", "0/4331979689558286381/?ctp=1"))
                .Link("Steam: wheel after launch", Steam("1465360", "0/693120921853127233/")),

            I("snowrunner", IssueFix.Steps, "Force feedback feels weak or lifeless")
                .Hits("Thrustmaster TX/T300 and Logitech G29/G920 at default settings; MOZA wheels")
                .Now("Tuning, not a bug: the game's defaults are mild.")
                .Does("Preflight won't push force feedback past the game's own maximum: that can't be done safely from outside. Strength and its safety ceiling belong in your wheel's software.")
                .For(c => c.HasWheel)
                .Do("Logitech G29/G920: Force Feedback 0.90, Friction Base 0.28, Friction Gain 0.70, Tilt 0.30, Spring 0.30, Collision 1.00. In G HUB: 390°, centering spring off.",
                    "Thrustmaster TX/T300: Type Thrustmaster, preset TX/T300, Force Feedback 0.80, Friction Base 0.40, Friction Gain 1.00. Thrustmaster panel: Overall Strength 75%, Boost off.",
                    "Thrustmaster T248 is the opposite (too heavy): T150 preset, Force Feedback 0.65.",
                    "MOZA: raise Game Force Feedback Intensity in Pit House. Maximum Output Torque Limit is the safety ceiling: keep it at or below 100%.")
                .Link("Logitech G29/G920 settings", "https://www.briankoponen.com/snowrunner-logitech-g29-g920-settings/")
                .Link("Thrustmaster TX/T300 settings", "https://www.briankoponen.com/snowrunner-thrustmaster-tx-t300-settings/")
                .Link("Thrustmaster T248 settings", "https://www.briankoponen.com/snowrunner-thrustmaster-t248-settings/"),

            I("snowrunner", IssueFix.Partial, "MOZA wheel always pulls to the left")
                .Hits("MOZA R5, R9 and direct-drive bases")
                .Now("Reported from 2023 to January 2025; one player fixed it with the steps below.")
                .Does("Set up MOZA picks the Custom preset for you (backup first). Type = DirectInput is one click in the game.")
                .For(c => c.Brand(WheelBrand.Moza))
                .Do("SnowRunner › Settings › Steering wheel: Type = DirectInput, preset = Custom.",
                    "Some players then see gamepad prompts in menus: turn on Force Wheel Input Prompts.")
                .Button("wheel-setup", "Set up the wheel")
                .Link("Steam: MOZA pulls left", Steam("1465360", "0/3785877016601688046"))
                .Link("Steam: MOZA DirectInput + Custom", Steam("1465360", "0/6458775378485827706/")),

            I("snowrunner", IssueFix.NoFix, "MOZA direct-drive base pulls right now and then off-road")
                .Hits("MOZA direct-drive bases")
                .Now("Unresolved since November 2024; firmware updates made no difference.")
                .For(c => c.Brand(WheelBrand.Moza))
                .Do("Nothing reliable yet. Lowering Force Feedback and Spring Gain makes it weaker.")
                .Link("Steam thread", Steam("1465360", "0/4700161643034820811")),

            I("snowrunner", IssueFix.Steps, "'Logitech Legacy' type: stiff, hot wheel with no force feedback")
                .Hits("Logitech G29 and G920")
                .Now("Reported since 2021; switching type fixes it for most players.")
                .For(c => c.Brand(WheelBrand.Logitech))
                .Do("Settings › Steering wheel: Type = DirectInput (not Logitech Legacy), preset G29/G920.")
                .Link("Steam thread", Steam("1465360", "0/4811511685077662218")),

            I("snowrunner", IssueFix.Partial, "Wheel not detected while a Thrustmaster shifter is plugged in")
                .Hits("Thrustmaster wheels with a TH8A or TSS shifter")
                .Now("No fix from Saber.")
                .Does("Preflight spots the shifter and warns you before you start.")
                .For(c => c.Brand(WheelBrand.Thrustmaster) && c.Has(PadKind.Shifter))
                .Do("Unplug the shifter before starting SnowRunner.",
                    "Or map the shifter to keys with AntiMicroX.")
                .Link("Steam: wheel guide thread", Steam("1465360", "0/4811511685060236713")),

            I("snowrunner", IssueFix.Partial, "Pedals or shifter on their own USB cable are ignored")
                .Hits("Thrustmaster TLCM and TS-XW pedals, MOZA pedals on USB")
                .Now("The game reads one wheel device only.")
                .Does("Preflight warns when it sees separate pedals.")
                .For(c => c.HasWheel && c.Has(PadKind.Pedals))
                .Do("Plug the pedals into the wheel base instead of a USB port (MOZA's guide says the same).")
                .Link("MOZA's SnowRunner guide", "https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner")
                .Link("Steam: MOZA R9 pedals", Steam("1465360", "0/4522260857739337649")),

            I("snowrunner,roadcraft", IssueFix.Steps, "Steam Input gets in the way of the wheel or pedals")
                .Hits("Hori Truck Control System, gamepads, some wheels")
                .Now("Turning Steam Input off is the usual fix.")
                .For(c => c.HasWheel || c.HasPad)
                .Do("Steam › right-click the game › Properties › Controller › Disable Steam Input.")
                .Link("Steam: Hori wheel fixed", Steam("1465360", "0/4849904631721344512"))
                .Link("RoadCraft controller fixes", "https://primagames.com/tips/how-to-fix-roadcraft-controller-issues"),

            I("snowrunner", IssueFix.Steps, "Hori Truck Control System: axes swapped, no recentring")
                .Hits("Hori Truck Control System")
                .Now("Reported October–December 2024.")
                .For(c => c.Brand(WheelBrand.Hori))
                .Do("Map it with AntiMicroX and reverse the swapped axes there.")
                .Link("Steam thread", Steam("1465360", "0/4849904631721344512")),

            I("snowrunner", IssueFix.Fixes, "Flight stick, FarmStick or side panel can't be used next to the wheel")
                .Hits("Joysticks, FarmStick, button boxes")
                .Now("SnowRunner has no joystick axes; only the Logitech/Saitek side panel has a preset, and it clashes with some wheels.")
                .Does("Optional joystick crane controls select one device and map crane actions to editable keyboard keys. Starts paused; no camera mouse output. Enter crane mode in the game and use the arm/pause button.")
                .For(c => c.HasFlight || c.HasPanel, c => c.Named(d => d.Group == PadGroup.Flight || d.Group == PadGroup.Panel))
                .Do("Open Joystick crane controls on SnowRunner's page, choose the joystick and match the crane keys. Enable the optional switch, enter crane mode, arm and centre the stick. Pause for menus.",
                    "Or run the crane with a gamepad or the mouse and drive with the wheel.")
                .Link("Steam: G920 + side panel", Steam("1465360", "0/5717866822617386366"))
                .Link("Steam: joysticks", Steam("1465360", "0/3415433928538938428")),

            I("snowrunner", IssueFix.Updated, "Crash after the epilepsy warning with Logitech G HUB")
                .Hits("Logitech wheels with G HUB and DirectInput")
                .Now("Fixed in G HUB 2021.8.792: update G HUB.")
                .For(c => c.Brand(WheelBrand.Logitech))
                .Link("Steam guide", "https://steamcommunity.com/sharedfiles/filedetails/?id=2539982706"),

            // ============================== RoadCraft ==============================
            I("roadcraft", IssueFix.Steps, "The wheel stops responding when the mouse or head tracking moves the camera")
                .Hits("Logitech G920 and other wheels")
                .Now("Still reported in October 2026 (build 7.4).")
                .Does("Preflight's head tracking for RoadCraft moves the mouse, so turn it off while you drive with the wheel.")
                .For(c => c.HasWheel)
                .Do("Drive with the wheel and don't move the camera with the mouse at the same time.",
                    "Switch Preflight's head-tracking switch off for RoadCraft while you use the wheel.")
                .Link("Focus forum: input mixing", "https://community.focus-entmt.com/focus-entertainment/roadcraft/ideas/16712-input-mixing"),

            I("roadcraft", IssueFix.Steps, "Thrustmaster TX, T300 and TMX have no preset of their own")
                .Hits("Thrustmaster TX, T300, TMX")
                .Now("Not in Saber's list.")
                .For(c => c.Brand(WheelBrand.Thrustmaster))
                .Do("Use the T248 (Xbox) preset; the wheel buttons won't match the on-screen prompts.",
                    "Rotation 900° in the Thrustmaster panel.")
                .Link("TX/T300 settings", "https://www.briankoponen.com/roadcraft-thrustmaster-tx-t300-settings/"),

            I("roadcraft", IssueFix.Fixes, "Flight sticks only work through key mappers")
                .Hits("T.16000M and other joysticks")
                .Now("No joystick axes yet; the Thrustmaster FarmStick is supported since update 7.1 (June 2026).")
                .Does("Optional joystick crane controls map one selected controller to digital crane keys. Starts paused and releases on focus/device loss; no analogue FarmStick emulation or mouse camera output.")
                .For(c => c.HasFlight, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Configure Joystick crane controls on RoadCraft's page and match the machine's keys. Enter crane mode, arm and centre the stick. Prefer a supported native FarmStick profile when available.",
                    "A FarmStick works natively after update 7.1.")
                .Link("Steam: T.16000 with JoyToKey", Steam("2104890", "0/600779350028080444"))
                .Link("Patch 7.1 notes", "https://patchbot.io/games/roadcraft/articles/685-patch-71-vehicle-mod-editor"),

            I("roadcraft", IssueFix.NoFix, "Runaway throttle or stuck reverse; input jumps between devices")
                .Hits("Logitech and Thrustmaster wheels")
                .Now("Reported in the February 2025 demo; no confirmed fix.")
                .For(c => c.HasWheel)
                .Do("Switch camera and brake hard (one player), or use G HUB's construction-sim profile (another).")
                .Link("Steam thread", Steam("2104890", "0/598519514348459851")),

            I("roadcraft", IssueFix.Updated, "MOZA wheels not recognised")
                .Hits("MOZA R5, R9")
                .Now("Fixed in update 5.1 (December 2025), which added the R5 and R9.")
                .For(c => c.Brand(WheelBrand.Moza))
                .Link("Update 5.1 news", "https://traxion.gg/delayed-roadcraft-update-adds-moza-steering-wheel-support/"),

            I("roadcraft", IssueFix.Updated, "Gas and brake pedals swapped")
                .Now("Fixed in update 7.1 (June 2026).")
                .Link("Patch 7.1 notes", "https://patchbot.io/games/roadcraft/articles/685-patch-71-vehicle-mod-editor"),

            I("roadcraft", IssueFix.Updated, "G29 locked out; Fanatec preset missing values")
                .Now("Fixed in update 3.0 (August 2025).")
                .Link("Update 3.0 news", "https://traxion.gg/new-roadcraft-update-adds-two-new-trucks-and-steering-wheel-fixes/"),

            I("roadcraft", IssueFix.Updated, "Choosing Custom unbinds everything; axes reset on reload")
                .Now("Fixed in update 2.0 (probably; not re-tested).")
                .Link("Update 2.0 news", "https://traxion.gg/roadcrafts-2-0-update-adds-photo-mode-and-increased-steering-wheel-support/"),

            // ============================== Wreckfest 2 ==============================
            I("wreckfest-2", IssueFix.Fixes, "Triple screen: picture stretched, and menu clicks land in the wrong place")
                .Hits("Triple screen sessions with Preflight up to 0.6.4 (seen here, December 2026).")
                .Now("The game draws the size picked in its own settings (2560x1440 here) and keeps it when its window is made wider, so Windows stretched that picture over three monitors and the mouse no longer matched it.")
                .Does("Preflight spreads the window only once the game really draws the row's width; until then it stays on the centre monitor, where the menu works. It keeps your normal settings.conf aside during the session and keeps what the game saves there for the next Triple screen session, so you pick the size once. It never edits that file: the game checks it and refuses an edited one.")
                .Do("The first time, in the game's settings: pick 7680x1440 (the row's size) and Windowed. The window spreads by itself, and Preflight keeps that choice for Triple screen sessions only.",
                    "Then, in the game's Triple Screen menu: monitor width, bezels and side angle, and HUD on centre monitor only."),
            I("wreckfest-2", IssueFix.Steps, "Steering works one way only (can't turn left, or 0% sits off-centre)")
                .Hits("Wheels the game has no ready-made bindings for: MOZA R3 to R21, Simagic and others. Seen here on a MOZA R5.")
                .Now("Still the case with Content Update 10 (December 2026). The game takes the wheel's position at the moment a binding starts as its centre: if the wheel isn't straight then, one side stays dead or the middle is off.")
                .Does("Preflight can't change the game's bindings (they are kept in a compressed file). The wheel guide for this game lists the same steps.")
                .For(c => c.HasWheel, c => c.Named(d => d.Kind == PadKind.Wheel))
                .Do("Settings › Bindings: pick your wheel. Centre the wheel and let go of it.",
                    "Select Steering Right, then turn the wheel right until the binding takes.",
                    "Centre the wheel again, select Steering Left, then turn left until it takes.",
                    "Check in Settings › Controller › Test steering: 0% with the wheel straight, -100% and 100% at full lock.",
                    "Still wrong: with the game closed and Steam Cloud off for it, delete controllers.riub in Documents\\My Games\\Wreckfest 2\\<your id>\\savegame, then bind again.")
                .Link("Steam guide: wheel setup walkthrough", "https://steamcommunity.com/sharedfiles/filedetails/?id=3767900564")
                .Link("Steam: steering starts off-centre after binding", Steam("1203190", "0/612037735236061346/")),

            // ============================== Euro Truck Simulator 2 / American Truck Simulator ==============================
            I("ets2,ats", IssueFix.Fixes, "Wheel, pedals or stalk move the mouse cursor")
                .Hits("MOZA wheels and stalks, Logitech DFP, Thrustmaster TR150")
                .Now("Still present: the game offers every controller as a mouse device.")
                .Does("Preflight backs up and removes global_controls.sii (game closed); the game makes a clean one.")
                .For(c => c.HasWheel, c => c.Named(d => d.Kind == PadKind.Wheel))
                .Do("In the game: Options › Controls › Alternate mouse cursor controller › Reset, then choose Ignore.",
                    "Or let Preflight back up and remove global_controls.sii.")
                .Button("truck-mouse", "Fix it now")
                .Link("MOZA's ETS2 guide", "https://support.mozaracing.com/en/support/solutions/articles/70000627859-euro-truck-simulator-2")
                .Link("Steam: cursor moves with wheel", Steam("227300", "0/3460470383685222033"))
                .Link("Steam: older thread", Steam("227300", "0/558752449706491264")),

            I("ets2,ats", IssueFix.Partial, "OpenTrack not detected, or head tracking off")
                .Hits("OpenTrack and other webcam trackers")
                .Now("A setting, not a bug.")
                .Does("Preflight starts OpenTrack before the game and turns on the game's TrackIR input (g_trackir) with a backup.")
                .For(c => c.HasTracker)
                .Do("OpenTrack output: freetrack 2.0 Enhanced, interface 'Enable both'.",
                    "Tune curves in OpenTrack, not in the game's TrackIR screen.")
                .Link("Steam: head tracking guide", Steam("227300", "0/632295528254699161"))
                .Link("Eyeware OpenTrack guide", "https://beam.eyeware.tech/support/opentrack/"),

            I("ets2,ats", IssueFix.Steps, "Mouse look broken because head tracking took over")
                .Hits("Tobii, OpenTrack")
                .Now("Still present.")
                .For(c => c.HasTracker)
                .Do("Press the head-tracking toggle key (bind it in Controls), or turn Preflight's head tracking off for this game.")
                .Link("Steam (ATS) thread", Steam("270880", "0/3836549485422923556")),

            I("ets2,ats", IssueFix.Steps, "Force feedback can't go above the in-game maximum")
                .Hits("All wheels")
                .Now("By design: the force feedback curve file (ffb_lut.sii) is capped at 1.0.")
                .Does("Preflight won't amplify it: the safe way is your wheel software, where the torque limit is the ceiling.")
                .For(c => c.HasWheel)
                .Do("Raise strength in Pit House, G HUB, Fanatec or the Thrustmaster panel and watch for clipping.",
                    "Logitech's RS50 guide: 2520° in both driver and game, Filter 3, Dampener 60.")
                .Link("SCS: force feedback LUT", "https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration/Force_feedback_LUT")
                .Link("Logitech RS50 settings", "https://www.logitechg.com/en-eu/discover/learn/ets2-rs50-wheel-settings"),

            I("ets2,ats", IssueFix.Steps, "Wheel stiff and force feedback settings ignored")
                .Hits("Logitech G29, G920")
                .Now("Unclear.")
                .For(c => c.Brand(WheelBrand.Logitech))
                .Do("Options › Controls: move Overall gain off 0.")
                .Link("Steam thread", Steam("227300", "0/1743394605019237840")),

            I("ets2,ats", IssueFix.Steps, "Force feedback goes limp after Alt+Tab")
                .Hits("Fanatec DD1, Simucube 2")
                .Now("Unclear.")
                .Does("Preflight keeps its own window out of the way while you drive.")
                .For(c => c.HasWheel)
                .Do("Don't switch away from the game; put wheel software on a second screen.",
                    "If it happens, turn force feedback off and on in the game.")
                .Link("Simucube forum", "https://community.granitedevices.com/t/truck-sim-question-for-simucube-2-owners-does-alt-tab-mess-up-force-feedback/8250"),

            I("ets2,ats", IssueFix.Partial, "Wheel lost after an update or device change")
                .Hits("Fanatec CSL DD (1.50), Logitech G29")
                .Now("Unclear.")
                .Does("Save wheel setup keeps a copy of your controls so you can put them back.")
                .For(c => c.HasWheel)
                .Do("Rename controls.sii in your profile folder to controls.bak and run the Input Wizard again.",
                    "Reinstall the wheel driver if it still isn't seen.")
                .Button("save-wheel", "Save wheel setup")
                .Link("Steam thread", Steam("227300", "0/1327844097110752412")),

            I("ets2,ats", IssueFix.Steps, "Pedals on one combined axis")
                .Hits("Wheels with pedals in combined mode")
                .Now("A setting, not a bug.")
                .For(c => c.HasWheel)
                .Do("In controls.sii set: constant c_jcombined 0.000000 (game closed, keep a copy).")
                .Link("SCS: advanced input", "https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration"),

            I("ets2,ats", IssueFix.Steps, "Telemetry (MOZA dash, stalks, SimHub) not working")
                .Hits("MOZA, SimHub dashboards")
                .Now("The game asks to allow 'advanced SDK features' on every start; that prompt can't be turned off.")
                .For(c => c.Brand(WheelBrand.Moza))
                .Do("Copy ETS2SharedMemoryMapPlugin64.dll into the game's bin\\win_x64\\plugins folder (create it).",
                    "Turn on ETS2/ATS telemetry on Pit House's home page; run Pit House as administrator if the stalks don't sync.",
                    "Click OK on the SDK prompt when the game starts.")
                .Link("MOZA's ETS2 guide", "https://support.mozaracing.com/en/support/solutions/articles/70000627859-euro-truck-simulator-2")
                .Link("MOZA stalk FAQ", "https://support.mozaracing.com/en/support/solutions/articles/70000669136-multi-function-stalk-faq"),

            I("ets2,ats", IssueFix.Steps, "Triple screens: one monitor only or black sides since 1.50")
                .Hits("Triple monitors without NVIDIA Surround or AMD Eyefinity")
                .Now("Since 1.50 there is no exclusive fullscreen; still reported in 2026.")
                .Do("Make the centre screen the Windows primary display.",
                    "In config.cfg: uset r_mode_width \"7680\", uset r_mode_height \"1440\", uset r_windowed_borderless \"1\", uset r_fullscreen \"0\" (use your total width).",
                    "In the game's console: g_mode 7680 1440 60 0.",
                    "For correct side views use r_multimon_mode 2.")
                .Link("SCS forum recipe", "https://forum.scssoft.com/viewtopic.php?p=2073189")
                .Link("SCS: multi-monitor", "https://modding.scssoft.com/wiki/Documentation/Engine/Multi_monitor_configuration")
                .Link("Steam: 1.50 thread", Steam("227300", "0/4336483289190885216")),

            I("ets2,ats", IssueFix.Steps, "Custom monitor layout (mode 4) lost on restart")
                .Now("By design: console changes need saving.")
                .Do("After multimon changes in the console, run: multimon save.")
                .Link("SCS: multimon command", "https://modding.scssoft.com/wiki/Documentation/Engine/Console/Commands/multimon"),

            // ============================== War Thunder ==============================
            I("war-thunder", IssueFix.Partial, "BattlEye blocks head tracking (NPClient64.dll)")
                .Hits("OpenTrack, HeadTrack, TrackIR")
                .Now("Still reported in September–October 2026; no fix from Gaijin.")
                .Does("Preflight starts OpenTrack before the game, which avoids most cases. It can't whitelist the DLL.")
                .For(c => c.HasTracker)
                .Do("Start OpenTrack before the game (Preflight does this when head tracking is on).",
                    "If BattlEye still blocks it, close the game and start it again.",
                    "Update an old OpenTrack.")
                .Link("Forum: BattlEye and OpenTrack", "https://forum.warthunder.com/t/battleye-may-have-prevented-opentrack-from-running/194910")
                .Link("Forum: BattlEye blocking", "https://forum.warthunder.com/t/issues-with-battleye-blocking-opentrack/357200")
                .Link("Forum: HeadTrack blocked", "https://forum.warthunder.com/t/battleye-anti-cheat-system-blocks-headtrack-23-06/335701"),

            I("war-thunder", IssueFix.Steps, "Head-movement keys stop working in Sim battles while OpenTrack or TrackIR is installed")
                .Hits("PCs with OpenTrack or TrackIR installed, playing without head tracking")
                .Now("Still reported up to May 2026.")
                .For(c => c.OpenTrackInstalled && !c.HeadTracking)
                .Do("Only matters when you play without head tracking.",
                    "Back up the registry key HKCU\\Software\\NaturalPoint and delete it; OpenTrack writes it again when it runs.",
                    "Or uninstall OpenTrack or TrackIR if you no longer use it.")
                .Link("Forum: head movement doesn't work", "https://forum.warthunder.com/t/what-to-do-if-in-the-settings-in-simulator-battles-the-head-movement-up-and-down-left-to-right-does-not-work/211272")
                .Link("Forum: keybinds with OpenTrack", "https://forum.warthunder.com/t/why-do-head-movement-keybinds-not-work-when-opentrack-is-installed/327783"),

            I("war-thunder", IssueFix.Steps, "Bindings scrambled or reset with several flight devices")
                .Hits("Virpil, VKB, WinWing setups with two or more devices")
                .Now("Still reported May–July 2026.")
                .For(c => c.FlightCount >= 2, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Export your controls often and keep the file outside the game folder.",
                    "WinWing: start the game with the devices unplugged, load your controls file, then plug them in.",
                    "Routing through vJoy and HidHide did not help (all buttons became C1).")
                .Link("Forum: Virpil not saving", "https://forum.warthunder.com/t/virpil-3-controller-hotas-setup-controls-not-saving-between-sessions-in-war-thunder/324150")
                .Link("Forum: WinWing resetting", "https://forum.warthunder.com/t/winwing-f-16ex-orion-2-joystick-controls-resetting-every-time-war-thunder-is-launched/61887")
                .Link("Forum: bindings reset", "https://forum.warthunder.com/t/control-bindings-reset-to-default/90869"),

            I("war-thunder", IssueFix.Steps, "Stick shown as gamepad buttons; the 'controller connected' prompt resets bindings")
                .Hits("A gamepad and a stick connected together")
                .Now("Unresolved (2023–2024).")
                .For(c => c.HasPad && c.HasFlight)
                .Do("Unplug the gamepad while you fly with a stick.",
                    "Turn off Gamepad User Interface in the game's options.",
                    "Don't answer the 'controller connected' prompt with Keyboard.",
                    "Steam version: turn Steam Input off for War Thunder.")
                .Link("Forum: stuck in gamepad mode", "https://forum.warthunder.com/t/pc-client-stuck-in-gamepad-mode-showing-all-joystick-inputs-as-gamepad-buttons/10043"),

            I("war-thunder", IssueFix.Steps, "Super-ultrawide or Surround: picture stretched, HUD clipped")
                .Hits("5120×1440 monitors, NVIDIA Surround")
                .Now("Still reported January–February 2026.")
                .Does("Preflight's Triple screen mode sets the window up itself; this is about Surround and very wide monitors.")
                .Do("NVIDIA Control Panel: create a 4318×1440 custom resolution (just under 21:9) and use it in fullscreen-windowed.",
                    "Set the resolution in config.blk in the game folder and make the file read-only so the game can't overwrite it.")
                .Link("Forum: forced stretch", "https://forum.warthunder.com/t/war-thunder-forces-stretched-scaling-in-fullscreen-modes/299272")
                .Link("Forum: config.blk overwritten", "https://forum.warthunder.com/t/changes-in-config-blk-are-overwritten-and-effectively-erased-by-the-game-at-launch/237238"),

            // ============================== X4: Foundations ==============================
            I("x4", IssueFix.Steps, "Throttle or stick hijacks menus: lists jump, cursor wanders")
                .Hits("X52 Pro and other HOTAS")
                .Now("Long-standing (2018–2025).")
                .For(c => c.HasFlight, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Settings › Controls: turn Gamepad mode off.",
                    "Clear the 'emulated mouse' axes and unbind the whole 'Menus – Analog' section.",
                    "Set the dead zone to 5%.")
                .Link("Egosoft forum", "https://forum.egosoft.com/viewtopic.php?p=4930776"),

            I("x4", IssueFix.Steps, "Button boxes, pedals or throttles don't show up")
                .Hits("Devices without both an X and a Y axis")
                .Now("Still present in 7.x (November 2025).")
                .For(c => c.HasPanel || c.Has(PadKind.Rudder) || c.Has(PadKind.Throttle))
                .Do("Virpil: add virtual X and Y axes in VPC Configuration (worked for one player, not another).",
                    "Or merge the devices into one virtual joystick (vJoy and Joystick Gremlin) and hide the originals with HidHide.")
                .Link("Egosoft forum", "https://forum.egosoft.com/viewtopic.php?p=5225511"),

            I("x4", IssueFix.Steps, "Steam Input hides or doubles joysticks")
                .Hits("Joysticks and gamepads")
                .Now("On Egosoft's own known-issues list.")
                .For(c => c.HasFlight || c.HasPad)
                .Do("Steam › right-click X4 › Properties › Controller › Disable Steam Input.")
                .Link("Egosoft known issues", "https://forum.egosoft.com/viewtopic.php?p=4756836"),

            I("x4", IssueFix.Steps, "Head tracking keeps recentring; menus flicker")
                .Hits("OpenTrack (freetrack output), TrackIR")
                .Now("Reported December 2024 to December 2025 (7.50 beta).")
                .For(c => c.HasTracker)
                .Do("In X4: Settings › Controls › turn on OpenTrack support.",
                    "In OpenTrack: output 'UDP over network', address 127.0.0.1, port 4242.",
                    "Ctrl+T toggles head tracking if menus flicker.")
                .Link("Egosoft forum", "https://forum.egosoft.com/viewtopic.php?p=5265960")
                .Link("Steam thread", Steam("392160", "0/3818531444656189844")),

            I("x4", IssueFix.Steps, "Two sticks: a button bound twice fires both actions with the modifier")
                .Hits("Two T.16000M sticks")
                .Now("Reported in 7.10; no reply from Egosoft.")
                .For(c => c.FlightCount >= 2)
                .Do("Map those functions to keyboard keys with Joy2Key.")
                .Link("Egosoft forum", "https://forum.egosoft.com/viewtopic.php?p=5244856"),

            // ============================== Star Citizen ==============================
            I("star-citizen", IssueFix.Steps, "Joystick numbers (js1, js2) swap between sessions")
                .Hits("Two sticks (HOSAS), pedals, button boxes, vJoy; analog keyboards count as four controllers")
                .Now("Still present.")
                .For(c => c.FlightCount >= 2 || (c.HasFlight && c.HasPanel))
                .Do("Plug every device in before starting the game.",
                    "In the console (~): pp_resortdevices joystick 1 2. It stays until settings reset.",
                    "Hide analog keyboards (Wooting) from games with HidHide.",
                    "Don't swap js numbers inside an exported layout file.")
                .Link("Community troubleshooting", "https://subs-curated-bindings.github.io/docs/troubleshooting/")
                .Link("RSI support", "https://support.robertsspaceindustries.com/hc/en-us/articles/360000183328"),

            I("star-citizen", IssueFix.Steps, "Bindings lost after a patch or a USER folder wipe")
                .Hits("Anyone with custom bindings")
                .Now("Still present.")
                .For(c => c.HasFlight)
                .Do("Save your layout in the game (Keybindings › Control profiles); it goes to LIVE\\USER\\Client\\0\\Controls\\Mappings.",
                    "Copy that folder outside the game folder and import it again after a patch.")
                .Link("Community known issues", "https://subs-curated-bindings.github.io/docs/known-issues/"),

            I("star-citizen", IssueFix.Steps, "vJoy or a stick seen as an Xbox controller; the ship drifts")
                .Hits("vJoy and Joystick Gremlin setups")
                .Now("A setup trap, not a bug.")
                .For(c => c.HasFlight)
                .Do("Untick Rx/Ry on the vJoy devices.",
                    "Hide the physical sticks with HidHide, so Game Controllers lists only the vJoy ones.")
                .Link("Community troubleshooting", "https://subs-curated-bindings.github.io/docs/troubleshooting/"),

            I("star-citizen", IssueFix.Partial, "Head tracking not detected")
                .Hits("TrackIR, OpenTrack")
                .Now("Mostly settings; TrackIR 5.5.0 once set off an anti-cheat alert.")
                .Does("Preflight starts OpenTrack before the game, as a normal user like the game.")
                .For(c => c.HasTracker)
                .Do("Options › Comms, FoIP & Head tracking: source = TrackIR, enabled; bind the toggle key.",
                    "Run the tracker and the game at the same level (both normal, or both as administrator).",
                    "TrackIR 5.5.0: update, or roll back to 5.4.2.")
                .Link("RSI Spectrum thread", "https://robertsspaceindustries.com/spectrum/community/SC/forum/50174/thread/track-ir-suddenly-stopped-working-disappointed"),

            I("star-citizen", IssueFix.Partial, "Triple and super-ultrawide: edges stretched, UI across all screens")
                .Hits("5760×1080, 5120×1440 and mixed-size setups")
                .Now("Still present: the game draws one view.")
                .Does("Preflight's Triple screen mode writes the wide resolution to USER.cfg and puts everything back afterwards. The stretched edges stay.")
                .Do("Lower the field of view in the game.",
                    "Keep the centre screen as the Windows primary display.")
                .Link("RSI: triple-monitor tips", "https://robertsspaceindustries.com/spectrum/community/SC/forum/50264/thread/triple-monitor-thread-tips-and-tricks"),

            // ============================== Shadows of Doubt ==============================
            I("shadows-of-doubt", IssueFix.Partial, "No mouse cursor in menus, or mouse look dead, while a stick or wheel is plugged in")
                .Hits("HOTAS, wheels, VR controllers and other game controllers")
                .Now("Still present (build 33.15, 2024); turning Steam Input off doesn't help.")
                .Does("Preflight can hide flight sticks from games with HidHide.")
                .For(c => c.HasFlight || c.HasWheel || c.HasPanel, c => c.Named(d => d.Group != PadGroup.Gamepad && d.Group != PadGroup.PlayStation))
                .Do("Unplug the stick, wheel or other controllers before you play.",
                    "Or hide them with HidHide (Preflight's button does it for flight sticks).",
                    "Or plug in a gamepad and set the controls to keyboard and mouse.")
                .Button("hide-sticks", "Hide sticks")
                .Link("Steam thread", Steam("986130", "0/3828665107793360604")),

            I("shadows-of-doubt", IssueFix.Steps, "The game opens on the second monitor and forgets the fix")
                .Hits("Two or more monitors")
                .Now("Still reported in 2024.")
                .Do("Switch to windowed, move the window with Win+Shift+Arrow, then go back to fullscreen.")
                .Link("Steam thread", Steam("986130", "0/3811785047379681573")),

            I("shadows-of-doubt", IssueFix.Steps, "Gamepad and Steam Deck: input mode flips, D-pad up bound twice")
                .Hits("Gamepads, Steam Deck")
                .Now("Reported in 2023; version 1.0 improved controller support.")
                .For(c => c.HasPad)
                .Do("Turn on Autodetect Keyboard/Controller and remap the D-pad.")
                .Link("Steam thread", Steam("986130", "0/3829791550535951919")),

            // ============================== SpaceBourne 2 ==============================
            I("spacebourne-2", IssueFix.Partial, "HOTAS mode falls back to keyboard and mouse after loading or jumping")
                .Hits("X52 Pro, X56, Virpil")
                .Now("No developer reply or fix.")
                .Does("Preflight's SB2 HOTAS mode opens your bridge, which has its own HOTAS/HOSAS support.")
                .For(c => c.HasFlight, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Choose HOTAS again in Controls after each load, and avoid touching the keyboard.",
                    "Or fly through the SB2 HOTAS bridge.")
                .Link("Steam thread", Steam("1646850", "0/3839927185114794106"))
                .Link("Steam: HOTAS limits", Steam("1646850", "0/3823032780409145677")),

            I("spacebourne-2", IssueFix.Partial, "HOTAS not recognised, drops out, or not enough mappable actions")
                .Hits("HOTAS X, X56, T.16000M")
                .Now("Unclear.")
                .Does("HidHide (installed from Preflight) hides the stick from the game while the bridge reads it.")
                .For(c => c.HasFlight)
                .Do("Use the SB2 HOTAS bridge, or merge devices into one vJoy device with HidHide hiding the originals.")
                .Link("Steam thread", Steam("1646850", "0/3823032780409145677")),

            I("spacebourne-2", IssueFix.Steps, "Xbox Elite pad unresponsive or too sensitive")
                .Hits("Xbox Elite Series 2")
                .Now("Reported in 2023; unresolved.")
                .For(c => c.HasPad)
                .Do("Turn Steam Input off and use the pad natively, or set Steam's layout to Gamepad.",
                    "Set the game's sensitivity to the minimum.")
                .Link("Steam thread", Steam("1646850", "0/3771239453241289304")),

            I("spacebourne-2", IssueFix.Steps, "Blurry HUD icons on ultrawide or 4K")
                .Hits("Ultrawide and 4K screens")
                .Do("Settings › Interface › turn on Disable HUD Long Shadow. Save first: it crashed the game for one player.")
                .Link("Steam thread", Steam("1646850", "0/3789255198747916246")),

            // ============================== Elite Dangerous ==============================
            I("elite-dangerous", IssueFix.Steps, "Custom bindings dropped: 'Failed to find GUID for device'")
                .Hits("Sticks after a firmware or software update, or a device swap")
                .Now("Still present.")
                .For(c => c.HasFlight, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Open %LOCALAPPDATA%\\Frontier Developments\\Elite Dangerous\\Options\\Bindings\\BindingLoadingErrors.log to see which device changed.",
                    "In Custom.4.x.binds replace the old device id with the new one, or restore the .backup copy.")
                .Link("Frontier forum", "https://forums.frontier.co.uk/threads/fixing-disappearing-custom-binds-due-to-failed-to-find-guid-for-device-bind-loading-error.631419"),

            I("elite-dangerous", IssueFix.Steps, "Bindings revert when a device was unplugged at launch")
                .Hits("HOTAS, pedals, button boxes")
                .Now("Still present.")
                .Does("The controllers list above shows what is plugged in before you press Play.")
                .For(c => c.HasFlight)
                .Do("Plug every device in before starting the game.",
                    "Make StartPreset.4.start (in the Bindings folder) read-only and keep a renamed copy of your binds file.")
                .Link("Frontier forum", "https://forums.frontier.co.uk/threads/is-there-a-way-to-tell-the-game-with-which-bindings-to-launch.639474/post-10670073"),

            I("elite-dangerous", IssueFix.Partial, "OpenTrack shows 'Unknown game'; head tracking not picked up")
                .Hits("OpenTrack")
                .Now("Mostly setup.")
                .Does("Preflight starts OpenTrack with freetrack output before the game.")
                .For(c => c.HasTracker)
                .Do("Output = freetrack 2.0 Enhanced.",
                    "Run the game and OpenTrack at the same level (neither as administrator).",
                    "If it still fails, install OpenTrack at a drive root such as C:\\opentrack.")
                .Link("OpenTrack: common issues", "https://www.github.com/opentrack/opentrack/wiki/common-issues"),

            I("elite-dangerous", IssueFix.Steps, "On foot (Odyssey), head tracking pulls the view off the reticle")
                .Hits("TrackIR, OpenTrack")
                .Now("Still present.")
                .For(c => c.HasTracker)
                .Do("Pause head tracking with a hotkey while on foot (OpenTrack: bind 'Toggle tracking').")
                .Link("Frontier forum", "https://forums.frontier.co.uk/threads/track-ir-and-ground-gameplay.601424"),

            I("elite-dangerous", IssueFix.Steps, "PlayStation 5 pad: no input with Steam Input on, not seen with it off")
                .Hits("DualSense, DualSense Edge")
                .Now("Reported August 2024.")
                .For(c => c.Has(PadKind.PlayStation))
                .Do("Keep Steam Input on for Elite and pick the PlayStation layout in Steam; restart Steam if the pad isn't seen.")
                .Link("Steam thread", Steam("359320", "8/4509878102695664817")),

            I("elite-dangerous", IssueFix.Steps, "Keys dead after Alt+Tab although the window looks focused")
                .Now("Still reported.")
                .Do("Press Esc once and click inside the game window.")
                .Link("Frontier forum", "https://forums.frontier.co.uk/threads/elite-dangerous-becomes-unresponsive-to-input-if-i-alt-tab-away-from-it-to-another-app.276130"),

            // ============================== Arma 3 ==============================
            I("arma-3", IssueFix.Steps, "BattlEye blocks head tracking (OpenTrack and TrackIR DLLs)")
                .Hits("OpenTrack, TrackIR")
                .Now("Reported on Bohemia's tracker from September 2024 to February 2025.")
                .For(c => c.HasTracker)
                .Do("Play single player or on servers without BattlEye when you use head tracking.")
                .Link("Bohemia tracker T184759", "https://feedback.bistudio.com/T184759")
                .Link("Bohemia tracker T183645", "https://feedback.bistudio.com/T183645"),

            I("arma-3", IssueFix.Fixes, "The game switches itself to triple-head and squeezes the UI into the middle")
                .Hits("Wide single screens such as 3840×1080")
                .Now("Long-standing.")
                .Does("Preflight sets tripleHead=0 in your Arma 3 profiles (backup first, game closed). Only for playing on one screen: Preflight's Triple screen mode wants the Triple-head aspect ratio.")
                .Do("Or edit your .Arma3Profile in Documents and set tripleHead=0 (1 is for real triple screens).")
                .Button("arma-triplehead", "Turn triple-head off")
                .Link("Bohemia tracker T144894", "https://feedback.bistudio.com/T144894")
                .Link("Steam thread", Steam("107410", "17/2965016081077869097")),

            I("arma-3", IssueFix.Steps, "HOTAS vanishes once a mission loads; plugged-in-later devices missing")
                .Hits("HOTAS and older joysticks")
                .Now("Long-standing.")
                .For(c => c.HasFlight)
                .Do("Controls › turn off Xbox, PS4 and generic controller support.",
                    "Plug everything in before starting, and don't plug devices in while playing.")
                .Link("Bohemia tracker T73283", "https://feedback.bistudio.com/T73283"),

            I("arma-3", IssueFix.Partial, "Controllers switched off in the menu still send input")
                .Hits("Several controllers connected")
                .Now("Long-standing.")
                .Does("Preflight can hide flight sticks you aren't using with HidHide.")
                .For(c => c.Devices.Count >= 2)
                .Do("Load the 'Arma 3 Apex' default preset and remap.",
                    "Hide controllers you don't use with HidHide.")
                .Button("hide-sticks", "Hide sticks")
                .Link("Bohemia tracker T119742", "https://feedback.bistudio.com/T119742"),

            I("arma-3", IssueFix.Steps, "TrackIR stops responding until toggled")
                .Hits("TrackIR, OpenTrack")
                .For(c => c.HasTracker)
                .Do("Toggle head tracking in Controls, or restart the tracker.")
                .Link("Bohemia tracker T82566", "https://feedback.bistudio.com/T82566"),

            // ============================== DCS World ==============================
            I("dcs", IssueFix.Steps, "Bindings lost after a USB port, firmware or Windows change")
                .Hits("All sticks, especially Virpil and VKB")
                .Now("By design: bindings are saved per device id.")
                .For(c => c.HasFlight, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Keep devices on the same USB ports.",
                    "Rename the old files in Saved Games\\DCS\\Config\\Input\\<aircraft>\\joystick to the new device id (from dcs.log), or use dcs_input_restore.")
                .Link("ED forum", "https://forum.dcs.world/topic/345531-stop-the-controller-id-from-changing")
                .Link("dcs_input_restore", "https://www.github.com/bobmoretti/dcs_input_restore"),

            I("dcs", IssueFix.Steps, "New devices get default axes (pedals also move the throttle)")
                .Hits("Pedals and throttles")
                .Now("Still present.")
                .For(c => c.Has(PadKind.Rudder) || c.Has(PadKind.Throttle))
                .Do("Controls › Axis Commands: clear the new device's column for each aircraft.")
                .Link("ED forum", "https://forum.dcs.world/topic/353405-request-to-not-assign-commands-to-controllers-by-default"),

            I("dcs", IssueFix.Steps, "Steam Input hijacks the HOTAS (Steam edition)")
                .Hits("DCS on Steam")
                .Now("Still present.")
                .For(c => c.HasFlight)
                .Do("Steam › right-click DCS World › Properties › Controller › Disable Steam Input.")
                .Link("Steam thread", Steam("223750", "0/135508292192710755")),

            I("dcs", IssueFix.Partial, "Devices or the tracker started after DCS aren't seen")
                .Hits("Sticks, TrackIR, OpenTrack")
                .Now("Rescan Devices is unreliable.")
                .Does("Preflight starts OpenTrack before DCS. Plug the sticks in first yourself.")
                .Do("Plug everything in and start the tracker before DCS.")
                .Link("ED forum", "https://forum.dcs.world/topic/343700-how-to-get-dcs-to-recognise-hardware-after-it-is-unplugged-without-quitting-the-game"),

            I("dcs", IssueFix.Fixes, "TrackIR column missing from Controls")
                .Hits("TrackIR and OpenTrack")
                .Now("Reported since 2023.")
                .Does("Preflight backs up and removes Config\\Input\\disabled.lua (game closed).")
                .For(c => c.HasTracker)
                .Button("dcs-trackir-column", "Fix it now")
                .Link("ED forum", "https://forum.dcs.world/topic/333651-dcs-trackir-column-missing"),

            I("dcs", IssueFix.Partial, "OpenTrack is tracking but the view doesn't move")
                .Hits("OpenTrack, AITrack, TrackHat")
                .Now("Mostly setup.")
                .Does("Preflight starts OpenTrack before DCS.")
                .For(c => c.HasTracker)
                .Do("OpenTrack output: freetrack 2.0 Enhanced with 'Use TrackIR, hide FreeTrack'.",
                    "Don't restart OpenTrack while DCS is running.",
                    "In Controls, bind the TrackIR axes for each aircraft.")
                .Link("ED forum", "https://forum.dcs.world/topic/321615-opentrack-not-connecting-to-dcs"),

            I("dcs", IssueFix.Steps, "Too many controllers: some drop out")
                .Hits("Large cockpits and USB hubs")
                .For(c => c.Devices.Count >= 6)
                .Do("Use powered hubs and remove virtual devices you don't need.")
                .Link("ED forum", "https://forum.dcs.world/topic/379875-instable-game-controllers-detection-in-dcs/"),

            I("dcs", IssueFix.Steps, "TrackIR 5.5.x not seen or jittery")
                .Hits("TrackIR 5")
                .Now("Reported since August 2024.")
                .Do("Run TrackIR's repair, or roll back to 5.5.0 or 5.4.2.")
                .Link("ED forum", "https://forum.dcs.world/topic/356613-dont-update-trackir-to-551"),

            I("dcs", IssueFix.Steps, "Triple screens: window jumps off-screen, centre shows the left image")
                .Hits("Monitors left of or above the primary")
                .Now("Still reported in January 2026.")
                .Do("Make the left (or top-left) monitor the Windows primary display.",
                    "Fix windowPlacement in Saved Games\\DCS\\Config\\appSettings.lua if the window sits at -32000.")
                .Link("ED forum", "https://forum.dcs.world/topic/384380-multimonitor-problem-need-to-edit-windowplacement-line-every-time-i-launch-dcs/"),

            I("dcs", IssueFix.NoFix, "F/A-18C and F-16C helmet visor tint covers only part of a triple setup")
                .Hits("Triple screens")
                .Now("Reported September–October 2025.")
                .Do("Toggle the visor with its binding.")
                .Link("ED forum", "https://forum.dcs.world/topic/381226-helmet-visor-only-renders-for-75-on-triple-monitors"),

            I("dcs", IssueFix.Steps, "Exported displays fail the multiplayer integrity check")
                .Hits("Exported MFDs and RWR")
                .Now("Still present.")
                .Do("Keep a separate monitor setup for multiplayer that doesn't need edited game files; run DCS_updater.exe repair to undo edits.")
                .Link("ED forum", "https://forum.dcs.world/topic/338940-why-should-exporting-rwr-and-other-viewports-break-integrity-check"),

            I("dcs", IssueFix.Steps, "Inputs dead or Alt stuck after Alt+Tab")
                .Now("Still reported on Windows 11 (2025).")
                .Do("Press Alt again or click inside DCS.",
                    "Options › Misc: Cursor confined to game window.")
                .Link("ED forum", "https://forum.dcs.world/topic/384757-buttons-stop-working-after-lost-focus/"),

            // ============================== Microsoft Flight Simulator 2020 / 2024 ==============================
            I("msfs-2020,msfs-2024", IssueFix.Partial, "Side windows reset to the main screen, or swap, on every start")
                .Hits("Multi-Window triple screens")
                .Now("Still reported in November 2026 (SU7).")
                .Does("Save multi-window layout keeps a copy of your working window settings; Restore puts them back with the sim closed.")
                .Do("In the sim: Alt+Enter to windowed, drag each window to its monitor, Alt+Enter back.",
                    "Once it is right, close the sim and press Save multi-window layout in Preflight.")
                .Button("msfs-save-windows", "Save multi-window layout")
                .Link("MSFS forum: reset every launch", "https://forums.flightsimulator.com/t/help-msfs-2024-multi-monitor-windows-reset-to-primary-display-every-launch/781389")
                .Link("MSFS forum: positions not saved", "https://forums.flightsimulator.com/t/multi-window-positions-are-incorrect-and-cannot-be-saved/688426"),

            I("msfs-2024", IssueFix.Steps, "Side-window rotation offsets locked in the Multi-Window menu")
                .Hits("Multi-Window triple screens")
                .Now("Since SU6; still present in SU7.")
                .Do("Close the sim and set WindowCustom0.CameraDegRotationAdd / WindowCustom1.CameraDegRotationAdd in UserCfg.opt (yaw is the middle value: -90 and 90, or about ±45 for angled screens).")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/multi-window-settings-partially-locked-cannot-edit-the-rotation-offset-parameters/774020"),

            I("msfs-2024", IssueFix.Steps, "Triple screens stutter or freeze with frame generation or G-Sync")
                .Hits("Multi-Window and Surround setups")
                .Now("SU4 to SU7; frame generation was turned off for multi-window in SU6.")
                .Do("Turn off G-Sync/VRR and use a fixed refresh rate.",
                    "Try a 30 FPS cap with frame generation, and close MSI Afterburner.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/frame-pacing-broken-on-triple-monitor-setups-in-su4/750221"),

            I("msfs-2024", IssueFix.NoFix, "Right-click on a side window clicks the main window")
                .Hits("Multi-Window")
                .Now("Reported in 1.7.27.0; no fix.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/right-mouse-click-on-side-windows-activates-mouse-pointer-on-main-window-instead/765563"),

            I("msfs-2024", IssueFix.Steps, "The sim freezes on Quit to Desktop with several windows")
                .Hits("Multi-Window")
                .Now("Reported after SU5.")
                .Does("If the sim hangs, Preflight's Stop button ends it and puts your monitors back.")
                .Do("End the sim's process if it hangs on exit.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/true-multi-monitor-support-in-msfs-2024/652289"),

            I("msfs-2020,msfs-2024", IssueFix.Steps, "Head tracking switches off and the view snaps forward when you pause the tracker")
                .Hits("TrackIR, OpenTrack, Tobii")
                .Now("Long-standing; SU6 added an 'EYE/HEAD TRACKING PAUSE' action (Shift+Alt) to MSFS 2024.")
                .For(c => c.HasTracker)
                .Do("Pause with the sim's own pause action instead of the tracker's pause key.",
                    "Bind a key to the head-tracking toggle to turn it back on.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/sim-disables-trackir-on-line-of-sight-loss-or-trackir-pause/470096"),

            I("msfs-2020,msfs-2024", IssueFix.Partial, "OpenTrack not picked up")
                .Hits("OpenTrack and webcam trackers")
                .Now("Mostly setup.")
                .Does("Preflight starts OpenTrack before the sim.")
                .For(c => c.HasTracker)
                .Do("OpenTrack output: freetrack 2.0 Enhanced; in its settings choose 'Use TrackIR, disable freetrack'.",
                    "Uninstall or turn off other trackers (Tobii misbehaves when OpenTrack or TrackIR software is installed).")
                .Link("MSFS forum: OpenTrack", "https://forums.flightsimulator.com/t/msfs-2024-and-opentrack-issue/674483")
                .Link("MSFS forum: Tobii together", "https://forums.flightsimulator.com/t/how-to-get-tobii-msfs-2024-to-work-together/665426"),

            I("msfs-2024", IssueFix.Steps, "TrackIR or OpenTrack listed as 'Tobii'; toggle missing from the toolbar")
                .Hits("TrackIR, OpenTrack")
                .Now("Since SU5; logged by the developers.")
                .For(c => c.HasTracker)
                .Do("Bind a key to the head-tracking toggle action in Controls.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/trackir-shown-as-tobii-in-settings/758160"),

            I("msfs-2020,msfs-2024", IssueFix.Steps, "One toggle moves the view in every window")
                .Hits("Head tracking with triple screens")
                .Now("A wish-list item (October 2026).")
                .For(c => c.HasTracker)
                .Do("Keep head-tracking curves gentle when you also use side windows.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/make-headtracking-enabled-disabled-per-screen/777976"),

            I("msfs-2024", IssueFix.Steps, "Identical devices mixed up; bindings land on the wrong one")
                .Hits("Two identical sticks, several vJoy devices")
                .Now("Logged by the developers; last report August 2026.")
                .For(c => c.FlightCount >= 2, c => c.Named(d => d.Group == PadGroup.Flight))
                .Do("Unplug duplicates, or route everything through SPAD.next or vJoy.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/msfs2024-control-binding-interface-is-confused-by-multiple-devices/675067"),

            I("msfs-2024", IssueFix.NoFix, "Aircraft-specific control profiles reset to default on each start")
                .Hits("All controllers")
                .Now("Since SU6; still in SU7 beta.")
                .For(c => c.HasFlight || c.HasPad)
                .Do("Select the profile again each session.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/aircraft-controller-profiles-being-reset-to-default-profile-after-each-sim-start-in-su6/775279"),

            I("msfs-2020,msfs-2024", IssueFix.Steps, "Steam Input makes one controller appear twice")
                .Hits("Steam edition with a gamepad or HOTAS")
                .Now("Still present.")
                .For(c => c.HasPad || c.HasFlight)
                .Do("Steam › right-click the sim › Properties › Controller › Disable Steam Input.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/multiple-input-devices-shown-for-one-input-device-ds4-controller-unable-to-edit-bindings/741073"),

            I("msfs-2024", IssueFix.Steps, "Old Thrustmaster profiles stop working after SU6")
                .Hits("Thrustmaster flight devices")
                .Now("SU6 changed the Thrustmaster SDK; profiles made before it are incompatible.")
                .For(c => c.HasFlight)
                .Do("Make a new profile for the affected Thrustmaster device."),

            I("msfs-2024", IssueFix.Steps, "Gamepad or HOTAS detected as 'Tobii eye tracker'")
                .Hits("Thrustmaster TARGET's combined device and some pads")
                .Now("Reported in SU5; not reproduced by the developers.")
                .For(c => c.HasFlight || c.HasPad)
                .Do("Don't use Thrustmaster TARGET's combined virtual device.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/xbox-controller-recognised-as-tobii-eye-tracker/764366"),

            I("msfs-2024", IssueFix.Steps, "MobiFlight doesn't respond")
                .Hits("MobiFlight panels")
                .Now("The WASM module ships disabled.")
                .Do("Marketplace › My Library › Community: enable the MobiFlight EVENT MODULE.")
                .Link("MobiFlight docs", "https://docs.mobiflight.com/guides/wasm-module/enable-in-msfs2024/"),

            I("msfs-2024", IssueFix.Updated, "'Press Alt+8' head-tracking prompt on first load")
                .Now("Fixed after the SU5 beta.")
                .Link("MSFS forum", "https://forums.flightsimulator.com/t/head-tracking-message-showing/759531"),
        };
    }
}
