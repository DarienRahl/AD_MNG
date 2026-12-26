using AdMng.Core.Csv;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// Services of the DNS documents of one connection window (scoped, docs/dev/n-dns-dhcp.md 5.2): the window's UI services and
/// the CSV codec of the exports. <see cref="DocumentRequested"/> asks the window's shell to open a records document (a zone
/// or a search); nothing listens until the views are wired (5.3). No DNS or directory data is held here.
/// </summary>
public sealed class DnsZonesServices(DialogServices ui, ICsvCodec csv)
{
    /// <summary>Session, dialogs, files, notifications and settings of the connection window.</summary>
    public DialogServices Ui { get; } = ui ?? throw new ArgumentNullException(nameof(ui));

    /// <summary>The CSV codec of the exports (operator-chosen files only, <c>protectFormulas: true</c>).</summary>
    public ICsvCodec Csv { get; } = csv ?? throw new ArgumentNullException(nameof(csv));

    public ILocalizer Localizer => Ui.Localizer;

    public IUiDispatcher Dispatcher => Ui.Dispatcher;

    public ISessionManager Sessions => Ui.Sessions;

    public ISettingsStore Settings => Ui.Settings;

    public ErrorTranslator Errors => Ui.Errors;

    public TimeProvider Time => Ui.Time;

    /// <summary>The connection window's lifetime: reads stop when the window closes.</summary>
    public CancellationToken Lifetime => Ui.Connection?.Lifetime ?? CancellationToken.None;

    /// <summary>A records document should be opened (or selected) in the shell of this connection window.</summary>
    public event EventHandler<DnsRecordsRequest>? DocumentRequested;

    /// <summary>Asks the shell to open the records of <paramref name="request"/>. False when no shell listens.</summary>
    public bool RequestDocument(DnsRecordsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (DocumentRequested is not { } handler)
        {
            return false;
        }

        handler(this, request);
        return true;
    }
}
