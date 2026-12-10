# SnowRunner: optional injected camera, OpenTrack and wheel setup

## Current release status — 0.6.4-beta

Crane setup now uses SDL2 input, captures axes/buttons/POV per action and supports
editable keyboard bindings, grab-crane suggestions and custom actions. The reader
keeps the selected joystick handle instead of periodically opening pedals. Save
reloads the map for an already running game; Cancel preserves the previous map
and enabled preference. Restarted readers begin paused and require an explicit
arm button press in game. No game restart is required to edit these mappings.

The local X56 reported five axes, seventeen buttons and one POV; continuous
read-only polling and the automated suite passed. Runtime logs confirmed an arm
transition. Final crane actions and in-game editing remain user validation items.
These are digital keyboard actions, not native analogue FarmStick emulation.

The HyperX advisory, deliberate camera-disable guard and post-game OpenTrack
process checks are included. Gearbox selection is research only. No driver,
firmware, torque or automatic controller-hiding changes are made.

The sections below preserve the incident chronology. References to old installed
versions, pending compilation and earlier hypotheses describe that historical
step, not the current release. Local debugger logs/dumps are not distributed.

## Follow-up: joystick mapping and input conflicts — 2026-12-10

The user reported the game now working after the HyperX comparison and enabling
features again, then reported keyboard/mouse/wheel prompt flicker, duplicate
actions, difficulty selecting gears and no useful joystick action. The intended
joystick role is crane-arm control, optionally the game's A/H/N/R/L selector in
a separate context, not continuous camera look.

Read-only inspection confirmed OpenTrack selected SnowRunner - Camera mod.ini,
NeuralNet with UDP port 4242, not mouse output. The installed joystick map had
14 bindings: stick X/Y produce mouse look; POV produces mouse-wheel zoom;
buttons send F/Q/E/Space/LShift/M/L/G. It is not a dedicated crane map. That
explains the configuration mismatch but does not prove which native input is
also reaching the game or that OpenTrack can never be involved indirectly.

Code inspection found a real lifecycle bug in installed 0.6.0: the OFF toggle
only saved the preference; the sender's loop ran until game exit, without a
cancellation token. Source now has a cancellable single sender, key release in
finally, serialized replacement, cancellation while waiting for game startup,
stop on app/failed-session exit and logging of rejected SendInput batches.
No live input probe was run. Synthetic lifecycle coverage is added but not yet
compiled/executed under the user's active-session restriction.

Immediate 0.6.0 workaround: save/close the game, switch Joystick → keys OFF,
then relaunch with wheel/head tracking/triple choices otherwise fixed. Do not
try to bind controls while the legacy sender remains active. Distinguish fixing
the HUD prompt style from preventing duplicated actions. Do not hide the R5 or
pedals automatically. A physical joystick may still be read natively by the game.

Crane and gearbox mappings remain a separate required follow-up. Preserve the
user's original map and offer explicit modes/modifiers rather than guessing
the game's crane/menu state or letting camera-look output operate everywhere.
Keyboard emulation is digital; it is not proof of FarmStick-equivalent analogue
support. The selector chooses modes, not a conventional sequential gear number.

## Dump finding: blocked HID product-name query

After the requested unplug comparison, the user reported that the game appeared
to work without the HyperX USB headset. This strengthens the device association;
longer stable driving, repeatability after reconnect and the native workaround
are still pending. Do not mark the incident fully fixed based on that report.

With user authorization, Microsoft.WinDbg 1.2612.1001.0 was installed using the
official winget package. Only the local dump was opened, not the live game.
Dump: SnowRunner.DMP, 2,590,704,567 bytes, captured 2026-12-09 23:44:40 UTC,
PID 28968. Analysis outputs are in this chat's outputs directory.

The main thread stack identifies this wait:

```
user32!__fnINDEVICECHANGE
SnowRunner (no private symbols; offsets only)
dinput8!CDIObj_EnumDevicesA/W
dinput8!CHid_GetDeviceInfo
dinput8!CHid_GetProperty
gameoverlayrenderer64 (Steam hook, presence is not proof of cause)
hid!HidD_GetProductString
hid!DeviceIoControlHelper
ntdll!NtDeviceIoControlFile
```

