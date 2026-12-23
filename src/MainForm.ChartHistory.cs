using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace ModbusScanner
{
    // 1.21: saves the chart when closing and every 5 minutes while it changes; restores it at the start
    public partial class MainForm
    {
        System.Windows.Forms.Timer histTimer; long histStamp; int histBusy;
        string ChartHistoryPath { get { return FileWithSuffix("grafic", ".dat"); } }

        void SetupChartHistory()
        {
            var old = ChartHistory.Read(ChartHistoryPath);
            foreach (var kv in seriesByTag) { ChartHistory.Item it; if (old.TryGetValue(ChartHistory.KeyOf(kv.Key), out it)) ChartHistory.Restore(it, kv.Value, DateTime.Now); }
            histStamp = HistStamp();
            histTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            histTimer.Tick += (s, e) => SaveChartHistory(false); histTimer.Start();
            FormClosed += (s, e) => histTimer.Stop();
        }

        // changes when points are added or the chart is cleared
        long HistStamp() { long h = seriesByTag.Count; foreach (var s in seriesByTag.Values) h = h * 31 + s.T.Count + (s.T.Count > 0 ? s.T[s.T.Count - 1] : 0); return h; }

        void SaveChartHistory(bool wait)
        {
            long st = HistStamp(); if (st == histStamp) return;
            if (Interlocked.CompareExchange(ref histBusy, 1, 0) != 0) { if (!wait) return; for (int i = 0; i < 100 && histBusy != 0; i++) Thread.Sleep(20); histBusy = 1; }
            histStamp = st;
            var items = new List<ChartHistory.Item>(); var seen = new HashSet2();
            foreach (var kv in seriesByTag) { var k = ChartHistory.KeyOf(kv.Key); if (kv.Value.T.Count > 0 && seen.Add(k)) items.Add(ChartHistory.Copy(k, kv.Value)); }
            var path = ChartHistoryPath;
            Action write = () => { try { ChartHistory.Write(path, items); } catch { } finally { histBusy = 0; } };
            if (wait) write(); else ThreadPool.QueueUserWorkItem(x => write());
        }

        class HashSet2 { readonly Dictionary<string, bool> d = new Dictionary<string, bool>(); public bool Add(string s) { if (d.ContainsKey(s)) return false; d[s] = true; return true; } }
    }
}
