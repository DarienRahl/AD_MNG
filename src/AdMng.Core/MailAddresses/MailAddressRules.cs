using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Correspondence.Mailboxes;
using AdMng.Core.Messaging;
using AdMng.Core.Model;

namespace AdMng.Core.MailAddresses;

/// <summary>
/// What the change planner, the reader and the view model share about mail addresses (docs/dev/p3-mail-addresses.md 3, 4, 5,
/// docs/dev/p3-exchange-attributes.md): validity, the object kinds, the attributes read and checked, and the marks of an
/// email address policy and of a mailbox.
/// </summary>
public static class MailAddressRules
{
    /// <summary>The longest local part of an address (RFC 5321).</summary>
    public const int MaxLocalPartLength = 64;

    /// <summary>The longest address (the schema's rangeUpper of <c>mail</c>).</summary>
    public const int MaxAddressLength = 256;

    /// <summary>The longest <c>mailNickname</c> Exchange accepts.</summary>
    public const int MaxNicknameLength = 64;

    /// <summary>Set by Exchange on a recipient that an email address policy covers (and by the two attributes below).</summary>
    public const string PoliciesIncludedAttribute = "msExchPoliciesIncluded";

    /// <summary>Holds <see cref="PolicyOffMark"/> when <em>Automatically update email addresses</em> is off.</summary>
    public const string PoliciesExcludedAttribute = "msExchPoliciesExcluded";

    /// <summary>The Exchange display type of a recipient.</summary>
    public const string RecipientDisplayTypeAttribute = "msExchRecipientDisplayType";

    /// <summary>The Exchange mailbox type of a recipient.</summary>
    public const string RecipientTypeDetailsAttribute = MailboxTypes.RecipientTypeDetails;

    /// <summary>The value of <see cref="PoliciesExcludedAttribute"/> that switches the email address policy off.</summary>
    public const string PolicyOffMark = "{26491CFC-9E50-4857-861B-0CB8DF22B5D7}";

    /// <summary>The database of a mailbox on an Exchange server.</summary>
    public const string HomeMailboxDatabaseAttribute = "homeMDB";

    /// <summary>Set on an account whose mailbox is in Exchange Online (a remote mailbox).</summary>
    public const string RemoteRecipientTypeAttribute = "msExchRemoteRecipientType";

    private const string NicknameSymbols = "!#$%&'*+-/=?^_`{|}~.";

    /// <summary>The attributes of a recipient read for the mail window and by the planner for the checks.</summary>
    public static IReadOnlyList<string> RecipientAttributes { get; } =
    [
        Attr.ObjectClass, Attr.Name, Attr.DisplayName, Attr.Mail, Attr.ProxyAddresses, Attr.MailNickname, Attr.TargetAddress,
        Attr.HideFromAddressLists, PoliciesIncludedAttribute, PoliciesExcludedAttribute, RecipientDisplayTypeAttribute,
        RecipientTypeDetailsAttribute, HomeMailboxDatabaseAttribute, RemoteRecipientTypeAttribute,
    ];

    /// <summary>
    /// The attributes whose writes turn the address checks on for a plan without a mail operation (see
    /// <see cref="NeedsChecks(IEnumerable{string})"/>). <c>mail</c> alone is not one of them.
    /// </summary>
    public static IReadOnlyList<string> CheckedAttributes { get; } = [Attr.ProxyAddresses, Attr.MailNickname, Attr.TargetAddress];

    /// <summary>The custom attributes of Exchange, <c>extensionAttribute1</c> to <c>extensionAttribute15</c>.</summary>
    public static IReadOnlyList<string> CustomAttributes { get; } =
        [.. Enumerable.Range(1, 15).Select(i => $"extensionAttribute{i}")];

    /// <summary>The kinds the mail operations apply to: users, inetOrgPerson, contacts and groups.</summary>
    public static bool IsMailRecipient(ObjectKind kind) =>
        kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Contact or ObjectKind.Group;

