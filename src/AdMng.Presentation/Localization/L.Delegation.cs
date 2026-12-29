namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Phase 6 (docs/dev/p6-delegation.md): the delegation review and the Delegate Control wizard - the two commands, the
    /// texts of the wizard and its plan, the rows, filters, notes and the CSV export of the review.
    /// </summary>
    public static class Delegation
    {
        public const string DelegateControlCommand = "Delegation.Command.DelegateControl";
        public const string ReviewCommand = "Delegation.Command.Review";

        // ---- The entries of a preview (AceText) ----------------------------------------------------------------

        /// <summary>{0} = the class: an entry for the descendant objects of one class only.</summary>
        public const string AceDescendantsOf = "Delegation.Ace.DescendantsOf";

        /// <summary>{0} = the class: an entry for the object itself and the descendant objects of one class.</summary>
        public const string AceThisAndDescendantsOf = "Delegation.Ace.ThisAndDescendantsOf";

        /// <summary>An inherit-only entry for all descendant objects.</summary>
        public const string AceDescendants = "Delegation.Ace.Descendants";

        /// <summary>An entry for the object and its direct children only (NO_PROPAGATE_INHERIT).</summary>
        public const string AceThisAndChildren = "Delegation.Ace.ThisAndChildren";

        /// <summary>An inherit-only entry for the direct children.</summary>
        public const string AceChildren = "Delegation.Ace.Children";

        /// <summary>{0} = the class: the object itself and the direct children of one class.</summary>
        public const string AceThisAndChildrenOf = "Delegation.Ace.ThisAndChildrenOf";

        /// <summary>{0} = the class: the direct children of one class only.</summary>
        public const string AceChildrenOf = "Delegation.Ace.ChildrenOf";

        /// <summary>Inherit-only without CONTAINER_INHERIT: the entry applies to nothing.</summary>
        public const string AceNoObject = "Delegation.Ace.NoObject";

        // ---- The tasks -----------------------------------------------------------------------------------------

        public const string TaskManageUsers = "Delegation.Task.ManageUsers";
        public const string TaskResetPasswords = "Delegation.Task.ResetPasswords";
        public const string TaskReadUsers = "Delegation.Task.ReadUsers";
        public const string TaskManageGroups = "Delegation.Task.ManageGroups";
        public const string TaskModifyMembership = "Delegation.Task.ModifyMembership";
        public const string TaskJoinComputers = "Delegation.Task.JoinComputers";
        public const string TaskLinkPolicies = "Delegation.Task.LinkPolicies";

        // ---- The Delegate Control window ------------------------------------------------------------------------

        public const string ControlTitle = "Delegation.Control.Title";

        /// <summary>{0} = the name of the OU or domain.</summary>
        public const string ControlWindowTitle = "Delegation.Control.WindowTitle";

        public const string ControlReading = "Delegation.Control.Reading";
        public const string ControlReadingPrincipals = "Delegation.Control.ReadingPrincipals";
        public const string ControlNotFound = "Delegation.Control.NotFound";
        public const string ControlNotContainer = "Delegation.Control.NotContainer";
        public const string ControlTarget = "Delegation.Control.Target";
        public const string ControlPrincipals = "Delegation.Control.Principals";
        public const string ControlAddPrincipals = "Delegation.Control.AddPrincipals";
        public const string ControlRemovePrincipal = "Delegation.Control.RemovePrincipal";
        public const string ControlTasks = "Delegation.Control.Tasks";
        public const string ControlEntries = "Delegation.Control.Entries";
        public const string ControlEntriesEmpty = "Delegation.Control.EntriesEmpty";
        public const string ControlNoPrincipals = "Delegation.Control.NoPrincipals";

        /// <summary>{0} = the name of a principal: the name of its Remove button for a screen reader.</summary>
        public const string ControlRemoveName = "Delegation.Control.RemoveName";

        /// <summary>{0} = principals, {1} = tasks, {2} = entries.</summary>
        public const string ControlSummary = "Delegation.Control.Summary";

        /// <summary>{0} = the name of the OU or domain: the title of the change.</summary>
        public const string ControlChangeTitle = "Delegation.Control.ChangeTitle";

        public const string ControlNoteInheritance = "Delegation.Control.NoteInheritance";
        public const string ControlNoteReduced = "Delegation.Control.NoteReduced";

        /// <summary>{0} = the title of the change, {1} = the domain name, which is to be typed.</summary>
        public const string Confirm = "Delegation.Confirm";

        /// <summary>{0} = the title of the change, {1} = the domain name, which is to be typed.</summary>
        public const string ConfirmUndo = "Delegation.ConfirmUndo";

        // ---- A principal of the wizard ---------------------------------------------------------------------------

        public const string PrincipalNotFound = "Delegation.Principal.NotFound";
        public const string PrincipalNoSid = "Delegation.Principal.NoSid";
        public const string PrincipalDistribution = "Delegation.Principal.Distribution";
        public const string PrincipalAccount = "Delegation.Principal.Account";
        public const string PrincipalTier0 = "Delegation.Principal.Tier0";
        public const string PrincipalBroad = "Delegation.Principal.Broad";
        public const string PrincipalNotChecked = "Delegation.Principal.NotChecked";

        // ---- The review window -----------------------------------------------------------------------------------

        public const string ReviewTitle = "Delegation.Review.Title";

        /// <summary>{0} = the DNS name of the domain.</summary>
        public const string ReviewWindowTitle = "Delegation.Review.WindowTitle";

        public const string ReviewRoot = "Delegation.Review.Root";
        public const string ReviewPickRoot = "Delegation.Review.PickRoot";
        public const string ReviewAllObjects = "Delegation.Review.AllObjects";
        public const string ReviewIncludeDefaults = "Delegation.Review.IncludeDefaults";
        public const string ReviewStart = "Delegation.Review.Start";
        public const string ReviewChooseOuOrDomain = "Delegation.Review.ChooseOuOrDomain";
        public const string ReviewNotRead = "Delegation.Review.NotRead";
        public const string ReviewNoneFound = "Delegation.Review.NoneFound";
        public const string ReviewNoMatch = "Delegation.Review.NoMatch";

        /// <summary>{0} = objects read so far, {1} = entries so far.</summary>
        public const string ReviewReading = "Delegation.Review.Reading";

        /// <summary>{0} = entries, {1} = objects read, {2} = the path of the root.</summary>
        public const string ReviewSummary = "Delegation.Review.Summary";

        /// <summary>{0} = entries shown, {1} = entries read, {2} = objects read.</summary>
        public const string ReviewSummaryFiltered = "Delegation.Review.SummaryFiltered";

        public const string ReviewStopped = "Delegation.Review.Stopped";
        public const string ReviewFailed = "Delegation.Review.Failed";
        public const string NoteIncomplete = "Delegation.Review.NoteIncomplete";

        /// <summary>{0} = the number of objects whose permissions did not come back.</summary>
        public const string NoteUnreadable = "Delegation.Review.NoteUnreadable";

        /// <summary>{0} = the row limit.</summary>
        public const string NoteLimit = "Delegation.Review.NoteLimit";

        public const string NoteNames = "Delegation.Review.NoteNames";
        public const string FilterPrompt = "Delegation.Filter.Prompt";
        public const string FilterPrincipal = "Delegation.Filter.Principal";
        public const string FilterPrincipalAll = "Delegation.Filter.PrincipalAll";
        public const string FilterTier0Only = "Delegation.Filter.Tier0Only";
        public const string FilterGroupByPrincipal = "Delegation.Filter.GroupByPrincipal";
        public const string FilterGroupByPrincipalHint = "Delegation.Filter.GroupByPrincipalHint";
        public const string FilterClear = "Delegation.Filter.Clear";

        /// <summary>{0} = the number of entries of a principal.</summary>
        public const string GroupSummary = "Delegation.Group.Summary";

        // ---- A row of the review ----------------------------------------------------------------------------------

        public const string AccessOwner = "Delegation.Access.Owner";
        public const string RightsOwner = "Delegation.Rights.Owner";
        public const string ClassDelegation = "Delegation.Class.Delegation";
        public const string ClassInheritedFromAbove = "Delegation.Class.InheritedFromAbove";
        public const string ClassManagedSetting = "Delegation.Class.ManagedSetting";
        public const string ClassSchemaDefault = "Delegation.Class.SchemaDefault";
        public const string ClassProvisioning = "Delegation.Class.Provisioning";
        public const string ClassBuiltInTrustee = "Delegation.Class.BuiltInTrustee";
        public const string BlockedOwner = "Delegation.Blocked.Owner";
        public const string BlockedInherited = "Delegation.Blocked.Inherited";
        public const string BlockedSetting = "Delegation.Blocked.Setting";
        public const string BlockedDefault = "Delegation.Blocked.Default";
        public const string BlockedUnsupported = "Delegation.Blocked.Unsupported";
        public const string BlockedGroupPolicy = "Delegation.Blocked.GroupPolicy";

        /// <summary>A delegation whose trustee is not a domain principal.</summary>
        public const string NotDomainTrustee = "Delegation.Row.NotDomainTrustee";

        public const string Tier0 = "Delegation.Row.Tier0";

        // ---- Columns of the review and of the CSV file -------------------------------------------------------------

        public const string ColumnObjectDn = "Delegation.Column.ObjectDn";
        public const string ColumnObject = "Delegation.Column.Object";
        public const string ColumnKind = "Delegation.Column.Kind";
        public const string ColumnPrincipal = "Delegation.Column.Principal";
        public const string ColumnSid = "Delegation.Column.Sid";
        public const string ColumnAccess = "Delegation.Column.Access";
        public const string ColumnRights = "Delegation.Column.Rights";
        public const string ColumnMask = "Delegation.Column.Mask";
        public const string ColumnObjectType = "Delegation.Column.ObjectType";
        public const string ColumnAppliesTo = "Delegation.Column.AppliesTo";
        public const string ColumnClass = "Delegation.Column.Class";
        public const string ColumnInheritedFrom = "Delegation.Column.InheritedFrom";
        public const string ColumnTier0 = "Delegation.Column.Tier0";

        /// <summary>The header of the column of check boxes and of the column of notes of the list.</summary>
        public const string ColumnSelect = "Delegation.Column.Select";

        public const string ColumnNote = "Delegation.Column.Note";

        // ---- Removing entries -------------------------------------------------------------------------------------

        public const string Remove = "Delegation.Remove.Button";

        /// <summary>{0} = the number of chosen entries.</summary>
        public const string RemoveCount = "Delegation.Remove.ButtonCount";

        public const string RemovePlanning = "Delegation.Remove.Planning";
        public const string RemoveChangeTitle = "Delegation.Remove.ChangeTitle";
        public const string RemoveNoteIdentical = "Delegation.Remove.NoteIdentical";
        public const string RemoveNothing = "Delegation.Remove.Nothing";
        public const string RemoveFailed = "Delegation.Remove.Failed";
        public const string Rereading = "Delegation.Remove.Rereading";
        public const string RereadFailed = "Delegation.Remove.RereadFailed";

        // ---- The export --------------------------------------------------------------------------------------------

        public const string Export = "Delegation.Export.Command";

        /// <summary>{0} = the name of the root: the base of the default file name.</summary>
        public const string ExportFileName = "Delegation.Export.FileName";

        /// <summary>{0} = rows written, {1} = the file name: the review was not complete.</summary>
        public const string ExportIncomplete = "Delegation.Export.Incomplete";
    }
}
