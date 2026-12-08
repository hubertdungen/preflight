using System;
using System.IO;

namespace Preflight.Core
{
    /// <summary>
    /// Per-user install (no admin): %LOCALAPPDATA%\Programs\Preflight\Preflight.exe plus a Start menu shortcut.
    /// Windows 11 lets you pin it and drag it into a pinned folder such as "Gaming"; that last step is manual.
    /// </summary>
    public static class Installer
    {
        public static string InstalledExe => Path.Combine(Paths.InstallDir, "Preflight.exe");
        public static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Preflight.lnk");
        public static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Preflight.lnk");

        public static bool IsInstalled => File.Exists(InstalledExe) && File.Exists(StartMenuLink);
        public static bool RunningInstalled => WindowSpan.SameFile(AppInfo.ExePath, InstalledExe);

        /// <summary>Copies this exe into place (unless it already runs from there) and creates the shortcuts.</summary>
        public static string Install(bool desktopShortcut)
        {
            Directory.CreateDirectory(Paths.InstallDir);
            if (!RunningInstalled)
            {
                var tmp = InstalledExe + ".new";
                File.Copy(AppInfo.ExePath, tmp, true);
                if (File.Exists(InstalledExe)) File.Replace(tmp, InstalledExe, null);
                else File.Move(tmp, InstalledExe);
            }
            CreateShortcut(StartMenuLink, InstalledExe, "Triple-screen and HOTAS game launcher");
            if (desktopShortcut) CreateShortcut(DesktopLink, InstalledExe, "Triple-screen and HOTAS game launcher");
            Log.Info($"Installed to {InstalledExe}; Start menu shortcut {StartMenuLink}.");
            return InstalledExe;
        }

        public static void Uninstall()
        {
            foreach (var l in new[] { StartMenuLink, DesktopLink }) try { if (File.Exists(l)) File.Delete(l); } catch { }
            Log.Info("Shortcuts removed. Delete %LOCALAPPDATA%\\Programs\\Preflight after closing Preflight to remove the program itself.");
        }

        public static void CreateShortcut(string link, string target, string description)
        {
            var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
            dynamic shell = Activator.CreateInstance(type);
            try
            {
                dynamic s = shell.CreateShortcut(link);
                s.TargetPath = target;
                s.WorkingDirectory = Path.GetDirectoryName(target);
                s.IconLocation = target + ",0";
                s.Description = description;
                s.Save();
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }
    }
}
