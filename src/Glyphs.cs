using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B10: a small set of icons from the Windows font (Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on 10),
    // the same for the same actions in all tabs and menus. The button text stays.
    // On a Windows without these fonts (or another system) nothing changes: the symbols in the text stay (▶ ✎ ⟳…).
    static class Glyphs
    {
        static Font iconFont;
        static bool tried;
        static string forceFont;
        public static string ForceFont { get { return forceFont; } set { forceFont = value; tried = false; iconFont = null; } }   // only for tests

        // action → glyph; the rule applies to the button / menu text, without the leading symbols
        static readonly KeyValuePair<string, char>[] Rules =
        {
            R(Lang.T("Start"), '\uE768'), R(Lang.T("Resume"), '\uE768'), R(Lang.T("Stop"), '\uE71A'), R("Stop", '\uE71A'),
            R(Lang.T("Once"), '\uE72C'), R(Lang.T("Read the"), '\uE72C'), R(Lang.T("Reread"), '\uE72C'), R("⟳", '\uE72C'),
            R(Lang.T("Add"), '\uE710'), R(Lang.T("Duplicate"), '\uE8C8'),
            R(Lang.T("Delete"), '\uE74D'), R(Lang.T("Clear"), '\uE894'), R("✕", '\uE894'),
            R(Lang.T("Write"), '\uE70F'), R(Lang.T("Write##2"), '\uE70F'), R(Lang.T("Toggle"), '\uE8AB'),
            R(Lang.T("Open"), '\uE8E5'), R(Lang.T("From template"), '\uE8E5'), R(Lang.T("Choose file"), '\uE8E5'),
            R(Lang.T("Device library"), '\uE8F1'), R(Lang.T("Save"), '\uE74E'), R("Import / Export", '\uE8A5'), R(Lang.T("Export"), '\uE8A5'), R("Export", '\uE8A5'), R(Lang.T("Import"), '\uE8A5'),
            R(Lang.T("Copy"), '\uE8C8'), R(Lang.T("Paste"), '\uE77F'),
            R(Lang.T("Find"), '\uE721'), R(Lang.T("About"), '\uE946'), R(Lang.T("Reading ▾"), '\uE713'),
            R(Lang.T("Rows"), '\uE8FD'), R(Lang.T("Large display"), '\uE7F4'), R(Lang.T("Columns"), '\uE8FD'),
            R(Lang.T("Use and connect"), '\uE71B'), R(Lang.T("Connect"), '\uE71B'), R(Lang.T("Disconnect"), '\uE71B'),
            R(Lang.T("From the main connection"), '\uE896'), R("Parser", '\uE72A'), R("Terminal", '\uE72A'),
            R(Lang.T("Undo"), '\uE7A7'), R(Lang.T("Pause##2"), '\uE769'), R(Lang.T("Redo"), '\uE7A6'), R(Lang.T("Write log"), '\uE81C'), R(Lang.T("History"), '\uE81C'),
        };

        static KeyValuePair<string, char> R(string k, char g) { return new KeyValuePair<string, char>(k, g); }

        // old symbols in the text, replaced by the icon
        const string Lead = "▶■●✎⟳⚙ⓘ+↓→ ";

        public static Font IconFont
        {
            get
            {
                if (tried) return iconFont;
                tried = true;
                try
                {
                    using (var ifc = new InstalledFontCollection())
                        foreach (var want in ForceFont != null ? new[] { ForceFont } : new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                            foreach (var fam in ifc.Families)
                                if (string.Equals(fam.Name, want, StringComparison.OrdinalIgnoreCase)) { iconFont = new Font(fam, 10f, GraphicsUnit.Point); return iconFont; }
                }
                catch { }
                return null;
            }
        }

        public static bool Available { get { return IconFont != null; } }

        static string Strip(string text)
        {
            var t = text ?? "";
            if (t.StartsWith("🔍")) t = t.Substring(2);
            return t.TrimStart(Lead.ToCharArray());
        }

        public static char Find(string text)
        {
            var t = Strip(text);
            if (t.Length == 0) t = (text ?? "").Trim();
            foreach (var r in Rules) if (t.StartsWith(r.Key, StringComparison.Ordinal)) return r.Value;
            return '\0';
        }

        public static Image Make(char glyph, int px, Color color)
        {
            var f = IconFont;
            if (f == null || glyph == '\0') return null;
            var bmp = new Bitmap(px, px);
            if (glyph == '\uE71A')   // 1.18: Stop = solid red square; the hollow one in the font looked like an unchecked box
            {
                using (var g = Graphics.FromImage(bmp)) using (var b = new SolidBrush(Theme.BrandRed)) { int d = Math.Max(8, (int)(px * 0.6)); g.FillRectangle(b, (px - d) / 2, (px - d) / 2, d, d); }
                return bmp;
            }
            using (var g = Graphics.FromImage(bmp))
            using (var font = new Font(f.FontFamily, px * 0.72f, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(color))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(glyph.ToString(), font, br, new RectangleF(0, 0, px, px), sf);
            }
            return bmp;
        }

        // all buttons in the window (and those created later, through ApplyTo)
        public static void ApplyAll(Control root)
        {
            if (!Available) return;
            foreach (Control c in root.Controls)
            {
                var b = c as Button;
                if (b != null) ApplyTo(b);
                if (c.HasChildren) ApplyAll(c);
            }
        }

        static readonly Dictionary<Button, bool> done = new Dictionary<Button, bool>();

        public static void ApplyTo(Button b)
        {
            if (!Available || done.ContainsKey(b)) return;
            done[b] = true;
            Set(b);
            bool busy = false;
            b.TextChanged += (s, e) => { if (busy) return; busy = true; try { Set(b); } finally { busy = false; } };
        }

        static void Set(Button b)
        {
            if (b.Text.Length == 0 && b.Image != null) return;   // icon-only button, already set
            char g = Find(b.Text);
            if (g == '\0') { if (b.Image != null && b.ImageAlign == ContentAlignment.MiddleLeft) b.Image = null; return; }
            int px = Math.Max(14, (int)Math.Round(b.Font.Height * 1.05));
            b.Image = Make(g, px, Theme.IconColorFor(b));
            var stripped = Strip(b.Text).Trim();
            if (stripped == "✕") stripped = "";   // only the icon, otherwise two overlapping ✕ appeared
            if (stripped != b.Text) b.Text = stripped;
            if (b.Text.Length == 0) { b.ImageAlign = ContentAlignment.MiddleCenter; return; }
            b.ImageAlign = ContentAlignment.MiddleLeft;
            b.TextImageRelation = TextImageRelation.ImageBeforeText;
            b.Padding = new Padding(4, 0, 4, 0);
        }

        // the theme changed or the button became solid (white on green): the icon in the right colour
        public static void Recolor(Button b, Color? unused)
        {
            if (!Available || !done.ContainsKey(b)) return;
            char g = Find(b.Text);
            if (g == '\0') return;
            int px = Math.Max(14, (int)Math.Round(b.Font.Height * 1.05));
            b.Image = Make(g, px, Theme.IconColorFor(b));
        }

        public static void RefreshAll()
        {
            foreach (var b in new List<Button>(done.Keys)) if (!b.IsDisposed) Recolor(b, null);
        }

        // menus: the same icon for the same action
        public static void ApplyTo(ToolStripItemCollection items)
        {
            if (!Available) return;
            foreach (ToolStripItem it in items)
            {
                var mi = it as ToolStripMenuItem;
                if (mi == null) continue;
                if (mi.Image == null)
                {
                    char g = Find(mi.Text);
                    if (g != '\0') mi.Image = Make(g, 16, Color.FromArgb(30, 30, 30));
                }
            }
        }
    }
}
