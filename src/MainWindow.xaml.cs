using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Preflight.Core;
using Monitor = Preflight.Core.Monitor;

namespace Preflight
{
    public partial class MainWindow : Window
    {
        // Everything the UI shows, gathered in the background in one pass.
        private sealed class Facts
        {
            public List<Monitor> Screens = new List<Monitor>();
            public SpanPlan Plan;
            public bool SteamInstalled, OtInstalled, OtRunning, HidInstalled;
            public bool? HidActive;
            public List<Controller> Controllers = new List<Controller>();
            public List<Device> Devices = new List<Device>();
            public HyperXStatus HyperX = new HyperXStatus();
            public string Recovery;
            public bool RecoveryGameRunning;
            public Dictionary<string, GameFacts> Games = new Dictionary<string, GameFacts>();
        }
        private sealed class GameFacts
        {
            public string Dir, ConfigFile, Platform;
            public bool Running, Owned;
            public Dictionary<string, ToolFacts> Tools = new Dictionary<string, ToolFacts>();
        }
        private sealed class ToolFacts { public string Root, Tag; }

        private readonly ObservableCollection<GameVM> _games = new ObservableCollection<GameVM>();
        private readonly ObservableCollection<BannerVM> _banners = new ObservableCollection<BannerVM>();
        private readonly ObservableCollection<string> _lines = new ObservableCollection<string>();
        private readonly List<string> _bannerOrder = new List<string>();
        private readonly Dictionary<string, BannerVM> _bannerMap = new Dictionary<string, BannerVM>();
        private readonly HashSet<string> _dismissed = new HashSet<string>();
        private readonly Dictionary<string, string> _latest = new Dictionary<string, string>();
        private readonly DispatcherTimer _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        private readonly DispatcherTimer _devices = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        private int _xinputCount = -1;
        private CancellationTokenSource _cts;
        private bool _busy, _closeWhenDone, _refreshing, _minimizedByUs;
        private Facts _facts;
        private ListCollectionView _view;

        public MainWindow()
        {
            InitializeComponent();
            if (StartedWithWindows) WindowState = WindowState.Minimized;
            Banners.ItemsSource = _banners;
            SessionLines.ItemsSource = _lines;
            Subtitle.Text = $"Triple screen · HOTAS · head tracking   ·   v{AppInfo.Version}";
            SourceInitialized += (s, e) =>
            {
                ApplyTitleBar(); UpdateThemeButton();
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
            };
            _devices.Tick += async (s, e) => { _devices.Stop(); await RefreshControllersAsync(); };
            Loaded += OnLoaded;
            _poll.Tick += async (s, e) => await PollRunningAsync();
            App.ThemeChanged += OnThemeChanged;
            OpenTrackHealth.Warning += OnOpenTrackHealthWarning;
        }

