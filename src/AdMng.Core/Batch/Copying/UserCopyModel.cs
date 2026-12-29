using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Copying;

// The model of "copy user" (docs/dev/p3-copy-user.md 6). Everything here lives in memory only (rule 1) and every ToString
// prints kinds, counts and flags – never a value, a DN or a name.

/// <summary>A copied attribute of the template with its values in the pipeline form (hex for <c>logonHours</c>).</summary>
/// <param name="Attribute">The LDAP display name.</param>
/// <param name="Values">The values, as they are (paths are rewritten per new account, <see cref="UserCopyRow.Attributes"/>).</param>
public sealed record UserCopyAttribute(string Attribute, IReadOnlyList<string> Values)
{
    /// <summary>A path attribute: the new logon name is substituted.</summary>
    public bool IsPath => UserCopyPolicy.IsPath(Attribute);

    public override string ToString() => $"{Attribute}: {Values.Count} values";
}

/// <summary>An attribute the schema marks and the template holds, but that is not copied.</summary>
/// <param name="Attribute">The LDAP display name.</param>
/// <param name="Reason">Why.</param>
public sealed record UserCopySkipped(string Attribute, UserCopySkipReason Reason)
{
    public override string ToString() => $"{Attribute}: {Reason}";
}

/// <summary>A group of an account (of the template of <em>copy user</em>, or of the source of <em>copy memberships</em>): a direct membership or the primary group.</summary>
public sealed record UserCopyGroup
{
    public required string DistinguishedName { get; init; }

    /// <summary>The group's <c>sAMAccountName</c> (else its RDN).</summary>
    public required string Name { get; init; }

    public string? Sid { get; init; }

    /// <summary>A group of the privileged group catalogue or protected by AdminSDHolder (<c>adminCount = 1</c>).</summary>
    public bool IsPrivileged { get; init; }

    /// <summary>The template's primary group (<c>primaryGroupID</c>; never in <c>memberOf</c>).</summary>
    public bool IsPrimary { get; init; }

    /// <summary>The RID of the group, or null without a SID.</summary>
    public uint? Rid => AdConvert.GetRid(Sid);

    /// <summary>Domain Users, the primary group of every new user.</summary>
    public bool IsDomainUsers => Rid == WellKnownRids.DomainUsers;

    /// <summary>The box is checked at the start (<see cref="UserCopyPolicy.IsGroupSelectedByDefault"/>).</summary>
    public bool SelectedByDefault => UserCopyPolicy.IsGroupSelectedByDefault(IsPrivileged);

    public override string ToString() => $"Copy group (primary={IsPrimary}, privileged={IsPrivileged})";
}

/// <summary>The account options of a copy: what the template has and, in the request, what the new account gets.</summary>
/// <param name="Disabled"><em>Account is disabled</em>.</param>
/// <param name="PasswordNeverExpires"><c>DONT_EXPIRE_PASSWORD</c>.</param>
/// <param name="CannotChangePassword"><em>User cannot change password</em> (two deny entries, not a flag).</param>
/// <param name="SmartCardRequired"><c>SMARTCARD_REQUIRED</c>.</param>
/// <param name="NotDelegated"><c>NOT_DELEGATED</c> (<em>Account is sensitive and cannot be delegated</em>).</param>
public sealed record UserCopyFlags(
    bool Disabled = false,
    bool PasswordNeverExpires = false,
    bool CannotChangePassword = false,
    bool SmartCardRequired = false,
    bool NotDelegated = false)
{
    /// <summary>The <c>userAccountControl</c> bits these options add to the new account (not <c>ACCOUNTDISABLE</c>).</summary>
    public UserAccountControl AddedAccountControl =>
        (PasswordNeverExpires ? UserAccountControl.DontExpirePassword : UserAccountControl.None)
        | (SmartCardRequired ? UserAccountControl.SmartcardRequired : UserAccountControl.None)
        | (NotDelegated ? UserAccountControl.NotDelegated : UserAccountControl.None);

    /// <summary><em>User must change password</em> is impossible: the password never expires or the user may not change it.</summary>
    public bool ExcludesMustChange => PasswordNeverExpires || CannotChangePassword;

    public override string ToString() =>
        $"Copy flags ({new[] { Disabled, PasswordNeverExpires, CannotChangePassword, SmartCardRequired, NotDelegated }.Count(f => f)} set)";
}

