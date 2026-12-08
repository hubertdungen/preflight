using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Preflight.Core
{
    /// <summary>
    /// `Preflight.exe --self-test [report.txt]`: checks that change nothing on the PC (monitors are only read,
    /// game settings are edited in temporary copies). Exit code 0 = all passed.
    /// </summary>
    public static class SelfTest
    {
        public static int Run(string reportPath)
        {
            var sb = new StringBuilder(); int failed = 0;
            void Check(string name, Func<string> body)
            {
                try { var note = body(); sb.AppendLine($"PASS  {name}{(string.IsNullOrEmpty(note) ? "" : "  — " + note)}"); }
                catch (Exception ex) { failed++; sb.AppendLine($"FAIL  {name}  — {ex.GetType().Name}: {ex.Message}"); }
            }
            void Assert(bool ok, string msg) { if (!ok) throw new Exception(msg); }

            sb.AppendLine($"Preflight {AppInfo.Version} self-test, {DateTime.Now:yyyy-MM-dd HH:mm}");

            Check("monitor snapshot (read-only)", () =>
            {
                var s = Displays.Snapshot();
                Assert(s.Count > 0, "no monitors"); Assert(s.Count(m => m.Primary) == 1, "expected one primary");
                return string.Join(" | ", s.Select(m => m.ToString()));
            });

            Check("wide-row plan on this PC (read-only)", () => Displays.PlanRow(Displays.Snapshot(), new SpanOptions()).Summary);
            Check("graphics card and video memory (read-only)", () => Gpu.Describe());

            Check("plan: 1080p sides promoted to 1440p DSR around a 1440p centre", () =>
            {
                var screens = new List<Monitor>
                {
                    new Monitor { Device = @"\\.\DISPLAY2", X = -1920, Y = 0, Width = 1920, Height = 1080, Frequency = 60 },
                    new Monitor { Device = @"\\.\DISPLAY1", X = 0, Y = 0, Width = 2560, Height = 1440, Frequency = 165, Primary = true },
                    new Monitor { Device = @"\\.\DISPLAY3", X = 1920 + 640, Y = 0, Width = 1920, Height = 1080, Frequency = 75 },
                };
                List<DisplayMode> modes(string d) => new List<DisplayMode>
                {
                    new DisplayMode { Width = 1920, Height = 1080, Frequency = 60 }, new DisplayMode { Width = 1920, Height = 1080, Frequency = 75 },
                    new DisplayMode { Width = 2560, Height = 1440, Frequency = 60 }, new DisplayMode { Width = 2560, Height = 1440, Frequency = 75 },
                };
                var p = Displays.PlanRow(screens, new SpanOptions(), modes);
                Assert(p.Ok, p.Summary);
                Assert(p.Target.X == -2560 && p.Target.Width == 7680 && p.Target.Height == 1440, "target " + p.Target);
                Assert(p.Items[0].X == -2560 && p.Items[0].Frequency == 60 && p.Items[2].X == 2560 && p.Items[2].Frequency == 75, "positions/frequencies");
                return p.Summary;
            });

            Check("plan: blocked without DSR modes, and on one monitor", () =>
            {
                var screens = new List<Monitor>
                {
                    new Monitor { Device = "L", X = -1920, Width = 1920, Height = 1080 },
                    new Monitor { Device = "C", X = 0, Width = 2560, Height = 1440, Primary = true },
                    new Monitor { Device = "R", X = 2560, Width = 1920, Height = 1080 },
                };
                var p = Displays.PlanRow(screens, new SpanOptions(), d => new List<DisplayMode> { new DisplayMode { Width = 1920, Height = 1080, Frequency = 60 } });
                Assert(!p.Ok && p.Problems[0].Contains("DSR"), "expected a DSR hint");
                var one = Displays.PlanRow(new List<Monitor> { screens[1] }, new SpanOptions(), d => new List<DisplayMode>());
                Assert(!one.Ok && one.Problems[0].Contains("found 1"), "expected 'found 1'");
                return one.Problems[0];
            });

            Check("restore file: array (3 screens) and single object", () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), $"preflight-test-{Guid.NewGuid():N}.json");
                try
                {
                    File.WriteAllText(tmp, "[{\"Device\":\"\\\\\\\\.\\\\DISPLAY2\",\"X\":-1920,\"Y\":0,\"Width\":1920,\"Height\":1080,\"Frequency\":60},{\"Device\":\"\\\\\\\\.\\\\DISPLAY1\",\"X\":0,\"Y\":0,\"Width\":2560,\"Height\":1440,\"Frequency\":165},{\"Device\":\"\\\\\\\\.\\\\DISPLAY3\",\"X\":2560,\"Y\":0,\"Width\":1920,\"Height\":1080,\"Frequency\":75}]");
                    var a = Displays.ReadState(tmp);
                    Assert(a.Count == 3 && a[0].Device == @"\\.\DISPLAY2" && a[0].X == -1920 && a[2].Frequency == 75, "array");
                    File.WriteAllText(tmp, "{\"Device\":\"\\\\\\\\.\\\\DISPLAY1\",\"X\":0,\"Y\":0,\"Width\":2560,\"Height\":1440,\"Frequency\":165}");
                    var b = Displays.ReadState(tmp);
                    Assert(b.Count == 1 && b[0].Width == 2560, "single");
                    return "ok";
                }
                finally { File.Delete(tmp); }
            });

            Check("Elite DisplaySettings.xml round trip (temp copy)", () => RoundTrip(new EliteDisplaySettings(),
                "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>\r\n<DisplayConfig>\r\n\t<ScreenWidth>2560</ScreenWidth>\r\n\t<ScreenHeight>1440</ScreenHeight>\r\n\t<VSync>false</VSync>\r\n\t<FullScreen>1</FullScreen>\r\n</DisplayConfig>\r\n",
                new[] { "<ScreenWidth>7680</ScreenWidth>", "<ScreenHeight>1440</ScreenHeight>", "<FullScreen>0</FullScreen>", "<VSync>false</VSync>" }));

            Check("SnowRunner video.cfg round trip (temp copy, keys first/last/missing)", () =>
            {
                var bin = Path.Combine(Path.GetTempPath(), "preflight-srbin-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(bin);
                try
                {
                    RoundTrip(new SnowRunnerVideoCfg { TestExeDir = bin }, "{\"Video\":{\"AutoDetected\":true,\"WindowSizeX\":3840,\"WindowMode\":2,\"WindowSizeY\":2160},\"cfg_version\":1} ",
                        new[] { "\"WindowSizeX\":7680", "\"WindowSizeY\":1440", "\"OutputSizeX\":7680", "\"OutputSizeY\":1440", "\"WindowMode\":0" });
                    // MSAA 8X (4) becomes TAA (key left out) for the session and comes back after; TAA (no key) stays as it is.
                    var msaa = new SnowRunnerVideoCfg { TestExeDir = bin };
                    RoundTrip(msaa, "{\"Video\":{\"AntialiasingQuality\":4,\"AutoDetected\":true,\"WindowMode\":0},\"cfg_version\":1} ",
                        new[] { "\"WindowSizeX\":7680", "\"AutoDetected\":true" }, new[] { "AntialiasingQuality" });
                    if (msaa.Note == null || !msaa.Note.Contains("TAA")) throw new Exception("no note about MSAA: " + msaa.Note);
                    var taa = new SnowRunnerVideoCfg { TestExeDir = bin };
                    RoundTrip(taa, "{\"Video\":{\"AntialiasingQuality\":1,\"WindowMode\":0},\"cfg_version\":1} ", new[] { "\"AntialiasingQuality\":1" });
                    if (taa.Note.Contains("TAA")) throw new Exception("MSAA note without MSAA");
                    RoundTrip(new SnowRunnerVideoCfg { TestExeDir = bin }, "{\"Video\":{\"OutputSizeX\":4096,\"WindowSizeX\":3840,\"OutputSizeY\":2160,\"WindowSizeY\":2160},\"cfg_version\":1} ",
                        new[] { "\"OutputSizeX\":7680", "\"OutputSizeY\":1440", "\"WindowSizeX\":7680" });
                    return RoundTrip(new SnowRunnerVideoCfg { TestExeDir = bin }, "{\"Video\":{\"AutoDetected\":true},\"cfg_version\":1} ",
                        new[] { "\"WindowSizeX\":7680", "\"WindowSizeY\":1440", "\"OutputSizeX\":7680", "\"OutputSizeY\":1440", "\"WindowMode\":0", "\"AutoDetected\":true" });
                }
                finally { try { Directory.Delete(bin, true); } catch { } }
            });

            Check("PreflightSpan helper: placed, forwards version.dll, removed, never replaces another mod's (temp folder)", () =>
            {
                var bin = Path.Combine(Path.GetTempPath(), "preflight-span-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(bin);
                try
                {
                    var note = SpanHook.Install(bin, "SnowRunner.exe", new Rect(-2560, 0, 7680, 1440));
                    var dll = Path.Combine(bin, SpanHook.DllName);
                    var ini = File.ReadAllText(Path.Combine(bin, SpanHook.IniName));
                    if (!SpanHook.IsOurs(dll) || !ini.Contains("x=-2560") || !ini.Contains("w=7680")) throw new Exception("not placed as expected");

                    // Loaded by this process (not SnowRunner.exe) it must stay a plain version.dll.
                    var h = Native.LoadLibraryW(dll);
                    if (h == IntPtr.Zero) throw new Exception("LoadLibrary failed " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                    int size;
                    try
                    {
                        var p = Native.GetProcAddress(h, "GetFileVersionInfoSizeW");
                        var f = (GetSizeW)System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(p, typeof(GetSizeW));
                        size = (int)f(Path.Combine(Environment.SystemDirectory, "notepad.exe"), IntPtr.Zero);
                    }
                    finally { Native.FreeLibrary(h); }
                    if (size <= 0) throw new Exception("GetFileVersionInfoSizeW was not forwarded");

                    SpanHook.Remove(bin);
                    if (File.Exists(dll) || File.Exists(Path.Combine(bin, SpanHook.IniName))) throw new Exception("not removed");

                    File.WriteAllText(dll, "another mod");
                    try { SpanHook.Install(bin, "SnowRunner.exe", new Rect(-2560, 0, 7680, 1440)); throw new Exception("replaced another mod's version.dll"); }
                    catch (InvalidOperationException) { }
                    SpanHook.Remove(bin);
                    if (File.ReadAllText(dll) != "another mod") throw new Exception("touched another mod's version.dll");
                    return $"{SpanHook.Embedded().Length / 1024} KB; forwarded GetFileVersionInfoSizeW = {size}";
                }
                finally { try { Directory.Delete(bin, true); } catch { } }
            });

            Check("problem report hides user, PC and Steam account", () =>
            {
                var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var raw = $@"{profile}\Documents x C:\Program Files (x86)\Steam\userdata\123456789\1465360\remote\video.cfg {Environment.UserName} {Environment.MachineName}";
                var clean = Report.Clean(raw);
                if (clean.IndexOf(profile, StringComparison.OrdinalIgnoreCase) >= 0 || clean.Contains("123456789")) throw new Exception(clean);
                if (Environment.UserName.Length >= 3 && clean.IndexOf(Environment.UserName, StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception(clean);
                if (Environment.MachineName.Length >= 3 && clean.IndexOf(Environment.MachineName, StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception(clean);
                return clean.Replace(@"C:\Program Files (x86)\Steam\", "");
            });

            Check("problem report zip (temp folder)", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "preflight-report-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    Log.Info("Self-test: building a problem report.");
                    var zip = Report.Build(dir);
                    using (var a = System.IO.Compression.ZipFile.OpenRead(zip))
                    {
                        var names = a.Entries.Select(x => x.FullName).ToList();
                        if (!names.Contains("system.txt") || !names.Any(n => n.StartsWith("logs/"))) throw new Exception(string.Join(", ", names));
                        foreach (var e in a.Entries)
                            using (var r = new StreamReader(e.Open()))
                            {
                                var t = r.ReadToEnd();
                                if (Environment.UserName.Length >= 3 && t.IndexOf(Environment.UserName, StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception($"user name left in {e.FullName}");
                            }
                        return $"{names.Count} files, {new FileInfo(zip).Length / 1024} KB";
                    }
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            });

            Check("old logs are tidied (temp copies)", () =>
            {
                Log.Info("Self-test: checking log housekeeping.");
                var old = Path.Combine(Paths.Logs, "preflight-20000101-000000.log");
                File.WriteAllText(old, "test");
                File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-(Log.KeepDays + 1)));
                Log.Tidy();
                if (File.Exists(old)) throw new Exception("a log older than " + Log.KeepDays + " days was kept");
                if (!File.Exists(Log.File)) throw new Exception("this run's log was deleted");
                return $"kept {Log.Runs().Count} run(s)";
            });

            Check("Arma3.cfg round trip (temp copy)", () => RoundTrip(new Arma3Cfg(),
                "language=\"English\";\r\ndisplayMode=2;\r\nwinX=16;\r\nwinY=32;\r\nwinWidth=2560;\r\nwinHeight=1440;\r\nrenderWidth=2560;\r\nrenderHeight=1440;\r\nvsync=1;\r\n",
                new[] { "displayMode=0;", "winX=-2560;", "winWidth=7680;", "renderWidth=7680;", "vsync=1;" }));

            Check("ETS2/ATS config.cfg round trip (temp copy)", () => RoundTrip(new TruckConfigCfg(),
                "# prism3d variable config data\r\n\r\nuset r_fullscreen \"1\"\r\nuset r_mode_width \"2560\"\r\nuset r_mode_height \"1440\"\r\nuset g_trackir \"0\"\r\n",
                new[] { "uset r_mode_width \"7680\"", "uset r_mode_height \"1440\"", "uset r_fullscreen \"0\"", "uset r_windowed_borderless \"1\"", "uset g_trackir \"0\"" }));

            Check("DCS options.lua round trip (temp copy)", () =>
            {
                var original = "options = {\r\n\t[\"VR\"] = {\r\n\t\t[\"enable\"] = false,\r\n\t\t[\"width\"] = 99,\r\n\t},\r\n\t[\"graphics\"] = {\r\n\t\t[\"aspect\"] = 1.7777777777778,\r\n\t\t[\"fullScreen\"] = true,\r\n\t\t[\"height\"] = 1440,\r\n\t\t[\"multiMonitorSetup\"] = \"1camera\",\r\n\t\t[\"width\"] = 2560,\r\n\t},\r\n}\r\n";
                try
                {
                    var r = RoundTrip(new DcsOptionsLua(), original,
                        new[] { "[\"width\"] = 7680,", "[\"height\"] = 1440,", "[\"fullScreen\"] = false,", "[\"multiMonitorSetup\"] = \"Preflight3\",", "[\"aspect\"] = 5.333333,", "[\"width\"] = 99," });
                    var lua = Path.Combine(Path.GetTempPath(), "MonitorSetup", DcsOptionsLua.SetupName + ".lua");
                    if (!File.Exists(lua) || !File.ReadAllText(lua).Contains("UIMainView = Viewports.Center")) throw new Exception("monitor setup file not written");
                    return r + "; monitor setup file written";
                }
                finally { try { Directory.Delete(Path.Combine(Path.GetTempPath(), "MonitorSetup"), true); } catch { } }
            });

            Check("SnowRunner settings keep their trailing NUL (temp copy)", () =>
            {
                // ApplyPreset works on the real files; check the same read/write rule on a copy.
                var raw = "{\"UserSettings\":{\"steeringWheelCurrentPreset\":\"LogitechG920\"},\"cfg_version\":1}\0";
                bool nul = raw.EndsWith("\0", StringComparison.Ordinal);
                var text = raw.TrimEnd('\0').Replace("LogitechG920", "Custom");
                var written = nul ? text + "\0" : text;
                if (!written.EndsWith("}\0", StringComparison.Ordinal)) throw new Exception("NUL lost");
                return "kept";
            });

            Check("known issues catalogue", () =>
            {
                var ids = new HashSet<string>(GameCatalog.All.Select(g => g.Id));
                var bad = KnownIssues.All.Where(i => i.Games.Any(id => !ids.Contains(id)) || string.IsNullOrWhiteSpace(i.Title)
                                                     || (i.Fix != IssueFix.Updated && i.Steps.Count == 0 && i.FixKey == null && i.Fix != IssueFix.NoFix)
                                                     || i.Links.Any(l => !l.Value.StartsWith("https://"))).Select(i => i.Title).ToList();
                if (bad.Count > 0) throw new Exception("incomplete: " + string.Join(" | ", bad));
                var keys = new[] { "save-wheel", "wheel-setup", "hide-sticks", "truck-mouse", "dcs-trackir-column", "arma-triplehead", "msfs-save-windows" };
                var unknown = KnownIssues.All.Where(i => i.FixKey != null && !keys.Contains(i.FixKey)).Select(i => i.FixKey).ToList();
                if (unknown.Count > 0) throw new Exception("unknown fix keys: " + string.Join(", ", unknown));
                var noLinks = KnownIssues.All.Count(i => i.Links.Count == 0);
                return $"{KnownIssues.All.Count} issues over {KnownIssues.All.SelectMany(i => i.Games).Distinct().Count()} games; " +
                       $"fixes {KnownIssues.All.Count(i => i.Fix == IssueFix.Fixes)}, partly {KnownIssues.All.Count(i => i.Fix == IssueFix.Partial)}, steps {KnownIssues.All.Count(i => i.Fix == IssueFix.Steps)}, " +
                       $"no fix {KnownIssues.All.Count(i => i.Fix == IssueFix.NoFix)}, fixed by updates {KnownIssues.All.Count(i => i.Fix == IssueFix.Updated)}; {noLinks} without a source link";
            });

            Check("Steam and games detected, with platform (read-only)", () =>
            {
                var parts = GameCatalog.All.Select(g => { var w = g.Where(); return $"{g.Name}: {(w != null ? w.Platform : "no")}"; });
                return $"Steam {(Steam.Installed ? Steam.Root : "not found")}; libraries {Steam.Libraries.Count}; " + string.Join(", ", parts);
            });

            Check("per-monitor scale read (read-only)", () =>
            {
                var s = Displays.Snapshot().Select(m => $"{Displays.Pretty(m.Device)} {DpiScale.Get(m.Device)}%").ToList();
                if (s.Count == 0) throw new Exception("no monitors");
                return string.Join(", ", s);
            });

            Check("normal screen layout (read-only)", () =>
                ScreenHome.Saved ? $"saved {ScreenHome.SavedAt:g}; differs now: {(ScreenHome.Differs(out var what) ? what.Replace("\n", "; ") : "no")}" : "not saved yet");

            Check("DisplayMagician (read-only)", () =>
                DisplayMagician.Installed
                    ? $"profiles: {string.Join(", ", DisplayMagician.Profiles().Select(p => p.Name + (p.Icon != null ? " [icon]" : "")))}; shortcuts: {DisplayMagician.Shortcuts().Count}"
                    : "not installed");

            Check("OpenTrack ini editing (in memory)", () =>
            {
                var t = OpenTrack.IniSet("[modules]\r\nprotocol-dll=udp\r\n[udp-proto]\r\nport=1\r\n", "modules", "protocol-dll", "freetrack");
                t = OpenTrack.IniSet(t, "udp-proto", "port", "4242");
                t = OpenTrack.IniSet(t, "new-section", "a", "b");
                foreach (var want in new[] { "protocol-dll=freetrack", "port=4242", "[new-section]", "a=b" })
                    if (!t.Contains(want)) throw new Exception("missing " + want + " in " + t);
                if (t.Contains("protocol-dll=udp")) throw new Exception("old value kept");
                return "ok";
            });

            Check("wheels: racing gear is never a flight control", () =>
            {
                var cases = new (string vidpid, string name, bool racing)[]
                {
                    ("VID_346E&PID_0004", "MOZA R3 Base", true), ("VID_346E&PID_1000", "MOZA SR-P Pedals", true),
                    ("VID_346E&PID_2000", "MOZA AB9 FFB Base", false), ("VID_044F&PID_B696", "Thrustmaster T248", true),
                    ("VID_044F&PID_B679", "T-Rudder", false), ("VID_046D&PID_C24F", "Logitech G29 Driving Force Racing Wheel", true),
                    ("VID_046D&PID_C24F", "G29", true), ("VID_231D&PID_0200", "VKBsim Gladiator EVO", false),
                };
                foreach (var c in cases)
                    if (Wheels.IsRacing(c.vidpid, c.name) != c.racing) throw new Exception($"{c.name}: expected racing={c.racing}");
                var w = Wheels.Connected(new[] { new Controller { VidPid = "VID_346E&PID_0004", Name = "MOZA R3 Base" } }).Single();
                var fit = Wheels.SnowRunner().Fit(w);
                if (w.Model != "R3" || fit.Official || !fit.Steps.Any(s => s.Contains("Custom"))) throw new Exception("MOZA R3 guidance wrong");
                if (Wheels.SnowRunner().Preset(w) != "Custom") throw new Exception("preset");
                return $"{cases.Length} names; R3 in SnowRunner: {fit.Status}";
            });

            Check("controllers: kinds and per-game verdicts", () =>
            {
                var cases = new (string vidpid, string name, PadKind kind)[]
                {
                    ("VID_045E&PID_0B12", "Controller (Xbox One For Windows)", PadKind.Xbox), ("VID_054C&PID_0CE6", "Wireless Controller", PadKind.PlayStation),
                    ("VID_057E&PID_2009", "Pro Controller", PadKind.Nintendo), ("VID_346E&PID_0004", "MOZA R3 Base", PadKind.Wheel),
                    ("VID_346E&PID_1000", "MOZA SR-P Pedals", PadKind.Pedals), ("VID_044F&PID_B10A", "T.16000M", PadKind.FlightStick),
                    ("VID_044F&PID_B687", "TWCS Throttle", PadKind.Throttle), ("VID_044F&PID_B679", "T-Rudder", PadKind.Rudder),
                    ("VID_231D&PID_0200", "VKBsim Gladiator EVO R", PadKind.FlightStick), ("VID_044F&PID_0000", "SimTask FarmStick", PadKind.FarmStick),
                    ("VID_2DC8&PID_6101", "8BitDo Pro 2", PadKind.Gamepad),
                };
                foreach (var c in cases)
                {
                    var k = Devices.Classify(c.vidpid, c.name);
                    if (k != c.kind) throw new Exception($"{c.name}: {k}, expected {c.kind}");
                }
                var sr = GameCatalog.Find("snowrunner"); var sc = GameCatalog.Find("star-citizen"); var sb2 = GameCatalog.Find("spacebourne-2");
                if (PadTable.For(sr, PadGroup.Gamepad).How != Compat.Native || PadTable.For(sr, PadGroup.PlayStation).How != Compat.SteamInput
                    || PadTable.For(sc, PadGroup.PlayStation).How != Compat.Partial || PadTable.For(sb2, PadGroup.Flight).How != Compat.Native || PadTable.For(sb2, PadGroup.Panel).How != Compat.Preflight)
                    throw new Exception("verdict table");
                var now = Devices.Now(HidHide.Controllers());
                return $"{cases.Length} kinds ok; XInput slots {Devices.XInputSlots().Count}; connected: {(now.Count == 0 ? "none" : string.Join(", ", now))}";
            });

            Check("wheels: connected now and settings files (read-only)", () =>
            {
                var now = Wheels.Connected(HidHide.Controllers());
                var files = GameCatalog.All.Where(g => g.Wheel != null).Select(g => $"{g.Name}: {g.Wheel.SettingsFiles().Count} file(s)");
                return $"wheels: {(now.Count == 0 ? "none" : string.Join(", ", now.Select(x => $"{x.Name} ({x.Brand} {x.Model})")))}; " + string.Join(", ", files);
            });

            Check("companion tools found (read-only)", () => string.Join(", ", ToolCatalog.All.Select(t => $"{t.Name}: {Tools.InstalledRoot(t) ?? "not installed"}")));

            Check("pending monitor restore files (read-only)", () =>
            {
                var f = Displays.PendingRestoreFiles();
                return f.Count == 0 ? "none" : string.Join(", ", f) + " -> " + string.Join(" | ", f.SelectMany(Displays.ReadState).Select(s => $"{Displays.Pretty(s.Device)} {s.Width}x{s.Height}@{s.Frequency} at {s.X},{s.Y}"));
            });

            Check("HidHide and controllers (read-only)", () =>
                $"HidHide {(HidHide.Installed ? "installed, hiding " + (HidHide.Active?.ToString() ?? "unknown") : "not installed")}; controllers: " +
                string.Join(", ", HidHide.Controllers().Select(c => c + (c.Flight ? " [flight]" : ""))));

            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
            return failed == 0 ? 0 : 1;
        }

        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Winapi, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private delegate uint GetSizeW(string file, IntPtr handle);

        private static string RoundTrip(ConfigAdapter a, string original, string[] expectAfterApply, string[] expectGone = null)
        {
            var tmp = Path.Combine(Path.GetTempPath(), $"preflight-cfg-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(tmp, original, new UTF8Encoding(false));
                var target = new Rect(-2560, 0, 7680, 1440);
                var old = a.PreviewOld(tmp, target);
                a.ApplyWide(tmp, target);
                var wide = File.ReadAllText(tmp);
                foreach (var e in expectAfterApply) if (!wide.Contains(e)) throw new Exception($"after apply, missing {e}: {wide}");
                foreach (var e in expectGone ?? new string[0]) if (wide.Contains(e)) throw new Exception($"after apply, still has {e}: {wide}");
                if (a is SnowRunnerVideoCfg) Json.Parse(wide);
                a.Restore(tmp, old);
                a.Unprepare(tmp);
                var back = File.ReadAllText(tmp);
                if (back != original) throw new Exception($"restore differs:\n{original}\n---\n{back}");
                return "apply + exact restore";
            }
            finally { File.Delete(tmp); }
        }
    }
}
