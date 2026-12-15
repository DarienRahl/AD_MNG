using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Tls;

namespace AdMng.Core.Pki.Issuance;

/// <summary>Where an enrollment-agent certificate is (docs/dev/p-certificate-services.md 3.3, <i>The agent certificate</i>).</summary>
public enum EnrollmentAgentLocation
{
    /// <summary><c>CurrentUser\My</c> (smart-card certificates appear here; Windows asks for the PIN when the key is used).</summary>
    CurrentUser,

    /// <summary><c>LocalMachine\My</c> (the key may need an elevated program – the row says so).</summary>
    LocalMachine,
}

/// <summary>The chain of an agent certificate built like P1 (the roots from the snapshot, no downloads).</summary>
public enum EnrollmentAgentChain
{
    /// <summary>Chains to a CA in AD.</summary>
    Trusted,

    /// <summary>Does not chain to a CA in AD.</summary>
    Untrusted,

    /// <summary>Not built (no snapshot yet).</summary>
    NotChecked,
}

/// <summary>Whether an agent certificate is valid at the time it was listed (<c>NotBefore</c> and <c>NotAfter</c>).</summary>
public enum EnrollmentAgentValidity
{
    /// <summary>Valid now.</summary>
    Valid,

    /// <summary>Its <c>NotBefore</c> lies ahead.</summary>
    NotYetValid,

    /// <summary>Its <c>NotAfter</c> has passed.</summary>
    Expired,
}

/// <summary>Which agent certificate signs the requests: its thumbprint and store. <see cref="ToString"/> prints the store only.</summary>
/// <param name="Thumbprint">The SHA-1 thumbprint, upper-case hex (the <c>EnrollmentAgentThumbprint</c> setting).</param>
/// <param name="Location">The store.</param>
public sealed record EnrollmentAgentRef(string Thumbprint, EnrollmentAgentLocation Location)
{
    /// <summary>The store only (never the thumbprint).</summary>
    public override string ToString() => $"{nameof(EnrollmentAgentRef)}({Location})";
}

/// <summary>
/// An enrollment-agent certificate of the operator's stores (3.3): EKU <i>Certificate Request Agent</i> and a private key, with
/// its validity, chain and revocation state – only a <see cref="EnrollmentAgentSelection.IsUsable"/> one may sign EOBO requests;
/// the picker shows the others with their state. <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="Agent">The reference (thumbprint and store).</param>
/// <param name="Certificate">The certificate's fields.</param>
public sealed record EnrollmentAgentCandidate(EnrollmentAgentRef Agent, CertificateSummary Certificate)
{
    /// <summary>The subject's <c>E=</c> value, null without one.</summary>
    public string? SubjectEmail { get; init; }

    /// <summary>The key is on a smart card or another hardware provider (Windows asks for a PIN).</summary>
    public bool IsHardwareKey { get; init; }

    /// <summary>A <c>LocalMachine</c> key the program cannot open without elevation.</summary>
    public bool NeedsElevation { get; init; }

    /// <summary>Valid, not yet valid or expired when it was listed (an expired agent certificate stays listed, so that the planner and the picker can say so).</summary>
    public EnrollmentAgentValidity Validity { get; init; } = EnrollmentAgentValidity.Valid;

    /// <summary>The chain to a CA in AD.</summary>
    public EnrollmentAgentChain Chain { get; init; } = EnrollmentAgentChain.NotChecked;

    /// <summary>The revocation state from the CRL index (3.6), null when not checked.</summary>
    public RevocationStatus? Revocation { get; init; }

    /// <summary>Flags only (never a subject, e-mail or thumbprint).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(EnrollmentAgentCandidate)}({Agent.Location}, {Validity}, chain {Chain}, hardware {IsHardwareKey}, elevation {NeedsElevation})");
}

/// <summary>
/// The operator's enrollment-agent certificates (3.3; implementation <c>EnrollmentAgentStore</c> in <c>AdMng.Pki</c> over
/// <c>X509Store</c>, read only – nothing is ever added to or removed from a store). Tests use <c>FakeEnrollmentAgentStore</c>.
/// </summary>
public interface IEnrollmentAgentStore
{
    /// <summary>
    /// The candidates of <c>CurrentUser\My</c> and <c>LocalMachine\My</c> that carry the <i>Certificate Request Agent</i> EKU and a
    /// private key, with their validity at <paramref name="now"/> (an expired or not yet valid one is listed with its
    /// <see cref="EnrollmentAgentCandidate.Validity"/>, never usable), the chain built against <paramref name="trust"/> (no
    /// downloads) and the revocation state from <paramref name="revocation"/> when given.
    /// </summary>
    Task<IReadOnlyList<EnrollmentAgentCandidate>> ListAsync(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The certificate with its private key (the signing of the CMS), or null when it is gone. The caller disposes it.</summary>
    X509Certificate2? Open(EnrollmentAgentRef agent);
}

/// <summary>The automatic choice of the agent certificate (3.3: the scripts' rule). Pure.</summary>
public static class EnrollmentAgentSelection
{
    /// <summary>
    /// The one candidate whose subject <c>E=</c> or SAN e-mail equals the window account's <c>mail</c> (else its UPN); the
    /// remembered thumbprint first when it is still a candidate; null when none or several match (the picker).
    /// </summary>
    /// <remarks>
    /// Only a usable candidate is chosen automatically: not one that is expired or not yet valid, not one whose chain does not
    /// lead to a CA in AD (<see cref="EnrollmentAgentChain.Untrusted"/>), not one the CRL index knows as revoked, and not a
    /// <c>LocalMachine</c> key that needs elevation – the picker shows those with their state. The remembered thumbprint wins
    /// when it is usable (the <c>CurrentUser</c> copy when both stores hold it). Otherwise <paramref name="operatorMail"/> is
    /// compared (trimmed, case insensitive) with the subject <c>E=</c> and the SAN e-mail addresses; when it matches none,
    /// <paramref name="operatorUpn"/> with those and the SAN UPNs. Exactly one certificate matching is the choice – the same
    /// certificate (one thumbprint) in both stores counts once, as its <c>CurrentUser</c> copy; several certificates open the
    /// picker (unlike the scripts, which fell back to the only agent certificate there was, a choice is never made by elimination).
    /// </remarks>
    public static EnrollmentAgentCandidate? Choose(IReadOnlyList<EnrollmentAgentCandidate> candidates, string? rememberedThumbprint, string? operatorMail, string? operatorUpn)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var usable = candidates.Where(IsUsable).ToList();
        if (!string.IsNullOrWhiteSpace(rememberedThumbprint))
        {
            var remembered = usable
                .Where(c => string.Equals(c.Agent.Thumbprint, rememberedThumbprint.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Agent.Location == EnrollmentAgentLocation.CurrentUser ? 0 : 1)
                .FirstOrDefault();
            if (remembered is not null)
            {
                return remembered;
            }
        }

        foreach (var (identity, withUpn) in new[] { (operatorMail, false), (operatorUpn, true) })
        {
            if (string.IsNullOrWhiteSpace(identity))
            {
                continue;
            }

            // One certificate in both stores is one match: its CurrentUser copy (no elevation, the smart card's store).
            var matches = usable.Where(c => Matches(c, identity.Trim(), withUpn))
                .GroupBy(c => c.Agent.Thumbprint, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(c => c.Agent.Location == EnrollmentAgentLocation.CurrentUser ? 0 : 1).First())
                .ToList();
            if (matches.Count > 0)
            {
                return matches.Count == 1 ? matches[0] : null;
            }
        }

        return null;
    }

