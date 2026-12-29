using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Errors;

/// <summary>
/// Turns exceptions, directory error kinds and validation issues into localized, operator friendly messages.
/// Raw server diagnostics are never shown alone - they are appended as a detail when they add information.
/// </summary>
public sealed class ErrorTranslator(ILocalizer localizer)
{
    // Win32 sub-codes from AD bind / operation diagnostics ("data 775", "0000052D").
    private const int UserNotFound = 0x525;
    private const int LogonFailure = 0x52E;
    private const int InvalidLogonHours = 0x530;
    private const int InvalidWorkstation = 0x531;
    private const int PasswordExpired = 0x532;
    private const int AccountDisabled = 0x533;
    private const int AccountExpired = 0x701;
    private const int MustChangePassword = 0x773;
    private const int AccountLockedOut = 0x775;
    private const int PasswordRestriction = 0x52D;

    /// <summary>Message for any exception (directory errors, cancellation, file errors, unexpected failures).</summary>
    public string Translate(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            DirectoryException de => Translate(de.Kind, de.Win32Error),
            SessionEndedException => localizer[L.WindowSession.Ended],
            InvalidOperationException { Message: IssuanceService.RequestNotHeldMessage } => localizer[L.CertificatesIssue.RequestNotHeld],
            InvalidOperationException { Message: IssuanceService.KeyNotHeldMessage } => localizer[L.CertificatesIssue.KeyNotHeld],
            PowerShell.PowerShellPolicyUnreadableException pe => localizer.Format(
                pe.Place switch
                {
                    PowerShell.PowerShellPolicyPlace.ConfigFile => L.PowerShellStatus.PolicyFileUnreadable,
                    PowerShell.PowerShellPolicyPlace.SwitchValue => L.PowerShellStatus.PolicySwitchUnreadable,
                    _ => L.PowerShellStatus.PolicyKeyUnreadable,
                },
                pe.Location),
            OperationCanceledException => localizer[L.Errors.Cancelled],
            TimeoutException => localizer.ErrorKindName(DirectoryErrorKind.Timeout),
            CertificateAuthorityException ce => TranslateCa(ce.Kind, ce.StatusCode),
            KeyFileException ke => TranslateKeyFile(ke.Kind),
            UnauthorizedAccessException or IOException => localizer.Format(L.Errors.File, exception.Message),
            AggregateException { InnerExceptions.Count: 1 } ae => Translate(ae.InnerExceptions[0]),
            _ => localizer.Format(L.Errors.Unexpected, exception.Message),
        };
    }

    /// <summary>Message for an error kind, refined by the Win32 detail when AD provided one.</summary>
    public string Translate(DirectoryErrorKind kind, int? win32Error = null) => win32Error switch
    {
        AccountLockedOut => localizer[L.Errors.AccountLockedOut],
        AccountDisabled => localizer[L.Errors.AccountDisabled],
        AccountExpired => localizer[L.Errors.AccountExpired],
        PasswordExpired => localizer[L.Errors.PasswordExpired],
        MustChangePassword => localizer[L.Errors.MustChangePassword],
        InvalidLogonHours => localizer[L.Errors.InvalidLogonHours],
        InvalidWorkstation => localizer[L.Errors.InvalidWorkstation],
        PasswordRestriction => localizer.ErrorKindName(DirectoryErrorKind.PasswordPolicy),
        UserNotFound or LogonFailure => localizer.ErrorKindName(DirectoryErrorKind.InvalidCredentials),
        _ => localizer.ErrorKindName(kind),
    };

    /// <summary>Message for a failed step of a batch (<see cref="ChangeResult.ErrorKind"/> + <see cref="ChangeResult.ErrorMessage"/>).</summary>
    /// <remarks>
    /// A compare-and-swap failure (<see cref="BatchExecutor.ConflictMessagePrefix"/>: the value was changed by
    /// somebody else after the preview) is reported as such, not as the raw LDAP error (noSuchAttribute...); so is a
    /// restore skipped because its parent container was not restored (<see cref="BatchExecutor.ParentNotRestoredMessage"/>). The
    /// fixed messages of the CA steps (the files not written, no answer, not attempted, the program's own issuance failures, the CA
    /// errors) are translated too, so that no caller shows their English (3.14.1).
    /// </remarks>
    public string TranslateFailure(DirectoryErrorKind? kind, string? errorMessage)
    {
        if (errorMessage is not null && errorMessage.StartsWith(BatchExecutor.ConflictMessagePrefix, StringComparison.Ordinal))
        {
            return localizer[L.Errors.Conflict];
        }

        if (string.Equals(errorMessage, BatchExecutor.ParentNotRestoredMessage, StringComparison.Ordinal))
        {
            return localizer[L.Errors.ParentNotRestored];
        }

        if (string.Equals(errorMessage, BatchExecutor.ParentEntryKeptMessage, StringComparison.Ordinal))
        {
            return localizer[L.PermissionOptions.ParentEntryKept];
        }

        if (errorMessage is not null && TranslateCaStepMessage(errorMessage) is { } step)
        {
            return step;
        }

        if (kind is null or DirectoryErrorKind.Unknown)
        {
            return string.IsNullOrWhiteSpace(errorMessage)
                ? localizer.ErrorKindName(DirectoryErrorKind.Unknown)
                : localizer.Format(L.Errors.Unexpected, errorMessage);
        }

        var win32 = DirectoryException.ParseWin32Error(errorMessage);
        return Translate(kind.Value, win32);
    }

    /// <summary>
    /// Message for a failed connection attempt: the error plus a hint how to fix it (credentials, network,
    /// LDAP signing policy, account state).
    /// </summary>
    public string TranslateConnectError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = Translate(exception);
        return ConnectHint(exception) is { } hint ? $"{message}{Environment.NewLine}{hint}" : message;
    }

    /// <summary>
    /// The hint of <see cref="TranslateConnectError"/> alone - what to do about a failed connection attempt - or null
    /// when there is none: a status line says <see cref="Translate(Exception)"/> as the reason and this as the next step.
    /// </summary>
    public string? ConnectHint(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is DirectoryException de && HintFor(de) is { } hint ? localizer[hint] : null;
    }

    /// <summary>
    /// Localized validation issue text. The issues of the certificate planners (<see cref="KeyFileIssueCodes"/>,
    /// <see cref="CaIssueCodes"/>; docs/dev/p-certificate-services.md 3.14.1) carry enum names as their argument – a template blocker,
    /// a path or password problem, the agent certificate's state, a key-file error, a CA role or the CA client's state – which are
    /// shown in the UI language.
    /// </summary>
    public string TranslateIssue(ValidationIssue issue, ISchemaCatalog? schema = null)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (issue.Arguments.Count > 0 && CertificateArgumentKey(issue.Code, issue.Arguments[0]) is { } argumentKey && localizer.Contains(argumentKey)
            && localizer.Contains(DisplayNames.IssueKey(issue.Code)))
        {
            return localizer.Format(DisplayNames.IssueKey(issue.Code), [localizer[argumentKey], .. issue.Arguments.Skip(1)]);
        }

        return localizer.IssueText(issue, schema);
    }

    /// <summary>
    /// A CA error (docs/dev/p-certificate-services.md 3.5): the text of its kind – <see cref="CaErrorKind.NotOfficer"/> says that the
    /// role is missing or the CA's certificate manager restrictions exclude this requester (3.14.1) – with the status code of an
    /// unclassified error.
    /// </summary>
    public string TranslateCa(CaErrorKind kind, int? statusCode = null)
    {
        var text = localizer[L.CertificatesCa.ErrorKey(kind)];
        return kind == CaErrorKind.CaError && statusCode is { } code and not 0
            ? localizer.Format(L.CertificatesCa.ErrorWithCode, text, "0x" + code.ToString("X8", CultureInfo.InvariantCulture))
            : text;
    }

    /// <summary>Why a key file or folder could not be read or written (no path – the row names the person).</summary>
    public string TranslateKeyFile(KeyFileErrorKind kind) => localizer[L.CertificatesIssue.KeyFileErrorKey(kind)];

    /// <summary>Why an issuance failed on the program's side (3.14.1: never a CA error).</summary>
    public string TranslateIssuanceFailure(IssuanceFailure failure) => localizer[L.CertificatesIssue.FailureKey(failure)];

    /// <summary>
    /// What an issuance that did not end as issued says on its result row (3.3, <i>Pending, cancelled and failed requests</i>): the
    /// pending or <i>wystawiony – nie odebrano</i> state, the CA's answer of a denied or failed request, the program's own failure,
    /// <i>urząd mógł wystawić certyfikat</i>, the files not written and why. Empty for an issued one.
    /// </summary>
    public string TranslateIssuance(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Status switch
        {
            IssuanceStatus.Issued => string.Empty,
            IssuanceStatus.Pending when outcome.Error is { } error => TranslateCa(error),
            IssuanceStatus.Pending => localizer[outcome.IssuedNotRetrieved ? L.CertificatesIssue.IssuedNotRetrieved : L.CertificatesIssue.StatusKey(IssuanceStatus.Pending)],
            IssuanceStatus.FilesNotWritten => KeyFilesNotWritten(outcome.Files),
            _ when outcome.MayHaveIssued => localizer[L.CertificatesIssue.MayHaveIssued],
            IssuanceStatus.Failed when outcome is { Error: null, Failure: { } failure } => TranslateIssuanceFailure(failure),
            _ when outcome.Error is { } error => TranslateCa(error, outcome.Submit?.StatusCode),
            _ => localizer[L.CertificatesIssue.StatusKey(outcome.Status)],
        };
    }

    /// <summary>
    /// The message of a failed CA step of a plan (<see cref="ChangeResult.CertificateAuthority"/>; 3.12): the files not written, a
    /// submit without an answer, a revocation whose issuance issued nothing, the program's own issuance failure
    /// (<see cref="BatchExecutor.IssuanceFailureMessage"/>), else the CA error of the step – never the CA's raw English text.
    /// </summary>
    public string TranslateCaFailure(ChangeResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var outcome = result.CertificateAuthority;
        if (string.Equals(result.ErrorMessage, BatchExecutor.KeyFilesNotWrittenMessage, StringComparison.Ordinal))
        {
            return KeyFilesNotWritten(outcome?.Issuance?.Files);
        }

        if (string.Equals(result.ErrorMessage, BatchExecutor.CertificateMayHaveBeenIssuedMessage, StringComparison.Ordinal))
        {
            return localizer[L.CertificatesIssue.MayHaveIssued];
        }

        if (string.Equals(result.ErrorMessage, BatchExecutor.NotAfterIssuanceMessage, StringComparison.Ordinal))
        {
            return localizer[L.CertificatesIssue.NotAfterIssuance];
        }

        if (string.Equals(result.ErrorMessage, BatchExecutor.ServerRequestPendingMessage, StringComparison.Ordinal))
        {
            return localizer[L.CertificatesRequest.FailureServerPending];
        }

        if (string.Equals(result.ErrorMessage, BatchExecutor.PfxNotWrittenMessage, StringComparison.Ordinal))
        {
            return TranslatePfxNotWritten(outcome?.ServerCertificate?.File);
        }

        if (outcome?.Issuance is { Error: null, Failure: { } failure })
        {
            return TranslateIssuanceFailure(failure);
        }

        if (outcome?.ServerCertificate is { Error: null, Failure: { } serverFailure } server)
        {
            return serverFailure == ServerCertificateFailure.FileNotWritable && server.File?.Error is { } why
                ? localizer.Format(L.CertificatesRequest.FailureFileNotWritableBecause, TranslateKeyFile(why))
                : localizer[L.CertificatesRequest.FailureKey(serverFailure)];
        }

        return outcome?.Error is { } error ? TranslateCa(error, outcome.StatusCode) : TranslateFailure(result.ErrorKind, result.ErrorMessage);
    }

    /// <summary>A server certificate issued whose <c>.pfx</c> was not written (P2b), with why when the write said it.</summary>
    public string TranslatePfxNotWritten(KeyFileWriteOutcome? file) => file?.Error is { } error
        ? localizer.Format(L.CertificatesRequest.FailurePfxNotWrittenBecause, TranslateKeyFile(error))
        : localizer[L.CertificatesRequest.FailurePfxNotWritten];

    /// <summary>The text of a fixed message of a CA step (<c>BatchExecutor</c> and the CA exception), null for any other message.</summary>
    private string? TranslateCaStepMessage(string message)
    {
        var key = message switch
        {
            BatchExecutor.KeyFilesNotWrittenMessage => L.CertificatesIssue.KeyFilesNotWritten,
            BatchExecutor.CertificateMayHaveBeenIssuedMessage => L.CertificatesIssue.MayHaveIssued,
            BatchExecutor.NotAfterIssuanceMessage => L.CertificatesIssue.NotAfterIssuance,
            BatchExecutor.ServerRequestPendingMessage => L.CertificatesRequest.FailureServerPending,
            BatchExecutor.PfxNotWrittenMessage => L.CertificatesRequest.FailurePfxNotWritten,
            _ => null,
        };
        if (key is not null)
        {
            return localizer[key];
        }

        foreach (var failure in Enum.GetValues<IssuanceFailure>())
        {
            if (string.Equals(message, BatchExecutor.IssuanceFailureMessage(failure), StringComparison.Ordinal))
            {
                return TranslateIssuanceFailure(failure);
            }
        }

        foreach (var failure in Enum.GetValues<ServerCertificateFailure>())
        {
            if (string.Equals(message, BatchExecutor.ServerCertificateFailureMessage(failure), StringComparison.Ordinal))
            {
                return localizer[L.CertificatesRequest.FailureKey(failure)];
            }
        }

        foreach (var kind in Enum.GetValues<CaErrorKind>())
        {
            if (string.Equals(message, CertificateAuthorityException.DefaultMessage(kind), StringComparison.Ordinal))
            {
                return TranslateCa(kind);
            }
        }

        return null;
    }

    /// <summary>
    /// The resource key of the localized first argument of a certificate planner's issue, or null when the code has none (the domain
    /// of <c>KeyFileOtherDomain</c> and the finding code of <c>KeyFileTemplateFinding</c> are shown as they are).
    /// </summary>
    private static string? CertificateArgumentKey(string code, string argument) => code switch
    {
        KeyFileIssueCodes.TemplateNotUsable when Enum.TryParse<SigningTemplateBlocker>(argument, out var blocker) => L.CertificatesIssue.BlockerKey(blocker),
        KeyFileIssueCodes.InvalidName when Enum.TryParse<KeyFilePathProblem>(argument, out var problem) => L.CertificatesIssue.PathProblemKey(problem),
        KeyFileIssueCodes.AgentNotUsable => L.CertificatesIssue.AgentProblemKey(argument),
        KeyFileIssueCodes.TypedPasswordRefused => L.CertificatesIssue.PasswordProblemKey(argument),
        RequestIssueCodes.PfxPathInvalid when Enum.TryParse<KeyFilePathProblem>(argument, out var path) => L.CertificatesIssue.PathProblemKey(path),
        RequestIssueCodes.PfxFolderNotWritable when Enum.TryParse<KeyFileErrorKind>(argument, out var write) => L.CertificatesIssue.KeyFileErrorKey(write),
        KeyFileIssueCodes.FolderUnreadable when Enum.TryParse<KeyFileErrorKind>(argument, out var kind) => L.CertificatesIssue.KeyFileErrorKey(kind),
        CaIssueCodes.RoleMissing when Enum.TryParse<CaRoles>(argument, out var role) => L.CertificatesCa.RoleKey(role),
        CaIssueCodes.Unavailable when Enum.TryParse<CaClientState>(argument, out var state) => L.CertificatesCa.ClientStateKey(state),
        _ => null,
    };

    private string KeyFilesNotWritten(KeyFileWriteOutcome? files) =>
        files?.OwnerMismatch is not null ? localizer[L.CertificatesIssue.KeyFilesOwnerMismatch]
        : files?.Error is { } error ? localizer.Format(L.CertificatesIssue.KeyFilesNotWrittenBecause, TranslateKeyFile(error))
        : localizer[L.CertificatesIssue.KeyFilesNotWritten];

    private static string? HintFor(DirectoryException exception) => exception.Win32Error switch
    {
        AccountLockedOut or AccountDisabled or AccountExpired or InvalidLogonHours or InvalidWorkstation => L.Hints.AccountRestriction,
        PasswordExpired or MustChangePassword => L.Hints.ChangePassword,
        _ => exception.Kind switch
        {
            DirectoryErrorKind.InvalidCredentials => L.Hints.InvalidCredentials,
            DirectoryErrorKind.AccountRestriction => L.Hints.AccountRestriction,
            DirectoryErrorKind.ServerUnavailable or DirectoryErrorKind.Timeout => L.Hints.ServerUnavailable,
            DirectoryErrorKind.StrongAuthRequired => L.Hints.StrongAuthRequired,
            DirectoryErrorKind.UnwillingToPerform => L.Hints.UnwillingToPerform,
            _ => null,
        },
    };
}
