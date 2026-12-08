using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Preflight.Core
{
    /// <summary>
    /// Reads one file out of an Electron app.asar package (read-only). Used for the official artwork that ships
    /// inside launchers such as the RSI Launcher. The result is cached in Preflight's folder.
    /// </summary>
    public static class Asar
    {
        public static string Extract(string asarPath, string innerPath, string cacheFile)
        {
            try
            {
                if (!File.Exists(asarPath)) return null;
                if (File.Exists(cacheFile) && File.GetLastWriteTimeUtc(cacheFile) >= File.GetLastWriteTimeUtc(asarPath)) return cacheFile;
                using (var f = File.OpenRead(asarPath))
                using (var r = new BinaryReader(f))
                {
                    // Header: uint32 4, uint32 header size, uint32 payload size, uint32 JSON length, JSON. Files follow the header.
                    r.ReadUInt32();
                    uint headerSize = r.ReadUInt32();
                    r.ReadUInt32();
                    int jsonLength = (int)r.ReadUInt32();
                    if (jsonLength <= 0 || jsonLength > 64 * 1024 * 1024) return null;
                    var json = Encoding.UTF8.GetString(r.ReadBytes(jsonLength));
                    var node = Json.Parse(json) as Dictionary<string, object>;
                    foreach (var part in innerPath.Trim('/').Split('/'))
                    {
                        if (node == null || !(node.TryGetValue("files", out var files) && files is Dictionary<string, object> map && map.TryGetValue(part, out var next))) return null;
                        node = next as Dictionary<string, object>;
                    }
                    if (node == null || node.ContainsKey("unpacked")) return null;
                    long offset = long.Parse(node.Str("offset") ?? "-1"), size = Convert.ToInt64(node["size"]);
                    if (offset < 0 || size <= 0 || size > 64L * 1024 * 1024) return null;
                    f.Seek(8 + headerSize + offset, SeekOrigin.Begin);
                    var bytes = r.ReadBytes((int)size);
                    Directory.CreateDirectory(Path.GetDirectoryName(cacheFile));
                    File.WriteAllBytes(cacheFile, bytes);
                    return cacheFile;
                }
            }
            catch (Exception ex) { Log.Warn($"Reading {innerPath} from {asarPath}: {ex.Message}"); return null; }
        }
    }
}
