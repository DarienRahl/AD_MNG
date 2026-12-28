using AdMng.Core.Batch.Quarantine;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The inactive accounts wizard (docs/dev/p3-inactive-wizard.md): disable, note and move. The findings of its plan are
    /// <c>Issue.&lt;code&gt;</c> for <see cref="QuarantineIssueCodes"/> (and the codes of the planner).
    /// </summary>
    public static class Quarantine
    {
        /// <summary>The command of the Tools menu, the tree and the palette.</summary>
        public const string Command = "Quarantine.Command";

        public const string Title = "Quarantine.Title";

        /// <summary>The text of the operator's note until it is changed.</summary>
        public const string DefaultNote = "Quarantine.DefaultNote";

        /// <summary>What the search cannot know (the replicated last logon).</summary>
        public const string LogonHint = "Quarantine.LogonHint";

        public const string NotChosen = "Quarantine.NotChosen";

        /// <summary>The status line before a search.</summary>
        public const string Idle = "Quarantine.Idle";

        public const string Reading = "Quarantine.Reading";

        /// <summary>– {0} the accounts found so far.</summary>
        public const string ReadingCount = "Quarantine.ReadingCount";

        public const string NoAccounts = "Quarantine.NoAccounts";

        /// <summary>– {0} the accounts listed.</summary>
        public const string Listed = "Quarantine.Listed";

        /// <summary>– {0} the accounts checked.</summary>
        public const string CheckedCount = "Quarantine.CheckedCount";

        public const string PrivilegedCount = "Quarantine.PrivilegedCount";
        public const string ProtectedCount = "Quarantine.ProtectedCount";
        public const string DisabledCount = "Quarantine.DisabledCount";
        public const string GoneCount = "Quarantine.GoneCount";

        // What is wrong in the fields.
        public const string ChooseType = "Quarantine.ChooseType";

        /// <summary>– {0} the smallest, {1} the largest number of days.</summary>
        public const string DaysInvalid = "Quarantine.DaysInvalid";

        public const string ContainerOutside = "Quarantine.ContainerOutside";
        public const string ChooseQuarantine = "Quarantine.ChooseQuarantine";
        public const string TargetInvalid = "Quarantine.TargetInvalid";

        /// <summary>– {0} why the chosen object could not be read.</summary>
        public const string TargetNotRead = "Quarantine.TargetNotRead";

        /// <summary>– {0} the longest note.</summary>
        public const string NoteInvalid = "Quarantine.NoteInvalid";

        // The rows.
        public const string LogonNever = "Quarantine.LogonNever";
        public const string Disabled = "Quarantine.Disabled";
        public const string Gone = "Quarantine.Gone";

        /// <summary>Why a listed account is not checked by default.</summary>
        public static string ReasonKey(QuarantineReasons reason) => $"Quarantine.Reason.{reason}";

        // The exact last logon on all domain controllers.

        /// <summary>– {0} the accounts.</summary>
        public const string ReadingDomainControllers = "Quarantine.ReadingDomainControllers";

        /// <summary>– {0} "2 of 3" domain controllers, {1} the accounts that logged on recently.</summary>
        public const string DomainControllersDone = "Quarantine.DomainControllersDone";

        /// <summary>– {0} the domain controllers that could not be read, each with why.</summary>
        public const string DomainControllersNotRead = "Quarantine.DomainControllersNotRead";

        /// <summary>– {0} the accounts that logged on recently, as the window's domain controller knows.</summary>
        public const string DomainControllersNotListed = "Quarantine.DomainControllersNotListed";

        public const string DomainControllersFailed = "Quarantine.DomainControllersFailed";
        public const string DomainControllersStopped = "Quarantine.DomainControllersStopped";

        // Next and the preview.

        /// <summary>– {0} the accounts that changed.</summary>
        public const string ChangedSinceListed = "Quarantine.ChangedSinceListed";

        /// <summary>– {0} the accounts in the plan.</summary>
        public const string ChangeTitle = "Quarantine.ChangeTitle";

        public const string NoteGroupPolicy = "Quarantine.Note.GroupPolicy";
        public const string NoteLogonNotChecked = "Quarantine.Note.LogonNotChecked";

        /// <summary>– {0} the privileged accounts.</summary>
        public const string NotePrivileged = "Quarantine.Note.Privileged";

        /// <summary>– {0} the protected accounts.</summary>
        public const string NoteProtected = "Quarantine.Note.Protected";

        // The labels of the window (used by its view).
        public const string ViewSectionSearch = "Quarantine.View.SectionSearch";
        public const string ViewScope = "Quarantine.View.Scope";
        public const string ViewChooseContainer = "Quarantine.View.ChooseContainer";
        public const string ViewWholeDomain = "Quarantine.View.WholeDomain";
        public const string ViewSubcontainers = "Quarantine.View.Subcontainers";
        public const string ViewUsers = "Quarantine.View.Users";
        public const string ViewComputers = "Quarantine.View.Computers";
        public const string ViewIncludeDisabled = "Quarantine.View.IncludeDisabled";
        public const string ViewInactiveDays = "Quarantine.View.InactiveDays";
        public const string ViewFind = "Quarantine.View.Find";
        public const string ViewSectionExclusions = "Quarantine.View.SectionExclusions";
        public const string ViewExcludeServiceAccounts = "Quarantine.View.ExcludeServiceAccounts";
        public const string ViewExcludeRecentlyCreated = "Quarantine.View.ExcludeRecentlyCreated";
        public const string ViewRecentlyCreatedDays = "Quarantine.View.RecentlyCreatedDays";
        public const string ViewExcludePasswordChange = "Quarantine.View.ExcludePasswordChange";
        public const string ViewSectionQuarantine = "Quarantine.View.SectionQuarantine";
        public const string ViewQuarantine = "Quarantine.View.Quarantine";
        public const string ViewChooseQuarantine = "Quarantine.View.ChooseQuarantine";
        public const string ViewNote = "Quarantine.View.Note";
        public const string ViewRecordOrigin = "Quarantine.View.RecordOrigin";
        public const string ViewSectionAccounts = "Quarantine.View.SectionAccounts";
        public const string ViewSelectSuggested = "Quarantine.View.SelectSuggested";
        public const string ViewClear = "Quarantine.View.Clear";
        public const string ViewCheckDomainControllers = "Quarantine.View.CheckDomainControllers";
        public const string ViewColumnInclude = "Quarantine.View.ColumnInclude";
        public const string ViewColumnName = "Quarantine.View.ColumnName";
        public const string ViewColumnType = "Quarantine.View.ColumnType";
        public const string ViewColumnLogonName = "Quarantine.View.ColumnLogonName";
        public const string ViewColumnLastLogon = "Quarantine.View.ColumnLastLogon";
        public const string ViewColumnExactLastLogon = "Quarantine.View.ColumnExactLastLogon";
        public const string ViewColumnCreated = "Quarantine.View.ColumnCreated";
        public const string ViewColumnState = "Quarantine.View.ColumnState";
        public const string ViewColumnReasons = "Quarantine.View.ColumnReasons";
        public const string ViewColumnLocation = "Quarantine.View.ColumnLocation";

        /// <summary>– {0} the account's name (the name of its box for screen readers).</summary>
        public const string ViewIncludeName = "Quarantine.View.IncludeName";
    }
}
