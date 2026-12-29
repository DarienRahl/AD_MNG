using AdMng.Core.Model;

namespace AdMng.Core.Batch;

/// <summary>Kind of a single planned directory change.</summary>
public enum ChangeAction
{
    /// <summary>
    /// Modify attributes of the object (one LDAP modify request for all <see cref="PlannedChange.Attributes"/>). The
    /// planners put replace/clear changes and value additions/removals into separate steps, because the executor sends
    /// them with different semantics (compare-and-swap vs. permissive) and each must report its own outcome.
    /// </summary>
    Modify,

    /// <summary>Administrative password reset (unicodePwd). <see cref="PlannedChange.Password"/> holds the new password.</summary>
    ResetPassword,

    /// <summary>Add the object to the group in <see cref="PlannedChange.TargetDn"/> (modifies the group).</summary>
    AddMember,

    /// <summary>Remove the object from the group in <see cref="PlannedChange.TargetDn"/> (modifies the group).</summary>
    RemoveMember,

    /// <summary>Rename: <see cref="PlannedChange.TargetDn"/> holds the new escaped RDN, e.g. <c>CN=Jan Nowak</c>.</summary>
    Rename,

    /// <summary>Move: <see cref="PlannedChange.TargetDn"/> holds the new parent container DN.</summary>
    Move,

    /// <summary>Delete the object (<see cref="PlannedChange.DeleteSubtree"/> for containers).</summary>
    Delete,

    /// <summary>
    /// SYSVOL (design note docs/dev/k-computers-and-gpo.md 3.3): create the GPO folder <c>{GUID}</c> of the object (a group
    /// policy container) with <c>Machine</c>, <c>User</c> and <c>GPT.INI</c> (<c>[General]\r\nVersion=0\r\n</c>).
    /// <see cref="PlannedChange.Sysvol"/> names the GPO.
    /// </summary>
    CreateGpoFolder,

    /// <summary>
    /// SYSVOL: write one file of the GPO folder (<see cref="PlannedChange.Sysvol"/>: path, old content or null for a new
    /// file, new content). Staged, verified and switched by the GPO transaction together with the other content steps of the
    /// object and committed by its <see cref="SetGpoVersion"/>.
    /// </summary>
    WriteGpoFile,

    /// <summary>SYSVOL: delete one file of the GPO folder (<see cref="PlannedChange.Sysvol"/> carries its old content for verification and rollback).</summary>
    DeleteGpoFile,

    /// <summary>SYSVOL: read the container's DACL now, map it to file rights and write it as the DACL of the GPO folder.</summary>
    SyncGpoFolderSecurity,

    /// <summary>SYSVOL: write the given folder DACL (<see cref="SysvolChange.NewFolderSecurity"/>; rollbacks of a sync).</summary>
    SetGpoFolderSecurity,

    /// <summary>
    /// GPO version (<see cref="PlannedChange.GpoVersion"/>): the <c>Version=</c> line of <c>GPT.INI</c>, then
    /// <c>versionNumber</c> of the container as compare-and-swap - the commit point of the GPO transaction.
    /// </summary>
    SetGpoVersion,

    /// <summary>SYSVOL: delete the whole GPO folder (not reversible; with <see cref="SysvolChange.OnlyIfPristine"/> only an unchanged new folder).</summary>
    DeleteGpoFolder,

    /// <summary>Create the object at <see cref="ObjectPlan.DistinguishedName"/> with <see cref="PlannedChange.Attributes"/> as initial values.</summary>
    Create,

    /// <summary>
    /// Restore a deleted object from the AD Recycle Bin (or reanimate a tombstone): <see cref="ObjectPlan.DistinguishedName"/>
    /// is the DN of the deleted object in CN=Deleted Objects, <see cref="PlannedChange.TargetDn"/> the full DN it gets back
    /// (its original or a new name under its original or a new parent). See <see cref="RecycleBin.PlanRestoreAsync"/>.
    /// </summary>
    Restore,

    /// <summary>
    /// Change the DACL of the object: <see cref="PlannedChange.Acl"/> holds the explicit ACEs to add and to remove. The
    /// executor reads nTSecurityDescriptor (DACL), applies the delta (<see cref="Security.DaclEditor"/>) - computed again
    /// from that DACL for a permission option (<see cref="PlannedChange.AceRequirements"/>) - and writes the result with the
    /// SD flags control DACL_SECURITY_INFORMATION – owner, group and SACL are never written.
    /// </summary>
    ModifySecurity,

    /// <summary>
    /// SYSVOL (K3): write one file of the central store <c>&lt;domain&gt;\Policies\PolicyDefinitions</c>
    /// (<see cref="PlannedChange.Sysvol"/>: path below the store, old content or null for a new file, new content). The
    /// central store steps of an object are staged, verified and switched as one transaction (no version number).
    /// </summary>
    WritePolicyDefinitionsFile,

    /// <summary>SYSVOL (K3): delete one file of the central store (<see cref="PlannedChange.Sysvol"/> carries its old content).</summary>
    DeletePolicyDefinitionsFile,

    /// <summary>
    /// DNS (track N, docs/dev/n2-dns-writes.md 4): add, change or delete <c>dnsRecord</c> values of the <c>dnsNode</c> at
    /// <see cref="ObjectPlan.DistinguishedName"/> (<see cref="PlannedChange.Dns"/>): the node is added, or its values are
    /// checked against those of the preview and then modified in one request. Stays before the CA actions.
    /// </summary>
    WriteDnsRecords,

