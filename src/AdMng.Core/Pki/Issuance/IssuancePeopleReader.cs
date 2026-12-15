using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.PrivilegedAccess;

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
/// window's selection, the members of a group (nested – <c>LDAP_MATCHING_RULE_IN_CHAIN</c> on <c>memberOf</c> and the primary
/// group, in the session's domain: the members <c>GroupGraph</c> would reach, distribution groups included, in one search), the
/// users of an OU subtree, or
/// addresses looked up with <c>(|(mail=a)(userPrincipalName=a)(proxyAddresses=smtp:a))</c> under
/// <c>objectCategory=person</c>, <c>objectClass=user</c> – across the forest through the global catalog of the <b>same DC</b>
/// (<c>IDirectoryConnector.ConnectGlobalCatalogAsync</c>, read only), in the window's domain when that DC is no GC. The
/// NetBIOS name of each person's domain comes from its <c>crossRef</c> on the session DC.
/// </summary>
public static class IssuancePeopleReader
{
    /// <summary>The <c>crossRef</c> attribute with the domain's NetBIOS name.</summary>
    public const string NetBiosNameAttribute = "nETBIOSName";

    /// <summary>The <c>crossRef</c> attribute with the naming context it describes.</summary>
    public const string NamingContextAttribute = "nCName";

    /// <summary>The page size of the searches.</summary>
    private const int PageSize = 500;

    /// <summary>The attributes read for a person.</summary>
    public static IReadOnlyList<string> PersonAttributes { get; } =
    [
        "sAMAccountName", "objectSid", "displayName", "givenName", "sn", "mail", "userPrincipalName", "userAccountControl",
        "objectClass", "adminCount",
    ];

    /// <summary>A person's account: <c>(&amp;(objectCategory=person)(objectClass=user))</c> – users, never computers or contacts.</summary>
    public static string PersonFilter { get; } = LdapFilter.And(LdapFilter.Equal(Attr.ObjectCategory, "person"), LdapFilter.Equal(Attr.ObjectClass, ObjectClasses.User));

    /// <summary>
    /// The accounts of <paramref name="distinguishedNames"/> (users only; others are left out), NetBIOS names resolved.
    /// </summary>
    /// <remarks>
    /// Each DN is read on the session DC (base scope; one that does not exist or is no user – a computer, a contact, a group – is
    /// left out; a DN listed twice is read once), in the order given. The NetBIOS name of each person's domain comes from its
    /// <c>crossRef</c> (<see cref="ReadNetBiosNameAsync"/>, once per domain). A person is Tier 0
    /// (<see cref="KeyFilePerson.IsTier0"/>) when AdminSDHolder protects the account (<c>adminCount</c> = 1, KB 281271) or it
    /// reaches a Tier 0 group of <see cref="PrivilegedGroupCatalog"/> – directly, nested or as its primary group – in the
    /// <see cref="GroupGraph"/> of the session's domain, read once per call.
    /// </remarks>
    public static async Task<IReadOnlyList<KeyFilePerson>> ReadAsync(IDirectorySession session, IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        var attributes = PersonAttributes.Concat([Attr.MemberOf, Attr.PrimaryGroupId]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var accounts = new List<DirectoryObject>();
        foreach (var dn in distinguishedNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(dn) || !seen.Add(DistinguishedName.KeyOf(dn)))
            {
                continue;
            }

            if (await session.GetAsync(dn, attributes, cancellationToken).ConfigureAwait(false) is { Kind: ObjectKind.User } account)
            {
                accounts.Add(account);
            }
        }

        if (accounts.Count == 0)
        {
            return [];
        }

        var graph = await GroupGraph.ReadAsync(session, null, PageSize, cancellationToken).ConfigureAwait(false);
        var netBios = new NetBiosNames(session, session.Info.ConfigurationNamingContext);
        var people = new List<KeyFilePerson>(accounts.Count);
        foreach (var account in accounts)
        {
            var person = await ToPersonAsync(account, netBios, cancellationToken).ConfigureAwait(false);
            people.Add(person with { IsTier0 = person.IsTier0 || ReachesTier0(graph, account) });
        }

        return people;
    }