/// <summary>A template account as <see cref="IUserCopyReader"/> read it (memory only).</summary>
public sealed record UserCopyTemplate
{
    public required string DistinguishedName { get; init; }

    /// <summary><see cref="ObjectKind.User"/> or <see cref="ObjectKind.InetOrgPerson"/>: the class of the new account.</summary>
    public ObjectKind Kind { get; init; } = ObjectKind.User;

    /// <summary>The object's name (<c>cn</c>).</summary>
    public string Name { get; init; } = string.Empty;

    public string SamAccountName { get; init; } = string.Empty;

    public string? UserPrincipalName { get; init; }

    /// <summary>The copied attributes the template holds, by name (<c>manager</c> among them).</summary>
    public IReadOnlyList<UserCopyAttribute> Attributes { get; init; } = [];

    /// <summary>Marked attributes the template holds that are not copied, by name.</summary>
    public IReadOnlyList<UserCopySkipped> Skipped { get; init; } = [];

    public UserCopyFlags Flags { get; init; } = new();

    /// <summary>The account options of the template that are never copied (<see cref="UserCopyPolicy.RefusedFlags"/>).</summary>
    public UserAccountControl RefusedFlags { get; init; }

    /// <summary>False: <em>User cannot change password</em> could not be read and is off.</summary>
    public bool PermissionsReadable { get; init; } = true;

    /// <summary>The template's expiry date when it is in the future (it is copied).</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>The template's expiry date when it is past (it is not copied).</summary>
    public DateTimeOffset? ExpiredAt { get; init; }

    /// <summary>The direct memberships (<c>memberOf</c>) without Domain Users and the primary group, by name.</summary>
    public IReadOnlyList<UserCopyGroup> Groups { get; init; } = [];

    /// <summary>The template's primary group (Domain Users for most accounts); null when it could not be read.</summary>
    public UserCopyGroup? PrimaryGroup { get; init; }

    /// <summary>The DN of the domain's Domain Users; null when it could not be read.</summary>
    public string? DomainUsersDn { get; init; }

    /// <summary>The template is a member of Domain Users by <c>memberOf</c> (its primary group is another one).</summary>
    public bool IsDomainUsersMember { get; init; }

    /// <summary>The findings of the reading (<see cref="UserCopyIssueCodes"/>).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    /// <summary>No error: the template can be copied.</summary>
    public bool CanCopy => Issues.All(i => i.Severity != IssueSeverity.Error);

    /// <summary>The groups checked at the start: the memberships and the primary group (Domain Users excluded).</summary>
    public IReadOnlyList<string> DefaultGroupDns =>
    [
        .. Groups.Where(g => g.SelectedByDefault).Select(g => g.DistinguishedName),
        .. PrimaryGroup is { IsDomainUsers: false, SelectedByDefault: true } primary ? new[] { primary.DistinguishedName } : [],
    ];

    public override string ToString() =>
        $"Copy template ({Kind}, attributes={Attributes.Count}, skipped={Skipped.Count}, groups={Groups.Count}, issues={Issues.Count})";
}

/// <summary>
/// One new account: the names the operator typed, everything else follows the naming rules. A typed name is never changed; a
/// taken one is an error.
/// </summary>
public sealed record UserCopyPerson
{
    public string GivenName { get; init; } = string.Empty;

    public string Initials { get; init; } = string.Empty;

    public string Surname { get; init; } = string.Empty;

    /// <summary>The typed object name (<c>cn</c>); null follows the rules.</summary>
    public string? Name { get; init; }

    public string? DisplayName { get; init; }

    public string? SamAccountName { get; init; }

    /// <summary>The typed UPN, or its prefix only (the UPN suffix of the copy is added).</summary>
    public string? UserPrincipalName { get; init; }

    public string? Mail { get; init; }

    public override string ToString() =>
        $"Copy person (typed={new[] { Name, DisplayName, SamAccountName, UserPrincipalName, Mail }.Count(v => !string.IsNullOrWhiteSpace(v))})";
}

/// <summary>What to create from a template.</summary>
public sealed record UserCopyRequest
{
    public required UserCopyTemplate Template { get; init; }

    /// <summary>The container the accounts are created in.</summary>
    public required string ContainerDn { get; init; }

