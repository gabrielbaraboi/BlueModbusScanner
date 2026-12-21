using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // F5 (1.15): producătorul, modelul și versiunea aparatului (FC43 / 14), dacă le știe.
    public partial class MainForm
    {
        internal static string DeviceIdName(int id)
        {
            switch (id)
            {
                case 0: return "Producător"; case 1: return "Cod produs"; case 2: return "Versiune"; case 3: return "Site";
                case 4: return "Produs"; case 5: return "Model"; case 6: return "Aplicație"; default: return "Obiect " + id;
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
            if (me != null && (me.Code == 1 || me.Code == 2 || me.Code == 3)) return "Aparatul nu suportă identificarea (FC43). E normal la multe contoare și PLC-uri; citirea nu e afectată.";
            if (ex is TimeoutException) return "Fără răspuns. Unele aparate ignoră funcțiile pe care nu le știu (FC43); citirea nu e afectată.";
            return ex.Message;
        }

        void IdentifySelected()
        {
            var t = SelectedTag(); var c = client;
            if (t == null || c == null) return;
            byte id = t.Slave;
            Notify("Întreb aparatul ID " + id + " cine este…", Lv.Info, false);
            ThreadPool.QueueUserWorkItem(_ => { string r; bool ok; Identify(c, id, out r, out ok); ShowIdentity(id, r, ok, null); });
        }

        static void Identify(ModbusClient c, byte id, out string text, out bool ok)
        {
            try { text = DeviceIdText(c.ReadDeviceId(id)); ok = text.Length > 0; if (!ok) text = "Aparatul a răspuns, dar fără date."; }
            catch (Exception ex) { text = IdentifyError(ex); ok = false; }
        }

        void IdentifyHit()
        {
            var row = gridScan.CurrentRow; var hit = row != null ? row.Tag as ScanHit : null;
            if (hit == null || hit.Settings == null || hit.Id < 0) { lblScan.Text = "Alege un dispozitiv găsit din listă."; return; }
            if (scanning) { lblScan.Text = "Așteaptă să se termine căutarea."; return; }
            // dacă e chiar conexiunea deschisă, o folosim pe ea; un COM ținut deschis cu alte setări nu se poate deschide a doua oară
            ModbusClient use = Connected && connSettings != null && ConnKey(connSettings) == ConnKey(hit.Settings) ? client : null;
            if (use == null && hit.Settings.Type == Conn.Rtu && !ReleaseMainPort(hit.Settings.Port, "întreb aparatul")) return;
            byte id = (byte)hit.Id;
            lblScan.Text = "Întreb aparatul ID " + id + "…";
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
                    if (ok && row != null && row.Index >= 0) row.Cells[2].Value = "Răspunde ✓   " + line;
                    if (Ui.Ask(this, "Aparatul ID " + id, text, null, 1, ok ? "Copiază" : "OK", "Închide") == 0 && ok) try { Clipboard.SetText(text); } catch { }
                }));
            }
            catch { }
        }
    }
}
