using AdMng.Core.PasteList;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.PasteList;

/// <summary>
/// What reading a pasted or loaded list left out, and the attributes that are not searched (docs/dev/p3-paste-list.md 3):
/// the sentences under a list in "Paste a list" and in the membership report. Counts and attribute names only.
/// </summary>
internal static class PasteListNotes
{
    /// <param name="localizer">Texts of the window.</param>
    /// <param name="read">The entries of the list as read; null before the first read.</param>
    /// <param name="confidential">The attributes of the lookup that are confidential in this forest.</param>
    /// <param name="schema">The schema of the window, for the names of the attributes.</param>
    public static IReadOnlyList<string> For(ILocalizer localizer, ListEntries? read, IReadOnlyList<string> confidential, ISchemaCatalog? schema)
    {
        var notes = new List<string>();
        if (read is not null)
        {
            Add(L.PasteList.NoteRepeats, read.Entries.Sum(e => e.Count - 1));
            if (read.HeaderWordDropped)
            {
                notes.Add(localizer[L.PasteList.NoteHeaderWord]);
            }

            if (read.DroppedEntries > 0)
            {
                notes.Add(localizer.Format(L.PasteList.NoteDroppedEntries, ListInput.MaxEntries, read.DroppedEntries));
            }

            Add(L.PasteList.NoteDroppedRows, read.DroppedRows);
            Add(L.PasteList.NoteDroppedColumns, read.DroppedColumns);
            Add(L.PasteList.NoteCutCells, read.CutCells);
            Add(L.PasteList.NotePasswordColumns, read.PasswordColumns);
            Add(L.PasteList.NoteErrorCells, read.ErrorCells);
            Add(L.PasteList.NoteHiddenRows, read.HiddenRows);
            Add(L.PasteList.NoteOtherSheets, read.OtherSheets);
        }

        if (confidential.Count > 0)
        {
            notes.Add(localizer.Format(
                L.PasteList.NoteConfidential, string.Join(", ", confidential.Select(a => localizer.AttributeName(a, schema)))));
        }

        return notes;

        void Add(string key, int count)
        {
            if (count > 0)
            {
                notes.Add(localizer.Format(key, count));
            }
        }
    }
}
