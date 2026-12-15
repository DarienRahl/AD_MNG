using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IEnrollmentAgentStore"/> over <c>X509Store</c> (docs/dev/p-certificate-services.md 3.3, <i>The agent
/// certificate</i>): <c>CurrentUser\My</c> and <c>LocalMachine\My</c> opened read-only (nothing is ever added or removed); EKU
/// <i>Certificate Request Agent</i>, a private key, valid now, the chain built like P1 (<c>CustomRootTrust</c> with the
/// snapshot's roots, <c>DisableCertificateDownloads</c>, no revocation download), the revocation state from the CRL index.
/// </summary>
public sealed class EnrollmentAgentStore : IEnrollmentAgentStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<EnrollmentAgentCandidate>> ListAsync(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: EnrollmentAgentStore.ListAsync (3.3).");

    /// <inheritdoc />
    public X509Certificate2? Open(EnrollmentAgentRef agent) =>
        throw new NotImplementedException("P2a A: EnrollmentAgentStore.Open (3.3).");
}
