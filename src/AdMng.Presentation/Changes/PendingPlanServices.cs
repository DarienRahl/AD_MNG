using AdMng.Core.Batch.Pending;
using AdMng.Presentation.BatchEditing;

namespace AdMng.Presentation.Changes;

/// <summary>
/// What the pending change plan of a PowerShell window needs beyond the services of every window (parameter object, scoped like
/// <see cref="Dialogs.DialogServices"/>): the engines of the preview, the composer and the preview window. It exists only when the
/// host registered <see cref="IPendingPlanDialogs"/>; without it the engine gets no plan host, so no write command.
/// </summary>
public sealed class PendingPlanServices(BatchEngines engines, IPendingPlanComposer composer, IPendingPlanDialogs dialogs)
{
    public BatchEngines Engines { get; } = engines ?? throw new ArgumentNullException(nameof(engines));

    public IPendingPlanComposer Composer { get; } = composer ?? throw new ArgumentNullException(nameof(composer));

    public IPendingPlanDialogs Dialogs { get; } = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
}
