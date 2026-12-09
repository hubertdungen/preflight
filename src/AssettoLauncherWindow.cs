using System;
using System.Windows;
using Microsoft.Win32;
using Preflight.Core;

namespace Preflight
{
    public static class AssettoLauncherWindow
    {
        public static void Show(Window owner)
        {
            var w = SetupUi.Window(owner, "Assetto Corsa · Launcher", out var panel); w.Height = 520;
            SetupUi.Text(panel, "Choose how Assetto Corsa opens", true);
            SetupUi.Text(panel, "Optional · Off by default. Choose a car and track in your launcher, then press Drive. The existing triple-screen and OpenTrack settings are retained.");
            var enabled = SetupUi.Check(panel, "Open Content Manager when I press Play", Settings.Current.UseContentManager);
            var file = SetupUi.Entry(panel, "Content Manager executable", 1024); file.Text = AssettoLauncher.Find() ?? ""; file.IsReadOnly = true;
            var status = SetupUi.Text(panel, string.IsNullOrWhiteSpace(file.Text) ? "Content Manager was not detected. Locate your existing copy; Preflight does not install it." : "Existing Content Manager detected.");
            SetupUi.Button(panel, "Locate Content Manager…", () => { var pick = new OpenFileDialog { Filter = "Content Manager (*.exe)|*.exe", CheckFileExists = true }; if (pick.ShowDialog(w) == true) { if (!AssettoLauncher.IsContentManager(pick.FileName)) { status.Text = "Choose Content Manager.exe or ContentManager.exe."; return; } file.Text = pick.FileName; status.Text = "Existing executable selected."; } });
            SetupUi.Text(panel, "If Content Manager is missing or cannot open, the game falls back to its normal launcher. For experimental triple screen, close Content Manager before starting that session so it reads the prepared video settings.");
            SetupUi.Button(panel, "Save", () => { if (enabled.IsChecked == true && !AssettoLauncher.IsContentManager(file.Text)) { status.Text = "Locate Content Manager before enabling this option."; return; } Settings.Current.UseContentManager = enabled.IsChecked == true; Settings.Current.ContentManagerExe = file.Text; Settings.Current.Save(); w.Close(); }, true);
            SetupUi.Button(panel, "Cancel", () => w.Close()); w.ShowDialog();
        }
    }
}
