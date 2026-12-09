# SnowRunner: optional injected camera, OpenTrack and wheel setup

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
