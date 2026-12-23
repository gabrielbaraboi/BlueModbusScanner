using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ModbusScanner
{
    public enum FrameProto { Auto, Rtu, Tcp }

    public class MbField
    {
        public string Hex = "", Text = "";
        public bool Bad;
    }

    public class MbFrame
    {
        public string Proto = "?";
        public bool Valid;
        public bool? IsRequest;
        public byte Unit, Fc;
        public string Summary = "";
        public string Error;
        public byte[] Raw;
        public readonly List<MbField> Fields = new List<MbField>();
    }

    class ReqInfo { public byte Unit, Fc; public int Start, Qty; public byte[] Pdu; }

    // remembers the last requests in order to interpret the responses (addresses of the values)
    public class DecodeContext
    {
        internal ReqInfo Pending;
        internal readonly Dictionary<int, ReqInfo> ByTid = new Dictionary<int, ReqInfo>();
        public void Reset() { Pending = null; ByTid.Clear(); }
    }

    public static class MbDecoder
    {
        const int MaxListed = 64;

        public static string FcName(byte fc)
        {
            switch (fc & 0x7F)
            {
                case 1: return "Read Coils";
                case 2: return "Read Discrete Inputs";
                case 3: return "Read Holding Registers";
                case 4: return "Read Input Registers";
                case 5: return "Write Single Coil";
                case 6: return "Write Single Register";
                case 7: return "Read Exception Status";
                case 8: return "Diagnostics";
                case 11: return "Get Comm Event Counter";
                case 12: return "Get Comm Event Log";
                case 15: return "Write Multiple Coils";
                case 16: return "Write Multiple Registers";
                case 17: return "Report Server ID";
                case 20: return "Read File Record";
                case 21: return "Write File Record";
                case 22: return "Mask Write Register";
                case 23: return "Read/Write Multiple Registers";
                case 24: return "Read FIFO Queue";
                case 43: return "Encapsulated Interface (MEI)";
                default: return Lang.T("unknown function");
            }
        }

        static string AreaShort(byte fc)
        {
            switch (fc)
            {
                case 1: case 5: case 15: return "Coil";
                case 2: return "DI";
                case 4: return "IR";
                default: return "HR";
            }
        }

        static string AreaWords(byte fc, int n)
        {
            switch (fc)
            {
                case 1: case 5: case 15: return n == 1 ? "coil" : "coils";
                case 2: return n == 1 ? Lang.T("discrete input") : Lang.T("discrete inputs");
                case 4: return n == 1 ? "input register" : "input registers";
                default: return n == 1 ? Lang.T("register") : Lang.T("registers");
            }
        }

        public static string Modicon(byte fc, int addr)
        {
            string d;
            switch (fc) { case 1: case 5: case 15: d = "0"; break; case 2: d = "1"; break; case 4: d = "3"; break; default: d = "4"; break; }
            int n = addr + 1;
            return d + (n <= 9999 ? n.ToString("D4") : n.ToString("D5"));
        }

        static string Hex(byte[] d, int off, int len)
        {
            var sb = new StringBuilder(len * 3);
            for (int i = 0; i < len; i++) { if (i > 0) sb.Append(' '); sb.Append(d[off + i].ToString("X2")); }
            return sb.ToString();
        }

        static int U16(byte[] d, int o) { return (d[o] << 8) | d[o + 1]; }

        static void F(MbFrame f, byte[] d, int off, int len, string text, bool bad = false)
        {
            f.Fields.Add(new MbField { Hex = len > 0 ? Hex(d, off, len) : "", Text = text, Bad = bad });
        }

        // ================= input =================

        public static List<MbFrame> Decode(byte[] data, FrameProto proto, bool? hintRequest, DecodeContext ctx)
        {
            if (ctx == null) ctx = new DecodeContext();
            var res = new List<MbFrame>();
            if (data == null || data.Length == 0) return res;
            if (proto == FrameProto.Auto) proto = Detect(data);
            if (proto == FrameProto.Tcp) DecodeTcp(data, hintRequest, ctx, res);
            else DecodeRtu(data, hintRequest, ctx, res);
            return res;
        }

        public static FrameProto Detect(byte[] d)
        {
            int n = d.Length;
            if (n >= 4 && CrcOk(d, 0, n)) return FrameProto.Rtu;
            if (StructuredRtuAt(d, 0, n)) return FrameProto.Rtu;     // RTU frame with a good CRC at the start
            if (MbapChain(d)) return FrameProto.Tcp;                 // one or more TCP frames that cover the data exactly
            if (FindRtu(d, 0, n) > 0) return FrameProto.Rtu;
            if (MbapOk(d, 0, n)) return FrameProto.Tcp;
            return FrameProto.Rtu;
        }

        static bool MbapChain(byte[] d)
        {
            int p = 0, n = d.Length;
            while (p < n)
            {
                if (!MbapOk(d, p, n)) return false;
                p += 6 + U16(d, p + 4);
            }
            return p == n;
        }

        static bool StructuredRtuAt(byte[] d, int p, int n)
        {
            int rem = n - p;
            if (rem < 4) return false;
            foreach (var c in PduCandidates(d, p + 1, rem - 3))
            {
                int fl = 1 + c.PduLen + 2;
                if (fl <= rem && CrcOk(d, p, fl)) return true;
            }
            return false;
        }

        static bool MbapOk(byte[] d, int p, int n)
        {
            if (n - p < 8) return false;
            if (d[p + 2] != 0 || d[p + 3] != 0) return false;
            int len = U16(d, p + 4);
            return len >= 2 && len <= 254 && p + 6 + len <= n;
        }

        static bool CrcOk(byte[] d, int off, int len)
        {
            if (len < 4) return false;
            ushort c = Crc16.Compute(d, off, len - 2);
            return d[off + len - 2] == (byte)(c & 0xFF) && d[off + len - 1] == (byte)(c >> 8);
        }

        // ================= Modbus TCP =================

        static void DecodeTcp(byte[] d, bool? hint, DecodeContext ctx, List<MbFrame> res)
        {
            int n = d.Length, p = 0;
            while (p < n)
            {
                var f = new MbFrame { Proto = "TCP" };
                int rem = n - p;
                if (rem < 8 || d[p + 2] != 0 || d[p + 3] != 0 || U16(d, p + 4) < 2 || U16(d, p + 4) > 254)
                {
                    f.Raw = Sub(d, p, rem);
                    F(f, d, p, rem, rem < 8 ? Lang.T("Too few bytes for a Modbus TCP header (minimum 8)") : Lang.T("Invalid MBAP header (protocol ≠ 0 or wrong length) – maybe it is RTU?"), true);
                    f.Error = rem < 8 ? Lang.T("Incomplete TCP frame") : Lang.T("Not Modbus TCP");
                    f.Summary = f.Error;
                    res.Add(f);
                    return;
                }
                int tid = U16(d, p), len = U16(d, p + 4);
                int avail = Math.Min(len, n - p - 6);
                f.Raw = Sub(d, p, 6 + avail);
                F(f, d, p, 2, "Transaction ID: " + tid);
                F(f, d, p + 2, 2, "Protocol ID: 0 (Modbus)");
                F(f, d, p + 4, 2, Lang.T("Length: ") + len + Lang.T(" bytes follow") + (avail < len ? Lang.T("  ✗ received only ") + avail : ""), avail < len);
                f.Unit = d[p + 6];
                F(f, d, p + 6, 1, "Unit ID: " + f.Unit);
                if (avail < len)
                {
                    if (avail > 1) F(f, d, p + 7, avail - 1, Lang.T("Incomplete PDU"), true);
                    f.Error = Lang.T("Incomplete frame: missing ") + (len - avail) + Lang.T(" bytes");
                    f.Summary = "TCP tid " + tid + " – " + f.Error;
                    res.Add(f);
                    return;
                }
                DecodePdu(f, d, p + 7, len - 1, hint, ctx, tid);
                f.Summary = "TCP tid " + tid + " • ID " + f.Unit + " • " + f.Summary;
                res.Add(f);
                p += 6 + len;
            }
        }

        // ================= Modbus RTU =================

        struct Cand { public int PduLen; public bool? Req; public Cand(int l, bool? r) { PduLen = l; Req = r; } }

        // possible PDU lengths by function code (ps = position of the function code)
        static List<Cand> PduCandidates(byte[] d, int ps, int avail)
        {
            var c = new List<Cand>();
            if (avail < 1) return c;
            byte fc = d[ps];
            if ((fc & 0x80) != 0) { c.Add(new Cand(2, false)); return c; }
            switch (fc)
            {
                case 1: case 2: case 3: case 4:
                    c.Add(new Cand(5, true));
                    // for registers the byte count is always even
                    if (avail >= 2 && (fc <= 2 || d[ps + 1] % 2 == 0)) c.Add(new Cand(2 + d[ps + 1], false));
                    break;
                case 5: case 6: case 8: c.Add(new Cand(5, null)); break;
                case 7: c.Add(new Cand(1, true)); c.Add(new Cand(2, false)); break;
                case 11: c.Add(new Cand(1, true)); c.Add(new Cand(5, false)); break;
                case 12: case 17:
                    c.Add(new Cand(1, true));
                    if (avail >= 2) c.Add(new Cand(2 + d[ps + 1], false));
                    break;
                case 15: case 16:
                    if (avail >= 6) c.Add(new Cand(6 + d[ps + 5], true));
                    c.Add(new Cand(5, false));
                    break;
                case 22: c.Add(new Cand(7, null)); break;
                case 23:
                    if (avail >= 10) c.Add(new Cand(10 + d[ps + 9], true));
                    if (avail >= 2) c.Add(new Cand(2 + d[ps + 1], false));
                    break;
                case 24:
                    c.Add(new Cand(3, true));
                    if (avail >= 3) c.Add(new Cand(3 + U16(d, ps + 1), false));
                    break;
                case 43: c.Add(new Cand(4, true)); break;
            }
            return c;
        }

        static void DecodeRtu(byte[] d, bool? hint, DecodeContext ctx, List<MbFrame> res)
        {
            int n = d.Length, p = 0, garbage = -1;
            int validCount = 0;
            var frames = new List<MbFrame>();
            while (p < n)
            {
                int flen = FindRtu(d, p, n);
                if (flen > 0)
                {
                    if (garbage >= 0) { frames.Add(Garbage(d, garbage, p - garbage)); garbage = -1; }
                    frames.Add(RtuFrame(d, p, flen, hint, ctx, true));
                    validCount++;
                    p += flen;
                }
                else
                {
                    if (garbage < 0) garbage = p;
                    p++;
                }
            }
            if (validCount == 0 && n >= 3)
            {
                // no good CRC: still decode the whole block as one frame, to show what is wrong
                res.Add(RtuFrame(d, 0, n, hint, ctx, false));
                return;
            }
            if (garbage >= 0) frames.Add(Garbage(d, garbage, n - garbage));
            res.AddRange(frames);
        }

        static int FindRtu(byte[] d, int p, int n)
        {
            int rem = n - p;
            if (rem < 4) return 0;
            byte fc = d[p + 1];
            foreach (var c in PduCandidates(d, p + 1, rem - 3))
            {
                int fl = 1 + c.PduLen + 2;
                if (fl <= rem && CrcOk(d, p, fl)) return fl;
            }
            // unknown function / variable length: look for a valid CRC
            int f7 = fc & 0x7F;
            if (f7 == 0 || d[p] > 247 && d[p] != 255) return 0;
            for (int fl = 4; fl <= Math.Min(256, rem); fl++)
                if (CrcOk(d, p, fl)) return fl;
            return 0;
        }

        static MbFrame Garbage(byte[] d, int p, int len)
        {
            var f = new MbFrame { Proto = "RTU", Raw = Sub(d, p, len) };
            F(f, d, p, len, Lang.T("Bytes without a valid Modbus frame (bad CRC, incomplete frame or noise)"), true);
            f.Error = len + Lang.T(" unrecognized bytes");
            f.Summary = f.Error;
            return f;
        }

        static MbFrame RtuFrame(byte[] d, int p, int len, bool? hint, DecodeContext ctx, bool crcKnownOk)
        {
            var f = new MbFrame { Proto = "RTU", Raw = Sub(d, p, len) };
            f.Unit = d[p];
            F(f, d, p, 1, "Slave ID: " + f.Unit + (f.Unit == 0 ? " (broadcast)" : ""));
            bool crcOk = crcKnownOk || CrcOk(d, p, len);
            int pduLen = Math.Max(0, len - 3);
            if (len < 4)
            {
                if (len > 1) F(f, d, p + 1, len - 1, Lang.T("Too short for an RTU frame (minimum 4 bytes)"), true);
                f.Error = Lang.T("RTU frame too short"); f.Summary = f.Error;
                return f;
            }
            DecodePdu(f, d, p + 1, pduLen, hint, ctx, -1);
            ushort calc = Crc16.Compute(d, p, len - 2);
            int got = d[p + len - 2] | (d[p + len - 1] << 8);
            if (crcOk) F(f, d, p + len - 2, 2, "CRC: 0x" + got.ToString("X4") + " ✓");
            else
            {
                F(f, d, p + len - 2, 2, "CRC: 0x" + got.ToString("X4") + Lang.T(" ✗  (correct: 0x") + calc.ToString("X4") + " → " + (calc & 0xFF).ToString("X2") + " " + (calc >> 8).ToString("X2") + ")", true);
                f.Valid = false;
                f.Error = Lang.T("Bad CRC") + (f.Error != null ? "; " + f.Error : "");
            }
            f.Summary = "RTU • ID " + f.Unit + " • " + f.Summary + (crcOk ? "" : Lang.T("  ✗ bad CRC"));
            return f;
        }

        static byte[] Sub(byte[] d, int p, int len)
        {
            var b = new byte[Math.Max(0, len)];
            if (len > 0) Buffer.BlockCopy(d, p, b, 0, len);
            return b;
        }

        // ================= PDU =================

        static void DecodePdu(MbFrame f, byte[] d, int ps, int plen, bool? hint, DecodeContext ctx, int tid)
        {
            if (plen < 1) { f.Error = Lang.T("Empty PDU"); f.Summary = f.Error; return; }
            byte fc = d[ps];
            f.Fc = fc;
            bool exc = (fc & 0x80) != 0;
            byte bfc = (byte)(fc & 0x7F);

            ReqInfo pend = null;
            if (tid >= 0) ctx.ByTid.TryGetValue(tid, out pend);
            if (pend == null) pend = ctx.Pending;
            bool pendMatch = pend != null && pend.Fc == bfc && (pend.Unit == f.Unit || tid >= 0);

            bool isReq;
            if (exc) isReq = false;
            else
            {
                bool canReq = false, canResp = false;
                foreach (var c in PduCandidates(d, ps, plen))
                {
                    if (c.PduLen != plen) continue;
                    if (c.Req != false) canReq = true;
                    if (c.Req != true) canResp = true;
                }
                if (canReq && !canResp) isReq = true;
                else if (canResp && !canReq) isReq = false;
                else if (IsEcho(bfc))
                {
                    // request and response look identical: it is a response only if it repeats the pending request
                    if (pendMatch && SameAsPending(pend, d, ps, plen)) isReq = false;
                    else if (hint.HasValue) isReq = hint.Value;
                    else isReq = true;
                }
                else if (canReq && canResp && pendMatch) isReq = false;
                else if (hint.HasValue) isReq = hint.Value;
                else isReq = !pendMatch;
                if (!canReq && !canResp && PduCandidates(d, ps, plen).Count > 0)
                    f.Error = Lang.T("Unexpected length for function ") + bfc.ToString("X2");
            }
            f.IsRequest = isReq;
            F(f, d, ps, 1, Lang.T("Function: ") + fc.ToString("X2") + (exc ? Lang.T(" = exception to ") + bfc.ToString("X2") : "") + " (" + FcName(fc) + ")");

            string body;
            bool ok = true;
            try
            {
                if (exc) body = Exception(f, d, ps, plen);
                else if (isReq) body = Request(f, d, ps, plen, ctx, tid);
                else body = Response(f, d, ps, plen, pendMatch ? pend : null, ref ok);
            }
            catch (IndexOutOfRangeException)
            {
                body = Lang.T("incomplete data");
                ok = false;
            }
            if (!isReq && tid >= 0) ctx.ByTid.Remove(tid);
            if (!isReq && pendMatch && ctx.Pending == pend) ctx.Pending = null;

            f.Valid = ok && f.Error == null;
            f.Summary = (exc ? Lang.T("EXCEPTION") : isReq ? Lang.T("Request") : Lang.T("Response")) + " FC" + bfc.ToString("X2") + " " + FcName(bfc) + (body.Length > 0 ? " – " + body : "")
                + (f.Error != null ? "  ⚠ " + f.Error : "");
        }

        static bool IsEcho(byte fc) { return fc == 5 || fc == 6 || fc == 8 || fc == 22; }

        static bool SameAsPending(ReqInfo p, byte[] d, int ps, int plen)
        {
            if (p.Pdu == null || p.Pdu.Length != plen) return false;
            for (int i = 0; i < plen; i++) if (p.Pdu[i] != d[ps + i]) return false;
            return true;
        }

        static string Exception(MbFrame f, byte[] d, int ps, int plen)
        {
            if (plen < 2) { F(f, d, ps + 1, 0, Lang.T("The exception code is missing"), true); f.Error = Lang.T("incomplete exception"); return ""; }
            byte code = d[ps + 1];
            string msg = new ModbusException(code).Message;
            F(f, d, ps + 1, 1, msg, true);
            if (plen > 2) F(f, d, ps + 2, plen - 2, Lang.T("Extra bytes"), true);
            return msg;
        }

        static void Remember(DecodeContext ctx, int tid, MbFrame f, byte[] d, int ps, int plen, int start, int qty)
        {
            var r = new ReqInfo { Unit = f.Unit, Fc = (byte)(d[ps] & 0x7F), Start = start, Qty = qty, Pdu = Sub(d, ps, plen) };
            if (tid >= 0) ctx.ByTid[tid] = r;
            ctx.Pending = r;
        }

        static string Range(byte fc, int start, int qty)
        {
            return start + (qty > 1 ? "…" + (start + qty - 1) : "") + " (" + Modicon(fc, start) + (qty > 1 ? "–" + Modicon(fc, start + qty - 1) : "") + ")";
        }

        static string Request(MbFrame f, byte[] d, int ps, int plen, DecodeContext ctx, int tid)
        {
            byte fc = d[ps];
            switch (fc)
            {
                case 1: case 2: case 3: case 4:
                    {
                        int a = U16(d, ps + 1), q = U16(d, ps + 3);
                        F(f, d, ps + 1, 2, Lang.T("Start address: ") + a + " (0x" + a.ToString("X4") + ") → " + Modicon(fc, a));
                        int max = fc <= 2 ? 2000 : 125;
                        F(f, d, ps + 3, 2, Lang.T("Quantity: ") + q + (q < 1 || q > max ? Lang.T("  ✗ must be 1…") + max : ""), q < 1 || q > max);
                        Remember(ctx, tid, f, d, ps, plen, a, q);
                        return Lang.T("reads ") + q + " " + AreaWords(fc, q) + Lang.T(" from ") + Range(fc, a, q);
                    }
                case 5:
                    {
                        int a = U16(d, ps + 1), v = U16(d, ps + 3);
                        string vs = v == 0xFF00 ? "ON" : v == 0 ? "OFF" : "invalid (0x" + v.ToString("X4") + ")";
                        F(f, d, ps + 1, 2, Lang.T("Coil address: ") + a + " → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Value: ") + vs + "  (FF00 = ON, 0000 = OFF)", v != 0xFF00 && v != 0);
                        Remember(ctx, tid, f, d, ps, plen, a, 1);
                        return "coil " + a + " = " + vs;
                    }
                case 6:
                    {
                        int a = U16(d, ps + 1), v = U16(d, ps + 3);
                        F(f, d, ps + 1, 2, Lang.T("Register address: ") + a + " (0x" + a.ToString("X4") + ") → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Value: ") + RegText(v));
                        Remember(ctx, tid, f, d, ps, plen, a, 1);
                        return "HR " + a + " = " + RegText(v);
                    }
                case 15:
                    {
                        int a = U16(d, ps + 1), q = U16(d, ps + 3), bc = d[ps + 5];
                        F(f, d, ps + 1, 2, Lang.T("Start address: ") + a + " → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Quantity: ") + q + " coils");
                        bool bcOk = bc == (q + 7) / 8 && bc == plen - 6;
                        F(f, d, ps + 5, 1, Lang.T("Byte count: ") + bc + (bcOk ? "" : Lang.T("  ✗ expected ") + ((q + 7) / 8)), !bcOk);
                        var bits = Bits(d, ps + 6, Math.Min(bc, plen - 6), q);
                        F(f, d, ps + 6, Math.Min(bc, plen - 6), Lang.T("Values: ") + BitList(bits, a, true));
                        Remember(ctx, tid, f, d, ps, plen, a, q);
                        if (!bcOk) f.Error = Lang.T("wrong byte count");
                        return Lang.T("writes ") + q + Lang.T(" coils from ") + Range(fc, a, q) + ": " + BitList(bits, a, false);
                    }
                case 16:
                    {
                        int a = U16(d, ps + 1), q = U16(d, ps + 3), bc = d[ps + 5];
                        F(f, d, ps + 1, 2, Lang.T("Start address: ") + a + " (0x" + a.ToString("X4") + ") → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Quantity: ") + q + Lang.T(" registers"));
                        bool bcOk = bc == q * 2 && bc == plen - 6;
                        F(f, d, ps + 5, 1, Lang.T("Byte count: ") + bc + (bcOk ? "" : Lang.T("  ✗ expected ") + (q * 2)), !bcOk);
                        var vals = new List<string>();
                        for (int i = 0; i < q && 6 + 2 * i + 1 < plen; i++)
                        {
                            int v = U16(d, ps + 6 + 2 * i);
                            if (i < MaxListed) F(f, d, ps + 6 + 2 * i, 2, "HR " + (a + i) + " = " + RegText(v));
                            if (vals.Count < 8) vals.Add(v.ToString(CultureInfo.InvariantCulture));
                        }
                        if (q > MaxListed) F(f, d, 0, 0, Lang.T("… plus ") + (q - MaxListed) + Lang.T(" registers"));
                        Remember(ctx, tid, f, d, ps, plen, a, q);
                        if (!bcOk) f.Error = Lang.T("wrong byte count");
                        return Lang.T("writes ") + q + " " + AreaWords(3, q) + Lang.T(" from ") + Range(fc, a, q) + ": " + string.Join(", ", vals.ToArray()) + (q > 8 ? ", …" : "");
                    }
                case 8:
                    {
                        int sub = U16(d, ps + 1), v = U16(d, ps + 3);
                        F(f, d, ps + 1, 2, Lang.T("Subfunction: ") + sub + (sub == 0 ? Lang.T(" (Return Query Data – echo test)") : ""));
                        F(f, d, ps + 3, 2, Lang.T("Data: 0x") + v.ToString("X4"));
                        Remember(ctx, tid, f, d, ps, plen, 0, 0);
                        return Lang.T("subfunction ") + sub;
                    }
                case 22:
                    {
                        int a = U16(d, ps + 1), and = U16(d, ps + 3), or = U16(d, ps + 5);
                        F(f, d, ps + 1, 2, Lang.T("Address: ") + a + " → " + Modicon(3, a));
                        F(f, d, ps + 3, 2, "AND mask: 0x" + and.ToString("X4"));
                        F(f, d, ps + 5, 2, "OR mask: 0x" + or.ToString("X4"));
                        Remember(ctx, tid, f, d, ps, plen, a, 1);
                        return "HR " + a + " = (HR AND 0x" + and.ToString("X4") + ") OR (0x" + or.ToString("X4") + " AND NOT 0x" + and.ToString("X4") + ")";
                    }
                case 23:
                    {
                        int ra = U16(d, ps + 1), rq = U16(d, ps + 3), wa = U16(d, ps + 5), wq = U16(d, ps + 7), bc = d[ps + 9];
                        F(f, d, ps + 1, 2, Lang.T("Read from: ") + ra + " → " + Modicon(3, ra));
                        F(f, d, ps + 3, 2, Lang.T("Read quantity: ") + rq);
                        F(f, d, ps + 5, 2, Lang.T("Write from: ") + wa + " → " + Modicon(3, wa));
                        F(f, d, ps + 7, 2, Lang.T("Write quantity: ") + wq);
                        F(f, d, ps + 9, 1, Lang.T("Byte count: ") + bc);
                        for (int i = 0; i < wq && i < MaxListed && 10 + 2 * i + 1 < plen; i++)
                            F(f, d, ps + 10 + 2 * i, 2, "HR " + (wa + i) + " = " + RegText(U16(d, ps + 10 + 2 * i)));
                        Remember(ctx, tid, f, d, ps, plen, ra, rq);
                        return Lang.T("reads ") + rq + Lang.T(" from ") + ra + Lang.T(", writes ") + wq + Lang.T(" from ") + wa;
                    }
                case 43:
                    {
                        F(f, d, ps + 1, 1, Lang.T("MEI type: 0x") + d[ps + 1].ToString("X2") + (d[ps + 1] == 0x0E ? " (Read Device Identification)" : ""));
                        if (plen > 2) F(f, d, ps + 2, plen - 2, Lang.T("MEI data"));
                        Remember(ctx, tid, f, d, ps, plen, 0, 0);
                        return d[ps + 1] == 0x0E ? Lang.T("device identification") : "MEI";
                    }
                default:
                    if (plen > 1) F(f, d, ps + 1, plen - 1, Lang.T("Data"));
                    Remember(ctx, tid, f, d, ps, plen, 0, 0);
                    return plen > 1 ? (plen - 1) + Lang.T(" data bytes") : "";
            }
        }

        static string Response(MbFrame f, byte[] d, int ps, int plen, ReqInfo req, ref bool ok)
        {
            byte fc = d[ps];
            switch (fc)
            {
                case 1: case 2:
                    {
                        int bc = d[ps + 1];
                        bool bcOk = bc == plen - 2 && (req == null || bc == (req.Qty + 7) / 8);
                        F(f, d, ps + 1, 1, Lang.T("Byte count: ") + bc + (bcOk ? "" : Lang.T("  ✗ does not match")), !bcOk);
                        int q = req != null ? req.Qty : bc * 8;
                        int a = req != null ? req.Start : 0;
                        var bits = Bits(d, ps + 2, Math.Min(bc, plen - 2), q);
                        F(f, d, ps + 2, Math.Min(bc, plen - 2), (req != null ? "" : Lang.T("(without the paired request, addresses are relative) ")) + BitList(bits, a, true));
                        if (!bcOk) ok = false;
                        return bits.Count + (bits.Count == 1 ? " bit" : Lang.T(" bits")) + (req != null ? Lang.T(" from ") + Range(fc, a, bits.Count) : "") + ": " + BitList(bits, a, false);
                    }
                case 3: case 4: case 23:
                    {
                        int bc = d[ps + 1];
                        int cnt = bc / 2;
                        bool bcOk = bc == plen - 2 && bc % 2 == 0 && (req == null || cnt == req.Qty);
                        F(f, d, ps + 1, 1, Lang.T("Byte count: ") + bc + " (" + cnt + " " + AreaWords(3, cnt) + ")" + (bcOk ? "" : Lang.T("  ✗ does not match") + (req != null ? Lang.T(" with the request (") + req.Qty + Lang.T(" registers)") : "")), !bcOk);
                        int a = req != null ? req.Start : 0;
                        string pre = fc == 4 ? "IR " : "HR ";
                        var vals = new List<string>();
                        for (int i = 0; i < cnt && 2 + 2 * i + 1 < plen; i++)
                        {
                            int v = U16(d, ps + 2 + 2 * i);
                            if (i < MaxListed) F(f, d, ps + 2 + 2 * i, 2, (req != null ? pre + (a + i) : "Reg. #" + i) + " = " + RegText(v));
                            if (vals.Count < 8) vals.Add(v.ToString(CultureInfo.InvariantCulture));
                        }
                        if (cnt > MaxListed) F(f, d, 0, 0, Lang.T("… plus ") + (cnt - MaxListed) + Lang.T(" registers"));
                        if (!bcOk) ok = false;
                        return cnt + " " + AreaWords(fc == 4 ? (byte)4 : (byte)3, cnt) + (req != null ? Lang.T(" from ") + Range(fc == 23 ? (byte)3 : fc, a, cnt) : "") + ": " + string.Join(", ", vals.ToArray()) + (cnt > 8 ? ", …" : "");
                    }
                case 5:
                    {
                        int a = U16(d, ps + 1), v = U16(d, ps + 3);
                        string vs = v == 0xFF00 ? "ON" : v == 0 ? "OFF" : "0x" + v.ToString("X4");
                        F(f, d, ps + 1, 2, Lang.T("Coil address: ") + a + " → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Value: ") + vs);
                        return Lang.T("confirms coil ") + a + " = " + vs;
                    }
                case 6:
                    {
                        int a = U16(d, ps + 1), v = U16(d, ps + 3);
                        F(f, d, ps + 1, 2, Lang.T("Register address: ") + a + " → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Value: ") + RegText(v));
                        return Lang.T("confirms HR ") + a + " = " + RegText(v);
                    }
                case 15: case 16:
                    {
                        int a = U16(d, ps + 1), q = U16(d, ps + 3);
                        F(f, d, ps + 1, 2, Lang.T("Start address: ") + a + " → " + Modicon(fc, a));
                        F(f, d, ps + 3, 2, Lang.T("Quantity written: ") + q);
                        return Lang.T("confirms ") + q + " " + AreaWords(fc, q) + Lang.T(" written from ") + Range(fc, a, q);
                    }
                case 8:
                    {
                        int sub = U16(d, ps + 1);
                        F(f, d, ps + 1, 2, Lang.T("Subfunction: ") + sub);
                        F(f, d, ps + 3, 2, Lang.T("Data: 0x") + U16(d, ps + 3).ToString("X4"));
                        return Lang.T("echo subfunction ") + sub;
                    }
                case 22:
                    {
                        int a = U16(d, ps + 1);
                        F(f, d, ps + 1, 2, Lang.T("Address: ") + a);
                        F(f, d, ps + 3, 2, "AND mask: 0x" + U16(d, ps + 3).ToString("X4"));
                        F(f, d, ps + 5, 2, "OR mask: 0x" + U16(d, ps + 5).ToString("X4"));
                        return Lang.T("confirms mask write at ") + a;
                    }
                case 17:
                    {
                        int bc = d[ps + 1];
                        F(f, d, ps + 1, 1, Lang.T("Byte count: ") + bc);
                        int dl = Math.Min(bc, plen - 2);
                        if (dl > 0) F(f, d, ps + 2, dl, Lang.T("Data: ") + Printable(d, ps + 2, dl));
                        return Printable(d, ps + 2, dl);
                    }
                case 7:
                    F(f, d, ps + 1, 1, Lang.T("Exception status: 0x") + d[ps + 1].ToString("X2"));
                    return "0x" + d[ps + 1].ToString("X2");
                default:
                    if (plen > 1) F(f, d, ps + 1, plen - 1, Lang.T("Data"));
                    return plen > 1 ? (plen - 1) + Lang.T(" data bytes") : "";
            }
        }

        public static string RegText(int v)
        {
            short s = (short)v;
            return v + " (0x" + v.ToString("X4") + (s < 0 ? ", " + s : "") + ")";
        }

        static List<bool> Bits(byte[] d, int off, int bytes, int qty)
        {
            var l = new List<bool>();
            for (int i = 0; i < qty && i / 8 < bytes; i++) l.Add((d[off + i / 8] & (1 << (i % 8))) != 0);
            return l;
        }

        static string BitList(List<bool> bits, int start, bool withAddr)
        {
            var sb = new StringBuilder();
            int n = Math.Min(bits.Count, withAddr ? MaxListed : 24);
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(withAddr ? ", " : " ");
                if (withAddr) sb.Append(start + i).Append('=');
                sb.Append(bits[i] ? '1' : '0');
            }
            if (bits.Count > n) sb.Append(" …");
            return sb.ToString();
        }

        static string Printable(byte[] d, int off, int len)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < len; i++)
            {
                byte b = d[off + i];
                if (b >= 0x20 && b < 0x7F) sb.Append((char)b); else sb.Append('<').Append(b.ToString("X2")).Append('>');
            }
            return sb.ToString();
        }

        // ================= text -> bytes =================

        // accepts "01 03 00", "010300", "0x01,0x03", "{01}<03>"; returns null if it finds anything else
        public static byte[] ParseHex(string s, out string error)
        {
            error = null;
            var tokens = s.Split(new[] { ' ', '\t', ',', ';', '-', '{', '}', '<', '>', '[', ']', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var bytes = new List<byte>();
            foreach (var t0 in tokens)
            {
                string t = t0;
                if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || t.StartsWith("$", StringComparison.Ordinal))
                    t = t.Substring(t[0] == '$' ? 1 : 2);
                if (t.EndsWith("h", StringComparison.OrdinalIgnoreCase) && t.Length > 1) t = t.Substring(0, t.Length - 1);
                if (t.Length == 0) continue;
                if (t.Length % 2 == 1)
                {
                    if (t.Length == 1) t = "0" + t;
                    else { error = Lang.T("“") + t0 + Lang.T("” has an odd number of hex digits"); return null; }
                }
                for (int i = 0; i < t.Length; i += 2)
                {
                    byte b;
                    if (!byte.TryParse(t.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                    { error = Lang.T("“") + t0 + Lang.T("” is not hex"); return null; }
                    bytes.Add(b);
                }
            }
            return bytes.ToArray();
        }

        public static byte[] AddCrc(byte[] d)
        {
            var r = new byte[d.Length + 2];
            Buffer.BlockCopy(d, 0, r, 0, d.Length);
            ushort c = Crc16.Compute(d, 0, d.Length);
            r[d.Length] = (byte)(c & 0xFF); r[d.Length + 1] = (byte)(c >> 8);
            return r;
        }

        public static byte[] AddMbap(byte[] unitAndPdu, ushort tid)
        {
            var r = new byte[unitAndPdu.Length + 6];
            r[0] = (byte)(tid >> 8); r[1] = (byte)tid;
            r[4] = (byte)(unitAndPdu.Length >> 8); r[5] = (byte)unitAndPdu.Length;
            Buffer.BlockCopy(unitAndPdu, 0, r, 6, unitAndPdu.Length);
            return r;
        }

        // ================= formatted text (for the parser) =================

        public static string Format(MbFrame f, int index)
        {
            var sb = new StringBuilder();
            sb.Append(f.Valid ? "✓ " : "✗ ").Append("#").Append(index).Append("  ").Append(f.Summary).Append("\r\n");
            int w = 2;
            foreach (var x in f.Fields) w = Math.Max(w, Math.Min(26, x.Hex.Length));
            foreach (var x in f.Fields)
            {
                string h = x.Hex;
                if (h.Length > 26)
                {
                    // long values: hex on separate lines
                    sb.Append("     ").Append(x.Bad ? "✗ " : "  ").Append(x.Text).Append("\r\n");
                    for (int i = 0; i < h.Length; i += 48)
                        sb.Append("       ").Append(h.Substring(i, Math.Min(48, h.Length - i)).Trim()).Append("\r\n");
                    continue;
                }
                sb.Append("     ").Append(h.PadRight(w)).Append("   ").Append(x.Bad ? "✗ " : "").Append(x.Text).Append("\r\n");
            }
            return sb.ToString();
        }
    }
}
