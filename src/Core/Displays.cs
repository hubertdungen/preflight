using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Preflight.Core
{
    public sealed class Monitor
    {
        public string Device;
        public bool Primary;
        public int X, Y, Width, Height, Frequency, Scale = 100;
        public override string ToString() => $"{Device} {Width}x{Height}@{Frequency}Hz at {X},{Y}{(Primary ? " (primary)" : "")}{(Scale != 100 ? $" scale {Scale}%" : "")}";
    }

    public sealed class DisplayMode { public int Width, Height, Frequency; }

    /// <summary>One saved display entry. Same shape as the War Thunder / DoubtSpan restore files.</summary>
    public sealed class SavedDisplay { public string Device { get; set; } public int X { get; set; } public int Y { get; set; } public int Width { get; set; } public int Height { get; set; } public int Frequency { get; set; } }

    public sealed class PlanItem
    {
        public Monitor Old;
        public int X, Y, Width, Height, Frequency;
        public bool Changes => Old.X != X || Old.Y != Y || Old.Width != Width || Old.Height != Height || Old.Frequency != Frequency;
        public override string ToString() => $"{Old.Device}: {Old.Width}x{Old.Height}@{Old.Frequency} at {Old.X},{Old.Y} -> {Width}x{Height}@{Frequency} at {X},{Y}";
    }

    public sealed class Rect
    {
        public int X, Y, Width, Height;
        public Rect() { }
        public Rect(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
        public bool Close(Rect o, int tol) => o != null && Math.Abs(X - o.X) <= tol && Math.Abs(Y - o.Y) <= tol && Math.Abs(Width - o.Width) <= tol && Math.Abs(Height - o.Height) <= tol;
        public override string ToString() => $"x={X} y={Y} {Width}x{Height}";
    }

    /// <summary>Result of looking at the monitors for a wide (triple-screen) session. Never changes anything.</summary>
    public sealed class SpanPlan
    {
        public List<PlanItem> Items = new List<PlanItem>();
        public Rect Target;
        public List<string> Problems = new List<string>();
        public List<Monitor> ScaleFixes = new List<Monitor>();   // not at 100%: Preflight sets 100% when the session starts
        public bool Ok => Problems.Count == 0;
        public bool NeedsDisplayChange => Items.Any(i => i.Changes);
        public string Summary => Ok
            ? $"{Items.Count} screens -> {Target.Width}x{Target.Height}" + (NeedsDisplayChange ? " (side screens switch temporarily)" : "")
              + (ScaleFixes.Count > 0 ? $"; {string.Join(", ", ScaleFixes.Select(s => Displays.Pretty(s.Device)))} set to 100% scale while you play" : "")
            : Problems[0];
    }

    public sealed class SpanOptions
    {
        public int RequiredMonitors = 3;          // 0 = any number >= 2
        public bool RequirePrimaryInMiddle = true;
        public bool AutoPromote = true;           // use a driver-exposed DSR/DLDSR mode that matches the primary height
        public bool Require100PercentScale = true;
    }

    public static class Displays
    {
        public static List<Monitor> Snapshot()
        {
            var list = new List<Monitor>();
            Native.MonitorEnumProc cb = (IntPtr h, IntPtr hdc, ref Native.RECT r, IntPtr d) =>
            {
                var info = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (!Native.GetMonitorInfo(h, ref info)) return true;
                var m = new Monitor
                {
                    Device = info.szDevice,
                    Primary = (info.dwFlags & Native.MONITORINFOF_PRIMARY) != 0,
                    X = info.rcMonitor.Left, Y = info.rcMonitor.Top,
                    Width = info.rcMonitor.Right - info.rcMonitor.Left, Height = info.rcMonitor.Bottom - info.rcMonitor.Top,
                };
                var dm = Native.EmptyMode();
                if (Native.EnumDisplaySettingsEx(m.Device, Native.ENUM_CURRENT_SETTINGS, ref dm, 0))
                {
                    m.Frequency = dm.dmDisplayFrequency;
                    // Prefer the driver's numbers: they are physical pixels whatever this process's DPI awareness is.
                    m.X = dm.dmPositionX; m.Y = dm.dmPositionY; m.Width = dm.dmPelsWidth; m.Height = dm.dmPelsHeight;
                }
                try { if (Native.GetScaleFactorForMonitor(h, out var s) == 0 && s > 0) m.Scale = s; } catch { }
                list.Add(m);
                return true;
            };
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list.OrderBy(m => m.X).ToList();
        }

        public static List<DisplayMode> Modes(string device)
        {
            var list = new List<DisplayMode>();
            for (int i = 0; ; i++)
            {
                var d = Native.EmptyMode();
                if (!Native.EnumDisplaySettingsEx(device, i, ref d, 0)) break;
                if (d.dmBitsPerPel != 0 && d.dmBitsPerPel < 24) continue;
                list.Add(new DisplayMode { Width = d.dmPelsWidth, Height = d.dmPelsHeight, Frequency = d.dmDisplayFrequency });
            }
            return list;
        }

        /// <summary>
        /// Plans one horizontal row around the primary monitor at the primary's height. Side screens that are
        /// shorter (e.g. 1080p beside a 1440p centre) are moved to an ALREADY EXPOSED mode at that height
        /// (NVIDIA DSR/DLDSR, AMD VSR). Nothing is invented and nothing is applied here.
        /// </summary>
        public static SpanPlan PlanRow(List<Monitor> screens, SpanOptions o, Func<string, List<DisplayMode>> modes = null)
        {
            modes = modes ?? Modes;
            var plan = new SpanPlan();
            var primary = screens.FirstOrDefault(s => s.Primary);
            if (primary == null) { plan.Problems.Add("Windows did not report a primary monitor."); return plan; }

            var row = screens.Where(s => s.Y < primary.Y + primary.Height && s.Y + s.Height > primary.Y).OrderBy(s => s.X).ToList();
            int need = o.RequiredMonitors > 0 ? o.RequiredMonitors : 2;
            if (o.RequiredMonitors > 0 ? row.Count != need : row.Count < need)
            {
                plan.Problems.Add(row.Count < need
                    ? $"Needs {need} monitors side by side; found {row.Count}."
                    : $"Needs exactly {need} monitors in the main row; found {row.Count}. Disconnect or move the extra one.");
                return plan;
            }
            if (o.RequirePrimaryInMiddle && row.Count == 3 && !row[1].Primary)
            { plan.Problems.Add("Make the centre monitor your main display (Windows Settings > Display)."); return plan; }

            // Scaling is fixed automatically at session start (DpiScale), so it never blocks.
            if (o.Require100PercentScale) plan.ScaleFixes.AddRange(row.Where(s => s.Scale != 100));

            foreach (var s in row)
            {
                var item = new PlanItem { Old = s, Width = s.Width, Height = s.Height, Frequency = s.Frequency };
                if (!s.Primary && s.Height != primary.Height)
                {
                    if (!o.AutoPromote) { plan.Problems.Add($"{Pretty(s.Device)} is {s.Width}x{s.Height}; it must match the main monitor's height ({primary.Height})."); continue; }
                    int wantW = (int)Math.Round(s.Width * (double)primary.Height / s.Height);
                    var candidates = modes(s.Device).Where(m => m.Height == primary.Height).ToList();
                    var best = candidates.Where(m => m.Width == wantW).OrderByDescending(m => m.Frequency == s.Frequency).ThenByDescending(m => m.Frequency).FirstOrDefault()
                            ?? candidates.OrderBy(m => Math.Abs(m.Width - wantW)).ThenByDescending(m => m.Frequency).FirstOrDefault();
                    if (best == null)
                    {
                        plan.Problems.Add($"{Pretty(s.Device)} is {s.Width}x{s.Height} and offers no {wantW}x{primary.Height} mode. " +
                                          "Turn on NVIDIA DSR/DLDSR (1.78x) or AMD VSR for it once; Preflight then switches it only while you play.");
                        continue;
                    }
                    item.Width = best.Width; item.Height = best.Height; item.Frequency = best.Frequency;
                }
                plan.Items.Add(item);
            }
            if (!plan.Ok) return plan;

            // Lay the row out edge to edge around the primary, top-aligned with it.
            int pi = plan.Items.FindIndex(i => i.Old.Primary);
            plan.Items[pi].X = primary.X; plan.Items[pi].Y = primary.Y;
            int cursor = primary.X;
            for (int i = pi - 1; i >= 0; i--) { cursor -= plan.Items[i].Width; plan.Items[i].X = cursor; plan.Items[i].Y = primary.Y; }
            cursor = primary.X + plan.Items[pi].Width;
            for (int i = pi + 1; i < plan.Items.Count; i++) { plan.Items[i].X = cursor; plan.Items[i].Y = primary.Y; cursor += plan.Items[i].Width; }

            int left = plan.Items.Min(i => i.X), right = plan.Items.Max(i => i.X + i.Width);
            plan.Target = new Rect(left, primary.Y, right - left, primary.Height);
            return plan;
        }

        public static string Pretty(string device) => device?.Replace(@"\\.\", "") ?? "?";

        // ---------- applying and restoring ----------

        public static void Apply(SpanPlan plan)
        {
            if (!plan.Ok) throw new InvalidOperationException(plan.Problems[0]);
            if (!plan.NeedsDisplayChange) return;
            // Save the ORIGINAL layout first. If one exists already (interrupted session) keep that one:
            // it is the user's real layout, the current one may be a temporary row.
            if (!File.Exists(Paths.DisplayState))
                Json.WriteFile(Paths.DisplayState, plan.Items.Select(i => new SavedDisplay { Device = i.Old.Device, X = i.Old.X, Y = i.Old.Y, Width = i.Old.Width, Height = i.Old.Height, Frequency = i.Old.Frequency }).ToList());
            foreach (var i in plan.Items)
            {
                int r = Stage(i.Old.Device, i.Width, i.Height, i.Frequency, i.X, i.Y);
                if (r != Native.DISP_CHANGE_SUCCESSFUL) throw new InvalidOperationException($"Windows refused {i.Width}x{i.Height}@{i.Frequency} on {Pretty(i.Old.Device)} (code {r}).");
            }
            int c = Commit();
            if (c != Native.DISP_CHANGE_SUCCESSFUL) throw new InvalidOperationException($"Windows refused the temporary monitor row (code {c}).");
            Log.Info("Switched the monitors to the temporary equal-height row.");
        }

        /// <summary>Known restore files: Preflight's own plus those of companion tools.</summary>
        public static List<string> PendingRestoreFiles()
        {
            var files = new List<string>();
            if (File.Exists(Paths.DisplayState)) files.Add(Paths.DisplayState);
            foreach (var t in ToolCatalog.All)
            {
                var dir = Tools.InstalledRoot(t);
                if (dir == null || t.DisplayStateFile == null) continue;
                var f = Path.Combine(dir, t.DisplayStateFile);
                if (File.Exists(f)) files.Add(f);
            }
            return files;
        }

        public static List<SavedDisplay> ReadState(string file)
        {
            var text = File.ReadAllText(file);
            var parsed = Json.Parse(text);
            var list = new List<SavedDisplay>();
            IEnumerable<object> items = parsed is object[] arr ? arr : new[] { parsed };
            foreach (var o in items)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                list.Add(new SavedDisplay
                {
                    Device = d.Str("Device"),
                    X = Convert.ToInt32(d["X"]), Y = Convert.ToInt32(d["Y"]),
                    Width = Convert.ToInt32(d["Width"]), Height = Convert.ToInt32(d["Height"]),
                    Frequency = d.ContainsKey("Frequency") ? Convert.ToInt32(d["Frequency"]) : 0,
                });
            }
            return list;
        }

        /// <summary>Puts the monitors back exactly as saved, skipping monitors that are no longer connected.</summary>
        public static void Restore(string file)
        {
            int staged = ApplySaved(ReadState(file));
            File.Delete(file);
            Log.Info($"Monitors restored ({staged} screens) from {file}.");
        }

        /// <summary>Sets each connected monitor to its saved mode and position in one change. Returns how many were set.</summary>
        public static int ApplySaved(List<SavedDisplay> state)
        {
            var present = Snapshot().Select(s => s.Device).ToList();
            int staged = 0;
            foreach (var s in state)
            {
                if (!present.Contains(s.Device, StringComparer.OrdinalIgnoreCase)) { Log.Warn($"{Pretty(s.Device)} is not connected or is switched off; skipped."); continue; }
                int r = Stage(s.Device, s.Width, s.Height, s.Frequency, s.X, s.Y);
                if (r != Native.DISP_CHANGE_SUCCESSFUL) throw new InvalidOperationException($"Windows refused to restore {Pretty(s.Device)} to {s.Width}x{s.Height}@{s.Frequency} (code {r}).");
                staged++;
            }
            if (staged > 0)
            {
                int c = Commit();
                if (c != Native.DISP_CHANGE_SUCCESSFUL) throw new InvalidOperationException($"Windows refused the restored layout (code {c}).");
            }
            return staged;
        }

        /// <summary>Restores every known pending file. Returns the number restored; errors are logged and rethrown at the end.</summary>
        public static int RestoreAll()
        {
            int n = 0; Exception last = null;
            foreach (var f in PendingRestoreFiles())
            {
                try { Restore(f); n++; }
                catch (Exception ex) { last = ex; Log.Error($"Restore from {f} failed: {ex.Message}"); }
            }
            if (last != null) throw last;
            return n;
        }

        private static int Stage(string device, int w, int h, int freq, int x, int y)
        {
            Native.DEVMODE chosen = default; bool found = false;
            for (int i = 0; ; i++)
            {
                var d = Native.EmptyMode();
                if (!Native.EnumDisplaySettingsEx(device, i, ref d, 0)) break;
                if (d.dmPelsWidth == w && d.dmPelsHeight == h && (freq <= 0 || d.dmDisplayFrequency == freq) && (d.dmBitsPerPel == 0 || d.dmBitsPerPel >= 24))
                { chosen = d; found = true; if (d.dmBitsPerPel == 32) break; }
            }
            if (!found) return -2;
            chosen.dmPositionX = x; chosen.dmPositionY = y;
            chosen.dmFields |= Native.DM_POSITION | Native.DM_PELSWIDTH | Native.DM_PELSHEIGHT | Native.DM_DISPLAYFREQUENCY;
            return Native.ChangeDisplaySettingsEx(device, ref chosen, IntPtr.Zero, Native.CDS_UPDATEREGISTRY | Native.CDS_NORESET, IntPtr.Zero);
        }

        private static int Commit() => Native.ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
    }
}
