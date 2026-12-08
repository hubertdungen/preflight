<!-- Raw research report collected for Preflight on 7 Dec 2026. Web research only; items marked UNVERIFIED were not confirmed. -->
**Preflight wheel research: SnowRunner (1465360) and RoadCraft (2104890), as of 2026-12-07**

**Access limits.** I could not read Reddit. WebFetch refuses reddit.com and old.reddit.com, and every `site:reddit.com` search came back with no Reddit results. Findings come from Steam, Saber/Focus, MOZA, vendor docs, GitHub and patch-note mirrors. "(snippet)" means I saw only a search summary, not the page. Numbered tags refer to the source list at the end.

## 0. Corrections to "already known"
- SnowRunner MOZA support arrived in **patch 30.0**, "Supported MOZA Racing Wheels" (byline 4 June 2024) [4]. Saber's list shows only the MOZA **R5 (PC)** [1]. An R3 owner says the R5 preset works [23].
- RoadCraft 5.1 (17 Dec 2025) added MOZA R5 and R9. Confirmed [3].
- MOZA's SnowRunner guide [2] also says three things:
  - FFB "does not require configuration".
  - Pedals and other devices **must be connected through the wheelbase**.
  - Bind wheel buttons for menu navigation to avoid mouse conflicts.
- `user_settings.cfg` is minified JSON **ending in a NUL byte (`\0`)**. I verified this on a real file from Nov 2025 [15]. Keep that byte when writing.

## 1. Weak or zero FFB

**SnowRunner**
- **MOZA (R5, R9, unspecified DD):** reports from 2023 to Jan 2025 say there is no correct FFB and the wheel always pulls left [5][6][19]. MOZA told a user in 2023 it was still "studying how to adapt this game" [5].
  - One user reported no problems after setting **Type DirectInput + preset Custom** (Nov 2024). Another user then got gamepad button prompts in the menus [6].
  - A DD owner reported a periodic pull to the right off-road. A firmware update made no difference, and the thread is unresolved (Oct–Nov 2024) [7].
  - **Pre-support hack:** change `OEMData` from 03 to 43 under the joystick OEM registry keys for `VID_346E&PID_0004`, then revert after playing [6]. My reading is that this sets the "car controller" flag. UNVERIFIED.
  - I found no SnowRunner FFB thread for the R3 or R12.
- **Logitech G920/G29:** the "Logitech Legacy" type gives a stiff, hot wheel with no FFB. Switching Type to DirectInput fixed it for some users, not all (2021) [8].
  - Default settings feel "lifeless". Suggested fix in G HUB: 390°, sensitivity 50, centering spring off.
  - Suggested in-game values: FFB 0.90, Tilt 0.30, Friction Base 0.28, Friction Gain 0.70, Spring 0.30, Collision 1.00, Vibrotactile 0 [10].
  - Logitech says a game with FFB takes full control of the wheel, so the G HUB spring has no effect [44, snippet].
- **Thrustmaster TX/T300:** defaults are "a little underwhelming and weak" [11].
  - Fix in the TM panel: Overall Strength 75%, BOOST off, all effects 100%, auto-center by the game.
  - In-game: Type Thrustmaster, preset TX/T300, FFB 0.80, Friction Base 0.40, Friction Gain 1.00, Tilt and Spring 0.30, Collision 1.00.
  - The game doesn't use Spring. Damper drives Friction Gain.
- **Thrustmaster T248:** the opposite problem, "much too heavy". Fix: FFB 0.65 with the **T150 preset**, because the T248 isn't recognised by name [12].
- **T300RS:** a 2021 report says DirectInput gave no FFB [9].
- **Fanatec CSL:** works with the Y axis inverted (2021) [9]. No CSL DD or GT DD Pro thread found.
- **Simagic, Cammus, MOZA ES/KS rims:** nothing found.

**RoadCraft**
- Guides don't describe the FFB as weak. The game needs **maximum rotation** (900° on a G29) [13][14].
- TX, T300 and TMX have no preset of their own. Use **T248 (Xbox)**; the wheel buttons then don't match the on-screen prompts [14].
- Before 5.1, MOZA wheels were not recognised at all. An R9 owner was still not playing in Mar 2026 [27].
- I found no MOZA FFB reports after 5.1.

