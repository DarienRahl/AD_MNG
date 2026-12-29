namespace AdMng.Presentation.Localization;

/// <summary>
/// Resource keys of <c>Resources/Strings*.resx</c>. Use these constants (never string literals) so a unit test can
/// verify that every key exists in both languages. Dynamic key families (enum names, issue codes, attributes) are
/// built by <see cref="DisplayNames"/>.
/// </summary>
public static partial class L
{
    public static class App
    {
        public const string Title = "App.Title";
        public const string ShortTitle = "App.ShortTitle";
    }

    public static class Common
    {
        public const string Ok = "Common.Ok";
        public const string Cancel = "Common.Cancel";
        public const string Apply = "Common.Apply";
        public const string Close = "Common.Close";
        public const string Save = "Common.Save";
        public const string Yes = "Common.Yes";
        public const string No = "Common.No";
        public const string Add = "Common.Add";
        public const string Remove = "Common.Remove";
        public const string Edit = "Common.Edit";
        public const string Delete = "Common.Delete";
        public const string Browse = "Common.Browse";
        public const string Copy = "Common.Copy";
        public const string Retry = "Common.Retry";
        public const string Next = "Common.Next";
        public const string Back = "Common.Back";
        public const string Finish = "Common.Finish";
        public const string Search = "Common.Search";
        public const string Filter = "Common.Filter";
        public const string Clear = "Common.Clear";
        public const string Stop = "Common.Stop";
        public const string Loading = "Common.Loading";
        public const string Unknown = "Common.Unknown";
        public const string NotSet = "Common.NotSet";
        public const string Name = "Common.Name";
        public const string Description = "Common.Description";
        public const string Error = "Common.Error";
        public const string Warning = "Common.Warning";
        public const string Information = "Common.Information";
        public const string MoveUp = "Common.MoveUp";
        public const string MoveDown = "Common.MoveDown";
        public const string ResetToDefault = "Common.ResetToDefault";
    }

    public static class Format
    {
        /// <summary>FILETIME "never/not set" sentinel (accountExpires, pwdLastSet = 0...).</summary>
        public const string Never = "Format.Never";
        public const string True = "Format.True";
        public const string False = "Format.False";
    }

    public static class Connect
    {
        public const string Title = "Connect.Title";
        public const string Subtitle = "Connect.Subtitle";
        public const string Profile = "Connect.Profile";
        public const string DeleteProfile = "Connect.DeleteProfile";
        public const string Domain = "Connect.Domain";
        public const string Server = "Connect.Server";
        public const string ServerAutomatic = "Connect.ServerAutomatic";
        public const string FindDomainControllers = "Connect.FindDomainControllers";
        public const string Authentication = "Connect.Authentication";
        public const string CurrentUserFormat = "Connect.CurrentUserFormat";
        public const string UserName = "Connect.UserName";
        public const string UserNameHint = "Connect.UserNameHint";
        public const string Password = "Connect.Password";
        public const string Security = "Connect.Security";
        public const string SaveProfile = "Connect.SaveProfile";
        public const string ProfileName = "Connect.ProfileName";
        public const string ConnectButton = "Connect.ConnectButton";
        public const string Connecting = "Connect.Connecting";
        public const string FindingDomainControllers = "Connect.FindingDomainControllers";
        public const string DomainControllersFound = "Connect.DomainControllersFound";
        public const string DomainRequired = "Connect.DomainRequired";
        public const string UserNameRequired = "Connect.UserNameRequired";
        public const string PasswordRequired = "Connect.PasswordRequired";
        public const string SimpleBindRequiresTls = "Connect.SimpleBindRequiresTls";
        public const string ProfileNameRequired = "Connect.ProfileNameRequired";
        public const string Site = "Connect.Site";
        public const string GlobalCatalog = "Connect.GlobalCatalog";
        public const string ReadOnlyDc = "Connect.ReadOnlyDc";
        public const string PasswordNeverStored = "Connect.PasswordNeverStored";
    }

    public static class Shell
    {
        public const string WindowTitleConnected = "Shell.WindowTitleConnected";

        /// <summary>{0} = the canonical path of the start container (N7) that could not be opened.</summary>
        public const string StartLocationNotOpened = "Shell.StartLocationNotOpened";

        /// <summary>{0} = domain, {1} = account (with the ordinal of a second identical window), {2} = app title.</summary>
        public const string WindowTitleConnection = "Shell.WindowTitleConnection";