    /// <summary>
    /// CA (P2a, docs/dev/p-certificate-services.md 3.3, 3.5): issue a certificate on behalf of the object (a user) through an
    /// enrollment agent and write its key files – <see cref="PlannedChange.CertificateAuthority"/> with
    /// <see cref="CertificateAuthorityChange.Issuance"/>; a typed password in <see cref="PlannedChange.Password"/>. Not reversible
    /// (the undo is a revocation); a pending request is a success of the step.
    /// </summary>
    IssueCertificate,

    /// <summary>CA (P4a): approve a pending request (<c>ResubmitRequest</c>, <i>Officer</i>; not reversible).</summary>
    ApproveCertificateRequest,

    /// <summary>CA (P4a): deny a pending request (<c>DenyRequest</c>, <i>Officer</i>; not reversible).</summary>
    DenyCertificateRequest,

    /// <summary>CA (P4a): revoke a certificate with a reason and a time (<i>Officer</i>; reversible only with <i>certificateHold</i>).</summary>
    RevokeCertificate,

    /// <summary>CA (P4a): take a <i>certificateHold</i> revocation back (<i>Officer</i>; reversible – hold again).</summary>
    UnrevokeCertificate,

    /// <summary>CA (P4a): publish the base and/or delta CRL (<c>PublishCRLs</c>, <i>Administrator</i>; not reversible).</summary>
    PublishCrl,

    /// <summary>
    /// CA (P2b, docs/dev/p2b-certificate-issuance.md): submit a certificate request to the CA for a chosen template –
    /// <see cref="PlannedChange.CertificateAuthority"/> with <see cref="CertificateAuthorityChange.Request"/> (a PKCS#10 of a
    /// file, or a server certificate whose key the program makes); a server certificate's typed <c>.pfx</c> password is in
    /// <see cref="PlannedChange.Password"/>. Not reversible (the undo is a revocation, or a denial of a pending request).
    /// </summary>
    SubmitCertificateRequest,
}

/// <summary>How <see cref="AttributeChange.NewValues"/> relate to the current values.</summary>
public enum AttributeChangeKind
{
    /// <summary>The attribute will contain exactly <see cref="AttributeChange.NewValues"/>.</summary>
    Replace,

    /// <summary><see cref="AttributeChange.NewValues"/> are added to the existing values.</summary>
    AddValues,

    /// <summary><see cref="AttributeChange.NewValues"/> are removed from the existing values.</summary>
    RemoveValues,

    /// <summary>All values removed.</summary>
    Clear,
}

/// <summary>A planned change of one attribute with its value before and after (for the diff preview and rollback).</summary>
/// <param name="Attribute">LDAP display name.</param>
/// <param name="Kind">Semantics of <paramref name="NewValues"/>.</param>
/// <param name="OldValues">
/// Values read from the directory while planning. A linked DN list with removals and additions has two changes; the
/// addition, which follows the removal, has here what the removal leaves.
/// </param>
/// <param name="NewValues">Values to write (see <paramref name="Kind"/>).</param>
public sealed record AttributeChange(
    string Attribute,
    AttributeChangeKind Kind,
    IReadOnlyList<string> OldValues,
    IReadOnlyList<string> NewValues)
{
    /// <summary>Resulting values after the change (for the preview "after" column).</summary>
    public IReadOnlyList<string> ResultValues => Kind switch
    {
        AttributeChangeKind.Replace => NewValues,
        AttributeChangeKind.Clear => [],
        AttributeChangeKind.AddValues => OldValues
            .Concat(NewValues.Where(n => !OldValues.Contains(n, StringComparer.OrdinalIgnoreCase)))
            .ToArray(),
        AttributeChangeKind.RemoveValues => OldValues
            .Where(o => !NewValues.Contains(o, StringComparer.OrdinalIgnoreCase))
            .ToArray(),
        _ => NewValues,
    };
}

/// <summary>Severity of a validation finding.</summary>
public enum IssueSeverity
{
    Info,
    Warning,

    /// <summary>The object (or change) will not be executed.</summary>
    Error,
}

/// <summary>
/// A validation finding. <see cref="Code"/> is stable and used by the UI to show a localized message;
/// <see cref="Message"/> is an English fallback with details.
/// </summary>
public sealed record ValidationIssue(IssueSeverity Severity, string Code, string Message, string? Attribute = null)
{
    /// <summary>
    /// Values for the placeholders (<c>{0}</c>, <c>{1}</c> …) of the localized text of <see cref="Code"/> - file names,
    /// counts, domain names; never secrets. Empty: the text takes the attribute's name, or none.
    /// </summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];
}

