# Changelog

## 0.6.0-beta — 2026-12-09

- **BeamNG.drive** catalogue entry, Steam launch, native TrackIR/OpenTrack,
  wheel/FFB and controller guidance, optional controller-software profiles and
  backup/restore of regular and per-vehicle input maps.
- **Experimental triple screen** reuses display planning, borderless window
  spanning and display recovery. First enable BeamNG's native Multi-Monitor
  Render in its Display settings and configure the side angles. Preflight does
  not invent those settings or claim that a wide window proves three views.
- User-folder detection follows BeamNG's documented INI pointer, including
  absolute, relative, empty and default locations. No game binding/graphics file
  format is guessed or rewritten. Native options remain under the user's control.
- BeamNG documents matching monitor models/types; mixed screens and actual
  gameplay, FFB and camera behaviour remain untested here.

## 0.5.1-beta — 2026-12-09

- **Assetto Corsa → Launcher…** optionally opens an existing Content Manager.
  Off by default; detects a running/known copy or accepts Locate. Missing/failed
  launch falls back to the game's normal launcher. Both common process names
  participate in the existing triple-screen launcher lifetime handling.
- Content Manager is not installed or configured by Preflight. Choose car/track
  and Drive there. Existing OpenTrack and screen preparation remain unchanged;
  live triple-screen behaviour with Content Manager still needs validation.

## 0.5.0-beta — 2026-12-09

- **SnowRunner camera-mod head tracking**: optional switch, version-checked
  SnowRunnerHeadTracking 0.3.4 (MIT), pinned archive/component SHA-256, UDP
  127.0.0.1:4242 and a separate OpenTrack profile copied from the existing setup.
  The legacy mouse-look profile is preserved. No native TrackIR support is claimed.
- Owned camera files can be removed when switching off, with the game closed;
  a running game needs a restart. Unknown builds and foreign loaders are preserved.
  Single-player camera hooks/head-pose and triple-screen coexistence need a real
  in-game check. The camera loader and FFB amplifier both use dinput8.dll and
  cannot be deployed together; version.dll triple-screen support stays separate.
- **Controller profiles…** for every game: multiple wheel/HOTAS/other controls,
  per-game associations, factory MOZA preset discovery, expected-profile launch
  notice and optional opening of the manufacturer's software. Off by default.
  No complete-preset loading is claimed without a verified supported integration.
- The existing R5 ETS2/ATS factory preset can be chosen as an explicitly labelled
  alternative for SnowRunner/RoadCraft. No preset, torque limit or SDK parameter
  is written. In-game steering/pedal bindings still require a physical first test.

## 0.4.0-beta — 2026-12-09

- Optional **Force feedback…** panel for SnowRunner, RoadCraft, ETS2, ATS and
  Assetto Corsa. Separate settings from centring force and OpenTrack; off by default.
- Measure original DirectInput force commands before offering 100–200% signal
  gain. At least 30 seconds of active known effects, one recognised wheel, no
  near-limit samples, and a baseline matching the executable hash and wheel
  within seven days are required. No data never unlocks boost.
- Conservative summed effect-envelope bounds, not a physical torque sensor.
  Unknown effects, vendor escapes, untracked COM paths, uncertain autocentring,
  driver faults and clipping keep amplification unavailable.
- Allowlisted x64 import path only; existing mods preserved; session cleanup
  and crash recovery. Running helper restores game values when Preflight exits
  or its ini disappears. Without an ini it forwards Windows DirectInput.
- Gain headroom first, then bounded force fields with a soft knee; game readback
  retains original values. No wheel SDK, driver install or Pit House changes.
- Software mocks, DLL forwarding/report probes, temporary-file deployment and
  application UI checks. **Game capture, wheel feel, disconnects and Pit House
  torque cap still require real hardware validation.**

## 0.3.0-beta — 2026-12-08

- **Setup guide** on every game page and in the ⋯ menu: camera selection,
  PS Eye open driver, measured capture FPS, manual exposure and lighting,
  calibration, gentle curves and the correct head-tracking output per game.
  The guide does not change profiles or install drivers.
- **Pedals + stick** is an optional analogue yaw mixer for flight/space titles.
  Three themed steps, two device cards, moving-axis detection and a persistent
  live monitor. Choose either device as the absolute main control; adjust
  authority, dead zones, fine response and a bounded temporary or relative
  correction. Relative correction can hold or return when released.
