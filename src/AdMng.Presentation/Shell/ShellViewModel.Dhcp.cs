using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// DHCP in the main window (Track N, docs/dev/n4-dhcp-read.md 6): <i>Narzędzia → Serwery DHCP…</i> and the palette entry
/// <c>tools.dhcp</c> open the list of the authorised servers (one tab per connection window) or select it when it is open. It
/// reads AD only; a server is contacted when its tab is opened (one tab per server) or a check is asked for. The leases of a
/// scope and the lease search of a server open tabs of their own.
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly DhcpViewModelFactory? _dhcp;
    private IRelayCommand[]? _dhcpStateCommands;

    /// <summary>The DHCP documents can be opened in this window.</summary>
    public bool IsDhcpAvailable => _dhcp is not null;

    /// <summary>The open DHCP tabs.</summary>
    public IEnumerable<DhcpDocumentBase> DhcpDocuments => Documents.OfType<DhcpDocumentBase>();

    private IRelayCommand[] DhcpStateCommands => _dhcpStateCommands ??= [ShowDhcpServersCommand];

    private IEnumerable<CommandDescriptor> DhcpCommandDescriptors() =>
    [
        new("tools.dhcp", L.Dhcp.Command, L.CommandCategories.Tools, string.Empty, ShowDhcpServersCommand),
    ];

    /// <summary>Opens the server list (or selects it); null when the window has no DHCP services.</summary>
    public DhcpServersDocumentViewModel? OpenDhcpServers()
    {
        if (_dhcp is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DhcpServersDocumentViewModel>().FirstOrDefault();
        if (document is null)
        {
            document = factory.CreateServers();
            Documents.Add(document);
            document.LoadAsync().Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>
    /// Opens the tab of a server, or selects it (and reads it again when the connection changed since: the operator asked for
    /// the server, in the forest the window is connected to now). Null when the window has no DHCP services.
    /// </summary>
    public DhcpServerDocumentViewModel? OpenDhcpServer(DhcpServerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_dhcp is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DhcpServerDocumentViewModel>().FirstOrDefault(d => DhcpViewModelFactory.Matches(d, request));
        if (document is null)
        {
            document = factory.CreateServer(request);
            Documents.Add(document);
            document.LoadAsync().Forget();
        }
        else if (document.IsConnectionChanged || document.IsOtherForest)
        {
            document.ReopenAsync().Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>
    /// Opens the leases tab a request names, or selects it when it is open; the search tab of a server takes the new search
    /// (<see cref="DhcpLeasesDocumentViewModel.ApplyAsync"/>). Null when the window has no DHCP services.
    /// </summary>
    public DhcpLeasesDocumentViewModel? OpenDhcpLeases(DhcpLeasesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_dhcp is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DhcpLeasesDocumentViewModel>().FirstOrDefault(d => DhcpViewModelFactory.Matches(d, request));
        if (document is null)
        {
            document = factory.CreateLeases(request);
            Documents.Add(document);
            document.LoadAsync().Forget();
        }
        else if (request.IsSearch)
        {
            document.ApplyAsync(request).Forget();
        }
        else if (document.IsConnectionChanged || document.IsOtherForest)
        {
            document.ReopenAsync().Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>Subscribes to the tab requests of the window's DHCP documents (constructor).</summary>
    private void AttachDhcp()
    {
        if (_dhcp is { } factory)
        {
            factory.Services.DocumentRequested += OnDhcpDocumentRequested;
        }
    }

    /// <summary>Ends the subscription (Dispose).</summary>
    private void DetachDhcp()
    {
        if (_dhcp is { } factory)
        {
            factory.Services.DocumentRequested -= OnDhcpDocumentRequested;
        }
    }

    private void OnDhcpDocumentRequested(object? sender, DhcpDocumentRequest request) => _ = _lists.Dispatcher.RunAsync(() =>
    {
        switch (request)
        {
            case DhcpServerRequest server:
                OpenDhcpServer(server);
                break;
            case DhcpLeasesRequest leases:
                OpenDhcpLeases(leases);
                break;
        }
    });

    /// <summary>"Serwery DHCP…".</summary>
    [RelayCommand(CanExecute = nameof(CanUseDhcp))]
    private void ShowDhcpServers() => OpenDhcpServers();

    private bool CanUseDhcp() => _dhcp is not null && Sessions.Current is not null;
}
