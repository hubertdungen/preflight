using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Preflight.Core;

namespace Preflight
{
    public static class ForceGainWindow
    {
        public static void Show(Window owner, GameDef game)
        {
            var w = SetupUi.Window(owner, game.Name + " · Force feedback", out var panel);
            var scroll = (ScrollViewer)w.Content; w.Content = null;
            var layout = new DockPanel(); var footer = new StackPanel { Margin = new Thickness(24, 8, 24, 14) };
            DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer); layout.Children.Add(scroll); w.Content = layout;
            var intro = new StackPanel(); panel.Children.Add(SetupUi.Card(intro));
            SetupUi.Text(intro, "Force feedback · " + game.Name, true);
            SetupUi.Text(intro, "Optional force feedback boost · Experimental · Off by default");
            SetupUi.Text(intro, "Measure the signal the game sends before adding strength. Preflight keeps your Pit House / wheel software limit unchanged. This control is separate from centring force and head tracking.");
            var steps = new StackPanel();
            var guide = new Expander { Header = "Setup and measurement guide", Content = steps, Margin = new Thickness(0, 12, 10, 0), IsExpanded = false };
            guide.SetResourceReference(Control.ForegroundProperty, "Text");
            SetupUi.Text(steps, "1   Check the game's own settings", true);
            SetupUi.Text(steps, game.Id == "ets2" || game.Id == "ats" || game.Id == "assetto-corsa"
                ? "Try the game's native FFB gain first. Native gain is usually the simplest way to increase strength. Keep the hardware maximum at a comfortable level in your wheel software."
                : "Enable wheel force feedback in the game and check its native strength setting. In Pit House, keep the maximum torque at your chosen limit. Preflight never raises that setting.");
            SetupUi.Text(steps, "2   Measure a representative drive", true);
            SetupUi.Text(steps, "Select Measure, save, then launch through Preflight. Drive for at least 30 seconds with active FFB: include corners, bumps and rough surfaces. Quit the game, then return here. Measurement leaves the game's forces unchanged.");
            SetupUi.Text(steps, "3   Add strength only where there is room", true);
            SetupUi.Text(steps, "A complete measurement unlocks 100–200% within the measured headroom. New game versions, a different wheel or a measurement older than seven days require another drive. No captured data is never treated as zero force.");
            var controls = new StackPanel(); panel.Children.Add(SetupUi.Card(controls));
            SetupUi.Text(controls, "Your setting for " + game.Name, true);
            var p = ForceGain.Profile(game);
            var mode = SetupUi.Choice(controls, "On the next launch", new[] { "Off", "Measure only · original forces", "Boost · measured headroom required" }, p.Mode == "Measure" ? 1 : p.Mode == "Boost" ? 2 : 0);
            var slider = SetupUi.Slider(controls, "Force signal (%)", Math.Max(100, Math.Min(200, p.Percent)), 100, 200, 5);
            var status = SetupUi.Text(controls, "Checking the last measurement…");
            var meter = new ProgressBar { Minimum = 0, Maximum = 1, Height = 8, Margin = new Thickness(0, 8, 0, 8) }; controls.Children.Add(meter);
            meter.SetResourceReference(Control.BackgroundProperty, "Line"); meter.SetResourceReference(Control.ForegroundProperty, "Accent"); meter.BorderThickness = new Thickness(0);
            var details = SetupUi.Text(controls, "");
            panel.Children.Add(guide);
            var error = SetupUi.Text(footer, "Changes apply on the next launch. Games with anti-cheat and unlisted games are excluded.");
            var buttons = new WrapPanel(); footer.Children.Add(buttons);
            int limit = 100;
            void Refresh()
            {
                try
                {
                    ForceGain.Recover();
                    var exe = ForceGain.Exe(game); var wheel = ForceGain.CurrentWheel();
                    limit = ForceGain.Limit(game, exe, wheel, out var why); status.Text = why;
                    slider.IsEnabled = mode.SelectedIndex == 2 && limit > 100 && !game.IsRunning();
                    slider.Maximum = limit > 100 ? limit : 200; if (slider.Value > limit) slider.Value = limit;
                    var r = ForceGain.Last(game); meter.Value = r == null || double.IsNaN(r.Peak) ? 0 : Math.Max(0, Math.Min(1, r.Peak));
                    details.Text = r == null ? "No completed measurement yet." : $"Last drive: {r.ActiveSeconds:0.0}s active · command peak {r.Peak:P0} · near-limit samples {r.HighSamples}/{r.ActiveSamples} · unknown samples {r.UnknownSamples}\nConservative command-envelope estimate; physical torque in Nm is not measured.";
                }
                catch (Exception ex) { limit = 100; slider.IsEnabled = false; status.Text = "Measurement unavailable: " + ex.Message; }
            }
            mode.SelectionChanged += (s, e) => { slider.IsEnabled = mode.SelectedIndex == 2 && limit > 100 && !game.IsRunning(); };
            SetupUi.Button(buttons, "Save for this game", () =>
            {
                if (game.IsRunning()) { error.Text = "Close the game before changing this setting."; return; }
                if (mode.SelectedIndex == 2 && limit <= 100) { error.Text = "Choose Measure first. Boost needs a complete measurement with headroom."; return; }
                if (Settings.Current.ForceGain == null) Settings.Current.ForceGain = new Dictionary<string, ForceGainProfile>();
                Settings.Current.ForceGain[game.Id] = new ForceGainProfile { Mode = mode.SelectedIndex == 1 ? "Measure" : mode.SelectedIndex == 2 ? "Boost" : "Off", Percent = (int)slider.Value };
                Settings.Current.Save(); w.Close();
            }, true);
            SetupUi.Button(buttons, "Refresh measurement", Refresh);
            SetupUi.Button(buttons, "Logs", () => Shell.Open(Paths.Logs));
            SetupUi.Button(buttons, "Close", () => w.Close());
            Refresh();
            w.ShowDialog();
        }
    }
}
