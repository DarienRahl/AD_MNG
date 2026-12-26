using AdMng.Core.Batch;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// The forest of a wizard window and, in a forest of several domains whose DC is a ready global catalog, the read-only
/// global catalog session of that same DC (rule 4, docs/dev/p3-wizards.md 6, 9) for the forest-wide uniqueness of logon
/// names and addresses. Opened in the background; closed with the window or when the session ends. Nothing is written
/// through it. UI-thread members.
/// </summary>
public sealed class ForestCatalog : IDisposable
{
    /// <summary>How long a check waits for the global catalog before it checks in this domain only.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private readonly IDirectoryConnector? _connector;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _opened;
    private bool _disposed;
    private IDirectorySession? _session;
    private ReadOnlyDirectoryReader? _reader;

    public ForestCatalog(IDirectoryConnector? connector, TimeProvider time)
    {
        _connector = connector;
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>Raised when the forest was read or the global catalog is connected or given up.</summary>
    public event EventHandler? Changed;

    /// <summary>The forest; null until it was read, or when it could not be read.</summary>
    public ForestInfo? Forest { get; private set; }

    /// <summary>The read of the forest ended.</summary>
    public bool IsRead { get; private set; }

    /// <summary>The global catalog session is being opened.</summary>
    public bool IsConnecting { get; private set; }

    /// <summary>The global catalog of the window's DC, read only; null: this domain only.</summary>
    public IDirectoryReader? Reader => _reader;

    /// <summary>The read of the forest and the connect of the global catalog (never fails; tests await it).</summary>
    public Task Opened { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the forest of <paramref name="session"/> and opens the global catalog when it is needed, once.</summary>
    public void Open(IDirectorySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_opened || _disposed)
        {
            return;
        }

        _opened = true;
        Opened = OpenCoreAsync(session);
    }

    /// <summary>
    /// The reader of the global catalog, after waiting at most <see cref="Wait"/> for the one that is being opened. Null:
    /// there is none (the check is in this domain only and says so).
    /// </summary>
    public async Task<IDirectoryReader?> GetReaderAsync(CancellationToken cancellationToken)
    {
        if (!Opened.IsCompleted)
        {
            try
            {
                await Opened.WaitAsync(Wait, _time, cancellationToken).ConfigureAwait(true);
            }
            catch (TimeoutException)
            {
                // Checked in this domain only.
            }
        }

        return _reader;
    }

    /// <summary>How far new logon names and addresses are searched.</summary>
    public string ScopeText(ILocalizer localizer, IDirectorySession session, bool hasForestReader)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(session);
        return MailAddressScope.For(Forest, hasForestReader) switch
        {
            UniquenessScope.Forest => localizer.Format(L.Wizards.ScopeForest, session.Info.Server),
            UniquenessScope.ForestSingleDomain => localizer[L.Wizards.ScopeForestSingleDomain],
            _ => localizer[L.Wizards.ScopeDomain],
        };
    }

    /// <summary>
    /// The note of a preview: what was searched. The planner marks the objects whose new logon names or addresses it looked
    /// for in this domain only (it reads the forest itself), else the scope is <see cref="ScopeText"/>'s.
    /// </summary>
    public string SearchedScopeText(ILocalizer localizer, IDirectorySession session, ChangePlan plan, bool hasForestReader)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Objects.Any(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues))
                .Any(i => i.Code is WizardIssueCodes.UpnCheckedInDomainOnly or MailIssueCodes.CheckedInDomainOnly))
            ? localizer[L.Wizards.ScopeDomain]
            : ScopeText(localizer, session, hasForestReader);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
        _reader?.Detach();
        _reader = null;
        if (_session is { } catalog)
        {
            _session = null;
            DisposeQuietly(catalog);
        }
    }

    /// <summary>Flags only.</summary>
    public override string ToString() => $"Forest catalog (read={IsRead}, global catalog={_reader is not null})";

    private static void DisposeQuietly(IDirectorySession session) => Task.Run(async () =>
    {
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Closing a read-only session that is gone anyway.
        }
    }).Forget();

    private async Task OpenCoreAsync(IDirectorySession session)
    {
        var token = _lifetime.Token;
        try
        {
            ForestInfo? forest = null;
            try
            {
                forest = await Task.Run(() => ForestScope.ReadAsync(session, token), token).ConfigureAwait(true);
            }
            catch (DirectoryException)
            {
                // The planner reads the forest again; an unknown one counts as this domain only.
            }

            if (_disposed)
            {
                return;
            }

            Forest = forest;
            IsRead = true;
            if (forest is { DomainCount: > 1 } && _connector is { } connector && session.Info.IsGlobalCatalogReady == true)
            {
                await ConnectAsync(session, connector, token).ConfigureAwait(true);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopped with the window or the session.
        }
    }

    private async Task ConnectAsync(IDirectorySession session, IDirectoryConnector connector, CancellationToken cancellationToken)
    {
        IsConnecting = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var catalog = await connector.ConnectGlobalCatalogAsync(session, cancellationToken).ConfigureAwait(true);
            if (_disposed)
            {
                // Too late: the window closed or its session ended meanwhile.
                DisposeQuietly(catalog);
                return;
            }

            _session = catalog;
            _reader = ReadOnlyDirectoryReader.Of(catalog);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No GC session: checked in this domain only, and the note and the plan say so.
        }
        finally
        {
            IsConnecting = false;
        }
    }
}