WinDbg classified the snapshot as APPLICATION_HANG_BlockedOn_DeviceIO.
The initial broad analysis was followed by an offline pass using exact symbols
for Windows modules (SYMOPT_EXACT_SYMBOLS, LOAD_ANYTHING disabled). Game/Steam
private function names are not available; nearby export names are not treated
as exact internal functions. No successful driver/device reply was observed.

The DIDEVICEINSTANCEW output buffer at 0x81bbdbdbe0 has dwSize=0x44c and
guidProduct=089d03f0-0000-0000-0000-504944564944. Disassembly confirms the VID/PID
are copied into that buffer before the blocked product-name call. VID=03F0 and
PID=089D match the connected HyperX Cloud III USB audio/HID composite device
in Windows. This strongly identifies the device being enumerated in this dump;
a fresh launch without its USB connection is still needed to establish causality.
The HID object separately contains vendor/product words 03F0/089D, and the
output buffer reports usage page FFC0, usage 0001. Windows PnP hardware IDs map
that usage to HyperX interface MI_03, collection COL04 (vendor-defined HID).
The USB audio interface is MI_00 and is distinct. This identifies the collection
being queried; it does not authorize disabling it or prove the driver is faulty.
Do not blame MOZA, rendering, old video.cfg or Steam Overlay as the established
root cause of this captured wait.

The next comparison is game closed, HyperX USB unplugged, Steam launch with all
other current settings fixed. No HID collection/driver is disabled automatically.
The game now also provides a native mitigation: Settings → Game → "Disable
updating the list of used devices" ON. It can reduce repeated enumeration after
device changes; it is not proven to bypass initial startup enumeration or fix a
faulty device. Test it separately, with wanted controls connected before launch.

### Preflight advisory implementation (source prepared)

- A dismissible banner for installed SnowRunner links to the Known issues entry.
  The launch overlay and session log also show the notice. This is informational
  and does not block Play or launch third-party software.
- Strongest evidence: connected PnP identity VID_03F0/PID_089D, matching the local
  Cloud III dump. Other HyperX model names get an explicitly unconfirmed notice.
  NGENUITY/HyperX software registrations or process names alone get an information
  notice, not a claim of a connected headset or software fault.
- The check reads Windows' cached PnP metadata and software registrations. It does
  not open HID handles, query product strings, hide devices, alter audio, change
  firmware, apply presets, adjust torque or touch the game's settings.
- Device arrivals/removals refresh the advisory independently of game controllers.
  Launch notices scroll so extra advisories do not hide the navigation controls.
- Synthetic tests cover evidence levels, partial-PID false matches, unplug/no
  evidence, failed device scans, unrelated software and SnowRunner-only scope.
  They have been added but not executed: no build/install/UI interaction was run
  during the user's active gaming session. Existing installed 0.6.0 is unchanged.