    public required IReadOnlyList<UserCopyPerson> People { get; init; }

    /// <summary>The naming part of an F3 naming profile (rules, mail domain, counters, collisions, sanitizing).</summary>
    public BulkCreateRules Rules { get; init; } = new();

    /// <summary>The UPN suffixes of the forest (<c>uPNSuffixes</c>).</summary>
    public IReadOnlyList<string> UpnSuffixes { get; init; } = [];

    /// <summary>The chosen UPN suffix; null picks it (<see cref="UserCopyPolicy.UpnSuffixFor"/>).</summary>
    public string? UpnSuffix { get; init; }

    public UserCopyFlags Flags { get; init; } = new();

    /// <summary>A password is set (typed or generated); false creates the accounts disabled and without one.</summary>
    public bool SetPassword { get; init; } = true;

    /// <summary><em>User must change password at next logon</em>; off when <see cref="UserCopyFlags.ExcludesMustChange"/>.</summary>
    public bool MustChangeAtLogon { get; init; } = true;

    /// <summary>The expiry date of the new accounts; null = never.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>The length of generated passwords (several people); never below the domain minimum.</summary>
    public int GeneratedLength { get; init; } = 16;

    /// <summary>The copied attributes the operator unchecked.</summary>
    public IReadOnlyCollection<string> ExcludedAttributes { get; init; } = [];

    /// <summary>The checked groups; the template's primary group among them makes it the primary group.</summary>
    public IReadOnlyList<string> GroupDns { get; init; } = [];

    /// <summary>The counter numbers of the previous computation (row number → number).</summary>
    public IReadOnlyDictionary<int, int> PinnedNumbers { get; init; } = new Dictionary<int, int>();

    public int MaxParallelLookups { get; init; } = 4;

    /// <summary>The request as the dialog starts: the template's options, expiry and groups.</summary>
    public static UserCopyRequest From(UserCopyTemplate template, string containerDn, params IReadOnlyList<UserCopyPerson> people)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(containerDn);
        ArgumentNullException.ThrowIfNull(people);
        return new UserCopyRequest
        {
            Template = template,
            ContainerDn = containerDn,
            People = people,
            Flags = template.Flags,
            ExpiresAt = template.ExpiresAt,
            GroupDns = template.DefaultGroupDns,
        };
    }

    public override string ToString() =>
        $"Copy request (people={People.Count}, excluded attributes={ExcludedAttributes.Count}, groups={GroupDns.Count}, password={SetPassword})";
}

/// <summary>One computed account.</summary>
public sealed record UserCopyRow
{
    /// <summary>The row of the F3 computation: names, identifiers and their findings.</summary>
    public required BulkCreateRow Row { get; init; }

    /// <summary>The template values this account gets, paths rewritten (a computed or typed value is not repeated here).</summary>
    public IReadOnlyList<UserCopyAttribute> Attributes { get; init; } = [];

    /// <summary>The findings of the copy (paths, privileged groups, smart card).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    public int Number => Row.Number;

    /// <summary>The F3 status, raised by the copy's findings.</summary>
    public BulkRowStatus Status => Issues.Any(i => i.Severity == IssueSeverity.Error)
        ? BulkRowStatus.Error
        : Row.Status == BulkRowStatus.Ok && Issues.Any(i => i.Severity == IssueSeverity.Warning)
            ? BulkRowStatus.Warning
            : Row.Status;

    public override string ToString() => $"Copy row {Number}: {Status}, {Attributes.Count} attributes, {Issues.Count} issues";
}

/// <summary>The result of <see cref="IUserCopyPlanner.ComputeAsync"/>: what would be created (reads only).</summary>
public sealed record UserCopyComputation
{
    public required UserCopyRequest Request { get; init; }

    /// <summary>The F3 computation of the names, the run checks and the groups.</summary>
    public required BulkCreateComputation Bulk { get; init; }

    public required IReadOnlyList<UserCopyRow> Rows { get; init; }

    /// <summary>The UPN suffix of the run.</summary>
    public required string UpnSuffix { get; init; }

    /// <summary>The run issues of the F3 computation and of the copy.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    /// <summary>A run issue is an error: nothing can be planned.</summary>
    public bool HasRunErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);

    public override string ToString() => $"Copy computation ({Rows.Count} rows, {Issues.Count} run issues)";
}
