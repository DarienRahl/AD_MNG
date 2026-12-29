using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.Dialogs;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// What the services of the <i>Certyfikaty</i> window read once per session (docs/dev/p-certificate-services.md 3.3, 3.6; scoped,
/// dropped on <c>SessionChanged</c>): the forest-wide reader – the global-catalog session of the <b>same DC</b>
/// (<see cref="IDirectoryConnector.ConnectGlobalCatalogAsync"/>, read only, as bulk create opens it), else the window's session –,
/// the operator's own account (<c>mail</c>, UPN and the SIDs of the account and its groups, read on the session DC), and the P1
/// ESC findings of the window's snapshot. In memory only (rule 1); every read goes to the window's DC (rule 4).
/// </summary>
public sealed class CertificateLookups : IDisposable
{
    private readonly DialogServices _ui;
    private readonly IPkiSnapshotService _snapshot;
    private readonly IDirectoryConnector? _connector;
    private readonly Lock _gate = new();
    private IDirectorySession? _session;
    private Task<IDirectoryReader>? _forest;
    private IDirectorySession? _globalCatalog;
    private ReadOnlyDirectoryReader? _globalCatalogReader;
    private Task<OperatorAccount>? _operator;
    private Task<PkiEscResult?>? _findings;
    private bool _disposed;

    /// <param name="ui">The window's services.</param>
    /// <param name="snapshot">The window's PKI snapshot (the findings).</param>
    /// <param name="connector">The connector that opens the global-catalog session of the same DC; null: the window's domain only.</param>
    public CertificateLookups(DialogServices ui, IPkiSnapshotService snapshot, IDirectoryConnector? connector = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _connector = connector;
        _ui.Sessions.SessionChanged += OnSessionChanged;
    }

    /// <summary>The address lookup can be forest-wide: the window's DC is a ready global catalog and a connector can open it.</summary>
    public bool IsForestWide => _connector is not null && _ui.Sessions.Current?.Info.IsGlobalCatalogReady == true;

