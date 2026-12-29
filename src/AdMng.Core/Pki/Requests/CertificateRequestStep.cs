using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Requests;

/// <summary>
/// The data of one <see cref="Batch.ChangeAction.SubmitCertificateRequest"/> step (docs/dev/p2b-certificate-issuance.md 6):
/// the request of a file (sent unchanged), or the subject and names of a server certificate and where its <c>.pfx</c> goes. A
/// typed <c>.pfx</c> password is not here (it is <c>PlannedChange.Password</c>) and the key is made at execution. Carried by
/// <c>CertificateAuthorityChange.Request</c>; in memory only. <see cref="ToString"/> prints kinds and counts.
/// </summary>
public sealed record CertificateRequestStep
{
    /// <summary>File or server kind.</summary>
    public required CertificateRequestKind Kind { get; init; }

    /// <summary>The CA (the same as <c>CertificateAuthorityChange.Ca</c>).</summary>
    public required CaTarget Ca { get; init; }

    /// <summary>The template's <c>cn</c> – the only request attribute of the submit.</summary>
    public required string TemplateCn { get; init; }

    /// <summary>File kind: the PKCS#10 DER.</summary>
    public byte[]? Pkcs10 { get; init; }

    /// <summary>Server kind: the typed subject.</summary>
    public ServerSubject Subject { get; init; } = ServerSubject.Empty;

    /// <summary>Server kind: the normalized names.</summary>
    public IReadOnlyList<ServerName> Names { get; init; } = [];

    /// <summary>Server kind: the RSA key size (<c>EoboRequestBuilder.KeySize</c> of the template).</summary>
    public int KeySize { get; init; } = EoboRequestBuilder.MinimumKeySize;

    /// <summary>Server kind: the file the operator chose.</summary>
    public string? PfxPath { get; init; }

    /// <summary>Server kind: the <c>.pfx</c> encryption.</summary>
    public KeyFilePfxEncryption PfxEncryption { get; init; } = KeyFilePfxEncryption.Aes256Sha256;

    /// <summary>Server kind: the <c>friendlyName</c> of the <c>.pfx</c> (the common name).</summary>
    public string? FriendlyName { get; init; }

    /// <summary>
    /// Server kind: the CA certificates of the snapshot (roots and intermediates, DER) the chain of the issued certificate is
    /// built from (<see cref="IssuerChain"/>).
    /// </summary>
    public IReadOnlyList<byte[]> IssuerCandidates { get; init; } = [];

    /// <summary>The operator's local time of the run (the <c>.bak_&lt;time&gt;</c> name of an earlier file).</summary>
    public DateTimeOffset RunTime { get; init; }

    /// <summary>The attribute string of the submit: <c>CertificateTemplate:&lt;cn&gt;</c>.</summary>
    public IReadOnlyList<CaRequestAttribute> SubmitAttributes =>
        [new CaRequestAttribute(EoboRequestBuilder.CertificateTemplateAttribute, TemplateCn)];

    /// <summary>Kinds and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CertificateRequestStep)}({Kind}, request {Pkcs10?.Length ?? 0} B, {Names.Count} names, pfx {PfxPath is not null})");
}
