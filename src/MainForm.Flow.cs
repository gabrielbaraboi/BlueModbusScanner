using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Pași scoși din lucrul zilnic (etapa 3):
    //  A2  „Folosește și conectează” din Căutare dispozitive
    //  A4  Enter în câmpurile de conexiune = Conectează
    //  A5  tabelul gol arată pașii de început
    //  A11 portul COM ținut de conexiunea principală: întreabă „Deconectez?” în loc să blocheze
    public partial class MainForm
    {
        Action afterConnect;   // ce se face după o conectare reușită (ex. trecerea pe Citire / scriere)

        // ---------- A11 / A2: portul COM e deschis în bara Conexiune ----------

        // true dacă portul nu e ținut de conexiunea principală sau utilizatorul a acceptat deconectarea
        bool ReleaseMainPort(string port, string thenWhat)
        {
            port = PortName(port);
            if (!Connected || connSettings == null || connSettings.Type != Conn.Rtu) return true;
            if (!string.Equals(PortName(connSettings.Port), port, StringComparison.OrdinalIgnoreCase)) return true;
            string note = logWriter != null
                ? "Atenție: logarea în fișier merge acum și nu va mai primi valori."
                : poller.Running ? "Citirea din Citire / scriere se oprește." : null;
            int r = Ui.Ask(this, "Port ocupat",
                port + " e deschis în bara Conexiune (" + connDescription + ").\nÎl deconectez acolo și " + thenWhat + "?",
                note, 0, "Deconectează și continuă", "Anulează");
            if (r != 0) return false;
            Disconnect();
            Notify(port + " eliberat din bara Conexiune, ca să " + thenWhat + ".", Lv.Info);
            return true;
        }

        // ---------- A4: Enter = Conectează ----------

        void SetupEnterConnect()
        {
            foreach (var c in new Control[] { tbHost, nTcpPort, cbPort, cbBaud })
                c.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter || e.Modifiers != Keys.None) return;
                    e.Handled = e.SuppressKeyPress = true;   // fără „ding”
                    if (!Connected && btnConnect.Enabled) ToggleConnect();
                };
        }

        // ---------- A5: tabel gol ----------

        Panel emptyPanel;

        void BuildEmptyState()
        {
            emptyPanel = new Panel { BackColor = SystemColors.Window, Size = new Size(560, 136), Visible = false };
            var title = new Label { Text = "Lista e goală", AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Ui.Muted, Location = new Point(0, 0) };
            var sub = new Label { Text = "Adaugă registrele de citit – alege de unde pornești:", AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 34) };
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Location = new Point(0, 62), BackColor = SystemColors.Window };
            var bAdd = new Button { Text = "+ Adaugă registre…", AutoSize = true, UseVisualStyleBackColor = true };
            bAdd.Click += (s, e) => AddTags();
            var bOpen = new Button { Text = "Deschide un șablon ▾", AutoSize = true, UseVisualStyleBackColor = true };
            bOpen.Click += (s, e) => ShowOpenMenu(bOpen);
            var bPaste = new Button { Text = "Lipește din Excel (Ctrl+V)", AutoSize = true, UseVisualStyleBackColor = true };
            bPaste.Click += (s, e) => PasteFromClipboard();
            var bFind = new Button { Text = "Caută dispozitive", AutoSize = true, UseVisualStyleBackColor = true };
            bFind.Click += (s, e) => tabs.SelectedIndex = 2;
            row.Controls.Add(bAdd); row.Controls.Add(bOpen); row.Controls.Add(bPaste); row.Controls.Add(bFind);
            var hint = new Label { Text = "Lista se salvează singură; o regăsești la următoarea pornire.", AutoSize = true, ForeColor = Ui.Muted, Location = new Point(2, 104) };
            emptyPanel.Controls.Add(title); emptyPanel.Controls.Add(sub); emptyPanel.Controls.Add(row); emptyPanel.Controls.Add(hint);
            grid.Controls.Add(emptyPanel);
            emptyPanel.Layout += (s, e) =>
            {
                var w = Math.Max(row.PreferredSize.Width, title.PreferredWidth) + 4;
                if (emptyPanel.Width != w) emptyPanel.Width = w;
            };
            grid.Resize += (s, e) => PlaceEmptyState();
        }

        void PlaceEmptyState()
        {
            if (emptyPanel == null) return;
            int top = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
            emptyPanel.Location = new Point(Math.Max(8, (grid.ClientSize.Width - emptyPanel.Width) / 2), Math.Max(top + 8, top + (grid.ClientSize.Height - top - emptyPanel.Height) / 3));
        }

        void UpdateEmptyState()
        {
            if (emptyPanel == null) return;
            bool empty = grid.Rows.Count == 0;
            if (emptyPanel.Visible != empty) emptyPanel.Visible = empty;
            if (empty) PlaceEmptyState();
        }

        // ---------- A2: Folosește și conectează ----------

        void UseHitAndConnect()
        {
            if (gridScan.CurrentRow == null) { lblScan.Text = "Alege un dispozitiv găsit din listă."; return; }
            var hit = gridScan.CurrentRow.Tag as ScanHit;
            if (hit == null || hit.Settings == null) { lblScan.Text = "Rândul ales nu e un dispozitiv găsit."; return; }
            if (scanning)
            {
                // căutarea ține portul: o oprim și conectăm după ce l-a eliberat
                scanStop = true;
                lblScan.Text = "Opresc căutarea, apoi mă conectez…";
                var wait = new Timer { Interval = 100 };
                int ticks = 0;
                wait.Tick += (s, e) =>
                {
                    if (scanning && ++ticks < 100) return;
                    wait.Stop(); wait.Dispose();
                    if (!scanning) ConnectToHit(hit);
                    else lblScan.Text = "Căutarea nu s-a oprit – apasă Stop și încearcă din nou.";
                };
                wait.Start();
                return;
            }
            ConnectToHit(hit);
        }

        void ConnectToHit(ScanHit hit)
        {
            if (Connected) Disconnect();
            ApplyConnSettings(hit.Settings);
            if (hit.Id >= 0) lastSlave = hit.Id;
            lblScan.Text = "Mă conectez la " + hit.Settings.Describe() + "…";
            afterConnect = () =>
            {
                tabs.SelectedIndex = 0;
                Notify("Conectat la dispozitivul găsit: " + hit.Settings.Describe() + (hit.Id >= 0 ? " – slave ID " + hit.Id + " e propus la „+ Adaugă”." : "."));
                lblScan.Text = "Conectat la " + hit.Settings.Describe() + ".";
            };
            ToggleConnect();
        }
    }
}
