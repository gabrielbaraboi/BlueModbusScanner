using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Undo / Redo for the Read / write list (Ctrl+Z / Ctrl+Y).
    // Each step keeps the list of rows, in order, with the definition of each. Rows keep their identity,
    // so after Undo the chart series and the last values read stay in place.
    public partial class MainForm
    {
        class UndoStep
        {
            public string What;
            public List<KeyValuePair<Tag, Tag>> Items;   // the row in the list + a copy of its definition
        }

        readonly List<UndoStep> undo = new List<UndoStep>(), redo = new List<UndoStep>();
        const int UndoMax = 100;

        UndoStep CaptureUndo(string what)
        {
            var step = new UndoStep { What = what, Items = new List<KeyValuePair<Tag, Tag>>() };
            lock (tagsLock) foreach (var t in tags) step.Items.Add(new KeyValuePair<Tag, Tag>(t, t.CloneDef()));
            return step;
        }

        // called BEFORE any change of the list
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
            if (undo.Count == 0) { Notify(Lang.T("Nothing left to undo."), Lv.Info, false); return; }
            grid.EndEdit();
            var step = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            redo.Add(CaptureUndo(step.What));
            Restore(step);
            Notify(Lang.T("Undone: ") + step.What + Lang.T("   (Ctrl+Y = redo)"));
        }

        void Redo()
        {
            if (redo.Count == 0) { Notify(Lang.T("Nothing left to redo."), Lv.Info, false); return; }
            grid.EndEdit();
            var step = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            undo.Add(CaptureUndo(step.What));
            Restore(step);
            Notify(Lang.T("Redone: ") + step.What);
        }

        string UndoText { get { return undo.Count > 0 ? undo[undo.Count - 1].What : null; } }
        string RedoText { get { return redo.Count > 0 ? redo[redo.Count - 1].What : null; } }
    }
}
