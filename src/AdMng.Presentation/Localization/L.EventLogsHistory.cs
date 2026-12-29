namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// "Historia z dzienników DC – &lt;nazwa&gt;" (track E2, docs/dev/e2-dc-history.md 6): the changes and logons of a user or
    /// group in the Security logs of the DCs. The texts of the change kinds, logon methods and result filters are dynamic
    /// families (<see cref="AdMng.Presentation.EventLogs.EventLogText.AllKeys"/>).
    /// </summary>
    public static class EventLogsHistory
    {
        /// <summary>{0} = the user or group.</summary>
        public const string Title = "EvtHist.Title";

        /// <summary>The user and group context menu, palette events.history.</summary>
        public const string Command = "EvtHist.Command";

        public const string NeverRun = "EvtHist.NeverRun";

        public const string Run = "EvtHist.Run";

        public const string RangeLabel = "EvtHist.RangeLabel";

        public const string IncludeServiceTickets = "EvtHist.IncludeServiceTickets";

        public const string ResultLabel = "EvtHist.ResultLabel";

        public const string SearchPlaceholder = "EvtHist.SearchPlaceholder";

        public const string ChangesHeading = "EvtHist.ChangesHeading";

        public const string LogonsHeading = "EvtHist.LogonsHeading";

        public const string SourcesHeading = "EvtHist.SourcesHeading";

        public const string DomainControllersHeading = "EvtHist.DomainControllersHeading";

        public const string ChangeAuditHeading = "EvtHist.ChangeAuditHeading";

        public const string LogonAuditHeading = "EvtHist.LogonAuditHeading";

        public const string NotesHeading = "EvtHist.NotesHeading";

        public const string ColumnChange = "EvtHist.ColumnChange";

        public const string ColumnActor = "EvtHist.ColumnActor";

        public const string ColumnTarget = "EvtHist.ColumnTarget";

        public const string ColumnMember = "EvtHist.ColumnMember";

        public const string ColumnDetails = "EvtHist.ColumnDetails";

        public const string ColumnResult = "EvtHist.ColumnResult";

        public const string ColumnMethod = "EvtHist.ColumnMethod";

        public const string ColumnCode = "EvtHist.ColumnCode";

        public const string ColumnLogonType = "EvtHist.ColumnLogonType";

        public const string ColumnSource = "EvtHist.ColumnSource";

        public const string ColumnWorkstation = "EvtHist.ColumnWorkstation";

        public const string ColumnAddress = "EvtHist.ColumnAddress";

        /// <summary>The reverse DNS name, looked up now.</summary>
        public const string ColumnHostName = "EvtHist.ColumnHostName";

        public const string ColumnService = "EvtHist.ColumnService";

        public const string ColumnSuccesses = "EvtHist.ColumnSuccesses";

        public const string ColumnFailures = "EvtHist.ColumnFailures";

        public const string ColumnFirst = "EvtHist.ColumnFirst";

        public const string ColumnLast = "EvtHist.ColumnLast";

        public const string ColumnEvents = "EvtHist.ColumnEvents";

        public const string ColumnActorSid = "EvtHist.ColumnActorSid";

        public const string ColumnMemberDn = "EvtHist.ColumnMemberDn";

        public const string ColumnMemberSid = "EvtHist.ColumnMemberSid";

        public const string ColumnOldName = "EvtHist.ColumnOldName";

        public const string ColumnNewName = "EvtHist.ColumnNewName";

        public const string ColumnCallerComputer = "EvtHist.ColumnCallerComputer";

        /// <summary>"Properties" of the member of a membership row (a group's history).</summary>
        public const string OpenMember = "EvtHist.OpenMember";

        /// <summary>"Properties" of the group of a membership row (a user's history).</summary>
        public const string OpenGroup = "EvtHist.OpenGroup";

        public const string ExportChanges = "EvtHist.ExportChanges";

        public const string ExportLogons = "EvtHist.ExportLogons";

        public const string ObjectNotFound = "EvtHist.ObjectNotFound";

        public const string NotUserOrGroup = "EvtHist.NotUserOrGroup";

        /// <summary>The object of a row is not in AD (deleted, or of another domain).</summary>
        public const string MemberNotFound = "EvtHist.MemberNotFound";

        /// <summary>"Could not open the object", without a full stop.</summary>
        public const string OpenFailed = "EvtHist.OpenFailed";

        /// <summary>{0} = the account.</summary>
        public const string Running = "EvtHist.Running";

        /// <summary>"Could not read the DC log history of “{0}”", without a full stop.</summary>
        public const string Failed = "EvtHist.Failed";

        public const string StageObject = "EvtHist.StageObject";

        /// <summary>{0} = how far ("2 of 3"), {1} = the events.</summary>
        public const string StageChanges = "EvtHist.StageChanges";

        /// <summary>{0} = how far ("2 of 3"), {1} = the events.</summary>
        public const string StageLogons = "EvtHist.StageLogons";

        public const string StageEvidence = "EvtHist.StageEvidence";

        /// <summary>{0} changes, {1} logons, {2} failed logons, {3} DCs read, {4} DCs.</summary>
        public const string Summary = "EvtHist.Summary";

        /// <summary>{0} member changes, {1} DCs read, {2} DCs.</summary>
        public const string SummaryGroup = "EvtHist.SummaryGroup";

        /// <summary>{0} changes, {1} DCs read, {2} DCs – logons not read.</summary>
        public const string SummaryLogonsNotRead = "EvtHist.SummaryLogonsNotRead";

        /// <summary>{0} changes, {1} logons, {2} failed logons, {3} the DC checked – the DC list was not read.</summary>
        public const string SummaryListUnknown = "EvtHist.SummaryListUnknown";

        /// <summary>{0} member changes, {1} the DC checked – the DC list was not read.</summary>
        public const string SummaryGroupListUnknown = "EvtHist.SummaryGroupListUnknown";

        /// <summary>{0} changes, {1} the DC checked – logons not read, the DC list was not read.</summary>
        public const string SummaryLogonsNotReadListUnknown = "EvtHist.SummaryLogonsNotReadListUnknown";

        /// <summary>{0} the DC checked – the DC list was not read.</summary>
        public const string NoChangesListUnknown = "EvtHist.NoChangesListUnknown";

        /// <summary>{0} the DC checked – the DC list was not read.</summary>
        public const string NoLogonsListUnknown = "EvtHist.NoLogonsListUnknown";

        /// <summary>{0} the DC whose log was not read completely – the DC list was not read.</summary>
        public const string NoteNotReadListUnknown = "EvtHist.Note.NotReadListUnknown";

        /// <summary>{0} DCs read, {1} DCs.</summary>
        public const string NoChanges = "EvtHist.NoChanges";

        /// <summary>{0} DCs read, {1} DCs – the read is incomplete.</summary>
        public const string NoChangesIncomplete = "EvtHist.NoChangesIncomplete";

        /// <summary>{0} DCs read, {1} DCs.</summary>
        public const string NoLogons = "EvtHist.NoLogons";

        /// <summary>{0} DCs read, {1} DCs – the read is incomplete.</summary>
        public const string NoLogonsIncomplete = "EvtHist.NoLogonsIncomplete";

        public const string ReadingLogons = "EvtHist.ReadingLogons";

        public const string LogonsNotRead = "EvtHist.LogonsNotRead";

        public const string NoMatches = "EvtHist.NoMatches";

        public const string ResolvingNames = "EvtHist.ResolvingNames";

        /// <summary>{0} DCs not read completely, {1} DCs.</summary>
        public const string NoteNotRead = "EvtHist.Note.NotRead";

        public const string NoteStopped = "EvtHist.Note.Stopped";

        /// <summary>{0} DCs whose log does not show that it covers the range.</summary>
        public const string NoteCoverage = "EvtHist.Note.Coverage";

        /// <summary>{0} = kept, {1} = read.</summary>
        public const string NoteChangesDropped = "EvtHist.Note.ChangesDropped";

        /// <summary>{0} = kept, {1} = read.</summary>
        public const string NoteLogonsDropped = "EvtHist.Note.LogonsDropped";

        public const string NoteAuditUser = "EvtHist.Note.AuditUser";

        public const string NoteAuditServiceTickets = "EvtHist.Note.AuditServiceTickets";

        public const string NoteAuditGroup = "EvtHist.Note.AuditGroup";

        public const string NoteRetention = "EvtHist.Note.Retention";

        public const string NoteWhereLogged = "EvtHist.Note.WhereLogged";

        public const string NoteLogonScope = "EvtHist.Note.LogonScope";

        public const string NoteMembershipScope = "EvtHist.Note.MembershipScope";

        public const string NoteWatchdog = "EvtHist.Note.Watchdog";

        /// <summary>{0} = the old logon name, {1} = the new one.</summary>
        public const string DetailRenamed = "EvtHist.DetailRenamed";

        /// <summary>{0} = the computer a lockout came from.</summary>
        public const string DetailCaller = "EvtHist.DetailCaller";

        public const string AuditSeen = "EvtHist.AuditSeen";

        public const string AuditCannotTell = "EvtHist.AuditCannotTell";
    }
}
