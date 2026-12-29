using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing;

namespace AdMng.Presentation.Changes;

/// <summary>
/// What the pending change plan of a PowerShell window needs beyond the services of every window (parameter object, scoped like
/// <see cref="Dialogs.DialogServices"/>): the engines of the preview, the composer and the preview window, and the connector of
/// the global catalog for the address checks (null: they search this domain only). It exists only when the host registered
/// <see cref="IPendingPlanDialogs"/>; without it the engine gets no plan host, so no write command.
/// </summary>
public sealed class PendingPlanServices(
    BatchEngines engines, IPendingPlanComposer composer, IPendingPlanDialogs dialogs, IDirectoryConnector? connector = null)
{
    public BatchEngines Engines { get; } = engines ?? throw new ArgumentNullException(nameof(engines));

    public IPendingPlanComposer Composer { get; } = composer ?? throw new ArgumentNullException(nameof(composer));

    public IPendingPlanDialogs Dialogs { get; } = dialogs ?? throw new ArgumentNullException(nameof(dialogs));

    public IDirectoryConnector? Connector { get; } = connector;
}
