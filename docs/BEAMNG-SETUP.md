# BeamNG.drive integration — experimental

The catalogue includes Steam app 284160, normal launch, wheel/FFB/controller
guidance, OpenTrack via native TrackIR, controller-software profile associations,
control backup/restore, and an experimental Triple screen mode.

## Three-screen setup

Preflight's Triple screen button sets BeamNG to **Window** mode at the row's
size (7680x1440 on three 2560x1440 screens) in `settings/settings.json`, on the
middle monitor, then starts the game and spreads its window over the three
monitors. In Borderless the game fits itself back to one monitor whatever size
it is given: on 2026-12-13 Preflight moved it back 24 times and gave up. The
display mode, monitor, resolution, refresh rate and window placement are put
back when the game closes (the game saves the 60 Hz it ran at in the wide
window). Graphics settings are left alone.

The picture is one wide view, stretched at the sides. BeamNG's own
[Multi-Monitor Render](https://documentation.beamng.com/tutorials/triple_monitor/)
draws each side with its own camera, but it documents three matching monitors
in Borderless; Preflight neither uses nor sets it.

BeamNG runs about six processes named `BeamNG.drive.x64`; only one has the
window. Preflight follows the one with the window.

## OpenTrack and controllers

BeamNG documents [official TrackIR support](https://www.beamng.com/game/news/patch/beamng-drive-v0-23/).
The normal Preflight switch prepares a freetrack-output OpenTrack profile and
opens OpenTrack before the game. If the camera is unresponsive, start tracking
before launching/restarting BeamNG and test its driver camera. No injected camera
or FFB gain proxy is deployed for BeamNG.

BeamNG's [controller list](https://documentation.beamng.com/support/hardware/)
includes the MOZA R5 (346E:0004), with a rim-specific default-binding caveat.
Use the game's Hardware view to check every axis and bind steering with direct
filtering. Configure native FFB in its own tab; Preflight leaves the hardware
torque limit unchanged. Software-profile associations are optional and off by
default, as in the other games. Native preset loading is not claimed unverified.

## Backup locations

The user folder is resolved through BeamNG's documented
[version/user-folder INI](https://documentation.beamng.com/support/version/).
Bindings are read from `settings/inputmaps/*.json` and per-vehicle inputmaps,
following the [official bindings documentation](https://documentation.beamng.com/modding/input/bindings/).
Preflight's existing save/restore stores exact files. It does not construct axis
bindings, tune FFB, or edit the INI pointer. Custom absolute and relative folders
are supported; default is `%LOCALAPPDATA%\BeamNG\BeamNG.drive\current`.

## Validation status

Build/self-tests check catalogue wiring, native tracking/output classification,
triple-mode metadata, the settings.json change and its exact restore, and
user-folder parsing, using temporary files. On 2026-12-13 BeamNG ran across three
2560x1440 monitors in Window mode at 7680x1440 (DirectX 12 and Vulkan); the
settings were written by hand while the cause was found, so Preflight's own
switch still needs a real session. No wheel FFB or head-tracking test has been
performed.
