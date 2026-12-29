using AdMng.Core.ActiveDirectory;
using AdMng.Core.MailAddresses;

namespace AdMng.Core.Batch;

/// <summary>
/// One operation configured by the operator in the batch editor and applied to every selected object.
/// Operations are declarative; <see cref="IChangePlanner"/> turns them into a concrete, previewable
/// <see cref="ChangePlan"/> using fresh values read from the directory.
/// </summary>
/// <remarks>
/// Value templates use the syntax described in <see cref="Templates.ITemplateEngine"/>, e.g.
/// <c>{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}@contoso.com</c>.
/// </remarks>
public abstract record BatchOperation;

/// <summary>Sets an attribute to the rendered template (single value). An empty result clears the attribute
/// only when <paramref name="EmptyClears"/> is true, otherwise the object is left unchanged.</summary>
public sealed record SetAttributeOperation(string Attribute, string ValueTemplate, bool EmptyClears = false) : BatchOperation;

/// <summary>Removes all values of an attribute.</summary>
public sealed record ClearAttributeOperation(string Attribute) : BatchOperation;

/// <summary>
/// Sets an attribute to exactly <paramref name="Values"/> (no templating: braces are literal text). An empty list
/// clears the attribute. Used by property sheets and the attribute editor, where the operator edits the final values.
/// </summary>
/// <remarks>Booleans are normalized to TRUE/FALSE; duplicates (per the attribute's matching rule) are dropped.</remarks>
public sealed record SetValuesOperation(string Attribute, IReadOnlyList<string> Values) : BatchOperation
{
    public override string ToString() => $"{nameof(SetValuesOperation)} {{ Attribute = {Attribute}, Values = {Values.Count} }}";
}

/// <summary>Adds values (templates) to a multi-valued attribute, e.g. proxyAddresses or otherTelephone.</summary>
public sealed record AddValuesOperation(string Attribute, IReadOnlyList<string> ValueTemplates) : BatchOperation;

/// <summary>Removes the given values from a multi-valued attribute (case-insensitive match).</summary>
public sealed record RemoveValuesOperation(string Attribute, IReadOnlyList<string> Values) : BatchOperation;

/// <summary>Find and replace in every value of an attribute (plain text or .NET regular expression).</summary>
public sealed record FindReplaceOperation(string Attribute, string Find, string Replace, bool UseRegex = false, bool MatchCase = false) : BatchOperation;

/// <summary>Enables or disables the account (userAccountControl ACCOUNTDISABLE bit).</summary>
public sealed record SetAccountEnabledOperation(bool Enabled) : BatchOperation;

/// <summary>Sets or clears one userAccountControl flag such as <see cref="UserAccountControl.DontExpirePassword"/>.
/// Use <see cref="SetAccountEnabledOperation"/> for ACCOUNTDISABLE.</summary>
public sealed record SetAccountFlagOperation(UserAccountControl Flag, bool Value) : BatchOperation;

/// <summary>Unlocks locked-out accounts (lockoutTime = 0). Objects that are not locked are skipped.</summary>
public sealed record UnlockAccountOperation : BatchOperation;

/// <summary>"User must change password at next logon": true sets pwdLastSet = 0, false sets pwdLastSet = -1 (now).</summary>
public sealed record RequirePasswordChangeOperation(bool Required) : BatchOperation;

/// <summary>Sets accountExpires. Null = never expires.</summary>
public sealed record SetAccountExpirationOperation(DateTimeOffset? ExpiresAt) : BatchOperation;

/// <summary>
/// Sets logonHours of user accounts to <paramref name="Hours"/> (UTC, see <see cref="LogonHours"/>). Like ADUC the
/// attribute is never cleared: "all hours" is written as 21 × 0xFF, but only when the account has a restriction - an
/// absent attribute already means all hours, so it is left alone. Other object kinds are skipped with a warning.
/// </summary>
public sealed record SetLogonHoursOperation(LogonHours Hours) : BatchOperation;

/// <summary>How new passwords are produced by <see cref="ResetPasswordOperation"/>.</summary>
public enum PasswordMode
{
    /// <summary>A unique random password per account (cryptographic RNG, complexity compliant).</summary>
    GenerateUnique,