    /// <summary>Valid now, chains to AD (or not checked yet), is not known to be revoked and opens without elevation.</summary>
    public static bool IsUsable(EnrollmentAgentCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate.Validity == EnrollmentAgentValidity.Valid
            && candidate.Chain != EnrollmentAgentChain.Untrusted
            && candidate.Revocation?.State != RevocationState.Revoked
            && !candidate.NeedsElevation;
    }

    private static bool Matches(EnrollmentAgentCandidate candidate, string identity, bool withUpn) =>
        Same(candidate.SubjectEmail, identity)
        || candidate.Certificate.SanEmail.Any(e => Same(e, identity))
        || (withUpn && candidate.Certificate.SanUpn.Any(u => Same(u, identity)));

    private static bool Same(string? value, string identity) =>
        value is not null && string.Equals(value.Trim(), identity, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Whether a certificate of the operator's stores may sign EOBO requests (3.3, <i>The agent certificate</i>) – the pure part of
/// <c>EnrollmentAgentStore</c>, which enumerates the stores and adds what only the platform knows (a hardware key, elevation).
/// </summary>
public static class EnrollmentAgentCandidates
{
    /// <summary>
    /// The candidate of <paramref name="certificate"/>, or null when it is none: no private key, or no <i>Certificate Request
    /// Agent</i> in its EKU or application policies (a certificate without an EKU extension does not count). Its
    /// <see cref="EnrollmentAgentCandidate.Validity"/> at <paramref name="now"/> (<c>NotBefore</c> and <c>NotAfter</c>) is a state,
    /// not a filter: an expired agent certificate stays a candidate that is never usable, so that the planner reports it as
    /// expired rather than gone. The chain is built like P1 – the roots of
    /// <paramref name="trust"/> as the only trust anchors, its intermediates as the extra store, no downloads, no revocation
    /// check – and is <see cref="EnrollmentAgentChain.NotChecked"/> without roots (no snapshot yet); the revocation state comes
    /// from <paramref name="revocation"/> when given. Reads the certificate only – its key is never opened or exported.
    /// </summary>
    public static EnrollmentAgentCandidate? Evaluate(X509Certificate2 certificate, EnrollmentAgentLocation location, PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(trust);
        if (!certificate.HasPrivateKey || CertificateSummary.Of(certificate.RawDataMemory.Span) is not { } summary)
        {
            return null;
        }

        if (!summary.Ekus.Contains(PkiFlags.CertificateRequestAgent, StringComparer.Ordinal)
            && !summary.ApplicationPolicies.Contains(PkiFlags.CertificateRequestAgent, StringComparer.Ordinal))
        {
            return null;
        }

        var validity = now < summary.NotBefore ? EnrollmentAgentValidity.NotYetValid
            : now > summary.NotAfter ? EnrollmentAgentValidity.Expired
            : EnrollmentAgentValidity.Valid;
        var chain = trust.Roots.Count == 0
            ? EnrollmentAgentChain.NotChecked
            : CertificateChecks.BuildChain(certificate, [], trust, now).ChainsToRoot ? EnrollmentAgentChain.Trusted : EnrollmentAgentChain.Untrusted;
        return new EnrollmentAgentCandidate(new EnrollmentAgentRef(summary.Thumbprint, location), summary)
        {
            SubjectEmail = SubjectEmail(certificate),
            Validity = validity,
            Chain = chain,
            Revocation = revocation?.Check(certificate.RawDataMemory.Span),
        };
    }

    /// <summary>The subject's first <c>E=</c> value (a single-valued RDN), null without one.</summary>
    public static string? SubjectEmail(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        try
        {
            return certificate.SubjectName.EnumerateRelativeDistinguishedNames()
                .Where(r => !r.HasMultipleElements && r.GetSingleElementType().Value == EoboRequestBuilder.EmailAddressOid)
                .Select(r => r.GetSingleElementValue())
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
