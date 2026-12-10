using System.Collections.Generic;

namespace Preflight.Core
{
    /// <summary>
    /// What each game does with each kind of controller. "Native" = the game reads it itself; "Preflight" = it works
    /// because Preflight sets something up (bridge, preset, HidHide); "SteamInput" = turn Steam Input on for it.
    /// Entries marked Unknown are being researched and say so in the app.
    /// </summary>
    public static class PadTable
    {
        private static PadSupport N(string note) => new PadSupport(Compat.Native, note);
        private static PadSupport P(string note) => new PadSupport(Compat.Preflight, note);
        private static PadSupport S(string note) => new PadSupport(Compat.SteamInput, note);
        private static PadSupport H(string note) => new PadSupport(Compat.Partial, note);
        private static PadSupport X(string note) => new PadSupport(Compat.None, note);
        private static PadSupport U(string note) => new PadSupport(Compat.Unknown, note);

        private const string PsSteam = "The game reads Xbox-style pads. Keep Steam Input on for it (Steam's PlayStation support turns the pad into an Xbox one).";
        private const string PsNoSteam = "This game is not started through Steam. Use DS4Windows, or add its launcher to Steam as a non-Steam game so Steam Input can translate the pad.";
        private const string StickKeysNote = "Through Preflight's optional Joystick → keys switch: the stick, throttle or button box works as keys and mouse (camera, winch, crane) from a key map you can edit.";
        private const string WheelSteam =" Turn Steam Input off for this game so Steam does not take the wheel.";
        private const string WheelForceNote = " The game gives the wheel no force of its own: Preflight's optional Wheel centring force adds a light spring and damping (it steps aside if the game drives the force itself).";

        private static readonly Dictionary<string, Dictionary<PadGroup, PadSupport>> Table = new Dictionary<string, Dictionary<PadGroup, PadSupport>>
        {
            ["war-thunder"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad layouts for planes, tanks and ships are built in."),
                [PadGroup.PlayStation] = H(PsNoSteam + " (The Steam version can use Steam Input.)"),
                [PadGroup.Flight] = N("Joysticks, throttles and rudder pedals, with ready-made presets for simulator battles."),
                [PadGroup.Wheel] = H("Not official, but War Thunder reads any controller axis: bind the wheel's steering, throttle and brake in the tank controls for ground battles." + WheelForceNote),
                [PadGroup.Panel] = H("Works as extra buttons."),
            },
            ["x4"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad layout built in."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Flight] = N("Several joysticks at once: stick, throttle and pedals."),
                [PadGroup.Wheel] = X("X4 does not use steering wheels."),
                [PadGroup.Panel] = H("Works as extra buttons."),
            },
            ["star-citizen"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad layout built in."),
                [PadGroup.PlayStation] = H(PsNoSteam),
                [PadGroup.Flight] = N("Dual sticks, throttles and pedals (VKB, Virpil, Thrustmaster…) are fully supported."),
                [PadGroup.Wheel] = H("Not official, but the wheel shows up as a joystick: bind its steering, throttle and brake in the ground-vehicle keybindings." + WheelForceNote),
                [PadGroup.Panel] = N("Button boxes are common in Star Citizen and bind like joystick buttons."),
            },
            ["shadows-of-doubt"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad supported."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Flight] = X("Not used, and a connected stick can take the mouse cursor away in menus (see Known issues)."),
                [PadGroup.Wheel] = X("Not used, and a connected wheel can take the mouse cursor away in menus (see Known issues)."),
                [PadGroup.Panel] = X("Not used by Shadows of Doubt."),
            },
            ["spacebourne-2"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad supported."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Flight] = N("HOTAS mode built in since update 3.1.0 (it can fall back to keyboard and mouse after a load). The SB2 HOTAS bridge adds HOSAS and extra buttons; HidHide stops the game reading the stick twice."),
                [PadGroup.Wheel] = X("Not used by SpaceBourne 2."),
                [PadGroup.Panel] = P("Through the SB2 HOTAS bridge, as extra buttons."),
            },
            ["elite-dangerous"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad presets built in."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Flight] = N("Full HOTAS support with presets for common sticks and throttles."),
                [PadGroup.Wheel] = H("Not official, but Elite reads any controller axis: bind the wheel's steering, throttle and brake to the SRV in the driving controls." + WheelForceNote),
                [PadGroup.Panel] = N("Button boxes bind like joystick buttons."),
            },
            ["snowrunner"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad layout built in."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = N("DirectInput wheels with presets. Preflight picks the preset for your wheel." + WheelSteam),
                [PadGroup.Flight] = P(StickKeysNote + " The game reads no joystick axes itself."),
                [PadGroup.Panel] = P("The Logitech/Saitek side panel has its own preset in the game. Other button boxes and sticks: " + StickKeysNote),
            },
            ["roadcraft"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Gamepad layout built in."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = N("Wheels supported (MOZA R5 and R9 since update 5.1)." + WheelSteam),
                [PadGroup.Panel] = N("Thrustmaster SimTask FarmStick supported since update 7.1."),
                [PadGroup.Flight] = P(StickKeysNote + " The game reads no joystick axes itself."),
            },
            ["arma-3"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = H("Works, but Arma 3 is made for keyboard and mouse: many actions have no gamepad binding."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Flight] = N("Joysticks, throttles and pedals for helicopters and planes."),
                [PadGroup.Wheel] = H("Works as a generic controller for cars." + WheelForceNote),
                [PadGroup.Panel] = H("Works as extra buttons."),
            },
            ["assetto-corsa"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Xbox-style pads with gamepad assists, set in the launcher's Controls."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = N("Any DirectInput wheel with force feedback, pedals, clutch, H-shifter and handbrake; set up in the launcher's Controls." + WheelSteam),
                [PadGroup.Flight] = H("Works as extra axes and buttons, bound in Controls (a stick can be a handbrake or a shifter)."),
                [PadGroup.Panel] = N("Button boxes bind like wheel buttons."),
            },
            ["wreckfest"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Xbox-style pads work out of the box (XInput)."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = P("DirectInput wheels with force feedback. Bases the game doesn't know (MOZA included) need an entry in customWheels.json, which Preflight adds before every start; then bind the controls yourself." + WheelSteam),
                [PadGroup.Flight] = H("Read as a DirectInput controller; axes and buttons can be bound in Options › Controls."),
                [PadGroup.Panel] = H("Button boxes bind like wheel buttons."),
            },
            ["wreckfest-2"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Xbox-style pads work out of the box (XInput)."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = N("DirectInput wheels with force feedback. Some Logitech, Thrustmaster, Fanatec and Simucube wheels come with ready-made bindings; the rest (MOZA included) are bound by hand once." + WheelSteam),
                [PadGroup.Flight] = H("Read as a DirectInput controller; axes and buttons can be bound in Settings › Controls."),
                [PadGroup.Panel] = H("Button boxes bind like wheel buttons."),
            },
            ["dirt-rally-2"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Xbox-style pads work out of the box."),
                [PadGroup.PlayStation] = S(PsSteam),
                [PadGroup.Wheel] = P("DirectInput wheels with force feedback, but only those in device_defines.xml. Preflight adds a missing base (MOZA included) before every start; pedals, H-shifter and handbrake bind in Options & Extras › Input." + WheelSteam),
                [PadGroup.Flight] = H("Read as a DirectInput controller; axes and buttons can be bound by hand."),
                [PadGroup.Panel] = H("Button boxes bind like wheel buttons."),
            },
            ["ets2"] = TruckSim("Euro Truck Simulator 2"),
            ["beamng-drive"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = N("Configure driving and camera in Options → Controls."),
                [PadGroup.PlayStation] = N("Several PlayStation controllers are listed by BeamNG; inspect Hardware and bind the actual device."),
                [PadGroup.Wheel] = N("Native wheel/FFB support, including MOZA R5; rim buttons and pedals may need bindings." + WheelSteam),
                [PadGroup.Flight] = H("Extra axes/buttons can be bound manually; flight-rudder mixing is not assumed to be car steering."),
                [PadGroup.Panel] = H("Bind button boxes and extra controls in the game's Hardware/Bindings pages."),
            },
            ["ats"] = TruckSim("American Truck Simulator"),
            ["dcs"] = new Dictionary<PadGroup, PadSupport>
            {
                [PadGroup.Gamepad] = H("Works through DirectInput, where an Xbox pad's two triggers share one axis. Fine for a start; DCS is made for sticks."),
                [PadGroup.PlayStation] = H("Read as a DirectInput device; bind it per aircraft in Controls."),
                [PadGroup.Flight] = N("Sticks, throttles and pedals, bound per aircraft. Bindings are saved per device id: keep devices on the same USB ports."),
                [PadGroup.Wheel] = X("DCS does not use steering wheels."),
                [PadGroup.Panel] = N("Button boxes and panels bind like joystick buttons."),
            },
            ["msfs-2020"] = FlightSim("Microsoft Flight Simulator"),
            ["msfs-2024"] = FlightSim("Microsoft Flight Simulator 2024"),
        };

