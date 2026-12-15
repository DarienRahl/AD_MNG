using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// HRESULT → <see cref="CaErrorKind"/> (docs/dev/p-certificate-services.md 3.3, 3.5): the RPC and DCOM errors (unreachable,
/// access denied, time-out), the CA's <c>CERTSRV_E_*</c> codes (<see cref="CaStatusCodes"/>; <c>0x80094009</c> →
/// <see cref="CaErrorKind.RestrictedOfficer"/>, the template errors → <see cref="CaErrorKind.TemplateNotAvailable"/>), anything
/// else → <see cref="CaErrorKind.CaError"/> with the code kept as a number.
/// </summary>
internal static class CaErrors
{
    /// <summary>The kind of an HRESULT.</summary>
    public static CaErrorKind Classify(int hresult) =>
        throw new NotImplementedException("P4a B: CaErrors.Classify (3.5).");

    /// <summary>The exception of a failed COM call (value-free message, the code kept).</summary>
    public static CertificateAuthorityException Translate(Exception error) =>
        throw new NotImplementedException("P4a B: CaErrors.Translate (3.5).");
}
