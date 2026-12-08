namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>Texts of the WPF shell itself (dialog chrome, menus, status bar, toasts) that no view model owns.</summary>
    public static class Ui
    {
        public const string About = "Ui.About";

        /// <summary>File → "Zamknij okno": closes this connection window only.</summary>
        public const string CloseWindow = "Ui.CloseWindow";

        /// <summary>File → "Zakończ program": closes every connection window (each asks its own questions).</summary>
        public const string ExitAll = "Ui.ExitAll";
        /// <summary>{0} = the program's name, {1} = its version, {2} = the edition line (<see cref="EditionArchive"/> or
        /// <see cref="EditionPackaged"/>).</summary>
        public const string AboutText = "Ui.AboutText";

        /// <summary>The About box's edition line of the zip edition (docs/dev/microsoft-store.md D12).</summary>
        public const string EditionArchive = "Ui.EditionArchive";

        /// <summary>The About box's edition line of the Microsoft Store package (MSIX).</summary>
        public const string EditionPackaged = "Ui.EditionPackaged";
        public const string Address = "Ui.Address";
        public const string ClipboardBusy = "Ui.ClipboardBusy";
        public const string Confirm = "Ui.Confirm";
        public const string ConfirmationText = "Ui.ConfirmationText";
        public const string Connect = "Ui.Connect";
        public const string Exit = "Ui.Exit";
        public const string ExitWhileRunning = "Ui.ExitWhileRunning";
        public const string NavigationTree = "Ui.NavigationTree";
        public const string NoTabsHint = "Ui.NoTabsHint";
        public const string NotAvailableYet = "Ui.NotAvailableYet";
        public const string NotConnectedHint = "Ui.NotConnectedHint";
        public const string OpenTabs = "Ui.OpenTabs";
        public const string PickContainer = "Ui.PickContainer";
        public const string PickObjects = "Ui.PickObjects";
        public const string Searching = "Ui.Searching";
        public const string SelectDate = "Ui.SelectDate";
        public const string ShowFilters = "Ui.ShowFilters";
        public const string StartupFailed = "Ui.StartupFailed";
    }
}
