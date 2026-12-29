namespace AdMng.Core.Pki.Requests;

/// <summary>
/// Why a request is refused whatever template is chosen (docs/dev/p2b-certificate-issuance.md 3). The first three are the
/// reader's: without a readable request nothing else is checked.
/// </summary>
public enum RequestRefusal
{
    /// <summary>The file is larger than <see cref="CertificateRequestReader.MaximumSize"/>.</summary>
    TooLarge,

    /// <summary>Not PEM, base64 or DER.</summary>
    Unreadable,

    /// <summary>Readable, but not a PKCS#10 certification request (a certificate, PKCS#7, CMC, a private key ...).</summary>
    NotPkcs10,

    /// <summary>The request's signature does not verify.</summary>
    BadSignature,

    /// <summary>The key is neither RSA nor ECDSA.</summary>
    UnsupportedKey,

    /// <summary>An RSA key under <see cref="RequestRefusals.MinimumRsaKeySize"/> bits.</summary>
    KeyTooSmall,

    /// <summary>A UPN or another <c>otherName</c>, a SID URL or the SID extension: the certificate could map to an account.</summary>
    ClaimsUserIdentity,

    /// <summary>Names or purposes in the request's attributes, which the page does not show.</summary>
    ValuesInAttributes,

    /// <summary>The request asks for a CA certificate.</summary>
    CertificationAuthority,

    /// <summary>No common name and no subject alternative name.</summary>
    NoName,

    /// <summary>A common name or DNS name of a domain controller or of the domain (DC certificates are a later stage).</summary>
    DomainName,
}

/// <summary>The refusals of a readable request (pure).</summary>
public static class RequestRefusals
{
    /// <summary>The smallest RSA key accepted.</summary>
    public const int MinimumRsaKeySize = 2048;

    /// <summary>
    /// Every refusal of <paramref name="request"/>, in the order of <see cref="RequestRefusal"/>.
    /// <paramref name="protectedNames"/> null leaves out <see cref="RequestRefusal.DomainName"/> (the reader has no directory).
    /// </summary>
    public static IReadOnlyList<RequestRefusal> Of(CertificateRequestInfo request, ProtectedNames? protectedNames)
    {
        ArgumentNullException.ThrowIfNull(request);
        var refusals = new List<RequestRefusal>();
        if (!request.SignatureValid && request.KeyAlgorithm != RequestKeyAlgorithm.Other)
        {
            refusals.Add(RequestRefusal.BadSignature);
        }

        if (request.KeyAlgorithm == RequestKeyAlgorithm.Other)
        {
            refusals.Add(RequestRefusal.UnsupportedKey);
        }
        else if (request.KeyAlgorithm == RequestKeyAlgorithm.Rsa && request.KeySize < MinimumRsaKeySize)
        {
            refusals.Add(RequestRefusal.KeyTooSmall);
        }

        if (request.HasSidExtension || request.Names.Any(n => n.Kind is RequestNameKind.Upn or RequestNameKind.OtherName or RequestNameKind.SidUrl))
        {
            refusals.Add(RequestRefusal.ClaimsUserIdentity);
        }

        if (request.HasValuesInAttributes)
        {
            refusals.Add(RequestRefusal.ValuesInAttributes);
        }

        if (request.RequestsCaCertificate)
        {
            refusals.Add(RequestRefusal.CertificationAuthority);
        }

        if (request.CommonNames.Count == 0 && request.Names.Count == 0)
        {
            refusals.Add(RequestRefusal.NoName);
        }

        if (protectedNames is not null && request.HostNames.Any(protectedNames.Matches))
        {
            refusals.Add(RequestRefusal.DomainName);
        }

        return refusals;
    }
}