- Preview needs no virtual driver. Output uses an **already installed x64
  vJoy** device, checks ownership and axis availability, and never installs a
  driver. It starts only when enabled per game and launched through Preflight.
  The user binds the virtual yaw axis in the game and clears only physical yaw
  bindings. Output centres on focus loss/disconnection and requires both
  controls centred to resume. Normal shutdown centres/releases the device.
  **Experimental: virtual output and each game's in-flight behaviour are not
  yet validated on real vJoy hardware.**
- The new mixer's SDL2 reader reports usable axes on an X-56 that the older
  Windows reader listed with zero axes. The official SDL2 x64 runtime and its
  notice are bundled; no extra installation is needed for input preview.
- **Suggest a game…** in ⋯ collects the game, reason, features and a link,
  then opens a GitHub issue draft for review. It does not submit anything or
  attach diagnostics. A matching GitHub issue form is included in the source.
- Research distinguishes multiple bindings from deliberate weighted/relative
  mixing. DCS and MSFS are not described as unable to accept multiple devices.
  SB2 3.1+ native HOTAS remains the first option; its bridge was reviewed as a
  reference for input monitoring, calibration and opt-in operation.

## 0.2.3-beta — 2026-12-08

- **Preflight updates itself.** When a new version is out, the update bar's
  **Update** button downloads the new Preflight.exe, checks its SHA-256 and
  that it is the version the release names, swaps it in and restarts. A bar
  after the restart says it worked and links to the release notes. Not offered
  while a game runs or a session still has monitors or settings to put back.
  Releases without a published checksum still open the download page instead.
- Controller icons: library cards show a plane when the game uses joysticks,
  throttles and rudder pedals, and a car when it uses wheels, pedals, shifters
  and handbrakes. Each game page has a row of chips, one per kind of controller
  (wheel, flight, panels, gamepad, PlayStation), coloured by how it works: by
  the game, through Preflight, through Steam Input, partly, or not used. Hover
  a chip for the details.
- **Joystick → keys** (optional, off by default) for SnowRunner and RoadCraft,
  which read no joystick axes. While the game is in front, your stick,
  throttle, rudder or button box works as keys and mouse. SnowRunner: look
  around, winch, diff lock, AWD, handbrake, clutch, map, lights and horn.
  RoadCraft: crane move, rotate, raise and lower, and winch. The key map is a
  file you can edit (*Edit the key map* on the game page), at
  `%LOCALAPPDATA%\Preflight\stick-maps`. Nothing is sent to other windows. All
  keys are let go when you switch away or the game closes. Wheels, gamepads and
  controllers the game reads itself (SnowRunner's side panel, RoadCraft's
  FarmStick) are never mapped.