/// <summary>Stable issue codes produced by planners and validators.</summary>
public static class IssueCodes
{
    public const string NotFound = "NotFound";
    public const string Ambiguous = "Ambiguous";
    public const string NotWritable = "NotWritable";
    public const string ReadOnlyAttribute = "ReadOnlyAttribute";
    public const string UnknownAttribute = "UnknownAttribute";
    public const string SingleValued = "SingleValued";
    public const string TooLong = "TooLong";
    public const string TooShort = "TooShort";
    public const string InvalidValue = "InvalidValue";
    public const string MandatoryAttribute = "MandatoryAttribute";
    public const string Duplicate = "Duplicate";
    public const string DuplicateInBatch = "DuplicateInBatch";
    public const string TemplateError = "TemplateError";
    public const string NotApplicable = "NotApplicable";
    public const string ProtectedObject = "ProtectedObject";
    public const string AdminSdHolder = "AdminSdHolder";
    public const string CriticalSystemObject = "CriticalSystemObject";
    public const string NotReversible = "NotReversible";
    public const string Conflict = "Conflict";
    public const string NoChange = "NoChange";
    public const string BinaryNotSupported = "BinaryNotSupported";
    public const string InvalidCombination = "InvalidCombination";
    public const string PasswordNeverExpiresConflict = "PasswordNeverExpiresConflict";
    public const string TargetIsSameContainer = "TargetIsSameContainer";
    public const string CannotCreateChild = "CannotCreateChild";

    /// <summary>Disabling, deleting or resetting the account of a domain controller (use the demotion of the role instead).</summary>
    public const string DomainControllerAccount = "DomainControllerAccount";

    /// <summary>A domain controller is moved out of OU=Domain Controllers (default Group Policy of DCs no longer applies).</summary>
    public const string DomainControllerOutsideOu = "DomainControllerOutsideOu";

    /// <summary>Resetting a computer account breaks the computer's trust relationship until it is re-joined or repaired.</summary>
    public const string ComputerTrustLost = "ComputerTrustLost";

    /// <summary>Deleting a computer deletes its child objects too – BitLocker recovery passwords among them.</summary>
    public const string DeletesBitLockerRecovery = "DeletesBitLockerRecovery";

    /// <summary>The DACL of the object could not be read (no right to read permissions, or no descriptor).</summary>
    public const string SecurityNotReadable = "SecurityNotReadable";

    /// <summary>The object has child objects and the delete does not include the subtree.</summary>
    public const string HasChildren = "HasChildren";

    /// <summary>
    /// Restore: the original parent container of a deleted object is deleted as well (or does not exist any more) and is
    /// not restored with it - select the parent too, or restore to another container.
    /// </summary>
    public const string ParentDeleted = "ParentDeleted";

    /// <summary>Restore: the parent container is restored in the same plan but cannot be restored, so neither can the child.</summary>
    public const string ParentNotRestored = "ParentNotRestored";

    /// <summary>Restore: the chosen target container does not exist (any more) or is not a valid container.</summary>
    public const string TargetNotFound = "TargetNotFound";

    /// <summary>Restore: an object with the same name already exists in the target container.</summary>
    public const string AlreadyExists = "AlreadyExists";

    /// <summary>Restore: the deleted object was recycled (its deleted object lifetime expired) and cannot be restored.</summary>
    public const string Recycled = "Recycled";

    /// <summary>
    /// Restore without the AD Recycle Bin: the object is reanimated from a tombstone and gets back only the few
    /// attributes a tombstone keeps (group memberships and most other attributes are lost).
    /// </summary>
    public const string TombstoneReanimation = "TombstoneReanimation";

    /// <summary>A GPO plan writes content files of an object without a <see cref="ChangeAction.SetGpoVersion"/> step.</summary>
    public const string GpoVersionMissing = "GpoVersionMissing";

    /// <summary>A GPO folder exceeds the limits of an in-memory copy (entries, file size, plan size).</summary>
    public const string GpoTooLarge = "GpoTooLarge";

    /// <summary>A half of the GPO version is at 65 535 and cannot be raised.</summary>
    public const string GpoVersionOverflow = "GpoVersionOverflow";

    /// <summary>The GPO folder holds leftovers of an interrupted write (<c>*.admng-*.tmp</c>); the plan deletes them.</summary>
    public const string SysvolLeftovers = "SysvolLeftovers";

    /// <summary>SYSVOL of the session's DC cannot be written (the message says why).</summary>
    public const string SysvolUnavailable = "SysvolUnavailable";

    /// <summary>The default GPOs (Default Domain Policy, Default Domain Controllers Policy) cannot be deleted.</summary>
    public const string DefaultGpo = "DefaultGpo";

    /// <summary>
    /// MS16-072: neither Authenticated Users nor Domain Computers can read the GPO after the change, so clients cannot
    /// read its user part either.
    /// </summary>
    public const string Ms16072Read = "Ms16072Read";

    /// <summary>
    /// GPO delete in a forest with other domains: links from their OUs are found only on their own DCs, so the delete does
    /// not remove them (the domains are listed).
    /// </summary>
    public const string GpoLinkedElsewhere = "GpoLinkedElsewhere";

    /// <summary>Imported settings name security principals or UNC paths of another domain (migration tables are not supported).</summary>
    public const string GpoForeignReferences = "GpoForeignReferences";

    /// <summary>
    /// The GPO holds settings kept as directory objects below CN=Machine/CN=User (software installation, wireless or wired
    /// network policies) that a copy, backup, restore or import of Sternik AD does not carry.
    /// </summary>
    public const string GpoDirectorySettings = "GpoDirectorySettings";

    /// <summary>Restore: the backup's WMI filter does not exist in this domain; the GPO is restored without its filter link.</summary>
    public const string GpoWmiFilterMissing = "GpoWmiFilterMissing";

