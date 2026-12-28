using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// DNS in the main window (Track N, docs/dev/n-dns-dhcp.md 5.3 and n1b-dns-security.md): <i>Narzędzia → Strefy DNS…</i> and
/// the palette entry <c>tools.dns</c> open the zone list (one tab per connection window) or select it when it is open; a zone
/// or a record search asked for there opens a records tab - one per zone, and one search tab that takes the next search.
/// <i>Przegląd bezpieczeństwa DNS…</i> (<c>tools.dnsReview</c>) opens the security review (one tab per connection window).
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly DnsViewModelFactory? _dns;
    private IRelayCommand[]? _dnsStateCommands;

    /// <summary>The DNS documents can be opened in this window.</summary>
    public bool IsDnsAvailable => _dns is not null;

    /// <summary>The open DNS tabs.</summary>
    public IEnumerable<DnsDocumentBase> DnsDocuments => Documents.OfType<DnsDocumentBase>();

    private IRelayCommand[] DnsStateCommands => _dnsStateCommands ??= [ShowDnsZonesCommand, ShowDnsReviewCommand];

    private IEnumerable<CommandDescriptor> DnsCommandDescriptors() =>
    [
        new("tools.dns", L.DnsZones.Command, L.CommandCategories.Tools, string.Empty, ShowDnsZonesCommand),
        new("tools.dnsReview", L.DnsReview.Command, L.CommandCategories.Tools, string.Empty, ShowDnsReviewCommand),
    ];

    /// <summary>Opens the zone list (or selects it); null when the window has no DNS services.</summary>
    public DnsZonesDocumentViewModel? OpenDnsZones()
    {
        if (_dns is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DnsZonesDocumentViewModel>().FirstOrDefault();
        if (document is null)
        {
            document = factory.CreateZones();
            Documents.Add(document);
            document.LoadAsync().Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>
    /// Opens the DNS security review (or selects it): the check starts when the tab is opened; null when the window has no DNS
    /// services.
    /// </summary>
    public DnsReviewDocumentViewModel? OpenDnsReview()
    {
        if (_dns is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DnsReviewDocumentViewModel>().FirstOrDefault();
        if (document is null)
        {
            document = factory.CreateReview();
            Documents.Add(document);
            document.LoadAsync().Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>
    /// Opens the records document a request names, or selects it when it is open; the search tab takes the new search
    /// (<see cref="DnsRecordsDocumentViewModel.ApplyAsync"/>). Null when the window has no DNS services.
    /// </summary>
    public DnsRecordsDocumentViewModel? OpenDnsRecords(DnsRecordsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_dns is not { } factory || _disposed)
        {
            return null;
        }

        var document = Documents.OfType<DnsRecordsDocumentViewModel>().FirstOrDefault(d => DnsViewModelFactory.Matches(d, request));
        if (document is null)
        {
            document = factory.CreateRecords(request);
            Documents.Add(document);
            document.LoadAsync().Forget();
        }
        else if (request.IsSearch)
        {
            document.ApplyAsync(request).Forget();
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>Subscribes to the records requests of the window's DNS documents (constructor).</summary>
    private void AttachDns()
    {
        if (_dns is { } factory)
        {
            factory.Services.DocumentRequested += OnDnsDocumentRequested;
        }
    }

    /// <summary>Ends the subscription (Dispose).</summary>
    private void DetachDns()
    {
        if (_dns is { } factory)
        {
            factory.Services.DocumentRequested -= OnDnsDocumentRequested;
        }
    }

    private void OnDnsDocumentRequested(object? sender, DnsRecordsRequest request) =>
        _ = _lists.Dispatcher.RunAsync(() => OpenDnsRecords(request));

    /// <summary>"Strefy DNS…".</summary>
    [RelayCommand(CanExecute = nameof(CanUseDns))]
    private void ShowDnsZones() => OpenDnsZones();

    /// <summary>"Przegląd bezpieczeństwa DNS…".</summary>
    [RelayCommand(CanExecute = nameof(CanUseDns))]
    private void ShowDnsReview() => OpenDnsReview();

    private bool CanUseDns() => _dns is not null && Sessions.Current is not null;
}
