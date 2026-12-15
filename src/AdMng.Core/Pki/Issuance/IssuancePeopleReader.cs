using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Issuance;

/// <summary>How an address of the step <i>Osoby</i> was looked up (docs/dev/p-certificate-services.md 3.3).</summary>
public enum PersonLookupStatus
{
    /// <summary>Exactly one account.</summary>
    Found,

    /// <summary>No account: a row error.</summary>
    NotFound,

    /// <summary>Several accounts: the object picker opens with them.</summary>
    Ambiguous,

    /// <summary>The text is no e-mail address or UPN.</summary>
    Invalid,
}

/// <summary>The answer of one address lookup. <see cref="ToString"/> prints the status and the count only.</summary>
/// <param name="Status">The status.</param>
/// <param name="Matches">The accounts found.</param>
public sealed record PersonLookup(PersonLookupStatus Status, IReadOnlyList<KeyFilePerson> Matches)
{
    /// <summary>The status and the count.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(PersonLookup)}({Status}, {Matches.Count})");
}

/// <summary>
/// The people of an issuance (3.3, step <i>Osoby</i>; rule 3 – every filter through <c>LdapFilter</c>): the accounts of the main
/// window's selection, the members of a group (nested through <c>GroupGraph</c>, as U4), the users of an OU subtree, or
/// addresses looked up with <c>(|(mail=a)(userPrincipalName=a)(proxyAddresses=smtp:a))</c> under
/// <c>objectCategory=person</c>, <c>objectClass=user</c> – across the forest through the global catalog of the <b>same DC</b>
/// (<c>IDirectoryConnector.ConnectGlobalCatalogAsync</c>, read only), in the window's domain when that DC is no GC. The
/// NetBIOS name of each person's domain comes from its <c>crossRef</c> on the session DC.
/// </summary>
public static class IssuancePeopleReader
{
    /// <summary>The attributes read for a person.</summary>
    public static IReadOnlyList<string> PersonAttributes { get; } =
    [
        "sAMAccountName", "objectSid", "displayName", "givenName", "sn", "mail", "userPrincipalName", "userAccountControl",
        "objectClass", "adminCount",
    ];

    /// <summary>The accounts of <paramref name="distinguishedNames"/> (users only; others are left out), NetBIOS names resolved.</summary>
    public static Task<IReadOnlyList<KeyFilePerson>> ReadAsync(IDirectorySession session, IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: IssuancePeopleReader.ReadAsync (3.3).");

    /// <summary>The users of a group (nested) or of an OU subtree (a container DN: its subtree).</summary>
    public static Task<IReadOnlyList<string>> ExpandAsync(IDirectorySession session, string groupOrContainerDn, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: IssuancePeopleReader.ExpandAsync (3.3).");

    /// <summary>One address looked up through <paramref name="reader"/> (the GC session of the same DC, or the window's session).</summary>
    public static Task<PersonLookup> FindByAddressAsync(IDirectoryReader reader, string address, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: IssuancePeopleReader.FindByAddressAsync (3.3).");

    /// <summary>The <c>nETBIOSName</c> of the <c>crossRef</c> whose <c>nCName</c> is <paramref name="domainDn"/>, null when none.</summary>
    public static Task<string?> ReadNetBiosNameAsync(IDirectoryReader reader, string configurationDn, string domainDn, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: IssuancePeopleReader.ReadNetBiosNameAsync (3.3).");
}
