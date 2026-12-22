using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ModbusScanner
{
    // PLC addresses (Xinje, Delta, Kinco) → Modbus addresses. The same tables as in the “Xinje Modbus” application.
    public enum PlcMode
    {
        Decimal,   // HD100
        Octal,     // X17 (X/Y on Xinje, Delta)
        ByteBit,   // M10.3 (Kinco)
        WordEven   // VW100 (Kinco, byte address, step 2)
    }

    public class PlcArea
    {
        public string Prefix;
        public Area Kind;
        public int Start, End;   // for ByteBit: linear bit index (byte*8+bit)
        public int Base;
        public PlcMode Mode;
        public string Note;
        public string WordPrefix;   // VD100 → the next words are called VW102

        public PlcArea(string p, Area k, int s, int e, int b, PlcMode mode = PlcMode.Decimal, string note = null)
        {
            Prefix = p; Kind = k; Start = s; End = e; Base = b; Mode = mode; Note = note; WordPrefix = p;
        }

        public bool IsWord { get { return !AreaInfo.IsBit(Kind); } }
        public int Count { get { return Offset(End) + 1; } }
        public int LastAddr { get { return Base + Count - 1; } }

        public int Offset(int num)
        {
            switch (Mode)
            {
                case PlcMode.Octal: return OctToInt(num) - OctToInt(Start);
                case PlcMode.WordEven: return (num - Start) / 2;
                default: return num - Start;
            }
        }

        public int NumberFromOffset(int off)
        {
            switch (Mode)
            {
                case PlcMode.Octal: return IntToOctDigits(OctToInt(Start) + off);
                case PlcMode.WordEven: return Start + 2 * off;
                default: return Start + off;
            }
        }

        public string Label(int num)
        {
            if (Mode == PlcMode.ByteBit)
                return Prefix + (num / 8).ToString(CultureInfo.InvariantCulture) + "." + (num % 8).ToString(CultureInfo.InvariantCulture);
            return Prefix + num.ToString(CultureInfo.InvariantCulture);
        }

        public string RangeText { get { return Label(Start) + " – " + Label(End); } }

        static int OctToInt(int octDigits) { return Convert.ToInt32(octDigits.ToString(CultureInfo.InvariantCulture), 8); }
        static int IntToOctDigits(int v) { return int.Parse(Convert.ToString(v, 8), CultureInfo.InvariantCulture); }
    }

    public class PlcModel
    {
        public string Name, Short;
        public WordOrder DefaultOrder;
        public string Example;
        public List<PlcArea> Areas = new List<PlcArea>();
        public override string ToString() { return Name; }
    }

    public static class Plc
    {
        public static readonly List<PlcModel> Models = Build();

        public static PlcModel Get(int index) { return index >= 0 && index < Models.Count ? Models[index] : null; }

        static readonly Regex Rx = new Regex(@"^\s*([A-Za-z]+)\s*(\d+)(?:\.(\d+))?\s*$");

        // “HD0” → 4x HR 41088. prefer = the area you want when the same name exists as bit and as register (Delta T5, C10).
        public static bool TryParse(PlcModel m, string input, Area? prefer, out Area area, out int address, out string error)
        {
            area = Area.HoldingRegister; address = 0; error = null;
            if (m == null) { error = Lang.T("Choose the PLC model."); return false; }
            var text = (input ?? "").Trim();
            if (text.Length == 0) { error = ""; return false; }
            var mt = Rx.Match(text);
            if (!mt.Success) { error = Lang.T("Invalid format. Examples for ") + m.Short + ": " + m.Example + "."; return false; }
            string prefix = mt.Groups[1].Value.ToUpperInvariant();
            string digits = mt.Groups[2].Value;
            bool hasBit = mt.Groups[3].Success;
            int num, bit = -1;
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out num)) { error = Lang.T("The number is too large."); return false; }
            if (hasBit && !int.TryParse(mt.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out bit)) { error = Lang.T("Invalid bit."); return false; }

            var same = m.Areas.FindAll(x => x.Prefix == prefix);
            if (same.Count == 0) { error = Lang.T("“") + prefix + Lang.T("” does not exist on ") + m.Short + Lang.T(". Examples: ") + m.Example + "."; return false; }
            var mode = same[0].Mode;
            if (mode == PlcMode.Octal && digits.IndexOfAny(new[] { '8', '9' }) >= 0)
            {
                error = prefix + Lang.T(" is numbered in octal – digits 8 and 9 do not exist (") + prefix + "7 → " + prefix + "10)."; return false;
            }
            if (mode == PlcMode.ByteBit)
            {
                if (!hasBit) { error = prefix + Lang.T(" is written as byte.bit, e.g.: ") + prefix + num + ".0"; return false; }
                if (bit > 7) { error = Lang.T("The bit must be between 0 and 7."); return false; }
                num = num * 8 + bit; hasBit = false;
            }
            else if (mode == PlcMode.WordEven)
            {
                if (hasBit) { error = prefix + Lang.T(" does not accept a bit."); return false; }
                if (num % 2 != 0) { error = prefix + Lang.T(" is a byte address and must be even (") + prefix + (num - 1) + Lang.T(" or ") + prefix + (num + 1) + ")."; return false; }
            }
            else if (hasBit)
            {
                error = same[0].IsWord
                    ? Lang.T("Modbus does not address bits inside a register: add ") + prefix + num + Lang.T(" with type BIN16 and read bit ") + bit + "."
                    : prefix + Lang.T(" is already a bit – it has no .bit.");
                return false;
            }

            var hits = same.FindAll(a => num >= a.Start && num <= a.End);
            if (hits.Count == 0)
            {
                var ranges = new List<string>();
                foreach (var a in same) if (!ranges.Contains(a.RangeText)) ranges.Add(a.RangeText);
                error = same[0].Label(num) + Lang.T(" is out of range. Valid: ") + string.Join(", ", ranges.ToArray()) + ".";
                return false;
            }
            var hit = hits[0];
            if (prefer.HasValue)
                foreach (var h in hits) if (h.Kind == prefer.Value) { hit = h; break; }
            area = hit.Kind;
            address = hit.Base + hit.Offset(num);
            return true;
        }

        // Modbus address → PLC label (“HD0”); "" if it is not in a known area
        public static string Label(PlcModel m, Area area, int address)
        {
            if (m == null) return "";
            foreach (var a in m.Areas)
            {
                if (a.Kind != area || a.WordPrefix != a.Prefix) continue;
                if (address < a.Base || address > a.LastAddr) continue;
                return a.Label(a.NumberFromOffset(address - a.Base));
            }
            return "";
        }

        // ---------------- models ----------------

        static PlcModel XD1Family()
        {
            var m = new PlcModel { Name = "Xinje XD1 / XD2 / XD3 / XL1 / XL3", Short = "Xinje XD3", DefaultOrder = WordOrder.CDAB, Example = "HD0, HM12, D100, X10" };
            var a = m.Areas;
            var C = Area.Coil; var R = Area.HoldingRegister; var O = PlcMode.Octal;
            a.Add(new PlcArea("M", C, 0, 7999, 0x0000));
            a.Add(new PlcArea("X", C, 0, 77, 0x5000, O));
            a.Add(new PlcArea("X", C, 10000, 11177, 0x5100, O));
            a.Add(new PlcArea("X", C, 20000, 20177, 0x58D0, O));
            a.Add(new PlcArea("X", C, 30000, 30077, 0x5BF0, O));
            a.Add(new PlcArea("Y", C, 0, 77, 0x6000, O));
            a.Add(new PlcArea("Y", C, 10000, 11177, 0x6100, O));
            a.Add(new PlcArea("Y", C, 20000, 20177, 0x68D0, O));
            a.Add(new PlcArea("Y", C, 30000, 30077, 0x6BF0, O));
            a.Add(new PlcArea("S", C, 0, 1023, 0x7000));
            a.Add(new PlcArea("SM", C, 0, 2047, 0x9000));
            a.Add(new PlcArea("T", C, 0, 575, 0xA000));
            a.Add(new PlcArea("C", C, 0, 575, 0xB000));
            a.Add(new PlcArea("ET", C, 0, 31, 0xC000));
            a.Add(new PlcArea("SEM", C, 0, 31, 0xC080));
            a.Add(new PlcArea("HM", C, 0, 959, 0xC100));
            a.Add(new PlcArea("HS", C, 0, 127, 0xD900));
            a.Add(new PlcArea("HT", C, 0, 95, 0xE100));
            a.Add(new PlcArea("HC", C, 0, 95, 0xE500));
            a.Add(new PlcArea("HSC", C, 0, 31, 0xE900));

            a.Add(new PlcArea("D", R, 0, 7999, 0x0000));
            a.Add(new PlcArea("ID", R, 0, 99, 0x5000));
            a.Add(new PlcArea("ID", R, 10000, 10999, 0x5100));
            a.Add(new PlcArea("ID", R, 20000, 20199, 0x58D0));
            a.Add(new PlcArea("ID", R, 30000, 30099, 0x5BF0));
            a.Add(new PlcArea("QD", R, 0, 99, 0x6000));
            a.Add(new PlcArea("QD", R, 10000, 10999, 0x6100));
            a.Add(new PlcArea("QD", R, 20000, 20199, 0x68D0));
            a.Add(new PlcArea("QD", R, 30000, 30099, 0x6BF0));
            a.Add(new PlcArea("SD", R, 0, 2047, 0x7000));
            a.Add(new PlcArea("TD", R, 0, 575, 0x8000));
            a.Add(new PlcArea("CD", R, 0, 575, 0x9000));
            a.Add(new PlcArea("ETD", R, 0, 31, 0xA000));
            a.Add(new PlcArea("HD", R, 0, 999, 0xA080));
            a.Add(new PlcArea("HSD", R, 0, 499, 0xB880));
            a.Add(new PlcArea("HTD", R, 0, 95, 0xBC80));
            a.Add(new PlcArea("HCD", R, 0, 95, 0xC080));
            a.Add(new PlcArea("HSCD", R, 0, 31, 0xC480));
            a.Add(new PlcArea("FD", R, 0, 5119, 0xC4C0));
            a.Add(new PlcArea("SFD", R, 0, 1999, 0xE4C0));
            a.Add(new PlcArea("FS", R, 0, 47, 0xF4C0));
            return m;
        }

        static PlcModel XD5Family(string name, string shortName, int fsEnd)
        {
            var m = new PlcModel { Name = name, Short = shortName, DefaultOrder = WordOrder.CDAB, Example = "HD0, HM12, D100, X10" };
            var a = m.Areas;
            var C = Area.Coil; var R = Area.HoldingRegister; var O = PlcMode.Octal;
            a.Add(new PlcArea("M", C, 0, 20479, 0x0000));
            a.Add(new PlcArea("X", C, 0, 77, 0x5000, O));
            a.Add(new PlcArea("X", C, 10000, 11777, 0x5100, O));
            a.Add(new PlcArea("X", C, 20000, 20177, 0x58D0, O));
            a.Add(new PlcArea("X", C, 30000, 30077, 0x5BF0, O));
            a.Add(new PlcArea("Y", C, 0, 77, 0x6000, O));
            a.Add(new PlcArea("Y", C, 10000, 11777, 0x6100, O));
            a.Add(new PlcArea("Y", C, 20000, 20177, 0x68D0, O));
            a.Add(new PlcArea("Y", C, 30000, 30077, 0x6BF0, O));
            a.Add(new PlcArea("S", C, 0, 7999, 0x7000));
            a.Add(new PlcArea("SM", C, 0, 4095, 0x9000));
            a.Add(new PlcArea("T", C, 0, 4095, 0xA000));
            a.Add(new PlcArea("C", C, 0, 4095, 0xB000));
            a.Add(new PlcArea("ET", C, 0, 39, 0xC000));
            a.Add(new PlcArea("SEM", C, 0, 127, 0xC080));
            a.Add(new PlcArea("HM", C, 0, 6143, 0xC100));
            a.Add(new PlcArea("HS", C, 0, 999, 0xD900));
            a.Add(new PlcArea("HT", C, 0, 1023, 0xE100));
            a.Add(new PlcArea("HC", C, 0, 1023, 0xE500));
            a.Add(new PlcArea("HSC", C, 0, 39, 0xE900));

            a.Add(new PlcArea("D", R, 0, 20479, 0x0000));
            a.Add(new PlcArea("ID", R, 0, 99, 0x5000));
            a.Add(new PlcArea("ID", R, 10000, 11599, 0x5100));
            a.Add(new PlcArea("ID", R, 20000, 20199, 0x58D0));
            a.Add(new PlcArea("ID", R, 30000, 30099, 0x5BF0));
            a.Add(new PlcArea("QD", R, 0, 99, 0x6000));
            a.Add(new PlcArea("QD", R, 10000, 11599, 0x6100));
            a.Add(new PlcArea("QD", R, 20000, 20199, 0x68D0));
            a.Add(new PlcArea("QD", R, 30000, 30099, 0x6BF0));
            a.Add(new PlcArea("SD", R, 0, 4095, 0x7000));
            a.Add(new PlcArea("TD", R, 0, 4095, 0x8000));
            a.Add(new PlcArea("CD", R, 0, 4095, 0x9000));
            a.Add(new PlcArea("ETD", R, 0, 39, 0xA000));
            a.Add(new PlcArea("HD", R, 0, 6143, 0xA080));
            a.Add(new PlcArea("HSD", R, 0, 1023, 0xB880));
            a.Add(new PlcArea("HTD", R, 0, 1023, 0xBC80));
            a.Add(new PlcArea("HCD", R, 0, 1023, 0xC080));
            a.Add(new PlcArea("HSCD", R, 0, 39, 0xC480));
            a.Add(new PlcArea("FD", R, 0, 8191, 0xC4C0));
            a.Add(new PlcArea("SFD", R, 0, 4095, 0xE4C0));
            a.Add(new PlcArea("FS", R, 0, fsEnd, 0xF4C0));
            return m;
        }

        static PlcModel XCFamily()
        {
            var m = new PlcModel { Name = "Xinje XC1 / XC2 / XC3 / XC5 / XCM / XCC", Short = "Xinje XC", DefaultOrder = WordOrder.CDAB, Example = "D100, M8000, X10, FD0" };
            var a = m.Areas;
            var C = Area.Coil; var R = Area.HoldingRegister; var O = PlcMode.Octal;
            a.Add(new PlcArea("M", C, 0, 7999, 0x0000));
            a.Add(new PlcArea("X", C, 0, 1037, 0x4000, O));
            a.Add(new PlcArea("Y", C, 0, 1037, 0x4800, O));
            a.Add(new PlcArea("S", C, 0, 1023, 0x5000));
            a.Add(new PlcArea("M", C, 8000, 8511, 0x6000));
            a.Add(new PlcArea("T", C, 0, 618, 0x6400));
            a.Add(new PlcArea("C", C, 0, 634, 0x6C00));

            a.Add(new PlcArea("D", R, 0, 7999, 0x0000));
            a.Add(new PlcArea("TD", R, 0, 618, 0x3000));
            a.Add(new PlcArea("CD", R, 0, 634, 0x3800));
            a.Add(new PlcArea("D", R, 8000, 8511, 0x4000));
            a.Add(new PlcArea("FD", R, 0, 5000, 0x4800));
            a.Add(new PlcArea("FD", R, 8000, 8511, 0x6800));
            a.Add(new PlcArea("ED", R, 0, 36863, 0x7000));
            return m;
        }

        // Delta DVP – from “DELTA DVP Series PLC Communication Protocol” (the address table)
        static PlcModel DeltaDVP()
        {
            var m = new PlcModel { Name = "Delta DVP (ES/EX/SS/SA/SX/SC/EH/SV)", Short = "Delta DVP", DefaultOrder = WordOrder.CDAB, Example = "D0, M100, X10, Y0, T5" };
            var a = m.Areas;
            var C = Area.Coil; var R = Area.HoldingRegister; var I = Area.DiscreteInput; var O = PlcMode.Octal;
            a.Add(new PlcArea("S", C, 0, 1023, 0x0000));
            a.Add(new PlcArea("X", I, 0, 377, 0x0400, O));
            a.Add(new PlcArea("Y", C, 0, 377, 0x0500, O));
            a.Add(new PlcArea("T", C, 0, 255, 0x0600, PlcMode.Decimal, Lang.T("timer contact")));
            a.Add(new PlcArea("T", R, 0, 255, 0x0600, PlcMode.Decimal, Lang.T("timer current value")));
            a.Add(new PlcArea("M", C, 0, 1535, 0x0800));
            a.Add(new PlcArea("M", C, 1536, 4095, 0xB000));
            a.Add(new PlcArea("C", C, 0, 199, 0x0E00, PlcMode.Decimal, Lang.T("counter contact")));
            a.Add(new PlcArea("C", R, 0, 199, 0x0E00, PlcMode.Decimal, Lang.T("16-bit counter value")));
            a.Add(new PlcArea("C", C, 200, 255, 0x0EC8, PlcMode.Decimal, Lang.T("counter contact")));
            a.Add(new PlcArea("C", R, 200, 255, 0x0EC8, PlcMode.Decimal, Lang.T("32-bit counter")));
            a.Add(new PlcArea("D", R, 0, 4095, 0x1000));
            a.Add(new PlcArea("D", R, 4096, 9999, 0x9000));
            return m;
        }

        // Kinco K5 – from K5 Software Manual, Appendix A (Modbus RTU)
        static PlcModel KincoK5()
        {
            var m = new PlcModel { Name = "Kinco K5 (CPU504 / 504EX / 506 / 506EA / 508)", Short = "Kinco K5", DefaultOrder = WordOrder.ABCD, Example = "VW100, VD200, M10.3, Q0.0, AIW0" };
            var a = m.Areas;
            var B = PlcMode.ByteBit; var W = PlcMode.WordEven;
            a.Add(new PlcArea("I", Area.DiscreteInput, 0, 255, 0, B));
            a.Add(new PlcArea("Q", Area.Coil, 0, 255, 0, B));
            a.Add(new PlcArea("M", Area.Coil, 0, 8191, 320, B));
            a.Add(new PlcArea("M", Area.DiscreteInput, 0, 8191, 320, B));
            a.Add(new PlcArea("AIW", Area.InputRegister, 0, 62, 0, W));
            a.Add(new PlcArea("AQW", Area.HoldingRegister, 0, 62, 0, W));
            a.Add(new PlcArea("VW", Area.HoldingRegister, 0, 4094, 100, W));
            a.Add(new PlcArea("VW", Area.InputRegister, 0, 4094, 100, W));
            var vd = new PlcArea("VD", Area.HoldingRegister, 0, 4094, 100, W, Lang.T("double word – choose a 32-bit type"));
            vd.WordPrefix = "VW";
            a.Add(vd);
            var vd2 = new PlcArea("VD", Area.InputRegister, 0, 4094, 100, W);
            vd2.WordPrefix = "VW";
            a.Add(vd2);
            return m;
        }

        static List<PlcModel> Build()
        {
            return new List<PlcModel>
            {
                XD5Family("Xinje XD5 / XDM / XDC / XD5E / XDME / XL5 / XL5E / XL5H / XLME", "Xinje XD5", 47),
                XD5Family("Xinje XDH / XLH", "Xinje XDH", 255),
                XD1Family(),
                XCFamily(),
                DeltaDVP(),
                KincoK5(),
            };
        }
    }
}
