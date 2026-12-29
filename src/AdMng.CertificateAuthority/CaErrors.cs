using System.Reflection;
using AdMng.Core.Pki.Ca;
using Microsoft.CSharp.RuntimeBinder;

namespace AdMng.CertificateAuthority;

/// <summary>The call of a CA session an error came from – decides what an access denial means (<see cref="CaErrors.Translate(Exception, CaCall?)"/>).</summary>
internal enum CaCall
{
    Connect,
    Roles,
    Submit,
    Retrieve,
    View,
    Restrictions,
    Approve,
    Deny,
    Revoke,
    Unrevoke,
    PublishCrl,
}

/// <summary>
/// HRESULT → <see cref="CaErrorKind"/> (docs/dev/p-certificate-services.md 3.3, 3.5): the RPC and DCOM errors (unreachable,
/// access denied, time-out), the CA's <c>CERTSRV_E_*</c> codes (<see cref="CaStatusCodes"/>; <c>0x80094009</c> →
/// <see cref="CaErrorKind.RestrictedOfficer"/>, of an officer action <see cref="CaErrorKind.NotOfficer"/> through
/// <see cref="Translate(Exception, CaCall?)"/>, the template errors → <see cref="CaErrorKind.TemplateNotAvailable"/>, the policy
/// module's refusals → <see cref="CaErrorKind.DeniedByPolicy"/>), anything else → <see cref="CaErrorKind.CaError"/> with the code
/// kept as a number. Pure, tested on every platform.
/// <para>A translated exception never keeps the exception it came from: the messages of <c>certcli</c> and <c>certadm</c> may name
/// the CA or the request, and a <see cref="CertificateAuthorityException"/> stays value-free (its message is the kind's fixed
/// text, the HRESULT a number in <see cref="CertificateAuthorityException.StatusCode"/>).</para>
/// </summary>
internal static class CaErrors
{
    // RPC, DCOM and SSPI (winerror.h).
    public const int RpcServerTooBusy = unchecked((int)0x800706BB);
    public const int RpcCallFailed = unchecked((int)0x800706BE);
    public const int RpcCallFailedDne = unchecked((int)0x800706BF);
    public const int RpcUnknownInterface = unchecked((int)0x800706B5);
    public const int EndpointNotRegistered = unchecked((int)0x800706D9);
    public const int RpcCallCancelled = unchecked((int)0x8007071A);
    public const int RpcSecurityPackageError = unchecked((int)0x80070721);
    public const int RpcTimeout = unchecked((int)0x8001011F);
    public const int RpcDisconnected = unchecked((int)0x80010108);
    public const int RpcCallRejected = unchecked((int)0x80010001);
    public const int RpcServerCallRetryLater = unchecked((int)0x8001010A);
    public const int ServerExecFailure = unchecked((int)0x80080005);
    public const int ClassNotRegistered = unchecked((int)0x80040154);
    public const int InvalidClassString = unchecked((int)0x800401F3);
    public const int ModuleNotFound = unchecked((int)0x8007007E);
    public const int FileNotFound = unchecked((int)0x80070002);
    public const int CryptNotFound = unchecked((int)0x80092004);
    public const int TargetUnknown = unchecked((int)0x80090303);
    public const int LogonDenied = unchecked((int)0x8009030C);
    public const int NoAuthenticatingAuthority = unchecked((int)0x80090311);

    // The CA (certsrv.h, CERTSRV_E_*): the codes named here besides those of CaStatusCodes.
    public const int NoRequest = unchecked((int)0x80094002);
    public const int ServerSuspended = unchecked((int)0x80094006);
    public const int RoleConflict = unchecked((int)0x80094008);
    public const int EnrollDenied = unchecked((int)0x80094011);
    public const int AdminDeniedRequest = unchecked((int)0x80094014);
    public const int WeakSignatureOrKey = unchecked((int)0x80094016);
    public const int NoCertificateType = unchecked((int)0x80094801);
    public const int TemplateConflict = unchecked((int)0x80094802);
    public const int SignatureCount = unchecked((int)0x8009480A);
    public const int BadTemplateVersion = unchecked((int)0x80094807);
    public const int UnknownCertificateType = unchecked((int)0x80094813);