## 2. Where the FFB settings live

**SnowRunner**
- Sliders: Wheel Sensitivity, Force Feedback, Tilt Gain, Friction Base Level, Friction Gain, Spring Gain, Collision Gain, Vibrotactile Force Gain [10][11].
- File: `Steam\userdata\<id>\1465360\remote\user_settings.cfg`.
- Keys seen in the Nov 2025 file [15]:
  ```
  {"UserSettings":{"steeringMode":true,"steeringWheelSensitivity":1.02…,"steeringWheelPreviousVid":1133,"steeringWheelPreviousPid":49743,"steeringWheelCurrentPreset":"LogitechG923TrueforcePs4","steeringWheelPresets":{"Custom":{"DpadUp":{"key":136,"device":"steering_wheel"},"DpadRight":{…137},"DpadDown":{…138},"DpadLeft":{…139}}}},"cfg_version":1}\0
  ```
  - 1133 is 0x046D (Logitech) and 49743 is 0xC24F (G29), so the game remembers one wheel.
- 2021 format: `{"UserSettings":{"steeringWheelCurrentUid":"LogitechPs4","steeringWheelType":2},"cfg_version":1}`, where `2` = DirectInput [16]. The key name changed since then, so handle both.
- **FFB slider keys never appear** in the three sample versions. The game seems to save only values changed from the default, so the key names are UNVERIFIED. To find them, change each slider in-game and diff the file.

**RoadCraft**
- Settings: Type, Presets, Invert Wheel/Brake/Throttle, Paired Pedals, Wheel Sensitivity, Brake Pedal Sensitivity, Friction Gain, Spring Constant, Vibrotactile, Tilt, Collision, Logitech TrueForce [13][14].
- Paths: `%LOCALAPPDATA%\Saber\RoadCraft\storage\platform\config` for config and `…\storage\steam\user\<SteamID>\Main` for saves [39]. Some guides say `RoadCraftGame` instead (snippet).
- One user claims "they encrypt all config files" [30]. UNVERIFIED. **No key names found.**

## 3. "FFB amplifier with a safe maximum ceiling"

**a) In-game sliders**
- Every published value is ≤1.00, and authors say Friction and Collision "can be set to maximum" [10][11][12]. So the UI maximum looks like 1.00; the exact range is UNVERIFIED.
- I found no config value that goes above the UI maximum. Test by writing 1.5 and checking whether the game clamps it.
- Feasibility is medium. Risk is low with a backup.

**b) Wheel software**
- MOZA Pit House "Game Force Feedback Intensity" is a multiplier on the game's forces. "Maximum output torque limit" is a hard cap on peak torque. MOZA suggests about 100% on the R3/R5/R9 [41, snippet]. Together these are the natural **gain plus ceiling** pair.
- Where Pit House stores profiles on disk: **not found**. Automatic per-game profile switching: **not documented**.
- Boxflat (unofficial, Linux) applies presets per game automatically, and its presets are 1:1 with Pit House [43].
- MOZA has a C++/C# SDK [42, snippet]. Whether it can set intensity or torque is UNVERIFIED; one developer said several steering setters didn't work.
- G HUB has per-game profiles. A per-game "Strength" setting is UNVERIFIED.
- Thrustmaster "Overall Strength" applies PC-wide. Per-game is UNVERIFIED.
- The games need different rotation: 390° matches SnowRunner's steering animation [10][11], while RoadCraft needs the maximum [13]. Per-game rotation is a real gain for a launcher.

**c) Software wrappers and proxy DLLs**
- FFB Arcade Plugin works by placing `dinput8.dll`, `d3d9.dll` or `xinput1_3.dll` next to an emulator exe, with MinForce/MaxForce on a 0–100 scale [47, snippet].
- There are **no reports for these games**.
- Neither Steam store page lists anti-cheat [49]. SnowRunner ships the EOS SDK for crossplay. Whether either game has EAC or BattlEye is UNVERIFIED, and so is which input API each game uses.
- Feasibility is low, and the risk is unknown.

