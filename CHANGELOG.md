# Changelog

## Unreleased

## 0.7.0-beta — 2026-12-19

- **Fixed: Preflight kept using about half a CPU core after a game session.**
  The moving bar in the session panel went on being drawn after the panel was
  hidden, from the first session until Preflight was closed. It now stops with
  the job, and both progress bars move at 30 steps a second instead of the
  monitor's own rate, which costs far less while they are on screen. Found by
  measuring an idle Preflight for seven hours, which also showed no growth in
  memory or Windows handles.
- **Triple screen on a game that is already open.** Before, Triple screen asked
  to close the game first, so a game started by something else (BeamNG.drive
  from the BeamMP launcher, a server client, a shortcut) could not be spread.
  Now it switches the side monitors, spreads the open game's window over the
  row and puts the monitors back when the game closes. The game's settings
  file, head tracking and controllers are left as they are. A game in
  Borderless or Fullscreen may put its window back: Preflight then says to
  pick Windowed in the game and press Ctrl+Alt+F. For games Preflight spreads
  itself; X4, Star Citizen and the others that use a companion tool still need
  a fresh start. Not yet tried in game.
- **Fit to the screens again, mid-drive.** While a triple session runs,
  Preflight shows a "Fit to the screens again" button, and Ctrl+Alt+F does the
  same from inside the game. It puts the game window back over the three
  monitors without its title bar, brings it to the front and sends it the focus
  messages Alt+Tab sends. This works even after Preflight has stopped
  correcting a game that kept moving its window. Not yet tried in game.
- **A session no longer ends after 20 minutes back in Content Manager when it
  changed no monitor.** On 2026-12-14 a session that had only written Assetto
  Corsa's video.ini ended while the player was picking a server, so the next
  drive opened on one monitor. The 20-minute limit now applies only when
  Preflight changed a monitor's mode or scale.
- **BeamNG.drive: Triple screen now spans the three monitors.** In Borderless
  the game kept fitting itself back to one monitor (Preflight moved it 24 times
  and gave up). For the session Preflight now sets Window mode at the row's size
  on the middle monitor in BeamNG's settings.json, and puts the player's mode,
  monitor, resolution, refresh rate and window placement back when the game
  closes. Preflight also follows the BeamNG process that has the window: the
  game runs about six with that name, and taking the first one could wait for a
  window that never came. Spanning in Window mode was seen working on
  2026-12-13; Preflight's own switch is not yet tried in game.
- **Wreckfest 2: the one setting to pick in the game is said up front.** Until
  the game has saved its own triple settings, the game card and a message before
  Triple screen starts say to pick Windowed and the row's resolution (7680x1440
  here) in its video settings. Before, this was said only in the status line,
  which is out of sight once the game is in front. After Preflight spreads the
  window, it now sends the game the focus messages Alt+Tab sends: the mouse
  stayed hidden until Alt+Tab (seen 2026-12-13; the fix is not yet tested in
  game).
- **Fixed: Preflight ran out of Windows handles with Joystick → keys on.**
  The controller library sent every stick report to a hidden window that no
  one read, so an X-56 used up the 10,000 window-manager handles Windows allows
  a program in about ten seconds. After that Preflight could not make timers
  or windows and wrote the same error thousands of times. The library now reads
  devices on its own thread. A self-test reads the connected controllers and
  checks the count stays put, and an error that repeats is logged once a minute.
- **A session no longer stays open with no game.** Back in a launcher after a
  drive (Content Manager, for example, which can sit in the tray), Preflight
  waits 20 minutes for the next drive, then puts everything back. And when
  "Stop and close" cannot finish within 30 seconds, Preflight closes anyway:
  everything was recorded before it changed, so the next start offers to put
  it back.
- **Start with Windows.** A new item in the menu. Preflight opens minimised
  when you sign in, and comes forward by itself when a game session left your
  monitors changed (after a crash or a reset, for example).
- **Fixed: SnowRunner head tracking skipped after troubleshooting.** Copies of
  the camera mod set aside for a test kept Preflight from starting OpenTrack,
  even with the reviewed files back in place. Those copies now only count while
  the files themselves are missing or different.
