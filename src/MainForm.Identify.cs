using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // F5 (1.15): vendor, model and version of the device (FC43 / 14), if it knows them.
    public partial class MainForm
    {
        internal static string DeviceIdName(int id)
        {
            switch (id)
            {
                case 0: return Lang.T("Vendor"); case 1: return Lang.T("Product code"); case 2: return Lang.T("Version"); case 3: return "Site";
                case 4: return Lang.T("Product"); case 5: return "Model"; case 6: return Lang.T("Application"); default: return Lang.T("Object ") + id;
            }
        }

        internal static string DeviceIdText(SortedDictionary<int, string> d)
        {
            var sb = new StringBuilder();
            foreach (var kv in d) if (kv.Value.Length > 0) sb.Append(DeviceIdName(kv.Key)).Append(": ").Append(kv.Value).Append("\r\n");
            return sb.ToString().TrimEnd();
        }

        internal static string IdentifyError(Exception ex)
        {
            var me = ex as ModbusException;
            if (me != null && (me.Code == 1 || me.Code == 2 || me.Code == 3)) return Lang.T("The device does not support identification (FC43). This is normal for many meters and PLCs; reading is not affected.");
            if (ex is TimeoutException) return Lang.T("No response. Some devices ignore functions they do not know (FC43); reading is not affected.");
            return ex.Message;
        }

        void IdentifySelected()
        {
            var t = SelectedTag(); var c = client;
            if (t == null || c == null) return;
            byte id = t.Slave;
            Notify(Lang.T("Asking device ID ") + id + Lang.T(" who it is…"), Lv.Info, false);
            ThreadPool.QueueUserWorkItem(_ => { string r; bool ok; Identify(c, id, out r, out ok); ShowIdentity(id, r, ok, null); });
        }

        static void Identify(ModbusClient c, byte id, out string text, out bool ok)
        {
            try { text = DeviceIdText(c.ReadDeviceId(id)); ok = text.Length > 0; if (!ok) text = Lang.T("The device responded, but without data."); }
            catch (Exception ex) { text = IdentifyError(ex); ok = false; }
        }

        void IdentifyHit()
        {
            var row = gridScan.CurrentRow; var hit = row != null ? row.Tag as ScanHit : null;
            if (hit == null || hit.Settings == null || hit.Id < 0) { lblScan.Text = Lang.T("Choose a found device from the list."); return; }
            if (scanning) { lblScan.Text = Lang.T("Wait for the search to finish."); return; }
            // if it is the connection already open, use it; a COM port held open with other settings cannot be opened twice
            ModbusClient use = Connected && connSettings != null && ConnKey(connSettings) == ConnKey(hit.Settings) ? client : null;
            if (use == null && hit.Settings.Type == Conn.Rtu && !ReleaseMainPort(hit.Settings.Port, Lang.T("ask the device"))) return;
            byte id = (byte)hit.Id;
            lblScan.Text = Lang.T("Asking device ID ") + id + "…";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string r; bool ok;
                if (use != null) Identify(use, id, out r, out ok);
                else
                {
                    var s = hit.Settings.Clone(); s.Timeout = Math.Max(500, s.Timeout);
                    var tr = Transport.Create(s); tr.Traffic += OnTraffic;
                    try { tr.Open(); Identify(new ModbusClient(tr), id, out r, out ok); }
                    catch (Exception ex) { r = FriendlyOpenError(ex, s); ok = false; }
                    finally { tr.Close(); }
                }
                ShowIdentity(id, r, ok, row);
            });
        }

        void ShowIdentity(byte id, string text, bool ok, DataGridViewRow row)
        {
            try
            {
                BeginInvoke((Action)(() =>
                {
                    lblScan.Text = "";
                    var line = text.Replace("\r\n", "  ·  ");
                    Notify("ID " + id + ": " + line, ok ? Lv.Ok : Lv.Info);
                    if (ok && row != null && row.Index >= 0) row.Cells[2].Value = Lang.T("Responds ✓   ") + line;
                    if (Ui.Ask(this, Lang.T("Device ID ") + id, text, null, 1, ok ? Lang.T("Copy") : "OK", Lang.T("Close")) == 0 && ok) try { Clipboard.SetText(text); } catch { }
                }));
            }
            catch { }
        }
    }
}
