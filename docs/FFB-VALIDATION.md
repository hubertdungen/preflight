# Force feedback measurement and optional amplification

## Scope

0.4.0-beta implements the measurement-first route of FORCE-FEEDBACK-PLAN.md.
This is experimental software, **not hardware-validated FFB support**. Supported
candidate IDs: `snowrunner`, `roadcraft`, `ets2`, `ats`, `assetto-corsa`. Each
installation must have an x64 executable importing dinput8!DirectInput8Create.
Other architectures, COM-only/delay-loaded paths and unrecognised bases are not
enabled. Anti-cheat titles and unknown games are excluded. Existing dinput8 mods
are never replaced or chained. SnowRunner's version.dll screen helper is separate.

Prefer the game's own gain settings first, particularly in AC and ETS2/ATS.
No vendor SDK is called, no driver is installed and no Pit House setting is read
or increased. DirectInput command values/gains remain within their API range;
the configured hardware limit remains the wheel driver's responsibility. Its
physical enforcement must be checked with a real wheel before claiming it tested.

## Measurement and eligibility

Off is the default. Choose Measure, launch through Preflight, drive through
corners and rough surfaces, then quit. Reports are in `%LOCALAPPDATA%\Preflight\logs`.
Sampling runs every 50 ms and at effect updates/stops so short command peaks are
included. Reports are saved about once a second. Near-limit samples are those
whose summed conservative original-force bound is at least 95%; counts include
update-triggered samples, so their ratio is a sample ratio, not a time fraction.
Active duration uses wall-clock intervals capped at 100 ms to avoid counting
suspended/stalled monitor time as a completed drive.

The bound sums absolute worst-case effect envelopes before cancellation, with
effect and device gains. For periodic forces it includes magnitude plus offset;
for conditions it uses coefficient/saturation limits over the full input range.
This can refuse amplification even when the force felt in practice is weak.
It does not measure instantaneous hardware force or Nm. Driver auto-centring
must be known off; hardware-triggered forces, unknown effect data, vendor Escape,
untracked COM interfaces or driver failures prevent qualification. COM activation
that bypasses the proxy produces no useful capture, which cannot unlock gain.

Require 30 seconds of active known FFB, one captured base, a nonzero command peak
below 90%, zero unknown/near-limit samples, and an unboosted report matching the
wheel VID:PID and executable SHA-256, no older than seven days. The gain ceiling
is `min(200, floor((0.9 / peak) * 20) * 5)` percent, at least 100. A representative
drive is essential: a different road, car or in-game gain can consume more margin.
Re-measure after those changes. Output near-limit counts are also recorded.

Amplification consumes device gain headroom first, then effect gain, then force
magnitudes/offsets/ramp endpoints/condition coefficients and saturation/envelope
levels. A smooth knee above 70% bounds force fields without weakening the
original signal. Axes, direction, time, condition positions and dead bands stay
unchanged. GetProperty/GetParameters return game-requested original values.

## Ownership and lifetime

A durable per-game session record precedes deployment. File creation refuses any
existing DLL or ini. Cleanup removes only an ini with the exact session token and
a DLL matching the recorded SHA-256. A locked owned DLL may be renamed
`.preflight-old` and retried. Launch monitoring spans AC's launcher between drives.
Startup and periodic recovery retry abandoned sessions after the game closes.
Closing/crashing Preflight or removing its ini makes the native monitor restore
original game gains/effects. Unknown force paths also restore and disable boost.
No ini means plain forwarding to System32's dinput8.dll.

## Verified without a wheel

- Native math and mock COM tests: identity at 100%, signed bounds, device/effect
  headroom, periodic combined cap, condition positions/dead bands, envelopes,
  partial updates, original readback, COM identity, stop/pause/reset/release and
  fallback after unknown commands.
- Built DLL exports and factory forwarding to real Windows DirectInput with no ini.
- Opt-in probe host exercises session/report creation, without opening a wheel or
  creating an effect. Zero captured devices do not count as a useful baseline.
- Managed self-tests cover eligibility failures, separation from centring,
  allowlist exclusions, executable import parsing and temporary deployment,
  preservation of foreign/replacement files, and owned cleanup.
- The application panel is visually inspected and its locked/no-wheel state tested.

Reproduce: `pwsh -File native/PreflightGain/build.ps1`, build `src/Preflight.csproj`
in Release, then `Preflight.exe --self-test report.txt`. Native tests send no force.

## Still needs a real wheel and each game

1. Capture a representative original-strength drive in every offered game. Verify
   the intended base only, active duration, force types, peak and near-limit counts.
2. Compare Off and Measure: input bindings, force feel and game readback must match.
3. If measurement unlocks gain, start near 100%, compare progressively up to the
   allowed ceiling, and inspect output near-limit counts/feel. Re-measure if game
   gain, car or terrain changes. Test several supported wheels and firmware versions.
4. Confirm the Pit House physical torque limit is unchanged and enforced. Software
   range tests are not proof of actual torque or driver behaviour.
5. Test wheel disconnect/reconnect, focus changes, effect reset/recreation, game
   crash, Preflight close/crash, launcher re-entry and locked DLL recovery. Verify
   original forces return when boost is disabled, without duplicate effects.

No real SnowRunner/other game force stream, road feel, physical clipping or vendor
torque cap was measured on the development PC: no FFB wheel was detected.