- **Controller apps from the top bar.** Click the controllers chip for the apps
  that came with your gear: MOZA Pit House and Racing Lab, Logitech G HUB and
  Gaming Software, the Fanatec App and FanaLab, Simucube Tuner, Simagic SimPro
  Manager, Cammus, Asetek RaceHub, SimHub, the X56 and X52 software,
  Thrustmaster TARGET and its firmware updater, VKB DevCfg, the VIRPIL VPC
  Configuration Tool, WinWing SimAppPro, Honeycomb, Joystick Gremlin, vJoy,
  HidHide and TrackIR. Preflight finds them where they install, in the Start
  menu or in Windows' installed programs. The ones for what is plugged in come
  first, a running one is marked, and an open one is brought forward instead
  of started twice. Wheel games' pages use the same list.
- **Head tracking: Preflight says when the camera mod stays off.** After a game
  update the Wreckfest camera mods stay off until their author supports the
  new build. Preflight now reads the mod's HeadTracking.log after the game
  starts and says so, instead of leaving you to wonder. The latest Wreckfest 2
  update is such a build: the 0.2.2 mod stays off on it for now.
- **Wreckfest 2 camera mod 0.2.3 for Content Update #10.** itsloopyo's own
  release: the mod finds the camera again on the 2026-12-10 build (Steam build
  27287601), and keeps head tracking on the camera you drive with now that the
  game also draws side-screen and cinematic cameras. Switching head tracking on
  replaces a 0.2.2 that Preflight put there, or one installed by hand, and the
  interim 0.2.3 built on a fork while the official release was not out; a file
  changed by hand is still left alone.

- **Known issues: "Don't show again".** The details of a known issue, and a
  banner about one (such as SnowRunner's HyperX notice), have a "Don't show
  again" button. The choice is kept in settings.json, so the notice stays away
  after a restart; the ✕ still hides a banner until the next start only. The
  game's issue list ends with "N issues you chose not to see" and a Show again
  button.

- **Library shelves:** games are grouped as Flight, Space, Cars, Trucks &
  off-road and Other, each with its count. Inside a shelf, installed games come
  first, then the rest, by name.
- **Wreckfest** joins the library (Steam).
  - Wheels: the game only gives force feedback to bases it knows. A MOZA R5,
    for example, reports itself as a "first person" device. Before every start
    Preflight adds the connected base to the game's `customWheels.json`, in the
    format the game's own DeviceOut tool prints. Logitech, Thrustmaster and
    Fanatec bases are left to the game. Entries are never removed or changed,
    and the file as it was is kept as `customWheels.json.preflight-original`.
  - Triple screen (experimental): the game only offers the sizes Windows
    reports for one monitor. For the session, the PreflightSpan helper
    (`version.dll`) makes it see one monitor as wide as the row. Pick that size
    and Windowed in the game once, and turn off Vignetting. It gives one wide
    view; the HUD stays in the middle.
  - Head tracking: through the community camera mod (OpenTrack UDP), which
    Preflight installs when you switch head tracking on (see below).
  - No anti-cheat. Not yet tried in game.
- **Wreckfest 2** joins the library (Steam, early access).
  - Wheels: native force feedback through DirectInput. The game has
    ready-made bindings for some Logitech, Thrustmaster, Fanatec and Simucube
    wheels; the rest, MOZA included, are bound by hand once. The wheel guide
    covers the MOZA fixes players found and the SimHub telemetry switch.
  - Triple screen (experimental): the same PreflightSpan helper as Wreckfest.
    The game has a Triple Screen menu (three projections, HUD on the centre
    screen) that may show up at the row's width. Since Content Update 10 the
    servers check for modified game clients, so try it offline first.
  - Head tracking: through the community camera mod (OpenTrack UDP), which
    Preflight installs when you switch head tracking on (see below).
  - Known issue, with steps: steering that works one way only (can't turn
    left, or 0% off-centre). The game takes the wheel's position when a
    binding starts as its centre, so centre the wheel before Steering Right
    and again before Steering Left. Confirmed on a MOZA R5.
  - Not yet tried in game.
- **Wreckfest 2 triple screen: no more stretched picture.** In the first try
  the game kept drawing 2560x1421, the size picked in its own settings, while
  Preflight had made its window 7680x1440: Windows stretched the picture over
  three monitors and menu clicks landed in the wrong place. Now:
  - The window is spread only once the game really draws the row's width. The
    PreflightSpan helper now logs the size it reads back from the swap chain
    after each creation or resize (`picture now WxH`), and Preflight reads that
    line. Until then the window stays on the centre monitor, where the menu
    works, and Preflight says what to pick. Wreckfest waits the same way.
    Nothing is spread without a wide picture (an error box stays as it is).
  - Preflight keeps your normal `%LOCALAPPDATA%\Wreckfest 2\settings.conf`
    aside during the session and keeps what the game saves there for the next
    Triple screen session, so you pick 7680x1440 once. The normal file comes
    back when you quit, even after a crash. Preflight never edits that file:
    the game checks it, and an edited one stopped it with "Bag IO Error: Can
    not Read File" (tried on 2026-12-11 with the first version of this fix).
  - When the game goes on in a second process of the same name (it restarts
    itself, or shows an error box from another copy), Preflight follows it
    and only puts things back once none is left.
  - Known issue added. Not yet tried in game.
- **Camera mods for Wreckfest and Wreckfest 2:** with head tracking switched on,
  Preflight installs itsloopyo's camera mod (Wreckfest 0.2.0, Wreckfest 2
  0.2.2) before the game starts: Ultimate ASI Loader as `version.dll` plus the
  mod's `.asi`, each checked against the SHA-256 of the reviewed release.
  Switching head tracking off takes away exactly the files Preflight put there.
  A mod you installed by hand is left alone, and another mod's `version.dll`
  stops the install. The mods follow your head in a race only and stay off on
  a game build they don't know.
