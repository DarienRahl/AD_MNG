using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IEnrollmentAgentStore"/> over <c>X509Store</c> (docs/dev/p-certificate-services.md 3.3, <i>The agent
/// certificate</i>): <c>CurrentUser\My</c> and <c>LocalMachine\My</c> opened read-only (nothing is ever added or removed); EKU
/// <i>Certificate Request Agent</i> and a private key, with the validity at the given time (an expired one is listed, never
/// usable), the chain built like P1 (<c>CustomRootTrust</c> with the snapshot's roots, <c>DisableCertificateDownloads</c>, no
/// revocation download) and the revocation state from the CRL index.
/// </summary>
/// <remarks>
/// The candidates are decided by <see cref="EnrollmentAgentCandidates.Evaluate"/> (pure Core); this class adds what only the
/// platform knows: a key on a smart card or another hardware provider (Windows: the certificate's key provider property, read
/// without opening the key, so listing never asks for a card or a PIN) and a <c>LocalMachine</c> key that needs an elevated
/// program. A store that cannot be opened (missing, refused, <c>LocalMachine\My</c> on Linux) contributes no candidate. The
/// keys are never opened while listing, never exported and never copied: <see cref="Open"/> returns the store's certificate,
/// whose key Windows opens (and protects with its PIN) when the CMS is signed. Every certificate that is not returned is
/// disposed.
/// </remarks>
public sealed partial class EnrollmentAgentStore : IEnrollmentAgentStore
{
    /// <summary><c>CERT_KEY_PROV_INFO_PROP_ID</c>.</summary>
    private const uint KeyProviderInfoProperty = 2;

    /// <summary>The key providers whose keys live on hardware (a smart card, the TPM, Windows Hello).</summary>
    private static readonly string[] HardwareProviders = ["Smart Card", "Platform Crypto Provider", "Passport Key Storage Provider"];

    private static readonly EnrollmentAgentLocation[] Locations = [EnrollmentAgentLocation.CurrentUser, EnrollmentAgentLocation.LocalMachine];

    private readonly Func<EnrollmentAgentLocation, X509Certificate2Collection> _read;

    /// <summary>The operator's stores (<c>CurrentUser\My</c>, <c>LocalMachine\My</c>).</summary>
    public EnrollmentAgentStore()
        : this(ReadStore)
    {
    }

    /// <summary>A store over <paramref name="read"/> (tests: certificates in memory; each call returns new instances this class disposes).</summary>
    internal EnrollmentAgentStore(Func<EnrollmentAgentLocation, X509Certificate2Collection> read) =>
        _read = read ?? throw new ArgumentNullException(nameof(read));

    /// <inheritdoc />
    public Task<IReadOnlyList<EnrollmentAgentCandidate>> ListAsync(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trust);
        return Task.Run<IReadOnlyList<EnrollmentAgentCandidate>>(() => List(trust, revocation, now, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public X509Certificate2? Open(EnrollmentAgentRef agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        X509Certificate2? found = null;
        foreach (var certificate in _read(agent.Location))
        {
            if (found is null && certificate.HasPrivateKey && string.Equals(certificate.Thumbprint, agent.Thumbprint, StringComparison.OrdinalIgnoreCase))
            {
                found = certificate;
            }
            else
            {
                certificate.Dispose();
            }
        }

        return found;
    }

    public override string ToString() => nameof(EnrollmentAgentStore);

    private List<EnrollmentAgentCandidate> List(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = new List<EnrollmentAgentCandidate>();
        foreach (var location in Locations)
        {
            var certificates = _read(location);
            try
            {
                foreach (var certificate in certificates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (EnrollmentAgentCandidates.Evaluate(certificate, location, trust, revocation, now) is { } candidate)
                    {
                        candidates.Add(candidate with
                        {
                            IsHardwareKey = IsHardwareKey(certificate),
                            NeedsElevation = location == EnrollmentAgentLocation.LocalMachine && !Environment.IsPrivilegedProcess,
                        });
                    }
                }
            }
            finally
            {
                foreach (var certificate in certificates)
                {
                    certificate.Dispose();
                }
            }
        }

        return candidates;
    }

    /// <summary>The certificates of <c>My</c> in <paramref name="location"/>, opened read-only and only when the store exists.</summary>
    private static X509Certificate2Collection ReadStore(EnrollmentAgentLocation location)
    {
        try
        {
            using var store = new X509Store(StoreName.My, location == EnrollmentAgentLocation.LocalMachine ? StoreLocation.LocalMachine : StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            return store.Certificates;
        }
        catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether the certificate's key provider (Windows: <c>CRYPT_KEY_PROV_INFO.pwszProvName</c> of the certificate context) is a
    /// hardware provider; false elsewhere and for a key without that property (an ephemeral key in memory).
    /// </summary>
    private static bool IsHardwareKey(X509Certificate2 certificate)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var length = 0u;
        if (!CertGetCertificateContextProperty(certificate.Handle, KeyProviderInfoProperty, 0, ref length) || length < 2 * (uint)nint.Size)
        {
            return false;
        }

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!CertGetCertificateContextProperty(certificate.Handle, KeyProviderInfoProperty, buffer, ref length))
            {
                return false;
            }

            // CRYPT_KEY_PROV_INFO: pwszContainerName, then pwszProvName.
            var provider = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, nint.Size));
            return provider is not null && HardwareProviders.Any(h => provider.Contains(h, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [LibraryImport("crypt32.dll", SetLastError = false)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CertGetCertificateContextProperty(nint certificateContext, uint propertyId, nint data, ref uint dataLength);
}
