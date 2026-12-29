using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>One account with its key settings. Directory values in memory only; <see cref="ToString"/> carries none.</summary>
public sealed record AccountKeyInfo
{
    public required string DistinguishedName { get; init; }

    public required string SamAccountName { get; init; }

    /// <summary><c>objectSid</c>, to match the account with the events.</summary>
    public string? Sid { get; init; }

    public required AccountKeyKind Kind { get; init; }

    /// <summary>The reasons, <see cref="AccountKeyRisk.None"/> for an account only named in the events.</summary>
    public required AccountKeyRisk Risk { get; init; }

    /// <summary>The types set on the account, null when none is set.</summary>
    public EncryptionTypes? AllowedTypes { get; init; }

    /// <summary><c>pwdLastSet</c>, null when the password was never set or must be changed.</summary>
    public DateTimeOffset? PasswordSet { get; init; }

    /// <summary><c>lastLogonTimestamp</c> (replicated, up to 14 days behind), null when never.</summary>
    public DateTimeOffset? LastLogon { get; init; }

    public string? OperatingSystem { get; init; }

    public bool IsDisabled { get; init; }

    /// <summary>The account of an entry read with <see cref="AccountKeyReader"/>'s attributes.</summary>
    public static AccountKeyInfo From(DirectoryObject entry, DateTimeOffset? aesSince)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new AccountKeyInfo
        {
            DistinguishedName = entry.DistinguishedName,
            SamAccountName = entry.GetString(Attr.SamAccountName) ?? entry.Dn.Name,
            Sid = entry.ObjectSid,
            Kind = AccountKeyRules.KindOf(entry),
            Risk = AccountKeyRules.Evaluate(entry, aesSince),
            AllowedTypes = AccountKeyRules.AllowedTypes(entry),
            PasswordSet = entry.GetFileTime(Attr.PwdLastSet),
            LastLogon = entry.GetFileTime(Attr.LastLogonTimestamp),
            OperatingSystem = entry.GetString(Attr.OperatingSystem),
            IsDisabled = entry.GetInt32(Attr.UserAccountControl) is { } uac && ((UserAccountControl)uac).HasFlag(UserAccountControl.AccountDisable),
        };
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Kind}: {Risk}");
}

/// <summary>What the check needs about the domain before it reads accounts.</summary>
public sealed record AccountKeyContext
{
    /// <summary>The domain SID; null when the domain head does not give it (then nothing below is read).</summary>
    public string? DomainSid { get; init; }

    /// <summary>
    /// Since when the domain makes AES keys: the creation of <c>Read-only Domain Controllers</c>. Null when the group or
    /// its date cannot be read: the password age is then not judged.
    /// </summary>
    public DateTimeOffset? AesSince { get; init; }

    /// <summary>The <c>krbtgt</c> account, null when it cannot be read.</summary>
    public AccountKeyInfo? Krbtgt { get; init; }

    public override string ToString() => "account key context";
}

/// <summary>
/// The LDAP reads of the hardening readiness check (design note e3-hardening-readiness.md 2.1), all on the window's DC.
/// Filters are built with <see cref="LdapFilter"/>; nothing is written.
/// </summary>
public static class AccountKeyReader
{
    /// <summary>The most accounts at risk that are listed.</summary>
    public const int MaxAccounts = 5_000;

    /// <summary>The most names from the events that are looked up.</summary>
    public const int MaxNames = 200;

    /// <summary>Names per search.</summary>
    public const int NamesPerSearch = 50;

    /// <summary>LDAP page size.</summary>
    public const int PageSize = 500;

    private static readonly string[] AccountAttributes =
    [
        Attr.ObjectClass, Attr.ObjectSid, Attr.SamAccountName, Attr.UserAccountControl, Attr.SupportedEncryptionTypes, Attr.PwdLastSet,
        Attr.LastLogonTimestamp, Attr.ServicePrincipalName, Attr.OperatingSystem,
    ];

    /// <summary>The domain SID, the date AES keys began and <c>krbtgt</c>.</summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<AccountKeyContext> ReadContextAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var head = await reader.GetAsync(reader.Info.DefaultNamingContext, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
        if (head?.ObjectSid is not { } domainSid)
        {
            return new AccountKeyContext();
        }

