# Changelog

## 0.2.2-beta — unreleased

- SnowRunner triple screen: Preflight now writes Windowed mode, the window size
  and the render size (`WindowMode`, `WindowSizeX/Y`, `OutputSizeX/Y` in
  `video.cfg`) and puts them back when you quit. **Still stretched:** tests show
  SnowRunner limits its window and render to one monitor's size whatever the file
  says, so the 7680×1440 window shows a 2560-wide picture. A fix that makes the
  game see one wide monitor is being worked on; the mode says so meanwhile.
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
