using System.Runtime.CompilerServices;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The inventory of one connection window (docs/dev/p-certificate-services.md 3.6; scoped): the implementation of
/// <see cref="ICertificateInventoryService"/> – read its summary. The CRL index is built once per snapshot (on the thread pool) and
/// shared; <i>W katalogu</i> and <i>W folderze</i> stream from the thread pool (<c>PooledStream</c>), the owner pass of the folder runs
/// per batch, so every row arrives with its owner; the rows of a read that ran to its end become <see cref="DirectoryRows"/> /
/// <see cref="FolderRows"/>. <i>Kontrole</i> read the issued (still valid) and pending rows of every enterprise CA the operator may
/// read, resolve their requesters through <see cref="CaRequesterResolver"/> (the global catalog of the same DC when it is one) and
/// list the operator's agent certificates. Everything is dropped on <c>SessionChanged</c> and <see cref="Invalidate"/> (rule 1).
/// </summary>
public sealed class CertificateInventoryService : ICertificateInventoryService, IDisposable
{
    private readonly DialogServices _ui;
    private readonly IPkiSnapshotService _snapshot;
    private readonly ICaDatabaseService _ca;
    private readonly CertificateLookups _lookups;
    private readonly IKeyFileStore? _files;
    private readonly IEnrollmentAgentStore? _agents;
    private readonly CertificateFeatures _features;
    private readonly Lock _gate = new();
    private Task<CrlRevocationIndex>? _index;
    private PkiSnapshot? _indexOf;
    private long _generation;

    /// <param name="ui">The window's services (the session, the clock, the settings' threshold, the dispatcher of <see cref="Changed"/>).</param>
    /// <param name="snapshot">The window's PKI snapshot.</param>
    /// <param name="ca">The CA work of the window (the CA rows of <i>Kontrole</i>).</param>
    /// <param name="lookups">The forest-wide reader of the requesters.</param>
    /// <param name="files">The key-file store (null in hosts without one: <i>W folderze</i> is not available).</param>
    /// <param name="agents">The operator's agent certificates (null: <i>Kontrole</i> leave them out).</param>
    /// <param name="features">What the program offers (without <c>.sig</c> files a lone <c>.pfx</c> is no check); null: the default.</param>
    public CertificateInventoryService(
        DialogServices ui,
        IPkiSnapshotService snapshot,
        ICaDatabaseService ca,
        CertificateLookups lookups,
        IKeyFileStore? files = null,
        IEnrollmentAgentStore? agents = null,
        CertificateFeatures? features = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _ca = ca ?? throw new ArgumentNullException(nameof(ca));
        _lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
        _files = files;
        _agents = agents;
        _features = features ?? CertificateFeatures.Default;
        _ui.Sessions.SessionChanged += OnSessionChanged;
    }

    public IReadOnlyList<DirectoryCertificateRow>? DirectoryRows { get; private set; }

    public string? DirectoryBaseDn { get; private set; }

    public IReadOnlyList<FolderKeyFileRow>? FolderRows { get; private set; }

    /// <summary>The host has a key-file store (<i>W folderze</i> can scan).</summary>
    public bool CanScanFolders => _files is not null;

    public event EventHandler? Changed;

    private int WarningDays => _ui.Settings.Current.Pki.CertificateExpiryWarningDays;