    /// <summary>The kind of an HRESULT.</summary>
    public static CaErrorKind Classify(int hresult) => hresult switch
    {
        CaStatusCodes.RestrictedOfficer => CaErrorKind.RestrictedOfficer,
        CaStatusCodes.AccessDenied or RoleConflict or EnrollDenied or RpcSecurityPackageError or TargetUnknown or LogonDenied
            or NoAuthenticatingAuthority => CaErrorKind.AccessDenied,
        CaStatusCodes.RpcServerUnavailable or RpcServerTooBusy or RpcCallFailed or RpcCallFailedDne or RpcUnknownInterface
            or EndpointNotRegistered or RpcDisconnected or RpcCallRejected or RpcServerCallRetryLater or ServerExecFailure
            or ServerSuspended => CaErrorKind.Unreachable,
        RpcTimeout or RpcCallCancelled => CaErrorKind.Timeout,
        ClassNotRegistered or InvalidClassString or ModuleNotFound => CaErrorKind.NotSupported,
        NoRequest or FileNotFound or CryptNotFound => CaErrorKind.NotFound,
        CaStatusCodes.TemplateDenied or CaStatusCodes.UnsupportedCertificateType or NoCertificateType or TemplateConflict
            or BadTemplateVersion or UnknownCertificateType => CaErrorKind.TemplateNotAvailable,
        AdminDeniedRequest or WeakSignatureOrKey => CaErrorKind.DeniedByPolicy,
        _ when IsPolicyModuleCode(hresult) => CaErrorKind.DeniedByPolicy,
        _ => CaErrorKind.CaError,
    };

    /// <summary>The exception of a failed COM call (value-free message, the code kept).</summary>
    public static CertificateAuthorityException Translate(Exception error) => Translate(error, call: null);

    /// <summary>
    /// The exception of a failed call of <paramref name="call"/>: an <c>E_ACCESSDENIED</c> of an officer action (approve, deny,
    /// revoke, unrevoke) is <see cref="CaErrorKind.NotOfficer"/> – the CA answers that when the caller lacks the role – and so is
    /// its <c>CERTSRV_E_RESTRICTEDOFFICER</c> (<c>0x80094009</c>), which there means that the CA's certificate manager
    /// restrictions do not let the caller manage this requester (the enrollment-agent restrictions of
    /// <see cref="CaErrorKind.RestrictedOfficer"/> concern a submit only). A
    /// <see cref="CertificateAuthorityException"/> passes unchanged; an <see cref="OperationCanceledException"/> becomes
    /// <see cref="CaErrorKind.Cancelled"/> (callers rethrow cancellations before they translate).
    /// </summary>
    public static CertificateAuthorityException Translate(Exception error, CaCall? call)
    {
        ArgumentNullException.ThrowIfNull(error);
        var inner = Unwrap(error);
        switch (inner)
        {
            case CertificateAuthorityException translated:
                return translated;
            case OperationCanceledException:
                return new CertificateAuthorityException(CaErrorKind.Cancelled);
            case PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException:
                return new CertificateAuthorityException(CaErrorKind.NotSupported);
            case RuntimeBinderException or FormatException or OverflowException:
                // A member the late-bound object does not have, or an answer that cannot be read: another version of the CA software.
                return new CertificateAuthorityException(CaErrorKind.CaError);
        }

        var hresult = inner.HResult;
        var kind = Classify(hresult);
        if ((hresult is CaStatusCodes.AccessDenied or CaStatusCodes.RestrictedOfficer) && IsOfficerCall(call))
        {
            kind = CaErrorKind.NotOfficer;
        }

        return new CertificateAuthorityException(kind, hresult == 0 ? null : hresult);
    }

    /// <summary>
    /// The CA refused the request itself – a <c>CERTSRV_E_*</c> or a crypto code (<c>0x80091000</c>–<c>0x80094FFF</c>) – rather
    /// than the transport failing: a submit that throws such a code is a <see cref="CaSubmitDisposition.Denied"/> or
    /// <see cref="CaSubmitDisposition.Error"/> result (the contract: a refused request is a result, not an exception).
    /// </summary>
    public static bool IsRequestRefusal(int hresult) => (uint)hresult is >= 0x80091000u and <= 0x80094FFFu;

    /// <summary>The exception behind reflection and task wrappers.</summary>
    internal static Exception Unwrap(Exception exception)
    {
        var current = exception;
        while (true)
        {
            switch (current)
            {
                case TargetInvocationException { InnerException: { } invoked }:
                    current = invoked;
                    continue;
                case AggregateException { InnerExceptions.Count: 1 } aggregate:
                    current = aggregate.InnerExceptions[0];
                    continue;
                default:
                    return current;
            }
        }
    }

    private static bool IsOfficerCall(CaCall? call) => call is CaCall.Approve or CaCall.Deny or CaCall.Revoke or CaCall.Unrevoke;

    /// <summary>The policy module's range <c>0x80094800</c>–<c>0x800948FF</c> (signatures, issuance policies, key length, SAN, …).</summary>
    private static bool IsPolicyModuleCode(int hresult) => (uint)hresult is >= 0x80094800u and <= 0x800948FFu;
}
