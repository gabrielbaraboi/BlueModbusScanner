using System;
using System.Globalization;

namespace ModbusScanner
{
    // B7: scaling of a row. Two kinds, written in the same “Scale” column:
    //   factor:  “0.1”, “/10”, “x10”           → value = raw × factor
    //   range:   “0…27648 → 0…10” (or “0..27648->0..10”, “4000;20000;0;100”)
    //            → value = valMin + (raw − rawMin) × (valMax − valMin) / (rawMax − rawMin)
    // The range is kept as factor + offset, so reading, writing, chart and logging use it the same way.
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

        // “0;27648;0;10” → factor + offset on the row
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

        // what the Scale column shows
        public static string Show(Tag t)
        {
            double a, b, c, d;
            if (t.Range.Length > 0 && TryParseRange(t.Range, out a, out b, out c, out d))
                return Codec.Fmt(a) + "…" + Codec.Fmt(b) + " → " + Codec.Fmt(c) + "…" + Codec.Fmt(d);
            return t.Scale.ToString("R", ci) + (t.Offset != 0 ? (t.Offset > 0 ? " +" : " ") + Codec.Fmt(t.Offset) : "");
        }

        // text for the export notes: “brut 0…27648 = 0…10” or “×0.1”
        public static string Describe(Tag t)
        {
            double a, b, c, d;
            if (t.Range.Length > 0 && TryParseRange(t.Range, out a, out b, out c, out d))
                return Lang.T("Range: raw ") + Codec.Fmt(a) + "…" + Codec.Fmt(b) + " = " + Codec.Fmt(c) + "…" + Codec.Fmt(d);
            return null;
        }

        // value to write → registers to send. With a range, the raw value is rounded to the nearest integer.
        public static ushort[] Encode(DataType type, WordOrder order, double factor, double offset, bool range, string text, out string error)
        {
            if (offset == 0 && !range) return Codec.Encode(type, order, factor, text, out error);
            error = null;
            double v;
            if (!Codec.TryParseNumber((text ?? "").Trim().Replace(" ", ""), out v)) { error = Lang.T("Invalid value"); return null; }
            double raw = (v - offset) / (factor == 0 ? 1 : factor);
            bool integer = type != DataType.Float32 && type != DataType.Float64;
            if (integer) raw = Math.Round(raw);
            return Codec.Encode(type, order, 1, raw.ToString("R", ci), out error);
        }

        public static ushort[] Encode(Tag t, string text, out string error)
        {
            return Encode(t.Type, t.Order, t.Scale, t.Offset, t.Range.Length > 0, text, out error);
        }

        // a “Scale” field (table, Write window): factor or range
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

        public static readonly string Help = Lang.T("Scale: a number (0.1, /10) or a range: raw → value, e.g. 0…27648 → 0…10 (or 4000;20000;0;100).");
    }
}
