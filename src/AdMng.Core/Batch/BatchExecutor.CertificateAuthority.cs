using System.Globalization;
using AdMng.Core.Audit;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using Microsoft.Extensions.Logging;

namespace AdMng.Core.Batch;

/// <summary>
/// CA steps of the executor (docs/dev/p-certificate-services.md 3.5; the pattern of the SYSVOL steps): one session per CA and
/// run, opened at the CA's first step through the optional <see cref="ICertificateAuthorityClient"/> and closed when the run
/// ends, also after an unexpected failure (rule 4: DCOM/RPC only to the CA the plan names). CA calls are never retried (a submit
/// is not idempotent) and are <b>never cancelled by Stop</b>: they get <see cref="CancellationToken.None"/>, like the directory
/// requests, so Stop takes effect between objects – between people – and never drops the key of a certificate the CA may have
/// issued; a CA call that gets no answer ends through the client's own call time-out (<see cref="CaErrorKind.Timeout"/>).
/// <see cref="ChangeAction.IssueCertificate"/> runs the optional <see cref="ICertificateIssuer"/>; a pending issuance is a
/// success of the step, and the object's <see cref="CertificateAuthorityChange.AfterIssuance"/> revocation is then
/// <see cref="CaStepOutcome.Deferred"/>. <see cref="ChangeAction.SubmitCertificateRequest"/> (P2b,
/// docs/dev/p2b-certificate-issuance.md 6) submits the request of a file (issued and pending are successes; an issued
/// certificate that did not come back is retrieved once) or runs the optional <see cref="IServerCertificateIssuer"/> (only an
/// issued certificate with its <c>.pfx</c> written is a success). A CA step never throws: an exception the client or the issuer did not translate is a
/// failed step (<see cref="CaErrorKind.CaError"/>, logged value-free), so the outcomes of the people already issued in the run
/// are always returned. Every step is audited with the CA's configuration string as <c>Server</c> – never a key, a password or
/// file content.
/// </summary>
public sealed partial class BatchExecutor
{
    /// <summary>
    /// Message of an issuance whose submit got no answer – cancelled on the client side or timed out – and may have reached the CA
    /// (<see cref="IssuanceOutcome.MayHaveIssued"/>: <i>urząd mógł wystawić certyfikat</i>).
    /// </summary>
    public const string CertificateMayHaveBeenIssuedMessage = "No answer to the request: the certification authority may have issued the certificate.";

    /// <summary>Message of an issuance whose certificate was issued but whose key files were not written (the key is held).</summary>
    public const string KeyFilesNotWrittenMessage = "The certificate was issued, but its key files were not written.";

    /// <summary>Message of an <see cref="CertificateAuthorityChange.AfterIssuance"/> step whose object issued nothing.</summary>
    public const string NotAfterIssuanceMessage = "Not attempted: the new certificate was not issued.";

    /// <summary>Message of a server certificate the CA holds for approval: its key is dropped.</summary>
    public const string ServerRequestPendingMessage =
        "The certification authority holds the request for approval; the key was dropped, so deny the request.";

    /// <summary>Message of a server certificate issued but whose <c>.pfx</c> was not written.</summary>
    public const string PfxNotWrittenMessage = "The certificate was issued, but its .pfx file was not written.";