- **Triple screen and head tracking together:** when that loader holds
  `version.dll`, the PreflightSpan helper goes in as `PreflightSpan.asi` and
  the loader starts it. Removed when you quit, as before. Not yet tried in game.
- **PreflightSpan helper:** now also hooks `CreateDXGIFactory2`, the way
  DirectX 12 games make their DXGI factory, so their mode list and monitor size
  go through it too.
- **DiRT Rally 2.0** joins the library (Steam).
  - It has Valve Anti-Cheat, so Preflight puts no DLL in its folder.
  - Wheels: a wheel missing from `input\devices\device_defines.xml` gets no
    force feedback. Before every start Preflight adds the connected base, in
    the format MOZA's guide uses.
  - Triple screen (experimental): `hardware_settings_config.xml` gets a
    windowed size of the whole row, plus `eyefinity force="3x1"` so the HUD
    stays on the centre screen. Then the window is spread. Everything is put
    back when you quit.
  - Head tracking: the game reads TrackIR, so OpenTrack works.
  - Not installed on the dev PC, so untested.
- A settings-file edit with nothing to write no longer rewrites the file.

## 0.6.4-beta — 2026-12-10

- Complete SnowRunner grab-crane setup with Anchor/stabilisers (5), claw grab/
  release (Space), exit (Escape) and hide controls (H), confirmed from the user's
  HUD. Suggestions remain physically unassigned until Detect; saved mappings
  are preserved. Distinguish optional cable-winch actions from claw actions.
- Add custom action rows, each with Detect and keyboard capture. Allow Escape
  as a destination key when not cancelling a live detection session.
- Cancel setup preserves the enabled preference and resumes the previous map;
  Save restarts the reader with the new map when the game is already running.
  Both resume paused, requiring explicit arm in-game; no game restart required.
- Close the persistent launch overlay when its game session ends; distinguish
  a launch request from an observed game process.
- Build and all 54 automated checks pass. Real X56 capability/read checks passed;
  final grab-crane actions and in-game Save/Cancel behaviour need user validation.

## 0.6.3-beta — crane reader blocked after startup (2026-12-10)

- Live non-invasive thread inspection located a blocked DirectInput acquire in
  FlightInput.Find called by the periodic crane rescan (pedal PID B679).
  Filter controller metadata before opening: the runtime opens only the chosen
  joystick; setup excludes rudder devices. Retain attached handles, rescan only
  when missing/disconnected instead of closing/reopening every three seconds.
- Crane setup reports a blocked reader after three seconds rather than silently
  awaiting it forever; no replacement sender starts over a blocked owner.
- Build and 54 tests pass. Selected X56: 480 read-only samples over eight seconds,
  retained handle, no input injected. Installed with existing mappings preserved.
  User still needs to confirm arm/pause and crane actions in the game.

## 0.6.2-beta — joystick capture (2026-12-10)

- Fix real X56 crane input: WinMM reported zero axes/buttons on this PC despite
  identifying the stick. Use the existing SDL2 backend for setup and runtime;
  verified X56 reports 5 axes, 17 buttons and 1 POV. Stable device identity saved.
