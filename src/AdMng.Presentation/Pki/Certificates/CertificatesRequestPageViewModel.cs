using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>Wystaw certyfikat…</i> (docs/dev/p2b-certificate-issuance.md): one certificate from a PKCS#10 request file made on any
/// system, or with a new key for a server, for a template of a CA – the request shown decoded, the templates with what they ask
/// for and why they do or do not take it, the plan of <see cref="ICaDatabaseService.PlanRequestAsync"/> in the change preview
/// (rule 5) and, afterwards, what the CA answered. Everything lives in memory only (rules 1 and 2): the key is made in memory,
/// the typed password is read from the two boxes when the preview is made and is never shown back, and only the sealed bytes of
/// a <c>.pfx</c> that could not be written stay until <i>Zapisz plik .pfx ponownie…</i>.
/// </summary>
/// <remarks>
/// <para><b>What the view binds</b> besides <see cref="CertificatesPageBase"/>:</para>
/// <list type="bullet">
/// <item><description>the kind: <see cref="IsFromFile"/> / <see cref="IsServerKey"/>.</description></item>
/// <item><description>from a file: <see cref="RequestFilePath"/> with <see cref="BrowseRequestCommand"/> and
/// <see cref="ReadRequestCommand"/> (Enter), <see cref="RequestError"/>, <see cref="RequestLines"/> (while
/// <see cref="HasRequest"/>) and <see cref="RefusalLines"/>.</description></item>
/// <item><description>CA and template: <see cref="Authorities"/> / <see cref="SelectedAuthority"/>, <see cref="Templates"/> /
/// <see cref="SelectedTemplate"/> (a template that cannot be chosen is disabled by
/// <see cref="RequestTemplateChoiceViewModel.IsSelectable"/> and says why), <see cref="TemplateNotice"/>,
/// <see cref="Requirements"/> and <see cref="TemplateWarnings"/>.</description></item>
/// <item><description>server: <see cref="NameInput"/> with <see cref="AddNameCommand"/>, <see cref="Names"/>
/// (<see cref="RemoveNameCommand"/>), <see cref="NamesProblem"/>, <see cref="CommonName"/> (with
/// <see cref="CommonNameDefault"/>), <see cref="Organization"/>, <see cref="OrganizationalUnit"/>, <see cref="Locality"/>,
/// <see cref="State"/>, <see cref="Country"/>, <see cref="SubjectProblem"/>, the two password boxes
/// (<see cref="PasswordInput"/>, <see cref="RepeatPasswordInput"/>) with <see cref="PasswordProblem"/>,
/// <see cref="PfxPath"/> with <see cref="BrowsePfxCommand"/>, <see cref="EncryptionOptions"/> /
/// <see cref="SelectedEncryption"/> with <see cref="EncryptionWarning"/>.</description></item>
/// <item><description><see cref="PreviewCommand"/> with <see cref="PreviewDisabledReason"/>.</description></item>
/// <item><description>the result panel while <see cref="Result"/> is not null: its texts, <see cref="SaveCertificateCommand"/>,
/// <see cref="SavePfxAgainCommand"/>, <see cref="OpenInCaCommand"/>, <see cref="ShowFolderCommand"/> and
/// <see cref="NewRequestCommand"/>.</description></item>
/// </list>
/// </remarks>
public sealed partial class CertificatesRequestPageViewModel : CertificatesPageBase
{
    private readonly SerialCancellation _work = new();
    private readonly SerialCancellation _reading = new();
    private PkiSnapshot? _snapshot;
    private ProtectedNames? _protected;
    private PkiEscResult? _findings;
    private CertificateRequestInfo? _info;
    private IReadOnlyList<RequestRefusal> _readerRefusals = [];
    private KeyFileErrorKind? _readError;

    // What the operator chose, remembered while the lists are rebuilt.
    private bool _authorityChosen;
    private CaTarget? _wantedCa;
    private string? _wantedTemplate;

