using System.Runtime.CompilerServices;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The CA work of one connection window (docs/dev/p-certificate-services.md 3.5; scoped) over the App's
/// <see cref="ICertificateAuthorityClient"/> and the window's <see cref="CaSessionCache"/>: the implementation of
/// <see cref="ICaDatabaseService"/> – read its summary. The roles are cached per CA and session; <c>SessionChanged</c> and
/// <see cref="Invalidate"/> close the CA sessions and forget the roles. The CA's rows live in the callers' pages only (rule 1).
/// </summary>
public sealed class CaDatabaseService : ICaDatabaseService, IDisposable
{
    private readonly DialogServices _ui;
    private readonly IPkiSnapshotService _snapshot;
    private readonly CaSessionCache _sessions;
    private readonly IKeyFileStore? _files;
    private readonly Lock _gate = new();
    private readonly Dictionary<CaTarget, CaRoles> _roles = [];
    private IDirectorySession? _rolesOf;

    /// <param name="ui">The window's services (the session, the clock).</param>
    /// <param name="snapshot">The window's PKI snapshot (the enterprise CAs, the templates of the planner).</param>
    /// <param name="sessions">The window's CA sessions (its client is the App's, null in hosts without one).</param>
    /// <param name="files">The file system of the <c>.pfx</c> of a server certificate (P2b); null: such a plan cannot be made.</param>
    public CaDatabaseService(DialogServices ui, IPkiSnapshotService snapshot, CaSessionCache sessions, IKeyFileStore? files = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _files = files;
        _ui.Sessions.SessionChanged += OnSessionChanged;
    }

    /// <summary>
    /// Whether the CA can be reached from this window (the client's answer for the window's session); <see cref="CaClientState.NotSupported"/>
    /// in a host without a client or while disconnected.
    /// </summary>
    public CaClientAvailability Availability =>
        _sessions.Client is { } client && _ui.Sessions.Current is { } session
            ? client.GetAvailability(session)
            : new CaClientAvailability(CaClientState.NotSupported);

    public async Task<IReadOnlyList<CaTarget>> GetCasAsync(CancellationToken cancellationToken)
    {
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        return [.. snapshot.EnterpriseCas.Select(CaTarget.Of).OfType<CaTarget>().Distinct()];
    }

    public async Task<CaRoles> GetRolesAsync(CaTarget ca, bool refresh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        var session = RequireSession();
        lock (_gate)
        {
            if (!ReferenceEquals(_rolesOf, session))
            {
                _roles.Clear();
                _rolesOf = session;
            }

            if (!refresh && _roles.TryGetValue(ca, out var cached))
            {
                return cached;
            }
        }

        var caSession = await GetSessionAsync(ca, cancellationToken).ConfigureAwait(false);
        var roles = await caSession.GetMyRolesAsync(cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            if (ReferenceEquals(_rolesOf, session))
            {
                _roles[ca] = roles;
            }
        }

        return roles;
    }

    /// <summary>The roles cached for <paramref name="ca"/> in the current session, null when they were not read.</summary>
    public CaRoles? CachedRoles(CaTarget ca)
    {
        ArgumentNullException.ThrowIfNull(ca);
        lock (_gate)
        {
            return ReferenceEquals(_rolesOf, _ui.Sessions.Current) && _roles.TryGetValue(ca, out var roles) ? roles : null;
        }
    }

    public async IAsyncEnumerable<IReadOnlyList<CaRow>> ReadAsync(CaTarget ca, CaViewQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(query);
        var caSession = await GetSessionAsync(ca, cancellationToken).ConfigureAwait(false);
        await foreach (var batch in caSession.ReadViewAsync(query, cancellationToken).ConfigureAwait(false))
        {
            yield return batch;
        }
    }

