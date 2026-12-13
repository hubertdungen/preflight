using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace Preflight.Core
{
    /// <summary>One reviewed release of a camera mod: Ultimate ASI Loader as version.dll, plus the mod's .asi.</summary>
    public sealed class CameraModSpec
    {
        public string GameId, Name, Version, Repo, Exe, Archive, ArchiveHash, Asi, AsiHash;
        /// <summary>The .asi of earlier reviewed releases of the same mod: one of these in the game folder is an older copy, which an install replaces.</summary>
        public string[] Earlier = new string[0];
        public string Url => $"{Repo}/releases/download/v{Version}/{Archive}";
        public string Record => Path.Combine(Paths.Root, GameId + "-camera-install.json");
        public Dictionary<string, string> Files => new Dictionary<string, string> { [CameraMods.Loader] = CameraMods.LoaderHash, [Asi] = AsiHash };
        public string Source(string file) => file == CameraMods.Loader ? CameraMods.LoaderSource : "plugins/" + Asi;
    }

    /// <summary>
    /// Head tracking for Wreckfest and Wreckfest 2 through itsloopyo's community camera mods (MIT). Preflight installs a reviewed,
    /// checksum-pinned release when the player switches head tracking on, and takes it away when they switch it off. The mods
    /// check the game build themselves and stay dormant on one they don't recognise. Their loader is version.dll, the name
    /// PreflightSpan uses too: in a Triple screen session the helper then goes in as PreflightSpan.asi, which that loader picks up.
    /// </summary>
    public static class CameraMods
    {
        public const string Loader = "version.dll";
        public const string LoaderSource = "vendor/ultimate-asi-loader/dinput8.dll";
        public const string LoaderHash = SnowHeadTracking.LoaderHash;   // the same Ultimate ASI Loader build in all three mods

        public static readonly CameraModSpec[] All =
        {
            new CameraModSpec
            {
                GameId = "wreckfest", Name = "Wreckfest camera mod", Version = "0.2.0", Repo = CarGames.WreckfestHeadTracking, Exe = CarGames.WreckfestExe,
                Archive = "WreckfestHeadTracking-v0.2.0-installer.zip", ArchiveHash = "a11b1e6be1055fb7879097be4889ce7e64d0fdafef182b363d80ff76a3071951",
                Asi = "WreckfestHeadTracking.asi", AsiHash = "019c312092ce1b7ae15d7f28b8a82dc78534fdc519899464e5dbf70a246ef09f",
            },
            new CameraModSpec
            {
                // itsloopyo's 0.2.3 (2026-12-11): finds the camera and race state on Content Update #10 at run time, and keeps the head
                // pose to the player's own camera now that the game also draws triple-screen side cameras.
                GameId = "wreckfest-2", Name = "Wreckfest 2 camera mod", Version = "0.2.3", Repo = CarGames.Wreckfest2HeadTracking, Exe = CarGames.Wreckfest2Exe,
                Archive = "Wreckfest2HeadTracking-v0.2.3-installer.zip", ArchiveHash = "7ed17c3d9a72bcfad2fd44b6c0a4cd04cd59c4cf685a804bc29d4af9aa7c3e94",
                Asi = "Wreckfest2HeadTracking.asi", AsiHash = "3b0dc33090162a147f188d1672fa4f332efa0b3960f562d9b2506ece4383b0c3",
                Earlier = new[]
                {
                    "75107f2ba984517b5d635c957bf78106be6565ac340c228120487436c7ddbde9",   // 0.2.2
                    "2c421f5e926a54c679b8afdc028c4cd4095f9d4791be4dac72e47760d75de877",   // the interim 0.2.3 built on hubertdungen's fork (2026-12-11)
                },
            },
        };

        public static CameraModSpec For(GameDef g) => All.FirstOrDefault(s => s.GameId == g?.Id);

        /// <summary>True when the file is the Ultimate ASI Loader build these mods ship (so it loads .asi files from the game folder).</summary>
        public static bool IsLoader(string path)
        {
            try { return File.Exists(path) && ForceGain.Hash(path) == LoaderHash; } catch { return false; }
        }

        public static SnowCameraInstall Deploy(CameraModSpec spec, string dir, string archive, string record)
        {
            if (ForceGain.Hash(archive) != spec.ArchiveHash) throw new InvalidDataException("Camera mod archive checksum does not match the reviewed release.");
            var old = Json.ReadFile<SnowCameraInstall>(record);
            bool sameDir = old?.Files != null && string.Equals(old.Directory, Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase);
            var files = spec.Files;
            var replace = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var target = Path.Combine(dir, f.Key);
                if (!File.Exists(target)) continue;
                var hash = ForceGain.Hash(target);
                // This release already there (the mod installed by hand) is fine: it is left as it is and not recorded as ours.
                if (hash == f.Value) continue;
                // An older copy of this mod: one Preflight put there that nobody has changed since, or an earlier reviewed release.
                if ((sameDir && old.Files.TryGetValue(f.Key, out var put) && put == hash) || spec.Earlier.Contains(hash)) { replace.Add(f.Key); continue; }
                throw new InvalidOperationException($"Another mod uses {f.Key} in the game folder. Preflight left it alone, so the camera mod was not installed.");
            }
            var mine = files.Where(f => !File.Exists(Path.Combine(dir, f.Key)) || (old?.Files != null && old.Files.ContainsKey(f.Key))).ToDictionary(f => f.Key, f => f.Value);
            var install = new SnowCameraInstall { Directory = Path.GetFullPath(dir), Files = mine };
            Json.WriteFile(record, install);
            try
            {
                using (var z = ZipFile.OpenRead(archive))
                {
                    foreach (var f in files)
                    {
                        var target = Path.Combine(dir, f.Key); if (File.Exists(target) && !replace.Contains(f.Key)) continue;
                        var entry = z.GetEntry(spec.Source(f.Key));
                        if (entry == null || entry.Length > 16 * 1024 * 1024) throw new InvalidDataException("Camera mod payload is missing or oversized.");
                        var tmp = target + ".preflight-camera-tmp";
                        try
                        {
                            entry.ExtractToFile(tmp, false); if (ForceGain.Hash(tmp) != f.Value) throw new InvalidDataException("Camera component checksum mismatch.");
                            if (File.Exists(target)) File.Copy(tmp, target, true); else File.Move(tmp, target);
                        }
                        finally { if (File.Exists(tmp)) File.Delete(tmp); }
                    }
                }
                return install;
            }
            catch { Remove(spec, install, record); throw; }
        }

        /// <summary>Deletes only the files Preflight put there and that are still exactly as it put them. True when all are gone.</summary>
        public static bool Remove(CameraModSpec spec, SnowCameraInstall install, string record)
        {
            if (install?.Files == null) return true;
            bool done = true;
            foreach (var pair in spec.Files)
            {
                if (!install.Files.TryGetValue(pair.Key, out var hash)) continue;
                // This release, or an earlier one Preflight installed before it took this one in.
                if (hash != pair.Value && !spec.Earlier.Contains(hash)) { done = false; continue; }
                var file = Path.Combine(install.Directory, pair.Key);
                try { if (File.Exists(file)) { if (ForceGain.Hash(file) != hash) { done = false; continue; } File.Delete(file); } }
                catch { done = false; }
            }
            if (done && File.Exists(record)) File.Delete(record);
            return done;
        }

        public static void Disable(GameDef g)
        {
            var spec = For(g); if (spec == null || g.IsRunning()) return;
            var old = Json.ReadFile<SnowCameraInstall>(spec.Record); if (old == null) return;
            var dir = g.InstallDir();
            if (dir != null && string.Equals(old.Directory, Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) Remove(spec, old, spec.Record);
        }

        public const string ModLog = "HeadTracking.log";

        /// <summary>
        /// Reads the mod's log from this start of the game: null when there is none yet (or it is older than <paramref name="since"/>),
        /// "" when it does not say the mod stays off (so far), else why: "build" (a game build it doesn't know) or "other".
        /// </summary>
        internal static string Dormant(string log, DateTime since)
        {
            if (!File.Exists(log) || File.GetLastWriteTime(log) < since.AddSeconds(-5)) return null;
            string text;
            try { using (var s = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s)) text = r.ReadToEnd(); }
            catch { return null; }
            int start = text.LastIndexOf("=== ", StringComparison.Ordinal);
            if (start > 0) text = text.Substring(start);
            if (text.IndexOf("dormant", StringComparison.OrdinalIgnoreCase) < 0) return "";
            return text.IndexOf("no measured profile", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("no usable build profile", StringComparison.OrdinalIgnoreCase) >= 0
                ? "build" : "other";
        }

        /// <summary>Says so when the mod stays off for this start of the game (a game update it doesn't know yet).</summary>
        public static void WatchDormant(GameDef g, Action<string> say, CancellationToken ct)
        {
            var spec = For(g); var dir = g.InstallDir();
            if (spec == null || dir == null) return;
            var log = Path.Combine(dir, ModLog); var since = DateTime.Now;
            System.Threading.Tasks.Task.Run(() =>
            {
                // Up to 15 minutes for the game to start (Steam may update it first), then 2 minutes for the mod to decide.
                int seen = -1;
                for (int i = 0; i < 900 && !ct.IsCancellationRequested && (seen < 0 || i - seen < 120); i++)
                {
                    Thread.Sleep(1000);
                    var why = Dormant(log, since);
                    if (why == null) continue;
                    if (seen < 0) seen = i;
                    if (why == "") continue;
                    if (why == "build")
                    {
                        Log.Warn($"{spec.Name} {spec.Version} is dormant: it does not know this {g.Name} build ({ModLog} in the game folder).");
                        say($"Head tracking is off this time: the {spec.Name} {spec.Version} does not know this {g.Name} build (the game was updated), " +
                            "so it stays off and the game runs as usual. It comes back once the mod's author supports this build and Preflight takes that release in.");
                    }
                    else if (why == "other") say($"Head tracking is off this time: the {spec.Name} stayed off ({ModLog} in the game folder says why).");
                    return;
                }
            });
        }

        public static void Ensure(GameDef g, Action<string> say, CancellationToken ct)
        {
            var spec = For(g); if (spec == null) return;
            if (g.IsRunning()) throw new InvalidOperationException($"Restart {g.Name} to switch the camera mod on.");
            var dir = g.InstallDir();
            if (dir == null || !File.Exists(Path.Combine(dir, spec.Exe))) throw new InvalidOperationException($"{spec.Exe} was not found, so the camera mod was not installed.");
            // Preflight's own Triple screen helper, left behind by a session that didn't end cleanly: it is ours to take away.
            if (SpanHook.IsOurs(Path.Combine(dir, Loader))) SpanHook.Remove(dir);
            var archive = Path.Combine(Paths.Downloads, spec.Archive);
            if (!File.Exists(archive) || ForceGain.Hash(archive) != spec.ArchiveHash)
                Tools.DownloadToFile(new ReleaseInfo { Tag = "v" + spec.Version, AssetName = spec.Archive, AssetUrl = spec.Url, Sha256 = spec.ArchiveHash }, archive, say, ct).GetAwaiter().GetResult();
            Deploy(spec, dir, archive, spec.Record);
            say($"{spec.Name} {spec.Version} verified and in place: OpenTrack sends it your head on UDP 127.0.0.1:4242. It follows your head in a race only, " +
                "and stays off on a game build it doesn't know (HeadTracking.log in the game folder says which).");
        }
    }
}