    // The page sets its own choices: no rebuild is started for them.
    private bool _applying;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesRequestPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.Request, navigate)
    {
        _applying = true;
        BuildEncryptionOptions();
        _applying = false;
        UpdateServerTexts();
    }

    /// <summary>From a request file, or with a new key for a server.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFromFile), nameof(IsServerKey))]
    public partial CertificateRequestKind RequestKind { get; set; }

    public bool IsFromFile
    {
        get => RequestKind == CertificateRequestKind.FromFile;
        set
        {
            if (value)
            {
                RequestKind = CertificateRequestKind.FromFile;
            }
        }
    }

    public bool IsServerKey
    {
        get => RequestKind == CertificateRequestKind.ServerKey;
        set
        {
            if (value)
            {
                RequestKind = CertificateRequestKind.ServerKey;
            }
        }
    }

    /// <summary>The host can read request files.</summary>
    public bool CanReadRequestFiles => Services.Files is not null;

    /// <summary>The host can make a server key and write its <c>.pfx</c>.</summary>
    public bool CanMakeServerKeys => Services.Files is not null && Services.ServerIssuer is not null;

    /// <summary>The path of the request file.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadRequestCommand))]
    public partial string RequestFilePath { get; set; } = string.Empty;

    /// <summary>Why the file could not be read, else empty.</summary>
    [ObservableProperty]
    public partial string RequestError { get; private set; } = string.Empty;

    /// <summary>What the request says, label and value (names of the request: in memory only).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PkiDetailLine> RequestLines { get; private set; } = [];

    /// <summary>Why no template can take the request (also the file that is no request).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> RefusalLines { get; private set; } = [];

    /// <summary>A readable PKCS#10 was read.</summary>
    public bool HasRequest => _info is not null;

    /// <summary>The enterprise CAs of the forest.</summary>
    public BulkObservableCollection<CaAuthorityChoice> Authorities { get; } = [];

    [ObservableProperty]
    public partial CaAuthorityChoice? SelectedAuthority { get; set; }

    /// <summary>Every template the chosen CA publishes, the ones that take the request first.</summary>
    public BulkObservableCollection<RequestTemplateChoiceViewModel> Templates { get; } = [];

    [ObservableProperty]
    public partial RequestTemplateChoiceViewModel? SelectedTemplate { get; set; }

    /// <summary>Why no template is listed or none can be chosen, else empty.</summary>
    [ObservableProperty]
    public partial string TemplateNotice { get; private set; } = string.Empty;

    /// <summary>What the chosen template asks for, in sentences.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Requirements { get; private set; } = [];

    /// <summary>What to know about the chosen template and the request.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> TemplateWarnings { get; private set; } = [];

    /// <summary>F5 reads the request again with the rest of the page.</summary>
    protected override Task RefreshSourcesAsync(CancellationToken cancellationToken) =>
        Services.Pki.Snapshot.GetAsync(true, null, cancellationToken);

    protected override PageStatus? PageLastingState
    {
        get
        {
            if (HasUnwrittenPfx)
            {
                return PageStatus.Attention(
                    Localizer[L.CertificatesRequest.UnwrittenLasting],
                    new PageStatusLog(L.CertificatesRequest.UnwrittenLasting),
                    new PageStatusAction(Localizer[L.CertificatesRequest.CommandSavePfxAgain], SavePfxAgainCommand),
                    canClose: false);
            }

            if (IsServerKey ? !CanMakeServerKeys : !CanReadRequestFiles)
            {
                return PageStatus.Attention(
                    Localizer[L.CertificatesRequest.NotAvailable], new PageStatusLog(L.CertificatesRequest.NotAvailable), canClose: false);
            }

            var availability = Services.Ca.Availability;
            return availability.State == CaClientState.Available
                ? null
                : PageStatus.Attention(AvailabilityText(availability), new PageStatusLog(L.CertificatesCa.ClientStateKey(availability.State)), canClose: false);
        }
    }

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        ReportStage(L.CertificatesIssue.StageTemplates);
        var snapshot = await Services.Pki.Snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(true);
        var controllers = await Services.Pki.Snapshot.GetDomainControllersAsync(IsRefresh, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        _snapshot = snapshot;
        _protected = ProtectedNames.Of(session.Info, controllers);
        ShowAuthorities();
        ShowRequest();
        BuildTemplates();
        var findings = await Services.Lookups.GetFindingsAsync(session, IsRefresh, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        _findings = findings;
        UpdateSelectedTemplate();
        UpdateSummary();
    }

    protected override void OnClear()
    {
        _work.Cancel();
        _wantedCa ??= SelectedAuthority?.Ca;
        _snapshot = null;
        _protected = null;
        _findings = null;
        _applying = true;
        SelectedAuthority = null;
        Authorities.ReplaceAll([]);
        SelectedTemplate = null;
        Templates.ReplaceAll([]);
        _applying = false;
        TemplateNotice = string.Empty;
        Requirements = [];
        TemplateWarnings = [];
        ClearPasswordBoxes();
        ForgetResult();
        SetSummary(string.Empty);
    }

    protected override void OnLoadInterrupted() => UpdateSummary();

    protected override void RefreshCommands() => RefreshActions();

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        ShowRequest();
        BuildEncryptionOptions();
        BuildTemplates();
        UpdateServerTexts();
        DescribeResult();
        UpdateSummary();
        RefreshActions();
    }

    protected override void Dispose(bool disposing)
    {
        _work.Cancel();
        _reading.Cancel();
        ClearPasswordBoxes();
        _info = null;
        Result = null;
        base.Dispose(disposing);
    }

    /// <summary><i>Przeglądaj…</i>: chooses the request file and reads it.</summary>
    [RelayCommand]
    private async Task BrowseRequestAsync()
    {
        var path = await Services.Ui.Files
            .OpenFileAsync(
                Localizer[L.CertificatesRequest.OpenTitle],
                [
                    new FileFilter(Localizer[L.CertificatesRequest.RequestFilter], "*.req;*.csr;*.p10;*.pem;*.der;*.txt"),
                    new FileFilter(Localizer[L.CertificatesRequest.AllFilesFilter], "*.*"),
                ])
            .ConfigureAwait(true);
        if (path is null || IsDisposed)
        {
            return;
        }

        RequestFilePath = path;
        await ReadRequestAsync().ConfigureAwait(true);
    }

    /// <summary>Reads and decodes the request file (at most 64 KiB).</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadRequestAsync()
    {
        var path = RequestFilePath.Trim();
        ForgetRequest();
        if (path.Length == 0 || Services.Files is not { } files)
        {
            BuildTemplates();
            return;
        }

        var token = _reading.Next();
        try
        {
            var bytes = await files.ReadAsync(path, CertificateRequestReader.MaximumSize, token).ConfigureAwait(true);
            var reading = await Task.Run(() => CertificateRequestReader.Read(bytes), token).ConfigureAwait(true);
            if (token.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            _info = reading.Request;
            _readerRefusals = reading.Refusals;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (KeyFileException ex)
        {
            if (token.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            if (ex.Kind == KeyFileErrorKind.TooLarge)
            {
                _readerRefusals = [RequestRefusal.TooLarge];
            }
            else
            {
                _readError = ex.Kind;
            }
        }

        ShowRequest();
        ChoosePreferredAuthority();
        BuildTemplates();
        UpdateSummary();
        RefreshActions();
    }

    private bool CanRead() => Services.Files is not null && !string.IsNullOrWhiteSpace(RequestFilePath);

    /// <summary>The path was changed: the request that was read, or is being read, is not the one of the box any more.</summary>
    partial void OnRequestFilePathChanged(string value)
    {
        _reading.Cancel();
        if (_info is not null || _readError is not null || _readerRefusals.Count > 0)
        {
            ForgetRequest();
            ShowRequest();
            BuildTemplates();
            UpdateSummary();
            RefreshActions();
        }
    }

    partial void OnRequestKindChanged(CertificateRequestKind value)
    {
        ChoosePreferredAuthority();
        BuildTemplates();
        UpdateSummary();
        UpdateLasting();
        RefreshActions();
    }

    partial void OnSelectedAuthorityChanged(CaAuthorityChoice? value)
    {
        if (!_applying && value is not null)
        {
            _authorityChosen = true;
            _wantedCa = value.Ca;
            BuildTemplates();
            UpdateSummary();
            RefreshActions();
        }
    }

    partial void OnSelectedTemplateChanged(RequestTemplateChoiceViewModel? value)
    {
        if (!_applying)
        {
            _wantedTemplate = value?.Cn ?? _wantedTemplate;
            UpdateSelectedTemplate();
            RefreshActions();
        }
    }

    private void ForgetRequest()
    {
        _info = null;
        _readerRefusals = [];
        _readError = null;
        RequestLines = [];
        RefusalLines = [];
        RequestError = string.Empty;
        OnPropertyChanged(nameof(HasRequest));
    }

    /// <summary>The decoded request and why it is refused, in the UI language.</summary>
    private void ShowRequest()
    {
        RequestError = _readError is { } error
            ? Localizer.Format(L.CertificatesRequest.ReadFailed, Services.Errors.TranslateKeyFile(error))
            : string.Empty;
        RequestLines = _info is { } info ? DescribeRequest(info) : [];
        var refusals = _info is { } read ? RequestRefusals.Of(read, _protected) : _readerRefusals;
        RefusalLines = [.. refusals.Select(r => Localizer[DisplayNames.IssueKey(RequestIssueCodes.Of(r))])];
        OnPropertyChanged(nameof(HasRequest));
    }

    private List<PkiDetailLine> DescribeRequest(CertificateRequestInfo info)
    {
        var lines = new List<PkiDetailLine>();
        var none = Localizer[L.CertificatesRequest.None];
        void Add(string key, string value) => lines.Add(new PkiDetailLine(Localizer[key], value));

        Add(L.CertificatesRequest.LabelSubject, info.Subject.Length > 0 ? info.Subject : none);
        Add(L.CertificatesRequest.LabelNames, info.Names.Count > 0
            ? string.Join(Environment.NewLine, info.Names.Select(n => Localizer.Format(L.CertificatesRequest.NameKindKey(n.Kind), n.Value)))
            : none);
        Add(L.CertificatesRequest.LabelKey, KeyText(info));
        Add(L.CertificatesRequest.LabelSignature, Localizer[info.SignatureValid ? L.CertificatesRequest.SignatureValid : L.CertificatesRequest.SignatureInvalid]);
        if (info.Template.IsNamed)
        {
            Add(L.CertificatesRequest.LabelNamedTemplate, string.Join(", ", info.Template.Names.Concat(info.Template.Oids.Select(TemplateNameOfOid))));
        }

        if (info.Purposes.Count > 0)
        {
            Add(L.CertificatesRequest.LabelPurposes, PkiDisplay.Purposes(Localizer, info.Purposes));
        }

        if (info.OtherExtensions.Count > 0)
        {
            Add(L.CertificatesRequest.LabelExtensions, string.Join(", ", info.OtherExtensions));
        }

        if (info.HasChallengePassword)
        {
            Add(L.CertificatesRequest.LabelChallenge, Localizer[L.CertificatesRequest.ChallengePresent]);
        }

        return lines;
    }

    private string KeyText(CertificateRequestInfo info) => info.KeyAlgorithm == RequestKeyAlgorithm.Other
        ? Localizer[L.CertificatesRequest.KeyUnsupported]
        : Localizer.Format(L.Pki.KeyText, AlgorithmText(info.KeyAlgorithm), info.KeySize.ToString(Localizer.Culture));

    private static string AlgorithmText(RequestKeyAlgorithm algorithm) => algorithm switch
    {
        RequestKeyAlgorithm.Rsa => "RSA",
        RequestKeyAlgorithm.Ecdsa => "ECDSA",
        _ => "?",
    };

    private string TemplateNameOfOid(string oid) =>
        _snapshot?.Templates.FirstOrDefault(t => string.Equals(t.Oid, oid, StringComparison.Ordinal)) is { } template
            ? template.DisplayName ?? template.Cn
            : oid;

    private void ShowAuthorities()
    {
        var choices = _snapshot is { } snapshot
            ? snapshot.EnterpriseCas.Select(CaTarget.Of).OfType<CaTarget>().Distinct().Select(c => new CaAuthorityChoice(c)).ToList()
            : [];
        var wanted = _wantedCa ?? SelectedAuthority?.Ca;
        _applying = true;
        SelectedAuthority = null;
        Authorities.ReplaceAll(choices);
        SelectedAuthority = (_authorityChosen ? choices.FirstOrDefault(c => c.Ca == wanted) : null)
            ?? Preferred(choices)
            ?? choices.FirstOrDefault();
        _applying = false;
    }

    /// <summary>Unless the operator chose a CA: one that has a template that takes the request.</summary>
    private void ChoosePreferredAuthority()
    {
        if (_authorityChosen || Preferred([.. Authorities]) is not { } preferred || preferred == SelectedAuthority)
        {
            return;
        }

        _applying = true;
        SelectedAuthority = preferred;
        _applying = false;
    }

    private CaAuthorityChoice? Preferred(IReadOnlyList<CaAuthorityChoice> choices)
    {
        if (_snapshot is not { } snapshot || Facts() is not { } facts)
        {
            return null;
        }

        var shown = SelectedAuthority is { } current && choices.Contains(current) ? current : null;
        return (shown is not null && Takes(shown) ? shown : null) ?? choices.FirstOrDefault(Takes);

        bool Takes(CaAuthorityChoice choice) => RequestTemplateFit.ForCa(snapshot, choice.Ca, facts, null).Any(f => f.IsSelectable);
    }

    /// <summary>What the template rules need of the request or of the typed names; null while there is no request.</summary>
    private RequestFacts? Facts() => IsServerKey
        ? RequestFacts.Server(ValidNames()) with { HasAlternativeName = true, HasWildcard = HasWildcardName() }
        : _info is { } info ? RequestFacts.Of(info) : null;

    private void BuildTemplates()
    {
        var facts = Facts();
        // A request refused whatever the template is (3): every template stays listed, none can be chosen.
        var refused = IsFromFile && _info is { } read && RequestRefusals.Of(read, _protected).Count > 0;
        List<RequestTemplateChoiceViewModel> list = [];
        if (_snapshot is { } snapshot && SelectedAuthority is { } authority && facts is not null)
        {
            list = [.. RequestTemplateFit.ForCa(snapshot, authority.Ca, facts, _findings)
                .Select(fit => Describe(fit, refused))
                .OrderByDescending(t => t.IsSelectable)
                .ThenBy(t => t.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))];
        }

        var wanted = _wantedTemplate;
        var selectable = list.Where(t => t.IsSelectable).ToList();
        _applying = true;
        SelectedTemplate = null;
        Templates.ReplaceAll(list);
        SelectedTemplate = selectable.FirstOrDefault(t => string.Equals(t.Cn, wanted, StringComparison.OrdinalIgnoreCase))
            ?? (selectable.Count == 1 ? selectable[0] : null);
        _applying = false;
        TemplateNotice = _snapshot is null ? string.Empty
            : Authorities.Count == 0 ? Localizer[L.CertificatesWindow.StartNoAuthorities]
            : facts is null ? Localizer[L.CertificatesRequest.TemplateOpenRequestFirst]
            : list.Count == 0 ? Localizer[L.CertificatesRequest.TemplateNonePublished]
            : refused ? Localizer[L.CertificatesRequest.TemplateRequestRefused]
            : selectable.Count == 0 ? Localizer[L.CertificatesRequest.TemplateNoneFits]
            : string.Empty;
        UpdateSelectedTemplate();
    }

    private RequestTemplateChoiceViewModel Describe(RequestTemplateFitResult fit, bool requestRefused)
    {
        var template = fit.Template;
        var algorithm = RequestTemplateFit.RequiredAlgorithm(template);
        var key = Localizer.Format(L.CertificatesRequest.KeyAtLeast, AlgorithmText(algorithm), MinimumKeyBits(template, algorithm).ToString(Localizer.Culture));
        var details = Localizer.Format(L.CertificatesRequest.TemplateDetails, PkiDisplay.Period(Localizer, template.Validity), key);
        var blockers = fit.Blockers.Count == 0
            ? string.Empty
            : Localizer.Format(L.CertificatesRequest.TemplateBlocked, string.Join("; ", fit.Blockers.Select(b => Localizer[L.CertificatesRequest.BlockerKey(b)])));
        return new RequestTemplateChoiceViewModel(fit, details, blockers, requestRefused);
    }

    /// <summary>The smallest key: the template's, and for a key the program makes never below 2048 bits.</summary>
    private int MinimumKeyBits(CertificateTemplate template, RequestKeyAlgorithm algorithm) => algorithm == RequestKeyAlgorithm.Rsa
        ? Math.Max(template.MinimalKeySize ?? 0, EoboRequestBuilder.MinimumKeySize)
        : template.MinimalKeySize ?? 256;

    private void UpdateSelectedTemplate()
    {
        if (SelectedTemplate is not { } choice || Facts() is not { } facts)
        {
            Requirements = [];
            TemplateWarnings = [];
            return;
        }

        var template = choice.Template;
        var algorithm = RequestTemplateFit.RequiredAlgorithm(template);
        var requirements = new List<string>
        {
            Localizer[template.EnrolleeSuppliesSubject
                ? L.CertificatesRequest.RequirementNamesFromRequest
                : L.CertificatesRequest.RequirementNamesFromDirectory],
            Localizer[L.CertificatesRequest.RequirementCaSets],
            Localizer.Format(L.CertificatesRequest.RequirementPurposes, PkiDisplay.Purposes(Localizer, template.EffectiveEku)),
            Localizer.Format(L.CertificatesRequest.RequirementKey, AlgorithmText(algorithm), MinimumKeyBits(template, algorithm).ToString(Localizer.Culture)),
            Localizer[(template.PrivateKeyFlag & SigningTemplateFit.ExportableKeyFlag) != 0
                ? L.CertificatesRequest.RequirementExportAllowed
                : L.CertificatesRequest.RequirementExportForbidden],
            Localizer[template.RequiresManagerApproval ? L.CertificatesRequest.RequirementApproval : L.CertificatesRequest.RequirementNoApproval],
        };
        if (template.RaSignatures > 0)
        {
            requirements.Add(Localizer.Format(L.CertificatesRequest.RequirementSignatures, template.RaSignatures.ToString(Localizer.Culture)));
        }

        requirements.Add(Localizer.Format(L.CertificatesRequest.RequirementValidity, PkiDisplay.Period(Localizer, template.Validity)));
        Requirements = requirements;

        var codes = (_findings?.Findings ?? [])
            .Where(f => f.Area == PkiFindingArea.Template && f.ObjectId == template.ObjectGuid)
            .Select(f => f.Code)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var warnings = RequestTemplateFit.Evaluate(template, facts, codes.Count > 0).Warnings;
        TemplateWarnings =
        [
            .. L.CertificatesRequest.Warnings.Where(w => warnings.HasFlag(w)).Select(w => w == RequestTemplateWarnings.EscFindings
                ? Localizer.Format(L.CertificatesRequest.WarningKey(w), string.Join(", ", codes.Select(c => Localizer[PkiFindingText.TitleKey(c)])))
                : Localizer[L.CertificatesRequest.WarningKey(w)]),
        ];
    }

    private void UpdateSummary() => SetSummary(Templates.Count == 0
        ? string.Empty
        : Localizer.Format(
            L.CertificatesRequest.TemplatesSummary,
            PkiDisplay.Count(Localizer, Templates.Count(t => t.IsSelectable)),
            PkiDisplay.Count(Localizer, Templates.Count)));

    private string AvailabilityText(CaClientAvailability availability) =>
        availability is { State: CaClientState.NeedsWindowsAccount, AccountName: { } account }
            ? Localizer.Format(L.CertificatesCa.NeedsWindowsAccountNamed, account)
            : Localizer.Format(L.CertificatesWindow.StartReach, Localizer[L.CertificatesCa.ClientStateKey(availability.State)]);

    private void RefreshActions()
    {
        ReadRequestCommand.NotifyCanExecuteChanged();
        AddNameCommand.NotifyCanExecuteChanged();
        PreviewCommand.NotifyCanExecuteChanged();
        SaveCertificateCommand.NotifyCanExecuteChanged();
        SavePfxAgainCommand.NotifyCanExecuteChanged();
        OpenInCaCommand.NotifyCanExecuteChanged();
        ShowFolderCommand.NotifyCanExecuteChanged();
        NewRequestCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(PreviewDisabledReason));
    }
}
