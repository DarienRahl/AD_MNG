namespace AdMng.Core.PasteList;

/// <summary>What became of one entry. A row without a result yet is <em>not checked</em>.</summary>
public enum ListLookupStatus
{
    /// <summary>Exactly one object.</summary>
    Found,

    /// <summary>More than one object: the operator chooses.</summary>
    Ambiguous,

    NotFound,

    /// <summary>The entry cannot be what the list is said to hold, or is too long; it was not searched.</summary>
    NotValid,

    /// <summary>A DN or <c>DOMAIN\logon</c> of another domain; it was not searched.</summary>
    OtherDomain,
}

/// <summary>One object that matched an entry; it holds values, so <see cref="ToString"/> names the kind and a count.</summary>
/// <param name="Item">The object.</param>
/// <param name="Attributes">The LDAP names of the attributes that matched the entry.</param>
public sealed record ListMatch(BasketItem Item, IReadOnlyList<string> Attributes)
{
    public override string ToString() => $"ListMatch({Item.Kind}, {Attributes.Count} attributes)";
}

/// <summary>The result of one entry; it holds values, so <see cref="ToString"/> names the status and a count.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Status">What became of it.</param>
/// <param name="Matches">The candidates, at most <see cref="ListLookup.MaxCandidates"/>.</param>
/// <param name="TotalCount">The number of objects that matched, also those beyond the candidates.</param>
public sealed record ListLookupResult(ListEntry Entry, ListLookupStatus Status, IReadOnlyList<ListMatch> Matches, int TotalCount)
{
    public override string ToString() => $"ListLookupResult({Status}, {TotalCount} matches)";
}
