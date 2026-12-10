using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Preflight.Core;

namespace Preflight
{
    public static class CraneSetupWindow
    {
        public static bool Show(Window owner, GameDef game)
        {
            bool saved = false;
            var existing = Json.ReadFile<StickProfile>(StickKeys.FileFor(game.Id));
            var profile = existing?.CraneMode == true && existing.Game == game.Id && existing.Binds?.All(b => b != null) == true && existing.Binds.Count > 0
                ? existing : CraneProfiles.Create(game.Id);
            var w = SetupUi.Window(owner, game.Name + " · Joystick crane controls", out var panel);
            w.Width = 940;
            SetupUi.Text(panel, "A joystick for your crane", true);
            SetupUi.Text(panel, "Starts paused. Enter the game's crane mode, arm and centre the stick. Pause for menus. Digital keyboard controls; wheel, pedals and OpenTrack stay separate.");
            var devicePanel = new StackPanel(); panel.Children.Add(SetupUi.Card(devicePanel));
            SetupUi.Text(devicePanel, "1 · Choose one control", true);
            var devices = FlightInput.Find(true, excludeRudder: true);
            foreach (var d in devices.ToList())
                if (d.Kind == "rudder" || (!string.IsNullOrEmpty(profile.Skip) && System.Text.RegularExpressions.Regex.IsMatch(d.Name, profile.Skip, System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
                { d.Dispose(); devices.Remove(d); }
            var selected = devices.FindIndex(d => !string.IsNullOrEmpty(profile.DeviceKey) ? d.Key == profile.DeviceKey : string.Equals(d.Name, profile.DeviceName, StringComparison.OrdinalIgnoreCase));
            var choice = SetupUi.Choice(devicePanel, "Joystick / throttle / panel", devices.Select(d => d.Name + " · " + d.Kind), selected < 0 ? 0 : selected);
            var preview = SetupUi.Text(devicePanel, "Live input preview · no keys or mouse events are sent from setup.");
            var listening = SetupUi.Text(devicePanel, "Choose Detect beside an action, then press a button, move one axis or push the POV. Twist/yaw is supported too.");
            StickInputLearner learner = null; Action<string> accept = null; DateTime deadline = DateTime.MinValue;
            Button listeningButton = null; object listeningLabel = null;
            void StopListen(string message) { if (listeningButton != null) listeningButton.Content = listeningLabel; listeningButton = null; learner = null; accept = null; listening.Text = message; }
            void BeginListen(string action, bool buttonsOnly, Action<string> apply, Button button = null)
            {
                if (choice.SelectedIndex < 0 || choice.SelectedIndex >= devices.Count) { StopListen("No controller available. Connect it and reopen setup."); return; }
                StopListen("");
                if (button != null) { listeningButton = button; listeningLabel = button.Content; button.Content = "Listening…"; }
                learner = new StickInputLearner(buttonsOnly); accept = apply; deadline = DateTime.UtcNow.AddSeconds(20);
                var baseline = devices[choice.SelectedIndex].Read();
                if (baseline == null) { StopListen("Controller unavailable. Reconnect it and reopen setup."); return; }
                learner.Observe(baseline);
                listening.Text = "Listening · " + action + (buttonsOnly ? ": press one joystick button." : ": centre first, then move one axis (including twist/yaw), POV direction or press one button.") + " Esc cancels · 20 seconds.";
            }
            choice.SelectionChanged += (s, e) => StopListen("Controller changed. Choose Detect again.");
            var arm = SetupUi.Entry(devicePanel, "Arm / pause button (leave unbound in the game)", 12);
            arm.IsReadOnly = true; arm.Text = profile.ArmButton ?? "button 12";
            SetupUi.Button(devicePanel, "Detect arm/pause button", () => BeginListen("arm/pause", true, value => arm.Text = value));
            SetupUi.Button(devicePanel, "Cancel listening", () => StopListen("Listening cancelled; mappings unchanged."));
            var threshold = SetupUi.Slider(devicePanel, "Axis activation", profile.Binds.FirstOrDefault()?.Threshold ?? .45, .2, .95, .05);
            var mapPanel = new StackPanel(); panel.Children.Add(SetupUi.Card(mapPanel));
            SetupUi.Text(mapPanel, "2 · Detect the control for each action", true);
            SetupUi.Text(mapPanel, "Detect listens only to the selected controller. Click a key field and press the game's keyboard key to capture it. Clear a key with × to leave the action unused. Verify the game's actual crane bindings; setup cannot read them automatically.");
            if (game.Id == "snowrunner") SetupUi.Text(mapPanel, "Grab crane: Space grabs/releases the claw; 5 toggles anchors, H hides the HUD and Escape exits (as shown in your game's HUD). Cable-winch actions may not apply to a grab crane. New actions stay unassigned until you Detect a physical control. Pause the mapper after leaving crane mode.");
            var table = new Grid { Margin = new Thickness(0, 8, 0, 8) }; mapPanel.Children.Add(table);
            table.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (int width in new[] { 125, 90, 90, 35 }) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            var rows = new List<(StickBind binding, ComboBox input, TextBox key)>();
            var inputs = new[] { "x-", "x+", "y-", "y+", "z-", "z+", "r-", "r+", "u-", "u+", "v-", "v+", "pov up", "pov down", "pov left", "pov right" }
                .Concat(Enumerable.Range(1, 32).Select(n => "button " + n)).ToList();
            const string unassigned = "Not assigned";
            inputs.Insert(0, unassigned);
            int row = 0;
            void Cell(UIElement item, int column) { Grid.SetColumn(item, column); Grid.SetRow(item, row); table.Children.Add(item); }
            Button SmallButton(string text, string tip)
            {
                var button = new Button { Content = text, ToolTip = tip, Margin = new Thickness(3, 4, 3, 4), Padding = new Thickness(7, 5, 7, 5), MinHeight = 32 };
                button.SetResourceReference(FrameworkElement.StyleProperty, "Flat"); return button;
            }
            void AddActionRow(StickBind binding)
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Cell(new TextBlock { Text = CraneProfiles.ActionLabel(binding.Note) ?? binding.Input, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 10, 8) }, 0);
                var input = new ComboBox { ItemsSource = inputs, SelectedItem = binding.Input ?? unassigned, MaxDropDownHeight = 210, Margin = new Thickness(0, 4, 3, 4), MinHeight = 32 };
                var key = new TextBox { Text = binding.Key ?? "", IsReadOnly = true, Padding = new Thickness(7), Margin = new Thickness(3, 4, 3, 4), ToolTip = "Click here and press the keyboard key used by this crane action.", MinHeight = 32 };
                key.SetResourceReference(Control.BackgroundProperty, "Surface2"); key.SetResourceReference(Control.ForegroundProperty, "Text"); key.SetResourceReference(Control.BorderBrushProperty, "Line");
                var detect = SmallButton("Detect", "Listen for a button, axis direction, twist/yaw or POV direction.");
                detect.Click += (s, e) => BeginListen(binding.Note ?? binding.Input, false, value => input.SelectedItem = value, detect);
                key.PreviewKeyDown += (s, e) =>
                {
                    var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
                    e.Handled = true;
                    if (Output.Scan(pressed.ToString()).scan == 0) { listening.Text = "Unsupported key. Press another key."; return; }
                    StopListen("Keyboard key captured: " + pressed); key.Text = pressed.ToString();
                };
                var clear = SmallButton("×", "Leave this action unused"); clear.Click += (s, e) => key.Text = "";
                Cell(input, 1); Cell(detect, 2); Cell(key, 3); Cell(clear, 4); rows.Add((binding, input, key)); row++;
            }
            foreach (var binding in CraneProfiles.SetupActions(profile)) AddActionRow(binding);
            var extraName = SetupUi.Entry(mapPanel, "Another action (name from your game's HUD)", 60);
            SetupUi.Button(mapPanel, "Add action…", () =>
            {
                if (string.IsNullOrWhiteSpace(extraName.Text)) return;
                AddActionRow(new StickBind { Note = extraName.Text.Trim(), Device = profile.DeviceKind });
                extraName.Text = "";
            });
            SetupUi.Text(mapPanel, "3 · Keep one input route per action", true);
            SetupUi.Text(mapPanel, "Enter crane mode in the game, arm, then centre the stick. Pause before menus/rebinding. Avoid binding the same physical joystick action natively and as an emulated key. Prefer a supported native FarmStick profile when available.");
            var status = SetupUi.Text(panel, "Save backs up the previous map. Cancel leaves it unchanged. No input is sent to the game from this window.");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            timer.Tick += (s, e) =>
            {
                if (choice.SelectedIndex < 0 || choice.SelectedIndex >= devices.Count) { preview.Text = "No joystick found. Connect it and reopen setup."; return; }
                var device = devices[choice.SelectedIndex]; var input = device.Read();
                if (input == null) { StopListen("Selected controller disconnected; detection cancelled."); preview.Text = "Controller unavailable."; return; }
                preview.Text = device.AxisCount + " axes · " + device.ButtonCount + " buttons · " + device.HatCount + " POVs\n"
                    + string.Join("   ", input.Axes.Take(6).Select((v, i) => "XYZRUV"[i] + ": " + v.ToString("0.00")))
                    + "\nButtons down: " + string.Join(", ", Enumerable.Range(1, Math.Min(device.ButtonCount, 32)).Where(i => (input.Buttons & (1u << (i - 1))) != 0)) + " · POV: " + input.Pov;
                if (learner == null) return;
                if (DateTime.UtcNow >= deadline) { StopListen("No input captured in 20 seconds. Choose Detect to retry; centre the stick and use one control at a time."); return; }
                var found = learner.Observe(input);
                if (found != null) { var apply = accept; StopListen("Detected: " + found); apply(found); }
            };
            w.PreviewKeyDown += (s, e) => { if (learner != null && e.Key == Key.Escape) { StopListen("Listening cancelled; mappings unchanged."); e.Handled = true; } };
            w.Deactivated += (s, e) => StopListen("Setup lost focus. Detection paused; choose Detect to resume.");
            SetupUi.Button(panel, "Save crane controls", () =>
            {
                StopListen("Listening stopped.");
                if (choice.SelectedIndex < 0 || choice.SelectedIndex >= devices.Count) { status.Text = "Choose a connected joystick first."; return; }
                var device = devices[choice.SelectedIndex];
                var updated = new StickProfile { Game = game.Id, Mode = "crane", About = profile.About, Skip = profile.Skip,
                    DeviceName = device.Name, DeviceKey = device.Key, DeviceKind = device.Kind, ArmButton = arm.Text.Trim().ToLowerInvariant() };
                foreach (var item in rows.Where(r => !string.IsNullOrWhiteSpace(r.key.Text) && r.input.SelectedItem is string value && value != unassigned))
                    updated.Binds.Add(new StickBind { Device = device.Kind, Input = item.input.SelectedItem as string, Key = item.key.Text.Trim(), Threshold = threshold.Value, Note = item.binding.Note });
                var error = CraneProfiles.Validate(updated);
                if (error == null && updated.Binds.Any(b => Output.Scan(b.Key).scan == 0)) error = "A key is unknown. Click its field and press the intended keyboard key.";
                if (error == null && uint.TryParse(updated.ArmButton.Substring(7), out uint button) && button > Math.Min(device.ButtonCount, 32)) error = "Detect an arm button available on this joystick.";
                if (error != null) { status.Text = error; return; }
                try { CraneProfiles.Save(updated); saved = true; w.Close(); } catch (Exception ex) { status.Text = "Could not save: " + ex.Message; }
            }, true);
            SetupUi.Button(panel, "Cancel", () => w.Close());
            w.Closed += (s, e) => { timer.Stop(); foreach (var device in devices) device.Dispose(); }; timer.Start();
            w.ShowDialog(); return saved;
        }
    }
}
