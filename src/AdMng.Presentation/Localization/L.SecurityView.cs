namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Phase 5 (docs/dev/p5-security-view.md): the read-only Security tab of an object - its columns, filter, texts of
    /// entries, marks, notes and the CSV export.
    /// </summary>
    public static class SecurityView
    {
        public const string Page = "SecurityView.Page";

        /// <summary>Read only; the marks are about single entries, not about what a person can do in the end.</summary>
        public const string Explanation = "SecurityView.Explanation";

        public const string ReadingNames = "SecurityView.Reading.Names";
        public const string ReadingSources = "SecurityView.Reading.Sources";

        /// <summary>{0} = the number of entries.</summary>
        public const string Summary = "SecurityView.Summary";

        /// <summary>{0} = entries shown, {1} = entries of the object.</summary>
        public const string SummaryFiltered = "SecurityView.SummaryFiltered";

        public const string InheritanceEnabled = "SecurityView.Inheritance.Enabled";
        public const string InheritanceDisabled = "SecurityView.Inheritance.Disabled";

        public const string ColumnObjectDn = "SecurityView.Column.ObjectDn";
        public const string ColumnOwner = "SecurityView.Column.Owner";
        public const string ColumnOwnerSid = "SecurityView.Column.OwnerSid";
        public const string ColumnInheritanceDisabled = "SecurityView.Column.InheritanceDisabled";
        public const string ColumnPrincipal = "SecurityView.Column.Principal";
        public const string ColumnSid = "SecurityView.Column.Sid";
        public const string ColumnAccess = "SecurityView.Column.Access";
        public const string ColumnRights = "SecurityView.Column.Rights";
        public const string ColumnMask = "SecurityView.Column.Mask";
        public const string ColumnObjectType = "SecurityView.Column.ObjectType";
        public const string ColumnAppliesTo = "SecurityView.Column.AppliesTo";
        public const string ColumnInherited = "SecurityView.Column.Inherited";
        public const string ColumnInheritedFrom = "SecurityView.Column.InheritedFrom";
        public const string ColumnRisk = "SecurityView.Column.Risk";
        public const string ColumnSetting = "SecurityView.Column.Setting";

        public const string FilterPrompt = "SecurityView.Filter.Prompt";
        public const string FilterShowInherited = "SecurityView.Filter.ShowInherited";
        public const string FilterRiskyOnly = "SecurityView.Filter.RiskyOnly";
        public const string FilterGroupByPrincipal = "SecurityView.Filter.GroupByPrincipal";
        public const string PrincipalAll = "SecurityView.Filter.PrincipalAll";
        public const string AccessAll = "SecurityView.Filter.AccessAll";
        public const string AccessAllow = "SecurityView.Filter.AccessAllow";
        public const string AccessDeny = "SecurityView.Filter.AccessDeny";

        public const string Allow = "SecurityView.Access.Allow";
        public const string Deny = "SecurityView.Access.Deny";

        /// <summary>{0} = the ACE type in hexadecimal: an entry that is neither allow nor deny.</summary>
        public const string OtherType = "SecurityView.Access.Other";

        /// <summary>{0} = allow or deny: the entry has a condition that is not shown.</summary>
        public const string Conditional = "SecurityView.Access.Conditional";

        /// <summary>{0} = the number of allow entries, {1} = of deny entries.</summary>
        public const string GroupSummary = "SecurityView.Group.Summary";

        public const string ScopeThis = "SecurityView.Scope.This";
        public const string ScopeThisAndAll = "SecurityView.Scope.ThisAndAll";
        public const string ScopeAll = "SecurityView.Scope.All";
        public const string ScopeThisAndChildren = "SecurityView.Scope.ThisAndChildren";
        public const string ScopeChildren = "SecurityView.Scope.Children";
        public const string ScopeNothing = "SecurityView.Scope.Nothing";

        /// <summary>{0} = the class of the descendant objects.</summary>
        public const string ScopeThisAndAllOf = "SecurityView.Scope.ThisAndAllOf";

        /// <summary>{0} = the class.</summary>
        public const string ScopeAllOf = "SecurityView.Scope.AllOf";

        /// <summary>{0} = the class.</summary>
        public const string ScopeThisAndChildrenOf = "SecurityView.Scope.ThisAndChildrenOf";

        /// <summary>{0} = the class.</summary>
        public const string ScopeChildrenOf = "SecurityView.Scope.ChildrenOf";

        public const string SourceUnknown = "SecurityView.Source.Unknown";

        /// <summary>{0} = the name of an object type: how it is set apart in a sentence.</summary>
        public const string Quoted = "SecurityView.Quoted";

        /// <summary>{0} = the class that is the object type of a right other than create or delete child (quoted).</summary>
        public const string ClassObjectType = "SecurityView.ClassObjectType";

        /// <summary>{0} = the class.</summary>
        public const string RightCreateChildOf = "SecurityView.Right.CreateChildOf";

        /// <summary>{0} = the class.</summary>
        public const string RightDeleteChildOf = "SecurityView.Right.DeleteChildOf";

        public const string RiskHigh = "SecurityView.Risk.High";
        public const string RiskWarning = "SecurityView.Risk.Warning";

        /// <summary>{0} = the level, {1} = the reason.</summary>
        public const string RiskText = "SecurityView.Risk.Text";

        public const string ReasonFullControl = "SecurityView.Reason.FullControl";
        public const string ReasonChangePermissions = "SecurityView.Reason.ChangePermissions";
        public const string ReasonChangeOwner = "SecurityView.Reason.ChangeOwner";
        public const string ReasonResetPassword = "SecurityView.Reason.ResetPassword";
        public const string ReasonReplication = "SecurityView.Reason.Replication";
        public const string ReasonAllExtendedRights = "SecurityView.Reason.AllExtendedRights";
        public const string ReasonWriteAllProperties = "SecurityView.Reason.WriteAllProperties";

        /// <summary>{0} = the attribute.</summary>
        public const string ReasonSensitiveAttribute = "SecurityView.Reason.SensitiveAttribute";
        public const string ReasonCreateOrDeleteChildren = "SecurityView.Reason.CreateOrDeleteChildren";
        public const string ReasonDeleteSubtree = "SecurityView.Reason.DeleteSubtree";
        public const string ReasonDelete = "SecurityView.Reason.Delete";
        public const string ReasonWriteProperty = "SecurityView.Reason.WriteProperty";
        public const string ReasonValidatedWrite = "SecurityView.Reason.ValidatedWrite";
        public const string ReasonBroadOwner = "SecurityView.Reason.BroadOwner";

        public const string SettingProtectChildren = "SecurityView.Setting.ProtectChildren";

        public const string NoteNotFound = "SecurityView.Note.NotFound";
        public const string NoteNotReadable = "SecurityView.Note.NotReadable";
        public const string NoteMalformed = "SecurityView.Note.Malformed";
        public const string NoteNoDacl = "SecurityView.Note.NoDacl";
        public const string NoteEmptyDacl = "SecurityView.Note.EmptyDacl";
        public const string NoteDomainNames = "SecurityView.Note.DomainNames";
        public const string NoteCatalogNames = "SecurityView.Note.CatalogNames";

        /// <summary>{0} = why.</summary>
        public const string NoteSources = "SecurityView.Note.Sources";

        /// <summary>The operator stopped the read after the list was shown.</summary>
        public const string NoteIncomplete = "SecurityView.Note.Incomplete";

        public const string TrusteeCreatorGroup = "SecurityView.Trustee.CreatorGroup";
        public const string TrusteeOwnerRights = "SecurityView.Trustee.OwnerRights";
        public const string TrusteeNetwork = "SecurityView.Trustee.Network";
        public const string TrusteeInteractive = "SecurityView.Trustee.Interactive";
        public const string TrusteeService = "SecurityView.Trustee.Service";
        public const string TrusteeAnonymous = "SecurityView.Trustee.Anonymous";
        public const string TrusteeRemoteInteractive = "SecurityView.Trustee.RemoteInteractive";
        public const string TrusteeThisOrganization = "SecurityView.Trustee.ThisOrganization";
        public const string TrusteeLocalService = "SecurityView.Trustee.LocalService";
        public const string TrusteeNetworkService = "SecurityView.Trustee.NetworkService";
        public const string TrusteeOtherOrganization = "SecurityView.Trustee.OtherOrganization";

        public const string SetResetPassword = "SecurityView.Name.ResetPassword";
        public const string SetChangePassword = "SecurityView.Name.ChangePassword";
        public const string SetSendAs = "SecurityView.Name.SendAs";
        public const string SetReceiveAs = "SecurityView.Name.ReceiveAs";
        public const string SetSendTo = "SecurityView.Name.SendTo";
        public const string SetGetChanges = "SecurityView.Name.GetChanges";
        public const string SetGetChangesAll = "SecurityView.Name.GetChangesAll";
        public const string SetGetChangesFiltered = "SecurityView.Name.GetChangesInFilteredSet";
        public const string SetReplicationSynchronize = "SecurityView.Name.ReplicationSynchronize";
        public const string SetReplicationTopology = "SecurityView.Name.ReplicationTopology";
        public const string SetReanimateTombstones = "SecurityView.Name.ReanimateTombstones";
        public const string SetEnroll = "SecurityView.Name.Enroll";
        public const string SetAutoEnroll = "SecurityView.Name.AutoEnroll";
        public const string SetApplyGroupPolicy = "SecurityView.Name.ApplyGroupPolicy";
        public const string SetUnexpirePassword = "SecurityView.Name.UnexpirePassword";
        public const string SetValidatedSpn = "SecurityView.Name.ValidatedSpn";
        public const string SetValidatedDnsHostName = "SecurityView.Name.ValidatedDnsHostName";
        public const string SetSelfMembership = "SecurityView.Name.SelfMembership";
        public const string SetAccountRestrictions = "SecurityView.Name.AccountRestrictions";
        public const string SetMembership = "SecurityView.Name.Membership";
        public const string SetGeneralInformation = "SecurityView.Name.GeneralInformation";
        public const string SetPersonalInformation = "SecurityView.Name.PersonalInformation";
        public const string SetPublicInformation = "SecurityView.Name.PublicInformation";
        public const string SetLogonInformation = "SecurityView.Name.LogonInformation";
        public const string SetWebInformation = "SecurityView.Name.WebInformation";
        public const string SetEmailInformation = "SecurityView.Name.EmailInformation";
        public const string SetRemoteAccessInformation = "SecurityView.Name.RemoteAccessInformation";

        /// <summary>The heading of the states of the managed settings.</summary>
        public const string SettingsHeader = "SecurityView.SettingsHeader";

        /// <summary>The filters hide every entry.</summary>
        public const string EmptyFiltered = "SecurityView.EmptyFiltered";

        public const string ClearFilters = "SecurityView.ClearFilters";

        public const string ExportCsv = "SecurityView.Export";

        /// <summary>{0} = the name of the object: the suggested file name starts with it.</summary>
        public const string ExportFileTitle = "SecurityView.Export.FileTitle";
    }
}
