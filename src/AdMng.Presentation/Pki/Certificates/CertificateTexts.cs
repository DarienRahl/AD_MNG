using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The display rules the inventory pages share (docs/dev/p-certificate-services.md 3.6): the state and revocation texts, the days
/// left, the order "problems first" and what a problem is. Texts are built when shown, never stored (rule 1).
/// </summary>
internal static class CertificateTexts
{
    /// <summary><i>ważny</i>, <i>wygasa</i>…</summary>
    public static string State(ILocalizer localizer, CertificateState state) => localizer[L.CertificatesInventory.StateKey(state)];

    /// <summary>The reason of a revocation (<c>CertCa.Reason.*</c>).</summary>
    public static string Reason(ILocalizer localizer, CaRevocationReason reason) => localizer[L.CertificatesCa.ReasonKey(reason)];

    /// <summary>
    /// What the CRL index (or the CA) says: <i>Nieodwołany</i>, <i>Odwołany 12.11.2026 (zastąpiony)</i>, <i>Nie wiadomo, czy odwołany
    /// (brak listy CRL w AD)</i>; empty when nothing was asked.
    /// </summary>
    public static string Revocation(ILocalizer localizer, RevocationStatus? revocation) => revocation switch
    {
        null => string.Empty,
        { State: RevocationState.Revoked } revoked => localizer.Format(
            L.CertificatesInventory.RevokedOn,
            PkiDisplay.Day(localizer, revoked.RevokedAt),
            revoked.Reason is { } reason ? Reason(localizer, reason) : localizer[L.Pki.None]),
        { State: RevocationState.Unknown, UnknownReason: { } why } =>
            localizer.Format(L.CertificatesInventory.RevocationUnknownBecause, localizer[L.CertificatesInventory.UnknownReasonKey(why)]),
        _ => localizer[L.CertificatesInventory.RevocationKey(revocation.State)],
    };

    /// <summary>"pozostało dni: 12" / "dni od wygaśnięcia: 3"; empty without a certificate.</summary>
    public static string Days(ILocalizer localizer, int? days) => days switch
    {
        null => string.Empty,
        >= 0 => localizer.Format(L.Pki.DaysLeft, days.Value),
        _ => localizer.Format(L.Pki.ExpiredAgo, -days.Value),
    };

    /// <summary>
    /// The health of an enterprise CA as <i>Start</i> and the wizard show it: the worst of its certificate and CRL rows (expired,
    /// unavailable, expiring, unknown, OK); unknown without rows.
    /// </summary>
    public static PkiHealthStatus CaHealth(IReadOnlyList<PkiHealthRow> health, Guid caGuid) => health
        .Where(h => h.CaGuid == caGuid && h.Item is PkiHealthItem.CaCertificate or PkiHealthItem.BaseCrl or PkiHealthItem.DeltaCrl)
        .Select(h => h.Status)
        .OrderBy(HealthRank)
        .DefaultIfEmpty(PkiHealthStatus.Unknown)
        .First();

    private static int HealthRank(PkiHealthStatus status) => status switch
    {
        PkiHealthStatus.Expired => 0,
        PkiHealthStatus.Unavailable => 1,
        PkiHealthStatus.Expiring => 2,
        PkiHealthStatus.Unknown => 3,
        _ => 4,
    };

    /// <summary>The order of 3.6, problems first: expired, revoked, expiring, unknown, not yet valid, valid.</summary>
    public static int Rank(CertificateState state) => state switch
    {
        CertificateState.Expired => 0,
        CertificateState.Revoked => 1,
        CertificateState.Expiring => 2,
        CertificateState.Unknown => 3,
        CertificateState.NotYetValid => 4,
        _ => 5,
    };

    /// <summary>The common name of a certificate's subject or issuer (the whole name when it has none).</summary>
    public static string Name(string? x500) => string.IsNullOrEmpty(x500) ? string.Empty : PkiDisplay.CommonName(x500);

    /// <summary>The e-mail of a certificate: the subject's <c>E=</c>, else the first SAN e-mail.</summary>
    public static string Email(CertificateSummary? certificate)
    {
        if (certificate is null)
        {
            return string.Empty;
        }

        foreach (var part in certificate.Subject.Split(", ", StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("E=", StringComparison.OrdinalIgnoreCase))
            {
                return part[2..].Trim('"');
            }
        }

        return certificate.SanEmail.FirstOrDefault() ?? string.Empty;
    }

    /// <summary>The purposes of a certificate (its EKUs, else its application policies).</summary>
    public static string Purpose(ILocalizer localizer, CertificateSummary? certificate) => certificate is null
        ? string.Empty
        : PkiDisplay.Purposes(localizer, certificate.Ekus.Count > 0 ? certificate.Ekus : certificate.ApplicationPolicies);

    /// <summary>A literal, case-insensitive match of <paramref name="filter"/> in any of <paramref name="texts"/>.</summary>
    public static bool Matches(string? filter, params string?[] texts)
    {
        var wanted = filter?.Trim();
        return string.IsNullOrEmpty(wanted) || texts.Any(t => t?.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) == true);
    }
}