    public async Task<CaRow?> ReadRowAsync(CaTarget ca, int requestId, CancellationToken cancellationToken)
    {
        await foreach (var batch in ReadAsync(ca, new CaViewQuery(null) { RequestId = requestId }, cancellationToken).ConfigureAwait(false))
        {
            if (batch.FirstOrDefault(r => r.RequestId == requestId) is { } row)
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>The certificate with <paramref name="serialNumber"/> read again (every disposition), null when the CA does not know it.</summary>
    public async Task<CaRow?> ReadBySerialAsync(CaTarget ca, string serialNumber, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        var wanted = Normalize(serialNumber);
        await foreach (var batch in ReadAsync(ca, new CaViewQuery(null) { SerialNumber = wanted }, cancellationToken).ConfigureAwait(false))
        {
            if (batch.FirstOrDefault(r => r.SerialNumber is { } serial && string.Equals(Normalize(serial), wanted, StringComparison.Ordinal)) is { } row)
            {
                return row;
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<CaDatabaseRow>> ReadHistoryAsync(string requesterName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requesterName);
        var rows = new List<CaDatabaseRow>();
        if (Availability.State != CaClientState.Available)
        {
            return rows;
        }

        foreach (var ca in await GetCasAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                foreach (var view in (CaView[])[CaView.Issued, CaView.Pending])
                {
                    await foreach (var batch in ReadAsync(ca, new CaViewQuery(view) { RequesterName = requesterName }, cancellationToken).ConfigureAwait(false))
                    {
                        rows.AddRange(batch.Select(r => new CaDatabaseRow(ca, r)));
                    }
                }
            }
            catch (CertificateAuthorityException)
            {
                // A CA that cannot be read adds nothing to the history (the page says which CAs answered).
            }
        }

        return rows;
    }

    public async Task<CaAgentRestrictions> GetAgentRestrictionsAsync(CaTarget ca, CancellationToken cancellationToken)
    {
        var caSession = await GetSessionAsync(ca, cancellationToken).ConfigureAwait(false);
        return await caSession.GetEnrollmentAgentRestrictionsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ChangePlan> PlanAsync(CaActionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var session = RequireSession();
        var availability = Availability;
        var rows = request.Rows;
        var roles = CaRoles.None;
        if (availability.State == CaClientState.Available)
        {
            // The dispositions and the roles as they are now: the planner re-reads nothing (it has no CA session).
            var reread = new List<CaRow>(request.Rows.Count);
            foreach (var row in request.Rows)
            {
                reread.Add(await ReadRowAsync(request.Ca, row.RequestId, cancellationToken).ConfigureAwait(false) ?? row);
            }

            rows = reread;
            roles = await GetRolesAsync(request.Ca, refresh: true, cancellationToken).ConfigureAwait(false);
        }

        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var context = new CaPlanContext(roles, snapshot, _ui.Time.GetUtcNow()) { Availability = availability };
        var planned = request with { Rows = rows };
        return await Task.Run(() => CertificateAuthorityPlanner.PlanAsync(session, planned, context, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<CertificateRequestPlan> PlanRequestAsync(
        CertificateRequestPlanRequest request, PkiEscResult? findings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var session = RequireSession();
        var availability = Availability;
        var roles = availability.State == CaClientState.Available
            ? await GetRolesAsync(request.Ca, refresh: true, cancellationToken).ConfigureAwait(false)
            : CaRoles.None;
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var controllers = await _snapshot.GetDomainControllersAsync(false, cancellationToken).ConfigureAwait(false);
        var context = new CertificateRequestPlanContext(roles, snapshot, ProtectedNames.Of(session.Info, controllers), _ui.Time.GetLocalNow())
        {
            Availability = availability,
            Findings = findings,
        };
        return await Task.Run(() => CertificateRequestPlanner.PlanAsync(session, request, context, _files, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _roles.Clear();
            _rolesOf = null;
        }

        _sessions.CloseAll();
    }

    /// <summary>The CA session of <paramref name="ca"/> for the window's session (<see cref="CaSessionCache"/>).</summary>
    /// <exception cref="CertificateAuthorityException">Not <see cref="CaClientState.Available"/> (<see cref="CaErrorKind.NotSupported"/>), or the connect failed.</exception>
    public Task<ICertificateAuthoritySession> GetSessionAsync(CaTarget ca, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        var session = RequireSession();
        if (Availability.State != CaClientState.Available)
        {
            throw new CertificateAuthorityException(CaErrorKind.NotSupported);
        }

        return _sessions.GetAsync(ca, session, cancellationToken);
    }

    public void Dispose() => _ui.Sessions.SessionChanged -= OnSessionChanged;

    /// <summary>Counts only.</summary>
    public override string ToString()
    {
        lock (_gate)
        {
            return $"{nameof(CaDatabaseService)}({_roles.Count} CAs with roles)";
        }
    }

    /// <summary>A serial as the CA lists it: upper-case hex without spaces.</summary>
    private static string Normalize(string serial) =>
        new([.. serial.Where(c => !char.IsWhiteSpace(c) && c != ':').Select(char.ToUpperInvariant)]);

    private IDirectorySession RequireSession() => _ui.Sessions.Current ?? throw new SessionEndedException();

    private void OnSessionChanged(object? sender, EventArgs e) => Invalidate();
}
