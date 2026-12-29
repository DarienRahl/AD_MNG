namespace AdMng.Core.Pki.Requests;

/// <summary>Where a certificate request comes from (docs/dev/p2b-certificate-issuance.md 1).</summary>
public enum CertificateRequestKind
{
    /// <summary>A PKCS#10 request made on any system; its key stays where it was made.</summary>
    FromFile,

    /// <summary>A key the program makes in memory for a web server or a computer, written to a <c>.pfx</c>.</summary>
    ServerKey,
}

/// <summary>The kind of a subject alternative name entry of a request.</summary>
public enum RequestNameKind
{
    Dns,

    IpAddress,

    Email,

    Uri,

    /// <summary>The UPN other name (<c>1.3.6.1.4.1.311.20.2.3</c>).</summary>
    Upn,

    /// <summary>A <c>tag:microsoft.com,2022-09-14:sid:</c> URL, which maps the certificate to an account.</summary>
    SidUrl,

    /// <summary>Any other <c>otherName</c> (the value is its OID).</summary>
    OtherName,

    /// <summary>A directory name, a registered ID or another form (the value names the form).</summary>
    Other,
}

/// <summary>One subject alternative name of a request. <see cref="ToString"/> prints the kind only.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The name as the request carries it.</param>
public sealed record RequestName(RequestNameKind Kind, string Value)
{
    /// <summary>The kind only (names are directory-like data).</summary>
    public override string ToString() => $"{nameof(RequestName)}({Kind})";
}
