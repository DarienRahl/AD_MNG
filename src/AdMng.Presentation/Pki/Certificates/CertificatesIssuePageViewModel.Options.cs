using AdMng.Core.Ldap;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The steps <i>Urząd i szablon</i>, <i>Agent</i> and <i>Pliki i hasła</i> (docs/dev/p-certificate-services.md 3.3).</summary>
public sealed partial class CertificatesIssuePageViewModel
{
    /// <summary>How many people the folder layout preview shows.</summary>
    public const int LayoutPreviewCount = 5;

    private PkiSnapshot? _snapshot;
    private IReadOnlyList<SigningTemplateFitResult> _fits = [];
    private IReadOnlyList<PkiHealthRow> _health = [];
    private EnrollmentAgentList? _agentList;
    private KeyFilePassword? _typed;
    private string? _passwordProblemKey;

    /// <summary>The templates an enterprise CA publishes, the selectable ones first.</summary>
    public BulkObservableCollection<IssueTemplateViewModel> Templates { get; } = [];

    /// <summary>The CAs that publish the chosen template.</summary>
    public BulkObservableCollection<IssueCaViewModel> Authorities { get; } = [];

    /// <summary>The operator's enrollment-agent certificates.</summary>
    public BulkObservableCollection<IssueAgentViewModel> Agents { get; } = [];

    /// <summary>Where the files of the first people go.</summary>
    public BulkObservableCollection<IssueLayoutViewModel> LayoutPreview { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial IssueTemplateViewModel? SelectedTemplate { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial IssueCaViewModel? SelectedAuthority { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial IssueAgentViewModel? SelectedAgent { get; set; }

    /// <summary>Why nothing can be chosen (no publishing CA, no usable template); empty otherwise.</summary>
    [ObservableProperty]
    public partial string TemplateNotice { get; private set; } = string.Empty;

    /// <summary>How the agent certificate was chosen, or why there is none.</summary>
    [ObservableProperty]
    public partial string AgentNotice { get; private set; } = string.Empty;

    /// <summary>The root folder of the key files.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    [NotifyPropertyChangedFor(nameof(IsRootValid), nameof(RootProblem))]
    public partial string RootFolder { get; set; }

    /// <summary>
    /// The wizard offers <c>.sig</c> files (<see cref="CertificateFeatures.SigFiles"/>): the view shows <see cref="WriteSig"/>
    /// and <see cref="ForcePasswordChange"/> only then; without it both stay off and every run writes <c>.pfx</c> files only.
    /// </summary>
    public bool OffersSig => Services.Features.SigFiles;

    /// <summary>Write the <c>.sig</c> files too.</summary>
    [ObservableProperty]
    public partial bool WriteSig { get; set; }

    public IReadOnlyList<Option<KeyFilePfxEncryption>> EncryptionOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EncryptionWarning))]
    public partial Option<KeyFilePfxEncryption>? SelectedEncryption { get; set; }

    /// <summary>The <c>.sig</c> asks for a new password at first use.</summary>
    [ObservableProperty]
    public partial bool ForcePasswordChange { get; set; }

    /// <summary>The operator types the password (one person only).</summary>
    [ObservableProperty]
    public partial bool UseTypedPassword { get; set; }

    /// <summary>Why the typed password is refused; empty otherwise.</summary>
    [ObservableProperty]
    public partial string PasswordProblem { get; private set; } = string.Empty;

    /// <summary>The first password box of the view (read only when the plan is made).</summary>
    public IPasswordInput? PasswordInput { get; set; }

    /// <summary>The repeated password box.</summary>
    public IPasswordInput? RepeatPasswordInput { get; set; }

    /// <summary>A typed password is only for one person.</summary>
    public bool CanTypePassword => TickedCount == 1;

    /// <summary>"Hasła losowe, 16 znaków (z ustawień)".</summary>
    public string GeneratedPasswordText => Localizer.Format(L.CertificatesIssue.GeneratedPasswords, PasswordLength);

