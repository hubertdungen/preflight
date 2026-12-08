<!-- Raw research report collected for Preflight on 7 Dec 2026. Web research only; items marked UNVERIFIED were not confirmed. -->
## Preflight known-bugs catalogue (research run 2026-12-07)

**What I could reach.**
- **Reddit:** I couldn't read Reddit. old.reddit.com is blocked for fetching, and `site:reddit.com` searches returned no Reddit pages, so there are no Reddit links.
- **Blocked sites:** Frontier forums, the Bohemia tracker, steamdb, RSI support and the NaturalPoint forum (which now redirects to Discord) could not be opened. Items from those sites rest on search-result text only.
- **Link tags:** (R) means I opened and read the page. (S) means I only saw it in search results.
- **File keys:** Any file key or path I couldn't confirm in a source is marked UNVERIFIED.
- **Dates:** forum dates are as shown on the page, and "2026" dates are current.

---

## War Thunder (Gaijin launcher and Steam 236390)

**WT-1 BattlEye blocks the head-tracking DLL (NPClient64.dll)**
- **Setup:** opentrack, HeadTrack, TrackIR.
- **Status:** Still present and intermittent. Reports run from Dec 2024 to Oct 2026, and a Sep 2026 reply says it is "still not fixed". No Gaijin fix.
- **Links:** https://forum.warthunder.com/t/battleye-may-have-prevented-opentrack-from-running/194910 (R) · https://forum.warthunder.com/t/issues-with-battleye-blocking-opentrack/357200 (R) · https://forum.warthunder.com/t/battleye-anti-cheat-system-blocks-headtrack-23-06/335701 (R)
- **Fix:**
  - Start opentrack before the game, then restart the game if it is blocked.
  - Update old opentrack installs.
  - Launch `beac_wt_mlauncher.exe`.
  - One Oct 2026 user cured it by launching once on a different network. That is a single report.
- **Automatable: partially.** The launcher can enforce "tracker running, then game", check the opentrack version and offer a relaunch. It cannot whitelist the DLL.

**WT-2 Head-movement axes and keybinds stop working while opentrack or TrackIR is installed**
- **Setup:** Any PC with NaturalPoint/NPClient registry entries, even when the tracker isn't running. Seen in Sim battles.
- **Status:** Still present (Feb 2025 to May 2026). No Gaijin reply.
- **Links:** https://forum.warthunder.com/t/what-to-do-if-in-the-settings-in-simulator-battles-the-head-movement-up-and-down-left-to-right-does-not-work/211272 (R) · https://forum.warthunder.com/t/why-do-head-movement-keybinds-not-work-when-opentrack-is-installed/327783 (R)
- **Fix:** Back up and delete `HKCU\Software\NaturalPoint`, or move opentrack out of Program Files, or uninstall it.
- **Automatable: yes.** For profiles without head tracking, export and remove `HKCU\Software\NaturalPoint` before launch and restore it on exit.

**WT-3 Bindings reset or scrambled on relaunch with several devices**
- **Setup:**
  - Virpil stick, throttle and pedals: buttons saved as C2/C3 come back as C1.
  - VKB with Virpil T50: bindings show "(Device Off)" and the twist axis gets stolen.
  - WinWing F-16EX with Orion 2.
- **Status:** Still present (May to Jul 2026). No official reply.
- **Links:** https://forum.warthunder.com/t/virpil-3-controller-hotas-setup-controls-not-saving-between-sessions-in-war-thunder/324150 (R) · https://forum.warthunder.com/t/winwing-f-16ex-orion-2-joystick-controls-resetting-every-time-war-thunder-is-launched/61887 (S) · https://forum.warthunder.com/t/control-bindings-reset-to-default/90869 (R)
- **Fix:**
  - WinWing: start the game with the devices unplugged, load the controls file, then plug them in.
  - Export controls often and keep the copy outside the game folder.
  - Routing through vJoy and HidHide did **not** help; all buttons then showed as C1.
