using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>
    /// Optional wheel centring force: a light spring and damping on a force-feedback wheel, for games where you can drive
    /// with a wheel but the game sends it no force of its own (Arma 3; the ground vehicles of Elite Dangerous, Star Citizen
    /// and War Thunder). PreflightForce.exe holds the effects through DirectInput. It starts once the game has had time to
    /// open the wheel, steps aside if the game drives the force itself, and stops when the game closes. Off unless
    /// switched on for the game.
    /// </summary>
    public static class WheelForce
    {
        private static readonly HashSet<string> Games = new HashSet<string> { "arma-3", "elite-dangerous", "star-citizen", "war-thunder" };
        public static bool Offered(GameDef g) => g != null && Games.Contains(g.Id);

        public sealed class Level
        {
            public string Name;
            public int Spring, Damper;   // percent of the wheel's force; the helper never goes past 60
        }

        public static readonly Level[] Levels =
        {
            new Level { Name = "Light", Spring = 20, Damper = 15 },
            new Level { Name = "Medium", Spring = 35, Damper = 25 },
            new Level { Name = "Strong", Spring = 50, Damper = 35 },
        };

        public static Level LevelOf(string name) =>
            Levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Levels[1];
        public static string NextLevel(string name) => Levels[(Array.IndexOf(Levels, LevelOf(name)) + 1) % Levels.Length].Name;

        /// <summary>"VID_346E&amp;PID_0006" → "346E:0006".</summary>
        public static string ShortId(string vidPid)
        {
            var m = Regex.Match(vidPid ?? "", @"VID_([0-9A-F]{4}).*?PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + ":" + m.Groups[2].Value).ToUpperInvariant() : null;
        }

        public static string Arguments(string vidPid, Level l, int gamePid)
        {
            var id = ShortId(vidPid);
            return (id != null ? "--vidpid " + id + " " : "") + $"--spring {l.Spring} --damper {l.Damper}" + (gamePid > 0 ? $" --pid {gamePid}" : "");
        }

        /// <summary>The wheel base to hold (pedals and shifters are left alone), or null.</summary>
        public static Wheel Base(IEnumerable<Controller> controllers) => Wheels.Connected(controllers).FirstOrDefault(w => w.IsBase);

        /// <summary>What the helper's status lines mean for the player; null for lines that only go to the log.</summary>
        public static string Describe(string line, Level level)
        {
            if (string.IsNullOrEmpty(line)) return null;
            var m = Regex.Match(line, @"^holding (.+?): spring");
            if (m.Success) return $"Wheel centring force on {m.Groups[1].Value} ({level.Name.ToLowerInvariant()}).";
            if (line.StartsWith("busy")) return "The game drives the wheel's force feedback itself, so Preflight's centring force stepped aside.";
            if (line.StartsWith("waiting the wheel takes")) return "Wheel centring force: this wheel takes no spring or damping effects from Windows.";
            if (line.StartsWith("waiting no force-feedback")) return "Wheel centring force: no force-feedback wheel found yet. It starts when one is plugged in.";
            if (line.StartsWith("error")) return "Wheel centring force could not start: " + line.Substring(5).Trim();
            return null;
        }

        public static string ExePath => Path.Combine(Paths.Ensure(Path.Combine(Paths.Root, "bin")), "PreflightForce.exe");

        public static string Extract()
        {
            byte[] data;
            using (var s = typeof(WheelForce).Assembly.GetManifestResourceStream("PreflightForce.exe"))
            {
                if (s == null) throw new InvalidOperationException("This Preflight build has no PreflightForce.exe inside.");
                var ms = new MemoryStream();
                s.CopyTo(ms);
                data = ms.ToArray();
            }
            var path = ExePath;
            try
            {
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(data)) File.WriteAllBytes(path, data);
            }
            catch (IOException) when (File.Exists(path)) { }   // a copy is still running from before; use it
            return path;
        }

        // ---------- running ----------

        private sealed class RunState { public string Id; public Process Helper; }
        private static readonly object Gate = new object();
        private static RunState _cur;

        /// <summary>Starts the force for the game in the background: waits for the game, then (unless soon) 20 s more
        /// so the game opens the wheel first. Stops when the game closes or Stop is called.</summary>
        public static void Start(GameDef g, Action<string> say, bool soon = false)
        {
            var r = new RunState { Id = g.Id };
            lock (Gate)
            {
                if (_cur != null && _cur.Id == g.Id) return;
            }
            Stop();
            lock (Gate) _cur = r;
            var t = new Thread(() =>
            {
                try { Run(g, say, r, soon); }
                catch (Exception ex) { Log.Warn($"Wheel centring force stopped: {ex.Message}"); }
                finally { lock (Gate) { if (_cur == r) _cur = null; } }
            }) { IsBackground = true, Name = "Preflight wheel force" };
            t.Start();
        }

        public static void Stop()
        {
            RunState r;
            lock (Gate) { r = _cur; _cur = null; }
            var p = r?.Helper;
            if (p == null) return;
            try
            {
                p.StandardInput.Close();                // the helper lets go of the wheel when its input closes
                if (!p.WaitForExit(3000)) p.Kill();
            }
            catch { }
        }

        private static bool Live(RunState r) { lock (Gate) return _cur == r; }

        private static void Run(GameDef g, Action<string> say, RunState r, bool soon)
        {
            Process game = null;
            for (int i = 0; i < 600 && game == null && Live(r); i++)   // up to 10 minutes (launchers, updates)
            {
                game = g.Processes.SelectMany(Process.GetProcessesByName).FirstOrDefault();
                if (game == null) Thread.Sleep(1000);
            }
            if (game == null) { if (Live(r)) Log.Info("Wheel centring force: the game did not start."); return; }
            for (int i = 0; i < (soon ? 1 : 20) && !game.HasExited && Live(r); i++) Thread.Sleep(1000);
            if (game.HasExited || !Live(r)) return;

            Wheel wheel;
            try { wheel = Base(HidHide.Controllers()); } catch { wheel = null; }   // none found: the helper takes the first force-feedback wheel
            var level = LevelOf(Settings.Current.WheelForceLevel);
            var psi = new ProcessStartInfo(Extract(), Arguments(wheel?.VidPid, level, game.Id))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            Log.Info($"Wheel centring force: PreflightForce.exe {psi.Arguments}");
            using (var p = Process.Start(psi))
            {
                lock (Gate)
                {
                    if (_cur != r) { try { p.StandardInput.Close(); } catch { } }
                    else r.Helper = p;
                }
                bool waitingSaid = false;
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    Log.Info("Wheel force: " + line);
                    if (line.StartsWith("waiting")) { if (waitingSaid) continue; waitingSaid = true; }
                    var said = Describe(line, level);
                    if (said != null) say(said);
                }
                p.WaitForExit();
                Log.Info($"Wheel centring force: helper ended ({p.ExitCode}).");
            }
        }
    }
}
