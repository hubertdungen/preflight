using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    /// <summary>Passive post-game check. Never opens a camera, closes a tracker or changes its profile.</summary>
    public static class OpenTrackHealth
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> Watching = new HashSet<string>();
        public static event Action<string> Warning;

        internal sealed class ProcessState
        {
            public int Id, ParentId;
            public string Name;
            public DateTime Started;
        }

        // A live parent may have an unrelated name, or its PID may have been reused.
        // Missing timestamps are inconclusive: do not label them healthy or orphaned.
        internal static bool Orphaned(ProcessState child, IList<ProcessState> processes)
        {
            if (!string.Equals(child.Name, "ps3eye-subprocess.exe", StringComparison.OrdinalIgnoreCase)) return false;
            var parent = processes.FirstOrDefault(p => p.Id == child.ParentId);
            return parent == null || (parent.Started != default && child.Started != default && parent.Started > child.Started);
        }

        internal static List<string> Diagnose(IList<ProcessState> processes)
        {
            var messages = new List<string>();
            int trackers = processes.Count(p => string.Equals(p.Name, "opentrack.exe", StringComparison.OrdinalIgnoreCase));
            if (trackers > 1)
                messages.Add($"{trackers} OpenTrack instances remain open. They may compete for the camera; none was closed automatically.");
            var orphans = processes.Where(p => Orphaned(p, processes)).Select(p => p.Id).ToArray();
            if (orphans.Length > 0)
                messages.Add("PS Eye helper without its original live parent: PID " + string.Join(", ", orphans)
                    + ". It may retain the camera. No process was terminated automatically.");
            return messages;
        }

        public static void Watch(GameDef game, CancellationToken ct)
        {
            if (game?.Processes == null || game.Processes.Length == 0) return;
            lock (Gate) { if (!Watching.Add(game.Id)) return; }
            Task.Run(() =>
            {
                try
                {
                    // Normal Play returns immediately; wide sessions may outlive their first game window.
                    // Observe the actual executable, not the launcher or a stale window handle.
                    var deadline = DateTime.UtcNow.AddMinutes(30);
                    while (!AnyRunning(game.Processes))
                    {
                        if (DateTime.UtcNow >= deadline) { Log.Info($"OpenTrack health: {game.Name} did not start; no exit was inferred."); return; }
                        Wait(ct, 2000);
                    }
                    for (;;)
                    {
                        while (AnyRunning(game.Processes)) Wait(ct, 2000);
                        Wait(ct, 5000); // allow normal game-detection/camera teardown and short process restarts
                        if (AnyRunning(game.Processes)) continue;
                        var messages = Diagnose(Snapshot());
                        if (messages.Count > 0)
                        {
                            var text = $"After {game.Name} closed: " + string.Join(" ", messages);
                            Log.Warn(text);
                            Warning?.Invoke(text);
                        }
                        if (messages.Count == 0)
                            Log.Info($"After {game.Name} closed: no duplicate OpenTrack or parentless PS Eye helper found. OpenTrack may stay open normally; camera release and tracking state were not measured.");
                        return;
                    }
                }
                catch (OperationCanceledException) { } // stopping a launch does not mean the game closed
                catch (Exception ex) { Log.Warn("OpenTrack post-game check could not complete: " + ex.Message); }
                finally { lock (Gate) Watching.Remove(game.Id); }
            });
        }

        private static void Wait(CancellationToken ct, int ms)
        {
            if (ct.WaitHandle.WaitOne(ms)) ct.ThrowIfCancellationRequested();
        }

        private static bool AnyRunning(IEnumerable<string> names)
        {
            bool running = false;
            foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                    {
                        try { if (!process.HasExited) running = true; }
                        catch (InvalidOperationException) { } // exited between enumeration and inspection
                    }
            return running;
        }

        private static List<ProcessState> Snapshot()
        {
            var result = new List<ProcessState>();
            // Read all parents too: a parent PID can now belong to a different process.
            using (var query = new ManagementObjectSearcher("SELECT Name,ProcessId,ParentProcessId,CreationDate FROM Win32_Process"))
            using (var rows = query.Get())
                foreach (ManagementObject row in rows)
                    using (row)
                    {
                        var started = row["CreationDate"] as string;
                        result.Add(new ProcessState
                        {
                            Id = Convert.ToInt32(row["ProcessId"]), ParentId = Convert.ToInt32(row["ParentProcessId"]),
                            Name = row["Name"] as string,
                            Started = string.IsNullOrWhiteSpace(started) ? default : ManagementDateTimeConverter.ToDateTime(started).ToUniversalTime()
                        });
                    }
            return result;
        }
    }
}
