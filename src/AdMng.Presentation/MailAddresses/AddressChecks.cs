using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Presentation.Wizards;

namespace AdMng.Presentation.MailAddresses;

/// <summary>
/// The address checks of the plans of one window (docs/dev/p3-exchange-attributes.md 4). A plan that needs them
/// (<see cref="Core.MailAddresses.MailAddressRules.NeedsChecks(IEnumerable{BatchOperation})"/>) gets
/// <see cref="PlanningOptions.CheckMailAddresses"/> and, in a forest of several domains whose DC is a ready global
/// catalog, the read-only reader of that catalog (rule 4). The forest is read - and the catalog opened - at the first such
/// plan; <see cref="Dispose"/> closes it with the window or when its session ends. UI-thread members.
/// </summary>
/// <param name="connector">Opens the global catalog of the window's DC; null: the search stays in this domain.</param>
/// <param name="time">The clock of the wait for the catalog.</param>
public sealed class AddressChecks(IDirectoryConnector? connector, TimeProvider time) : IDisposable
{
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private ForestCatalog? _catalog;
    private bool _disposed;

    /// <summary>The forest of the first plan that was checked (tests); null before it.</summary>
    internal ForestCatalog? Catalog => _catalog;

    /// <summary>
    /// <paramref name="options"/> as they are when the plan writes no checked attribute, else with the checks on and the
    /// reader of the forest. Waits for a global catalog that is being opened at most
    /// <see cref="ForestCatalog.Wait"/>.
    /// </summary>
    /// <param name="options">The options of the plan.</param>
    /// <param name="session">The session the plan reads; the catalog is the one of its domain controller.</param>
    /// <param name="needed">The plan writes a checked attribute.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    public async Task<PlanningOptions> ApplyAsync(
        PlanningOptions options, IDirectorySession session, bool needed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(session);
        if (!needed)
        {
            return options;
        }

        // A closed window has nothing to open a catalog for any more: the check is then in this domain only.
        IDirectoryReader? reader = null;
        if (!_disposed)
        {
            _catalog ??= new ForestCatalog(connector, _time);
            _catalog.Open(session);
            reader = await _catalog.GetReaderAsync(cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return options with { CheckMailAddresses = true, ForestReader = reader };
    }

    public void Dispose()
    {
        _disposed = true;
        _catalog?.Dispose();
    }
}
