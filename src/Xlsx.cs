using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ModbusScanner
{
    // Scriitor XLSX minimal, același ca în aplicația „Xinje Modbus” (export „Harta registri”).
    // ---------- scriitor XLSX minimal (fără biblioteci externe) ----------
    public class XlsxSheet
    {
        public const int SDefault = 0, SHead = 1, SSec = 2, SSecLeft = 3, SSecRight = 4, SData = 5, SSpacer = 6, SLeft = 7, STitle = 8;
        readonly SortedDictionary<int, SortedDictionary<int, string>> cells = new SortedDictionary<int, SortedDictionary<int, string>>();
        readonly List<string> merges = new List<string>();

        static string Col(int c) { string s = ""; while (c > 0) { int m = (c - 1) % 26; s = (char)('A' + m) + s; c = (c - 1) / 26; } return s; }
        static string X(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s ?? "")
            {
                if (ch == '&') sb.Append("&amp;"); else if (ch == '<') sb.Append("&lt;"); else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') { }
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        SortedDictionary<int, string> Row(int r)
        {
            SortedDictionary<int, string> d;
            if (!cells.TryGetValue(r, out d)) { d = new SortedDictionary<int, string>(); cells[r] = d; }
            return d;
        }

        public void Cell(int r, int c, string text, int style)
        {
            string a = Col(c) + r;
            Row(r)[c] = string.IsNullOrEmpty(text)
                ? "<c r=\"" + a + "\" s=\"" + style + "\"/>"
                : "<c r=\"" + a + "\" s=\"" + style + "\" t=\"inlineStr\"><is><t xml:space=\"preserve\">" + X(text) + "</t></is></c>";
        }

        public void Num(int r, int c, long v, int style)
        {
            Row(r)[c] = "<c r=\"" + Col(c) + r + "\" s=\"" + style + "\"><v>" + v.ToString(CultureInfo.InvariantCulture) + "</v></c>";
        }

        public void NumD(int r, int c, double v, int style)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { Cell(r, c, v.ToString(CultureInfo.InvariantCulture), style); return; }
            Row(r)[c] = "<c r=\"" + Col(c) + r + "\" s=\"" + style + "\"><v>" + v.ToString("R", CultureInfo.InvariantCulture) + "</v></c>";
        }

        public void Merge(string range) { merges.Add(range); }

        public void Save(string path, string sheetName, double[] widths, string freezeAt)
        {
            var sh = new StringBuilder();
            sh.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sh.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sh.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"2\" topLeftCell=\"" + freezeAt + "\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            sh.Append("<sheetFormatPr defaultRowHeight=\"15\"/><cols>");
            for (int i = 0; i < widths.Length; i++)
                sh.Append("<col min=\"" + (i + 1) + "\" max=\"" + (i + 1) + "\" width=\"" + widths[i].ToString(CultureInfo.InvariantCulture) + "\" customWidth=\"1\"/>");
            sh.Append("</cols><sheetData>");
            foreach (var kv in cells)
            {
                sh.Append("<row r=\"" + kv.Key + "\">");
                foreach (var c in kv.Value) sh.Append(c.Value);
                sh.Append("</row>");
            }
            sh.Append("</sheetData>");
            if (merges.Count > 0)
            {
                sh.Append("<mergeCells count=\"" + merges.Count + "\">");
                foreach (var m in merges) sh.Append("<mergeCell ref=\"" + m + "\"/>");
                sh.Append("</mergeCells>");
            }
            sh.Append("<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>");
            sh.Append("<pageSetup orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/>");
            sh.Append("</worksheet>");

            // stiluri: Roboto 9, centrat; antet și secțiuni gri BFBFBF, bold
            const string font = "<font><sz val=\"9\"/><color rgb=\"FF000000\"/><name val=\"Roboto\"/><family val=\"2\"/></font>";
            const string fontB = "<font><b/><sz val=\"9\"/><color rgb=\"FF000000\"/><name val=\"Roboto\"/><family val=\"2\"/></font>";
            string styles =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<fonts count=\"2\">" + font + fontB + "</fonts>" +
                "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
                "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFBFBFBF\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
                "<borders count=\"4\">" +
                "<border><left/><right/><top/><bottom/><diagonal/></border>" +
                "<border><left/><right/><top style=\"thin\"><color auto=\"1\"/></top><bottom style=\"thin\"><color auto=\"1\"/></bottom><diagonal/></border>" +
                "<border><left style=\"thin\"><color auto=\"1\"/></left><right/><top style=\"thin\"><color auto=\"1\"/></top><bottom style=\"thin\"><color auto=\"1\"/></bottom><diagonal/></border>" +
                "<border><left/><right style=\"thin\"><color auto=\"1\"/></right><top style=\"thin\"><color auto=\"1\"/></top><bottom style=\"thin\"><color auto=\"1\"/></bottom><diagonal/></border>" +
                "</borders>" +
                "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                "<cellXfs count=\"9\">" +
                Xf(0, 0, 0) +   // 0 implicit
                Xf(1, 2, 0) +   // 1 antet
                Xf(1, 2, 1) +   // 2 secțiune
                Xf(1, 2, 2) +   // 3 secțiune, margine stânga
                Xf(1, 2, 3) +   // 4 secțiune, margine dreapta
                Xf(0, 0, 0) +   // 5 date
                Xf(1, 2, 0) +   // 6 coloană despărțitoare gri
                XfLeft(0) +     // 7 date aliniate la stânga (nume)
                XfLeft(1) +     // 8 titlu, bold, la stânga
                "</cellXfs>" +
                "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                "</styleSheet>";

            string workbook =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                "<sheets><sheet name=\"" + X(sheetName) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";
            string wbRels =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
                "</Relationships>";
            string rels =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>";
            string types =
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
                "</Types>";

            var zip = new ZipWriter();
            zip.Add("[Content_Types].xml", types);
            zip.Add("_rels/.rels", rels);
            zip.Add("xl/workbook.xml", workbook);
            zip.Add("xl/_rels/workbook.xml.rels", wbRels);
            zip.Add("xl/styles.xml", styles);
            zip.Add("xl/worksheets/sheet1.xml", sh.ToString());
            File.WriteAllBytes(path, zip.ToArray());
        }

        static string XfLeft(int font)
        {
            return "<xf numFmtId=\"0\" fontId=\"" + font + "\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>";
        }

        static string Xf(int font, int fill, int border)
        {
            return "<xf numFmtId=\"0\" fontId=\"" + font + "\" fillId=\"" + fill + "\" borderId=\"" + border + "\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>";
        }
    }

    // arhivă ZIP simplă (fără compresie) – suficientă pentru XLSX; .NET 4.0 nu are ZipArchive
    class ZipWriter
    {
        readonly MemoryStream data = new MemoryStream();
        readonly MemoryStream dir = new MemoryStream();
        int count;
        static uint[] crcTable;

        static uint Crc(byte[] b)
        {
            if (crcTable == null)
            {
                crcTable = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; crcTable[i] = c; }
            }
            uint crc = 0xFFFFFFFFu;
            foreach (var x in b) crc = crcTable[(crc ^ x) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static void W16(Stream s, int v) { s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); }
        static void W32(Stream s, uint v) { W16(s, (int)(v & 0xFFFF)); W16(s, (int)(v >> 16)); }

        public void Add(string name, string text) { Add(name, new UTF8Encoding(false).GetBytes(text)); }

        public void Add(string name, byte[] content)
        {
            var nb = Encoding.UTF8.GetBytes(name);
            uint crc = Crc(content);
            uint offset = (uint)data.Length;
            var now = DateTime.Now;
            int dosTime = (now.Hour << 11) | (now.Minute << 5) | (now.Second / 2);
            int dosDate = ((now.Year - 1980) << 9) | (now.Month << 5) | now.Day;

            W32(data, 0x04034b50); W16(data, 20); W16(data, 0x0800); W16(data, 0);
            W16(data, dosTime); W16(data, dosDate); W32(data, crc); W32(data, (uint)content.Length); W32(data, (uint)content.Length);
            W16(data, nb.Length); W16(data, 0); data.Write(nb, 0, nb.Length); data.Write(content, 0, content.Length);

            W32(dir, 0x02014b50); W16(dir, 20); W16(dir, 20); W16(dir, 0x0800); W16(dir, 0);
            W16(dir, dosTime); W16(dir, dosDate); W32(dir, crc); W32(dir, (uint)content.Length); W32(dir, (uint)content.Length);
            W16(dir, nb.Length); W16(dir, 0); W16(dir, 0); W16(dir, 0); W16(dir, 0); W32(dir, 0); W32(dir, offset);
            dir.Write(nb, 0, nb.Length);
            count++;
        }

        public byte[] ToArray()
        {
            var o = new MemoryStream();
            data.WriteTo(o);
            uint dirOff = (uint)o.Length;
            dir.WriteTo(o);
            W32(o, 0x06054b50); W16(o, 0); W16(o, 0); W16(o, count); W16(o, count);
            W32(o, (uint)dir.Length); W32(o, dirOff); W16(o, 0);
            return o.ToArray();
        }
    }
}
