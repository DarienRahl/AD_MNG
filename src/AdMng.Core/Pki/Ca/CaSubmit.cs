using System.Globalization;

namespace AdMng.Core.Pki.Ca;

/// <summary>
/// The format of a submitted request (<c>CR_IN_*</c>). The client sends the DER as base64 text with <c>CR_IN_BASE64</c> added: late
/// binding passes a <c>BSTR</c> counted in UTF-16 characters, which cannot carry a DER of odd length as <c>CR_IN_BINARY</c>.
/// </summary>
public enum CaRequestFormat
{
    /// <summary><c>CR_IN_PKCS10</c>.</summary>
    Pkcs10 = 0x100,

    /// <summary><c>CR_IN_PKCS7</c> – the EOBO CMS of docs/dev/p-certificate-services.md 3.3.</summary>
    Pkcs7 = 0x300,

    /// <summary><c>CR_IN_CMC</c>.</summary>
    Cmc = 0x400,
}

/// <summary>One <c>name:value</c> line of the request attribute string (e.g. <c>CertificateTemplate:&lt;cn&gt;</c>).</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="Value">Its value.</param>
public sealed record CaRequestAttribute(string Name, string Value)
{
    /// <summary>No name or value.</summary>
    public override string ToString() => nameof(CaRequestAttribute);
}

/// <summary>
/// A request for MS-WCCE submission (3.3: the CMS as <c>CR_IN_PKCS7</c> with <c>CertificateTemplate:&lt;cn&gt;</c>; the client
/// sends it as <c>CR_IN_BASE64 | CR_IN_PKCS7</c>, see <see cref="CaRequestFormat"/>).
/// </summary>
/// <param name="Request">The DER of the PKCS#10, CMS or CMC.</param>
/// <param name="Format">Its format.</param>
public sealed record CaSubmitRequest(byte[] Request, CaRequestFormat Format)
{
    /// <summary>The attribute string's lines.</summary>
    public IReadOnlyList<CaRequestAttribute> Attributes { get; init; } = [];

    /// <summary>The format and sizes only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CaSubmitRequest)}({Format}, {Request.Length} B, {Attributes.Count} attributes)");
}

/// <summary>
/// What the CA answered a submission, retrieval or approval (MS-WCCE; <c>ICertRequest::GetLastStatus</c>,
/// <c>GetDispositionMessage</c>, <c>GetCertificate</c>). <see cref="ToString"/> prints the disposition and the presence of a
/// certificate only.
/// </summary>
/// <param name="Disposition">The disposition.</param>
/// <param name="RequestId">The request ID the CA gave (0 when the CA refused before recording it).</param>
public sealed record CaSubmitResult(CaSubmitDisposition Disposition, int RequestId)
{
    /// <summary>The HRESULT of the last status (0 for success; <c>0x80094009</c> for restricted enrollment agents).</summary>
    public int StatusCode { get; init; }

    /// <summary>The CA's disposition message as it gave it (may be localized by the CA), null when none.</summary>
    public string? DispositionMessage { get; init; }

    /// <summary>The issued certificate's DER, null unless issued.</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The certificate was issued (out of band: issued, but not returned with this answer).</summary>
    public bool IsIssued => Disposition is CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand;

    /// <summary>The request pends.</summary>
    public bool IsPending => Disposition == CaSubmitDisposition.UnderSubmission;

    /// <summary>The disposition and whether a certificate came back.</summary>
    public override string ToString() => $"{nameof(CaSubmitResult)}({Disposition}, certificate {CertificateDer is not null})";
}