- **Automatable: partially.**
  - Back up and restore `Documents\My Games\WarThunder\Saves\<id>\production\machine.blk`. A forum post says it holds the controls (https://forum.warthunder.com/t/how-to-backup-option-settings/83420 (S)). UNVERIFIED for the current build.
  - Plugging devices in after launch cannot be automated, apart from toggling USB devices.

**WT-4 Controller prompt and gamepad mode take over**
- **Setup:** Joystick inputs appear as Xbox glyphs after a Steam/ROG Ally gamepad session. Answering "keyboard" to the "controller connected" prompt reset the binds.
- **Status:** Unresolved (2023 to Dec 2024).
- **Links:** https://forum.warthunder.com/t/pc-client-stuck-in-gamepad-mode-showing-all-joystick-inputs-as-gamepad-buttons/10043 (R) · https://forum.warthunder.com/t/control-bindings-reset-to-default/90869 (R)
- **Fix:** No reliable fix. Unplug the pad and turn off "Gamepad User Interface".
- **Automatable: partially.** Hide pads with HidHide while a HOTAS profile is active, and turn off Steam Input for 236390.

**WT-5 Ultrawide and triple screens: forced stretch beyond 27:9, HUD clipped under Surround, config.blk overwritten**
- **Setup:** 5120x1440 (Neo G9) and 3x4K Surround at 11520x2160.
- **Status:** Still present (Jan to Feb 2026).
- **Links:** https://forum.warthunder.com/t/war-thunder-forces-stretched-scaling-in-fullscreen-modes/299272 (R) · https://forum.warthunder.com/t/overlay-clipping-with-3x4k-monitors-using-11520x2160-resolution-with-nvidia-surround/200461 (S) · https://forum.warthunder.com/t/changes-in-config-blk-are-overwritten-and-effectively-erased-by-the-game-at-launch/237238 (S)
- **Fix:** Create a custom 4318x1440 resolution (just under 21:9) in the NVIDIA control panel. Run fullscreen-windowed, set the resolution in `config.blk` and make the file read-only.
- **Automatable: yes.** Write `resolution:t="4318 x 1440"` in `config.blk` (game root) and set it read-only. Users quote `mode:t` and `windowed:b`; the `fullscreenwindowed` value is UNVERIFIED. Creating the GPU custom resolution is partial (vendor API).

**WT-6 DualSense on PC — UNVERIFIED as a War Thunder bug**
- Only "how do I bind it" threads exist. Sony's advice is USB and Steam Input off.
- **Link:** https://forum.warthunder.com/t/key-binding-for-dualsense-on-pc/157924 (S)
- **Automatable: partially** (Steam Input per game).

---

## X4: Foundations (392160)

**X4-1 Devices without both X and Y axes are not listed**
- **Setup:** Button panels, pedals, throttles. Six Virpil devices showed as three. Ace Torq pedals slaved to a WarBRD-D were missing.
- **Status:** Still present (7.x, Nov 2025).
- **Links:** https://forum.egosoft.com/viewtopic.php?p=5225511 (R) · https://forum.egosoft.com/viewtopic.php?p=4794299 (S)
- **Fix:** In VPC Configuration, rename or add virtual X and Y axes. This failed for the second user.
- **Automatable: partially.** Detect devices lacking X/Y and warn, or merge them into one vJoy device with HidHide hiding the originals.

**X4-2 HOTAS throttle hijacks menus: lists jump to top, dropdowns close, cursor wanders or the map pans**
- **Setup:** X52 Pro and other HOTAS, worse with gamepad mode on.
- **Status:** Long-standing (2018 to 2020 threads). A 2025 Reddit post appeared only via a mirror and was not read.
- **Links:** https://forum.egosoft.com/viewtopic.php?p=4930776 (R) · https://forum.egosoft.com/viewtopic.php?p=4757379 (S) · https://forum.egosoft.com/viewtopic.php?p=4763804 (S)
- **Fix:** Turn gamepad mode OFF, clear the "emulated mouse" axes, unbind the whole "Menus – Analog" section, and set deadzone to 5%.
- **Automatable: yes.** Strip the analog menu and emulated-mouse entries from `inputmap.xml` (Documents\Egosoft\X4\<id>\) and set gamepad mode off. The XML node and config key names are UNVERIFIED.

**X4-3 Steam Input hides or duplicates joysticks**
- **Status:** Listed in Egosoft's official known-issues post.
- **Link:** https://forum.egosoft.com/viewtopic.php?p=4756836 (R)
- **Fix:** Turn off Steam Input for X4.
- **Automatable: partially.** Steam's per-game setting lives in `userdata\<id>\config\localconfig.vdf`, probably `UseSteamControllerConfig` (UNVERIFIED). Steam must be closed while editing.

**X4-4 Head tracking: view keeps auto-recentring with freetrack output; menus flicker with TrackIR**
- **Status:** Still present (Dec 2024 to Dec 2025, 7.50 beta).
- **Links:** https://forum.egosoft.com/viewtopic.php?p=5265960 (R) · https://steamcommunity.com/app/392160/discussions/0/3818531444656189844 (R)
- **Fix:** Set opentrack output to "UDP over network" at 127.0.0.1:4242, and in-game enable Settings → Controls → "OpenTrack support". Ctrl+T toggles tracking if menus flicker.
- **Automatable: yes.** Ship an opentrack profile with UDP output to 127.0.0.1:4242. The in-game toggle's config key is UNVERIFIED.

**X4-5 A joystick button bound twice fires both actions when the modifier is held (7.10)**
- **Setup:** Two T16000M sticks.
- **Status:** Unclear. A moderator moved it to tech support in Aug 2024, and no developer has replied.
- **Link:** https://forum.egosoft.com/viewtopic.php?p=5244856 (R)
- **Fix:** Map those functions to keyboard keys in Joy2Key.
- **Automatable: partially** (keyboard-emulation profile).

**X4-6 Triple screens: UI stretched across three monitors; map overlay missing under Surround**
- **Status:** UNVERIFIED for 7.x. The reports date from 2018 to 2021.
- **Links:** https://forum.egosoft.com/viewtopic.php?p=4791627 (S) · https://www.nexusmods.com/x4foundations/mods/447 (S)
- **Fix:** Play at 1920x1080 or 2560x1080, or use the Nexus HUD-alignment mod.
- **Automatable: partially** (set the resolution and install the mod).

---

## Star Citizen (RSI Launcher)

**SC-1 Joystick order (js1/js2…) swaps between sessions or when devices are added**
- **Setup:** HOSAS, vJoy/Joystick Gremlin, pedals and button boxes. Analog keyboards such as Wooting enumerate as **four** controllers and push the sticks down to js3 or later.
- **Status:** Still present. No fix from Cloud Imperium.
- **Links:** https://subs-curated-bindings.github.io/docs/troubleshooting/ (R) · https://support.robertsspaceindustries.com/hc/en-us/articles/360000183328 (S) · https://robertsspaceindustries.com/spectrum/community/SC/forum/50174/thread/hosas-device-id-changing-between-sessions-anyone-e (title only)
- **Fix:** Run `pp_resortdevices joystick 1 2` in the console; it persists until settings reset. Hide the analog keyboard in HidHide. Don't swap js numbers in the exported XML.
- **Automatable: yes.**
  - Use HidHide to fix which devices are visible, and require all devices to be plugged in before launch.
  - Optionally rewrite the `<options type="joystick" instance="N" Product=…>` entries in `LIVE\user\client\0\Profiles\default\actionmaps.xml` (attributes UNVERIFIED).
  - Whether `pp_resortdevices` works from USER.cfg is UNVERIFIED.

**SC-2 Bindings lost after a patch or USER-folder wipe; loading a profile strips the `vehicle_mfd` action map**
- **Status:** Still present.
- **Links:** https://subs-curated-bindings.github.io/docs/known-issues/ (R) · https://robertsspaceindustries.com/spectrum/community/SC/forum/50174/thread/seeking-guidance-properly-save-control-mappings-be (S)
- **Fix:** Export layouts to `LIVE\USER\Client\0\Controls\Mappings` and copy them outside the install. Reimport after patching, and run the community MFD fix script.
- **Automatable: yes.** Back up `actionmaps.xml` and the Mappings folder before every launch, detect a build change, and restore.

**SC-3 vJoy or a stick shows up as an Xbox controller; double input makes the ship drift**
- **Setup:** Devices with X Rotation / Y Rotation axes enabled, or physical and virtual sticks both visible to the game.
- **Status:** Ongoing setup trap, not a patchable bug.
- **Links:** https://robertsspaceindustries.com/spectrum/community/SC/forum/50174/thread/joystick-gremlin-joystick-configuration-tool (S) · https://subs-curated-bindings.github.io/docs/troubleshooting/ (R)
- **Fix:** Untick Rx/Ry on the vJoy devices and hide the physical sticks with HidHide. `joy.cpl` should then list only the vJoy devices.
- **Automatable: yes** (vJoyConfig and the HidHide command-line tool).

**SC-4 TrackIR not detected: head tracking is off by default; TrackIR 5.5.0 triggered an EAC DLL alert**
- **Status:**
  - The 5.5.0 problem was fixed in a later TrackIR release; the version number is UNVERIFIED.
  - Admin-mode and settings causes continue.
  - "Recenter fails" was reported on TrackIR 5.5.1.
- **Links:** https://forums.naturalpoint.com/viewtopic.php?p=86557 (S) · https://forums.naturalpoint.com/viewtopic.php?p=86710 (S) · https://robertsspaceindustries.com/spectrum/community/SC/forum/50174/thread/track-ir-suddenly-stopped-working-disappointed (S)
- **Fix:** In game options set head-tracking source to TrackIR, enable it and bind the toggle key. Run the tracker before the game at the same privilege level. Roll 5.5.0 back to 5.4.2.
- **Automatable: partially.** Launch order and privilege matching can be enforced. The `attributes.xml` keys for the head-tracking source are UNVERIFIED.

**SC-5 Triple and super-ultrawide: edges stretched, UI spans all screens, the game wants the primary monitor**
- **Setup:** 5760x1080 Surround, 5120x1440, mixed 27/49/27 setups.
- **Status:** Still present. No multi-viewport support found.
- **Links:** https://robertsspaceindustries.com/spectrum/community/SC/forum/50264/thread/triple-monitor-thread-tips-and-tricks (S) · https://robertsspaceindustries.com/spectrum/community/SC/forum/3/thread/super-ultra-wide-stretching (S) · https://robertsspaceindustries.com/spectrum/community/SC/forum/50264/thread/27-49-27-help (S)
- **Fix:** Lower the FOV, set the resolution in USER.cfg, and make the target display the Windows primary.
- **Automatable: partially.** Write `r_Width=5760`, `r_Height=1080` and `r_FullscreenWindow` in `LIVE\USER.cfg` (seen in a forum post), and temporarily set the primary display.

**SC-6 Device and button limits — UNVERIFIED**
- Community posts claim a 50-button limit per device, and that axis-invert options appear for only about four devices.
- **Link:** https://robertsspaceindustries.com/spectrum/community/SC/forum/50264/thread/current-controller-limitations (S)
- **Automatable: partially** (split large devices into vJoy devices).

**SC-7 Stuck keys and dead overlay hotkeys after alt-tab — UNVERIFIED as Star Citizen-specific**
- **Link:** https://robertsspaceindustries.com/spectrum/community/SC/forum/51473/thread/keyboard-inputs-sticking-only-in-star-citizen (S)
- **Automatable: no.**

---

## Shadows of Doubt (986130). Only three solid items found.

**SoD-1 No mouse cursor in menus, or mouse look dead, when a HOTAS, wheel, VR or other controller is connected**
- **Status:** Still present at least through build 33.15 (reported again in 2024). No developer reply.
- **Link:** https://steamcommunity.com/app/986130/discussions/0/3828665107793360604 (R)
- **Fix:** Unplug every game controller, or plug in a pad and set the controls to keyboard and mouse, or turn the Steam overlay on. Turning Steam Input off did **not** help.
- **Automatable: yes.** Hide all non-essential game controllers with HidHide for this game, and make sure the Steam overlay is on.

**SoD-2 Game launches on the second monitor, and the fix resets on every launch**
- **Setup:** Two monitors, sometimes with different resolutions.
- **Status:** Still present (Jul 2023, Apr 2024).
- **Link:** https://steamcommunity.com/app/986130/discussions/0/3811785047379681573 (R)
- **Fix:** Switch to windowed mode, move the window with Win+Shift+Arrow, then return to fullscreen.
- **Automatable: partially.** Options are the Unity `-monitor N` launch argument, the Unity settings in the registry (`HKCU\Software\ColePowered Games\Shadows of Doubt`, `UnitySelectMonitor_h…`), or temporarily changing the primary display. The first two are UNVERIFIED for this game.

**SoD-3 Controller and Steam Deck: touch or keys flip the input mode, D-pad up is double-bound, right stick dies on the Case Board**
- **Status:** Unclear. The reports are from 2023, and 1.0 added a virtual cursor and simplified controls.
- **Links:** https://steamcommunity.com/app/986130/discussions/0/3829791550535951919 (R) · https://steamdeckhq.com/news/shadows-of-doubt-better-controller-support-for-1-0/ (S)
- **Fix:** Turn on "Autodetect Keyboard/Controller" and remap.
- **Automatable: no** (only via a Steam Input layout).

**Not found:** Shadows of Doubt-specific reports on PlayStation pads, ultrawide/FOV or head tracking (no link found).

---

## SpaceBourne 2 (1646850). Sparse; most threads are from 2023 Early Access.

**SB2-1 HOTAS mode falls back to keyboard and mouse after loading a save, after jumps, or on any key or mouse press**
- **Setup:** X52 Pro, X56, Virpil.
- **Status:** Unclear. No developer reply or confirmed fix.
- **Links:** https://steamcommunity.com/app/1646850/discussions/0/3839927185114794106 (R) · https://steamcommunity.com/app/1646850/discussions/0/3823032780409145677 (R)
- **Fix:** Reselect HOTAS in Controls after each load, and avoid touching the keyboard.
- **Automatable: partially.** Send unmappable actions through Joystick Gremlin or vendor software as keyboard presses. The mode itself cannot be forced.

**SB2-2 More than 16 keyboard actions can't be mapped to HOTAS (missing from the input manager)**
- **Link:** https://steamcommunity.com/app/1646850/discussions/0/3823032780409145677 (R)
- **Fix:** Use HidHide, vJoy and Joystick Gremlin keyboard macros.
- **Automatable: partially.**

**SB2-3 HOTAS not recognised or disconnecting; multi-device HOTAS limited**
- **Setup:** HOTAS X, X56 and some gamepads not recognised; a T16000M drops out after minutes.
- **Multi-device limit — UNVERIFIED:** A steamdb search result says patch 5.1.0 "temporarily limited" multi-device HOTAS while it added gamepad support. I didn't pin down the exact page.
- **Link:** https://steamcommunity.com/app/1646850/discussions/0/3823032780409145677 (R)
- **Automatable: yes.** Merge everything into one vJoy device and hide the physical devices.

**SB2-4 Gamepad (Xbox Elite 2): unresponsive or oversensitive, no rebinding**
- **Status:** Reported 2023; unresolved in the thread.
- **Link:** https://steamcommunity.com/app/1646850/discussions/0/3771239453241289304 (R)
- **Fix:** Either turn Steam Input off and use native XInput, or set Steam's per-game layout to gamepad. Set sensitivity to the minimum.
- **Automatable: partially** (Steam Input per game).

**SB2-5 Blurry HUD icons on ultrawide or 4K**
- **Link:** https://steamcommunity.com/app/1646850/discussions/0/3789255198747916246 (R)
- **Fix:** Settings → Interface → turn on "Disable HUD Long Shadow". Save first; it crashed the game for one user.
- **Automatable: partially.** Where the setting is stored is UNVERIFIED.

**Not found:** TrackIR or opentrack support for SpaceBourne 2 (no link found, UNVERIFIED).

---

## Elite Dangerous (359320)

**ED-1 Custom bindings silently dropped: "Failed to find GUID for device"**
- **Trigger:** Device IDs change after firmware or vendor-software updates or a device swap.
- **Status:** Still present.
- **Links:** https://forums.frontier.co.uk/threads/fixing-disappearing-custom-binds-due-to-failed-to-find-guid-for-device-bind-loading-error.631419 (S) · https://forums.frontier.co.uk/threads/hotas-used-to-work-perfectly-elite-now-refuses-to-see-it.638487/latest (S)
- **Fix:** Read `%LOCALAPPDATA%\Frontier Developments\Elite Dangerous\Options\Bindings\BindingLoadingErrors.log`. Change the old device IDs to the new ones in `Custom.4.x.binds`, or restore the `.backup` copies.
- **Automatable: yes.** Parse the log, map old IDs to new ones and rewrite the `Device=` attributes, with a backup first. The exact attribute format is UNVERIFIED.

**ED-2 Binds or preset revert if a device was unplugged at launch (StartPreset gets rewritten)**
- **Links:** https://forums.frontier.co.uk/threads/is-there-a-way-to-tell-the-game-with-which-bindings-to-launch.639474/post-10670073 (S) · https://forums.frontier.co.uk/goto/post?id=5814970 (S)
- **Fix:** Plug in all devices before launch, make `StartPreset.4.start` read-only, and keep a renamed copy of the binds file.
- **Automatable: yes.** Check device presence before launch, write `StartPreset.4.start` and set it read-only.

**ED-3 opentrack shows "Unknown game"; freetrack is not picked up**
- **Links:** https://www.github.com/opentrack/opentrack/wiki/common-issues (R) · https://forums.frontier.co.uk/threads/opentrack-not-working.571753 (S)
- **Fix:**
  - Select freetrack output in opentrack.
  - Install opentrack at a drive root such as `C:\opentrack` (the wiki says this one isn't opentrack's fault).
  - Run the game and the tracker at the same privilege level.
  - One user had to install TrackIR on C:.
- **Automatable: yes** (install-path check, matching privilege levels, opentrack profile).

**ED-4 Odyssey on foot: head tracking pulls the view away from the aiming reticle and HUD**
- **Status:** Still present. No fix found.
- **Links:** https://forums.frontier.co.uk/goto/post?id=9200536 (S) · https://forums.frontier.co.uk/threads/track-ir-and-ground-gameplay.601424 (S)
- **Fix:** Pause tracking with a hotkey while on foot.
- **Automatable: partially.** Watch the game's `Status.json` for the on-foot flag and pause opentrack automatically (flag detail UNVERIFIED).

**ED-5 PS5 pad gives no input with Steam Input on, and isn't detected with it off**
- **Status:** Aug 2024. Fixed for one user only by a Steam reinstall, which is risky.
- **Links:** https://steamcommunity.com/app/359320/discussions/8/4509878102695664817 (R) · https://forums.frontier.co.uk/threads/dual-sense-edge-and-steam.629297 (S)
- **Automatable: partially** (Steam Input per game).

**ED-6 Triple screens: stretched side views, menus and HUD oversized**
- **Links:** https://forums.frontier.co.uk/goto/post?id=8730293 (S) · https://forums.frontier.co.uk/threads/triple-monitor-support.614368 (S)
- **Fix:** Use the minimum FOV, a bezel-corrected resolution, or a window spanning all three screens.
- **Automatable: partially.** Settings live in `Options\Graphics\DisplaySettings.xml`; the key names are UNVERIFIED.

**ED-7 Alt-tab: keys dead while the window looks focused but isn't; Odyssey borderless intermittently "not responding"**
- **Links:** https://forums.frontier.co.uk/threads/elite-dangerous-becomes-unresponsive-to-input-if-i-alt-tab-away-from-it-to-another-app.276130 (S) · https://forums.frontier.co.uk/threads/elite-dangerous-odyssey-executable-is-not-responding.612144 (S)
- **Fix:** Press Esc once and click into the window.
- **Automatable: partially** (launcher forces focus after launch or on a hotkey).

**ED-8 32-button limit per device (Virpil throttles) — UNVERIFIED**
- A forum claim says the limit comes from the Windows API. I couldn't pin down the link.

---

## Arma 3 (107410)

**A3-1 BattlEye blocks NPClient64.dll and freetrackclient64.dll (opentrack and TrackIR)**
- **Status:** Tickets still open (Sep 2024). TrackIR was blocked from Feb 2025.
- **Links:** https://feedback.bistudio.com/T184759 (S) · https://feedback.bistudio.com/T183645 (S) · https://forums.naturalpoint.com/viewtopic.php?p=89119 (S)
- **Fix:** Play with BattlEye off (single player or non-BattlEye servers). The 32-bit client, which uses NPClient.dll, historically worked; whether it is still available is UNVERIFIED.
- **Automatable: partially.** Offer a "no BattlEye" launch of `arma3_x64.exe` instead of the BattlEye launcher (exe names UNVERIFIED).

**A3-2 Game switches itself to triple-head mode and squeezes the UI into the middle third**
- **Setup:** Includes 3840x1080. Setting `tripleHead=0` caused mouse problems for one user.
- **Links:** https://feedback.bistudio.com/T144894 (S) · https://steamcommunity.com/app/107410/discussions/17/2965016081077869097 (S) · https://feedback.bistudio.com/T159863 (S)
- **Fix:** Set `tripleHead=0` in the profile file under Documents.
- **Automatable: yes.** Set `tripleHead` to 0, or 1 for real triple screens, in `<name>.Arma3Profile` (exact folder UNVERIFIED).

**A3-3 HOTAS appears in the main-menu Controls list but vanishes once a mission or editor loads; older devices disappear**
- **Links:** https://feedback.bistudio.com/T82507 (S, closed as a duplicate of the next) · https://feedback.bistudio.com/T73283 (S)
- **Fix:** Turn off Xbox, PS4 and generic controller support, plug everything in before launch, do a full restart, and never hot-plug.
- **Automatable: partially** (device check before launch).

**A3-4 Controllers disabled in the menu still send input and restrict the active stick**
- **Links:** https://feedback.bistudio.com/T119742 (S) · https://feedback.bistudio.com/T164915 (S)
- **Fix:** Load the "Arma 3 Apex" default preset and remap.
- **Automatable: yes** (hide unused devices with HidHide).

**A3-5 TrackIR stops responding until it is toggled**
- **Link:** https://feedback.bistudio.com/T82566 (S)
- **Fix:** Toggle TrackIR in Controls, or restart the tracker.
- **Automatable: partially** (restart the tracker before launch).

**A3-6 Alt-tab latches Tab/Shift and the mouse escapes to another monitor — UNVERIFIED**
- Mostly 2013–2021 tracker reports; I didn't match a link to this exact symptom.
- **Fix:** Use borderless mode and press the stuck key again.

---

## Patterns worth building into Preflight

1. **Launch order and privilege:** start the tracker first, then the game, at the same elevation. This addresses WT-1, SC-4 and ED-3.
2. **HidHide device cloaking per game profile:** fixes SoD-1, A3-4, WT-4 and SC-3.
3. **Steam Input toggle per game:** helps X4-3, ED-5 and SB2-4.
4. **Back up bindings before each launch and restore after a patch:** covers SC-2, ED-1/ED-2 and WT-3.
5. **Remove and restore the NaturalPoint registry key** for profiles without head tracking: fixes WT-2.
6. **Read-only or forced config keys:** War Thunder `config.blk`, Elite `StartPreset.4.start`, Arma `tripleHead`.