        var group = await FindBySidAsync(reader, domainSid, WellKnownRids.ReadOnlyDomainControllers, [Attr.WhenCreated], cancellationToken)
            .ConfigureAwait(false);
        var aesSince = group?.GetGeneralizedTime(Attr.WhenCreated);
        var krbtgt = await FindBySidAsync(reader, domainSid, WellKnownRids.Krbtgt, AccountAttributes, cancellationToken).ConfigureAwait(false);
        return new AccountKeyContext
        {
            DomainSid = domainSid,
            AesSince = aesSince,
            Krbtgt = krbtgt is null ? null : AccountKeyInfo.From(krbtgt, aesSince),
        };
    }

    /// <summary>
    /// The filter of the accounts at risk: enabled users and computers with DES only, encryption types without AES, or a
    /// password older than the AES keys (left out when the date is unknown).
    /// </summary>
    public static string AtRiskFilter(DateTimeOffset? aesSince)
    {
        var noAes = LdapFilter.And(
            LdapFilter.BitOr(Attr.SupportedEncryptionTypes, (long)(AccountKeyRules.TicketTypes & ~AccountKeyRules.AesTypes)),
            LdapFilter.Not(LdapFilter.BitOr(Attr.SupportedEncryptionTypes, (long)AccountKeyRules.AesTypes)));
        var oldPassword = aesSince is { } since
            ? LdapFilter.And(LdapFilter.GreaterOrEqual(Attr.PwdLastSet, 1), LdapFilter.LessOrEqual(Attr.PwdLastSet, AdConvert.ToFileTime(since) - 1))
            : null;
        return LdapFilter.And(
            UsersAndComputers(),
            LdapFilter.Not(LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.AccountDisable)),
            LdapFilter.Or(LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.UseDesKeyOnly), noAes, oldPassword));
    }

    /// <summary>
    /// Reads the accounts at risk, one paged search of the domain, and hands each to <paramref name="found"/> as it
    /// arrives (what was handed over stays after a stop). The rules are applied again in memory.
    /// </summary>
    /// <returns>True when the list was cut at <see cref="MaxAccounts"/> accounts.</returns>
    /// <exception cref="DirectoryException">The read failed.</exception>
    public static Task<bool> ReadAtRiskAsync(IDirectoryReader reader, AccountKeyContext context, Action<AccountKeyInfo> found,
        CancellationToken cancellationToken) => ReadAtRiskAsync(reader, context, found, MaxAccounts, cancellationToken);

    /// <summary><see cref="ReadAtRiskAsync(IDirectoryReader, AccountKeyContext, Action{AccountKeyInfo}, CancellationToken)"/> with another cap.</summary>
    public static async Task<bool> ReadAtRiskAsync(IDirectoryReader reader, AccountKeyContext context, Action<AccountKeyInfo> found,
        int maxAccounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(found);
        ArgumentOutOfRangeException.ThrowIfNegative(maxAccounts);
        var count = 0;
        await foreach (var entry in reader.SearchAsync(Search(reader, AtRiskFilter(context.AesSince)), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var account = AccountKeyInfo.From(entry, context.AesSince);
            if (account.Risk == AccountKeyRisk.None)
            {
                continue;
            }

            if (count == maxAccounts)
            {
                return true;
            }

            count++;
            found(account);
        }

        return false;
    }

    /// <summary>
    /// The users and computers with the sign-in names (at most <see cref="MaxNames"/> of them, in the order given,
    /// <see cref="NamesPerSearch"/> per search), with or without a reason; a name without an account is not in the result.
    /// </summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<IReadOnlyList<AccountKeyInfo>> ReadByNamesAsync(IDirectoryReader reader, AccountKeyContext context,
        IEnumerable<string> names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(names);
        var wanted = names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxNames).ToList();
        var accounts = new List<AccountKeyInfo>();
        foreach (var chunk in wanted.Chunk(NamesPerSearch))
        {
            var filter = LdapFilter.And(UsersAndComputers(), LdapFilter.Or(chunk.Select(n => LdapFilter.Equal(Attr.SamAccountName, n))));
            await foreach (var entry in reader.SearchAsync(Search(reader, filter), cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                accounts.Add(AccountKeyInfo.From(entry, context.AesSince));
            }
        }

        return accounts;
    }

    private static string UsersAndComputers() => LdapFilter.Or(
        LdapFilter.Equal(Attr.SamAccountType, SamAccountType.UserObject),
        LdapFilter.Equal(Attr.SamAccountType, SamAccountType.MachineAccount));

    private static DirectorySearch Search(IDirectoryReader reader, string filter) => new()
    {
        BaseDn = reader.Info.DefaultNamingContext,
        Scope = SearchScope.Subtree,
        Filter = filter,
        Attributes = AccountAttributes,
        PageSize = PageSize,
    };

    private static async Task<DirectoryObject?> FindBySidAsync(IDirectoryReader reader, string domainSid, uint rid, IReadOnlyList<string> attributes,
        CancellationToken cancellationToken)
    {
        var sid = AdConvert.SidToBytes(string.Create(CultureInfo.InvariantCulture, $"{domainSid}-{rid}"));
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.EqualBinary(Attr.ObjectSid, sid),
            Attributes = attributes,
        };
        await foreach (var entry in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            return entry;
        }

        return null;
    }
}