    /// <summary>Addresses are compared without case.</summary>
    public static bool SameAddress(string? first, string? second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A stored or new address is one mailbox <c>local@domain</c> (<see cref="UserMessageRules.TryParseAddress"/>) with nothing
    /// around it, a local part of at most <see cref="MaxLocalPartLength"/> and at most <see cref="MaxAddressLength"/> characters.
    /// </summary>
    public static bool IsValidAddress(string? address) =>
        UserMessageRules.TryParseAddress(address, out var parsed)
        && parsed.Length == address!.Length
        && parsed.Length <= MaxAddressLength
        && parsed.LastIndexOf('@') <= MaxLocalPartLength;

    /// <summary>The domain as typed, without surrounding spaces and a leading <c>@</c>.</summary>
    public static string NormalizeDomain(string? domain) => (domain ?? string.Empty).Trim().TrimStart('@').Trim();

    /// <summary>Whether <paramref name="domain"/> (normalized) can be the domain of an address.</summary>
    public static bool IsValidDomain(string domain)
    {
        ArgumentNullException.ThrowIfNull(domain);
        return domain.Length > 0 && !domain.Contains('@', StringComparison.Ordinal) && IsValidAddress("a@" + domain);
    }

    /// <summary>The part before the last <c>@</c>; null when there is none or it is empty.</summary>
    public static string? LocalPartOf(string? address)
    {
        var at = address?.LastIndexOf('@') ?? -1;
        return at > 0 ? address![..at] : null;
    }

    /// <summary>The part after the last <c>@</c> as stored; null when there is none or it is empty.</summary>
    public static string? DomainOf(string? address)
    {
        var at = address?.LastIndexOf('@') ?? -1;
        return at >= 0 && at < address!.Length - 1 ? address[(at + 1)..] : null;
    }

    /// <summary>The domain of the address is <paramref name="domain"/> (not a subdomain of it), without case.</summary>
    public static bool IsInDomain(string? address, string domain) =>
        DomainOf(address) is { } own && string.Equals(own, domain, StringComparison.OrdinalIgnoreCase);

    /// <summary><c>targetAddress</c> in the form <c>SMTP:address</c> (the prefix in any case).</summary>
    public static bool IsTargetAddress(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var address = ProxyAddress.Parse(value);
        return address.IsSmtp && IsValidAddress(address.Address);
    }

    /// <summary>
    /// A <c>mailNickname</c> Exchange accepts: ASCII letters, digits, <c>!#$%&amp;'*+-/=?^_`{|}~</c>, periods (not first, last or
    /// doubled) and the characters U+00A1 to U+00FF, at most <see cref="MaxNicknameLength"/>; so no space and no <c>@</c>.
    /// </summary>
    public static bool IsAcceptedNickname(string nickname)
    {
        ArgumentNullException.ThrowIfNull(nickname);
        return nickname.Length is > 0 and <= MaxNicknameLength
            && nickname[0] != '.'
            && nickname[^1] != '.'
            && !nickname.Contains("..", StringComparison.Ordinal)
            && nickname.All(c => char.IsAsciiLetterOrDigit(c) || NicknameSymbols.Contains(c, StringComparison.Ordinal) || c is >= '\u00A1' and <= '\u00FF');
    }

    /// <summary>
    /// Whether a caller turns <see cref="PlanningOptions.CheckMailAddresses"/> on (and gives the forest reader) for these
    /// operations: one of them writes one of <see cref="CheckedAttributes"/>, or is a mail operation (which runs the checks
    /// anyway).
    /// </summary>
    public static bool NeedsChecks(IEnumerable<BatchOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        return operations.Any(operation => operation switch
        {
            AddMailAliasOperation or SetPrimaryMailOperation or SetPrimaryMailAddressOperation or RemoveMailDomainOperation
                or AlignMailOperation => true,
            SetAttributeOperation set => IsChecked(set.Attribute),
            SetValuesOperation set => IsChecked(set.Attribute),
            ClearAttributeOperation clear => IsChecked(clear.Attribute),
            AddValuesOperation add => IsChecked(add.Attribute),
            RemoveValuesOperation remove => IsChecked(remove.Attribute),
            FindReplaceOperation replace => IsChecked(replace.Attribute),
            _ => false,
        });
    }

    /// <summary>
    /// The same for the attributes a sheet or a CSV file writes: whether one of them is one of
    /// <see cref="CheckedAttributes"/> (names without case).
    /// </summary>
    public static bool NeedsChecks(IEnumerable<string> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        return attributes.Any(IsChecked);
    }

    /// <summary>
    /// A typed <c>targetAddress</c> as it is stored: without surrounding spaces, an address without a type gets <c>SMTP:</c> and
    /// <c>smtp:</c> (in any case) becomes <c>SMTP:</c>. Another type and an empty text stay. It does not validate: see
    /// <see cref="IsTargetAddress"/>.
    /// </summary>
    public static string NormalizeTargetAddress(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return trimmed;
        }

        var address = ProxyAddress.Parse(trimmed);
        return address.Prefix.Length == 0 || address.IsSmtp
            ? $"{ProxyAddress.PrimarySmtpPrefix}:{address.Address}"
            : trimmed;
    }

    /// <summary>
    /// The account has a mailbox: on an Exchange server (<see cref="HomeMailboxDatabaseAttribute"/>) or in Exchange Online
    /// (<see cref="RemoteRecipientTypeAttribute"/>). The object must have been read with both attributes.
    /// </summary>
    public static bool HasMailbox(DirectoryObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.Has(HomeMailboxDatabaseAttribute) || obj.Has(RemoteRecipientTypeAttribute);
    }

    /// <summary>
    /// An email address policy covers the recipient: Exchange marked it (one of the three attributes) and automatic updates
    /// are not switched off (<see cref="PolicyOffMark"/> is not among <see cref="PoliciesExcludedAttribute"/>).
    /// </summary>
    public static bool PolicyApplies(DirectoryObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (obj.Has(PoliciesIncludedAttribute) || obj.Has(RecipientDisplayTypeAttribute) || obj.Has(RecipientTypeDetailsAttribute))
            && !obj.GetStrings(PoliciesExcludedAttribute).Contains(PolicyOffMark, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsChecked(string? attribute) =>
        attribute is not null && CheckedAttributes.Contains(attribute, StringComparer.OrdinalIgnoreCase);
}