    /// <summary>Restore: the backup comes from another domain ({0}): restore it there or import its settings.</summary>
    public const string GpoBackupOtherDomain = "GpoBackupOtherDomain";

    /// <summary>Restore of a deleted GPO without its last version (no Recycle Bin): the version jumps well above the backup's.</summary>
    public const string GpoVersionJump = "GpoVersionJump";

    /// <summary>"Usuń pozostały folder": the GPO container exists (again), so its SYSVOL folder is not left over.</summary>
    public const string GpoExists = "GpoExists";

    /// <summary>Restore of a deleted GPO: a SYSVOL folder with its GUID is left over (delete it first).</summary>
    public const string GpoFolderExists = "GpoFolderExists";

    /// <summary>A copied or restored GPO gets exactly the source's explicit permissions; the default entries it lacks are removed.</summary>
    public const string GpoPermissionsReplaced = "GpoPermissionsReplaced";

    /// <summary>Restored or imported preferences still hold GPP passwords (<c>cpassword</c>, MS14-025) that every domain user can decrypt.</summary>
    public const string GpoGppPassword = "GpoGppPassword";

    /// <summary>Administrative templates (K3): the computer configuration of the GPO is disabled, so clients do not apply the change yet.</summary>
    public const string GpoComputerPartDisabled = "GpoComputerPartDisabled";

    /// <summary>Administrative templates (K3): the user configuration of the GPO is disabled, so clients do not apply the change yet.</summary>
    public const string GpoUserPartDisabled = "GpoUserPartDisabled";

    /// <summary>"Zaktualizuj szablony" (K3): the central store does not exist yet; the update creates it.</summary>
    public const string CentralStoreCreated = "CentralStoreCreated";

    // K7 settings copy, remove, merge and cleanup (docs/dev/k-computers-and-gpo.md 21.5, 21.8); arguments as documented.
    /// <summary>Copy/remove (K7): a masked or secret value ({1}, technical key) of GPO {0} – also preference items with cpassword (MS14-025) – is never copied.</summary>
    public const string GpoSettingSecret = "GpoSettingSecret";

    /// <summary>Copy/remove (K7): the unit {1} (technical key) of GPO {0} cannot be copied or removed by Sternik AD (scripts, [Registry Keys]/[File Security], audit options, comments, unreadable, truncated, ambiguous items, items of a scoped collection).</summary>
    public const string GpoSettingUnsupported = "GpoSettingUnsupported";

    /// <summary>Copy/remove (K7): the selected unit {1} (technical key) is no longer in GPO {0} as it was found (deleted or moved since the search).</summary>
    public const string GpoSettingNotFound = "GpoSettingNotFound";

    /// <summary>Copy (K7): the value of {1} (technical key) in GPO {0} changed since the search; the value read now is copied.</summary>
    public const string GpoSettingChanged = "GpoSettingChanged";

    /// <summary>Copy/remove/merge (K7): not every setting of GPO {0} could be read (a file too large or with too many entries), so its units are not used.</summary>
    public const string GpoSettingIncomplete = "GpoSettingIncomplete";

    /// <summary>Copy (K7): the same setting {0} (technical key) was selected from two source GPOs; both are refused (no silent last-wins).</summary>
    public const string GpoSettingAmbiguous = "GpoSettingAmbiguous";

    /// <summary>Copy (K7): GPO {0} already sets {1} (technical key); conflict mode Skip keeps the target's setting.</summary>
    public const string GpoSettingSkipped = "GpoSettingSkipped";

    /// <summary>Copy (K7): the client-side extension or snap-in pair of {1} (technical key) is unknown – the source GPO {0} does not list it and the target does not either – so the unit is not copied (clients would ignore it).</summary>
    public const string GpoSettingExtensionUnknown = "GpoSettingExtensionUnknown";

    /// <summary>Copy/remove (K7): the administrative template {1} (policy id) of GPO {0} needs the ADMX templates, which are not loaded.</summary>
    public const string GpoSettingNoDefinitions = "GpoSettingNoDefinitions";

    /// <summary>Copy (K7): the registry value {1} (technical key) belongs to an administrative template GPO {0} configures; copying it would change that policy.</summary>
    public const string GpoSettingPolicyOwned = "GpoSettingPolicyOwned";

    /// <summary>Copy (K7): GPO {0} has variants of {1} (technical key) with other item-level targeting; they are kept and the copied item is added after them.</summary>
    public const string GpoSettingConditionalKept = "GpoSettingConditionalKept";

    /// <summary>Copy/remove/merge (K7): the preference item {1} (technical key) of GPO {0} has "Remove this item when it is no longer applied": clients undo it (drive unmapped, local user or group deleted and created again) before a copy applies.</summary>
    public const string GpoSettingRemovePolicy = "GpoSettingRemovePolicy";

    /// <summary>Copy/merge (K7): {1} (technical key) comes from a disabled configuration half of GPO {0}: dormant there, active in the target (merge leaves it out).</summary>
    public const string GpoSettingSourcePartDisabled = "GpoSettingSourcePartDisabled";

    /// <summary>Copy (K7): password, lockout or forced-logoff settings copied into GPO {0}, which is not linked to the domain head: they apply to the computers' local accounts only.</summary>
    public const string GpoAccountPolicyBelowDomain = "GpoAccountPolicyBelowDomain";