    /// <summary>
    /// The forest-wide reader of <paramref name="session"/>: its DC's global catalog (read only) when <see cref="IsForestWide"/> and
    /// the connect succeeds, else <paramref name="session"/> itself (the window's domain).
    /// </summary>
    public Task<IDirectoryReader> GetForestReaderAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        Task<IDirectoryReader> forest;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetIfOtherSessionLocked(session);
            forest = _forest ??= ConnectForestAsync(session);
        }

        return forest.WaitAsync(cancellationToken);
    }

    /// <summary>The operator's account on <paramref name="session"/> (empty when it cannot be read: a simple bind without a DN).</summary>
    public Task<OperatorAccount> GetOperatorAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        Task<OperatorAccount> account;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetIfOtherSessionLocked(session);
            account = _operator ??= Task.Run(() => ReadOperatorAsync(session));
        }

        return account.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// The P1 ESC findings of the window's snapshot (the template warnings of the wizard and of <i>Kontrole</i>), null when they could
    /// not be evaluated – the planner then reports none. <paramref name="refresh"/> evaluates them again (after the snapshot was read
    /// again).
    /// </summary>
    public Task<PkiEscResult?> GetFindingsAsync(IDirectorySession session, bool refresh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        Task<PkiEscResult?> findings;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetIfOtherSessionLocked(session);
            if (refresh && _findings is { IsCompleted: true })
            {
                _findings = null;
            }

            findings = _findings ??= Task.Run(() => AnalyzeAsync(session));
        }

        return findings.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _ui.Sessions.SessionChanged -= OnSessionChanged;
        Reset();
    }

    /// <summary>The type and whether a global-catalog session is open.</summary>
    public override string ToString() => $"{nameof(CertificateLookups)}(global catalog {_globalCatalog is not null})";

    private void OnSessionChanged(object? sender, EventArgs e) => Reset();

    private void ResetIfOtherSessionLocked(IDirectorySession session)
    {
        if (!ReferenceEquals(_session, session))
        {
            DropLocked();
            _session = session;
        }
    }

    private void Reset()
    {
        lock (_gate)
        {
            DropLocked();
            _session = null;
        }
    }

    private void DropLocked()
    {
        _forest = null;
        _operator = null;
        _findings = null;
        _globalCatalogReader?.Detach();
        _globalCatalogReader = null;
        if (_globalCatalog is { } catalog)
        {
            _globalCatalog = null;
            _ = catalog.DisposeAsync().AsTask().ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
        }
    }

    private async Task<IDirectoryReader> ConnectForestAsync(IDirectorySession session)
    {
        if (_connector is not { } connector || session.Info.IsGlobalCatalogReady != true)
        {
            return session;
        }

        IDirectorySession catalog;
        try
        {
            catalog = await Task.Run(() => connector.ConnectGlobalCatalogAsync(session, CancellationToken.None)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No GC session: the window's domain only (the step says so).
            return session;
        }

        lock (_gate)
        {
            if (!_disposed && ReferenceEquals(_session, session))
            {
                _globalCatalog = catalog;
                _globalCatalogReader = ReadOnlyDirectoryReader.Of(catalog);
                return _globalCatalogReader;
            }
        }

        // Too late: the session ended meanwhile.
        await catalog.DisposeAsync().ConfigureAwait(false);
        return session;
    }

    private static async Task<OperatorAccount> ReadOperatorAsync(IDirectorySession session)
    {
        if (session.Info.BoundUserDn is not { Length: > 0 } dn)
        {
            return OperatorAccount.Unknown;
        }

        try
        {
            var account = await session.GetAsync(dn, [Attr.Mail, Attr.UserPrincipalName, Attr.ObjectSid, Attr.TokenGroups], CancellationToken.None).ConfigureAwait(false);
            if (account is null)
            {
                return OperatorAccount.Unknown;
            }

            var sids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (account.ObjectSid is { } sid)
            {
                sids.Add(sid);
            }

            if (account.TryGet(Attr.TokenGroups, out var groups))
            {
                foreach (var group in groups.OfType<byte[]>().Where(b => b.Length >= 8))
                {
                    sids.Add(AdConvert.SidToString(group));
                }
            }

            return new OperatorAccount(account.GetString(Attr.Mail), account.GetString(Attr.UserPrincipalName), sids);
        }
        catch (DirectoryException)
        {
            return OperatorAccount.Unknown;
        }
    }

    private async Task<PkiEscResult?> AnalyzeAsync(IDirectorySession session)
    {
        try
        {
            var snapshot = await _snapshot.GetAsync(false, null, CancellationToken.None).ConfigureAwait(false);
            var expansion = await _snapshot.GetExpansionAsync(false, null, CancellationToken.None).ConfigureAwait(false);
            var context = new PrivilegeScanContext
            {
                Session = session,
                Groups = expansion.Groups,
                Options = expansion.Options,
                Now = _ui.Time.GetUtcNow(),
            };
            var read = await PkiEscReader.ReadAsync(context, snapshot, expansion, new PkiEscReadOptions(), null, CancellationToken.None).ConfigureAwait(false);
            return PkiEscAnalyzer.Analyze(read);
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
    }
}

/// <summary>
/// The window's own account (<see cref="CertificateLookups.GetOperatorAsync"/>): its <c>mail</c> and UPN (the automatic choice of the
/// agent certificate, 3.3) and the SIDs of the account and its groups (<c>tokenGroups</c>; the agent SIDs of the restriction check –
/// the CA matches the caller as the agent until lab item 4 says otherwise). <see cref="ToString"/> prints counts only.
/// </summary>
public sealed class OperatorAccount(string? mail, string? userPrincipalName, IReadOnlySet<string> sids)
{
    /// <summary>Nothing known (no account DN, or it could not be read).</summary>
    public static OperatorAccount Unknown { get; } = new(null, null, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    public string? Mail { get; } = mail;

    public string? UserPrincipalName { get; } = userPrincipalName;

    /// <summary>The account's SID and the SIDs of its groups (empty when not known).</summary>
    public IReadOnlySet<string> Sids { get; } = sids ?? throw new ArgumentNullException(nameof(sids));

    /// <summary>Presence and counts only.</summary>
    public override string ToString() => $"{nameof(OperatorAccount)}(mail {Mail is not null}, upn {UserPrincipalName is not null}, {Sids.Count} SIDs)";
}
