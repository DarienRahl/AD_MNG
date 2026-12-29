using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AdMng.Core.Pki.Requests;

/// <summary>What reading a request file gave. <see cref="ToString"/> prints presence and refusal codes only.</summary>
/// <param name="Request">The request; null when the file holds no readable PKCS#10.</param>
/// <param name="Refusals">The refusals that need no directory (without <see cref="RequestRefusal.DomainName"/>).</param>
public sealed record CertificateRequestReading(CertificateRequestInfo? Request, IReadOnlyList<RequestRefusal> Refusals)
{
    /// <summary>A request was read and nothing refuses it (the directory's names are checked at planning).</summary>
    public bool IsAccepted => Request is not null && Refusals.Count == 0;

    /// <summary>Presence and codes only.</summary>
    public override string ToString() =>
        $"{nameof(CertificateRequestReading)}(read {Request is not null}, [{string.Join(", ", Refusals)}])";
}

/// <summary>
/// Reads a PKCS#10 request of any system (docs/dev/p2b-certificate-issuance.md 3): PEM (<c>CERTIFICATE REQUEST</c> or
/// <c>NEW CERTIFICATE REQUEST</c>), bare base64 or DER, with or without a UTF-8 or UTF-16 byte order mark, at most
/// <see cref="MaximumSize"/> bytes. It decodes the subject, the subject alternative names of both extension attributes (the
/// PKCS#9 one and Microsoft's), the key, the signature, the template and purposes asked for. The structure is read strictly
/// (DER, nothing left over, every common name and alternative name decodable and without control characters), so that the
/// program shows and checks what the CA will read. Values of request attributes are never kept: a challenge password is only
/// reported as present. Pure; nothing is written.
/// </summary>
public static class CertificateRequestReader
{
    /// <summary>The largest file accepted.</summary>
    public const int MaximumSize = 64 * 1024;

    private const string CommonNameOid = "2.5.4.3";
    private const string RsaEncryptionOid = "1.2.840.113549.1.1.1";
    private const string EcPublicKeyOid = "1.2.840.10045.2.1";
    private const string ExtensionRequestOid = "1.2.840.113549.1.9.14";
    private const string MicrosoftExtensionsOid = "1.3.6.1.4.1.311.2.1.14";
    private const string ChallengePasswordOid = "1.2.840.113549.1.9.7";
    private const string NameValuePairOid = "1.3.6.1.4.1.311.13.2.1";

    private const string PemLabel = "CERTIFICATE REQUEST";
    private const string NewPemLabel = "NEW CERTIFICATE REQUEST";

    private static readonly Asn1Tag Context0 = new(TagClass.ContextSpecific, 0, isConstructed: true);

    /// <summary>Reads <paramref name="file"/> (the content of a request file).</summary>
    public static CertificateRequestReading Read(ReadOnlySpan<byte> file)
    {
        if (file.Length > MaximumSize)
        {
            return Refused(RequestRefusal.TooLarge);
        }

        var der = Decode(file, out var refusal);
        if (der is null)
        {
            return Refused(refusal);
        }

        var request = Parse(der);
        return request is null
            ? Refused(RequestRefusal.NotPkcs10)
            : new CertificateRequestReading(request, RequestRefusals.Of(request, protectedNames: null));
    }

    private static CertificateRequestReading Refused(RequestRefusal refusal) => new(null, [refusal]);

    /// <summary>The DER of the file, or null with why.</summary>
    private static byte[]? Decode(ReadOnlySpan<byte> file, out RequestRefusal refusal)
    {
        refusal = RequestRefusal.Unreadable;
        if (IsOneSequence(file))
        {
            return file.ToArray();
        }

        if (TextOf(file) is not { } text || text.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        if (text.Contains("-----BEGIN", StringComparison.Ordinal))
        {
            var rest = text.AsSpan();
            var otherLabel = false;
            while (PemEncoding.TryFind(rest, out var fields))
            {
                var label = rest[fields.Label];
                if (label is PemLabel or NewPemLabel)
                {
                    return FromBase64(rest[fields.Base64Data]);
                }

                otherLabel = true;
                rest = rest[fields.Location.End..];
            }

            refusal = otherLabel ? RequestRefusal.NotPkcs10 : RequestRefusal.Unreadable;
            return null;
        }

        return FromBase64(text);
    }

    private static byte[]? FromBase64(ReadOnlySpan<char> text)
    {
        var compact = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                compact.Append(c);
            }
        }

