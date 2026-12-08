# Euro Truck Simulator 2 and American Truck Simulator: research notes

Collected 7 Dec 2026 from the SCS modding wiki, vendor support pages and community threads.
Lines marked **(unverified)** come from forum posts or search snippets only. Neither game is
installed on the dev machine, so Preflight treats both as **experimental**.

| | ETS2 | ATS |
|---|---|---|
| Steam app id | 227300 | 270880 |
| Exe | `bin\win_x64\eurotrucks2.exe` | `bin\win_x64\amtrucks.exe` (unverified) |
| Settings | `Documents\Euro Truck Simulator 2\config.cfg` | `Documents\American Truck Simulator\config.cfg` |
| Profiles | `profiles\<hex>\` or `steam_profiles\<hex>\` (Steam Cloud) | same |

`config.cfg` lines look like `uset <cvar> "<value>"`. `-homedir <path>` moves the Documents folder.
`-nointro` skips the intro videos. `steam://run/227300//-nointro/` is the documented form, but the
arguments may be ignored; `steam://launch/<id>/dialog` respects the saved launch options.
`-mm_*` options are memory pools, **not** multi-monitor.

## Triple screens

Official (engine-wide, [wiki][mm]):

- SCS only supports one big Windows screen (NVIDIA Surround / AMD Eyefinity). Turn bezel
  correction off in the driver and use the game's values instead.
- `r_multimon_mode`: 0 one wide view (default), 1 one view with UI centred, 2 three views,
  3 three views + dash screen, 4 custom file. Modes 0–3 need 3+ screens and at least 2.5:1.
- Mode 2/3 bezel and FOV: `r_multimon_border_fov_left/right` (degrees),
  `r_multimon_fov_horizontal/vertical`, `r_multimon_vert_offset_*`, `r_multimon_rotation_*`,
  `r_multimon_interior_in_main`. Leave them unset to keep the seat FOV slider. The wiki also
  recommends `g_interior_camera_zero_pitch 1`.
- Mode 4 reads `Documents\<game>\multimon_config.sii` (created on first start in mode 4). Keys:
  `normalized_x/y/width/height` (0–1 from bottom-left), `heading/pitch/roll_offset`,
  `horizontal/vertical_fov_override`, `normalized_ui_x/width`… Exact file syntax unverified.
- Console: `multimon init one|three|three_with_dash|empty`, `add`, `set`, `list`, `make_primary`,
  `reload`. **`multimon save` is required** or console changes are lost ([console][mmc]).

Without Surround (community recipe, [SCS forum][span], also works on Linux in 2026):

1. Make the centre screen the primary display.
2. `uset r_mode_width "7680"`, `uset r_mode_height "1440"`, `uset r_windowed_borderless "1"`,
   `uset r_fullscreen "0"`.
3. In the dev console: `g_mode 7680 1440 60 0` (forces 60 Hz on every display).

Since 1.50 there is no exclusive fullscreen, which broke older spanned setups ([Steam][150]).
Preflight's plan: back up `config.cfg`, write the borderless span lines plus `r_multimon_mode 2`,
spread the window with the existing WindowSpan code, restore the file afterwards.

## Head tracking

- Native TrackIR and Tobii. Others via OpenTrack ([Steam guide][ht]).
- Turn it on with `uset g_trackir "1"`. Start OpenTrack first; tune in OpenTrack, not in game.
- OpenTrack output: **freetrack 2.0 Enhanced**, interface **Enable both** ([Eyeware][eye]).
- An in-game toggle key turns head tracking on and off; it is the usual cause of "mouse look
  broken" ([ATS thread][toggle]). Roll is reportedly ignored (unverified).

## Wheels and force feedback

- `controls.sii` (per profile) holds `constant` lines (`c_steer_dz`, `c_jcombined`, `c_throt_dz`,
  `c_brake_dz`) and `mix` formulas ([advanced input][adv]). `constant c_ff_gain` seen in user
  files (unverified).
- **Combined pedals:** `constant c_jcombined 0.000000` separates them.
- **No safe in-game amplifier.** `ffb_lut.sii` (since 1.42, any wheel) clamps `output_values`
  to 0–1: it reshapes the curve but cannot amplify ([FFB LUT][lut]). Raise strength in the vendor
  software (Pit House, G HUB, Fanatec, Thrustmaster) and avoid clipping.
- Rotation: match driver and game. Logitech's RS50 guide uses 2520° in both with Filter 3,
  Dampener 60 ([Logitech][rs50]); a T300 thread uses 900°.
- **MOZA telemetry:** copy `ETS2SharedMemoryMapPlugin64.dll` into `bin\win_x64\plugins` (create
  it), turn on ETS2/ATS telemetry in Pit House, run Pit House as admin if stalks don't sync
  ([MOZA][moza], [stalk FAQ][stalk]). An "advanced SDK features" prompt shows on every launch and
  cannot be turned off ([SimRacingStudio][srs]).