- Detect per action: listen for one button, axis direction (including twist/yaw)
  or POV direction. Ignore already held controls, reject ambiguous moves,
  timeout after 20 seconds; cancel on Escape, focus/device loss or device change.
- Capture destination keys by pressing them. Theme the key fields and bound the
  dropdown height. Capturing never sends input to a game.
- Build passes; all 54 automated checks pass. Installed locally with rollback
  backup; physical capture and game/crane behaviour await the user's test.

## 0.6.1-beta — local installation (2026-12-10)

- Prepare optional crane setup for SnowRunner/RoadCraft: one selected controller,
  editable digital key bindings, arm/pause learning, paused start, neutral gate
  and focus/device-loss release. Preserve old maps with an explicit-save backup;
  refuse legacy mouse-camera maps. Build and all 53 automated checks pass.
  Installed executable verified by checksum; app responding. Crane setup UI
  interaction and real-game behaviour await the user's tests.
- Record ETS2 native axis/shifter feasibility; gearbox mapping remains research
  after stable crane controls, with separate validation for each game.
- Fix joystick-to-keys OFF while a game is running: cancel its sender and release
  held keys instead of waiting for game exit. A replacement sender waits for old
  key release, preventing duplicate worker ownership on rapid OFF/ON changes.
  Also stop on cancelled/failed launch and Preflight exit. Log rejected input
  batches without retries. Add a synthetic lifecycle/key-release test.
- Document mixed native/emulated input, prompt flicker versus duplicate actions,
  and the legacy SnowRunner camera/winch map's lack of dedicated crane controls.
- Add a dismissible SnowRunner HyperX advisory and launch notice, with a matching
  Known issues entry. Distinguish exact Cloud III USB identity, other HyperX
  hardware and software-only evidence; never infer a connected/defective device
  from NGENUITY alone. Refresh on device changes and repeat the passive check
  at launch. No HID product-string queries, driver changes or launch blocking.
- Keep launch notices scrollable on smaller windows. Synthetic advisory checks pass; live UI checks remain pending.
  Installed locally after the user finished gaming; original executable backed up.
- Document the authorized offline dump finding: main thread blocked in a HID
  product-name query during DirectInput enumeration; the enumerated VID/PID maps
  locally to HyperX Cloud III. Add the game's native device-list-refresh option
  to the SnowRunner guide. Device-disconnect confirmation and mitigation tests
  are pending; no driver/device is disabled automatically.
- Document the observed SnowRunner recovery to the title screen after Windows
  restart, the Cloud-restored-config false baseline, and staged reintroduction
  of software/features. Include the diagnosis in SnowRunner's setup guide;
  root cause and actual driving remain unconfirmed. No active-session changes.
- Turning head tracking off removes that game's matching Preflight automatic
  OpenTrack association. Preserve custom associations and all other games; warn
  that an already-open OpenTrack may cache the old association. Do not silently
  close/restart it. This change is source-only and still awaits build/live checks.
- SnowRunner triple-screen preparation waits for a responsive window before
  positioning. Window stabilization/watch skip unresponsive windows; an invalid
  handle while a game closes is retried rather than reported as a positioning
  failure. This is a startup-safety change, not a confirmed black-screen fix;
  live rendering with and without PreflightSpan still needs comparison.
- Refuse to reinstall a SnowRunner camera payload explicitly renamed
  `.preflight-disabled-*` for troubleshooting. Matching hashes/build fingerprints
  prove deployment compatibility checks, not successful game startup or camera motion.
- SnowRunner launch screen keeps an explicit startup notice visible and reports
  process detection rather than claiming loading/menu readiness. A prolonged
  black screen is under investigation, not presented as normal loading or as a
  proven consequence of any one optional feature. No automatic restart/timeout.
- Check for duplicate OpenTrack instances and parentless PS Eye helpers after a
  head-tracked game's actual executable exits, with a five-second teardown grace.
  Warn in the log and a dismissible banner without activating the window.
- A tracker staying open is normal, not proof of a camera leak. The check never
  stops processes, opens the camera, edits profiles or changes displays/FFB.
- Synthetic diagnosis coverage added; build and execution deferred while the
  user's active-session restriction remains in force. Installed 0.6.0 is unchanged.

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
