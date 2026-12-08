# Changelog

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
