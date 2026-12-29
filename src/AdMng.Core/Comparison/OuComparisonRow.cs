using AdMng.Core.Model;

namespace AdMng.Core.Comparison;

/// <summary>State of one row of the comparison of two OUs.</summary>
public enum OuComparisonState
{
    /// <summary>Only OU A has the object.</summary>
    OnlyA,

    /// <summary>Only OU B has the object.</summary>
    OnlyB,

    /// <summary>Both have it and at least one of the chosen attributes differs.</summary>
    Different,

    /// <summary>Both have it and the chosen attributes are equal.</summary>
    Same,
}

/// <summary>
/// One object of the comparison of two OUs (or its pair of objects). It holds directory names and values, so
/// <see cref="ToString"/> gives the state, the kind and a count only.
/// </summary>
public sealed record OuComparisonRow
{
    public required OuComparisonState State { get; init; }

    public required ObjectKind Kind { get; init; }

    /// <summary>The name (RDN value), as side A spells it when both sides have the object.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The sub-OUs (and containers) between the base and the object, from the base down, joined with <c>/</c> (a <c>/</c>
    /// inside a name is <c>\/</c>); empty for an object directly in the base. A's spelling when both sides have the object.
    /// </summary>
    public required string SubPath { get; init; }

    /// <summary>The object of side A, null for <see cref="OuComparisonState.OnlyB"/>.</summary>
    public string? DistinguishedNameA { get; init; }

    /// <summary>The object of side B, null for <see cref="OuComparisonState.OnlyA"/>.</summary>
    public string? DistinguishedNameB { get; init; }

    /// <summary>The chosen attributes that differ (only for <see cref="OuComparisonState.Different"/>).</summary>
    public IReadOnlyList<AttributeComparison> Differences { get; init; } = [];

    /// <summary>State, kind and the number of differences (never a name or a value).</summary>
    public override string ToString() => $"OuComparisonRow({State}, {Kind}, {Differences.Count} differences)";
}