    /// <summary>The same operator-provided password for every account.</summary>
    Fixed,
}

/// <summary>Administrative password reset, optionally forcing a change at next logon and unlocking.</summary>
public sealed record ResetPasswordOperation(
    PasswordMode Mode,
    string? FixedPassword = null,
    bool MustChangeAtNextLogon = true,
    bool UnlockAccount = true,
    int GeneratedLength = 16) : BatchOperation
{
    /// <summary>Never print the password in logs or ToString().</summary>
    public override string ToString() =>
        $"{nameof(ResetPasswordOperation)} {{ Mode = {Mode}, MustChangeAtNextLogon = {MustChangeAtNextLogon}, UnlockAccount = {UnlockAccount} }}";
}

/// <summary>Moves objects into another container / OU.</summary>
public sealed record MoveOperation(string TargetContainerDn) : BatchOperation;

/// <summary>Renames objects (new RDN value from a template, e.g. <c>{givenName} {sn}</c>).
/// Optionally also sets displayName to the same value (ADUC rename behaviour for users).</summary>
public sealed record RenameOperation(string NameTemplate, bool AlsoSetDisplayName = false) : BatchOperation
{
    /// <summary>
    /// With <see cref="AlsoSetDisplayName"/>: the display name follows the rename only while it is empty or equal to the
    /// current name (RDN value, case-insensitive); a display name maintained separately - "Kowalski Jan (IT)", or
    /// "Jan Kowalski" for <c>CN=jkowalski</c> - is kept. Used by the inline rename (F2), which has no preview.
    /// </summary>
    public bool KeepCustomDisplayName { get; init; }
}

/// <summary>Adds objects to groups (modifies the groups' member attribute, idempotent).</summary>
public sealed record AddToGroupsOperation(IReadOnlyList<string> GroupDns) : BatchOperation;

/// <summary>Removes objects from groups (idempotent).</summary>
public sealed record RemoveFromGroupsOperation(IReadOnlyList<string> GroupDns) : BatchOperation;

/// <summary>
/// One of ADUC's permission-based options (docs/dev/p5-acl.md): "Protect object from accidental deletion", "User cannot
/// change password" or "Manager can update membership list", turned on or off. It changes the DACL of the object (and, for
/// protecting, of its parent container) with <see cref="ChangeAction.ModifySecurity"/> steps. It cannot be combined with
/// delete, move or rename.
/// </summary>
public sealed record SetPermissionOptionOperation(Security.PermissionOption Option, bool Enabled) : BatchOperation;

/// <summary>Deletes objects. Cannot be combined with other operations.</summary>
public sealed record DeleteOperation(bool IncludeSubtree = false) : BatchOperation;

/// <summary>
/// Adds a secondary SMTP address (docs/dev/p3-mail-addresses.md 3): <c>smtp:local@domain</c>, unless the object has it
/// already. An object without a primary address gets <c>SMTP:</c> of its <c>mail</c> first; without <c>mail</c> it is
/// skipped. Users, inetOrgPerson, contacts and groups. <c>proxyAddresses</c> is written as a replace of the whole list.
/// </summary>
public sealed record AddMailAliasOperation(MailAddressPattern Address) : BatchOperation;

/// <summary>
/// Makes <c>local@domain</c> the primary SMTP address and <c>mail</c> (docs/dev/p3-mail-addresses.md 3): an alias that holds
/// it is promoted; the old primary (else the old <c>mail</c>) stays as <c>smtp:</c>, or is removed when
/// <paramref name="KeepOldAsAlias"/> is false. Users, inetOrgPerson, contacts and groups.
/// </summary>
public sealed record SetPrimaryMailOperation(MailAddressPattern Address, bool KeepOldAsAlias = true) : BatchOperation;