    /// <summary>Copy (K7): Kerberos policy copied into GPO {0}, which is not linked to the domain head: it has no effect there.</summary>
    public const string GpoKerberosPolicyBelowDomain = "GpoKerberosPolicyBelowDomain";

    /// <summary>Copy (K7): {0} source GPOs selected, at most {1} per copy.</summary>
    public const string GpoCopyTooManySources = "GpoCopyTooManySources";

    /// <summary>Cleanup (K7): GPO {0} changed (version or links) since the cleanup analysis; the delete is refused until it is analysed again.</summary>
    public const string GpoChangedSinceAnalysis = "GpoChangedSinceAnalysis";

    /// <summary>Merge (K7): GPO {0} has {1} settings that cannot be copied, so it cannot be merged (the window lists them).</summary>
    public const string GpoMergeNotCopyable = "GpoMergeNotCopyable";

    /// <summary>Merge (K7): {1} comments or script files of GPO {0} are not carried over (they are not settings).</summary>
    public const string GpoMergeNotCarried = "GpoMergeNotCarried";

    /// <summary>Merge (K7): GPO {0} holds {1} files below Machine/ or User/ that Sternik AD does not read (folder redirection, software installation …), so it cannot be merged.</summary>
    public const string GpoMergeUnparsedFiles = "GpoMergeUnparsedFiles";

    /// <summary>Merge (K7): GPO {0} precedes GPO {1} in some containers and follows it in others; choose the conflict mode explicitly.</summary>
    public const string GpoMergeOrderMixed = "GpoMergeOrderMixed";

    /// <summary>Merge (K7): the link sets of GPO {0} (A) and {1} (B) differ: containers only A links ({2}) start getting B's other settings, containers only B links ({3}) start getting A's settings.</summary>
    public const string GpoMergeLinksDiffer = "GpoMergeLinksDiffer";

    /// <summary>Merge (K7): in {2}, GPO {0} ranks above GPO {1} or its link is enforced or enabled where {1}'s is not; {0}'s settings move to {1}'s weaker position there.</summary>
    public const string GpoMergeLinkOptionsDiffer = "GpoMergeLinkOptionsDiffer";

    /// <summary>Merge (K7): GPOs {0} and {1} apply to different security principals.</summary>
    public const string GpoMergeSecurityFilterDiffers = "GpoMergeSecurityFilterDiffers";

    /// <summary>Merge (K7): GPOs {0} and {1} have different WMI filters.</summary>
    public const string GpoMergeWmiFilterDiffers = "GpoMergeWmiFilterDiffers";

    /// <summary>Merge (K7): in {2}, other GPOs are linked between GPO {0} and GPO {1}: {0}'s settings take {1}'s position there and pass them in precedence.</summary>
    public const string GpoMergeLinkedBetween = "GpoMergeLinkedBetween";

    // Value assignment (design note docs/dev/phase3-card-assignment.md D13); arguments as documented, the stored value
    // masked for a secret attribute.
    /// <summary>The value is already held by another object: {0} its name, {1} its DN, {2} the stored value, {3} the reading.</summary>
    public const string InUse = "InUse";

    /// <summary>As <see cref="InUse"/>, but the stored value matched through another reading (another format, or a digits-only value read the other way).</summary>
    public const string InUseOtherFormat = "InUseOtherFormat";

    /// <summary>The object already holds the value, or a value with a shared key ({0} the stored value): nothing is written.</summary>
    public const string AlreadyHolds = "AlreadyHolds";

    /// <summary>The value is added next to the values the object holds (the attribute keeps them).</summary>
    public const string SecondValue = "SecondValue";

    /// <summary>The stored value a rewrite swaps is gone: it changed since the source read it.</summary>
    public const string Changed = "Changed";

    /// <summary>
    /// Pending plan (docs/dev/r2-powershell-writes.md 5.2): the change needs an object that another change of the plan deletes,
    /// moves or renames.
    /// </summary>
    public const string PendingPlanConflict = "PendingPlanConflict";

    /// <summary>
    /// Pending plan (docs/dev/r2b-powershell-create.md 4): another object of the plan gets the same name in the container or
    /// the same logon name; the attribute says which.
    /// </summary>
    public const string PendingPlanDuplicate = "PendingPlanDuplicate";

    /// <summary>
    /// Pending plan, a warning: two new objects of the plan have the same values that identify a person (first and last name,
    /// employee ID or number, e-mail address, mobile phone).
    /// </summary>
    public const string PendingPlanSamePerson = "PendingPlanSamePerson";

    /// <summary>Pending plan: the typed password was discarded (the window's session ended), so the step cannot run.</summary>
    public const string PendingPasswordDiscarded = "PendingPasswordDiscarded";

    // Password replication policy of a read-only domain controller (docs/dev/p6-aduc-tabs.md 3.3).

    /// <summary>The allowed list gets a privileged or very broad principal ({0} its name): its passwords could be cached on the RODC.</summary>
    public const string RodcCachesPrivileged = "RodcCachesPrivileged";

    /// <summary>A default entry of the deny list ({0} its name) is removed.</summary>
    public const string RodcDenyRemoved = "RodcDenyRemoved";

    // The permission-based options (docs/dev/p5-acl.md); arguments as documented.

    /// <summary>Protection from accidental deletion does not apply to a domain or directory partition head.</summary>
    public const string ProtectNotApplicable = "ProtectNotApplicable";

