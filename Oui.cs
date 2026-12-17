using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace LanScanner
{
    static class Oui
    {
        public const string PrivateMac = "Private MAC";

        static readonly Lazy<Dictionary<int, string>> Table = new Lazy<Dictionary<int, string>>(Load);

        public static void Preload() => _ = Table.Value;

        public static string Vendor(string mac)
        {
            if ((Convert.ToByte(mac.Substring(0, 2), 16) & 0x02) != 0) return PrivateMac;
            var prefix = Convert.ToInt32(mac.Substring(0, 2) + mac.Substring(3, 2) + mac.Substring(6, 2), 16);
            return Table.Value.TryGetValue(prefix, out var vendor) ? vendor : null;
        }

        static Dictionary<int, string> Load()
        {
            var table = new Dictionary<int, string>();
            var names = new Dictionary<string, string>();
            using (var stream = typeof(Oui).Assembly.GetManifestResourceStream("LanScanner.oui.gz"))
            using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 8) continue;
                    var name = line.Substring(7);
                    if (!names.TryGetValue(name, out var shared)) names[name] = shared = name;
                    table[Convert.ToInt32(line.Substring(0, 6), 16)] = shared;
                }
            }
            return table;
        }
    }
}
