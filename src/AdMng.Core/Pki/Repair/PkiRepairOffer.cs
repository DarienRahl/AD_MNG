using System.Globalization;

namespace AdMng.Core.Pki.Repair;

/// <summary>A repair offered for a finding, with the reason it cannot be chosen (docs/dev/p3-pki-remediation.md 1).</summary>
/// <param name="Kind">The repair.</param>
/// <param name="Blocker">Why it is not available (<see cref="PkiRepairBlocker.None"/> when it is).</param>
public sealed record PkiRepairOffer(PkiRepairKind Kind, PkiRepairBlocker Blocker)
{
    /// <summary>The operator can choose it.</summary>
    public bool IsAvailable => Blocker == PkiRepairBlocker.None;

    /// <summary>For the finding this repair only lowers the severity; the finding stays (approval on ESC9, ESC13 and ESC15).</summary>
    public bool LowersOnly { get; init; }

    /// <summary>The principals a DACL repair can take rights from (empty for the settings repairs).</summary>
    public IReadOnlyList<PkiRepairTrustee> Trustees { get; init; } = [];

    /// <summary>Kind, blocker and count only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairOffer)}({Kind} {Blocker}, {Trustees.Count} trustees)");
}

/// <summary>A principal whose explicit allow entries a DACL repair can edit (docs/dev/p3-pki-remediation.md 3.4).</summary>
/// <param name="Sid">The trustee.</param>
/// <param name="Name">Its name, or null when unknown.</param>
/// <param name="Class">Its class (never <see cref="PrincipalClass.Tier0"/>: Tier 0 is never offered).</param>
/// <param name="AccountCount">Enabled accounts behind it (-1: unknown).</param>
public sealed record PkiRepairTrustee(string Sid, string? Name, PrincipalClass Class, int AccountCount)
{
    /// <summary>A broad principal is chosen to start with; any other is listed only.</summary>
    public bool IsPreselected => Class == PrincipalClass.Broad;

    /// <summary>Class and count only (never the SID or name).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairTrustee)}({Class}, {AccountCount} accounts)");
}
