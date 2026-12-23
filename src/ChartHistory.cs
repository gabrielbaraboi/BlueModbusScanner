using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ModbusScanner
{
    // 1.21: the chart series on disk, so the chart is still there after a restart. Compressed binary file:
    // “BMSH1”, number of series, then for each: key, number of points, (ticks, value) pairs.
    static class ChartHistory
    {
        const string Magic = "BMSH1";
        public const int MaxPoints = 50000;                                 // per series, on disk (14 h at one value per second)
        public static readonly TimeSpan Keep = TimeSpan.FromDays(7);

        public class Item { public string Key; public long[] T; public double[] V; }

        // the values mean the same thing only for the same register, read the same way
        public static string KeyOf(Tag t)
        {
            var ci = CultureInfo.InvariantCulture;
            return t.Slave + "|" + (int)t.Area + "|" + t.Address + "|" + t.Type + "|" + t.Order + "|" + t.Scale.ToString("R", ci) + "|" + t.Offset.ToString("R", ci);
        }

        // on the UI thread: a quick copy of the points; writing can then happen elsewhere
        public static Item Copy(string key, Series s)
        {
            int n = Math.Min(s.T.Count, MaxPoints), from = s.T.Count - n;
            return new Item { Key = key, T = s.T.GetRange(from, n).ToArray(), V = s.V.GetRange(from, n).ToArray() };
        }

        public static void Write(string path, List<Item> items)
        {
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var z = new DeflateStream(fs, CompressionMode.Compress))
            using (var w = new BinaryWriter(new BufferedStream(z, 65536), Encoding.UTF8))
            {
                w.Write(Magic); w.Write(items.Count);
                foreach (var it in items)
                {
                    w.Write(it.Key); w.Write(it.T.Length);
                    for (int i = 0; i < it.T.Length; i++) { w.Write(it.T[i]); w.Write(it.V[i]); }
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        // a damaged file only means an empty chart
        public static Dictionary<string, Item> Read(string path)
        {
            var d = new Dictionary<string, Item>();
            try
            {
                if (!File.Exists(path)) return d;
                using (var z = new DeflateStream(File.OpenRead(path), CompressionMode.Decompress))
                using (var r = new BinaryReader(new BufferedStream(z, 65536), Encoding.UTF8))
                {
                    if (r.ReadString() != Magic) return d;
                    int n = r.ReadInt32();
                    for (int k = 0; k < n && k < 1000; k++)
                    {
                        var it = new Item { Key = r.ReadString() }; int c = r.ReadInt32();
                        if (c < 0 || c > MaxPoints) return d;
                        it.T = new long[c]; it.V = new double[c]; long last = 0;
                        for (int i = 0; i < c; i++) { it.T[i] = r.ReadInt64(); it.V[i] = r.ReadDouble(); if (it.T[i] < last) return d; last = it.T[i]; }
                        d[it.Key] = it;
                    }
                }
            }
            catch { }
            return d;
        }

        // puts the old points in an empty series; the time the application was closed stays a gap, not a line
        public static void Restore(Item it, Series s, DateTime now)
        {
            if (s.T.Count > 0 || it.T.Length == 0) return;
            long from = (now - Keep).Ticks, to = now.Ticks;
            for (int i = 0; i < it.T.Length; i++) if (it.T[i] >= from && it.T[i] <= to) { s.T.Add(it.T[i]); s.V.Add(it.V[i]); }
            int c = s.T.Count; if (c > 0 && !double.IsNaN(s.V[c - 1])) { s.T.Add(s.T[c - 1] + 1); s.V.Add(double.NaN); }
        }
    }
}
