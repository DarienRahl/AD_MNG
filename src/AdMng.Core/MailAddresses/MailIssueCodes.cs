namespace AdMng.Core.MailAddresses;

/// <summary>
/// The codes of the address checks and mail operations (docs/dev/p3-mail-addresses.md 7, p3-exchange-attributes.md 4). The
/// arguments of a finding are the placeholders of its localized text (<see cref="Batch.ValidationIssue.Arguments"/>); they hold addresses and names, which
/// stay in memory with the plan.
/// </summary>
public static class MailIssueCodes
{
    /// <summary>Error: <c>proxyAddresses</c> would have SMTP values but not exactly one <c>SMTP:</c>.</summary>
    public const string PrimaryCount = "MailPrimaryCount";

    /// <summary>Error: a new SMTP address or <c>mail</c> is not a valid address. Arguments: the address.</summary>
    public const string AddressInvalid = "MailAddressInvalid";

    /// <summary>
    /// Error: another object holds the address (of a new <c>proxyAddresses</c>, <c>mail</c> or <c>targetAddress</c> value).
    /// Arguments: the address (or value), the owner's name.
    /// </summary>
    public const string AddressInUse = "MailAddressInUse";

    /// <summary>Error: two objects of the plan would get the address. Arguments: the address (or value).</summary>
    public const string AddressInBatch = "MailAddressInBatch";

    /// <summary>Info: a forest of several domains without a global catalog - only this domain was searched.</summary>
    public const string CheckedInDomainOnly = "MailCheckedInDomainOnly";

    /// <summary>Info: <c>SMTP:</c> of <c>mail</c> is added, as the object had no primary address. Arguments: the address.</summary>
    public const string PrimaryFromMail = "MailPrimaryFromMail";

    /// <summary>Warning: there is no address to work from; the object is skipped.</summary>
    public const string NoPrimary = "MailNoPrimary";

    /// <summary>Warning: the primary address is in the domain whose aliases are removed; it stays. Arguments: the domain.</summary>
    public const string PrimaryInRemovedDomain = "MailPrimaryInRemovedDomain";

    /// <summary>Warning: <c>mail</c> is in the domain whose aliases are removed; it stays. Arguments: the domain.</summary>
    public const string MailInRemovedDomain = "MailInRemovedDomain";

    /// <summary>Warning: after the change <c>mail</c> is not the primary address.</summary>
    public const string MailDiffersFromPrimary = "MailDiffersFromPrimary";

    /// <summary>Warning: a new <c>targetAddress</c> is not <c>SMTP:address</c>.</summary>
    public const string TargetAddressFormat = "MailTargetAddressFormat";

    /// <summary>Warning: a new <c>mailNickname</c> has a character Exchange refuses.</summary>
    public const string NicknameCharacters = "MailNicknameCharacters";

    /// <summary>Warning: an email address policy covers the recipient and may overwrite the change.</summary>
    public const string PolicyMayOverwrite = "MailPolicyMayOverwrite";

    /// <summary>Error: another object has the new <c>mailNickname</c>. Arguments: the alias, the owner's name.</summary>
    public const string NicknameInUse = "MailNicknameInUse";

    /// <summary>Error: two objects of the plan would get the new <c>mailNickname</c>. Arguments: the alias.</summary>
    public const string NicknameInBatch = "MailNicknameInBatch";

    /// <summary>Warning: a new <c>targetAddress</c> is written to an account that has a mailbox.</summary>
    public const string TargetAddressOnMailbox = "MailTargetAddressOnMailbox";

    /// <summary>Every code (for the completeness test of the localized texts).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        PrimaryCount, AddressInvalid, AddressInUse, AddressInBatch, CheckedInDomainOnly, PrimaryFromMail, NoPrimary,
        PrimaryInRemovedDomain, MailInRemovedDomain, MailDiffersFromPrimary, TargetAddressFormat, NicknameCharacters,
        PolicyMayOverwrite, NicknameInUse, NicknameInBatch, TargetAddressOnMailbox,
    ];
}
