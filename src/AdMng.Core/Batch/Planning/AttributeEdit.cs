using AdMng.Core.Ldap;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// Working state of one attribute of one object while the operations of a batch are applied in order.
/// Converted to <see cref="AttributeChange"/>s by <see cref="ToChanges"/>: at most one, except for a linked DN list that got
/// additions and removals (a removal and an addition).
/// </summary>
internal sealed class AttributeEdit
{
    private readonly IEqualityComparer<string> _matchComparer;
    private readonly IEqualityComparer<string> _identityComparer;
    private readonly List<string> _current;
    private readonly List<string> _added = [];
    private readonly List<string> _removed = [];
    private readonly bool _isLinkedDnList;
    private EditMode _mode;

    public AttributeEdit(string attribute, IReadOnlyList<string> original, AttributeDefinition? definition)
    {
        Attribute = attribute;
        Original = original;
        _current = [.. original];
        _matchComparer = ValueComparers.ForMatching(definition);
        _identityComparer = ValueComparers.ForIdentity(definition);
        _isLinkedDnList = definition is { IsLinked: true, IsSingleValued: false, Syntax: AttributeSyntax.DistinguishedName };
    }

    private enum EditMode
    {
        None,
        Replace,
        AddValues,
        RemoveValues,
        AddAndRemove,
    }

    /// <summary>LDAP display name (schema spelling when known).</summary>
    public string Attribute { get; }

    /// <summary>Values read from the directory while planning.</summary>
    public IReadOnlyList<string> Original { get; }

    /// <summary>Values after the operations applied so far.</summary>
    public IReadOnlyList<string> Current => _current;

    /// <summary>Write the value even when it equals the original (e.g. pwdLastSet=0 after a password reset).</summary>
    public bool ForceWrite { get; set; }

    /// <summary>Replaces all values (empty = clear). Duplicates (per the attribute's matching rule) are dropped.</summary>
    public void Replace(IEnumerable<string> values)
    {
        var distinct = Distinct(values);
        _current.Clear();
        _current.AddRange(distinct);
        _mode = EditMode.Replace;
    }

    /// <summary>Adds the values that are not present yet.</summary>
    public void Add(IEnumerable<string> values)
    {
        var toAdd = Distinct(values).Where(v => !_current.Contains(v, _matchComparer)).ToList();
        _current.AddRange(toAdd);
        _added.AddRange(toAdd);
        _mode = _mode switch
        {
            EditMode.None or EditMode.AddValues => EditMode.AddValues,
            EditMode.RemoveValues or EditMode.AddAndRemove when _isLinkedDnList => EditMode.AddAndRemove,
            _ => EditMode.Replace,
        };
    }

    /// <summary>Removes the present values matching any of <paramref name="values"/>.</summary>
    public void Remove(IEnumerable<string> values)
    {
        var requested = values.ToList();
        var matched = _current.Where(c => requested.Contains(c, _matchComparer)).ToList();
        _current.RemoveAll(c => matched.Contains(c, StringComparer.Ordinal));
        _removed.AddRange(matched);
        _mode = _mode switch
        {
            EditMode.None or EditMode.RemoveValues => EditMode.RemoveValues,
            EditMode.AddValues or EditMode.AddAndRemove when _isLinkedDnList => EditMode.AddAndRemove,
            _ => EditMode.Replace,
        };
    }

    /// <summary>
    /// The resulting changes, none when nothing changes. A linked DN list (<c>member</c>, the password replication lists …)
    /// that got additions and removals gives a removal and then an addition, so that only those values are written and never
    /// the whole list: what somebody else changes meanwhile is kept. Any other mix of operations is a replace.
    /// </summary>
    public IEnumerable<AttributeChange> ToChanges()
    {
        if (_mode != EditMode.AddAndRemove)
        {
            if (ToSingleChange() is { } change)
            {
                yield return change;
            }

            yield break;
        }

        // Compared as a whole (hash based: group member lists are long), so that what is removed and added back is no change.
        var removed = Original.Except(_current, _matchComparer).ToArray();
        var added = _current.Except(Original, _matchComparer).ToArray();
        var remaining = Original;
        if (removed.Length > 0)
        {
            var removal = new AttributeChange(Attribute, AttributeChangeKind.RemoveValues, Original, removed);
            yield return removal;
            remaining = removal.ResultValues;
        }

        if (added.Length > 0)
        {
            yield return new AttributeChange(Attribute, AttributeChangeKind.AddValues, remaining, added);
        }
    }

    private AttributeChange? ToSingleChange()
    {
        switch (_mode)
        {
            case EditMode.AddValues:
                return _added.Count == 0 ? null : new AttributeChange(Attribute, AttributeChangeKind.AddValues, Original, [.. _added]);
            case EditMode.RemoveValues:
                return _removed.Count == 0 ? null : new AttributeChange(Attribute, AttributeChangeKind.RemoveValues, Original, [.. _removed]);
            case EditMode.Replace:
                if (!ForceWrite && SameValues(Original, _current))
                {
                    return null;
                }

                return _current.Count == 0
                    ? new AttributeChange(Attribute, AttributeChangeKind.Clear, Original, [])
                    : new AttributeChange(Attribute, AttributeChangeKind.Replace, Original, [.. _current]);
            default:
                return null;
        }
    }

    private List<string> Distinct(IEnumerable<string> values)
    {
        var result = new List<string>();
        foreach (var value in values)
        {
            if (!result.Contains(value, _matchComparer))
            {
                result.Add(value);
            }
        }

        return result;
    }

    /// <summary>Whole-attribute comparison (order-insensitive, case-sensitive for text, DN-aware for DNs).</summary>
    private bool SameValues(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        var remaining = b.ToList();
        foreach (var value in a)
        {
            var index = remaining.FindIndex(r => _identityComparer.Equals(r, value));
            if (index < 0)
            {
                return false;
            }

            remaining.RemoveAt(index);
        }

        return true;
    }
}

/// <summary>Value comparers per attribute syntax.</summary>
internal static class ValueComparers
{
    /// <summary>
    /// How the directory matches values (used for "already present" / "remove this value"): DN-aware for DN syntax,
    /// ordinal for case-exact strings, case-insensitive otherwise (AD's default matching rule).
    /// </summary>
    public static IEqualityComparer<string> ForMatching(AttributeDefinition? definition) => definition?.Syntax switch
    {
        AttributeSyntax.DistinguishedName => DnStringComparer.Instance,
        AttributeSyntax.CaseExactString => StringComparer.Ordinal,
        _ => StringComparer.OrdinalIgnoreCase,
    };

    /// <summary>
    /// Whether a replace is a no-op: case-sensitive (a case-only change is a real change the operator asked for),
    /// DN-aware for DN syntax.
    /// </summary>
    public static IEqualityComparer<string> ForIdentity(AttributeDefinition? definition) =>
        definition?.Syntax == AttributeSyntax.DistinguishedName ? DnStringComparer.Instance : StringComparer.Ordinal;
}

/// <summary>Compares DN strings with <see cref="DistinguishedName.AreEqual"/> semantics.</summary>
internal sealed class DnStringComparer : IEqualityComparer<string>
{
    public static DnStringComparer Instance { get; } = new();

    public bool Equals(string? x, string? y) => DistinguishedName.AreEqual(x, y);

    public int GetHashCode(string obj) =>
        DistinguishedName.TryParse(obj, out var dn) ? dn.GetHashCode() : StringComparer.OrdinalIgnoreCase.GetHashCode(obj);
}
