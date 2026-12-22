using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ModbusScanner
{
    // F2 (1.13): limits of a row – the range in which the value is normal. NaN = no limit on that side.
    // Written as “210…240”, “210-240”, “210;240”, “min 210” / “>210”, “max 50” / “<50”; empty = no limits.
    static class Limits
    {
        const string Num = @"[-+]?\d+(?:[.,]\d+)?";
        static readonly Regex Two = new Regex("^(" + Num + @")\s*(?:…|\.\.+|;|÷|–|-|la)\s*(" + Num + ")$", RegexOptions.IgnoreCase);
        static readonly Regex One = new Regex(@"^(min|max|>=|<=|≥|≤|>|<)\s*(" + Num + ")$", RegexOptions.IgnoreCase);
        public static readonly string Help = Lang.T("Limits: the normal range, e.g. 210…240, “min 210” or “max 50”. Empty = no limits.");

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

        // −1 = below, 1 = above, 0 = normal or no good value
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
            return s == 0 ? "" : s < 0 ? Lang.T("below ") + Codec.Fmt(t.LimLo) : Lang.T("above ") + Codec.Fmt(t.LimHi);
        }

        // the return is announced only when the value is 0.5 % inside the range, so a value trembling at the limit does not fill the history
        public static bool ClearlyInside(Tag t)
        {
            if (State(t) != 0) return false;
            double span = !double.IsNaN(t.LimLo) && !double.IsNaN(t.LimHi) ? t.LimHi - t.LimLo : Math.Abs(double.IsNaN(t.LimLo) ? t.LimHi : t.LimLo);
            double band = AreaInfo.IsBit(t.Area) ? 0 : span * 0.005;
            return (double.IsNaN(t.LimLo) || t.Value >= t.LimLo + band) && (double.IsNaN(t.LimHi) || t.Value <= t.LimHi - band);
        }
    }
}
