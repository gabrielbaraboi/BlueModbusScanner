using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Anulează / Refă pentru lista din Citire / scriere (Ctrl+Z / Ctrl+Y).
    // Fiecare pas ține lista de rânduri, în ordine, cu definiția fiecăruia. Rândurile își păstrează identitatea,
    // deci după Anulează seriile din grafic și ultimele valori citite rămân la locul lor.
    public partial class MainForm
    {
        class UndoStep
        {
            public string What;
            public List<KeyValuePair<Tag, Tag>> Items;   // rândul din listă + o copie a definiției lui
        }

        readonly List<UndoStep> undo = new List<UndoStep>(), redo = new List<UndoStep>();
        const int UndoMax = 100;

        UndoStep CaptureUndo(string what)
        {
            var step = new UndoStep { What = what, Items = new List<KeyValuePair<Tag, Tag>>() };
            lock (tagsLock) foreach (var t in tags) step.Items.Add(new KeyValuePair<Tag, Tag>(t, t.CloneDef()));
            return step;
        }

        // se cheamă ÎNAINTE de orice schimbare a listei
        void PushUndo(string what) { PushUndoStep(CaptureUndo(what)); }

        void PushUndoStep(UndoStep step)
        {
            undo.Add(step);
            if (undo.Count > UndoMax) undo.RemoveAt(0);
            redo.Clear();
            ListChanged();
        }

        void Restore(UndoStep step)
        {
            var list = new List<Tag>();
            foreach (var kv in step.Items)
            {
                var t = kv.Key;
                bool layout = !t.SameLayout(kv.Value);
                t.CopyDefFrom(kv.Value);
                if (layout) t.ResetRuntime();
                list.Add(t);
            }
            lock (tagsLock) { tags.Clear(); tags.AddRange(list); }
            RebuildGrid();
            ApplyFilter();
            ListChanged();
        }

        void Undo()
        {
            if (undo.Count == 0) { Notify("Nu mai am ce anula.", Lv.Info, false); return; }
            grid.EndEdit();
            var step = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            redo.Add(CaptureUndo(step.What));
            Restore(step);
            Notify("Anulat: " + step.What + "   (Ctrl+Y = refă)");
        }

        void Redo()
        {
            if (redo.Count == 0) { Notify("Nu mai am ce reface.", Lv.Info, false); return; }
            grid.EndEdit();
            var step = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            undo.Add(CaptureUndo(step.What));
            Restore(step);
            Notify("Refăcut: " + step.What);
        }

        string UndoText { get { return undo.Count > 0 ? undo[undo.Count - 1].What : null; } }
        string RedoText { get { return redo.Count > 0 ? redo[redo.Count - 1].What : null; } }
    }
}
