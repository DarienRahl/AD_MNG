using AdMng.Core.Sheets;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The spreadsheet editor over selected objects (docs/dev/p3-sheet-editor.md): the window, its marks and what the status
    /// line says. The findings of its cells and plans are <c>Issue.&lt;code&gt;</c>.
    /// </summary>
    public static class Sheet
    {
        /// <summary><em>Edytuj w arkuszu…</em> (palette <c>object.sheetEditor</c>, Action menu and list context menu).</summary>
        public const string Command = "Sheet.Command";

        /// <summary>Why the command is disabled.</summary>
        public const string CommandDisabled = "Sheet.CommandDisabled";

        /// <summary>{0} selected rows that were not read yet and are left out.</summary>
        public const string SkippedLoading = "Sheet.SkippedLoading";

        /// <summary><em>Edycja w arkuszu</em>: the window.</summary>
        public const string Title = "Sheet.Title";

        public const string NameColumn = "Sheet.NameColumn";

        // The controls of the window.
        public const string AttributeLabel = "Sheet.AttributeLabel";
        public const string AddColumn = "Sheet.AddColumn";
        public const string RemoveColumn = "Sheet.RemoveColumn";
        public const string Paste = "Sheet.Paste";
        public const string Copy = "Sheet.Copy";
        public const string FillDown = "Sheet.FillDown";
        public const string Clear = "Sheet.Clear";
        public const string Revert = "Sheet.Revert";
        public const string KeepMine = "Sheet.KeepMine";
        public const string Undo = "Sheet.Undo";
        public const string Redo = "Sheet.Redo";
        public const string Reload = "Sheet.Reload";
        public const string Next = "Sheet.Next";
        public const string Back = "Sheet.Back";

        // Reading.
        public const string Reading = "Sheet.Reading";

        /// <summary><em>Odczytywanie obiektów: {0}…</em> – {0} "100 z 400".</summary>
        public const string ReadingProgress = "Sheet.ReadingProgress";

        public const string ReadingAgain = "Sheet.ReadingAgain";

        /// <summary>{0} "100 z 400".</summary>
        public const string ReadingAgainProgress = "Sheet.ReadingAgainProgress";

        /// <summary>{0} the column's name.</summary>
        public const string ReadingColumn = "Sheet.ReadingColumn";

        public const string ReadStopped = "Sheet.ReadStopped";

        /// <summary>The lead of why the objects could not be read.</summary>
        public const string ReadFailed = "Sheet.ReadFailed";

        public const string ReadAgain = "Sheet.ReadAgain";
        public const string ReloadStopped = "Sheet.ReloadStopped";
        public const string ReloadFailed = "Sheet.ReloadFailed";
        public const string Reloaded = "Sheet.Reloaded";

        /// <summary>{0} rows that are gone.</summary>
        public const string RowsGone = "Sheet.RowsGone";

        /// <summary>{0} cells in conflict after a reload.</summary>
        public const string ConflictsFound = "Sheet.ConflictsFound";

        /// <summary>{0} the column's name.</summary>
        public const string ColumnAdded = "Sheet.ColumnAdded";

        /// <summary>{0} objects that were not found.</summary>
        public const string ColumnNotRead = "Sheet.ColumnNotRead";

        public const string ColumnStopped = "Sheet.ColumnStopped";

        /// <summary>{0} the column's name.</summary>
        public const string ColumnFailed = "Sheet.ColumnFailed";

        /// <summary>{0} the column's name, {1} its changed cells.</summary>
        public const string RemoveColumnQuestion = "Sheet.RemoveColumnQuestion";

        // The status line at rest.
        public const string Rows = "Sheet.Status.Rows";

        /// <summary>{0} changed cells, {1} their objects.</summary>
        public const string Changed = "Sheet.Status.Changed";

        public const string Invalid = "Sheet.Status.Invalid";
        public const string Conflicts = "Sheet.Status.Conflicts";
        public const string ToCheck = "Sheet.Status.ToCheck";
        public const string LeftOut = "Sheet.Status.LeftOut";

        /// <summary>{0} the most rows, {1} names not read.</summary>
        public const string OverLimit = "Sheet.Status.OverLimit";

        public const string NoRows = "Sheet.NoRows";

        // Tool tips of cells.
        public const string NoValue = "Sheet.Tip.NoValue";

        /// <summary>{0} the value as read.</summary>
        public const string TipChanged = "Sheet.Tip.Changed";

        /// <summary>{0} the value in the directory.</summary>
        public const string TipConflict = "Sheet.Tip.Conflict";

        public const string TipCheck = "Sheet.Tip.Check";

        // Paste and copy.
        public const string SelectCells = "Sheet.SelectCells";
        public const string ClipboardEmpty = "Sheet.ClipboardEmpty";
        public const string Pasted = "Sheet.Paste.Written";
        public const string PasteNothing = "Sheet.Paste.Nothing";
        public const string PasteReadOnly = "Sheet.Paste.ReadOnly";
        public const string PasteExcelErrors = "Sheet.Paste.ExcelErrors";
        public const string PasteTooLong = "Sheet.Paste.TooLong";
        public const string PasteOutside = "Sheet.Paste.Outside";
        public const string PasteScientific = "Sheet.Paste.Scientific";

        /// <summary>{0} the 1-based row whose name differs.</summary>
        public const string PasteMismatch = "Sheet.Paste.Mismatch";

        /// <summary>{0} cells copied.</summary>
        public const string Copied = "Sheet.Copied";

        // Next and the preview.
        public const string Checking = "Sheet.Checking";

        /// <summary>{0} "1 z 3".</summary>
        public const string CheckingProgress = "Sheet.CheckingProgress";

        public const string CheckStopped = "Sheet.CheckStopped";
        public const string CheckFailed = "Sheet.CheckFailed";
        public const string NothingToChange = "Sheet.NothingToChange";

        /// <summary>The title of the change plan: {0} objects.</summary>
        public const string PlanTitle = "Sheet.PlanTitle";

        public const string ErrorsNote = "Sheet.ErrorsNote";
        public const string ChangedNote = "Sheet.ChangedNote";
        public const string MailNote = "Sheet.MailNote";

        /// <summary>{0} changed cells that closing drops.</summary>
        public const string CloseQuestion = "Sheet.CloseQuestion";

        // Why a cell cannot be edited.
        public const string ReadOnlyNotAllowed = "Sheet.ReadOnly.NotAllowed";
        public const string ReadOnlyMultipleValues = "Sheet.ReadOnly.MultipleValues";
        public const string ReadOnlyComputerLogon = "Sheet.ReadOnly.ComputerLogon";
        public const string ReadOnlyNotRead = "Sheet.ReadOnly.NotRead";

        /// <summary>The text of why a cell cannot be edited, or null when it can (and for the name column, which needs none).</summary>
        public static string? ReadOnlyKey(SheetReadOnlyReason reason) => reason switch
        {
            SheetReadOnlyReason.NotAllowed => ReadOnlyNotAllowed,
            SheetReadOnlyReason.MultipleValues => ReadOnlyMultipleValues,
            SheetReadOnlyReason.ComputerLogon => ReadOnlyComputerLogon,
            SheetReadOnlyReason.NotRead => ReadOnlyNotRead,
            _ => null,
        };
    }
}
