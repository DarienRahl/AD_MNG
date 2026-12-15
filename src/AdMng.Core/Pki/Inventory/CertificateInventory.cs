using System.Formats.Asn1;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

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

    /// <summary>
    /// The certificate of this <see cref="DirectoryCertificateSource.UserCertificate"/> row is also in a <c>userSMIMECertificate</c>
    /// bundle of the account (Outlook's <i>Publish to GAL</i> writes both): one row for both values.
    /// </summary>
    public bool AlsoInUserSmimeCertificate { get; init; }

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
/// certificate of an account (also when it is in both attributes); stale values of superseded templates are shown as they are
/// (KB 2884551).
/// </summary>
public static class DirectoryCertificateReader
{
    /// <summary>The attributes read per account.</summary>
    public static IReadOnlyList<string> Attributes { get; } =
        ["userCertificate", "userSMIMECertificate", "displayName", "cn", "sAMAccountName", "userAccountControl", "objectClass"];

    private const string SignedDataOid = "1.2.840.113549.1.7.2";

    /// <summary>
    /// The rows of <paramref name="scope"/>, in batches as the pages arrive (one batch per <see cref="DirectoryInventoryScope.PageSize"/>
    /// accounts, the rest at the end): every value of <c>userCertificate</c> and <c>userSMIMECertificate</c> of every object below
    /// the base that has one (users, computers, contacts) – a PKCS #7 bundle as Outlook publishes it unwrapped to its end-entity
    /// certificates, a certificate in both attributes one row (<see cref="DirectoryCertificateRow.AlsoInUserSmimeCertificate"/>),
    /// an unreadable value as a row with <see cref="CertificateState.Unknown"/>, the one-byte placeholder of an
    /// emptied attribute skipped; the state through <see cref="CertificateStates.Evaluate"/> with the CRL index's answer, the
    /// template's name from the snapshot. Directory errors propagate; the token ends the search (rule 6).
    /// </summary>
    public static async IAsyncEnumerable<IReadOnlyList<DirectoryCertificateRow>> ReadAsync(
        IDirectoryReader reader,
        DirectoryInventoryScope scope,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        var templates = new TemplateNames(scope.Snapshot);
        var pageSize = Math.Max(1, scope.PageSize);
        var search = new DirectorySearch
        {
            BaseDn = scope.BaseDn,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Or(LdapFilter.Present(PkiAttributes.UserCertificate), LdapFilter.Present(PkiAttributes.UserSmimeCertificate)),
            Attributes = Attributes,
            PageSize = pageSize,
        };

        var batch = new List<DirectoryCertificateRow>();
        var accounts = 0;
        await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            batch.AddRange(Rows(account, scope, templates));
            if (++accounts % pageSize == 0 && batch.Count > 0)
            {
                yield return batch;
                batch = [];
            }
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    /// <summary>
    /// The rows of one account, one per certificate (3.6): a certificate found again – the same DER in <c>userCertificate</c> and in
    /// a <c>userSMIMECertificate</c> bundle, or in two bundles – keeps its first row (<c>userCertificate</c> first), marked
    /// <see cref="DirectoryCertificateRow.AlsoInUserSmimeCertificate"/> when the other copy is in the bundle.
    /// </summary>
    internal static IEnumerable<DirectoryCertificateRow> Rows(DirectoryObject account, DirectoryInventoryScope scope, TemplateNames templates)
    {
        var name = account.GetString(Attr.DisplayName) is { Length: > 0 } display ? display : account.GetString(Attr.Cn) ?? account.Name;
        var sam = account.GetString(Attr.SamAccountName);
        var disabled = account.IsDisabled;
        var rows = new List<DirectoryCertificateRow>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (attribute, source) in new[]
        {
            (PkiAttributes.UserCertificate, DirectoryCertificateSource.UserCertificate),
            (PkiAttributes.UserSmimeCertificate, DirectoryCertificateSource.UserSmimeCertificate),
        })
        {
            if (!account.TryGet(attribute, out var values))
            {
                continue;
            }

            foreach (var value in values)
            {
                var bytes = value as byte[] ?? Encoding.UTF8.GetBytes(value as string ?? string.Empty);
                foreach (var (der, summary) in Certificates(bytes))
                {
                    var key = summary is { Sha256.Length: > 0 } ? summary.Sha256 : Convert.ToHexString(SHA256.HashData(der));
                    if (seen.TryGetValue(key, out var first))
                    {
                        if (source == DirectoryCertificateSource.UserSmimeCertificate && rows[first].Source == DirectoryCertificateSource.UserCertificate)
                        {
                            rows[first] = rows[first] with { AlsoInUserSmimeCertificate = true };
                        }

                        continue;
                    }

                    seen[key] = rows.Count;
                    var revocation = summary is null ? null : scope.Revocation.Check(summary);
                    rows.Add(new DirectoryCertificateRow(account.DistinguishedName, source, CertificateStates.Evaluate(summary, revocation, scope.Now, scope.WarningDays))
                    {
                        AccountName = name,
                        SamAccountName = sam,
                        AccountDisabled = disabled,
                        CertificateDer = der,
                        Certificate = summary,
                        TemplateName = summary is null ? null : templates.Of(summary),
                        Revocation = revocation,
                        DaysLeft = CertificateStates.DaysLeft(summary, scope.Now),
                    });
                }
            }
        }

        return rows;
    }

