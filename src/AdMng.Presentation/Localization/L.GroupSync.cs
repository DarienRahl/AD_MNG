namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>Synchronisation of a group's members with a list or a query (docs/dev/p3-group-sync.md 11).</summary>
    public static class GroupSync
    {
        /// <summary>The window.</summary>
        public const string Title = "GroupSync.Title";

        /// <summary>The command of a group: menus and palette (<c>object.syncMembers</c>).</summary>
        public const string Command = "GroupSync.Command";

        /// <summary>The command of the Tools menu, without a group (<c>tools.groupSync</c>).</summary>
        public const string ToolsCommand = "GroupSync.ToolsCommand";

        /// <summary>Why the list of rows is empty.</summary>
        public const string NoRows = "GroupSync.NoRows";

        public const string NotChosen = "GroupSync.NotChosen";

        // The group.
        public const string ReadingGroup = "GroupSync.ReadingGroup";
        public const string ReadGroupStopped = "GroupSync.ReadGroupStopped";
        public const string ReadGroupFailed = "GroupSync.ReadGroupFailed";
        public const string NotAGroup = "GroupSync.NotAGroup";

        // The source of the wanted members.
        public const string SourceList = "GroupSync.Source.List";
        public const string SourceContainer = "GroupSync.Source.Container";
        public const string SourceSavedView = "GroupSync.Source.SavedView";

        // Comparing.
        public const string Comparing = "GroupSync.Comparing";
        public const string ReadingMembers = "GroupSync.ReadingMembers";
        public const string ReadingQuery = "GroupSync.ReadingQuery";
        public const string CompareStopped = "GroupSync.CompareStopped";
        public const string CompareFailed = "GroupSync.CompareFailed";
        public const string ChangedWhileComparing = "GroupSync.ChangedWhileComparing";
        public const string RefusedOtherDomain = "GroupSync.Refused.OtherDomain";
        public const string RefusedSecretCondition = "GroupSync.Refused.SecretCondition";
        public const string NothingToAddOrRemove = "GroupSync.NothingToAddOrRemove";

        // What became of a row.
        public const string ResultAdd = "GroupSync.Result.Add";
        public const string ResultRemove = "GroupSync.Result.Remove";
        public const string ResultKeep = "GroupSync.Result.Keep";
        public const string ResultLeftAlone = "GroupSync.Result.LeftAlone";
        public const string ResultUnresolved = "GroupSync.Result.Unresolved";
        public const string FilterAll = "GroupSync.Filter.All";

        /// <summary>– {0} the result, {1} the number of rows.</summary>
        public const string FilterChoice = "GroupSync.Filter.Choice";

        // Why a member is left alone (GroupSyncKeepReason), or stays.
        public const string ReasonPrimaryGroup = "GroupSync.Reason.PrimaryGroup";
        public const string ReasonThroughPrimaryGroup = "GroupSync.Reason.ThroughPrimaryGroup";
        public const string ReasonOtherDomain = "GroupSync.Reason.OtherDomain";
        public const string ReasonForeignSecurityPrincipal = "GroupSync.Reason.ForeignSecurityPrincipal";
        public const string ReasonUnreadable = "GroupSync.Reason.Unreadable";
        public const string ReasonTypeNotSelected = "GroupSync.Reason.TypeNotSelected";
        public const string ReasonProtected = "GroupSync.Reason.Protected";
        public const string ReasonAmbiguousCandidate = "GroupSync.Reason.AmbiguousCandidate";

        /// <summary>– {0} to add, {1} staying, {2} not in the source, {3} left alone.</summary>
        public const string Summary = "GroupSync.Summary";

        /// <summary>– {0} the number of unresolved entries.</summary>
        public const string SummaryUnresolved = "GroupSync.Summary.Unresolved";

        /// <summary>– {0} the number of ambiguous entries with nothing checked.</summary>
        public const string GapAmbiguous = "GroupSync.Gap.Ambiguous";

        /// <summary>– {0} the largest number of candidates listed.</summary>
        public const string GapHiddenCandidates = "GroupSync.Gap.HiddenCandidates";

        // Removing.
        /// <summary>– {0} the number of members that are not in the source.</summary>
        public const string RemoveMissing = "GroupSync.RemoveMissing";

        public const string BlockedIncomplete = "GroupSync.Blocked.Incomplete";
        public const string BlockedEmpty = "GroupSync.Blocked.Empty";
        public const string BlockedHiddenCandidates = "GroupSync.Blocked.HiddenCandidates";
        public const string NeedsAcknowledgement = "GroupSync.NeedsAcknowledgement";

        /// <summary>– {0} unresolved entries, {1} parts of the input left out.</summary>
        public const string Acknowledge = "GroupSync.Acknowledge";

        public const string RemovesAll = "GroupSync.RemovesAll";

        // Privileges. {0} the group, {1} the group it belongs to.
        public const string PrivilegedDirect = "GroupSync.Privileged.Direct";
        public const string PrivilegedThrough = "GroupSync.Privileged.Through";
        public const string PrivilegedAdminCount = "GroupSync.Privileged.AdminCount";
        public const string SensitiveDirect = "GroupSync.Sensitive.Direct";
        public const string SensitiveThrough = "GroupSync.Sensitive.Through";

        // Planning and the preview.
        public const string Checking = "GroupSync.Checking";

        /// <summary>– {0} the progress.</summary>
        public const string CheckingProgress = "GroupSync.CheckingProgress";

        public const string CheckStopped = "GroupSync.CheckStopped";
        public const string CheckFailed = "GroupSync.CheckFailed";
        public const string ChangedWhileChecking = "GroupSync.ChangedWhileChecking";
        public const string NothingToChange = "GroupSync.NothingToChange";

        /// <summary>– {0} the group.</summary>
        public const string PlanTitle = "GroupSync.PlanTitle";

        /// <summary>– {0} the group, {1} members added, {2} members removed, {3} the domain.</summary>
        public const string Confirm = "GroupSync.Confirm";

        /// <summary>– {0} the number of members that stay although they are not in the source.</summary>
        public const string NoteRemovalsOff = "GroupSync.Note.RemovalsOff";

        /// <summary>– {0} unresolved entries, {1} parts of the input left out.</summary>
        public const string NoteGaps = "GroupSync.Note.Gaps";
    }
}