**d) DirectInput device gain (DIPROP_FFGAIN)**
- Set for the whole device, range 0–10,000. 10,000 means effects play "at face value", and it can be set while the device is acquired [40].
- So it **only scales down and cannot amplify**. A proxy could force 10,000 if the game sets a lower value.
- An outside process cannot override the gain the game sets. This is my inference, UNVERIFIED.

**Recommendation:** use (b) for gain with the Pit House torque limit as the ceiling, plus (a) slider writes.

## 4. Detection
- **Plug-in timing:** nothing says the wheel must be plugged in before launch. One workaround is the reverse: start with the wheel off, then power it on (Dec 2025) [18].
- **Several devices:**
  - A Thrustmaster shifter plugged in stops the wheel being detected [9].
  - Users say SnowRunner "can only use one input at a time" [23].
  - Prompts flip between devices and the mouse gets blocked [22].
  - RoadCraft switches the active device between wheel, pad and keyboard [28][33].
- **After updates:**
  - Settings have been lost since the early-June 2024 update [17].
  - A RoadCraft patch left the accelerator unbound [29].
  - A MOZA R9 with SRP pedals stopped registering after a week [23].
- **Steam Input:** turning it off made a Hori wheel and its gas pedal work [24]. RoadCraft added Steam Input in 2.0 [35]. Disabling it is the common fix [46, snippet].
- **MOZA pedals:** use them through the base [2]. Thrustmaster pedals on their own USB with an R9 got no fix [23].
- **Fanatec:** compatibility mode makes the base show up as a CSW V2.5 (snippet). SnowRunner's list has ClubSport and DD1 but not the CSL DD [1]. RoadCraft 2.0 added the GT DD Pro and CSL Elite [35]. Whether compatibility mode helps SnowRunner is UNVERIFIED.
- **Thrustmaster:** the T300/T150 switch must be in the PC position. The T248 and T128 switch to PC mode on their own (TM KB, snippet).

## 5. Control adaptation (SnowRunner)
- **Preset names in the UI** (2021) [9]:
  - Logitech: G29 (with/without gearbox), G920, G Saitek Farm Sim (with/without side panel), G923 PS4/Xbox (with/without gearbox).
  - Thrustmaster: T-GT, T80, T150, T300, TX (with/without clutch).
  - Fanatec: DD1 PS4/Xbox.
  - Custom, plus MOZA R5 later [23].
- **Internal strings seen in files:** `LogitechG920`, `LogitechG923TrueforcePs4`, `LogitechPs4`, `Custom` [15][16]. Others are UNVERIFIED.
- **Action names:** the Custom entries are named after **gamepad buttons** (`DpadUp…`). Wheel inputs seem to map onto a virtual gamepad layout, not onto named actions. UNVERIFIED. Steering, throttle, brake and clutch axis entries were not seen.
- **Encoding:**
  - `"device":"steering_wheel"` is the only device value seen.
  - Keys 136–139 are the D-pad.
  - My guess: 0–127 buttons, 128–135 axes, 136+ hat. UNVERIFIED.
  - Key order doesn't matter; the game saves keys in a different order each time [15].
  - Inversion is an in-game toggle for throttle, brake and clutch [2]. The key name is UNVERIFIED.
- **Known-good setups:**
  - MOZA R3/R5 with pedals through the base: DirectInput, Custom, bind by moving each control, invert throttle/brake/clutch [2].
  - G29/G920: DirectInput with the G29/G920 preset [10].
  - T248: T150 preset [12].
  - TX/T300: Type Thrustmaster with the TX/T300 preset [11].
  - Fanatec CSL: invert Y [9].
  - RoadCraft: inverts off and Paired Pedals off [13][14].
  - Which DirectInput axis carries which pedal: not found.
