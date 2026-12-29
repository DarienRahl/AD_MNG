using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// What the issuance tests share (docs/dev/p-certificate-services.md 3.3): the sample template and run time, an issuance
/// specification per person, the paths of a person's key files, a session decorator that records what was submitted and can
/// hold back an issued certificate, and a synchronous progress log.
/// </summary>
internal static class IssuanceTestKit
{
    /// <summary>The sample CA (the issuing CA of <see cref="PkiSamples"/>).</summary>
    public static CaTarget Ca => KeyFileSamples.IssuingCa;

    /// <summary>The signing template (with the RA requirement; the fake CA issues it).</summary>
    public static EoboTemplateRef Template { get; } = new("Podpis-dokumentów", "1.3.6.1.4.1.311.21.8.1.2", 100, 3);

    /// <summary>The operator's local time of the run (the <c>.bak_20261013_140509</c> names).</summary>
    public static DateTimeOffset RunTime { get; } = new(2026, 10, 13, 14, 5, 9, TimeSpan.FromHours(2));

    /// <summary>The issuance of <paramref name="person"/> into <see cref="KeyFileSamples.Root"/> with the sample agent.</summary>
    public static KeyFileIssuance Issuance(KeyFilePerson person) => new(
        person,
        Ca,
        Template,
        KeyFileSamples.AgentCandidate.Agent,
        KeyFileSamples.Root,
        KeyFileNames.Layout(person))
    {
        Chain = KeyFileSamples.SigningChain,
        FriendlyName = "EOBO - " + person.DisplayName,
        RunTime = RunTime,
    };

    public static string Folder(KeyFilePerson person, string? root = null) => Path.Combine(root ?? KeyFileSamples.Root, person.SamAccountName);

    public static string Pfx(KeyFilePerson person, string? root = null) => Path.Combine(Folder(person, root), KeyFileNames.Layout(person).PfxFileName);

    public static string Sig(KeyFilePerson person, string? root = null) => Path.Combine(Folder(person, root), KeyFileNames.Layout(person).SigFileName);

    /// <summary>The <c>.bak</c> name of a file of the run (<paramref name="extension"/> with its dot).</summary>
    public static string Backup(KeyFilePerson person, string extension) =>
        Path.Combine(Folder(person), KeyFileNames.Layout(person).BaseName + ".bak_20261013_140509" + extension);

    /// <summary>A <c>.sig</c> of an earlier certificate of <paramref name="person"/> (the clear PEM proves the folder's owner).</summary>
    public static (byte[] Sig, byte[] CertificateDer) EarlierSig(KeyFilePerson person, long serial)
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(person, serial);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            return (SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false), certificate);
        }
    }
}

/// <summary>
/// An <see cref="ICertificateAuthoritySession"/> around another one: records the submitted requests, can answer an issued
/// submit without its certificate (as <c>CR_DISP_ISSUED_OUT_OF_BAND</c> does) and fail the next retrieve.
/// </summary>
internal sealed class RecordingCaSession(ICertificateAuthoritySession inner) : ICertificateAuthoritySession
{
    private readonly List<CaSubmitRequest> _submitted = [];

    public IReadOnlyList<CaSubmitRequest> Submitted => _submitted;

    /// <summary>An issued submit is answered without its certificate.</summary>
    public bool WithholdCertificate { get; set; }

    /// <summary>The next retrieve fails with this kind.</summary>
    public CaErrorKind? FailNextRetrieve { get; set; }

    public CaTarget Target => inner.Target;

    public Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken) => inner.GetMyRolesAsync(cancellationToken);

    public async Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken)
    {
        _submitted.Add(request);
        var result = await inner.SubmitAsync(request, cancellationToken);
        return WithholdCertificate && result.IsIssued ? result with { Disposition = CaSubmitDisposition.IssuedOutOfBand, CertificateDer = null } : result;
    }

    public Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken)
    {
        if (FailNextRetrieve is { } kind)
        {
            FailNextRetrieve = null;
            throw new CertificateAuthorityException(kind);
        }

        return inner.RetrieveAsync(requestId, cancellationToken);
    }

    public IAsyncEnumerable<IReadOnlyList<CaRow>> ReadViewAsync(CaViewQuery query, CancellationToken cancellationToken) => inner.ReadViewAsync(query, cancellationToken);

    public Task<CaAgentRestrictions> GetEnrollmentAgentRestrictionsAsync(CancellationToken cancellationToken) => inner.GetEnrollmentAgentRestrictionsAsync(cancellationToken);

    public Task<CaSubmitResult> ApproveAsync(int requestId, CancellationToken cancellationToken) => inner.ApproveAsync(requestId, cancellationToken);

    public Task DenyAsync(int requestId, CancellationToken cancellationToken) => inner.DenyAsync(requestId, cancellationToken);

    public Task RevokeAsync(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt, CancellationToken cancellationToken) =>
        inner.RevokeAsync(serialNumber, reason, effectiveAt, cancellationToken);

    public Task UnrevokeAsync(string serialNumber, CancellationToken cancellationToken) => inner.UnrevokeAsync(serialNumber, cancellationToken);

    public Task PublishCrlAsync(CaCrlPublish kind, CancellationToken cancellationToken) => inner.PublishCrlAsync(kind, cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    public override string ToString() => nameof(RecordingCaSession);
}

/// <summary>A client whose sessions are <see cref="RecordingCaSession"/>s around the sessions of another client, each set up by <paramref name="configure"/>.</summary>
internal sealed class RecordingCaClient(ICertificateAuthorityClient inner, Action<RecordingCaSession> configure) : ICertificateAuthorityClient
{
    public CaClientAvailability GetAvailability(IDirectorySession session) => inner.GetAvailability(session);

    public async Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken)
    {
        var recording = new RecordingCaSession(await inner.ConnectAsync(target, session, cancellationToken));
        configure(recording);
        return recording;
    }

    public override string ToString() => nameof(RecordingCaClient);
}

/// <summary>A progress that records the stages synchronously, in order.</summary>
internal sealed class StageLog : IProgress<IssuanceStage>
{
    private readonly Lock _gate = new();
    private readonly List<IssuanceStage> _stages = [];

    public IReadOnlyList<IssuanceStage> Stages
    {
        get
        {
            lock (_gate)
            {
                return [.. _stages];
            }
        }
    }

    public void Report(IssuanceStage value)
    {
        lock (_gate)
        {
            _stages.Add(value);
        }
    }

    public override string ToString() => nameof(StageLog);
}
