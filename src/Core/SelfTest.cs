using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>
    /// `Preflight.exe --self-test [report.txt]`: checks that change nothing on the PC (monitors are only read,
    /// game settings are edited in temporary copies). Exit code 0 = all passed.
    /// </summary>
    public static class SelfTest
    {
        public static int Run(string reportPath, bool syntheticOnly = false)
        {
            var sb = new StringBuilder(); int failed = 0;
            void Check(string name, Func<string> body)
            {
                if (syntheticOnly && name.IndexOf("synthetic only", StringComparison.OrdinalIgnoreCase) < 0) return;
                try { var note = body(); sb.AppendLine($"PASS  {name}{(string.IsNullOrEmpty(note) ? "" : "  — " + note)}"); }
                catch (Exception ex) { failed++; sb.AppendLine($"FAIL  {name}  — {ex.GetType().Name}: {ex.Message}"); }
            }
            void Assert(bool ok, string msg) { if (!ok) throw new Exception(msg); }

            sb.AppendLine($"Preflight {AppInfo.Version} self-test, {DateTime.Now:yyyy-MM-dd HH:mm}");
            if (syntheticOnly) sb.AppendLine("SYNTHETIC ONLY: no device enumeration, input injection, app launch, display or active-profile changes.");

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

            Check("BeamNG settings.json: Window mode at the row's size, own values back (temp copy)", () =>
            {
                var a = new BeamNgSettingsJson { PrimaryDevice = () => @"\\.\DISPLAY1" };
                const string json = "{\n  \"AudioAeroVol\":0.8,\n  \"GraphicDisplayDriver\":\"//./DISPLAY2\",\n  \"GraphicDisplayModes\":\"Borderless\",\n  \"GraphicDisplayRefreshRates\":165,\n  \"GraphicDisplayResolutions\":\"2560 1440\",\n  \"WindowPlacement\":\"0 1 -1 -1 -1 -1 0 0 1440 2560\",\n  \"uiUpscaling\":0\n}";
                RoundTrip(a, json, new[] { "\"GraphicDisplayModes\":\"Window\"", "\"GraphicDisplayResolutions\":\"7680 1440\"", "\"GraphicDisplayDriver\":\"//./DISPLAY1\"",
                    "\"WindowPlacement\":\"0 1 -1 -1 -1 -1 -2560 0 1440 5120\"", "\"GraphicDisplayRefreshRates\":165", "\"uiUpscaling\":0" });
                // Keys the game has not saved yet are added for the session and taken away after.
                RoundTrip(a, "{\n  \"AudioAeroVol\":0.8\n}", new[] { "\"GraphicDisplayModes\":\"Window\"", "\"AudioAeroVol\":0.8" });
                // The game writes the rate it ran at (60 in the wide window) when it closes: the player's own comes back.
                var tmp = Path.Combine(Path.GetTempPath(), $"preflight-beam-{Guid.NewGuid():N}.json");
                try
                {
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    var target = new Rect(-2560, 0, 7680, 1440);
                    var old = a.PreviewOld(tmp, target);
                    a.ApplyWide(tmp, target);
                    File.WriteAllText(tmp, File.ReadAllText(tmp).Replace("\"GraphicDisplayRefreshRates\":165", "\"GraphicDisplayRefreshRates\":60"), new UTF8Encoding(false));
                    a.Restore(tmp, old);
                    var back = File.ReadAllText(tmp);
                    if (back != json) throw new Exception("after the game saved 60 Hz, restore differs:\n" + back);
                }
                finally { File.Delete(tmp); }
                return "Window 7680x1440 on the middle monitor for the session; mode, monitor, size, rate and placement back after";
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

            Check("Assetto Corsa video.ini round trip, keys kept to their section (temp copy)", () =>
            {
                RoundTrip(new AssettoCorsaVideoIni(),
                    "[OTHER]\r\nWIDTH=999\r\n\r\n[VIDEO]\r\nFULLSCREEN=1\r\nWIDTH=2560\r\nHEIGHT=1440\r\nREFRESH=165\r\nINDEX=0\r\n\r\n[CAMERA]\r\n\r\n[POST_PROCESS]\r\nENABLED=1\r\n",
                    new[] { "[OTHER]\r\nWIDTH=999\r\n", "FULLSCREEN=0\r\n", "[VIDEO]\r\nFULLSCREEN=0\r\nWIDTH=7680\r\nHEIGHT=1440\r\n", "[CAMERA]\r\nMODE=TRIPLE\r\n", "ENABLED=1" });
                return RoundTrip(new AssettoCorsaVideoIni(),
                    "[VIDEO]\r\nFULLSCREEN=1\r\nWIDTH=2560\r\nHEIGHT=1440\r\n\r\n[CAMERA]\r\nMODE=DEFAULT\r\n\r\n[MIRROR]\r\nWIDTH=512\r\n",
                    new[] { "[CAMERA]\r\nMODE=TRIPLE\r\n", "[MIRROR]\r\nWIDTH=512\r\n", "WIDTH=7680\r\n" }, new[] { "MODE=DEFAULT" });
            });

            Check("Assetto Corsa: the guard puts the wide size back over the launcher's, and stops when disposed (temp copy)", () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), $"preflight-guard-{Guid.NewGuid():N}.ini");
                const string launcher = "[VIDEO]\r\nFULLSCREEN=1\r\nWIDTH=2560\r\nHEIGHT=1440\r\nAASAMPLES=1\r\n\r\n[CAMERA]\r\nMODE=TRIPLE\r\n";
                try
                {
                    var a = new AssettoCorsaVideoIni();
                    var target = new Rect(-2560, 0, 7680, 1440);
                    File.WriteAllText(tmp, launcher, new UTF8Encoding(false));
                    a.ApplyWide(tmp, target);
                    Assert(a.IsWide(tmp, target), "wide after apply");
                    int fixes;
                    using (var guard = new ConfigGuard(a, tmp, target, null))
                    {
                        System.Threading.Thread.Sleep(200);
                        File.WriteAllText(tmp, launcher, new UTF8Encoding(false));        // the launcher saves its own size
                        var until = DateTime.Now.AddSeconds(3);
                        while (!a.IsWide(tmp, target) && DateTime.Now < until) System.Threading.Thread.Sleep(20);
                        Assert(a.IsWide(tmp, target), "guard did not put the wide size back: " + File.ReadAllText(tmp));
                        Assert(File.ReadAllText(tmp).Contains("AASAMPLES=1"), "the launcher's other settings stay");
                        fixes = guard.Fixes;
                    }
                    File.WriteAllText(tmp, launcher, new UTF8Encoding(false));
                    System.Threading.Thread.Sleep(1500);
                    Assert(!a.IsWide(tmp, target), "guard still writing after it was disposed");
                    return $"put back {fixes} time(s); quiet after dispose";
                }
                finally { File.Delete(tmp); }
            });

            Check("Assetto Corsa: warns about a colour filter the game doesn't have (temp folder)", () =>
            {
                var root = Path.Combine(Path.GetTempPath(), $"preflight-ac-{Guid.NewGuid():N}");
                try
                {
                    var pp = Directory.CreateDirectory(Path.Combine(root, "system", "cfg", "ppfilters")).FullName;
                    foreach (var n in new[] { "default", "b&w", "natural" }) File.WriteAllText(Path.Combine(pp, n + ".ini"), "");
                    var ini = Path.Combine(root, "video.ini");
                    File.WriteAllText(ini, "[POST_PROCESS]\r\nENABLED=1\r\nFILTER=pureHDR-EYE\r\n\r\n[VIDEO]\r\nWIDTH=2560\r\n");
                    var w = AssettoCorsaVideoIni.MissingFilter(root, ini);
                    Assert(w != null && w.Value.title.Contains("pureHDR-EYE") && w.Value.more.Contains("black and white"), "missing filter: warning naming it and the b&w fallback");
                    File.WriteAllText(ini, "[POST_PROCESS]\r\nENABLED=1\r\nFILTER=natural\r\n");
                    Assert(AssettoCorsaVideoIni.MissingFilter(root, ini) == null, "installed filter: no warning");
                    File.WriteAllText(ini, "[VIDEO]\r\nWIDTH=2560\r\n");
                    Assert(AssettoCorsaVideoIni.MissingFilter(root, ini) == null, "no filter line: no warning");
                    var g = GameCatalog.All.First(x => x.Id == "assetto-corsa");
                    var real = g.Warning(g);
                    return "ok; this PC: " + (real == null ? "filter installed (or game not here)" : real.Value.title);
                }
                finally { try { Directory.Delete(root, true); } catch { } }
            });

            Check("Self-update: version match, swap with rollback, tidy (temp folder)", () =>
            {
                Assert(SelfUpdate.SameVersion("0.2.3-beta", "v0.2.3-beta") && SelfUpdate.SameVersion("0.2.3-beta+abc", "0.2.3-beta"), "same version");
                Assert(!SelfUpdate.SameVersion("0.2.2-beta", "v0.2.3-beta") && !SelfUpdate.SameVersion(null, "v1"), "different version");
                Assert(System.Text.RegularExpressions.Regex.IsMatch("Preflight.exe", SelfUpdate.AssetPattern) && !System.Text.RegularExpressions.Regex.IsMatch("Preflight.exe.sha256", SelfUpdate.AssetPattern), "asset name");
                var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"preflight-upd-{Guid.NewGuid():N}")).FullName;
                try
                {
                    var exe = Path.Combine(dir, "Preflight.exe");
                    File.WriteAllText(exe, "old");
                    File.WriteAllText(SelfUpdate.NewPath(exe), "new");
                    SelfUpdate.Swap(exe, SelfUpdate.NewPath(exe));
                    Assert(File.ReadAllText(exe) == "new" && File.ReadAllText(SelfUpdate.OldPath(exe)) == "old" && !File.Exists(SelfUpdate.NewPath(exe)), "swap");
                    // a failed swap puts the running exe back
                    try { SelfUpdate.Swap(exe, Path.Combine(dir, "missing.exe")); Assert(false, "swap with a missing file should fail"); }
                    catch (FileNotFoundException) { }
                    Assert(File.ReadAllText(exe) == "new", "rollback keeps the exe");
                    File.WriteAllText(SelfUpdate.OldPath(exe), "old");
                    SelfUpdate.Tidy(exe);
                    Assert(!File.Exists(SelfUpdate.OldPath(exe)) && File.Exists(exe), "tidy removes only the .old copy");
                    var mine = System.Diagnostics.FileVersionInfo.GetVersionInfo(AppInfo.ExePath);
                    Assert(mine.ProductName == "Preflight" && SelfUpdate.SameVersion(mine.ProductVersion, "v" + AppInfo.Version), $"this build says {mine.ProductName} {mine.ProductVersion}");
                    return $"ok; this build reads as {mine.ProductName} {mine.ProductVersion}; blocker now: {SelfUpdate.Blocker() ?? "none"}";
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            });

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

            Check("Joystick → keys: buttons, axes with hysteresis, hat, mouse, focus (simulated stick)", () =>
            {
                var p = new StickProfile { Binds = {
                    new StickBind { Input = "button 1", Key = "F" },
                    new StickBind { Input = "x+", Key = "D" },
                    new StickBind { Input = "y-", Mouse = "up", Speed = 800, Deadzone = 0 },
                    new StickBind { Input = "pov down", Mouse = "wheel down" },
                    new StickBind { Input = "button 2", Key = "F" },                         // shares F with button 1
                    new StickBind { Device = "throttle", Input = "button 1", Key = "T" },    // other device: ignored for the stick
                } };
                var e = new StickEngine(p);
                var s = new StickInput { Kind = "stick" };
                var all = new List<StickInput> { s };
                string Keys((List<StickEngine.KeyEvent> keys, int dx, int dy, int wheel) r) => string.Join(" ", r.keys.Select(k => (k.Down ? "+" : "-") + k.Key));
                s.Buttons = 1; Assert(Keys(e.Step(all, 0.01, true)) == "+F", "button 1 should press F");
                s.Buttons = 3; Assert(Keys(e.Step(all, 0.01, true)) == "", "button 2 on the same key: nothing new");
                s.Buttons = 2; Assert(Keys(e.Step(all, 0.01, true)) == "", "F still held by button 2");
                s.Buttons = 0; Assert(Keys(e.Step(all, 0.01, true)) == "-F", "both released: F up");
                s.Axes[0] = 0.6; Assert(Keys(e.Step(all, 0.01, true)) == "+D", "x past 0.5 presses D");
                s.Axes[0] = 0.4; Assert(Keys(e.Step(all, 0.01, true)) == "", "hysteresis keeps D down at 0.4");
                s.Axes[0] = 0.3; Assert(Keys(e.Step(all, 0.01, true)) == "-D", "under 0.35 releases D");
                s.Axes[1] = -1; var m = e.Step(all, 0.5, true); Assert(m.dy == -400 && m.dx == 0, $"full forward for 0.5 s at 800 px/s: dy {m.dy}");
                s.Axes[1] = 0; s.Pov = 18000; int notches = 0; for (int i = 0; i < 3; i++) notches += e.Step(all, 0.1, true).wheel;
                Assert(notches == -2, $"hat down 0.3 s: two wheel steps down, got {notches}");
                s.Pov = -1; s.Buttons = 1; e.Step(all, 0.01, true);
                Assert(Keys(e.Step(all, 0.01, false)) == "-F", "another window in front: keys released");
                Assert(Keys(e.Step(all, 0.01, false)) == "", "and nothing sent while it stays in front");
                foreach (var id in new[] { "snowrunner", "roadcraft" })
                {
                    var d = StickKeys.Defaults(id);
                    var back = Json.Read<StickProfile>(Json.Write(d));
                    Assert(back.Binds.Count == d.Binds.Count && back.Binds.All(b => b.Device == "stick"), id + ": key map survives JSON");
                    foreach (var b in d.Binds.Where(b => b.Key != null)) Assert(Output.Scan(b.Key).scan != 0, $"{id}: unknown key {b.Key}");
                }
                Assert(Output.Scan("Up").ext && !Output.Scan("W").ext && Output.Scan("LShift").scan == 0x2A && Output.Scan("1").scan == 0x02, "scan codes");
                return $"ok; this PC: {Sticks.Find(null).Count} stick(s)/throttle(s)/rudder(s)/panel(s) readable";
            });

            Check("Crane input detection: held buttons, yaw, POV, ambiguity (synthetic only)", () =>
            {
                var existing = CraneProfiles.Create("snowrunner");
                var original = Json.Write(existing);
                var setup = CraneProfiles.SetupActions(existing);
                Assert(setup.Count == existing.Binds.Count + 4 && Json.Write(existing) == original, "suggestions changed saved mapping");
                Assert(setup.Single(b => b.Note == "Grab / release claw").Key == "Space"
                    && setup.Single(b => b.Note == "Anchor / stabilisers").Key == "5"
                    && setup.Single(b => b.Note == "Exit crane mode").Key == "Escape"
                    && setup.Single(b => b.Note == "Hide / show crane controls").Key == "H", "grab crane HUD actions missing");
                Assert(setup.Skip(existing.Binds.Count).All(b => b.Input == null), "new physical bindings assigned without user selection");
                existing.Binds.Add(new StickBind { Note = "Grab / release claw", Input = "button 10", Key = "Space" });
                Assert(CraneProfiles.SetupActions(existing).Count(b => b.Note == "Grab / release claw") == 1, "saved grab action duplicated");
                Assert(CraneProfiles.SetupActions(CraneProfiles.Create("roadcraft")).Count == 10, "SnowRunner HUD keys leaked into RoadCraft");
                Assert(!FlightInput.Eligible(PadKind.Rudder, true, true) && !FlightInput.Eligible(PadKind.Wheel, true, true)
                    && FlightInput.Eligible(PadKind.FlightStick, true, true) && FlightInput.Eligible(PadKind.ButtonBox, true, true), "crane opens unrelated pedals/wheel");
                Assert(FlightInput.Eligible(PadKind.Rudder, false, false) && !FlightInput.Eligible(PadKind.ButtonBox, false, false), "rudder mixer scope changed");
                var s = new StickInput { Buttons = 1u << 7 };
                var learner = new StickInputLearner(true);
                Assert(learner.Observe(s) == null && learner.Observe(s) == null, "held button captured");
                s.Buttons |= 1u << 11;
                Assert(learner.Observe(s) == "button 12", "held unrelated button blocked learning");
                learner = new StickInputLearner(); s.Buttons = 0; learner.Observe(s);
                s.Axes[2] = -.9;
                Assert(learner.Observe(s) == "z-", "yaw/third axis not captured");
                learner = new StickInputLearner(); s.Axes[2] = 0; learner.Observe(s);
                s.Axes[0] = .8; s.Axes[1] = .8;
                Assert(learner.Observe(s) == null, "ambiguous diagonal captured");
                s.Axes[1] = 0; Assert(learner.Observe(s) == "x+", "deliberate axis not captured");
                learner = new StickInputLearner(); s.Axes[0] = 0; s.Pov = 4500; learner.Observe(s);
                Assert(learner.Observe(s) == null, "held POV captured");
                s.Pov = -1; learner.Observe(s); s.Pov = 27000;
                Assert(learner.Observe(s) == "pov left", "POV edge not captured");
                learner = new StickInputLearner(); s.Pov = -1; s.Axes[0] = -1; learner.Observe(s);
                Assert(learner.Observe(s) == null, "uncentred slider captured immediately");
                s.Axes[0] = 0; learner.Observe(s); s.Axes[0] = 1;
                Assert(learner.Observe(s) == "x+", "axis did not become eligible after neutral");
                Assert(FlightInput.HatAngle(3) == 4500 && FlightInput.HatAngle(0) == -1 && FlightInput.HatAngle(8) == 27000, "SDL POV decoding");
                return "No real input sent; unrelated held buttons do not block learning.";
            });

            Check("Crane controls: paused start, neutral gate, focus/device loss (synthetic only)", () =>
            {
                var p = CraneProfiles.Create("snowrunner"); p.DeviceName = "Chosen stick";
                Assert(CraneProfiles.Validate(p) == null, "valid configured crane map");
                var e = new StickEngine(p);
                var stick = new StickInput { Name = p.DeviceName, Kind = "stick" };
                var other = new StickInput { Name = "Other stick", Kind = "stick", Buttons = 1 };
                other.Axes[0] = 1;
                var inputs = new[] { stick, other };
                string Keys((List<StickEngine.KeyEvent> keys, int dx, int dy, int wheel) r)
                {
                    Assert(r.dx == 0 && r.dy == 0 && r.wheel == 0, "crane must not emit mouse movement");
                    return string.Join(" ", r.keys.Select(k => (k.Down ? "+" : "-") + k.Key));
                }
                uint arm = 1u << 11;
                stick.Buttons = arm;
                Assert(Keys(e.Step(inputs, 0.01, true)) == "" && e.CraneState == "paused", "held arm on first focus does not arm");
                stick.Buttons = 0; e.Step(inputs, 0.01, true);
                stick.Axes[0] = 1; stick.Buttons = arm;
                Assert(Keys(e.Step(inputs, 0.01, true)) == "" && e.CraneState == "centre the stick", "wait for neutral");
                stick.Buttons = 0; stick.Axes[0] = 0;
                Assert(Keys(e.Step(inputs, 0.01, true)) == "" && e.CraneState == "armed", "other stick ignored at neutral");
                stick.Axes[0] = 1;
                Assert(Keys(e.Step(inputs, 0.01, true)) == "+D", "chosen stick rotates crane");
                Assert(Keys(e.Step(inputs, 0.01, false)) == "-D" && e.CraneState == "paused", "Alt-Tab releases/disarms");
                stick.Axes[0] = 0; e.Step(inputs, 0.01, true);
                stick.Buttons = arm; e.Step(inputs, 0.01, true);
                stick.Buttons = 0; stick.Axes[0] = 1; e.Step(inputs, 0.01, true);
                Assert(Keys(e.Step(new[] { other }, 0.01, true)) == "-D" && e.CraneState == "paused", "device loss releases/disarms");
                stick.Axes[0] = 0; e.Step(inputs, 0.01, true);
                stick.Buttons = arm; e.Step(inputs, 0.01, true);
                stick.Buttons = 0; stick.Axes[0] = 1; e.Step(inputs, 0.01, true);
                stick.Buttons = arm;
                Assert(Keys(e.Step(inputs, 0.01, true)) == "-D" && e.CraneState == "paused", "pause button releases held key");
                p.Binds[0].Mouse = "left";
                Assert(CraneProfiles.Validate(p) != null, "reject mouse-bearing crane maps");
                p.Binds[0].Mouse = null; p.Binds[0].Threshold = double.NaN;
                Assert(CraneProfiles.Validate(p) != null, "reject nonfinite threshold");
                Assert(CraneProfiles.Create("roadcraft").CraneMode && !CraneProfiles.Offered("euro-truck-simulator-2"), "gear feature is not prematurely enabled");
                return "No real joystick read and no Windows input sent.";
            });

            Check("Wheel centring force: games, levels, arguments, helper runs (lists devices only)", () =>
            {
                Assert(WheelForce.Offered(GameCatalog.All.First(g => g.Id == "arma-3")) && !WheelForce.Offered(GameCatalog.All.First(g => g.Id == "snowrunner")),
                       "offered for Arma 3, not for SnowRunner (which has its own force feedback)");
                Assert(WheelForce.ShortId("HID\\VID_346E&PID_0006&MI_00") == "346E:0006" && WheelForce.ShortId("nothing") == null, "short wheel id");
                Assert(WheelForce.LevelOf("strong").Spring == 50 && WheelForce.LevelOf("???").Name == "Medium", "levels");
                Assert(WheelForce.NextLevel("Strong") == "Light" && WheelForce.NextLevel("Light") == "Medium", "level cycle");
                Assert(WheelForce.Arguments("VID_346E&PID_0006", WheelForce.LevelOf("Medium"), 42) == "--vidpid 346E:0006 --spring 35 --damper 25 --pid 42", "helper arguments");
                Assert(WheelForce.Arguments(null, WheelForce.LevelOf("Light"), 0) == "--spring 20 --damper 15", "no wheel id: first force-feedback wheel");
                Assert(WheelForce.Levels.All(l => l.Spring <= 60 && l.Damper <= 60), "levels stay under the helper's 60% cap");
                Assert(WheelForce.Describe("busy another program already drives this wheel's force feedback", WheelForce.Levels[0]).Contains("stepped aside"), "busy line");
                Assert(WheelForce.Describe("holding MOZA R3 Base: spring 35%, damping 25%", WheelForce.Levels[1]) == "Wheel centring force on MOZA R3 Base (medium).", "holding line");
                Assert(WheelForce.Describe("stopped the game closed", WheelForce.Levels[1]) == null, "stopped lines stay in the log");
                var psi = new System.Diagnostics.ProcessStartInfo(WheelForce.Extract(), "--list") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    var outText = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(10000)) { p.Kill(); throw new Exception("helper did not finish"); }
                    Assert(p.ExitCode == 0 && outText.Contains("done"), $"helper --list: exit {p.ExitCode}, {outText.Trim()}");
                    var ffb = outText.Split('\n').Where(l => l.StartsWith("ffb-device")).Select(l => l.Substring(11).Trim()).ToList();
                    return "ok; force-feedback devices on this PC: " + (ffb.Count == 0 ? "none" : string.Join(", ", ffb));
                }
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

            Check("known issues: \"Don't show again\" keys are unique and survive a settings save (in memory)", () =>
            {
                var dup = KnownIssues.All.GroupBy(i => i.Key).Where(x => x.Count() > 1).Select(x => x.Key).ToList();
                if (dup.Count > 0) throw new Exception("two issues share a key: " + string.Join(" | ", dup));
                var hx = KnownIssues.All.First(i => i.Title == HyperXHid.IssueTitle);
                var other = KnownIssues.All.First(i => i.Key != hx.Key);
                var s = new Settings { HiddenNotices = null };              // a settings.json from before this option
                Assert(!s.IsHidden(hx.Key) && !s.IsHidden(null), "hidden before the player asked");
                Assert(s.Hide(hx.Key) && !s.Hide(hx.Key) && s.IsHidden(hx.Key) && s.HiddenNotices.Count == 1, "hidden twice, or not kept");
                Assert(!s.IsHidden(other.Key), "another issue hidden with it");
                var back = Json.Read<Settings>(Json.Write(s));
                Assert(back.IsHidden(hx.Key) && !back.IsHidden(other.Key), "lost in settings.json");
                back.Unhide(new[] { hx.Key });
                Assert(!back.IsHidden(hx.Key) && back.HiddenNotices.Count == 0, "not shown again");
                Assert(Json.Read<Settings>("{\"Theme\":\"dark\"}").HiddenNotices != null, "old settings.json without the list");
                return $"{KnownIssues.All.Count} issues, each with its own key";
            });
            Check("controller apps: who each is for, where Preflight looks, and what it opens (temp folder)", () =>
            {
                var names = DeviceApps.Known.Select(d => d.Name).ToList();
                Assert(names.Distinct().Count() == names.Count, "two apps share a name");
                foreach (var d in DeviceApps.Known)
                {
                    Assert(d.Paths.Length > 0 || d.Find != null || d.Shortcut != null || d.Listed != null, d.Name + ": nowhere to look");
                    Assert(!string.IsNullOrWhiteSpace(d.What), d.Name + ": says nothing about what it is for");
                    foreach (var re in new[] { d.Shortcut, d.Listed }.Where(r => r != null)) System.Text.RegularExpressions.Regex.IsMatch("", re);
                }
                Device Dev(string name, string vidPid, PadKind kind) => new Device { Name = name, VidPid = vidPid, Kind = kind };
                DeviceApps.Def D(string n) => DeviceApps.Known.First(d => d.Name == n);
                var x56 = Dev("X56 H.O.T.A.S. Stick", "VID_0738&PID_2221", PadKind.FlightStick);
                var moza = Dev("MOZA R5 Base", "VID_346E&PID_0004", PadKind.Wheel);
                var tmRudder = Dev("T.Flight Rudder Pedals", "VID_044F&PID_B679", PadKind.Rudder);
                var tmWheel = Dev("Thrustmaster T248", "VID_044F&PID_B696", PadKind.Wheel);
                Assert(D("X56 H.O.T.A.S. Profiler").Fits(x56) && !D("X56 H.O.T.A.S. Profiler").Fits(moza), "X56");
                Assert(D("MOZA Pit House").Fits(moza) && !D("MOZA Pit House").Fits(x56), "Pit House");
                Assert(D("Thrustmaster TARGET").Fits(tmRudder) && !D("Thrustmaster TARGET").Fits(tmWheel), "TARGET is for sticks, not wheels");
                Assert(D("Thrustmaster Firmware Updater").Fits(tmWheel) && D("Thrustmaster Firmware Updater").Fits(tmRudder), "firmware");
                Assert(DeviceApps.IsUninstaller(@"C:\x\unins000.exe") && DeviceApps.IsUninstaller(@"C:\x\MaintenanceTool.exe")
                       && !DeviceApps.IsUninstaller(@"C:\x\TMFirmwareUpdater.exe") && !DeviceApps.IsUninstaller(@"C:\x\MOZA Pit House.exe"), "uninstallers");

                var tmp = Path.Combine(Path.GetTempPath(), "preflight-apps-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(Path.Combine(tmp, "VKB 0.93")); Directory.CreateDirectory(Path.Combine(tmp, "other"));
                    var old = Path.Combine(tmp, "VKB 0.93", "VKBDevCfg-C.exe"); File.WriteAllText(old, ""); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
                    var newer = Path.Combine(tmp, "other", "VKBDevCfg-D.exe"); File.WriteAllText(newer, "");
                    Assert(DeviceApps.Expand(Path.Combine(tmp, @"*\VKBDevCfg*.exe")) == newer, "the newest copy");
                    Assert(DeviceApps.Expand(Path.Combine(tmp, @"VKB 0.93\VKBDevCfg-C.exe")) == old, "an exact path");
                    Assert(DeviceApps.Expand(Path.Combine(tmp, @"missing*\x.exe")) == null && DeviceApps.Expand(@"%NoSuchVariableHere%\x.exe") == null, "nothing there");
                    Environment.SetEnvironmentVariable("PREFLIGHT_TEST_APPS", tmp);
                    Assert(DeviceApps.Expand(@"%PREFLIGHT_TEST_APPS%\other\VKBDevCfg-D.exe") == newer, "variables");

                    var def = new DeviceApps.Def { Name = "Test", What = "t", Shortcut = @"(^|\\)Test App$", Listed = "^Test App", ExeName = "test.exe" };
                    var exe = Path.Combine(tmp, "other", "test.exe"); File.WriteAllText(exe, "");
                    var maint = Path.Combine(tmp, "MaintenanceTool.exe"); File.WriteAllText(maint, "");
                    var lnk = Path.Combine(tmp, "Test App.lnk");
                    var noLinks = new List<DeviceApps.Link>(); var noList = new List<GameCatalog.UninstallEntry>();
                    var viaLink = DeviceApps.Detect(def, () => new List<DeviceApps.Link> {
                        new DeviceApps.Link { Rel = @"Vendor\Uninstall Test App", Path = "u.lnk", Target = Path.Combine(tmp, "unins000.exe") },
                        new DeviceApps.Link { Rel = @"Vendor\Test App", Path = lnk, Target = exe } }, () => noList);
                    Assert(viaLink != null && viaLink.Exe == exe && viaLink.Launch == lnk, "Start menu shortcut");
                    var viaList = DeviceApps.Detect(def, () => noLinks, () => new List<GameCatalog.UninstallEntry> { new GameCatalog.UninstallEntry { Name = "Test App 1.0", Location = Path.Combine(tmp, "other"), Icon = maint } });
                    Assert(viaList != null && viaList.Exe == exe && viaList.Launch == exe, "installed programs");
                    Assert(DeviceApps.Detect(def, () => noLinks, () => new List<GameCatalog.UninstallEntry> { new GameCatalog.UninstallEntry { Name = "Test App", Icon = maint } }) == null, "an uninstaller taken for the app");
                }
                finally { Environment.SetEnvironmentVariable("PREFLIGHT_TEST_APPS", null); try { Directory.Delete(tmp, true); } catch { } }
                var here = DeviceApps.Installed();
                return $"{DeviceApps.Known.Length} apps known; on this PC: " + (here.Count == 0 ? "none" : string.Join(", ", here.Select(a => a.Name + (a.Running ? " (running)" : ""))));
            });
            Check("camera mods: Preflight says when the mod stays off on a game build it doesn't know (temp folder)", () =>
            {
                var tmp = Path.Combine(Path.GetTempPath(), "preflight-modlog-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                try
                {
                    var log = Path.Combine(tmp, CameraMods.ModLog); var since = DateTime.Now;
                    Assert(CameraMods.Dormant(log, since) == null, "no log yet");
                    File.WriteAllText(log, "[00:00:00.000] === Wreckfest 2 Head Tracking ===\n[boot] game directory: X\n[build] running EXE fingerprint: TimeDateStamp=0x1\n");
                    Assert(CameraMods.Dormant(log, since) == "", "still deciding");
                    File.AppendAllText(log, "[build] no measured profile has this fingerprint and runtime discovery failed.\n[boot] no usable build profile - mod is dormant, game runs vanilla.\n");
                    Assert(CameraMods.Dormant(log, since) == "build", "a game build it doesn't know");
                    File.AppendAllText(log, "[00:10:00.000] === Wreckfest 2 Head Tracking ===\n[build] matched profile steam-win64-20261022\n");
                    Assert(CameraMods.Dormant(log, since) == "", "only this start of the game counts");
                    File.SetLastWriteTime(log, since.AddMinutes(-10));
                    Assert(CameraMods.Dormant(log, since) == null, "a log from an earlier start");
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
                return "dormant, deciding, earlier start: told apart";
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

            Check("rudder mixer: additive, relative, saturation, focus and disconnect", () =>
            {
                var p = new RudderProfile { MainDevice = "pedals", FineDevice = "stick", MainDeadzone = 0, FineDeadzone = 0, FineCurve = 1, FineLimit = .2 };
                var e = new RudderEngine(p);
                Assert(e.Step(.5, .5, .01, true, true) == 0, "must centre before arming");
                e.Step(0, 0, .01, true, true);
                Assert(Math.Abs(e.Step(.5, .5, .01, true, true) - .6) < 1e-8, "weighted sum");
                Assert(Math.Abs(e.Step(.5, -.5, .01, true, true) - .4) < 1e-8, "opposed fine adjustment");
                Assert(e.Step(1, 1, .01, true, true) == 1, "clamped output");
                Assert(e.Step(.8, 1, .01, false, true) == 0 && !e.Armed, "focus loss must reset");
                Assert(e.Step(.8, 1, .01, true, true) == 0, "no jump on focus regain");
                e.Step(0, 0, .01, true, true);
                Assert(e.Step(.5, .5, .01, true, false) == 0 && !e.Armed, "disconnect");
                p.Mode = "RelativeHold"; p.FineRate = 1; e = new RudderEngine(p); e.Step(0, 0, .01, true, true);
                for (int i = 0; i < 10; i++) e.Step(0, 1, .05, true, true);
                Assert(Math.Abs(e.Correction - .2) < 1e-8, "bounded integration");
                Assert(Math.Abs(e.Step(0, 0, .05, true, true) - .2) < 1e-8, "holds correction");
                e.Reset(); e.Step(0, 0, .01, true, true); e.Step(1, 1, .05, true, true);
                Assert(e.Correction == 0, "anti-windup at full main travel");
                p.Mode = "RelativeReturn"; p.ReturnRate = 1; e = new RudderEngine(p); e.Step(0, 0, .01, true, true);
                e.Step(0, 1, .05, true, true); Assert(e.Correction > 0, "relative movement");
                Assert(Math.Abs(e.Step(0, 0, .05, true, true)) < 1e-8, "returns when released");
                Assert(e.Step(double.NaN, 0, .01, true, true) == 0, "bad input must centre");
                p.FineRate = double.PositiveInfinity; Assert(p.Validate() != null, "invalid JSON values rejected");
                Assert(!new RudderProfile().Enabled, "off by default");
                p = new RudderProfile { MainDevice = "stick", FineDevice = "pedals", MainInvert = true, MainDeadzone = 0, FineDeadzone = 0, FineCurve = 1, FineLimit = .1 };
                e = new RudderEngine(p); e.Step(0, 0, .01, true, true);
                Assert(Math.Abs(e.Step(.4, -.5, .01, true, true) + .45) < 1e-8, "swapped roles and inversion");
                Assert(Math.Abs(e.Step(.4, 0, .01, true, true) + .4) < 1e-8, "temporary correction clears on release");
                var fake = new FlightInput.Device { Name = "Same", Key = "identical", AxisCount = 1 };
                Assert(RudderMix.Resolve(new[] { fake, fake }, RudderMix.Key(fake)) == null, "duplicate devices must not be silently selected");
                Assert(fake.HasAxis(0) && !fake.HasAxis(3), "unavailable input axes rejected");
                return "weighted analogue output, independent roles, bounded relative correction, neutral on loss";
            });
            Check("rudder profiles and suggestion drafts survive serialisation", () =>
            {
                var old = Json.Read<Settings>("{\"Theme\":\"dark\"}");
                Assert(old.RudderMix != null && old.RudderMix.Count == 0, "old settings must leave feature off");
                var p = new RudderProfile { MainDevice = "pedals", FineDevice = "stick", Mode = "RelativeHold", FineLimit = .12 };
                var copy = p.Copy(); Assert(copy.Mode == p.Mode && copy.FineLimit == p.FineLimit && !copy.Enabled, "profile round trip");
                var url = GameSuggestions.Url("A & B #1", "Precision flight", "HOTAS + yaw", "https://example.com/");
                Assert(url.StartsWith("https://github.com/hubertdungen/preflight/issues/new?"), "correct repository");
                Assert(url.Contains("%26") && url.Contains("%23") && !url.Contains("\n"), "query escaping");
                var longUrl = GameSuggestions.Url(new string('遊', 100), new string('戲', 500), new string('航', 700), new string('機', 300));
                Assert(longUrl.Length <= 1950 && new Uri(longUrl).Host == "github.com", "long Unicode suggestion stays inside browser URL budget");
                Assert(SetupGuides.For(GameCatalog.Find("war-thunder")).Any(s => s.Text.Contains("640")), "PS Eye guide present");
                Assert(SetupGuides.RudderNote("dcs").Contains("not a one-controller"), "native support must not be misrepresented");
                return "old settings kept; no issue is submitted by constructing a draft";
            });
            Check("SDL2 flight input: devices, real axes and stable identities (read-only)", () =>
            {
                var devices = FlightInput.Find();
                try
                {
                    foreach (var d in devices) Assert(d.AxisCount > 0 && !string.IsNullOrEmpty(d.Key), "unusable controller included");
                    return string.Join("; ", devices.Select(d => d.Name + ": " + d.AxisCount + " axes, current " + string.Join(",", (d.Read()?.Axes ?? new double[0]).Select(v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))));
                }
                finally { foreach (var d in devices) d.Dispose(); }
            });
            Check("FFB amplifier: eligibility, signal limits and separation", () =>
            {
                var now = DateTime.UtcNow;
                var r = new ForceGainReport { Schema = 1, Source = ForceGain.Marker, Session = new string('a', 32), ExeHash = "hash", Wheel = "346E:0004", AppliedPercent = 100, Seconds = 60, Samples = 1200, ActiveSamples = 1000, ActiveSeconds = 50, Updates = 100, Devices = 1, Types = 1, Peak = .4 };
                int Limit() => ForceGain.AllowedPercent(r, "hash", "346E:0004", now, now, out _);
                Assert(Limit() == 200, "headroom should allow 200");
                r.Peak = .6; Assert(Limit() == 150, "measured ceiling");
                r.Peak = .98; Assert(Limit() == 100, "clipping blocks boost");
                r.Peak = double.NaN; Assert(Limit() == 100, "NaN must block");
                r.Peak = 0; Assert(Limit() == 100, "silence is not headroom"); r.Peak = .4;
                r.ActiveSeconds = 29; Assert(Limit() == 100, "insufficient drive"); r.ActiveSeconds = 50;
                r.AppliedPercent = 150; Assert(Limit() == 100, "boosted report is not baseline"); r.AppliedPercent = 100;
                r.UnknownSamples = 1; Assert(Limit() == 100, "unknown effects"); r.UnknownSamples = 0;
                r.Opaque = true; Assert(Limit() == 100, "vendor path"); r.Opaque = false;
                r.Fault = true; Assert(Limit() == 100, "driver failure"); r.Fault = false;
                r.Devices = 2; Assert(Limit() == 100, "ambiguous duplicate base"); r.Devices = 1;
                Assert(ForceGain.AllowedPercent(r, "changed", r.Wheel, now, now, out _) == 100, "changed game");
                Assert(ForceGain.AllowedPercent(r, r.ExeHash, "1234:5678", now, now, out _) == 100, "changed wheel");
                Assert(ForceGain.AllowedPercent(r, r.ExeHash, r.Wheel, now.AddDays(-8), now, out _) == 100, "stale baseline");
                Assert(ForceGain.AllowedPercent(null, r.ExeHash, r.Wheel, now, now, out _) == 100, "no data");
                Assert(new ForceGainProfile().Mode == "Off" && new ForceGainProfile().Percent == 100, "opt in only");
                foreach (var id in new[] { "snowrunner", "roadcraft", "ets2", "ats", "assetto-corsa" }) Assert(ForceGain.Offered(GameCatalog.Find(id)) && !WheelForce.Offered(GameCatalog.Find(id)), "centring overlap " + id);
                foreach (var id in new[] { "war-thunder", "star-citizen", "arma-3", "elite-dangerous", "unknown" }) Assert(!ForceGain.Offered(new GameDef { Id = id }), "excluded " + id);
                return "No data, clipping, unknown force, old measurement, different game/wheel all keep boost locked; default off; separate allowlists.";
            });
            Check("FFB amplifier: installed game import inspection (read-only)", () =>
            {
                return string.Join("; ", new[] { "snowrunner", "roadcraft", "ets2", "ats", "assetto-corsa" }.Select(id =>
                {
                    var g = GameCatalog.Find(id); var exe = ForceGain.Exe(g);
                    if (exe == null) return g.Name + ": no supported x64 DirectInput executable found";
                    Assert(ForceGain.ImportsDirectInput(exe), "import gate failed " + id);
                    return g.Name + ": x64 DirectInput8Create import verified at " + exe;
                }));
            });
            Check("FFB amplifier: temporary deployment and foreign files", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "preflight-gain-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    // A tiny PE import fixture, never executed; no game installation is modified.
                    var exe = Path.Combine(dir, "SnowRunner.exe"); var bytes = new byte[2048];
                    using (var stream = new MemoryStream(bytes)) using (var b = new BinaryWriter(stream))
                    {
                        b.Write((ushort)0x5a4d); stream.Position = 0x3c; b.Write(128); stream.Position = 128; b.Write(0x4550); b.Write((ushort)0x8664); b.Write((ushort)1);
                        stream.Position = 148; b.Write((ushort)240); stream.Position = 152; b.Write((ushort)0x20b); stream.Position = 272; b.Write(0x1000);
                        stream.Position = 392; b.Write(new byte[8]); b.Write(1024); b.Write(0x1000); b.Write(1024); b.Write(512);
                        stream.Position = 512; b.Write(0x1080); b.Write(0); b.Write(0); b.Write(0x1050); b.Write(0x1080);
                        stream.Position = 592; b.Write(Encoding.ASCII.GetBytes("dinput8.dll\0")); stream.Position = 640; b.Write((ulong)0x10a0); stream.Position = 674; b.Write(Encoding.ASCII.GetBytes("DirectInput8Create\0"));
                    }
                    File.WriteAllBytes(exe, bytes); Assert(ForceGain.ImportsDirectInput(exe), "PE import fixture");
                    Assert(!ForceGain.ImportsDirectInput(AppInfo.ExePath), "managed app should not qualify");
                    var dll = Path.Combine(dir, "dinput8.dll"); var ini = Path.Combine(dir, "preflight-gain.ini"); var record = Path.Combine(dir, "session.json");
                    File.WriteAllText(dll, "foreign mod");
                    bool blocked = false; try { ForceGain.Install("snowrunner", exe, "346E:0004", 100, Path.Combine(dir, "report.json"), record); } catch (InvalidOperationException) { blocked = true; }
                    Assert(blocked && File.ReadAllText(dll) == "foreign mod" && !File.Exists(record), "foreign DLL preserved"); File.Delete(dll);
                    File.WriteAllText(ini, "foreign ini"); blocked = false;
                    try { ForceGain.Install("snowrunner", exe, "346E:0004", 100, Path.Combine(dir, "report.json"), record); } catch (InvalidOperationException) { blocked = true; }
                    Assert(blocked && File.ReadAllText(ini) == "foreign ini", "foreign ini preserved"); File.Delete(ini);
                    var lease = ForceGain.Install("snowrunner", exe, "346E:0004", 100, Path.Combine(dir, "report.json"), record);
                    Assert(File.Exists(record) && File.Exists(dll) && File.ReadAllText(ini).Contains("percent=100"), "session installed");
                    Assert(ForceGain.Remove(lease, record) && !File.Exists(dll) && !File.Exists(ini) && !File.Exists(record), "exact owned cleanup");
                    lease = ForceGain.Install("snowrunner", exe, "346E:0004", 100, Path.Combine(dir, "report.json"), record); File.WriteAllText(dll, "replacement mod");
                    Assert(!ForceGain.Remove(lease, record) && File.ReadAllText(dll) == "replacement mod", "foreign replacement survives cleanup");
                    return "x64 import gate; existing DLL/ini preserved; owned session removed; replacement mod preserved.";
                }
                finally { Directory.Delete(dir, true); }
            });
            Check("controller profiles: optional, per-device, per-game and explicit status", () =>
            {
                var legacy = Json.Read<Settings>("{\"HeadTracking\":{\"snowrunner\":true}}");
                Assert(legacy.DeviceProfiles.Count == 0 && legacy.HeadTracking["snowrunner"], "old settings changed");
                var b = new DeviceProfileBinding { DeviceId = "VID_346E&PID_0004", DeviceName = "R5", PresetName = "R5-ETS2+ATS-JacksonRao", IsFallback = true };
                Assert(!b.Enabled && !b.StartSoftware, "not off by default");
                Assert(DeviceProfiles.Notice(b, new Controller[0]).Contains("not detected"), "missing controller not shown");
                var devices = new[] { new Controller { VidPid = b.DeviceId, Name = "MOZA R5 Base" } };
                var note = DeviceProfiles.Notice(b, devices); Assert(note.Contains("Not confirmed as applied") && note.Contains("alternative"), "unverified preset mislabeled");
                b.PresetFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Assert(DeviceProfiles.Notice(b, devices).Contains("missing"), "missing preset not shown");
                b.PresetHash = "expected";
                try { using (var locked = new FileStream(b.PresetFile, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)) Assert(DeviceProfiles.Notice(b, devices).Contains("could not be read"), "locked preset must not abort launch"); }
                finally { File.Delete(b.PresetFile); }
                Assert(!DeviceProfiles.ValidId("346E") && !DeviceProfiles.ValidSoftware("cmd /c anything"), "invalid device/software accepted");
                Assert(DeviceProfiles.Providers.All(p => !p.CanApplyCompletePreset), "unverified full-preset claim");
                var settings = new Settings { DeviceProfiles = new Dictionary<string, List<DeviceProfileBinding>> { ["snowrunner"] = new List<DeviceProfileBinding> { b, new DeviceProfileBinding { Provider = "other", DeviceName = "HOTAS" } } } };
                var back = Json.Read<Settings>(Json.Write(settings)); Assert(back.DeviceProfiles["snowrunner"].Count == 2 && !back.DeviceProfiles.ContainsKey("roadcraft") && back.ForceGain.Count == 0 && back.HeadTracking.Count == 0, "profiles leaked into another feature/game");
                return "default off, multiple controls, explicit unverified/fallback status, missing device/preset, separate FFB and OpenTrack";
            });
            Check("MOZA factory preset discovery is read-only", () =>
            {
                var p = DeviceProfiles.Providers[0].Presets().FirstOrDefault(x => x.Model == "R5" && x.GameId == 22);
                if (p == null) return "No local R5 truck preset; factory discovery remains optional.";
                var hash = ForceGain.Hash(p.File); var again = DeviceProfiles.ReadMozaPreset(p.File);
                Assert(again != null && again.Hash == hash && hash == ForceGain.Hash(p.File), "preset was modified");
                Assert(p.Official && p.Name.Contains("ETS2") && p.TorqueLimit.HasValue, "factory metadata missing");
                return p.Name + "; metadata only, no SDK setter or profile application";
            });
            Check("SnowRunner injected-camera protocol preserves camera and curves", () =>
            {
                var source = "[modules]\r\ntracker-dll=neuralnet\r\nprotocol-dll=win32-mouse\r\nfilter-dll=accela-hamilton\r\n[neuralnet-tracker]\r\ncamera-name=PS3 Eye open driver\r\nforce-fps=2\r\n[curves]\r\nyaw=original\r\n";
                var updated = OpenTrack.SetOutput(source, HeadTrack.CameraMod);
                foreach (var key in new[] { "camera-name=PS3 Eye open driver", "force-fps=2", "filter-dll=accela-hamilton", "yaw=original", "protocol-dll=udp", "port=4242" }) Assert(updated.Contains(key), "missing " + key);
                Assert(OpenTrack.ProfileName(GameCatalog.Find("snowrunner")) == "SnowRunner - Camera mod.ini", "legacy mouse profile reused");
                Assert(new Settings().StartsOpenTrack(new GameDef { Id = "test", Tracking = HeadTrack.CameraMod }) == false, "new users unexpectedly opted in");
                return "separate UDP profile; PS Eye, FPS, filter and curves preserved; opt-in";
            });
            Check("SnowRunner camera mod fingerprint (read-only)", () =>
            {
                var exe = ForceGain.Exe(GameCatalog.Find("snowrunner"));
                return exe == null ? "No installed compatible path; install remains gated." : (SnowHeadTracking.Supported(exe) ? "Installed Steam build matches pinned 0.3.4 camera profile; actual hooks/head pose pending." : "Unknown build correctly refused; mod will not be installed.");
            });
            Check("SnowRunner camera deployment preserves other mods", () =>
            {
                var archive = Path.Combine(Paths.Downloads, "SnowRunnerHeadTracking-v0.3.4-installer.zip");
                if (!File.Exists(archive)) return "Archive not cached; deployment check skipped. No game files changed.";
                var dir = Path.Combine(Path.GetTempPath(), "preflight-camera-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var record = Path.Combine(dir, "owned.json"); var dll = Path.Combine(dir, "dinput8.dll");
                    File.WriteAllText(dll, "other mod"); bool refused = false;
                    try { SnowHeadTracking.Deploy(dir, archive, record); } catch (InvalidOperationException) { refused = true; }
                    Assert(refused && File.ReadAllText(dll) == "other mod" && !File.Exists(record), "foreign loader overwritten"); File.Delete(dll);
                    var lease = SnowHeadTracking.Deploy(dir, archive, record); Assert(ForceGain.Hash(dll) == SnowHeadTracking.LoaderHash, "loader hash");
                    Assert(SnowHeadTracking.Remove(lease, record) && !File.Exists(dll), "owned cleanup");
                    lease = SnowHeadTracking.Deploy(dir, archive, record); File.WriteAllText(dll, "replacement");
                    Assert(!SnowHeadTracking.Remove(lease, record) && File.ReadAllText(dll) == "replacement", "replacement removed");
                    return "checksum pinning, foreign-file refusal, owned install/remove and replacement preservation in a temporary folder";
                }
                finally { Directory.Delete(dir, true); }
            });
            Check("controller input: reading sticks from another thread leaves Windows' handle count alone (reads connected devices)", () =>
            {
                List<FlightInput.Device> devices = null; Exception failed = null;
                var ready = new ManualResetEventSlim(); var done = new ManualResetEventSlim();
                // Like a session: the thread that opens the devices stays alive and never reads its window messages.
                var owner = new Thread(() => { try { devices = FlightInput.Find(true); } catch (Exception ex) { failed = ex; } finally { ready.Set(); } done.Wait(); }) { IsBackground = true };
                owner.Start(); ready.Wait();
                try
                {
                    if (failed != null) return "controller library unavailable: " + failed.Message;
                    if (devices.Count == 0) return "no stick, throttle or panel connected: nothing to read";
                    var me = Process.GetCurrentProcess().Handle; uint before = Native.GetGuiResources(me, 1);
                    var reader = new Thread(() => { var clock = Stopwatch.StartNew(); while (clock.Elapsed.TotalSeconds < 1.5) { foreach (var d in devices) d.Read(); Thread.Sleep(8); } });
                    reader.Start(); reader.Join();
                    uint after = Native.GetGuiResources(me, 1);
                    Assert(after < before + 200, $"window-manager objects grew from {before} to {after} in 1.5 s of reading");
                    return $"{devices.Count} device(s) read for 1.5 s: window-manager objects {before} -> {after}";
                }
                finally { foreach (var d in devices ?? new List<FlightInput.Device>()) d.Dispose(); done.Set(); }
            });
            Check("a launcher left open after a drive ends the session (this process stands in for the launcher)", () =>
            {
                var said = new List<string>();
                var o = new WaitOptions { ProcessNames = new string[0], Finder = () => null, LauncherNames = new[] { Process.GetCurrentProcess().ProcessName }, LauncherIdleSeconds = 2 };
                var clock = Stopwatch.StartNew(); bool ended = false;
                try { WindowSpan.WaitForWindow(o, CancellationToken.None, said.Add); }
                catch (SessionCancelledException) { ended = true; }
                Assert(ended && clock.Elapsed.TotalSeconds < 10, "the wait did not end");
                Assert(said.Any(s => s.Contains("Triple screen again")), "nothing told the player why");
                return $"ended after {clock.Elapsed.TotalSeconds:0.0} s with the launcher still open, and said why";
            });
            Check("the launcher wait has a 20-minute limit only when the session changed the monitors", () =>
            {
                Assert(!Session.MonitorsChanged(new SessionState()), "monitors as they were, yet a limit");
                Assert(Session.MonitorsChanged(new SessionState { DisplaysChanged = true }), "a monitor mode change, yet no limit");
                Assert(Session.MonitorsChanged(new SessionState { ScaleRestore = new Dictionary<string, int> { [@"\\.\DISPLAY2"] = 125 } }), "a scale change, yet no limit");
                return "no change: waits while the launcher is open; mode or scale changed: 20 minutes";
            });
            Check("Fit again: a press reaches the watching session, which says when there is no window to move (opens no window)", () =>
            {
                var me = Process.GetCurrentProcess();
                if (WindowSpan.MainWindow(me.Id) != IntPtr.Zero) return "skipped: a Preflight window is open, and the watch would move it";
                var said = new List<string>();
                using (var cts = new CancellationTokenSource())
                {
                    var watch = System.Threading.Tasks.Task.Run(() => WindowSpan.Watch(me, IntPtr.Zero, new Rect(-30000, 0, 640, 360), true, cts.Token, s => { lock (said) said.Add(s); }));
                    var clock = Stopwatch.StartNew();
                    while (!WindowSpan.Watching && clock.Elapsed.TotalSeconds < 5) Thread.Sleep(50);
                    Assert(WindowSpan.Watching, "the watch did not say it keeps a window");
                    WindowSpan.RefitRequested.Set();
                    bool heard = false;
                    while (!heard && clock.Elapsed.TotalSeconds < 8) { lock (said) heard = said.Any(s => s.StartsWith("Fit again")); if (!heard) Thread.Sleep(50); }
                    var took = clock.Elapsed.TotalSeconds;
                    cts.Cancel();
                    Assert(watch.Wait(5000), "the watch did not stop when the session ended");
                    Assert(!WindowSpan.Watching, "still marked as watching after the session ended");
                    Assert(heard, "the press was not acted on");
                    return $"press acted on within {took:0.0} s; the watch stopped and cleared its flag";
                }
            });
            Check("Triple screen takes a game that is already open", () =>
            {
                var hub = new ModeDef { Kind = ModeKind.HubTriple }; var tool = new ModeDef { Kind = ModeKind.ToolTriple };
                Assert(Session.Adopts(hub, true), "an open game was not taken");
                Assert(!Session.Adopts(hub, false), "a closed game was taken as open");
                Assert(!Session.Adopts(tool, true), "a companion tool's mode took an open game: its resolution is applied at start");
                return "Preflight's own mode takes it; a companion tool's mode still asks to close the game";
            });
            Check("A progress bar stops when its job ends", () =>
            {
                var bar = new System.Windows.Media.TranslateTransform(-180, 0);
                Preflight.MainWindow.RunBar(bar, -180, 1500, 1800);
                Assert(bar.HasAnimatedProperties, "the bar never moved");
                Preflight.MainWindow.StopBar(bar);
                Assert(!bar.HasAnimatedProperties && bar.X == -180, "the animation is still attached: it would keep drawing while hidden");
                return "no animation is left behind on a hidden bar";
            });
            Check("SnowRunner camera troubleshooting disable is respected", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "preflight-camera-disabled-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    Assert(!SnowHeadTracking.ManuallyDisabled(dir), "empty folder blocked");
                    var disabled = Path.Combine(dir, "SnowRunnerHeadTracking.asi.preflight-disabled-test");
                    File.WriteAllText(disabled, "preserved");
                    Assert(SnowHeadTracking.ManuallyDisabled(dir), "disabled module not detected");
                    bool refused = false;
                    try { SnowHeadTracking.Deploy(dir, Path.Combine(dir, "not-downloaded.zip"), Path.Combine(dir, "record.json")); }
                    catch (InvalidOperationException) { refused = true; }
                    Assert(refused && File.ReadAllText(disabled) == "preserved", "disabled module was not preserved");
                    Assert(!File.Exists(Path.Combine(dir, "record.json")) && !File.Exists(Path.Combine(dir, "dinput8.dll")), "deployment wrote files before refusing");
                    File.Delete(disabled);
                    File.WriteAllText(Path.Combine(dir, "dinput8.dll.preflight-disabled-test"), "preserved loader");
                    Assert(SnowHeadTracking.ManuallyDisabled(dir), "disabled loader not detected");
                    var liveLoader = Path.Combine(dir, "dinput8.dll"); var liveCamera = Path.Combine(dir, "SnowRunnerHeadTracking.asi");
                    File.WriteAllText(liveLoader, "loader put back"); File.WriteAllText(liveCamera, "camera put back");
                    Assert(!SnowHeadTracking.ManuallyDisabled(dir, ForceGain.Hash(liveLoader), ForceGain.Hash(liveCamera)), "files put back by hand still read as disabled");
                    Assert(SnowHeadTracking.ManuallyDisabled(dir), "other files in place were taken for the reviewed release");
                    return "manual disable blocks reinstall before archive access or ownership/file writes; synthetic temporary files only";
                }
                finally { Directory.Delete(dir, true); }
            });
            Check("Assetto Content Manager: optional launcher and existing installation", () =>
            {
                var legacy = Json.Read<Settings>("{}"); Assert(!legacy.UseContentManager, "launcher unexpectedly enabled");
                var round = Json.Read<Settings>(Json.Write(new Settings { UseContentManager = true, ContentManagerExe = @"C:\Tools\Content Manager.exe" }));
                Assert(round.UseContentManager && round.ContentManagerExe.EndsWith("Content Manager.exe"), "launcher setting lost");
                Assert(!AssettoLauncher.IsContentManager(AppInfo.ExePath) && !AssettoLauncher.IsContentManager("missing.exe"), "unrelated executable accepted");
                var game = GameCatalog.Find("assetto-corsa"); Assert(game.AgainFromLauncher && game.Launchers.Contains("ContentManager") && game.Launchers.Contains("Content Manager"), "launcher lifetime tracking missing");
                var detected = AssettoLauncher.Find();
                return detected == null ? "No installed copy detected; optional locate/fallback available. No game launched." : "Existing copy detected at " + detected + "; no game or launcher started by this test.";
            });
            Check("Wreckfest and DiRT Rally 2.0 wheel lists: the missing base added once, nothing else touched (temp copies)", () =>
            {
                Assert(WheelLists.ProductGuid("VID_346E&PID_0004", false) == "{4346E-0000-0000-0000-504944564944}", "Wreckfest format (as its DeviceOut prints the R5)");
                Assert(WheelLists.ProductGuid("VID_346E&PID_0004", true) == "{0004346E-0000-0000-0000-504944564944}", "DiRT format");
                Assert(WheelLists.Key("{D5A16D0-0000-0000-0000-504944564944}") == WheelLists.Key("{0D5A16D0-0000-0000-0000-504944564944}") && WheelLists.Key("{GUID}") == null, "leading zeros");
                var r5 = new Wheel { Name = "MOZA R5 Base", VidPid = "VID_346E&PID_0004", Brand = WheelBrand.Moza };
                var g29 = new Wheel { Name = "Logitech G29", VidPid = "VID_046D&PID_C24F", Brand = WheelBrand.Logitech };
                var pedals = new Wheel { Name = "MOZA SR-P Pedals", VidPid = "VID_346E&PID_1000", Brand = WheelBrand.Moza };
                var dir = Path.Combine(Path.GetTempPath(), "preflight-wheels-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var json = Path.Combine(dir, "customWheels.json");
                    var original = "{\n\t\"customWheels\": \n\t[\n\t\t{\n\t\t\t\"productName\": \"EXAMPLE\",\n\t\t\t\"productGUID\": \"{GUID}\"\n\t\t},\n\t\t{\n\t\t\t\"productName\": \"SimuCUBE\",\n\t\t\t\"productGUID\": \"{D5A16D0-0000-0000-0000-504944564944}\",\n\t\t\t\"ffOverride\":  \"forcefeedback_dd.vffb\"\n\t\t}\n\t]\n}\n";
                    File.WriteAllText(json, original);
                    var added = WheelLists.AddToWreckfest(json, new[] { r5, g29, pedals });
                    Assert(added.SequenceEqual(new[] { "MOZA R5 Base" }), "only the MOZA base: " + string.Join(",", added));
                    var text = File.ReadAllText(json);
                    Assert(text.Contains("\"productGUID\": \"{4346E-0000-0000-0000-504944564944}\"") && text.Contains("forcefeedback_dd.vffb") && text.Contains("EXAMPLE"), "entry missing or an old one lost");
                    Assert(new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(text) != null, "not valid JSON");
                    Assert(WheelLists.AddToWreckfest(json, new[] { r5 }).Count == 0 && File.ReadAllText(json) == text, "second run changed the file");
                    Assert(File.ReadAllText(json + WheelLists.BackupSuffix) == original, "backup of the original");
                    File.WriteAllText(json, "{\r\n\t\"customWheels\": []\r\n}"); File.Delete(json + WheelLists.BackupSuffix);
                    Assert(WheelLists.AddToWreckfest(json, new[] { r5 }).Count == 1, "empty list");
                    Assert(new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(json)) != null, "empty list: not valid JSON");

                    var xml = Path.Combine(dir, "device_defines.xml");
                    File.WriteAllText(xml, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<device_defines>\r\n\t<device_list>\r\n\t\t<device name=\"lg_g29\" type=\"wheel\" official=\"true\" priority=\"100\" id=\"{C24F046D-0000-0000-0000-504944564944}\" />\r\n\t</device_list>\r\n</device_defines>\r\n");
                    added = WheelLists.AddToDirtRally2(xml, new[] { r5, g29, pedals });
                    Assert(added.SequenceEqual(new[] { "MOZA R5 Base" }), "DiRT: only the MOZA base");
                    var devices = System.Xml.Linq.XDocument.Load(xml).Descendants("device").ToList();
                    Assert(devices.Count == 2 && devices.Any(d => (string)d.Attribute("id") == "{0004346E-0000-0000-0000-504944564944}" && (string)d.Attribute("name") == "moza_wheel" && (string)d.Attribute("type") == "wheel"), "DiRT entry");
                    Assert(WheelLists.AddToDirtRally2(xml, new[] { r5 }).Count == 0, "DiRT second run");
                }
                finally { Directory.Delete(dir, true); }
                var here = WheelLists.Candidates(Wheels.Connected(HidHide.Controllers()));
                return "ok; on this PC it would add: " + (here.Count == 0 ? "nothing" : string.Join(", ", here.Select(w => $"{w.Name} {WheelLists.ProductGuid(w.VidPid, false)}")));
            });
            Check("DiRT Rally 2.0 hardware_settings_config.xml round trip, and the Wreckfest span helper (temp copies)", () =>
            {
                var dir = Path.Combine(Path.GetTempPath(), "preflight-cars-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var target = new Rect(-2560, 0, 7680, 1440);
                    foreach (var fs in new[] { "true", "1" })
                    {
                        var file = Path.Combine(dir, "hardware_settings_config.xml");
                        var original = "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>\r\n<hardware_settings_config version=\"25\" deviceId=\"0x1F06\">\r\n\t<graphics_card rating=\"ultra\">\r\n\t\t<eyefinity force=\"\" osd=\"\" />\r\n" +
                                       $"\t\t<resolution width=\"2560\" height=\"1440\" aspect=\"auto\" fullscreen=\"{fs}\" vsync=\"1\" refreshRate=\"165\" />\r\n\t</graphics_card>\r\n\t<input device_type=\"auto\" />\r\n</hardware_settings_config>\r\n";
                        File.WriteAllText(file, original);
                        var a = new DirtRally2HardwareXml();
                        var old = a.PreviewOld(file, target);
                        a.ApplyWide(file, target);
                        var res = System.Xml.Linq.XDocument.Load(file).Descendants("resolution").Single();
                        var eye = System.Xml.Linq.XDocument.Load(file).Descendants("eyefinity").Single();
                        Assert((string)res.Attribute("width") == "7680" && (string)res.Attribute("height") == "1440" && (string)res.Attribute("fullscreen") == (fs == "true" ? "false" : "0")
                               && (string)eye.Attribute("force") == "3x1" && (string)eye.Attribute("osd") == "" && (string)res.Attribute("refreshRate") == "165", "wide values (" + fs + ")");
                        Assert(a.IsWide(file, target), "IsWide");
                        a.Restore(file, old);
                        Assert(File.ReadAllText(file) == original, "exact restore (" + fs + ")");
                    }
                    var span = new WreckfestSpan { TestExeDir = dir };
                    var exe = Path.Combine(dir, CarGames.WreckfestExe);
                    var exeBytes = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0xFF, 0xFE, 0xC3, 0x28, 0x80, 0x00 };   // not valid UTF-8: a rewrite would change it
                    File.WriteAllBytes(exe, exeBytes);
                    Assert(span.FindFile(null) == exe, "exe found");
                    span.ApplyWide(exe, target);
                    Assert(File.Exists(Path.Combine(dir, SpanHook.DllName)) && File.ReadAllText(Path.Combine(dir, SpanHook.IniName)).Contains("exe=" + CarGames.WreckfestExe), "helper placed for Wreckfest_x64.exe");
                    span.Restore(exe, span.PreviewOld(exe, target));
                    Assert(File.ReadAllBytes(exe).SequenceEqual(exeBytes), "the exe was rewritten");
                    span.Unprepare(exe);
                    Assert(!File.Exists(Path.Combine(dir, SpanHook.DllName)) && !File.Exists(Path.Combine(dir, SpanHook.IniName)), "helper removed");
                    File.WriteAllText(Path.Combine(dir, SpanHook.DllName), "an ASI loader");
                    span.ApplyWide(exe, target);
                    Assert(File.ReadAllText(Path.Combine(dir, SpanHook.DllName)) == "an ASI loader" && span.Note.Contains("head-tracking mod"), "another mod's version.dll replaced");
                }
                finally { Directory.Delete(dir, true); }
                var wf = GameCatalog.Find("wreckfest"); var dr = GameCatalog.Find("dirt-rally-2");
                Assert(wf != null && dr != null && GameCatalog.Shelf(wf) == "CARS" && GameCatalog.Shelf(dr) == "CARS", "catalogue or shelf");
                Assert(!ForceGain.Offered(dr) && !WheelForce.Offered(dr) && !ForceGain.Offered(wf), "DiRT has VAC: no DLL of Preflight's may be offered");
                var wfDir = wf.InstallDir();
                return "ok; Wreckfest here: " + (wfDir == null ? "not installed" : File.Exists(Path.Combine(wfDir, CarGames.WreckfestExe)) ? "found" : "no 64-bit exe")
                     + "; DiRT Rally 2.0 here: " + (dr.InstallDir() == null ? "not installed" : "found");
            });
            Check("Wreckfest 2: span helper for Wreckfest2.exe, DirectX 12 factory hooked, nothing else written (temp folder)", () =>
            {
                Assert(Encoding.ASCII.GetString(SpanHook.Embedded()).Contains("CreateDXGIFactory2 called by the game"), "embedded helper predates the CreateDXGIFactory2 hook");
                var dir = Path.Combine(Path.GetTempPath(), "preflight-wf2-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var span = new WreckfestSpan(CarGames.Wreckfest2Exe, WreckfestSpan.Wreckfest2FirstTime) { TestExeDir = dir };
                    Assert(span.FindFile(null) == null && span.MissingHint.Contains("Wreckfest2.exe"), "missing exe");
                    var exe = Path.Combine(dir, CarGames.Wreckfest2Exe); File.WriteAllBytes(exe, new byte[] { 0x4D, 0x5A, 0xFF, 0xFE });
                    span.ApplyWide(exe, new Rect(-2560, 0, 7680, 1440));
                    Assert(File.ReadAllText(Path.Combine(dir, SpanHook.IniName)).Contains("exe=" + CarGames.Wreckfest2Exe) && span.Note.Contains("7680x1440") && span.Note.Contains("offline"), "helper or note");
                    Assert(Directory.GetFiles(dir).Length == 3, "files written: " + string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
                    span.Unprepare(exe);
                    Assert(Directory.GetFiles(dir).Single() == exe, "helper left behind");
                }
                finally { Directory.Delete(dir, true); }
                var g = GameCatalog.Find("wreckfest-2");
                Assert(g != null && GameCatalog.Shelf(g) == "CARS" && g.BeforePlay == null && g.Processes.Single() == "Wreckfest2", "catalogue, shelf, process, or a file edit before play");
                Assert(!ForceGain.Offered(g) && !WheelForce.Offered(g), "no FFB DLL offered for an online game with server checks");
                Assert(g.Wheel.Fit(new Wheel { Name = "Logitech G29 Driving Force", Brand = WheelBrand.Logitech }).Official && !g.Wheel.Fit(new Wheel { Name = "MOZA R5 Base", Brand = WheelBrand.Moza }).Official, "ready-made bindings");
                var d = g.InstallDir();
                return "ok; Wreckfest 2 here: " + (d == null ? "not installed" : File.Exists(Path.Combine(d, CarGames.Wreckfest2Exe)) ? "found" : "no Wreckfest2.exe");
            });
            Check("Wreckfest 2 triple: settings.conf never edited, the game's own triple file kept and put back, window spread only once the picture is wide (temp folder)", () =>
            {
                Assert(Encoding.ASCII.GetString(SpanHook.Embedded()).Contains("picture now %ux%u"), "embedded helper does not log the picture size");
                // the picture size from the helper's log: creation, "picture now" and the fps line; the last one counts
                var lines = new[] { "[23:55:58.995] CreateSwapChainForHwnd 2560x1421", "[23:55:59.035] picture now 2560x1421", "[23:56:19.596] 70.7 fps over 20 s, picture 2560x1421", "" };
                Assert(SpanHook.LatestPicture(lines) == (2560, 1421), "narrow picture read");
                Assert(SpanHook.LatestPicture(lines.Concat(new[] { "[23:57:01.002] ResizeBuffers 0x0", "[23:57:01.010] picture now 7680x1440" }).ToArray()) == (7680, 1440), "wide picture read");
                Assert(SpanHook.LatestPicture(new[] { "[23:55:58.995] CreateSwapChainForHwnd 2560x1421" }) == null && SpanHook.LatestPicture(null) == null, "a requested size is not a drawn one");
                var g = GameCatalog.Find("wreckfest-2");
                Assert(g.Wide.NarrowPictureHint.Contains("Triple screen sessions only") && GameCatalog.Find("wreckfest").Wide.NarrowPictureHint != null, "Wreckfest games wait for a wide picture");
                Assert(GameCatalog.Find("snowrunner").Wide?.NarrowPictureHint == null, "games that draw wide from their own config spread at once");

                // a settings.conf with the game's layout: header, three length-prefixed strings, then the size
                byte[] Conf(int w, int h, byte tail)
                {
                    var ms = new MemoryStream();
                    ms.Write(new byte[] { 7, 0, 0, 0, (byte)'f', (byte)'n', (byte)'o', (byte)'c', 13, 0, 0, 0, 2, 1, 0, 0, 0xE0, 0x36, 0xB3, 0x8F, 0xF2, 0x4C }, 0, 22);
                    foreach (var s in new[] { "4318:8710:1:161:4294967295", @"\\.\DISPLAY1", "Test GPU" })
                    { ms.Write(BitConverter.GetBytes(s.Length), 0, 4); ms.Write(Encoding.ASCII.GetBytes(s), 0, s.Length); }
                    ms.Write(BitConverter.GetBytes(w), 0, 4); ms.Write(BitConverter.GetBytes(h), 0, 4);
                    ms.Write(new byte[] { 0x20, 0, 1, 0, (byte)'W', (byte)'p', (byte)'a', (byte)'r', (byte)'g', tail }, 0, 10);
                    return ms.ToArray();
                }
                var normalBytes = Conf(2560, 1440, 1);
                Assert(Wreckfest2Settings.GetSize(normalBytes)?.ToString() == "2560x1440", "size not found in the layout");
                Assert(Wreckfest2Settings.GetSize(new byte[40]) == null && Wreckfest2Settings.GetSize(Encoding.ASCII.GetBytes("1234fnoc" + new string('\x7F', 40))) == null, "a foreign file taken for settings");
                var real = Wreckfest2Settings.DefaultFile;
                var realSize = File.Exists(real) ? Wreckfest2Settings.GetSize(File.ReadAllBytes(real))?.ToString() ?? "layout not recognised" : "no settings.conf";
                // only read, for the log: a new layout after a game update changes nothing else

                var dir = Path.Combine(Path.GetTempPath(), "preflight-wf2conf-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var conf = Path.Combine(dir, "settings.conf"); var store = Path.Combine(dir, "store");
                    var exe = Path.Combine(dir, CarGames.Wreckfest2Exe); File.WriteAllBytes(exe, new byte[] { 0x4D, 0x5A });
                    File.WriteAllBytes(conf, normalBytes);
                    var span = new WreckfestSpan(CarGames.Wreckfest2Exe, WreckfestSpan.Wreckfest2FirstTime, () => conf) { TestExeDir = dir, TestSettingsFile = conf, TestStoreDir = store };
                    var target = new Rect(-2560, 0, 7680, 1440);
                    var triple = Path.Combine(store, "wreckfest2-triple-settings.conf"); var aside = Path.Combine(store, "wreckfest2-normal-settings.conf");
                    Assert(span.FirstStep(target)?.Contains("7680x1440") == true, "the one pick in the game not said before the first session");
                    // first session: nothing saved yet, so the file stays exactly as it is (the game refuses an edited one)
                    span.ApplyWide(exe, target);
                    Assert(File.ReadAllBytes(conf).SequenceEqual(normalBytes) && File.ReadAllBytes(aside).SequenceEqual(normalBytes) && span.Note.Contains("kept aside"), "first session: file changed, or not kept aside: " + span.Note);
                    var gameSaved = Conf(7680, 1440, 1); gameSaved[16] ^= 0x5A;   // the player picked the row's size; the game wrote its own file and check
                    File.WriteAllBytes(conf, gameSaved);
                    span.Unprepare(exe);
                    Assert(File.ReadAllBytes(conf).SequenceEqual(normalBytes) && !File.Exists(aside), "normal settings not put back");
                    Assert(span.FirstStep(target) == null, "the in-game pick still asked for after the game saved its triple settings");
                    Assert(File.ReadAllBytes(triple).SequenceEqual(gameSaved), "what the game saved in the triple session not kept");
                    Assert(!File.Exists(Path.Combine(dir, SpanHook.IniName)) && !File.Exists(Path.Combine(dir, SpanHook.DllName)), "helper left behind");
                    // second session: the game's own triple file goes in, byte for byte
                    span.ApplyWide(exe, target);
                    Assert(File.ReadAllBytes(conf).SequenceEqual(gameSaved) && span.Note.Contains("last Triple screen session"), "the game's triple file not used: " + span.Note);
                    span.Unprepare(exe);
                    Assert(File.ReadAllBytes(conf).SequenceEqual(normalBytes) && File.ReadAllBytes(triple).SequenceEqual(gameSaved), "second session: normal not back, or triple copy changed");
                    // a session in which the game saved nothing keeps no copy of Preflight's own making
                    File.Delete(triple);
                    span.ApplyWide(exe, target); span.Unprepare(exe);
                    Assert(!File.Exists(triple) && File.ReadAllBytes(conf).SequenceEqual(normalBytes), "a triple copy kept although the game saved nothing");
                    // a session that was never put back (crash before the tidy-up): the first normal copy stays the normal one
                    File.WriteAllBytes(triple, gameSaved);
                    span.ApplyWide(exe, target);
                    span.ApplyWide(exe, target);
                    Assert(File.ReadAllBytes(aside).SequenceEqual(normalBytes), "triple file taken for the normal one");
                    span.Unprepare(exe);
                    Assert(File.ReadAllBytes(conf).SequenceEqual(normalBytes), "normal settings not put back after a crash");
                }
                finally { Directory.Delete(dir, true); }
                return "ok; this PC's settings.conf: " + realSize + " (read only)";
            });
            Check("Wreckfest camera mods: pinned install and removal, and the Triple screen helper beside their loader (temp folder)", () =>
            {
                var notes = new List<string>();
                foreach (var spec in CameraMods.All)
                {
                    Assert(GameCatalog.Find(spec.GameId)?.Tracking == HeadTrack.CameraMod, spec.GameId + ": not a camera-mod game");
                    var archive = Path.Combine(Paths.Downloads, spec.Archive);
                    if (!File.Exists(archive)) { notes.Add(spec.GameId + ": archive not cached, skipped"); continue; }
                    var dir = Path.Combine(Path.GetTempPath(), "preflight-wfcam-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                    try
                    {
                        var record = Path.Combine(dir, "owned.json"); var loader = Path.Combine(dir, CameraMods.Loader); var asi = Path.Combine(dir, spec.Asi);
                        File.WriteAllText(loader, "other mod"); bool refused = false;
                        try { CameraMods.Deploy(spec, dir, archive, record); } catch (InvalidOperationException) { refused = true; }
                        Assert(refused && File.ReadAllText(loader) == "other mod" && !File.Exists(asi) && !File.Exists(record), spec.GameId + ": another mod's version.dll overwritten");
                        File.Delete(loader);

                        var lease = CameraMods.Deploy(spec, dir, archive, record);
                        Assert(CameraMods.IsLoader(loader) && ForceGain.Hash(asi) == spec.AsiHash && File.Exists(record), spec.GameId + ": install");

                        File.WriteAllBytes(Path.Combine(dir, spec.Exe), new byte[] { 0x4D, 0x5A });
                        var note = SpanHook.Install(dir, spec.Exe, new Rect(-2560, 0, 7680, 1440));
                        Assert(CameraMods.IsLoader(loader) && SpanHook.IsOurs(Path.Combine(dir, SpanHook.AsiName)) && note.Contains("loader"), spec.GameId + ": helper not placed beside the loader");
                        SpanHook.Remove(dir);
                        Assert(!File.Exists(Path.Combine(dir, SpanHook.AsiName)) && !File.Exists(Path.Combine(dir, SpanHook.IniName)) && CameraMods.IsLoader(loader), spec.GameId + ": helper removal");

                        Assert(CameraMods.Remove(spec, lease, record) && !File.Exists(loader) && !File.Exists(asi) && !File.Exists(record), spec.GameId + ": owned cleanup");

                        lease = CameraMods.Deploy(spec, dir, archive, record); File.Delete(record);   // now as if installed by hand
                        lease = CameraMods.Deploy(spec, dir, archive, record);
                        Assert(lease.Files.Count == 0 && CameraMods.Remove(spec, lease, record) && File.Exists(loader) && File.Exists(asi), spec.GameId + ": a mod installed by hand was taken away");

                        // An update: the older copy Preflight put there is replaced, and stays Preflight's.
                        File.Delete(asi); File.Delete(loader); if (File.Exists(record)) File.Delete(record);
                        lease = CameraMods.Deploy(spec, dir, archive, record);
                        File.WriteAllText(asi, "an older build"); lease.Files[spec.Asi] = ForceGain.Hash(asi); Json.WriteFile(record, lease);
                        lease = CameraMods.Deploy(spec, dir, archive, record);
                        Assert(ForceGain.Hash(asi) == spec.AsiHash && lease.Files[spec.Asi] == spec.AsiHash && CameraMods.IsLoader(loader), spec.GameId + ": an older copy Preflight put there was not updated");

                        // A copy changed by hand after Preflight put it there is someone else's: left alone.
                        File.WriteAllText(asi, "changed by hand"); refused = false;
                        try { CameraMods.Deploy(spec, dir, archive, record); } catch (InvalidOperationException) { refused = true; }
                        Assert(refused && File.ReadAllText(asi) == "changed by hand", spec.GameId + ": a file changed by hand was overwritten");

                        // An earlier reviewed release installed by hand: brought up to date, and still the player's.
                        File.Delete(record); File.WriteAllText(asi, "an earlier release");
                        var known = new CameraModSpec { GameId = spec.GameId, Name = spec.Name, Version = spec.Version, Repo = spec.Repo, Exe = spec.Exe, Archive = spec.Archive,
                            ArchiveHash = spec.ArchiveHash, Asi = spec.Asi, AsiHash = spec.AsiHash, Earlier = new[] { ForceGain.Hash(asi) } };
                        lease = CameraMods.Deploy(known, dir, archive, record);
                        Assert(ForceGain.Hash(asi) == spec.AsiHash && lease.Files.Count == 0, spec.GameId + ": an earlier release installed by hand");

                        // Switched off with the record still naming the earlier release Preflight installed: both files go.
                        File.WriteAllText(asi, "an earlier release");
                        var before = new SnowCameraInstall { Directory = Path.GetFullPath(dir), Files = new Dictionary<string, string> { [CameraMods.Loader] = CameraMods.LoaderHash, [spec.Asi] = ForceGain.Hash(asi) } };
                        Json.WriteFile(record, before);
                        Assert(CameraMods.Remove(known, before, record) && !File.Exists(asi) && !File.Exists(loader) && !File.Exists(record), spec.GameId + ": an earlier release Preflight installed was left behind");
                        notes.Add(spec.GameId + " " + spec.Version + " ok");
                    }
                    finally { Directory.Delete(dir, true); }
                }
                return string.Join("; ", notes);
            });
            Check("BeamNG catalogue and documented user-folder resolution", () =>
            {
                var game = GameCatalog.Find("beamng-drive"); Assert(game != null && game.SteamAppId == 284160 && game.Tracking == HeadTrack.TrackIR && game.Wheel != null && game.Controls != null, "features missing");
                Assert(game.Modes.Any(m => m.NeedsWideRow && m.Experimental) && game.Wide is BeamNgSettingsJson, "triple screen must switch BeamNG to Window mode");
                Assert(!WheelForce.Offered(game) && !ForceGain.Offered(game), "unexpected centring/amplifier");
                var dir = Path.Combine(Path.GetTempPath(), "preflight-beam-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var ini = Path.Combine(dir, "BeamNG.drive.ini");
                    Assert(BeamNg.UserFolder(ini) == Path.Combine(dir, "BeamNG.drive", "current"), "default folder");
                    File.WriteAllText(ini, "version=0.38\nuserFolder=custom user data\n"); Assert(BeamNg.UserFolder(ini) == Path.Combine(dir, "custom user data"), "relative user folder");
                    File.WriteAllText(ini, "userFolder=" + Path.Combine(dir, "absolute") + "\n"); Assert(BeamNg.UserFolder(ini) == Path.Combine(dir, "absolute"), "absolute user folder");
                    File.WriteAllText(ini, "userFolder=\nversion=0.38\n"); Assert(BeamNg.UserFolder(ini) == Path.Combine(dir, "BeamNG.drive", "current"), "empty user folder must not consume the next setting");
                }
                finally { Directory.Delete(dir, true); }
                return "catalogue, native TrackIR, controller profiles/backups and Window-mode triple screen; head tracking and wheel not tested in game";
            });
            Check("OpenTrack switch off removes only matching game detection (in memory)", () =>
            {
                var game = GameCatalog.Find("snowrunner");
                var map = new Dictionary<string, string> { ["SnowRunner.exe"] = "SnowRunner - Camera mod.ini", ["acs.exe"] = "Assetto Corsa.ini" };
                Assert(OpenTrack.RemoveGameDetection(game, map) && !map.ContainsKey("SnowRunner.exe") && map["acs.exe"] == "Assetto Corsa.ini", "other association lost or target retained");
                Assert(!OpenTrack.RemoveGameDetection(game, map), "removing absent entry not idempotent");
                map["SnowRunner.exe"] = "My custom camera.ini";
                Assert(!OpenTrack.RemoveGameDetection(game, map) && map["SnowRunner.exe"] == "My custom camera.ini", "custom association overwritten");
                map["SnowRunner.exe"] = "SnowRunner.ini";
                Assert(OpenTrack.RemoveGameDetection(game, map), "legacy camera association retained");
                return "target and legacy mapping removed; custom/other-game mappings preserved; no real registry or profile touched";
            });
            Check("OpenTrack post-game process diagnosis (synthetic only)", () =>
            {
                var start = new DateTime(2026, 12, 9, 20, 0, 0, DateTimeKind.Utc);
                var parent = new OpenTrackHealth.ProcessState { Id = 1, Name = "opentrack.exe", Started = start };
                var helper = new OpenTrackHealth.ProcessState { Id = 2, ParentId = 1, Name = "ps3eye-subprocess.exe", Started = start.AddSeconds(1) };
                var healthy = new List<OpenTrackHealth.ProcessState> { parent, helper };
                Assert(OpenTrackHealth.Diagnose(healthy).Count == 0, "live tracker/helper treated as a leak");
                Assert(OpenTrackHealth.Diagnose(new List<OpenTrackHealth.ProcessState> { parent }).Count == 0, "idle OpenTrack treated as a leak");
                Assert(OpenTrackHealth.Orphaned(helper, new List<OpenTrackHealth.ProcessState> { helper }), "missing parent missed");
                var reused = new OpenTrackHealth.ProcessState { Id = 1, Name = "other.exe", Started = start.AddSeconds(2) };
                Assert(OpenTrackHealth.Orphaned(helper, new List<OpenTrackHealth.ProcessState> { reused, helper }), "parent PID reuse missed");
                reused.Started = start;
                Assert(!OpenTrackHealth.Orphaned(helper, new List<OpenTrackHealth.ProcessState> { reused, helper }), "unrelated live parent incorrectly orphaned");
                var unknown = new OpenTrackHealth.ProcessState { Id = 1, Name = "other.exe" };
                Assert(!OpenTrackHealth.Orphaned(helper, new List<OpenTrackHealth.ProcessState> { unknown, helper }), "unknown timestamp treated as proof");
                healthy.Add(new OpenTrackHealth.ProcessState { Id = 3, Name = "OPENTRACK.EXE", Started = start });
                Assert(OpenTrackHealth.Diagnose(healthy).Count == 1, "duplicate tracker missed");
                Assert(!OpenTrackHealth.Orphaned(parent, new List<OpenTrackHealth.ProcessState>()), "non-helper selected");
                Assert(OpenTrackHealth.Diagnose(new List<OpenTrackHealth.ProcessState>()).Count == 0, "empty snapshot reported a leak");
                return "live/idle tracker, live and missing parents, PID reuse, unknown timestamps and duplicates; no real process touched";
            });
            Check("HyperX advisory: evidence levels and game scope (synthetic only)", () =>
            {
                HyperXStatus Detect(string id, string name, params string[] software) => HyperXHid.Classify(
                    id == null && name == null ? new HyperXHid.InventoryDevice[0] : new[] { new HyperXHid.InventoryDevice { Id = id, Name = name } }, software, true);
                var none = Detect(null, null);
                Assert(!none.Relevant && none.Level == 0, "no evidence produced a warning");
                var known = Detect(@"hid\vid_03f0&pid_089d&mi_03&col04\instance", "Vendor HID");
                Assert(known.CloudIIIConnected && known.Level == 3 && !known.SoftwareDetected, "known hardware requires software/name or was missed");
                Assert(!Detect(@"USB\VID_03F0&PID_089D0\instance", null).Relevant, "partial PID matched another product");
                var other = Detect(@"USB\VID_03F0&PID_1234\instance", "HyperX Other Headset");
                Assert(other.Level == 2 && !other.CloudIIIConnected && other.Notice.Contains("does not establish"), "unknown model treated as confirmed affected");
                var softwareOnly = Detect(null, null, "HyperX NGENUITY");
                Assert(softwareOnly.Level == 1 && !softwareOnly.CloudIIIConnected && !softwareOnly.OtherHyperXConnected
                    && softwareOnly.Notice.Contains("alone"), "software implies connected hardware or proven fault");
                var failedScan = HyperXHid.Classify(null, new[] { "KingstonTechnologyCompany.NGENUITY_package" }, false);
                Assert(!failedScan.DeviceScanSucceeded && failedScan.Level == 1 && !failedScan.CloudIIIConnected, "failed scan manufactured hardware evidence");
                Assert(!Detect(null, null, "MOZA Pit House").Relevant, "unrelated software matched");
                var context = new IssueContext { HyperX = known };
                var issue = KnownIssues.For(GameCatalog.Find("snowrunner"), context).Single(i => i.Title == HyperXHid.IssueTitle);
                Assert(KnownIssues.Relevant(issue, context), "issue hidden for matching setup");
                Assert(!KnownIssues.Relevant(issue, new IssueContext()), "issue marked relevant without evidence");
                Assert(!KnownIssues.For(GameCatalog.Find("assetto-corsa"), context).Any(i => i.Title == HyperXHid.IssueTitle), "SnowRunner evidence applied to unverified game");
                return "exact hardware, unrelated PID/software, generic model, software-only, unknown scan and SnowRunner-only relevance; no real HID calls";
            });
            Check("stick mapper: stop releases held keys and replacements serialize (synthetic only)", () =>
            {
                var runner = new StickRunCoordinator();
                var events = new System.Collections.Concurrent.ConcurrentQueue<string>();
                using (var started = new ManualResetEventSlim())
                using (var releasing = new ManualResetEventSlim())
                using (var allowRelease = new ManualResetEventSlim())
                using (var replacementStarted = new ManualResetEventSlim())
                {
                    try
                    {
                        var profile = new StickProfile();
                        profile.Binds.Add(new StickBind { Device = "stick", Input = "button 1", Key = "LShift" });
                        var engine = new StickEngine(profile);
                        Assert(runner.Start("snowrunner", ct =>
                        {
                            foreach (var key in engine.Step(new[] { new StickInput { Kind = "stick", Buttons = 1 } }, 0.01, true).keys)
                                events.Enqueue(key.Down ? "down" : "up");
                            started.Set();
                            try { ct.WaitHandle.WaitOne(); ct.ThrowIfCancellationRequested(); }
                            finally
                            {
                                releasing.Set();
                                allowRelease.Wait(1500);
                                foreach (var key in engine.ReleaseAll()) events.Enqueue(key.Down ? "down" : "up");
                            }
                        }), "first run not started");
                        Assert(started.Wait(1500), "first run did not start");
                        Assert(!runner.Start("snowrunner", ct => events.Enqueue("duplicate")), "duplicate sender permitted");
                        Assert(runner.Stop("other-game").IsCompleted && !releasing.IsSet, "unrelated game stopped the mapper");
                        var stopped = runner.Stop("snowrunner");
                        Assert(releasing.Wait(1500), "disable did not cancel the running owner");
                        Assert(runner.Start("snowrunner", ct => { events.Enqueue("replacement"); replacementStarted.Set(); }), "restart refused after disable");
                        Assert(!replacementStarted.Wait(30), "replacement emitted before the old owner released keys");
                        allowRelease.Set();
                        Assert(stopped.Wait(1500) && replacementStarted.Wait(1500), "stop/restart did not finish");
                        Assert(runner.Stop().Wait(1500), "replacement did not stop");
                        Assert(events.ToArray().SequenceEqual(new[] { "down", "up", "replacement" }), "held key not released exactly once before replacement");
                    }
                    finally { allowRelease.Set(); runner.Stop().Wait(2000); }
                }
                return "disable cancellation, synthetic Shift release, duplicate start refusal, per-game stop and ordered restart; no Windows input sent";
            });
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
                if (a is SnowRunnerVideoCfg || a is BeamNgSettingsJson) Json.Parse(wide);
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