- **Gears:** Wheels tab → Defaults → tick "Manual Gearbox With Clutch" [9]. Shifter slots bind to Auto, Low, High and Reverse ranges, not a true H-pattern. There is no sequential up/down, so people bind the paddles to e.g. 1st and Reverse (snippet; thread not opened).
- **Writing the file while the game is closed works:**
  - A 2021 guide edits the file by hand [16].
  - The `.dat` copy fix works [17].
  - Write only while the game is closed, because it rewrites the whole file.
  - The `remote\` folder is Steam Cloud. How Steam handles an outside edit there (overwrite or conflict) is UNVERIFIED. Keep backups and write both locations from B2 below.
- **RoadCraft:** assume you cannot write its files until someone confirms they aren't encrypted [30].

## 6. Secondary controllers
1. **Second device alongside the wheel**
   - **SnowRunner:** the only built-in one is the Logitech/Saitek Heavy Equipment side panel preset [1][9]. A G920 and the Saitek panel "work great individually" but had problems together (2023) [25]. There is no HOTAS or joystick axis support; users map sticks to keys with JoyToKey or AntiMicro [9][26].
   - **RoadCraft:**
     - The FarmStick and Heavy Equipment bundle were not detected in the demo [28].
     - **Patch 7.1 (30 Jun 2026) "Added support for Thrustmaster Farmstick"** [37].
     - The T.16000 works only through JoyToKey, with glitches when switching devices [31].
     - I found nothing on the SimTask Steering Kit, VKB, Virpil, X52/X56 or MOZA AB9.
2. **Actions that can go on it**
   - RoadCraft has "Legacy" and "Default" crane control schemes [35][37]. 8.0 "Improved winch inputs for controller layout" [38].
   - On PC the crane uses mouse click-and-drag [34].
   - No crane, boom or bucket action names are documented in files.
3. **Shared layouts with axis assignments:** none found for either game.
4. **Problems:**
   - The game takes one active device. In Oct 2026 (build 7.4), camera input from a mouse or head tracker stopped the wheel working in RoadCraft [33].
   - Joystick requests remain open [32].
   - Fix: drive with the wheel and run the crane or winch with a gamepad or mouse [26][31].
5. **Device IDs:** only `steering_wheel` has been seen, and the file stores one wheel's VID/PID. Binding two DirectInput devices at once appears unsupported outside the bundle presets. UNVERIFIED.

## 7. Known bugs catalogue

**B1. The wheel takes over the mouse cursor**
- **Game:** SnowRunner.
- **Affected wheels:** G25, G27, G29, G920, G923, T300RS, MOZA R9, R12 and unspecified MOZA wheels.
- **Status:** still present. Last reports Dec 2024–Jan 2025, and no patch note fixes it.
- **Notes:**
  - I found no R3-specific thread and could not search Reddit.
  - Symptom: the cursor snaps to the screen centre on the map, on winch points and in the truck menu.
  - The suspected cause is that the game treats any wheel axis or pedal change as input. That includes small moves caused by FFB or sensor noise.
- **Links:** [19] [20] [21]; related thread [22].
- **Workarounds:**
  - Keep hands off the wheel.
  - Press the brake pedal a few times on the map (worked for 2 users).
  - For winching: e-brake, quick menu, right-click, press gas, then pick the winch point.
  - Tap the throttle.
  - A small deadzone in the wheel software was suggested but not confirmed.
  - "Force Wheel Input Prompts" ON only stops the prompt flicker [22].
  - Bind menu navigation to wheel buttons [2].
- **Automatable:** partially. Show the tips, and consider a small deadzone in the wheel software. The settings key names are UNVERIFIED.

**B2. Settings and bindings not saved**
- **Game / devices:** SnowRunner; all wheels.
- **Status:** present since the early-June 2024 update and still reported Dec 2025.
- **Links:** [17] [18].
- **Workaround (worked for 4 users):** copy `user_profile.cfg`, `user_settings.cfg` and `user_social_data.cfg` from `remote\` to `Documents\My Games\SnowRunner\base\storage\`, renaming `.cfg` to `.dat`. Another option is to power on the wheel after launch.
- **Automatable:** yes, as a copy-and-rename step before launch. The exact Documents root is UNVERIFIED.

**B3. MOZA wheel pulls left**
- **Game:** SnowRunner.
- **Status:** unclear.
- **Links:** [5] [6].
- **Workaround:** DirectInput + Custom. One user confirmed it.
- **Automatable:** partially. Write `"steeringWheelType":2`. Using `"Custom"` as the current preset value is UNVERIFIED.

**B4. MOZA DD periodic pull right off-road**
- **Game:** SnowRunner.
- **Status:** unclear.
- **Link:** [7].
- **Workaround:** none worked.
- **Automatable:** no.

**B5. "Logitech Legacy" type: stiff wheel, no FFB**
- **Game / devices:** SnowRunner; G920 and G29.
- **Status:** partly resolved (2021).
- **Links:** [8].
- **Workaround:** switch Type to DirectInput.
- **Automatable:** yes, with `steeringWheelType:2`.

**B6. Crash after the epilepsy screen with G HUB and DirectInput**
- **Game / devices:** SnowRunner; Logitech wheels with G HUB.
- **Status:** fixed in G HUB 2021.8.792.
- **Link:** [16].
- **Workaround:** update G HUB.
- **Automatable:** yes. Check the G HUB version.

**B7. Wheel not detected while a shifter is plugged in**
- **Game / devices:** SnowRunner; Thrustmaster.
- **Status:** unclear.
- **Link:** [9].
- **Workaround:** unplug the shifter, or map it to keys with AntiMicro.
- **Automatable:** partially. Detect the shifter and warn.

**B8. Pedals on their own USB connection ignored**
- **Game / devices:** SnowRunner; TLCM pedals, TS-XW pedals, MOZA pedals.
- **Status:** unclear.
- **Links:** [2] [9] [23].
- **Workaround:** connect the pedals through the base.
- **Automatable:** partially. Detect and warn.

**B9. Steam Input interference**
- **Games / devices:** both; Hori Truck Control System and gamepads.
- **Status:** unclear.
- **Links:** [24] [46].
- **Workaround:** set Steam Input to off for the game.
- **Automatable:** partially. Tell the user what to change; the Steam config key is UNVERIFIED.

**B10. Gas and brake swapped**
- **Game:** RoadCraft.
- **Status:** fixed in 7.1.
- **Link:** [37].
- **Automatable:** no fix needed now.

**B11. Runaway throttle or stuck reverse with a wheel; input flips between devices**
- **Game / devices:** RoadCraft demo, Feb 2025; Logitech and Thrustmaster wheels.
- **Status:** unclear.
- **Link:** [28].
- **Workarounds:** switch camera and brake hard, or use G HUB's construction-sim profile (one user each).
- **Automatable:** no.

**B12. Camera input blocks the wheel**
- **Game / devices:** RoadCraft; G920 with head tracking.
- **Status:** still present (Oct 2026).
- **Link:** [33]. Version 2.0 fixed a separate wheel-versus-map navigation conflict [35].
- **Automatable:** no.

**B13. Rebinding to Custom unbinds everything**
- **Game:** RoadCraft.
- **Status:** probably fixed in 2.0, which fixed reassignment-to-Custom and axes resetting on reload. UNVERIFIED.
- **Links:** [29] [35].
- **Automatable:** no.

**B14. G29 locked out; Fanatec preset missing type values**
- **Game:** RoadCraft.
- **Status:** fixed in 3.0 (Aug 2025).
- **Link:** [36].
- **Automatable:** no fix needed now.

**B15. Hori Truck Control System axes swapped, no recentre**
- **Game:** SnowRunner.
- **Status:** unclear (Oct–Dec 2024).
- **Link:** [24].
- **Workaround:** AntiMicroX plus reversed axes.
- **Automatable:** no.

**B16. Side panel or stick ignored next to the wheel**
- **Games:** both.
- **Status:** RoadCraft FarmStick fixed in 7.1. Everything else is still present.
- **Links:** [25] [31] [37].
- **Workaround:** JoyToKey key mapping.
- **Automatable:** partially, with a key-mapping profile.

**B17. FFB lost after alt-tab**
- **Game:** SnowRunner.
- **Status:** UNVERIFIED. I saw it only in one comment on a mirror of a Reddit thread, so there is no direct link.

## Sources
[1] https://support.saber.games/hc/en/snowrunner/articles/snow-runner-steering-wheels-3
[2] https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner
[3] https://traxion.gg/delayed-roadcraft-update-adds-moza-steering-wheel-support/
[4] https://hard-drive.net/?p=48046
[5] https://steamcommunity.com/app/1465360/discussions/0/3785877016601688046
[6] https://steamcommunity.com/app/1465360/discussions/0/6458775378485827706/
[7] https://steamcommunity.com/app/1465360/discussions/0/4700161643034820811
[8] https://steamcommunity.com/app/1465360/discussions/0/4811511685077662218
[9] https://steamcommunity.com/app/1465360/discussions/0/4811511685060236713
[10] https://www.briankoponen.com/snowrunner-logitech-g29-g920-settings/
[11] https://www.briankoponen.com/snowrunner-thrustmaster-tx-t300-settings/
[12] https://www.briankoponen.com/snowrunner-thrustmaster-t248-settings/
[13] https://www.briankoponen.com/roadcraft-logitech-g29-g920-settings/
[14] https://www.briankoponen.com/roadcraft-thrustmaster-tx-t300-settings/
[15] https://github.com/ftovaro/snowrunner_save_sync/blob/69144bd018edb670aefe96858a11ed8f313dd212/remote/user_settings.cfg (plus that file's commit history)
[16] https://steamcommunity.com/sharedfiles/filedetails/?id=2539982706
[17] https://steamcommunity.com/app/1465360/discussions/0/4331979689558286381/?ctp=1
[18] https://steamcommunity.com/app/1465360/discussions/0/693120921853127233/
[19] https://steamcommunity.com/app/1465360/discussions/0/5260781909051653689
[20] https://steamcommunity.com/app/1465360/discussions/0/3807281445021611552/
[21] https://steamcommunity.com/app/1465360/discussions/0/595136540368188385/
[22] https://steamcommunity.com/app/1465360/discussions/0/3112530528185695322
[23] https://steamcommunity.com/app/1465360/discussions/0/4522260857739337649
[24] https://steamcommunity.com/app/1465360/discussions/0/4849904631721344512
[25] https://steamcommunity.com/app/1465360/discussions/0/5717866822617386366
[26] https://steamcommunity.com/app/1465360/discussions/0/3415433928538938428
[27] https://community.focus-entmt.com/focus-entertainment/roadcraft/forums/116-general/threads/46431-steering-wheel-support?page=1
[28] https://steamcommunity.com/app/2104890/discussions/0/598519514348459851
[29] https://steamcommunity.com/app/2104890/discussions/0/600779821140754297
[30] https://steamcommunity.com/app/2104890/discussions/0/598519514348430134
[31] https://steamcommunity.com/app/2104890/discussions/0/600779350028080444
[32] https://steamcommunity.com/app/2104890/discussions/0/600771734361091715
[33] https://community.focus-entmt.com/focus-entertainment/roadcraft/ideas/16712-input-mixing
[34] https://community.focus-entmt.com/focus-entertainment/roadcraft/ideas/8826-pc-crane-controls
[35] https://traxion.gg/roadcrafts-2-0-update-adds-photo-mode-and-increased-steering-wheel-support/
[36] https://traxion.gg/new-roadcraft-update-adds-two-new-trucks-and-steering-wheel-fixes/
[37] https://patchbot.io/games/roadcraft/articles/685-patch-71-vehicle-mod-editor
[38] https://patchbot.io/games/roadcraft/articles/2060-update-80-patch-notes
[39] https://digistatement.com/roadcraft-save-file-config-file-location-where-is-it/
[40] https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417929(v=vs.85)
[41] https://us.mozaracing.com/blogs/blog/moza-pit-house-force-feedback-settings-guide (snippet)
[42] https://mozaracing.com/pages/sdk (snippet)
[43] https://github.com/Lawstorant/boxflat
[44] https://support.logi.com/hc/en-ca/articles/15583220063255 (snippet)
[46] https://primagames.com/tips/how-to-fix-roadcraft-controller-issues (snippet)
[47] https://forum.arcadecontrols.com/index.php/topic,157734.0.html (snippet)
[49] https://store.steampowered.com/app/1465360/ and https://store.steampowered.com/app/2104890/