## Secondary controllers (button boxes, shifters, sticks)

- Alias lines: ``device joy `di8.'{GUID}|{GUID}'` ``. IDs are in `game.log`
  (`[di8] Initializing device 'NAME' as 'ID'`). The UI handles up to 5 joysticks.
- Mix example: ``mix lighton `joy2.b5?0 | semantical.lighton?0` ``. **`?0` returns 0 when the
  device is missing**, so binding an unplugged device is safe.
- Inputs: `b1–b128`, `x y z rx ry rz`, `sl1 sl2`, `pov_N_dir`.
- H-shifter: `gearsel1on/off`, `gearsel2on/off` exist but are not in the UI.
- FarmStick is plug-and-play only in Farming Simulator 22 ([Thrustmaster][farm]); bind by hand.
- Edit `controls.sii` only with the game closed and keep a backup. With Steam Cloud, edit the
  `steam_profiles` copy (Steam may resync).

## Known bugs (used by Preflight's Known issues list)

| # | Problem | Fix | Preflight |
|---|---|---|---|
| 1 | Wheel, pedals or stalk move the mouse cursor (MOZA, Logitech, TM) | Options › Controls › Alternate mouse cursor controller = Ignore, or back up and delete `global_controls.sii` | Partial: backs up and removes the file with the game closed |
| 2 | FFB goes limp after alt-tab (Fanatec DD1, Simucube 2) | Don't move focus; toggle FFB off/on | No: Preflight just avoids stealing focus |
| 3 | Wheel stiff, FFB settings ignored (G29/G920) | Move Overall gain off 0 | Steps only |
| 4 | Wheel lost after an update or device change | Rename `controls.sii` to `.bak`, rerun the Input Wizard | Partial: backs up controls |
| 5 | Triple screen on one monitor / black sides after 1.50 | Borderless 7680-wide recipe; Linux: gamescope | Partial: writes config; `g_mode` needs the console |
| 6 | Mode 4 edits lost on restart | `multimon save` | Steps only |
| 7 | Mouse look broken by head tracking | Toggle key or `g_trackir 0` | Yes: sets `g_trackir` to match OpenTrack |
| 8 | OpenTrack not detected | Start OpenTrack first, freetrack 2.0 Enhanced + Enable both, `g_trackir 1` | Yes |
| 9 | Pedals on a combined axis | `c_jcombined 0` | Steps (automatable later) |
| 10 | Telemetry plugin not loading | DLL in `bin\win_x64\plugins`, OK the SDK prompt | Partial: copies the DLL if Pit House has it |

Links: [moza], [mouse1], [mouse2], [alt], [stiff], [lost], [150], [mmc], [toggle], [srs].

## Not found

An SCS launcher; an official triple-screen recommendation after 2016; `config_local.cfg`;
SimHub's install method; the meaning of `g_fov`; a safe FFB amplification limit; analog
handbrake support; joystick look-around; ATS-only differences.

[mm]: https://modding.scssoft.com/wiki/Documentation/Engine/Multi_monitor_configuration
[mmc]: https://modding.scssoft.com/wiki/Documentation/Engine/Console/Commands/multimon
[span]: https://forum.scssoft.com/viewtopic.php?p=2073189
[150]: https://steamcommunity.com/app/227300/discussions/0/4336483289190885216
[ht]: https://steamcommunity.com/app/227300/discussions/0/632295528254699161
[eye]: https://beam.eyeware.tech/support/opentrack/
[toggle]: https://steamcommunity.com/app/270880/discussions/0/3836549485422923556
[adv]: https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration
[lut]: https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration/Force_feedback_LUT
[rs50]: https://www.logitechg.com/en-eu/discover/learn/ets2-rs50-wheel-settings
[moza]: https://support.mozaracing.com/en/support/solutions/articles/70000627859-euro-truck-simulator-2
[stalk]: https://support.mozaracing.com/en/support/solutions/articles/70000669136-multi-function-stalk-faq
[srs]: https://simracingstudio.freshdesk.com/support/solutions/articles/35000214610-american-truck-simulator-euro-truck-simulator-2-troubleshooting
[farm]: https://thrustmaster.com/products/simtask-farmstick
[mouse1]: https://steamcommunity.com/app/227300/discussions/0/3460470383685222033
[mouse2]: https://steamcommunity.com/app/227300/discussions/0/558752449706491264
[alt]: https://community.granitedevices.com/t/truck-sim-question-for-simucube-2-owners-does-alt-tab-mess-up-force-feedback/8250
[stiff]: https://steamcommunity.com/app/227300/discussions/0/1743394605019237840
[lost]: https://steamcommunity.com/app/227300/discussions/0/1327844097110752412