Sources:
- [Official patch 42 notes](https://community.focus-entmt.com/focus-entertainment/snowrunner/blogs/414-patch-notes-42-season-18)
  confirm the native automatic-device-refresh option was added to help stutters.
- [Microsoft HID API](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getproductstring)
  describes the blocked product-string query.
- [Matching community SnowRunner stack](https://www.reddit.com/r/snowrunner/comments/1xmhck4/pc_fixed_snowrunner_freezes_for_3060_seconds/)
  concerns a different USB audio product; it supports the mechanism, not the
  identification of this user's headset. No third-party probe script was run.

## Startup regression under investigation — 2026-12-09

A prolonged black screen, temporary loading progress and repeated Windows
not-responding state were observed with the injected camera module installed.
The first attempt also used PreflightSpan and joystick mapping. A later Steam
launch still loaded the camera module, so it was not a clean baseline.
Neither the responsible component nor an upstream camera-hook fix is confirmed.

Both owned camera payloads were hash-checked, backed up and renamed
`.preflight-disabled-20261209-224434`. A running process retains loaded code
until it exits. Setting head tracking OFF on disk did not change the open
Preflight instance's cached setting: the 22:47 launch reinstalled the payload.
The user then switched head tracking off inside Preflight. A subsequent triple
launch, with joystick mapping also off, still had the startup problem.
Source now refuses silent redeployment of deliberately disabled payloads; the
installed 0.6.0 binary does not yet contain that guard. No build/install was run.

### Evidence and recovery

- The problem persisted in Steam-only launches with no running Preflight,
  OpenTrack, Pit House or Racing Lab. Loaded module paths showed Windows'
  system DINPUT8/VERSION DLLs, not the injected camera or PreflightSpan payloads.
  The optional components are not sufficient to explain all observed failures;
  persistent device/driver state remains unverified.
- Steam integrity verification did not resolve the symptom (user-reported).
- Graphics values matched the pre-session backup, including WindowMode=0.
  Windowed mode alone was not evidence that Preflight was active. Controls still
  differed from the original backup: Custom instead of MozaR5. That difference
  was retained and was not proven to cause the startup issue.
- The first graphics-reset test was invalidated by Steam Cloud: cloud_log.txt
  recorded downloading the original video.cfg at 23:06:52; its hash matched.
- After the user disabled Cloud for this game, video.cfg was renamed again.
  At 23:08 the old file remained absent, but the game still did not respond.
  Process I/O repeatedly stalled around 104.4 MB, with roughly 380 MB working set.
  These counters did not identify a blocking function or prove a deadlock.
- Windows LastBootUpTime was 23:11:58. The new SnowRunner process started at
  23:13:53. The user then supplied the title screen with "Press Enter".
  Read-only inspection confirmed Responding=True, about 2.2 GB working set,
  no injected camera/span DLLs, no auxiliary apps running and video.cfg still
  absent. This proves recovery to the title screen, not an actual driving test.
- Recovery coincided with reboot after the graphics reset. This does not isolate
  reboot, device/service state, a delayed effect of configuration reset or another
  timing change as the root cause. Do not describe the delay as normal, promise
  that reboot fixes it, blame a particular app/driver, or claim an upstream fix.

### Controlled reintroduction

### Follow-up: recurrence after opening MOZA software

The user reported the startup symptom returning after opening/configuring Pit
House. Process timestamps showed Pit House started at 23:18:20 and Racing Lab at
23:18:50, before SnowRunner at 23:21:57. Both were running: this is a useful
reproduction lead, not an isolated Pit-House-only experiment or proof of root cause.
The user subsequently reported reaching the title screen after roughly four
times the usual startup time, then supplied another Windows not-responding image
at that screen. No stable post-reboot driving session has been demonstrated.
At 23:28:47 the game had already exited; a saved process/device snapshot showed
both MOZA applications still running and the R5 USB VID_346E/PID_0004 present.
It is a post-exit snapshot, not a captured hang stack. The next comparison is
Steam-only with MOZA apps closed and the R5 USB disconnected; do not infer a
hardware/driver cause until that controlled comparison has actually been made.
Read-only inspection of the small local settings file did not reveal a reliable
Horizon compatibility-mode value. Do not infer the current state from absence.

Online sources checked on 2026-12-09:

- [MOZA's SnowRunner setup](https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner)
  specifies Direct Input, Custom and physical axis bindings; it does not prescribe
  Horizon mode. [Saber lists R5 as PC-supported](https://support.saber.games/hc/en/snowrunner/articles/snow-runner-steering-wheels-3).
- [MOZA's Horizon guide](https://support.mozaracing.com/en/support/solutions/articles/70000625636-forza-horizon-4-5-ffb-configuration)
  locates Base/Pedal Horizon compatibility mode in the experimental function page
  and notes effects on other games' FFB and vJoy compatibility. It is not a
  documented general SnowRunner startup fix; do not apply its driver/registry
  troubleshooting steps to this incident automatically.
- [The user's Reddit reference](https://www.reddit.com/r/snowrunner/comments/1gbp0u8/any_moza_users_here_please_post_your_settings/)
  reports a community workaround for steering centring, weak/broken FFB and
  cursor conflict, using compatibility mode, passive base forces and mouse
  emulation. This is not evidence that the mode fixes the observed black-screen
  startup. Passive centring is not game-generated force feedback.
- [A separate R5 community report](https://www.reddit.com/r/assettocorsarally/comments/1p0cw3l/still_zero_ffb_with_moza_r5/)
  discusses slow DirectInput initialisation in Assetto Corsa and USB/hub/driver
  workarounds. Different game and uncontrolled reports: a diagnostic lead only,
  not justification for installing drivers or changing firmware here.

Next isolate Pit House from Racing Lab, and record the current compatibility
toggle before any one-setting comparison. Keep game, camera and triple-screen
settings fixed. No mode, driver, firmware, torque limit or live app was changed
by this online investigation.

### Test sequence

At 23:40:57 a further SnowRunner process started. Read-only inspection found
no present MOZA device matching the earlier R5 USB identity or MOZA name and
no running Preflight, OpenTrack, Pit House or Racing Lab. The game still showed
Responding=False at about 380 MB working set, with most threads waiting. This
confirms reproduction without those active apps/device, but does not identify
the waiting function or exclude prior persistent system state. Do not prescribe
another configuration reset or blame the active wheel connection on this evidence.
The next diagnostic is Windows' wait-chain analysis while the process remains
hung; a process-memory dump is not collected without separate authorization.
The user's Task Manager wait-chain screenshot for PID 28968 showed only
"SnowRunner.exe is not responding", with no dependency tree. This confirms no
useful chain was displayed, not that there is no internal/kernel/driver wait.
Standard CDB/WinDbg paths and the WinDbg app package were not found in the
read-only check. No debugger was downloaded/installed/run and no dump collected.

Latest user-supplied test: Racing Lab was closed and Pit House retained. Startup
remained abnormally slow, the menu accepted input and the save loaded, but the
game then became unresponsive in the truck/world. A stable driving baseline is
still unconfirmed. This is no longer only a startup symptom. Prior Racing Lab
activity and persistent driver/device state have not been independently excluded.

The supplied Pit House 1.4.2.7 Experimental Function screenshots visibly show
Base Forza Horizon Compatibility=Off, Pedal Forza Horizon Compatibility=Not
supported, RBR Registry=Off, USB Auto-Reconnect=Off and Torque Curve=Off. The
pedal label concerns this specific compatibility feature, not general SnowRunner
pedal support. Do not prescribe changing these settings without a separate test.

Next minimal comparison: close the game and MOZA apps normally (terminate the
game manually if it remains hung), disconnect only the R5 USB connection, then
launch through Steam with keyboard/mouse. Keep configs and game files unchanged.
If the same save is stable without the base, investigate the wheel/driver/FFB
path; if it still hangs, broaden investigation rather than blaming Pit House.

1. Keep the recovered Steam-only state. Enter the menu, load a save, drive for
   1–2 minutes, then save/exit normally. Record time to title/menu and response.
2. Test Pit House with an otherwise normal Steam launch; check steering/pedals
   and native FFB without changing presets/torque. If Racing Lab is wanted,
   introduce it in a separate launch, not simultaneously with Pit House.
3. Test Preflight normal Play with camera and joystick mapping OFF.
4. Test Preflight triple screen alone with those two switches still OFF.
5. Add joystick mapping in another launch, after triple-only is working.
6. Test OpenTrack separately before reintroducing camera injection. The camera
   module remains disabled until its own controlled test is agreed. Existing
   OpenTrack game detection can open the PS Eye even without Preflight; exiting
   OpenTrack is necessary to exclude that capture in a baseline test.

Close the game between stages. Stop advancing the matrix at the first regression
and compare the last working stage. Do not change graphics, presets and startup
apps together. Re-enable Steam Cloud only after deciding which local graphics
configuration to retain; preserve the backups and do not overwrite progress.
Process/window detection is not menu readiness. Drivers, display topology and
MOZA torque settings are outside this investigation's authorized changes.

SnowRunner is not treated as a native TrackIR game. The optional switch uses
[SnowRunnerHeadTracking](https://github.com/itsloopyo/snowrunner-headtracking)
v0.3.4, MIT licensed, with its bundled Ultimate ASI Loader. The original release
archive and every third-party licence remain in Preflight's downloads cache.
No upstream installer script is executed. Two exact payloads are copied beside
the game executable only after archive and payload SHA-256 checks.

The supported Steam fingerprints are the upstream July 22, September 24 and
October 23 2026 profiles. The installed Steam copy matched the October profile.
Unknown executables are refused. No offsets are guessed or changed.

The OpenTrack profile is `SnowRunner - Camera mod.ini`, using UDP to
127.0.0.1:4242. The old `SnowRunner.ini` mouse profile is preserved. Camera,
calibration, FPS, filter and curves are copied. At an explicit SnowRunner launch,
OpenTrack is reloaded gracefully if necessary, after checking that no other
head-tracked game is running. It is never force-killed. Closing an options dialog
or exiting OpenTrack manually may be needed if it refuses to close.

Use the switch before launching; turn it off with SnowRunner closed to remove
the owned loader/camera files. Foreign files and replacements are never removed.
A running game's injected module remains active until that game exits.

The mod intentionally gates tracking in co-op. Test in single player, in a truck.
Its `[Camera] Fov` default is zero: preserve the game's own FOV. The mod uses
dinput8.dll, while Preflight's triple-screen helper uses version.dll. Those
different names can coexist, but their combined behaviour has not been validated
in a live triple-screen drive. The FFB amplifier also needs dinput8.dll and is
therefore skipped while this camera loader is installed. No mod is overwritten.

Success requires fresh `HeadTracking.log` evidence: matching build, installed
camera hook and received head pose. File deployment and a moving octopus alone
do not prove a moving in-game camera. No such game/camera proof was obtained yet.

## MOZA R5 controls

MOZA's [SnowRunner guide](https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner)
specifies Direct Input, Custom, physical steering/pedal binding and pedals
connected to the base. The observed user settings selected `MozaR5`; the stored
Custom overrides contained only D-pad buttons, with no axis overrides. This is
diagnostic evidence, not proof that the built-in MozaR5 preset cannot work.
No unverified axis numbers were written. Test/bind each physical axis once, then
save the working setup using Preflight's existing wheel backup action.

## Controller-software profiles

Bindings are per game and per device; disabled by default, including optional
software startup. The existing factory `R5-ETS2+ATS-JacksonRao` was found read-only.
It may be associated as an alternative for SnowRunner/RoadCraft at the user's
request; it is not represented as a dedicated preset for either game.

The R5 was observed in Windows and Pit House 1.4.2.7. The user enabled Auto-Load;
the supplied follow-up screenshot still showed `R5-GT_AC`. The first automated
Play attempt was interrupted by physical Escape before launch. A controlled
two-game profile switch and a Pit-House-closed start remain unverified.

The official [MOZA Racing SDK](https://mozaracing.com/pages/sdk), downloaded
from that page (1.0.1.8 headers), exposes individual getters/setters including
torque. No documented complete-preset import was found in the reviewed API.
The fallback shows the expected preset, explicitly says application is not
confirmed, and offers Open software. No SDK setter, click macro, internal preset
rewrite, driver installation or automatic torque-limit increase is used.

## Verification

Self-tests cover settings migration/separation, read-only factory metadata,
unverified/missing-device notices, UDP profile preservation, executable matching,
checksum-pinned temporary deployment, foreign-file refusal and owned cleanup.
Real wheel binding, camera movement, triple-screen camera coexistence and native
Pit House profile switching still require hands-on validation in the games.

## Prepared crane controls (source only, 2026-12-10)

The new optional SnowRunner/RoadCraft setup selects one joystick, offers a
read-only input preview and editable action/input/key rows, and learns an
arm/pause button. It starts paused, requires mapped inputs at neutral before
arming, and releases/disarms on focus or device loss. It emits digital keyboard
crane actions, not analogue FarmStick emulation or mouse camera movement. The
player enters the game's crane mode and pauses mapping before menus/rebinding.
Suggested bindings must be checked against the actual machine/game controls.

Old maps remain on disk; saving through the new setup backs them up before
replacement. An unconfigured legacy camera map is refused by the new runtime.
The OFF switch now cancels the sender and releases held keys; replacement workers
wait for that cleanup. These are prepared source changes, not a deployed fix.
Synthetic checks are added but not executed during the active-session restriction.

Immediate workaround for installed 0.6.0: close the game, disable Joystick to keys,
then relaunch. Its existing OFF toggle does not stop an already running sender.
Keep other features fixed while comparing. A prompt-icon option alone cannot
resolve duplicate actions. Physical/native plus emulated input still needs a
controlled test; no device is hidden automatically.

Shifting comes after stable controls and cranes. See
[Joystick gearbox study](JOYSTICK-GEARBOX-STUDY.md) for ETS2 feasibility and the
separate per-game validation still needed.
