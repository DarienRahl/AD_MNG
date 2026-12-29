using System.Globalization;

namespace AdMng.Core.Pki.Requests;

/// <summary>The key algorithm of a request's public key.</summary>
public enum RequestKeyAlgorithm
{
    Rsa,

    Ecdsa,

    /// <summary>Anything else (DSA, RSASSA-PSS keys, unknown curves): refused.</summary>
    Other,
}

/// <summary>
/// The template a request names inside itself (the template information extension, the version 1 template name extension or a
/// <c>CertificateTemplate</c> name-value attribute). <see cref="ToString"/> prints counts only.
/// </summary>
/// <param name="Oids">The template OIDs.</param>
/// <param name="Names">The template <c>cn</c> values.</param>
public sealed record RequestedTemplate(IReadOnlyList<string> Oids, IReadOnlyList<string> Names)
{
    /// <summary>The request names no template.</summary>
    public static RequestedTemplate None { get; } = new([], []);

    /// <summary>The request names a template.</summary>
    public bool IsNamed => Oids.Count > 0 || Names.Count > 0;

    /// <summary>Every name the request carries is <paramref name="template"/>'s (also true when it names none).</summary>
    public bool Matches(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return Oids.All(o => string.Equals(o, template.Oid, StringComparison.Ordinal))
            && Names.All(n => string.Equals(n, template.Cn, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Counts only (template names are directory data).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(RequestedTemplate)}({Oids.Count} OIDs, {Names.Count} names)");
}

/// <summary>
/// What a PKCS#10 request says (<see cref="CertificateRequestReader"/>; docs/dev/p2b-certificate-issuance.md 3). In memory
/// only; values of request attributes (a challenge password among them) are not kept. <see cref="ToString"/> prints kinds,
/// sizes and counts only.
/// </summary>
public sealed record CertificateRequestInfo
{
    /// <summary>The DER of the request, sent to the CA unchanged.</summary>
    public required byte[] Der { get; init; }

    /// <summary>The subject as .NET formats it (empty: none).</summary>
    public string Subject { get; init; } = string.Empty;

    /// <summary>Every common name of the subject.</summary>
    public IReadOnlyList<string> CommonNames { get; init; } = [];

    /// <summary>The subject alternative names.</summary>
    public IReadOnlyList<RequestName> Names { get; init; } = [];

    /// <summary>The key algorithm.</summary>
    public RequestKeyAlgorithm KeyAlgorithm { get; init; }

    /// <summary>The key size in bits (the curve size for ECDSA), 0 when it cannot be read.</summary>
    public int KeySize { get; init; }

    /// <summary>The request's signature verifies with its own public key.</summary>
    public bool SignatureValid { get; init; }

    /// <summary>The template named inside the request.</summary>
    public RequestedTemplate Template { get; init; } = RequestedTemplate.None;

    /// <summary>The purposes asked for (EKU and application policy OIDs).</summary>
    public IReadOnlyList<string> Purposes { get; init; } = [];

    /// <summary>The request carries the application policies extension (ESC15 on a version 1 template).</summary>
    public bool CarriesApplicationPolicies { get; init; }

    /// <summary>The OIDs of the other requested extensions.</summary>
    public IReadOnlyList<string> OtherExtensions { get; init; } = [];

    /// <summary>The request carries a challenge password (its value is never read).</summary>
    public bool HasChallengePassword { get; init; }

    /// <summary>The request asks for a CA certificate (basic constraints).</summary>
    public bool RequestsCaCertificate { get; init; }

    /// <summary>The request asks for the SID security extension <c>1.3.6.1.4.1.311.25.2</c>.</summary>
    public bool HasSidExtension { get; init; }

    /// <summary>
    /// The request's attributes carry names or purposes (<c>SAN</c>, <c>CertificateUsage</c> name-value pairs) that a CA may
    /// apply although no extension asks for them.
    /// </summary>
    public bool HasValuesInAttributes { get; init; }

    /// <summary>The common names and the DNS names, in this order.</summary>
    public IEnumerable<string> HostNames => CommonNames.Concat(Names.Where(n => n.Kind == RequestNameKind.Dns).Select(n => n.Value));

    /// <summary>Kinds, sizes and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CertificateRequestInfo)}({KeyAlgorithm} {KeySize}, {Names.Count} names, {Purposes.Count} purposes, signature {SignatureValid})");
}