/// <summary>
/// Makes exactly <paramref name="Address"/> the primary SMTP address and <c>mail</c> (docs/dev/p3-wizards.md 7), like
/// <see cref="SetPrimaryMailOperation"/> but without a template: a template would clean up what the operator typed (the
/// surname change writes the address as it was typed). The old primary (else the old <c>mail</c>) stays as <c>smtp:</c>, or
/// is removed when <paramref name="KeepOldAsAlias"/> is false. An address that is not valid is an error. Runs the address
/// checks. Users, inetOrgPerson, contacts and groups.
/// </summary>
public sealed record SetPrimaryMailAddressOperation(string Address, bool KeepOldAsAlias = true) : BatchOperation
{
    /// <summary>The address is not printed.</summary>
    public override string ToString() =>
        $"{nameof(SetPrimaryMailAddressOperation)} {{ Address = {Address?.Length ?? 0} characters, KeepOldAsAlias = {KeepOldAsAlias} }}";
}

/// <summary>
/// Replaces the part of <c>userPrincipalName</c> after the last <c>@</c> with <paramref name="NewSuffix"/>
/// (docs/dev/p3-wizards.md 4, 7). The planner reads the current UPN of each account itself, so the change is computed from
/// fresh values (<see cref="UpnSuffixes.UpnSuffixRules.Change"/>): accounts without a UPN, with a service principal as UPN,
/// <c>krbtgt</c>, and - with <paramref name="FromSuffixes"/> - another suffix than those are left unchanged with a finding.
/// Users and inetOrgPerson.
/// </summary>
/// <param name="NewSuffix">The new suffix without <c>@</c>.</param>
/// <param name="FromSuffixes">The suffixes to change from; empty = any.</param>
public sealed record ChangeUpnSuffixOperation(string NewSuffix, IReadOnlyList<string> FromSuffixes) : BatchOperation
{
    /// <summary>The suffixes are not printed.</summary>
    public override string ToString() =>
        $"{nameof(ChangeUpnSuffixOperation)} {{ NewSuffix = {NewSuffix?.Length ?? 0} characters, FromSuffixes = {FromSuffixes?.Count ?? 0} }}";
}

/// <summary>
/// Removes the <c>smtp:</c> values of a domain (docs/dev/p3-mail-addresses.md 3); a primary address or a <c>mail</c> in it
/// stays, with a warning. Users, inetOrgPerson, contacts and groups.
/// </summary>
public sealed record RemoveMailDomainOperation(string Domain) : BatchOperation
{
    /// <summary>The domain is not printed.</summary>
    public override string ToString() => $"{nameof(RemoveMailDomainOperation)} {{ Domain = {Domain?.Length ?? 0} characters }}";
}

/// <summary>Sets <c>mail</c> to the primary SMTP address (docs/dev/p3-mail-addresses.md 3); without one the object is skipped.</summary>
public sealed record AlignMailOperation : BatchOperation;

/// <summary>
/// The quarantine note of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 5): appends the operator's text and a
/// dated marker to <c>description</c>, never removing what is there. The planner composes the value from the description it
/// reads itself. Users, inetOrgPerson and computers.
/// </summary>
/// <param name="Text">The operator's text (one line, <see cref="Quarantine.QuarantineNote.MaxTextLength"/> characters at most).</param>
/// <param name="Date">The date of the marker (the operator's local date).</param>
/// <param name="RecordOrigin">Note the object's container (without the domain part) in the marker.</param>
public sealed record MarkQuarantineOperation(string Text, DateOnly Date, bool RecordOrigin = true) : BatchOperation
{
    /// <summary>The text is not printed.</summary>
    public override string ToString() =>
        $"{nameof(MarkQuarantineOperation)} {{ Text = {Text?.Length ?? 0} characters, Date = {Date:yyyy-MM-dd}, RecordOrigin = {RecordOrigin} }}";
}

/// <summary>
/// "Resetuj konto" of a computer (K1 design note 4.6): a password reset of the machine account with a random password of
/// <see cref="GeneratedLength"/> characters generated at plan time that nobody sees - it is never shown, copied, exported or
/// written to a report. The computer loses its trust relationship until it is joined again or its secure channel is
/// repaired. Domain controllers are refused. Not reversible.
/// </summary>
public sealed record ResetComputerAccountOperation : BatchOperation
{
    /// <summary>Length of the generated machine password.</summary>
    public const int GeneratedLength = 120;
}
