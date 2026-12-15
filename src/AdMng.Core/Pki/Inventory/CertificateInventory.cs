using System.Globalization;
using AdMng.Core.Directory;

namespace AdMng.Core.Pki.Inventory;

/// <summary>The state of a certificate on the inventory pages (docs/dev/p-certificate-services.md 3.6).</summary>
public enum CertificateState
{
    /// <summary><i>jeszcze nieważny</i> / <i>nieaktywny</i>: before <c>NotBefore</c>.</summary>
    NotYetValid,

    /// <summary><i>ważny</i>.</summary>
    Valid,

    /// <summary><i>wygasa</i>: within the expiry threshold (<c>CertificateExpiryWarningDays</c>).</summary>
    Expiring,

    /// <summary><i>wygasł</i>.</summary>
    Expired,

    /// <summary><i>odwołany</i> (the CRL index or the CA database).</summary>
    Revoked,

    /// <summary><i>nieznany</i>: no readable certificate (a <c>.pfx</c> without <c>.sig</c>, an unreadable value or file).</summary>
    Unknown,
}

/// <summary>The state rules of 3.6 (pure).</summary>
public static class CertificateStates
{
    /// <summary>
    /// The state of a certificate at <paramref name="now"/> (done in the contract – A's folder scanner and B's readers share it):
    /// <see cref="CertificateState.Unknown"/> without a certificate; <see cref="CertificateState.Revoked"/> when
    /// <paramref name="revocation"/> says so (also for an expired one: the page names the revocation); else
    /// <see cref="CertificateState.NotYetValid"/> before <c>NotBefore</c>, <see cref="CertificateState.Expired"/> after
    /// <c>NotAfter</c>, <see cref="CertificateState.Expiring"/> when <see cref="DaysLeft"/> ≤ <paramref name="warningDays"/>, else
    /// <see cref="CertificateState.Valid"/>. An unknown revocation answer does not change the state (the row shows it beside).
    /// </summary>
    public static CertificateState Evaluate(CertificateSummary? certificate, RevocationStatus? revocation, DateTimeOffset now, int warningDays)
    {
        if (certificate is null)
        {
            return CertificateState.Unknown;
        }

        if (revocation is { State: RevocationState.Revoked })
        {
            return CertificateState.Revoked;
        }

        if (now < certificate.NotBefore)
        {
            return CertificateState.NotYetValid;
        }

        if (now > certificate.NotAfter)
        {
            return CertificateState.Expired;
        }

        return DaysLeft(certificate, now) <= warningDays ? CertificateState.Expiring : CertificateState.Valid;
    }

    /// <summary>Whole days from <paramref name="now"/> to <c>NotAfter</c> (negative after expiry), null without a certificate.</summary>
    public static int? DaysLeft(CertificateSummary? certificate, DateTimeOffset now) =>
        certificate is null ? null : (int)Math.Floor((certificate.NotAfter - now).TotalDays);
}

/// <summary>Which attribute a certificate on an account is in (3.6).</summary>
public enum DirectoryCertificateSource
{
    /// <summary><c>userCertificate</c>.</summary>
    UserCertificate,

    /// <summary><c>userSMIMECertificate</c>.</summary>
    UserSmimeCertificate,
}

/// <summary>
/// One certificate published on an account (page <i>W katalogu</i>, 3.6): the account, the certificate, the template resolved
/// from the snapshot, the state and the revocation answer. Live from the session DC, in memory only (rule 1).
/// <see cref="ToString"/> prints the state only.
/// </summary>
/// <param name="AccountDn">The account's DN.</param>
/// <param name="Source">The attribute.</param>
/// <param name="State">The state.</param>
public sealed record DirectoryCertificateRow(string AccountDn, DirectoryCertificateSource Source, CertificateState State)
{
    /// <summary>The account's display name (or cn).</summary>
    public string? AccountName { get; init; }

    public string? SamAccountName { get; init; }

    /// <summary>The account is disabled.</summary>
    public bool AccountDisabled { get; init; }

    /// <summary>The value's DER (the details and <i>Kopiuj do pliku</i>).</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The certificate's fields; null for an unreadable value.</summary>
    public CertificateSummary? Certificate { get; init; }

    /// <summary>The template's display name from the snapshot (by OID or v1 name), null when unknown.</summary>
    public string? TemplateName { get; init; }

    /// <summary>The CRL index's answer.</summary>
    public RevocationStatus? Revocation { get; init; }

    /// <summary>Days to expiry (negative after).</summary>
    public int? DaysLeft { get; init; }

    /// <summary>The state only.</summary>
    public override string ToString() => $"{nameof(DirectoryCertificateRow)}({Source}, {State})";
}

/// <summary>What <see cref="DirectoryCertificateReader"/> reads and against what. <see cref="ToString"/> prints no DN.</summary>
/// <param name="BaseDn">The domain or OU to read (subtree).</param>
/// <param name="Snapshot">The window's PKI snapshot (templates).</param>
/// <param name="Revocation">The CRL index.</param>
/// <param name="Now">The window's clock.</param>
/// <param name="WarningDays">The expiry threshold.</param>
public sealed record DirectoryInventoryScope(string BaseDn, PkiSnapshot Snapshot, CrlRevocationIndex Revocation, DateTimeOffset Now, int WarningDays)
{
    /// <summary>The page size of the search.</summary>
    public int PageSize { get; init; } = 500;

    /// <summary>The threshold only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(DirectoryInventoryScope)}({WarningDays} days)");
}

/// <summary>
/// <i>W katalogu</i> (3.6): accounts with <c>userCertificate</c> or <c>userSMIMECertificate</c>, paged and streamed from the
/// session DC (the presence filter through <c>LdapFilter</c>; unindexed – its cost on a large domain is a lab item), one row per
/// certificate; stale values of superseded templates are shown as they are (KB 2884551).
/// </summary>
public static class DirectoryCertificateReader
{
    /// <summary>The attributes read per account.</summary>
    public static IReadOnlyList<string> Attributes { get; } =
        ["userCertificate", "userSMIMECertificate", "displayName", "cn", "sAMAccountName", "userAccountControl", "objectClass"];

    /// <summary>The rows of <paramref name="scope"/>, in batches as the pages arrive.</summary>
    public static IAsyncEnumerable<IReadOnlyList<DirectoryCertificateRow>> ReadAsync(IDirectoryReader reader, DirectoryInventoryScope scope, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a B: DirectoryCertificateReader.ReadAsync (3.6).");
}