        private static Dictionary<PadGroup, PadSupport> TruckSim(string name) => new Dictionary<PadGroup, PadSupport>
        {
            [PadGroup.Gamepad] = N("Gamepad supported (pick the gamepad preset in Options › Controls)."),
            [PadGroup.PlayStation] = S(PsSteam),
            [PadGroup.Flight] = H("Joysticks work as extra axes and buttons (up to five devices), bound by hand."),
            [PadGroup.Wheel] = N($"{name} supports every DirectInput wheel with force feedback: run the Input Wizard in Options › Controls." + WheelSteam),
            [PadGroup.Panel] = H("Button boxes bind like joystick buttons. The FarmStick has no preset here: bind it by hand."),
        };

        private static Dictionary<PadGroup, PadSupport> FlightSim(string name) => new Dictionary<PadGroup, PadSupport>
        {
            [PadGroup.Gamepad] = N("Xbox controllers have a ready-made profile."),
            [PadGroup.PlayStation] = H("Seen as a generic controller; turn Steam Input off on the Steam edition so it doesn't appear twice."),
            [PadGroup.Flight] = N($"{name} has profiles for most yokes, sticks, throttles and pedals. Identical devices can get mixed up."),
            [PadGroup.Wheel] = X("Not used for flying."),
            [PadGroup.Panel] = H("Works as extra buttons; panels like MobiFlight need their own module."),
        };

        public static PadSupport For(GameDef g, PadGroup group)
        {
            if (g != null && Table.TryGetValue(g.Id, out var map) && map.TryGetValue(group, out var s)) return s;
            return group == PadGroup.Gamepad ? U("Most games read Xbox-style pads; not confirmed for this one.")
                 : group == PadGroup.PlayStation ? S(PsSteam)
                 : U("Not confirmed for this game.");
        }
    }
}
