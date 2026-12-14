using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    /// <summary>Written before anything changes, deleted when everything is back. Survives crashes and power loss.</summary>
    public sealed class SessionState
    {
        public string GameId { get; set; }
        public string ModeId { get; set; }
        public string Started { get; set; }
        public string ConfigFile { get; set; }
        public Dictionary<string, string> ConfigOld { get; set; }
        public bool DisplaysChanged { get; set; }
        public string ToolId { get; set; }
        public Dictionary<string, int> ScaleRestore { get; set; }   // monitor -> scale % to put back (normal desktop modes only)

        public static SessionState Load() => Json.ReadFile<SessionState>(Paths.SessionState);
        public void Save() => Json.WriteFile(Paths.SessionState, this);
        public static void Clear() { try { File.Delete(Paths.SessionState); } catch { } }
    }

    public sealed class Session
    {
        public event Action<string> Status;
        private void Say(string s) { Log.Info(s); Status?.Invoke(s); }

        public Task Run(GameDef g, ModeDef m, CancellationToken ct) => Task.Run(() =>
        {
            var prev = Native.SetThreadDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            bool completed = false;
            // The game is already open (started by another launcher, a server client such as BeamMP, or by hand): only its
            // window and the monitors change. Nothing that is read when a game starts is prepared again under a running game.
            bool adopt = Adopts(m, g.IsRunning());
            try
            {
                if (adopt) Say($"{g.Name} is already running: Preflight fits its window to the screens and leaves head tracking, controllers and the game's settings as they are.");
                else {
                if (g.Id == "snowrunner")
                {
                    var hyperX = HyperXHid.Scan();
                    if (hyperX.Relevant) Say("HyperX notice: " + hyperX.Notice);
                }
                if (m.Kind != ModeKind.Bridge) DeviceProfiles.Prepare(g, Say);
                if (Settings.Current.StartsOpenTrack(g)) StartHeadTracking(g, ct);
                else if (SnowHeadTracking.Offered(g))
                {
                    try { SnowHeadTracking.Disable(g); }
                    catch (Exception ex) { Say("Camera helper cleanup warning: " + ex.Message + " The game will still start."); }
                }
                else if (CameraMods.For(g) != null)
                {
                    try { CameraMods.Disable(g); }
                    catch (Exception ex) { Say("Camera mod cleanup warning: " + ex.Message + " The game will still start."); }
                }
                if (m.Kind != ModeKind.Bridge && Settings.Current.StickKeysOn(g)) StickKeys.Start(g, Say);
                if (m.Kind != ModeKind.Bridge && Settings.Current.WheelForceOn(g)) WheelForce.Start(g, Say);
                if (m.Kind != ModeKind.Bridge) RudderMix.Start(g, Say);
                if (m.Kind != ModeKind.Bridge) ForceGain.Prepare(g, Say);
                if (g.BeforePlay != null && m.Kind != ModeKind.Bridge && !g.IsRunning())
                {
                    try { g.BeforePlay(g, Say); }
                    catch (Exception ex) { Log.Warn($"{g.Name}: preparing the game's settings failed: {ex.Message}"); }
                }
                if (g.Warning != null && m.Kind != ModeKind.Bridge)
                {
                    try { var w = g.Warning(g); if (w != null) Say($"{w.Value.title}. {w.Value.more}"); }
                    catch (Exception ex) { Log.Warn($"{g.Name}: checking the game's files failed: {ex.Message}"); }
                }
                }
                switch (m.Kind)
                {
                    case ModeKind.Play: PlayNormal(g); break;
                    case ModeKind.Bridge: OpenBridge(g, m, ct); break;
                    case ModeKind.ToolTriple: ToolTriple(g, m, ct); break;
                    case ModeKind.HubTriple: HubTriple(g, m, ct); break;
                }
                completed = true;
            }
            finally
            {
                if (!adopt && (!completed || ct.IsCancellationRequested))
                {
                    RudderMix.Stop();
                    _ = StickKeys.Stop(g.Id);
                }
                if (prev != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(prev);
            }
        }, CancellationToken.None);

        // ---------- head tracking ----------

        private void StartHeadTracking(GameDef g, CancellationToken ct)
        {
            try
            {
                if (SnowHeadTracking.Offered(g)) SnowHeadTracking.Ensure(g, Say, ct);
                if (CameraMods.For(g) != null) { CameraMods.Ensure(g, Say, ct); CameraMods.WatchDormant(g, Say, ct); }
                if (!OpenTrack.Installed) OpenTrack.Install(Say, ct).GetAwaiter().GetResult();
                var note = OpenTrack.PrepareAndStart(g);
                if (note != null) Say(note);
                OpenTrackHealth.Watch(g, ct);
            }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested) { Log.Warn($"Head tracking skipped: {ex.Message}"); }
            catch (Exception ex) when (!(ex is OperationCanceledException)) { Log.Warn($"Head tracking skipped: {ex.Message}"); }
        }

        // ---------- normal play ----------

        private void PlayNormal(GameDef g)
        {
            if (g.Reset != null)
            {
                var primary = Displays.Snapshot().FirstOrDefault(s => s.Primary);
                if (primary != null)
                {
                    try { var done = g.Reset.ResetIfWide(g, primary); if (done != null) Say(done); }
                    catch (Exception ex) { Log.Warn($"Could not reset the triple-screen settings: {ex.Message}"); }
                }
            }
            Say($"Starting {g.Name}…");
            g.Launch();
            if (g.LaunchHint != null) Say(g.LaunchHint(g));
        }

        // ---------- SB2 HOTAS bridge ----------

        private void OpenBridge(GameDef g, ModeDef m, CancellationToken ct)
        {
            var exe = Tools.EntryPath(m.Tool);
            if (exe == null) { Tools.Install(m.Tool, Say, ct).GetAwaiter().GetResult(); exe = Tools.EntryPath(m.Tool); }

            // Already open (from here, a shortcut or its own updater): bring that window forward, never a second copy.
            var open = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero)
                       ?? Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).FirstOrDefault();
            if (open != null)
            {
                if (open.MainWindowHandle != IntPtr.Zero)
                {
                    if (Native.IsIconic(open.MainWindowHandle)) Native.ShowWindow(open.MainWindowHandle, Native.SW_RESTORE);
                    Native.SetForegroundWindow(open.MainWindowHandle);
                }
                Say($"{m.Tool.Name} is already open: brought it to the front.");
                return;
            }

            exe = UpdateIfOld(m.Tool, ct) ?? exe;
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            Say($"{m.Tool.Name} opened. Use its Play button, or start the game here.");
        }

        /// <summary>
        /// Installs the newest release when the copy here is older (the bridge keeps its settings in %LOCALAPPDATA%,
        /// so nothing of yours is lost). Offline or GitHub slow: carries on with the copy you have.
        /// </summary>
        private string UpdateIfOld(ToolDef t, CancellationToken ct)
        {
            var have = Tools.InstalledVersion(t);
            if (have == null) return null;
            ReleaseInfo rel;
            try
            {
                using (var quick = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    quick.CancelAfter(TimeSpan.FromSeconds(8));
                    rel = Tools.Latest(t, quick.Token).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { Log.Info($"{t.Name}: update check skipped ({ex.Message})."); return null; }
            if (!Tools.IsNewer(rel.Tag, have)) return null;

            Say($"{t.Name} {have.TrimStart('v')} is out of date: updating to {rel.Tag.TrimStart('v')}…");
            try
            {
                var root = Tools.Install(t, Say, ct).GetAwaiter().GetResult();
                // A folder you picked by hand would still win over the new copy: point it at the new one.
                if (Settings.Current.ToolPath(t.Id) != null) { Settings.Current.ToolPaths[t.Id] = root; Settings.Current.Save(); }
                Tools.Forget();
                Say($"Your {t.Name} settings are kept (they live in %LOCALAPPDATA%, not next to the program). If it shows a green Update next to \"In-game mod\", click it before you play.");
                return Tools.EntryPath(t);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { Log.Warn($"{t.Name}: update failed, opening the copy you have ({ex.Message})."); return null; }
        }

        // ---------- triple screen through a companion tool ----------

        private void ToolTriple(GameDef g, ModeDef m, CancellationToken ct)
        {
            if (Tools.EntryPath(m.Tool) == null) Tools.Install(m.Tool, Say, ct).GetAwaiter().GetResult();
            if (g.IsRunning()) throw new InvalidOperationException($"Close {g.Name} first: the wide resolution is applied when the game starts.");
            TidyLeftovers(m);

            var state = new SessionState { GameId = g.Id, ModeId = m.Id, Started = DateTime.Now.ToString("s"), ToolId = m.Tool.Id };
            state.Save();
            try
            {
                SpanPlan plan = m.HubSwitchesDisplays ? PrepareDisplays(m, state) : null;
                string toolArgs = "";
                if (g.Id == "star-citizen")
                {
                    // The RSI Launcher can stay open for a long time (login, patching). Preflight writes USER.cfg,
                    // waits for the game window without a time limit while the launcher is open, and only then
                    // lets the wrapper place the window (-NoUserCfg: it must not write USER.cfg a second time).
                    plan = plan ?? Displays.PlanRow(Displays.Snapshot(), new SpanOptions { RequiredMonitors = m.RequiredMonitors });
                    if (!plan.Ok) throw new InvalidOperationException(plan.Problems[0]);
                    Say(StarCitizenUserCfg.Apply(g, plan.Target));
                    if (!GameCatalog.StartRsiLauncher()) throw new InvalidOperationException("RSI Launcher was not found.");
                    Say("Press LAUNCH in the RSI Launcher. Preflight waits as long as the launcher is open.");
                    WindowSpan.WaitForWindow(new WaitOptions { ProcessNames = g.Processes, LauncherNames = g.Launchers, IdleSeconds = 240 }, ct, Say);
                    toolArgs = "-NoUserCfg";
                }

                if (plan != null) LoadHint(g, plan);
                Say($"Running {m.Tool.Name}…");
                var lastLines = new Queue<string>();
                int code = Tools.Run(m.Tool, toolArgs, line =>
                {
                    lastLines.Enqueue(line); while (lastLines.Count > 6) lastLines.Dequeue();
                    Log.Write("TOOL", line);
                    Status?.Invoke(line);
                }, ct);
                Log.Info($"{m.Tool.Name} exited with code {code}.");
                if (code == 2) throw new SessionCancelledException("The launcher was closed before the game started.");
                if (code != 0) throw new InvalidOperationException($"{m.Tool.Name} stopped (code {code}): {lastLines.LastOrDefault(l => l.Contains("ERROR")) ?? lastLines.LastOrDefault() ?? "see its log"}");

                // Tools that only place the window (X4, Star Citizen) exit early: wait for the game to end.
                if (state.DisplaysChanged)
                {
                    var wait = new WaitOptions { ProcessNames = g.Processes, LauncherNames = g.Launchers, IdleSeconds = 240 };
                    Process p = WindowSpan.FindProcess(g.Processes);
                    if (p == null) { Say(g.LaunchHint?.Invoke(g) ?? "Waiting for the game…"); p = WindowSpan.WaitForWindow(wait, ct, Say).proc; }
                    Say($"{g.Name} is running. Monitors go back when it closes.");
                    while (!p.WaitForExit(1000)) ct.ThrowIfCancellationRequested();
                    Say($"{g.Name} closed.");
                }
            }
            finally { Cleanup(state, m.Tool, Say); }
        }

        // ---------- triple screen done by Preflight itself ----------

        /// <summary>Triple screen on a game that is already open takes that game as it is, instead of asking to close it.</summary>
        internal static bool Adopts(ModeDef m, bool running) => running && m.Kind == ModeKind.HubTriple;

        private void HubTriple(GameDef g, ModeDef m, CancellationToken ct)
        {
            var dir = g.InstallDir() ?? throw new InvalidOperationException($"{g.Name} is not installed.");
            bool adopt = g.IsRunning();
            TidyLeftovers(m);

            var state = new SessionState { GameId = g.Id, ModeId = m.Id, Started = DateTime.Now.ToString("s") };
            state.Save();
            ConfigGuard guard = null;
            try
            {
                var plan = PrepareDisplays(m, state);
                LoadHint(g, plan);
                if (g.Wide != null && !adopt)
                {
                    var file = g.Wide.FindFile(g) ?? throw new InvalidOperationException(g.Wide.MissingHint);
                    Files.Backup(file, g.Id);
                    state.ConfigFile = file; state.ConfigOld = g.Wide.PreviewOld(file, plan.Target); state.Save();
                    g.Wide.ApplyWide(file, plan.Target);
                    Say($"{g.Wide.Describe}: {plan.Target.Width}x{plan.Target.Height} windowed.");
                    if (g.Wide.Note != null) Say(g.Wide.Note);
                    if (g.Wide.LauncherRewrites) guard = new ConfigGuard(g.Wide, file, plan.Target, Say);
                }

                if (!adopt)
                {
                    Say($"Starting {g.Name}…");
                    g.Launch();
                    if (g.LaunchHint != null) Say(g.LaunchHint(g));
                }

                var wait = new WaitOptions { ProcessNames = g.Processes, LauncherNames = g.Launchers, IdleSeconds = 300,
                    WaitForResponsiveWindow = g.Id == "snowrunner" };
                if (g.Processes.Length == 0) wait.Finder = () => WindowSpan.FindUnder(dir, g.Launchers);
                for (int run = 0; ; run++)
                {
                    Process proc; IntPtr hwnd;
                    // Back in the launcher after a drive. Monitors changed: 20 minutes, then put things back. Monitors as they
                    // were: wait as long as the launcher is open. Content Manager stays open a long time while you pick a server,
                    // and ending the session then sent the next drive to one monitor (2026-12-14).
                    wait.LauncherIdleSeconds = run > 0 && MonitorsChanged(state) ? 20 * 60 : 0;
                    try { (proc, hwnd) = WindowSpan.WaitForWindow(wait, ct, Say); }
                    catch (SessionCancelledException) when (run > 0) { break; }   // launcher closed after a drive: done
                    var first = WindowSpan.GetRect(hwnd);
                    if (guard != null && first != null && first.Width < plan.Target.Width * 0.6)
                        Say($"{g.Name} opened at {first.Width}x{first.Height}, the launcher's own size: it read its settings before Preflight could put " +
                            $"{plan.Target.Width}x{plan.Target.Height} back. If the picture looks stretched, go back to the launcher and press Drive again.");
                    var narrowHint = g.Wide?.NarrowPictureHint;
                    if (!adopt && narrowHint != null && SpanHook.ActiveExe != null &&
                        !SpanHook.WaitForWidePicture(SpanHook.ActiveExe, proc, plan.Target, g.Name,
                                                     string.Format(narrowHint, $"{plan.Target.Width}x{plan.Target.Height}"), ct, Say))
                    {
                        // The game may go on in another process of the same name (it restarts itself, or shows an error box
                        // from a second copy): follow that one, and put things back only once none is left.
                        Thread.Sleep(1500);
                        if (WindowSpan.AnyRunning(g.Processes)) { Log.Info($"{g.Name}: process {proc.Id} ended, another one is running; following it."); continue; }
                        Say($"{g.Name} closed.");
                        break;
                    }
                    Say($"Found {proc.ProcessName}. Spreading its window to {plan.Target}…");
                    bool settled = true;
                    if (!adopt) hwnd = WindowSpan.Stabilize(proc, hwnd, plan.Target, 45, 25, ct, Say, refocus: g.Wide?.RefocusAfterMove == true);
                    else
                    {
                        // A game taken mid-play was not started with the wide size, so it may put its own window back. Then the
                        // session stays: the player switches the game to a window and presses Fit again.
                        try { hwnd = WindowSpan.Stabilize(proc, hwnd, plan.Target, 10, 8, ct, Say, refocus: true); }
                        catch (InvalidOperationException) when (!ct.IsCancellationRequested && WindowSpan.AnyRunning(g.Processes))
                        {
                            settled = false;
                            Say($"{g.Name} keeps putting its window back on one screen. In its video options pick Windowed (not Borderless or Fullscreen), " +
                                "then press Ctrl+Alt+F in the game, or \"Fit to the screens again\" here.");
                        }
                    }
                    if (settled && adopt) Native.SetForegroundWindow(hwnd);   // Preflight was in front when the button was pressed
                    if (settled) Say($"{g.Name} spans {plan.Target.Width}x{plan.Target.Height}. " + (g.Id == "snowrunner"
                        ? "Window positioned; intro, loading and menu are not verified. A prolonged black screen is under investigation."
                        : "Have a good one — everything goes back when you quit."));
                    var helperExe = SpanHook.ActiveExe;
                    var shown = proc;
                    if (helperExe != null) Task.Run(() => { try { SpanHook.WatchFps(helperExe, shown, g.Name, Say, ct); } catch (Exception ex) { Log.Warn("fps watch: " + ex.Message); } });
                    WindowSpan.Watch(proc, hwnd, plan.Target, true, ct, Say);
                    Say($"{g.Name} closed.");
                    if (!g.AgainFromLauncher || !WindowSpan.AnyRunning(g.Launchers)) break;
                    Say("Back in the launcher: the next drive is spread over the three monitors too. Close the launcher to put everything back" +
                        (MonitorsChanged(state) ? "; after 20 minutes without a drive it goes back by itself." : "."));
                }
            }
            finally
            {
                guard?.Dispose();                // before the restore, or the guard would undo it
                Cleanup(state, null, Say);
            }
        }

        /// <summary>
        /// Says, before the game starts, how much more the graphics card will draw, and what to lower if it stutters.
        /// Only when the row is at least twice the pixels of the main monitor.
        /// </summary>
        private void LoadHint(GameDef g, SpanPlan plan)
        {
            var main = plan.Items.FirstOrDefault(i => i.Old.Primary)?.Old;
            if (main == null || main.Width * main.Height == 0) return;
            double times = (double)plan.Target.Width * plan.Target.Height / ((double)main.Width * main.Height);
            if (times < 2) return;
            long vramMb = Gpu.VideoMemoryMB();
            var mem = vramMb <= 0 ? "" : vramMb < 8 * 1024
                ? $" Your graphics card has {vramMb / 1024.0:0.#} GB of video memory, which is tight at this size: lower texture quality too."
                : $" Your graphics card has {vramMb / 1024.0:0.#} GB of video memory.";
            Say($"{g.Name} will draw {plan.Target.Width}x{plan.Target.Height}, {times:0.#}x the pixels of your main monitor, so expect fewer fps than usual. " +
                "If it stutters, lower anti-aliasing first (MSAA and supersampling grow fastest with width; TAA or FXAA are light), then shadows and view distance." + mem);
        }

        /// <summary>The session switched a monitor's mode or scale, so it should not stay open for hours in a launcher.</summary>
        internal static bool MonitorsChanged(SessionState s) => s.DisplaysChanged || (s.ScaleRestore != null && s.ScaleRestore.Count > 0);

        private SpanPlan PrepareDisplays(ModeDef m, SessionState state)
        {
            AdoptToolLayouts();
            var plan = Displays.PlanRow(Displays.Snapshot(), new SpanOptions { RequiredMonitors = m.RequiredMonitors });
            if (!plan.Ok) throw new InvalidOperationException(plan.Problems[0]);
            foreach (var i in plan.Items) Log.Info("Plan " + i);
            if (plan.NeedsDisplayChange)
            {
                state.DisplaysChanged = true; state.Save();      // recorded first: a crash mid-switch is still restored
                Say("Switching the side monitors to the same height…");
                Displays.Apply(plan);
                Thread.Sleep(1500);
            }
            else if (File.Exists(Paths.DisplayState)) { state.DisplaysChanged = true; state.Save(); }
            FixScaling(plan, state);
            return plan;
        }

        /// <summary>
        /// Every monitor in the row must be at 100% scale, or Windows stretches the game window. Monitors in
        /// Preflight's temporary mode are simply set to 100% (Windows remembers it for that mode, so it is a
        /// one-time fix). Monitors in their normal desktop mode get their own scale back when the session ends.
        /// </summary>
        private void FixScaling(SpanPlan plan, SessionState state)
        {
            var saved = File.Exists(Paths.DisplayState) ? Displays.ReadState(Paths.DisplayState) : new List<SavedDisplay>();
            bool changed = false;
            foreach (var mon in Displays.Snapshot().Where(s => plan.Items.Any(i => i.Old.Device == s.Device)))
            {
                int pct = DpiScale.Get(mon.Device);
                if (pct == 0) pct = mon.Scale;
                if (pct == 100) continue;
                var orig = saved.FirstOrDefault(s => s.Device == mon.Device);
                bool temporaryMode = orig != null && (orig.Width != mon.Width || orig.Height != mon.Height);
                if (!temporaryMode)
                {
                    state.ScaleRestore = state.ScaleRestore ?? new Dictionary<string, int>();
                    state.ScaleRestore[mon.Device] = pct; state.Save();
                }
                if (!DpiScale.Set(mon.Device, 100))
                    throw new InvalidOperationException($"{Displays.Pretty(mon.Device)} is at {pct}% and Windows did not accept 100%. Set it in Settings > Display > Scale.");
                Say($"{Displays.Pretty(mon.Device)}: scale {pct}% -> 100%" + (temporaryMode ? " (Windows keeps this for the triple-screen mode)." : " until you finish."));
                changed = true;
            }
            if (changed) Thread.Sleep(1200);
        }

        /// <summary>A companion tool's unfinished layout becomes Preflight's: the true original is restored at the end.</summary>
        private void AdoptToolLayouts()
        {
            foreach (var t in ToolCatalog.All.Where(t => t.DisplayStateFile != null))
            {
                var root = Tools.InstalledRoot(t);
                var f = root == null ? null : Path.Combine(root, t.DisplayStateFile);
                if (f == null || !File.Exists(f)) continue;
                if (File.Exists(Paths.DisplayState)) { Log.Warn($"Both Preflight and {t.Name} saved a monitor layout; keeping Preflight's."); continue; }
                File.Copy(f, Paths.DisplayState);
                File.Delete(f);
                Say($"Took over the monitor layout {t.Name} saved earlier; your original layout comes back when you finish.");
            }
        }

        /// <summary>
        /// Before a new session: game settings from an unfinished session go back first. For tools that switch
        /// the monitors themselves, layouts saved by anyone else are restored too (the tool adopts its own).
        /// </summary>
        private void TidyLeftovers(ModeDef m)
        {
            var old = SessionState.Load();
            if (old != null)
            {
                var og = GameCatalog.Find(old.GameId);
                if (og != null && og.IsRunning()) throw new InvalidOperationException($"{og.Name} is still running from the last triple-screen session. Close it first.");
                Say("Putting back the game settings from the last session first…");
                RestoreConfigAndScale(old, Say);
                SessionState.Clear();
            }
            if (!m.HubSwitchesDisplays)
                foreach (var f in Displays.PendingRestoreFiles())
                {
                    var own = Tools.InstalledRoot(m.Tool);
                    if (own != null && m.Tool.DisplayStateFile != null && WindowSpan.SameFile(f, Path.Combine(own, m.Tool.DisplayStateFile))) continue;
                    Say("Putting back a monitor layout from an earlier session first…");
                    Displays.Restore(f);
                    Thread.Sleep(1000);
                }
        }

        private static void RestoreConfigAndScale(SessionState state, Action<string> say)
        {
            if (state?.ConfigFile != null && state.ConfigOld != null)
            {
                try
                {
                    var g = GameCatalog.Find(state.GameId);
                    if (g?.Wide != null && File.Exists(state.ConfigFile)) { g.Wide.Restore(state.ConfigFile, state.ConfigOld); say($"{g.Wide.Describe} restored."); }
                }
                catch (Exception ex) { Log.Error($"Could not restore the game settings: {ex.Message}"); }
                try { GameCatalog.Find(state.GameId)?.Wide?.Unprepare(state.ConfigFile); }
                catch (Exception ex) { Log.Error($"Could not tidy the game folder: {ex.Message}"); }
            }
            if (state?.ScaleRestore != null)
                foreach (var kv in state.ScaleRestore)
                {
                    try { if (DpiScale.Set(kv.Key, kv.Value)) say($"{Displays.Pretty(kv.Key)} scale back to {kv.Value}%."); }
                    catch (Exception ex) { Log.Error($"Could not restore the scale of {kv.Key}: {ex.Message}"); }
                }
        }

        /// <summary>Puts everything back. Every step runs even if an earlier one fails.</summary>
        public static void Cleanup(SessionState state, ToolDef tool, Action<string> say = null)
        {
            say = say ?? Log.Info;
            RestoreConfigAndScale(state, say);     // scale first, while the monitors are still in the session's mode
            if (state != null && state.DisplaysChanged && File.Exists(Paths.DisplayState))
            {
                try { Displays.Restore(Paths.DisplayState); say("Monitors restored."); }
                catch (Exception ex) { Log.Error($"Could not restore the monitors: {ex.Message}"); }
            }
            // A tool that crashed (or was stopped) may have left its own restore file behind.
            if (tool?.DisplayStateFile != null)
            {
                var root = Tools.InstalledRoot(tool);
                var f = root == null ? null : Path.Combine(root, tool.DisplayStateFile);
                if (f != null && File.Exists(f))
                {
                    try { Displays.Restore(f); say($"Monitors restored from {tool.Name}'s saved layout."); }
                    catch (Exception ex) { Log.Error($"Could not restore {tool.Name}'s saved layout: {ex.Message}"); }
                }
            }
            SessionState.Clear();
        }

        /// <summary>Leftovers from a session that did not finish (crash, power loss, closed window).</summary>
        public static string RecoveryMessage(out bool gameStillRunning)
        {
            gameStillRunning = false;
            var s = SessionState.Load();
            if (s != null)
            {
                var g = GameCatalog.Find(s.GameId);
                gameStillRunning = g != null && g.IsRunning();
                return $"The last {(g?.Name ?? s.GameId)} triple-screen session did not finish" + (gameStillRunning ? " and the game is still open." : ".");
            }
            var files = Displays.PendingRestoreFiles();
            if (files.Count > 0) return "Your monitors are still in their temporary triple-screen mode.";
            return null;
        }

        public static void Recover()
        {
            var s = SessionState.Load();
            ToolDef tool = s?.ToolId == null ? null : ToolCatalog.All.FirstOrDefault(t => t.Id == s.ToolId);
            if (s != null) Cleanup(s, tool);
            foreach (var f in Displays.PendingRestoreFiles()) Displays.Restore(f);
        }
    }
}
