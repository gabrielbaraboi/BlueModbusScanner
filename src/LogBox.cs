using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // S3 (1.18): jurnal de cadre colorat – TX cyan, RX verde, erori roșii, decodarea gri. Rândurile se pun în bloc, ca text RTF:
    // o singură operație la fiecare reîmprospătare, oricâte cadre au venit.
    class LogBox : RichTextBox
    {
        public enum Kind { Plain, Tx, Rx, Error, Detail, DetailError }

        public LogBox()
        {
            ReadOnly = true; WordWrap = false; ScrollBars = RichTextBoxScrollBars.Both; DetectUrls = false; HideSelection = false;
            Font = new Font("Consolas", 9.5f); BackColor = Color.FromArgb(250, 250, 252); MaxLength = int.MaxValue; BorderStyle = BorderStyle.FixedSingle;
        }

        static readonly Color[] Colors = { Color.Black, Theme.CyanText, Theme.GreenText, Theme.BrandRed, Color.FromArgb(105, 105, 105), Color.FromArgb(196, 98, 0), Color.FromArgb(150, 150, 150) };
        const int TimeColor = 7;   // ultimul din listă (indicii RTF pornesc de la 1)

        internal static Kind KindOf(string line)
        {
            if (line.StartsWith("   ") && line.TrimStart().StartsWith("↳")) return line.IndexOf("EXCEPȚIE", StringComparison.Ordinal) >= 0 ? Kind.DetailError : Kind.Detail;
            if (line.Length > 18 && line[2] == ':')
            {
                if (line.IndexOf("← ", StringComparison.Ordinal) > 0) return Kind.Error;
                if (string.CompareOrdinal(line, 14, "TX", 0, 2) == 0) return Kind.Tx;
                if (string.CompareOrdinal(line, 14, "RX", 0, 2) == 0) return Kind.Rx;
            }
            return Kind.Plain;
        }

        static void Esc(StringBuilder sb, string s)
        {
            foreach (char c in s)
            {
                if (c == '\\' || c == '{' || c == '}') sb.Append('\\').Append(c);
                else if (c == '\t') sb.Append("\\tab ");
                else if (c < 128) sb.Append(c);
                else sb.Append("\\u").Append((int)(short)c).Append('?');
            }
        }

        internal static string Rtf(string text, float size)
        {
            var sb = new StringBuilder("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fmodern Consolas;}}{\\colortbl;");
            foreach (var c in Colors) sb.Append("\\red").Append(c.R).Append("\\green").Append(c.G).Append("\\blue").Append(c.B).Append(';');
            sb.Append("}\\f0\\fs").Append((int)Math.Round(size * 2)).Append(' ');
            foreach (var raw in text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
            {
                var k = KindOf(raw); int body = 0;
                if (k == Kind.Tx || k == Kind.Rx || k == Kind.Error) { sb.Append("\\cf").Append(TimeColor).Append(' '); Esc(sb, raw.Substring(0, 14)); body = 14; }
                sb.Append("\\cf").Append((int)k + 1).Append(' '); Esc(sb, raw.Substring(body)); sb.Append("\\par\n");
            }
            return sb.Append('}').ToString();
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        static readonly bool Win = Type.GetType("Mono.Runtime") == null;
        void Redraw(bool on) { if (Win && IsHandleCreated) SendMessage(Handle, 0x000B, new IntPtr(on ? 1 : 0), IntPtr.Zero); if (on) Invalidate(); }

        // adaugă rânduri la sfârșit; peste max caractere, le scoate pe cele mai vechi
        public void AppendLog(string text, int max, int keep)
        {
            if (text.Length == 0) return;
            Redraw(false);
            try
            {
                ReadOnly = false;   // cât e blocat, textul vechi nu se poate scoate
                if (TextLength > max)
                {
                    int cut = Text.IndexOf('\n', TextLength - keep);
                    if (cut > 0) { Select(0, cut + 1); SelectedText = ""; }
                }
                Select(TextLength, 0);
                if (Win) SelectedRtf = Rtf(text, Font.Size); else AppendText(text);   // Mono (doar la teste) nu citește bine RTF-ul
            }
            finally { ReadOnly = true; Redraw(true); }
            Select(TextLength, 0); ScrollToCaret();
        }

        public string AllText { get { return Text.Replace("\r\n", "\n").Replace("\n", "\r\n"); } }
    }
}
