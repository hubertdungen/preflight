using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Preflight.Core;

namespace Preflight
{
    public static class DeviceProfilesWindow
    {
        public static void OpenSoftware(Window owner, GameDef game)
        {
            var profiles = DeviceProfiles.ForGame(game).Where(p => p.Enabled).ToList();
            if (profiles.Count == 0) return;
            var w = SetupUi.Window(owner, "Open controller software", out var panel); w.Height = 390;
            SetupUi.Text(panel, "Select the controller software", true);
            SetupUi.Text(panel, "Opening the software does not confirm that its preset was applied.");
            var choice = SetupUi.Choice(panel, "Controller", profiles.Select(p => p.DeviceName + " · " + (p.PresetName ?? "No preset selected")));
            var status = SetupUi.Text(panel, "");
            SetupUi.Button(panel, "Open", () => { try { DeviceProfiles.OpenSoftware(profiles[choice.SelectedIndex]); w.Close(); } catch (Exception ex) { status.Text = ex.Message; } }, true);
            SetupUi.Button(panel, "Close", () => w.Close()); w.ShowDialog();
        }
        public static void Show(Window owner, GameDef game)
        {
            var w = SetupUi.Window(owner, game.Name + " · Controller profiles", out var panel);
            var scroll = (ScrollViewer)w.Content; w.Content = null;
            var layout = new DockPanel(); var footer = new StackPanel { Margin = new Thickness(24, 8, 24, 14) };
            DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer); layout.Children.Add(scroll); w.Content = layout;
            var intro = new StackPanel(); panel.Children.Add(SetupUi.Card(intro));
            SetupUi.Text(intro, "Your controls, ready for " + game.Name, true);
            SetupUi.Text(intro, "Optional · Per game · Off by default");
            SetupUi.Text(intro, "Associate existing presets with a wheel, HOTAS or another controller. Preflight shows the expected preset when you press Play and can open its software. Complete-preset loading is not verified for Pit House 1.4.2.7; it is never reported as applied.");
            SetupUi.Text(intro, "Profiles stay in the manufacturer's software. No preset is overwritten, no torque limit is raised, and the FFB amplifier, screens and OpenTrack keep their own settings.");
            var bindings = Json.Read<List<DeviceProfileBinding>>(Json.Write(DeviceProfiles.ForGame(game)));
            List<Controller> devices; try { devices = DeviceProfiles.CurrentControllers(); } catch { devices = new List<Controller>(); }
            foreach (var b in bindings) if (DeviceProfiles.ValidId(b.DeviceId) && !devices.Any(d => string.Equals(d.VidPid, b.DeviceId, StringComparison.OrdinalIgnoreCase))) devices.Add(new Controller { Name = b.DeviceName + " (not detected)", VidPid = b.DeviceId });
            var library = DeviceProfiles.Providers[0].Presets().ToList();
            DeviceProfileBinding NewProfile()
            {
                var d = devices.FirstOrDefault(x => (x.VidPid ?? "").StartsWith("VID_346E", StringComparison.OrdinalIgnoreCase)) ?? devices.FirstOrDefault();
                var b = new DeviceProfileBinding { DeviceId = d?.VidPid, DeviceName = d?.Name };
                var p = library.FirstOrDefault(x => x.Official && x.Model == "R5" && x.GameId == 22);
                if (p != null && new[] { "snowrunner", "roadcraft", "ets2" }.Contains(game.Id))
                { b.PresetName = p.Name; b.PresetFile = p.File; b.PresetHash = p.Hash; b.IsFallback = game.Id != "ets2"; }
                return b;
            }
            var card = new StackPanel(); panel.Children.Add(SetupUi.Card(card));
            SetupUi.Text(card, "1   Controllers for this game", true);
            var list = new ListBox { MinHeight = 65, MaxHeight = 110, ItemsSource = bindings };
            list.SetResourceReference(Control.ForegroundProperty, "Text"); list.SetResourceReference(Control.BackgroundProperty, "Surface2"); card.Children.Add(list);
            var row = new WrapPanel(); card.Children.Add(row);
            DeviceProfileBinding current = null; bool loading = false;
            SetupUi.Text(card, "2   Expected preset", true);
            var enabled = SetupUi.Check(card, "Enable this association on Play", false);
            var device = SetupUi.Choice(card, "Controller", new[] { "Choose a controller" }.Concat(devices.Select(d => d.Name + " · " + d.VidPid)));
            var provider = SetupUi.Choice(card, "Manufacturer software", DeviceProfiles.Providers.Select(p => p.Name));
            var models = new[] { "All models" }.Concat(library.Select(p => p.Model).Distinct().OrderBy(s => s)).ToList();
            var model = SetupUi.Choice(card, "MOZA base model (library filter)", models);
            var factory = SetupUi.Choice(card, "Existing factory preset", new[] { "Choose an existing preset" });
            var hint = SetupUi.Text(card, "");
            var name = SetupUi.Entry(card, "Expected preset name", 200);
            var file = SetupUi.Entry(card, "Existing preset file (optional for other software)", 1024); file.IsReadOnly = true;
            var software = SetupUi.Entry(card, "Controller software (.exe)", 1024); software.IsReadOnly = true;
            var start = SetupUi.Check(card, "Also open the controller software when launching (does not select a preset)", false);
            var status = SetupUi.Text(footer, "Choose an existing preset. Native Auto-Load must be configured and verified in the manufacturer's software.");
            var buttons = new WrapPanel(); footer.Children.Add(buttons);
            List<DevicePreset> shown = new List<DevicePreset>();
            var editorButtons = new List<Control>();
            void RefreshFactory()
            {
                bool old = loading; loading = true;
                var family = model.SelectedIndex > 0 ? models[model.SelectedIndex] : null;
                shown = library.Where(p => p.Official && (family == null || p.Model == family)).ToList();
                factory.ItemsSource = new[] { "Choose an existing preset" }.Concat(shown.Select(p => p.Name)).ToList();
                factory.SelectedIndex = current == null ? 0 : shown.FindIndex(p => p.File == current.PresetFile) + 1;
                bool dedicated = shown.Any(p => (game.Id == "ets2" && p.GameId == 22) || (game.Id == "assetto-corsa" && p.GameId == 1));
                hint.Text = dedicated ? "Factory presets are read from your existing Pit House library; selecting one here does not apply it." : "No dedicated factory preset was identified for this game/model. Another game's preset is not selected automatically.";
                loading = old;
            }
            void Update()
            {
                if (loading || current == null) return;
                current.Enabled = enabled.IsChecked == true; current.Provider = DeviceProfiles.Providers[Math.Max(0, provider.SelectedIndex)].Id;
                if (device.SelectedIndex > 0) { var d = devices[device.SelectedIndex - 1]; current.DeviceId = d.VidPid; current.DeviceName = d.Name.Replace(" (not detected)", ""); }
                current.PresetName = name.Text; current.SoftwareExe = software.Text; current.StartSoftware = start.IsChecked == true;
            }
            void Load()
            {
                loading = true; current = list.SelectedItem as DeviceProfileBinding;
                enabled.IsEnabled = device.IsEnabled = provider.IsEnabled = model.IsEnabled = factory.IsEnabled = name.IsEnabled = start.IsEnabled = current != null;
                foreach (var b in editorButtons) b.IsEnabled = current != null;
                if (current != null)
                {
                    enabled.IsChecked = current.Enabled; device.SelectedIndex = devices.FindIndex(d => string.Equals(d.VidPid, current.DeviceId, StringComparison.OrdinalIgnoreCase)) + 1;
                    provider.SelectedIndex = current.Provider == "moza" ? 0 : 1;
                    name.Text = current.PresetName ?? ""; file.Text = current.PresetFile ?? ""; software.Text = DeviceProfiles.Software(current) ?? ""; start.IsChecked = current.StartSoftware;
                    var d = device.SelectedIndex > 0 ? devices[device.SelectedIndex - 1] : null;
                    var family = d == null ? null : new Wheel { Name = d.Name }.Model;
                    model.SelectedIndex = Math.Max(0, models.IndexOf(family)); RefreshFactory();
                }
                loading = false;
            }
            SetupUi.Button(row, "Add controller", () => { var b = NewProfile(); bindings.Add(b); list.Items.Refresh(); list.SelectedItem = b; Load(); });
            SetupUi.Button(row, "Remove association", () => { if (current == null) return; bindings.Remove(current); list.Items.Refresh(); list.SelectedIndex = bindings.Count > 0 ? 0 : -1; Load(); });
            editorButtons.Add(SetupUi.Button(card, "Choose controller software…", () => { var pick = new OpenFileDialog { Filter = "Applications (*.exe)|*.exe", CheckFileExists = true }; if (pick.ShowDialog(w) == true) { software.Text = pick.FileName; Update(); } }));
            editorButtons.Add(SetupUi.Button(card, "Choose another existing preset…", () =>
            {
                var pick = new OpenFileDialog { Filter = current?.Provider == "moza" ? "MOZA presets (*.mzpreset)|*.mzpreset" : "Existing profile files|*.*", CheckFileExists = true };
                if (pick.ShowDialog(w) != true) return;
                var p = current.Provider == "moza" ? DeviceProfiles.ReadMozaPreset(pick.FileName) : null;
                if (current.Provider == "moza" && p == null) { status.Text = "This file is not a recognised MOZA preset. Nothing was changed."; return; }
                current.PresetFile = pick.FileName; current.PresetHash = ForceGain.Hash(pick.FileName); file.Text = pick.FileName; name.Text = p?.Name ?? Path.GetFileNameWithoutExtension(pick.FileName); Update();
            }));
            editorButtons.Add(SetupUi.Button(card, "Open software", () => { Update(); try { DeviceProfiles.OpenSoftware(current); } catch (Exception ex) { status.Text = ex.Message; } }));
            list.SelectionChanged += (s, e) => Load();
            enabled.Checked += (s, e) => Update(); enabled.Unchecked += (s, e) => Update(); start.Checked += (s, e) => Update(); start.Unchecked += (s, e) => Update();
            name.TextChanged += (s, e) => Update(); device.SelectionChanged += (s, e) => { Update(); if (!loading && device.SelectedIndex > 0) { var family = new Wheel { Name = devices[device.SelectedIndex - 1].Name }.Model; model.SelectedIndex = Math.Max(0, models.IndexOf(family)); } };
            provider.SelectionChanged += (s, e) => { if (!loading && current != null) { current.Provider = DeviceProfiles.Providers[Math.Max(0, provider.SelectedIndex)].Id; software.Text = DeviceProfiles.Provider(current.Provider).FindSoftware() ?? ""; Update(); } };
            model.SelectionChanged += (s, e) => RefreshFactory();
            factory.SelectionChanged += (s, e) => { if (loading || current == null || factory.SelectedIndex <= 0) return; var p = shown[factory.SelectedIndex - 1]; current.PresetFile = p.File; current.PresetHash = p.Hash; current.IsFallback = (game.Id == "snowrunner" || game.Id == "roadcraft") && p.GameId == 22; file.Text = p.File; name.Text = p.Name; hint.Text = (current.IsFallback ? "Alternative truck preset, not a dedicated preset for this game. " : "") + (p.TorqueLimit.HasValue ? $"This preset includes a {p.TorqueLimit}% torque limit. Preflight does not apply it or change the current limit." : "Current torque limit is not changed by Preflight."); Update(); };
            SetupUi.Button(buttons, "Save game profiles", () =>
            {
                Update();
                if (bindings.Any(p => p.Enabled && !DeviceProfiles.ValidId(p.DeviceId))) { status.Text = "Choose the controller for each enabled association."; return; }
                if (Settings.Current.DeviceProfiles == null) Settings.Current.DeviceProfiles = new Dictionary<string, List<DeviceProfileBinding>>();
                Settings.Current.DeviceProfiles[game.Id] = bindings; Settings.Current.Save(); w.Close();
            }, true);
            SetupUi.Button(buttons, "Cancel", () => w.Close());
            if (bindings.Count == 0) bindings.Add(NewProfile()); list.Items.Refresh(); list.SelectedIndex = 0; Load();
            w.ShowDialog();
        }
    }
}
