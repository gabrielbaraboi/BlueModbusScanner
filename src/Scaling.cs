using System;
using System.Globalization;

namespace ModbusScanner
{
    // B7: scalarea unui rând. Două feluri, scrise în aceeași coloană „Scală”:
    //   factor:  „0.1”, „/10”, „x10”           → valoare = brut × factor
    //   domeniu: „0…27648 → 0…10” (sau „0..27648->0..10”, „4000;20000;0;100”)
    //            → valoare = valMin + (brut − brutMin) × (valMax − valMin) / (brutMax − brutMin)
    // Domeniul se ține ca factor + offset, deci citirea, scrierea, graficul și logarea îl folosesc la fel.
    static class Scaling
    {
        static readonly CultureInfo ci = CultureInfo.InvariantCulture;

        public static bool TryParseRange(string s, out double rawMin, out double rawMax, out double engMin, out double engMax)
        {
            rawMin = rawMax = engMin = engMax = 0;
            s = (s ?? "").Trim();
            if (s.Length == 0) return false;
            string[] p;
            if (s.IndexOf(';') >= 0) p = s.Split(';');
            else
            {
                var t = s.Replace("→", ">").Replace("->", ">").Replace("=>", ">").Replace("…", "~").Replace("..", "~").Replace("÷", "~");
                var halves = t.Split('>');
                if (halves.Length != 2) return false;
                var a = halves[0].Split('~'); var b = halves[1].Split('~');
                if (a.Length != 2 || b.Length != 2) return false;
                p = new[] { a[0], a[1], b[0], b[1] };
            }
            if (p.Length != 4) return false;
            if (!Codec.TryParseNumber(p[0].Trim(), out rawMin) || !Codec.TryParseNumber(p[1].Trim(), out rawMax)
                || !Codec.TryParseNumber(p[2].Trim(), out engMin) || !Codec.TryParseNumber(p[3].Trim(), out engMax)) return false;
            return rawMax != rawMin && engMax != engMin;
        }

        public static string Canonical(double a, double b, double c, double d)
        {
            return a.ToString("R", ci) + ";" + b.ToString("R", ci) + ";" + c.ToString("R", ci) + ";" + d.ToString("R", ci);
        }

        // „0;27648;0;10” → factor + offset pe rând
        public static bool ApplyRange(Tag t, string range)
        {
            double a, b, c, d;
            if (!TryParseRange(range, out a, out b, out c, out d)) return false;
            t.Scale = (d - c) / (b - a);
            t.Offset = c - a * t.Scale;
            t.Range = Canonical(a, b, c, d);
            return true;
        }

        public static void ClearRange(Tag t) { t.Offset = 0; t.Range = ""; }

        // ce arată coloana Scală
        public static string Show(Tag t)
        {
            double a, b, c, d;
            if (t.Range.Length > 0 && TryParseRange(t.Range, out a, out b, out c, out d))
                return Codec.Fmt(a) + "…" + Codec.Fmt(b) + " → " + Codec.Fmt(c) + "…" + Codec.Fmt(d);
            return t.Scale.ToString("R", ci) + (t.Offset != 0 ? (t.Offset > 0 ? " +" : " ") + Codec.Fmt(t.Offset) : "");
        }

        // textul pentru Observații la export: „brut 0…27648 = 0…10” sau „×0.1”
        public static string Describe(Tag t)
        {
            double a, b, c, d;
            if (t.Range.Length > 0 && TryParseRange(t.Range, out a, out b, out c, out d))
                return "Domeniu: brut " + Codec.Fmt(a) + "…" + Codec.Fmt(b) + " = " + Codec.Fmt(c) + "…" + Codec.Fmt(d);
            return null;
        }

        // valoarea de scris → registrele de trimis. Cu domeniu, brutul se rotunjește la cel mai apropiat întreg.
        public static ushort[] Encode(DataType type, WordOrder order, double factor, double offset, bool range, string text, out string error)
        {
            if (offset == 0 && !range) return Codec.Encode(type, order, factor, text, out error);
            error = null;
            double v;
            if (!Codec.TryParseNumber((text ?? "").Trim().Replace(" ", ""), out v)) { error = "Valoare invalidă"; return null; }
            double raw = (v - offset) / (factor == 0 ? 1 : factor);
            bool integer = type != DataType.Float32 && type != DataType.Float64;
            if (integer) raw = Math.Round(raw);
            return Codec.Encode(type, order, 1, raw.ToString("R", ci), out error);
        }

        public static ushort[] Encode(Tag t, string text, out string error)
        {
            return Encode(t.Type, t.Order, t.Scale, t.Offset, t.Range.Length > 0, text, out error);
        }

        // un câmp „Scală” (tabel, fereastra Scriere): factor sau domeniu
        public static bool TryParse(string s, out double factor, out double offset, out string range)
        {
            offset = 0; range = "";
            if (MainForm.TryParseScale(s, out factor)) return true;
            double a, b, c, d;
            if (!TryParseRange(s, out a, out b, out c, out d)) return false;
            factor = (d - c) / (b - a);
            offset = c - a * factor;
            range = Canonical(a, b, c, d);
            return true;
        }

        public const string Help = "Scală: un număr (0.1, /10) sau un domeniu: brut → valoare, ex. 0…27648 → 0…10 (sau 4000;20000;0;100).";
    }
}
