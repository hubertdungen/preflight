# Two-source yaw / rudder mixing — checked 8 December 2026

The requested feature is a bounded analogue mix: an absolute main input plus
an independently adjustable fine correction. In relative mode the secondary
input changes an accumulated offset at a configurable rate. This differs
from two devices appearing in a game's controller list, two alternative
bindings, or a button acting as rudder trim. Rudder is the control surface;
yaw is rotation about the vertical axis. This feature changes the commanded
axis, not a game's flight physics or aircraft trim system.

## Catalogue audit

| Existing Preflight title | Evidence and conclusion | Mixer relevance / remaining check |
|---|---|---|
| War Thunder | Official axis guide documents one axis configuration, multiplier, correction and relative mode. Independent per-device weighting/relative behaviour is not established by that guide. The user reports the native binding limitation. | Primary use case. Bind one virtual Yaw axis; test Full-real controls in Test Flight. Current mixed analogue behaviour still needs in-game validation. |
| MSFS 2020 | Official support explicitly warns about duplicate rudder assignments on joystick and pedals. Multiple assignments are possible, but can compete. | A controlled mix can replace competing physical assignments. Keep a separate preset. |
| MSFS 2024 | Present in catalogue; the older Microsoft support article is not proof of every current 2024 behaviour. | Candidate, pending a current local flight test. Do not claim a blanket inability to bind two devices. |
| DCS World | Eagle Dynamics' controller walkthrough shows one axis column per detected device. | Native multi-device assignments exist. The proposed weighted relative mix is optional, not a repair for a one-device restriction. Test per aircraft and remove competing rudder cells. |
| SpaceBourne 2 | Developer announcements for 3.1.0 document up to eight devices and two bindings per action. | Native multi-device HOTAS exists. Weighted relative mixing is not proven. Avoid simultaneous native virtual yaw and the bridge's own flight-control output. |
| Star Citizen | RSI documents sticks, rudders and other peripherals with per-device profiles. | Candidate for fine yaw control, but no verified native weighted/relative mixing contract. Test current patch and binding slots. |
| Elite Dangerous | Official manual has normal and alternate flight control sets. | Alternative control modes are not evidence of simultaneous additive mixing. Candidate; check landing overrides and training flight. |
| X4: Foundations | Official controller manual exists but direct reading was blocked by the site's bot checkpoint. | No definitive native mixing restriction claimed. Candidate pending local test; check adaptive steering and roll/yaw swap. |
| Arma 3 | Bohemia tracker T185354 is a user report of reduced analogue range with several controllers, not a publisher confirmation of a universal fault. | Candidate for plane/helicopter pedals; verify full range and current bindings. |

The remaining six catalogue entries (Shadows of Doubt, SnowRunner, RoadCraft,
Assetto Corsa, ETS2 and ATS) are not offered an aircraft yaw mixer. Steering,
clutch/brake merging and mouse-look have different semantics. Custom user
games do not silently acquire this feature.

## Primary sources

- [War Thunder axis guide](https://wiki.warthunder.com/controls/4785-setting-up-control-axis-and-sensitivity)
- [Microsoft peripheral FAQ](https://flightsimulator.zendesk.com/hc/en-us/articles/360016018600-Peripheral-Control-Settings-Overview-and-FAQ)
- [DCS controller walkthrough](https://www.digitalcombatsimulator.com/upload/iblock/65c/DCS_World_Input_Controller_Walk_Through_EN.pdf)
- [SB2 developer announcements](https://steamcommunity.com/app/1646850/announcements/)
- [RSI peripheral setup](https://support.robertsspaceindustries.com/hc/en-us/articles/360000134267-Set-up-keybindings-for-your-peripherals)
- [Elite official manual](https://hosting.zaonce.net/elite/website/assets/ELITE-DANGEROUS-GAME-MANUAL.pdf)
- [X4 controller manual — access blocked](https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Joystick%20and%20Controller%20Configuration%20and%20Options/)
- [Bohemia T185354 — user report](https://feedback.bistudio.com/T185354)
- [vJoy interface definitions](https://github.com/shauleiz/vJoy/blob/master/SDK/inc/vjoyinterface.h)

## SB2 HOTAS code review

Read `source/Bridge/Core.cs`, `Sdl.cs` and `BridgeForm.cs` from
[hubertdungen/SpaceBourne2-HOTAS](https://github.com/hubertdungen/SpaceBourne2-HOTAS).
The bridge uses SDL2, explicit per-axis min/centre/max calibration, dead zones,
curves, stable device keys and live monitoring. The movement dictionary has
one binding per movement; its update loop normalizes that binding before
writing the SB2-specific state frame. Reverse thrust is a separate subtractive
axis. It is not an existing general-purpose two-source yaw mixer. Its file
protocol is consumed by its UE4SS mod, not by War Thunder or other games.

Preflight follows its input monitoring and explicit opt-in principles, and
uses SDL2 for the new mixer. The existing WinMM joystick-to-keys feature is
unchanged. This matters on the dev PC: WinMM enumerated the X-56 stick with
zero usable axes and all values at -1, whereas SDL2 reads five axes with
centred values. The new reader handles up to 32 axes, normalizes signed SDL
values to -1..1 and identifies devices by vendor/product plus serial or USB
path. It does not silently select the first ambiguous device. No SB2 mod or
file protocol was copied; vJoy provides the generic output instead.

SDL2 2.32.10 x64 comes from the official SDL release. Its zip SHA-256 was
checked against GitHub's published release-asset digest. The unmodified
runtime and its required README are embedded and extracted together under
Preflight's own tools folder. See THIRD-PARTY-NOTICES.txt. The interface uses
themed cards, three steps and a persistent monitor instead of SB2's dense form.

## Validation boundaries

The dev PC has X-56 stick (5 axes), throttle (8 axes) and T-Rudder (3 axes)
readable through SDL2, but no vJoy installation. Engine arithmetic, relative integration, clamping,
anti-windup, neutral gating, disconnect/focus handling, settings compatibility
and draft URL escaping are covered by the self-test. A successful build or
moving preview does not validate vJoy output, hotplug end-to-end or a game's
flight behaviour. No driver installation or game binding modification was
performed. Existing OpenTrack camera profiles are preserved. Physical full
travel, axis detection while moving, hotplug and in-game output remain pending
unless separately confirmed by the user; centred samples alone are not a
physical control test.
