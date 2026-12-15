using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;

namespace AdMng.Testing.Pki;

/// <summary>
/// An in-memory <see cref="IEnrollmentAgentStore"/> (docs/dev/p-certificate-services.md 3.3): the candidates a test adds with
/// their certificates (default: <see cref="KeyFileSamples.AgentCertificate"/>). <see cref="Open"/> returns a copy with the key
/// (the caller disposes it) – without one when the added certificate has none. Never touches a real store.
/// </summary>
public sealed class FakeEnrollmentAgentStore : IEnrollmentAgentStore
{
    private readonly Lock _gate = new();
    private readonly List<(EnrollmentAgentCandidate Candidate, X509Certificate2 Certificate)> _agents = [];

    /// <param name="withSampleAgent">Start with <see cref="KeyFileSamples.AgentCandidate"/>.</param>
    public FakeEnrollmentAgentStore(bool withSampleAgent = true)
    {
        if (withSampleAgent)
        {
            Add(KeyFileSamples.AgentCandidate, KeyFileSamples.AgentCertificate);
        }
    }

    /// <summary>How many times <see cref="Open"/> was called.</summary>
    public int OpenCount { get; private set; }

    /// <summary>Adds a candidate and its certificate (with its private key).</summary>
    public void Add(EnrollmentAgentCandidate candidate, X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(certificate);
        lock (_gate)
        {
            _agents.Add((candidate, certificate));
        }
    }

    public Task<IReadOnlyList<EnrollmentAgentCandidate>> ListAsync(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<EnrollmentAgentCandidate>>([.. _agents.Select(a => a.Candidate)]);
        }
    }

    public X509Certificate2? Open(EnrollmentAgentRef agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        lock (_gate)
        {
            OpenCount++;
            var match = _agents.FirstOrDefault(a => string.Equals(a.Candidate.Agent.Thumbprint, agent.Thumbprint, StringComparison.OrdinalIgnoreCase)
                && a.Candidate.Agent.Location == agent.Location);
            if (match.Certificate is not { } certificate)
            {
                return null;
            }

            if (!certificate.HasPrivateKey)
            {
                // A certificate whose key is gone (a smart card removed): the copy has none either.
                return X509CertificateLoader.LoadCertificate(certificate.RawData);
            }

            using var key = certificate.GetRSAPrivateKey() ?? throw new InvalidOperationException("The sample agent certificate has no RSA key.");
            using var copy = X509CertificateLoader.LoadCertificate(certificate.RawData);
            return copy.CopyWithPrivateKey(key);
        }
    }

    public override string ToString() => nameof(FakeEnrollmentAgentStore);
}