        public const string MenuFile = "Shell.MenuFile";
        public const string MenuAction = "Shell.MenuAction";
        public const string MenuView = "Shell.MenuView";
        public const string MenuTools = "Shell.MenuTools";
        public const string MenuHelp = "Shell.MenuHelp";
        public const string MenuNew = "Shell.MenuNew";
        public const string ConnectedTo = "Shell.ConnectedTo";
        public const string BoundAs = "Shell.BoundAs";
        public const string Version = "Shell.Version";
        public const string VersionToolTip = "Shell.VersionToolTip";
        public const string PrivilegedIdentity = "Shell.PrivilegedIdentity";
        public const string AddressPlaceholder = "Shell.AddressPlaceholder";
        public const string AddressNotFound = "Shell.AddressNotFound";
        public const string SearchPlaceholder = "Shell.SearchPlaceholder";
        public const string ShowAllResults = "Shell.ShowAllResults";
        public const string NoResults = "Shell.NoResults";
        public const string DetailsPane = "Shell.DetailsPane";
        public const string NoSelection = "Shell.NoSelection";
        public const string CopiedDn = "Shell.CopiedDn";
        public const string DisconnectWhileRunning = "Shell.DisconnectWhileRunning";
        public const string CommandPalettePlaceholder = "Shell.CommandPalettePlaceholder";
        public const string Recent = "Shell.Recent";
    }

    public static class CommandCategories
    {
        public const string Object = "CommandCategories.Object";
        public const string Navigation = "CommandCategories.Navigation";
        public const string New = "CommandCategories.New";
        public const string View = "CommandCategories.View";
        public const string Tools = "CommandCategories.Tools";
        public const string Session = "CommandCategories.Session";
    }

    public static class Commands
    {
        /// <summary>"Nowe połączenie w nowym oknie…" (File menu, Ctrl+Shift+N, palette, badge menu).</summary>
        public const string NewConnectionWindow = "Commands.NewConnectionWindow";
        public const string Refresh = "Commands.Refresh";
        public const string Properties = "Commands.Properties";
        public const string Delete = "Commands.Delete";
        public const string Rename = "Commands.Rename";
        public const string Move = "Commands.Move";
        public const string Enable = "Commands.Enable";
        public const string Disable = "Commands.Disable";
        public const string Unlock = "Commands.Unlock";
        public const string ResetPassword = "Commands.ResetPassword";
        public const string AddToGroup = "Commands.AddToGroup";
        public const string BatchEdit = "Commands.BatchEdit";
        public const string CopyDn = "Commands.CopyDn";
        public const string NewUser = "Commands.NewUser";
        public const string NewGroup = "Commands.NewGroup";
        public const string NewOrganizationalUnit = "Commands.NewOrganizationalUnit";
        public const string NewComputer = "Commands.NewComputer";
        public const string NewContact = "Commands.NewContact";
        public const string Find = "Commands.Find";
        public const string QuickSearch = "Commands.QuickSearch";
        public const string Back = "Commands.Back";
        public const string Forward = "Commands.Forward";
        public const string Up = "Commands.Up";
        public const string GoToAddress = "Commands.GoToAddress";
        public const string NewTab = "Commands.NewTab";
        public const string OpenInNewTab = "Commands.OpenInNewTab";
        public const string CloseTab = "Commands.CloseTab";
        public const string ChooseColumns = "Commands.ChooseColumns";
        public const string ExportList = "Commands.ExportList";
        public const string PinContainer = "Commands.PinContainer";
        public const string UnpinContainer = "Commands.UnpinContainer";
        public const string SaveAsView = "Commands.SaveAsView";
        public const string EditView = "Commands.EditView";
        public const string DeleteView = "Commands.DeleteView";
        public const string ImportViews = "Commands.ImportViews";
        public const string ExportViews = "Commands.ExportViews";
        public const string ToggleAdvancedFeatures = "Commands.ToggleAdvancedFeatures";
        public const string ToggleDetailsPane = "Commands.ToggleDetailsPane";
        public const string CommandPalette = "Commands.CommandPalette";
        public const string SessionLog = "Commands.SessionLog";