        private void OnOpenTrackHealthWarning(string text)
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() => SetBanner(new BannerVM
            {
                Key = "opentrack-health", Glyph = "\uE7BA", Text = text,
                Color = Palette.Warn, Soft = Palette.Res("WarnSoft")
            })));
        }

        // ================= startup =================

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            BuildLibrary();
            LibraryCount.Text = "Looking for your games…";
            await RefreshAsync();
            if (DemoGame == null) await Task.Run(() => ForceGain.Recover());
            // The saved library filter; with nothing installed, Installed would show an empty library.
            if (Settings.Current.InstalledOnly && DemoGame == null && _games.Any(g => g.Installed)) FilterInstalled.IsChecked = true;
            var last = _games.FirstOrDefault(g => g.Def.Id == Settings.Current.LastGame && g.Installed)
                       ?? _view?.Cast<GameVM>().FirstOrDefault(g => g.Installed)
                       ?? _games.FirstOrDefault();
            Library.SelectedItem = last;
            _poll.Start();
            if (DemoGame != null)
            {
                await DemoAsync();
                var previewGame = GameCatalog.Find(DemoGame);
                if (DemoPanel == "--demo-rudder" && RudderMix.Offered(previewGame)) RudderSetupWindow.Show(this, previewGame);
                if (DemoPanel == "--demo-guide") SetupGuideWindow.Show(this, previewGame);
                if (DemoPanel == "--demo-suggest") SuggestGameWindow.Show(this);
                if (DemoPanel == "--demo-ffb") ForceGainWindow.Show(this, previewGame);
                return;
            }
            if (UpdatedFrom != null)
                SetBanner(new BannerVM { Key = "updated", Glyph = "", Text = $"Preflight updated to {AppInfo.Version}" + (SelfUpdate.SameVersion(UpdatedFrom, AppInfo.Version) ? "" : $" (from {UpdatedFrom})") + ". See what's new in the release notes.",
                                         Color = Palette.Good, Soft = Palette.Res("GoodSoft"), ActionLabel = "What's new",
                                         Action = new Command(() => Shell.Open($"https://github.com/{AppInfo.Repo}/releases/tag/v{AppInfo.Version}")) });
            await AutoUpdateCheckAsync();
        }

        private void BuildLibrary()
        {
            var selected = (Library.SelectedItem as GameVM)?.Def.Id;
            _games.Clear();
            int i = 0;
            foreach (var g in GameCatalog.All)
                _games.Add(new GameVM(g, i++) { OpenTrackToggled = OnOpenTrackToggled, StickKeysToggled = OnStickKeysToggled, WheelForceToggled = OnWheelForceToggled });
            _view = new ListCollectionView(_games);
            // Shelves (Flight, Space, Cars, Trucks & off-road, Other); inside each, installed games first, then by name.
            _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GameVM.Shelf)));
            _view.SortDescriptions.Add(new SortDescription(nameof(GameVM.ShelfRank), ListSortDirection.Ascending));
            _view.SortDescriptions.Add(new SortDescription(nameof(GameVM.NotInstalled), ListSortDirection.Ascending));
            _view.SortDescriptions.Add(new SortDescription(nameof(GameVM.Name), ListSortDirection.Ascending));
            _view.Filter = o => FilterInstalled.IsChecked != true || ((GameVM)o).Installed;
            Library.ItemsSource = _view;
            if (selected != null) Library.SelectedItem = _games.FirstOrDefault(g => g.Def.Id == selected);
        }

        // ================= gathering =================

        private async Task RefreshAsync()
        {
            if (_refreshing) return;
            _refreshing = true;
            try
            {
                var defs = _games.Select(g => g.Def).ToList();
                var facts = await Task.Run(() => Gather(defs));
                ApplyFacts(facts);
            }
            catch (Exception ex) { Log.Error("Refresh failed: " + ex); }
            finally { _refreshing = false; }
        }

        private static Facts Gather(List<GameDef> defs)
        {
            var f = new Facts();
            try { f.Screens = Displays.Snapshot(); f.Plan = Displays.PlanRow(f.Screens, new SpanOptions()); }
            catch (Exception ex)
            {
                Log.Warn($"Could not read the monitors: {ex.Message}");
                f.Plan = new SpanPlan(); f.Plan.Problems.Add("Could not read the monitor layout.");
            }
            f.SteamInstalled = Steam.Installed;
            f.OtInstalled = OpenTrack.Installed; f.OtRunning = OpenTrack.Running;
            f.HidInstalled = HidHide.Installed; f.HidActive = HidHide.Active;
            f.Controllers = HidHide.Controllers();
            try { f.Devices = Devices.Now(f.Controllers); } catch (Exception ex) { Log.Warn("Controllers: " + ex.Message); }
            f.HyperX = HyperXHid.Scan();
            try { f.Recovery = Session.RecoveryMessage(out f.RecoveryGameRunning); } catch (Exception ex) { Log.Warn("Recovery check: " + ex.Message); }
            if (f.Recovery == null) ScreenHome.SaveFirstTime();
            Platforms.Forget();
            foreach (var g in defs)
            {
                var gf = new GameFacts();
                try
                {
                    var where = g.Where();
                    gf.Dir = where?.Dir; gf.Platform = where?.Platform;
                    gf.Running = g.IsRunning();
                    if (gf.Dir != null && g.Wide != null) gf.ConfigFile = g.Wide.FindFile(g);
                    if (gf.Dir == null && g.SteamAppId > 0 && f.SteamInstalled) gf.Owned = Steam.ProbablyOwned(g.SteamAppId);
                    foreach (var t in g.Modes.Where(m => m.Tool != null).Select(m => m.Tool).Distinct())
                        gf.Tools[t.Id] = new ToolFacts { Root = Tools.InstalledRoot(t), Tag = Tools.InstalledTag(t) };
                }
                catch (Exception ex) { Log.Warn($"Checking {g.Name}: {ex.Message}"); }
                f.Games[g.Id] = gf;
            }
            return f;
        }

        private void ApplyFacts(Facts f)
        {
            _facts = f;
            var selected = Library.SelectedItem as GameVM;

            // ---- top bar chips ----
            if (f.Plan.Ok)
            {
                MonitorsText.Text = $"{f.Plan.Items.Count} screens · {f.Plan.Target.Width}×{f.Plan.Target.Height}";
                MonitorsDot.Fill = Palette.Good;
            }
            else
            {
                MonitorsText.Text = f.Screens.Count == 1 ? "1 screen" : $"{f.Screens.Count} screens";
                MonitorsDot.Fill = f.Screens.Count >= 3 ? Palette.Warn : Palette.Muted;
            }
            MonitorsChip.ToolTip = (f.Plan.Ok ? "Triple screen ready: " + f.Plan.Summary : f.Plan.Problems[0])
                                   + "\n\n" + string.Join("\n", f.Screens.Select(s => s.ToString()))
                                   + "\n\nClick: put the screens back, save your normal layout, display profiles.";

            TrackText.Text = !f.OtInstalled ? "Get OpenTrack" : f.OtRunning ? "OpenTrack running" : "OpenTrack";
            TrackDot.Fill = f.OtRunning ? Palette.Good : f.OtInstalled ? Palette.Info : Palette.Muted;
            TrackButton.ToolTip = !f.OtInstalled
                ? "Head tracking with a normal webcam, free. Click to install OpenTrack (Windows asks for permission once)."
                : f.OtRunning ? "OpenTrack is running. Click to show it." : "Click to open OpenTrack.";

            var shown = f.Devices.OrderBy(d => d.Kind == PadKind.Wheel ? 0 : d.Group == PadGroup.Flight ? 1 : d.Group == PadGroup.Panel ? 2 : 3).ToList();
            HidText.Text = f.HidActive == true ? "HidHide is hiding"
                         : shown.Count == 0 ? "No controllers"
                         : shown.Count == 1 ? shown[0].Name : $"{shown[0].Name} +{shown.Count - 1}";
            HidDot.Fill = f.HidActive == true ? Palette.Warn : shown.Count > 0 ? Palette.Good : Palette.Muted;
            HidChip.ToolTip = (shown.Count > 0 ? "Connected now:\n" + string.Join("\n", shown.Select(d => $"•  {d.Name}  ({d.KindLabel})")) : "No game controllers connected.")
                              + "\n\nPreflight notices controllers as soon as you plug them in."
                              + "\nHidHide: " + (!f.HidInstalled ? "not installed (only the SB2 HOTAS bridge needs it)" : f.HidActive == true ? "hiding controllers from games" : "installed, not hiding")
                              + "\n\nClick: open your controllers' apps (Pit House, G HUB, X56, TARGET, VKB, VIRPIL…).";

            // ---- banners ----
            if (f.Recovery != null && !_busy)
                SetBanner(new BannerVM
                {
                    Key = "recovery", Glyph = "\uE7BA", Text = f.Recovery + " Preflight can put your monitors and game settings back now.",
                    Color = Palette.Warn, Soft = Palette.Res("WarnSoft"), ActionLabel = "Put it back", Action = new Command(async () => await RecoverAsync()),
                });
            else RemoveBanner("recovery");
            // Started with Windows after a session that did not finish (a crash, a reset): show the way back instead of waiting minimised.
            if (f.Recovery != null && StartedWithWindows && WindowState == WindowState.Minimized) { StartedWithWindows = false; WindowState = WindowState.Normal; Activate(); }

            if (!Installer.IsInstalled)
                SetBanner(new BannerVM
                {
                    Key = "install", Glyph = "\uE8A9", Text = "Add Preflight to the Start menu, then pin it and drag it into your Gaming folder.",
                    Color = Palette.Info, Soft = Palette.Res("InfoSoft"), ActionLabel = "Add to Start", Action = new Command(InstallToStart),
                });
            else RemoveBanner("install");

            if (!f.SteamInstalled)
                SetBanner(new BannerVM
                {
                    Key = "steam", Glyph = "\uE946", Text = "Steam is not installed. Most games here come from Steam.",
                    Color = Palette.Info, Soft = Palette.Res("InfoSoft"), ActionLabel = "Get Steam", Action = new Command(() => Shell.Open("https://store.steampowered.com/about/")),
                });
            else RemoveBanner("steam");
            ApplyHyperXWarning(f);

            // ---- games ----
            foreach (var vm in _games)
            {
                if (!f.Games.TryGetValue(vm.Def.Id, out var gf)) gf = new GameFacts();
                vm.Platform = gf.Platform;
                vm.InstallDir = gf.Dir;
                vm.Running = gf.Running;
                vm.RefreshOpenTrack();
                BuildGame(vm, gf, f);
                if (vm.ArtGray != vm.NotInstalled) _ = LoadArtAsync(vm);
            }
            int installed = _games.Count(g => g.Installed);
            LibraryCount.Text = $"{installed} of {_games.Count} installed";
            _view.Refresh();
            if (selected != null && Library.SelectedItem != selected && _view.Contains(selected)) Library.SelectedItem = selected;
            if (Library.SelectedItem == null && !_view.IsEmpty) Library.SelectedIndex = 0;
        }

        // ================= one game =================

        private void BuildGame(GameVM vm, GameFacts gf, Facts f)
        {
            var g = vm.Def;
            bool installed = gf.Dir != null;
            var tools = g.Modes.Where(m => m.Tool != null).Select(m => m.Tool).Distinct().ToList();
            var play = g.Modes.FirstOrDefault(m => m.Kind == ModeKind.Play);

            // ---- modes ----
            vm.Modes.Clear();
            foreach (var m in g.Modes)
            {
                var mode = m;
                string reason = null;
                bool enabled = installed;
                if (installed && m.NeedsWideRow)
                {
                    if (!f.Plan.Ok) reason = f.Plan.Problems[0];
                    else if (gf.Running && !Session.Adopts(m, true)) reason = $"Close {g.Name} first: the wide resolution is applied when the game starts.";
                    else if (m.Kind == ModeKind.HubTriple && g.Wide != null && gf.ConfigFile == null) reason = g.Wide.MissingHint;
                    enabled = reason == null;
                }
                vm.Modes.Add(new ModeVM { Def = m, Enabled = enabled, Reason = reason, Run = new Command(() => RunMode(vm, mode)) });
            }

            // ---- get the game ----
            vm.GetActions.Clear();
            if (!installed)
            {
                int app = g.SteamAppId > 0 ? g.SteamAppId : g.FreeToPlay ? g.ArtAppId : 0;
                if (app > 0 && f.SteamInstalled)
                {
                    bool installFirst = g.FreeToPlay || gf.Owned;
                    vm.GetActions.Add(new ActionVM("\uE896", g.FreeToPlay ? "Install free on Steam" : "Install with Steam",
                        "Opens Steam's install window.", () => Steam.Install(app), primary: installFirst));
                    if (!g.FreeToPlay)
                        vm.GetActions.Add(new ActionVM("\uE719", "Buy on Steam", "Opens the game's store page in Steam.", () => Steam.Store(app), primary: !installFirst));
                }
                else if (app > 0)
                    vm.GetActions.Add(new ActionVM("\uE719", "Store page", "Opens the game's Steam store page.", () => Steam.Store(app), primary: true));
                if (g.GetUrl != null)
                    vm.GetActions.Add(new ActionVM("\uE774", g.FreeToPlay ? "Official download" : "Get the launcher", g.GetUrl, () => Shell.Open(g.GetUrl), primary: vm.GetActions.Count == 0));
                vm.GetActions.Add(new ActionVM("\uE8E5", "Locate…", "Installed in another folder? Point Preflight to it.", () => Locate(vm)));
            }

            // ---- preflight check ----
            vm.Checks.Clear();
            if (installed) vm.Checks.Add(CheckVM.Ok($"{g.Name} found").More(gf.Dir));
            else vm.Checks.Add(CheckVM.Bad($"{g.Name} is not installed on this PC").More("Its modes unlock as soon as it is installed."));

            foreach (var t in tools)
            {
                gf.Tools.TryGetValue(t.Id, out var tf);
                var tool = t;
                if (tf?.Root != null)
                {
                    if (!t.SelfUpdating && _latest.TryGetValue(t.Id, out var latest) && Tools.IsNewer(latest, tf.Tag))
                        vm.Checks.Add(CheckVM.Warn($"{t.Name} {tf.Tag}: {latest} is available").More(tf.Root).With("Update", () => InstallTool(tool)));
                    else
                        vm.Checks.Add(CheckVM.Ok($"{t.Name} {(tf.Tag == "local copy" ? "(your copy)" : tf.Tag)} ready").More(tf.Root));
                }
                else
                    vm.Checks.Add(CheckVM.Note($"{t.Name} installs from GitHub on first use").More("Downloaded from the official release and checked with SHA-256 when published.").With("Install now", () => InstallTool(tool)));
            }

            if (g.Modes.Any(m => m.NeedsWideRow))
            {
                if (f.Plan.Ok)
                    vm.Checks.Add(CheckVM.Ok($"Monitors: {f.Plan.Summary}")
                        .More(string.Join("   ·   ", f.Plan.Items.Select(i => $"{Displays.Pretty(i.Old.Device)} {i.Width}×{i.Height} @ {i.Frequency} Hz"))));
                else
                {
                    var c = CheckVM.Warn(f.Plan.Problems[0]);
                    if (f.Plan.Problems[0].IndexOf("DSR", StringComparison.OrdinalIgnoreCase) >= 0) c.With("NVIDIA settings", OpenNvidiaPanel);
                    vm.Checks.Add(c);
                }
            }

            if (installed && g.Wide != null)
            {
                if (gf.ConfigFile != null) vm.Checks.Add(CheckVM.Ok($"{g.Wide.Describe} found").More(gf.ConfigFile));
                else
                {
                    var c = CheckVM.Warn(g.Wide.MissingHint);
                    if (play != null) c.With("Play once", () => RunMode(vm, play));
                    vm.Checks.Add(c);
                }
            }

            var firstStep = installed && f.Plan.Ok ? g.Wide?.FirstStep(f.Plan.Target) : null;
            if (firstStep != null) vm.Checks.Add(CheckVM.Note("Triple screen: one setting to pick in the game").More(firstStep));

            if (g.Modes.Any(m => m.Experimental))
                vm.Checks.Add(CheckVM.Note("Triple screen is experimental for this game")
                    .More("Preflight backs up the game's settings and puts them and your monitors back when the game closes, or when you press Stop."));

            if (gf.Running)
            {
                var c = CheckVM.Note($"{g.Name} is running right now");
                if (installed && f.Plan.Ok && g.Modes.Any(m => Session.Adopts(m, true)))
                    c.More("Triple screen fits the open game to the three screens, however it was started. If it snaps back to one screen, pick Windowed in its video options and press Ctrl+Alt+F.");
                vm.Checks.Add(c);
            }

            if (g.HeadTracking)
            {
                string how = g.Tracking == HeadTrack.TrackIR ? "The game reads TrackIR natively, so OpenTrack's freetrack output just works."
                           : g.Tracking == HeadTrack.Udp ? "The SB2 bridge receives OpenTrack on UDP port 4242."
                           : g.Tracking == HeadTrack.CameraMod && !SnowHeadTracking.Offered(g) ? $"No head tracking of its own. With head tracking on, Preflight installs the community camera mod ({CarGames.CameraModUrl(g)}, checked against the reviewed release) before the game starts, and OpenTrack sends it your head on UDP 127.0.0.1:4242. Switching it off takes the mod away. It moves the camera in a race only, and stays off on a game build it doesn't know. Works with Triple screen. Not tried here yet."
                           : g.Tracking == HeadTrack.CameraMod ? "Optional injected camera mod: OpenTrack UDP 127.0.0.1:4242, known Steam builds, single player. Shares dinput8.dll with the FFB amplifier: use one at a time. Camera movement must be verified in-game."
                           : "The game has no head tracking of its own: OpenTrack turns your head into mouse-look.";
                if (!f.OtInstalled)
                    vm.Checks.Add(CheckVM.Note("Head tracking: OpenTrack is not installed").More("Free, a normal webcam is enough. " + how).With("Install", InstallOpenTrack));
                else if (Settings.Current.StartsOpenTrack(g))
                    vm.Checks.Add(CheckVM.Ok("Head tracking on: OpenTrack starts and switches profile with the game").More(how));
                else
                    vm.Checks.Add(CheckVM.Note("Head tracking available").More(how + " Switch it on above."));
            }

            if (RudderMix.Offered(g))
                vm.Checks.Add(CheckVM.Note(RudderMix.Profile(g.Id).Enabled ? "Optional rudder mix configured" : "Optional rudder mix is off")
                    .More("Combine pedals and stick into one analogue yaw axis. Preview is available without vJoy; output needs an existing vJoy installation. In-game verification is still required.")
                    .With("Configure…", () => ConfigureRudder(vm)));

            if (StickKeys.HasProfile(g))
            {
                var map = Json.ReadFile<StickProfile>(StickKeys.FileFor(g.Id));
                var configured = CraneProfiles.Validate(map) == null;
                var title = !configured ? "Joystick crane controls need setup" :
                    "Joystick crane controls: " + map.DeviceName + (Settings.Current.StickKeysOn(g) ? " (on; starts paused)" : " (off)");
                vm.Checks.Add(CheckVM.Note(title)
                    .More("Choose one controller and match the game's crane keys. Starts paused: enter crane mode, press your arm/pause button, then centre the stick. Pause for menus. Digital keyboard controls; no camera mouse movement. Existing maps are backed up when you save.")
                    .With("Configure crane controls…", () => ConfigureCrane(vm)));
            }
            if (g.Warning != null)
            {
                (string title, string more)? gw = null;
                try { gw = g.Warning(g); } catch (Exception ex) { Log.Warn($"{g.Name}: checking the game's files failed: {ex.Message}"); }
                if (gw != null) vm.Checks.Add(CheckVM.Warn(gw.Value.title).More(gw.Value.more));
            }

            if (WheelForce.Offered(g))
            {
                var wb = WheelForce.Base(f.Controllers);
                var level = WheelForce.LevelOf(Settings.Current.WheelForceLevel);
                const string what = "While the game runs, Preflight holds a light centring spring and damping on the wheel so it doesn't feel loose. " +
                                    "If the game drives the wheel's force itself, Preflight steps aside. Your wheel's own app (MOZA Pit House, G HUB and others) may also have spring or damping settings.";
                if (Settings.Current.WheelForceOn(g))
                    vm.Checks.Add((wb != null ? CheckVM.Ok($"Wheel centring force on ({level.Name.ToLowerInvariant()}): {wb.Name}")
                                              : CheckVM.Note("Wheel centring force is on, but no steering wheel is connected"))
                        .More(what).With($"Make it {WheelForce.NextLevel(level.Name).ToLowerInvariant()}", () => CycleWheelForce(vm)));
                else if (wb != null)
                    vm.Checks.Add(CheckVM.Note($"{wb.Name}: Preflight can add a centring force in {g.Name}")
                        .More($"{g.Name} sends the wheel no force of its own. Switch on Wheel centring force above. " + what));
            }

            if (g.HeadTracking && g.Tracking != HeadTrack.Mouse)
            {
                if (f.HidActive == true && g.Id != "spacebourne-2")
                    vm.Checks.Add(CheckVM.Warn("HidHide is hiding controllers").More("The game may not see your stick while it is on.").With("Show them", HidShowAll));
            }

            // ---- controllers: what is connected and how this game works with each ----
            var wheels = g.Wheel != null ? Wheels.Connected(f.Controllers) : new List<Wheel>();
            var bases = wheels.Where(w => w.IsBase).ToList();
            if (f.Devices.Count == 0)
                vm.Checks.Add(CheckVM.Note("No controller connected: keyboard and mouse")
                    .More(g.Wheel != null ? "Plug in a wheel or a gamepad: Preflight notices it straight away and checks it against " + g.Wheel.Source + "."
                                          : "Plug in a controller: Preflight notices it straight away and says how this game works with it."));
            foreach (var d in f.Devices)
            {
                if (g.Wheel != null && d.Kind == PadKind.Wheel) continue;                                   // wheel rows below carry the details
                if ((d.Kind == PadKind.Pedals || d.Kind == PadKind.Shifter || d.Kind == PadKind.Handbrake) && f.Devices.Any(x => x.Kind == PadKind.Wheel)) continue;
                var s = PadTable.For(g, d.Group);
                var title = $"{d.Name}: {s.Label}";
                var row = s.How == Compat.Native || s.How == Compat.Preflight ? CheckVM.Ok(title)
                        : s.How == Compat.Partial ? CheckVM.Warn(title)
                        : CheckVM.Note(title);
                vm.Checks.Add(row.More(s.Note));
            }

            // ---- steering wheel ----
            if (g.Wheel != null)
            {
                foreach (var w in bases)
                {
                    var fit = g.Wheel.Fit(w);
                    var ww = w;
                    var c = (fit.Official ? CheckVM.Ok($"Wheel: {w.Name}") : CheckVM.Note($"Wheel: {w.Name}")).More(fit.Status);
                    c.With("Setup steps", () => ShowWheelSteps(g, ww, fit, null));
                    vm.Checks.Add(c);
                }
                if (g.Wheel.SeparatePedalsUnsupported && bases.Count > 0 && wheels.Any(w => w.IsPedals))
                    vm.Checks.Add(CheckVM.Warn("Pedals on their own USB cable: " + string.Join(", ", wheels.Where(w => w.IsPedals).Select(w => w.Name)))
                        .More($"{g.Name} does not read separate pedals. Plug them into the wheel base instead."));
                if (g.Wheel.ShifterBreaksThrustmaster && bases.Any(b => b.Brand == WheelBrand.Thrustmaster) && wheels.Any(w => w.IsShifter))
                    vm.Checks.Add(CheckVM.Warn("Thrustmaster shifter connected")
                        .More($"{g.Name} does not detect a Thrustmaster wheel while the shifter is plugged in. Unplug the shifter before starting."));
                if (g.Wheel.OtherControllersConfuse && bases.Count > 0)
                {
                    var others = f.Controllers.Where(c => !Wheels.IsRacing(c.VidPid, c.Name)).ToList();
                    if (others.Count > 0)
                    {
                        var c = CheckVM.Warn("Other controllers connected: " + string.Join(", ", others.Select(o => o.Name)))
                            .More($"{g.Name} can mix their axes with the wheel. Hide them from games while you drive.");
                        if (!f.HidInstalled) c.With("Get HidHide", InstallHidHide);
                        else if (others.Any(o => o.Flight)) c.With("Hide them", HidHideSticks);
                        vm.Checks.Add(c);
                    }
                }
            }

            if (g.Id == "spacebourne-2")
            {
                if (!f.HidInstalled)
                    vm.Checks.Add(CheckVM.Note("HidHide is not installed").More("Only needed in HOTAS mode, so the game and the bridge don't both read your stick.").With("Install", InstallHidHide));
                else if (f.HidActive == true) vm.Checks.Add(CheckVM.Ok("HidHide is hiding your flight controls from games (the bridge still sees them)"));
                else vm.Checks.Add(CheckVM.Note("HidHide installed, not hiding anything").More("Turn it on only for the bridge's HOTAS mode."));
            }

            BuildIssues(vm, f);

            // ---- tools & settings ----
            vm.Actions.Clear();
            if (installed) vm.Actions.Add(new ActionVM("\uE838", "Game folder", gf.Dir, () => Shell.Open(gf.Dir)));
            foreach (var t in tools)
            {
                gf.Tools.TryGetValue(t.Id, out var tf);
                var tool = t;
                if (tf?.Root != null)
                {
                    var root = tf.Root;
                    if (t.ConfigFile != null) vm.Actions.Add(new ActionVM("\uE713", $"{t.Name} settings", Path.Combine(root, t.ConfigFile), () => Tools.OpenConfig(tool)));
                    vm.Actions.Add(new ActionVM("\uE8B7", "Tool folder", root, () => Shell.Open(root)));
                    if (t.DryRunArgs != null && installed) vm.Actions.Add(new ActionVM("\uE9D9", "Dry run", "Checks everything and shows what would happen, without changing anything.", () => RunTool(tool, t.DryRunArgs, "Dry run")));
                    if (t.RestoreSettingsArgs != null && installed) vm.Actions.Add(new ActionVM("\uE777", "Restore game settings", "Puts the game's own settings back from the tool's backup.", () => RunTool(tool, t.RestoreSettingsArgs, "Restore game settings")));
                    if (!t.SelfUpdating) vm.Actions.Add(new ActionVM("\uE895", "Update tool", $"Downloads the latest {t.Name} release from GitHub.", () => InstallTool(tool)));
                }
                vm.Actions.Add(new ActionVM("\uE8E5", "Use my own copy…", $"Point Preflight to a {t.Entry} you already have.", () => LocateTool(tool)));
            }
            vm.Actions.Add(new ActionVM("\uEB9F", "Cover picture…", "Choose the picture for this game's card.", () => PickArt(vm, cover: true)));
            vm.Actions.Add(new ActionVM("\uE91B", "Background picture…", "Choose the wide picture behind the title.", () => PickArt(vm, cover: false)));
            if (Settings.Pick(Settings.Current.CoverArt, g.Id) != null || Settings.Pick(Settings.Current.HeroArt, g.Id) != null)
                vm.Actions.Add(new ActionVM("\uE777", "Default pictures", "Go back to the game's own artwork.", () => ResetArt(vm)));
            if (g.Wheel != null)
            {
                foreach (var w in bases)
                {
                    var ww = w; var fit = g.Wheel.Fit(w);
                    var preset = installed ? g.Wheel.Preset?.Invoke(w) : null;
                    vm.Actions.Add(new ActionVM("\uE7FC", preset != null ? $"Set up {Short(w)}" : $"{Short(w)} setup steps",
                        preset != null ? $"Selects the {preset} wheel preset in {g.Name} (backup first) and lists what is left to do in the game." : fit.Status,
                        () => ShowWheelSteps(g, ww, fit, preset), primary: true));
                }
                foreach (var brand in bases.Select(b => b.Brand).Distinct())
                {
                    var app = Wheels.Software(brand);
                    if (app != null) vm.Actions.Add(new ActionVM("\uE713", app.Name, "Rotation, force feedback and firmware for your wheel.", () => OpenDeviceApp(app)));
                }
                vm.Actions.Add(new ActionVM("\uE7FC", "Game controllers", "Windows' own test page for the wheel's axes and buttons.", Wheels.OpenGameControllers));
                if (installed)
                {
                    var saved = Wheels.SavedAt(g);
                    vm.Actions.Add(new ActionVM("\uE74E", "Save wheel setup",
                        saved == null ? $"Keeps a copy of {g.Name}'s control settings, for when an update resets them." : $"Saved {saved:d MMM, HH:mm}. Saving again replaces it.",
                        () => SaveWheel(vm)));
                    if (saved != null) vm.Actions.Add(new ActionVM("\uE777", "Restore wheel setup", "Puts your saved control settings back (with the game closed).", () => RestoreWheel(vm)));
                }
            }
            if (g.Wheel == null && g.Controls != null && installed)
            {
                var saved = Wheels.SavedAt(g);
                vm.Actions.Add(new ActionVM("", "Save controls",
                    saved == null ? $"Keeps a copy of your {g.Name} bindings, for when a patch or a device change loses them." : $"Saved {saved:d MMM, HH:mm}. Saving again replaces it.",
                    () => SaveWheel(vm)));
                if (saved != null) vm.Actions.Add(new ActionVM("", "Restore controls", "Puts your saved bindings back (with the game closed).", () => RestoreWheel(vm)));
            }
            if (g.Id.StartsWith("msfs-") && installed)
                vm.Actions.Add(new ActionVM("", "Save multi-window layout",
                    IssueFixes.HasSavedLayout(g) ? "Saved: Preflight puts it back before every start. Saving again replaces it." : "Keeps your side-window layout and puts it back before every start.",
                    () => RunIssueFix(vm, "msfs-save-windows")));
            vm.Actions.Add(new ActionVM("\uE897", "Setup guide", "Step-by-step camera, PS Eye and game controls setup.", () => SetupGuideWindow.Show(this, g)));
            if (CraneProfiles.Offered(g.Id))
                vm.Actions.Add(new ActionVM("\uE713", "Joystick crane controls…", "Choose one controller, crane keys and an arm/pause button.", () => ConfigureCrane(vm)));
            vm.Actions.Add(new ActionVM("\uE713", "Controller profiles…", "Optional per-game profiles for your wheel, HOTAS and other controls.", () => DeviceProfilesWindow.Show(this, g)));
            if (g.Id == "assetto-corsa")
                vm.Actions.Add(new ActionVM("\uE713", "Launcher…", "Optionally open Content Manager instead of the standard Assetto Corsa launcher.", () => AssettoLauncherWindow.Show(this)));
            if (ForceGain.Offered(g))
                vm.Actions.Add(new ActionVM("\uE9D9", "Force feedback…", "Measure the game's force signal, then optionally increase it where there is headroom.", () => ForceGainWindow.Show(this, g)));
            if (RudderMix.Offered(g))
                vm.Actions.Add(new ActionVM("\uE709", "Pedals + stick…", "Optional analogue rudder mixer, live preview and fine control.", () => ConfigureRudder(vm)));
            if (g.HeadTracking)
            {
                if (f.OtInstalled)
                {
                    vm.Actions.Add(new ActionVM("\uE8B8", "OpenTrack", "Open OpenTrack.", ShowOpenTrack, primary: true));
                    vm.Actions.Add(new ActionVM("\uE8B7", "OpenTrack profiles", OpenTrack.ProfileDir, () => Shell.Open(OpenTrack.ProfileDir)));
                }
                else vm.Actions.Add(new ActionVM("\uE896", "Install OpenTrack", "Free head tracking with a webcam. Windows asks for permission once.", InstallOpenTrack, primary: true));
            }
            if (g.Id == "spacebourne-2" && f.HidInstalled)
            {
                vm.Actions.Add(new ActionVM("\uE7FC", "Hide sticks from games", "HidHide: the game stops seeing your flight controls; the bridge still does.", HidHideSticks));
                vm.Actions.Add(new ActionVM("\uE7B3", "Show all controllers", "Turns HidHide's hiding off.", HidShowAll));
            }
            if (Settings.Current.GamePath(g.Id) != null)
                vm.Actions.Add(new ActionVM("\uE894", "Forget chosen folder", "Go back to finding the game automatically.", () => ForgetGamePath(vm)));
            else if (installed)
                vm.Actions.Add(new ActionVM("\uE8E5", "Change game folder…", "Use a different install of this game.", () => Locate(vm)));
            if (g.StoreUrl != null && installed)
                vm.Actions.Add(new ActionVM("\uE719", "Store page", g.StoreUrl, () => { if (g.SteamAppId > 0) Steam.Store(g.SteamAppId); else Shell.Open(g.StoreUrl); }));
        }

        // ================= artwork =================

        /// <summary>Artwork, first found wins: a picture you chose, the game's own files (games outside Steam), Steam's library art.</summary>
        private async Task LoadArtAsync(GameVM vm)
        {
            bool gray = vm.NotInstalled;
            vm.ArtGray = gray;
            var g = vm.Def;
            int id = g.ArtId;
            var dir = vm.InstallDir;

            string coverFile = Settings.Pick(Settings.Current.CoverArt, g.Id), heroFile = Settings.Pick(Settings.Current.HeroArt, g.Id);
            bool localCover = false;
            if (coverFile == null && dir != null && g.LocalCover != null) { coverFile = await Task.Run(() => Safe(() => g.LocalCover(dir))); localCover = coverFile != null; }
            if (heroFile == null && dir != null && g.LocalHero != null) heroFile = await Task.Run(() => Safe(() => g.LocalHero(dir)));

            vm.CapsuleViewbox = localCover && g.CoverViewbox != null ? g.CoverViewbox : "0,0,1,1";
            var capsule = coverFile != null ? await LoadFileAsync(coverFile, 600, gray) : id > 0 ? await ArtAsync(id, "library_600x900.jpg", 300, gray) : null;
            if (vm.ArtGray != gray) return;
            vm.Capsule = capsule;
            var hero = heroFile != null ? await LoadFileAsync(heroFile, 1700, gray) : id > 0 ? await ArtAsync(id, "library_hero.jpg", 1700, gray) : null;
            if (vm.ArtGray != gray) return;
            vm.Hero = hero;
            if (vm.Logo == null && id > 0) vm.Logo = await ArtAsync(id, "logo.png", 820, false);
        }

        private static string Safe(Func<string> f) { try { return f(); } catch (Exception ex) { Log.Warn("Artwork: " + ex.Message); return null; } }

        private static async Task<ImageSource> LoadFileAsync(string path, int width, bool gray)
        {
            try { return await Task.Run(() => GameVM.Load(path, width, gray)); }
            catch (Exception ex) { Log.Warn($"Artwork {path}: {ex.Message}"); return null; }
        }

        private void PickArt(GameVM vm, bool cover)
        {
            var dlg = new OpenFileDialog
            {
                Title = cover ? $"Cover picture for {vm.Def.Name} (tall works best)" : $"Background picture for {vm.Def.Name} (wide works best)",
                Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All files|*.*",
            };
            if (dlg.ShowDialog(this) != true) return;
            var store = Path.Combine(Paths.Root, "artwork");
            Directory.CreateDirectory(store);
            var copy = Path.Combine(store, $"{vm.Def.Id}-{(cover ? "cover" : "hero")}{Path.GetExtension(dlg.FileName)}");
            try { File.Copy(dlg.FileName, copy, true); }
            catch (Exception ex) { Info("Could not use that picture", ex.Message, DialogKind.Error); return; }
            (cover ? Settings.Current.CoverArt : Settings.Current.HeroArt)[vm.Def.Id] = copy;
            Settings.Current.Save();
            vm.Capsule = vm.Hero = null;
            _ = LoadArtAsync(vm);
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        private void ResetArt(GameVM vm)
        {
            Settings.Current.CoverArt.Remove(vm.Def.Id);
            Settings.Current.HeroArt.Remove(vm.Def.Id);
            Settings.Current.Save();
            vm.Capsule = vm.Hero = null;
            _ = LoadArtAsync(vm);
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        private static async Task<ImageSource> ArtAsync(int app, string kind, int width, bool gray)
        {
            try
            {
                var path = await Task.Run(() => Steam.Art(app, kind));
                if (path == null) path = await Steam.FetchArt(app, kind);
                return path == null ? null : await Task.Run(() => GameVM.Load(path, width, gray));
            }
            catch (Exception ex) { Log.Warn($"Artwork {app}/{kind}: {ex.Message}"); return null; }
        }

        // ================= running things =================

        private async void RunMode(GameVM vm, ModeDef m)
        {
            if (_busy) { Info("Preflight is still busy", "Wait for the last task to finish, or press Stop."); return; }
            var g = vm.Def;
            // Leftovers from an earlier session are tidied by the session itself, so there is no question about them here.
            if (m.NeedsWideRow && m.Experimental && !Settings.Current.ExperimentalOk.Contains(g.Id))
            {
                bool open = Session.Adopts(m, g.IsRunning());
                var steps = new List<string> { "Switch the side monitors to the main screen's height, if needed" };
                if (g.Wide != null && !open) steps.Add($"Back up {g.Wide.Describe} and write the wide window size");
                steps.Add(open ? "Spread the open game's window over the three screens" : "Start the game and spread its window over the three screens");
                var r = Dialog.Ask(this, $"{m.Label} is experimental for {g.Name}",
                    "Everything goes back when the game closes, or when you press Stop. Preflight will:",
                    "Start", "Cancel", DialogKind.Question, remember: "Don't ask again for this game", list: steps);
                if (r == DialogResultKind.Cancel) return;
                if (r == DialogResultKind.YesRemember) { Settings.Current.ExperimentalOk.Add(g.Id); Settings.Current.Save(); }
            }
            if (m.NeedsWideRow && g.Wide != null && !Session.Adopts(m, g.IsRunning()) && !Settings.Current.FirstStepOk.Contains(g.Id))
            {
                // Said here, before the game is in front: once it is, Preflight's status line is out of sight.
                string step = null;
                try { var plan = Displays.PlanRow(Displays.Snapshot(), new SpanOptions { RequiredMonitors = m.RequiredMonitors }); if (plan.Ok) step = g.Wide.FirstStep(plan.Target); }
                catch (Exception ex) { Log.Warn("First step: " + ex.Message); }
                if (step != null)
                {
                    var r = Dialog.Ask(this, $"One setting to pick in {g.Name}", step, "Start", "Cancel", DialogKind.Info,
                        remember: "Don't show this again for this game");
                    if (r == DialogResultKind.Cancel) return;
                    if (r == DialogResultKind.YesRemember) { Settings.Current.FirstStepOk.Add(g.Id); Settings.Current.Save(); }
                }
            }
            Settings.Current.LastGame = g.Id; Settings.Current.Save();
            bool minimize = m.NeedsWideRow && Settings.Current.MinimizeWhilePlaying;
            string title = m.Kind == ModeKind.Play ? $"Starting {g.Name}" : $"{g.Name}  ·  {m.Label}";
            bool refit = m.Kind == ModeKind.HubTriple;
            if (refit) StartRefit();
            await RunBusy(title, m.Glyph, async (say, ct) =>
            {
                var s = new Session();
                s.Status += say;
                await s.Run(g, m, ct).ConfigureAwait(false);
            }, minimize, autoHide: m.Kind == ModeKind.Play || m.Kind == ModeKind.Bridge, launch: m.Kind == ModeKind.Bridge ? null : vm);
            if (refit) StopRefit();
        }

        // ================= fit the game to the screens again =================

        private const int RefitHotkeyId = 0x5046;
        private bool _refitHotkey;

        /// <summary>While a triple session runs: the "Fit to the screens again" button, and Ctrl+Alt+F for the same from inside the game.</summary>
        private void StartRefit()
        {
            RefitButton.Visibility = Visibility.Visible;
            var hwnd = new WindowInteropHelper(this).Handle;
            _refitHotkey = hwnd != IntPtr.Zero && Native.RegisterHotKey(hwnd, RefitHotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x46);
            if (!_refitHotkey) Log.Warn("Ctrl+Alt+F is taken by another program: use the \"Fit to the screens again\" button in Preflight instead.");
        }

        private void StopRefit()
        {
            RefitButton.Visibility = Visibility.Collapsed;
            if (_refitHotkey) Native.UnregisterHotKey(new WindowInteropHelper(this).Handle, RefitHotkeyId);
            _refitHotkey = false;
        }

        private void Refit_Click(object sender, RoutedEventArgs e) => RequestRefit();

        private void RequestRefit()
        {
            if (!WindowSpan.Watching) { AddLine("Fit again: the game window is not up yet, or Preflight is still placing it."); return; }
            WindowSpan.RefitRequested.Set();
        }

        private void RunTool(ToolDef t, string args, string label) =>
            _ = RunBusy($"{t.Name}  ·  {label}", "\uE9D9", async (say, ct) =>
            {
                if (Tools.EntryPath(t) == null) await Tools.Install(t, say, ct).ConfigureAwait(false);
                int code = Tools.Run(t, args, l => { Log.Write("TOOL", l); say(l); }, ct);
                if (code != 0) throw new InvalidOperationException($"{t.Name} finished with code {code}. The lines above say why.");
            });

        private void InstallTool(ToolDef t) =>
            _ = RunBusy($"Installing {t.Name}", "\uE896", async (say, ct) => { Tools.Forget(); await Tools.Install(t, say, ct).ConfigureAwait(false); }, autoHide: true);

        private async void InstallOpenTrack()
        {
            if (await RunBusy("Installing OpenTrack", "\uE8B8", (say, ct) => OpenTrack.Install(say, ct)))
                foreach (var vm in _games) vm.RefreshOpenTrack();
        }

        private void InstallHidHide() => _ = RunBusy("Installing HidHide", "\uE7FC", (say, ct) => HidHide.Install(say, ct));

        /// <summary>
        /// Runs one job with the bottom panel: live log, Stop button, clear result.
        /// Returns true when it finished without error.
        /// </summary>
        private async Task<bool> RunBusy(string title, string glyph, Func<Action<string>, CancellationToken, Task> work, bool minimize = false, bool autoHide = false, GameVM launch = null)
        {
            if (_busy) { Info("Preflight is still busy", "Wait for the last task to finish, or press Stop."); return false; }
            _busy = true;
            RemoveBanner("recovery");
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _lines.Clear();
            SessionPanel.Visibility = Visibility.Visible;
            SessionBusy.Visibility = Visibility.Visible;
            RunBar(SessionBusyMove, -180, 1500, 1800);
            CancelButton.Visibility = Visibility.Visible; CancelButton.IsEnabled = true;
            CloseSessionButton.Visibility = Visibility.Collapsed;
            SetSessionLook(glyph, "Accent", "AccentSoft");
            SessionTitle.Text = title;
            SessionStatus.Text = "Working…";

            Action<string> say = t => Dispatcher.BeginInvoke(new Action(() => { SessionStatus.Text = t; AddLine(t); if (launch != null) LaunchSay(t); }));
            bool deferMinimize = launch != null && minimize;
            if (launch != null) ShowLaunch(launch, deferMinimize);
            Action<string, string> logLine = (level, text) =>
            {
                if (level == "WARN" || level == "ERROR") Dispatcher.BeginInvoke(new Action(() => AddLine((level == "WARN" ? "! " : "× ") + text)));
            };
            Log.Line += logLine;
            if (minimize && !deferMinimize) { _minimizedByUs = true; WindowState = WindowState.Minimized; }

            bool ok = false;
            string result; string look;
            try
            {
                await Task.Run(() => work(say, ct));
                ok = true; look = "Good";
                result = _lines.Count > 0 ? _lines.Last().Substring(Math.Min(10, _lines.Last().Length)) : "Done.";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { look = "Muted"; result = "Stopped. Everything Preflight changed was put back."; }
            catch (SessionCancelledException ex) { look = "Muted"; result = ex.Message + " Everything was put back."; }
            catch (TaskCanceledException) { look = "Bad"; result = "A download timed out. Check the connection and try again."; }
            catch (OperationCanceledException ex) { look = "Muted"; result = ex.Message; }
            catch (Exception ex) { look = "Bad"; result = Friendly(ex); Log.Error($"{title}: {ex}"); }
            finally { Log.Line -= logLine; }

            _busy = false;
            if (launch != null) LaunchFinished(ok, look, result);
            StopBar(SessionBusyMove);
            SessionBusy.Visibility = Visibility.Collapsed;
            CancelButton.Visibility = Visibility.Collapsed;
            CloseSessionButton.Visibility = Visibility.Visible;
            SetSessionLook(ok ? "\uE73E" : look == "Bad" ? "\uE783" : "\uE71A", look, look == "Muted" ? "Surface2" : look + "Soft");
            SessionStatus.Text = result;
            if (!ok) AddLine(result);
            if (_minimizedByUs && WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; Activate(); }
            _minimizedByUs = false;

            if (_closeWhenDone) { Close(); return ok; }
            await RefreshAsync();
            if (ok && autoHide)
            {
                var stamp = _lines.Count;
                await Task.Delay(TimeSpan.FromSeconds(8));
                if (!_busy && _lines.Count == stamp) SessionPanel.Visibility = Visibility.Collapsed;
            }
            return ok;
        }

        /// <summary>
        /// Slides a progress bar until <see cref="StopBar"/>. Hiding the bar is not enough: WPF goes on drawing an endless
        /// animation under a collapsed panel (half a CPU core until Preflight closed). 30 steps a second look the same here
        /// and cost a fraction of a fast monitor's own rate.
        /// </summary>
        internal static void RunBar(System.Windows.Media.TranslateTransform bar, double from, double to, double ms)
        {
            var slide = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever };
            System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(slide, 30);
            bar.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, slide);
        }

        internal static void StopBar(System.Windows.Media.TranslateTransform bar) => bar.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);

        private void SetSessionLook(string glyph, string colorKey, string softKey)
        {
            SessionGlyph.Text = glyph;
            SessionGlyph.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, colorKey);
            SessionGlyphBg.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, softKey);
        }

        private void AddLine(string text)
        {
            _lines.Add(DateTime.Now.ToString("HH:mm:ss  ") + text);
            while (_lines.Count > 400) _lines.RemoveAt(0);
            SessionScroll.ScrollToEnd();
        }

        private static string Friendly(Exception ex)
        {
            if (ex is AggregateException ae && ae.InnerException != null) ex = ae.InnerException;
            if (ex is HttpRequestException || ex is System.Net.WebException) return "Could not reach GitHub or Steam. Check the internet connection and try again.";
            if (ex is UnauthorizedAccessException) return "Windows refused access: " + ex.Message;
            return ex.Message;
        }

        /// <summary>Puts back monitors and game settings left over from a session that did not finish.</summary>
        private async Task<bool> RecoverAsync(bool askIfRunning = true)
        {
            var (msg, running) = await Task.Run(() => { var t = Session.RecoveryMessage(out var r); return (t, r); });
            if (msg == null) return await ScreensHomeAsync(quietIfNormal: false);
            if (running && askIfRunning &&
                !Ask("The game is still open", msg + "\n\nPut everything back anyway? Its window may jump.", "Put back", "Not now", DialogKind.Warning))
                return false;
            return await RunBusy("Putting everything back", "\uE777", (say, ct) => Task.Run(() =>
            {
                Session.Recover();
                say("Monitors and game settings are back to normal.");
            }), autoHide: true);
        }

        // ================= head tracking & controllers =================

        private async void OnStickKeysToggled(GameVM vm, bool on)
        {
            if (!on) await StopCraneReaderAsync(vm.Def.Id);
            else if (CraneProfiles.Offered(vm.Def.Id) && CraneProfiles.Validate(Json.ReadFile<StickProfile>(StickKeys.FileFor(vm.Def.Id))) != null)
            {
                if (!await StopCraneReaderAsync(vm.Def.Id)) return;
                if (!CraneSetupWindow.Show(this, vm.Def)) { vm.StickKeysOn = false; return; }
            }
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
            if (on && vm.StickKeysOn && vm.Def.IsRunning()) StickKeys.Start(vm.Def, s => Log.Info(s));
        }

        private bool _configuringCrane;
        private async Task<bool> StopCraneReaderAsync(string game)
        {
            var stopped = StickKeys.Stop(game);
            if (await Task.WhenAny(stopped, Task.Delay(3000)) != stopped)
            {
                Log.Warn("Crane setup: controller reader did not stop in 3 seconds; no replacement reader started.");
                Info("Joystick reader is not responding", "Close the game, then restart Preflight before configuring the joystick. Your saved map is unchanged. No second input sender was started.", DialogKind.Warning);
                return false;
            }
            await stopped;
            return true;
        }

        private async void ConfigureCrane(GameVM vm)
        {
            if (_configuringCrane) return;
            _configuringCrane = true;
            try
            {
                if (!await StopCraneReaderAsync(vm.Def.Id)) return;
                bool saved = CraneSetupWindow.Show(this, vm.Def);
                // Closing setup must not turn off a previously enabled mapper.
                // Load the newly saved map, or resume the unchanged one after Cancel.
                if (vm.StickKeysOn && vm.Def.IsRunning())
                {
                    StickKeys.Start(vm.Def, s => Log.Info(s));
                    Log.Info(saved ? "Crane map saved and reader restarted for the running game; press the arm button in game."
                        : "Crane setup cancelled; previous map resumed for the running game, initially paused.");
                }
                if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
            }
            finally { _configuringCrane = false; }
        }
        private void ConfigureRudder(GameVM vm)
        {
            // A running feeder owns its virtual device. Stop explicitly before reconfiguring.
            RudderSetupWindow.Show(this, vm.Def);
            if (!RudderMix.Profile(vm.Def.Id).Enabled) RudderMix.Stop();
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        private void OnWheelForceToggled(GameVM vm, bool on)
        {
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
            if (!on) WheelForce.Stop();
            else if (vm.Def.IsRunning()) WheelForce.Start(vm.Def, s => Log.Info(s), soon: true);   // switched on mid-game
        }

        private void CycleWheelForce(GameVM vm)
        {
            Settings.Current.WheelForceLevel = WheelForce.NextLevel(Settings.Current.WheelForceLevel);
            Settings.Current.Save();
            if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
            if (vm.Def.IsRunning()) { WheelForce.Stop(); WheelForce.Start(vm.Def, s => Log.Info(s), soon: true); }
        }

        private void OnOpenTrackToggled(GameVM vm, bool on)
        {
            if (!on)
            {
                try { OpenTrack.DisableGameDetection(vm.Def); }
                catch (Exception ex) { Log.Warn("OpenTrack game-detection cleanup: " + ex.Message); }
            }
            if (!on && SnowHeadTracking.Offered(vm.Def))
            {
                try { SnowHeadTracking.Disable(vm.Def); }
                catch (Exception ex) { Log.Warn("SnowRunner camera cleanup: " + ex.Message); }
            }
            if (!on && CameraMods.For(vm.Def) != null)
            {
                try { CameraMods.Disable(vm.Def); }
                catch (Exception ex) { Log.Warn("Camera mod cleanup: " + ex.Message); }
            }
            if (on && _facts != null && !_facts.OtInstalled) InstallOpenTrack();
            else if (_facts != null && _facts.Games.TryGetValue(vm.Def.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        private void ShowOpenTrack()
        {
            if (!OpenTrack.Installed) { InstallOpenTrack(); return; }
            var p = Process.GetProcessesByName("opentrack").FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
            if (p != null)
            {
                if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, Native.SW_RESTORE);
                Native.SetForegroundWindow(p.MainWindowHandle);
            }
            else OpenTrack.Start();
            _ = RefreshSoonAsync();
        }

        private async Task RefreshSoonAsync() { await Task.Delay(2500); await RefreshAsync(); }

        private void HidHideSticks()
        {
            var flight = _facts?.Controllers.Where(c => c.Flight).ToList() ?? new List<Controller>();
            if (flight.Count == 0) { Info("No flight controls found", "No joystick, throttle or pedals were found. Plug them in and press Refresh."); return; }
            var bridge = Tools.EntryPath(ToolCatalog.Sb2Hotas);
            if (Dialog.Ask(this, "Hide these from games?", "Games stop seeing them until you choose Show all controllers (the SB2 HOTAS bridge still sees them). Windows asks for permission once.",
                           "Hide them", "Cancel", DialogKind.Question, list: flight.Select(c => c.Name)) == DialogResultKind.Cancel) return;
            _ = RunBusy("HidHide", "\uE7FC", (say, ct) => Task.Run(() =>
            {
                if (!HidHide.Hide(flight, bridge == null ? new string[0] : new[] { bridge })) throw new InvalidOperationException("HidHide did not confirm the change.");
                say("Flight controls are hidden from games. The bridge still sees them.");
            }), autoHide: true);
        }

        private void HidShowAll() =>
            _ = RunBusy("HidHide", "\uE7B3", (say, ct) => Task.Run(() =>
            {
                if (!HidHide.ShowAll()) throw new InvalidOperationException("HidHide did not confirm the change.");
                say("Every controller is visible to games again.");
            }), autoHide: true);

        private static void OpenNvidiaPanel()
        {
            var exe = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files", "NVIDIA Corporation", "Control Panel Client", "nvcplui.exe");
            if (File.Exists(exe)) { Shell.Open(exe); return; }
            try { Process.Start("explorer.exe", @"shell:AppsFolder\NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel"); }
            catch (Exception ex) { Log.Warn("Could not open the NVIDIA Control Panel: " + ex.Message); }
        }

        // ================= known issues =================

        private readonly HashSet<string> _allIssues = new HashSet<string>();   // games whose full issue list is open

        private IssueContext IssueContextFor(GameDef g, Facts f) => new IssueContext
        {
            Devices = f?.Devices ?? new List<Device>(),
            Wheels = f != null ? Wheels.Connected(f.Controllers) : new List<Wheel>(),
            HeadTracking = g.HeadTracking && Settings.Current.StartsOpenTrack(g),
            OpenTrackInstalled = f?.OtInstalled ?? false,
            HyperX = f?.HyperX ?? new HyperXStatus(),
        };

        private void ApplyHyperXWarning(Facts f)
        {
            var status = f.HyperX ?? new HyperXStatus();
            bool show = status.Relevant && f.Games.TryGetValue("snowrunner", out var game) && game.Dir != null;
            var key = "hyperx-snowrunner-" + status.Level;
            foreach (var level in new[] { 1, 2, 3 }) if (!show || key != "hyperx-snowrunner-" + level) RemoveBanner("hyperx-snowrunner-" + level);
            if (!show) return;
            SetBanner(new BannerVM
            {
                Key = key, Glyph = "\uE7BA", Text = "SnowRunner: " + status.Notice,
                Color = status.CloudIIIConnected ? Palette.Warn : Palette.Info,
                Soft = Palette.Res(status.CloudIIIConnected ? "WarnSoft" : "InfoSoft"),
                ForeverKey = KnownIssues.All.First(i => i.Title == HyperXHid.IssueTitle).Key,
                ActionLabel = "Known issue", Action = new Command(() =>
                {
                    var vm = _games.FirstOrDefault(g => g.Def.Id == "snowrunner");
                    if (vm != null) ShowIssue(vm, KnownIssues.All.First(i => i.Title == HyperXHid.IssueTitle), IssueContextFor(vm.Def, f));
                })
            });
        }

        private void BuildIssues(GameVM vm, Facts f)
        {
            var g = vm.Def;
            vm.Issues.Clear();
            var ctx = IssueContextFor(g, f);
            var listed = KnownIssues.For(g, ctx);
            var byYou = listed.Where(i => Settings.Current.IsHidden(i.Key)).ToList();      // the player said "don't show again"
            var issues = listed.Where(i => !Settings.Current.IsHidden(i.Key)).ToList();
            if (listed.Count == 0) { vm.IssuesNote = null; return; }

            bool all = _allIssues.Contains(g.Id);
            var relevant = issues.Where(i => KnownIssues.Relevant(i, ctx)).ToList();
            bool noneForYou = relevant.Count == 0;
            // Nothing matches what's connected: still show the first few, so the list is never just "N more".
            var shown = all ? issues : noneForYou ? issues.Where(i => i.Fix != IssueFix.Updated).Take(4).ToList() : relevant;
            foreach (var i in shown) vm.Issues.Add(IssueRow(vm, i, ctx));

            int hidden = issues.Count - shown.Count;
            if (hidden > 0)
                vm.Issues.Add(new CheckVM { Glyph = "", Text = $"{hidden} more", Color = Palette.Muted, Soft = Palette.Res("Surface2"),
                                            Detail = noneForYou ? "None of these affect what's connected right now; they're here for when you plug in a wheel or stick."
                                                                : "For controllers you don't have connected, or already fixed by updates." }
                              .With("Show all", () => { _allIssues.Add(g.Id); BuildIssues(vm, _facts); }).Clickable());
            else if (all && issues.Any(i => !KnownIssues.Relevant(i, ctx)))
                vm.Issues.Add(new CheckVM { Glyph = "", Text = "Show only what matters for your setup", Color = Palette.Muted, Soft = Palette.Res("Surface2") }
                              .With("Show fewer", () => { _allIssues.Remove(g.Id); BuildIssues(vm, _facts); }).Clickable());

            if (byYou.Count > 0)
                vm.Issues.Add(new CheckVM { Glyph = "", Text = byYou.Count == 1 ? "1 issue you chose not to see" : $"{byYou.Count} issues you chose not to see",
                                            Color = Palette.Muted, Soft = Palette.Res("Surface2"), Detail = string.Join("  ·  ", byYou.Select(x => x.Title)) }
                              .With("Show again", () => ShowNoticesAgain(byYou.Select(x => x.Key))).Clickable());

            int fixes = issues.Count(i => i.Fix == IssueFix.Fixes), helps = issues.Count(i => i.Fix == IssueFix.Partial);
            vm.IssuesNote = $"{issues.Count} known" + (fixes > 0 ? $"  ·  Preflight fixes {fixes}" : "") + (helps > 0 ? $"  ·  helps with {helps}" : "")
                         + (byYou.Count > 0 ? $"  ·  {byYou.Count} hidden" : "");
        }

        private CheckVM IssueRow(GameVM vm, KnownIssue i, IssueContext ctx)
        {
            string glyph, key;
            switch (i.Fix)
            {
                case IssueFix.Fixes: glyph = ""; key = "Good"; break;      // tick
                case IssueFix.Partial: glyph = ""; key = "Warn"; break;    // amber tick: part of it
                case IssueFix.Steps: glyph = ""; key = "Info"; break;      // list of steps
                case IssueFix.NoFix: glyph = ""; key = "Bad"; break;       // cross
                default: glyph = ""; key = "Info"; break;                  // fixed by an update
            }
            bool hits = i.Affects != null && i.Affects(ctx);
            var what = hits ? i.AffectsWhat?.Invoke(ctx) : null;
            var detail = i.Verdict + ". "
                       + (!string.IsNullOrEmpty(what) ? $"Affects your {what}. " : hits ? "Affects your setup. " : "")
                       + (i.State ?? "");
            var row = new CheckVM { Glyph = glyph, Text = i.Title, Detail = detail.Trim(), Color = Palette.Res(key), Soft = Palette.Res(key + "Soft") };
            // The row opens the details; a fix runs only from its own button (or from inside the details).
            row.With(i.FixKey != null && i.Fix == IssueFix.Fixes ? i.FixLabel : "Details", () => ShowIssue(vm, i, ctx));
            if (i.FixKey == null || i.Fix != IssueFix.Fixes) row.Clickable();
            return row;
        }

        private void ShowIssue(GameVM vm, KnownIssue i, IssueContext ctx)
        {
            var g = vm.Def;
            var body = i.Verdict + "." + (i.Preflight != null ? " " + i.Preflight : "")
                     + (i.Who != null ? "\n\nWho: " + i.Who + "." : "")
                     + (i.State != null ? "\nStatus: " + i.State : "");
            var kind = i.Fix == IssueFix.Fixes || i.Fix == IssueFix.Updated ? DialogKind.Success
                     : i.Fix == IssueFix.NoFix ? DialogKind.Warning : DialogKind.Info;
            bool canFix = i.FixKey != null;
            var r = Dialog.Ask(this, i.Title, body, canFix ? i.FixLabel : "Close", canFix ? "Close" : null, kind, list: i.Steps, links: i.Links,
                               third: Settings.Current.IsHidden(i.Key) ? null : "Don't show again");
            if (r == DialogResultKind.Third) { HideNotice(i.Key); return; }
            if (canFix && r == DialogResultKind.Yes) RunIssueFix(vm, i.FixKey);
        }

        private void RunIssueFix(GameVM vm, string key)
        {
            var g = vm.Def;
            switch (key)
            {
                case "save-wheel":
                    if (!vm.Installed) { Info($"{g.Name} is not installed", "Install it and set your wheel up first."); return; }
                    SaveWheel(vm); return;
                case "wheel-setup":
                {
                    var w = _facts == null ? null : Wheels.Connected(_facts.Controllers).FirstOrDefault(x => x.IsBase);
                    if (w == null || g.Wheel == null) { Info("Connect the wheel first", "Preflight notices it as soon as it is plugged in."); return; }
                    ShowWheelSteps(g, w, g.Wheel.Fit(w), vm.Installed ? g.Wheel.Preset?.Invoke(w) : null);
                    return;
                }
                case "hide-sticks":
                    if (_facts == null || !_facts.HidInstalled)
                    {
                        if (Ask("HidHide is not installed", "HidHide is a free driver that hides chosen controllers from games. Install it now? Windows asks for permission once.", "Install", "Not now"))
                            InstallHidHide();
                        return;
                    }
                    HidHideSticks(); return;
            }
            if (g.IsRunning()) { Info($"Close {g.Name} first", "It rewrites these files while it runs, so the fix would be lost."); return; }
            try
            {
                var msg = IssueFixes.Run(key, g);
                Dialog.Info(this, "Done", msg, DialogKind.Success);
            }
            catch (Exception ex) { Info("Could not fix it", ex.Message, DialogKind.Warning); }
            if (_facts != null && _facts.Games.TryGetValue(g.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        // ================= steering wheels =================

        private static string Short(Wheel w) => w.Model == null ? "the wheel" : w.Brand == WheelBrand.Other ? w.Model : $"{(w.Brand == WheelBrand.Moza ? "MOZA" : w.Brand.ToString())} {w.Model}";

        private void ShowWheelSteps(GameDef g, Wheel w, WheelFit fit, string preset)
        {
            var steps = fit.Steps.Concat(g.Wheel.Problems).ToList();
            if (preset == null)
            {
                Dialog.Info(this, $"{w.Name} in {g.Name}", fit.Status, fit.Official ? DialogKind.Success : DialogKind.Info, steps);
                return;
            }
            if (g.IsRunning()) { Info($"Close {g.Name} first", "It rewrites its settings when it exits, so Preflight's change would be lost."); return; }
            try
            {
                if (Wheels.SavedAt(g) == null) { try { Wheels.Save(g); } catch (Exception ex) { Log.Warn("Wheel backup: " + ex.Message); } }
                g.Wheel.ApplyPreset(preset);
            }
            catch (Exception ex) { Info("Could not change the wheel preset", ex.Message, DialogKind.Error); return; }
            Dialog.Info(this, $"{Short(w)} is set up for {g.Name}",
                $"Preflight selected the {preset} preset and kept a copy of your previous settings. {fit.Status} Finish these in the game:",
                DialogKind.Success, steps);
            if (_facts != null && _facts.Games.TryGetValue(g.Id, out var gf)) BuildGame(_games.First(v => v.Def.Id == g.Id), gf, _facts);
        }

        private void SaveWheel(GameVM vm)
        {
            var g = vm.Def;
            try
            {
                int n = Wheels.Save(g);
                if (g.Wheel != null) Info("Wheel setup saved", $"{n} settings file{(n == 1 ? "" : "s")} copied. If an update resets your wheel, use Restore wheel setup.", DialogKind.Success);
                else Info("Controls saved", $"{n} binding file{(n == 1 ? "" : "s")} copied. If a patch or a device change loses them, use Restore controls.", DialogKind.Success);
            }
            catch (Exception ex) { Info(g.Wheel != null ? "Could not save the wheel setup" : "Could not save the controls", ex.Message, DialogKind.Warning); }
            if (_facts != null && _facts.Games.TryGetValue(g.Id, out var gf)) BuildGame(vm, gf, _facts);
        }

        private void RestoreWheel(GameVM vm)
        {
            var g = vm.Def;
            var what = g.Wheel != null ? "wheel setup" : "controls";
            if (!Ask($"Put back the {what} saved {Wheels.SavedAt(g):d MMM, HH:mm}?", $"{g.Name}'s current control settings are kept as .before-restore files.", "Restore", "Cancel")) return;
            try
            {
                int n = Wheels.Restore(g);
                Info(g.Wheel != null ? "Wheel setup restored" : "Controls restored", $"{n} settings file{(n == 1 ? "" : "s")} put back. Start {g.Name} to play.", DialogKind.Success);
            }
            catch (Exception ex) { Info($"Could not restore the {what}", ex.Message, DialogKind.Warning); }
        }

        // ================= screens =================

        /// <summary>The controllers chip: the apps that came with the wheel, pedals, stick or throttle, the ones for what is plugged in first.</summary>
        private async void Controllers_Click(object sender, RoutedEventArgs e)
        {
            var connected = _facts?.Devices ?? new List<Device>();
            var found = await Task.Run(() =>
            {
                try { return DeviceApps.Installed().Select(a => new { App = a, For = a.For(connected), a.Running }).ToList(); }
                catch (Exception ex) { Log.Warn("Controller apps: " + ex.Message); return null; }
            });

            var menu = ControllersMenu;
            menu.Items.Clear();
            menu.Items.Add(MenuHeader("Controller apps"));
            if (found == null || found.Count == 0)
            {
                var none = Item("", "No controller apps found", "Preflight looks for Pit House, G HUB, X56, TARGET, VKB, VIRPIL, WinWing, SimHub and more", () => { });
                none.IsEnabled = false;
                menu.Items.Add(none);
            }
            else
                foreach (var x in found.OrderBy(x => x.For.Count > 0 ? 0 : x.Running ? 1 : 2))
                {
                    var a = x.App;
                    var forWhat = string.Join(", ", x.For.Select(d => d.Name).Distinct());
                    var note = (x.Running ? "Running · " : "") + (forWhat.Length > 0 ? "For your " + forWhat : a.What);
                    var mi = Item("", a.Name, note, () => OpenDeviceApp(a), a.Exe);
                    mi.ToolTip = a.What + "\n" + (a.Exe ?? a.Launch);
                    menu.Items.Add(mi);
                }
            menu.Items.Add(new System.Windows.Controls.Separator());
            menu.Items.Add(Item("", "Game controllers", "Windows' own test page for axes and buttons", Wheels.OpenGameControllers));

            menu.PlacementTarget = HidChip;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void OpenDeviceApp(DeviceApp a)
        {
            try { DeviceApps.Open(a); }
            catch (Exception ex) { Info($"{a.Name} did not open", ex.Message, DialogKind.Error); }
        }

        private async void Screens_Click(object sender, RoutedEventArgs e)
        {
            var info = await Task.Run(() =>
            {
                string pending = null, what = null; bool differs = false;
                try { pending = Session.RecoveryMessage(out _); } catch (Exception ex) { Log.Warn("Recovery check: " + ex.Message); }
                try { differs = ScreenHome.Differs(out what); } catch (Exception ex) { Log.Warn("Layout check: " + ex.Message); }
                bool dm = DisplayMagician.Installed;
                return new
                {
                    Pending = pending, Differs = differs, What = what, Saved = ScreenHome.Saved, SavedAt = ScreenHome.SavedAt, Dm = dm,
                    Profiles = dm ? DisplayMagician.Profiles() : new List<DisplayMagician.Item>(),
                    Shortcuts = dm ? DisplayMagician.Shortcuts() : new List<DisplayMagician.Item>(),
                    Nvidia = File.Exists(Path.Combine(Environment.SystemDirectory, "nvapi64.dll")),
                };
            });

            var menu = ScreensMenu;
            menu.Items.Clear();
            string backNote = info.Pending != null ? "A game session left them changed"
                            : info.Differs ? (info.What ?? "").Split('\n')[0]
                            : info.Saved ? "They already match your normal layout" : "Save your normal layout first";
            menu.Items.Add(Item("\uE7A7", "Put my screens back as before", backNote, async () => await RestoreScreensAsync()));
            var save = Item("\uE74E", "Save this layout as my normal one",
                            info.Saved ? $"Saved {info.SavedAt:d MMM, HH:mm}" : "Preflight returns to it after games", SaveHome);
            if (info.Pending != null) { save.IsEnabled = false; System.Windows.Controls.ToolTipService.SetShowOnDisabled(save, true); save.ToolTip = "Put the screens back first: they are in a game layout now."; }
            menu.Items.Add(save);

            if (info.Dm)
            {
                menu.Items.Add(new System.Windows.Controls.Separator());
                if (info.Profiles.Count > 0)
                {
                    menu.Items.Add(MenuHeader("DisplayMagician profiles"));
                    foreach (var p in info.Profiles) { var pp = p; menu.Items.Add(Item("\uE7F4", p.Name, null, () => RunDisplayMagician(() => DisplayMagician.ApplyProfile(pp)), p.Icon)); }
                }
                if (info.Shortcuts.Count > 0)
                {
                    menu.Items.Add(MenuHeader("DisplayMagician shortcuts"));
                    foreach (var s in info.Shortcuts) { var ss = s; menu.Items.Add(Item("\uE768", s.Name, null, () => RunDisplayMagician(() => DisplayMagician.RunShortcut(ss)))); }
                }
                menu.Items.Add(Item("\uE8A7", "Open DisplayMagician", null, () => RunDisplayMagician(DisplayMagician.Open)));
            }
            menu.Items.Add(new System.Windows.Controls.Separator());
            if (info.Nvidia) menu.Items.Add(Item("\uE713", "NVIDIA Control Panel", "Surround, DSR, resolution", OpenNvidiaPanel));
            menu.Items.Add(Item("\uE7F8", "Windows display settings", null, () => Shell.Open("ms-settings:display")));

            menu.PlacementTarget = MonitorsChip;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        /// <summary>A program's own icon for a menu (null when Windows has none for it).</summary>
        private static System.Windows.Media.ImageSource ExeIcon(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return null;
                var info = new Native.SHFILEINFO();
                if (Native.SHGetFileInfo(exe, 0, ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf(info), Native.SHGFI_ICON | Native.SHGFI_LARGEICON) == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
                try
                {
                    var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
                finally { Native.DestroyIcon(info.hIcon); }
            }
            catch { return null; }
        }

        private static System.Windows.Controls.MenuItem Item(string glyph, string title, string note, Action click, string image = null)
        {
            var head = new System.Windows.Controls.StackPanel();
            var row = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            var exeIcon = image != null && image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ExeIcon(image) : null;
            if (exeIcon != null) row.Children.Add(new System.Windows.Controls.Image { Source = exeIcon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0) });
            else if (image != null && !image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit(); bmp.UriSource = new Uri(image); bmp.DecodePixelWidth = 32; bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.EndInit();
                    row.Children.Add(new System.Windows.Controls.Image { Source = bmp, Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0) });
                }
                catch { }
            }
            row.Children.Add(new System.Windows.Controls.TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(row);
            if (!string.IsNullOrEmpty(note))
            {
                var t = new System.Windows.Controls.TextBlock { Text = note, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis };
                t.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Muted");
                head.Children.Add(t);
            }
            var mi = new System.Windows.Controls.MenuItem { Header = head, Tag = row.Children.Count > 1 ? "" : glyph };
            mi.Click += (s, e) => { try { click(); } catch (Exception ex) { Log.Warn(ex.Message); } };
            return mi;
        }

        private static UIElement MenuHeader(string text)
        {
            var t = new System.Windows.Controls.TextBlock { Text = text.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(17, 8, 12, 3), IsHitTestVisible = false };
            t.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Subtle");
            return t;
        }

        private void RunDisplayMagician(Action a)
        {
            try { a(); _ = RefreshSoonAsync(); }
            catch (Exception ex) { Info("DisplayMagician did not start", ex.Message, DialogKind.Error); }
        }

        private async Task RestoreScreensAsync()
        {
            if (_busy) { Info("A game session is running", "Press Stop in the panel below: it puts everything back."); return; }
            await RecoverAsync();
        }

        /// <summary>Returns the screens to the layout saved as normal (used when no game session left anything behind).</summary>
        private async Task<bool> ScreensHomeAsync(bool quietIfNormal)
        {
            var (saved, differs, what) = await Task.Run(() => { var d = ScreenHome.Differs(out var w); return (ScreenHome.Saved, d, w); });
            if (!saved)
            {
                if (Ask("No normal layout saved yet",
                        "Preflight puts your screens back to the layout you save as normal. If your screens look right now, save this one.",
                        "Save this layout", "Not now", DialogKind.Info))
                    SaveHome();
                return true;
            }
            if (!differs)
            {
                if (!quietIfNormal) Info("Your screens are already normal", "Resolution, position and scaling match the layout you saved.", DialogKind.Success);
                await RefreshAsync();
                return true;
            }
            var ok = await RunBusy("Putting your screens back", "\uE7A7", (say, ct) => Task.Run(() => say(ScreenHome.Restore(say))), autoHide: true);
            await RefreshAsync();
            return ok;
        }

        private async void SaveHome()
        {
            try
            {
                var list = await Task.Run(() => { ScreenHome.SaveCurrent(); return ScreenHome.Read().Select(ScreenHome.Describe).ToList(); });
                Dialog.Info(this, "Saved as your normal screens", "Put my screens back as before returns to this:", DialogKind.Success, list);
            }
            catch (Exception ex) { Info("Could not save the layout", ex.Message, DialogKind.Error); }
        }

        private void UpdateThemeButton()
        {
            ThemeButton.Content = App.IsDark ? "\uE706" : "\uE708";
            ThemeButton.ToolTip = App.IsDark ? "Light theme" : "Dark theme";
        }

        // ================= locating =================

        private void Locate(GameVM vm)
        {
            var g = vm.Def;
            var dlg = new OpenFileDialog
            {
                Title = $"Where is {g.Name}? Pick its program (.exe)",
                Filter = "Programs (*.exe)|*.exe", CheckFileExists = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            var dir = Path.GetDirectoryName(dlg.FileName);
            // Walk up out of binary sub-folders (Win64, Bin64, LIVE\Bin64…) to the game's own folder.
            for (int i = 0; i < 3 && dir != null; i++)
            {
                var name = Path.GetFileName(dir);
                if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(win64|win32|bin64|bin|binaries|x64|live|ptu)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    dir = Path.GetDirectoryName(dir);
                else break;
            }
            Settings.Current.GamePaths[g.Id] = dir;
            Settings.Current.Save();
            Tools.Forget();
            _ = RefreshAsync();
        }

        private void ForgetGamePath(GameVM vm)
        {
            Settings.Current.GamePaths.Remove(vm.Def.Id);
            Settings.Current.Save();
            Tools.Forget();
            _ = RefreshAsync();
        }

        private void LocateTool(ToolDef t)
        {
            var dlg = new OpenFileDialog { Title = $"Where is your copy of {t.Name}? Pick {t.Entry}", Filter = $"{t.Entry}|{t.Entry}", CheckFileExists = true };
            if (dlg.ShowDialog(this) != true) return;
            Settings.Current.ToolPaths[t.Id] = Path.GetDirectoryName(dlg.FileName);
            Settings.Current.Save();
            Tools.Forget();
            _ = RefreshAsync();
        }

        // ================= updates =================

        private async Task AutoUpdateCheckAsync()
        {
            if (!Settings.Current.CheckUpdates) return;
            if (DateTime.TryParse(Settings.Current.LastUpdateCheck, out var last) && DateTime.Now - last < TimeSpan.FromHours(20)) return;
            await CheckUpdatesAsync(false);
        }

        /// <summary>Downloads the release's Preflight.exe, checks it, swaps it in and restarts into it.</summary>
        private async Task UpdatePreflightAsync(ReleaseInfo rel)
        {
            var blocker = SelfUpdate.Blocker();
            if (blocker != null) { Info("Not now", blocker); return; }
            var exe = AppInfo.ExePath;
            var from = AppInfo.Version;
            string installed = null;
            bool ok = await RunBusy("Updating Preflight", "", async (say, ct) =>
            {
                try { installed = await SelfUpdate.Install(rel, exe, say, ct).ConfigureAwait(false); }
                catch (UnauthorizedAccessException)
                {
                    throw new InvalidOperationException($"Preflight can't write to its own folder ({Path.GetDirectoryName(exe)}). Download {rel.Tag} from the release page instead.");
                }
                say($"Preflight {installed} is ready. Restarting…");
            }, autoHide: true);
            if (!ok || installed == null) return;
            try
            {
                Process.Start(new ProcessStartInfo(exe, $"--after-update {Process.GetCurrentProcess().Id} \"{from}\"") { UseShellExecute = false });
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                Log.Warn("Restart after update: " + ex.Message);
                Info("Updated", $"Preflight {installed} is installed. Close Preflight and open it again to use it.");
            }
        }

        private async Task CheckUpdatesAsync(bool interactive)
        {
            var found = new List<ToolDef>();
            var errors = new List<string>();
            foreach (var t in ToolCatalog.All.Where(x => !x.SelfUpdating))
            {
                var tag = await Task.Run(() => Tools.InstalledTag(t));
                if (tag == null) continue;
                try
                {
                    var rel = await Tools.Latest(t);
                    _latest[t.Id] = rel.Tag;
                    if (Tools.IsNewer(rel.Tag, tag)) found.Add(t);
                }
                catch (Exception ex) { errors.Add($"{t.Name}: {Friendly(ex)}"); }
            }
            string appNote = null;
            try
            {
                var rel = await Tools.LatestFor(AppInfo.Repo, @"^Preflight.*\.(exe|zip)$");
                if (Tools.IsNewer(rel.Tag, AppInfo.Version))
                {
                    appNote = $"Preflight {rel.Tag} is available (you have {AppInfo.Version}).";
                    bool oneClick = System.Text.RegularExpressions.Regex.IsMatch(rel.AssetName ?? "", SelfUpdate.AssetPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                                    && (rel.Sha256 != null || rel.Sha256Url != null);
                    SetBanner(new BannerVM
                    {
                        Key = "update-app", Glyph = "\uE895", Text = appNote, Color = Palette.Info, Soft = Palette.Res("InfoSoft"),
                        ActionLabel = oneClick ? "Update" : "Download",
                        Action = new Command(() => { if (oneClick) _ = UpdatePreflightAsync(rel); else Shell.Open(rel.PageUrl); }),
                    });
                }
            }
            catch (Exception ex)
            {
                // Preflight's own page answers 404 until the first release is published: that is not worth a message.
                if (interactive && !ex.Message.Contains("404")) errors.Add($"Preflight: {Friendly(ex)}");
            }

            if (found.Count > 0)
                SetBanner(new BannerVM
                {
                    Key = "update-tools", Glyph = "\uE895", Color = Palette.Info, Soft = Palette.Res("InfoSoft"),
                    Text = "Updates: " + string.Join(", ", found.Select(t => $"{t.Name} {_latest[t.Id]}")),
                    ActionLabel = found.Count == 1 ? "Update" : "Update all",
                    Action = new Command(() => _ = RunBusy("Updating tools", "\uE895", async (say, ct) =>
                    {
                        Tools.Forget();
                        foreach (var t in found) await Tools.Install(t, say, ct).ConfigureAwait(false);
                    }, autoHide: true)),
                });
            else RemoveBanner("update-tools");

            Settings.Current.LastUpdateCheck = DateTime.Now.ToString("s");
            Settings.Current.Save();
            if (_facts != null) ApplyFacts(_facts);
            if (interactive)
            {
                var lines = new List<string>();
                if (appNote != null) lines.Add(appNote);
                lines.AddRange(found.Select(t => $"{t.Name}: {_latest[t.Id]} is available."));
                bool upToDate = found.Count == 0 && appNote == null;
                if (errors.Count > 0)
                    Dialog.Info(this, upToDate ? "Up to date, except…" : "Updates found", "Some could not be checked:", DialogKind.Warning, lines.Concat(errors));
                else if (upToDate)
                    Dialog.Info(this, "Everything is up to date", "Preflight and its tools are on the newest versions.", DialogKind.Success);
                else
                    Dialog.Info(this, "Updates are ready", "Use the blue bar at the top to install them.", DialogKind.Info, lines);
            }
        }

        // ================= launch screen =================

        private GameVM _launchVm;
        private bool _launchPlaying, _launchMinimize;
        private readonly ObservableCollection<string> _launchDone = new ObservableCollection<string>();
        private static readonly Random Rng = new Random();

        private static readonly Dictionary<string, string[]> SendOffs = new Dictionary<string, string[]>
        {
            ["flight"] = new[] { "Clear skies, pilot!", "Wheels up. Happy flying!", "Check six and have fun!", "Blue skies and tailwinds!" },
            ["space"] = new[] { "o7 Commander. Fly safe!", "See you in the black, pilot.", "Engines hot. Good hunting, o7", "Fly safe out there, Commander." },
            ["offroad"] = new[] { "Winch ready. Enjoy the mud!", "Low gear, high spirits. Have fun!", "Keep it rolling, driver!", "Happy trucking! Mind the mud." },
            ["truck"] = new[] { "Keep on truckin'!", "Drive safe, trucker!", "Happy hauling!", "Mirrors set. Enjoy the road!" },
            ["racing"] = new[] { "Lights out and away you go!", "Eyes up, brake late. Have fun!", "Green flag. Enjoy the drive!", "Keep it on the road. Have fun!" },
            ["military"] = new[] { "Stay frosty, soldier.", "Good luck out there, operator.", "Boots on the ground. Have fun!" },
            ["detective"] = new[] { "Happy sleuthing, detective.", "The city never sleeps. Good luck, detective.", "Follow the clues. Have fun!" },
            ["other"] = new[] { "Happy gaming!", "Have fun!", "Enjoy the game!" },
        };

        private static string Genre(GameDef g)
        {
            switch (g.Id)
            {
                case "war-thunder": case "dcs": case "msfs-2020": case "msfs-2024": return "flight";
                case "x4": case "star-citizen": case "elite-dangerous": case "spacebourne-2": return "space";
                case "snowrunner": case "roadcraft": return "offroad";
                case "ets2": case "ats": return "truck";
                case "assetto-corsa": case "beamng-drive": case "dirt-rally-2": case "wreckfest": case "wreckfest-2": return "racing";
                case "arma-3": return "military";
                case "shadows-of-doubt": return "detective";
                default: return g.Wheel != null ? "offroad" : g.HeadTracking ? "flight" : "other";
            }
        }

        private void ShowLaunch(GameVM vm, bool minimizeWhenPlaying)
        {
            _launchVm = vm; _launchPlaying = false; _launchMinimize = minimizeWhenPlaying;
            _launchDone.Clear();
            LaunchDone.ItemsSource = _launchDone;
            LaunchArt.Source = vm.Hero ?? vm.Capsule;
            LaunchLogo.Source = vm.Logo;
            LaunchLogo.Visibility = vm.Logo != null ? Visibility.Visible : Visibility.Collapsed;
            LaunchTitle.Text = vm.Def.Name;
            LaunchTitle.Visibility = vm.Logo == null ? Visibility.Visible : Visibility.Collapsed;
            LaunchStep.Text = $"Getting {vm.Def.Name} ready…";
            LaunchStep.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
            LaunchStep.Foreground = Brushes.White;
            LaunchHint.Text = "";
            var hyperX = _facts?.HyperX ?? new HyperXStatus();
            LaunchHyperXPanel.Visibility = vm.Def.Id == "snowrunner" && hyperX.Relevant ? Visibility.Visible : Visibility.Collapsed;
            LaunchHyperXText.Text = hyperX.Notice;
            LaunchStartupNoticePanel.Visibility = vm.Def.Id == "snowrunner" ? Visibility.Visible : Visibility.Collapsed;
            LaunchProfilesText.Text = DeviceProfiles.Enabled(vm.Def) ? DeviceProfiles.Summary(vm.Def, DeviceProfiles.CurrentControllers()) : "";
            LaunchProfilesPanel.Visibility = DeviceProfiles.Enabled(vm.Def) ? Visibility.Visible : Visibility.Collapsed;
            LaunchStop.Visibility = Visibility.Visible;
            LaunchHide.Content = "Back to Preflight";
            LaunchBar.Width = 110;
            LaunchBar.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Accent");
            RunBar(LaunchBarMove, -110, 380, 1300);

            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            LaunchOverlay.Visibility = Visibility.Visible;
            LaunchOverlay.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(280)));
            LaunchArt.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)));
            LaunchZoom.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1.14, 1.0, TimeSpan.FromSeconds(14)) { EasingFunction = ease });
            LaunchZoom.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(1.14, 1.0, TimeSpan.FromSeconds(14)) { EasingFunction = ease });
            _ = WatchForGameAsync(vm);
        }

        /// <summary>Each status line becomes the big current step; the previous one moves up with a tick.</summary>
        private void LaunchSay(string text)
        {
            if (LaunchOverlay.Visibility != Visibility.Visible || _launchPlaying || string.IsNullOrWhiteSpace(text)) return;
            var prev = LaunchStep.Text;
            if (!string.IsNullOrEmpty(prev) && prev != text) { _launchDone.Add(prev.TrimEnd('…', '.')); while (_launchDone.Count > 4) _launchDone.RemoveAt(0); }
            LaunchStep.Text = text;
            LaunchStep.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            LaunchStepMove.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320))
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }

        private async Task WatchForGameAsync(GameVM vm)
        {
            while (_launchVm == vm && LaunchOverlay.Visibility == Visibility.Visible && !_launchPlaying)
            {
                await Task.Delay(800);
                bool up = false;
                try { up = await Task.Run(() => vm.Def.IsRunning()); } catch { }
                if (up && _busy && _launchVm == vm) { await LaunchPlayingAsync(vm, stillRunning: true); return; }
            }
        }

        private async Task LaunchPlayingAsync(GameVM vm, bool stillRunning)
        {
            if (_launchPlaying) return;
            _launchPlaying = true;
            var prev = LaunchStep.Text;
            if (!string.IsNullOrEmpty(prev)) { _launchDone.Add(prev.TrimEnd('…', '.')); while (_launchDone.Count > 4) _launchDone.RemoveAt(0); }
            var lines = SendOffs[Genre(vm.Def)];
            bool startupUnverified = vm.Def.Id == "snowrunner";
            LaunchStep.Text = startupUnverified ? (stillRunning ? "SnowRunner process detected — loading not confirmed" : "SnowRunner launch requested — loading not confirmed") : lines[Rng.Next(lines.Length)];
            LaunchStep.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Accent");
            LaunchStep.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)));
            StopBar(LaunchBarMove);
            LaunchBar.Width = 380;
            LaunchBar.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, startupUnverified ? "Accent" : "Good");
            LaunchHint.Text = stillRunning
                ? "Preflight puts your screens and settings back when you close the game."
                : vm.Def.LaunchHint != null ? vm.Def.LaunchHint(vm.Def) : "";
            LaunchStop.Visibility = stillRunning ? Visibility.Visible : Visibility.Collapsed;
            // An unverified controller preset remains visible with an Open software action.
            // The game still launches; default/off profiles preserve the existing overlay timing.
            if (DeviceProfiles.Enabled(vm.Def) || startupUnverified) return;
            await Task.Delay(TimeSpan.FromSeconds(3.5));
            if (_launchVm != vm) return;
            if (_launchMinimize && _busy) { _minimizedByUs = true; WindowState = WindowState.Minimized; }
            HideLaunch();
        }

        private void LaunchFinished(bool ok, string look, string result)
        {
            if (LaunchOverlay.Visibility != Visibility.Visible) return;
            // A persistent launch notice must close when its already-detected game session finishes.
            if (ok && _launchPlaying) { HideLaunch(); return; }
            if (ok) { _ = LaunchPlayingAsync(_launchVm, stillRunning: false); return; }
            _launchPlaying = true;
            StopBar(LaunchBarMove);
            LaunchBar.Width = 380;
            LaunchBar.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, look == "Bad" ? "Bad" : "Muted");
            LaunchStep.Text = look == "Bad" ? "Something went wrong" : "Stopped";
            LaunchStep.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, look == "Bad" ? "Bad" : "Muted");
            LaunchHint.Text = result;
            LaunchStop.Visibility = Visibility.Collapsed;
            LaunchHide.Content = "Close";
            if (look != "Bad") _ = HideLaunchLaterAsync(_launchVm, 2.5);
        }

        private async Task HideLaunchLaterAsync(GameVM vm, double seconds)
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds));
            if (_launchVm == vm) HideLaunch();
        }

        private void HideLaunch()
        {
            _launchVm = null;
            var a = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(420));
            a.Completed += (s, e) => { if (_launchVm == null) { LaunchOverlay.Visibility = Visibility.Collapsed; StopBar(LaunchBarMove); } };
            LaunchOverlay.BeginAnimation(OpacityProperty, a);
        }

        private void LaunchHide_Click(object sender, RoutedEventArgs e) => HideLaunch();
        private void LaunchProfilesOpen_Click(object sender, RoutedEventArgs e)
        {
            if (_launchVm != null) DeviceProfilesWindow.OpenSoftware(this, _launchVm.Def);
        }

        // ================= demo (screenshots only) =================

        public static string DemoGame;
        public static string DemoPanel;
        public static bool DemoLaunch, DemoTop;
        public static string UpdatedFrom;      // set when started by the copy that just updated itself
        public static bool StartedWithWindows;  // --startup: opens minimised, and comes forward once if a session left things changed
        private volatile bool _closed;          // set once the window is gone (the Stop and close watchdog checks it)

        /// <summary>Opens a game's page for a screenshot, or plays its launch screen with sample steps. Nothing is started or changed.</summary>
        private async Task DemoAsync()
        {
            if (DemoGame == "tour") { await TourAsync(); return; }
            var vm = _games.FirstOrDefault(g => g.Def.Id == DemoGame);
            if (vm == null) return;
            Library.SelectedItem = vm;
            await Task.Delay(1500);   // artwork
            if (DemoTop) return;
            if (!DemoLaunch)
            {
                _allIssues.Add(vm.Def.Id);
                BuildIssues(vm, _facts);
                await Task.Delay(300);
                UpdateLayout();
                var p = IssuesHeader.TranslatePoint(new Point(0, 0), (UIElement)DetailScroll.Content);
                DetailScroll.ScrollToVerticalOffset(Math.Max(0, p.Y - 12));
                return;
            }
            ShowLaunch(vm, minimizeWhenPlaying: false);
            var steps = new[]
            {
                "Starting OpenTrack…",
                "OpenTrack profile ready: tracking starts with the game",
                "Putting the side monitors at the right height…",
                $"Writing the wide window to {vm.Def.Wide?.Describe ?? "the game's settings"}…",
                $"Starting {vm.Def.Name}…",
            };
            foreach (var s in steps) { await Task.Delay(1400); LaunchSay(s); }
            await Task.Delay(2600);
            await LaunchPlayingAsync(vm, stillRunning: true);
        }

        /// <summary>
        /// A ~30 s walk through the app for the README/Reddit video: library, game pages, the PC check,
        /// known issues with one opened, then the launch screen. Nothing is started or changed; the last game is put back.
        /// </summary>
        private async Task TourAsync()
        {
            var lastGame = Settings.Current.LastGame;
            GameVM G(string id) => _games.FirstOrDefault(g => g.Def.Id == id);
            async Task Pick(string id, int ms)
            {
                var vm = G(id);
                if (vm != null) { Library.SelectedItem = vm; Library.ScrollIntoView(vm); }
                await Task.Delay(ms);
            }
            async Task Scroll(double to, int ms)
            {
                double from = DetailScroll.VerticalOffset;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < ms)
                {
                    double t = sw.ElapsedMilliseconds / (double)ms, e = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                    DetailScroll.ScrollToVerticalOffset(from + (to - from) * e);
                    await Task.Delay(15);
                }
                DetailScroll.ScrollToVerticalOffset(to);
            }

            try
            {
                Library.SelectedItem = G("war-thunder");
                await Task.Delay(2000);                              // the DL Forge mark draws itself in
                foreach (var id in new[] { "x4", "star-citizen", "spacebourne-2", "elite-dangerous" }) await Pick(id, 1050);
                await Pick("snowrunner", 1500);
                var sr = G("snowrunner");
                if (sr == null) return;

                await Scroll(330, 900);                              // the PC check
                await Task.Delay(1500);
                UpdateLayout();
                var p = IssuesHeader.TranslatePoint(new Point(0, 0), (UIElement)DetailScroll.Content);
                await Scroll(Math.Max(0, p.Y - 12), 900);           // known issues
                await Task.Delay(1500);

                var ctx = IssueContextFor(sr.Def, _facts);
                var issue = KnownIssues.For(sr.Def, ctx).FirstOrDefault(i => i.Title.IndexOf("mouse", StringComparison.OrdinalIgnoreCase) >= 0);
                if (issue != null)
                {
                    var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
                    close.Tick += (s, e) => { close.Stop(); foreach (Window w in Application.Current.Windows) if (w is Dialog) w.Close(); };
                    close.Start();
                    ShowIssue(sr, issue, ctx);                       // modal; the timer closes it, so no fix runs
                }
                await Task.Delay(500);
                await Scroll(0, 700);
                await Task.Delay(500);

                ShowLaunch(sr, minimizeWhenPlaying: false);
                foreach (var s in new[] { "Starting OpenTrack…", "OpenTrack profile ready: tracking starts with the game",
                                          "Putting the side monitors at the right height…", "Writing the wide window to video.cfg…", "Starting SnowRunner…" })
                { await Task.Delay(1000); LaunchSay(s); }
                await Task.Delay(1800);
                await LaunchPlayingAsync(sr, stillRunning: true);
                await Task.Delay(800);
                Forge.Flourish();
                await Task.Delay(2600);
            }
            finally
            {
                Settings.Current.LastGame = lastGame;
                Settings.Current.Save();
            }
        }

        // ================= controllers plugged in or out =================

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_DEVICECHANGE = 0x0219, DBT_DEVNODES_CHANGED = 0x0007, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;
            const int WM_HOTKEY = 0x0312;
            if (msg == WM_HOTKEY && wParam.ToInt32() == RefitHotkeyId) { RequestRefit(); handled = true; return IntPtr.Zero; }
            if (msg == WM_DEVICECHANGE)
            {
                int w = wParam.ToInt32();
                if (w == DBT_DEVNODES_CHANGED || w == DBT_DEVICEARRIVAL || w == DBT_DEVICEREMOVECOMPLETE) { _devices.Stop(); _devices.Start(); }
            }
            return IntPtr.Zero;
        }

        /// <summary>Re-reads only the controllers (fast) and redraws what depends on them.</summary>
        private async Task RefreshControllersAsync()
        {
            if (_facts == null || _refreshing) return;
            try
            {
                var (hid, dev, active, hyperX) = await Task.Run(() => { var h = HidHide.Controllers(); return (h, Devices.Now(h), HidHide.Active, HyperXHid.Scan()); });
                string Key(IEnumerable<Device> list) => string.Join("|", list.Select(d => d.Name + ":" + d.Kind));
                if (Key(dev) == Key(_facts.Devices) && active == _facts.HidActive && hyperX.Level == _facts.HyperX.Level
                    && hyperX.DeviceScanSucceeded == _facts.HyperX.DeviceScanSucceeded) return;
                var added = dev.Where(d => !_facts.Devices.Any(o => o.Name == d.Name && o.Kind == d.Kind)).ToList();
                _facts.Controllers = hid; _facts.Devices = dev; _facts.HidActive = active;
                _facts.HyperX = hyperX;
                Log.Info("Controllers now: " + (dev.Count == 0 ? "none" : string.Join(", ", dev.Select(d => d.ToString()))));
                ApplyFacts(_facts);
                if (added.Count > 0) FlashChip();
            }
            catch (Exception ex) { Log.Warn("Controller refresh: " + ex.Message); }
        }

        private void FlashChip()
        {
            var a = new System.Windows.Media.Animation.DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(260)) { AutoReverse = false, RepeatBehavior = new System.Windows.Media.Animation.RepeatBehavior(3) };
            HidChip.BeginAnimation(OpacityProperty, a);
        }

        // ================= polling =================

        private async Task PollRunningAsync()
        {
            if (_refreshing || _facts == null) return;
            var defs = _games.Select(g => g.Def).ToList();
            var (running, ot, pads) = await Task.Run(() => { ForceGain.Recover(); return (defs.ToDictionary(d => d.Id, d => d.IsRunning()), OpenTrack.Running, Devices.XInputSlots().Count); });
            if (_xinputCount >= 0 && pads != _xinputCount) { _devices.Stop(); _devices.Start(); }   // wireless pads switching on or off
            _xinputCount = pads;
            bool changed = ot != _facts.OtRunning;
            foreach (var vm in _games)
                if (running.TryGetValue(vm.Def.Id, out var r) && r != vm.Running) changed = true;
            if (changed) await RefreshAsync();
        }

        // ================= banners =================

        private void SetBanner(BannerVM b)
        {
            if (_dismissed.Contains(b.Key) || Settings.Current.IsHidden(b.ForeverKey)) return;
            if (b.ForeverKey != null) { var forever = b.ForeverKey; b.Forever = new Command(() => HideNotice(forever)); }
            var key = b.Key;
            b.Dismiss = new Command(() => { _dismissed.Add(key); RemoveBanner(key); });
            if (!_bannerOrder.Contains(key)) _bannerOrder.Add(key);
            _bannerMap[key] = b;
            RenderBanners();
        }

        /// <summary>"Don't show again": hides the known issue and any banner about it, for good, and redraws the issue lists.</summary>
        private void HideNotice(string forever)
        {
            if (Settings.Current.Hide(forever)) Settings.Current.Save();
            foreach (var k in _bannerMap.Where(kv => kv.Value.ForeverKey == forever).Select(kv => kv.Key).ToList()) RemoveBanner(k);
            RebuildIssueLists();
        }

        private void ShowNoticesAgain(IEnumerable<string> keys)
        {
            Settings.Current.Unhide(keys);
            Settings.Current.Save();
            if (_facts != null) ApplyHyperXWarning(_facts);
            RebuildIssueLists();
        }

        private void RebuildIssueLists()
        {
            if (_facts == null) return;
            foreach (var vm in _games) BuildIssues(vm, _facts);
        }

        private void RemoveBanner(string key)
        {
            if (!_bannerMap.Remove(key)) return;
            _bannerOrder.Remove(key);
            RenderBanners();
        }

        private void RenderBanners()
        {
            _banners.Clear();
            foreach (var k in _bannerOrder) _banners.Add(_bannerMap[k]);
        }

        // ================= theme & window chrome =================

        private void OnThemeChanged()
        {
            ApplyTitleBar();
            UpdateThemeButton();
            if (_facts != null)
            {
                foreach (var k in _bannerOrder.ToList()) RemoveBanner(k);
                ApplyFacts(_facts);
            }
        }

        private void ApplyTitleBar()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = App.IsDark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);                 // immersive dark mode
            int caption = App.IsDark ? 0x00221912 : 0x00FFFFFF;                  // COLORREF of the Surface brush
            int text = App.IsDark ? 0x00F3EDE6 : 0x002A170F;
            Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4);              // caption colour (Windows 11)
            Native.DwmSetWindowAttribute(hwnd, 36, ref text, 4);
        }

        private void SetTheme(string theme)
        {
            Settings.Current.Theme = theme;
            Settings.Current.Save();
            App.ApplyTheme(theme);
        }

        // ================= closing =================

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                if (!_closeWhenDone &&
                    Ask("A game session is still running", "Stop it, put everything back and close Preflight?", "Stop and close", "Keep running", DialogKind.Warning))
                {
                    _closeWhenDone = true;
                    _cts?.Cancel();
                    SessionStatus.Text = "Stopping and putting everything back, then closing…";
                    // A session that cannot finish (Windows refusing Preflight's timers, a call that never returns) must not keep
                    // Preflight open. Every change was recorded before it was made, so the next start offers to put it back.
                    Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(30));
                        if (_closed) return;
                        Log.Warn("The session did not stop within 30 s of Stop and close; closing anyway. The next start offers to put everything back.");
                        Environment.Exit(0);
                    });
                }
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            try { StickKeys.Stop().Wait(250); } catch { }
            OpenTrackHealth.Warning -= OnOpenTrackHealthWarning;
            RudderMix.Stop();
            App.ThemeChanged -= OnThemeChanged;
            _poll.Stop();
            base.OnClosed(e);
        }

        // ================= dialogs =================

        private bool Ask(string title, string body, string yes = "Yes", string no = "Cancel", DialogKind kind = DialogKind.Question) =>
            Dialog.Ask(this, title, body, yes, no, kind) != DialogResultKind.Cancel;
        private void Info(string title, string body = null, DialogKind kind = DialogKind.Info) => Dialog.Info(this, title, body, kind);

        // ================= event handlers =================

        private void Menu_Click(object sender, RoutedEventArgs e)
        {
            MenuInstall.Header = Installer.IsInstalled ? "Preflight is in the Start menu (repair shortcut)" : "Add Preflight to the Start menu";
            var theme = Settings.Current.Theme ?? "light";
            MenuLight.IsChecked = theme == "light";
            MenuDark.IsChecked = theme == "dark";
            MenuSystem.IsChecked = theme == "system";
            MenuMinimize.IsChecked = Settings.Current.MinimizeWhilePlaying;
            MenuStartup.IsChecked = Installer.StartsWithWindows;
            MainMenu.PlacementTarget = (UIElement)sender;
            MainMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            MainMenu.IsOpen = true;
        }

        private void Install_Click(object sender, RoutedEventArgs e) => InstallToStart();

        private void Startup_Click(object sender, RoutedEventArgs e)
        {
            try { Installer.SetStartWithWindows(!Installer.StartsWithWindows); }
            catch (Exception ex) { Info("Could not change Start with Windows", ex.Message, DialogKind.Error); }
        }

        private void InstallToStart()
        {
            try
            {
                Installer.Install(desktopShortcut: false);
                RemoveBanner("install");
                Dialog.Info(this, "Preflight is in the Start menu", "To put it in your Gaming folder:", DialogKind.Success, new[]
                {
                    "1.  Open Start and type Preflight.",
                    "2.  Right-click it and choose Pin to Start.",
                    "3.  Drag the Preflight icon onto your Gaming folder.",
                    "On another PC, run Preflight.exe once and use this same menu item.",
                });
            }
            catch (Exception ex) { Info("Could not add Preflight to the Start menu", ex.Message, DialogKind.Error); }
        }

        private async void RestoreMonitors_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) { Info("A game session is running", "Press Stop in the panel below: it puts everything back."); return; }
            await RecoverAsync();
        }

        private async void Updates_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync(true);
        private void OpenData_Click(object sender, RoutedEventArgs e) => Shell.Open(Paths.Root);
        private void OpenLog_Click(object sender, RoutedEventArgs e) => Shell.Open(Log.File);

        private void ReportProblem_Click(object sender, RoutedEventArgs e)
        {
            string zip;
            try { zip = Report.Build(); }
            catch (Exception ex) { Info("Could not make the report", ex.Message, DialogKind.Error); return; }
            var r = Dialog.Ask(this, "Problem report saved",
                $"It's on your Desktop as {Path.GetFileName(zip)}: Preflight's logs from your last few sessions, its settings and a list of your monitors, games and tools. " +
                "Your Windows user name, PC name and Steam account number are taken out.\n\n" +
                "Open a new issue on GitHub, say what happened, and drag the zip into the text box.",
                yes: "Open GitHub", no: "Close", third: "Show the file", kind: DialogKind.Success);
            if (r == DialogResultKind.Yes) Shell.Open(Report.IssuesUrl);
            else if (r == DialogResultKind.Third) Shell.Reveal(zip);
        }
        private void SuggestGame_Click(object sender, RoutedEventArgs e) => SuggestGameWindow.Show(this);
        private void SetupGuide_Click(object sender, RoutedEventArgs e) => SetupGuideWindow.Show(this, (Library.SelectedItem as GameVM)?.Def);
        private void GitHub_Click(object sender, RoutedEventArgs e) => Shell.Open("https://github.com/" + AppInfo.Repo);
        private void ThemeLight_Click(object sender, RoutedEventArgs e) => SetTheme("light");
        private void ThemeDark_Click(object sender, RoutedEventArgs e) => SetTheme("dark");
        private void ThemeSystem_Click(object sender, RoutedEventArgs e) => SetTheme("system");
        private void ThemeToggle_Click(object sender, RoutedEventArgs e) => SetTheme(App.IsDark ? "light" : "dark");
        private void Minimize_Click(object sender, RoutedEventArgs e) { Settings.Current.MinimizeWhilePlaying = !Settings.Current.MinimizeWhilePlaying; Settings.Current.Save(); }
        private void OpenTrack_Click(object sender, RoutedEventArgs e) => ShowOpenTrack();

        private void UserGames_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!File.Exists(Paths.UserGames)) File.WriteAllText(Paths.UserGames, "[\r\n]\r\n");
                var example = Path.Combine(Paths.Root, "games.example.json");
                File.WriteAllText(example,
                    "[\r\n" +
                    "  { \"Name\": \"BeamNG.drive\", \"SteamAppId\": 284160, \"Processes\": [\"BeamNG.drive.x64\"] },\r\n" +
                    "  { \"Name\": \"Kerbal Space Program\", \"SteamAppId\": 220200, \"Processes\": [\"KSP_x64\"] }\r\n" +
                    "]\r\n");
                Shell.Open(Paths.UserGames);
                Info("games.json is open",
                     "Add Steam games like the ones in games.example.json (same folder), save, then press Refresh.\n\n"
                   + "Each game gets Play and an experimental triple-screen mode. The Steam app id is the number in the game's store address.");
            }
            catch (Exception ex) { Info("Could not create games.json", ex.Message, DialogKind.Error); }
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            Tools.Forget(); DeviceApps.Forget();
            var before = string.Join(",", _games.Select(g => g.Def.Id));
            GameCatalog.Reload();
            if (string.Join(",", GameCatalog.All.Select(g => g.Id)) != before) BuildLibrary();
            else foreach (var vm in _games.ToList())
                {
                    // keep the same view models, but point them at the fresh definitions
                }
            await RefreshAsync();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            _view?.Refresh();
            if (!IsLoaded || _view == null) return;   // the XAML default fires before the saved choice is applied
            bool only = FilterInstalled.IsChecked == true;
            if (Settings.Current.InstalledOnly != only) { Settings.Current.InstalledOnly = only; Settings.Current.Save(); }
        }

        private void Library_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (Library.SelectedItem is GameVM vm)
            {
                Detail.DataContext = vm;
                DetailScroll.ScrollToTop();
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
            SessionStatus.Text = "Stopping and putting everything back…";
        }

        private void CloseSession_Click(object sender, RoutedEventArgs e) => SessionPanel.Visibility = Visibility.Collapsed;
    }
}