    public async Task<CrlRevocationIndex> GetRevocationIndexAsync(bool refresh, CancellationToken cancellationToken)
    {
        var snapshot = await _snapshot.GetAsync(refresh, null, cancellationToken).ConfigureAwait(false);
        Task<CrlRevocationIndex> index;
        lock (_gate)
        {
            if (_index is null || refresh || !ReferenceEquals(_indexOf, snapshot) || _index.IsFaulted || _index.IsCanceled)
            {
                var now = _ui.Time.GetUtcNow();
                _indexOf = snapshot;
                _index = Task.Run(() => CrlRevocationIndex.Build(snapshot, now), CancellationToken.None);
            }

            index = _index;
        }

        return await index.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async IAsyncEnumerable<IReadOnlyList<DirectoryCertificateRow>> ReadDirectoryAsync(string? baseDn, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var session = RequireSession();
        var generation = Generation();
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var index = await GetRevocationIndexAsync(false, cancellationToken).ConfigureAwait(false);
        var scope = new DirectoryInventoryScope(baseDn ?? session.Info.DefaultNamingContext, snapshot, index, _ui.Time.GetUtcNow(), WarningDays);
        var rows = new List<DirectoryCertificateRow>();
        await foreach (var batch in PooledStream.Run(token => DirectoryCertificateReader.ReadAsync(session, scope, token), cancellationToken).ConfigureAwait(false))
        {
            rows.AddRange(batch);
            yield return batch;
        }

        if (Keep(generation))
        {
            DirectoryRows = rows;
            DirectoryBaseDn = baseDn;
            RaiseChanged();
        }
    }

    public async IAsyncEnumerable<IReadOnlyList<FolderKeyFileRow>> ScanFolderAsync(string root, bool includeBackups, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var files = _files ?? throw new InvalidOperationException("This host has no key-file store.");
        var session = RequireSession();
        var generation = Generation();
        var index = await GetRevocationIndexAsync(false, cancellationToken).ConfigureAwait(false);
        var options = new KeyFolderScanOptions(_ui.Time.GetUtcNow(), WarningDays) { IncludeBackups = includeBackups, Revocation = index };
        var domain = session.Info.DefaultNamingContext;
        var rows = new List<FolderKeyFileRow>();
        await foreach (var batch in PooledStream.Run(token => ScanWithOwnersAsync(files, session, domain, root, options, token), cancellationToken).ConfigureAwait(false))
        {
            rows.AddRange(batch);
            yield return batch;
        }

        if (Keep(generation))
        {
            FolderRows = rows;
            RaiseChanged();
        }
    }

    public async Task<IReadOnlyList<PkiCheckRow>> RunChecksAsync(CancellationToken cancellationToken)
    {
        var session = RequireSession();
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var now = _ui.Time.GetUtcNow();
        var index = await GetRevocationIndexAsync(false, cancellationToken).ConfigureAwait(false);
        var caRows = await ReadCaRowsAsync(now, cancellationToken).ConfigureAwait(false);
        IReadOnlyDictionary<string, RequesterAccount>? requesters = null;
        if (caRows is { Count: > 0 })
        {
            var names = caRows.Select(r => r.Row.RequesterName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var reader = await _lookups.GetForestReaderAsync(session, cancellationToken).ConfigureAwait(false);
            requesters = await Task.Run(() => CaRequesterResolver.ResolveAsync(reader, session.Info.ConfigurationNamingContext, names, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }

        IReadOnlyList<EnrollmentAgentCandidate> agents = _agents is null
            ? []
            : await _agents.ListAsync(snapshot.TrustMaterial, index, now, cancellationToken).ConfigureAwait(false);
        var findings = await _lookups.GetFindingsAsync(session, refresh: false, cancellationToken).ConfigureAwait(false);
        var input = new PkiCheckInput(snapshot, now, WarningDays)
        {
            Directory = DirectoryRows,
            Folder = FolderRows,
            CaRows = caRows,
            Requesters = requesters,
            Findings = findings,
            Agents = agents,
        };
        var checks = await Task.Run(() => PkiChecks.Evaluate(input), cancellationToken).ConfigureAwait(false);

        // Without .sig files a .pfx without one is the normal state of a folder, not something to check (CertificateFeatures).
        return _features.SigFiles ? checks : [.. checks.Where(c => c.Kind != PkiCheckKind.PfxWithoutSig)];
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            _index = null;
            _indexOf = null;
            DirectoryRows = null;
            DirectoryBaseDn = null;
            FolderRows = null;
        }

        RaiseChanged();
    }

    public void Dispose() => _ui.Sessions.SessionChanged -= OnSessionChanged;

    /// <summary>Counts only.</summary>
    public override string ToString() =>
        $"{nameof(CertificateInventoryService)}(directory {DirectoryRows?.Count ?? -1}, folder {FolderRows?.Count ?? -1})";

    /// <summary>The scan with the owner pass of each batch (the rows come back in their order, with their owner state).</summary>
    private static async IAsyncEnumerable<IReadOnlyList<FolderKeyFileRow>> ScanWithOwnersAsync(
        IKeyFileStore files, IDirectorySession session, string domain, string root, KeyFolderScanOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var batch in KeyFolderScanner.ScanAsync(files, root, options, cancellationToken).ConfigureAwait(false))
        {
            yield return await KeyFolderScanner.CheckOwnersAsync(session, domain, batch, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The issued rows still valid and the pending rows of every enterprise CA the operator may read; null when none was read.</summary>
    private async Task<IReadOnlyList<CaDatabaseRow>?> ReadCaRowsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_ca.Availability.State != CaClientState.Available)
        {
            return null;
        }

        var rows = new List<CaDatabaseRow>();
        var read = false;
        foreach (var ca in await _ca.GetCasAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                if (!CaPermissions.CanReadDatabase(await _ca.GetRolesAsync(ca, refresh: false, cancellationToken).ConfigureAwait(false)))
                {
                    continue;
                }

                foreach (var query in (CaViewQuery[])[new CaViewQuery(CaView.Issued) { NotAfterFrom = now }, new CaViewQuery(CaView.Pending)])
                {
                    await foreach (var batch in _ca.ReadAsync(ca, query, cancellationToken).ConfigureAwait(false))
                    {
                        rows.AddRange(batch.Select(r => new CaDatabaseRow(ca, r)));
                    }
                }

                read = true;
            }
            catch (CertificateAuthorityException)
            {
                // A CA that cannot be read leaves its rows out (its checks are not run for it).
            }
        }

        return read ? rows : null;
    }

    private long Generation()
    {
        lock (_gate)
        {
            return _generation;
        }
    }

    private bool Keep(long generation)
    {
        lock (_gate)
        {
            return generation == _generation;
        }
    }

    private IDirectorySession RequireSession() => _ui.Sessions.Current ?? throw new SessionEndedException();

    private void OnSessionChanged(object? sender, EventArgs e) => Invalidate();

    private void RaiseChanged()
    {
        if (Changed is { } handler)
        {
            _ = _ui.Dispatcher.RunAsync(() => handler(this, EventArgs.Empty));
        }
    }
}