        /// <summary>Tools menu, palette: the PowerShell window of track R.</summary>
        public const string PowerShell = "Commands.PowerShell";
        public const string Settings = "Commands.Settings";
        public const string Disconnect = "Commands.Disconnect";
        public const string ChangeDomainController = "Commands.ChangeDomainController";
        public const string CancelLoad = "Commands.CancelLoad";
        public const string ImportCsv = "Commands.ImportCsv";
        public const string RecycleBin = "Commands.RecycleBin";
        public const string AccountReview = "Commands.AccountReview";
        public const string SavedFilters = "Commands.SavedFilters";
        public const string Watchdog = "Commands.Watchdog";
        public const string WatchdogHistory = "Commands.WatchdogHistory";

        /// <summary>"Porównaj z obiektem w innym połączeniu…" (docs/dev/multi-window.md 8).</summary>
        public const string CompareWithConnection = "Commands.CompareWithConnection";
    }

    public static class Tree
    {
        public const string Views = "Tree.Views";
        public const string QuickFilters = "Tree.QuickFilters";
        public const string LoadFailed = "Tree.LoadFailed";
    }

    public static class Columns
    {
        public const string Name = "Columns.Name";
        public const string Type = "Columns.Type";
        public const string Location = "Columns.Location";
        public const string ChooserTitle = "Columns.ChooserTitle";
        public const string Available = "Columns.Available";
        public const string Selected = "Columns.Selected";
    }

    public static class List
    {
        public const string Loading = "List.Loading";
        public const string Partial = "List.Partial";
        public const string LoadSummary = "List.LoadSummary";
        public const string Selected = "List.Selected";
        public const string FilteringLoaded = "List.FilteringLoaded";
        public const string FilterMatches = "List.FilterMatches";
        public const string QuickFilterPlaceholder = "List.QuickFilterPlaceholder";
        public const string Empty = "List.Empty";

        /// <summary>What an empty list says when a filter hides every row (V2b-5b); the action clears the filter.</summary>
        public const string EmptyFiltered = "List.EmptyFiltered";
        public const string ClearFilter = "List.ClearFilter";
        public const string LocationDeleted = "List.LocationDeleted";
        public const string ServerFilters = "List.ServerFilters";
    }

    public static class Search
    {
        public const string TabTitle = "Search.TabTitle";
    }

    public static class Details
    {
        public const string State = "Details.State";
        public const string StateEnabled = "Details.StateEnabled";
        public const string StateDisabled = "Details.StateDisabled";
        public const string StateLocked = "Details.StateLocked";
        public const string PasswordExpires = "Details.PasswordExpires";
        public const string PasswordNeverExpires = "Details.PasswordNeverExpires";
        public const string MustChangePassword = "Details.MustChangePassword";
        public const string ManySelected = "Details.ManySelected";
        public const string ProtectedObject = "Details.ProtectedObject";
        public const string Path = "Details.Path";
        public const string DistinguishedName = "Details.DistinguishedName";
        public const string QuickActions = "Details.QuickActions";
    }

    public static class Delete
    {
        public const string ConfirmOne = "Delete.ConfirmOne";
        public const string ConfirmMany = "Delete.ConfirmMany";
        public const string SubtreeWarning = "Delete.SubtreeWarning";
        public const string TypeToConfirm = "Delete.TypeToConfirm";
    }

    public static class Move
    {
        public const string ConfirmDrop = "Move.ConfirmDrop";
        public const string InvalidTarget = "Move.InvalidTarget";
    }

    public static class Rename
    {
        public const string TooLong = "Rename.TooLong";
    }

    public static class Changes
    {
        public const string NothingToDo = "Changes.NothingToDo";
        public const string ContinueWithValid = "Changes.ContinueWithValid";
        public const string Succeeded = "Changes.Succeeded";
        public const string Cancelled = "Changes.Cancelled";
        public const string Failed = "Changes.Failed";
        public const string MoreIssues = "Changes.MoreIssues";
    }

    public static class Activity
    {
        public const string Title = "Activity.Title";
        public const string Running = "Activity.Running";
        public const string Progress = "Activity.Progress";
        public const string ProgressWithFailures = "Activity.ProgressWithFailures";
        public const string Completed = "Activity.Completed";
        public const string CompletedWithFailures = "Activity.CompletedWithFailures";
        public const string Cancelled = "Activity.Cancelled";
        public const string ClearFinished = "Activity.ClearFinished";
        public const string None = "Activity.None";
    }

