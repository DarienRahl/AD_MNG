using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.PasteList;

/// <summary>Objects read by DN; it holds values, so <see cref="ToString"/> counts only.</summary>
/// <param name="Items">The objects, in the order of the DNs, of any kind (the basket refuses the others).</param>
/// <param name="Missing">DNs that gave no object (gone, another domain, not a DN).</param>
public sealed record BasketRead(IReadOnlyList<BasketItem> Items, int Missing)
{
    public override string ToString() => $"BasketRead({Items.Count} items, {Missing} missing)";
}

/// <summary>Basket items read again; it holds values, so <see cref="ToString"/> counts only.</summary>
/// <param name="Items">The objects that exist, with their current data, in the order asked for.</param>
/// <param name="Gone">The <c>objectGUID</c>s that no longer exist in the domain (or can no longer be read).</param>
public sealed record BasketRefresh(IReadOnlyList<BasketItem> Items, IReadOnlyList<Guid> Gone)
{
    public override string ToString() => $"BasketRefresh({Items.Count} items, {Gone.Count} gone)";
}

/// <summary>
/// Reads basket items from the session's domain controller (docs/dev/p3-paste-list.md 6): by DN to add objects, by
/// <c>objectGUID</c> before a hand-off (current DNs, changes made elsewhere). Read only.
/// </summary>
public static class BasketReader
{
    /// <summary><c>objectGUID</c>s per search.</summary>
    public const int BatchSize = 50;

    /// <summary>The objects of the DNs, without repetitions, in the order given.</summary>
    public static async Task<BasketRead> ReadByDnAsync(IDirectoryReader reader, IEnumerable<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        var asked = distinguishedNames.DistinctBy(Dn.KeyOf, StringComparer.Ordinal).ToList();
        var attributes = BasketItem.ReadAttributes(reader.Schema);
        var items = new List<BasketItem>(asked.Count);
        foreach (var batch in asked.Where(n => Dn.TryParse(n, out var dn) && !dn.IsRoot).Chunk(DistinguishedNameBatch.Size))
        {
            var found = new Dictionary<string, BasketItem>(StringComparer.Ordinal);
            await foreach (var obj in reader.SearchAsync(DistinguishedNameBatch.Search(reader, batch, attributes), cancellationToken).ConfigureAwait(false))
            {
                if (BasketItem.From(obj) is { } item)
                {
                    found[Dn.KeyOf(obj.DistinguishedName)] = item;
                }
            }

            foreach (var name in batch)
            {
                if (found.Remove(Dn.KeyOf(name), out var item))
                {
                    items.Add(item);
                }
            }
        }

        return new BasketRead(items, asked.Count - items.Count);
    }

    /// <summary>The items read again by <c>objectGUID</c>.</summary>
    public static async Task<BasketRefresh> RefreshAsync(IDirectoryReader reader, IEnumerable<BasketItem> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(items);
        var ids = items.Select(i => i.Id).Distinct().ToList();
        var attributes = BasketItem.ReadAttributes(reader.Schema);
        var current = new List<BasketItem>(ids.Count);
        var gone = new List<Guid>();
        foreach (var batch in ids.Chunk(BatchSize))
        {
            var search = new DirectorySearch
            {
                BaseDn = reader.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.Or(batch.Select(id => LdapFilter.EqualGuid(Attr.ObjectGuid, id))),
                Attributes = attributes,
                PageSize = BatchSize,
            };
            var found = new Dictionary<Guid, BasketItem>();
            await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (BasketItem.From(obj) is { } item)
                {
                    found[item.Id] = item;
                }
            }

            foreach (var id in batch)
            {
                if (found.TryGetValue(id, out var item))
                {
                    current.Add(item);
                }
                else
                {
                    gone.Add(id);
                }
            }
        }

        return new BasketRefresh(current, gone);
    }
}