    /// <summary>"User cannot change password" applies to users and inetOrgPerson only.</summary>
    public const string CannotChangePasswordNotApplicable = "CannotChangePasswordNotApplicable";

    /// <summary>"Manager can update membership list" applies to groups only.</summary>
    public const string ManagerUpdateNotApplicable = "ManagerUpdateNotApplicable";

    /// <summary>"Manager can update membership list" is turned on for a group without a manager.</summary>
    public const string GroupWithoutManager = "GroupWithoutManager";

    /// <summary>The manager ({0} its name) cannot be read: deleted, in another domain, or no right.</summary>
    public const string GroupManagerNotReadable = "GroupManagerNotReadable";

    /// <summary>The manager ({0} its name) has no SID (a contact), so no rights can be given to it.</summary>
    public const string GroupManagerWithoutSid = "GroupManagerWithoutSid";

    /// <summary>The account may not write the DACL of the object.</summary>
    public const string SecurityNotWritable = "SecurityNotWritable";

    /// <summary>Protecting: the DACL of the parent container ({0} its name) cannot be read.</summary>
    public const string ParentSecurityNotReadable = "ParentSecurityNotReadable";

    /// <summary>Protecting: the DACL of the parent container ({0} its name) may not be written.</summary>
    public const string ParentSecurityNotWritable = "ParentSecurityNotWritable";

    /// <summary>Protecting: the parent container ({0} its name) is part of the plan and has errors, so it is not written.</summary>
    public const string ParentHasErrors = "ParentHasErrors";

    /// <summary>An entry that also applies to child objects still holds the option, and it is not edited here.</summary>
    public const string PermissionOptionHeld = "PermissionOptionHeld";

    /// <summary>"User cannot change password" together with "User must change password at next logon".</summary>
    public const string CannotChangePasswordMustChange = "CannotChangePasswordMustChange";

    /// <summary>Info: protecting also changes the parent container ({0} its name).</summary>
    public const string ParentProtectionAdded = "ParentProtectionAdded";

    /// <summary>
    /// A manager ({0} its name) who cannot be read may still hold the entry: nothing tells which entry of the DACL is theirs.
    /// </summary>
    public const string GroupManagerEntryMayRemain = "GroupManagerEntryMayRemain";

    // Protection from accidental deletion on delete and move (docs/dev/p5-protection.md 4); all are warnings, names are
    // arguments only.

    /// <summary>Delete: the object is protected from accidental deletion, so the DC normally refuses it.</summary>
    public const string ProtectedFromDeletion = "ProtectedFromDeletion";

    /// <summary>Move: the object is protected from accidental deletion, so the DC may refuse it.</summary>
    public const string ProtectedFromMove = "ProtectedFromMove";

    /// <summary>Delete with the subtree: {0} objects inside are protected ({1} the names of some of them).</summary>
    public const string ProtectedContent = "ProtectedContent";

    /// <summary>Delete or move: the DACL of the object cannot be read, so it may be protected.</summary>
    public const string ProtectionUnknown = "ProtectionUnknown";

    /// <summary>Delete with the subtree: the DACL of {0} objects inside cannot be read, so they may be protected.</summary>
    public const string ContentProtectionUnknown = "ContentProtectionUnknown";

    // Delegation (docs/dev/p6-delegation.md 5); arguments as documented.

    /// <summary>A picked principal ({0} its name) does not exist any more.</summary>
    public const string DelegationPrincipalNotFound = "DelegationPrincipalNotFound";

    /// <summary>The principal ({0} its name) has no SID (a contact), so no rights can be given to it.</summary>
    public const string DelegationPrincipalWithoutSid = "DelegationPrincipalWithoutSid";

    /// <summary>The principal ({0} its name) is a distribution group, which cannot hold rights.</summary>
    public const string DelegationDistributionGroup = "DelegationDistributionGroup";

    /// <summary>The principal ({0} its name) is a user or computer account, not a group.</summary>
    public const string DelegationAccountPrincipal = "DelegationAccountPrincipal";

    /// <summary>The target ({0} its name) is Tier 0 or holds Tier 0 objects.</summary>
    public const string DelegationTier0Target = "DelegationTier0Target";

    /// <summary>The principal ({0} its name) is Tier 0 or a member of a Tier 0 group.</summary>
    public const string DelegationTier0Principal = "DelegationTier0Principal";

    /// <summary>The principal ({0} its name) is one that nearly everybody is (Domain Users, Domain Computers …).</summary>
    public const string DelegationBroadPrincipal = "DelegationBroadPrincipal";

    /// <summary>The Tier 0 checks could not run.</summary>
    public const string DelegationTier0NotChecked = "DelegationTier0NotChecked";

    /// <summary>Removal: the entry's trustee ({0} its name or SID) is not a domain SID, so Windows setup or a product may have set it.</summary>
    public const string DelegationNonDomainTrustee = "DelegationNonDomainTrustee";

    /// <summary>Removal: the object ({0} its name) is Tier 0.</summary>
    public const string DelegationTier0Object = "DelegationTier0Object";

    /// <summary>
    /// Removal: the object ({0} its name) is a Group Policy object, whose SYSVOL folder follows its permissions only through
    /// its own permission tabs.
    /// </summary>
    public const string DelegationGroupPolicy = "DelegationGroupPolicy";
}

