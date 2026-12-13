using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Preflight.Core
{
    public enum ModeKind { Play, ToolTriple, HubTriple, Bridge }

    public sealed class ModeDef
    {
        public string Id, Label, Glyph, Description;
        public ModeKind Kind;
        public ToolDef Tool;
        public bool Experimental;
        public bool HubSwitchesDisplays;     // Preflight prepares the equal-height row (tool does not)
        public bool NeedsWideRow => Kind == ModeKind.ToolTriple || Kind == ModeKind.HubTriple;
        public int RequiredMonitors = 3;
    }

    public sealed class GameDef
    {
        public string Id, Name, Tagline, Notes;
        public int SteamAppId;              // 0 when not a Steam game
        public int ArtAppId;                // Steam app used only for artwork
        public Func<string, string> LocalCover, LocalHero;   // pictures the game installs itself (install dir -> file), for games outside Steam
        public string CoverViewbox;                          // part of a wide local cover to show in the tall card ("x,y,w,h", 0-1)
        public Func<string> Detect;         // install folder or null
        public string[] Processes = new string[0];
        public string[] Launchers = new string[0];
        public Action<GameDef> PlayNormal;
        public Func<GameDef, string> LaunchHint;
        public ConfigAdapter Wide;          // for HubTriple
        public SingleScreenReset Reset;     // puts a tool's wide settings back before a normal Play
        public List<ModeDef> Modes = new List<ModeDef>();
        public string StoreUrl;
        public HeadTrack Tracking;          // how OpenTrack reaches the game (None = no head tracking)
        public WheelGuide Wheel;            // steering wheel knowledge (null = not a driving game)
        public bool HeadTracking => Tracking != HeadTrack.None;
        public bool FreeToPlay;
        public string GetUrl;               // official download page for games outside Steam (or free ones)
        public string[] Titles;             // names used by Epic/GOG/Xbox (default: Name)
        public string StandaloneName;       // platform name when Detect finds a non-Steam install (e.g. "Frontier")
        public bool LaunchesFromDir;        // PlayNormal already starts the right program for any install folder
        public Func<List<string>> Controls; // files that hold the game's control bindings (for Save/Restore controls)
        public Action<GameDef, Action<string>> BeforePlay;   // small fixes applied before every start (game closed)
        public bool AgainFromLauncher;      // the game goes back to its launcher after each drive: the triple session spans the next one too
        public Func<GameDef, (string title, string more)?> Warning;   // a problem found in the game's own files (Preflight check, and said at launch)

        /// <summary>Where the game is: a folder you chose, Steam (or the game's own detector), Epic, GOG or the Xbox app.</summary>
        public GameInstall Where()
        {
            var custom = Settings.Current.GamePath(Id);
            if (custom != null && Directory.Exists(custom))
                return new GameInstall { Dir = custom, Platform = "Chosen by you", Launch = LaunchesFromDir ? null : Platforms.FromFolder(this, custom) };
            string dir = null;
            try { dir = Detect?.Invoke(); } catch (Exception ex) { Log.Warn($"Detecting {Name}: {ex.Message}"); }
            if (dir != null)
            {
                bool steam = new[] { SteamAppId, ArtAppId }.Where(a => a > 0).Any(a => { var s = Steam.GameDir(a); return s != null && WindowSpan.SameFile(s, dir); });
                return new GameInstall
                {
                    Dir = dir, Platform = steam ? "Steam" : StandaloneName ?? "Standalone",
                    Launch = steam || LaunchesFromDir ? null : Platforms.FromFolder(this, dir),
                };
            }
            try { return Platforms.Find(this); } catch (Exception ex) { Log.Warn($"Looking for {Name} outside Steam: {ex.Message}"); return null; }
        }

        public string InstallDir() => Where()?.Dir;

        /// <summary>Starts the game through the platform it was installed with.</summary>
        public void Launch()
        {
            if (AssettoLauncher.TryLaunch(this)) return;
            var w = Where();
            if (w?.Launch != null) w.Launch();
            else PlayNormal(this);
        }

        public bool IsRunning() => Processes.Any(p => Process.GetProcessesByName(p).Length > 0);
        public int ArtId => ArtAppId > 0 ? ArtAppId : SteamAppId;
    }

    public static class GameCatalog
    {
        private static List<GameDef> _all;
        public static List<GameDef> All => _all ?? (_all = Build());
        public static GameDef Find(string id) => All.FirstOrDefault(g => g.Id == id);

        /// <summary>The library's shelves, in the order they are shown. Inside a shelf: installed first, then by name.</summary>
        public static readonly string[] Shelves = { "FLIGHT", "SPACE", "CARS", "TRUCKS & OFF-ROAD", "OTHER" };

        public static string Shelf(GameDef g)
        {
            switch (g?.Id)
            {
                case "dcs": case "msfs-2020": case "msfs-2024": case "war-thunder": return "FLIGHT";
                case "elite-dangerous": case "spacebourne-2": case "star-citizen": case "x4": return "SPACE";
                case "assetto-corsa": case "beamng-drive": case "dirt-rally-2": case "wreckfest": case "wreckfest-2": return "CARS";
                case "ets2": case "ats": case "roadcraft": case "snowrunner": return "TRUCKS & OFF-ROAD";
                default: return "OTHER";   // Arma 3, Shadows of Doubt and games added in games.json
            }
        }

        public static int ShelfRank(GameDef g) => Array.IndexOf(Shelves, Shelf(g));
        public static void Reload() => _all = null;   // picks up games.json changes

        private static ModeDef Play(string label = "Play", string desc = "Start the game the normal way.") =>
            new ModeDef { Id = "play", Label = label, Glyph = "\uE768", Description = desc, Kind = ModeKind.Play };

        private static ModeDef Triple(ModeKind kind, ToolDef tool, bool hubDisplays, string desc, bool experimental = false) =>
            new ModeDef { Id = "triple", Label = "Triple screen", Glyph = "\uE7F4", Description = desc, Kind = kind, Tool = tool, HubSwitchesDisplays = hubDisplays, Experimental = experimental };

        private static GameDef Find(List<GameDef> list, string id) => list.First(g => g.Id == id);

        /// <summary>Euro Truck Simulator 2 and American Truck Simulator: same SCS engine, same files under Documents\&lt;game&gt;.</summary>
        private static GameDef TruckSim(string id, string name, string tagline, int app, string process) => new GameDef
        {
            Id = id, Name = name, Tagline = tagline, SteamAppId = app, Tracking = HeadTrack.TrackIR, Wheel = Wheels.TruckSim(id),
            Detect = () => Steam.GameDir(app), Processes = new[] { process },
            PlayNormal = g => Steam.Run(app),
            Wide = new TruckConfigCfg(),
            // The game only reads head tracking when its TrackIR input is on.
            BeforePlay = (g, say) => { if (Settings.Current.StartsOpenTrack(g)) { var s = TruckConfigCfg.EnsureTrackIr(g); if (s != null) say(s); } },
            Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                "Writes a borderless 7680x1440 window to config.cfg (the SCS forum recipe) and spreads it over the three monitors. Everything is put back when you quit.", experimental: true) },
            Notes = "Untested here (not installed on the dev PC). SCS officially supports triple screens through NVIDIA Surround or AMD Eyefinity; Preflight uses the community borderless recipe instead. " +
                    "If the picture doesn't fill all three screens, open the console (~) and type g_mode 7680 1440 60 0.",
        };

        /// <summary>Microsoft Flight Simulator 2020 / 2024: Steam or the Xbox app.</summary>
        private static GameDef FlightSim(string id, string name, string tagline, int app, string process, string[] titles, string triple) => new GameDef
        {
            Id = id, Name = name, Tagline = tagline, SteamAppId = app, Tracking = HeadTrack.TrackIR, Titles = titles, StandaloneName = "Xbox app",
            Detect = () => Steam.GameDir(app), Processes = new[] { process },
            PlayNormal = g => Steam.Run(app),
            BeforePlay = (g, say) => IssueFixes.MsfsRestoreWindows(g, say),
            Controls = () =>
            {
                var files = new List<string>();
                if (Steam.Installed)
                    try
                    {
                        foreach (var u in Directory.GetDirectories(Path.Combine(Steam.Root, "userdata")))
                        {
                            var remote = Path.Combine(u, app.ToString(), "remote");
                            if (Directory.Exists(remote)) files.AddRange(Directory.GetFiles(remote, "*", SearchOption.AllDirectories));
                        }
                    }
                    catch { }
                var pkg = id == "msfs-2024" ? "Microsoft.Limitless_8wekyb3d8bbwe" : "Microsoft.FlightSimulator_8wekyb3d8bbwe";
                var wgs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", pkg, "SystemAppData", "wgs");
                try { if (Directory.Exists(wgs)) files.AddRange(Directory.GetFiles(wgs, "*", SearchOption.AllDirectories)); } catch { }
                return files;
            },
            Modes = { Play() },
            Notes = "Untested here (not installed on the dev PC). " + triple + " Head tracking: the sim reads TrackIR natively, so OpenTrack's freetrack output just works.",
        };

        private static string DetectDcs()
        {
            var steam = Steam.GameDir(223750);
            if (steam != null) return steam;
            bool IsDcs(string d) => d != null && File.Exists(Path.Combine(d, "bin", "DCS.exe"));
            foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Eagle Dynamics\DCS World", @"HKEY_CURRENT_USER\Software\Eagle Dynamics\DCS World OpenBeta" })
            {
                var p = Registry.GetValue(key, "Path", null) as string;
                if (IsDcs(p)) return p;
            }
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var name in new[] { "DCS World", "DCS World OpenBeta" })
                {
                    var d = Path.Combine(root, "Eagle Dynamics", name);
                    if (IsDcs(d)) return d;
                }
            }
            return DeepFind.Find("dcs", new[] { @"Eagle Dynamics\DCS World", "DCS World", "DCS World OpenBeta" }, IsDcs);
        }

        /// <summary>Steam copies start through Steam; the standalone one starts bin\DCS.exe (the multithreaded build since 2.9.8).</summary>
        private static void StartDcs(GameDef g)
        {
            var dir = g.InstallDir();
            var steam = Steam.GameDir(223750);
            var exe = dir == null ? null : Path.Combine(dir, "bin", "DCS.exe");
            if (exe == null || !File.Exists(exe) || (steam != null && WindowSpan.SameFile(steam, dir))) { Steam.Run(223750); return; }
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true });
        }

        private static List<GameDef> Build()
        {
            var list = new List<GameDef>
            {
                new GameDef
                {
                    Id = "war-thunder", LaunchesFromDir = true, StandaloneName = "Gaijin launcher", Tracking = HeadTrack.TrackIR, FreeToPlay = true, GetUrl = "https://warthunder.com/en/download/", Name = "War Thunder", Tagline = "Planes, tanks and ships", ArtAppId = 236390,
                    Detect = DetectWarThunder, Processes = new[] { "aces" }, Launchers = new[] { "launcher" },
                    PlayNormal = g => StartIn(g, "launcher.exe", () => Steam.Run(236390)),
                    Reset = new WarThunderReset(),
                    Modes = { Play(), Triple(ModeKind.ToolTriple, ToolCatalog.WarThunder, false,
                        "One 7680x1440 window over your three monitors through the official launcher. Side monitors switch to their DSR mode only while you play.") },
                    Notes = "BattlEye-safe: config file and normal window APIs only. If the launcher is updating, Preflight simply waits.",
                },
                new GameDef
                {
                    Id = "x4", Tracking = HeadTrack.TrackIR, Name = "X4: Foundations", Tagline = "Space sandbox", SteamAppId = 392160,
                    Detect = () => Steam.GameDir(392160), Processes = new[] { "X4" },
                    PlayNormal = g => Steam.Run(392160), Reset = new X4Reset(),
                    Modes = { Play(), Triple(ModeKind.ToolTriple, ToolCatalog.X4, true,
                        "X4 Triple Screen starts X4 with its window hook. Preflight puts the side monitors at the right height first and back afterwards.") },
                    Notes = "Single-player: the X4 tool loads a window hook into X4 only. Menus and the map stretch over all three screens.",
                },
                new GameDef
                {
                    Id = "star-citizen", LaunchesFromDir = true, StandaloneName = "RSI Launcher", Tracking = HeadTrack.TrackIR, GetUrl = "https://robertsspaceindustries.com/download", Name = "Star Citizen", Tagline = "Space sim (RSI Launcher)",
                    Detect = DetectStarCitizen, Processes = new[] { "StarCitizen" }, Launchers = new[] { "RSI Launcher" },
                    LocalCover = dir => FirstFile(Path.Combine(dir, "LIVE", "EasyAntiCheat", "SplashScreen.png"), Path.Combine(dir, "EasyAntiCheat", "SplashScreen.png")),
                    LocalHero = dir => RsiArt("sc_bg_fallback_stanton.jpg") ?? RsiArt("sc_bg_fallback.jpg")
                                       ?? FirstFile(Path.Combine(dir, "LIVE", "EasyAntiCheat", "SplashScreen.png"), Path.Combine(dir, "EasyAntiCheat", "SplashScreen.png")),
                    CoverViewbox = "0.585,0.02,0.38,0.96",   // the STAR CITIZEN emblem on the right of the splash
                    PlayNormal = g => StartRsiLauncher(), LaunchHint = g => "Press LAUNCH in the RSI Launcher.",
                    Reset = new StarCitizenReset(),
                    Modes = { Play("Play", "Opens the RSI Launcher."), Triple(ModeKind.ToolTriple, ToolCatalog.StarCitizen, true,
                        "Sets USER.cfg, opens the RSI Launcher and spreads the game window. Nothing touches the game process (Easy Anti-Cheat safe).") },
                    StoreUrl = "https://robertsspaceindustries.com/",
                },
                new GameDef
                {
                    Id = "shadows-of-doubt", Name = "Shadows of Doubt", Tagline = "Detective immersive sim", SteamAppId = 986130,
                    Detect = () => Steam.GameDir(986130), Processes = new[] { "Shadows of Doubt" },
                    PlayNormal = g => Steam.Run(986130),
                    Modes = { Play(), Triple(ModeKind.ToolTriple, ToolCatalog.DoubtSpan, false,
                        "DoubtSpan runs the game in one 7680x1440 window and restores your monitors and game settings when you quit.") },
                },
                new GameDef
                {
                    Id = "spacebourne-2", Tracking = HeadTrack.Udp, Name = "SpaceBourne 2", Tagline = "Space & on-foot RPG", SteamAppId = 1646850,
                    Detect = () => Steam.GameDir(1646850), Processes = new[] { "SpaceBourne2-Win64-Shipping", "SpaceBourne2" },
                    PlayNormal = g => Steam.Run(1646850),
                    Modes = { Play(), new ModeDef { Id = "bridge", Label = "SB2 HOTAS", Glyph = "\uE709", Kind = ModeKind.Bridge, Tool = ToolCatalog.Sb2Hotas,
                        Description = "Opens the SB2 HOTAS bridge: head tracking, triple screen, HOTAS/HOSAS, mod install and updates. It has its own Play button." } },
                    Notes = "Since game update 3.1.0 SpaceBourne 2 flies with HOTAS on its own. The bridge still adds head tracking and triple screen.",
                },
                new GameDef
                {
                    Id = "elite-dangerous", Tracking = HeadTrack.TrackIR, Name = "Elite Dangerous", Tagline = "Space sim", SteamAppId = 359320,
                    Detect = () => Steam.GameDir(359320) ?? FrontierElite(), StandaloneName = "Frontier", Processes = new[] { "EliteDangerous64" }, Launchers = new[] { "EDLaunch" },
                    PlayNormal = g => Steam.Run(359320), LaunchHint = g => "Press PLAY in the Elite Dangerous launcher.",
                    Wide = new EliteDisplaySettings(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Windowed 7680x1440 written to DisplaySettings.xml, then one borderless window over the three monitors. Everything is put back when you quit.", experimental: true) },
                    Notes = "Native HOTAS support: nothing to hide. Bind your stick in the game's own controls.",
                },
                new GameDef
                {
                    Id = "snowrunner", Wheel = Wheels.SnowRunner(), Tracking = HeadTrack.CameraMod, Name = "SnowRunner", Tagline = "Off-road trucking", SteamAppId = 1465360,
                    Detect = () => Steam.GameDir(1465360), Processes = new[] { "SnowRunner" },
                    PlayNormal = g => Steam.Run(1465360),
                    Wide = new SnowRunnerVideoCfg(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "SnowRunner sizes itself to one monitor, so Preflight puts a small helper (version.dll) next to the game for this session: the game sees one monitor as wide as your row and draws the full picture. MSAA becomes TAA for the session (MSAA is far too heavy at this width). When you quit, the helper is removed and your settings come back.", experimental: true) },
                },
                new GameDef
                {
                    Id = "roadcraft", Wheel = Wheels.RoadCraft(), Tracking = HeadTrack.Mouse, Name = "RoadCraft", Tagline = "Construction & off-road (Saber)", SteamAppId = 2104890,
                    Detect = () => Steam.GameDir(2104890),
                    PlayNormal = g => Steam.Run(2104890),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Spreads the game's window over the three monitors. Set the game to Windowed first.", experimental: true) },
                },
                new GameDef
                {
                    Id = "arma-3", Wheel = Wheels.Arma3(), Tracking = HeadTrack.TrackIR, Name = "Arma 3", Tagline = "Military sandbox", SteamAppId = 107410,
                    Detect = () => Steam.GameDir(107410), Processes = new[] { "arma3_x64", "arma3" }, Launchers = new[] { "arma3launcher" },
                    PlayNormal = g => Steam.Run(107410), LaunchHint = g => "Press PLAY in the Arma 3 Launcher.",
                    Wide = new Arma3Cfg(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Windowed 7680x1440 in Arma3.cfg, borderless over the three monitors. In-game, pick the Triple-head aspect ratio for correct FOV and HUD.", experimental: true) },
                    Notes = "BattlEye: Preflight only edits Arma3.cfg and moves the window, like dragging it.",
                },
                new GameDef
                {
                    Id = "assetto-corsa", Wheel = Wheels.AssettoCorsa(), Tracking = HeadTrack.TrackIR, Name = "Assetto Corsa", Tagline = "Racing sim (Kunos)", SteamAppId = 244210,
                    Detect = () => Steam.GameDir(244210), Processes = new[] { "acs" }, Launchers = new[] { "AssettoCorsa", "Content Manager", "ContentManager", "AssettoCorsa_original" },
                    PlayNormal = g => Steam.Run(244210), LaunchHint = g => "Pick a car and a track in the launcher, then press Drive.",
                    Wide = new AssettoCorsaVideoIni(), AgainFromLauncher = true, Warning = AssettoCorsaVideoIni.MissingFilter,
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Turns on the game's own triple-screen view (each side screen drawn at its angle) with a 7680x1440 window in video.ini, then spreads it over the three monitors. Every drive from the launcher is spread until you close the launcher; then everything is put back.", experimental: true) },
                    Notes = "Set the screen angle, size and bezels in the game's Triple screen app the first time. Works with Content Manager too (close it before you start, it rewrites video.ini).",
                },
                new GameDef
                {
                    Id = "wreckfest", Name = "Wreckfest", Tagline = "Demolition derby racing (Bugbear)", SteamAppId = 228380,
                    Detect = () => Steam.GameDir(228380), Processes = new[] { "Wreckfest_x64", "Wreckfest" },
                    PlayNormal = g => Steam.Run(228380), LaunchHint = g => "If Steam asks which version to start, pick Wreckfest (64-bit).",
                    Wheel = Wheels.Wreckfest(), Tracking = HeadTrack.CameraMod, BeforePlay = CarGames.WreckfestBeforePlay,
                    Wide = new WreckfestSpan(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Wreckfest only offers the sizes Windows reports for one monitor, so Preflight puts its small helper (version.dll) next to the game for this session: the game sees one monitor as wide as your row. The first time, pick that size and Windowed in Options › Display, and turn off Vignetting in Options › Graphics, or the side screens go dark. One wide view (no angled side screens); the HUD stays in the middle. The helper is removed when you quit.", experimental: true) },
                    Notes = "No anti-cheat. Head tracking: switch it on and Preflight installs the community camera mod (" + CarGames.WreckfestHeadTracking + ") from a checked release; the Triple screen helper then goes in through the mod's loader, so both work together. Untested in game.",
                },
                new GameDef
                {
                    Id = "wreckfest-2", Name = "Wreckfest 2", Tagline = "Demolition derby racing (Bugbear, early access)", SteamAppId = 1203190,
                    Detect = () => Steam.GameDir(1203190), Processes = new[] { "Wreckfest2" },
                    PlayNormal = g => Steam.Run(1203190), LaunchHint = g => "If Steam asks how to start it, pick the first option (the game, not Change Settings or the editor).",
                    Wheel = Wheels.Wreckfest2(), Tracking = HeadTrack.CameraMod,
                    Wide = new WreckfestSpan(CarGames.Wreckfest2Exe, WreckfestSpan.Wreckfest2FirstTime, () => Wreckfest2Settings.DefaultFile) { RefocusAfterMove = true },
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Without Surround, Windows reports each monitor on its own, so Preflight puts its small helper (version.dll) next to Wreckfest2.exe for this session: the game sees one monitor as wide as your row. The first time, pick that size and Windowed in the main menu's settings. The game has a Triple Screen menu (three projections, HUD on the centre screen) that may show up at that width: if it does, fill in your monitors; if not, it's one wide view. The helper is removed when you quit. Content Update 10 made the servers check for modified game clients, and whether the helper counts is unknown: try it offline first.", experimental: true) },
                    Notes = "Early access. No anti-cheat in the game itself; since Content Update 10 the servers check for modified clients. Head tracking: switch it on and Preflight installs the community camera mod (" + CarGames.Wreckfest2HeadTracking + ") from a checked release, the author's 0.2.3 for Content Update 10; the Triple screen helper then goes in through the mod's loader, so both work together. Head tracking tested in a race (2026-12-13); the triple-screen picture is not confirmed in game yet.",
                },
                new GameDef
                {
                    Id = "dirt-rally-2", Name = "DiRT Rally 2.0", Tagline = "Rally sim (Codemasters)", SteamAppId = 690790,
                    Detect = () => Steam.GameDir(690790), Processes = new[] { "dirtrally2" },
                    PlayNormal = g => Steam.Run(690790), LaunchHint = g => "If Steam asks how to start it, pick the first option (no VR).",
                    Wheel = Wheels.DirtRally2(), Tracking = HeadTrack.TrackIR, BeforePlay = CarGames.DirtRally2BeforePlay,
                    Wide = new DirtRally2HardwareXml(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Windowed at your row's size in hardware_settings_config.xml, with the HUD and rev counter kept on the centre screen (eyefinity 3x1), then one window over the three monitors. One wide view (no angled side screens). Everything is put back when you quit.", experimental: true) },
                    Notes = "Valve Anti-Cheat: Preflight puts no DLL in the game folder. It only edits hardware_settings_config.xml and device_defines.xml and moves the window. Head tracking: the game reads TrackIR, so OpenTrack's freetrack output works. Untested here (not installed on the dev PC).",
                },
                TruckSim("ets2", "Euro Truck Simulator 2", "Truck driving across Europe", 227300, "eurotrucks2"),
                TruckSim("ats", "American Truck Simulator", "Truck driving across the USA", 270880, "amtrucks"),
                new GameDef
                {
                    Id = "beamng-drive", Name = "BeamNG.drive", Tagline = "Soft-body vehicle simulation", SteamAppId = 284160,
                    Detect = () => Steam.GameDir(284160), Tracking = HeadTrack.TrackIR, Wheel = BeamNg.WheelGuide(),
                    Processes = new[] { "BeamNG.drive.x64" }, Launchers = new[] { "BeamNG.drive", "BeamNG.drive.launcher" },
                    PlayNormal = g => Steam.Run(284160), Controls = BeamNg.ControlFiles,
                    Modes =
                    {
                        Play(),
                        Triple(ModeKind.HubTriple, null, true,
                            "Experimental window span with BeamNG's own multi-monitor renderer. First set Options → Display → Borderless and Multi-Monitor Render in the game, adjust the side-view angles and Apply Display Settings. Preflight prepares the monitor row, spans the game window and restores its display changes on exit. It does not enable native rendering or guess monitor angles. Mixed monitor models/types are outside BeamNG's documented requirements; this setup has not been tested here.", experimental: true)
                    },
                    LaunchHint = g => "In the BeamNG launcher choose normal play. Native TrackIR/OpenTrack must start before the game. For triple screen, configure Borderless and Multi-Monitor Render once in Options → Display.",
                    Notes = "Native multi-monitor rendering is experimental and documented for three matching monitors, Borderless mode and Surround/Eyefinity disabled. Preflight's mixed-monitor row and native camera/FFB require local verification. Controls are backed up from the documented user-folder location; no bindings or graphics configuration are invented."
                },
                new GameDef
                {
                    Id = "dcs", Tracking = HeadTrack.TrackIR, Name = "DCS World", Tagline = "Combat flight sim", SteamAppId = 223750, FreeToPlay = true,
                    GetUrl = "https://www.digitalcombatsimulator.com/en/downloads/world/", StandaloneName = "Eagle Dynamics", LaunchesFromDir = true,
                    Detect = DetectDcs, Processes = new[] { "DCS" },
                    PlayNormal = StartDcs,
                    Wide = new DcsOptionsLua(),
                    Controls = () => IssueFixes.DcsUserDirs().Select(d => Path.Combine(d, "Config", "Input")).Where(Directory.Exists)
                                         .SelectMany(d => Directory.GetFiles(d, "*.lua", SearchOption.AllDirectories)).ToList(),
                    Modes = { Play(), Triple(ModeKind.HubTriple, null, true,
                        "Writes a Preflight 3-screen monitor setup (menus on the centre screen) and a windowed 7680x1440 size to options.lua, then spreads the window. Everything is put back when you quit.", experimental: true) },
                    Notes = "Untested here (DCS is not installed on the dev PC). Head tracking: DCS reads TrackIR natively, so OpenTrack's freetrack output just works. Save controls keeps your per-aircraft bindings safe from device-id changes.",
                },
                FlightSim("msfs-2020", "Microsoft Flight Simulator", "Flight Simulator 2020", 1250410, "FlightSimulator",
                          new[] { "Microsoft Flight Simulator", "Microsoft Flight Simulator 40th Anniversary Edition" },
                          "Triple screens: use the sim's own windows (Options › Experimental › Add New Render Window). Preflight keeps that layout from resetting and puts it back before every start."),
                FlightSim("msfs-2024", "Microsoft Flight Simulator 2024", "Flight Simulator 2024", 2537590, "FlightSimulator2024",
                          new[] { "Microsoft Flight Simulator 2024" },
                          "Triple screens: use the sim's Multi-Window (Settings › General › Advanced Options). Preflight keeps that layout from resetting and puts it back before every start."),
            };
            // Bindings Preflight can save for games without a steering-wheel guide.
            Find(list, "elite-dangerous").Controls = () => Wheels.Existing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Frontier Developments", "Elite Dangerous", "Options", "Bindings", "*.binds"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Frontier Developments", "Elite Dangerous", "Options", "Bindings", "*.start"));
            Find(list, "star-citizen").Controls = () =>
            {
                var dir = Find(list, "star-citizen").InstallDir();
                return dir == null ? new List<string>() : Wheels.Existing(Path.Combine(dir, "LIVE", "user", "client", "0", "Profiles", "default", "actionmaps.xml"),
                                                                          Path.Combine(dir, "LIVE", "user", "client", "0", "Controls", "Mappings", "*.xml"));
            };
            Find(list, "x4").Controls = () => Wheels.Existing(Path.Combine(Paths.Documents, "Egosoft", "X4", "*", "inputmap*.xml"));
            foreach (var g in list) if (g.StoreUrl == null && g.SteamAppId > 0) g.StoreUrl = $"https://store.steampowered.com/app/{g.SteamAppId}/";
            list.AddRange(UserGames.Load(list));
            return list;
        }

        // ---------- launching helpers ----------

        private static void StartIn(GameDef g, string exe, Action fallback)
        {
            var dir = g.InstallDir();
            var path = dir == null ? null : Path.Combine(dir, exe);
            if (path != null && File.Exists(path)) Process.Start(new ProcessStartInfo(path) { WorkingDirectory = dir, UseShellExecute = true });
            else fallback();
        }

        public static string RsiLauncherPath()
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramW6432") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                var p = Path.Combine(root, "Roberts Space Industries", "RSI Launcher", "RSI Launcher.exe");
                if (File.Exists(p)) return p;
            }
            foreach (var key in UninstallEntries())
                if ((key.Name ?? "").StartsWith("RSI Launcher", StringComparison.OrdinalIgnoreCase) && key.Icon != null)
                {
                    var p = Path.Combine(Path.GetDirectoryName(key.Icon.Trim('"').Split(',')[0]), "RSI Launcher.exe");
                    if (File.Exists(p)) return p;
                }
            return null;
        }

        public static bool StartRsiLauncher()
        {
            if (Process.GetProcessesByName("RSI Launcher").Length > 0) return true;
            var p = RsiLauncherPath();
            if (p == null) { Log.Warn("RSI Launcher was not found."); return false; }
            Process.Start(new ProcessStartInfo(p) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(p) });
            return true;
        }

        // ---------- detection ----------

        private static string DetectWarThunder()
        {
            var steam = Steam.GameDir(236390);
            if (steam != null) return steam;
            bool IsWt(string d) => d != null && File.Exists(Path.Combine(d, "launcher.exe")) && File.Exists(Path.Combine(d, "config.blk"));
            var reg = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Gaijin\WarThunder", "InstallDir", null) as string;
            if (IsWt(reg)) return reg;
            foreach (var p in Process.GetProcessesByName("launcher"))
            {
                var path = Native.ProcessPath(p.Id);
                if (path != null && IsWt(Path.GetDirectoryName(path))) return Path.GetDirectoryName(path);
            }
            return DeepFind.Find("war-thunder", new[] { "WarThunder", "War Thunder" }, IsWt);
        }

        private static string FirstFile(params string[] files) => files.FirstOrDefault(File.Exists);

        /// <summary>Official Star Citizen backgrounds that ship inside the RSI Launcher (read from its app.asar, cached).</summary>
        private static string RsiArt(string file)
        {
            var exe = RsiLauncherPath();
            if (exe == null) return null;
            var asar = Path.Combine(Path.GetDirectoryName(exe), "resources", "app.asar");
            return Asar.Extract(asar, "app/launcher/assets/images/" + file, Path.Combine(Paths.Root, "artwork", "rsi-" + file));
        }

        private static string FrontierElite()
        {
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles") })
            {
                if (string.IsNullOrEmpty(pf)) continue;
                var d = Path.Combine(pf, "Frontier", "EDLaunch");
                if (File.Exists(Path.Combine(d, "EDLaunch.exe"))) return d;
            }
            return null;
        }

        private static string DetectStarCitizen()
        {
            bool IsSc(string d) => d != null && Directory.Exists(Path.Combine(d, "LIVE")) || d != null && File.Exists(Path.Combine(d, "LIVE", "Bin64", "StarCitizen.exe"));
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                var d = Path.Combine(root, "Roberts Space Industries", "StarCitizen");
                if (IsSc(d)) return d;
            }
            return DeepFind.Find("star-citizen", new[] { @"Roberts Space Industries\StarCitizen", "StarCitizen" }, IsSc);
        }

        public sealed class UninstallEntry { public string Name, Location, Icon; }

        public static IEnumerable<UninstallEntry> UninstallEntries()
        {
            var roots = new[]
            {
                (RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
                (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            };
            foreach (var (hive, path) in roots)
            {
                RegistryKey key = null;
                try { key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(path); } catch { }
                if (key == null) continue;
                foreach (var sub in key.GetSubKeyNames())
                {
                    UninstallEntry e = null;
                    try
                    {
                        using (var k = key.OpenSubKey(sub))
                            e = new UninstallEntry { Name = k?.GetValue("DisplayName") as string, Location = k?.GetValue("InstallLocation") as string, Icon = k?.GetValue("DisplayIcon") as string };
                    }
                    catch { }
                    if (e?.Name != null) yield return e;
                }
            }
        }
    }

    /// <summary>
    /// Finds non-Steam installs at shallow depth on fixed drives (X:\Name, X:\a\Name, X:\a\b\Name).
    /// Results are cached, so the scan runs once per machine.
    /// </summary>
    public static class DeepFind
    {
        private static Dictionary<string, string> _cache;
        private static string CacheFile => Path.Combine(Paths.Root, "detected.json");
        private static readonly string[] Skip = { "Windows", "$Recycle.Bin", "System Volume Information", "Recovery", "PerfLogs", "$WinREAgent", "Config.Msi", "ProgramData" };

        public static string Find(string id, string[] names, Func<string, bool> accept)
        {
            if (_cache == null) _cache = Json.ReadFile<Dictionary<string, string>>(CacheFile) ?? new Dictionary<string, string>();
            if (_cache.TryGetValue(id, out var hit) && hit != null && accept(hit)) return hit;
            foreach (var drive in System.IO.DriveInfo.GetDrives())
            {
                try { if (drive.DriveType != System.IO.DriveType.Fixed || !drive.IsReady) continue; } catch { continue; }
                foreach (var dir in Level(drive.RootDirectory.FullName, 0))
                    foreach (var n in names)
                    {
                        var c = Path.Combine(dir, n);
                        if (accept(c)) { _cache[id] = c; try { Json.WriteFile(CacheFile, _cache); } catch { } return c; }
                    }
            }
            return null;
        }

        private static IEnumerable<string> Level(string dir, int depth)
        {
            yield return dir;
            if (depth >= 2) yield break;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { yield break; }
            foreach (var s in subs)
            {
                var name = Path.GetFileName(s);
                if (depth == 0 && Skip.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                if (name.StartsWith(".")) continue;
                foreach (var d in Level(s, depth + 1)) yield return d;
            }
        }
    }

    /// <summary>Extra Steam games people add themselves in %LOCALAPPDATA%\Preflight\games.json (wide mode is experimental).</summary>
    public static class UserGames
    {
        public sealed class Entry { public string Id { get; set; } public string Name { get; set; } public int SteamAppId { get; set; } public string[] Processes { get; set; } public string[] Launchers { get; set; } }

        public static IEnumerable<GameDef> Load(List<GameDef> builtIn)
        {
            var entries = Json.ReadFile<List<Entry>>(Paths.UserGames);
            if (entries == null) yield break;
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.Name) || e.SteamAppId <= 0) continue;
                var id = string.IsNullOrWhiteSpace(e.Id) ? "steam-" + e.SteamAppId : e.Id;
                if (builtIn.Any(g => g.Id == id || g.SteamAppId == e.SteamAppId)) continue;
                int app = e.SteamAppId;
                yield return new GameDef
                {
                    Id = id, Name = e.Name, Tagline = "Added in games.json", SteamAppId = app,
                    Detect = () => Steam.GameDir(app), Processes = e.Processes ?? new string[0], Launchers = e.Launchers ?? new string[0],
                    PlayNormal = g => Steam.Run(app),
                    StoreUrl = $"https://store.steampowered.com/app/{app}/",
                    Modes =
                    {
                        new ModeDef { Id = "play", Label = "Play", Glyph = "\uE768", Description = "Start the game the normal way.", Kind = ModeKind.Play },
                        new ModeDef { Id = "triple", Label = "Triple screen", Glyph = "\uE7F4", Kind = ModeKind.HubTriple, HubSwitchesDisplays = true, Experimental = true,
                            Description = "Spreads the game's window over the monitors. Set the game to Windowed first." },
                    },
                };
            }
        }
    }
}
