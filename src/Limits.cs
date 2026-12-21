using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ModbusScanner
{
    // F2 (1.13): pragurile unui rând – domeniul în care valoarea e normală. NaN = fără limită pe partea aceea.
    // Se scriu „210…240”, „210-240”, „210;240”, „min 210” / „>210”, „max 50” / „<50”; gol = fără praguri.
    static class Limits
    {
        const string Num = @"[-+]?\d+(?:[.,]\d+)?";
        static readonly Regex Two = new Regex("^(" + Num + @")\s*(?:…|\.\.+|;|÷|–|-|la)\s*(" + Num + ")$", RegexOptions.IgnoreCase);
        static readonly Regex One = new Regex(@"^(min|max|>=|<=|≥|≤|>|<)\s*(" + Num + ")$", RegexOptions.IgnoreCase);
        public const string Help = "Praguri: domeniul normal, ex. 210…240, „min 210” sau „max 50”. Gol = fără praguri.";

        public static bool TryParse(string s, out double lo, out double hi)
        {
            lo = hi = double.NaN;
            s = (s ?? "").Trim();
            if (s.Length == 0 || s == "—") return true;
            var m = Two.Match(s);
            if (m.Success)
            {
                if (!Codec.TryParseNumber(m.Groups[1].Value, out lo) || !Codec.TryParseNumber(m.Groups[2].Value, out hi)) return false;
                if (lo <= hi) return true;
                lo = hi = double.NaN; return false;
            }
            m = One.Match(s);
            if (!m.Success) return false;
            double v;
            if (!Codec.TryParseNumber(m.Groups[2].Value, out v)) return false;
            var op = m.Groups[1].Value.ToLowerInvariant();
            if (op == "min" || op[0] == '>' || op == "≥") lo = v; else hi = v;
            return true;
        }

        public static bool Has(Tag t) { return !double.IsNaN(t.LimLo) || !double.IsNaN(t.LimHi); }

        public static string Show(double lo, double hi)
        {
            if (double.IsNaN(lo) && double.IsNaN(hi)) return "";
            if (double.IsNaN(hi)) return "min " + Codec.Fmt(lo);
            if (double.IsNaN(lo)) return "max " + Codec.Fmt(hi);
            return Codec.Fmt(lo) + "…" + Codec.Fmt(hi);
        }

        public static string Show(Tag t) { return Show(t.LimLo, t.LimHi); }

        // −1 = sub limită, 1 = peste, 0 = normal sau fără valoare bună
        public static int State(Tag t)
        {
            if (!t.HasValue || t.Error || t.Paused || double.IsNaN(t.Value)) return 0;
            if (!double.IsNaN(t.LimLo) && t.Value < t.LimLo) return -1;
            if (!double.IsNaN(t.LimHi) && t.Value > t.LimHi) return 1;
            return 0;
        }

        public static string StateText(Tag t)
        {
            int s = State(t);
            return s == 0 ? "" : s < 0 ? "sub " + Codec.Fmt(t.LimLo) : "peste " + Codec.Fmt(t.LimHi);
        }

        // revenirea se anunță abia când valoarea a intrat cu 0,5 % în domeniu, ca o valoare care tremură pe prag să nu umple istoricul
        public static bool ClearlyInside(Tag t)
        {
            if (State(t) != 0) return false;
            double span = !double.IsNaN(t.LimLo) && !double.IsNaN(t.LimHi) ? t.LimHi - t.LimLo : Math.Abs(double.IsNaN(t.LimLo) ? t.LimHi : t.LimLo);
            double band = AreaInfo.IsBit(t.Area) ? 0 : span * 0.005;
            return (double.IsNaN(t.LimLo) || t.Value >= t.LimLo + band) && (double.IsNaN(t.LimHi) || t.Value <= t.LimHi - band);
        }
    }
}
