using AdMng.Presentation.DnsZones;

namespace AdMng.App.Services;

/// <summary>
/// The windows of the DNS record changes (Track N, stage N2, design note docs/dev/n2-dns-writes.md 7): the record editor
/// (modal, owned by the connection's windows, disposes its view model when it closes). The change plan preview is the one
/// of the Group Policy windows (<c>ShowPlanPreviewAsync</c>, which satisfies <see cref="IDnsDialogs"/> too).
/// </summary>
public sealed partial class DialogService : IDnsDialogs
{
    public Task<bool> ShowRecordEditorAsync(DnsRecordEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return OnUiThreadAsync(() => ShowWindowModal(editor) && editor.Result is not null);
    }
}
