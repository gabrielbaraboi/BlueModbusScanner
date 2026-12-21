using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B10: un set mic de pictograme din fontul Windows (Segoe Fluent Icons pe Windows 11, Segoe MDL2 Assets pe 10),
    // aceleași pentru aceleași acțiuni în toate taburile și meniurile. Textul butonului rămâne.
    // Pe un Windows fără aceste fonturi (sau în alt sistem) nu se schimbă nimic: rămân simbolurile din text (▶ ✎ ⟳…).
    static class Glyphs
    {
        static Font iconFont;
        static bool tried;
        static string forceFont;
        public static string ForceFont { get { return forceFont; } set { forceFont = value; tried = false; iconFont = null; } }   // doar pentru teste

        // acțiune → glif; regula se aplică după textul butonului / meniului, fără simbolurile de la început
        static readonly KeyValuePair<string, char>[] Rules =
        {
            R("Pornește", '\uE768'), R("Reia", '\uE768'), R("Oprește", '\uE71A'), R("Stop", '\uE71A'),
            R("O dată", '\uE72C'), R("Citește acum", '\uE72C'), R("Recitește", '\uE72C'), R("⟳", '\uE72C'),
            R("Adaugă", '\uE710'), R("Duplică", '\uE8C8'),
            R("Șterge", '\uE74D'), R("Golește", '\uE894'), R("✕", '\uE894'),
            R("Scriere", '\uE70F'), R("Scrie", '\uE70F'), R("Comută", '\uE8AB'),
            R("Deschide", '\uE8E5'), R("Din șablon", '\uE8E5'), R("Alege fișierul", '\uE8E5'),
            R("Salvează", '\uE74E'), R("Import / Export", '\uE8A5'), R("Exportă", '\uE8A5'), R("Export", '\uE8A5'), R("Importă", '\uE8A5'),
            R("Copiază", '\uE8C8'), R("Lipește", '\uE77F'),
            R("Caută", '\uE721'), R("Despre", '\uE946'), R("Citire ▾", '\uE713'),
            R("Rânduri", '\uE8FD'), R("Afișaj mare", '\uE7F4'), R("Coloane", '\uE8FD'),
            R("Folosește și conectează", '\uE71B'), R("Conectează", '\uE71B'), R("Deconectează", '\uE71B'),
            R("Din conexiunea principală", '\uE896'), R("Parser", '\uE72A'), R("Terminal", '\uE72A'),
            R("Anulează", '\uE7A7'), R("Pune pe pauză", '\uE769'), R("Refă", '\uE7A6'), R("Jurnalul", '\uE81C'), R("Istoric", '\uE81C'),
        };

        static KeyValuePair<string, char> R(string k, char g) { return new KeyValuePair<string, char>(k, g); }

        // simbolurile vechi din text, înlocuite de pictogramă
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
            if (glyph == '\uE71A')   // 1.18: Oprește = pătrat plin roșu; cel gol din font părea o bifă nebifată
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

        // toate butoanele din fereastră (și cele create mai târziu prin ApplyTo)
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
            if (b.Text.Length == 0 && b.Image != null) return;   // buton doar cu pictogramă, deja pus
            char g = Find(b.Text);
            if (g == '\0') { if (b.Image != null && b.ImageAlign == ContentAlignment.MiddleLeft) b.Image = null; return; }
            int px = Math.Max(14, (int)Math.Round(b.Font.Height * 1.05));
            b.Image = Make(g, px, Theme.IconColorFor(b));
            var stripped = Strip(b.Text).Trim();
            if (stripped == "✕") stripped = "";   // doar pictograma, altfel apăreau două ✕ suprapuse
            if (stripped != b.Text) b.Text = stripped;
            if (b.Text.Length == 0) { b.ImageAlign = ContentAlignment.MiddleCenter; return; }
            b.ImageAlign = ContentAlignment.MiddleLeft;
            b.TextImageRelation = TextImageRelation.ImageBeforeText;
            b.Padding = new Padding(4, 0, 4, 0);
        }

        // tema s-a schimbat sau butonul a devenit plin (alb pe verde): pictograma în culoarea potrivită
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

        // meniuri: aceeași pictogramă pentru aceeași acțiune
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
