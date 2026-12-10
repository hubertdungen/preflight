# Joystick gearbox study (2026-12-10)

Status: research only. No gearbox mapper is enabled or installed. Priority:
recover stable controls, validate crane/mechanical-arm control in SnowRunner and
RoadCraft, then investigate shifting. All mapping must remain optional per game.
The user's "Roadmaster" is interpreted as RoadCraft, pending correction.

## Euro Truck Simulator 2

The official SCS advanced-input documentation explicitly allows custom shifter
positions reported as continuously held buttons, and more complex axis-based
input configuration (its example is an aircraft throttle). This makes a joystick
selector technically plausible, but does not establish that our implementation
works with the user's controller and current ETS2 profile.

Prefer the game's own DirectInput bindings/expressions over a second keyboard
sender. Investigate two separate modes:

- Sequential: forward/back requests one up/down shift per deliberate movement;
  require returning to neutral before another request. Never repeat at poll rate.
- Position selector: explicit gated positions and neutral, with range/splitter
  handling where required. A spring-centred joystick needs a deliberate latch
  policy: returning the stick to centre must not unexpectedly drop into neutral.

Preserve wheel/pedal axes and existing transmission preferences. Any future
controls.sii/gearbox changes require a preview, original backup and restore, with
the game closed. Identify actual device IDs from existing game.log/controls.sii;
never guess axis names, profile location or gear availability. Cloud profile
behaviour must be checked before writing. No driver installation is implied.

Sources reviewed:
- https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration
- https://eurotrucksimulator2.com/input_config.php

## SnowRunner and RoadCraft

Do not treat SnowRunner's A/H/N/R/L(+/-) selector as ordinary sequential gears.
Confirm the active controls and reliable supported input route before implementing
position selection. The camera-style legacy mouse mapper is not a suitable
foundation for stable gearbox control. Crane and shifting modes must be mutually
exclusive, explicitly selected and paused for menus/rebinding.

RoadCraft shifting capabilities and bindings still need separate verification;
crane support does not establish support for its transmission controls. No claim
that a working SnowRunner selector automatically transfers to RoadCraft or ETS2.

## Acceptance checks after crane controls are stable

Use a stationary vehicle first. Verify one change per deliberate action, correct
neutral/reverse/range behaviour, no crane action while shifting, no shift while
paused/in menus, no held keys on focus loss/unplug/exit, and no duplicate native
and emulated route. Then verify normal driving with the wheel and pedals.

## Findings from the user's PC and current sources (2026-12-10)

### Confirmed locally, read-only

ETS2 has a controls.sii under the redirected Documents/steam_profiles tree. Its
existing DirectInput aliases are: joy = X56 throttle, joy2 = X56 stick,
joy3 = MOZA R5 and joy4 = T-Rudder. The sequential bindings already include the
R5 plus Right Shift / Right Ctrl. Neutral also has an R5 binding. The H-shifter
position bindings currently point at throttle buttons. These must be preserved
unless the user explicitly chooses to replace them.

The local config contains g_trans = 3 and a splitter H-shifter layout. Record
these exact values, but verify the mode in the actual game before interpreting
it or changing transmission type. This is profile evidence, not proof that the
currently driven truck uses a particular transmission. Existing ZF/Volvo/Scania
layout files also exist. Do not equate shifter positions 1..6 with final gears
1..6 when range/splitter layouts are involved.

ATS was not detected as installed and no ATS Documents profile was found.
Accordingly its route is based on documentation/community examples, not a local
profile or real ATS test. Never copy ETS2's profile IDs, device aliases or layout
files blindly into ATS.

SnowRunner's saved settings select MozaR5. The inspected user_settings.cfg stores
wheel overrides but does not establish keyboard gear assignments. Its original
keyboard/mouse selector is not evidence that mouse simulation is required:
multiple community reports describe binding individual A/H/N/R/L(+/-) positions
to keyboard keys. Confirm the current game's key-binding page before designing
a fallback or assuming a modifier is required.

### Routes worth prototyping next

1. SnowRunner: direct position selection. Capture a physical input with Detect
   and a game-bound key for each supported range. Send one key tap per deliberate
   selection, retain the game's selected range when the spring-loaded stick
   returns to centre. A/H/N/R/L are transmission modes, not ordinary numbered
   forward gears. Only offer L+/L- when that gearbox has them. No mouse/cursor
   motion, no virtual controller or injected transmission mod is needed if the
   native bindings pass the first test.
2. ETS2: try native DirectInput expressions for forward/back sequential gestures
   first. Use the already observed X56 alias only in a PREVIEW proposal and
   calibrate the actual axis/sign. Add hysteresis and require return to neutral
   before a second selection; preserve existing R5 and keyboard routes. The game
   must be in a compatible sequential mode, explicitly chosen by the user.
3. ATS: reuse the adapter design, discover its own profile/devices/transmission
   and independently verify in-game. Shared SCS input concepts support the study;
   local readiness remains unconfirmed.
4. ETS2/ATS H-pattern: a separate advanced option. Native shifter positions use
   held state, range/splitter selectors and clutch policy. Decide explicitly
   whether centre means neutral or retain-selection. A flight stick's spring
   does not behave like a latched physical H-shifter. Do not reuse the one-shot
   SnowRunner keys as if they were equivalent.

The SCS docs provide custom axis-based shifter configuration, comparison and
memory functions; event-based gear mixes need edge behaviour validated in-game.
A config expression being syntactically plausible does not prove one shift per
movement. Any such proposal must preserve the original expression and be tested
first on a copy, then by the user at standstill.

### UX and ownership requirements

- Disabled by default, per game and selected controller. Configure through Detect,
  live preview and clear action names. Offer sequential and position modes only
  where supported; show what is native versus emulated.
- Crane/gear modes are mutually exclusive. Release any held outputs when switching
  mode, pausing, leaving the game, losing focus or disconnecting. A shared physical
  stick must never drive the crane and select a gear in the same gesture.
- Show a persistent state such as Paused / Crane / Gearbox, with the detected
  mode/arm control displayed. Do not hide useful state only in the log.
- Apply native SCS changes only with the game closed, a profile chooser, change
  preview and backup. Detect Cloud/OneDrive paths and restore conflicts; preserve
  all wheel, pedal, display, head-tracking and FFB values.
- Test one deliberate shift, held-stick no repeat, return-to-centre, noise around
  threshold, missing gears, neutral/reverse, range/splitter, pause/Alt-Tab/unplug,
  restart and coexistence with wheel/pedals. These tests are not yet performed.

Additional sources reviewed:
- https://www.reddit.com/r/snowrunner/comments/18dl4gg/for_pc_guessing_some_most_have_done_this_already/
- https://steamcommunity.com/app/1465360/discussions/0/3372657330758100320/
- https://steamcommunity.com/app/1465360/discussions/0/3722820527898618972/
- https://forum.scssoft.com/viewtopic.php?f=178&p=1400428&t=288627
  (search excerpt only; full page inaccessible during this review)
- https://steamcommunity.com/app/270880/discussions/0/3035978213224238609/

No active profile was changed. No gearbox feature was installed or enabled.
