using System;
using System.Runtime.InteropServices;

namespace Preflight.Core
{
    /// <summary>
    /// Reads and sets Windows' per-monitor scale ("Scale" in Settings > Display) the way the Settings app does,
    /// through DisplayConfig. Windows remembers the value per monitor and per resolution, so setting the
    /// temporary triple-screen mode to 100% once keeps it at 100% for every later session.
    /// </summary>
    public static class DpiScale
    {
        private static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

        [StructLayout(LayoutKind.Sequential)] private struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] private struct HEADER { public int type; public int size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential)] private struct DPI_GET { public HEADER header; public int minRel; public int curRel; public int maxRel; }
        [StructLayout(LayoutKind.Sequential)] private struct DPI_SET { public HEADER header; public int scaleRel; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SOURCE_NAME { public HEADER header; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string gdiName; }
        [StructLayout(LayoutKind.Explicit, Size = 72)] private struct PATH { [FieldOffset(0)] public LUID srcAdapter; [FieldOffset(8)] public uint srcId; }
        [StructLayout(LayoutKind.Sequential, Size = 64)] private struct MODE { public int infoType; }

        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH[] paths, ref uint numModes, [Out] MODE[] modes, IntPtr topology);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME req);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref DPI_GET req);
        [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo(ref DPI_SET req);

        private const uint QDC_ONLY_ACTIVE_PATHS = 2;
        private const int GET_SOURCE_NAME = 1, GET_DPI = -3, SET_DPI = -4;

        private static bool FindSource(string device, out LUID adapter, out uint id)
        {
            adapter = default; id = 0;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var np, out var nm) != 0) return false;
            var paths = new PATH[np]; var modes = new MODE[nm];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return false;
            for (int i = 0; i < np; i++)
            {
                var req = new SOURCE_NAME { header = new HEADER { type = GET_SOURCE_NAME, size = Marshal.SizeOf(typeof(SOURCE_NAME)), adapterId = paths[i].srcAdapter, id = paths[i].srcId } };
                if (DisplayConfigGetDeviceInfo(ref req) == 0 && string.Equals(req.gdiName, device, StringComparison.OrdinalIgnoreCase))
                { adapter = paths[i].srcAdapter; id = paths[i].srcId; return true; }
            }
            return false;
        }

        /// <summary>Current scale in percent, or 0 when it cannot be read.</summary>
        public static int Get(string device)
        {
            if (!FindSource(device, out var a, out var id)) return 0;
            var g = new DPI_GET { header = new HEADER { type = GET_DPI, size = Marshal.SizeOf(typeof(DPI_GET)), adapterId = a, id = id } };
            if (DisplayConfigGetDeviceInfo(ref g) != 0) return 0;
            // Windows can report the current step outside min..max (seen on a 1080p TV at 100%): clamp like the Settings app does.
            int cur = Math.Max(g.minRel, Math.Min(g.maxRel, g.curRel));
            int idx = Math.Abs(g.minRel) + cur;
            return idx >= 0 && idx < Steps.Length ? Steps[idx] : 0;
        }

        /// <summary>Sets the scale (100, 125, …). Returns false when Windows does not accept it for this monitor.</summary>
        public static bool Set(string device, int percent)
        {
            int target = Array.IndexOf(Steps, percent);
            if (target < 0 || !FindSource(device, out var a, out var id)) return false;
            var g = new DPI_GET { header = new HEADER { type = GET_DPI, size = Marshal.SizeOf(typeof(DPI_GET)), adapterId = a, id = id } };
            if (DisplayConfigGetDeviceInfo(ref g) != 0) return false;
            int rel = target - Math.Abs(g.minRel);
            if (rel < g.minRel || rel > g.maxRel) return false;
            var s = new DPI_SET { header = new HEADER { type = SET_DPI, size = Marshal.SizeOf(typeof(DPI_SET)), adapterId = a, id = id }, scaleRel = rel };
            return DisplayConfigSetDeviceInfo(ref s) == 0;
        }
    }
}
