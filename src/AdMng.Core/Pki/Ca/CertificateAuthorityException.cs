using AdMng.Core.Directory;

namespace AdMng.Core.Pki.Ca;

/// <summary>Why a CA call failed (docs/dev/p-certificate-services.md 3.5; the UI shows a localized text per kind).</summary>
public enum CaErrorKind
{
    /// <summary>The CA host does not answer (name, route, the RPC endpoint mapper or the dynamic ports closed, the service stopped).</summary>
    Unreachable,

    /// <summary>The CA refused the caller (no <i>Certificate Service DCOM Access</i>, no <i>Read</i> or <i>Enroll</i> on the CA).</summary>
    AccessDenied,

    /// <summary>
    /// The action needs <i>Officer</i> (or <i>Administrator</i> for a CRL) and the operator is not one – or, for approve, deny,
    /// revoke and unrevoke, the CA's certificate manager restrictions do not let the operator manage this requester
    /// (<c>0x80094009</c> on an officer action).
    /// </summary>
    NotOfficer,

    /// <summary>
    /// <c>CERTSRV_E_RESTRICTEDOFFICER</c> (<c>0x80094009</c>) of a submit: the enrollment-agent restrictions refuse this agent,
    /// template and person (the same code of an officer action is <see cref="NotOfficer"/>).
    /// </summary>
    RestrictedOfficer,

    /// <summary>The policy module denied the request (the disposition message says why).</summary>
    DeniedByPolicy,

    /// <summary>The CA does not publish the template, or the template refuses the request (<c>CERTSRV_E_UNSUPPORTED_CERT_TYPE</c>, …).</summary>
    TemplateNotAvailable,

    /// <summary>The request ID or serial number is not in the CA database.</summary>
    NotFound,

    /// <summary>Another error of the CA (the status code is kept as a number).</summary>
    CaError,

    /// <summary>
    /// No answer within the client's call time-out, counted from the moment the call was queued on the client's worker: the call
    /// may still complete on the CA – unless the exception says it was never sent
    /// (<see cref="CertificateAuthorityException.NotSent"/>).
    /// </summary>
    Timeout,

    /// <summary>Cancelled on the client side – the CA may still have processed the call (a submit: <i>urząd mógł wystawić certyfikat</i>).</summary>
    Cancelled,

    /// <summary>Not possible here: not Windows, a simple-bind window, or a window whose credentials the transport cannot use (3.3).</summary>
    NotSupported,
}

/// <summary>
/// A failed CA call. The message is a fixed English text of the kind – never the CA, the host, the template, a person or a
/// serial (diagnostic logs stay value-free); the HRESULT is kept as a number in <see cref="StatusCode"/>.
/// </summary>
public sealed class CertificateAuthorityException : Exception
{
    public CertificateAuthorityException(CaErrorKind kind, int? statusCode = null, Exception? innerException = null)
        : base(DefaultMessage(kind), innerException)
    {
        Kind = kind;
        StatusCode = statusCode;
    }

    public CertificateAuthorityException()
        : this(CaErrorKind.CaError)
    {
    }

    public CertificateAuthorityException(string message)
        : base(message)
    {
        Kind = CaErrorKind.CaError;
    }

    public CertificateAuthorityException(string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = CaErrorKind.CaError;
    }

    public CaErrorKind Kind { get; }

    /// <summary>The HRESULT of the CA or the RPC layer, when one is known (shown as a number only).</summary>
    public int? StatusCode { get; }

    /// <summary>
    /// The call never left the client: it timed out (<see cref="CaErrorKind.Timeout"/>) while it waited in the worker's queue
    /// behind another call, and was removed without running (the rule of <see cref="ICertificateAuthoritySession"/>). A submit
    /// with this flag cannot have issued – the issuer leaves <c>IssuanceOutcome.MayHaveIssued</c> false. False, the default:
    /// the call may have reached the CA.
    /// </summary>
    public bool NotSent { get; init; }

