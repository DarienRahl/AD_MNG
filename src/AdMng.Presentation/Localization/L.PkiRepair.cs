namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Repairing AD CS findings through the change plan (Track P, stage P3, docs/dev/p3-pki-remediation.md): <i>Napraw…</i> of the
    /// security review, the repair dialog, the notes, the settings summary and the typed confirmation of the plan preview. The
    /// names per repair, blocker and warning are <c>PkiRepairText</c>.
    /// </summary>
    public static class PkiRepair
    {
        // The review
        /// <summary>"Napraw…".</summary>
        public const string Command = "PkiRepair.Command";
        public const string CommandHint = "PkiRepair.CommandHint";

        // Why a finding has no repair (docs/dev/p3-pki-remediation.md 2)
        public const string NotRepairablePkiObject = "PkiRepair.NotRepairable.PkiObject";
        public const string NotRepairableAccount = "PkiRepair.NotRepairable.Account";
        public const string NotRepairableOther = "PkiRepair.NotRepairable.Other";

        // The dialog
        /// <summary>{0} = the template's display name.</summary>
        public const string WindowTitle = "PkiRepair.WindowTitle";

        /// <summary>{0} = the template's display name.</summary>
        public const string Intro = "PkiRepair.Intro";
        public const string FindingHeading = "PkiRepair.FindingHeading";
        public const string ChangesHeading = "PkiRepair.ChangesHeading";
        public const string TrusteesHeading = "PkiRepair.TrusteesHeading";
        public const string ProblemsHeading = "PkiRepair.ProblemsHeading";
        public const string Prepare = "PkiRepair.Prepare";
        public const string LowersOnly = "PkiRepair.LowersOnly";
        public const string NothingAvailable = "PkiRepair.NothingAvailable";
        public const string ChooseChange = "PkiRepair.ChooseChange";

        /// <summary>{0} = the repair.</summary>
        public const string ChoosePrincipal = "PkiRepair.ChoosePrincipal";

        // Status of the dialog
        public const string Reading = "PkiRepair.Reading";
        public const string ReadStopped = "PkiRepair.ReadStopped";
        public const string ReadFailed = "PkiRepair.ReadFailed";
        public const string Preparing = "PkiRepair.Preparing";

        /// <summary>{0} = the number of accounts checked so far.</summary>
        public const string PreparingAccounts = "PkiRepair.PreparingAccounts";
        public const string PrepareStopped = "PkiRepair.PrepareStopped";
        public const string PrepareFailed = "PkiRepair.PrepareFailed";
        public const string NothingPlanned = "PkiRepair.NothingPlanned";

        // The preview
        /// <summary>{0} = the template's display name.</summary>
        public const string PlanTitle = "PkiRepair.PlanTitle";

        /// <summary>{0} = the template's display name, {1} = the domain, {2} = the template's cn (to type).</summary>
        public const string ConfirmMessage = "PkiRepair.ConfirmMessage";

        /// <summary>{0} = the name, {1} = the account count.</summary>
        public const string PrincipalWithAccounts = "PkiRepair.PrincipalWithAccounts";

        /// <summary>{0} = the number of further principals.</summary>
        public const string MorePrincipals = "PkiRepair.MorePrincipals";

        /// <summary>{0} = accounts now, {1} = accounts after: the warning when no principal loses Enroll completely.</summary>
        public const string LosesEnrollmentNobody = "PkiRepair.Warning.LosesEnrollmentNobody";

        // "Zmiany ustawień": setting, before, after
        public const string GroupSettings = "PkiRepair.Change.Group.Settings";
        public const string GroupPermissions = "PkiRepair.Change.Group.Permissions";
        public const string SettingApproval = "PkiRepair.Change.Approval";
        public const string SettingSubject = "PkiRepair.Change.Subject";
        public const string SettingSecurityExtension = "PkiRepair.Change.SecurityExtension";
        public const string SettingSignatures = "PkiRepair.Change.Signatures";
        public const string SettingVersion = "PkiRepair.Change.Version";
        public const string SettingAccounts = "PkiRepair.Change.Accounts";

        /// <summary>{0} = the principal.</summary>
        public const string SettingEnroll = "PkiRepair.Change.Enroll";

        /// <summary>{0} = the principal.</summary>
        public const string SettingWrite = "PkiRepair.Change.Write";
        public const string ValueNotRequired = "PkiRepair.Change.NotRequired";
        public const string ValueRequired = "PkiRepair.Change.Required";
        public const string ValueLeftOut = "PkiRepair.Change.LeftOut";
        public const string ValueAdded = "PkiRepair.Change.Added";
        public const string ValueSignedByAgent = "PkiRepair.Change.SignedByAgent";
        public const string ValueAllowed = "PkiRepair.Change.Allowed";
        public const string ValueRemoved = "PkiRepair.Change.Removed";

        /// <summary>{0} = "Build from Active Directory information", {1} = what the subject is built from.</summary>
        public const string ValueFromDirectory = "PkiRepair.Change.FromDirectory";
    }
}
