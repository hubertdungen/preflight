using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Preflight.Core;

namespace Preflight
{
    // Native, scrollable windows share the application's light/dark palette.
    internal static class SetupUi
    {
        public static Window Window(Window owner, string title, out StackPanel panel)
        {
            panel = new StackPanel { Margin = new Thickness(24) };
            var window = new Window { Owner = owner, Title = title, Width = 780, Height = 760, MinWidth = 580, MinHeight = 450,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = owner.FontFamily, FontSize = 13,
                Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
            window.SetResourceReference(Control.BackgroundProperty, "Bg"); window.SetResourceReference(Control.ForegroundProperty, "Text");
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Themes/SetupControls.xaml") });
            return window;
        }
        public static TextBlock Text(Panel panel, string text, bool heading = false)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, heading ? 20 : 6, 0, 6),
                FontSize = heading ? 17 : 13, FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal };
            panel.Children.Add(t); return t;
        }
        public static Button Button(Panel panel, string label, Action click, bool primary = false)
        {
            var b = new Button { Content = label, Style = (Style)Application.Current.FindResource(primary ? "Primary" : "Flat"),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 8, 4) };
            b.Click += (s, e) => click(); panel.Children.Add(b); return b;
        }
        public static TextBox Entry(Panel panel, string label, int limit, bool multi = false)
        {
            Text(panel, label); var box = new TextBox { MaxLength = limit, MinHeight = multi ? 75 : 32, TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = multi, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, Padding = new Thickness(7) };
            box.SetResourceReference(Control.BackgroundProperty, "Surface"); box.SetResourceReference(Control.ForegroundProperty, "Text");
            panel.Children.Add(box); return box;
        }
        public static ComboBox Choice(Panel panel, string label, IEnumerable<string> values, int index = 0)
        {
            Text(panel, label); var c = new ComboBox { ItemsSource = values.ToList(), SelectedIndex = index, MinHeight = 32, Margin = new Thickness(0, 0, 0, 5) };
            panel.Children.Add(c); return c;
        }
        public static Slider Slider(Panel panel, string label, double value, double min, double max, double step = 1)
        {
            var text = Text(panel, label + ": " + value.ToString("0.##"));
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, MinHeight = 25 };
            slider.ValueChanged += (s, e) => text.Text = label + ": " + slider.Value.ToString("0.##");
            panel.Children.Add(slider); return slider;
        }
        public static CheckBox Check(Panel panel, string label, bool value)
        {
            var c = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, IsChecked = value,
                Style = (Style)Application.Current.FindResource("Switch"), Margin = new Thickness(0, 10, 0, 5) };
            c.SetResourceReference(Control.ForegroundProperty, "Text"); panel.Children.Add(c); return c;
        }
        public static Border Card(UIElement content, string color = "Surface")
        {
            var card = new Border { Child = content, CornerRadius = new CornerRadius(14), Padding = new Thickness(18), Margin = new Thickness(0, 0, 10, 12), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, color); card.SetResourceReference(Border.BorderBrushProperty, "Line"); return card;
        }
    }

    public static class SetupGuideWindow
    {
        public static void Show(Window owner, GameDef game)
        {
            var w = SetupUi.Window(owner, (game?.Name ?? "Preflight") + " · Setup guide", out var panel);
            SetupUi.Text(panel, "Set up, test, then fly", true);
            SetupUi.Text(panel, "Head tracking, PS Eye and flight controls · These instructions do not change your settings.");
            foreach (var step in SetupGuides.For(game))
            {
                var card = new StackPanel(); SetupUi.Text(card, step.Title, true); SetupUi.Text(card, step.Text);
                if (step.Url != null) { var url = step.Url; SetupUi.Button(card, "Read the source ↗", () => Shell.Open(url)); }
                panel.Children.Add(SetupUi.Card(card));
            }
            SetupUi.Button(panel, "Close", () => w.Close()); w.ShowDialog();
        }
    }
    public static class SuggestGameWindow
    {
        public static void Show(Window owner)
        {
            var w = SetupUi.Window(owner, "Suggest a game", out var panel);
            SetupUi.Text(panel, "What should Preflight support next?", true);
            SetupUi.Text(panel, "Describe the game, why it belongs here and which features would help. The next step opens an editable GitHub issue draft. You review it and click Submit on GitHub; Preflight sends no issue automatically.");
            var name = SetupUi.Entry(panel, "Game name *", 100);
            var why = SetupUi.Entry(panel, "Why add this game? *", 500, true);
            var features = SetupUi.Entry(panel, "Features wanted * (for example triple screen, head tracking, HOTAS, rudder mix, wheels)", 700, true);
            var link = SetupUi.Entry(panel, "Official or store link (optional)", 300);
            var error = SetupUi.Text(panel, "A GitHub account is needed to submit. No diagnostics, logs or device details are attached. Long entries may be shortened to fit the browser; copy the full text below if needed.");
            SetupUi.Button(panel, "Review on GitHub ↗", () =>
            {
                if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(why.Text) || string.IsNullOrWhiteSpace(features.Text))
                { error.Text = "Fill in the game name, the reason and the requested features."; return; }
                Shell.Open(GameSuggestions.Url(name.Text, why.Text, features.Text, link.Text));
            }, true);
            SetupUi.Button(panel, "Copy full suggestion", () => { Clipboard.SetText("Game: " + name.Text + "\n\nWhy: " + why.Text + "\n\nFeatures: " + features.Text + "\n\nLink: " + link.Text); error.Text = "Full suggestion copied. You can paste it into your GitHub draft."; });
            SetupUi.Button(panel, "Cancel", () => w.Close()); w.ShowDialog();
        }
    }

    public static class RudderSetupWindow
    {
        public static void Show(Window owner, GameDef game)
        {
            var p = RudderMix.Profile(game.Id);
            var window = SetupUi.Window(owner, game.Name + " · Optional rudder mix", out var panel);
            SetupUi.Text(panel, "One yaw axis, two controls", true);
            SetupUi.Text(panel, SetupGuides.RudderNote(game.Id));
            SetupUi.Text(panel, "Experimental · Preview reads your controls only. It never writes to a joystick. Output needs an existing x64 vJoy installation and an in-game test; no driver is installed here.");
            var enabled = SetupUi.Check(panel, "Enable for this game when launched through Preflight (optional)", p.Enabled);
            SetupUi.Text(panel, "1 · Main absolute control + fine control", true);
            SetupUi.Text(panel, "Move one control at a time and choose its moving axis. You can swap the roles: pedals main + stick fine, or stick main + pedals fine. If centre or travel is wrong, calibrate in the manufacturer's app. Identical ambiguous devices are refused rather than silently exchanged.");
            var devices = FlightInput.Find();
            var names = new[] { "Choose a device…" }.Concat(devices.Select(d => d.Name + " · " + d.Kind)).ToList();
            var keys = new[] { "" }.Concat(devices.Select(RudderMix.Key)).ToList();
            int DefaultDevice(string stored, string kind)
            {
                if (!string.IsNullOrEmpty(stored)) return Math.Max(0, keys.IndexOf(stored));
                var match = devices.Where(d => d.Kind == kind).ToList();
                return match.Count == 1 ? keys.IndexOf(RudderMix.Key(match[0])) : 0;
            }
            var main = SetupUi.Choice(panel, "Main device", names, DefaultDevice(p.MainDevice, "rudder"));
            string[] AxisLabels(int count) => Enumerable.Range(0, Math.Max(1, count)).Select(i => "Axis " + (i + 1)).ToArray();
            var mainInput = RudderMix.Resolve(devices, keys[Math.Max(0, main.SelectedIndex)]);
            var mainAxis = SetupUi.Choice(panel, "Main axis", AxisLabels(mainInput?.AxisCount ?? 1), mainInput != null && mainInput.HasAxis(p.MainAxis) ? p.MainAxis : 0);
            var mainInvert = SetupUi.Check(panel, "Invert main axis", p.MainInvert);
            var fine = SetupUi.Choice(panel, "Fine device", names, DefaultDevice(p.FineDevice, "stick"));
            int fineInitial = p.FineAxis;
            var fineDefaultDevice = RudderMix.Resolve(devices, keys[Math.Max(0, fine.SelectedIndex)]);
            if (string.IsNullOrEmpty(p.FineDevice) && fineDefaultDevice != null && !fineDefaultDevice.HasAxis(fineInitial))
                fineInitial = fineDefaultDevice.HasAxis(2) ? 2 : 0;
            var fineAxis = SetupUi.Choice(panel, "Fine axis", AxisLabels(fineDefaultDevice?.AxisCount ?? 1), fineDefaultDevice != null && fineDefaultDevice.HasAxis(fineInitial) ? fineInitial : 0);
            main.SelectionChanged += (s, e) => { mainAxis.ItemsSource = AxisLabels(RudderMix.Resolve(devices, keys[Math.Max(0, main.SelectedIndex)])?.AxisCount ?? 1); mainAxis.SelectedIndex = 0; };
            fine.SelectionChanged += (s, e) => { fineAxis.ItemsSource = AxisLabels(RudderMix.Resolve(devices, keys[Math.Max(0, fine.SelectedIndex)])?.AxisCount ?? 1); fineAxis.SelectedIndex = 0; };
            var fineInvert = SetupUi.Check(panel, "Invert fine axis", p.FineInvert);
            var live = SetupUi.Text(panel, "Choose both devices to preview. Centre both controls first.");
            var bars = new List<ProgressBar>();
            foreach (var label in new[] { "Main", "Fine input", "Mixed output" })
            { SetupUi.Text(panel, label); var b = new ProgressBar { Minimum = -1, Maximum = 1, Height = 12 }; panel.Children.Add(b); bars.Add(b); }
            var reset = SetupUi.Button(panel, "Reset fine correction / re-arm at centre", () => { });
            SetupUi.Text(panel, "2 · Tune the mix", true);
            var modes = new[] { "Add", "RelativeHold", "RelativeReturn" };
            var mode = SetupUi.Choice(panel, "Correction behaviour", new[] { "Temporary: follows fine control, zero when released", "Relative: accumulate and hold correction", "Relative: accumulate, then return when released" }, Math.Max(0, Array.IndexOf(modes, p.Mode)));
            var gain = SetupUi.Slider(panel, "Main authority (%)", p.MainGain * 100, 0, 150);
            var limit = SetupUi.Slider(panel, "Maximum fine correction (%)", p.FineLimit * 100, 0, 100);
            var rate = SetupUi.Slider(panel, "Relative correction speed (% per second)", p.FineRate * 100, 1, 200);
            var returnRate = SetupUi.Slider(panel, "Return speed (% per second)", p.ReturnRate * 100, 1, 200);
            var mainDz = SetupUi.Slider(panel, "Main dead zone (%)", p.MainDeadzone * 100, 0, 50);
            var fineDz = SetupUi.Slider(panel, "Fine dead zone (%)", p.FineDeadzone * 100, 0, 50);
            var curve = SetupUi.Slider(panel, "Fine response curve (1 = linear)", p.FineCurve, 1, 3, .1);
            Action updateMode = () => { rate.IsEnabled = mode.SelectedIndex > 0; returnRate.IsEnabled = mode.SelectedIndex == 2; };
            mode.SelectionChanged += (s, e) => updateMode(); updateMode();
            SetupUi.Text(panel, "3 · Bind the output once", true);
            SetupUi.Text(panel, "In vJoy Configuration choose a free device with the output axis enabled. In the game's Yaw / Rudder binding, assign only that virtual axis and remove the two physical yaw assignments. Keep pitch, roll, throttle, brakes and buttons on their existing devices. Do not hide the whole stick. For binding detection, hold a physical input steady while using its fine control, or use the game's manual device/axis picker. Avoid other feeders using the same vJoy device.");
            var outputId = SetupUi.Choice(panel, "vJoy device", Enumerable.Range(1, 16).Select(n => n.ToString()), (int)p.OutputDevice - 1);
            var outputAxis = SetupUi.Choice(panel, "vJoy output axis", new[] { "X", "Y", "Z", "Rx", "Ry", "Rz" }, (int)p.OutputAxis - 0x30);
            SetupUi.Text(panel, VJoyAxis.LibraryPath == null ? "vJoy not found. Preview and saving disabled configurations are available. Enabling analogue output is unavailable until you install and configure vJoy yourself." : "Installed vJoy library found. Saving an enabled profile checks that the chosen output device and axis are available.");
            SetupUi.Button(panel, "vJoy project / requirements ↗", () => Shell.Open(VJoyAxis.ProjectUrl));
            SetupUi.Text(panel, "On launch, after losing focus, or after a disconnected input, output goes to centre and both inputs must be centred to resume. Relative correction is cleared. Closing Preflight or stopping this mixer centres and releases its axis. It does not change the game's bindings for you.");
            var error = SetupUi.Text(panel, "");
            error.Visibility = Visibility.Collapsed;
            var errorDescriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
            EventHandler errorChanged = (s, e) => error.Visibility = string.IsNullOrEmpty(error.Text) ? Visibility.Collapsed : Visibility.Visible;
            errorDescriptor.AddValueChanged(error, errorChanged);
            window.Closed += (s, e) => errorDescriptor.RemoveValueChanged(error, errorChanged);
            RudderEngine engine = null; string fingerprint = null;
            int detecting = 0; double[] detectionBase = null;
            var detectMain = SetupUi.Button(new StackPanel(), "Detect moving axis", () =>
            {
                var input = RudderMix.Resolve(devices, keys[Math.Max(0, main.SelectedIndex)])?.Read();
                if (input == null) { error.Text = "Choose and connect the main device first."; return; }
                detecting = 1; detectionBase = input.Axes.ToArray(); error.Text = "Move only the main rudder control now.";
            });
            var detectFine = SetupUi.Button(new StackPanel(), "Detect moving axis", () =>
            {
                var input = RudderMix.Resolve(devices, keys[Math.Max(0, fine.SelectedIndex)])?.Read();
                if (input == null) { error.Text = "Choose and connect the fine device first."; return; }
                detecting = 2; detectionBase = input.Axes.ToArray(); error.Text = "Move only the fine adjustment control now.";
            });
            ((Panel)detectMain.Parent).Children.Remove(detectMain); ((Panel)detectFine.Parent).Children.Remove(detectFine);
            RudderProfile Read()
            {
                return new RudderProfile { Enabled = enabled.IsChecked == true, MainDevice = keys[Math.Max(0, main.SelectedIndex)], FineDevice = keys[Math.Max(0, fine.SelectedIndex)],
                    MainAxis = mainAxis.SelectedIndex, FineAxis = fineAxis.SelectedIndex, MainInvert = mainInvert.IsChecked == true, FineInvert = fineInvert.IsChecked == true,
                    Mode = modes[Math.Max(0, mode.SelectedIndex)], MainGain = gain.Value / 100, FineLimit = limit.Value / 100, FineRate = rate.Value / 100,
                    ReturnRate = returnRate.Value / 100, MainDeadzone = mainDz.Value / 100, FineDeadzone = fineDz.Value / 100, FineCurve = curve.Value,
                    OutputDevice = (uint)(outputId.SelectedIndex + 1), OutputAxis = (uint)(outputAxis.SelectedIndex + 0x30) };
            }
            reset.Click += (s, e) => engine?.Reset();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
            timer.Tick += (s, e) =>
            {
                try
                {
                    var config = Read(); var signature = Json.Write(config); double now = clock.Elapsed.TotalSeconds;
                    if (signature != fingerprint) { engine = config.Validate() == null ? new RudderEngine(config) : null; fingerprint = signature; }
                    var ad = RudderMix.Resolve(devices, config.MainDevice); var bd = RudderMix.Resolve(devices, config.FineDevice);
                    var a = ad?.Read(); var b = bd?.Read();
                    var detectingInput = detecting == 1 ? a : detecting == 2 ? b : null;
                    if (detectingInput != null && detectionBase != null)
                    {
                        int moved = Enumerable.Range(0, Math.Min(detectingInput.Axes.Length, detectionBase.Length)).OrderByDescending(i => Math.Abs(detectingInput.Axes[i] - detectionBase[i])).First();
                        if (Math.Abs(detectingInput.Axes[moved] - detectionBase[moved]) > .25)
                        { if (detecting == 1) mainAxis.SelectedIndex = moved; else fineAxis.SelectedIndex = moved; detecting = 0; error.Text = "Axis detected. Check its direction in the monitor."; }
                    }
                    double av = a == null || !ad.HasAxis(config.MainAxis) ? 0 : a.Axes[config.MainAxis], bv = b == null || !bd.HasAxis(config.FineAxis) ? 0 : b.Axes[config.FineAxis];
                    bool available = a != null && b != null && ad.HasAxis(config.MainAxis) && bd.HasAxis(config.FineAxis);
                    double value = engine?.Step(av, bv, now - last, true, available) ?? 0; last = now;
                    bars[0].Value = av; bars[1].Value = bv; bars[2].Value = value;
                    live.Text = $"Main {av * 100:+0.0;-0.0;0.0}%   ·   Fine {bv * 100:+0.0;-0.0;0.0}%   ·   Output {value * 100:+0.0;-0.0;0.0}%\n" +
                        (string.IsNullOrEmpty(config.MainDevice) || string.IsNullOrEmpty(config.FineDevice) ? "Choose both controls to preview." : a == null || b == null ? "Input missing or ambiguous. Reopen this window to rescan devices." : !available ? "An axis is unavailable. Use Detect moving axis to choose the real control." : engine == null ? config.Validate() : engine.Armed ? "Preview only — no virtual output. " + RudderMix.Status : "Centre both controls to start preview.");
                }
                catch (Exception ex) { timer.Stop(); error.Text = "Preview stopped: " + ex.Message; }
            };
            var saveButton = SetupUi.Button(panel, "Save settings", () =>
            {
                var config = Read();
                var problem = config.Validate();
                if (config.Enabled && problem != null) { error.Text = problem; return; }
                if (config.Enabled)
                {
                    if (RudderMix.Resolve(devices, config.MainDevice)?.Read() == null || RudderMix.Resolve(devices, config.FineDevice)?.Read() == null)
                    { error.Text = "Connect both selected inputs and reopen this window before enabling."; return; }
                    if (!RudderMix.Resolve(devices, config.MainDevice).HasAxis(config.MainAxis) || !RudderMix.Resolve(devices, config.FineDevice).HasAxis(config.FineAxis))
                    { error.Text = "The selected input axis is unavailable. Use Detect moving axis first."; return; }
                    try { using (var probe = new VJoyAxis(config.OutputDevice, config.OutputAxis)) { } }
                    catch (Exception ex) { error.Text = ex.Message; return; }
                }
                if (Settings.Current.RudderMix == null) Settings.Current.RudderMix = new Dictionary<string, RudderProfile>();
                Settings.Current.RudderMix.TryGetValue(game.Id, out var old);
                Settings.Current.RudderMix[game.Id] = config;
                try { Json.WriteFile(Paths.Settings, Settings.Current); }
                catch (Exception ex) { if (old == null) Settings.Current.RudderMix.Remove(game.Id); else Settings.Current.RudderMix[game.Id] = old; error.Text = "Could not save: " + ex.Message; return; }
                window.Close();
            }, true);
            var stopButton = SetupUi.Button(panel, "Stop mixer now", () => { RudderMix.Stop(); enabled.IsChecked = false; error.Text = "Stopping output. Save to keep it disabled for this game."; });
            var cancelButton = SetupUi.Button(panel, "Cancel", () => window.Close());

            // Three concise pages, two device cards, and a persistent live monitor: no wall of controls.
            var original = panel.Children.Cast<UIElement>().ToList();
            UIElement LabelOf(UIElement control) { int i = original.IndexOf(control); return i > 0 ? original[i - 1] : null; }
            panel.Children.Clear();
            var root = new DockPanel { Margin = new Thickness(24) }; window.Content = root;
            window.Width = 960; window.Height = 900; window.MinWidth = 760; window.MinHeight = 700;
            var heading = new StackPanel();
            var eyebrow = SetupUi.Text(heading, "PEDALS + STICK", true); eyebrow.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); eyebrow.FontSize = 12; eyebrow.Margin = new Thickness(0, 0, 0, 8);
            var headline = SetupUi.Text(heading, game.Name + " · fine control, your way", true); headline.FontSize = 24; headline.Margin = new Thickness(0, 0, 0, 5);
            SetupUi.Text(heading, "Two physical controls. One smooth yaw axis. Optional for each game.").Margin = new Thickness(0, 0, 0, 4);
            enabled.Margin = new Thickness(0, 8, 0, 12); heading.Children.Add(enabled);
            DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
            var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var monitor = new Grid(); monitor.ColumnDefinitions.Add(new ColumnDefinition()); monitor.ColumnDefinitions.Add(new ColumnDefinition()); monitor.ColumnDefinitions.Add(new ColumnDefinition());
            var monitorNames = new[] { "MAIN INPUT", "FINE INPUT", "MIXED OUTPUT" };
            for (int i = 0; i < 3; i++)
            {
                var lane = new StackPanel(); SetupUi.Text(lane, monitorNames[i]).FontSize = 10;
                var track = new Grid { Height = 14, Margin = new Thickness(0, 8, 0, 8) };
                var bed = new Border { CornerRadius = new CornerRadius(6), Height = 6, VerticalAlignment = VerticalAlignment.Center };
                bed.SetResourceReference(Border.BackgroundProperty, "Surface3"); track.Children.Add(bed);
                var centre = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Center }; centre.SetResourceReference(Border.BackgroundProperty, "Muted"); track.Children.Add(centre);
                var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                dot.SetResourceReference(Border.BackgroundProperty, "Accent"); track.Children.Add(dot);
                var bar = bars[i]; Action place = () => dot.Margin = new Thickness(Math.Max(0, (track.ActualWidth - 10) * (bar.Value + 1) / 2), 0, 0, 0);
                bar.ValueChanged += (s, e) => place(); track.SizeChanged += (s, e) => place(); lane.Children.Add(track);
                var card = SetupUi.Card(lane, "Surface2"); Grid.SetColumn(card, i); monitor.Children.Add(card);
            }
            footer.Children.Add(monitor); footer.Children.Add(live); live.FontSize = 11; footer.Children.Add(error); error.FontSize = 12;
            var buttons = new WrapPanel(); buttons.Children.Add(saveButton); buttons.Children.Add(stopButton); buttons.Children.Add(cancelButton); footer.Children.Add(buttons);
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            var nav = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 16) };
            DockPanel.SetDock(nav, Dock.Top); root.Children.Add(nav);
            var host = new ContentControl(); root.Children.Add(new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var pages = new[] { new StackPanel(), new StackPanel(), new StackPanel() };
            void Pair(Panel target, string title, params UIElement[] controls)
            {
                var contents = new StackPanel(); SetupUi.Text(contents, title, true).Margin = new Thickness(0, 0, 0, 12);
                foreach (var c in controls) { var label = LabelOf(c); if (label != null && label is TextBlock && System.Windows.Media.VisualTreeHelper.GetParent(label) == null) contents.Children.Add(label); contents.Children.Add(c); }
                target.Children.Add(SetupUi.Card(contents));
            }
            SetupUi.Text(pages[0], "Choose the controls", true);
            SetupUi.Text(pages[0], "Move one control at a time and watch the live monitor. Swap the roles below if you prefer the stick as the main control.");
            var devicesGrid = new Grid(); devicesGrid.ColumnDefinitions.Add(new ColumnDefinition()); devicesGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new StackPanel(); var right = new StackPanel(); Grid.SetColumn(right, 1); devicesGrid.Children.Add(left); devicesGrid.Children.Add(right); pages[0].Children.Add(devicesGrid);
            Pair(left, "01  Main · absolute", main, mainAxis, detectMain, mainInvert);
            Pair(right, "02  Fine · adjustments", fine, fineAxis, detectFine, fineInvert);
            pages[0].Children.Add(reset);
            SetupUi.Text(pages[0], "Centre both controls to arm the preview. Check full travel and calibrate in the manufacturer's app if needed. Reopen this window to rescan after changing USB devices. Preview never sends output.");
            SetupUi.Text(pages[1], "Make aiming feel right", true);
            Pair(pages[1], "How the fine control behaves", mode);
            var responseGrid = new Grid(); responseGrid.ColumnDefinitions.Add(new ColumnDefinition()); responseGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var authority = new StackPanel(); var relative = new StackPanel(); Grid.SetColumn(relative, 1); responseGrid.Children.Add(authority); responseGrid.Children.Add(relative); pages[1].Children.Add(responseGrid);
            Pair(authority, "Authority & precision", gain, limit, curve, mainDz, fineDz);
            Pair(relative, "Relative correction", rate, returnRate);
            SetupUi.Text(relative, "Temporary mode follows the fine input and returns to zero. Relative modes accumulate a limited correction; choose whether it stays or returns when released. Main authority and correction are always clamped to full axis travel.");
            SetupUi.Text(pages[2], "Send one axis to the game", true);
            SetupUi.Text(pages[2], VJoyAxis.LibraryPath == null ? "vJoy is not installed · Preview is ready; output is unavailable. No driver is downloaded or installed by Preflight." : "Installed vJoy library found · The selected free device and axis are checked when you enable and save.");
            Pair(pages[2], "Virtual output", outputId, outputAxis);
            SetupUi.Text(pages[2], "1. Enable the chosen axis on a free device in vJoy Configuration.\n2. Save and enable this profile, then launch the game from Preflight.\n3. Assign that vJoy axis to Yaw / Rudder in the game and clear both physical yaw bindings. Keep all other flight controls native.\n4. Test separately, together and in opposite directions, then Alt-Tab and unplug/replug. Centre both inputs to resume.");
            SetupUi.Text(pages[2], "Experimental output · No in-game validation yet. Losing focus or an input clears the correction and centres the axis. Closing Preflight releases its virtual device.");
            SetupUi.Button(pages[2], "vJoy requirements ↗", () => Shell.Open(VJoyAxis.ProjectUrl));
            var detail = new Expander { Header = "What this game supports", Margin = new Thickness(0, 12, 0, 8) };
            var detailPanel = new StackPanel(); SetupUi.Text(detailPanel, SetupGuides.RudderNote(game.Id)); SetupUi.Button(detailPanel, "Source ↗", () => Shell.Open(SetupGuides.Source(game.Id))); detail.Content = detailPanel; pages[2].Children.Add(detail);
            var tabs = new List<Button>();
            void Select(int selected) { host.Content = pages[selected]; for (int i = 0; i < tabs.Count; i++) tabs[i].Style = (Style)Application.Current.FindResource(i == selected ? "Primary" : "Flat"); }
            foreach (var title in new[] { "1  Controls", "2  Response", "3  Connect to game" })
            { int index = tabs.Count; var tab = SetupUi.Button(nav, title, () => Select(index)); tab.HorizontalAlignment = HorizontalAlignment.Stretch; tabs.Add(tab); }
            Select(0);
            window.Closed += (s, e) => { timer.Stop(); foreach (var d in devices) d.Dispose(); }; window.Loaded += (s, e) => timer.Start(); window.ShowDialog();
        }
    }
}
