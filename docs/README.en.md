<p align="center"><img src="logo-512.png" alt="Preflight" width="128"></p>

<h1 align="center">Preflight</h1>

<p align="center">Triple screens, HOTAS, head tracking and wheels, ready before every game.</p>

<p align="center"><a href="../README.md">Português</a></p>

**Download:** https://github.com/hubertdungen/preflight/releases

**Source:** https://github.com/hubertdungen/preflight

Preflight is a game launcher for Windows. Pick a game and press Play. It puts
the side monitors in the right mode, writes the wide resolution to the game's
config file, starts OpenTrack and spreads the window over the three screens.
When you quit, everything goes back the way it was.

<p align="center"><img src="media/preflight-tour.webp" alt="Preflight in 40 seconds: library, PC check, known issues and launch screen" width="860"></p>

<p align="center"><sub>MP4 video: <a href="https://github.com/hubertdungen/preflight/releases/latest">release page</a></sub></p>

## What it does

- **Triple screen without NVIDIA Surround.** One 7680×1440 window over three
  monitors, even with 1080p sides (through DSR/DLDSR). The sides only switch
  mode while you play.
- **Head tracking.** Starts OpenTrack with the game and the right profile
  (TrackIR/freetrack, UDP or mouse-look).
- **Setup guide.** Each game and the ⋯ menu explain PS Eye camera selection,
  measured FPS, exposure, lighting, calibration and curves, without changing
  profiles or installing drivers.
- **Pedals + stick (optional).** Flight/space pages offer a main absolute
  axis plus a fine temporary or relative correction. Three themed steps,
  moving-axis detection and live preview. Off by default per game. Analogue
  output needs an **already installed x64 vJoy** device; Preflight installs no
  driver. Preview works without it. **Virtual output and in-flight behaviour
  remain experimental and need testing in each game.** Bind only virtual yaw
  and clear the two physical yaw assignments, keeping other controls native.
- **Suggest a game.** The ⋯ menu collects a title, reason, features and link,
  then opens a GitHub issue draft to review and submit yourself. Nothing is
  posted and no diagnostics are attached automatically.
- **Plug-and-play controls.** Detects wheels, pedals, shifters, HOTAS,
  FarmStick, button boxes and gamepads as soon as you plug them in. It tells you
  straight away whether the game supports them, whether Preflight makes them
  work, or whether Steam Input is the better choice.
- **Wheels.** Per-brand steps (MOZA, Logitech, Thrustmaster, Fanatec and
  others) for each game. Saves and restores your wheel setup and bindings.
- **Joystick → keys (optional).** In SnowRunner and RoadCraft, which read no
  joysticks, your stick, throttle or button box works as keys and mouse
  (camera, winch, crane), from a key map you can edit.
- **Wheel centring force (optional).** In Arma 3 and the ground vehicles of
  Elite Dangerous, Star Citizen and War Thunder, which send the wheel no force,
  Preflight holds a light spring and damping. Not yet tried on a real wheel.
- **Known issues.** The most reported bugs of each game, with links to the
  sources (Steam, official forums, vendors). Each one says whether Preflight
  fixes it (✓), fixes part of it, whether a few steps fix it, or whether there
  is no fix yet. Issues that affect what you have plugged in come first.
- **Hide joysticks.** With HidHide, hides the controllers that confuse a game.
- **Launch screen.** Shows each step while the game starts, with a button to
  stop and put everything back.
- **Backups.** Before changing a game file, keeps a copy in
  `%LOCALAPPDATA%\Preflight\backups`.

<p align="center"><img src="screenshots/known-issues.png" alt="SnowRunner page with the PC check and known issues" width="860"></p>

<p align="center"><img src="screenshots/launch.png" alt="SnowRunner launch screen with its steps" width="860"></p>

## Games

