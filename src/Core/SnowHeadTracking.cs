using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace Preflight.Core
{
    public sealed class SnowCameraInstall
    {
        public string Directory { get; set; }
        public Dictionary<string, string> Files { get; set; } = new Dictionary<string, string>();
    }
    /// <summary>Optional, pinned camera mod. Separate from version.dll triple-screen support and FFB gain.</summary>
    public static class SnowHeadTracking
    {
        public const string Version = "0.3.4";
        public const string ArchiveHash = "2b5b95298ae5193fc0455d2745713442a6ad6348d942b15f1b0689e79f1bcd2a";
        public const string LoaderHash = "fa266e3513d02c08a1b808f28c10538a489eaffaa4b0707f7cc1066e71b5afd7";
        public const string CameraHash = "f72d820b3077c1b0bbe53f1156a6ac502c276e349de125457067c14530b56fa7";
        public const string Source = "https://github.com/itsloopyo/snowrunner-headtracking";
        public static string Record => Path.Combine(Paths.Root, "snowrunner-camera-install.json");
        public static bool Offered(GameDef g) => g?.Id == "snowrunner";
        // A payload deliberately moved aside for troubleshooting must not be silently reinstalled.
        // Both files back in place as the reviewed release (put back by hand) means the copies set aside are only leftovers.
        public static bool ManuallyDisabled(string dir) => ManuallyDisabled(dir, LoaderHash, CameraHash);
        internal static bool ManuallyDisabled(string dir, string loader, string camera) => Directory.Exists(dir)
            && (Directory.EnumerateFiles(dir, "SnowRunnerHeadTracking.asi.preflight-disabled-*", SearchOption.TopDirectoryOnly).Any()
                || Directory.EnumerateFiles(dir, "dinput8.dll.preflight-disabled-*", SearchOption.TopDirectoryOnly).Any())
            && !(HashOf(Path.Combine(dir, "dinput8.dll")) == loader && HashOf(Path.Combine(dir, "SnowRunnerHeadTracking.asi")) == camera);
        private static string HashOf(string file) { try { return File.Exists(file) ? ForceGain.Hash(file) : null; } catch { return null; } }
        public static bool Supported(string exe)
        {
            try
            {
                using (var stream = File.OpenRead(exe)) using (var r = new BinaryReader(stream))
                {
                    if (r.ReadUInt16() != 0x5a4d) return false;
                    stream.Position = 0x3c; uint offset = r.ReadUInt32(); if (offset > stream.Length - 100) return false;
                    stream.Position = offset; if (r.ReadUInt32() != 0x4550 || r.ReadUInt16() != 0x8664) return false;
                    stream.Position = offset + 8; uint stamp = r.ReadUInt32();
                    stream.Position = offset + 24 + 56; uint size = r.ReadUInt32();
                    stream.Position = offset + 24 + 64; uint checksum = r.ReadUInt32();
                    return (stamp == 0x6ADB8627 && size == 0x02E07000 && checksum == 0x02CA649C)
                        || (stamp == 0x6AB52F5D && size == 0x02E06000 && checksum == 0x02CA3EF8)
                        || (stamp == 0x6A607C05 && size == 0x02E02000 && checksum == 0x02C9F69B);
                }
            }
            catch { return false; }
        }
        public static SnowCameraInstall Deploy(string dir, string archive, string record)
        {
            if (ManuallyDisabled(dir)) throw new InvalidOperationException("SnowRunner's camera module was disabled for troubleshooting. It was not reinstalled. Test the game without it before restoring the disabled files.");
            if (ForceGain.Hash(archive) != ArchiveHash) throw new InvalidDataException("Camera mod archive checksum does not match the reviewed release.");
            var old = Json.ReadFile<SnowCameraInstall>(record);
            var files = new Dictionary<string, string> { ["dinput8.dll"] = LoaderHash, ["SnowRunnerHeadTracking.asi"] = CameraHash };
            foreach (var f in files)
            {
                var target = Path.Combine(dir, f.Key);
                bool owned = old != null && string.Equals(old.Directory, Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase) && old.Files != null && old.Files.TryGetValue(f.Key, out var hash) && hash == f.Value;
                if (File.Exists(target) && (!owned || ForceGain.Hash(target) != f.Value))
                    throw new InvalidOperationException($"Another mod or an unowned file uses {f.Key}. It was left untouched. The camera mod cannot be combined with the dinput8 FFB amplifier.");
            }
            var install = new SnowCameraInstall { Directory = Path.GetFullPath(dir), Files = files };
            Json.WriteFile(record, install);
            try
            {
                using (var z = ZipFile.OpenRead(archive))
                {
                    foreach (var f in files)
                    {
                        var target = Path.Combine(dir, f.Key); if (File.Exists(target)) continue;
                        string source = f.Key == "dinput8.dll" ? "vendor/ultimate-asi-loader/dinput8.dll" : "plugins/SnowRunnerHeadTracking.asi";
                        var entry = z.GetEntry(source); if (entry == null || entry.Length > 16 * 1024 * 1024) throw new InvalidDataException("Camera mod payload is missing or oversized.");
                        var tmp = target + ".preflight-camera-tmp";
                        try { entry.ExtractToFile(tmp, false); if (ForceGain.Hash(tmp) != f.Value) throw new InvalidDataException("Camera component checksum mismatch."); File.Move(tmp, target); }
                        finally { if (File.Exists(tmp)) File.Delete(tmp); }
                    }
                }
                return install;
            }
            catch { Remove(install, record); throw; }
        }
        public static bool Remove(SnowCameraInstall install, string record)
        {
            if (install?.Files == null) return true;
            bool done = true;
            foreach (var pair in new Dictionary<string, string> { ["dinput8.dll"] = LoaderHash, ["SnowRunnerHeadTracking.asi"] = CameraHash })
            {
                if (!install.Files.TryGetValue(pair.Key, out var hash) || hash != pair.Value) { done = false; continue; }
                var file = Path.Combine(install.Directory, pair.Key);
                try { if (File.Exists(file)) { if (ForceGain.Hash(file) != hash) { done = false; continue; } File.Delete(file); } }
                catch { done = false; }
            }
            if (done) File.Delete(record);
            return done;
        }
        public static void Disable(GameDef g)
        {
            if (!Offered(g) || g.IsRunning()) return;
            var old = Json.ReadFile<SnowCameraInstall>(Record); if (old == null) return;
            var exe = ForceGain.Exe(g);
            if (exe != null && string.Equals(old.Directory, Path.GetDirectoryName(Path.GetFullPath(exe)), StringComparison.OrdinalIgnoreCase)) Remove(old, Record);
        }
        public static void Ensure(GameDef g, Action<string> say, CancellationToken ct)
        {
            if (g.IsRunning()) throw new InvalidOperationException("Restart SnowRunner to enable the injected camera.");
            ForceGain.Recover();
            var exe = ForceGain.Exe(g);
            if (exe == null || !Supported(exe)) throw new InvalidOperationException("This SnowRunner executable is not a supported Steam build of camera mod 0.3.4. No files were injected.");
            var archive = Path.Combine(Paths.Downloads, "SnowRunnerHeadTracking-v0.3.4-installer.zip");
            if (!File.Exists(archive) || ForceGain.Hash(archive) != ArchiveHash)
                Tools.DownloadToFile(new ReleaseInfo { Tag = "v0.3.4", AssetName = Path.GetFileName(archive), AssetUrl = Source + "/releases/download/v0.3.4/SnowRunnerHeadTracking-v0.3.4-installer.zip", Sha256 = ArchiveHash }, archive, say, ct).GetAwaiter().GetResult();
            Deploy(Path.GetDirectoryName(exe), archive, Record);
            say("SnowRunner camera mod 0.3.4 files verified and installed: OpenTrack UDP 127.0.0.1:4242. Game startup and camera operation are not confirmed. Single player; triple-screen version.dll is separate; the dinput8 FFB amplifier cannot run alongside this loader.");
        }
    }
}