    public static class Views
    {
        public const string NewViewTitle = "Views.NewViewTitle";
        public const string EditViewTitle = "Views.EditViewTitle";
        public const string Name = "Views.Name";
        public const string BaseDn = "Views.BaseDn";
        public const string Scope = "Views.Scope";
        public const string Filter = "Views.Filter";
        public const string FilterHint = "Views.FilterHint";
        public const string Test = "Views.Test";
        public const string Testing = "Views.Testing";
        public const string TestResult = "Views.TestResult";
        public const string InvalidFilter = "Views.InvalidFilter";
        public const string Saved = "Views.Saved";
        public const string DeleteTitle = "Views.DeleteTitle";
        public const string DeleteConfirm = "Views.DeleteConfirm";
        public const string Pinned = "Views.Pinned";
        public const string ExportTitle = "Views.ExportTitle";
        public const string ImportTitle = "Views.ImportTitle";
        public const string Exported = "Views.Exported";
        public const string Imported = "Views.Imported";
        public const string InvalidFile = "Views.InvalidFile";
    }

    public static class Files
    {
        public const string CsvFilter = "Files.CsvFilter";
        public const string JsonFilter = "Files.JsonFilter";
        public const string Exported = "Files.Exported";

        /// <summary>{0} = headers of the list columns that hold secret values.</summary>
        public const string ExportSecretColumns = "Files.ExportSecretColumns";
    }

    public static class Errors
    {
        public const string Title = "Errors.Title";
        public const string Cancelled = "Errors.Cancelled";
        public const string Conflict = "Errors.Conflict";
        public const string Unexpected = "Errors.Unexpected";
        public const string File = "Errors.File";
        public const string NotConnected = "Errors.NotConnected";
        public const string AccountLockedOut = "Errors.AccountLockedOut";
        public const string AccountDisabled = "Errors.AccountDisabled";
        public const string AccountExpired = "Errors.AccountExpired";
        public const string PasswordExpired = "Errors.PasswordExpired";
        public const string MustChangePassword = "Errors.MustChangePassword";
        public const string InvalidLogonHours = "Errors.InvalidLogonHours";
        public const string InvalidWorkstation = "Errors.InvalidWorkstation";
        public const string ParentNotRestored = "Errors.ParentNotRestored";
    }

    public static class Hints
    {
        public const string InvalidCredentials = "Hints.InvalidCredentials";
        public const string AccountRestriction = "Hints.AccountRestriction";
        public const string ChangePassword = "Hints.ChangePassword";
        public const string ServerUnavailable = "Hints.ServerUnavailable";
        public const string StrongAuthRequired = "Hints.StrongAuthRequired";
        public const string UnwillingToPerform = "Hints.UnwillingToPerform";
    }

    /// <summary>Property sheet tabs (ADUC names and order), shared with the property sheet view models.</summary>
    public static class Pages
    {
        public const string General = "Pages.General";
        public const string Address = "Pages.Address";
        public const string Account = "Pages.Account";
        public const string Profile = "Pages.Profile";
        public const string Telephones = "Pages.Telephones";
        public const string Organization = "Pages.Organization";
        public const string MemberOf = "Pages.MemberOf";
        public const string Members = "Pages.Members";
        public const string EmailAddresses = "Pages.EmailAddresses";
        public const string Object = "Pages.Object";
        public const string AttributeEditor = "Pages.AttributeEditor";
        public const string OperatingSystem = "Pages.OperatingSystem";
        public const string Delegation = "Pages.Delegation";
        public const string Location = "Pages.Location";
        public const string ManagedBy = "Pages.ManagedBy";
        public const string DialIn = "Pages.DialIn";
        public const string UnixAttributes = "Pages.UnixAttributes";
        public const string PasswordReplication = "Pages.PasswordReplication";
    }

    public static class Settings
    {
        public const string Title = "Settings.Title";

        /// <summary>The settings window title: the settings are shared by all connection windows.</summary>
        public const string TitleShared = "Settings.TitleShared";
        public const string Language = "Settings.Language";
        public const string LanguageSystem = "Settings.LanguageSystem";
        public const string LanguagePolish = "Settings.LanguagePolish";
        public const string LanguageEnglish = "Settings.LanguageEnglish";
        public const string Theme = "Settings.Theme";

        /// <summary>Label of the icon style choice (V1: colour / monochrome).</summary>
        public const string IconStyle = "Settings.IconStyle";

        /// <summary>One line under the icon style choice: High Contrast always uses the monochrome icons.</summary>
        public const string IconStyleHint = "Settings.IconStyleHint";

