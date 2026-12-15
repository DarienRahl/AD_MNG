using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>
/// The template a request names (the template information extension <c>1.3.6.1.4.1.311.21.7</c> and the attribute
/// <c>CertificateTemplate:&lt;cn&gt;</c>). <see cref="ToString"/> prints the versions only.
/// </summary>
/// <param name="Cn">The template's <c>cn</c>.</param>
/// <param name="Oid">The template's <c>msPKI-Cert-Template-OID</c>.</param>
/// <param name="MajorVersion">The template's <c>revision</c>.</param>
/// <param name="MinorVersion">The template's <c>msPKI-Template-Minor-Revision</c>.</param>
public sealed record EoboTemplateRef(string Cn, string Oid, int MajorVersion, int MinorVersion)
{
    /// <summary>The reference of a template of the snapshot (null without an OID: a schema-1 template, never selectable).</summary>
    public static EoboTemplateRef? Of(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Oid is { Length: > 0 } oid ? new EoboTemplateRef(template.Cn, oid, template.Revision, template.MinorRevision) : null;
    }

    /// <summary>The versions only (never the name or OID).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(EoboTemplateRef)}(v{MajorVersion}.{MinorVersion})");
}

/// <summary>
/// The PKCS#10 of an issuance on behalf of another person (docs/dev/p-certificate-services.md 3.3, <i>The request</i>; in-box
/// <see cref="CertificateRequest"/>, SHA-256, PKCS#1 v1.5): the subject through <see cref="X500DistinguishedNameBuilder"/> –
/// <c>CN</c> = <c>displayName</c> (else the <c>sAMAccountName</c>), <c>E</c> = <c>mail</c> when set; the SAN with the UPN
/// (other name <see cref="UpnOtherNameOid"/>) and the e-mail (rfc822); the template information extension; key usage
/// <i>digitalSignature</i> + <i>nonRepudiation</i>. The CMS wrapper with <c>RequesterName</c> is <c>EoboCmsWrapper</c> in
/// <c>AdMng.Pki</c> (it needs <c>System.Security.Cryptography.Pkcs</c>, which Core must not reference).
/// </summary>
public static class EoboRequestBuilder
{
    /// <summary>The smallest RSA key the program generates (the template's <c>msPKI-Minimal-Key-Size</c> may ask for more).</summary>
    public const int MinimumKeySize = 2048;

    /// <summary>The UPN other name of the SAN (<c>szOID_NT_PRINCIPAL_NAME</c>).</summary>
    public const string UpnOtherNameOid = "1.3.6.1.4.1.311.20.2.3";

    /// <summary>The template information extension (<c>szOID_CERTIFICATE_TEMPLATE</c>): template OID, major and minor version.</summary>
    public const string TemplateInformationOid = "1.3.6.1.4.1.311.21.7";

    /// <summary><c>szOID_ENROLLMENT_NAME_VALUE_PAIR</c>: the signed attribute that carries <c>RequesterName</c> (MS-WCCE).</summary>
    public const string EnrollmentNameValuePairOid = "1.3.6.1.4.1.311.13.2.1";

    /// <summary>The name of the name-value pair that names the person (<c>NETBIOS\sAMAccountName</c>).</summary>
    public const string RequesterNameAttribute = "RequesterName";

    /// <summary>The attribute string's template entry: <c>CertificateTemplate:&lt;cn&gt;</c>.</summary>
    public const string CertificateTemplateAttribute = "CertificateTemplate";

    /// <summary><i>Document Signing</i>.</summary>
    public const string DocumentSigningOid = "1.3.6.1.4.1.311.10.3.12";

    /// <summary><i>Secure Email</i>.</summary>
    public const string SecureEmailOid = "1.3.6.1.5.5.7.3.4";

    /// <summary>The key size of a template: max(<c>msPKI-Minimal-Key-Size</c>, <see cref="MinimumKeySize"/>).</summary>
    public static int KeySize(CertificateTemplate template) =>
        throw new NotImplementedException("P2a A: EoboRequestBuilder.KeySize (3.3).");

    /// <summary>The subject: <c>CN</c> = <c>displayName</c> (else <c>sAMAccountName</c>), <c>E</c> = <c>mail</c> when set – real escaping.</summary>
    public static X500DistinguishedName BuildSubject(KeyFilePerson person) =>
        throw new NotImplementedException("P2a A: EoboRequestBuilder.BuildSubject (3.3).");

    /// <summary>The PKCS#10 DER signed by <paramref name="key"/> for <paramref name="person"/> and <paramref name="template"/>.</summary>
    public static byte[] BuildPkcs10(RSA key, KeyFilePerson person, EoboTemplateRef template) =>
        throw new NotImplementedException("P2a A: EoboRequestBuilder.BuildPkcs10 (3.3).");
}

/// <summary>
/// The QR code with a ready SMS (docs/dev/p-certificate-services.md 3.3, decision 11): <c>SMSTO:&lt;number&gt;:&lt;text&gt;</c>.
/// The number is typed by the operator each time (never read from AD, never remembered); the text comes from the resources
/// in the window's language without diacritics, so the SMS stays one GSM 7-bit segment. The payload contains the password:
/// it lives only in the view model and is encoded in memory (rule 2). Pure.
/// </summary>
public static class SmsQrPayload
{
    /// <summary>The URI scheme of the payload.</summary>
    public const string Scheme = "SMSTO:";

    /// <summary>The longest text of one GSM 7-bit SMS segment.</summary>
    public const int MaxSingleSegmentLength = 160;

    /// <summary>A typed number with spaces, dashes, dots and brackets removed and a leading <c>+</c> kept; null when it is no number.</summary>
    public static string? NormalizeNumber(string? typed) =>
        throw new NotImplementedException("P2a A: SmsQrPayload.NormalizeNumber (3.3).");

    /// <summary>Every character is in the GSM 7-bit default alphabet (and its extension table).</summary>
    public static bool IsGsm7(string text) =>
        throw new NotImplementedException("P2a A: SmsQrPayload.IsGsm7 (3.3).");

    /// <summary><c>SMSTO:&lt;number&gt;:&lt;text&gt;</c> for a normalized number.</summary>
    public static string Build(string normalizedNumber, string text) =>
        throw new NotImplementedException("P2a A: SmsQrPayload.Build (3.3).");
}
