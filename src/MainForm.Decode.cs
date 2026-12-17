using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // „Interpretează valoarea citită”: aceleași registre arătate în toate tipurile și ordinile posibile.
    // Click pe varianta care arată plauzibil (ex. 230.4 V în loc de 1.2E-38) și rândul trece pe ea.
    public partial class MainForm
    {
        void FillDecodeMenu(ToolStripMenuItem mi, Tag t)
        {
            mi.DropDownItems.Clear();
            if (t == null) { mi.Enabled = false; mi.Text = "Interpretează valoarea citită (alege un singur rând)"; return; }
            if (AreaInfo.IsBit(t.Area) || t.Raw == null || !t.HasValue || t.Error)
            {
                mi.Enabled = false;
                mi.Text = AreaInfo.IsBit(t.Area) ? "Interpretează valoarea citită (nu la biți)" : "Interpretează valoarea citită (citește întâi rândul)";
                return;
            }
            mi.Enabled = true;
            mi.Text = "Interpretează valoarea citită  (" + t.RawText + ")";
            var raw = (ushort[])t.Raw.Clone();
            int n = raw.Length;
            DataType[] types = n == 1 ? new[] { DataType.Int16, DataType.UInt16, DataType.Hex16, DataType.Bin16 }
                             : n == 2 ? new[] { DataType.Float32, DataType.Int32, DataType.UInt32 }
                             : new[] { DataType.Float64, DataType.Int64, DataType.UInt64 };
            var head = new ToolStripMenuItem("Aceiași octeți, citiți altfel" + (t.Scale != 1 ? " (cu scala " + Codec.Fmt(t.Scale) + ")" : "") + " – click alege:") { Enabled = false };
            mi.DropDownItems.Add(head);
            var bold = new Font(mi.Font, FontStyle.Bold);
            foreach (var type in types)
            {
                foreach (var order in Codec.OrdersFor(type))
                {
                    string txt;
                    double v = Codec.Decode(raw, 0, type, order, t.Scale, out txt);
                    // valoarea apare aliniată în dreapta (în locul scurtăturii de tastatură)
                    var it = new ToolStripMenuItem(Codec.Name(type) + "  " + Codec.OrderLabel(type, order))
                    {
                        Checked = t.Type == type && Codec.Normalize(t.Type, t.Order) == order,
                        ShortcutKeyDisplayString = "= " + txt + (t.Unit.Length > 0 ? " " + t.Unit : ""),
                        ShowShortcutKeys = true
                    };
                    if ((type == DataType.Float32 || type == DataType.Float64) && Plausible(v / (t.Scale == 0 ? 1 : t.Scale))) it.Font = bold;
                    var tt = type; var oo = order;
                    it.Click += (s, e) => ApplyInterpretation(t, tt, oo);
                    mi.DropDownItems.Add(it);
                }
                mi.DropDownItems.Add(new ToolStripSeparator());
            }
            if (n >= 2)
            {
                var parts = new List<string>();
                for (int i = 0; i < n; i++) parts.Add(raw[i].ToString(CultureInfo.InvariantCulture) + " (" + (short)raw[i] + ")");
                mi.DropDownItems.Add(new ToolStripMenuItem("Registre separat: " + string.Join("  /  ", parts.ToArray())) { Enabled = false });
            }
            mi.DropDownItems.Add(new ToolStripMenuItem("Cu aldin: variantele float cu valori plauzibile") { Enabled = false });
        }

        // float „normal”: nici zgomot de tip 1E-38, nici 1E+30
        static bool Plausible(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return false;
            double a = Math.Abs(v);
            return a == 0 || (a >= 1e-4 && a <= 1e9);
        }

        void ApplyInterpretation(Tag t, DataType type, WordOrder order)
        {
            PushUndo("Interpretare " + Codec.Name(type) + " " + Codec.OrderLabel(type, order) + " – " + t.DisplayName);
            t.Type = type;
            t.Order = order;
            if (t.Raw != null && t.Raw.Length == Codec.Words(type))
            {
                string txt;
                t.Value = Codec.Decode(t.Raw, 0, type, order, t.Scale, out txt);
                t.ValueText = txt;
                t.ResetMinMax();
            }
            RebuildKeepSelection(new List<Tag> { t });
            SetHint(t.DisplayName + " citit acum ca " + Codec.Name(type) + " " + Codec.OrderLabel(type, order) + " = " + t.ValueText + "  (Ctrl+Z = anulează)");
        }
    }
}
