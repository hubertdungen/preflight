<!-- Raw research report collected for Preflight on 7 Dec 2026. Web research only; items marked UNVERIFIED were not confirmed. -->
# DCS World research for the Preflight launcher (checked 7 Dec 2026)

**How I sourced this.** Current DCS is 2.9.32.30490, released 26 Nov 2026 ([changelog](https://www.digitalcombatsimulator.com/en/news/changelog/)). forum.dcs.world and the DCS user-files site refused direct fetches (HTTP 403), so every forum claim below comes from search-result excerpts. I could not read those threads in full. ED changelogs, Microsoft docs, GitHub, the Heatblur manual and FlyAwaySimulation pages were fetched directly. I did not modify any files.

## 1. Install and detection

**Standalone, registry**
- The install path is stored as the `Path` value under `HKCU\Software\Eagle Dynamics\DCS World`. Legacy beta installs use `HKCU\Software\Eagle Dynamics\DCS World OpenBeta`. ([forum 133278](https://forum.dcs.world/topic/133278-missing-hkey_current_usersoftwareeagle-dynamicsdcs-world-not-fixed-with-repair/), [forum 342799](https://forum.dcs.world/topic/342799-how-do-i-change-the-path-for-dcs-installation))
- One user describes the updater's lookup order as: `dcs_local_source.txt`, then the OpenAlpha key, then OpenBeta, then stable. UNVERIFIED.
- Users report the key can be missing, and a repair does not recreate it. Always check that `bin\DCS.exe` exists before trusting the key. The EMFT tool does this. ([EMFT source](https://raw.githubusercontent.com/132nd-etcher/EMFT/master/emft/core/filesystem/dcs_installs.py))
- Default install folders are `C:\Program Files\Eagle Dynamics\DCS World` and `...\DCS World OpenBeta`. Users can choose another location.

**Steam (app 223750)**
- The exe is at `<library>\steamapps\common\DCSWorld\bin\DCS.exe`. ([forum 276699](https://forum.dcs.world/topic/276699-fresh-install-of-dcs-world-is-broken), [MOOSE tips](https://flightcontrol-master.github.io/MOOSE/beginner/tipps-and-tricks.html))
- To find it, read Steam's `libraryfolders.vdf` and `appmanifest_223750.acf`. This is the standard Steam pattern. It is UNVERIFIED for DCS, and so is any ED registry key on Steam installs.
- A 2024 Steam thread says Steam ignored arguments passed through `steam.exe`. ([Steam thread](https://steamcommunity.com/app/223750/discussions/0/4301571777486010728))
- ED says the Steam and standalone editions can both be installed without conflict. Modules bound from Steam to an ED account work only in standalone. ([ED Steam FAQ](https://www.digitalcombatsimulator.com/en/support/faq/steam/))

**bin vs bin-mt**
- DCS 2.9.8.1107 (30 Sep 2024) removed the single-thread build. `bin` now holds the multithreaded build, and `bin-mt` ("mt-bin" in the notes) is a duplicate kept "for backward compatibility with shortcuts" that "will be removed soon". ([changelog](https://www.digitalcombatsimulator.com/en/news/changelog/release/2.9.8.1107))
- In Oct 2025 and Mar 2026, ED staff advised against deleting it and said it would be removed later. ([forum 386727](https://forum.dcs.world/topic/386727-dcs-mt/), [forum 380780](https://forum.dcs.world/topic/380780-multi-thread-question/))
- I found no removal note up to 2.9.32. Launch `bin\DCS.exe`. Treat `bin-mt` as optional.
- Older advice that "bin = single-thread" dates from before Sep 2024 and is obsolete.

**Starting DCS from outside**
- `--force_enable_VR` and `--force_disable_VR` go on `bin\DCS.exe`. They override the VR setting in options. ([forum 180427](https://forum.dcs.world/topic/180427-starting-dcs-in-vr-non-vr-without-having-to-switch))
- `--no-launcher` skips the launcher, but the only sources are third-party (a Lutris script and Bailey's Shortcut Generator). UNVERIFIED as an official flag. ([Lutris](https://lutris.net/games/install/39424/view), [Shortcut Generator](https://digitalcombatsimulator.com/en/files/3319775))
- I found no evidence of a `-w` flag.
- The new launcher arrived in 2.9.6 (July 2024). ([changelog](https://www.digitalcombatsimulator.com/en/news/changelog/release/2.9.6.57650)) A forum post mentions a Misc option, "Launcher on start". UNVERIFIED.
- Updater commands, run from `bin`:
  - `DCS_updater.exe repair` and `cleanup` are official. ([ED FAQ](https://www.digitalcombatsimulator.com/en/support/faq/repair/))
  - `--quiet update` and `update <version>@<branch>` come from forum posts only. ([forum 205482](https://forum.dcs.world/topic/205482-dcs-world-updater-unattend-aka-silent))
- 2.9.29.27468 (Sep 2026) fixed problems with the "Start Here" window on Steam and some multi-monitor setups. ([changelog](https://www.digitalcombatsimulator.com/en/news/changelog/release/2.9.29.27468/))

**Saved Games\DCS vs DCS.openbeta**
- OpenBeta was merged into the main branch in 2.9.2 (Feb 2024). Old installs keep the "OpenBeta" folder name. ([forum 344549](https://forum.dcs.world/topic/344549-new-openbeta-merge-question))
- The folder is chosen by `dcs_variant.txt` in the install root. If it contains `X`, DCS uses `Saved Games\DCS.X`. If the file is missing or empty, DCS uses `Saved Games\DCS`. ([forum 343996](https://forum.dcs.world/topic/343996-installation-stable-vs-open-beta-folders-structure-in-saved-games), [forum 344194](https://forum.dcs.world/topic/344194-dcs-stable-on-steam-but-using-saved-games-beta-folder))
- Users report updates changing which folder is used. Steam and standalone share `Saved Games\DCS` unless a variant file is present.

**Redirected or OneDrive folders**
- Windows defines the Saved Games folder as `FOLDERID_SavedGames` `{4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4}`, default `%USERPROFILE%\Saved Games`. ([Microsoft](https://learn.microsoft.com/en-us/windows/win32/shell/knownfolderid))
- OneDrive Known Folder Move covers Desktop, Documents and Pictures, not Saved Games. ([Microsoft](https://learn.microsoft.com/sharepoint/redirect-known-folders))
- One forum report says DCS fell back to `Documents\My Games\...` when it could not find Saved Games. That fallback could end up inside OneDrive. ([forum 270361](https://forum.dcs.world/topic/270361-saved-games-not-working-anymore-after-hardware-change-and-copying-dcs-onto-ssd))
- Whether DCS follows a user's Location-tab redirect is UNVERIFIED. One user reports DCS kept using the old path after a move.
- Recommendation: resolve the path with `SHGetKnownFolderPath`, also check the My Games fallback, and confirm by finding the newest `Logs\dcs.log`.

## 2. Triple screens

**Files**
- Stock presets are in the install folder's `Config\MonitorSetup`. Don't edit them.
- Custom files go in `Saved Games\DCS\Config\MonitorSetup\` (adjust for the variant). They survive updates. ([Heatblur F-4E manual](https://f4.manuals.heatblur.se/dcs/screen_export.html), [FlyAway guide](https://flyawaysimulation.com/ask/answers/set-up-triple-monitors-dcs-world/))
- Each file has a `name` field, which is what the dropdown shows.
- `UIMainView` and `GU_MAIN_VIEWPORT` keep menus and the radio UI on the centre screen. ([Hoggit](https://wiki.hoggitworld.com/view/Exporting_MFCD_Displays))

**Minimal 3-screen example**
I assembled this from the sources' fragments and have not tested it:
```lua
_ = function(p) return p end
name = _('Preflight 3 screens')
Description = 'Left/Center/Right'
Viewports = {
  Left   = { x = 0,                  y = 0, width = screen.width/3, height = screen.height, viewDx = -1, viewDy = 0, aspect = (screen.width/3)/screen.height },
  Center = { x = screen.width/3,     y = 0, width = screen.width/3, height = screen.height, viewDx =  0, viewDy = 0, aspect = (screen.width/3)/screen.height },
  Right  = { x = screen.width*2/3,   y = 0, width = screen.width/3, height = screen.height, viewDx =  1, viewDy = 0, aspect = (screen.width/3)/screen.height },
}
UIMainView = Viewports.Center
GU_MAIN_VIEWPORT = Viewports.Center
```

**options.lua** (`Saved Games\DCS\Config\options.lua`, inside `["graphics"]`)
- `["multiMonitorSetup"]` defaults to `"1camera"`. The value appears to be the preset's file name without `.lua`. UNVERIFIED for custom files.
- `["width"]=7680`, `["height"]=1440`, `["fullScreen"]=false`, `["aspect"]=5.333333`. ([Hoggit](https://wiki.hoggitworld.com/view/Exporting_MFCD_Displays), [forum 50693](https://forum.dcs.world/topic/50693-multi-monitor-set-up-guide-amp-help-unofficial/page/41))
- Forum reports say multi-monitor fullscreen can fail or fall back to windowed, so prefer `fullScreen=false`.
- The window position lives elsewhere: `windowPlacement` (x, y, w, h, plus a `monitors` table since 2.8.1) in `Saved Games\DCS\appSettings.lua`. ([forum 331228](https://forum.dcs.world/topic/331228-game-loads-fine-but-not-on-the-monitor-its-appsettingslua-x-y-get-set-to-32000-on-game-start), [forum 384380](https://forum.dcs.world/topic/384380-multimonitor-problem-need-to-edit-windowplacement-line-every-time-i-launch-dcs/))

**Equal resolutions and DPI**
- Equal resolutions are not strictly required, but identical panels are easiest. Mixed refresh rates may drop to the lowest common rate.
- The canvas origin is the top-left of the leftmost/topmost monitor. Displays at negative positions (left of or above the primary) cause trouble. Make the top-left monitor the Windows primary.
- DPI: the FlyAway guide recommends matching scaling, ideally 100%. A forum report of clicks landing off the pointer went away when multi-monitor was disabled. ([forum 316468](https://forum.dcs.world/topic/316468-mouse-is-not-clicking-where-it-points-menu)) No official ED statement found.

**MFD exports**
- Supported via `LEFT_MFCD`/`RIGHT_MFCD` and module-specific viewport names, such as the F-4E's `F4E_Dscg_Pilot` and `F4E_Rwr`.
- Some displays, such as the F-16 RWR, only export if you edit cockpit Lua in the install folder, which fails the multiplayer integrity check (IC). ([forum 338940](https://forum.dcs.world/topic/338940-why-should-exporting-rwr-and-other-viewports-break-integrity-check))

**Common problems**
- Menus stretched across all screens: fix with `UIMainView`.
- With the UI centred, the F10 map and Mission Editor can be offset. ([forum 279826](https://forum.dcs.world/topic/279826-map-offset-in-3x-4k-resolution-centerright-monitor))
- Distorted side views or FOV: usually per-viewport aspect or `viewDx` values are wrong.
- DLAA not applying in triple mode (Sep 2025). ([forum 378667](https://forum.dcs.world/topic/378667-dlaa-issue-with-triple-monitor-setup-85601440))

## 3. Head tracking

- **TrackIR** works natively. It needs no `Export.lua`, DLL or mod, and the tracker should be started before DCS. ([FlyAway](https://flyawaysimulation.com/ask/answers/trackir-not-working-dcs-world/))
- **OpenTrack:** use the "freetrack 2.0 Enhanced" output with "Use TrackIR, hide FreeTrack", and start it before DCS. ([forum 169307](https://forum.dcs.world/topic/169307-need-dcs-options-for-trackhat), [forum 321615](https://forum.dcs.world/topic/321615-opentrack-not-connecting-to-dcs))
  - Games find the NPClient DLL through `HKCU\Software\NaturalPoint\NaturalPoint\NPClient Location`. ([BMS forum](https://forum.falcon-bms.com/post/3576))
  - I saw no NPClient-specific "enhanced" DLL setting for DCS.
  - The latest OpenTrack is 2026.1.0, dated 31 Dec (year not printed, probably 2025). ([releases](https://github.com/opentrack/opentrack/releases))
- **Settings in DCS:** there is no master switch. Each module has a TrackIR column under Axis Commands. "TrackIR external views" only affects external cameras.
- **Known issues**
  - Integrity check: I found no evidence that OpenTrack's DLLs trigger it, since they are not DCS files. UNVERIFIED.
  - VR: headset tracking overrides the desktop tracker. Launch with `--force_disable_VR` or set `["VR"]["enable"]=false`.
  - Jitter: apply curves and smoothing in one place only, and remove duplicate joystick view axes.
  - Centring is done in the tracker (TrackIR's default is F12).

## 4. HOTAS, joysticks and gamepads

**Where bindings live and why they get lost**
- Bindings are stored in `Saved Games\DCS\Config\Input\<aircraft>\joystick\<Device name> {GUID}.diff.lua`.
- The GUID (or the device name) changes after a USB port move, a Windows reinstall or a firmware update, so DCS stops matching the old file. Virpil firmware changed device names in 2019, and a DCS 2.7.7 update changed device naming. ([forum 204861](https://forum.dcs.world/topic/204861-new-virpil-firmware-all-my-dcs-binding-are-broken-fix-in-this-post), [forum 287175](https://forum.dcs.world/topic/287175-input-devices-and-naming-guid-changed-in-dcs-27715038))
- Fix: rename the old file to the new GUID. Get the new GUID from `dcs.log` or from a freshly created `.diff.lua`.
- Tools:
  - [bobmoretti/dcs_input_restore](https://www.github.com/bobmoretti/dcs_input_restore): Python. It reads `dcs.log`, does a dry run, then applies with `-x`.
  - The "keybinds device migration script" (PowerShell) on the ED user-files site. ([file 3348485](https://www.digitalcombatsimulator.com/es/files/3348485))

**Too many devices, Steam Input, gamepads**
- Too many devices: Windows may stop registering every controller. Virtual devices can push real ones out. ([forum 379875](https://forum.dcs.world/topic/379875-instable-game-controllers-detection-in-dcs/), [forum 362864](https://forum.dcs.world/topic/362864-thrustmaster-warthog-hotas-stick-not-recognised-as-game-controller-in-windows))
- Steam Input: set it to "Forced Off" for DCS.
- Gamepads: DCS uses DirectInput. Under DirectInput an Xbox pad's two triggers share one Z axis. ([Microsoft](https://learn.microsoft.com/en-us/windows/win32/xinput/directinput-and-xusb-devices))
- Bindings are per module.

## 5. Known bugs catalogue

1. **Bindings lost after a GUID or device-name change**
   - Affects: all DirectInput sticks, especially Virpil and VKB.
   - Status: still present (by design).
   - Links: [forum 345531](https://forum.dcs.world/topic/345531-stop-the-controller-id-from-changing), [dcs_input_restore](https://www.github.com/bobmoretti/dcs_input_restore).
   - Workaround: keep devices on the same ports; rename the `.diff.lua` files.
   - Launcher can automate: **yes**. Rename files under `Config\Input\*\joystick\`, taking new GUIDs from `dcs.log`.
2. **Default axes auto-assigned to new devices** (for example, pedals also driving the throttle)
   - Affects: pedals and throttles.
   - Status: still present (2024 feature request).
   - Links: [forum 353405](https://forum.dcs.world/topic/353405-request-to-not-assign-commands-to-controllers-by-default).
   - Workaround: clear the device's column under Axis Commands.
   - Launcher can automate: **partially**. It can flag duplicate axes found in `diff.lua`.
3. **Steam Input hijacks the HOTAS**
   - Affects: Steam edition.
   - Status: still present.
   - Links: [Steam thread](https://steamcommunity.com/app/223750/discussions/0/135508292192710755), [forum 177301](https://forum.dcs.world/topic/177301-hotas-disabled-by-steam-help).
   - Workaround: set Steam Input to Forced Off.
   - Launcher can automate: **partially**. It can detect and advise; editing Steam's config is UNVERIFIED.
4. **Devices or tracker started after DCS are not seen; Rescan Devices is unreliable**
   - Affects: sticks and TrackIR.
   - Status: unclear.
   - Links: [forum 343700](https://forum.dcs.world/topic/343700-how-to-get-dcs-to-recognise-hardware-after-it-is-unplugged-without-quitting-the-game), [forum 277260](https://forum.dcs.world/topic/277260-rescan-devices-deletes-all-joystick-settings).
   - Workaround: plug everything in and start the tracker before DCS.
   - Launcher can automate: **yes** (control the start order).
5. **Too many controllers**
   - Affects: large cockpits and hubs.
   - Status: unclear.
   - Links: [forum 379875](https://forum.dcs.world/topic/379875-instable-game-controllers-detection-in-dcs/), [forum 320221](https://forum.dcs.world/topic/320221-is-there-a-limit-to-the-number-of-control-devices-dcs-will-utilize).
   - Workaround: use powered hubs and remove virtual devices.
   - Launcher can automate: **partially** (enumerate devices and warn).
6. **TrackIR 5.5.x problems**
   - Affects: TrackIR 5. DCS stopped seeing it on 5.5.1 (Aug 2024), and there are jitter reports since 5.5.0 (mid-2025).
   - Status: unclear.
   - Links: [forum 356613](https://forum.dcs.world/topic/356613-dont-update-trackir-to-551), [NaturalPoint forum](https://forums.naturalpoint.com/viewtopic.php?p=86641).
   - Workaround: run TrackIR's repair, or roll back to 5.5.0 or 5.4.2.
   - Launcher can automate: **partially** (check the version).
7. **TrackIR column missing from Controls**
   - Affects: TrackIR and OpenTrack users.
   - Status: unclear (thread from 2023).
   - Links: [forum 333651](https://forum.dcs.world/topic/333651-dcs-trackir-column-missing).
   - Workaround: back up, then delete `Config\Input\disabled.lua`.
   - Launcher can automate: **yes** (that file).
8. **OpenTrack is tracking but the DCS view doesn't move, or stops after OpenTrack restarts**
   - Affects: OpenTrack, AITrack, TrackHat.
   - Status: unclear.
   - Links: [forum 321615](https://forum.dcs.world/topic/321615-opentrack-not-connecting-to-dcs).
   - Workaround: freetrack 2.0 Enhanced, start it first, don't restart it mid-session.
   - Launcher can automate: **partially** (start order yes; OpenTrack ini keys UNVERIFIED).
9. **Monitor left of or above the primary; window jumps to -32000; centre screen shows the left image**
   - Affects: triple screens.
   - Status: still present (Jan 2026).
   - Links: [forum 380538](https://forum.dcs.world/topic/380538-middle-monitor-showing-left-monitor-when-dcs-focused), [forum 384380](https://forum.dcs.world/topic/384380-multimonitor-problem-need-to-edit-windowplacement-line-every-time-i-launch-dcs/).
   - Workaround: make the left monitor the Windows primary; fix `windowPlacement`.
   - Launcher can automate: **partially** (`appSettings.lua` `windowPlacement` x/y).
10. **F/A-18C and F-16C helmet visor tint covers only part of a triple setup**
    - Affects: triple screens.
    - Status: still present (Sep–Oct 2025 threads; no fix found).
    - Links: [forum 381226](https://forum.dcs.world/topic/381226-helmet-visor-only-renders-for-75-on-triple-monitors), [forum 380895](https://forum.dcs.world/topic/380895-center-monitor-somehow-masked-only-f16-and-f18).
    - Workaround: toggle the visor with its binding.
    - Launcher can automate: **no**.
11. **Display exports fail the integrity check**
    - Affects: exported MFDs and RWR.
    - Status: still present (most recent report Apr 2024).
    - Links: [forum 315268](https://forum.dcs.world/topic/315268-multimonitor-setup-now-violating-integrity-check), [forum 338940](https://forum.dcs.world/topic/338940-why-should-exporting-rwr-and-other-viewports-break-integrity-check).
    - Workaround: keep a separate multiplayer profile that doesn't depend on edited install files.
    - Launcher can automate: **partially** (switch `["multiMonitorSetup"]`, run `DCS_updater.exe repair`).
12. **Alt-tab and focus: dead inputs, Alt stuck, cursor escaping to other monitors**
    - Affects: keyboard, HOTAS, multi-monitor.
    - Status: still present (Win11 report 2025).
    - Links: [forum 384757](https://forum.dcs.world/topic/384757-buttons-stop-working-after-lost-focus/), [forum 368237](https://forum.dcs.world/topic/368237-dcs-29-alt-tab-opens-all-background-windows-instead-of-just-the-last-app), [forum 198646](https://forum.dcs.world/topic/198646-mouse-leaves-game-window-when-rotating-camera/).
    - Workaround: press Alt again or click inside DCS; toggle "Cursor confined to game window".
    - Launcher can automate: **partially**. It can set the option; the `options.lua` key name is UNVERIFIED.

## UNVERIFIED items, in one list

- The updater's registry lookup order.
- Registry keys or Steam manifest specifics for the Steam edition.
- `--no-launcher` as an official flag, and the "Launcher on start" option.
- Whether DCS follows a redirected Saved Games folder.
- The `multiMonitorSetup` value for custom files.
- Whether OpenTrack affects the integrity check.
- DPI guidance (no official ED source).
- Editing Steam Input or OpenTrack config files programmatically.
- The `options.lua` key for cursor confinement.
- The current status of every bug marked "unclear".
