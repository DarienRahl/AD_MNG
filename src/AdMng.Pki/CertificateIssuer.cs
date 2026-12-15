using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="ICertificateIssuer"/> (docs/dev/p-certificate-services.md 3.3): <c>RSA.Create(size)</c> in memory, its PKCS#8 into
/// a <see cref="SensitiveBuffer"/>; the PKCS#10 (<see cref="EoboRequestBuilder"/>); the CMS (<see cref="EoboCmsWrapper"/>) signed
/// with the agent certificate from <see cref="IEnrollmentAgentStore"/>; the MS-WCCE submit with <c>CertificateTemplate:&lt;cn&gt;</c>;
/// then the files through <see cref="IKeyFileWriter"/> (ownership re-checked right before). Key generation and PKCS#12 work
/// run on <c>Task.Run</c> (rule 6). Nothing touches a Windows key store; every key buffer is zeroed once sealed.
/// </summary>
public sealed class CertificateIssuer(IEnrollmentAgentStore agents, IKeyFileWriter writer, TimeProvider time) : ICertificateIssuer
{
    private readonly IEnrollmentAgentStore _agents = agents ?? throw new ArgumentNullException(nameof(agents));
    private readonly IKeyFileWriter _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));

    /// <inheritdoc />
    public Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession ca, KeyFileIssuance issuance, KeyFilePassword? typedPassword, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"P2a A: CertificateIssuer.IssueAsync (3.3) – {_agents.GetType().Name}, {_writer.GetType().Name}, {_time.GetType().Name}.");

    /// <inheritdoc />
    public Task<IssuanceOutcome> RetrieveAsync(ICertificateAuthoritySession ca, PendingIssuance pending, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: CertificateIssuer.RetrieveAsync (3.3).");

    /// <inheritdoc />
    public Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: CertificateIssuer.WriteAgainAsync (3.3).");
}
