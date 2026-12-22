using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Appearance of the application (1.10):
    //  - light theme (white work area, grey bars) or dark (the whole application);
    //  - tables with a flat header, thin lines, light blue selection;
    //  - flat buttons with a thin border; the main action is solid (green / blue);
    //  - sharp image at 125–150 % Windows scaling (fixed sizes grow with the text).
    // Colours written in code for the light theme are converted automatically for the dark one:
    // light backgrounds become dark, dark texts become light, keeping the hue (red, green, blue).
    static class Theme
    {
        // 1.10.2: the dark theme was removed (some Windows parts stayed white, and the change was visible piece by piece).
        // The colours below keep the dark variant only as a dead value; Dark is always false.
        public const bool Dark = false;

        // ---------- colours ----------
        public static Color Chrome { get { return Dark ? Color.FromArgb(36, 37, 41) : SystemColors.Control; } }   // top / bottom bars
        public static Color Work { get { return Dark ? Color.FromArgb(27, 28, 31) : Color.White; } }              // work area
        public static Color Input { get { return Dark ? Color.FromArgb(44, 46, 51) : Color.White; } }
        public static Color Text { get { return Dark ? Color.FromArgb(228, 230, 234) : SystemColors.ControlText; } }
        public static Color Muted { get { return Dark ? Color.FromArgb(150, 155, 163) : Color.FromArgb(105, 105, 105); } }
        public static Color Line { get { return Dark ? Color.FromArgb(70, 73, 80) : Color.FromArgb(204, 204, 204); } }
        public static Color GridLine { get { return Dark ? Color.FromArgb(48, 50, 56) : Color.FromArgb(232, 232, 232); } }
        public static Color HeaderBack { get { return Dark ? Color.FromArgb(38, 40, 45) : Color.FromArgb(244, 244, 244); } }
        public static Color HeaderText { get { return Dark ? Color.FromArgb(185, 190, 198) : Color.FromArgb(40, 40, 40); } }
        public static Color SelBack { get { return Dark ? Color.FromArgb(37, 72, 112) : Color.FromArgb(204, 240, 251); } }
        public static Color SelText { get { return Dark ? Color.White : Color.Black; } }
        public static Color ButtonBack { get { return Dark ? Color.FromArgb(48, 50, 56) : Color.White; } }
        public static Color ButtonHover { get { return Dark ? Color.FromArgb(60, 66, 76) : Color.FromArgb(230, 247, 253); } }
        public static Color ButtonLine { get { return Dark ? Color.FromArgb(86, 90, 99) : Color.FromArgb(176, 176, 176); } }
        public static Color PaleCol { get { return Dark ? Color.FromArgb(32, 33, 37) : Color.FromArgb(250, 250, 250); } }  // computed columns
        public static Color Changed1 { get { return Dark ? Color.FromArgb(92, 78, 22) : Color.FromArgb(255, 243, 176); } }   // value just changed
        public static Color PausedText { get { return Dark ? Color.FromArgb(120, 124, 132) : Color.FromArgb(150, 150, 150); } }
        // 1.11: BlueNote colours (Pantone 298 C / 376 C / 485 C and black). On solid backgrounds the text is black;
        // for text on white, darker variants of the same hue are used, to stay readable.
        public static readonly Color BrandCyan = Color.FromArgb(0, 182, 237);    // #00b6ed
        public static readonly Color BrandGreen = Color.FromArgb(149, 193, 30);  // #95c11e
        public static readonly Color BrandRed = Color.FromArgb(227, 4, 19);      // #e30413
        public static readonly Color BrandBlack = Color.Black;                   // #000000
        public static readonly Color CyanText = Color.FromArgb(0, 123, 163);     // #007ba3, cyan readable on white
        public static readonly Color GreenText = Color.FromArgb(86, 119, 15);    // #56770f, green readable on white
        public static readonly Color CyanTint = Color.FromArgb(230, 247, 253);   // hover
        public static readonly Color Go = BrandGreen, GoHover = Color.FromArgb(134, 174, 27);
        public static readonly Color Blue = BrandCyan, BlueHover = Color.FromArgb(0, 163, 212);
        public static readonly Color StatusOk = BrandGreen, StatusErr = BrandRed, StatusOff = Color.FromArgb(170, 170, 170);

        // a text colour meant for a white background, readable on a dark one too (same hue, lighter)
        public static Color Fore(Color c)
        {
            if (!Dark || c.IsEmpty || c.A < 255) return c;
            double h, s, l; ToHsl(c, out h, out s, out l);
            if (l >= 0.6) return c;
            return FromHsl(h, Math.Min(s, 0.75), 0.92 - l * 0.45);
        }

        // a background meant for the light theme: light → dark (hue kept faintly); solid backgrounds stay
        public static Color Back(Color c)
        {
            if (!Dark || c.IsEmpty || c.A < 255) return c;
            if (c.ToArgb() == SystemColors.Control.ToArgb()) return Chrome;
            if (c.ToArgb() == SystemColors.Window.ToArgb() || c.ToArgb() == Color.White.ToArgb()) return Work;
            double h, s, l; ToHsl(c, out h, out s, out l);
            if (l < 0.72) return c;
            return FromHsl(h, Math.Min(s, 0.35), 0.11 + (1 - l) * 0.9);
        }

        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2; h = 0; s = 0;
            if (max - min < 1e-9) return;
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }

        static Color FromHsl(double h, double s, double l)
        {
            Func<double, double, double, double> f = (p, q, t) =>
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            };
            double r, g, b;
            if (s < 1e-9) r = g = b = l;
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
                r = f(p, q, h + 1.0 / 3); g = f(p, q, h); b = f(p, q, h - 1.0 / 3);
            }
            return Color.FromArgb((int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));
        }

        // ---------- applying to windows ----------
        // the original colours (those in code, for the light theme) are remembered at the first pass,
        // so the theme can be switched back and forth any number of times
        class Orig { public Color Back, Fore; public bool BackAmbient, ForeAmbient; }
        static readonly Dictionary<Control, Orig> orig = new Dictionary<Control, Orig>();
        // by column, not by style: DataGridViewCellStyle compares by value (colour, font…),
        // so after changing its colour it was no longer found in the dictionary and the dark colour became the “original”
        static readonly Dictionary<DataGridViewColumn, Color[]> origStyles = new Dictionary<DataGridViewColumn, Color[]>();
        static readonly Dictionary<Control, bool> skip = new Dictionary<Control, bool>();
        static readonly Dictionary<Button, Color> primary = new Dictionary<Button, Color>();

        // hand-drawn controls (navigation, large display): take their own colours
        public static void Skip(Control c) { skip[c] = true; }

        public static void Apply(Control root)
        {
            Remember(root);
            Paint(root);
        }

        static void Remember(Control c)
        {
            if (skip.ContainsKey(c)) return;
            if (!orig.ContainsKey(c))
            {
                var p = c.Parent;
                orig[c] = new Orig
                {
                    Back = c.BackColor, Fore = c.ForeColor,
                    BackAmbient = p != null && c.BackColor.ToArgb() == p.BackColor.ToArgb() && !(c is TextBoxBase || c is ComboBox || c is NumericUpDown || c is ListBox || c is ButtonBase || c is DataGridView),
                    ForeAmbient = p != null && c.ForeColor.ToArgb() == p.ForeColor.ToArgb()
                };
                c.Disposed += (s, e) => orig.Remove(c);
            }
            foreach (Control x in c.Controls) Remember(x);
        }

        static void Paint(Control c)
        {
            if (skip.ContainsKey(c)) { c.Invalidate(true); return; }
            Orig o;
            if (orig.TryGetValue(c, out o))
            {
                if (c is TextBoxBase || c is NumericUpDown || c is ListBox)
                {
                    c.BackColor = Dark ? Input : o.Back;
                    c.ForeColor = Dark ? Fore(o.Fore) : o.Fore;
                }
                else if (c is ComboBox)
                {
                    var cb = (ComboBox)c;
                    cb.BackColor = Dark ? Input : o.Back;
                    cb.ForeColor = Dark ? Text : o.Fore;
                    if (cb.DropDownStyle == ComboBoxStyle.DropDownList) cb.FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                }
                else if (c is Button) StyleButton((Button)c);
                else if (c is ToolStrip)
                {
                    var ts = (ToolStrip)c;
                    ts.Renderer = ToolStripManager.Renderer;   // bottom bar: the same colours as the menus
                    ts.BackColor = Chrome; ts.ForeColor = Text;
                }
                else
                {
                    if (!o.BackAmbient) c.BackColor = Dark ? Back(o.Back) : o.Back;
                    if (!o.ForeAmbient || c is Form) c.ForeColor = Dark ? (c is Form ? Text : Fore(o.Fore)) : o.Fore;
                }
                var dg = c as DataGridView;
                if (dg != null) StyleGrid(dg);
            }
            foreach (Control x in c.Controls) Paint(x);
            c.Invalidate();
        }

        // ---------- buttons ----------

        public static void MarkPrimary(Button b, Color fill)
        {
            primary[b] = fill;
            b.TextChanged += (s, e) => StyleButton(b);
            b.EnabledChanged += (s, e) => StyleButton(b);
            StyleButton(b);
        }

        // buttons that start / connect: solid; “Stop” / “Disconnect”: like the rest
        static bool IsGoText(string t)
        {
            t = (t ?? "").Replace("🔍", "").TrimStart('▶', '■', '●', '⟳', ' ');
            return t.StartsWith(Lang.T("Start")) || t.StartsWith(Lang.T("Connect")) || t.StartsWith(Lang.T("Find")) || t.StartsWith(Lang.T("Install"));
        }

        public static void StyleButton(Button b)
        {
            if (skip.ContainsKey(b)) return;
            if (b.FlatStyle == FlatStyle.System) return;
            Color fill;
            bool prim = primary.TryGetValue(b, out fill) && IsGoText(b.Text) && b.Enabled;
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            if (prim)
            {
                b.BackColor = fill;
                b.ForeColor = Color.Black;
                b.FlatAppearance.BorderColor = fill;
                b.FlatAppearance.MouseOverBackColor = fill == Go ? GoHover : BlueHover;
                b.FlatAppearance.MouseDownBackColor = b.FlatAppearance.MouseOverBackColor;
            }
            else
            {
                b.BackColor = ButtonBack;
                b.ForeColor = Text;
                b.FlatAppearance.BorderColor = ButtonLine;
                b.FlatAppearance.MouseOverBackColor = ButtonHover;
                b.FlatAppearance.MouseDownBackColor = ButtonHover;
            }
            Glyphs.Recolor(b, prim ? Color.Black : (Color?)null);
        }

        public static Color IconColorFor(Button b)
        {
            Color fill;
            if (primary.TryGetValue(b, out fill) && IsGoText(b.Text) && b.Enabled) return Color.Black;
            return Dark ? Color.FromArgb(205, 210, 218) : Color.FromArgb(30, 30, 30);
        }

        // ---------- tables ----------

        public static void StyleGrid(DataGridView g)
        {
            g.EnableHeadersVisualStyles = false;
            g.BackgroundColor = Work;
            g.GridColor = GridLine;
            g.BorderStyle = BorderStyle.FixedSingle;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            var d = g.DefaultCellStyle;
            d.BackColor = Work; d.ForeColor = Text; d.SelectionBackColor = SelBack; d.SelectionForeColor = SelText;
            var h = g.ColumnHeadersDefaultCellStyle;
            h.BackColor = HeaderBack; h.ForeColor = HeaderText; h.SelectionBackColor = HeaderBack; h.SelectionForeColor = HeaderText;
            h.Padding = new Padding(4, 0, 2, 0);
            var rh = g.RowHeadersDefaultCellStyle;
            rh.BackColor = Work; rh.ForeColor = Muted; rh.SelectionBackColor = SelBack; rh.SelectionForeColor = SelText;
            if (g.ColumnHeadersHeightSizeMode != DataGridViewColumnHeadersHeightSizeMode.AutoSize)
                g.ColumnHeadersHeight = Math.Max(g.ColumnHeadersHeight, TextRenderer.MeasureText("Ag", g.Font).Height + 10);
            foreach (DataGridViewColumn c in g.Columns)
            {
                var s = c.DefaultCellStyle;
                Color[] o;
                if (!origStyles.TryGetValue(c, out o)) { origStyles[c] = o = new[] { s.BackColor, s.ForeColor }; var cc = c; c.Disposed += (x, y) => origStyles.Remove(cc); }
                s.BackColor = Dark ? Back(o[0]) : o[0];
                s.ForeColor = Dark ? Fore(o[1]) : o[1];
            }
            g.Invalidate();
        }

        // ---------- scaling (Windows at 125 %, 150 % …) ----------
        // Fonts grow by themselves; the fixed sizes in code (width of a list, of a column) are multiplied here,
        // once per control. The column widths of Read / write already have their own computation.

        public static float Dpi = 1f;
        static readonly Dictionary<Control, bool> scaled = new Dictionary<Control, bool>();
        static readonly Dictionary<Control, bool> noScale = new Dictionary<Control, bool>();

        public static void NoScale(Control c) { noScale[c] = true; }
        public static int S(int px) { return (int)Math.Round(px * Dpi); }

        public static void ScaleTree(Control root)
        {
            if (Dpi < 1.01f) return;
            foreach (Control c in root.Controls) ScaleOne(c);
        }

        static void ScaleOne(Control c)
        {
            if (noScale.ContainsKey(c) || scaled.ContainsKey(c)) return;
            scaled[c] = true;
            c.Disposed += (s, e) => scaled.Remove(c);
            float k = Dpi;
            Func<int, int> m = v => (int)Math.Round(v * k);
            c.Margin = new Padding(m(c.Margin.Left), m(c.Margin.Top), m(c.Margin.Right), m(c.Margin.Bottom));
            if (!(c is ButtonBase))
                c.Padding = new Padding(m(c.Padding.Left), m(c.Padding.Top), m(c.Padding.Right), m(c.Padding.Bottom));
            if (!c.MinimumSize.IsEmpty) c.MinimumSize = new Size(m(c.MinimumSize.Width), m(c.MinimumSize.Height));
            if (!c.MaximumSize.IsEmpty) c.MaximumSize = new Size(m(c.MaximumSize.Width), m(c.MaximumSize.Height));
            bool widthOnly = (c is TextBoxBase && !((TextBoxBase)c).Multiline) || c is ComboBox || c is NumericUpDown || c is DateTimePicker;
            bool autoSized = c.AutoSize && !widthOnly;
            if (c.Dock != DockStyle.Fill && !autoSized)
            {
                if (widthOnly) { if (c.Dock == DockStyle.None) c.Width = m(c.Width); }
                else if (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom) c.Height = m(c.Height);
                else if (c.Dock == DockStyle.Left || c.Dock == DockStyle.Right) c.Width = m(c.Width);
                else c.Size = new Size(m(c.Width), m(c.Height));
            }
            var cb = c as ComboBox; if (cb != null) cb.DropDownWidth = m(cb.DropDownWidth);
            var tl = c as TableLayoutPanel;
            if (tl != null)
            {
                foreach (ColumnStyle s in tl.ColumnStyles) if (s.SizeType == SizeType.Absolute) s.Width = s.Width * k;
                foreach (RowStyle s in tl.RowStyles) if (s.SizeType == SizeType.Absolute) s.Height = s.Height * k;
            }
            var sc = c as SplitContainer;
            if (sc != null) try { sc.SplitterDistance = m(sc.SplitterDistance); } catch { }
            var dg = c as DataGridView;
            if (dg != null && !noScale.ContainsKey(dg))
            {
                foreach (DataGridViewColumn col in dg.Columns)
                {
                    col.MinimumWidth = Math.Max(2, m(col.MinimumWidth));
                    if (col.AutoSizeMode == DataGridViewAutoSizeColumnMode.None || col.AutoSizeMode == DataGridViewAutoSizeColumnMode.NotSet) col.Width = m(col.Width);
                }
                if (dg.RowHeadersVisible) dg.RowHeadersWidth = m(dg.RowHeadersWidth);
                dg.RowTemplate.Height = Math.Max(m(dg.RowTemplate.Height), TextRenderer.MeasureText("Ag", dg.DefaultCellStyle.Font ?? dg.Font).Height + 6);
            }
            foreach (Control x in c.Controls) ScaleOne(x);
        }

        // ---------- the setting in setari.txt, read before the first window ----------

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static void EarlyInit(string settingsFile)
        {
            bool dpiOff = false;
            try
            {
                if (System.IO.File.Exists(settingsFile))
                    foreach (var line in System.IO.File.ReadAllLines(settingsFile))
                    {
                        if (line == "ui.dpi=0") dpiOff = true;
                    }
            }
            catch { }
            DpiAwareOff = dpiOff;
            if (!dpiOff && Type.GetType("Mono.Runtime") == null) try { SetProcessDPIAware(); } catch { }
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) Dpi = Math.Max(1f, g.DpiX / 96f); } catch { Dpi = 1f; }
            float forced;   // only for tests: scaling without a 150 % screen
            if (float.TryParse(Environment.GetEnvironmentVariable("BMS_DPI") ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out forced) && forced >= 1 && forced <= 3) Dpi = forced;
        }

        public static bool DpiAwareOff;
    }

    // All windows of the application: they get the theme and scaling when opened
    public class AppForm : Form
    {
        public bool OwnTheme;   // the window draws its own colours (the large display)
        public bool KeepSize;   // the size comes from the settings (separate windows): not multiplied by the scaling

        protected override void OnLoad(EventArgs e)
        {
            Theme.ScaleTree(this);
            if (Theme.Dpi > 1.01f && !(this is MainForm) && !KeepSize)
            {
                if (!MinimumSize.IsEmpty) MinimumSize = new Size(Theme.S(MinimumSize.Width), Theme.S(MinimumSize.Height));
                if (!AutoSize && FormBorderStyle != FormBorderStyle.None) ClientSize = new Size(Theme.S(ClientSize.Width), Theme.S(ClientSize.Height));
            }
            if (!OwnTheme) Theme.Apply(this);
            base.OnLoad(e);
        }
    }
}
