namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// "Logowania na komputerze – &lt;nazwa&gt;" (track E2, docs/dev/e2-computer-logons.md 7): who logged on to a computer, read
    /// from its own Security and Remote Desktop logs. The texts of the session kinds, ends and sources are dynamic families
    /// (<see cref="AdMng.Presentation.EventLogs.EventLogText.AllKeys"/>).
    /// </summary>
    public static class EventLogsComputerLogons
    {
        /// <summary>{0} = the computer.</summary>
        public const string Title = "EvtLogons.Title";

        /// <summary>The computer context menu, the computer review, palette events.computerLogons.</summary>
        public const string Command = "EvtLogons.Command";

        public const string NeverRun = "EvtLogons.NeverRun";

        public const string Run = "EvtLogons.Run";

        public const string RangeLabel = "EvtLogons.RangeLabel";

        public const string OnlyWithoutLogoff = "EvtLogons.OnlyWithoutLogoff";

        public const string SearchPlaceholder = "EvtLogons.SearchPlaceholder";

        public const string SessionsHeading = "EvtLogons.SessionsHeading";

        public const string CoverageHeading = "EvtLogons.CoverageHeading";

        public const string AuditHeading = "EvtLogons.AuditHeading";

        public const string RareEventsHeading = "EvtLogons.RareEventsHeading";

        public const string NotesHeading = "EvtLogons.NotesHeading";

        public const string ColumnAccount = "EvtLogons.ColumnAccount";

        public const string ColumnKind = "EvtLogons.ColumnKind";

        public const string ColumnStart = "EvtLogons.ColumnStart";

        public const string ColumnEnd = "EvtLogons.ColumnEnd";

        public const string ColumnState = "EvtLogons.ColumnState";

        public const string ColumnClient = "EvtLogons.ColumnClient";

        public const string ColumnSource = "EvtLogons.ColumnSource";

        public const string ColumnSid = "EvtLogons.ColumnSid";

        public const string ColumnClientName = "EvtLogons.ColumnClientName";

        public const string ColumnClientAddress = "EvtLogons.ColumnClientAddress";

        public const string ColumnLogonIds = "EvtLogons.ColumnLogonIds";

        /// <summary>The start of a session that has no 4624 (or 21) in the range.</summary>
        public const string StartNotLogged = "EvtLogons.StartNotLogged";

        /// <summary>{0} = a moment: the session ended then or before (a restart, the ID used again).</summary>
        public const string EndAtOrBefore = "EvtLogons.EndAtOrBefore";

        public const string StateLocked = "EvtLogons.StateLocked";

        public const string StateDisconnected = "EvtLogons.StateDisconnected";

        /// <summary>The client of a session at the console.</summary>
        public const string ClientLocal = "EvtLogons.ClientLocal";

        /// <summary>The source row of the Security log.</summary>
        public const string SecurityLogRow = "EvtLogons.SecurityLogRow";

        /// <summary>The source row of the Remote Desktop log.</summary>
        public const string RemoteDesktopLogRow = "EvtLogons.RemoteDesktopLogRow";

        public const string OpenAccount = "EvtLogons.OpenAccount";

        public const string ComputerNotFound = "EvtLogons.ComputerNotFound";

        public const string NotComputer = "EvtLogons.NotComputer";

        /// <summary>The computer has no full DNS name in AD, so nothing is read.</summary>
        public const string NoDnsName = "EvtLogons.NoDnsName";

        /// <summary>The account of a row is not in AD (a local account, deleted, or of another domain).</summary>
        public const string AccountNotFound = "EvtLogons.AccountNotFound";

        /// <summary>"Could not open the account", without a full stop.</summary>
        public const string OpenFailed = "EvtLogons.OpenFailed";

        /// <summary>{0} = the computer.</summary>
        public const string Running = "EvtLogons.Running";

        /// <summary>"Could not read the logons on “{0}”", without a full stop.</summary>
        public const string Failed = "EvtLogons.Failed";

        public const string StageObject = "EvtLogons.StageObject";

        /// <summary>{0} = how far ("1 of 2"), {1} = the events.</summary>
        public const string StageSecurity = "EvtLogons.StageSecurity";

        /// <summary>{0} = how far ("1 of 2"), {1} = the events.</summary>
        public const string StageRemoteDesktop = "EvtLogons.StageRemoteDesktop";

        public const string StageEvidence = "EvtLogons.StageEvidence";

        /// <summary>{0} sessions, {1} without a logged logoff, {2} logs read of two.</summary>
        public const string Summary = "EvtLogons.Summary";

        public const string SummaryNothingRead = "EvtLogons.SummaryNothingRead";

        /// <summary>{0} = the logs read.</summary>
        public const string NoSessions = "EvtLogons.NoSessions";

        /// <summary>{0} = the logs read – the read is incomplete.</summary>
        public const string NoSessionsIncomplete = "EvtLogons.NoSessionsIncomplete";

        public const string NoSessionsNothingRead = "EvtLogons.NoSessionsNothingRead";

        /// <summary>Stopped before any log was read completely.</summary>
        public const string NoSessionsStopped = "EvtLogons.NoSessionsStopped";

        public const string NoMatches = "EvtLogons.NoMatches";

        public const string NoteStopped = "EvtLogons.Note.Stopped";

        public const string NoteSecurityNotRead = "EvtLogons.Note.SecurityNotRead";

        public const string NoteRemoteDesktopNotRead = "EvtLogons.Note.RemoteDesktopNotRead";

        public const string NoteRemoteDesktopSkipped = "EvtLogons.Note.RemoteDesktopSkipped";

        public const string NoteSecurityCoverage = "EvtLogons.Note.SecurityCoverage";

        public const string NoteRemoteDesktopCoverage = "EvtLogons.Note.RemoteDesktopCoverage";

        /// <summary>{0} = kept, {1} = read.</summary>
        public const string NoteDropped = "EvtLogons.Note.Dropped";

        /// <summary>{0} = the restarts.</summary>
        public const string NoteRestarts = "EvtLogons.Note.Restarts";

        public const string NoteAudit = "EvtLogons.Note.Audit";

        public const string NoteAccess = "EvtLogons.Note.Access";

        public const string NoteRetention = "EvtLogons.Note.Retention";

        public const string NoteScope = "EvtLogons.Note.Scope";

        public const string NoteNotNow = "EvtLogons.Note.NotNow";
    }
}
