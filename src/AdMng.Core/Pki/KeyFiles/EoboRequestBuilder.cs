using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AdMng.Core.Pki.Ca;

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

    /// <summary>The OID of an e-mail address in a subject (<c>E=</c>, PKCS#9 <c>emailAddress</c>).</summary>
    public const string EmailAddressOid = "1.2.840.113549.1.9.1";

    /// <summary>The step of the RSA key sizes Windows' key storage provider accepts.</summary>
    private const int KeySizeStep = 64;

    /// <summary>
    /// The key size of a template: max(<c>msPKI-Minimal-Key-Size</c>, <see cref="MinimumKeySize"/>), rounded up to a multiple of
    /// 64 bits (the step the Windows key storage provider accepts; every common size already is one).
    /// </summary>
    public static int KeySize(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var size = Math.Max(template.MinimalKeySize ?? 0, MinimumKeySize);
        return (size + KeySizeStep - 1) / KeySizeStep * KeySizeStep;
    }

    /// <summary>
    /// The subject: <c>CN</c> = <c>displayName</c> (else <c>sAMAccountName</c>), then <c>E</c> = <c>mail</c> when set – the
    /// scripts' order (<c>CN=…,E=…</c>), each value encoded as it is by <see cref="X500DistinguishedNameBuilder"/> (no textual
    /// escaping to get wrong). An address that is not ASCII (an IA5String cannot carry it) is left out.
    /// </summary>
    public static X500DistinguishedName BuildSubject(KeyFilePerson person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var name = new X500DistinguishedNameBuilder();
        name.AddCommonName(string.IsNullOrWhiteSpace(person.DisplayName) ? person.SamAccountName : person.DisplayName.Trim());
        if (MailOf(person) is { } mail)
        {
            name.AddEmailAddress(mail);
        }

        return name.Build();
    }

    /// <summary>
    /// The PKCS#10 DER signed by <paramref name="key"/> (SHA-256, PKCS#1 v1.5) for <paramref name="person"/> and
    /// <paramref name="template"/>: the subject of <see cref="BuildSubject"/>; in the extension request the SAN (the UPN as the
    /// other name <see cref="UpnOtherNameOid"/>, the e-mail as an rfc822 name – those that are set), the template information
    /// extension (<see cref="TemplateInformationOid"/>: OID, major and minor version) and the key usage
    /// <i>digitalSignature</i> + <i>nonRepudiation</i> (critical). The CA applies the template's settings anyway: a template
    /// that builds the subject from AD replaces the subject and the SAN, and the CA adds the SID extension itself. The template's
    /// <c>cn</c> goes with the submit (<see cref="SubmitAttributes"/>).
    /// </summary>
    public static byte[] BuildPkcs10(RSA key, KeyFilePerson person, EoboTemplateRef template)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(template);
        var request = new CertificateRequest(BuildSubject(person), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var upn = string.IsNullOrWhiteSpace(person.UserPrincipalName) ? null : person.UserPrincipalName.Trim();
        var mail = MailOf(person);
        if (upn is not null || mail is not null)
        {
            var san = new SubjectAlternativeNameBuilder();
            if (upn is not null)
            {
                san.AddUserPrincipalName(upn);
            }

            if (mail is not null)
            {
                san.AddEmailAddress(mail);
            }

            request.CertificateExtensions.Add(san.Build());
        }

        request.CertificateExtensions.Add(TemplateExtension(template));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        return request.CreateSigningRequest();
    }

    /// <summary>
    /// The template information extension (<c>szOID_CERTIFICATE_TEMPLATE</c>, MS-WCCE 2.2.2.7.7.2), not critical:
    /// <c>SEQUENCE { templateID OID, templateMajorVersion INTEGER, templateMinorVersion INTEGER }</c>.
    /// </summary>
    public static X509Extension TemplateExtension(EoboTemplateRef template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(template.Oid);
            writer.WriteInteger(template.MajorVersion);
            writer.WriteInteger(template.MinorVersion);
        }

        return new X509Extension(TemplateInformationOid, writer.Encode(), critical: false);
    }

    /// <summary>The attribute string of the submit (3.3): <c>CertificateTemplate:&lt;cn&gt;</c>.</summary>
    public static IReadOnlyList<CaRequestAttribute> SubmitAttributes(EoboTemplateRef template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return [new CaRequestAttribute(CertificateTemplateAttribute, template.Cn)];
    }

    /// <summary>The trimmed <c>mail</c> when it can be written as an IA5String (ASCII), else null.</summary>
    private static string? MailOf(KeyFilePerson person) =>
        string.IsNullOrWhiteSpace(person.Mail) || !Ascii.IsValid(person.Mail.Trim()) ? null : person.Mail.Trim();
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

    /// <summary>The fewest digits a number may have.</summary>
    public const int MinimumDigits = 3;

    /// <summary>The most digits a number may have (E.164).</summary>
    public const int MaximumDigits = 15;

    // GSM 03.38: the default alphabet and the characters of its extension table (each sent as ESC + one septet).
    private const string Gsm7Default =
        "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";

    private const string Gsm7Extension = "\f^{}\\[~]|€";

    /// <summary>
    /// A typed number with white space, dashes, dots and brackets (<c>( ) [ ]</c>) removed and a leading <c>+</c> kept; null
    /// when it is no number (other characters, a <c>+</c> elsewhere, fewer than <see cref="MinimumDigits"/> or more than
    /// <see cref="MaximumDigits"/> digits).
    /// </summary>
    public static string? NormalizeNumber(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return null;
        }

        var builder = new System.Text.StringBuilder(typed.Length);
        foreach (var c in typed.Trim())
        {
            if (char.IsWhiteSpace(c) || c is '-' or '.' or '(' or ')' or '[' or ']')
            {
                continue;
            }

            if (c == '+' && builder.Length == 0)
            {
                builder.Append(c);
                continue;
            }

            if (!char.IsAsciiDigit(c))
            {
                return null;
            }

            builder.Append(c);
        }

        var digits = builder.Length > 0 && builder[0] == '+' ? builder.Length - 1 : builder.Length;
        return digits is >= MinimumDigits and <= MaximumDigits ? builder.ToString() : null;
    }

    /// <summary>Every character is in the GSM 7-bit default alphabet (and its extension table).</summary>
    public static bool IsGsm7(string text) => Gsm7Length(text) is not null;

    /// <summary>
    /// The septets the text takes in a GSM 7-bit SMS (a character of the extension table counts two), null when a character is
    /// not GSM 7-bit; one segment holds <see cref="MaxSingleSegmentLength"/>.
    /// </summary>
    public static int? Gsm7Length(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var length = 0;
        foreach (var c in text)
        {
            if (Gsm7Default.Contains(c, StringComparison.Ordinal))
            {
                length++;
            }
            else if (Gsm7Extension.Contains(c, StringComparison.Ordinal))
            {
                length += 2;
            }
            else
            {
                return null;
            }
        }

        return length;
    }

    /// <summary>
    /// <c>SMSTO:&lt;number&gt;:&lt;text&gt;</c> for a normalized number (as <see cref="NormalizeNumber"/> returns it). The text is
    /// written as it is (no percent-encoding – phone scanners take the body after the second colon literally).
    /// </summary>
    /// <exception cref="ArgumentException">The number is not normalized (the message never names it).</exception>
    public static string Build(string normalizedNumber, string text)
    {
        ArgumentNullException.ThrowIfNull(normalizedNumber);
        ArgumentNullException.ThrowIfNull(text);
        if (!string.Equals(NormalizeNumber(normalizedNumber), normalizedNumber, StringComparison.Ordinal))
        {
            throw new ArgumentException("The number is not normalized.", nameof(normalizedNumber));
        }

        return Scheme + normalizedNumber + ":" + text;
    }
}
