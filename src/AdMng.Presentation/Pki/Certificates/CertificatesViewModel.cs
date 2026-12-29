using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4, decision 16): one per connection window, created from the
/// connection's scope (<see cref="CertificatesServices.CreateWindow"/>; the App's navigator opens or activates it and calls
/// <see cref="NavigateAsync"/>). A page list on the left selected by id (the settings window's pattern), the page on the right.
/// </summary>
/// <remarks>
/// <para><b>What the view binds.</b> The page list: <see cref="Pages"/> (<see cref="CertificatesPageItem"/>: title, description,
/// group separator) with <see cref="SelectedPageId"/> as the selection by id; Ctrl+Tab and Ctrl+Shift+Tab:
/// <see cref="NextPageCommand"/> and <see cref="PreviousPageCommand"/>. The page pane: <see cref="SelectedPage"/> (the header's
/// title and sentence) and <see cref="CurrentPage"/> – a view model chosen by its type through data templates: the four P1
/// documents as they are (<see cref="PkiOverviewDocumentViewModel"/>, <see cref="PkiTemplatesDocumentViewModel"/>,
/// <see cref="PkiSecurityReviewDocumentViewModel"/>, <see cref="PkiReadinessDocumentViewModel"/> – their existing views), and the
/// window's own pages (<see cref="CertificatesStartPageViewModel"/>, <see cref="CertificatesDirectoryPageViewModel"/>,
/// <see cref="CertificatesFolderPageViewModel"/>, <see cref="CertificatesCaDatabasePageViewModel"/>,
/// <see cref="CertificatesChecksPageViewModel"/>, <see cref="CertificatesIssuePageViewModel"/> for <i>Wystaw dla wielu osób…</i>
/// and <see cref="CertificatesSigFromPfxPageViewModel"/> for <i>Utwórz .sig z pliku .pfx…</i>, a page only while
/// <see cref="CertificateFeatures.SigFiles"/>), each with the page skeleton of v-interface-renewal.md 6.1
/// (<c>PageHeader</c>, <c>PageStatus</c>, <c>PageToolbar</c>, <c>PageContent</c>). The pages are created when first shown and kept while the window is open (a page shown again keeps what
/// it read; F5 reads it again).</para>
/// <para><b>Status.</b> Every page has its own status line; the window's holder (<see cref="Status"/>) has the page shown in front
/// (<see cref="PageStatusHolder.Front"/>), so the taskbar follows it (<see cref="FrontStatus"/>), and the close question of a
/// running write looks at every page (<see cref="StatusParts"/>).</para>
/// <para><b>Navigation.</b> The P1 documents are hosted over a copy of the connection's <see cref="PkiServices"/> that belongs to the
/// window: their <i>Otwórz szablon</i> / <i>Otwórz urząd</i> (<see cref="PkiServices.DocumentRequested"/>) navigates this window
/// between its pages and never reaches the shell's tab path; the window's own pages navigate through <see cref="NavigateAsync"/>.
/// A request for a page that is shown is applied to it (a P1 document is pointed at the template, CA or finding through
/// <see cref="IPkiRequestTarget"/>; a page of the window applies its folder, scope or selection).</para>
/// <para><b>Session.</b> The window belongs to its connection, not to one session: like the main window's tabs its pages follow
/// the connection's current session (read again after a change of DC or a reconnect, <i>not connected</i> after a disconnect). What
/// an issuance left (rows, passwords, keys) lives in the connection's <see cref="IIssuanceSession"/>, never in the window, so the
/// window's close question is a reminder only (<see cref="IssuanceCloseReason.CloseCertificatesWindow"/>).</para>
/// </remarks>
public sealed partial class CertificatesViewModel : WindowViewModelBase, IHasPageStatus, IHasPageStatusParts, IHasFrontStatus
{
    private readonly Dictionary<PkiPageKind, object> _pages = [];
    private readonly HashSet<object> _loadedDocuments = new(ReferenceEqualityComparer.Instance);
    private readonly PkiServices _documentServices;
    private readonly PkiViewModelFactory _documents;

    // The request the next change of the selected page brings (NavigateAsync), and the one the first page waits with until the
    // window is initialized.
    private PkiPageRequest? _requested;
    private PkiPageRequest? _initial;
    private bool _initialized;

    /// <param name="certificates">The connection window's certificate services.</param>
    /// <param name="request">The page the window opens on (null: <i>Start</i>).</param>
    public CertificatesViewModel(CertificatesServices certificates, PkiPageRequest? request = null)
        : base((certificates ?? throw new ArgumentNullException(nameof(certificates))).Ui)
    {
        Certificates = certificates;
        Status = new PageStatusHolder(Localizer, Services.Dispatcher, Services.Lists.StatusLog);
        var pki = certificates.Pki;
        _documentServices = new PkiServices(Services, pki.Csv, pki.Snapshot, pki.TlsProbe, pki.HealthProbe, certificates.Engines);
        _documentServices.DocumentRequested += OnDocumentRequested;
        _documents = new PkiViewModelFactory(_documentServices);
        Pages = [.. Enum.GetValues<PkiPageKind>().Where(certificates.Features.Offers).Select(kind => new CertificatesPageItem(kind, Localizer))];
        SelectedPage = Pages[0];
        var first = Offered(request ?? new PkiPageRequest(PkiPageKind.Start));
        _requested = first;
        SelectedPageId = PkiPageIds.Of(first.Kind);
        Services.Sessions.SessionChanged += OnSessionChanged;
    }

