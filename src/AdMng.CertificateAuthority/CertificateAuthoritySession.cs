using System.Runtime.CompilerServices;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// A session to one CA (docs/dev/p-certificate-services.md 3.5), created by <see cref="CertificateAuthorityClient.ConnectAsync"/>:
/// every call runs on the session's <see cref="CaWorker"/> with its queue rules (the call time-out counted from queuing; a call
/// that timed out or was cancelled before it started never runs; a cancelled or timed-out call in flight is reported at once and
/// its late result dropped; a bounded <see cref="DisposeAsync"/>). The late-bound objects – <c>certcli</c>'s request object,
/// <c>certadm</c>'s admin object and a view object per view read – are created on the worker on first use and released there
/// when the session ends. Failures are <see cref="CertificateAuthorityException"/>s translated by <see cref="CaErrors"/>;
/// nothing is logged or kept beyond the session (rules 1 and 2).
/// </summary>
internal sealed class CertificateAuthoritySession : ICertificateAuthoritySession
{
    /// <summary><c>CERTSRV_E_PROPERTY_EMPTY</c>: a column or configuration entry without a value.</summary>
    internal const int CaPropertyEmpty = unchecked((int)0x80094004);

    private readonly CaWorker _worker;
    private readonly CaComState _state;
    private readonly ICaTransport _transport;
    private int _disposed;

    internal CertificateAuthoritySession(CaTarget target, ICaTransport transport, CaClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Target = target ?? throw new ArgumentNullException(nameof(target));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _state = new CaComState(target.ConfigString, options.Release);
        _worker = new CaWorker("AdMng CA COM", options.CallTimeout, options.DisposeBound, options.Time, options.UseMessageFilter, _state.ReleaseAll);
    }

    public CaTarget Target { get; }

    /// <summary>The worker of this session (tests).</summary>
    internal CaWorker Worker => _worker;

    /// <summary>
    /// On the worker: opens the transport's objects for <paramref name="directory"/>'s window and asks the CA for its type
    /// (<c>ICertRequest2::GetCAProperty</c>, <c>CR_PROP_CATYPE</c>) – the cheapest call that proves the CA answers to this account,
    /// so an unreachable CA fails the connect (which the executor remembers for its run) rather than every later call.
    /// </summary>
    internal Task OpenAsync(IDirectorySession directory, CancellationToken cancellationToken) => RunAsync(CaCall.Connect, state =>
    {
        state.Open(_transport.Open(Target, directory));
        dynamic request = state.Request;
        _ = (object?)request.GetCAProperty(state.Config, CaComConstants.PropCaType, 0, CaComConstants.PropTypeLong, 0);
        return true;
    }, cancellationToken);

