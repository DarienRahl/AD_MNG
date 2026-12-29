using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Changes;

/// <summary>
/// The warning of the delete confirmations when the AD Recycle Bin is off (docs/dev/p3-inactive-delete.md 6). The state is
/// <see cref="SessionInfo.RecycleBinEnabled"/>, read at connect: also false when it could not be read. The feature cannot be
/// switched off once on, so an old value can only warn too much.
/// </summary>
public static class RecycleBinWarning
{
    /// <summary>A deleted object cannot be restored in full: the Recycle Bin is not enabled, or could not be read.</summary>
    public static bool Applies(SessionInfo? info) => info is { RecycleBinEnabled: false };

    /// <summary>An object of the plan that will be executed is deleted.</summary>
    public static bool Deletes(ChangePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Objects.Any(o => !o.HasErrors && !o.IsNoOp && o.Changes.Any(c => c.Action == ChangeAction.Delete));
    }

    /// <summary>The warning.</summary>
    public static string Text(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer[L.Quarantine.Delete.RecycleBinOff];
    }

    /// <summary><paramref name="message"/>, with the warning before it when the Recycle Bin of the session is off.</summary>
    public static string Before(ILocalizer localizer, SessionInfo? info, string message) =>
        Applies(info) ? $"{Text(localizer)}{Environment.NewLine}{Environment.NewLine}{message}" : message;
}