    /// <summary>The fixed message of a kind (also the <c>ChangeResult.ErrorMessage</c> of a failed CA step).</summary>
    public static string DefaultMessage(CaErrorKind kind) => kind switch
    {
        CaErrorKind.Unreachable => "The certification authority does not answer.",
        CaErrorKind.AccessDenied => "The certification authority denied access.",
        CaErrorKind.NotOfficer => "The operation needs the certificate manager role on the certification authority for this requester.",
        CaErrorKind.RestrictedOfficer => "The enrollment agent restrictions of the certification authority do not allow this request.",
        CaErrorKind.DeniedByPolicy => "The certification authority denied the request.",
        CaErrorKind.TemplateNotAvailable => "The certification authority does not issue this template.",
        CaErrorKind.NotFound => "The request or certificate is not in the database of the certification authority.",
        CaErrorKind.Timeout => "The certification authority did not answer in time.",
        CaErrorKind.Cancelled => "Cancelled: the certification authority may have processed the request.",
        CaErrorKind.NotSupported => "The certification authority cannot be reached from this connection.",
        _ => "The certification authority reported an error.",
    };
}

/// <summary>The HRESULTs the classification and the tests name (3.3, 3.5); the CA client maps the rest.</summary>
public static class CaStatusCodes
{
    /// <summary><c>CERTSRV_E_RESTRICTEDOFFICER</c>.</summary>
    public const int RestrictedOfficer = unchecked((int)0x80094009);

    /// <summary><c>CERTSRV_E_UNSUPPORTED_CERT_TYPE</c>.</summary>
    public const int UnsupportedCertificateType = unchecked((int)0x80094800);

    /// <summary><c>CERTSRV_E_TEMPLATE_DENIED</c>.</summary>
    public const int TemplateDenied = unchecked((int)0x80094012);

    /// <summary><c>CERTSRV_E_BAD_REQUESTSTATUS</c>.</summary>
    public const int BadRequestStatus = unchecked((int)0x80094003);

    /// <summary><c>E_ACCESSDENIED</c>.</summary>
    public const int AccessDenied = unchecked((int)0x80070005);

    /// <summary><c>RPC_S_SERVER_UNAVAILABLE</c> as an HRESULT.</summary>
    public const int RpcServerUnavailable = unchecked((int)0x800706BA);

    /// <summary>The kind of a submit the CA refused (denied or in error) by its status code.</summary>
    public static CaErrorKind ClassifyRefusal(int statusCode, bool denied) => statusCode switch
    {
        RestrictedOfficer => CaErrorKind.RestrictedOfficer,
        UnsupportedCertificateType or TemplateDenied => CaErrorKind.TemplateNotAvailable,
        AccessDenied => CaErrorKind.AccessDenied,
        _ => denied ? CaErrorKind.DeniedByPolicy : CaErrorKind.CaError,
    };

    /// <summary>The <see cref="DirectoryErrorKind"/> a CA error is reported with in a <c>ChangeResult</c> (the CA kind is kept beside it).</summary>
    public static DirectoryErrorKind ToDirectoryErrorKind(CaErrorKind kind) => kind switch
    {
        CaErrorKind.Unreachable => DirectoryErrorKind.ServerUnavailable,
        CaErrorKind.AccessDenied or CaErrorKind.NotOfficer or CaErrorKind.RestrictedOfficer => DirectoryErrorKind.AccessDenied,
        CaErrorKind.DeniedByPolicy or CaErrorKind.TemplateNotAvailable => DirectoryErrorKind.UnwillingToPerform,
        CaErrorKind.NotFound => DirectoryErrorKind.NoSuchObject,
        CaErrorKind.Timeout => DirectoryErrorKind.Timeout,
        CaErrorKind.Cancelled => DirectoryErrorKind.Cancelled,
        _ => DirectoryErrorKind.Unknown,
    };
}
