using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Preflight.Core
{
    /// <summary>
    /// One-click update of Preflight itself from its GitHub releases:
    /// - download Preflight.exe and check its SHA-256 (required: no checksum, no self-install);
    /// - check that the file says it is Preflight of the release's version;
    /// - swap it in place of the running exe, which becomes Preflight.exe.old (Windows lets a running exe be renamed);
    /// - start the new one, which waits for the old process to close and deletes the .old file.
    /// Not while a game runs or a session still has monitors or settings to put back.
    /// </summary>
    public static class SelfUpdate
    {
        public const string AssetPattern = @"^Preflight\.exe$";
        public static string OldPath(string exe) => exe + ".old";
        public static string NewPath(string exe) => exe + ".new";

        /// <summary>Why Preflight shouldn't restart to update right now, or null.</summary>
        public static string Blocker()
        {
            var running = GameCatalog.All.FirstOrDefault(g => { try { return g.IsRunning(); } catch { return false; } });
            if (running != null) return $"{running.Name} is running. Close it first: Preflight restarts to update.";
            if (SessionState.Load() != null) return "A game session still has monitors or settings to put back. Finish it first.";
            return null;
        }

        public static bool SameVersion(string productVersion, string tag) =>
            !string.IsNullOrEmpty(productVersion) && !string.IsNullOrEmpty(tag) &&
            string.Equals(productVersion.Split('+')[0].Trim().TrimStart('v'), tag.Trim().TrimStart('v'), StringComparison.OrdinalIgnoreCase);

        /// <summary>Downloads, verifies and swaps in the release's Preflight.exe. Returns the new version.</summary>
        public static async Task<string> Install(ReleaseInfo rel, string exe, Action<string> status, CancellationToken ct)
        {
            if (!Regex.IsMatch(rel.AssetName ?? "", AssetPattern, RegexOptions.IgnoreCase))
                throw new InvalidOperationException($"Release {rel.Tag} has no Preflight.exe to install. Download it from the release page.");
            if (rel.Sha256 == null && rel.Sha256Url == null)
                throw new InvalidOperationException($"Release {rel.Tag} publishes no SHA-256 checksum, so Preflight won't install it by itself. Download it from the release page.");

            var bytes = await Tools.Download(rel, status, ct).ConfigureAwait(false);   // throws when the SHA-256 doesn't match
            ct.ThrowIfCancellationRequested();
            var fresh = NewPath(exe);
            File.WriteAllBytes(fresh, bytes);
            var info = FileVersionInfo.GetVersionInfo(fresh);
            if (info.ProductName != "Preflight" || !SameVersion(info.ProductVersion, rel.Tag))
            {
                File.Delete(fresh);
                throw new InvalidOperationException($"The download says it is {info.ProductName} {info.ProductVersion}, not Preflight {rel.Tag}. Nothing was changed.");
            }
            status($"Installing Preflight {info.ProductVersion}…");
            Swap(exe, fresh);
            return info.ProductVersion;
        }

        /// <summary>Puts <paramref name="fresh"/> in place of <paramref name="exe"/>; the old one becomes exe.old. Rolls back on failure.</summary>
        public static void Swap(string exe, string fresh)
        {
            var old = OldPath(exe);
            if (File.Exists(old)) File.Delete(old);       // left by an earlier update
            File.Move(exe, old);
            try { File.Move(fresh, exe); }
            catch { File.Move(old, exe); throw; }
        }

        /// <summary>At start: waits for the copy that just updated us to close, then deletes what it left behind.</summary>
        public static void AfterUpdate(int oldPid, string exe)
        {
            if (oldPid > 0)
            {
                try { using (var p = Process.GetProcessById(oldPid)) p.WaitForExit(20000); }
                catch (ArgumentException) { }            // already gone
            }
            Tidy(exe);
        }

        public static void Tidy(string exe)
        {
            foreach (var f in new[] { OldPath(exe), NewPath(exe) })
            {
                try { if (File.Exists(f)) File.Delete(f); }
                catch (Exception ex) { Log.Info($"Could not delete {Path.GetFileName(f)} yet: {ex.Message}"); }
            }
        }
    }
}