        if (compact.Length == 0)
        {
            return null;
        }

        var buffer = new byte[(compact.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(compact.ToString(), buffer, out var written) && written > 0 ? buffer[..written] : null;
    }

    /// <summary>The whole input is one constructed SEQUENCE (a DER file).</summary>
    private static bool IsOneSequence(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2 || data[0] != 0x30)
        {
            return false;
        }

        try
        {
            AsnDecoder.ReadEncodedValue(data, AsnEncodingRules.DER, out _, out _, out var consumed);
            return consumed == data.Length;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>The text of the file by its byte order mark (UTF-8 without one), or null when it is no text.</summary>
    private static string? TextOf(ReadOnlySpan<byte> file)
    {
        try
        {
            return file switch
            {
                [0xEF, 0xBB, 0xBF, ..] => new UTF8Encoding(false, true).GetString(file[3..]),
                [0xFF, 0xFE, ..] => new UnicodeEncoding(false, false, true).GetString(file[2..]),
                [0xFE, 0xFF, ..] => new UnicodeEncoding(true, false, true).GetString(file[2..]),
                _ => new UTF8Encoding(false, true).GetString(file),
            };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The fields of a DER certification request, or null when it is none.</summary>
    private static CertificateRequestInfo? Parse(byte[] der)
    {
        try
        {
            var outer = new AsnReader(der, AsnEncodingRules.DER);
            var request = outer.ReadSequence();
            outer.ThrowIfNotEmpty();
            var body = request.ReadSequence();
            request.ReadSequence(); // signatureAlgorithm
            request.ReadBitString(out _);
            request.ThrowIfNotEmpty();

            if (!body.TryReadInt32(out var version) || version != 0)
            {
                return null;
            }

            var subject = body.ReadEncodedValue();
            var publicKey = body.ReadEncodedValue();
            var content = new Content();
            content.ReadSubject(subject);
            if (body.HasData)
            {
                var attributes = body.ReadSetOf(skipSortOrderValidation: true, Context0);
                while (attributes.HasData)
                {
                    content.ReadAttribute(attributes.ReadSequence());
                }
            }

            body.ThrowIfNotEmpty();

            var (algorithm, size) = KeyOf(publicKey);
            var verified = Verify(der);
            if (verified is null)
            {
                return null;
            }

            return content.ToInfo(der, algorithm, size, verified.Value);
        }
        catch (AsnContentException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static (RequestKeyAlgorithm Algorithm, int Size) KeyOf(ReadOnlyMemory<byte> publicKey)
    {
        var info = new AsnReader(publicKey, AsnEncodingRules.DER).ReadSequence();
        var oid = info.ReadSequence().ReadObjectIdentifier();
        try
        {
            if (oid == RsaEncryptionOid)
            {
                using var rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(publicKey.Span, out _);
                return (RequestKeyAlgorithm.Rsa, rsa.KeySize);
            }

            if (oid == EcPublicKeyOid)
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(publicKey.Span, out _);
                return (RequestKeyAlgorithm.Ecdsa, ecdsa.KeySize);
            }
        }
        catch (CryptographicException)
        {
            // An unknown curve or a broken key: refused as not supported.
        }

        return (RequestKeyAlgorithm.Other, 0);
    }

    /// <summary>True: the signature verifies; false: it does not; null: the platform cannot load the request at all.</summary>
    private static bool? Verify(byte[] der)
    {
        if (CanLoad(der, CertificateRequestLoadOptions.Default))
        {
            return true;
        }

        return CanLoad(der, CertificateRequestLoadOptions.SkipSignatureValidation) ? false : null;
    }

    private static bool CanLoad(byte[] der, CertificateRequestLoadOptions options)
    {
        try
        {
            CertificateRequest.LoadSigningRequest(der, HashAlgorithmName.SHA256, options, RSASignaturePadding.Pkcs1);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>What the attributes and the subject hold.</summary>
    private sealed class Content
    {
        private readonly List<string> _commonNames = [];
        private readonly List<RequestName> _names = [];
        private readonly List<string> _templateOids = [];
        private readonly List<string> _templateNames = [];
        private readonly List<string> _purposes = [];
        private readonly List<string> _others = [];
        private string _subject = string.Empty;
        private bool _applicationPolicies;
        private bool _challengePassword;
        private bool _ca;
        private bool _sidExtension;
        private bool _valuesInAttributes;

        public CertificateRequestInfo ToInfo(byte[] der, RequestKeyAlgorithm algorithm, int size, bool signatureValid) => new()
        {
            Der = der,
            Subject = _subject,
            CommonNames = [.. _commonNames],
            Names = [.. _names],
            KeyAlgorithm = algorithm,
            KeySize = size,
            SignatureValid = signatureValid,
            Template = new RequestedTemplate(
                [.. _templateOids.Distinct(StringComparer.Ordinal)],
                [.. _templateNames.Distinct(StringComparer.OrdinalIgnoreCase)]),
            Purposes = [.. _purposes.Distinct(StringComparer.Ordinal)],
            CarriesApplicationPolicies = _applicationPolicies,
            OtherExtensions = [.. _others.Distinct(StringComparer.Ordinal)],
            HasChallengePassword = _challengePassword,
            RequestsCaCertificate = _ca,
            HasSidExtension = _sidExtension,
            HasValuesInAttributes = _valuesInAttributes,
        };

        public void ReadSubject(ReadOnlyMemory<byte> subject)
        {
            var name = new AsnReader(subject, AsnEncodingRules.DER).ReadSequence();
            while (name.HasData)
            {
                var rdn = name.ReadSetOf(skipSortOrderValidation: true);
                while (rdn.HasData)
                {
                    var attribute = rdn.ReadSequence();
                    var type = attribute.ReadObjectIdentifier();
                    var value = PkiDer.ReadAnyString(attribute);
                    attribute.ThrowIfNotEmpty();
                    if (type != CommonNameOid)
                    {
                        continue;
                    }

                    // A common name the program cannot read would be in the certificate but in no check.
                    var commonName = Readable(value);
                    if (!string.IsNullOrWhiteSpace(commonName))
                    {
                        _commonNames.Add(commonName);
                    }
                }
            }

            try
            {
                _subject = new X500DistinguishedName(subject.Span).Name;
            }
            catch (CryptographicException)
            {
                _subject = string.Join(", ", _commonNames.Select(c => "CN=" + c));
            }
        }

        public void ReadAttribute(AsnReader attribute)
        {
            var type = attribute.ReadObjectIdentifier();
            var values = attribute.ReadSetOf(skipSortOrderValidation: true);
            attribute.ThrowIfNotEmpty();
            switch (type)
            {
                case ChallengePasswordOid:
                    // Reported as present only: the value is never read.
                    _challengePassword = true;
                    break;
                case ExtensionRequestOid or MicrosoftExtensionsOid:
                    while (values.HasData)
                    {
                        ReadExtensions(values.ReadSequence());
                    }

                    break;
                case NameValuePairOid:
                    while (values.HasData)
                    {
                        ReadNameValuePair(values.ReadSequence());
                    }

                    break;
            }
        }

        private void ReadNameValuePair(AsnReader pair)
        {
            var name = PkiDer.ReadAnyString(pair)?.Trim();
            var value = PkiDer.ReadAnyString(pair)?.Trim();
            pair.ThrowIfNotEmpty();
            if (string.Equals(name, "SAN", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "CertificateUsage", StringComparison.OrdinalIgnoreCase))
            {
                _valuesInAttributes = true;
            }
            else if (string.Equals(name, "CertificateTemplate", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(value))
            {
                _templateNames.Add(value);
            }
        }

        private void ReadExtensions(AsnReader extensions)
        {
            while (extensions.HasData)
            {
                var extension = extensions.ReadSequence();
                var oid = extension.ReadObjectIdentifier();
                if (extension.HasData && extension.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean))
                {
                    extension.ReadBoolean();
                }

                var value = extension.ReadOctetString();
                extension.ThrowIfNotEmpty();
                ReadExtension(oid, value);
            }
        }

        private void ReadExtension(string oid, byte[] value)
        {
            switch (oid)
            {
                case PkiDer.SubjectAltNameOid:
                    ReadNames(value);
                    break;
                case PkiDer.BasicConstraintsOid:
                    var constraints = Sequence(value);
                    _ca |= constraints.HasData && constraints.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean) && constraints.ReadBoolean();
                    break;
                case PkiDer.EkuOid:
                    _purposes.AddRange(PkiDer.ReadOidSequence(value));
                    break;
                case PkiDer.ApplicationPoliciesOid:
                    _applicationPolicies = true;
                    _purposes.AddRange(PkiDer.ReadPolicyOids(value));
                    break;
                case PkiDer.TemplateInformationOid:
                    _templateOids.Add(Sequence(value).ReadObjectIdentifier());
                    break;
                case PkiDer.TemplateNameOid:
                    var reader = new AsnReader(value, AsnEncodingRules.DER);
                    var template = PkiDer.ReadAnyString(reader);
                    reader.ThrowIfNotEmpty();
                    if (!string.IsNullOrWhiteSpace(template))
                    {
                        _templateNames.Add(template.Trim());
                    }

                    break;
                default:
                    _sidExtension |= oid == PkiDer.SecurityExtensionOid;
                    _others.Add(oid);
                    break;
            }
        }

        /// <summary>A name that decoded and holds no control character (a NUL would hide what follows it).</summary>
        private static string Readable(string? name) =>
            name is null || name.Any(char.IsControl) ? throw new AsnContentException("A name cannot be read.") : name;

        private static AsnReader Sequence(byte[] value)
        {
            var outer = new AsnReader(value, AsnEncodingRules.DER);
            var sequence = outer.ReadSequence();
            outer.ThrowIfNotEmpty();
            return sequence;
        }

        /// <summary>Every <c>GeneralName</c> of a SAN value; one that does not decode makes the request unreadable.</summary>
        private void ReadNames(byte[] value)
        {
            var names = Sequence(value);
            while (names.HasData)
            {
                var tag = names.PeekTag();
                if (tag.TagClass != TagClass.ContextSpecific)
                {
                    throw new AsnContentException("Not a general name.");
                }

                switch (tag.TagValue)
                {
                    case 0:
                        ReadOtherName(names.ReadSequence(tag));
                        break;
                    case 1:
                        _names.Add(new RequestName(RequestNameKind.Email, Readable(names.ReadCharacterString(UniversalTagNumber.IA5String, tag))));
                        break;
                    case 2:
                        _names.Add(new RequestName(RequestNameKind.Dns, Readable(names.ReadCharacterString(UniversalTagNumber.IA5String, tag))));
                        break;
                    case 6:
                        var uri = Readable(names.ReadCharacterString(UniversalTagNumber.IA5String, tag));
                        _names.Add(new RequestName(
                            uri.StartsWith(PkiDer.SidUrlPrefix, StringComparison.OrdinalIgnoreCase) ? RequestNameKind.SidUrl : RequestNameKind.Uri,
                            uri));
                        break;
                    case 7:
                        var address = names.ReadOctetString(tag);
                        _names.Add(address.Length is 4 or 16
                            ? new RequestName(RequestNameKind.IpAddress, new IPAddress(address).ToString())
                            : new RequestName(RequestNameKind.Other, "iPAddress"));
                        break;
                    default:
                        names.ReadEncodedValue();
                        _names.Add(new RequestName(RequestNameKind.Other, tag.TagValue switch
                        {
                            3 => "x400Address",
                            4 => "directoryName",
                            5 => "ediPartyName",
                            8 => "registeredID",
                            _ => "generalName",
                        }));
                        break;
                }
            }
        }

        private void ReadOtherName(AsnReader otherName)
        {
            var type = otherName.ReadObjectIdentifier();
            var value = otherName.ReadSequence(Context0);
            otherName.ThrowIfNotEmpty();
            _names.Add(type == PkiDer.UpnOtherNameOid
                ? new RequestName(RequestNameKind.Upn, PkiDer.ReadAnyString(value) ?? type)
                : new RequestName(RequestNameKind.OtherName, type));
        }
    }
}
