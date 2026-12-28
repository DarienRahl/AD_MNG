using AdMng.Core.DnsZones;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Track N, stage N1 (docs/dev/n-dns-dhcp.md 5.2; prefix <c>DnsZones.</c>): the DNS zone list, the record documents, their
    /// status lines and CSV exports, and the dynamic families of the zone kind, partition kind and dynamic update setting
    /// (<see cref="ZoneKindKey"/>, <see cref="PartitionKindKey"/>, <see cref="UpdateKey"/>).
    /// </summary>
    public static class DnsZones
    {
        public const string ZonesTitle = "DnsZones.ZonesTitle";

        /// <summary>{0} = the zone name.</summary>
        public const string RecordsTitle = "DnsZones.RecordsTitle";

        public const string SearchTitle = "DnsZones.SearchTitle";

        public const string RefreshCommand = "DnsZones.RefreshCommand";

        // ---- Views -------------------------------------------------------------------------------------------------------

        /// <summary>The menu and palette entry that opens the zone list.</summary>
        public const string Command = "DnsZones.Command";

        /// <summary>The heading of the record search of the zone list.</summary>
        public const string SearchHeading = "DnsZones.SearchHeading";

        public const string FilterZonesPlaceholder = "DnsZones.FilterZonesPlaceholder";

        public const string FilterRecordsPlaceholder = "DnsZones.FilterRecordsPlaceholder";

        // ---- Status line -------------------------------------------------------------------------------------------------

        /// <summary>{0} = the tab title.</summary>
        public const string Reading = "DnsZones.Status.Reading";

        /// <summary>{0} = <see cref="Reading"/>.</summary>
        public const string Working = "DnsZones.Status.Working";

        /// <summary>{0} = <see cref="Reading"/>, {1} = the stage.</summary>
        public const string Stage = "DnsZones.Status.Stage";

        /// <summary>{0} = the tab title.</summary>
        public const string ReadFailed = "DnsZones.Status.ReadFailed";

        /// <summary>{0} = <see cref="Reading"/>, {1} = the Refresh button.</summary>
        public const string Stopped = "DnsZones.Status.Stopped";

        public const string StageZones = "DnsZones.Status.StageZones";

        /// <summary>{0} records read.</summary>
        public const string StageRecords = "DnsZones.Status.StageRecords";

        /// <summary>{0} zones searched, {1} zones, {2} records found.</summary>
        public const string StageSearch = "DnsZones.Status.StageSearch";

        /// <summary>{0} owners.</summary>
        public const string StageOwners = "DnsZones.Status.StageOwners";

        // ---- Zone list ---------------------------------------------------------------------------------------------------

        public const string ColumnName = "DnsZones.Column.Name";

        public const string ColumnKind = "DnsZones.Column.Kind";

        public const string ColumnPartition = "DnsZones.Column.Partition";

        public const string ColumnUpdates = "DnsZones.Column.Updates";

        public const string ColumnAging = "DnsZones.Column.Aging";

        public const string ColumnScavengeableAfter = "DnsZones.Column.ScavengeableAfter";

        public const string ColumnScavengingServers = "DnsZones.Column.ScavengingServers";

        public const string ColumnForwarders = "DnsZones.Column.Forwarders";

        public const string ColumnOwner = "DnsZones.Column.Owner";

        public const string ColumnDn = "DnsZones.Column.Dn";

        public const string OpenZoneCommand = "DnsZones.OpenZoneCommand";

        /// <summary>{0} zones.</summary>
        public const string ZonesSummary = "DnsZones.ZonesSummary";

        /// <summary>{0} zones, {1} partitions not read.</summary>
        public const string ZonesSummaryMissing = "DnsZones.ZonesSummaryMissing";

        /// <summary>{0} shown of {1}.</summary>
        public const string FilterShown = "DnsZones.FilterShown";

        public const string ClearFilters = "DnsZones.ClearFilters";

        public const string NoZones = "DnsZones.NoZones";

        public const string NoZonesMatch = "DnsZones.NoZonesMatch";

        /// <summary>{0} = partition, {1} = the window's DC, {2} = the DCs that hold it.</summary>
        public const string PartitionNotHeld = "DnsZones.PartitionNotHeld";

        /// <summary>{0} = partition, {1} = the window's DC.</summary>
        public const string PartitionNotHeldNoReplica = "DnsZones.PartitionNotHeldNoReplica";

        /// <summary>{0} = partition.</summary>
        public const string PartitionDenied = "DnsZones.PartitionDenied";

        /// <summary>Follows the note of a custom partition that may not be one of DNS.</summary>
        public const string PartitionMayHaveZones = "DnsZones.PartitionMayHaveZones";

        /// <summary>{0} = partition name, {1} = its kind.</summary>
        public const string PartitionText = "DnsZones.PartitionText";

        public const string AgingOff = "DnsZones.AgingOff";

        /// <summary>{0} no-refresh interval, {1} refresh interval.</summary>
        public const string AgingOn = "DnsZones.AgingOn";

        /// <summary>{0} days.</summary>
        public const string IntervalDays = "DnsZones.IntervalDays";

        /// <summary>{0} hours.</summary>
        public const string IntervalHours = "DnsZones.IntervalHours";

        public const string NoValue = "DnsZones.NoValue";

        public const string KindForward = "DnsZones.Kind.Forward";

        public const string KindReverse = "DnsZones.Kind.Reverse";

        public const string KindConditionalForwarder = "DnsZones.Kind.ConditionalForwarder";

        public const string KindStub = "DnsZones.Kind.Stub";

        public const string KindRootHints = "DnsZones.Kind.RootHints";

        public const string KindTrustAnchors = "DnsZones.Kind.TrustAnchors";

        public const string KindDeleted = "DnsZones.Kind.Deleted";

        public const string PartitionDomain = "DnsZones.PartitionKind.Domain";

        public const string PartitionForest = "DnsZones.PartitionKind.Forest";

        public const string PartitionCustom = "DnsZones.PartitionKind.Custom";

        public const string PartitionSystem = "DnsZones.PartitionKind.System";

        public const string UpdatesNone = "DnsZones.Updates.None";

        public const string UpdatesNonsecureAndSecure = "DnsZones.Updates.NonsecureAndSecure";

        public const string UpdatesSecureOnly = "DnsZones.Updates.SecureOnly";

        /// <summary>{0} = the number of a setting the program does not know.</summary>
        public const string UpdatesOther = "DnsZones.Updates.Other";

        // ---- Search across zones ----------------------------------------------------------------------------------------

        public const string SearchRecordsCommand = "DnsZones.SearchRecordsCommand";

        public const string RecordName = "DnsZones.RecordName";

        public const string RecordAddress = "DnsZones.RecordAddress";

        public const string RecordType = "DnsZones.RecordType";

        public const string AllTypes = "DnsZones.AllTypes";

        public const string SearchNeedsCriteria = "DnsZones.SearchNeedsCriteria";

        public const string SearchInvalidAddress = "DnsZones.SearchInvalidAddress";

        // ---- Records -----------------------------------------------------------------------------------------------------

        public const string ColumnZone = "DnsZones.Column.Zone";

        public const string ColumnRecordName = "DnsZones.Column.RecordName";

        public const string ColumnFullName = "DnsZones.Column.FullName";

        public const string ColumnType = "DnsZones.Column.Type";

        public const string ColumnData = "DnsZones.Column.Data";

        public const string ColumnTtl = "DnsZones.Column.Ttl";

        public const string ColumnTimestamp = "DnsZones.Column.Timestamp";

        public const string ColumnScavengeableFrom = "DnsZones.Column.ScavengeableFrom";

        public const string ColumnState = "DnsZones.Column.State";

        public const string Static = "DnsZones.Static";

        public const string TypeDeleted = "DnsZones.TypeDeleted";

        /// <summary>{0} = date and time.</summary>
        public const string DeletedAt = "DnsZones.DeletedAt";

        public const string StateDeleted = "DnsZones.State.Deleted";

        public const string StateStale = "DnsZones.State.Stale";

        public const string StateTruncated = "DnsZones.State.Truncated";

        public const string StateNotDecoded = "DnsZones.State.NotDecoded";

        /// <summary>{0} records, {1} stale, {2} deleted.</summary>
        public const string RecordsSummary = "DnsZones.RecordsSummary";

        /// <summary>{0} records found, {1} zones searched, {2} zones.</summary>
        public const string SearchSummary = "DnsZones.SearchSummary";

        public const string FilterAddress = "DnsZones.FilterAddress";

        public const string FilterType = "DnsZones.FilterType";

        public const string StaleOnly = "DnsZones.StaleOnly";

        public const string DeletedOnly = "DnsZones.DeletedOnly";

        public const string NoRecords = "DnsZones.NoRecords";

        public const string NothingFound = "DnsZones.NothingFound";

        public const string NoRecordsMatch = "DnsZones.NoRecordsMatch";

        // ---- Record changes (stage N2, docs/dev/n2-dns-writes.md 6) ------------------------------------------------------

        public const string AddRecordCommand = "DnsZones.AddRecordCommand";

        public const string ChangeRecordCommand = "DnsZones.ChangeRecordCommand";

        public const string DeleteRecordCommand = "DnsZones.DeleteRecordCommand";

        // Why one of the three is off.
        public const string ChangeWhileReading = "DnsZones.Change.WhileReading";

        public const string ChangeBusy = "DnsZones.Change.Busy";

        public const string ChangeOpenZone = "DnsZones.Change.OpenZone";

        public const string ChangeZoneNotRead = "DnsZones.Change.ZoneNotRead";

        public const string ChangeZoneNotEditable = "DnsZones.Change.ZoneNotEditable";

        public const string ChangeSelectRecord = "DnsZones.Change.SelectRecord";

        public const string ChangeRecordDeleted = "DnsZones.Change.RecordDeleted";

        public const string ChangeTruncated = "DnsZones.Change.Truncated";

        /// <summary>{0} = the record type.</summary>
        public const string ChangeTypeNotEditable = "DnsZones.Change.TypeNotEditable";

        public const string ChangeNotDecoded = "DnsZones.Change.NotDecoded";

        /// <summary>{0} = the full name, {1} = the record type: the title of the change.</summary>
        public const string AddTitle = "DnsZones.Change.AddTitle";

        /// <summary>{0} = the full name, {1} = the record type.</summary>
        public const string ChangeTitle = "DnsZones.Change.ChangeTitle";

        /// <summary>{0} = the full name, {1} = the record type.</summary>
        public const string DeleteTitle = "DnsZones.Change.DeleteTitle";

        /// <summary>{0} = the title of the change.</summary>
        public const string Preparing = "DnsZones.Change.Preparing";

        public const string PreparingStopped = "DnsZones.Change.PreparingStopped";

        /// <summary>{0} = the title of the change.</summary>
        public const string PrepareFailed = "DnsZones.Change.PrepareFailed";

        /// <summary>{0} = the domain controller (preview note).</summary>
        public const string NoteWrittenTo = "DnsZones.Change.NoteWrittenTo";

        public const string NotePolling = "DnsZones.Change.NotePolling";

        public const string NoteSerial = "DnsZones.Change.NoteSerial";

        /// <summary>{0} = the full name, {1} = the domain: the message of the typed confirmation.</summary>
        public const string ConfirmRecord = "DnsZones.Change.ConfirmRecord";

        // The rows of the change plan preview.

        /// <summary>{0} = the record type.</summary>
        public const string PreviewRecord = "DnsZones.Change.PreviewRecord";

        /// <summary>{0} = the data, {1} = the TTL in seconds, {2} = static or dynamic.</summary>
        public const string PreviewValue = "DnsZones.Change.PreviewValue";

        /// <summary>{0} = the time stamp of a dynamic record.</summary>
        public const string PreviewDynamic = "DnsZones.Change.PreviewDynamic";

        public const string PreviewName = "DnsZones.Change.PreviewName";

        public const string PreviewNameNew = "DnsZones.Change.PreviewNameNew";

        public const string PreviewNameInUse = "DnsZones.Change.PreviewNameInUse";

        public const string PreviewNameDeleted = "DnsZones.Change.PreviewNameDeleted";

        // The record editor.

        /// <summary>{0} = the zone name (window title).</summary>
        public const string EditorAddTitle = "DnsZones.Editor.AddTitle";

        /// <summary>{0} = the zone name (window title).</summary>
        public const string EditorChangeTitle = "DnsZones.Editor.ChangeTitle";

        public const string EditorName = "DnsZones.Editor.Name";

        public const string EditorNameHint = "DnsZones.Editor.NameHint";

        public const string EditorNameHintReverse = "DnsZones.Editor.NameHintReverse";

        public const string EditorFullName = "DnsZones.Editor.FullName";

        public const string EditorType = "DnsZones.Editor.Type";

        public const string EditorIPv4 = "DnsZones.Editor.IPv4";

        public const string EditorIPv6 = "DnsZones.Editor.IPv6";

        public const string EditorTargetCname = "DnsZones.Editor.TargetCname";

        public const string EditorTargetPtr = "DnsZones.Editor.TargetPtr";

        public const string EditorTargetMx = "DnsZones.Editor.TargetMx";

        public const string EditorTargetSrv = "DnsZones.Editor.TargetSrv";

        public const string EditorPreference = "DnsZones.Editor.Preference";

        public const string EditorPriority = "DnsZones.Editor.Priority";

        public const string EditorWeight = "DnsZones.Editor.Weight";

        public const string EditorPort = "DnsZones.Editor.Port";

        public const string EditorStrings = "DnsZones.Editor.Strings";

        public const string EditorTtl = "DnsZones.Editor.Ttl";

        public const string EditorTtlHint = "DnsZones.Editor.TtlHint";

        /// <summary>The button that opens the preview of the change.</summary>
        public const string EditorPreviewButton = "DnsZones.Editor.PreviewButton";

        public const string EditorNameInvalid = "DnsZones.Editor.NameInvalid";

        public const string EditorIPv4Invalid = "DnsZones.Editor.IPv4Invalid";

        public const string EditorIPv6Invalid = "DnsZones.Editor.IPv6Invalid";

        public const string EditorTargetInvalid = "DnsZones.Editor.TargetInvalid";

        public const string EditorTargetInvalidSrv = "DnsZones.Editor.TargetInvalidSrv";

        public const string EditorNumberInvalid = "DnsZones.Editor.NumberInvalid";

        public const string EditorTtlInvalid = "DnsZones.Editor.TtlInvalid";

        public const string EditorStringsRequired = "DnsZones.Editor.StringsRequired";

        public const string EditorStringsInvalid = "DnsZones.Editor.StringsInvalid";

        /// <summary>{0} names.</summary>
        public const string TruncatedNote = "DnsZones.TruncatedNote";

        /// <summary>{0} zones not read.</summary>
        public const string ZonesFailedNote = "DnsZones.ZonesFailedNote";

        /// <summary>{0} partitions not read.</summary>
        public const string PartitionsMissedNote = "DnsZones.PartitionsMissedNote";

        /// <summary>{0} names.</summary>
        public const string EmptyNamesNote = "DnsZones.EmptyNamesNote";

        // ---- Export ------------------------------------------------------------------------------------------------------

        public const string ExportCsv = "DnsZones.ExportCsv";

        /// <summary>The suggested file name of the zone list; {0} = the domain.</summary>
        public const string ZonesFileName = "DnsZones.ZonesFileName";

        /// <summary>The suggested file name of records; {0} = the zone or the domain.</summary>
        public const string RecordsFileName = "DnsZones.RecordsFileName";

        // ---- Dynamic families --------------------------------------------------------------------------------------------

        /// <summary>The text of a zone kind.</summary>
        public static string ZoneKindKey(DnsZoneKind kind) => kind switch
        {
            DnsZoneKind.Reverse => KindReverse,
            DnsZoneKind.ConditionalForwarder => KindConditionalForwarder,
            DnsZoneKind.Stub => KindStub,
            DnsZoneKind.RootHints => KindRootHints,
            DnsZoneKind.TrustAnchors => KindTrustAnchors,
            DnsZoneKind.Deleted => KindDeleted,
            _ => KindForward,
        };

        /// <summary>The text of a partition kind.</summary>
        public static string PartitionKindKey(DnsPartitionKind kind) => kind switch
        {
            DnsPartitionKind.Domain => PartitionDomain,
            DnsPartitionKind.Forest => PartitionForest,
            DnsPartitionKind.System => PartitionSystem,
            _ => PartitionCustom,
        };

        /// <summary>The text of a dynamic update setting; <see cref="UpdatesOther"/> (with the number) for an unknown one.</summary>
        public static string UpdateKey(DnsDynamicUpdate update) => update switch
        {
            DnsDynamicUpdate.None => UpdatesNone,
            DnsDynamicUpdate.NonsecureAndSecure => UpdatesNonsecureAndSecure,
            DnsDynamicUpdate.SecureOnly => UpdatesSecureOnly,
            _ => UpdatesOther,
        };
    }
}