    /// <summary>The users of a group (nested) or of an OU subtree (a container DN: its subtree).</summary>
    /// <remarks>
    /// A group: the users of the session's domain that are members through any nesting (<c>memberOf</c> with
    /// <see cref="LdapFilter.MatchingRuleInChain"/>) or whose primary group it is – the DC expands the nesting, so a distribution
    /// group works as well as a security group (which is all <c>GroupGraph</c> reads); members from other domains of the forest
    /// are not found (their <c>memberOf</c> is in their own domain). Anything else (an OU, a container, the domain):
    /// the users of its subtree. Users only (<see cref="PersonFilter"/>); an object that does not exist gives none. The DNs in the
    /// order the DC returns them, each once.
    /// </remarks>
    public static async Task<IReadOnlyList<string>> ExpandAsync(IDirectorySession session, string groupOrContainerDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupOrContainerDn);
        var target = await session.GetAsync(groupOrContainerDn, [Attr.ObjectClass, Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return [];
        }

        DirectorySearch search;
        if (target.Kind == ObjectKind.Group)
        {
            var primary = PrimaryGroupRid(target.ObjectSid) is { } rid ? LdapFilter.Equal(Attr.PrimaryGroupId, rid) : null;
            search = new DirectorySearch
            {
                BaseDn = session.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.And(PersonFilter, LdapFilter.Or(LdapFilter.InChain(Attr.MemberOf, target.DistinguishedName), primary)),
                Attributes = [Attr.SamAccountName],
                PageSize = PageSize,
            };
        }
        else
        {
            search = new DirectorySearch
            {
                BaseDn = target.DistinguishedName,
                Scope = SearchScope.Subtree,
                Filter = PersonFilter,
                Attributes = [Attr.SamAccountName],
                PageSize = PageSize,
            };
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        await foreach (var user in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (seen.Add(DistinguishedName.KeyOf(user.DistinguishedName)))
            {
                result.Add(user.DistinguishedName);
            }
        }

        return result;
    }

    /// <summary>One address looked up through <paramref name="reader"/> (the GC session of the same DC, or the window's session).</summary>
    /// <remarks>
    /// The address (trimmed) must look like <c>local@domain</c> – one <c>@</c>, both parts non-empty, no white space or control
    /// characters – else <see cref="PersonLookupStatus.Invalid"/> and nothing is searched. The filter is
    /// <c>(|(mail=a)(userPrincipalName=a)(proxyAddresses=smtp:a))</c> under <see cref="PersonFilter"/>, every value escaped by
    /// <see cref="LdapFilter"/> (AD compares <c>proxyAddresses</c> case-insensitively, so the primary <c>SMTP:</c> matches too).
    /// A global-catalog reader searches the whole forest (the empty base; a server that refuses it gets the forest root's naming
    /// context, as bulk create does); any other reader its own domain. The NetBIOS name of each match's domain is read from its
    /// <c>crossRef</c> through the same reader (the configuration naming context is on every DC and GC); <c>adminCount</c> = 1
    /// marks Tier 0 (the GC holds no group graph of other domains).
    /// </remarks>
    public static async Task<PersonLookup> FindByAddressAsync(IDirectoryReader reader, string address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var text = address?.Trim() ?? string.Empty;
        if (!IsAddress(text))
        {
            return new PersonLookup(PersonLookupStatus.Invalid, []);
        }

        var filter = LdapFilter.And(
            PersonFilter,
            LdapFilter.Or(
                LdapFilter.Equal(Attr.Mail, text),
                LdapFilter.Equal(Attr.UserPrincipalName, text),
                LdapFilter.Equal(Attr.ProxyAddresses, "smtp:" + text)));
        var forest = reader.Info.IsGlobalCatalog;
        var baseDn = forest ? string.Empty : reader.Info.DefaultNamingContext;
        List<DirectoryObject> found;
        while (true)
        {
            try
            {
                found = await SearchAsync(reader, baseDn, filter, cancellationToken).ConfigureAwait(false);
                break;
            }
            catch (DirectoryException e) when (forest && baseDn.Length == 0
                && e.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.UnwillingToPerform or DirectoryErrorKind.InvalidSyntax or DirectoryErrorKind.Referral)
            {
                baseDn = reader.Info.RootDomainNamingContext ?? reader.Info.DefaultNamingContext;
            }
        }

        var netBios = new NetBiosNames(reader, reader.Info.ConfigurationNamingContext);
        var matches = new List<KeyFilePerson>(found.Count);
        foreach (var account in found)
        {
            matches.Add(await ToPersonAsync(account, netBios, cancellationToken).ConfigureAwait(false));
        }

        var status = matches.Count switch
        {
            0 => PersonLookupStatus.NotFound,
            1 => PersonLookupStatus.Found,
            _ => PersonLookupStatus.Ambiguous,
        };
        return new PersonLookup(status, matches);
    }

    /// <summary>The <c>nETBIOSName</c> of the <c>crossRef</c> whose <c>nCName</c> is <paramref name="domainDn"/>, null when none.</summary>
    /// <remarks>
    /// One one-level search of <c>CN=Partitions,&lt;configuration&gt;</c> with <c>(&amp;(objectClass=crossRef)(nCName=&lt;domain&gt;))</c>
    /// through <see cref="LdapFilter"/>; the answer's <c>nCName</c> is compared again as a DN. A <c>crossRef</c> without a NetBIOS
    /// name (the configuration and schema partitions, an application partition) gives null.
    /// </remarks>
    public static async Task<string?> ReadNetBiosNameAsync(IDirectoryReader reader, string configurationDn, string domainDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationDn);
        ArgumentException.ThrowIfNullOrWhiteSpace(domainDn);
        var search = new DirectorySearch
        {
            BaseDn = DistinguishedName.Parse(configurationDn).Child("CN", "Partitions").ToString(),
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.And(LdapFilter.Equal(Attr.ObjectClass, "crossRef"), LdapFilter.Equal(NamingContextAttribute, domainDn)),
            Attributes = [NetBiosNameAttribute, NamingContextAttribute],
        };
        await foreach (var crossRef in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (DistinguishedName.AreEqual(crossRef.GetString(NamingContextAttribute), domainDn)
                && crossRef.GetString(NetBiosNameAttribute) is { } name && !string.IsNullOrWhiteSpace(name))
            {
                return name.Trim();
            }
        }

        return null;
    }