    public bool IsRootValid => !string.IsNullOrWhiteSpace(RootFolder) && Path.IsPathFullyQualified(RootFolder.Trim());

    public string RootProblem => IsRootValid ? string.Empty : Localizer[L.CertificatesIssue.RootMissing];

    public string EncryptionWarning =>
        SelectedEncryption?.Value == KeyFilePfxEncryption.TripleDesSha1 ? Localizer[L.CertificatesIssue.ThreeDesWarning] : string.Empty;

    /// <summary>"…i jeszcze 7" below the preview; empty when it shows everyone.</summary>
    public string LayoutMore => TickedCount > LayoutPreview.Count && LayoutPreview.Count > 0
        ? Localizer.Format(L.CertificatesIssue.LayoutMore, PkiDisplay.Count(Localizer, TickedCount - LayoutPreview.Count))
        : string.Empty;

    private int PasswordLength => Math.Clamp(Services.Settings.Current.Pki.KeyFilePassphraseLength, KeyFilePassword.MinimumLength, KeyFilePassword.MaximumLength);

    /// <summary><i>Przeglądaj…</i>.</summary>
    [RelayCommand]
    private async Task BrowseRootAsync()
    {
        var chosen = await Services.Dialogs.PickFolderAsync(Localizer[L.CertificatesIssue.PickRootTitle], RootFolder).ConfigureAwait(true);
        if (chosen is not null && !IsDisposed)
        {
            RootFolder = chosen;
        }
    }

    partial void OnRootFolderChanged(string value) => RefreshLayout();

    partial void OnWriteSigChanged(bool value) => RefreshLayout();

    partial void OnUseTypedPasswordChanged(bool value) => ShowPasswordProblem(null);

    partial void OnSelectedTemplateChanged(IssueTemplateViewModel? value)
    {
        var remembered = SelectedAuthority?.Target;
        Authorities.ReplaceAll([.. (value?.Fit.Cas ?? []).Select(DescribeAuthority)]);
        SelectedAuthority = Authorities.FirstOrDefault(a => a.Target == remembered) ?? (Authorities.Count == 1 ? Authorities[0] : null);
    }

    private IssueCaViewModel DescribeAuthority(CaTarget ca)
    {
        var guid = _snapshot?.EnterpriseCas
            .FirstOrDefault(e => DistinguishedName.AreEqual(e.Dn, ca.EnrollmentServiceDn))?.ObjectGuid;
        var health = guid is { } id ? CertificateTexts.CaHealth(_health, id) : PkiHealthStatus.Unknown;
        return new IssueCaViewModel(ca, health, PkiDisplay.Status(Localizer, health));
    }

    private void BuildOptions()
    {
        var chosen = SelectedEncryption?.Value ?? KeyFilePfxEncryption.Aes256Sha256;
        EncryptionOptions =
        [
            new(KeyFilePfxEncryption.Aes256Sha256, Localizer[L.CertificatesIssue.EncryptionAes]),
            new(KeyFilePfxEncryption.TripleDesSha1, Localizer[L.CertificatesIssue.EncryptionTripleDes]),
        ];
        OnPropertyChanged(nameof(EncryptionOptions));
        SelectedEncryption = EncryptionOptions.First(o => o.Value == chosen);
    }

    /// <summary>The templates of the snapshot that a CA publishes; the chosen one stays, else the remembered or the only one.</summary>
    private void ShowTemplates(PkiSnapshot snapshot, IReadOnlyList<SigningTemplateFitResult> fits)
    {
        _snapshot = snapshot;
        _fits = fits;
        _health = PkiHealth.Evaluate(snapshot, Services.Settings.Current.Pki.Thresholds(), Services.Time.GetUtcNow(), Services.Pki.Snapshot.HttpResults);
        BuildTemplates(SelectedTemplate?.Cn ?? Services.Settings.Current.Pki.SigningTemplate);
    }

