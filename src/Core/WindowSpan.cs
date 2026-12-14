using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>Thrown when the user (or the game launcher) ends a session before the game started. Not an error.</summary>
    public sealed class SessionCancelledException : Exception { public SessionCancelledException(string m) : base(m) { } }

    public sealed class WaitOptions
    {
        public string[] ProcessNames;          // game process names without .exe
        public Func<Process> Finder;           // overrides ProcessNames (e.g. any window under the install folder)
        public string[] LauncherNames;         // launcher process names (no time limit while one runs)
        public int IdleSeconds = 240;          // limit while neither launcher nor game runs
        public int LauncherGraceSeconds = 30;  // after a launcher closes without starting the game
        public int LauncherIdleSeconds;        // >0: end the wait when only the launcher stays open this long (back in it after a drive)
        public bool WaitForResponsiveWindow;   // a startup window alone does not mean it is safe to resize
    }

    /// <summary>Finds a game's window and keeps it on the requested rectangle through normal top-level window APIs.</summary>
    public static class WindowSpan
    {
        /// <summary>
        /// Set by "Fit to the screens again" (the button, or Ctrl+Alt+F in game): the watch puts the game window back at once, even
        /// after it stopped correcting a game that kept moving it. For a window that snapped to one monitor or got its frame back.
        /// </summary>
        public static readonly AutoResetEvent RefitRequested = new AutoResetEvent(false);
        /// <summary>True while a triple session keeps a game window in place, so a refit has a window to act on.</summary>
        public static volatile bool Watching;

        public static Process FindProcess(string[] names)
        {
            Process first = null;
            foreach (var n in names)
                foreach (var p in Process.GetProcessesByName(n))
                {
                    try
                    {
                        if (p.HasExited) continue;
                        // BeamNG.drive runs about six processes of one name and only one has a window (the rest draw its menus):
                        // taking the first one waited for a window that never came (2026-12-13).
                        if (MainWindow(p.Id) != IntPtr.Zero) return p;
                        if (first == null) first = p;
                    }
                    catch { }
                }
            return first;
        }

        private static readonly System.Text.RegularExpressions.Regex Helper = new System.Text.RegularExpressions.Regex(
            "launcher|crash|report|helper|setup|redist|anticheat|easyanticheat|battleye|service|watchdog|update|unins", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>A windowed process whose executable lives under the game folder (for games whose exe name is unknown).</summary>
        public static Process FindUnder(string dir, string[] excludeNames)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            var root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (Helper.IsMatch(p.ProcessName) || (excludeNames != null && excludeNames.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase))) continue;
                    var path = Native.ProcessPath(p.Id);
                    if (path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && MainWindow(p.Id) != IntPtr.Zero) return p;
                }
                catch { }
            }
            return null;
        }

        public static bool AnyRunning(string[] names) => names != null && names.Any(n => Process.GetProcessesByName(n).Length > 0);

        /// <summary>Largest visible, unowned top-level window of the process.</summary>
        public static IntPtr MainWindow(int pid)
        {
            IntPtr best = IntPtr.Zero; long bestArea = -1;
            Native.EnumWindows((h, l) =>
            {
                Native.GetWindowThreadProcessId(h, out uint wp);
                if (wp != pid || !Native.IsWindowVisible(h) || Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;
                if (!Native.GetWindowRect(h, out var r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea && area > 100 * 100) { best = h; bestArea = area; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        public static Rect GetRect(IntPtr hwnd) =>
            Native.IsWindow(hwnd) && Native.GetWindowRect(hwnd, out var r) ? new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

        /// <summary>
        /// Waits for the game window. No time limit while a launcher is open (patching, logging in, waiting
        /// for Play) or while the game process is loading. A launcher closed without the game cancels.
        /// </summary>
        public static (Process proc, IntPtr hwnd) WaitForWindow(WaitOptions o, CancellationToken ct, Action<string> status)
        {
            var deadline = DateTime.Now.AddSeconds(o.IdleSeconds);
            var lastNote = DateTime.MinValue; bool sawLauncher = false; DateTime? launcherGone = null, launcherOnly = null;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var p = o.Finder != null ? o.Finder() : FindProcess(o.ProcessNames);
                if (p != null)
                {
                    var h = MainWindow(p.Id);
                    if (h != IntPtr.Zero && (!o.WaitForResponsiveWindow || !Native.IsHungAppWindow(h))) return (p, h);
                }
                bool launcher = AnyRunning(o.LauncherNames);
                if (launcher || p != null)
                {
                    sawLauncher |= launcher; launcherGone = null; deadline = DateTime.Now.AddSeconds(o.IdleSeconds);
                    // A launcher that stays open (or sits in the tray) would otherwise keep the session, and the changed monitors, for hours.
                    if (p != null) launcherOnly = null;
                    else if (launcherOnly == null) launcherOnly = DateTime.Now;
                    else if (o.LauncherIdleSeconds > 0 && (DateTime.Now - launcherOnly.Value).TotalSeconds >= o.LauncherIdleSeconds)
                    {
                        status($"The launcher has been open {Math.Max(1, o.LauncherIdleSeconds / 60)} minute(s) without the game, so the session ends here and everything goes back. Press Triple screen again for the next drive.");
                        throw new SessionCancelledException("The launcher stayed open without the game.");
                    }
                    if ((DateTime.Now - lastNote).TotalSeconds >= 30)
                    {
                        status(p != null ? (o.WaitForResponsiveWindow
                            ? "Game process detected… waiting for a responsive window before resizing. Loading/menu readiness is not verified."
                            : "Game is starting… waiting for its window.") : "Launcher is open (updating or waiting for Play)… waiting for the game.");
                        lastNote = DateTime.Now;
                    }
                }
                else if (sawLauncher)
                {
                    if (launcherGone == null) launcherGone = DateTime.Now;
                    else if ((DateTime.Now - launcherGone.Value).TotalSeconds >= o.LauncherGraceSeconds)
                        throw new SessionCancelledException("The launcher was closed without starting the game.");
                }
                else if (DateTime.Now >= deadline)
                {
                    throw new TimeoutException($"The game did not start within {o.IdleSeconds} seconds.");
                }
                Thread.Sleep(1000);
            }
        }

        public static void Place(IntPtr hwnd, Rect target, bool removeBorders)
        {
            var prev = Native.SetThreadDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            try
            {
                if (removeBorders)
                {
                    long style = Native.GetStyle(hwnd);
                    long mask = Native.WS_CAPTION | Native.WS_THICKFRAME | Native.WS_SYSMENU | Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX;
                    if ((style & mask) != 0) Native.SetStyle(hwnd, style & ~mask);
                }
                Native.ShowWindow(hwnd, Native.SW_RESTORE);
                if (!Native.SetWindowPos(hwnd, IntPtr.Zero, target.X, target.Y, target.Width, target.Height,
                        Native.SWP_NOZORDER | Native.SWP_NOOWNERZORDER | Native.SWP_FRAMECHANGED | Native.SWP_SHOWWINDOW))
                    throw new InvalidOperationException($"Windows refused to move the game window (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}).");
            }
            finally { if (prev != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(prev); }
        }

        /// <summary>
        /// Re-applies the rectangle while the game settles (renderers often recreate or resize their window
        /// at startup). Bounded: stops instead of fighting a game that keeps changing it.
        /// </summary>
        /// <summary>Title bar or sizing border (a game told it is on one wide monitor sizes its window right but keeps the frame).</summary>
        public static bool HasFrame(IntPtr hwnd) => (Native.GetStyle(hwnd) & (Native.WS_CAPTION | Native.WS_THICKFRAME)) != 0;

        public static IntPtr Stabilize(Process p, IntPtr hwnd, Rect target, int seconds, int maxCorrections, CancellationToken ct, Action<string> status, bool refocus = false)
        {
            int corrections = 0, frameFixes = 0; var until = DateTime.Now.AddSeconds(seconds); bool refocused = !refocus;
            while (DateTime.Now < until)
            {
                ct.ThrowIfCancellationRequested();
                p.Refresh();
                if (p.HasExited) throw new InvalidOperationException("The game closed before its window settled.");
                var h = MainWindow(p.Id);
                if (h != IntPtr.Zero && h != hwnd) { status("The game recreated its window; following it."); hwnd = h; }
                if (!Native.IsWindow(hwnd) || Native.IsHungAppWindow(hwnd)) { Thread.Sleep(750); continue; }
                var r = GetRect(hwnd);
                if (r != null && !r.Close(target, 2))
                {
                    if (++corrections > maxCorrections) throw new InvalidOperationException($"The game kept resizing its window ({maxCorrections} corrections). Stopped to avoid a tug of war.");
                    try { Place(hwnd, target, true); }
                    catch (InvalidOperationException) when (!Native.IsWindow(hwnd) || p.HasExited) { continue; }
                    status($"Window placed at {target} (correction {corrections}).");
                    if (!refocused) { Thread.Sleep(500); refocused = Refocus(hwnd); }   // only the first move, while the player is in the menus
                }
                else if (r != null && frameFixes < 5 && HasFrame(hwnd))
                {
                    // Right size, but with a title bar: take the frame off (a few times at most, never a tug of war).
                    try { Place(hwnd, target, true); }
                    catch (InvalidOperationException) when (!Native.IsWindow(hwnd) || p.HasExited) { continue; }
                    status(++frameFixes == 1 ? "Took the title bar off the game window." : $"Took the title bar off again ({frameFixes}).");
                }
                Thread.Sleep(750);
            }
            return hwnd;
        }

        /// <summary>
        /// Tells the window it lost and got back the focus, the messages Alt+Tab brings, without moving the focus anywhere: a
        /// game that hides the mouse and keeps it to its window sets that up again for the new size. Only when that window is
        /// the one in front (the player is looking at it). True when the messages went through.
        /// </summary>
        public static bool Refocus(IntPtr hwnd)
        {
            const uint WM_ACTIVATE = 0x0006, WM_ACTIVATEAPP = 0x001C, SMTO_ABORTIFHUNG = 0x0002;
            if (hwnd == IntPtr.Zero || Native.GetForegroundWindow() != hwnd) return false;
            bool Send(uint msg, int w) => Native.SendMessageTimeout(hwnd, msg, (IntPtr)w, IntPtr.Zero, SMTO_ABORTIFHUNG, 1000, out _) != IntPtr.Zero;
            bool ok = Send(WM_ACTIVATE, 0) & Send(WM_ACTIVATEAPP, 0);
            Thread.Sleep(150);
            ok &= Send(WM_ACTIVATEAPP, 1) & Send(WM_ACTIVATE, 1);
            Log.Info(ok ? "Told the game its window got the focus back, as Alt+Tab does, so it shows the mouse for the new size."
                        : "The game did not take the focus messages after its window was spread; Alt+Tab does the same by hand.");
            return true;
        }

        /// <summary>Keeps an eye on the window until the game exits (some games re-apply their resolution mid-session).</summary>
        public static void Watch(Process p, IntPtr hwnd, Rect target, bool correct, CancellationToken ct, Action<string> status)
        {
            int consecutive = 0;
            RefitRequested.Reset();   // a press from before this drive must not move the new window
            Watching = correct;
            try
            {
                while (true)
                {
                    if (ct.IsCancellationRequested) return;
                    try { p.Refresh(); if (p.HasExited) return; } catch { return; }
                    if (correct)
                    {
                        var h = MainWindow(p.Id);
                        if (h != IntPtr.Zero) hwnd = h;
                        var r = GetRect(hwnd);
                        if (r != null && !Native.IsHungAppWindow(hwnd) && r.Width > 300 && (!r.Close(target, 2) || HasFrame(hwnd)))
                        {
                            if (++consecutive <= 5) { try { Place(hwnd, target, true); status("Window drifted; put it back."); } catch { } }
                        }
                        else consecutive = 0;
                    }
                    // Waits on the refit button instead of the process: an exit is seen on the next turn, at most 2 s later.
                    if (RefitRequested.WaitOne(2000) && correct && !ct.IsCancellationRequested)
                    {
                        consecutive = 0;   // corrections start over after a fit asked for by hand
                        Refit(p, hwnd, target, status);
                    }
                }
            }
            finally { Watching = false; }
        }

        /// <summary>
        /// One fit asked for by the player: the window back on the row without its frame, brought to the front, then the focus
        /// messages Alt+Tab sends so the game sets its mouse and picture up again for that size.
        /// </summary>
        public static bool Refit(Process p, IntPtr hwnd, Rect target, Action<string> status, bool toFront = true)
        {
            try { p.Refresh(); if (p.HasExited) return false; } catch { return false; }
            var h = MainWindow(p.Id);
            if (h != IntPtr.Zero) hwnd = h;
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) { status("Fit again: the game has no window to move right now."); return false; }
            if (Native.IsHungAppWindow(hwnd)) { status("Fit again: the game is not responding right now. Try again in a moment."); return false; }
            try { Place(hwnd, target, true); }
            catch (InvalidOperationException ex) { status("Fit again: " + ex.Message); return false; }
            if (toFront) { Native.SetForegroundWindow(hwnd); Thread.Sleep(300); Refocus(hwnd); }
            status($"Fitted {p.ProcessName} to {target} again.");
            return true;
        }

        public static bool SameFile(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
}