    /// <summary><c>local@domain</c>: one <c>@</c>, both parts non-empty, no white space or control characters.</summary>
    internal static bool IsAddress(string text)
    {
        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < text.Length - 1 && text.IndexOf('@', at + 1) < 0
            && !text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
    }

    private static async Task<List<DirectoryObject>> SearchAsync(IDirectoryReader reader, string baseDn, string filter, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = filter,
            Attributes = PersonAttributes,
            PageSize = PageSize,
        };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var found = new List<DirectoryObject>();
        await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (account.Kind == ObjectKind.User && seen.Add(DistinguishedName.KeyOf(account.DistinguishedName)))
            {
                found.Add(account);
            }
        }

        return found;
    }

    /// <summary>The person of an account read with <see cref="PersonAttributes"/>, its domain's NetBIOS name resolved.</summary>
    private static async Task<KeyFilePerson> ToPersonAsync(DirectoryObject account, NetBiosNames netBios, CancellationToken cancellationToken)
    {
        var person = ToPerson(account);
        var domain = account.Dn.DomainComponent;
        return domain.IsRoot ? person : person with { NetBiosDomain = await netBios.GetAsync(domain.ToString(), cancellationToken).ConfigureAwait(false) };
    }

    /// <summary>
    /// The person of an account read with <see cref="PersonAttributes"/> (no NetBIOS name; Tier 0 from <c>adminCount</c> only) –
    /// shared with the owner pass of <i>W folderze</i>.
    /// </summary>
    internal static KeyFilePerson ToPerson(DirectoryObject account)
    {
        var domain = account.Dn.DomainComponent;
        return new KeyFilePerson(account.DistinguishedName, account.GetString(Attr.SamAccountName) ?? string.Empty)
        {
            DomainDnsName = domain.IsRoot ? null : account.Dn.DnsDomain,
            ObjectSid = account.ObjectSid,
            DisplayName = NonEmpty(account.GetString(Attr.DisplayName)),
            GivenName = NonEmpty(account.GetString(Attr.GivenName)),
            Surname = NonEmpty(account.GetString(Attr.Sn)),
            Mail = NonEmpty(account.GetString(Attr.Mail)),
            UserPrincipalName = NonEmpty(account.GetString(Attr.UserPrincipalName)),
            IsDisabled = account.IsDisabled,
            IsTier0 = account.IsProtectedByAdminSdHolder,
        };
    }

    /// <summary>The account reaches a Tier 0 group of the catalogue (nested, the primary group) in the session domain's graph.</summary>
    private static bool ReachesTier0(GroupGraph graph, DirectoryObject account)
    {
        var domainSid = DomainSidOf(account.ObjectSid);
        var primary = domainSid is not null && account.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{domainSid}-{rid}")
            : null;
        var paths = graph.Reach(new PrivilegePathStep(account.DistinguishedName, account.Name, PrivilegePathStepKind.Account), account.GetStrings(Attr.MemberOf), primary);
        return paths.Groups.Any(g => !g.IsImplicit
            && PrivilegedGroupCatalog.Match(g.Sid, g.SamAccountName, domainSid, null)?.DefaultLevel == PrivilegeLevel.Tier0);
    }

    /// <summary>The domain SID of an account SID (without its RID), null for any other SID.</summary>
    internal static string? DomainSidOf(string? sid)
    {
        if (sid is null || !sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var prefix = sid[..sid.LastIndexOf('-')];
        return PrivilegedGroupCatalog.IsDomainSid(prefix) ? prefix : null;
    }

    /// <summary>The RID of a group of a domain (its primary-group members), null for a built-in group or a foreign principal.</summary>
    private static long? PrimaryGroupRid(string? groupSid) =>
        groupSid is not null && DomainSidOf(groupSid) is not null
        && long.TryParse(groupSid[(groupSid.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var rid)
            ? rid
            : null;

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>The NetBIOS names of the domains met in one call, each read once.</summary>
    private sealed class NetBiosNames(IDirectoryReader reader, string configurationDn)
    {
        private readonly Dictionary<string, string?> _byDomain = new(StringComparer.Ordinal);

        public async Task<string?> GetAsync(string domainDn, CancellationToken cancellationToken)
        {
            var key = DistinguishedName.KeyOf(domainDn);
            if (!_byDomain.TryGetValue(key, out var name))
            {
                name = await ReadNetBiosNameAsync(reader, configurationDn, domainDn, cancellationToken).ConfigureAwait(false);
                _byDomain[key] = name;
            }

            return name;
        }
    }
}
