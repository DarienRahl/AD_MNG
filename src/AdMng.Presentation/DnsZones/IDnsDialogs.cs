using AdMng.Presentation.Changes;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The windows of the DNS record changes (docs/dev/n2-dns-writes.md 6), implemented by the App's dialog service of the
/// connection window (scoped). Every method may be called from any thread; the windows are owned by the connection's main
/// window and disposed when they close (the caller disposes the view models again, which is safe).
/// </summary>
public interface IDnsDialogs
{
    /// <summary>
    /// The record editor (modal). True when the operator confirmed: the request is
    /// <see cref="DnsRecordEditorViewModel.Result"/>.
    /// </summary>
    Task<bool> ShowRecordEditorAsync(DnsRecordEditorViewModel editor);

    /// <summary>The change plan preview (modal). True when something was written to the directory.</summary>
    Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview);
}