        /// <summary>Label of the window background choice (V1: the theme's / solid).</summary>
        public const string WindowBackground = "Settings.WindowBackground";

        /// <summary>The lines under the window background choice: what "solid" is for, and that it needs a restart.</summary>
        public const string WindowBackgroundHint = "Settings.WindowBackgroundHint";

        /// <summary>Label of the motion choice (V1: follow Windows / on / off).</summary>
        public const string Motion = "Settings.Motion";

        /// <summary>The lines under the motion choice: what "follow Windows" means, and that progress indicators stay.</summary>
        public const string MotionHint = "Settings.MotionHint";
        public const string PageSize = "Settings.PageSize";
        public const string BatchParallelism = "Settings.BatchParallelism";
        public const string ConfirmationThreshold = "Settings.ConfirmationThreshold";
        public const string InactiveDays = "Settings.InactiveDays";
        public const string LiveUpdates = "Settings.LiveUpdates";
        public const string OutOfRange = "Settings.OutOfRange";

        // ---- The settings renewal (docs/dev/v5-settings.md): the window's own words. The texts of the categories and cards
        // are a key family of the catalog (Settings.Category.{id}, Settings.Card.{id}.Title/.Description/.Keywords); the
        // choices of the new settings are families of DisplayNames (Settings.Startup.{choice} ...).

        /// <summary><em>On</em> – a switch that is on (D5), and a default in a tool tip.</summary>
        public const string On = "Settings.On";

        /// <summary><em>Off</em>.</summary>
        public const string Off = "Settings.Off";

        /// <summary><em>Export and copy</em> – the section of <em>Lists and export</em>.</summary>
        public const string ExportSection = "Settings.ExportSection";

        /// <summary><em>Preview and dates</em> – the expander of <em>E-mail messages</em> (N11).</summary>
        public const string PreviewAndDatesSection = "Settings.PreviewAndDatesSection";

        /// <summary>
        /// <em>Guide:</em> – the words before the category's chapter of the settings guide in the page header (D4, unit 5); the
        /// chapter itself is <see cref="AdMng.Presentation.Settings.Catalog.SettingCategory.GuideKey"/>.
        /// </summary>
        public const string GuideHeading = "Settings.GuideHeading";

        /// <summary><em>As in Windows</em> – the automatic CSV separator in a tool tip (without the separator itself).</summary>
        public const string CsvSeparatorAutomaticShort = "Settings.CsvSeparatorAutomaticShort";

        /// <summary><em>{0}: at most {1} characters.</em></summary>
        public const string TooLong = "Settings.TooLong";

        /// <summary><em>{0}: a file name pattern without a folder, for example *kontakty*.csv.</em></summary>
        public const string DownloadsPatternInvalid = "Settings.DownloadsPatternInvalid";

        /// <summary><em>Pinned container: {0}</em> – an entry of <em>Open after connecting</em> (N7).</summary>
        public const string StartLocationPinnedItem = "Settings.StartLocationPinnedItem";

        /// <summary>The note while <em>Connect at once</em> is chosen (N1, D16): Shift, and only the first window.</summary>
        public const string StartupNote = "Settings.StartupNote";

        /// <summary><em>Takes effect after the program is restarted.</em> – the note of a changed background.</summary>
        public const string RestartNote = "Settings.RestartNote";

        /// <summary><em>Restore default columns</em> – the action of <em>Your own columns</em> (N13, on Save).</summary>
        public const string ClearColumns = "Settings.ClearColumns";

        /// <summary>
        /// <em>{0} ({1})</em> – a stored time zone the list lacks (N11, D17): the zone's display name and the stored id, so it
        /// never reads like the listed zone it stands for.
        /// </summary>
        public const string TimeZoneOwnEntry = "Settings.TimeZoneOwnEntry";

        /// <summary>The marks of a card (D6) and its restore (D9).</summary>
        public static class Marks
        {
            /// <summary><em>Custom</em> – the pill of a preference that differs from its default.</summary>
            public const string Custom = "Settings.Marks.Custom";

            /// <summary><em>Default: {0}</em> – the tool tip of the pill.</summary>
            public const string DefaultValue = "Settings.Marks.DefaultValue";

            /// <summary><em>Not set</em> – an empty configuration value.</summary>
            public const string NotSet = "Settings.Marks.NotSet";

