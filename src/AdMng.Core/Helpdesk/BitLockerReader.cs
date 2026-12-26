using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Helpdesk;

/// <summary>One BitLocker recovery key object of a computer - without its recovery password.</summary>
public sealed record BitLockerRecoveryKey
{
    public required string DistinguishedName { get; init; }

    /// <summary>The computer: the parent of the key object.</summary>
    public required string ComputerDn { get; init; }

    public required string ComputerName { get; init; }

    /// <summary>The key ID (<c>msFVE-RecoveryGuid</c>, else the GUID of the object's name), null when neither is readable.</summary>
    public Guid? RecoveryGuid { get; init; }

    public Guid? VolumeGuid { get; init; }

    public DateTimeOffset? Created { get; init; }

    /// <summary>The key ID only.</summary>
    public override string ToString() => $"BitLockerRecoveryKey {{ {RecoveryGuid} }}";
}

/// <summary>The keys a search found.</summary>
/// <param name="Keys">At most <see cref="BitLockerReader.MaxSearchResults"/> keys, newest first.</param>
/// <param name="Truncated">More keys match than were read.</param>
public sealed record BitLockerSearchResult(IReadOnlyList<BitLockerRecoveryKey> Keys, bool Truncated);

/// <summary>
/// BitLocker recovery information (<c>msFVE-RecoveryInformation</c> child objects of computers). The lists never request the
/// recovery password; <see cref="ReadPasswordAsync"/> reads one, on demand. <c>msFVE-KeyPackage</c> is never requested.
/// </summary>
public static class BitLockerReader
{
    /// <summary>The keys a search returns at most.</summary>
    public const int MaxSearchResults = 100;

    private const string RecoveryPasswordAttribute = "msFVE-RecoveryPassword";
    private const string RecoveryGuidAttribute = "msFVE-RecoveryGuid";
    private const string VolumeGuidAttribute = "msFVE-VolumeGuid";

    private static readonly string[] KeyAttributes = [RecoveryGuidAttribute, VolumeGuidAttribute, Attr.WhenCreated];

    /// <summary>The keys of a computer, newest first. An account that may not see them gets an empty list.</summary>
    public static async Task<IReadOnlyList<BitLockerRecoveryKey>> ListAsync(
        IDirectoryReader reader,
        string computerDn,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(computerDn);
        var search = new DirectorySearch
        {
            BaseDn = computerDn,
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.Equal(Attr.ObjectClass, ObjectClasses.BitLockerRecoveryInformation),
            Attributes = KeyAttributes,
        };
        var keys = new List<BitLockerRecoveryKey>();
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            keys.Add(Key(found));
        }

        return NewestFirst(keys);
    }

    /// <summary>
    /// Searches the whole domain by key ID: 8 characters match the name of the object (<c>…{xxxxxxxx-…}</c>), a whole GUID
    /// matches <c>msFVE-RecoveryGuid</c>.
    /// </summary>
    public static async Task<BitLockerSearchResult> SearchAsync(
        IDirectoryReader reader,
        BitLockerKeyId keyId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(keyId);
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectClass, ObjectClasses.BitLockerRecoveryInformation),
                keyId.Guid is { } guid
                    ? LdapFilter.EqualGuid(RecoveryGuidAttribute, guid)
                    : LdapFilter.Contains(Attr.Name, "{" + keyId.Prefix + "-")),
            Attributes = KeyAttributes,
            SizeLimit = MaxSearchResults + 1,
        };
        var keys = new List<BitLockerRecoveryKey>();
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            keys.Add(Key(found));
        }

        var truncated = keys.Count > MaxSearchResults;
        if (truncated)
        {
            keys.RemoveRange(MaxSearchResults, keys.Count - MaxSearchResults);
        }

        return new BitLockerSearchResult(NewestFirst(keys), truncated);
    }

    /// <summary>
    /// The 48 digit recovery password of one key, only when the operator asks; null when this account may not read it. The
    /// value is a secret: memory only, never logged.
    /// </summary>
    /// <exception cref="DirectoryException">The key object does not exist or cannot be read.</exception>
    public static async Task<string?> ReadPasswordAsync(IDirectoryReader reader, string keyDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyDn);
        var key = await reader.GetAsync(keyDn, [RecoveryPasswordAttribute], cancellationToken).ConfigureAwait(false)
            ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The recovery key does not exist.") { DistinguishedName = keyDn };
        return key.GetString(RecoveryPasswordAttribute) is { Length: > 0 } password ? password : null;
    }

    private static List<BitLockerRecoveryKey> NewestFirst(List<BitLockerRecoveryKey> keys) =>
        [.. keys.OrderByDescending(k => k.Created ?? DateTimeOffset.MinValue).ThenBy(k => k.DistinguishedName, StringComparer.OrdinalIgnoreCase)];

    private static BitLockerRecoveryKey Key(DirectoryObject found)
    {
        var computer = found.Dn.Parent is { IsRoot: false } parent ? parent : null;
        return new BitLockerRecoveryKey
        {
            DistinguishedName = found.DistinguishedName,
            ComputerDn = computer?.ToString() ?? string.Empty,
            ComputerName = computer?.Name ?? string.Empty,
            RecoveryGuid = GuidOf(found, RecoveryGuidAttribute) ?? GuidFromName(found.Dn.Name),
            VolumeGuid = GuidOf(found, VolumeGuidAttribute),
            Created = found.GetGeneralizedTime(Attr.WhenCreated),
        };
    }

    private static Guid? GuidOf(DirectoryObject found, string attribute) =>
        found.GetBytes(attribute) is { Length: 16 } bytes ? AdConvert.GuidFromBytes(bytes) : null;

    /// <summary>The GUID in braces that ends the name of a key object (<c>2026-05-04T09:15:00+02:00{…}</c>).</summary>
    private static Guid? GuidFromName(string name)
    {
        var open = name.LastIndexOf('{');
        return open >= 0 && name.EndsWith('}') && Guid.TryParseExact(name[(open + 1)..^1], "D", out var guid) ? guid : null;
    }
}
