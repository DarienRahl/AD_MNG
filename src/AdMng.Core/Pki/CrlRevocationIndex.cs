using System.Formats.Asn1;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Ldap;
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
    private const string IssuingDistributionPointOid = "2.5.29.28";
    private const string ReasonCodeOid = "2.5.29.21";

    private readonly IReadOnlyList<IndexedCrl> _crls = [];
    private readonly IReadOnlyList<CaKey> _cas = [];

    private CrlRevocationIndex()
    {
    }

    private CrlRevocationIndex(IReadOnlyList<IndexedCrl> crls, IReadOnlyList<CaKey> cas)
    {
        _crls = crls;
        _cas = cas;
    }

    /// <summary>The number of CRLs whose signature verified and that were indexed.</summary>
    public int CrlCount { get; private init; }

    /// <summary>The number of CRLs whose signature did not verify (or whose issuer is no CA in AD): never used for an answer.</summary>
    public int RejectedCount { get; private init; }

    /// <summary>When the index was built (the window's clock; staleness is judged against it).</summary>
    public DateTimeOffset BuiltAt { get; private init; }

    /// <summary>An index without CRLs (every answer <see cref="RevocationUnknownReason.NoCrl"/>).</summary>
    public static CrlRevocationIndex Empty(DateTimeOffset now) => new() { BuiltAt = now };

    /// <summary>
    /// The index of the CRLs of <paramref name="snapshot"/> at <paramref name="now"/>: every base, delta and authority
    /// revocation list of <c>CN=CDP</c> that parses, with its signature checked against the CA certificates of the snapshot
    /// (subject equal to the CRL's issuer, key identifier equal to its AKI); a CRL that does not verify is kept aside so that a
    /// certificate it would answer for gets <see cref="RevocationUnknownReason.BadSignature"/>, never an answer from it.
    /// </summary>
    public static CrlRevocationIndex Build(PkiSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var cas = CaCertificates(snapshot);
        var loaded = new Dictionary<CaKey, X509Certificate2>(ReferenceEqualityComparer.Instance);
        try
        {
            var crls = new List<IndexedCrl>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var list in snapshot.CrlLists)
            {
                // The base CRL of a root CA is often in authorityRevocationList as well (certutil -dspublish): indexed once.
                foreach (var crl in new[] { list.Base, list.Delta, list.Authority })
                {
                    if (crl?.Summary is not { } summary || !seen.Add(PkiDer.Sha256Hex(crl.Der) + "|" + list.Dn)
                        || IndexedCrl.Parse(crl.Der, summary, list.Dn) is not { } indexed)
                    {
                        continue;
                    }

                    indexed.Signer = Verify(crl.Der, summary, cas, loaded);
                    crls.Add(indexed);
                }
            }

            return new CrlRevocationIndex(crls, cas)
            {
                BuiltAt = now,
                CrlCount = crls.Count(c => c.Verified),
                RejectedCount = crls.Count(c => !c.Verified),
            };
        }
        finally
        {
            foreach (var certificate in loaded.Values)
            {
                certificate.Dispose();
            }
        }
    }

    /// <summary>
    /// The answer for one certificate (its DER: the serial, issuer, AKI and CDP are read from it). An index without CRLs (e.g.
    /// <see cref="Empty"/>) answers <see cref="RevocationStatus.UnknownNoCrl"/> for every certificate (done in the contract, so A's
    /// callers work before B's <see cref="Build"/>); the lookup over indexed CRLs is <see cref="Check(CertificateSummary)"/>. A value
    /// that is no certificate is <see cref="RevocationStatus.UnknownNoCrl"/>.
    /// </summary>
    public RevocationStatus Check(ReadOnlySpan<byte> certificateDer)
    {
        if (CrlCount == 0 && RejectedCount == 0)
        {
            return RevocationStatus.UnknownNoCrl;
        }

        return CertificateSummary.Of(certificateDer) is { } certificate ? Check(certificate) : RevocationStatus.UnknownNoCrl;
    }

    /// <summary>
    /// The answer for a parsed certificate (3.6): its issuer must be a CA in AD (else <see cref="RevocationUnknownReason.UnknownIssuer"/>);
    /// its CRL is found through its CDP – the LDAP location of the CDP names the <c>cRLDistributionPoint</c> object, else the base
    /// CRL of the issuer whose IssuingDistributionPoint names one of the CDP URLs (a partition), else, for an issuer without
    /// partitioned CRLs, its complete base CRL – and the delta CRL of the same issuer and scope is added (removeFromCRL takes a
    /// hold back). A revocation other than <i>certificateHold</i> is final, also from a CRL past its <c>nextUpdate</c>; otherwise
    /// – a hold, which the missing or stale list may take back, or no entry – a stale CRL, a missing delta (named by the
    /// certificate or the base CRL as Freshest CRL, or present on the object) and a CRL that did not verify make the answer
    /// unknown.
    /// </summary>
    public RevocationStatus Check(CertificateSummary certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (CrlCount == 0 && RejectedCount == 0)
        {
            return RevocationStatus.UnknownNoCrl;
        }

        if (!_cas.Any(ca => SameName(ca.Subject, certificate.Issuer) && SameKey(ca.KeyId, certificate.AuthorityKeyIdentifier)))
        {
            return Unknown(RevocationUnknownReason.UnknownIssuer, null);
        }

        var ofIssuer = _crls.Where(c => SameName(c.Issuer, certificate.Issuer) && SameKey(c.KeyId, certificate.AuthorityKeyIdentifier)).ToList();
        var (crl, rejected) = FindBase(certificate, ofIssuer);
        if (crl is null)
        {
            return rejected ? Unknown(RevocationUnknownReason.BadSignature, null) : RevocationStatus.UnknownNoCrl;
        }

        var (delta, rejectedDelta) = FindDelta(crl, ofIssuer);
        var serial = Serial(certificate.SerialNumber);

        // A final revocation answers at once, also from a stale CRL. A hold is not final: the delta that takes it back
        // (removeFromCRL) may be the one that is missing or stale, so a hold answers only from current lists, like "not revoked".
        (RevokedEntry Entry, IndexedCrl Crl)? held = null;
        if (crl.Entries.TryGetValue(serial, out var listed))
        {
            if (listed.Reason != CaRevocationReason.CertificateHold)
            {
                return Revoked(listed, crl);
            }

            held = (listed, crl);
        }

        if (delta is not null && delta.Entries.TryGetValue(serial, out var changed))
        {
            if (changed.Reason == CaRevocationReason.RemoveFromCrl)
            {
                held = null;
            }
            else if (changed.Reason == CaRevocationReason.CertificateHold)
            {
                held = (changed, delta);
            }
            else
            {
                return Revoked(changed, delta);
            }
        }

        if (IsStale(crl))
        {
            return Unknown(RevocationUnknownReason.Stale, crl.ThisUpdate);
        }

        var deltaExpected = crl.FreshestCrl.Count > 0 || certificate.FreshestCrl.Count > 0
            || ofIssuer.Any(d => d.IsDelta && DistinguishedName.AreEqual(d.ListDn, crl.ListDn));
        if (delta is null && deltaExpected)
        {
            return Unknown(rejectedDelta ? RevocationUnknownReason.BadSignature : RevocationUnknownReason.MissingDelta, crl.ThisUpdate);
        }

        if (delta is not null && IsStale(delta))
        {
            return Unknown(RevocationUnknownReason.Stale, delta.ThisUpdate);
        }

        if (held is { } hold)
        {
            return Revoked(hold.Entry, hold.Crl);
        }

        return new RevocationStatus(RevocationState.NotRevoked) { CrlThisUpdate = delta?.ThisUpdate ?? crl.ThisUpdate };
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(CrlRevocationIndex)}({CrlCount} CRLs)");

    /// <summary>
    /// The base CRL of <paramref name="certificate"/> among the CRLs of its issuer (see <see cref="Check(CertificateSummary)"/>),
    /// and whether a CRL that would have answered did not verify.
    /// </summary>
    private static (IndexedCrl? Crl, bool Rejected) FindBase(CertificateSummary certificate, List<IndexedCrl> ofIssuer)
    {
        var bases = ofIssuer.Where(c => !c.IsDelta && c.Covers(certificate)).ToList();
        var rejected = false;

        // 1. The LDAP location of the CDP names the cRLDistributionPoint object.
        foreach (var dn in certificate.CrlDistributionPoints.Select(LdapLocation).OfType<string>())
        {
            var named = bases.Where(c => DistinguishedName.AreEqual(c.ListDn, dn)).ToList();
            if (Best(named.Where(c => c.Verified)) is { } found)
            {
                return (found, false);
            }

            rejected |= named.Count > 0;
        }

        // 2. A partition: the IssuingDistributionPoint names one of the CDP URLs.
        var urls = certificate.CrlDistributionPoints;
        var partitions = bases.Where(c => c.IdpUrls.Count > 0 && urls.Any(c.IdpUrls.Contains)).ToList();
        if (Best(partitions.Where(c => c.Verified)) is { } partition)
        {
            return (partition, false);
        }

        rejected |= partitions.Count > 0;

        // 3. An issuer without partitioned CRLs: its complete base CRL covers every certificate it issued (RFC 5280 5.2.5).
        if (!ofIssuer.Any(c => !c.IsDelta && c.IdpUrls.Count > 0))
        {
            var complete = bases.Where(c => c.IdpUrls.Count == 0).ToList();
            if (Best(complete.Where(c => c.Verified)) is { } found)
            {
                return (found, false);
            }

            rejected |= complete.Count > 0;
        }

        return (null, rejected);
    }

    /// <summary>
    /// The delta CRL of <paramref name="crl"/>: the same issuer and scope, based on a CRL number not above the base's and newer
    /// than it – the one of the same <c>cRLDistributionPoint</c> object first; and whether such a delta did not verify.
    /// </summary>
    private static (IndexedCrl? Delta, bool Rejected) FindDelta(IndexedCrl crl, List<IndexedCrl> ofIssuer)
    {
        var deltas = ofIssuer
            .Where(d => d.IsDelta && d.SameScope(crl)
                && (d.BaseNumber is null || crl.Number is null || d.BaseNumber <= crl.Number)
                && (d.Number is null || crl.Number is null || d.Number > crl.Number))
            .ToList();
        var ownObject = deltas.Where(d => DistinguishedName.AreEqual(d.ListDn, crl.ListDn)).ToList();
        var delta = Best(ownObject.Where(d => d.Verified)) ?? Best(deltas.Where(d => d.Verified));
        return (delta, delta is null && deltas.Count > 0);
    }

    /// <summary>The newest CRL: the highest CRL number, then the latest <c>thisUpdate</c>.</summary>
    private static IndexedCrl? Best(IEnumerable<IndexedCrl> crls) =>
        crls.OrderByDescending(c => c.Number ?? BigInteger.MinusOne).ThenByDescending(c => c.ThisUpdate).FirstOrDefault();

    private bool IsStale(IndexedCrl crl) => crl.NextUpdate is { } next && BuiltAt > next;

    private static RevocationStatus Revoked(RevokedEntry entry, IndexedCrl crl) => new(RevocationState.Revoked)
    {
        Reason = entry.Reason,
        RevokedAt = entry.At,
        CrlThisUpdate = crl.ThisUpdate,
    };

    private static RevocationStatus Unknown(RevocationUnknownReason reason, DateTimeOffset? thisUpdate) =>
        new(RevocationState.Unknown) { UnknownReason = reason, CrlThisUpdate = thisUpdate };

    /// <summary>The DN of an LDAP CDP URL (<c>ldap:///CN=…?certificateRevocationList?base?…</c>, percent-encoding undone), else null.</summary>
    internal static string? LdapLocation(string url)
    {
        if (!url.StartsWith("ldap://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = url["ldap://".Length..];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return null;
        }

        var path = rest[(slash + 1)..];
        var query = path.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0)
        {
            path = path[..query];
        }

        string dn;
        try
        {
            dn = Uri.UnescapeDataString(path);
        }
        catch (UriFormatException)
        {
            return null;
        }

        return DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.ToString() : null;
    }

    /// <summary>A serial number as upper-case hex without leading zeros (the certificate's and the CRL entry's forms compare).</summary>
    internal static string Serial(string hex)
    {
        var trimmed = hex.Trim().TrimStart('0').ToUpperInvariant();
        return trimmed.Length == 0 ? "0" : trimmed;
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Key identifiers match when both are known and equal, or when one is unknown.</summary>
    private static bool SameKey(string? a, string? b) => a is null || b is null || string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The CA certificates of the snapshot (enterprise CAs, roots, AIA, NTAuth and the trust material), once each.</summary>
    private static List<CaKey> CaCertificates(PkiSnapshot snapshot)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var keys = new List<CaKey>();
        void Add(byte[] der, CertificateSummary? summary)
        {
            summary ??= CertificateSummary.Of(der);
            if (summary is not null && seen.Add(summary.Sha256))
            {
                keys.Add(new CaKey(summary.Subject, summary.SubjectKeyIdentifier, der));
            }
        }

        IEnumerable<PkiCertificate> stores = [
            .. snapshot.EnterpriseCas.SelectMany(c => c.Certificates),
            .. snapshot.RootCas.SelectMany(c => c.Certificates),
            .. snapshot.AiaObjects.SelectMany(c => c.Certificates),
            .. snapshot.NtAuth?.Certificates ?? [],
        ];
        foreach (var certificate in stores)
        {
            Add(certificate.Der, certificate.Summary);
        }

        foreach (var der in snapshot.TrustMaterial.Roots.Concat(snapshot.TrustMaterial.Intermediates))
        {
            Add(der, null);
        }

        return keys;
    }

    /// <summary>The CA whose key verifies the CRL's signature (its subject is the CRL's issuer, its key identifier the AKI), else null.</summary>
    private static CaKey? Verify(byte[] der, CrlSummary summary, List<CaKey> cas, Dictionary<CaKey, X509Certificate2> loaded)
    {
        foreach (var ca in cas.Where(c => SameName(c.Subject, summary.Issuer) && SameKey(c.KeyId, summary.AuthorityKeyIdentifier)))
        {
            if (!loaded.TryGetValue(ca, out var certificate))
            {
                try
                {
                    certificate = X509CertificateLoader.LoadCertificate(ca.Der);
                }
                catch (CryptographicException)
                {
                    continue;
                }

                loaded.Add(ca, certificate);
            }

            if (PkiDer.VerifySignature(der, certificate) == true)
            {
                return ca;
            }
        }

        return null;
    }

    /// <summary>A CA certificate of the snapshot: its subject, Subject Key Identifier and DER.</summary>
    private sealed class CaKey(string subject, string? keyId, byte[] der)
    {
        public string Subject { get; } = subject;

        public string? KeyId { get; } = keyId;

        public byte[] Der { get; } = der;
    }

    /// <summary>One revoked entry of a CRL: when and why.</summary>
    private readonly struct RevokedEntry(DateTimeOffset at, CaRevocationReason reason)
    {
        public DateTimeOffset At { get; } = at;

        public CaRevocationReason Reason { get; } = reason;
    }

    /// <summary>
    /// One parsed CRL of <c>CN=CDP</c>: its header (from <see cref="CrlSummary"/>), its scope (IssuingDistributionPoint), its
    /// entries by serial and the CA that signed it (null: not verified). In memory only, never printed.
    /// </summary>
    private sealed class IndexedCrl
    {
        private IndexedCrl(string listDn, CrlSummary summary)
        {
            ListDn = listDn;
            Issuer = summary.Issuer;
            AuthorityKeyIdentifier = summary.AuthorityKeyIdentifier;
            Number = summary.CrlNumber;
            IsDelta = summary.IsDelta;
            BaseNumber = summary.BaseCrlNumber;
            ThisUpdate = summary.ThisUpdate;
            NextUpdate = summary.NextUpdate;
            FreshestCrl = summary.FreshestCrl;
        }

        public string ListDn { get; }

        public string Issuer { get; }

        private string? AuthorityKeyIdentifier { get; }

        /// <summary>The key that signed it: the AKI, else the verifying CA's SKI.</summary>
        public string? KeyId => AuthorityKeyIdentifier ?? Signer?.KeyId;

        public BigInteger? Number { get; }

        public bool IsDelta { get; }

        public BigInteger? BaseNumber { get; }

        public DateTimeOffset ThisUpdate { get; }

        public DateTimeOffset? NextUpdate { get; }

        public IReadOnlyList<string> FreshestCrl { get; }

        public CaKey? Signer { get; set; }

        public bool Verified => Signer is not null;

        /// <summary>The URLs of the IssuingDistributionPoint's full name (empty: no IDP, or one without a name).</summary>
        public HashSet<string> IdpUrls { get; } = new(StringComparer.OrdinalIgnoreCase);

        private bool HasIdp { get; set; }

        private bool OnlyUserCertificates { get; set; }

        private bool OnlyCaCertificates { get; set; }

        /// <summary>An IDP this index does not model (a relative name, some reasons only, an indirect CRL, attribute certificates).</summary>
        private bool Unsupported { get; set; }

        public Dictionary<string, RevokedEntry> Entries { get; } = new(StringComparer.Ordinal);

        /// <summary>The CRL covers the kind of <paramref name="certificate"/> (user or CA, IDP flags) and its IDP is one this index reads.</summary>
        public bool Covers(CertificateSummary certificate) =>
            !Unsupported && !(OnlyUserCertificates && certificate.IsCa) && !(OnlyCaCertificates && !certificate.IsCa);

        /// <summary>The same scope: both without IDP, or IDPs with the same names and flags.</summary>
        public bool SameScope(IndexedCrl other) =>
            HasIdp == other.HasIdp && OnlyUserCertificates == other.OnlyUserCertificates && OnlyCaCertificates == other.OnlyCaCertificates
            && IdpUrls.SetEquals(other.IdpUrls);

        /// <summary>The entries and the scope of a CRL whose header <paramref name="summary"/> parsed; null when its body does not.</summary>
        public static IndexedCrl? Parse(byte[] der, CrlSummary summary, string listDn)
        {
            foreach (var rules in new[] { AsnEncodingRules.DER, AsnEncodingRules.BER })
            {
                try
                {
                    var crl = new IndexedCrl(listDn, summary);
                    crl.ReadBody(der, rules);
                    return crl;
                }
                catch (AsnContentException)
                {
                    // Try the next encoding rules.
                }
                catch (CryptographicException)
                {
                    // The same.
                }
            }

            return null;
        }

        private void ReadBody(byte[] der, AsnEncodingRules rules)
        {
            var tbs = new AsnReader(der, rules).ReadSequence().ReadSequence();
            if (tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
            {
                _ = tbs.ReadIntegerBytes();
            }

            _ = tbs.ReadSequence();
            _ = tbs.ReadEncodedValue();
            _ = ReadTime(tbs);
            if (tbs.HasData && IsTime(tbs.PeekTag()))
            {
                _ = ReadTime(tbs);
            }

            if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
            {
                var entries = tbs.ReadSequence();
                while (entries.HasData)
                {
                    ReadEntry(entries.ReadSequence(), rules);
                }
            }

            var extensionsTag = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
            if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(extensionsTag))
            {
                var extensions = tbs.ReadSequence(extensionsTag).ReadSequence();
                while (extensions.HasData)
                {
                    var extension = extensions.ReadSequence();
                    var oid = extension.ReadObjectIdentifier();
                    if (extension.HasData && extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean))
                    {
                        _ = extension.ReadBoolean();
                    }

                    var value = extension.ReadOctetString();
                    if (oid == IssuingDistributionPointOid)
                    {
                        ReadIssuingDistributionPoint(value, rules);
                    }
                }
            }
        }

        /// <summary><c>SEQUENCE { userCertificate INTEGER, revocationDate Time, crlEntryExtensions Extensions OPTIONAL }</c>.</summary>
        private void ReadEntry(AsnReader entry, AsnEncodingRules rules)
        {
            var serial = Serial(Convert.ToHexString(entry.ReadIntegerBytes().Span));
            var at = ReadTime(entry);
            var reason = CaRevocationReason.Unspecified;
            if (entry.HasData && entry.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
            {
                var extensions = entry.ReadSequence();
                while (extensions.HasData)
                {
                    var extension = extensions.ReadSequence();
                    var oid = extension.ReadObjectIdentifier();
                    if (extension.HasData && extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean))
                    {
                        _ = extension.ReadBoolean();
                    }

                    var value = extension.ReadOctetString();
                    if (oid == ReasonCodeOid)
                    {
                        var code = new BigInteger(new AsnReader(value, rules).ReadEnumeratedBytes().Span, isUnsigned: false, isBigEndian: true);
                        reason = code >= 0 && code <= 10 && Enum.IsDefined((CaRevocationReason)(int)code) ? (CaRevocationReason)(int)code : CaRevocationReason.Unspecified;
                    }
                }
            }

            // A serial listed twice keeps its first entry.
            Entries.TryAdd(serial, new RevokedEntry(at, reason));
        }

        /// <summary>
        /// <c>IssuingDistributionPoint ::= SEQUENCE { distributionPoint [0] DistributionPointName OPTIONAL, onlyContainsUserCerts [1]
        /// BOOLEAN, onlyContainsCACerts [2] BOOLEAN, onlySomeReasons [3] ReasonFlags OPTIONAL, indirectCRL [4] BOOLEAN,
        /// onlyContainsAttributeCerts [5] BOOLEAN }</c> (RFC 5280 5.2.5).
        /// </summary>
        private void ReadIssuingDistributionPoint(byte[] value, AsnEncodingRules rules)
        {
            HasIdp = true;
            var idp = new AsnReader(value, rules).ReadSequence();
            var distributionPoint = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
            while (idp.HasData)
            {
                var tag = idp.PeekTag();
                if (tag.HasSameClassAndValue(distributionPoint))
                {
                    var name = idp.ReadSequence(distributionPoint);
                    if (name.HasData && name.PeekTag().HasSameClassAndValue(distributionPoint))
                    {
                        var names = new GeneralNameLists();
                        PkiDer.ReadGeneralNames(name.ReadSequence(distributionPoint), names);
                        IdpUrls.UnionWith(names.Uri);
                    }
                    else
                    {
                        Unsupported = true;
                    }

                    continue;
                }

                if (tag.TagClass != TagClass.ContextSpecific)
                {
                    _ = idp.ReadEncodedValue();
                    continue;
                }

                switch (tag.TagValue)
                {
                    case 1:
                        OnlyUserCertificates = idp.ReadBoolean(tag);
                        break;
                    case 2:
                        OnlyCaCertificates = idp.ReadBoolean(tag);
                        break;
                    case 4 or 5:
                        Unsupported |= idp.ReadBoolean(tag);
                        break;
                    default:
                        // onlySomeReasons [3]: a CRL of some reasons only is not complete for its scope.
                        Unsupported = true;
                        _ = idp.ReadEncodedValue();
                        break;
                }
            }
        }

        private static bool IsTime(Asn1Tag tag) => tag.HasSameClassAndValue(Asn1Tag.UtcTime) || tag.HasSameClassAndValue(Asn1Tag.GeneralizedTime);

        private static DateTimeOffset ReadTime(AsnReader reader)
        {
            var tag = reader.PeekTag();
            var time = tag.HasSameClassAndValue(Asn1Tag.UtcTime) ? reader.ReadUtcTime()
                : tag.HasSameClassAndValue(Asn1Tag.GeneralizedTime) ? reader.ReadGeneralizedTime()
                : throw new AsnContentException("Not a time.");
            return time.ToUniversalTime();
        }
    }
}
