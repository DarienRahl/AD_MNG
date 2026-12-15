using System.Globalization;
using AdMng.Core.Pki.Ca;

namespace AdMng.Core.Pki;

/// <summary>Whether a certificate is revoked according to the CRLs in AD (docs/dev/p-certificate-services.md 3.6).</summary>
public enum RevocationState
{
    /// <summary><i>nieodwołany</i>: a current CRL (and delta) of its issuer and partition does not list it.</summary>
    NotRevoked,

    /// <summary><i>odwołany</i>, with the reason and date.</summary>
    Revoked,

    /// <summary><i>nie wiadomo, czy odwołany</i> (<see cref="RevocationStatus.UnknownReason"/> says why).</summary>
    Unknown,
}

/// <summary>Why the revocation state is unknown (3.6).</summary>
public enum RevocationUnknownReason
{
    /// <summary>No CRL in AD for that issuer and partition (the CDP may not publish to LDAP).</summary>
    NoCrl,

    /// <summary>The CRL is past its <c>nextUpdate</c>.</summary>
    Stale,

    /// <summary>The CRL's signature does not verify with the issuing CA certificate from AD.</summary>
    BadSignature,

    /// <summary>The certificate names a delta CRL (Freshest CRL) that is not in AD.</summary>
    MissingDelta,

    /// <summary>The certificate's issuer is no CA in AD.</summary>
    UnknownIssuer,
}

/// <summary>The revocation answer for one certificate. <see cref="ToString"/> prints the state only.</summary>
/// <param name="State">The state.</param>
public sealed record RevocationStatus(RevocationState State)
{
    /// <summary>The reason of a revocation.</summary>
    public CaRevocationReason? Reason { get; init; }

    /// <summary>When it was revoked.</summary>
    public DateTimeOffset? RevokedAt { get; init; }

    /// <summary>Why <see cref="RevocationState.Unknown"/>.</summary>
    public RevocationUnknownReason? UnknownReason { get; init; }

    /// <summary>The CRL's <c>thisUpdate</c> the answer is based on.</summary>
    public DateTimeOffset? CrlThisUpdate { get; init; }

    /// <summary>A certificate no CRL could be found for.</summary>
    public static RevocationStatus UnknownNoCrl { get; } = new(RevocationState.Unknown) { UnknownReason = RevocationUnknownReason.NoCrl };

    /// <summary>The state and reasons only.</summary>
    public override string ToString() => $"{nameof(RevocationStatus)}({State}{(Reason is { } reason ? ", " + reason : string.Empty)}{(UnknownReason is { } unknown ? ", " + unknown : string.Empty)})";
}

/// <summary>
/// The revocation index of 3.6 (pure; in memory only): built from the base and delta CRLs P1 reads from <c>CN=CDP</c>, each
/// signature checked against the issuing CA certificate from AD; keyed by the issuer (name and key identifier) <b>and the
/// CRL's IssuingDistributionPoint</b>, so the partitioned CRLs of Windows Server 2025 (<c>CRLPartitionIndex</c>) are told
/// apart; a certificate is mapped to its CRL through its CDP. Nothing is downloaded (rule 4). Thread-safe after
/// <see cref="Build"/>.
/// </summary>
public sealed class CrlRevocationIndex
{
    private CrlRevocationIndex()
    {
    }

    /// <summary>The number of CRLs whose signature verified and that were indexed.</summary>
    public int CrlCount { get; private init; }

    /// <summary>When the index was built (the window's clock; staleness is judged against it).</summary>
    public DateTimeOffset BuiltAt { get; private init; }

    /// <summary>An index without CRLs (every answer <see cref="RevocationUnknownReason.NoCrl"/>).</summary>
    public static CrlRevocationIndex Empty(DateTimeOffset now) => new() { BuiltAt = now };

    /// <summary>The index of the CRLs of <paramref name="snapshot"/> at <paramref name="now"/>.</summary>
    public static CrlRevocationIndex Build(PkiSnapshot snapshot, DateTimeOffset now) =>
        throw new NotImplementedException("P2a B: CrlRevocationIndex.Build (3.6).");

    /// <summary>
    /// The answer for one certificate (its DER: the serial, issuer, AKI and CDP are read from it). An index without CRLs (e.g.
    /// <see cref="Empty"/>) answers <see cref="RevocationStatus.UnknownNoCrl"/> for every certificate (done in the contract, so A's
    /// callers work before B's <see cref="Build"/>); the lookup over indexed CRLs is B's.
    /// </summary>
    public RevocationStatus Check(ReadOnlySpan<byte> certificateDer)
    {
        if (CrlCount == 0)
        {
            return RevocationStatus.UnknownNoCrl;
        }

        throw new NotImplementedException("P2a B: CrlRevocationIndex.Check (3.6).");
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(CrlRevocationIndex)}({CrlCount} CRLs)");
}
