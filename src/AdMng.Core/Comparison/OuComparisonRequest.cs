namespace AdMng.Core.Comparison;

/// <summary>What the comparison of two OUs of one domain reads (docs/dev/p4-compare.md 3).</summary>
public sealed record OuComparisonRequest
{
    /// <summary>The OU or other container of side A.</summary>
    public required string BaseDnA { get; init; }

    /// <summary>The OU or other container of side B.</summary>
    public required string BaseDnB { get; init; }

    /// <summary>The whole subtree of both bases (default), else only the objects directly in them.</summary>
    public bool IncludeSubOus { get; init; } = true;

    /// <summary>The attributes compared, all of them names of <see cref="OuComparisonAttributes"/>; none = presence only.</summary>
    public IReadOnlyList<string> Attributes { get; init; } = OuComparisonAttributes.Defaults;

    /// <summary>LDAP page size of both searches.</summary>
    public int PageSize { get; init; } = 500;

    /// <summary>The scope and the number of attributes only (never a DN).</summary>
    public override string ToString() => $"OuComparisonRequest(sub-OUs {IncludeSubOus}, {Attributes.Count} attributes)";
}

/// <summary>Why two bases cannot be compared (refused before any search).</summary>
public enum OuComparisonRefusal
{
    /// <summary>Both sides name the same object.</summary>
    SameBase,

    /// <summary>With sub-OUs, one base lies inside the other: its objects would be on both sides.</summary>
    NestedBases,

    /// <summary>A base is not in the domain partition of the connection (or is no DN).</summary>
    OutsideDomain,
}

/// <summary>The numbers of objects read so far from each side (the bases themselves not counted).</summary>
public sealed record OuComparisonProgress(int ReadA, int ReadB);