    private void BuildTemplates(string? wanted)
    {
        var byCn = _snapshot?.Templates.GroupBy(t => t.Cn, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, CertificateTemplate>(StringComparer.OrdinalIgnoreCase);
        var list = _fits
            .Where(f => f.Cas.Count > 0 && byCn.ContainsKey(f.TemplateCn))
            .Select(f => DescribeTemplate(byCn[f.TemplateCn], f))
            .OrderByDescending(t => t.IsSelectable)
            .ThenBy(t => t.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .ToList();
        var authority = SelectedAuthority?.Target;
        SelectedTemplate = null;
        Templates.ReplaceAll(list);
        var selectable = list.Where(t => t.IsSelectable).ToList();
        SelectedTemplate = selectable.FirstOrDefault(t => string.Equals(t.Cn, wanted, StringComparison.OrdinalIgnoreCase))
            ?? (selectable.Count == 1 ? selectable[0] : null);
        if (authority is not null && Authorities.FirstOrDefault(a => a.Target == authority) is { } same)
        {
            SelectedAuthority = same;
        }

        TemplateNotice = list.Count == 0
            ? Localizer[L.CertificatesIssue.NoPublishingAuthority]
            : selectable.Count == 0 ? Localizer[L.CertificatesIssue.NoSelectableTemplate] : string.Empty;
    }

    private IssueTemplateViewModel DescribeTemplate(CertificateTemplate template, SigningTemplateFitResult fit)
    {
        var blockers = fit.Blockers.Count == 0
            ? string.Empty
            : Localizer.Format(L.CertificatesIssue.TemplateBlocked, string.Join("; ", fit.Blockers.Select(b => Localizer[L.CertificatesIssue.BlockerKey(b)])));
        var warnings = string.Join(" ", L.CertificatesIssue.TemplateWarnings
            .Where(w => fit.Warnings.HasFlag(w))
            .Select(w => Localizer[L.CertificatesIssue.TemplateWarningKey(w)]));
        var key = template.MinimalKeySize is { } bits ? Localizer.Format(L.PkiTemplates.KeyBits, bits.ToString(Localizer.Culture)) : Localizer[L.Pki.None];
        var details = Localizer.Format(L.CertificatesIssue.TemplateDetails, PkiDisplay.Period(Localizer, template.Validity), key);
        return new IssueTemplateViewModel(template, fit, details, blockers, warnings);
    }

    private void ShowAgents(EnrollmentAgentList agents)
    {
        _agentList = agents;
        BuildAgents(SelectedAgent?.Agent);
    }

    private void BuildAgents(EnrollmentAgentRef? wanted)
    {
        var list = (_agentList?.Candidates ?? []).Select(DescribeAgent).ToList();
        SelectedAgent = null;
        Agents.ReplaceAll(list);
        var chosen = _agentList?.Chosen?.Agent;
        SelectedAgent = list.FirstOrDefault(a => a.IsUsable && a.Agent == wanted)
            ?? list.FirstOrDefault(a => a.IsUsable && a.Agent == chosen);
        AgentNotice = list.Count == 0
            ? Localizer[L.CertificatesIssue.NoAgent]
            : !list.Any(a => a.IsUsable) ? Localizer[L.CertificatesIssue.NoUsableAgent]
            : chosen is null ? Localizer[L.CertificatesIssue.PickAgent]
            : string.Equals(Services.Settings.Current.Pki.EnrollmentAgentThumbprint, chosen.Thumbprint, StringComparison.OrdinalIgnoreCase)
                ? Localizer[L.CertificatesIssue.AgentRemembered]
                : Localizer[L.CertificatesIssue.AgentMatched];
    }

    private IssueAgentViewModel DescribeAgent(EnrollmentAgentCandidate candidate)
    {
        var certificate = candidate.Certificate;
        var store = Localizer[L.CertificatesIssue.AgentStoreKey(candidate.Agent.Location)];
        if (candidate.IsHardwareKey)
        {
            store += " · " + Localizer[L.CertificatesIssue.AgentHardwareKey];
        }

        if (candidate.NeedsElevation)
        {
            store += " · " + Localizer[L.CertificatesIssue.AgentNeedsElevation];
        }

        return new IssueAgentViewModel(candidate)
        {
            Subject = CertificateTexts.Name(certificate.Subject),
            Issuer = CertificateTexts.Name(certificate.Issuer),
            PeriodText = Localizer.Format(L.CertificatesIssue.Period, PkiDisplay.Day(Localizer, certificate.NotBefore), PkiDisplay.Day(Localizer, certificate.NotAfter)),
            ValidityText = Localizer[L.CertificatesIssue.AgentValidityKey(candidate.Validity)],
            ChainText = Localizer[L.CertificatesIssue.AgentChainKey(candidate.Chain)],
            RevocationText = CertificateTexts.Revocation(Localizer, candidate.Revocation),
            StoreText = store,
        };
    }

    private void RefreshLayout()
    {
        OnPropertyChanged(nameof(CanTypePassword));
        if (!CanTypePassword)
        {
            UseTypedPassword = false;
        }

        if (!IsRootValid)
        {
            LayoutPreview.ReplaceAll([]);
        }
        else
        {
            var root = RootFolder.Trim();
            LayoutPreview.ReplaceAll(
            [
                .. Ticked.Take(LayoutPreviewCount).Select(p =>
                {
                    var layout = KeyFileNames.Layout(p.Person);
                    var paths = new List<string> { Path.Combine(root, layout.FolderName, layout.PfxFileName) };
                    if (OffersSig && WriteSig)
                    {
                        paths.Add(Path.Combine(root, layout.FolderName, layout.SigFileName));
                    }

                    return new IssueLayoutViewModel(p.Name, string.Join(Environment.NewLine, paths));
                }),
            ]);
        }

        OnPropertyChanged(nameof(LayoutMore));
        OnPropertyChanged(nameof(GeneratedPasswordText));
    }

    private void RebuildOptionTexts()
    {
        BuildTemplates(SelectedTemplate?.Cn);
        BuildAgents(SelectedAgent?.Agent);
        ShowPasswordProblem(_passwordProblemKey);
        RefreshLayout();
        OnPropertyChanged(nameof(RootProblem));
        OnPropertyChanged(nameof(EncryptionWarning));
    }

    private void ShowPasswordProblem(string? key)
    {
        _passwordProblemKey = key;
        PasswordProblem = key is null ? string.Empty : Localizer[key];
    }

    /// <summary>
    /// The password of the plan from the two boxes: null with random passwords (or several people), false when the typed one is
    /// refused (the problem is shown). The boxes are read once and cleared after the plan was made.
    /// </summary>
    private bool TryReadTypedPassword(out KeyFilePassword? typed)
    {
        typed = null;
        ShowPasswordProblem(null);
        if (!UseTypedPassword || !CanTypePassword)
        {
            return true;
        }

        var first = PasswordInput?.GetPassword() ?? string.Empty;
        var repeated = RepeatPasswordInput?.GetPassword() ?? string.Empty;
        if (!string.Equals(first, repeated, StringComparison.Ordinal))
        {
            ShowPasswordProblem(L.CertificatesIssue.PasswordMismatch);
            return false;
        }

        var problem = KeyFilePassword.Check(first);
        if (problem != KeyFilePasswordProblem.None)
        {
            ShowPasswordProblem(L.CertificatesIssue.TypedPasswordKey(problem));
            return false;
        }

        typed = KeyFilePassword.FromTyped(first);
        return true;
    }

    private void ForgetTypedPassword()
    {
        _typed?.Dispose();
        _typed = null;
    }

    private void ClearPasswordBoxes()
    {
        PasswordInput?.Clear();
        RepeatPasswordInput?.Clear();
    }
}