            /// <summary><em>Restore the default</em> – the tool tip of the restore button when the default has no short text.</summary>
            public const string Restore = "Settings.Marks.Restore";

            /// <summary><em>Restore the default ({0})</em> – its tool tip with the default.</summary>
            public const string RestoreValue = "Settings.Marks.RestoreValue";

            /// <summary><em>Restore the default: {0}</em> – its name for a screen reader, {0} the card's title.</summary>
            public const string RestoreName = "Settings.Marks.RestoreName";
        }

        /// <summary>The unsaved changes (D6, D10, D11).</summary>
        public static class Unsaved
        {
            /// <summary><em>Unsaved changes: {0}</em> – the footer (a colon, no plural forms).</summary>
            public const string Count = "Settings.Unsaved.Count";

            /// <summary><em>Discard unsaved changes ({0})?</em> – Cancel, Esc and the title bar with unsaved changes.</summary>
            public const string Discard = "Settings.Unsaved.Discard";

            /// <summary><em>{0}, unsaved changes: {1}</em> – the automation name of a category item.</summary>
            public const string CategoryName = "Settings.Unsaved.CategoryName";

            /// <summary><em>{0}, has a value that is not valid</em> – the same, for a category with an error.</summary>
            public const string CategoryInvalid = "Settings.Unsaved.CategoryInvalid";

            /// <summary><em>Show</em> – the button of the error note: selects the category of the value.</summary>
            public const string ShowError = "Settings.Unsaved.ShowError";
        }

        /// <summary>Restoring defaults (D9): only the draft changes; Save writes it.</summary>
        public static class Reset
        {
            /// <summary><em>Restore defaults in this category</em> – the preferences of the category.</summary>
            public const string Category = "Settings.Reset.Category";

            /// <summary><em>Restore all defaults…</em></summary>
            public const string AllButton = "Settings.Reset.AllButton";

            /// <summary>The box of <em>Restore all defaults</em>: also the configuration.</summary>
            public const string AlsoConfiguration = "Settings.Reset.AlsoConfiguration";

            /// <summary><em>Restore all defaults?</em> – the question's title.</summary>
            public const string AllTitle = "Settings.Reset.AllTitle";

            /// <summary>The question without the box: preferences only.</summary>
            public const string AllPreferences = "Settings.Reset.AllPreferences";

            /// <summary>The question with the box: preferences and the configuration.</summary>
            public const string AllWithConfiguration = "Settings.Reset.AllWithConfiguration";
        }

        /// <summary>The search of the settings (D8).</summary>
        public static class Search
        {
            /// <summary><em>Search settings (Ctrl+F)</em></summary>
            public const string Placeholder = "Settings.Search.Placeholder";

            /// <summary><em>Results for “{0}”: {1}</em></summary>
            public const string Results = "Settings.Search.Results";

            /// <summary><em>No setting matches “{0}”.</em></summary>
            public const string NoResults = "Settings.Search.NoResults";

            /// <summary><em>Clear search</em></summary>
            public const string Clear = "Settings.Search.Clear";

            /// <summary><em>Search results</em> – the name of the page of results and of its list.</summary>
            public const string Title = "Settings.Search.Title";
        }

        /// <summary><em>Advanced</em> – the expander of <em>Connections</em> that holds the time limits (N3, N4).</summary>
        public const string AdvancedSection = "Settings.AdvancedSection";

        /// <summary><em>Categories of the settings</em> – the name of the category list for a screen reader (D2).</summary>
        public const string CategoriesName = "Settings.CategoriesName";

        /// <summary><em>Settings: {0}</em> – the palette entry of a category (D8), {0} its name.</summary>
        public const string PaletteEntry = "Settings.PaletteEntry";

        /// <summary>Export and import of the settings (D15) and the settings folder (D13), in <em>Saved data</em>.</summary>
        public static class Transfer
        {
            /// <summary><em>Export…</em></summary>
            public const string ExportButton = "Settings.Transfer.ExportButton";

            /// <summary><em>Import…</em></summary>
            public const string ImportButton = "Settings.Transfer.ImportButton";

            /// <summary>The export's box of the operator's own addresses and the SMTP server (ticked by default).</summary>
            public const string MailSenderGroup = "Settings.Transfer.MailSenderGroup";

            /// <summary>The export's box of the saved connections (unticked by default).</summary>
            public const string ConnectionsGroup = "Settings.Transfer.ConnectionsGroup";

