namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Phase 5, ADUC's permission-based account options (docs/dev/p5-acl.md): the check boxes of a property sheet, the
    /// window for many objects, and their names in the plan preview.
    /// </summary>
    public static class PermissionOptions
    {
        public const string OptionProtectFromDeletion = "PermissionOptions.Option.ProtectFromDeletion";
        public const string OptionCannotChangePassword = "PermissionOptions.Option.CannotChangePassword";
        public const string OptionManagerCanUpdateMembership = "PermissionOptions.Option.ManagerCanUpdateMembership";

        public const string StateOff = "PermissionOptions.State.Off";
        public const string StateOn = "PermissionOptions.State.On";
        public const string StatePartial = "PermissionOptions.State.Partial";
        public const string StateNotApplicable = "PermissionOptions.State.NotApplicable";
        public const string StateUnreadable = "PermissionOptions.State.Unreadable";

        public const string ReasonDomainHead = "PermissionOptions.Reason.DomainHead";
        public const string ReasonNotAUser = "PermissionOptions.Reason.NotAUser";
        public const string ReasonNotAGroup = "PermissionOptions.Reason.NotAGroup";
        public const string ReasonNoManager = "PermissionOptions.Reason.NoManager";
        public const string ReasonManagerNotFound = "PermissionOptions.Reason.ManagerNotFound";
        public const string ReasonManagerWithoutSid = "PermissionOptions.Reason.ManagerWithoutSid";
        public const string ReasonObjectNotFound = "PermissionOptions.Reason.ObjectNotFound";
        public const string ReasonDaclNotReadable = "PermissionOptions.Reason.DaclNotReadable";
        public const string ReasonParentNotReadable = "PermissionOptions.Reason.ParentNotReadable";
        public const string ReasonRightMissing = "PermissionOptions.Reason.RightMissing";
        public const string ReasonParentEntryMissing = "PermissionOptions.Reason.ParentEntryMissing";
        public const string ReasonOneOfTwoEntries = "PermissionOptions.Reason.OneOfTwoEntries";

        /// <summary>{0} = why the read failed.</summary>
        public const string ReadFailed = "PermissionOptions.ReadFailed";

        public const string ChoiceLeave = "PermissionOptions.Choice.Leave";
        public const string ChoiceOn = "PermissionOptions.Choice.On";
        public const string ChoiceOff = "PermissionOptions.Choice.Off";

        /// <summary>{0} = "12 objects": the title of the window and of its change.</summary>
        public const string Title = "PermissionOptions.Title";

        /// <summary>{0} = "3 of 12".</summary>
        public const string Reading = "PermissionOptions.Reading";

        /// <summary>{0} = "3 of 12", {1} = the label of the Refresh button.</summary>
        public const string Stopped = "PermissionOptions.Stopped";

        /// <summary>{0} = "12 objects".</summary>
        public const string ReadSummary = "PermissionOptions.ReadSummary";

        /// <summary>What was tried, for the text of a failed read.</summary>
        public const string ReadFailedStatus = "PermissionOptions.ReadFailedStatus";

        /// <summary>{0} = the name of a state or of a choice, {1} = the number of objects.</summary>
        public const string Count = "PermissionOptions.Count";

        /// <summary>{0} = a reason sentence, {1} = the number of objects it is true for.</summary>
        public const string ReasonCount = "PermissionOptions.ReasonCount";

        /// <summary>{0} = the name of the object a finding belongs to, {1} = the finding.</summary>
        public const string ObjectFinding = "PermissionOptions.ObjectFinding";

        /// <summary>An undo kept the entry of a container because the protection below it was not removed.</summary>
        public const string ParentEntryKept = "PermissionOptions.ParentEntryKept";

        /// <summary>{0} = the previous manager of a group whose permissions may not be changed: the entry stays.</summary>
        public const string OldManagerKeeps = "PermissionOptions.OldManagerKeeps";

        /// <summary>A previous manager who cannot be read may still hold the entry.</summary>
        public const string PreviousManagerUnreadable = "PermissionOptions.PreviousManagerUnreadable";

        /// <summary>The command that opens the window of the options for the selected objects.</summary>
        public const string Command = "PermissionOptions.Command";

        /// <summary>{0} = selected rows a virtual list has not read yet, which the window therefore does not have.</summary>
        public const string SkippedLoading = "PermissionOptions.SkippedLoading";

        /// <summary>The sentence above the three options of that window.</summary>
        public const string Intro = "PermissionOptions.Intro";

        public const string RightChangePassword = "PermissionOptions.Right.ChangePassword";
        public const string RightWriteMembers = "PermissionOptions.Right.WriteMembers";

        public const string TrusteeEveryone = "PermissionOptions.Trustee.Everyone";
        public const string TrusteeSelf = "PermissionOptions.Trustee.Self";
    }
}