| Game | Triple screen | Head tracking | Notes |
|---|---|---|---|
| War Thunder | ✓ [War Thunder Triple Screen](https://github.com/hubertdungen/war-thunder-triple-screen) | TrackIR | BattlEye-friendly: only the config file and normal window APIs |
| X4: Foundations | ✓ [X4 Triple Screen](https://github.com/hubertdungen/x4-triple-screen) | TrackIR | |
| Star Citizen | ✓ [Star Citizen Triple Screen](https://github.com/hubertdungen/star-citizen-triple-screen) | TrackIR | Easy Anti-Cheat-friendly: never touches the game process |
| Shadows of Doubt | ✓ [DoubtSpan](https://github.com/hubertdungen/doubtspan) | | |
| SpaceBourne 2 | ✓ [SB2 HOTAS](https://github.com/hubertdungen/SpaceBourne2-HOTAS) | UDP | HOTAS/HOSAS and head tracking through the bridge |
| Elite Dangerous | experimental | TrackIR | Native HOTAS |
| SnowRunner | experimental, full picture | mouse-look (experimental) | Wheels. A small helper (`version.dll`) makes the game see the whole row as one monitor, for the session only. MSAA becomes TAA for the session. Optional Joystick → keys |
| RoadCraft | experimental | mouse-look (experimental) | Wheels. Optional Joystick → keys |
| Arma 3 | experimental | TrackIR | BattlEye-friendly. Optional wheel centring force |
| Assetto Corsa | experimental, the game's own triple view | TrackIR | Wheels. Every drive started from the launcher stays spread until you close the launcher. Not yet tested in a real game |
| Wreckfest | experimental, one wide view | community mod (UDP), installed by Preflight | Wheels: Preflight adds the base to `customWheels.json` before every start (a MOZA R5 needs it for force feedback). The `version.dll` helper makes the game see the row as one monitor. No anti-cheat. Not yet tested in a real game |
| Wreckfest 2 | experimental (early access), the `version.dll` helper | community mod (UDP), installed by Preflight | Wheels with native force feedback; a MOZA is bound by hand once. The game has a hidden Triple Screen menu that may show up at the row's width. Since Content Update 10 the servers check for modified clients: try triple offline first. Not yet tested in a real game |
| DiRT Rally 2.0 | experimental, one wide view, HUD in the centre | TrackIR | Wheels: Preflight adds the base to `device_defines.xml` before every start (without it, no force feedback). Valve Anti-Cheat: Preflight puts no DLL there; it only edits settings files and moves the window. Not yet tested in a real game |
| Euro Truck Simulator 2 | experimental | TrackIR | Wheels. Not yet tested in a real game |
| American Truck Simulator | experimental | TrackIR | Wheels. Not yet tested in a real game |
| DCS World | experimental | TrackIR | 3-monitor setup with the menus on the centre screen. Not yet tested in a real game |
| Microsoft Flight Simulator 2020 | the sim's own multi-window | TrackIR | Saves and restores your multi-window layout. Not yet tested in a real game |
| Microsoft Flight Simulator 2024 | the sim's own multi-window | TrackIR | Same as 2020. Not yet tested in a real game |

**Experimental** means Preflight writes the wide resolution to the game's file
and spreads the borderless window over the three screens, without a dedicated
tool.

Other Steam games: ⋯ menu › *Add your own game (games.json)*. They get Play and
an experimental triple screen.

**Triple-screen performance:** the game draws the whole row, for example
7680×1440, about 3× the pixels of one 1440p monitor. Preflight tells you this
before the game starts. Anti-aliasing costs the most: MSAA and supersampling
grow with the width, while TAA and FXAA are light. Lower it first, then shadows
and view distance.

## Requirements

- Windows 10 or 11, 64-bit. .NET Framework 4.8 ships with Windows.
- For triple screen: three monitors in a row, Windows scale at 100% on all
  three. With 1080p sides and a 1440p centre, turn on the DSR/DLDSR factor in
  the NVIDIA Control Panel that gives the sides 2560×1440. NVIDIA Surround is
  not needed.
- Optional: [OpenTrack](https://github.com/opentrack/opentrack) for head
  tracking, [HidHide](https://github.com/nefarius/HidHide) to hide joysticks
  (Preflight offers to install it).

## Install

1. Download `Preflight.exe` from the [releases page](https://github.com/hubertdungen/preflight/releases).
2. Open it. The exe is not signed, so Windows may show SmartScreen:
   *More info* › *Run anyway*.
3. In the ⋯ menu, *Add Preflight to the Start menu* copies it to
   `%LOCALAPPDATA%\Programs\Preflight` and creates the shortcut. No admin
   rights needed.

Each game's tool is downloaded from its GitHub release the first time you press
Play, and checked with SHA-256. *Check for updates* looks for new versions of
Preflight and of the tools.

## Safety

- No DLL injection into games, no memory reads or writes, no anti-cheat
  bypass. Preflight uses the normal config files and Windows window APIs.
- Two exceptions, both in single-player games: X4 Triple Screen loads a window
  hook into X4, and SB2 HOTAS installs a UE4SS mod into SpaceBourne 2.
- Every changed file is backed up and put back at the end. If the PC switches
  off mid-game, Preflight puts everything back the next time it opens.
- No independent tool can promise what an anti-cheat will decide. Read the
  source before using it with online games.

## Data

Everything lives in `%LOCALAPPDATA%\Preflight`: settings, logs, backups, tools
and cover art. The ⋯ menu opens that folder and this session's log. There is
one log per session, deleted after 14 days (40 files and 20 MB at most).

**Something went wrong?** ⋯ menu › **Report a problem…** saves a zip to your
Desktop with the recent logs, the settings and a list of monitors, games and
tools, without your Windows user name, PC name or Steam account number. Open an
[issue](https://github.com/hubertdungen/preflight/issues/new), say what happened
and drag the zip in.

## Build

```powershell
cd src
dotnet build -c Release
bin\Release\Preflight.exe --self-test report.txt
```

The self-test checks every config-file write and restore, and the known-issues
catalogue.

## Research

The sources behind the known issues, the wheel guides and the new games are in
[docs/research](research).

## License

[MIT](../LICENSE). Games, trademarks and cover art belong to their owners. Cover
art is read from Steam and the launchers on your PC; it does not ship with
Preflight.

<p align="center"><a href="https://dlforge.dungenlabs.com"><picture><source media="(prefers-color-scheme: dark)" srcset="branding/dlforge-logo-negative.svg"><img src="branding/dlforge-logo.svg" alt="DL Forge" width="120"></picture></a></p>
