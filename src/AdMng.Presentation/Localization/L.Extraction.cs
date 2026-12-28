namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The window that extracts values from many objects (phase 4, docs/dev/p4-extract-values.md): its title, the words of the
    /// sources, formats and recipes, the status messages and the session log entry. A text may name an attribute or a recipe;
    /// nothing here holds a value read from the directory.
    /// </summary>
    public static class Extraction
    {
        public const string WindowTitle = "Extraction.WindowTitle";

        public const string SourceContainer = "Extraction.Source.Container";
        public const string SourceSavedView = "Extraction.Source.SavedView";
        public const string SourceGroup = "Extraction.Source.Group";
        public const string SourceSelection = "Extraction.Source.Selection";

        public const string NotChosen = "Extraction.NotChosen";

        /// <summary>{0} = number of objects selected when the window was opened.</summary>
        public const string SelectionCount = "Extraction.SelectionCount";

        public const string MissingView = "Extraction.MissingView";
        public const string MissingFilter = "Extraction.MissingFilter";
        public const string OtherDomains = "Extraction.OtherDomains";

        public const string NoContainer = "Extraction.Refusal.NoContainer";
        public const string NoGroup = "Extraction.Refusal.NoGroup";
        public const string NoSelection = "Extraction.Refusal.NoSelection";
        public const string ViewMissing = "Extraction.Refusal.ViewMissing";
        public const string FilterMissing = "Extraction.Refusal.FilterMissing";

        /// <summary>{0} = names of the saved filters.</summary>
        public const string FilterInvalid = "Extraction.Refusal.FilterInvalid";

        /// <summary>{0} = attribute name.</summary>
        public const string ColumnUnavailable = "Extraction.Refusal.ColumnUnavailable";

        public const string NoDomainName = "Extraction.Refusal.NoDomainName";
        public const string NoTypes = "Extraction.Refusal.NoTypes";
        public const string NoColumns = "Extraction.Refusal.NoColumns";

        /// <summary>{0} = column name.</summary>
        public const string DuplicateColumn = "Extraction.DuplicateColumn";

        public const string Reading = "Extraction.Reading";

        /// <summary>{0} = objects read so far.</summary>
        public const string ReadingCount = "Extraction.ReadingCount";

        /// <summary>{0} = objects read.</summary>
        public const string ReadDone = "Extraction.ReadDone";

        public const string ReadStopped = "Extraction.ReadStopped";
        public const string ReadFailed = "Extraction.ReadFailed";

        /// <summary>The choices changed after the read.</summary>
        public const string Outdated = "Extraction.Outdated";

        /// <summary>{0} = objects, {1} = rows, {2} = rows without a value, {3} = repeated rows.</summary>
        public const string Counts = "Extraction.Counts";

        /// <summary>{0} = selected objects that were not read.</summary>
        public const string NotIncluded = "Extraction.NotIncluded";

        public const string NothingToExtract = "Extraction.NothingToExtract";

        public const string NoEnabledAccount = "Extraction.NoEnabledAccount";

        /// <summary>{0} = values that contain the separator.</summary>
        public const string SeparatorInValues = "Extraction.SeparatorInValues";

        public const string ListNeedsOneColumn = "Extraction.ListNeedsOneColumn";
        public const string SeparatorMissing = "Extraction.SeparatorMissing";

        /// <summary>{0} = part, {1} = parts.</summary>
        public const string CopyPart = "Extraction.CopyPart";

        /// <summary>{0} = part, {1} = parts, {2} = rows of the part.</summary>
        public const string CopiedPart = "Extraction.CopiedPart";

        public const string SaveTitle = "Extraction.SaveTitle";
        public const string TextFiles = "Extraction.TextFiles";
        public const string Saving = "Extraction.Saving";

        /// <summary>{0} = file name.</summary>
        public const string SaveStopped = "Extraction.SaveStopped";

        /// <summary>{0} = file name.</summary>
        public const string SaveStoppedLeft = "Extraction.SaveStoppedLeft";

        public const string SaveFailed = "Extraction.SaveFailed";

        /// <summary>The base of the default file name of a selection.</summary>
        public const string FileName = "Extraction.FileName";

        public const string FormatSemicolon = "Extraction.Format.SemicolonList";
        public const string FormatLines = "Extraction.Format.Lines";
        public const string FormatComma = "Extraction.Format.CommaList";
        public const string FormatCustom = "Extraction.Format.CustomList";
        public const string FormatTable = "Extraction.Format.Table";
        public const string FormatCsv = "Extraction.Format.Csv";

        public const string KeyNone = "Extraction.KeyNone";

        public const string RecipeNameMissing = "Extraction.Recipe.NameMissing";

        /// <summary>{0} = recipe name.</summary>
        public const string RecipeSaved = "Extraction.Recipe.Saved";

        /// <summary>{0} = most recipes kept.</summary>
        public const string RecipeLimit = "Extraction.Recipe.Limit";

        public const string DeleteRecipeTitle = "Extraction.Recipe.DeleteTitle";

        /// <summary>{0} = recipe name.</summary>
        public const string DeleteRecipeConfirm = "Extraction.Recipe.DeleteConfirm";

        public const string SessionLogAction = "Extraction.SessionLog.Action";

        /// <summary>{0} = objects, {1} = values, {2} = format.</summary>
        public const string SessionLogValue = "Extraction.SessionLog.Value";

        // The entry points (menus, the tree and the palette).

        /// <summary><em>Wyciągnij wartości…</em></summary>
        public const string Command = "Extraction.Command";

        /// <summary><em>Wyciągnij wartości członków grupy…</em>: the palette.</summary>
        public const string MembersCommand = "Extraction.MembersCommand";

        /// <summary><em>Wyciągnij wartości członków…</em>: the same command in the menu of a group.</summary>
        public const string MembersMenuCommand = "Extraction.MembersMenuCommand";

        /// <summary>{0} = rows of a virtual list that were still loading and so are not part of the selection.</summary>
        public const string SkippedLoading = "Extraction.SkippedLoading";

        // The window.

        public const string ViewSource = "Extraction.View.Source";
        public const string ViewSourceKind = "Extraction.View.SourceKind";
        public const string ViewObjectTypes = "Extraction.View.ObjectTypes";
        public const string ViewConditions = "Extraction.View.Conditions";
        public const string ViewColumns = "Extraction.View.Columns";
        public const string ViewRecipes = "Extraction.View.Recipes";
        public const string ViewFormat = "Extraction.View.Format";
        public const string ViewPreview = "Extraction.View.Preview";
        public const string ViewChooseContainer = "Extraction.View.ChooseContainer";
        public const string ViewScope = "Extraction.View.Scope";
        public const string ViewChooseGroup = "Extraction.View.ChooseGroup";
        public const string ViewNested = "Extraction.View.Nested";
        public const string ViewEnabledOnly = "Extraction.View.EnabledOnly";
        public const string ViewSuggested = "Extraction.View.Suggested";
        public const string ViewAttribute = "Extraction.View.Attribute";
        public const string ViewChosenColumns = "Extraction.View.ChosenColumns";
        public const string ViewOneRowPerValue = "Extraction.View.OneRowPerValue";
        public const string ViewSeparator = "Extraction.View.Separator";
        public const string ViewBatchSize = "Extraction.View.BatchSize";
        public const string ViewHeaders = "Extraction.View.Headers";
        public const string ViewCsvDelimiter = "Extraction.View.CsvDelimiter";
        public const string ViewKeyColumn = "Extraction.View.KeyColumn";
        public const string ViewNotRead = "Extraction.View.NotRead";
        public const string ViewRead = "Extraction.View.Read";
        public const string ViewSaveFile = "Extraction.View.SaveFile";
        public const string ViewRecipeList = "Extraction.View.RecipeList";
        public const string ViewRecipeName = "Extraction.View.RecipeName";
        public const string ViewSaveRecipe = "Extraction.View.SaveRecipe";
    }
}