/// <summary>One step for one object. Steps of an object run sequentially in list order.</summary>
public sealed record PlannedChange
{
    public required ChangeAction Action { get; init; }

    /// <summary>Attribute changes for <see cref="ChangeAction.Modify"/> / <see cref="ChangeAction.Create"/>.</summary>
    public IReadOnlyList<AttributeChange> Attributes { get; init; } = [];

    /// <summary>Group DN (membership), new parent DN (move), new RDN (rename) or the full new DN (restore).</summary>
    public string? TargetDn { get; init; }

    /// <summary>
    /// New password for <see cref="ChangeAction.ResetPassword"/>, or the typed key-file password of a
    /// <see cref="ChangeAction.IssueCertificate"/> (docs/dev/p-certificate-services.md 3.3) or of the <c>.pfx</c> of a
    /// <see cref="ChangeAction.SubmitCertificateRequest"/> server certificate (both never exported, never in a script, never
    /// shown back). Sensitive: never log, never persist.
    /// </summary>
    public string? Password { get; init; }

    /// <summary>SYSVOL step data (<see cref="ChangeAction.CreateGpoFolder"/> … <see cref="ChangeAction.DeleteGpoFolder"/>).</summary>
    public SysvolChange? Sysvol { get; init; }

    /// <summary>Old and new version of <see cref="ChangeAction.SetGpoVersion"/>.</summary>
    public GpoVersionChange? GpoVersion { get; init; }

    public bool DeleteSubtree { get; init; }

    /// <summary>ACEs added and removed by <see cref="ChangeAction.ModifySecurity"/> (a delta on the DACL read at execution).</summary>
    public Security.AclChange? Acl { get; init; }

    /// <summary>
    /// Rights that must or must not be in the DACL after a <see cref="ChangeAction.ModifySecurity"/> step of a permission
    /// option (docs/dev/p5-acl.md). When there are any, the executor computes the delta again from the DACL it reads instead
    /// of applying <see cref="Acl"/> (the delta of plan time, kept for the preview and the export), so what others changed
    /// meanwhile is kept and the wanted state is reached. Empty for every other step.
    /// </summary>
    public IReadOnlyList<Security.AceRequirement> AceRequirements { get; init; } = [];

    /// <summary>
    /// The <see cref="ChangeAction.ModifySecurity"/> step that writes only the entry of a container which protects objects below
    /// it (<see cref="ParentProtection.EntryStep"/>).
    /// </summary>
    public bool IsParentEntry { get; init; }

    /// <summary>CA step data (<see cref="ChangeAction.IssueCertificate"/> … <see cref="ChangeAction.PublishCrl"/>, <see cref="ChangeAction.SubmitCertificateRequest"/>).</summary>
    public CertificateAuthorityChange? CertificateAuthority { get; init; }

    /// <summary>The record values of <see cref="ChangeAction.WriteDnsRecords"/>.</summary>
    public DnsRecordChange? Dns { get; init; }

    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);

    /// <summary>
    /// Never print the password, nor SYSVOL content (paths and byte counts only), nor CA values (kinds only), nor DNS values
    /// (counts only).
    /// </summary>
    public override string ToString() =>
        $"{Action} target={TargetDn} attributes=[{string.Join(", ", Attributes.Select(a => a.Attribute))}]"
        + (Sysvol is null ? string.Empty : $" sysvol=[{Sysvol}]")
        + (GpoVersion is null ? string.Empty : $" version=[{GpoVersion}]")
        + (CertificateAuthority is null ? string.Empty : $" ca=[{CertificateAuthority}]")
        + (Dns is null ? string.Empty : $" dns=[{Dns}]");
}

/// <summary>
/// The entry of a container that protects objects below it from deletion (the deny of Delete all child objects,
/// docs/dev/p5-acl.md): the objects it serves, and the step of the container that writes the entry. It is a step of its own,
/// apart from a security step of the container's own. The preview follows the check boxes of those objects, a retry plans
/// them again, and an undo takes the entry out only after their protection.
/// </summary>
public sealed record ParentProtection
{
    /// <summary>The DNs of the objects whose protection the entry serves.</summary>
    public required IReadOnlyList<string> Children { get; init; }

    /// <summary>
    /// The security step that writes the entry and nothing else (<see cref="PlannedChange.IsParentEntry"/>), one of the
    /// object's <see cref="ObjectPlan.Changes"/>. A plan puts it first, so that another change of the container that fails
    /// does not leave the objects below it half protected; an undo takes it out last.
    /// </summary>
    public required PlannedChange EntryStep { get; init; }

    /// <summary>The entry is taken out (an undo): only when the protection of every object it serves is gone.</summary>
    public bool RemovesEntry => EntryStep.Acl is { Added.Count: 0, Removed.Count: > 0 };

    /// <summary>Counts only (no DNs).</summary>
    public override string ToString() => $"ParentProtection {{ Children = {Children.Count} }}";
}

/// <summary>All planned steps for one directory object.</summary>
public sealed record ObjectPlan
{
    /// <summary>DN of the object when the plan was made (for Create: the DN to create).</summary>
    public required string DistinguishedName { get; init; }

    /// <summary>Human readable name for the preview grid.</summary>
    public required string DisplayName { get; init; }

    public ObjectKind Kind { get; init; }

    /// <summary>objectClass values (needed by validators and executors), may be empty.</summary>
    public IReadOnlyList<string> ObjectClasses { get; init; } = [];