            /// <summary><em>Save or cancel your changes first.</em> – why Export is disabled.</summary>
            public const string SaveFirst = "Settings.Transfer.SaveFirst";

            /// <summary><em>Settings exported to {0}.</em> – {0} the file name.</summary>
            public const string Exported = "Settings.Transfer.Exported";

            /// <summary>The lead of a failed export.</summary>
            public const string ExportFailed = "Settings.Transfer.ExportFailed";

            /// <summary><em>Imported settings: {0} (categories: {1}) – not saved yet. Check them and click Save.</em></summary>
            public const string Imported = "Settings.Transfer.Imported";

            /// <summary>An import that changed nothing: every value of the file is already the draft's.</summary>
            public const string ImportedNothing = "Settings.Transfer.ImportedNothing";

            /// <summary>The SMTP pin and the TLS warning are confirmed on each computer (the line of a trust fallback).</summary>
            public const string TrustNote = "Settings.Transfer.TrustNote";

            /// <summary>The lead of a failed import.</summary>
            public const string ImportFailed = "Settings.Transfer.ImportFailed";

            /// <summary><em>This is not a settings file of {0}.</em> – {0} = <see cref="App.ShortTitle"/>.</summary>
            public const string NotASettingsFile = "Settings.Transfer.NotASettingsFile";

            /// <summary><em>Open folder</em></summary>
            public const string OpenFolder = "Settings.Transfer.OpenFolder";

            /// <summary>The settings folder could not be opened.</summary>
            public const string FolderNotOpened = "Settings.Transfer.FolderNotOpened";
        }

        /// <summary>The buttons of the link cards (D12, D13): each closes the window and runs a palette command.</summary>
        public static class Link
        {
            /// <summary><em>Manage…</em> – the saved filters.</summary>
            public const string Manage = "Settings.Link.Manage";

            /// <summary><em>Open account review</em></summary>
            public const string OpenAccountReview = "Settings.Link.OpenAccountReview";

            /// <summary><em>Open event logs</em></summary>
            public const string OpenEventLogs = "Settings.Link.OpenEventLogs";

            /// <summary><em>Open Correspondence (Outlook)</em></summary>
            public const string OpenCorrespondence = "Settings.Link.OpenCorrespondence";

            /// <summary><em>Open computer review</em></summary>
            public const string OpenComputerReview = "Settings.Link.OpenComputerReview";

            /// <summary><em>Open Watchdog</em></summary>
            public const string OpenWatchdog = "Settings.Link.OpenWatchdog";
        }

        /// <summary>The <em>Cards</em> category (D14): the summary of the card settings and the attribute pickers.</summary>
        public static class Cards
        {
            /// <summary><em>{0} · {1} · schema of {2}</em> – the attribute, its syntax and the domain whose schema was read.</summary>
            public const string AttributeInSchema = "Settings.Cards.AttributeInSchema";

            /// <summary><em>{0} · not in the schema of {1}</em></summary>
            public const string AttributeNotInSchema = "Settings.Cards.AttributeNotInSchema";

            /// <summary><em>Connect to choose the card attribute and see its type.</em> – the pickers without a session.</summary>
            public const string ConnectToChoose = "Settings.Cards.ConnectToChoose";

            /// <summary><em>The reader sends</em> – the label of the reader's input.</summary>
            public const string ReaderSends = "Settings.Cards.ReaderSends";

            /// <summary><em>Stored as</em> – the label of the stored output.</summary>
            public const string StoredAs = "Settings.Cards.StoredAs";

            /// <summary><em>Confirmed with a check scan</em> – the pill (Ok).</summary>
            public const string Confirmed = "Settings.Cards.Confirmed";

            /// <summary><em>Not confirmed – the next card walk starts with a check scan</em> – the pill (Attention).</summary>
            public const string NotConfirmed = "Settings.Cards.NotConfirmed";

            /// <summary><em>Also searched: {0}</em> – the <em>Also look in</em> names without a session.</summary>
            public const string AlsoSearched = "Settings.Cards.AlsoSearched";
        }

        /// <summary>The units after a number box (D5).</summary>
        public static class Unit
        {
            /// <summary><em>s</em> – seconds.</summary>
            public const string Seconds = "Settings.Unit.Seconds";

            /// <summary><em>objects</em> / <em>obiektów</em>.</summary>
            public const string Objects = "Settings.Unit.Objects";
        }
    }
}
