using AdMng.Core.Computers.Remote;
using AdMng.Core.Csv;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// Services of the DHCP documents of one connection window (scoped, docs/dev/n4-dhcp-read.md 5): the window's UI services,
/// the CSV codec of the exports, the connector (the global catalog of the same DC, for computers of other domains) and the
/// DHCP client. Without a client (a host that is not Windows) the list from AD works and every server read says that it is
/// not supported. <see cref="DocumentRequested"/> asks the window's shell to open a server or leases tab. No DHCP or directory
/// data is held here.
/// </summary>
public sealed class DhcpServices(DialogServices ui, ICsvCodec csv, IDirectoryConnector? connector = null, IDhcpClient? client = null)
{
    /// <summary>Session, dialogs, files, notifications and settings of the connection window.</summary>
    public DialogServices Ui { get; } = ui ?? throw new ArgumentNullException(nameof(ui));

    /// <summary>The CSV codec of the exports (operator-chosen files only, <c>protectFormulas: true</c>).</summary>
    public ICsvCodec Csv { get; } = csv ?? throw new ArgumentNullException(nameof(csv));

    /// <summary>Opens the global catalog of the window's DC, null in a host without a connector.</summary>
    public IDirectoryConnector? Connector { get; } = connector;

    /// <summary>Reads DHCP servers over CIM, null when the host has none.</summary>
    public IDhcpClient? Client { get; } = client;

    public ILocalizer Localizer => Ui.Localizer;

    public IUiDispatcher Dispatcher => Ui.Dispatcher;

    public ISessionManager Sessions => Ui.Sessions;

    public ISettingsStore Settings => Ui.Settings;

    public ErrorTranslator Errors => Ui.Errors;

    public TimeProvider Time => Ui.Time;

    /// <summary>The connection window's lifetime: reads stop when the window closes.</summary>
    public CancellationToken Lifetime => Ui.Connection?.Lifetime ?? CancellationToken.None;

    /// <summary>The WinRM options of the computer actions (the DHCP reads use the same path).</summary>
    public RemoteOptions RemoteOptions => Settings.Current.Computers.RemoteOptions();

    /// <summary>A server or leases tab should be opened (or selected) in the shell of this connection window.</summary>
    public event EventHandler<DhcpDocumentRequest>? DocumentRequested;

    /// <summary>Asks the shell to open <paramref name="request"/>. False when no shell listens.</summary>
    public bool RequestDocument(DhcpDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (DocumentRequested is not { } handler)
        {
            return false;
        }

        handler(this, request);
        return true;
    }

    /// <summary>Closes a session off the UI thread (closing the CIM session of a real server may take a moment).</summary>
    internal static Task CloseAsync(IAsyncDisposable session) => Task.Run(() => session.DisposeAsync().AsTask());

    /// <summary>
    /// Opens a session to <paramref name="hostName"/> off the UI thread. Stop gives control back at once, also while the
    /// connection itself cannot be interrupted; a session that then arrives is closed.
    /// </summary>
    /// <exception cref="RemoteActionException">Not possible (kind says why).</exception>
    internal async Task<IDhcpServerSession> ConnectAsync(string hostName, IDirectorySession session, CancellationToken cancellationToken)
    {
        var client = Client ?? throw new RemoteActionException(RemoteErrorKind.NotSupported);
        var options = RemoteOptions;
        var connect = Task.Run(() => client.ConnectAsync(hostName, session, options, cancellationToken), cancellationToken);
        try
        {
            return await connect.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _ = connect.ContinueWith(
                static task =>
                {
                    if (task.IsCompletedSuccessfully)
                    {
                        _ = task.Result.DisposeAsync().AsTask();
                    }
                    else
                    {
                        _ = task.Exception;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw;
        }
    }
}
