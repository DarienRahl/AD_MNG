using System.Globalization;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>
/// The account of one person a certificate is issued for (docs/dev/p-certificate-services.md 3.3): what the request subject
/// (<c>EoboRequestBuilder</c>), the file names (<c>KeyFileNames</c>), the folder ownership check (<c>KeyFileOwner</c>) and the
/// preview need, read live from the window's DC (or its GC for the address lookup). In memory only (rule 1);
/// <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="DistinguishedName">The account's DN.</param>
/// <param name="SamAccountName"><c>sAMAccountName</c> (the folder name, raw).</param>
public sealed record KeyFilePerson(string DistinguishedName, string SamAccountName)
{
    /// <summary>The NetBIOS name of the account's domain (its <c>crossRef</c> <c>nETBIOSName</c>), null until resolved.</summary>
    public string? NetBiosDomain { get; init; }

    /// <summary>The DNS name of the account's domain (another domain of the forest is shown below the name).</summary>
    public string? DomainDnsName { get; init; }

    /// <summary><c>objectSid</c> in SDDL form (the ownership check against the certificate's SID extension).</summary>
    public string? ObjectSid { get; init; }

    /// <summary><c>displayName</c> (the subject <c>CN</c> and the <c>.pfx</c> friendly name).</summary>
    public string? DisplayName { get; init; }

    /// <summary><c>givenName</c> (the first letter of the file base name).</summary>
    public string? GivenName { get; init; }

    /// <summary><c>sn</c> (the file base name).</summary>
    public string? Surname { get; init; }

    /// <summary><c>mail</c> (the subject <c>E</c> and the rfc822 SAN).</summary>
    public string? Mail { get; init; }

    /// <summary><c>userPrincipalName</c> (the UPN other name of the SAN).</summary>
    public string? UserPrincipalName { get; init; }

    /// <summary>The account is disabled (the row starts unticked, 3.3).</summary>
    public bool IsDisabled { get; init; }

    /// <summary>A Tier 0 account (<c>PrivilegedGroupCatalog</c>; AdminSDHolder keeps the certificate off <c>userCertificate</c>).</summary>
    public bool IsTier0 { get; init; }

    /// <summary><c>NETBIOS\sAMAccountName</c> – the <c>RequesterName</c> of the EOBO request; null until the domain is resolved.</summary>
    public string? RequesterName => NetBiosDomain is null ? null : NetBiosDomain + "\\" + SamAccountName;

    /// <summary>Flags only (never a name, address, SID or DN).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(KeyFilePerson)}(domain resolved {NetBiosDomain is not null}, mail {Mail is not null}, UPN {UserPrincipalName is not null}, disabled {IsDisabled}, tier 0 {IsTier0})");
}

/// <summary>
/// A private key the program generated or read from a <c>.pfx</c> (3.3, 3.7; rule 2): its unencrypted PKCS#8 DER in a
/// <see cref="SensitiveBuffer"/> that <see cref="Dispose"/> zeroes. It is held only between generation (or reading) and
/// sealing into the key files – and for a pending request by the <c>IssuanceSession</c> until it is retrieved or dropped. It is
/// never imported into a Windows key store (the PKCS#12 reading rule of 3.3). <see cref="ToString"/> prints the algorithm and
/// the size only.
/// </summary>
public sealed class HeldPrivateKey : IDisposable
{
    private readonly SensitiveBuffer _pkcs8;

    /// <param name="pkcs8">The PKCS#8 <c>PrivateKeyInfo</c> DER (ownership passes to this object).</param>
    /// <param name="algorithm">The key algorithm (<c>RSA</c> in the first version, 3.11 item 6).</param>
    /// <param name="keySize">The key size in bits.</param>
    public HeldPrivateKey(SensitiveBuffer pkcs8, string algorithm, int keySize)
    {
        _pkcs8 = pkcs8 ?? throw new ArgumentNullException(nameof(pkcs8));
        ArgumentException.ThrowIfNullOrWhiteSpace(algorithm);
        Algorithm = algorithm;
        KeySize = keySize;
    }

    /// <summary>The key algorithm (<c>RSA</c>).</summary>
    public string Algorithm { get; }

    /// <summary>The key size in bits.</summary>
    public int KeySize { get; }

    /// <summary>Whether the key was zeroed.</summary>
    public bool IsDisposed => _pkcs8.IsDisposed;

    /// <summary>The PKCS#8 DER.</summary>
    /// <exception cref="ObjectDisposedException">The key was zeroed.</exception>
    public ReadOnlySpan<byte> Pkcs8 => _pkcs8.Span;

    /// <summary>Zeroes the key (idempotent).</summary>
    public void Dispose() => _pkcs8.Dispose();

    /// <summary>The algorithm and size only.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(HeldPrivateKey)}({Algorithm} {KeySize}{(IsDisposed ? ", zeroed" : string.Empty)})");
}
