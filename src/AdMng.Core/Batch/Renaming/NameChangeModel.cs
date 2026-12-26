using AdMng.Core.ActiveDirectory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Renaming;

// The model of the surname change (docs/dev/p3-wizards.md 3). Everything here lives in memory only (rule 1) and every
// ToString prints kinds, fields, counts and flags – never a value, a DN or a name.

/// <summary>A value of the surname change window.</summary>
public enum NameChangeField
{
    /// <summary><c>sn</c>.</summary>
    Surname,

    /// <summary><c>givenName</c>.</summary>
    GivenName,

    /// <summary><c>displayName</c>.</summary>
    DisplayName,

    /// <summary><c>cn</c> (the object is renamed).</summary>
    FullName,

    /// <summary><c>userPrincipalName</c>; the suffix stays.</summary>
    UserPrincipalName,

    /// <summary><c>mail</c> and the primary SMTP address; the domain stays.</summary>
    Mail,

    /// <summary><c>sAMAccountName</c>; written only when the operator asks.</summary>
    SamAccountName,
}

/// <summary>How the values are proposed.</summary>
public enum NameChangeMode
{
    /// <summary>The old name is replaced inside the current value (the account's format stays).</summary>
    KeepFormat,

    /// <summary>The naming rules of an F3 profile; a field without a usable rule falls back to <see cref="KeepFormat"/>.</summary>
    NamingRules,
}

/// <summary>Where a proposed value came from.</summary>
public enum NameChangeOrigin
{
    /// <summary>The old name was found and replaced (or no name changes, and the value is proposed as it is).</summary>
    Replaced,

    /// <summary>A naming rule.</summary>
    Rule,

    /// <summary>A name changes but the value does not contain the old one: it stays.</summary>
    Unchanged,

    /// <summary>
    /// The value holds the new name already (updated by hand, or a second surname that contains the first): it stays.
    /// </summary>
    AlreadyNew,

    /// <summary>Nothing to propose: the account has no current value.</summary>
    None,
}

/// <summary>A user or inetOrgPerson as <see cref="NameChangeReader"/> read it (memory only).</summary>
public sealed record NameChangeAccount
{
    public required string DistinguishedName { get; init; }

    public ObjectKind Kind { get; init; } = ObjectKind.User;

    /// <summary>The object's name (<c>cn</c>).</summary>
    public string Name { get; init; } = string.Empty;

    public string? GivenName { get; init; }

    public string? Surname { get; init; }

    public string? Initials { get; init; }

    public string? DisplayName { get; init; }

    public string? SamAccountName { get; init; }

    public string? UserPrincipalName { get; init; }

    public string? Mail { get; init; }

    /// <summary><c>proxyAddresses</c>, complete.</summary>
    public IReadOnlyList<string> ProxyAddresses { get; init; } = [];

    public UserAccountControl AccountControl { get; init; }

    /// <summary>Protected by AdminSDHolder (<c>adminCount = 1</c>).</summary>
    public bool IsAdminProtected { get; init; }

    public bool HasServicePrincipalName { get; init; }

    public string? HomeDirectory { get; init; }

    public string? ProfilePath { get; init; }

    public string? ScriptPath { get; init; }

    /// <summary>The values of the other attributes the naming rules name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> RuleValues { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The findings of the reading (an error: the account cannot be changed).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    public bool CanChange => Issues.All(i => i.Severity != IssueSeverity.Error);

    public bool RequiresSmartCard => AccountControl.HasFlag(UserAccountControl.SmartcardRequired);

    /// <summary>The current address: the primary SMTP address, else <c>mail</c>; null without both.</summary>
    public string? PrimaryAddress =>
        MailAddressList.From(ProxyAddresses).PrimarySmtp is { Length: > 0 } primary ? primary : string.IsNullOrEmpty(Mail) ? null : Mail;

    /// <summary><c>mail</c> and the primary SMTP address exist and differ; a new address replaces both.</summary>
    public bool MailDiffersFromPrimary =>
        !string.IsNullOrEmpty(Mail)
        && MailAddressList.From(ProxyAddresses).PrimarySmtp is { } primary
        && !MailAddressRules.SameAddress(primary, Mail);

