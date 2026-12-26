using AdMng.Core.Extraction;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.PasteList;

/// <summary>What <see cref="ObjectBasket.Add"/> did with the items.</summary>
/// <param name="Added">Items now in the basket that were not.</param>
/// <param name="AlreadyThere">Items that were in it (their data is taken over).</param>
/// <param name="Refused">Objects of another kind than users, computers, groups and contacts.</param>
/// <param name="Full">Items that did not fit (<see cref="ObjectBasket.MaxItems"/>).</param>
public readonly record struct BasketAddResult(int Added, int AlreadyThere, int Refused, int Full);

/// <summary>
/// Objects collected from different places for bulk work (docs/dev/p3-paste-list.md 6): users, computers, groups and
/// contacts, unique by <c>objectGUID</c>, in the order added. Memory only (rule 1). Not thread-safe.
/// </summary>
public sealed class ObjectBasket
{
    /// <summary>Items at most.</summary>
    public const int MaxItems = 10_000;

    private readonly List<BasketItem> _items = [];
    private readonly Dictionary<Guid, int> _indexById = [];
    private BasketItem[]? _snapshot;

    public int Count => _items.Count;

    /// <summary>The items in the order added (a snapshot: later changes do not alter it).</summary>
    public IReadOnlyList<BasketItem> Items => _snapshot ??= [.. _items];

    public bool Contains(Guid id) => _indexById.ContainsKey(id);

    /// <summary>Adds the items; an object already in the basket keeps its place and takes the new data.</summary>
    public BasketAddResult Add(IEnumerable<BasketItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var result = default(BasketAddResult);
        foreach (var item in items)
        {
            if (item.ObjectType == ExtractionObjectTypes.None)
            {
                result = result with { Refused = result.Refused + 1 };
            }
            else if (_indexById.TryGetValue(item.Id, out var index))
            {
                _items[index] = item;
                result = result with { AlreadyThere = result.AlreadyThere + 1 };
            }
            else if (_items.Count >= MaxItems)
            {
                result = result with { Full = result.Full + 1 };
            }
            else
            {
                _indexById.Add(item.Id, _items.Count);
                _items.Add(item);
                result = result with { Added = result.Added + 1 };
            }
        }

        _snapshot = null;
        return result;
    }

    /// <summary>Removes the objects; returns how many were in the basket.</summary>
    public int Remove(IEnumerable<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var gone = ids.ToHashSet();
        return RemoveWhere(i => gone.Contains(i.Id));
    }

    public void Clear()
    {
        _items.Clear();
        _indexById.Clear();
        _snapshot = null;
    }

    /// <summary>An object was deleted: it leaves the basket, and so does every object below it. Returns how many left.</summary>
    public int RemoveDn(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        return Dn.TryParse(distinguishedName, out var removed) && !removed.IsRoot
            ? RemoveWhere(i => Dn.TryParse(i.DistinguishedName, out var dn) && (dn == removed || dn.IsDescendantOf(removed)))
            : 0;
    }

    /// <summary>
    /// An object was moved or renamed: it, and every object below it, gets the new DN (a renamed object also its new name).
    /// Returns how many items changed.
    /// </summary>
    public int MoveDn(string oldDistinguishedName, string newDistinguishedName)
    {
        ArgumentNullException.ThrowIfNull(oldDistinguishedName);
        ArgumentNullException.ThrowIfNull(newDistinguishedName);
        if (!Dn.TryParse(oldDistinguishedName, out var from) || from.IsRoot || !Dn.TryParse(newDistinguishedName, out var to) || to.IsRoot)
        {
            return 0;
        }

        var changed = 0;
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (!Dn.TryParse(item.DistinguishedName, out var dn))
            {
                continue;
            }

            if (dn == from)
            {
                _items[i] = item with { DistinguishedName = newDistinguishedName, Name = to.Name };
                changed++;
            }
            else if (dn.IsDescendantOf(from))
            {
                var moved = to;
                for (var r = dn.Rdns.Count - from.Rdns.Count - 1; r >= 0; r--)
                {
                    moved = moved.Child(dn.Rdns[r].Type, dn.Rdns[r].Value);
                }

                _items[i] = item with { DistinguishedName = moved.ToString() };
                changed++;
            }
        }

        if (changed > 0)
        {
            _snapshot = null;
        }

        return changed;
    }

    /// <summary>
    /// Takes over what was read again: current data of the items still in the basket, and the objects that are gone leave
    /// it. Returns how many left.
    /// </summary>
    public int Apply(BasketRefresh refresh)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        foreach (var item in refresh.Items)
        {
            if (_indexById.TryGetValue(item.Id, out var index))
            {
                _items[index] = item;
            }
        }

        _snapshot = null;
        return Remove(refresh.Gone);
    }

    /// <summary>The size only; never a value.</summary>
    public override string ToString() => $"ObjectBasket({Count} items)";

    private int RemoveWhere(Predicate<BasketItem> remove)
    {
        var removed = _items.RemoveAll(remove);
        if (removed > 0)
        {
            _indexById.Clear();
            for (var i = 0; i < _items.Count; i++)
            {
                _indexById.Add(_items[i].Id, i);
            }

            _snapshot = null;
        }

        return removed;
    }
}