    /// <summary>The connection window's certificate services.</summary>
    public CertificatesServices Certificates { get; }

    /// <summary>"Certyfikaty – contoso.test" ("Certyfikaty" while disconnected): one window per connection window, told apart by the domain.</summary>
    public override string WindowTitle => Services.Sessions.Current is { } session
        ? Localizer.Format(L.CertificatesWindow.TitleDomain, ConfirmationText.Domain(session))
        : Localizer[L.CertificatesWindow.Title];

    /// <summary>
    /// The page list, in the window's order (<see cref="PkiPageKind"/>), without the pages the program does not offer
    /// (<see cref="CertificateFeatures.Offers"/>).
    /// </summary>
    public IReadOnlyList<CertificatesPageItem> Pages { get; }

    /// <summary>The page shown, by id (<see cref="PkiPageIds"/>; the list binds it, D2 of the settings window).</summary>
    [ObservableProperty]
    public partial string SelectedPageId { get; set; }

    /// <summary>The entry of the page shown (the header's title and sentence).</summary>
    [ObservableProperty]
    public partial CertificatesPageItem SelectedPage { get; private set; }

    /// <summary>The view model of the page shown (the page pane picks its view by type, see the remarks).</summary>
    [ObservableProperty]
    public partial object? CurrentPage { get; private set; }

    /// <summary>The page shown.</summary>
    public PkiPageKind CurrentKind => SelectedPage.Kind;

    /// <summary>What the window says: the status of the page shown, in front of the window's own holder.</summary>
    public PageStatusHolder Status { get; }

    /// <summary>The holders of every page created so far (the close question looks at all of them).</summary>
    public IEnumerable<PageStatusHolder> StatusParts => _pages.Values.OfType<IHasPageStatus>().Select(p => p.Status).ToList();

    /// <summary>The holder of the page shown (the taskbar's progress).</summary>
    public PageStatusHolder? FrontStatus => Status.Front;

    /// <summary>The activation of the page shown last (its first read), for the tests and the navigator.</summary>
    internal Task Activation { get; private set; } = Task.CompletedTask;

    /// <summary>The window belongs to its connection: its pages follow the current session (see the remarks).</summary>
    protected override bool UsesSession => false;

    /// <summary>The view model of <paramref name="kind"/>'s page when it was created, else null.</summary>
    public object? PageOf(PkiPageKind kind) => _pages.GetValueOrDefault(kind);

    /// <summary>
    /// Shows <paramref name="request"/>'s page and applies the request to it (the navigator after it opened or activated the window,
    /// the pages' links, the P1 documents' <i>Otwórz szablon/urząd</i>). Returns the page's activation (its read when it is shown for
    /// the first time); never throws. Before <see cref="InitializeAsync"/> the request only chooses the page the window opens on.
    /// </summary>
    public Task NavigateAsync(PkiPageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsDisposed)
        {
            return Task.CompletedTask;
        }

        request = Offered(request);
        var id = PkiPageIds.Of(request.Kind);
        if (string.Equals(SelectedPageId, id, StringComparison.Ordinal))
        {
            Show(request.Kind, request);
        }
        else
        {
            _requested = request;
            SelectedPageId = id;
        }