    /// <summary>
    /// The values a change is computed from are the same as <paramref name="other"/>'s (the window reads the account again
    /// before planning; nothing is planned from stale values).
    /// </summary>
    public bool HasSameValues(NameChangeAccount other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Ldap.DistinguishedName.AreEqual(DistinguishedName, other.DistinguishedName)
            && Kind == other.Kind
            && Name == other.Name
            && GivenName == other.GivenName
            && Surname == other.Surname
            && Initials == other.Initials
            && DisplayName == other.DisplayName
            && SamAccountName == other.SamAccountName
            && UserPrincipalName == other.UserPrincipalName
            && Mail == other.Mail
            && AccountControl == other.AccountControl
            && HomeDirectory == other.HomeDirectory
            && ProfilePath == other.ProfilePath
            && ScriptPath == other.ScriptPath
            && SameSet(ProxyAddresses, other.ProxyAddresses)
            && RuleValues.Count == other.RuleValues.Count
            && RuleValues.All(p => other.RuleValues.TryGetValue(p.Key, out var values) && p.Value.SequenceEqual(values, StringComparer.Ordinal));
    }

    public override string ToString() =>
        $"Name change account ({Kind}, upn={(UserPrincipalName is not null)}, addresses={ProxyAddresses.Count}, issues={Issues.Count})";

    private static bool SameSet(IReadOnlyList<string> first, IReadOnlyList<string> second) =>
        first.Count == second.Count && first.Order(StringComparer.Ordinal).SequenceEqual(second.Order(StringComparer.Ordinal), StringComparer.Ordinal);
}

/// <summary>What the operator typed.</summary>
/// <param name="Surname">The new surname; empty keeps the current one.</param>
/// <param name="GivenName">The new given name; null or empty keeps the current one.</param>
/// <param name="Mode">How the values are proposed.</param>
/// <param name="Rules">The compiled naming rules (<see cref="NameChangeMode.NamingRules"/>).</param>
public sealed record NameChangeInput(
    string Surname,
    string? GivenName = null,
    NameChangeMode Mode = NameChangeMode.KeepFormat,
    NameChangeRules? Rules = null)
{
    public override string ToString() => $"Name change input ({Mode}, given name={(GivenName is not null)}, rules={(Rules is not null)})";
}

/// <summary>One proposed value.</summary>
/// <param name="Field">The value.</param>
/// <param name="Current">The account's value; null without one.</param>
/// <param name="Proposed">The proposal; null with <see cref="NameChangeOrigin.None"/>.</param>
/// <param name="Origin">Where the proposal came from.</param>
public sealed record NameChangeValue(NameChangeField Field, string? Current, string? Proposed, NameChangeOrigin Origin)
{
    /// <summary>The proposal differs from the current value.</summary>
    public bool IsChange => Proposed is not null && !string.Equals(Current, Proposed, StringComparison.Ordinal);

    /// <summary>The box of the value starts checked: a change, but never of <c>sAMAccountName</c>.</summary>
    public bool AppliedByDefault => IsChange && Field != NameChangeField.SamAccountName;

    public override string ToString() => $"{Field}: {Origin} (change={IsChange})";
}

/// <summary>The proposals for every <see cref="NameChangeField"/>.</summary>
/// <param name="Values">One value per field, in the order of the fields.</param>
public sealed record NameChangeProposal(IReadOnlyList<NameChangeValue> Values)
{
    public NameChangeValue this[NameChangeField field] => Values.First(v => v.Field == field);

    public override string ToString() => $"Name change proposal ({Values.Count(v => v.IsChange)} changes)";
}

/// <summary>The values to write; null leaves the value. <c>sAMAccountName</c> is null unless the operator asks.</summary>
public sealed record NameChangeChoice
{
    public string? Surname { get; init; }

    public string? GivenName { get; init; }

    public string? DisplayName { get; init; }

    /// <summary>The new <c>cn</c>.</summary>
    public string? FullName { get; init; }

    public string? UserPrincipalName { get; init; }

    public string? Mail { get; init; }

    public string? SamAccountName { get; init; }

    /// <summary>The old primary address stays as an alias.</summary>
    public bool KeepOldAddress { get; init; } = true;

    /// <summary>The values whose box starts checked (<see cref="NameChangeValue.AppliedByDefault"/>).</summary>
    public static NameChangeChoice From(NameChangeProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        string? Value(NameChangeField field) => proposal[field] is { AppliedByDefault: true } value ? value.Proposed : null;
        return new NameChangeChoice
        {
            Surname = Value(NameChangeField.Surname),
            GivenName = Value(NameChangeField.GivenName),
            DisplayName = Value(NameChangeField.DisplayName),
            FullName = Value(NameChangeField.FullName),
            UserPrincipalName = Value(NameChangeField.UserPrincipalName),
            Mail = Value(NameChangeField.Mail),
        };
    }

    public override string ToString() =>
        $"Name change choice ({new[] { Surname, GivenName, DisplayName, FullName, UserPrincipalName, Mail, SamAccountName }.Count(v => !string.IsNullOrWhiteSpace(v))} values, keep old address={KeepOldAddress})";
}
