using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Preflight.Core;

namespace Preflight
{
    public partial class App : Application
    {
        private static Mutex _single;

        protected override void OnStartup(StartupEventArgs e)
        {
            var args = e.Args.Select(a => a.ToLowerInvariant()).ToList();

            // Command-line helpers (no window)
            if (args.Contains("--self-test") || args.Contains("--selftest") || args.Contains("--self-test-synthetic"))
            {
                int i = Math.Max(args.IndexOf("--self-test-synthetic"), Math.Max(args.IndexOf("--self-test"), args.IndexOf("--selftest")));
                var report = e.Args.Length > i + 1 ? e.Args[i + 1] : Path.Combine(Path.GetTempPath(), "preflight-selftest.txt");
                Shutdown(SelfTest.Run(report, args.Contains("--self-test-synthetic")));
                return;
            }
            if (args.Contains("--restore-displays"))
            {
                try { Sessions_RecoverQuiet(); Shutdown(0); }
                catch (Exception ex) { Log.Error(ex.Message); MessageBox.Show(ex.Message, "Preflight", MessageBoxButton.OK, MessageBoxImage.Error); Shutdown(1); }
                return;
            }

            // Started by the copy that just updated itself: wait for it to close before taking over.
            int au = args.IndexOf("--after-update");
            if (au >= 0)
            {
                int.TryParse(e.Args.Length > au + 1 ? e.Args[au + 1] : "", out var oldPid);
                SelfUpdate.AfterUpdate(oldPid, AppInfo.ExePath);
                Preflight.MainWindow.UpdatedFrom = e.Args.Length > au + 2 ? e.Args[au + 2] : "an older version";
            }

            // Demo runs change nothing, so they may open next to a running Preflight.
            bool demo = args.Contains("--demo") || args.Contains("--demo-launch") || args.Contains("--demo-tour") || args.Contains("--demo-page") || args.Contains("--demo-rudder") || args.Contains("--demo-guide") || args.Contains("--demo-suggest") || args.Contains("--demo-ffb");
            bool first = true;
            if (!demo) _single = new Mutex(true, @"Local\DLForge.Preflight", out first);
            if (!first)
            {
                // Already open: bring that window to the front instead of starting a second copy.
                var me = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                    if (p.Id != me.Id && p.MainWindowHandle != IntPtr.Zero)
                    {
                        if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, Native.SW_RESTORE);
                        Native.SetForegroundWindow(p.MainWindowHandle);
                    }
                Shutdown(0);
                return;
            }

            string lastError = null; DateTime lastErrorAt = DateTime.MinValue; int repeats = 0; bool showing = false;
            DispatcherUnhandledException += (s, ex) =>
            {
                ex.Handled = true;
                // The same error over and over (Windows out of handles throws on every timer) is logged once a minute and shown once.
                var key = ex.Exception.GetType().FullName + ": " + ex.Exception.Message;
                if (key == lastError && DateTime.UtcNow - lastErrorAt < TimeSpan.FromMinutes(1)) { repeats++; return; }
                if (repeats > 0) Log.Error($"The unexpected error before this line happened {repeats} more time(s).");
                bool again = key == lastError;
                lastError = key; lastErrorAt = DateTime.UtcNow; repeats = 0;
                Log.Error("Unexpected: " + ex.Exception);
                if (again || showing) return;
                showing = true;
                try { MessageBox.Show(ex.Exception.Message + "\n\nDetails are in the Preflight log.", "Preflight", MessageBoxButton.OK, MessageBoxImage.Warning); }
                catch { }
                finally { showing = false; }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, ex) => Log.Error("Fatal: " + ex.ExceptionObject);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, ex) => { Log.Error("Background: " + ex.Exception); ex.SetObserved(); };

            // Demo helpers for screenshots: --demo <game> opens that game's page at Known issues;
            // --demo-launch <game> plays the launch screen with sample steps (nothing is started or changed).
            // --demo-page <game> opens that game's page at the top.
            foreach (var flag in new[] { "--demo", "--demo-launch", "--demo-page", "--demo-rudder", "--demo-guide", "--demo-suggest", "--demo-ffb" })
            {
                int i = args.IndexOf(flag);
                if (i >= 0 && e.Args.Length > i + 1) { Preflight.MainWindow.DemoGame = args[i + 1]; Preflight.MainWindow.DemoLaunch = flag == "--demo-launch"; Preflight.MainWindow.DemoTop = flag != "--demo" && flag != "--demo-launch"; Preflight.MainWindow.DemoPanel = flag; }
            }
            // --demo-tour walks through the library, a game page, its known issues and the launch screen (for the video).
            if (args.Contains("--demo-tour")) Preflight.MainWindow.DemoGame = "tour";
            Preflight.MainWindow.StartedWithWindows = args.Contains(Installer.StartupArg);

            base.OnStartup(e);
            ApplyTheme(Settings.Current.Theme);
            Log.Info($"Preflight {AppInfo.Version} started from {AppInfo.ExePath}." + (Preflight.MainWindow.UpdatedFrom != null ? $" Updated from {Preflight.MainWindow.UpdatedFrom}." : ""));
            if (au < 0) SelfUpdate.Tidy(AppInfo.ExePath);   // a .old copy left by an update
            try
            {
                Log.Info($"Windows {Environment.OSVersion.Version}; graphics: {Gpu.Describe()}; monitors: {string.Join("; ", Displays.Snapshot())}.");
                int gone = Log.Tidy();
                if (gone > 0) Log.Info($"Deleted {gone} old log file(s) (logs are kept {Log.KeepDays} days).");
            }
            catch (Exception ex) { Log.Warn("Log housekeeping: " + ex.Message); }
            new MainWindow().Show();
        }

        private static void Sessions_RecoverQuiet() => Session.Recover();

        // ---------- themes ----------

        public static bool IsDark { get; private set; }
        public static event Action ThemeChanged;

        /// <summary>light | dark | system. Swaps the colour dictionary; everything uses DynamicResource, so it is live.</summary>
        public static void ApplyTheme(string theme)
        {
            bool dark = theme == "dark" || (theme == "system" && !WindowsUsesLightTheme());
            var dict = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml") };
            var merged = Current.Resources.MergedDictionaries;
            if (merged.Count > 0) merged[0] = dict; else merged.Add(dict);
            IsDark = dark;
            ThemeChanged?.Invoke();
        }

        public static bool WindowsUsesLightTheme()
        {
            try { return !(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v) || v != 0; }
            catch { return true; }
        }
    }
}
