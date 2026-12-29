using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Track N, stage N4 first part (docs/dev/n4-dhcp-read.md 5; prefix <c>Dhcp.</c>): the authorised server list, the server
    /// and leases tabs, their status lines and CSV exports, and the dynamic families of the computer state, scope state, lease
    /// state, finding, severity, option origin and server error (<see cref="ComputerKey"/>, <see cref="ScopeStateKey"/>,
    /// <see cref="LeaseStateKey"/>, <see cref="FindingKey"/>, <see cref="ShortFindingKey"/>, <see cref="SeverityKey"/>,
    /// <see cref="OriginKey"/>, <see cref="ErrorKey"/>, <see cref="HintKey"/>).
    /// </summary>
    public static class Dhcp
    {
        public const string ServersTitle = "Dhcp.ServersTitle";

        /// <summary>{0} = the server.</summary>
        public const string ServerTitle = "Dhcp.ServerTitle";

        /// <summary>{0} = the scope, {1} = the server.</summary>
        public const string LeasesTitle = "Dhcp.LeasesTitle";

        /// <summary>{0} = the server.</summary>
        public const string SearchTitle = "Dhcp.SearchTitle";

        /// <summary>The menu and command palette entry.</summary>
        public const string Command = "Dhcp.Command";

        // ---- Commands and labels of the views ------------------------------------------------------------------------------

        public const string OpenServerCommand = "Dhcp.OpenServerCommand";
        public const string CheckServersCommand = "Dhcp.CheckServersCommand";
        public const string RefreshCommand = "Dhcp.RefreshCommand";
        public const string ExportCsv = "Dhcp.ExportCsv";
        public const string ClearFilters = "Dhcp.ClearFilters";
        public const string ShowLeasesCommand = "Dhcp.ShowLeasesCommand";
        public const string SearchLeasesCommand = "Dhcp.SearchLeasesCommand";
        public const string LeaseSearch = "Dhcp.LeaseSearch";
        public const string LeaseSearchHint = "Dhcp.LeaseSearchHint";
        public const string AllStates = "Dhcp.AllStates";
        public const string FilterServersPlaceholder = "Dhcp.FilterServersPlaceholder";
        public const string FilterScopesPlaceholder = "Dhcp.FilterScopesPlaceholder";
        public const string FilterLeasesPlaceholder = "Dhcp.FilterLeasesPlaceholder";
        public const string ReadOnlyNote = "Dhcp.ReadOnlyNote";
        public const string Findings = "Dhcp.Findings";
        public const string ServerOptions = "Dhcp.ServerOptions";
        public const string ScopeOptions = "Dhcp.ScopeOptions";

        /// <summary>{0} shown, {1} all.</summary>
        public const string FilterShown = "Dhcp.FilterShown";

        public const string NoValue = "Dhcp.NoValue";

        /// <summary>{0} = the number.</summary>
        public const string Percent = "Dhcp.Percent";

        /// <summary>{0} = whole days.</summary>
        public const string Days = "Dhcp.Days";

        public const string Hours = "Dhcp.Hours";
        public const string Minutes = "Dhcp.Minutes";

        // ---- Columns (views and CSV headers) -------------------------------------------------------------------------------

        public const string ColumnServer = "Dhcp.Column.Server";
        public const string ColumnAddresses = "Dhcp.Column.Addresses";
        public const string ColumnComputer = "Dhcp.Column.Computer";
        public const string ColumnListedIn = "Dhcp.Column.ListedIn";
        public const string ColumnStatus = "Dhcp.Column.Status";
        public const string ColumnScopes = "Dhcp.Column.Scopes";
        public const string ColumnNearlyFull = "Dhcp.Column.NearlyFull";
        public const string ColumnScope = "Dhcp.Column.Scope";
        public const string ColumnName = "Dhcp.Column.Name";
        public const string ColumnDescription = "Dhcp.Column.Description";
        public const string ColumnSubnetMask = "Dhcp.Column.SubnetMask";
        public const string ColumnRange = "Dhcp.Column.Range";
        public const string ColumnSuperscope = "Dhcp.Column.Superscope";
        public const string ColumnState = "Dhcp.Column.State";
        public const string ColumnLeaseDuration = "Dhcp.Column.LeaseDuration";
        public const string ColumnUtilisation = "Dhcp.Column.Utilisation";
        public const string ColumnInUse = "Dhcp.Column.InUse";
        public const string ColumnFree = "Dhcp.Column.Free";
        public const string ColumnReserved = "Dhcp.Column.Reserved";
        public const string ColumnPending = "Dhcp.Column.Pending";
        public const string ColumnFinding = "Dhcp.Column.Finding";
        public const string ColumnOption = "Dhcp.Column.Option";
        public const string ColumnValue = "Dhcp.Column.Value";
        public const string ColumnOrigin = "Dhcp.Column.Origin";
        public const string ColumnClass = "Dhcp.Column.Class";
        public const string ColumnAddress = "Dhcp.Column.Address";
        public const string ColumnMac = "Dhcp.Column.Mac";
        public const string ColumnHostName = "Dhcp.Column.HostName";
        public const string ColumnReservationName = "Dhcp.Column.ReservationName";
        public const string ColumnExpiry = "Dhcp.Column.Expiry";

        // ---- Server list ---------------------------------------------------------------------------------------------------

        public const string NoName = "Dhcp.NoName";
        public const string CannotOpenNoName = "Dhcp.CannotOpen.NoName";
        public const string CannotOpenBadName = "Dhcp.CannotOpen.BadName";
        public const string StatusNotChecked = "Dhcp.Check.NotChecked";
        public const string StatusChecking = "Dhcp.Check.Checking";
        public const string StatusAnswers = "Dhcp.Check.Answers";
        public const string CheckHint = "Dhcp.Check.Hint";

        /// <summary>{0} = the number of servers.</summary>
        public const string Checking = "Dhcp.Status.Checking";

        /// <summary>{0} done, {1} all.</summary>
        public const string CheckProgress = "Dhcp.Status.CheckProgress";

        /// <summary>{0} servers, {1} answered, {2} did not answer, {3} failed otherwise.</summary>
        public const string CheckDone = "Dhcp.Status.CheckDone";

        /// <summary>{0} done, {1} all, {2} = <see cref="CheckServersCommand"/>.</summary>
        public const string CheckStopped = "Dhcp.Status.CheckStopped";

        public const string NoteContainerMissing = "Dhcp.Note.ContainerMissing";

        /// <summary>{0} = the number of values.</summary>
        public const string NoteUnreadable = "Dhcp.Note.Unreadable";

        public const string NoteComputerLookupFailed = "Dhcp.Note.ComputerLookupFailed";
        public const string NoteCatalogUnavailable = "Dhcp.Note.CatalogUnavailable";

        /// <summary>{0} = the number of servers.</summary>
        public const string ServersSummary = "Dhcp.Summary.Servers";

        public const string NoServers = "Dhcp.NoServers";
        public const string NoServersMatch = "Dhcp.NoServersMatch";

        /// <summary>The suggested file name of the CSV export; {0} = the domain.</summary>
        public const string ServersFileName = "Dhcp.FileName.Servers";

        // ---- Server ---------------------------------------------------------------------------------------------------------

        public const string ScopeOptionsNone = "Dhcp.ScopeOptionsNone";
        public const string ScopeOptionsReading = "Dhcp.ScopeOptionsReading";

        /// <summary>{0} = why.</summary>
        public const string ScopeOptionsFailed = "Dhcp.ScopeOptionsFailed";

        /// <summary>{0} scopes, {1} full, {2} nearly full, {3} disabled.</summary>
        public const string ScopesSummary = "Dhcp.Summary.Scopes";

        public const string NoScopes = "Dhcp.NoScopes";
        public const string NoScopesMatch = "Dhcp.NoScopesMatch";

        /// <summary>{0} = the server.</summary>
        public const string ScopesFileName = "Dhcp.FileName.Scopes";

        // ---- Leases ---------------------------------------------------------------------------------------------------------

        /// <summary>{0} = the scope with its name.</summary>
        public const string ScopeHeading = "Dhcp.ScopeHeading";

        /// <summary>{0} = what was searched for.</summary>
        public const string SearchHeading = "Dhcp.SearchHeading";

        /// <summary>{0} = the number of scopes.</summary>
        public const string ScopesFailed = "Dhcp.Status.ScopesFailed";

        /// <summary>{0} addresses, {1} reserved.</summary>
        public const string LeasesSummary = "Dhcp.Summary.Leases";

        /// <summary>{0} found, {1} scopes read, {2} scopes.</summary>
        public const string SearchSummary = "Dhcp.Summary.Search";

        public const string NoLeases = "Dhcp.NoLeases";
        public const string NothingFound = "Dhcp.NothingFound";
        public const string NoLeasesMatch = "Dhcp.NoLeasesMatch";

        /// <summary>{0} = the scope or the server.</summary>
        public const string LeasesFileName = "Dhcp.FileName.Leases";

        public const string LeaseStateActive = "Dhcp.LeaseState.Active";
        public const string LeaseStateOffered = "Dhcp.LeaseState.Offered";
        public const string LeaseStateDeclined = "Dhcp.LeaseState.Declined";
        public const string LeaseStateExpired = "Dhcp.LeaseState.Expired";
        public const string LeaseStateActiveReservation = "Dhcp.LeaseState.ActiveReservation";
        public const string LeaseStateInactiveReservation = "Dhcp.LeaseState.InactiveReservation";
        public const string LeaseStateNoLease = "Dhcp.LeaseState.NoLease";

        // ---- Load states ----------------------------------------------------------------------------------------------------

        /// <summary>{0} = the tab title.</summary>
        public const string Reading = "Dhcp.Status.Reading";

        public const string Working = "Dhcp.Status.Working";

        /// <summary>{0} = the read, {1} = the stage.</summary>
        public const string Stage = "Dhcp.Status.Stage";

        /// <summary>{0} = the tab title.</summary>
        public const string ReadFailed = "Dhcp.Status.ReadFailed";

        /// <summary>{0} = the read, {1} = <see cref="RefreshCommand"/>.</summary>
        public const string Stopped = "Dhcp.Status.Stopped";

        /// <summary>{0} = <see cref="RefreshCommand"/>.</summary>
        public const string ConnectionChanged = "Dhcp.Status.ConnectionChanged";

        /// <summary>{0} = <see cref="ServersTitle"/>.</summary>
        public const string OtherForest = "Dhcp.Status.OtherForest";

        public const string StageServers = "Dhcp.Status.StageServers";
        public const string StageScopes = "Dhcp.Status.StageScopes";

        /// <summary>{0} scopes read, {1} scopes, {2} addresses found.</summary>
        public const string StageLeases = "Dhcp.Status.StageLeases";

        // ---- Findings -------------------------------------------------------------------------------------------------------

        /// <summary>{0} = the scope address, {1} = its name.</summary>
        public const string ScopeLabel = "Dhcp.ScopeLabel";

        /// <summary>{0} = the server, {1} = the finding.</summary>
        public const string OnServer = "Dhcp.Finding.OnServer";

        /// <summary>{0} = the scope.</summary>
        public const string FindingScopeFull = "Dhcp.Finding.ScopeFull";

        /// <summary>{0} = the scope, {1} = the percentage, {2} = the free addresses.</summary>
        public const string FindingScopeNearlyFull = "Dhcp.Finding.ScopeNearlyFull";

        /// <summary>{0} = the scope.</summary>
        public const string FindingScopeDisabled = "Dhcp.Finding.ScopeDisabled";

        /// <summary>{0} = the server.</summary>
        public const string FindingServerNotAnswering = "Dhcp.Finding.ServerNotAnswering";

        /// <summary>{0} = the server.</summary>
        public const string FindingServerWithoutComputer = "Dhcp.Finding.ServerWithoutComputer";

        public const string ShortFull = "Dhcp.ShortFinding.Full";
        public const string ShortNearlyFull = "Dhcp.ShortFinding.NearlyFull";
        public const string ShortDisabled = "Dhcp.ShortFinding.Disabled";

        public static string ComputerKey(DhcpComputerState state) => $"Dhcp.Computer.{state}";

        public static string ScopeStateKey(DhcpScopeState state) => $"Dhcp.ScopeState.{state}";

        /// <summary>The key of a lease state the program knows (as the server writes it), else null.</summary>
        public static string? LeaseStateKey(string? state) => state?.ToUpperInvariant() switch
        {
            "ACTIVE" => LeaseStateActive,
            "OFFERED" => LeaseStateOffered,
            "DECLINED" => LeaseStateDeclined,
            "EXPIRED" => LeaseStateExpired,
            "ACTIVERESERVATION" => LeaseStateActiveReservation,
            "INACTIVERESERVATION" => LeaseStateInactiveReservation,
            _ => null,
        };

        public static string FindingKey(DhcpFindingKind kind) => kind switch
        {
            DhcpFindingKind.ScopeFull => FindingScopeFull,
            DhcpFindingKind.ScopeNearlyFull => FindingScopeNearlyFull,
            DhcpFindingKind.ScopeDisabled => FindingScopeDisabled,
            DhcpFindingKind.ServerNotAnswering => FindingServerNotAnswering,
            _ => FindingServerWithoutComputer,
        };

        /// <summary>The short text of a scope finding in the scope list.</summary>
        public static string ShortFindingKey(DhcpFindingKind kind) => kind switch
        {
            DhcpFindingKind.ScopeFull => ShortFull,
            DhcpFindingKind.ScopeNearlyFull => ShortNearlyFull,
            _ => ShortDisabled,
        };

        public static string SeverityKey(DhcpFindingSeverity severity) => $"Dhcp.Severity.{severity}";

        public static string OriginKey(DhcpOptionOrigin origin) => $"Dhcp.Origin.{origin}";

        public static string ErrorKey(RemoteErrorKind kind) => $"Dhcp.Error.{kind}";

        /// <summary>What to do about an error; there is none for a cancellation.</summary>
        public static string HintKey(RemoteErrorKind kind) => $"Dhcp.Hint.{kind}";
    }
}