    /// <summary>
    /// The certificates of one value: a DER certificate; a PKCS #7 <c>SignedData</c> bundle unwrapped (its CA certificates left
    /// out when it holds an end-entity certificate); otherwise the value itself without a summary (unreadable). The placeholder
    /// AD keeps in an emptied binary attribute (empty or one <c>0x00</c> byte) is nothing.
    /// </summary>
    internal static IEnumerable<(byte[] Der, CertificateSummary? Summary)> Certificates(byte[] value)
    {
        if (PkiDer.IsPlaceholder(value))
        {
            return [];
        }

        if (CertificateSummary.Of(value) is { } single)
        {
            return [(value, single)];
        }

        if (Bundle(value) is { Count: > 0 } bundle)
        {
            var parsed = bundle.Select(der => (Der: der, Summary: CertificateSummary.Of(der))).Where(c => c.Summary is not null).ToList();
            if (parsed.Count > 0)
            {
                var endEntities = parsed.Where(c => c.Summary is { IsCa: false }).ToList();
                return (endEntities.Count > 0 ? endEntities : parsed).Select(c => (c.Der, c.Summary));
            }
        }

        return [(value, null)];
    }

    /// <summary>The certificates of a PKCS #7 <c>ContentInfo</c> holding <c>SignedData</c> (RFC 5652 5.1), else null.</summary>
    private static List<byte[]>? Bundle(byte[] value)
    {
        try
        {
            var contentInfo = new AsnReader(value, AsnEncodingRules.BER).ReadSequence();
            if (contentInfo.ReadObjectIdentifier() != SignedDataOid)
            {
                return null;
            }

            var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
            _ = signedData.ReadIntegerBytes();
            _ = signedData.ReadSetOf(skipSortOrderValidation: true);
            _ = signedData.ReadSequence();
            var certificates = new List<byte[]>();
            var tag = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
            if (signedData.HasData && signedData.PeekTag().HasSameClassAndValue(tag))
            {
                var set = signedData.ReadSetOf(skipSortOrderValidation: true, tag);
                while (set.HasData)
                {
                    // CertificateChoices: only the plain Certificate (a SEQUENCE); the tagged alternatives are skipped.
                    var isCertificate = set.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence);
                    var encoded = set.ReadEncodedValue();
                    if (isCertificate)
                    {
                        certificates.Add(encoded.ToArray());
                    }
                }
            }

            return certificates;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    /// <summary>The display names of the snapshot's templates by OID (v2+) and by <c>cn</c> (the v1 name extension).</summary>
    internal sealed class TemplateNames
    {
        private readonly Dictionary<string, string> _byOid = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _byCn = new(StringComparer.OrdinalIgnoreCase);

        public TemplateNames(PkiSnapshot snapshot)
        {
            foreach (var template in snapshot.Templates)
            {
                var display = string.IsNullOrWhiteSpace(template.DisplayName) ? template.Cn : template.DisplayName;
                if (!string.IsNullOrEmpty(template.Oid))
                {
                    _byOid.TryAdd(template.Oid, display);
                }

                _byCn.TryAdd(template.Cn, display);
            }
        }

        /// <summary>The template's display name, null when the snapshot does not know it.</summary>
        public string? Of(CertificateSummary certificate) =>
            certificate.TemplateOid is { } oid && _byOid.TryGetValue(oid, out var byOid) ? byOid
            : certificate.TemplateName is { } name && _byCn.TryGetValue(name, out var byName) ? byName
            : null;
    }
}
