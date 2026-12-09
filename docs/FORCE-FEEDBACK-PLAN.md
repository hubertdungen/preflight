# Force feedback plan: amplifier and per-game force

Original plan written 2026-12-08 against Preflight 0.2.3 (unreleased).

**Implementation update (0.4.0-beta):** original-signal measurement, conservative
headroom gating and optional per-game 100–200% amplification are implemented for
the x64 DirectInput import path of SnowRunner, RoadCraft, ETS2, ATS and Assetto
Corsa. See [FFB validation](FFB-VALIDATION.md) for what was tested and the hardware
checks still outstanding. The historical research/alternatives below remain a
plan, including SDK integrations and telemetry-generated effects; those are not
implemented. No real force-feedback wheel was available during implementation.

Two follow-ups to the 0.2.3 **Wheel centring force**:

1. An optional, per-game **amplifier** for games that already send wheel force, but too weakly
   (SnowRunner, RoadCraft, ETS2/ATS, Assetto Corsa).
2. Per-game **force-feedback "mods"**: forces built from telemetry for games that send none
   (Arma 3, the Elite SRV, Star Citizen ground vehicles, War Thunder tanks).

How to read the labels:

- Every claim has a link. The link list is at the end.
- **UNVERIFIED** means no source confirmed it.
- *(snippet)* means the claim was seen only in a search-result excerpt, because the page itself refused the fetch.
- **Local check** means a read-only look at the game files on the dev PC on 2026-12-08.
- *Inference* means my own reasoning from the cited facts.

Hard rules, as before: never work around anti-cheat, and nothing that injects into BattlEye or EAC games.

## Summary

- **Test what exists first.** The 0.2.3 centring helper has never run on a real force-feedback wheel. Test it on the MOZA R3 before building on it.
- **The amplifier has three routes, used in this order:**
  1. The game's own headroom. ETS2/ATS and Assetto Corsa sliders go past 100%.
  2. The wheel software's strength. MOZA has an official SDK call for it.
  3. A `dinput8.dll` proxy, only for games with no anti-cheat: SnowRunner, RoadCraft, ETS2/ATS and Assetto Corsa. Never for War Thunder, Star Citizen or Arma 3.
- **The proxy can't exceed the wheel's own maximum.** In DirectInput, 10000 already means the wheel's full configured force, and gain cannot raise it ([gain][di-gain]). A proxy can only lift the quieter forces, like an audio compressor.
  - So the proxy starts as a **measuring mode**: it logs how hard the game drives the wheel.
  - If the game already reaches full scale, the fix is the wheel software, not the proxy.
- **Per-game force has two real telemetry sources:**
  - War Thunder tanks: `localhost:8111/indicators`. Gaijin staff call overlays from this data "not a bannable offense" ([forum][wt-ok]).
  - The Elite SRV: `Status.json`, which Frontier documents for tool makers ([journal manual][ed-journal]).
