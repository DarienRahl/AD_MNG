namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// "Gotowość na utwardzenie" (track E, stage E3, docs/dev/e3-hardening-readiness.md 6): who will stop working without
    /// RC4, NTLMv1 or unsigned LDAP, from the logs of every DC and the accounts in AD. The texts of the table names, the
    /// Kerberos usage and request kinds, the NTLM versions, the LDAP bind types, the account kinds and reasons are dynamic
    /// families (<see cref="AdMng.Presentation.EventLogs.EventLogText.AllKeys"/>).
    /// </summary>
    public static class EventLogsHardening
    {
        public const string Title = "EvtHard.Title";

        /// <summary>Narzędzia → "Gotowość na utwardzenie…", palette events.hardening.</summary>
        public const string Command = "EvtHard.Command";

        public const string NeverRun = "EvtHard.NeverRun";

        public const string Run = "EvtHard.Run";

        public const string RangeLabel = "EvtHard.RangeLabel";

        public const string PartsLabel = "EvtHard.PartsLabel";

        public const string CheckKerberos = "EvtHard.CheckKerberos";

        public const string CheckNtlm = "EvtHard.CheckNtlm";

        public const string CheckLdap = "EvtHard.CheckLdap";

        public const string SearchPlaceholder = "EvtHard.SearchPlaceholder";

        /// <summary>The tab of the Kerberos tables (tickets, accounts).</summary>
        public const string SectionKerberos = "EvtHard.Section.Kerberos";

        public const string SectionNtlm = "EvtHard.Section.Ntlm";

        /// <summary>The tab of the LDAP tables (clients, per DC).</summary>
        public const string SectionLdap = "EvtHard.Section.Ldap";

        public const string SectionControllers = "EvtHard.Section.Controllers";

        public const string NotesHeading = "EvtHard.NotesHeading";

        public const string AuditHeading = "EvtHard.AuditHeading";

        public const string FixHeading = "EvtHard.FixHeading";

        public const string ColumnDc = "EvtHard.ColumnDc";

        public const string ColumnAccount = "EvtHard.ColumnAccount";

        public const string ColumnService = "EvtHard.ColumnService";

        public const string ColumnAddress = "EvtHard.ColumnAddress";

        /// <summary>The reverse DNS name, looked up now.</summary>
        public const string ColumnHostName = "EvtHard.ColumnHostName";

        /// <summary>"TGT" or "service ticket".</summary>
        public const string ColumnTicket = "EvtHard.ColumnTicket";

        /// <summary>Ticket, session key, pre-authentication or refused.</summary>
        public const string ColumnWhere = "EvtHard.ColumnWhere";

        public const string ColumnType = "EvtHard.ColumnType";

        public const string ColumnCount = "EvtHard.ColumnCount";

        public const string ColumnFirst = "EvtHard.ColumnFirst";

        public const string ColumnLast = "EvtHard.ColumnLast";

        public const string ColumnControllers = "EvtHard.ColumnControllers";

        public const string ColumnKind = "EvtHard.ColumnKind";

        public const string ColumnReasons = "EvtHard.ColumnReasons";

        public const string ColumnTypesAllowed = "EvtHard.ColumnTypesAllowed";

        public const string ColumnPasswordSet = "EvtHard.ColumnPasswordSet";

        public const string ColumnLastLogon = "EvtHard.ColumnLastLogon";

        public const string ColumnSeen = "EvtHard.ColumnSeen";

        public const string ColumnOperatingSystem = "EvtHard.ColumnOperatingSystem";

        public const string ColumnWorkstation = "EvtHard.ColumnWorkstation";

        public const string ColumnVersion = "EvtHard.ColumnVersion";

        public const string ColumnEvent = "EvtHard.ColumnEvent";

        public const string ColumnIdentity = "EvtHard.ColumnIdentity";

        public const string ColumnBind = "EvtHard.ColumnBind";

        public const string ColumnSigning = "EvtHard.ColumnSigning";

        public const string ColumnSummary = "EvtHard.ColumnSummary";

        public const string ColumnRejected = "EvtHard.ColumnRejected";

        public const string ColumnDetails = "EvtHard.ColumnDetails";

        public const string ColumnState = "EvtHard.ColumnState";

        public const string ColumnLog = "EvtHard.ColumnLog";

        public const string ColumnRecords = "EvtHard.ColumnRecords";

        public const string ColumnCoverage = "EvtHard.ColumnCoverage";

        public const string ColumnWarning = "EvtHard.ColumnWarning";

        public const string ColumnError = "EvtHard.ColumnError";

        /// <summary>"Properties" of the account of the selected row.</summary>
        public const string OpenAccount = "EvtHard.OpenAccount";

        /// <summary>"Properties" of the service account of a ticket row.</summary>
        public const string OpenService = "EvtHard.OpenService";

        public const string AccountNotFound = "EvtHard.AccountNotFound";

        /// <summary>"Could not open the account", without a full stop.</summary>
        public const string OpenFailed = "EvtHard.OpenFailed";

        public const string Running = "EvtHard.Running";

        /// <summary>"Could not check the hardening readiness", without a full stop.</summary>
        public const string Failed = "EvtHard.Failed";

        public const string StageAccounts = "EvtHard.StageAccounts";

        /// <summary>{0} = how far ("2 of 4"), {1} = the events.</summary>
        public const string StageLogs = "EvtHard.StageLogs";

        public const string StageEvidence = "EvtHard.StageEvidence";

        public const string StageSeen = "EvtHard.StageSeen";

        /// <summary>{0} = rows.</summary>
        public const string SummaryKerberos = "EvtHard.Summary.Kerberos";

        /// <summary>{0} = accounts with a reason.</summary>
        public const string SummaryAccounts = "EvtHard.Summary.Accounts";

        /// <summary>{0} = rows.</summary>
        public const string SummaryNtlm = "EvtHard.Summary.Ntlm";

        /// <summary>{0} = rows.</summary>
        public const string SummaryLdap = "EvtHard.Summary.Ldap";

        /// <summary>{0} = the part's tab name; its log was read on no DC.</summary>
        public const string SummaryNotRead = "EvtHard.Summary.NotRead";

        /// <summary>{0} DCs whose logs were all read, {1} DCs.</summary>
        public const string SummaryControllers = "EvtHard.Summary.Controllers";

        /// <summary>{0} = DCs; no log was read on any of them.</summary>
        public const string SummaryNothingRead = "EvtHard.Summary.NothingRead";

        /// <summary>{0} DCs whose logs were all read; the DC list was not read.</summary>
        public const string SummaryControllersListUnknown = "EvtHard.Summary.ControllersListUnknown";

        /// <summary>No log was read, and the DC list neither.</summary>
        public const string SummaryNothingReadListUnknown = "EvtHard.Summary.NothingReadListUnknown";

        public const string Reading = "EvtHard.Reading";

        /// <summary>A table before the first run.</summary>
        public const string NotRun = "EvtHard.NotRun";

        public const string NotChecked = "EvtHard.NotChecked";

        /// <summary>{0} = DCs; no log of the table was read.</summary>
        public const string NothingRead = "EvtHard.NothingRead";

        /// <summary>No log was read completely, and the DC list neither.</summary>
        public const string NothingReadListUnknown = "EvtHard.NothingReadListUnknown";

        /// <summary>{0} = the window's DC, the only one read: the DC list was not.</summary>
        public const string NoTicketsListUnknown = "EvtHard.NoTicketsListUnknown";

        /// <summary>{0} = the window's DC.</summary>
        public const string NoNtlmListUnknown = "EvtHard.NoNtlmListUnknown";

        /// <summary>{0} = the window's DC.</summary>
        public const string NoLdapClientsListUnknown = "EvtHard.NoLdapClientsListUnknown";

        /// <summary>{0} = DCs, all read.</summary>
        public const string NoTickets = "EvtHard.NoTickets";

        /// <summary>{0} DCs read, {1} DCs – the read is incomplete.</summary>
        public const string NoTicketsIncomplete = "EvtHard.NoTicketsIncomplete";

        /// <summary>{0} = DCs, all read.</summary>
        public const string NoNtlm = "EvtHard.NoNtlm";

        /// <summary>{0} DCs read, {1} DCs – the read is incomplete.</summary>
        public const string NoNtlmIncomplete = "EvtHard.NoNtlmIncomplete";

        /// <summary>{0} = DCs, all read.</summary>
        public const string NoLdapClients = "EvtHard.NoLdapClients";

        /// <summary>{0} DCs read, {1} DCs – the read is incomplete.</summary>
        public const string NoLdapClientsIncomplete = "EvtHard.NoLdapClientsIncomplete";

        /// <summary>{0} = DCs that report binds (2887) but logged no 2889.</summary>
        public const string LdapClientsNotLogged = "EvtHard.LdapClientsNotLogged";

        /// <summary>{0} = DCs that report binds (2887) and have no 2889 in a range shorter than the summary counted.</summary>
        public const string LdapClientsOutsideRange = "EvtHard.LdapClientsOutsideRange";

        public const string NoAccounts = "EvtHard.NoAccounts";

        /// <summary>The age of the passwords was not judged (the date of the AES keys is unknown).</summary>
        public const string NoAccountsNoAesDate = "EvtHard.NoAccountsNoAesDate";

        public const string NoAccountsIncomplete = "EvtHard.NoAccountsIncomplete";

        public const string AccountsNotRead = "EvtHard.AccountsNotRead";

        public const string NoMatches = "EvtHard.NoMatches";

        public const string SeenClient = "EvtHard.Seen.Client";

        public const string SeenService = "EvtHard.Seen.Service";

        public const string SeenBoth = "EvtHard.Seen.Both";

        public const string NotSeen = "EvtHard.Seen.NotSeen";

        /// <summary>Rows were left out, so absence cannot be told.</summary>
        public const string SeenUnknown = "EvtHard.Seen.Unknown";

        public const string SeenNotRead = "EvtHard.Seen.NotRead";

        public const string SeenReading = "EvtHard.Seen.Reading";

        public const string TypesNotSet = "EvtHard.TypesNotSet";

        /// <summary>The <c>0x20</c> bit of <c>msDS-SupportedEncryptionTypes</c>.</summary>
        public const string TypesAesSessionKey = "EvtHard.TypesAesSessionKey";

        public const string PasswordNotSet = "EvtHard.PasswordNotSet";

        public const string NeverLoggedOn = "EvtHard.NeverLoggedOn";

        public const string NoReason = "EvtHard.NoReason";

        /// <summary>{0} = the account kind.</summary>
        public const string KindDisabled = "EvtHard.KindDisabled";

        /// <summary>The "type" of a refused request.</summary>
        public const string TypeRefused = "EvtHard.TypeRefused";

        public const string EventNtlmLogon = "EvtHard.EventNtlmLogon";

        public const string EventNtlmCheck = "EvtHard.EventNtlmCheck";

        public const string DcRead = "EvtHard.Dc.Read";

        public const string DcReadPartly = "EvtHard.Dc.ReadPartly";

        /// <summary>{0} = why.</summary>
        public const string DcNotReadBecause = "EvtHard.Dc.NotReadBecause";

        public const string DcNotRead = "EvtHard.Dc.NotRead";

        /// <summary>{0} = the time of the latest 2886.</summary>
        public const string SigningNotRequired = "EvtHard.Dc.SigningNotRequired";

        /// <summary>No event of the kind was read, so nothing can be told.</summary>
        public const string CannotTell = "EvtHard.Dc.CannotTell";

        /// <summary>{0} simple binds, {1} unsigned binds, {2} the time of the summary.</summary>
        public const string BindCounts = "EvtHard.Dc.BindCounts";

        /// <summary>{0} = the 2889 events read.</summary>
        public const string DetailsLogged = "EvtHard.Dc.DetailsLogged";

        public const string DetailsNotLogged = "EvtHard.Dc.DetailsNotLogged";

        /// <summary>No 2889 in a range shorter than the summary counted.</summary>
        public const string DetailsOutsideRange = "EvtHard.Dc.DetailsOutsideRange";

        public const string DetailsUnknown = "EvtHard.Dc.DetailsUnknown";

        public const string NtlmCaveat = "EvtHard.Caveat.Ntlm";

        public const string AnonymousCaveat = "EvtHard.Caveat.Anonymous";

        /// <summary>{0} = anonymous logons read.</summary>
        public const string AnonymousCaveatCounted = "EvtHard.Caveat.AnonymousCounted";

        public const string LdapCaveat = "EvtHard.Caveat.Ldap";

        public const string NoteStopped = "EvtHard.Note.Stopped";

        /// <summary>{0} = the window's DC, the only one checked.</summary>
        public const string NoteControllerListUnknown = "EvtHard.Note.ControllerListUnknown";

        /// <summary>{0} = the log, {1} DCs whose log was not read completely, {2} DCs.</summary>
        public const string NoteNotRead = "EvtHard.Note.NotRead";

        /// <summary>{0} = the log, {1} DCs whose log does not show that it covers the range.</summary>
        public const string NoteCoverage = "EvtHard.Note.Coverage";

        /// <summary>{0} = the part, {1} DCs where its events are probably not logged.</summary>
        public const string NoteProbablyNotAudited = "EvtHard.Note.ProbablyNotAudited";

        /// <summary>{0} = the table, {1} = events left out, {2} = the row limit.</summary>
        public const string NoteNotListed = "EvtHard.Note.NotListed";

        /// <summary>{0} = the row limit.</summary>
        public const string NoteAccountsCut = "EvtHard.Note.AccountsCut";

        /// <summary>{0} = accounts looked up, {1} = accounts named in the tickets.</summary>
        public const string NoteNamesCut = "EvtHard.Note.NamesCut";

        /// <summary>{0} = why the accounts could not be read.</summary>
        public const string NoteAccountsFailed = "EvtHard.Note.AccountsFailed";

        public const string NoteNoDomainSid = "EvtHard.Note.NoDomainSid";

        /// <summary>{0} = the date since which the domain makes AES keys.</summary>
        public const string NoteAesDate = "EvtHard.Note.AesDate";

        public const string NoteAesDateUnknown = "EvtHard.Note.AesDateUnknown";

        public const string NoteAuditKerberos = "EvtHard.Note.AuditKerberos";

        public const string NoteNewFields = "EvtHard.Note.NewFields";

        public const string NoteHowToRead = "EvtHard.Note.HowToRead";

        public const string NoteAuditNtlm = "EvtHard.Note.AuditNtlm";

        public const string NoteLdapLevel = "EvtHard.Note.LdapLevel";

        public const string NoteScope = "EvtHard.Note.Scope";

        public const string NoteReadOnly = "EvtHard.Note.ReadOnly";

        public const string FixDesOnly = "EvtHard.Fix.DesOnly";

        public const string FixNoAes = "EvtHard.Fix.NoAes";

        public const string FixOldPassword = "EvtHard.Fix.OldPassword";

        public const string FixKrbtgt = "EvtHard.Fix.Krbtgt";

        /// <summary>The accounts' settings show no reason.</summary>
        public const string FixClient = "EvtHard.Fix.Client";

        /// <summary>The accounts' settings were not looked up.</summary>
        public const string FixClientUnknown = "EvtHard.Fix.ClientUnknown";

        public const string FixRefused = "EvtHard.Fix.Refused";

        public const string FixNtlmV1 = "EvtHard.Fix.NtlmV1";

        public const string FixNtlm = "EvtHard.Fix.Ntlm";

        public const string FixLdap = "EvtHard.Fix.Ldap";

        /// <summary>{0} = the account, {1} = what to do.</summary>
        public const string FixForAccount = "EvtHard.Fix.ForAccount";
    }
}