    public Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken) => RunAsync(CaCall.Roles, state =>
    {
        dynamic admin = state.Admin;
        return CaMapping.Roles(CaValues.ToInt((object?)admin.GetMyRoles(state.Config)));
    }, cancellationToken);

    public Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Request is not { Length: > 0 })
        {
            throw new ArgumentException("The request is empty.", nameof(request));
        }

        var flags = CaMapping.SubmitFlags(request.Format);
        var body = Convert.ToBase64String(request.Request);
        var attributes = CaMapping.AttributeString(request.Attributes);
        return RunAsync(CaCall.Submit, state =>
        {
            dynamic certRequest = state.Request;
            int disposition;
            try
            {
                disposition = CaValues.ToInt((object?)certRequest.Submit(flags, body, attributes, state.Config));
            }
            catch (Exception ex) when (CaErrors.IsRequestRefusal(CaErrors.Unwrap(ex).HResult))
            {
                // The CA refused the request itself (not the transport) before recording it: a result, as the contract asks.
                // No request ID and no message – the request object's state may still be the previous submit's.
                var status = CaErrors.Unwrap(ex).HResult;
                var refused = CaErrors.Classify(status) is CaErrorKind.RestrictedOfficer or CaErrorKind.DeniedByPolicy
                    or CaErrorKind.TemplateNotAvailable or CaErrorKind.AccessDenied
                    ? CaSubmitDisposition.Denied
                    : CaSubmitDisposition.Error;
                return new CaSubmitResult(refused, 0) { StatusCode = status };
            }

            return Answer(state.Request, disposition, requestId: null);
        }, cancellationToken);
    }

    public Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestId);
        return RunAsync(CaCall.Retrieve, state =>
        {
            dynamic certRequest = state.Request;
            var disposition = CaValues.ToInt((object?)certRequest.RetrievePending(requestId, state.Config));
            return Answer(state.Request, disposition, requestId);
        }, cancellationToken);
    }

    public async IAsyncEnumerable<IReadOnlyList<CaRow>> ReadViewAsync(CaViewQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ThrowIfDisposed();
        var reader = new CaViewReader(query, _state);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (rows, end) = await RunAsync(CaCall.View, _ => reader.ReadBatch(), cancellationToken).ConfigureAwait(false);
                if (rows.Count > 0)
                {
                    yield return rows;
                }

                if (end)
                {
                    yield break;
                }
            }
        }
        finally
        {
            // The view's objects are released on the worker after the calls queued before; not awaited, so an enumeration that
            // ends early never waits for a CA that hangs. A release that cannot run is done when the worker ends.
            ReleaseLater(reader);
        }
    }

    public Task<CaAgentRestrictions> GetEnrollmentAgentRestrictionsAsync(CancellationToken cancellationToken) => RunAsync(CaCall.Restrictions, state =>
    {
        object adminObject;
        try
        {
            adminObject = state.Admin;
        }
        catch (Exception ex) when (CaErrors.Translate(ex, CaCall.Restrictions).Kind == CaErrorKind.NotSupported)
        {
            // No admin object on this computer (certadm comes with RSAT): requests keep working through certcli, and restrictions
            // that cannot be read are "nie sprawdzono" (3.3) – a result, not a failure of the issuance run.
            return CaAgentRestrictions.NotReadable;
        }

        object? value;
        try
        {
            dynamic admin = adminObject;
            value = (object?)admin.GetConfigEntry(state.Config, string.Empty, CaComConstants.EnrollmentAgentRightsEntry);
        }
        catch (Exception ex) when (IsMissingEntry(CaErrors.Unwrap(ex).HResult))
        {
            // No such entry (CERTSRV_E_PROPERTY_EMPTY or ERROR_FILE_NOT_FOUND): the CA does not restrict its agents.
            return CaAgentRestrictions.None;
        }
        catch (Exception ex) when (CaErrors.Classify(CaErrors.Unwrap(ex).HResult) is not (CaErrorKind.Unreachable or CaErrorKind.Timeout or CaErrorKind.NotSupported))
        {
            // The operator's role does not allow reading them, or the CA answers something this client does not know: a result,
            // not a failure (3.3, "nie sprawdzono") – the CA's 0x80094009 stays the final word. Only the transport fails the call.
            return CaAgentRestrictions.NotReadable;
        }

        return CaAgentRightsParser.Parse(value);
    }, cancellationToken);

    public Task<CaSubmitResult> ApproveAsync(int requestId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestId);
        return RunAsync(CaCall.Approve, state =>
        {
            dynamic admin = state.Admin;
            var resubmitted = CaMapping.SubmitDisposition(CaValues.ToInt((object?)admin.ResubmitRequest(state.Config, requestId)));
            return Approved(state, requestId, resubmitted);
        }, cancellationToken);
    }

    public Task DenyAsync(int requestId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestId);
        return RunAsync(CaCall.Deny, state =>
        {
            dynamic admin = state.Admin;
            admin.DenyRequest(state.Config, requestId);
            return true;
        }, cancellationToken);
    }

    public Task RevokeAsync(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt, CancellationToken cancellationToken)
    {
        var serial = CaMapping.SerialToCa(serialNumber);
        var code = CaMapping.RevocationReason(reason);
        var date = CaMapping.ToCaTime(effectiveAt);
        return RunAsync(CaCall.Revoke, state =>
        {
            dynamic admin = state.Admin;
            admin.RevokeCertificate(state.Config, serial, code, date);
            return true;
        }, cancellationToken);
    }

    public Task UnrevokeAsync(string serialNumber, CancellationToken cancellationToken)
    {
        var serial = CaMapping.SerialToCa(serialNumber);
        var now = CaMapping.ToCaTime(null);
        return RunAsync(CaCall.Unrevoke, state =>
        {
            dynamic admin = state.Admin;
            admin.RevokeCertificate(state.Config, serial, CaComConstants.ReasonUnrevoke, now);
            return true;
        }, cancellationToken);
    }

    public Task PublishCrlAsync(CaCrlPublish kind, CancellationToken cancellationToken)
    {
        if (kind == CaCrlPublish.None || (kind & ~(CaCrlPublish.Base | CaCrlPublish.Delta)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        var period = CaMapping.ToCaTime(null);
        return RunAsync(CaCall.PublishCrl, state =>
        {
            dynamic admin = state.Admin;
            admin.PublishCRLs(state.Config, period, (int)kind);
            return true;
        }, cancellationToken);
    }

    /// <summary>Removes the queued calls, releases the COM objects on the worker and returns within the dispose bound.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _worker.DisposeAsync().ConfigureAwait(false);
    }

    public override string ToString() => nameof(CertificateAuthoritySession);

    /// <summary>The answer of <c>ICertRequest</c> after a submit or a retrieve (on the worker).</summary>
    private static CaSubmitResult Answer(object requestObject, int dispositionValue, int? requestId)
    {
        dynamic certRequest = requestObject;
        var disposition = CaMapping.SubmitDisposition(dispositionValue);
        var id = CaValues.TryInt(() => certRequest.GetRequestId()) is { } answered and > 0 ? answered : requestId ?? 0;
        var status = CaValues.TryInt(() => certRequest.GetLastStatus()) ?? 0;
        var message = CaValues.TryText(() => certRequest.GetDispositionMessage());
        byte[]? certificate = null;
        if (disposition is CaSubmitDisposition.Issued or CaSubmitDisposition.Revoked)
        {
            try
            {
                certificate = CaMapping.Base64((object?)certRequest.GetCertificate(CaComConstants.OutBase64));
            }
            catch (Exception)
            {
                certificate = null;
            }

            if (certificate is null && disposition == CaSubmitDisposition.Issued)
            {
                // Issued, but the certificate did not come back with this answer: a retrieve by the request ID gets it.
                disposition = CaSubmitDisposition.IssuedOutOfBand;
            }
        }

        return new CaSubmitResult(disposition, id) { StatusCode = status, DispositionMessage = message, CertificateDer = certificate };
    }

    /// <summary>
    /// After <c>ResubmitRequest</c> (on the worker): the final answer and the certificate as MS-WCCE retrieve gives them; the
    /// resubmission's own disposition when the retrieve fails or answers something else (the CA's answer to the officer wins).
    /// </summary>
    private static CaSubmitResult Approved(CaComState state, int requestId, CaSubmitDisposition resubmitted)
    {
        CaSubmitResult? retrieved = null;
        try
        {
            dynamic certRequest = state.Request;
            var disposition = CaValues.ToInt((object?)certRequest.RetrievePending(requestId, state.Config));
            retrieved = Answer(state.Request, disposition, requestId);
        }
        catch (Exception)
        {
            // Best effort: the approval itself succeeded or failed as the resubmission said.
        }

        return retrieved switch
        {
            { IsIssued: true } issued when resubmitted is CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand =>
                issued with { RequestId = requestId },
            { } same when same.Disposition == resubmitted => same with { RequestId = requestId },
            _ => new CaSubmitResult(resubmitted, requestId),
        };
    }

    /// <summary>Runs <paramref name="work"/> on the worker; every failure inside it is translated (value-free, the call's kind).</summary>
    private async Task<T> RunAsync<T>(CaCall call, Func<CaComState, T> work, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        try
        {
            return await _worker.RunAsync(
                () =>
                {
                    try
                    {
                        return work(_state);
                    }
                    catch (Exception ex)
                    {
                        throw CaErrors.Translate(ex, call);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The session was closed while the call waited: it never ran.
            throw new ObjectDisposedException(nameof(CertificateAuthoritySession));
        }
    }

    private void ReleaseLater(CaViewReader reader)
    {
        if (Volatile.Read(ref _disposed) != 0 || _worker.IsDisposed)
        {
            return;
        }

        _ = _worker.RunAsync(reader.Release, CancellationToken.None).ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary><c>CERTSRV_E_PROPERTY_EMPTY</c>, <c>ERROR_FILE_NOT_FOUND</c> or another "not found" of a configuration entry.</summary>
    private static bool IsMissingEntry(int hresult) => hresult == CaPropertyEmpty || CaErrors.Classify(hresult) == CaErrorKind.NotFound;

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
}

/// <summary>
/// The late-bound objects of one session. Touched on the session's worker only: created on first use, released there by
/// <see cref="ReleaseAll"/> when the worker ends (also after an abandoned call returns).
/// </summary>
internal sealed class CaComState(string config, Action<object> release)
{
    private readonly Lock _gate = new();
    private readonly List<CaViewReader> _views = [];
    private ICaComObjects? _source;
    private object? _request;
    private object? _admin;

    /// <summary>The CA's configuration string <c>&lt;host&gt;\&lt;CA name&gt;</c> – the <c>strConfig</c> of every call.</summary>
    public string Config { get; } = config;

    /// <summary>Releases one late-bound object.</summary>
    public Action<object> ReleaseObject { get; } = release;

    /// <summary><c>CertificateAuthority.Request</c>, created on first use.</summary>
    public object Request => _request ??= Source.CreateRequest();

    /// <summary><c>CertificateAuthority.Admin</c>, created on first use (missing without RSAT: <see cref="CaErrorKind.NotSupported"/>).</summary>
    public object Admin => _admin ??= Source.CreateAdmin();

    private ICaComObjects Source => _source ?? throw new InvalidOperationException("The CA session is not open.");

    /// <summary>Takes the transport's object source (once, on the worker).</summary>
    public void Open(ICaComObjects source) => _source = source;

    /// <summary>A new view object for <paramref name="reader"/> (released with it or by <see cref="ReleaseAll"/>).</summary>
    public object CreateView(CaViewReader reader)
    {
        lock (_gate)
        {
            _views.Add(reader);
        }

        return Source.CreateView();
    }

    /// <summary>A view reader released its objects.</summary>
    public void Forget(CaViewReader reader)
    {
        lock (_gate)
        {
            _views.Remove(reader);
        }
    }

    /// <summary>On the worker when it ends: releases the views, the admin and request objects and the transport's source.</summary>
    public void ReleaseAll()
    {
        CaViewReader[] views;
        lock (_gate)
        {
            views = [.. _views];
            _views.Clear();
        }

        foreach (var view in views)
        {
            view.Release();
        }

        Release(ref _admin);
        Release(ref _request);
        try
        {
            _source?.Dispose();
        }
        catch (Exception)
        {
            // Releasing never fails the session's end.
        }

        _source = null;
    }

    public override string ToString() => nameof(CaComState);

    private void Release(ref object? value)
    {
        var current = value;
        value = null;
        if (current is not null)
        {
            try
            {
                ReleaseObject(current);
            }
            catch (Exception)
            {
                // Releasing never fails the session's end.
            }
        }
    }
}

/// <summary>
/// One view read (<c>ICertView</c>, MS-CSRA): on the first batch it creates a view object, opens the connection, sets the result
/// columns (<see cref="CaMapping.Columns"/>) and the restrictions (<see cref="CaMapping.Restrictions"/>) and opens the row
/// enumeration; each batch then enumerates up to <see cref="CaViewQuery.BatchSize"/> rows (on the worker). Touched on the worker
/// only.
/// </summary>
internal sealed class CaViewReader(CaViewQuery query, CaComState state)
{
    private object? _view;
    private object? _rows;
    private bool _released;

    /// <summary>The next batch and whether the enumeration ended.</summary>
    public (IReadOnlyList<CaRow> Rows, bool End) ReadBatch()
    {
        ObjectDisposedException.ThrowIf(_released, this);
        _rows ??= Open();
        dynamic rows = _rows;
        var size = Math.Clamp(query.BatchSize, 1, CaComConstants.MaxBatchSize);
        var batch = new List<CaRow>(Math.Min(size, 1024));
        while (batch.Count < size)
        {
            if (CaValues.ToInt((object?)rows.Next()) == CaComConstants.EndOfEnumeration)
            {
                return (batch, true);
            }

            if (CaMapping.Row(ReadColumns((object)rows.EnumCertViewColumn())) is { } row)
            {
                batch.Add(row);
            }
        }

        return (batch, false);
    }

    /// <summary>Releases the row enumeration and the view object (idempotent).</summary>
    public bool Release()
    {
        if (_released)
        {
            return false;
        }

        _released = true;
        state.Forget(this);
        foreach (var value in new[] { _rows, _view })
        {
            if (value is not null)
            {
                try
                {
                    state.ReleaseObject(value);
                }
                catch (Exception)
                {
                    // Releasing never fails the read.
                }
            }
        }

        _rows = null;
        _view = null;
        return true;
    }

    public override string ToString() => nameof(CaViewReader);

    private object Open()
    {
        _view = state.CreateView(this);
        dynamic view = _view;
        view.OpenConnection(state.Config);
        var columns = CaMapping.Columns(query);
        view.SetResultColumnCount(columns.Count);
        foreach (var column in columns)
        {
            view.SetResultColumn(CaValues.ToInt((object?)view.GetColumnIndex(CaComConstants.ColumnSchema, column)));
        }

        foreach (var restriction in CaMapping.Restrictions(query))
        {
            var index = CaValues.ToInt((object?)view.GetColumnIndex(CaComConstants.ColumnSchema, restriction.Column));
            view.SetRestriction(index, restriction.SeekOperator, CaComConstants.SortNone, restriction.Value);
        }

        return (object)view.OpenView();
    }

    /// <summary>The values of the current row by column name (its column enumeration released after).</summary>
    private Dictionary<string, object?> ReadColumns(object columns)
    {
        try
        {
            dynamic enumeration = columns;
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            while (CaValues.ToInt((object?)enumeration.Next()) != CaComConstants.EndOfEnumeration)
            {
                var name = (string)enumeration.GetName();
                try
                {
                    values[name] = (object?)enumeration.GetValue(CaMapping.ValueFlags(name));
                }
                catch (Exception ex) when (CaErrors.Unwrap(ex).HResult == CertificateAuthoritySession.CaPropertyEmpty)
                {
                    // CERTSRV_E_PROPERTY_EMPTY: no value.
                    values[name] = null;
                }
            }

            return values;
        }
        finally
        {
            state.ReleaseObject(columns);
        }
    }
}

/// <summary>Values of late-bound answers.</summary>
internal static class CaValues
{
    /// <summary>A <c>LONG</c> answer as an <see cref="int"/>.</summary>
    /// <exception cref="FormatException">Not an integer.</exception>
    public static int ToInt(object? value) => value switch
    {
        int number => number,
        uint number => unchecked((int)number),
        long number when number is >= int.MinValue and <= uint.MaxValue => unchecked((int)number),
        short number => number,
        ushort number => number,
        byte number => number,
        _ => throw new FormatException("The certification authority answered a value of an unexpected type."),
    };

    /// <summary>An integer answer, or null when the call fails.</summary>
    public static int? TryInt(Func<object?> call)
    {
        try
        {
            return ToInt(call());
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A text answer, or null when the call fails or answers nothing.</summary>
    public static string? TryText(Func<object?> call)
    {
        try
        {
            return call() is string { Length: > 0 } text ? text : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