- **Star Citizen has no allowed telemetry**, so it gets input-only forces.
- **Arma 3 would need a DLL extension inside a BattlEye game**, which breaks the rule. It stays input-only unless you decide otherwise (see [Decisions](#7-decisions-for-you)).
- **Games that already drive the wheel can't get Preflight's forces on top.** That covers AC, ETS2/ATS, SnowRunner and RoadCraft. The game holds the wheel's force feedback exclusively, and the helper steps aside.
- **Rough total:** about 3 to 5 weeks of work for everything recommended (see [Order and sizes](#6-recommended-order-and-sizes)).

## 1. Where Preflight stands (0.2.3)

- [`src/Core/WheelForce.cs`](../src/Core/WheelForce.cs) starts [`PreflightForce.exe`](../native/PreflightForce/PreflightForce.cpp) for Arma 3, Elite, Star Citizen and War Thunder, when you switch it on for the game.
  - The helper opens the wheel through DirectInput 8 with exclusive, background access on its own hidden window.
  - It plays a spring (`GUID_Spring`) and a damper (`GUID_Damper`), capped at 60% of the wheel's force.
  - If the game already holds the wheel's force feedback, `Acquire` fails with `DIERR_OTHERAPPHASPRIO`. The helper then says `busy` and exits with code 3.
  - It stops when the game exits or when Preflight closes its stdin. Today stdin is only read for end-of-file.
- [`native/PreflightSpan`](../native/PreflightSpan/PreflightSpan.cpp) is a `version.dll` proxy, with [`SpanHook.cs`](../src/Core/SpanHook.cs) doing the deployment.
  - It carries a marker string and does nothing without its ini.
  - It is removed after the session; if the file is still locked, it is renamed and deleted next time.
  - It never replaces a foreign `version.dll`.
  - It already patches import tables (`PatchImports`) and COM method tables (`PatchVtbl`).
  - **The amplifier proxy reuses this whole pattern.**
- Preflight already works with HidHide ([`HidHide.cs`](../src/Core/HidHide.cs)). This matters for route c2 below.
- Earlier research already covers parts of this:
  - [`docs/research/snowrunner-roadcraft-wheels.md`](research/snowrunner-roadcraft-wheels.md) §3: amplifier options for the two Saber games.
  - [`docs/research/ets2-ats.md`](research/ets2-ats.md): `ffb_lut.sii` can't amplify; MOZA telemetry plugin.

## 2. Per-game table

| Game | Anti-cheat | Wheel/stick input API | Game's own wheel force | `dinput8` proxy allowed? | Amplifier route | Per-game force ("mod") route |
|---|---|---|---|---|---|---|
| War Thunder | **BattlEye** since Dec 2024. It replaced EAC. Required in most ground and air modes ([WT wiki][wt-ac], [Steam][wt-steam]) | DirectInput + XInput ([PCGW][wt-pcgw]). Not installed here, so no local check. | Joysticks in aircraft, through DirectInput ([PCGW][wt-pcgw], [MOZA][wt-moza]). Wheel force on tanks: none found, **UNVERIFIED** | **No** (BattlEye) | n/a | **Yes**: `localhost:8111/indicators` (speed, rpm, gear), read-only HTTP |
| X4: Foundations | None found ([PCGW][x4-pcgw], [AWACY][awacy]) | DirectInput + XInput 1.3 (local check: imports `DINPUT8.dll`) | None found, **UNVERIFIED** ([manual][x4-manual]) | n/a (no driving) | n/a | n/a |
| Star Citizen | **EAC** since Dec 2021 ([wiki][sc-eac]). EAC stops the game from starting with a `dinput8.dll` wrapper in `Bin64` ([Spectrum][sc-devreorder], *snippet*) | DirectInput + XInput 9.1.0 (local check: imports `DINPUT8.dll`; the exe also contains "GameInput") | None found, **UNVERIFIED**. 4.8 added only experimental D-BOX motion haptics ([Spectrum][sc-dbox], *snippet*) | **No** (EAC) | n/a | Input-only: no telemetry third parties may use ([ToS][sc-tos]) |
| Shadows of Doubt | None ([PCGW][sod-pcgw]) | XInput, DualShock 4 and DualSense ([PCGW][sod-pcgw]) | n/a | n/a | n/a | n/a |
| SpaceBourne 2 | None ([PCGW][sb2-pcgw]) | Unreal Engine 4; API **UNVERIFIED** | None found, **UNVERIFIED** | n/a | n/a | n/a |
| Elite Dangerous | No client anti-cheat found. Frontier enforces its ToS on its servers ([PCGW][ed-pcgw], [AWACY][awacy]) | DirectInput + XInput 9.1.0 (local check: imports `DINPUT8.dll`) | **None.** PCGW lists haptics as false, and an FFB stick only gets its own spring ([PCGW][ed-pcgw], [forum][ed-ffb2]) | Not needed (nothing to amplify) | n/a | **Yes**: `Status.json` SRV flags and the journal (official) |
| SnowRunner | None found. Ships the EOS SDK for co-op ([PCGW][sr-pcgw], [AWACY][awacy]) | **DirectInput.** Local check: imports `DINPUT8.dll` / `DirectInput8Create`. The "Logitech legacy" type is the Logitech SDK linked into the exe, which enumerates through DirectInput (its own log text, see §3.2) | **Yes.** Types: DirectInput, Logitech Legacy, Trueforce ([Steam][sr-types]). MOZA says to use Direct Input ([MOZA][sr-moza]). Sliders top out at 1.0 ([guide][sr-bk]) | **Yes** (candidate) | Pit House, then proxy | None: SnowRunner has no telemetry, only memory reading ([SimHub dev][simhub-sr]) |
| RoadCraft | None found. Uses EOS ([PCGW][rc-pcgw]) | DirectInput type ([guide][rc-bk]). Not installed here, so imports not checked | **Yes** ([Saber][rc-wheels], [guide][rc-bk]) | **Yes**, once the imports are checked | Pit House, then proxy | None found |
| Arma 3 | **BattlEye**, a launcher checkbox; servers decide whether it's required ([BI wiki][a3-launcher]). BattlEye blocks unknown DLLs ([Epic][be-dll], *snippet*) | DirectInput + SDL ([PCGW][a3-pcgw]); local check: imports `DINPUT8.dll` and XInput 1.3. Analogue wheel steering since 2014 ([dev hub][a3-analog]) | **None** (a feedback ticket asks for it: [T66704][a3-ffb], *snippet*). Absence **UNVERIFIED** | **No** (BattlEye) | n/a | Input-only. Telemetry needs an extension DLL (decision 1) |
| Assetto Corsa | None in the client; servers compare checksums ([PCGW][ac-pcgw]) | **DirectInput.** Local check: imports `DINPUT8.dll`, `HID.DLL` and XInput 1.3 | **Yes**: gain, filter, minimum force, road/kerb/slip effects, per-car gain ([guide][ac-bk]) | **Yes** (candidate). Custom Shaders Patch already puts a `dwrite.dll` proxy there ([CSP][ac-csp]) | The game's own gain first, then proxy | Not needed (the game drives the wheel). Shared memory exists ([ref][ac-shm]) |
| ETS2 / ATS | None. TruckersMP injects its own DLL ([TruckersMP][tmp]) | DirectInput constant force ([SCS FAQ][scs-ffb]). Not installed here | **Yes.** Since 1.42 all effects merge into one constant force. Overall gain 0–1 up to 10 N in the FAQ ([SCS FAQ][scs-ffb]); the menu goes to at least 200% ([guide][ets-bk]). `ffb_lut.sii` is capped at 1.0 ([SCS][scs-lut]) | **Yes** (candidate). Coexistence with TruckersMP **UNVERIFIED** | The game's gain first, then Pit House, then proxy | Not needed. SDK telemetry exists ([SCS][scs-sdk]) |
| DCS World | No anti-cheat. Multiplayer servers can require an integrity check ([forum][dcs-ic]) | DirectInput ([PCGW][dcs-pcgw]) | Joysticks only, with per-module gain ([MOZA][dcs-moza]) | Not planned (not a wheel game) | n/a | n/a |
| MSFS 2020 / 2024 | None found ([PCGW][msfs-pcgw]) | XInput pads plus sticks; joystick API **UNVERIFIED** | **No native force feedback** ([wishlist][msfs-ffb]). FFB-Bridge drives sticks from SimConnect ([forum][msfs-bridge]) | n/a | n/a | Not a wheel game. Stick force from SimConnect would be a separate project |
| BeamNG.drive | To check on Thursday 2026-12-10 (row B in §6) | To check. Not installed here yet: the Steam library holds only an empty `BeamNG.drive` folder | To check | To check | To check | To check |

**Local check (2026-12-08).** I read the import tables of `SnowRunner.exe`, `acs.exe`, `arma3_x64.exe`, `EliteDangerous64.exe`, `X4.exe` and `StarCitizen.exe` on the dev PC.
- All six import `DINPUT8.dll` by name and contain `DirectInput8Create`. So a game-folder proxy would load in SnowRunner and Assetto Corsa, the two proxy candidates installed here.
- Neither of those two ships an SDL DLL. Several of the six also import `ole32.dll` and contain `CoCreateInstance`, used for other COM objects; that DirectInput is not created through COM as well is **UNVERIFIED** until a runtime test.
- `dinput8` is not in this PC's KnownDLLs list, which would otherwise block a local copy ([search order][dll-order]).
- War Thunder, RoadCraft and ETS2/ATS are not installed here.

## 3. Amplifier

### 3.1 The limit every route shares

- DirectInput measures force from 0 to 10000 (`DI_FFNOMINALMAX`), and 10000 is "maximum force for the device" ([basics][di-basics]).
- "You cannot use the gain to increase the maximum force of the axis" ([gain][di-gain]). Effect gain (`DIEFFECT.dwGain`) and device gain (`DIPROP_FFGAIN`) both stop at 10000 ([DIEFFECT][di-effect], [SetProperty][di-ffgain]).
- The wheel driver maps 10000 to whatever the wheel software allows (*inference*). So "too weak" has one of two causes:
  1. The game never comes near 10000. A proxy can scale it up.
  2. The game reaches 10000 but the wheel software maps that to little torque. Only the wheel software can fix that.
- **Measure before amplifying.** That is why the proxy's first release only measures (§3.2).

### 3.2 Route a: `dinput8.dll` proxy ("PreflightGain")

**Will it load?**
- Yes for SnowRunner and Assetto Corsa, which import `DINPUT8.dll` by name (local check above). RoadCraft and ETS2/ATS weren't installed here, so check them first.
- It's a common trick: Ultimate ASI Loader uses `dinput8.dll` as a proxy name ([ASI Loader][asi]).
- **Blind spot:** a game that creates DirectInput through COM (`CoCreateInstance(CLSID_DirectInput8)`) gets `System32\dinput8.dll` by its full path, so a local proxy never sees it. SDL does exactly this ([SDL][sdl-di]). SnowRunner and AC ship no SDL (local check). RoadCraft and ETS2/ATS still need the same check, and so does every new game.
- **SnowRunner's Logitech type** goes through DirectInput too.
  - Its exe contains the Logitech SDK entry points (`LogiSteeringInitialize`, `LogiSteeringInitializeWithWindow`).
  - It also contains the log line "Logitech legacy mgr failed to enum devices through direct input" (local check).
  - So both wheel types should reach the proxy. **UNVERIFIED** at runtime. The MOZA R3 uses the DirectInput type anyway ([MOZA][sr-moza]).

**What it wraps:**
- `DirectInput8Create` returns a wrapped `IDirectInput8A/W`. Only force-feedback devices are wrapped; everything else is passed through.
- On each wrapped device, `CreateEffect` and `IDirectInputEffect::SetParameters` carry the forces ([CreateEffect][di-create], [SetParameters][di-setparams]).
- `SetProperty(DIPROP_FFGAIN)` sets the device gain ([SetProperty][di-ffgain]).
- `SendForceFeedbackCommand(DISFFC_RESET)` deletes every effect, so the proxy must drop its own bookkeeping too ([SendForceFeedbackCommand][di-sffc]).
- `GetParameters` and `GetProperty` should return the game's own values (*inference*).
- `Escape` is opaque vendor data. Pass it through and log it.
- An alternative is to patch the method tables, as PreflightSpan does for DXGI, instead of writing full wrapper classes. Either works (*inference*).

**What it scales (Microsoft's field ranges):**
1. **Free headroom first:** if the game sets `dwGain` or `DIPROP_FFGAIN` below 10000, raise that gain first. Scale the forces only for the boost that is left.
2. **Then the forces:**
   - `DICONSTANTFORCE.lMagnitude` (±10000) ([ref][di-const])
   - `DIPERIODIC` magnitude and offset; the offset plus the magnitude must stay ≤ 10000 ([ref][di-envelope])
   - `DIRAMPFORCE` start and end
   - `DICONDITION` coefficients. Raise the saturations with them, or the old cap silently limits the boost ([ref][di-condition])
   - Envelope attack and fade levels
3. **Never touch** positions, dead bands, durations or directions.

**Clipping.**
- Use a soft knee: linear up to a knee (for example 70%), then a smooth curve toward 100%.
- This is the "soft clipping" Project CARS 2 and AMS2 offer ([guide][ams2-soft], [AMS2 script][ams2-gist]), and a soft-knee compressor in audio terms ([compressor][compressor]).
- Periodic effects are played by the wheel itself, so only their amplitude can be scaled (*inference*).

**Release 1, measuring only:** no scaling at all.
- The log `%LOCALAPPDATA%\Preflight\logs\gain-<exe>.log` records once a second:
  - the peak |force| (after effect and device gain)
  - the share of updates at or above 95% of full scale
  - the effect types used
- PreflightSpan's fps lines are the model.
- After the session Preflight says, for example: "SnowRunner peaked at 40% of your wheel's force: boost ×2 is safe", or "SnowRunner already hits full force 20% of the time: raise Pit House's game intensity, the boost would only clip".
- This alone answers "weak game or weak wheel setting?".

**Release 2, scaling:** a per-game "Boost" of 100–200%, with the soft knee and the clipping share shown after each session.

**Deployment** copies the `SpanHook` pattern:
- marker `PreflightGain-DLForge-1`
- an ini, `preflight-gain.ini`; without it, the DLL only passes calls through
- removed after the session; if locked, renamed and deleted next time
- never replaces a foreign `dinput8.dll`; ASI loaders use that name ([ASI Loader][asi])
- SnowRunner's triple-screen `version.dll` is a different file, so the two coexist.

**Allow-list in code:** SnowRunner, RoadCraft, ETS2, ATS and Assetto Corsa only.
- It never offers itself for War Thunder, Star Citizen, Arma 3, Elite, or games added in `games.json` (their anti-cheat is unknown).
- Star Citizen's EAC is known to stop the game when a `dinput8.dll` wrapper is present ([Spectrum][sc-devreorder], *snippet*), and BattlEye blocks unknown DLLs ([Epic][be-dll], *snippet*).

**Prior art:**
- **Small MIT projects that can be studied:**
  - [LegacyWheel][legacywheel]: per-effect percentages plus a spring ceiling; 1 commit.
  - [dcs-force-feedback-fix][dcsffbfix]: layered DI8/device/effect wrappers for both A and W interfaces; it only scales down.
  - [CtrlMuxr][ctrlmuxr]: "Boost" options, tested by its author with a Moza wheel.
- **[FFB Arcade Plugin][ffbarcade]** is GPL-3.0. Don't copy from it into MIT Preflight.

**Size: M** (measuring mode about 2–3 days, scaling plus UI about 2 days). The C++ is about 500–700 lines, because both A and W interfaces need wrappers. The C# is about 150 lines, reusing `SpanHook`.

### 3.3 Route b: the wheel software's own strength

| Vendor | Setting that scales the game's force | Torque cap | Switches per game by itself? | What Preflight can set from outside | Stored |
|---|---|---|---|---|---|
| **MOZA Pit House** (R3), [SDK page][moza-sdk] | Game Force Feedback Intensity, a multiplier on game forces ([MOZA][moza-guide]). The manual says it "can be set up to twice" in Specialty settings ([manual][moza-manual]) | Maximum Output Torque Limit. MOZA suggests about 100% on the R3 ([MOZA][moza-guide]) | Not documented, **UNVERIFIED** ([forum][moza-forum2], *snippet*) | **Official SDK:** `setMotorFfbStrength(int 0–100)` and `setMotorPeakTorque(int 50–100)` after `installMozaSDK()`. Read from the SDK 1.0.1.8 header in a public copy ([header][moza-h]). Probably needs Pit House running (error code `PITHOUSENOTREADY`). Whether the setters work is **UNVERIFIED**; one user found the steering setters broken ([forum][moza-forum]). The USB serial protocol (command `ffb-strength`) needs Pit House fully closed ([Boxflat][boxflat-proto], [AZOM][azom]) | Live values on the base ([Boxflat][boxflat-proto]). Presets are JSON in "Documentation/MOZA Pit House/PresetLibrary" ([manual][moza-manual]); exact path **UNVERIFIED** |
| **Logitech G HUB** | G PRO: Strength 1–11 Nm, one knob that is both scale and cap ([manual][logi-pro]) | the same knob | **Yes**: profiles link to a game's `.exe` ([manual][logi-pro]) | The Steering Wheel SDK's `LogiSetPreferredControllerProperties` (`overallGain`, …) is tied to the calling app's window ([wrapper][logi-wrap]), so it probably can't change another game's force, **UNVERIFIED**. `settings.db` is SQLite with JSON inside, edited only with G HUB closed, and can corrupt ([Logitech][logi-db], [guide][logi-db-guide]) | `%LOCALAPPDATA%\LGHUB\settings.db` |
| **Fanatec** | Tuning menu FF 0–100%, which is also the cap ([FAQ][fan-faq], [Fanatec][fan-ff]) | FF | Fanatec App: profiles "based on the game" ([Fanatec][fan-app]); mechanism **UNVERIFIED** | No public SDK for tuning ([FAQ][fan-sdk], *snippet*). An official Stream Deck plugin shows the App has a local interface, but it is undocumented ([Elgato][fan-sd]) | Up to 5 setups on the base ([FAQ][fan-faq]) |
| **Thrustmaster** | Control Panel overall strength ([guide][tm-cp], *snippet*) | not documented | Not in the classic panel, **UNVERIFIED** | Before the 2023 driver: registry `OverallGain`. Since then: none; users script the window ([forum][tm-reg]) | Driver-dependent |
| **Simucube** | Profile strength | – | **Yes**, it detects the game's process ([docs][simucube-auto]) | Official command line: `sc-tuner.exe --load <uuid>` ([docs][simucube-cli]) | Tuner profiles |

**What this means:**
- **MOZA (the test wheel):** call the SDK before the game starts and restore the old value when it closes.
  - Store the old value first, and restore it the next time Preflight starts if it crashed. The setting lives on the base, so a crash would leave the boost in place.
  - Leave the torque cap alone.
  - If the SDK caps intensity at 100 and the user is already there, this route has nothing left. The proxy is then the only lever.
  - Whether the MOZA SDK may be shipped with Preflight is **UNVERIFIED**. Check its licence before bundling it.
- **Logitech, Fanatec, Thrustmaster, Simucube:** guide the user, don't automate.
  - Each vendor app already switches per game, or has no safe outside interface.
  - The Wheels guide can say "make a G HUB profile linked to `SnowRunner.exe` and raise Strength there".

**Size: S** for the guides. **S–M** for MOZA automation (SDK call, restore, crash recovery), and only if the R3 test shows the setter works.

### 3.4 Route c: other credible ways

1. **Use the game's own headroom.**
   - ETS2/ATS: Overall gain goes to at least 200% in the menu ([guide][ets-bk]). Users point to `c_ff_gain` in the profile's `controls.sii` ([Steam][ets-cffgain], *snippet*); how its value maps to the menu % is **UNVERIFIED**.
   - Assetto Corsa: the gain slider is said to reach 200%, **UNVERIFIED** ([FFBClip][ac-ffbclip]). `controls.ini [STEER] FF_GAIN` holds it ([Steam][ac-ini]). CSP's "range compression" lifts small forces ([forum][ac-csp-ffb], *snippet*).
   - SnowRunner's sliders stop at 1.0. Values above 1.0 in the settings file are **UNVERIFIED**.
   - RoadCraft: nothing found.
   - Preflight already finds and backs up these control files (Save wheel setup), so reading the gain and showing "your gain is 100%, the game allows 200%" is cheap.
   - **Size: S.**
2. **A virtual wheel in between (vJoy + HidHide).**
   - The game drives a virtual DirectInput wheel. A tool reads its force packets and replays them, scaled, on the real wheel, which HidHide hides from the game.
   - FFFSake (a Joystick Gremlin plugin) and irFFB work this way ([FFFSake][fffsake], [irFFB][irffb]).
   - It catches every API, including COM and SDL, and puts no file in the game folder.
   - Costs:
     - the vJoy kernel driver (the Brunner fork is signed for force feedback but barely maintained, [vJoy][vjoy])
     - rebinding the game to the virtual wheel
     - forwarding steering and pedals through the helper, which adds input delay (no figures found, **UNVERIFIED**)
   - Preflight already works with HidHide, so only vJoy would be new.
   - **Not planned.** Keep it as the fallback for a game the proxy can't reach. **Size: L.**
3. **A second process changing gain while the game holds the wheel: not possible.**
   - Effects need exclusive access ([cooperative levels][di-excl]).
   - No document says another process's gain reaches the device. Wine sends gain only from the exclusive owner ([Wine][wine-dev]).
   - **Rejected.**
4. **Windows.Gaming.Input and XInput: not relevant.**
   - WGI force feedback only covers listed Logitech, Thrustmaster and Fanatec models, not MOZA ([RacingWheel][wgi]).
   - XInput carries only two rumble motors ([XINPUT_VIBRATION][xinput-vib]).

## 4. Per-game force: the helper becomes an effect player

**Today:** a fixed spring and damper.

**Next:** PreflightForce plays several effects that Preflight updates while the game runs. The telemetry reading stays in C#, where HTTP, file watching and `MemoryMappedFile` are easy. The helper stays a small, safe effect player.

**Protocol.** Stdin becomes a line protocol, about 30–60 lines a second:
- for example, `f spring=35 damper=20 friction=10 const=-800 rumble=300 period=40`
- end-of-file still means "let go"
- status lines stay as they are, so `WheelForce.Describe` keeps working.

**Effects**, created once when the wheel opens:
- spring, damper
- friction (`GUID_Friction`)
- constant force (`GUID_ConstantForce`)
- one periodic effect (`GUID_Sine`)

**Updates** go through `SetParameters(DIEP_TYPESPECIFICPARAMS)`, only when a value changes. Add `DIEP_NORESTART` where the driver accepts it ([SetParameters][di-setparams]).

**Soft lock (input-only, every game).** A spring with a wide dead band acts as an end stop at the edge of the game's steering range ([DICONDITION][di-condition]). This helps when the wheel turns further than the game uses.

**Safety lives in the helper, not the caller:**
- the 60% total cap stays
- a slew limit on constant force (no instant full-torque steps)
- a watchdog: if no line arrives for 500 ms, constant and periodic forces fade to 0, while spring and damper stay
- it still lets go when the game closes or Preflight closes its stdin, as today.

**The game still reads the wheel.** Exclusive access only blocks other exclusive users, and "nonexclusive access to the device is always permitted" ([SetCooperativeLevel][di-coop]).

**Size: M.** About 250 lines of C++ and 150 of C#.

## 5. Per-game force mods

### 5.1 War Thunder (tanks)

**Source.**
- Poll `http://localhost:8111/indicators`. For tanks, `/state` returns `{"valid": false}` and only `/indicators` works ([live capture][wt-modern]).
- Gaijin publishes no documentation for this API ([SimHub dev][simhub-wt]).

**Fields.**
- Expect `speed`, `rpm`, `gear`, `crew_current`, `driver_state`, `type` (`tankModels/…`) and `army`.
- These names come from a **synthetic** test sample in a community project ([fixture][wt-fixture]). Confirm them live in a test drive (**UNVERIFIED**).

**Rate:** about 9 Hz measured, in a jet ([doc][wt-modern]). No official figure.

**Is it allowed?**
- Gaijin staff, 2024-05-13: "using localhost data to display overlays is considered fine and not a bannable offense". Enemy-marker uses were not approved ([forum][wt-ok]).
- A 2026-11-08 question about using port 8111 for force feedback got no staff reply ([forum][wt-ffbq]). **UNVERIFIED for force feedback.**
- The mod only reads the player's own vehicle, close to the overlay use staff accepted (*inference*).
- It's HTTP on localhost: no injection and no memory reading, so it fits the BattlEye rule.

**Forces:**
- speed-dependent centring: the spring follows speed, smoothed
- engine vibration: a light sine whose period follows rpm
- a short kick on gear changes
- optionally, a jolt when `crew_current` drops or `/hudmsg` reports damage (late by about half a second)
- not possible: bumps, slip and surface (no data).

**When it runs:** only while `indicators.valid` is true and `type` starts with `tankModels/` (**UNVERIFIED** live).

**Test first:**
- War Thunder sends force feedback to sticks in aircraft ([PCGW][wt-pcgw]). If it also takes the wheel exclusively, the helper steps aside.
- The guide may need to say "turn off force feedback in War Thunder's controls" (**UNVERIFIED**).

**Size: S–M.**

### 5.2 Elite Dangerous (SRV)

**Source.**
- `Status.json` in `Saved Games\Frontier Developments\Elite Dangerous`, plus the journal. Both are documented by Frontier for tools ([journal manual v30][ed-journal]).
- Community docs are more current ([EDCD][ed-status]).

**Flags:**
- bit 26: In SRV
- bit 12: handbrake
- bit 15: drive assist
- bit 31: high beam
- `Flags2` bit 0: on foot ([EDCD][ed-status])

**Journal events:** `LaunchSRV`, `DockSRV`, `SRVDestroyed` ([EDCD][ed-travel]).

**No speed field.**
- The file only updates when data changes. In the SRV, the position must move 0.0005° to trigger an update ([manual][ed-journal]). By my arithmetic that is about 9 m on a 1,000 km body.
- So derived speed is coarse and late: good only for slowly changing, smoothed centring.

**Existing SRV motion tools all read game memory** ([SimHub][simhub-games], [motion tuning][ed-smt]). That is excluded.

**Forces:**
- force only while in the SRV (nothing on foot or in the ship)
- the handbrake holds the wheel stiffer
- smoothed speed-dependent centring
- release on `SRVDestroyed` or `DockSRV`
- no bumps or collisions (no data)

**Size: S.**

### 5.3 Star Citizen (ground vehicles)

**No telemetry is available to third parties.**
- 4.8's telemetry goes only to D-BOX motion seats ([Spectrum][sc-dbox], *snippet*).
- `Game.log` doesn't reliably show getting in and out of vehicles ([Spectrum][sc-log], *snippet*).
- EAC is on ([wiki][sc-eac]), and the ToS bars unapproved tools that connect to the services ([ToS][sc-tos]). Memory reading is out.

**Input-only forces** from the wheel's own position and speed. The helper can read them from the device it already holds:
- spring and damper (exist today)
- friction
- soft lock
- If the pedals report through the wheel base, a faint "engine" vibration following the throttle. That is a gimmick; ask before adding it.

**Size: S**, mostly configuration once the helper is an effect player.

### 5.4 Arma 3

**Telemetry would need a `callExtension` DLL loaded into `arma3_x64.exe`.**
- Since 1.46, BattlEye blocks extensions that aren't whitelisted. Whitelisting is by request to BattlEye ([SITREP 00109][a3-sitrep]).
- **A DLL inside a BattlEye game breaks Preflight's rule even when it is whitelisted.**

**The data would be good:**
- `velocityModelSpace` (forward, lateral and vertical speed) ([ref][a3-vms])
- `isTouchingGround` ([ref][a3-ground])
- `surfaceType` ([ref][a3-surface])
- No rpm or gear command was found (**UNVERIFIED**).

**Routes without a DLL:**
- `copyToClipboard` is restricted in multiplayer and would overwrite the clipboard ([ref][a3-clip]).
- A pure-script mod writing `diag_log` lines to the RPT file, tailed by Preflight, is plausible. Its flush delay and rate are **UNVERIFIED**, and it needs a content mod that servers may refuse.

**Default: input-only forces**, as for Star Citizen, plus the existing centring. See [decision 1](#7-decisions-for-you).

**Sizes:** input-only **S**. RPT route **M**, and a test of whether it's fast enough comes first. DLL route **L**, plus BattlEye whitelisting and a change to the rule.

### 5.5 Games that drive the wheel themselves

AC, ETS2/ATS, SnowRunner and RoadCraft send their own force. To play effects they must hold the wheel exclusively ([cooperative levels][di-excl]), so the helper can't add forces on top.

- **Telemetry exists:**
  - AC: shared memory with `wheelSlip`, `suspensionTravel`, `accG` and `finalFF` ([ref][ac-shm], [CSP sim_info][ac-siminfo])
  - ETS2/ATS: the official SDK, with per-wheel surface (`substance`), suspension deflection and acceleration ([SCS][scs-sdk], [channels][scs-sdk-rs])
- **No telemetry:** SnowRunner and RoadCraft ([SimHub dev][simhub-sr]).
- Extra effects would have to be mixed inside the game, for example by the proxy adding an effect of its own. **Not planned.**
- Precedent: an ETS2 plugin that replaces the game's force through the SDK ([SCS forum][scs-ffbplugin]).

### 5.6 Not wheel games

X4, SpaceBourne 2, Shadows of Doubt, DCS and MSFS have nothing to do here. Stick force for MSFS through SimConnect is a different product ([FFB-Bridge][msfs-bridge]).

## 6. Recommended order and sizes

Sizes are for one person, including testing on the R3:
- **XS:** under half a day
- **S:** about 1 day
- **M:** 2–4 days
- **L:** 1–2 weeks

| # | Piece | Size | Needs | Why here |
|---|---|---|---|---|
| 0 | **Test 0.2.3's centring on the MOZA R3** in Arma 3, the Elite SRV, Star Citizen and War Thunder. Note which games take the wheel exclusively (helper says `busy`). | XS–S | the R3 | Never run on a real FFB wheel. Everything below builds on it. |
| 1 | **Game headroom guide** (ETS2/ATS and AC gain past 100%) and **vendor guides** (G HUB per-exe profile, Fanatec/TM/Simucube) in the Wheels guide | S | — | No new parts, no risk; helps every wheel today |
| 2 | **Proxy, measuring mode only** (SnowRunner first, then AC; RoadCraft and ETS2/ATS once installed and their imports checked) | M | 0 | Answers "weak game or weak wheel setting?" before any boost |
| 3 | **MOZA strength through the SDK** (set, restore, crash recovery), only if the R3 test shows `setMotorFfbStrength` works | S–M | 0, the SDK licence | The cleanest boost when the game isn't the bottleneck |
| 4 | **Proxy scaling**: Boost 100–200%, soft knee, clipping share after each session | S–M | 2 | Only for games the measurement shows peaking low |
| 5 | **Helper as an effect player** (protocol, friction, constant, periodic, soft lock, watchdog, slew limit) | M | 0 | The base for every mod |
| 6 | **Elite SRV mod** | S | 5 | Official data, smallest |
| 7 | **War Thunder tank mod** | S–M | 5, live field check | Allowed data at a usable rate |
| 8 | **Input-only extras** for Star Citizen and Arma 3 (friction, soft lock) | S | 5 | Same code, two games |
| 9 | Arma 3 telemetry | M or L | decision 1 | Only after you decide |
| B | **BeamNG.drive**, scheduled for **Thursday 2026-12-10, 20:00**. Fill in its row in §2. Then add it to Preflight's library the way Assetto Corsa was added: triple screen, wheel guide, head tracking and controller chips. | S–M | BeamNG installed (Steam 284160) | You asked for it. Install it before Thursday so it can be tested in game the same evening. |
| — | Not planned: vJoy passthrough, add-on effects for AC/ETS2, any SnowRunner/RoadCraft telemetry, DCS/MSFS | — | — | §3.4, §5.5, §5.6 |

**Total for 0–8:** about 16 working days of estimates, so 3–5 weeks with slack for testing on the R3.

## 7. Decisions for you

1. **Arma 3 telemetry.**
   - (a) **Input-only (recommended)**.
   - (b) A pure-script mod plus RPT tail. It's slow, needs a content mod, and must be tested first.
   - (c) An extension DLL, whitelisted by BattlEye. That needs the rule changed.
2. **MOZA SDK bundling.** Read the SDK licence before shipping its DLL with Preflight. The alternative is calling an SDK already installed with Pit House, if it ships one (**UNVERIFIED**).
3. **War Thunder.** Staff have cleared overlays but not force feedback from port 8111 ([forum][wt-ffbq]). Ship as is, or ask Gaijin first?

## 8. Open checks (UNVERIFIED items that block a piece)

| Check | Blocks |
|---|---|
| Does `setMotorFfbStrength` work on the R3, does it need Pit House running, does Pit House overwrite it, and does it go above 100? | 3 |
| Do War Thunder, Elite, Star Citizen and Arma 3 open the wheel non-exclusively, so the helper can hold it? | 0, 5–8 |
| Live tank field names in `/indicators` | 7 |
| RoadCraft and ETS2/ATS import tables (`DINPUT8.dll`, no COM creation) | 2 for those games |
| Does the proxy coexist with CSP's `dwrite.dll` (AC) and TruckersMP's injected DLL (ETS2/ATS)? | 2 |
| Does SnowRunner's Logitech Legacy type reach the proxy at runtime? | 2 (Logitech users only) |
| The menu maximum for AC's gain, and the `c_ff_gain` mapping in ETS2/ATS | 1 |

## Sources

Every link used above, by topic. Pages marked *(snippet)* in the text refused automated fetches. Their claims rest on a search-result excerpt.

**DirectInput and Windows (Microsoft, Wine)**
- [Basic concepts of force feedback][di-basics] · [Gain][di-gain] · [SetProperty, DIPROP_FFGAIN][di-ffgain] · [DIEFFECT][di-effect] · [CreateEffect][di-create] · [SetParameters][di-setparams] · [SendForceFeedbackCommand][di-sffc]
- [DICONSTANTFORCE][di-const] · [Envelopes and offsets][di-envelope] · [DICONDITION][di-condition] · [Cooperative levels][di-excl] · [SetCooperativeLevel][di-coop]
- [DLL search order][dll-order] · [Windows.Gaming.Input RacingWheel][wgi] · [XINPUT_VIBRATION][xinput-vib] · [Wine dinput device.c][wine-dev]

**Proxy and wrapper projects, clipping**
- [Ultimate ASI Loader][asi] · [SDL DirectInput joystick (COM creation)][sdl-di]
- [LegacyWheel][legacywheel] · [dcs-force-feedback-fix][dcsffbfix] · [CtrlMuxr][ctrlmuxr] · [FFB Arcade Plugin][ffbarcade]
- [Project CARS soft clipping guide][ams2-soft] · [AMS2 custom FFB script][ams2-gist] · [Dynamic range compression][compressor]
- [FFFSake (vJoy forwarder)][fffsake] · [irFFB][irffb] · [vJoy, Brunner fork][vjoy]

**Wheel software**
- MOZA: [SDK page][moza-sdk] · [FFB settings guide][moza-guide] · [Pit House manual][moza-manual] · [SDK 1.0.1.8 header (public copy)][moza-h] · [forum: SDK issues][moza-forum] · [forum: automating presets][moza-forum2] · [Boxflat serial protocol][boxflat-proto] · [AZOM][azom]
- Logitech: [G PRO manual][logi-pro] · [settings.db location][logi-db] · [settings.db editing guide][logi-db-guide] · [steering SDK wrapper (window-bound)][logi-wrap]
- Fanatec: [Tuning menu FAQ][fan-faq] · [FF strength explained][fan-ff] · [Fanatec App vs FanaLab][fan-app] · [SDK FAQ][fan-sdk] · [Stream Deck plugin][fan-sd]
- Thrustmaster: [Control Panel settings][tm-cp] · [registry and scripting thread][tm-reg]
- Simucube: [automatic profile switch][simucube-auto] · [command line][simucube-cli]

**Games**
- War Thunder: [anti-cheat][wt-ac] · [Steam][wt-steam] · [PCGW][wt-pcgw] · [MOZA][wt-moza] · [staff on port 8111 tools][wt-ok] · [FFB question, no reply][wt-ffbq] · [8111 live capture][wt-modern] · [tank fixture (synthetic)][wt-fixture] · [SimHub dev: no official docs][simhub-wt]
- X4: [PCGW][x4-pcgw] · [controller manual][x4-manual]
- Star Citizen: [EAC][sc-eac] · [devreorder dinput8 vs EAC][sc-devreorder] · [D-BOX haptics][sc-dbox] · [ToS][sc-tos] · [Game.log tool][sc-log]
- Shadows of Doubt: [PCGW][sod-pcgw] · SpaceBourne 2: [PCGW][sb2-pcgw]
- Elite Dangerous: [PCGW][ed-pcgw] · [FFB2 stick thread][ed-ffb2] · [Journal manual v30][ed-journal] · [Status file (EDCD)][ed-status] · [travel events (EDCD)][ed-travel] · [motion tuning (memory-based)][ed-smt]
- SnowRunner: [PCGW][sr-pcgw] · [wheel types thread][sr-types] · [MOZA setup][sr-moza] · [settings guide][sr-bk] · [SimHub dev: no telemetry][simhub-sr]
- RoadCraft: [PCGW][rc-pcgw] · [Saber wheel list][rc-wheels] · [settings guide][rc-bk]
- Arma 3: [PCGW][a3-pcgw] · [Launcher][a3-launcher] · [FFB request T66704][a3-ffb] · [analogue controls][a3-analog] · [SITREP 00109 (extension whitelisting)][a3-sitrep] · [velocityModelSpace][a3-vms] · [isTouchingGround][a3-ground] · [surfaceType][a3-surface] · [copyToClipboard][a3-clip] · [BattlEye blocks DLLs (Epic)][be-dll]
- Assetto Corsa: [PCGW][ac-pcgw] · [settings guide][ac-bk] · [CSP][ac-csp] · [shared memory reference][ac-shm] · [CSP sim_info.py][ac-siminfo] · [FFBClip][ac-ffbclip] · [controls.ini thread][ac-ini] · [CSP FFB tweaks][ac-csp-ffb]
- ETS2/ATS: [SCS FFB FAQ][scs-ffb] · [FFB LUT][scs-lut] · [Telemetry SDK][scs-sdk] · [SDK channels][scs-sdk-rs] · [SDK FFB plugin][scs-ffbplugin] · [settings guide][ets-bk] · [c_ff_gain thread][ets-cffgain] · [TruckersMP injection][tmp]
- DCS: [PCGW][dcs-pcgw] · [integrity check][dcs-ic] · [MOZA][dcs-moza]
- MSFS: [PCGW][msfs-pcgw] · [FFB wishlist][msfs-ffb] · [FFB-Bridge][msfs-bridge]
- Cross-game: [AreWeAntiCheatYet][awacy] · [SimHub supported games][simhub-games]

[di-basics]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416225(v=vs.85)
[di-gain]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417675(v=vs.85)
[di-ffgain]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417929(v=vs.85)
[di-effect]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416616(v=vs.85)
[di-create]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417880(v=vs.85)
[di-setparams]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417952(v=vs.85)
[di-sffc]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417918(v=vs.85)
[di-const]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416604(v=vs.85)
[di-envelope]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417546(v=vs.85)
[di-condition]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416601(v=vs.85)
[di-excl]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416848(v=vs.85)
[di-coop]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417921(v=vs.85)
[dll-order]: https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order
[wgi]: https://learn.microsoft.com/en-us/uwp/api/Windows.Gaming.Input.RacingWheel
[xinput-vib]: https://learn.microsoft.com/en-us/windows/win32/api/xinput/ns-xinput-xinput_vibration
[wine-dev]: https://github.com/wine-mirror/wine/blob/master/dlls/dinput/device.c
[asi]: https://github.com/ThirteenAG/Ultimate-ASI-Loader
[sdl-di]: https://github.com/libsdl-org/SDL/blob/main/src/joystick/windows/SDL_dinputjoystick.c
[legacywheel]: https://github.com/DanielGRibeiro/LegacyWheel
[dcsffbfix]: https://github.com/walmis/dcs-force-feedback-fix
[ctrlmuxr]: https://github.com/sestomies-gh/CtrlMuxr
[ffbarcade]: https://github.com/Boomslangnz/FFBArcadePlugin
[ams2-soft]: https://www.briankoponen.com/project-cars-thrustmaster-tx-t300-settings/
[ams2-gist]: https://gist.github.com/GeekyDeaks/d2a5e680931b24213b584bf8aae29343
[compressor]: https://en.wikipedia.org/wiki/Dynamic_range_compression
[fffsake]: https://code-monet.github.io/sim-gamer-kit/fffsake
[irffb]: https://github.com/nlp80/irFFB
[vjoy]: https://github.com/BrunnerInnovation/vJoy
[moza-sdk]: https://mozaracing.com/pages/sdk
[moza-guide]: https://mozaracing.com/blogs/blog/moza-pit-house-force-feedback-settings-guide
[moza-manual]: https://support.mozaracing.com/en/support/solutions/articles/70000625635-moza-pit-house-user-manual
[moza-h]: https://github.com/krzysiaknick/MOZA-RACING-SIM-RC-CAR/blob/main/MOZA_SDK/1.0.1.8/MSVC2022-64/include/mozaAPI.h
[moza-forum]: https://support.mozaracing.com/support/discussions/topics/70000509429
[moza-forum2]: https://support.mozaracing.com/support/discussions/topics/70000509478
[boxflat-proto]: https://github.com/Lawstorant/boxflat/blob/main/moza-protocol.md
[azom]: https://github.com/giantorth/AZOM
[logi-pro]: https://www.logitech.com/assets/70065/pro_racing_wheel_for_pc_samr.pdf
[logi-db]: https://support.logi.com/hc/articles/1500005396981
[logi-db-guide]: https://gist.github.com/TheoKondak/5e98dc6bed63ed0490d968f929244609
[logi-wrap]: https://github.com/tud-hri/logitech_steering_wheel
[fan-faq]: https://fanatec.com/us-en/faq/details/id/36
[fan-ff]: https://www.fanatec.com/us/en/explorer/products/racing-wheels-wheel-bases/understanding-force-feedback-strength-ff-in-fanatecs-tuning-menu/
[fan-app]: https://www.fanatec.com/ww/en/explorer/products/racing-wheels-wheel-bases/fanatec-app-and-fanatec-control-panel-fanalab-a-comparison/
[fan-sdk]: https://fanatec.com/au-en/faq/details/id/80
[fan-sd]: https://www.elgato.com/eu/et/explorer/products/marketplace/fanatec-stream-deck-plugin/
[tm-cp]: https://windowsreport.com/thrustmaster-control-panel-best-settings/
[tm-reg]: https://forums.launchbox-app.com/topic/73582-thrustmaster-wheels-custom-profile-settings-tc-pc-racer/
[simucube-auto]: https://docs.simucube.com/TunerSoftware/userinterface/automaticprofileswitch.html
[simucube-cli]: https://docs.simucube.com/TunerSoftware/commandlineoptions.html
[wt-ac]: https://wiki.warthunder.com/mechanics/anticheat
[wt-steam]: https://store.steampowered.com/app/236390/
[wt-pcgw]: https://www.pcgamingwiki.com/wiki/War_Thunder
[wt-moza]: https://support.mozaracing.com/en/support/solutions/articles/70000684211-war-thunder
[wt-ok]: https://forum.warthunder.com/t/tools-using-data-provided-on-port-8111/106664
[wt-ffbq]: https://forum.warthunder.com/t/force-feedback-software-and-port-8111/363564
[wt-modern]: https://github.com/NolanMullins/wt-modern-8111/blob/main/docs/localhost-8111-api.md
[wt-fixture]: https://github.com/NolanMullins/wt-modern-8111/blob/main/docs/fixtures/ground-realistic-t-80u/indicators.json
[simhub-wt]: https://www.simhubdash.com/community-2/simhub-support/warthunder-local-host-and-custom-bass-shaker-effects/
[x4-pcgw]: https://www.pcgamingwiki.com/wiki/X4:_Foundations
[x4-manual]: https://wiki.egosoft.com/X4%20Foundations%20Wiki/Manual%20and%20Guides/X4%3A%20Foundations%20Manual/Joystick%20and%20Controller%20Configuration%20and%20Options
[sc-eac]: https://starcitizen.tools/EAC
[sc-devreorder]: https://robertsspaceindustries.com/spectrum/community/SC/forum/50172/thread/allowing-devreorder-dinput8-dll
[sc-dbox]: https://robertsspaceindustries.com/spectrum/community/SC/forum/1/thread/wip-star-citizen-haptic-system-support-experimenta
[sc-tos]: https://robertsspaceindustries.com/en/tos
[sc-log]: https://robertsspaceindustries.com/spectrum/community/SC/forum/50172/thread/tool-star-citizen-status-panel-read-only-game-log-
[sod-pcgw]: https://www.pcgamingwiki.com/wiki/Shadows_of_Doubt
[sb2-pcgw]: https://www.pcgamingwiki.com/wiki/SpaceBourne_2
[ed-pcgw]: https://www.pcgamingwiki.com/wiki/Elite_Dangerous
[ed-ffb2]: https://forums.frontier.co.uk/threads/sidewinder-force-feedback-2-question.141793
[ed-journal]: https://hosting.zaonce.net/community/journal/v30/Journal_Manual_v30.pdf
[ed-status]: https://elite-journal.readthedocs.io/en/latest/Status%20File.html
[ed-travel]: https://elite-journal.readthedocs.io/en/latest/Travel.html
[ed-smt]: https://sites.google.com/view/simmotiontuning/elite-dangerous-dof
[sr-pcgw]: https://www.pcgamingwiki.com/wiki/SnowRunner
[sr-types]: https://steamcommunity.com/app/1465360/discussions/0/4811511685077662218
[sr-moza]: https://support.mozaracing.com/en/support/solutions/articles/70000656853-snowrunner
[sr-bk]: https://www.briankoponen.com/snowrunner-logitech-g29-g920-settings/
[simhub-sr]: https://www.simhubdash.com/community-2/simhub/snowrunner
[rc-pcgw]: https://www.pcgamingwiki.com/wiki/RoadCraft
[rc-wheels]: https://support.saber.games/hc/en/roadcraft/articles/road-craft-steering-wheels-5
[rc-bk]: https://www.briankoponen.com/roadcraft-logitech-g29-g920-settings/
[a3-pcgw]: https://www.pcgamingwiki.com/wiki/Arma_3
[a3-launcher]: https://community.bistudio.com/wiki/Arma_3_Launcher
[a3-ffb]: https://feedback.bistudio.com/T66704
[a3-analog]: https://dev.arma3.com/oprep-analogue-control
[a3-sitrep]: https://dev.arma3.com/post/sitrep-00109
[a3-vms]: https://community.bistudio.com/wiki/velocityModelSpace
[a3-ground]: https://community.bistudio.com/wiki/isTouchingGround
[a3-surface]: https://community.bistudio.com/wiki/surfaceType
[a3-clip]: https://community.bistudio.com/wiki/copyToClipboard
[be-dll]: https://www.epicgames.com/help/en-US/c-Category_TechnicalSupport/c-ThirdPartySupport/info-blocked-loading-of-file-error-in-the-battleye-launcher-window-a000086627
[ac-pcgw]: https://www.pcgamingwiki.com/wiki/Assetto_Corsa
[ac-bk]: https://www.briankoponen.com/assetto-corsa-thrustmaster-tmx-t150-settings/
[ac-csp]: https://github.com/ac-custom-shaders-patch/acc-extension-config
[ac-shm]: https://assettocorsamods.net/threads/doc-shared-memory-reference.58/
[ac-siminfo]: https://github.com/ac-custom-shaders-patch/acc-extension-apps/blob/master/apps/python/AccExtHelper/sim_info.py
[ac-ffbclip]: https://www.overtake.gg/downloads/ffbclip-app.7910/
[ac-ini]: https://steamcommunity.com/app/244210/discussions/0/648814844780391330
[ac-csp-ffb]: https://overtake.gg/threads/read-more-ffb-tweaks.181245/
[scs-ffb]: https://blog.scssoft.com/2021/10/force-feedback-faq.html
[scs-lut]: https://modding.scssoft.com/wiki/Documentation/Engine/Advanced_input_configuration/Force_feedback_LUT
[scs-sdk]: https://modding.scssoft.com/wiki/Documentation/Engine/SDK/Telemetry
[scs-sdk-rs]: https://docs.rs/scs-sdk-sys/latest/scs_sdk_sys/all.html
[scs-ffbplugin]: https://forum.scssoft.com/viewtopic.php?f=109&t=49772
[ets-bk]: https://briankoponen.com/euro-truck-simulator-2-thrustmaster-tx-t300-settings
[ets-cffgain]: https://steamcommunity.com/app/270880/discussions/0/4143942360089470670
[tmp]: https://truckersmp.com/knowledge-base/article/917
[dcs-pcgw]: https://www.pcgamingwiki.com/wiki/DCS_World
[dcs-ic]: https://forum.dcs.world/topic/311145-changes-to-scripts-fail-integrity-check-again
[dcs-moza]: https://support.mozaracing.com/en/support/solutions/articles/70000684200-dcs-world
[msfs-pcgw]: https://www.pcgamingwiki.com/wiki/Microsoft_Flight_Simulator_(2020)
[msfs-ffb]: https://forums.flightsimulator.com/t/force-feedback-support/248760
[msfs-bridge]: https://forums.flightsimulator.com/t/update-1-5-0-ffb-bridge-rohsam-inc/767512
[awacy]: https://areweanticheatyet.com
[simhub-games]: https://www.simhubdash.com/?p=328