- **Wheel centring force** (optional, off by default) for Arma 3 and the ground
  vehicles of Elite Dangerous, Star Citizen and War Thunder. These games let
  you drive with a wheel but send it no force, so it feels loose. While the
  game runs, Preflight holds a light centring spring and damping on a
  force-feedback wheel (light, medium or strong, never more than 60% of the
  wheel's force). It starts once the game has had time to open the wheel. If
  the game drives the force itself, Preflight steps aside. A small helper,
  `PreflightForce.exe`, does this through DirectInput and stops with the game.
  The Wheel chip in Elite, Star Citizen and War Thunder now says how to bind a
  wheel there. Not yet tried on a real force-feedback wheel: the helper has
  only been checked on a PC without one.
- **Assetto Corsa** joins the library (Steam). Triple screen uses the game's
  own triple view, where each side screen is drawn at its own angle. Preflight
  writes a 7680x1440 window and `MODE=TRIPLE` to `video.ini`, then spreads the
  window over the three monitors. Every drive you start from the launcher is
  spread until you close the launcher; then everything is put back. If
  anti-aliasing is MSAA 4x or more, Preflight warns that it is heavy at that
  width. You also get a wheel guide, controller chips, head tracking through
  OpenTrack (the game reads TrackIR), and Save wheel setup for `controls.ini`.
  The launcher can't list 7680x1440, so saving its Video options writes its
  own size over Preflight's. Preflight now puts the wide size back each time,
  as long as the launcher is open. Tested in game: the picture fills all three
  monitors.
  The Preflight check also warns when `video.ini` asks for a colour filter the
  game doesn't have, which happens after a reinstall without Pure or Custom
  Shaders Patch. When the launcher saves its options, it then falls back to the
  b&w filter and the game turns black and white.

## 0.2.2-beta — 2026-12-08

- **SnowRunner triple screen draws the full picture, no longer stretched, and needs no
  NVIDIA Surround.** SnowRunner sizes its window and picture to one monitor
  whatever `video.cfg` says. For the session Preflight puts a small helper
  (PreflightSpan, `version.dll`, source in `native/PreflightSpan`) next to
  `SnowRunner.exe`. Inside the game only, it reports the main monitor as the
  whole row (for example 7680×1440 at -2560,0), so the game draws at that size.
  It works for any row Preflight plans: three equal screens, 4K with two 1440p,
  1440p with two 1080p. It never replaces another mod's `version.dll`. Without
  its settings file it only passes calls through to Windows' own, and it is
  removed when you quit (if Windows still holds it, it is renamed and deleted
  next time). Preflight also writes Windowed mode and the window and picture
  size in `video.cfg`, and puts them back.
- SnowRunner: MSAA is switched to TAA for the triple-screen session, and your
  setting comes back when you quit. Across 7680×1440, MSAA 8X ran at 3 fps on an
  RTX 3080 (graphics card at 95%, only a third of its memory used); TAA held 60.
- Triple-screen sessions take the title bar off the game window even when the
  game already sized it right.
- Before a triple-screen game starts, Preflight says how many times the main
  monitor's pixels it will draw and what to lower first if it stutters. It also
  warns when the graphics card has less than 8 GB of video memory. With the
  helper (SnowRunner), Preflight reads the game's fps and video memory every
  20 s and warns, with the reason, if it stays under 20 fps or nears its
  memory limit.
- The log and **Report a problem…** now include the graphics card and its video
  memory.
- Restoring `video.cfg` after several added keys no longer leaves a stray comma.
- One log per Preflight session (`logs\preflight-<date>-<time>.log`). Logs older
  than 14 days are deleted when Preflight starts, and the folder never grows past
  40 files or 20 MB.
- **Report a problem…** in the menu saves a zip to the Desktop with the recent
  logs, Preflight's settings and a list of monitors, games and tools, with the
  Windows user name, PC name and Steam account number taken out, and opens a new
  GitHub issue to attach it to.
- SB2 HOTAS: when the bridge is already open, Preflight brings it to the front
  instead of opening a second one. An older copy is updated to the latest release
  before it opens (your controller setup is kept: it lives in
  `%LOCALAPPDATA%\SB2HOTAS`).
- Known issues: the "N more" and "Show only what matters" rows, and each issue,
  react to a click anywhere on the row, not only on the button.

## 0.2.1-beta — 2026-12-08

- The DL Forge mark under the library: an outline that draws itself in, fills on
  hover and opens dlforge.dungenlabs.com.
- The library remembers All or Installed.
- Play and Triple screen tiles are the same height.
- `--demo-tour` plays a 40-second walk through the app for videos; demo runs
  hide the Steam account number in paths and change nothing.

## 0.2.0-beta — 2026-12-08

First public release.

- 14 games: War Thunder, X4: Foundations, Star Citizen, Shadows of Doubt,
  SpaceBourne 2, Elite Dangerous, SnowRunner, RoadCraft, Arma 3, Euro Truck
  Simulator 2, American Truck Simulator, DCS World, and Microsoft Flight
  Simulator 2020 and 2024. Other Steam games can be added in `games.json`.
- Known issues for every game, with links to the sources. Each says whether
  Preflight fixes it, fixes part of it, has steps, or has no fix yet. Issues
  that affect what's plugged in come first.
- One-click fixes: the wheel grabbing the mouse cursor in ETS2/ATS, the missing
  TrackIR column in DCS, Arma 3's triple-head setting, and the MSFS
  multi-window layout that the sim forgets.
- Controller detection for wheels, pedals, shifters, HOTAS, FarmStick, button
  boxes and gamepads, with a per-game verdict: native, made compatible by
  Preflight, or better through Steam Input.
- Per-brand wheel steps (MOZA, Logitech, Thrustmaster, Fanatec and others).
  Save and restore wheel setups and bindings; Save and restore controls for the
  games without a wheel.
- Launch screen with each step as it happens and a button to stop and put
  everything back.
- SnowRunner: wheel presets no longer drop the NUL byte at the end of
  `user_settings.cfg`.
- Star Citizen: cover art from the RSI Launcher.
