using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.RareTabs;

/// <summary>One account whose secrets are on a read-only domain controller.</summary>
public sealed record RevealedAccount(string DistinguishedName, string Name, ObjectKind Kind, string? SamAccountName)
{
    /// <summary>Names and DNs are not printed.</summary>
    public override string ToString() => $"{nameof(RevealedAccount)} {{ Kind = {Kind} }}";
}

/// <summary>
/// Reads <c>msDS-RevealedList</c> (computed by the DC, never written; docs/dev/p6-aduc-tabs.md 3.3).
/// <c>msDS-RevealedUsers</c>, the metadata of the secrets, is never read.
/// </summary>
public static class RevealedAccountsReader
{
    private static readonly string[] Attributes = [Attr.ObjectClass, Attr.Name, Attr.SamAccountName];

    /// <summary>
    /// The accounts of <paramref name="rodcDn"/> with their names, in batches of <see cref="DistinguishedNameBatch.Size"/> as
    /// they arrive (ranged retrieval), in the DC's order. An account that the search does not find (another domain) is shown
    /// by the name in its DN with <see cref="ObjectKind.Unknown"/>.
    /// </summary>
    public static async IAsyncEnumerable<IReadOnlyList<RevealedAccount>> ReadAsync(
        IDirectoryReader reader,
        string rodcDn,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(rodcDn);
        var pending = new List<string>(DistinguishedNameBatch.Size);
        await foreach (var dn in reader.GetAllValuesAsync(rodcDn, Attr.RevealedList, cancellationToken).ConfigureAwait(false))
        {
            pending.Add(dn);
            if (pending.Count == DistinguishedNameBatch.Size)
            {
                yield return await ResolveAsync(reader, pending, cancellationToken).ConfigureAwait(false);
                pending.Clear();
            }
        }

        if (pending.Count > 0)
        {
            yield return await ResolveAsync(reader, pending, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<IReadOnlyList<RevealedAccount>> ResolveAsync(
        IDirectoryReader reader,
        List<string> dns,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<DistinguishedName, DirectoryObject>();
        var search = DistinguishedNameBatch.Search(reader, dns, Attributes);
        await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            found[obj.Dn] = obj;
        }

        return [.. dns.Select(dn =>
        {
            DistinguishedName.TryParse(dn, out var parsed);
            return found.GetValueOrDefault(parsed) is { } account
                ? new RevealedAccount(account.DistinguishedName, account.Name, account.Kind, account.GetString(Attr.SamAccountName))
                : new RevealedAccount(dn, parsed.IsRoot ? dn : parsed.Name, ObjectKind.Unknown, null);
        })];
    }
}
