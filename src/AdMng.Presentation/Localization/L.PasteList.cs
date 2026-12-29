namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>"Paste a list" and the basket of objects (docs/dev/p3-paste-list.md 8).</summary>
    public static class PasteList
    {
        /// <summary><em>Wklej listę</em>: the window.</summary>
        public const string Title = "PasteList.Title";

        public const string OpenFileTitle = "PasteList.OpenFileTitle";
        public const string FileFilter = "PasteList.FileFilter";

        /// <summary>– {0} the file name (on screen only, never in a log).</summary>
        public const string FromFile = "PasteList.FromFile";

        /// <summary>– {0} the file name.</summary>
        public const string ReadingFile = "PasteList.ReadingFile";

        /// <summary>– {0} the largest size in MB.</summary>
        public const string FileTooLarge = "PasteList.FileTooLarge";

        public const string ReadFileFailed = "PasteList.ReadFileFailed";
        public const string NotAWorkbook = "PasteList.NotAWorkbook";
        public const string ClipboardEmpty = "PasteList.ClipboardEmpty";
        public const string EveryCell = "PasteList.EveryCell";

        /// <summary>A column without a header – {0} its Excel letter.</summary>
        public const string ColumnLetter = "PasteList.ColumnLetter";

        // What was left out of the input.
        public const string NoteRepeats = "PasteList.Note.Repeats";
        public const string NoteHeaderWord = "PasteList.Note.HeaderWord";

        /// <summary>– {0} the limit, {1} the number left out.</summary>
        public const string NoteDroppedEntries = "PasteList.Note.DroppedEntries";

        public const string NoteDroppedRows = "PasteList.Note.DroppedRows";
        public const string NoteDroppedColumns = "PasteList.Note.DroppedColumns";
        public const string NoteCutCells = "PasteList.Note.CutCells";
        public const string NotePasswordColumns = "PasteList.Note.PasswordColumns";
        public const string NoteErrorCells = "PasteList.Note.ErrorCells";
        public const string NoteHiddenRows = "PasteList.Note.HiddenRows";
        public const string NoteOtherSheets = "PasteList.Note.OtherSheets";

        /// <summary>– {0} the attribute names.</summary>
        public const string NoteConfidential = "PasteList.Note.Confidential";

        // What the list holds (ListContent).
        public const string ContentAutomatic = "PasteList.Content.Automatic";
        public const string ContentLogonName = "PasteList.Content.LogonName";
        public const string ContentUpn = "PasteList.Content.Upn";
        public const string ContentMail = "PasteList.Content.Mail";
        public const string ContentEmployeeId = "PasteList.Content.EmployeeId";
        public const string ContentName = "PasteList.Content.Name";
        public const string ContentDistinguishedName = "PasteList.Content.DistinguishedName";

        public const string Find = "PasteList.Find";

        /// <summary>– {0} the number of entries.</summary>
        public const string Finding = "PasteList.Finding";

        /// <summary>– {0} "50 of 300".</summary>
        public const string FindingProgress = "PasteList.FindingProgress";

        /// <summary>– {0} the entries left not checked.</summary>
        public const string FindStopped = "PasteList.FindStopped";

        public const string FindFailed = "PasteList.FindFailed";

        // Totals of the rows.
        public const string TotalEntries = "PasteList.Total.Entries";
        public const string TotalFound = "PasteList.Total.Found";
        public const string TotalAmbiguous = "PasteList.Total.Ambiguous";
        public const string TotalNotFound = "PasteList.Total.NotFound";
        public const string TotalNotValid = "PasteList.Total.NotValid";
        public const string TotalOtherDomain = "PasteList.Total.OtherDomain";
        public const string TotalNotChecked = "PasteList.Total.NotChecked";

        // The state of a row.
        public const string StateNotChecked = "PasteList.State.NotChecked";
        public const string StateFound = "PasteList.State.Found";
        public const string StateAmbiguous = "PasteList.State.Ambiguous";
        public const string StateNotFound = "PasteList.State.NotFound";
        public const string StateNotValid = "PasteList.State.NotValid";
        public const string StateOtherDomain = "PasteList.State.OtherDomain";

        /// <summary>– {0} how often the list holds the entry.</summary>
        public const string Repeat = "PasteList.Repeat";

        /// <summary>– {0} the candidates shown, {1} all matches.</summary>
        public const string CandidatesShown = "PasteList.CandidatesShown";

        /// <summary>– {0} the row number.</summary>
        public const string SameAsRow = "PasteList.SameAsRow";

        /// <summary>– {0} the attribute names.</summary>
        public const string MatchedBy = "PasteList.MatchedBy";

        /// <summary>– {0} the number added.</summary>
        public const string Added = "PasteList.Added";

        public const string AlreadyThere = "PasteList.AlreadyThere";

        /// <summary>– {0} the limit of the basket, {1} the number not added.</summary>
        public const string BasketFull = "PasteList.BasketFull";

        public const string Undecided = "PasteList.Undecided";

        /// <summary>What the confirmation of "Copy not found" names.</summary>
        public const string NotFoundLabel = "PasteList.NotFoundLabel";

        // Entry points and "Add to basket" (lists, search results and the paste list window).

        /// <summary><em>Wklej listę…</em>: the command that opens the window.</summary>
        public const string Command = "PasteList.Command";

        /// <summary><em>Dodaj do koszyka</em>: the command of lists and search results and the button of the window.</summary>
        public const string AddToBasketCommand = "PasteList.AddToBasket";

        /// <summary>Why <em>Add to basket</em> is off: the selection holds nothing it can take.</summary>
        public const string NothingSelected = "PasteList.NothingSelected";

        /// <summary>Objects of a selection that the basket refused – {0} their number.</summary>
        public const string Refused = "PasteList.Refused";

        /// <summary>Objects of a selection that no longer exist – {0} their number.</summary>
        public const string Missing = "PasteList.Missing";

        /// <summary>Rows of a virtual list that were still loading – {0} their number.</summary>
        public const string SkippedLoading = "PasteList.SkippedLoading";

        public const string AddFailed = "PasteList.AddFailed";

        // The window.
        public const string ListLabel = "PasteList.View.ListLabel";
        public const string ListHint = "PasteList.View.ListHint";
        public const string Paste = "PasteList.View.Paste";
        public const string LoadFile = "PasteList.View.LoadFile";
        public const string ColumnLabel = "PasteList.View.Column";
        public const string HeaderRow = "PasteList.View.HeaderRow";
        public const string ContentLabel = "PasteList.View.Content";
        public const string TypesLabel = "PasteList.View.Types";
        public const string CopyNotFound = "PasteList.View.CopyNotFound";

        /// <summary>– {0} the number of objects in the basket.</summary>
        public const string OpenBasket = "PasteList.View.OpenBasket";

        public const string EmptyHint = "PasteList.View.EmptyHint";
        public const string ColumnNumber = "PasteList.View.ColumnNumber";
        public const string ColumnEntry = "PasteList.View.ColumnEntry";
        public const string ColumnStatus = "PasteList.View.ColumnStatus";
        public const string ColumnObject = "PasteList.View.ColumnObject";

        /// <summary>The name a screen reader says for the rows (the list is shared with "Synchronise group members").</summary>
        public const string RowsName = "PasteList.View.Rows";
        public const string DisabledAccount = "PasteList.View.DisabledAccount";

        /// <summary>The basket window (docs/dev/p3-paste-list.md 6).</summary>
        public static class Basket
        {
            /// <summary><em>Koszyk</em>: the window.</summary>
            public const string Title = "PasteList.Basket.Title";

            public const string Empty = "PasteList.Basket.Empty";

            /// <summary>– {0} the number of objects.</summary>
            public const string Count = "PasteList.Basket.Count";

            public const string ClearTitle = "PasteList.Basket.ClearTitle";

            /// <summary>– {0} the number of objects.</summary>
            public const string ClearQuestion = "PasteList.Basket.ClearQuestion";

            public const string Refreshing = "PasteList.Basket.Refreshing";
            public const string RefreshStopped = "PasteList.Basket.RefreshStopped";
            public const string RefreshFailed = "PasteList.Basket.RefreshFailed";

            /// <summary>– {0} the number passed on.</summary>
            public const string Passed = "PasteList.Basket.Passed";

            public const string LeftOut = "PasteList.Basket.LeftOut";
            public const string Gone = "PasteList.Basket.Gone";
            public const string NothingToPass = "PasteList.Basket.NothingToPass";
            public const string ColumnDisabled = "PasteList.Basket.ColumnDisabled";

            /// <summary><em>Koszyk…</em>: the command that opens the window.</summary>
            public const string Command = "PasteList.Basket.Command";

            public const string EmptyHint = "PasteList.Basket.EmptyHint";
            public const string ColumnDepartment = "PasteList.Basket.ColumnDepartment";
            public const string ColumnEmployeeId = "PasteList.Basket.ColumnEmployeeId";
        }
    }
}
