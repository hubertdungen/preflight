using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Preflight.Core
{
    public static class AssettoLauncher
    {
        public static bool IsContentManager(string file)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !string.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
            var name = Path.GetFileNameWithoutExtension(file).Replace(" ", "");
            return string.Equals(name, "ContentManager", StringComparison.OrdinalIgnoreCase);
        }
        public static string Find()
        {
            var chosen = Settings.Current.ContentManagerExe;
            if (IsContentManager(chosen)) return chosen;
            foreach (var name in new[] { "Content Manager", "ContentManager" })
                foreach (var p in Process.GetProcessesByName(name))
                    try { var file = p.MainModule.FileName; if (IsContentManager(file)) return file; } catch { }
            var game = GameCatalog.Find("assetto-corsa")?.InstallDir();
            foreach (var dir in new[] { game, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Paths.Documents, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Content Manager") }.Where(d => d != null))
                foreach (var name in new[] { "Content Manager.exe", "ContentManager.exe" })
                { var file = Path.Combine(dir, name); if (IsContentManager(file)) return file; }
            return null;
        }
        public static bool TryLaunch(GameDef game)
        {
            if (game?.Id != "assetto-corsa" || !Settings.Current.UseContentManager) return false;
            var file = Find();
            if (file == null) { Log.Warn("Content Manager was not found. Starting Assetto Corsa through its normal launcher."); return false; }
            try
            {
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) });
                Log.Info("Opened Content Manager. Select a car and track, then press Drive; Preflight's existing screen/head-tracking session stays in charge.");
                return true;
            }
            catch (Exception ex) { Log.Warn("Content Manager could not open: " + ex.Message + " Using Assetto Corsa's normal launcher."); return false; }
        }
    }
}