        return Activation;
    }

    /// <summary>Activates the page the window opens on (its first read). Never throws.</summary>
    public override Task InitializeAsync()
    {
        if (_initialized || IsDisposed)
        {
            return Activation;
        }

        _initialized = true;
        var request = _initial;
        _initial = null;
        Activation = Activate(CurrentPage, request);
        return Activation;
    }

    /// <summary>
    /// <i>Wystaw certyfikat…</i> holds a <c>.pfx</c> it could not write (P2b): the only copy of a private key, lost with this
    /// window. The connection window looks at it too, because closing it closes this window without asking.
    /// </summary>
    public bool HasUnwrittenPfx => PageOf(PkiPageKind.Request) is CertificatesRequestPageViewModel { HasUnwrittenPfx: true };

    /// <summary>Asks whether to give up the unwritten <c>.pfx</c>; true when there is none or the operator gives it up.</summary>
    public Task<bool> ConfirmDiscardUnwrittenPfxAsync() =>
        PageOf(PkiPageKind.Request) is CertificatesRequestPageViewModel { HasUnwrittenPfx: true } request
            ? request.ConfirmDiscardAsync()
            : Task.FromResult(true);

    /// <summary>
    /// The window's questions before it closes (3.4). While <i>Wystaw certyfikat…</i> holds a <c>.pfx</c> it could not write (P2b:
    /// it lives in this window and is lost with it), first the question to give it up – also while something else writes. Then a
    /// reminder while generated passwords were neither shown nor copied or keys are held – closing keeps everything in the
    /// connection, the window opened again shows it; nothing is cleared.
    /// <para>The reminder is not asked while the window writes: <see cref="Feedback.RunningWork"/> then asks this before it stops
    /// anything, so the reminder would keep <i>Stop and close</i> from stopping – the run would go on with the next person until
    /// it is answered, and a No would leave it running. The reminder clears nothing, so nothing is lost without it.</para>
    /// </summary>
    protected override async Task<bool> CanCloseCoreAsync()
    {
        if (!await ConfirmDiscardUnwrittenPfxAsync().ConfigureAwait(true))
        {
            return false;
        }

        return Feedback.RunningWork.HasRunningWrites(this)
            || await Certificates.IssuanceSession.ConfirmCloseAsync(IssuanceCloseReason.CloseCertificatesWindow).ConfigureAwait(true);
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        foreach (var page in Pages)
        {
            page.Refresh();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Services.Sessions.SessionChanged -= OnSessionChanged;
            _documentServices.DocumentRequested -= OnDocumentRequested;
            Status.Front = null;
            foreach (var page in _pages.Values.OfType<IDisposable>())
            {
                page.Dispose();
            }

            _pages.Clear();
            _loadedDocuments.Clear();
        }
    }

    /// <summary><paramref name="request"/>, or <i>Start</i> when the window has no such page.</summary>
    private PkiPageRequest Offered(PkiPageRequest request) =>
        Certificates.Features.Offers(request.Kind) ? request : new PkiPageRequest(PkiPageKind.Start);

    partial void OnSelectedPageIdChanged(string value)
    {
        var kind = Pages.FirstOrDefault(p => string.Equals(p.Id, value, StringComparison.Ordinal))?.Kind ?? PkiPageKind.Start;
        var request = _requested is { } requested && requested.Kind == kind ? requested : null;
        _requested = null;
        Show(kind, request);
    }

    /// <summary>Ctrl+Tab: the next page (after the last, the first).</summary>
    [RelayCommand]
    private void NextPage() => MovePage(1);

    /// <summary>Ctrl+Shift+Tab: the previous page.</summary>
    [RelayCommand]
    private void PreviousPage() => MovePage(-1);

    private void MovePage(int step)
    {
        var index = Pages.ToList().FindIndex(p => p.Kind == CurrentKind);
        SelectedPageId = Pages[(index + step + Pages.Count) % Pages.Count].Id;
    }

    /// <summary>Shows <paramref name="kind"/>'s page (created when first shown) and, once the window is initialized, activates it.</summary>
    private void Show(PkiPageKind kind, PkiPageRequest? request)
    {
        if (IsDisposed)
        {
            return;
        }

        if (!_pages.TryGetValue(kind, out var page))
        {
            page = CreatePage(kind, request);
            _pages[kind] = page;
        }

        SelectedPage = Pages.First(p => p.Kind == kind);
        CurrentPage = page;
        OnPropertyChanged(nameof(CurrentKind));
        Status.Front = (page as IHasPageStatus)?.Status;
        OnPropertyChanged(nameof(FrontStatus));
        if (_initialized)
        {
            Activation = Activate(page, request);
        }
        else
        {
            _initial = request;
        }
    }

    /// <summary>
    /// A page is shown: a P1 document is loaded the first time (it was created with the request) and pointed at what a later
    /// request names; a page of the window applies the request and reads when it needs to.
    /// </summary>
    private Task Activate(object? page, PkiPageRequest? request)
    {
        switch (page)
        {
            case PkiDocumentBase document:
                // A document keeps what a request names until its rows are there, so it can be applied before the first load too
                // (a request that came after the page was created and before the window was initialized).
                if (request?.ToDocumentRequest() is { } documentRequest && document is IPkiRequestTarget target)
                {
                    target.Apply(documentRequest);
                }

                return _loadedDocuments.Add(document) ? document.LoadAsync() : Task.CompletedTask;
            case CertificatesPageBase own:
                return own.ActivateAsync(request);
            default:
                return Task.CompletedTask;
        }
    }

    /// <summary><i>Otwórz szablon/urząd</i> of a hosted P1 document: the window's page of the request.</summary>
    private void OnDocumentRequested(object? sender, PkiDocumentRequest request) =>
        _ = Services.Dispatcher.RunAsync(() => NavigateAsync(PkiPageRequest.From(request)).Forget());

    private void OnSessionChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (!IsDisposed)
        {
            OnPropertyChanged(nameof(WindowTitle));
        }
    });
}
