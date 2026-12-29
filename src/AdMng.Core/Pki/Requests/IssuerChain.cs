using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.Tls;

namespace AdMng.Core.Pki.Requests;

/// <summary>The issuers of a certificate found among given CA certificates. <see cref="ToString"/> prints counts only.</summary>
/// <param name="Certificates">The issuers, the nearest first (without the certificate itself).</param>
/// <param name="IsComplete">The chain reaches a self-signed certificate.</param>
public sealed record IssuerChainResult(IReadOnlyList<byte[]> Certificates, bool IsComplete)
{
    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(IssuerChainResult)}({Certificates.Count} issuers, complete {IsComplete})");
}

/// <summary>
/// The chain of a certificate from the CA certificates AD publishes (docs/dev/p2b-certificate-issuance.md 7): an issuer is a
/// certificate whose subject is the issuer name (as encoded), whose key identifier matches when both have one, and whose key
/// verifies the signature. Nothing is downloaded, no certificate store is read.
/// </summary>
public static class IssuerChain
{
    private const int MaximumLength = 10;

    /// <summary>The issuers of <paramref name="certificateDer"/> among <paramref name="candidates"/>.</summary>
    public static IssuerChainResult Build(byte[] certificateDer, IReadOnlyList<byte[]> candidates)
    {
        ArgumentNullException.ThrowIfNull(certificateDer);
        ArgumentNullException.ThrowIfNull(candidates);
        var chain = new List<byte[]>();
        var seen = new List<byte[]> { certificateDer };
        var current = certificateDer;
        while (chain.Count < MaximumLength)
        {
            using var certificate = CertificateChecks.TryLoad(current);
            if (certificate is null)
            {
                return new IssuerChainResult(chain, false);
            }

            if (certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData)
                && PkiDer.VerifySignature(certificate.RawDataMemory, certificate) is not false)
            {
                return new IssuerChainResult(chain, true);
            }

            var issuer = IssuerOf(certificate, candidates.Where(c => !seen.Any(s => s.AsSpan().SequenceEqual(c))));
            if (issuer is null)
            {
                return new IssuerChainResult(chain, false);
            }

            chain.Add(issuer);
            seen.Add(issuer);
            current = issuer;
        }

        return new IssuerChainResult(chain, false);
    }

    /// <summary>The first candidate that verifies the signature; without one, the first that could not be checked.</summary>
    private static byte[]? IssuerOf(X509Certificate2 certificate, IEnumerable<byte[]> candidates)
    {
        var authorityKey = CertificateSummary.Of(certificate.RawData)?.AuthorityKeyIdentifier;
        var issuerName = certificate.IssuerName.RawData;
        byte[]? unchecked_ = null;
        foreach (var der in candidates)
        {
            using var candidate = CertificateChecks.TryLoad(der);
            if (candidate is null || !candidate.SubjectName.RawData.AsSpan().SequenceEqual(issuerName))
            {
                continue;
            }

            if (authorityKey is not null
                && CertificateSummary.Of(der)?.SubjectKeyIdentifier is { } subjectKey
                && !string.Equals(subjectKey, authorityKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            switch (PkiDer.VerifySignature(certificate.RawDataMemory, candidate))
            {
                case true:
                    return der;
                case null:
                    unchecked_ ??= der;
                    break;
            }
        }

        return unchecked_;
    }
}
