# BeamNG.drive integration — experimental

The catalogue includes Steam app 284160, normal launch, wheel/FFB/controller
guidance, OpenTrack via native TrackIR, controller-software profile associations,
control backup/restore, and experimental three-screen window preparation.

## Native three-screen setup

Follow BeamNG's [Multi-Monitor Render guide](https://documentation.beamng.com/tutorials/triple_monitor/):
use three matching monitor models/types, Borderless, Surround/Eyefinity disabled,
enable Multi-Monitor Render in Options → Display, adjust the side angles, Apply.
Mixed physical panels remain outside the documented requirements even if DSR
makes their resolutions equal.

Preflight's experimental triple button prepares its normal equal-height row,
launches BeamNG and spans the game window. It records/restores its own display
and scaling changes on exit or cancellation through the existing session code.
It does not set native multi-view flags, monitor angles or FOV, and does not
rewrite BeamNG graphics files. Native options you enable in BeamNG remain your
settings; disable Multi-Monitor Render there to return to a native single view.
A wide game window is not proof of correctly projected independent side views.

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
experimental triple-mode metadata and user-folder parsing, using temporary INIs.
No live BeamNG game, three-camera projection, wheel FFB or tracking test has been
performed. Compatibility with the user's mixed-monitor rig needs a real session.
