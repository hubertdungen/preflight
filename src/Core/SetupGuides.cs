using System;
using System.Collections.Generic;

namespace Preflight.Core
{
    public sealed class GuideStep
    {
        public string Title, Text, Url;
        public GuideStep(string title, string text, string url = null) { Title = title; Text = text; Url = url; }
    }
    public static class SetupGuides
    {
        public const string AxisSource = "https://wiki.warthunder.com/controls/4785-setting-up-control-axis-and-sensitivity";
        public const string MsfsSource = "https://flightsimulator.zendesk.com/hc/en-us/articles/360016018600-Peripheral-Control-Settings-Overview-and-FAQ";
        public static string RudderNote(string id)
        {
            switch (id)
            {
                case "war-thunder": return "Start here: Controls → Aircraft → Full-real controls → Yaw axis. A single bound analogue axis does not provide independent weighting and relative behaviour for two physical controls. The optional mixer makes one virtual axis. Test in Test Flight; menu names can differ by language and control mode.";
                case "msfs-2020": case "msfs-2024": return "Multiple devices are supported, but assigning both pedals and stick twist to rudder can make them compete. Microsoft's support guide explicitly asks you to check duplicate rudder bindings. A weighted mix is a different feature from accepting two bindings. 2024 behaviour still needs a local flight test.";
                case "dcs": return "DCS has per-device axis columns; this is not a one-controller-only restriction. Use Axis Assign for the selected aircraft. For a deliberate weighted/relative mix, bind the virtual rudder and clear the two physical rudder cells. Keep pitch, roll, throttle and brakes on their original devices. Not yet flight-tested here.";
                case "spacebourne-2": return "SpaceBourne 2 3.1+ supports several controllers and two bindings per action. That does not establish a weighted relative mix. Prefer native HOTAS; keep the SB2 HOTAS bridge flight-control option off when testing the virtual axis, so two systems do not steer the ship. Its head tracking can remain on. Native merging behaviour needs a local test.";
                case "star-citizen": return "Star Citizen supports stick, throttle and rudder devices. This does not confirm that two simultaneous yaw axes are added with separate gains or relative behaviour. Use Advanced Controls Customization → Joystick/HOTAS → flight movement; verify the binding in the current patch. Native mixing not confirmed.";
                case "elite-dangerous": return "Elite has normal and alternate flight controls. An alternate mode is not simultaneous weighted mixing. Bind the virtual axis to Flight Rotation → Yaw Axis and check landing overrides separately. Native additive/relative mixing not confirmed; test in training.";
                case "x4": return "X4 supports several controllers. Check Controls → Controller/Joystick, the yaw binding and the adaptive steering/roll-yaw options. Multiple-device support alone does not confirm additive mixing of two yaw axes. Native mixing not confirmed; test in a quiet area.";
                case "arma-3": return "Arma 3 supports several controllers and flight bindings. Avoid competing mappings in both Plane and Helicopter controls. There are reports on Bohemia's tracker of reduced analogue range with several controllers; this is not proof every setup is affected. Weighted relative mixing needs a local flight test.";
                default: return "Use the game's native controller settings first. A steering axis and an aircraft yaw axis are different controls; this flight mixer is offered only for flight and space titles in the catalogue.";
            }
        }
        public static string Source(string id)
        {
            switch (id)
            {
                case "war-thunder": return AxisSource;
                case "msfs-2020": case "msfs-2024": return MsfsSource;
                case "dcs": return "https://www.digitalcombatsimulator.com/upload/iblock/65c/DCS_World_Input_Controller_Walk_Through_EN.pdf";
                case "star-citizen": return "https://support.robertsspaceindustries.com/hc/en-us/articles/360000134267-Set-up-keybindings-for-your-peripherals";
                case "spacebourne-2": return "https://steamcommunity.com/app/1646850/announcements/";
                case "elite-dangerous": return "https://hosting.zaonce.net/elite/website/assets/ELITE-DANGEROUS-GAME-MANUAL.pdf";
                case "arma-3": return "https://feedback.bistudio.com/T185354";
                case "x4": return "https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Joystick%20and%20Controller%20Configuration%20and%20Options/";
                default: return "https://github.com/" + AppInfo.Repo;
            }
        }
        public static List<GuideStep> For(GameDef game)
        {
            var steps = new List<GuideStep> {
                new GuideStep("1 · Keep a way back", "Save your game's control preset first. Copy your OpenTrack profile (Profile → Create new copied profile, or copy its .ini while tracking is stopped). Change one thing at a time and test in training. This guide changes no camera, driver or game setting."),
                new GuideStep("2 · Choose the actual camera", "In OpenTrack's tracker options, check Camera name. For a PS Eye with the open driver, choose PS3 Eye open driver; a similarly named CameraA may be an entirely different webcam. Check the picture by covering one lens briefly. The PS Eye video interface may use libusb-win32; an error on its separate microphone interface does not by itself prove video is broken. Do not replace a working video driver just because Windows Camera cannot open it.", "https://github.com/opentrack/opentrack/wiki/PS3-Eye-open-driver-instructions"),
                new GuideStep("3 · Fix capture speed before filtering", "PS Eye starting test: 640 × 480, 60 FPS, MJPEG off. Stop and Start tracking, then read the measured FPS in the tracker options; selecting 60 does not prove 60 is arriving. If you see 6 FPS at 1280 × 720, verify camera selection, supported mode and exposure. Compare measured FPS with other camera apps closed, then reopen them one at a time. Preflight launches OpenTrack; it does not capture the camera. Fast inference with low capture FPS still gives a slow, jerky view."),
                new GuideStep("4 · Light the face and shorten exposure", "Put soft light in front of your face; avoid a bright window or lamp behind it. Use manual exposure where available and reduce it until head turns remain sharp, while keeping the face bright enough to detect; adjust gain carefully to avoid noise. There is no universal exposure number: driver scales differ. Select 50 Hz anti-flicker under 50 Hz lighting if the camera driver exposes it. The PS Eye open-driver dialog may expose only Exposure and Gain; do not treat an unavailable 50 Hz control as a failed setting."),
                new GuideStep("5 · Calibrate and centre", "Set the camera FOV to match its lens mode; 75° is not right for every camera. Sit in your normal position. Start head-centre calibration, slowly rotate left/right and up/down without rolling or moving your torso, collect enough samples, then stop. Check that the calculated offsets make physical sense and that turning does not produce large translations; redo a poor calibration rather than copying another person's offsets. Look forward and use your configured Centre shortcut. Re-centre after changing seat or camera position."),
                new GuideStep("6 · Shape movement, then smooth it", "With stable capture and face detection, tune yaw and pitch separately. Use gentle curves near centre, a small dead zone to remove resting tremor, and only enough smoothing to settle the view. Excess smoothing adds delay. Avoid a steep pitch curve that reaches 180° after a small head tilt; limit the useful vertical range. Keep forward/back translation modest if apparent zoom jumps. Test stillness, slow aiming, faster turns and leaving/re-entering the camera view. A false face on a wall cannot be fixed by more smoothing."),
            };
            if (game != null)
            {
                if (game.Id == "snowrunner") steps.Add(new GuideStep("SnowRunner · Freezes and USB device refresh", "A long black screen or freeze after switching windows can come from an input-device scan waiting for a USB/HID reply; headsets and other accessories can also expose HID interfaces. In Settings → Game, test 'Disable updating the list of used devices' ON, with wanted controls connected before launch. The developer added this option to reduce device-change stutters; it may not bypass the initial startup scan. Identify the specific device before changing drivers. Establish a stable Steam-only drive before adding triple screen, joystick mapping or camera injection separately. Steam Cloud can undo a graphics-config reset. Process/window detection is not menu readiness.", "https://community.focus-entmt.com/focus-entertainment/snowrunner/blogs/414-patch-notes-42-season-18"));
                string output = game.Tracking == HeadTrack.TrackIR ? "Use OpenTrack output freetrack 2.0 Enhanced. Enable the game's TrackIR/head-tracking option and clear conflicting mouse-look or view axes if they fight it."
                    : game.Tracking == HeadTrack.Udp ? "For SB2 HOTAS head tracking use UDP over network, remote IP 127.0.0.1, port 4242. Enable Head tracking and ARM in the bridge; use cockpit view. Keep the bridge's HOTAS/HOSAS flight option off when flying with native controls."
                    : game.Tracking == HeadTrack.CameraMod ? "Enable the camera-mod head tracking switch in Preflight, then launch the game. A separate OpenTrack profile uses UDP 127.0.0.1:4242 and preserves your previous camera/mouse profile. Use single player and cabin view. End toggles mod tracking; Ctrl+Shift+Y is an alternative. Check HeadTracking.log for the matched build, installed camera hook and received head pose. The mod uses dinput8.dll, so Preflight's optional FFB amplifier cannot be installed at the same time. Triple-screen version.dll remains separate. Switching off takes effect next launch."
                    : game.Tracking == HeadTrack.Mouse ? "This game's head tracking uses experimental mouse-look. Confirm its free-look key and camera mode; menu mouse movement is not native TrackIR support."
                    : "This game has no built-in Preflight head-tracking integration. Check its own controls before configuring OpenTrack output.";
                steps.Add(new GuideStep("7 · " + game.Name + " setup", output));
                if (game.Id == "beamng-drive") steps.Add(new GuideStep("BeamNG · Native three-screen setup", "Set Options → Display → Borderless and enable Multi-Monitor Render, adjust side-view angles, then Apply Display Settings. BeamNG documents three matching monitor models/types and Surround/Eyefinity disabled. Preflight's experimental triple mode only prepares/spans the window and restores display changes; it does not switch on native rendering or configure angles. A wide window alone does not prove three independent camera views. Mixed-resolution/model rigs and in-game operation require a test.", BeamNg.TripleGuide));
                if (game.Id == "beamng-drive") steps.Add(new GuideStep("BeamNG · Controls and FFB", "Use Options → Controls → Hardware to test each physical axis. Bind steering with direct filtering and enable/configure native FFB in its own tab. MOZA R5 is listed, but the default rim may differ from your ES. Keep the hardware torque limit as chosen; no extra centring force or FFB amplifier is applied by Preflight. Save controls after checking steering, pedal inversion and buttons.", "https://documentation.beamng.com/support/hardware/steering_wheel_setup/"));
                if (game.Id == "snowrunner") steps.Add(new GuideStep("R5 · Steering and pedals are separate from head tracking", "MOZA's SnowRunner setup uses Settings → Steering wheel → Direct Input → Custom. Bind the steering axis by turning the wheel, then bind throttle, brake and clutch by pressing each pedal; invert pedal axes as needed. Pedals should be connected to the base. Disable Steam Input for this game so the wheel remains DirectInput. A Pit House preset tunes force/rotation; it does not create missing in-game axis bindings. Save a working wheel setup in Preflight after this first physical binding test. If the wrong controller is read, test the R5 alone before changing other bindings or device hiding.", "https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner"));
                if (RudderMix.Offered(game)) steps.Add(new GuideStep("8 · Pedals + stick: yaw / rudder", RudderNote(game.Id) + "\n\nOptional mixer: choose the main absolute axis and the fine axis (or swap them). Add mode gives a temporary correction; Relative hold accumulates a bounded offset; Relative return brings that offset back when released. Preview is read-only. Analogue output needs an existing x64 vJoy installation. Bind only its output axis to rudder and clear just the two physical yaw assignments. Do not hide a whole stick when the game still needs its other axes/buttons. Centre both inputs after Alt-Tab or reconnecting.", Source(game.Id)));
            }
            steps.Add(new GuideStep("Finish · Test each layer", "First verify the camera picture and measured FPS. Then check the raw head pose, then OpenTrack's Game data, then the cockpit. For rudder, move the main control alone, the fine control alone, both together, and in opposite directions; check centre, full travel, Alt-Tab and unplug/replug. If detection or direction is wrong, stop and fix that layer. Other games need their own in-game test even when the camera profile is the same."));
            return steps;
        }
    }
    public static class GameSuggestions
    {
        public static string Url(string name, string why, string features, string link)
        {
            string Cut(string s, int n)
            {
                s = (s ?? "").Trim(); if (s.Length <= n) return s;
                if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;
                return s.Substring(0, n) + "…";
            }
            string Draft(int size)
            {
                var body = "## Game\n" + Cut(name, Math.Min(size, 100)) + "\n\n## Why add it?\n" + Cut(why, size) + "\n\n## Requested features\n" + Cut(features, size) + "\n\n## Official / store link\n" + Cut(link, Math.Min(size, 300)) + "\n\nPreflight " + AppInfo.Version + ". No logs or hardware details attached.";
                return "https://github.com/" + AppInfo.Repo + "/issues/new?title=" + Uri.EscapeDataString("Game suggestion: " + Cut(name, Math.Min(size, 100))) + "&body=" + Uri.EscapeDataString(body);
            }
            int budget = 700; var url = Draft(budget);
            while (url.Length > 1950 && budget > 15) { budget = Math.Max(15, budget * 3 / 4); url = Draft(budget); }
            return url;
        }
    }
}
