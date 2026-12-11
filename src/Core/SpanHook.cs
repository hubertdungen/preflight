using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>
    /// PreflightSpan (native\PreflightSpan): a small version.dll that Preflight puts next to a game's exe only for a
    /// Triple screen session. Inside that game it reports the primary monitor as the whole row of monitors, so a game
    /// that sizes itself to one monitor (SnowRunner) draws the full picture instead of a stretched one. It works for
    /// any row Preflight plans (three equal screens, 4K with two 1440p, 1440p with two 1080p...), because the size
    /// comes from the plan. Without the ini beside it, the DLL only forwards to Windows' own version.dll.
    /// </summary>
    public static class SpanHook
    {
        public const string DllName = "version.dll";
        public const string IniName = "preflight-span.ini";
        /// <summary>The helper's name when the head-tracking mod's ASI loader already holds version.dll: that loader loads it.</summary>
        public const string AsiName = "PreflightSpan.asi";
        private const string Marker = "PreflightSpan-DLForge-1";

        /// <summary>Copies the DLL and writes its settings. Returns a sentence for the user, or throws when it can't.</summary>
        public static string Install(string exeDir, string exeName, Rect span)
        {
            var dll = Path.Combine(exeDir, DllName);
            bool viaLoader = File.Exists(dll) && !IsOurs(dll) && CameraMods.IsLoader(dll);
            if (File.Exists(dll) && !IsOurs(dll) && !viaLoader)
                throw new InvalidOperationException($"Another mod already uses {DllName} in the game folder (often an ASI loader). " +
                                                    "Preflight left it alone, so the picture stays stretched.");
            DeleteOld(exeDir);
            try { File.Delete(LogFile(exeName)); } catch { }   // so no line of an earlier session is read for this one
            var bytes = Embedded();
            var target = viaLoader ? Path.Combine(exeDir, AsiName) : dll;
            if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(bytes)) File.WriteAllBytes(target, bytes);
            File.WriteAllText(Path.Combine(exeDir, IniName),
                "; Written by Preflight for one Triple screen session; deleted when you quit.\r\n" +
                $"[span]\r\nexe={exeName}\r\nx={span.X}\r\ny={span.Y}\r\nw={span.Width}\r\nh={span.Height}\r\n", Encoding.ASCII);
            Log.Info($"PreflightSpan placed in {exeDir} as {Path.GetFileName(target)} for {exeName}: {span.Width}x{span.Height} at {span.X},{span.Y}.");
            ActiveExe = exeName;
            return viaLoader
                ? $"Helper in place, loaded by the head-tracking mod's loader: {exeName} will see one {span.Width}x{span.Height} monitor (removed when you quit)."
                : $"Helper in place: {exeName} will see one {span.Width}x{span.Height} monitor (removed when you quit).";
        }

        /// <summary>Takes both files away again. The ini goes first: without it the DLL does nothing even if it stays.</summary>
        /// <summary>The exe the helper was placed for in this session (null when it is not in place).</summary>
        public static string ActiveExe { get; private set; }

        public static void Remove(string exeDir)
        {
            ActiveExe = null;
            if (exeDir == null) return;
            var ini = Path.Combine(exeDir, IniName);
            try { if (File.Exists(ini)) File.Delete(ini); } catch (Exception ex) { Log.Warn($"Could not delete {ini}: {ex.Message}"); }
            DeleteOld(exeDir);
            RemoveOurs(exeDir, AsiName);
            RemoveOurs(exeDir, DllName);
        }

        private static void RemoveOurs(string exeDir, string name)
        {
            var dll = Path.Combine(exeDir, name);
            if (!File.Exists(dll) || !IsOurs(dll)) return;
            // Windows keeps the file locked for a few seconds while the game (or its crash reporter) is still closing.
            for (int i = 0; i < 15; i++)
            {
                try { File.Delete(dll); Log.Info($"PreflightSpan removed from {exeDir}."); return; }
                catch (Exception) when (i < 14) { System.Threading.Thread.Sleep(1000); }
                catch (Exception ex)
                {
                    // Still in use: a file in use can be renamed, so the game folder gets its name back now and the
                    // renamed copy is deleted the next time Preflight runs a session for this game.
                    try { File.Move(dll, Path.Combine(exeDir, name + OldSuffix)); Log.Info($"PreflightSpan was still in use; renamed, deleted next time ({ex.Message})."); }
                    catch (Exception ex2) { Log.Warn($"Could not delete {dll} (it does nothing without its ini): {ex2.Message}"); }
                }
            }
        }

        private const string OldSuffix = ".preflight-old";

        private static void DeleteOld(string exeDir)
        {
            foreach (var name in new[] { DllName, AsiName })
            {
                var old = Path.Combine(exeDir, name + OldSuffix);
                try { if (File.Exists(old) && IsOurs(old)) File.Delete(old); } catch { }
            }
        }

        private static readonly System.Text.RegularExpressions.Regex FpsLine = new System.Text.RegularExpressions.Regex(
            @"\] ([\d.]+) fps over .*?picture (\d+)x(\d+)(?:; video memory used (\d+) MB of a (\d+) MB budget)?");

        /// <summary>
        /// While the game runs, reads the helper's fps and video-memory lines (one every 20 s) and says once, with
        /// the reason, when the game runs short of video memory or stays under 20 fps.
        /// </summary>
        public static void WatchFps(string exeName, Process game, string gameName, Action<string> say, CancellationToken ct)
        {
            var log = LogFile(exeName);
            int seen = 0, low = 0; bool warnedMem = false, warnedFps = false;
            while (!ct.IsCancellationRequested && !(warnedMem && warnedFps))
            {
                try { if (game.WaitForExit(10000)) return; } catch { return; }
                var lines = ReadLog(log);
                if (lines == null) continue;
                for (; seen < lines.Length - 1; seen++)   // the last piece is empty or a line still being written
                {
                    var m = FpsLine.Match(lines[seen]);
                    if (!m.Success) continue;
                    double fps = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    if (!warnedMem && m.Groups[4].Success && long.Parse(m.Groups[4].Value) > long.Parse(m.Groups[5].Value) * 95 / 100)
                    {
                        warnedMem = true;
                        say($"Heads-up: {gameName} uses {long.Parse(m.Groups[4].Value) / 1024.0:0.0} GB of the {long.Parse(m.Groups[5].Value) / 1024.0:0.0} GB of video memory " +
                            "Windows gives it. A picture three monitors wide needs much more of it; past the limit the game stutters hard. " +
                            "Lower texture quality and anti-aliasing in the game's graphics settings.");
                        Log.Warn($"{gameName}: video memory near the limit ({lines[seen].Trim()}).");
                    }
                    low = fps < 20 ? low + 1 : 0;
                    if (!warnedFps && low >= 2)
                    {
                        warnedFps = true;
                        say($"Heads-up: {gameName} is running at about {fps:0} fps. At {m.Groups[2].Value}x{m.Groups[3].Value} the graphics card draws about three " +
                            "monitors' worth of pixels every frame, so heavy settings cost three times as much. Lower these first in the game's graphics settings: " +
                            "anti-aliasing (MSAA or supersampling cost the most; TAA or FXAA are light), then shadows, grass and view distance.");
                        Log.Warn($"{gameName}: low frame rate ({lines[seen].Trim()}).");
                    }
                }
            }
        }

        /// <summary>The helper's log for one exe (it starts a new one each time the game starts).</summary>
        public static string LogFile(string exeName) => Path.Combine(Paths.Logs, "span-" + Path.GetFileNameWithoutExtension(exeName) + ".log");

        /// <summary>The log's lines, read while the game still writes it; null when there is none yet.</summary>
        private static string[] ReadLog(string log)
        {
            try
            {
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs)) return r.ReadToEnd().Split('\n');
            }
            catch { return null; }
        }

        // "picture now WxH" (right after the game creates or resizes its picture) and the fps line's "picture WxH"
        private static readonly System.Text.RegularExpressions.Regex PictureLine = new System.Text.RegularExpressions.Regex(
            @"\] (?:picture now|[\d.]+ fps over .*?picture) (\d+)x(\d+)");

        /// <summary>The size the game drew last, from the helper's log lines; null when it hasn't drawn yet.</summary>
        public static (int w, int h)? LatestPicture(string[] lines)
        {
            if (lines == null) return null;
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                var m = PictureLine.Match(lines[i]);
                if (m.Success) return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            }
            return null;
        }

        /// <summary>
        /// Waits until the game draws a picture as wide as the row. A game that keeps one monitor's size while its window
        /// is stretched over three looks stretched and gets the mouse wrong (Wreckfest 2, December 2026), so the window stays
        /// as the game made it until then, and the player is told once what to pick. Returns false if this process ended first.
        /// Nothing is spread without a wide picture: a game that stopped on an error box, or a helper that did not load,
        /// leaves the window as it is (a one-monitor game, not a stretched one).
        /// </summary>
        public static bool WaitForWidePicture(string exeName, Process game, Rect target, string gameName, string pickHint, CancellationToken ct, Action<string> say)
        {
            var log = LogFile(exeName);
            var since = DateTime.Now; bool told = false, toldNone = false;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                try { if (game.WaitForExit(500)) return false; } catch { return false; }
                var pic = LatestPicture(ReadLog(log));
                if (pic == null)
                {
                    if (!toldNone && (DateTime.Now - since).TotalSeconds >= 60)
                    {
                        toldNone = true;
                        say($"{gameName} hasn't drawn a picture through the Triple screen helper yet (an error box, or the helper didn't load), " +
                            "so its window stays where it is. Today's helper log is span-" + Path.GetFileNameWithoutExtension(exeName) + ".log in Preflight's logs.");
                    }
                    continue;
                }
                if (pic.Value.w >= target.Width * 0.95)
                {
                    if (told) say($"{gameName} now draws {pic.Value.w}x{pic.Value.h}: spreading its window over the monitors.");
                    return true;
                }
                if (!told)
                {
                    told = true;
                    say($"{gameName} draws {pic.Value.w}x{pic.Value.h}, one monitor's worth. Stretched over three monitors that picture looks wrong " +
                        $"and puts the mouse off, so the window stays where the game put it for now. {pickHint} The window spreads over the three " +
                        $"monitors by itself as soon as the game draws {target.Width}x{target.Height}.");
                }
            }
        }

        public static bool IsOurs(string path)
        {
            try
            {
                var data = File.ReadAllBytes(path);
                var m = Encoding.ASCII.GetBytes(Marker);
                for (int i = 0; i <= data.Length - m.Length; i++)
                {
                    int j = 0;
                    while (j < m.Length && data[i + j] == m[j]) j++;
                    if (j == m.Length) return true;
                }
            }
            catch { }
            return false;
        }

        public static byte[] Embedded()
        {
            using (var s = typeof(SpanHook).Assembly.GetManifestResourceStream("PreflightSpan.dll"))
            {
                if (s == null) throw new InvalidOperationException("This Preflight build has no PreflightSpan.dll inside.");
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