    /// <summary>
    /// objectGUID when the planner read it. Restore plans set it: a deleted object is best identified by its GUID (the
    /// PowerShell export uses it), its DN in CN=Deleted Objects is mangled.
    /// </summary>
    public Guid? ObjectGuid { get; init; }

    /// <summary>Source row number when planned from CSV (1-based, header excluded).</summary>
    public int? SourceRow { get; init; }

    /// <summary>
    /// The semantic PowerShell of this object (GPO cmdlets such as <c>New-GPO</c>, <c>New-GPLink</c>): when set, the exporter
    /// writes these commands instead of one line per step; an empty list means "covered by the command of an earlier object".
    /// </summary>
    public PowerShellEquivalent? PowerShell { get; init; }

    public IReadOnlyList<PlannedChange> Changes { get; init; } = [];

    /// <summary>
    /// The object is not a target of the request: it is in the plan only for the entry that protects objects below it
    /// (<see cref="ParentProtection"/>).
    /// </summary>
    public bool ForChildrenOnly { get; init; }

    /// <summary>Set when a step of this object writes the entry that protects objects below it.</summary>
    public ParentProtection? ParentProtection { get; init; }

    /// <summary>Object level findings (not found, protected object...).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    /// <summary>True when the object or any of its changes has an error - it will be skipped.</summary>
    public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error) || Changes.Any(c => c.HasErrors);

    public bool HasWarnings => Issues.Any(i => i.Severity == IssueSeverity.Warning)
        || Changes.Any(c => c.Issues.Any(i => i.Severity == IssueSeverity.Warning));

    /// <summary>Nothing to do (all values already as requested).</summary>
    public bool IsNoOp => Changes.Count == 0 || Changes.All(c => c.Action == ChangeAction.Modify && c.Attributes.Count == 0);

    /// <summary>
    /// The object without the entry for the objects below it (the same plan without <see cref="ParentProtection"/>); null when
    /// it is in the plan for that entry only.
    /// </summary>
    public ObjectPlan? WithoutParentEntry()
    {
        if (ParentProtection is null)
        {
            return this;
        }

        return ForChildrenOnly ? null : this with { Changes = [.. Changes.Where(c => !c.IsParentEntry)], ParentProtection = null };
    }

    /// <summary>
    /// The object with the entry for the objects below it and nothing else, so it is in the plan for them only; the object
    /// itself when it holds no such entry.
    /// </summary>
    public ObjectPlan ParentEntryOnly() => ParentProtection is not { } protection
        ? this
        : this with { Changes = [protection.EntryStep], Issues = [], ForChildrenOnly = true };
}

/// <summary>
/// A complete, previewable set of changes. Created by a planner, shown to the operator as a diff,
/// then executed by <see cref="IBatchExecutor"/>. Plans are in-memory only.
/// </summary>
public sealed record ChangePlan
{
    public required IReadOnlyList<ObjectPlan> Objects { get; init; }

    /// <summary>Short operator-facing description ("Set department on 120 users").</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>When the current values were read from the directory.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>DC the current values were read from (execution must use the same DC).</summary>
    public string? Server { get; init; }

    /// <summary>
    /// Execute the objects one by one in plan order and stop at the first failure, whatever the batch options say (every
    /// GPO plan: the container must exist before its children and before a container links it). The rollback of a
    /// sequential plan is sequential too and lists the objects in reverse order.
    /// </summary>
    public bool Sequential { get; init; }

    /// <summary>
    /// The objects that will run. A <see cref="Sequential"/> plan runs all or nothing: an error on any of its objects blocks
    /// every object (a GPO container skipped while its children and links run would leave them failing or dangling).
    /// </summary>
    public int ExecutableCount => IsBlocked ? 0 : Objects.Count(o => !o.HasErrors && !o.IsNoOp);

    /// <summary>A sequential plan with an error on any object: nothing of it runs.</summary>
    public bool IsBlocked => Sequential && Objects.Any(o => o.HasErrors);

    /// <summary>
    /// Execute the objects one at a time in plan order (parallelism 1, whatever the batch options say) – without the
    /// all-or-nothing of <see cref="Sequential"/>: an object with errors is skipped and a failed object does not stop the run
    /// (the CA plans of docs/dev/p-certificate-services.md 3.3 and 3.5: people are processed one at a time, Stop ends the run
    /// after the current person).
    /// </summary>
    public bool OneAtATime { get; init; }

    public int ErrorCount => Objects.Count(o => o.HasErrors);

    public int NoOpCount => Objects.Count(o => !o.HasErrors && o.IsNoOp);

    /// <summary>
    /// True when the plan contains a password that an export could include or a script must prompt for (results export must warn /
    /// mask). The typed key-file password of a <see cref="ChangeAction.IssueCertificate"/> and the typed <c>.pfx</c> password of
    /// a <see cref="ChangeAction.SubmitCertificateRequest"/> do not count: no report, export or script ever writes them or asks
    /// for them (<c>certreq</c> needs none), so they must not raise the export's question or the script's prompt line.
    /// </summary>
    public bool ContainsPasswords => Objects.Any(o => o.Changes.Any(c => c.Password is not null
        && c.Action is not (ChangeAction.IssueCertificate or ChangeAction.SubmitCertificateRequest)));
}
