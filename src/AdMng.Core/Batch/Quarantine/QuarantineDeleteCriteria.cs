namespace AdMng.Core.Batch.Quarantine;

/// <summary>What stage 2 of the inactive accounts wizard reads (docs/dev/p3-inactive-delete.md 3).</summary>
public sealed record QuarantineDeleteCriteria
{
    /// <summary>The quarantine OU or container: the accounts in it and below it are read.</summary>
    public required string QuarantineContainerDn { get; init; }

    /// <summary>LDAP page size.</summary>
    public int PageSize { get; init; } = 500;

    /// <summary>The criteria with the page size brought into range.</summary>
    public QuarantineDeleteCriteria Normalized() => this with { PageSize = Math.Clamp(PageSize, 1, 1000) };

    /// <summary>The page size only, no DNs.</summary>
    public override string ToString() => $"{nameof(QuarantineDeleteCriteria)} {{ PageSize = {PageSize} }}";
}