    /// <summary>The value-free message of a server certificate that failed on the program's side.</summary>
    public static string ServerCertificateFailureMessage(ServerCertificateFailure failure) => failure switch
    {
        ServerCertificateFailure.FileNotWritable => "The request was not sent: the chosen file cannot be written.",
        ServerCertificateFailure.RequestNotBuilt => "The request was not sent: the key or the request could not be built.",
        ServerCertificateFailure.CertificateNotRetrieved => "The certificate was issued but not returned; revoke it on the certification authority.",
        ServerCertificateFailure.CertificateUnusable => "The certification authority returned a certificate that is not of the generated key; no file was written.",
        _ => "The issuance failed.",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "CA step {Action} failed: {ErrorKind}")]
    private static partial void LogCaStepFailed(ILogger logger, ChangeAction action, CaErrorKind errorKind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Issuance step failed on the program's side: {Failure}")]
    private static partial void LogIssuanceFailed(ILogger logger, IssuanceFailure failure);

    /// <summary>
    /// The value-free message of an issuance that failed on the program's side (<see cref="IssuanceOutcome.Failure"/>, with no CA
    /// error): the step's error message and the audit's error. Every failure but <see cref="IssuanceFailure.CertificateUnusable"/>
    /// stops before the submit, so the message says the request was not sent – never that the CA reported an error.
    /// </summary>
    public static string IssuanceFailureMessage(IssuanceFailure failure) => failure switch
    {
        IssuanceFailure.RequesterUnknown => "The request was not sent: the NetBIOS name of the person's domain is not known.",
        IssuanceFailure.AgentNotFound => "The request was not sent: the enrollment-agent certificate is no longer in the certificate store.",
        IssuanceFailure.AgentKeyUnusable => "The request was not sent: the enrollment-agent certificate's key could not sign it.",
        IssuanceFailure.RequestNotBuilt => "The request was not sent: the key or the request could not be built.",
        IssuanceFailure.CertificateUnusable => "The certification authority returned a certificate that is not of the generated key; no key files were written.",
        _ => "The issuance failed.",
    };

    private sealed partial class Run
    {
        private readonly Lock _caGate = new();
        private readonly Dictionary<CaTarget, Task<ICertificateAuthoritySession>> _caSessions = [];
        private readonly Dictionary<ObjectPlan, IssuanceOutcome> _issuances = new(ReferenceEqualityComparer.Instance);

        /// <summary>One CA step (see the type's summary: no stop token, never throws).</summary>
        private async Task<StepOutcome> CertificateAuthorityStepAsync(ObjectPlan objectPlan, PlannedChange change)
        {
            if (change.CertificateAuthority is not { } ca)
            {
                return Invalid(change, "The CA step names no CA.");
            }

            if (ca.AfterIssuance)
            {
                IssuanceOutcome? issued;
                lock (_caGate)
                {
                    _issuances.TryGetValue(objectPlan, out issued);
                }

                if (issued is { Status: IssuanceStatus.Pending })
                {
                    return new StepOutcome(new ChangeResult(change, true) { CertificateAuthority = new CaStepOutcome { Deferred = true } }, null, false);
                }

                if (issued is not { Status: IssuanceStatus.Issued })
                {
                    return Invalid(change, NotAfterIssuanceMessage);
                }
            }

            if (MissingData(change, ca) is { } missing)
            {
                return Invalid(change, missing);
            }

            if (_owner._caClient is null
                || (change.Action == ChangeAction.IssueCertificate && _owner._issuer is null)
                || (ca.Request is { Kind: CertificateRequestKind.ServerKey } && _owner._serverIssuer is null))
            {
                return CaFailure(change, new CertificateAuthorityException(CaErrorKind.NotSupported));
            }

            try
            {
                var session = await OpenCaAsync(ca.Ca).ConfigureAwait(false);
                if (change.Action == ChangeAction.IssueCertificate)
                {
                    var outcome = await IssueAsync(session, change, ca.Issuance!).ConfigureAwait(false);
                    lock (_caGate)
                    {
                        _issuances[objectPlan] = outcome;
                    }

                    return FromIssuance(change, outcome);
                }

                if (change.Action == ChangeAction.SubmitCertificateRequest)
                {
                    return ca.Request!.Kind == CertificateRequestKind.ServerKey
                        ? await IssueServerAsync(session, change, ca.Request).ConfigureAwait(false)
                        : await SubmitRequestAsync(session, change, ca.Request).ConfigureAwait(false);
                }

                var result = await CaActionAsync(session, change, ca, CancellationToken.None).ConfigureAwait(false);
                return new StepOutcome(new ChangeResult(change, true) { CertificateAuthority = result }, null, false);
            }
            catch (CertificateAuthorityException ex)
            {
                return CaFailure(change, ex, ex.Kind == CaErrorKind.Cancelled);
            }
            catch (OperationCanceledException)
            {
                // Not the run's Stop (the calls get no token): the client or the issuer gave up on its own, e.g. while closing.
                return CaFailure(change, new CertificateAuthorityException(CaErrorKind.Cancelled), cancelled: true);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // An exception the client or the issuer did not translate (a COM or cast error of the late binding, a file error):
                // a failed step, never a failed run – the outcomes of the people already issued must reach the caller.
                if (_owner._logger is { } logger)
                {
                    LogUnexpected(logger, ex.GetType().FullName ?? ex.GetType().Name, change.Action, ex.StackTrace);
                }

                return CaFailure(change, new CertificateAuthorityException(CaErrorKind.CaError));
            }
        }

        /// <summary>What a step lacks to be sent (a planner error), or null.</summary>
        private static string? MissingData(PlannedChange change, CertificateAuthorityChange ca) => change.Action switch
        {
            ChangeAction.IssueCertificate when ca.Issuance is null => "The issuance step has no specification.",
            ChangeAction.IssueCertificate when ca.Issuance.Ca != ca.Ca => "The issuance step names two certification authorities.",
            ChangeAction.IssueCertificate when change.Password is not null
                && KeyFilePassword.Check(change.Password) != KeyFilePasswordProblem.None => "The typed key-file password is not acceptable.",
            ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest when ca.RequestId is null => "The CA step names no request.",
            ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate when string.IsNullOrEmpty(ca.SerialNumber) => "The CA step names no certificate.",
            ChangeAction.SubmitCertificateRequest => MissingRequestData(change, ca),
            _ => null,
        };

        private static string? MissingRequestData(PlannedChange change, CertificateAuthorityChange ca) => ca.Request switch
        {
            null => "The request step has no specification.",
            { } request when request.Ca != ca.Ca => "The request step names two certification authorities.",
            { Kind: CertificateRequestKind.FromFile, Pkcs10: null or { Length: 0 } } => "The request step holds no request.",
            { Kind: CertificateRequestKind.ServerKey } request when string.IsNullOrEmpty(request.PfxPath) => "The request step names no .pfx file.",
            { Kind: CertificateRequestKind.ServerKey } when change.Password is null
                || KeyFilePassword.Check(change.Password) != KeyFilePasswordProblem.None => "The typed .pfx password is not acceptable.",
            _ => null,
        };

        /// <summary>
        /// The run's session to <paramref name="target"/> (one per CA; a failed connect is remembered for the run, a cancelled one is
        /// not – whether the client reports it as <see cref="OperationCanceledException"/>, as <see cref="ICertificateAuthorityClient"/>
        /// asks, or as a <see cref="CaErrorKind.Cancelled"/> failure).
        /// </summary>
        private Task<ICertificateAuthoritySession> OpenCaAsync(CaTarget target)
        {
            lock (_caGate)
            {
                if (!_caSessions.TryGetValue(target, out var task) || task.IsCanceled
                    || (task.IsFaulted && task.Exception?.InnerException is CertificateAuthorityException { Kind: CaErrorKind.Cancelled }))
                {
                    task = Connect(target);
                    _caSessions[target] = task;
                }

                return task;
            }
        }

        /// <summary>
        /// The client's connect as a task, also when the client throws instead of returning a faulted task: a failure is then a
        /// faulted task (remembered for the run like any failed connect), a cancellation a cancelled one (tried again).
        /// </summary>
        private Task<ICertificateAuthoritySession> Connect(CaTarget target)
        {
            try
            {
                return _owner._caClient!.ConnectAsync(target, _session, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                var cancelled = new TaskCompletionSource<ICertificateAuthoritySession>();
                cancelled.SetCanceled();
                return cancelled.Task;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return Task.FromException<ICertificateAuthoritySession>(ex);
            }
        }

        /// <summary>Closes the run's CA sessions (failed connects have nothing to close).</summary>
        private async Task CloseCertificateAuthoritiesAsync()
        {
            Task<ICertificateAuthoritySession>[] sessions;
            lock (_caGate)
            {
                sessions = [.. _caSessions.Values];
                _caSessions.Clear();
            }

            foreach (var task in sessions)
            {
                try
                {
                    var session = await task.ConfigureAwait(false);
                    await session.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // A failed or cancelled connect, or a session that fails to close: the run's results stand.
                }
            }
        }

        /// <summary>
        /// The issuance of one person: the typed password copied for the call and cleared after it (the issuer keeps its own sealing
        /// copy where it must outlive the call); no progress (the run reports <see cref="BatchProgress"/> per person) and no token.
        /// </summary>
        private async Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession session, PlannedChange change, KeyFileIssuance issuance)
        {
            using var typed = change.Password is null ? null : KeyFilePassword.FromTyped(change.Password);
            return await _owner._issuer!.IssueAsync(session, issuance, typed, null, CancellationToken.None).ConfigureAwait(false);
        }

        /// <summary>
        /// The step's result of an issuance: issued (files written) and pending are successes; a failure on the program's side
        /// (<see cref="IssuanceOutcome.Failure"/>) is reported with <see cref="IssuanceFailureMessage"/> and no CA error kind.
        /// </summary>
        private StepOutcome FromIssuance(PlannedChange change, IssuanceOutcome outcome)
        {
            var step = new CaStepOutcome
            {
                Error = outcome.Error,
                StatusCode = outcome.Submit is { StatusCode: not 0 } submit ? submit.StatusCode : null,
                RequestId = outcome.Submit?.RequestId is > 0 and var id ? id : null,
                Disposition = outcome.Submit?.Disposition,
                SerialNumber = outcome.Certificate?.SerialNumber,
                Issuance = outcome,
            };
            switch (outcome.Status)
            {
                case IssuanceStatus.Issued or IssuanceStatus.Pending:
                    return new StepOutcome(new ChangeResult(change, true) { CertificateAuthority = step }, null, false);
                case IssuanceStatus.FilesNotWritten:
                    return new StepOutcome(
                        new ChangeResult(change, false, DirectoryErrorKind.Unknown, KeyFilesNotWrittenMessage) { CertificateAuthority = step }, null, false);
                case IssuanceStatus.Cancelled:
                    return new StepOutcome(
                        new ChangeResult(change, false, DirectoryErrorKind.Cancelled,
                            outcome.MayHaveIssued ? CertificateMayHaveBeenIssuedMessage : CertificateAuthorityException.DefaultMessage(CaErrorKind.Cancelled))
                        {
                            CertificateAuthority = step with { Error = CaErrorKind.Cancelled },
                        },
                        null,
                        true);
                case IssuanceStatus.Failed when outcome is { Error: null, Failure: { } failure }:
                    // The program's own failure (no agent certificate, a key that cannot sign, …): the CA was not asked, or answered
                    // with a certificate that could not be sealed – the step, the log and the audit do not report a CA error.
                    if (_owner._logger is { } logger)
                    {
                        LogIssuanceFailed(logger, failure);
                    }

                    return new StepOutcome(
                        new ChangeResult(change, false, DirectoryErrorKind.Unknown, IssuanceFailureMessage(failure)) { CertificateAuthority = step },
                        null,
                        false);
                default:
                    var kind = outcome.Error ?? CaErrorKind.CaError;
                    LogFailure(change.Action, kind);
                    return new StepOutcome(
                        new ChangeResult(
                            change,
                            false,
                            CaStatusCodes.ToDirectoryErrorKind(kind),
                            outcome.MayHaveIssued ? CertificateMayHaveBeenIssuedMessage : CertificateAuthorityException.DefaultMessage(kind))
                        {
                            CertificateAuthority = step with { Error = kind },
                        },
                        null,
                        false);
            }
        }

        /// <summary>
        /// A request from a file (docs/dev/p2b-certificate-issuance.md 6): one submit with <c>CertificateTemplate:&lt;cn&gt;</c>;
        /// an issued answer without its certificate gets one retrieve. Issued and pending are successes; a submit that got no
        /// answer says the CA may have issued.
        /// </summary>
        private async Task<StepOutcome> SubmitRequestAsync(ICertificateAuthoritySession session, PlannedChange change, CertificateRequestStep request)
        {
            CaSubmitResult submit;
            try
            {
                submit = await session.SubmitAsync(
                    new CaSubmitRequest(request.Pkcs10!, CaRequestFormat.Pkcs10) { Attributes = request.SubmitAttributes },
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (CertificateAuthorityException ex) when (ex is { Kind: CaErrorKind.Timeout or CaErrorKind.Cancelled, NotSent: false })
            {
                return NoAnswer(change, ex.Kind);
            }
            catch (OperationCanceledException)
            {
                return NoAnswer(change, CaErrorKind.Cancelled);
            }

            var step = new CaStepOutcome
            {
                RequestId = submit.RequestId > 0 ? submit.RequestId : null,
                Disposition = submit.Disposition,
                StatusCode = submit.StatusCode != 0 ? submit.StatusCode : null,
                DispositionMessage = submit.DispositionMessage,
            };
            switch (submit.Disposition)
            {
                case CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand:
                    var der = submit.CertificateDer ?? await RetrieveIssuedAsync(session, submit.RequestId).ConfigureAwait(false);
                    return new StepOutcome(
                        new ChangeResult(change, true)
                        {
                            CertificateAuthority = step with
                            {
                                CertificateDer = der,
                                SerialNumber = der is null ? null : CertificateSummary.Of(der)?.SerialNumber,
                            },
                        },
                        null,
                        false);
                case CaSubmitDisposition.UnderSubmission:
                    return new StepOutcome(new ChangeResult(change, true) { CertificateAuthority = step }, null, false);
                default:
                    var kind = CaStatusCodes.ClassifyRefusal(submit.StatusCode, submit.Disposition == CaSubmitDisposition.Denied);
                    LogFailure(change.Action, kind);
                    return new StepOutcome(
                        new ChangeResult(change, false, CaStatusCodes.ToDirectoryErrorKind(kind), CertificateAuthorityException.DefaultMessage(kind))
                        {
                            CertificateAuthority = step with { Error = kind },
                        },
                        null,
                        false);
            }
        }

        private StepOutcome NoAnswer(PlannedChange change, CaErrorKind kind)
        {
            LogFailure(change.Action, kind);
            return new StepOutcome(
                new ChangeResult(change, false, CaStatusCodes.ToDirectoryErrorKind(kind), CertificateMayHaveBeenIssuedMessage)
                {
                    CertificateAuthority = new CaStepOutcome { Error = kind },
                },
                null,
                kind == CaErrorKind.Cancelled);
        }

        /// <summary>The certificate of a request the CA reported issued without returning it; null when it still did not come.</summary>
        private static async Task<byte[]?> RetrieveIssuedAsync(ICertificateAuthoritySession session, int requestId)
        {
            if (requestId <= 0)
            {
                return null;
            }

            try
            {
                var retrieved = await session.RetrieveAsync(requestId, CancellationToken.None).ConfigureAwait(false);
                return retrieved.IsIssued ? retrieved.CertificateDer : null;
            }
            catch (Exception ex) when (ex is OperationCanceledException or CertificateAuthorityException)
            {
                return null;
            }
        }

        /// <summary>A server certificate: the typed password copied for the call and cleared after it; no token.</summary>
        private async Task<StepOutcome> IssueServerAsync(ICertificateAuthoritySession session, PlannedChange change, CertificateRequestStep request)
        {
            using var password = KeyFilePassword.FromTyped(change.Password!);
            var outcome = await _owner._serverIssuer!.IssueAsync(session, request, password, CancellationToken.None).ConfigureAwait(false);
            return FromServerIssuance(change, outcome);
        }

        /// <summary>Only an issued certificate with its file written is a success (the key of anything else is gone).</summary>
        private StepOutcome FromServerIssuance(PlannedChange change, ServerCertificateOutcome outcome)
        {
            var step = new CaStepOutcome
            {
                Error = outcome.Error,
                StatusCode = outcome.Submit is { StatusCode: not 0 } submit ? submit.StatusCode : null,
                RequestId = outcome.Submit?.RequestId is > 0 and var id ? id : null,
                Disposition = outcome.Submit?.Disposition,
                DispositionMessage = outcome.Submit?.DispositionMessage,
                SerialNumber = outcome.Certificate?.SerialNumber,
                CertificateDer = outcome.CertificateDer,
                ServerCertificate = outcome,
            };
            StepOutcome Failed(DirectoryErrorKind kind, string message, bool cancelled = false, CaStepOutcome? with = null) =>
                new(new ChangeResult(change, false, kind, message) { CertificateAuthority = with ?? step }, null, cancelled);

            switch (outcome.Status)
            {
                case ServerCertificateStatus.Issued:
                    return new StepOutcome(new ChangeResult(change, true) { CertificateAuthority = step }, null, false);
                case ServerCertificateStatus.Pending:
                    return Failed(DirectoryErrorKind.UnwillingToPerform, ServerRequestPendingMessage);
                case ServerCertificateStatus.FileNotWritten:
                    return Failed(DirectoryErrorKind.Unknown, PfxNotWrittenMessage);
                case ServerCertificateStatus.Cancelled:
                    return Failed(
                        DirectoryErrorKind.Cancelled,
                        outcome.MayHaveIssued ? CertificateMayHaveBeenIssuedMessage : CertificateAuthorityException.DefaultMessage(CaErrorKind.Cancelled),
                        cancelled: true,
                        with: step with { Error = CaErrorKind.Cancelled });
                case ServerCertificateStatus.Failed when outcome is { Error: null, Failure: { } failure }:
                    return Failed(DirectoryErrorKind.Unknown, ServerCertificateFailureMessage(failure));
                default:
                    var kind = outcome.Error ?? CaErrorKind.CaError;
                    LogFailure(change.Action, kind);
                    return Failed(
                        CaStatusCodes.ToDirectoryErrorKind(kind),
                        outcome.MayHaveIssued ? CertificateMayHaveBeenIssuedMessage : CertificateAuthorityException.DefaultMessage(kind),
                        with: step with { Error = kind });
            }
        }

        /// <summary>
        /// The five CA actions (3.5): one call each; a resubmission the policy module refuses is a failure. The affected row is
        /// read again by the page, not here.
        /// </summary>
        private static async Task<CaStepOutcome> CaActionAsync(ICertificateAuthoritySession session, PlannedChange change, CertificateAuthorityChange ca, CancellationToken cancellationToken)
        {
            switch (change.Action)
            {
                case ChangeAction.ApproveCertificateRequest:
                    var approved = await session.ApproveAsync(ca.RequestId!.Value, cancellationToken).ConfigureAwait(false);
                    if (approved.Disposition is CaSubmitDisposition.Denied or CaSubmitDisposition.Error)
                    {
                        throw new CertificateAuthorityException(
                            approved.Disposition == CaSubmitDisposition.Denied ? CaErrorKind.DeniedByPolicy : CaErrorKind.CaError,
                            approved.StatusCode == 0 ? null : approved.StatusCode);
                    }

                    return new CaStepOutcome
                    {
                        RequestId = ca.RequestId,
                        Disposition = approved.Disposition,
                        SerialNumber = approved.CertificateDer is { } der ? CertificateSummary.Of(der)?.SerialNumber : null,
                    };
                case ChangeAction.DenyCertificateRequest:
                    await session.DenyAsync(ca.RequestId!.Value, cancellationToken).ConfigureAwait(false);
                    return new CaStepOutcome { RequestId = ca.RequestId, Disposition = CaSubmitDisposition.Denied };
                case ChangeAction.RevokeCertificate:
                    await session.RevokeAsync(ca.SerialNumber!, ca.Reason ?? CaRevocationReason.Unspecified, ca.EffectiveAt, cancellationToken).ConfigureAwait(false);
                    return new CaStepOutcome { SerialNumber = ca.SerialNumber, Disposition = CaSubmitDisposition.Revoked };
                case ChangeAction.UnrevokeCertificate:
                    await session.UnrevokeAsync(ca.SerialNumber!, cancellationToken).ConfigureAwait(false);
                    return new CaStepOutcome { SerialNumber = ca.SerialNumber, Disposition = CaSubmitDisposition.Issued };
                case ChangeAction.PublishCrl:
                    await session.PublishCrlAsync(ca.Crl == CaCrlPublish.None ? CaCrlPublish.Base : ca.Crl, cancellationToken).ConfigureAwait(false);
                    return new CaStepOutcome();
                default:
                    throw new InvalidOperationException($"Unsupported CA action {change.Action}.");
            }
        }

        private StepOutcome CaFailure(PlannedChange change, CertificateAuthorityException error, bool cancelled = false)
        {
            LogFailure(change.Action, error.Kind);
            return new StepOutcome(
                new ChangeResult(change, false, CaStatusCodes.ToDirectoryErrorKind(error.Kind), error.Message)
                {
                    CertificateAuthority = new CaStepOutcome { Error = error.Kind, StatusCode = error.StatusCode },
                },
                null,
                cancelled);
        }

        private void LogFailure(ChangeAction action, CaErrorKind kind)
        {
            if (_owner._logger is { } logger)
            {
                LogCaStepFailed(logger, action, kind);
            }
        }

        /// <summary>
        /// One audit entry per CA step (3.5, <i>Audit</i>): <c>Server</c> = the CA's configuration string,
        /// <c>DistinguishedName</c> = the step's object (the person, the requester's account or the CA's enrollment service),
        /// <c>Attribute</c> = the template, old and new values = the request ID, serial, disposition or reason as they change. A
        /// deferred step sent nothing and is not recorded.
        /// </summary>
        private void AuditCertificateAuthority(PlannedChange change, string dn, StepOutcome outcome)
        {
            var info = _session.Info;
            var ca = change.CertificateAuthority;
            var result = outcome.Result.CertificateAuthority;
            if (result is { Deferred: true })
            {
                return;
            }

            string? oldValue = null;
            string? newValue = null;
            switch (change.Action)
            {
                case ChangeAction.IssueCertificate or ChangeAction.SubmitCertificateRequest:
                    newValue = AuditValues(("RequestId", result?.RequestId), ("Disposition", result?.Disposition), ("Serial", result?.SerialNumber));
                    break;
                case ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest:
                    oldValue = AuditValues(("RequestId", ca?.RequestId), ("Disposition", ca?.PlannedDisposition));
                    newValue = AuditValues(("Disposition", result?.Disposition), ("Serial", result?.SerialNumber));
                    break;
                case ChangeAction.RevokeCertificate:
                    oldValue = AuditValues(("Serial", ca?.SerialNumber));
                    newValue = AuditValues(("Reason", ca?.Reason ?? CaRevocationReason.Unspecified), ("Effective", ca?.EffectiveAt));
                    break;
                case ChangeAction.UnrevokeCertificate:
                    oldValue = AuditValues(("Serial", ca?.SerialNumber), ("Reason", CaRevocationReason.CertificateHold));
                    newValue = "Unrevoked";
                    break;
                case ChangeAction.PublishCrl:
                    newValue = AuditValues(("Crl", ca?.Crl));
                    break;
            }

            Record(change.Action, new AuditEntry(
                Now,
                info.BoundIdentity,
                ca?.Ca.ConfigString ?? info.Server,
                dn,
                change.Action.ToString(),
                ca?.TemplateCn ?? ca?.Issuance?.Template.Cn,
                oldValue,
                newValue,
                outcome.Result.Succeeded,
                outcome.Result.ErrorMessage));
        }

        /// <summary><c>Name=value; Name=value</c> of the values that are set (invariant culture), or null.</summary>
        private static string? AuditValues(params (string Name, object? Value)[] values)
        {
            var parts = values
                .Where(v => v.Value is not null)
                .Select(v => v.Name + "=" + (v.Value is DateTimeOffset time
                    ? AuditLogExporter.FormatTimestamp(time)
                    : Convert.ToString(v.Value, CultureInfo.InvariantCulture)))
                .ToList();
            return parts.Count == 0 ? null : string.Join("; ", parts);
        }
    }
}
