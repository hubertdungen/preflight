using System;
using Microsoft.Win32;

namespace Preflight.Core
{
    /// <summary>The graphics card with the most video memory, read from the display drivers' registry keys.</summary>
    public static class Gpu
    {
        private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Dedicated video memory in MB, 0 when unknown. (WMI's AdapterRAM stops at 4 GB, so it is not used.)</summary>
        public static long VideoMemoryMB() => Best().mb;

        public static string Describe()
        {
            var (name, mb) = Best();
            return name == null ? "unknown" : mb > 0 ? $"{name}, {mb / 1024.0:0.#} GB video memory" : name;
        }

        private static (string name, long mb) Best()
        {
            string bestName = null; long bestBytes = 0;
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(DisplayClass))
                {
                    if (cls == null) return (null, 0);
                    foreach (var sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4 || !char.IsDigit(sub[0])) continue;
                        try
                        {
                            using (var k = cls.OpenSubKey(sub))
                            {
                                long bytes = Bytes(k?.GetValue("HardwareInformation.qwMemorySize")) ?? Bytes(k?.GetValue("HardwareInformation.MemorySize")) ?? 0;
                                if (bytes > bestBytes || bestName == null) { bestBytes = Math.Max(bytes, bestBytes); bestName = k?.GetValue("DriverDesc") as string ?? bestName; }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return (bestName, bestBytes / (1024 * 1024));
        }

        private static long? Bytes(object v)
        {
            switch (v)
            {
                case long l: return l;
                case int i: return (uint)i;
                case byte[] b when b.Length >= 8: return BitConverter.ToInt64(b, 0);
                case byte[] b when b.Length >= 4: return BitConverter.ToUInt32(b, 0);
                default: return null;
            }
        }
    }
}
