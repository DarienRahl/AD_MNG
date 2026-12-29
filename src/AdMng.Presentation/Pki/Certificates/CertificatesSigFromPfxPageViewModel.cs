using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>How the password of the new <c>.sig</c> is chosen (<i>Utwórz .sig z pliku .pfx…</i>).</summary>
public enum SigPasswordChoice
{
    /// <summary>The password of the <c>.pfx</c>.</summary>
    KeepPfxPassword,

    /// <summary>A new random password.</summary>
    Generate,

    /// <summary>A password the operator types.</summary>
    Typed,
}

/// <summary>
/// <i>Utwórz .sig z pliku .pfx…</i> (docs/dev/p-certificate-services.md 3.3): a <c>.pfx</c> the operator chooses is read with its
/// password in memory (never into a key store), its certificate is shown, the folder's owner is checked and the <c>.sig</c> (and,
/// when asked, a new <c>.pfx</c>) is written next to it; earlier files are renamed to <c>.bak_&lt;time&gt;</c>. A generated password is
/// kept by the connection's <see cref="IIssuanceSession"/> until shown or copied. Nothing of the key leaves memory (rules 1, 2);
/// the content is cleared after the write and when the page closes. The window creates the page only while the program offers
/// <c>.sig</c> files (<see cref="CertificateFeatures.SigFiles"/>; the service refuses to write one otherwise).
/// </summary>
/// <remarks>
/// <b>What the view binds</b> besides <see cref="CertificatesPageBase"/>: <c>PageContent</c> – <see cref="PfxPath"/> with
/// <see cref="ChoosePfxCommand"/>, the password box (<see cref="PfxPasswordInput"/>) with <see cref="ReadCommand"/> and
/// <see cref="PfxProblem"/>; while <see cref="IsRead"/>: <see cref="SubjectText"/>, <see cref="TemplateText"/>,
/// <see cref="ValidityText"/> (<see cref="ValidityWarning"/>), <see cref="SerialText"/>, <see cref="IssuerText"/>,
/// <see cref="AccountText"/>, <see cref="OwnerText"/> with the tick <see cref="IsOwnerConfirmed"/> (while
/// <see cref="NeedsOwnerConfirmation"/>), <see cref="PasswordChoices"/> / <see cref="SelectedPasswordChoice"/> with the two boxes
/// (<see cref="NewPasswordInput"/>, <see cref="RepeatPasswordInput"/>, enabled while <see cref="IsTypedChoice"/>) and
/// <see cref="PasswordProblem"/>, <see cref="WritePfx"/>, <see cref="EncryptionOptions"/> / <see cref="SelectedEncryption"/> with
/// <see cref="EncryptionWarning"/>, <see cref="ForcePasswordChange"/>, <see cref="WriteCommand"/>; after it
/// <see cref="ResultText"/> with <see cref="ShowFolderCommand"/> and <see cref="NextPfxCommand"/>; always the list of
/// <see cref="HeldPasswords"/> (<see cref="ClearPasswordsCommand"/>).
/// </remarks>
public sealed partial class CertificatesSigFromPfxPageViewModel : CertificatesPageBase
{
    private PfxContent? _content;
    private KeyFilePassword? _pfxPassword;
    private KeyFilePerson? _account;
    private KeyFileOwnerResult? _owner;
    private string? _writtenPath;
    private string? _pfxProblemKey;
    private string? _passwordProblemKey;
    private string? _templateName;
    private KeyFileWriteOutcome? _result;
    private bool _busy;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesSigFromPfxPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.SigFromPfx, navigate)
    {
        ForcePasswordChange = services.Settings.Current.Pki.SigForceChangeAtFirstUse;
        BuildOptions();
        services.IssuanceSession.Changed += OnSessionChangedRows;
    }

    /// <summary>The chosen <c>.pfx</c>.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCommand))]
    public partial string? PfxPath { get; private set; }

    /// <summary>The password box of the <c>.pfx</c> (read once by <see cref="ReadCommand"/>).</summary>
    public IPasswordInput? PfxPasswordInput { get; set; }

    /// <summary>The first box of a typed new password.</summary>
    public IPasswordInput? NewPasswordInput { get; set; }

    /// <summary>The repeated box of a typed new password.</summary>
    public IPasswordInput? RepeatPasswordInput { get; set; }

    /// <summary>Why the <c>.pfx</c> was not opened; empty otherwise.</summary>
    [ObservableProperty]
    public partial string PfxProblem { get; private set; } = string.Empty;

    /// <summary>A <c>.pfx</c> was read: its certificate is shown and the <c>.sig</c> can be written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(WriteCommand))]
    public partial bool IsRead { get; private set; }

    [ObservableProperty]
    public partial string SubjectText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string TemplateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ValidityText { get; private set; } = string.Empty;

    /// <summary>"Certyfikat wygasł." / "Certyfikat jeszcze nie jest ważny."; empty while valid.</summary>
    [ObservableProperty]
    public partial string ValidityWarning { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SerialText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string IssuerText { get; private set; } = string.Empty;

    /// <summary>The account the certificate's address belongs to, or that none was found.</summary>
    [ObservableProperty]
    public partial string AccountText { get; private set; } = string.Empty;

    /// <summary>What the folder's files say about its owner.</summary>
    [ObservableProperty]
    public partial string OwnerText { get; private set; } = string.Empty;

    /// <summary>The folder has files without proof of its owner: a tick is needed.</summary>
    [ObservableProperty]
    public partial bool NeedsOwnerConfirmation { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(WriteCommand))]
    public partial bool IsOwnerConfirmed { get; set; }

    public IReadOnlyList<Option<SigPasswordChoice>> PasswordChoices { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTypedChoice), nameof(KeepsPfxPasswordHint))]
    public partial Option<SigPasswordChoice>? SelectedPasswordChoice { get; set; }

    /// <summary>The two boxes of a typed password are enabled.</summary>
    public bool IsTypedChoice => SelectedPasswordChoice?.Value == SigPasswordChoice.Typed;

    [ObservableProperty]
    public partial string PasswordProblem { get; private set; } = string.Empty;

    /// <summary>Write a new <c>.pfx</c> with the chosen password and encryption too.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeepsPfxPasswordHint), nameof(EncryptionWarning))]
    public partial bool WritePfx { get; set; }

    /// <summary>A new password without a new <c>.pfx</c>: the <c>.pfx</c> keeps its own.</summary>
    public string KeepsPfxPasswordHint =>
        !WritePfx && SelectedPasswordChoice is { Value: not SigPasswordChoice.KeepPfxPassword }
            ? Localizer[L.CertificatesIssue.SigPfxKeepsPassword]
            : string.Empty;

    public IReadOnlyList<Option<KeyFilePfxEncryption>> EncryptionOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EncryptionWarning))]
    public partial Option<KeyFilePfxEncryption>? SelectedEncryption { get; set; }

    public string EncryptionWarning =>
        WritePfx && SelectedEncryption?.Value == KeyFilePfxEncryption.TripleDesSha1 ? Localizer[L.CertificatesIssue.ThreeDesWarning] : string.Empty;

    /// <summary>The <c>.sig</c> asks for a new password at first use.</summary>
    [ObservableProperty]
    public partial bool ForcePasswordChange { get; set; }

    /// <summary>What was written; empty before a write.</summary>
    [ObservableProperty]
    public partial string ResultText { get; private set; } = string.Empty;

    /// <summary>The generated passwords of the written <c>.sig</c> files (the connection's, also after the window was reopened).</summary>
    public BulkObservableCollection<HeldPasswordViewModel> HeldPasswords { get; } = [];

    protected override PageStatus? PageLastingState => Services.Issuance.CanWriteKeyFiles
        ? null
        : PageStatus.Attention(Localizer[L.CertificatesIssue.SigNotAvailable], new PageStatusLog(L.CertificatesIssue.SigNotAvailable), canClose: false);

    protected override bool Apply(PkiPageRequest request)
    {
        if (request.Path is not { Length: > 0 } path || _busy || string.Equals(path, PfxPath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Reset();
        PfxPath = path;
        return true;
    }

    protected override Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        RefreshHeld();
        return Task.CompletedTask;
    }

    protected override Task RefreshSourcesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    protected override void OnClear()
    {
        Reset();
        RefreshHeld();
    }

    protected override void RefreshCommands()
    {
        ChoosePfxCommand.NotifyCanExecuteChanged();
        ReadCommand.NotifyCanExecuteChanged();
        WriteCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        BuildOptions();
        PfxProblem = _pfxProblemKey is null ? string.Empty : Localizer[_pfxProblemKey];
        PasswordProblem = _passwordProblemKey is null ? string.Empty : Localizer[_passwordProblemKey];
        if (_content is not null)
        {
            ShowCertificate();
            ShowAccount();
            ShowOwner();
        }

        ShowResult();
        OnPropertyChanged(nameof(EncryptionWarning));
        OnPropertyChanged(nameof(KeepsPfxPasswordHint));
        RefreshHeld();
    }

    protected override void Dispose(bool disposing)
    {
        Services.IssuanceSession.Changed -= OnSessionChangedRows;
        ForgetContent();
        base.Dispose(disposing);
    }

    /// <summary><i>Wybierz plik .pfx…</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ChoosePfxAsync()
    {
        var folder = Path.GetDirectoryName(PfxPath) is { Length: > 0 } current ? current : Services.Settings.Current.Pki.KeyFileRoot;
        var chosen = await Services.Dialogs.PickPfxAsync(Localizer[L.CertificatesIssue.SigPickTitle], folder).ConfigureAwait(true);
        if (chosen is not null && !IsDisposed)
        {
            Reset();
            PfxPath = chosen;
        }
    }

    /// <summary><i>Otwórz</i>: reads the <c>.pfx</c> with the typed password and checks the folder's owner.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (PfxPath is not { } path)
        {
            return;
        }

        var typed = PfxPasswordInput?.GetPassword() ?? string.Empty;
        ForgetContent();
        ResultText = string.Empty;
        _result = null;

        // The program opens only the passwords it writes itself (12–64 printable ASCII characters).
        if (KeyFilePassword.Check(typed) != KeyFilePasswordProblem.None)
        {
            ShowPfxProblem(L.CertificatesIssue.SigPasswordNotOpenable);
            return;
        }

        var password = KeyFilePassword.FromTyped(typed);
        ShowPfxProblem(null);
        var read = false;
        await ActAsync(L.CertificatesIssue.SigReading, OperationWrites.None, async operation =>
        {
            var content = await Services.Issuance.ReadPfxAsync(path, password, operation.Token).ConfigureAwait(true);
            if (IsDisposed || !string.Equals(PfxPath, path, StringComparison.Ordinal))
            {
                content.Dispose();
                return;
            }

            if (content is not { Status: PfxReadStatus.Ok, Key: not null, CertificateDer: not null, Certificate: not null })
            {
                ShowPfxProblem(L.CertificatesIssue.PfxStatusKey(content.Status));
                content.Dispose();
                operation.Complete(null);
                return;
            }

            _content = content;
            _pfxPassword = password;
            read = true;
            try
            {
                await DescribeAsync(content.Certificate, path, operation.Token).ConfigureAwait(true);
            }
            catch
            {
                // The owner of the folder is not known: nothing is written, and the key does not stay in memory.
                ForgetContent();
                throw;
            }

            PfxPasswordInput?.Clear();
            IsRead = true;
            operation.Complete(null);
        }).ConfigureAwait(true);
        if (!read)
        {
            password.Dispose();
        }
    }

    private bool CanRead() => CanWork() && !string.IsNullOrEmpty(PfxPath) && Services.Issuance.CanWriteKeyFiles;

    private bool CanWork() => HasSession && !_busy && !IsLoading;

    /// <summary><i>Utwórz .sig</i>: the files are written next to the <c>.pfx</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteAsync()
    {
        if (_content is not { } content || PfxPath is not { } path || _pfxPassword is null)
        {
            return;
        }

        ShowPasswordProblem(null);
        var choice = SelectedPasswordChoice?.Value ?? SigPasswordChoice.KeepPfxPassword;
        if (!TryMakePassword(choice, out var password))
        {
            return;
        }

        try
        {
            await ActAsync(L.CertificatesIssue.SigWriting, OperationWrites.Other, async operation =>
            {
                // Right before the write: the folder may have changed since the .pfx was read.
                if (!await CheckOwnerAsync(path, CancellationToken.None).ConfigureAwait(true))
                {
                    operation.CompleteError(
                        PageStatusText.Failure(Localizer[L.CertificatesIssue.SigWriting], OwnerText, null),
                        new PageStatusLog(L.CertificatesIssue.SigWriting));
                    return;
                }

                var request = new SigFromPfxRequest(path, password)
                {
                    NewPfx = WritePfx ? SelectedEncryption?.Value ?? KeyFilePfxEncryption.Aes256Sha256 : null,
                    SigForcePasswordChange = ForcePasswordChange,
                    RunTime = Services.Time.GetLocalNow(),
                };
                var outcome = await Services.Issuance.WriteSigFromPfxAsync(content, request, CancellationToken.None).ConfigureAwait(true);
                _result = outcome;
                ShowResult();
                if (outcome.Succeeded)
                {
                    ForgetContent();
                    ClearBoxes();
                    operation.CompleteDone(Localizer[L.CertificatesIssue.SigWritten], new PageStatusLog(L.CertificatesIssue.SigWritten));
                }
                else
                {
                    var reason = outcome.OwnerMismatch is not null
                        ? Localizer[L.CertificatesIssue.KeyFilesOwnerMismatch]
                        : Services.Errors.TranslateKeyFile(outcome.Error ?? KeyFileErrorKind.Io);
                    operation.CompleteError(
                        PageStatusText.Failure(Localizer[L.CertificatesIssue.SigWriting], reason, null),
                        new PageStatusLog(L.CertificatesIssue.SigWriting));
                }
            }).ConfigureAwait(true);
        }
        finally
        {
            // A generated password lives on in the session (its own copy); "keep" uses the .pfx's, which ForgetContent owns.
            if (!ReferenceEquals(password, _pfxPassword))
            {
                password.Dispose();
            }

            RefreshHeld();
        }
    }

    private bool CanWrite() => CanRead() && IsRead && _content is not null && _owner is { Verdict: not KeyFileOwnerVerdict.Mismatch }
        && (!NeedsOwnerConfirmation || IsOwnerConfirmed);

    /// <summary><i>Następny plik</i>: forgets what was read.</summary>
    [RelayCommand]
    private void NextPfx()
    {
        if (!_busy)
        {
            Reset();
        }
    }

    /// <summary><i>Otwórz folder</i>.</summary>
    [RelayCommand]
    private void ShowFolder() => CertificatePageActions.ShowInFolder(this, Services, _writtenPath);

    /// <summary><i>Wyczyść hasła</i>.</summary>
    [RelayCommand]
    private void ClearPasswords()
    {
        Services.IssuanceSession.ClearPasswords();
        RefreshHeld();
    }

    internal void TogglePassword(HeldPasswordViewModel row)
    {
        if (row.Held.Password.IsCleared)
        {
            return;
        }

        row.IsVisible = !row.IsVisible;
        if (row.IsVisible)
        {
            Services.IssuanceSession.MarkHandedOut(row.Held);
        }

        Describe(row);
    }

    internal void CopyPassword(HeldPasswordViewModel row)
    {
        if (row.Held.Password.IsCleared)
        {
            return;
        }

        if (ClipboardCopy.Secret(Services.Ui.Clipboard, Services.Ui.Notifications, row.Held.Password.Reveal(), Localizer[L.CertificatesIssue.PasswordCopied]))
        {
            Services.IssuanceSession.MarkHandedOut(row.Held);
        }
    }

    internal void OpenFolderOf(HeldPasswordViewModel row) => CertificatePageActions.ShowInFolder(this, Services, row.Held.SigPath);

    private async Task DescribeAsync(CertificateSummary certificate, string path, CancellationToken cancellationToken)
    {
        var snapshot = await Services.Pki.Snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(true);
        _templateName = certificate.TemplateOid is { } oid
            ? snapshot.Templates.FirstOrDefault(t => string.Equals(t.Oid, oid, StringComparison.Ordinal)) is { } template
                ? template.DisplayName ?? template.Cn
                : null
            : null;
        ShowCertificate();
        _account = await FindAccountAsync(certificate, cancellationToken).ConfigureAwait(true);
        ShowAccount();
        await CheckOwnerAsync(path, cancellationToken).ConfigureAwait(true);
    }

    private async Task<KeyFilePerson?> FindAccountAsync(CertificateSummary certificate, CancellationToken cancellationToken)
    {
        foreach (var address in certificate.SanUpn.Concat(certificate.SanEmail).Append(CertificateTexts.Email(certificate))
            .Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var lookup = await Services.Issuance.FindByAddressAsync(address, cancellationToken).ConfigureAwait(true);
            if (lookup.Status == PersonLookupStatus.Found)
            {
                return lookup.Matches[0];
            }
        }

        return null;
    }

    /// <summary>False when the folder belongs to another account, or has files without proof and no tick.</summary>
    private async Task<bool> CheckOwnerAsync(string path, CancellationToken cancellationToken)
    {
        var certificate = _content?.Certificate;
        if (certificate is null)
        {
            return false;
        }

        // Without an account in AD the folder is compared with the identities of the certificate itself.
        var person = _account ?? new KeyFilePerson(string.Empty, string.Empty)
        {
            ObjectSid = certificate.SidExtension ?? certificate.SanSid,
            UserPrincipalName = certificate.SanUpn.FirstOrDefault(),
            Mail = CertificateTexts.Email(certificate) is { Length: > 0 } mail ? mail : null,
        };
        _owner = await Services.Issuance.CheckPfxFolderAsync(path, person, cancellationToken).ConfigureAwait(true);
        NeedsOwnerConfirmation = _owner.Verdict == KeyFileOwnerVerdict.NoProof;
        ShowOwner();
        WriteCommand.NotifyCanExecuteChanged();
        return _owner.Verdict != KeyFileOwnerVerdict.Mismatch && (!NeedsOwnerConfirmation || IsOwnerConfirmed);
    }

    private void ShowCertificate()
    {
        if (_content?.Certificate is not { } certificate)
        {
            return;
        }

        SubjectText = CertificateTexts.Name(certificate.Subject);
        TemplateText = _templateName ?? certificate.TemplateName ?? certificate.TemplateOid ?? string.Empty;
        ValidityText = Localizer.Format(L.CertificatesIssue.Period, PkiDisplay.Day(Localizer, certificate.NotBefore), PkiDisplay.Day(Localizer, certificate.NotAfter));
        var now = Services.Time.GetUtcNow();
        ValidityWarning = certificate.NotAfter < now ? Localizer[L.CertificatesIssue.SigExpired]
            : certificate.NotBefore > now ? Localizer[L.CertificatesIssue.SigNotYetValid]
            : string.Empty;
        SerialText = certificate.SerialNumber;
        IssuerText = CertificateTexts.Name(certificate.Issuer);
    }

    private void ShowAccount() => AccountText = _account is { } account
        ? Localizer.Format(
            L.CertificatesIssue.AddressMatch,
            string.IsNullOrWhiteSpace(account.DisplayName) ? account.SamAccountName : account.DisplayName,
            account.RequesterName ?? account.SamAccountName)
        : Localizer[L.CertificatesIssue.SigAccountNotFound];

    private void ShowOwner() => OwnerText = _owner?.Verdict switch
    {
        KeyFileOwnerVerdict.Matches => Localizer[L.CertificatesIssue.SigOwnerMatches],
        KeyFileOwnerVerdict.EmptyFolder => Localizer[L.CertificatesIssue.SigOwnerEmpty],
        KeyFileOwnerVerdict.Mismatch => Localizer[L.CertificatesIssue.SigOwnerMismatch],
        KeyFileOwnerVerdict.NoProof => Localizer[L.CertificatesIssue.SigOwnerNoProof],
        _ => string.Empty,
    };

    private bool TryMakePassword(SigPasswordChoice choice, out KeyFilePassword password)
    {
        password = _pfxPassword!;
        switch (choice)
        {
            case SigPasswordChoice.Generate:
                password = KeyFilePassword.Generate(Math.Clamp(
                    Services.Settings.Current.Pki.KeyFilePassphraseLength, KeyFilePassword.MinimumLength, KeyFilePassword.MaximumLength));
                return true;
            case SigPasswordChoice.Typed:
                var first = NewPasswordInput?.GetPassword() ?? string.Empty;
                if (!string.Equals(first, RepeatPasswordInput?.GetPassword() ?? string.Empty, StringComparison.Ordinal))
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

                password = KeyFilePassword.FromTyped(first);
                return true;
            default:
                return true;
        }
    }

    private void ShowResult()
    {
        if (_result is not { Succeeded: true } result)
        {
            ResultText = string.Empty;
            _writtenPath = null;
            return;
        }

        var lines = new List<string>
        {
            Localizer.Format(L.CertificatesIssue.SigResultWritten, string.Join(", ", result.WrittenFiles.Select(Path.GetFileName))),
        };
        if (result.BackupFiles.Count > 0)
        {
            lines.Add(Localizer.Format(L.CertificatesIssue.SigResultBackups, string.Join(", ", result.BackupFiles.Select(Path.GetFileName))));
        }

        ResultText = string.Join(Environment.NewLine, lines);
        _writtenPath = result.WrittenFiles.Count > 0 ? result.WrittenFiles[0] : null;
    }

    private void ShowPfxProblem(string? key)
    {
        _pfxProblemKey = key;
        PfxProblem = key is null ? string.Empty : Localizer[key];
    }

    private void ShowPasswordProblem(string? key)
    {
        _passwordProblemKey = key;
        PasswordProblem = key is null ? string.Empty : Localizer[key];
    }

    private void BuildOptions()
    {
        var choice = SelectedPasswordChoice?.Value ?? SigPasswordChoice.KeepPfxPassword;
        var encryption = SelectedEncryption?.Value ?? KeyFilePfxEncryption.Aes256Sha256;
        PasswordChoices = [.. Enum.GetValues<SigPasswordChoice>().Select(c => new Option<SigPasswordChoice>(c, Localizer[L.CertificatesIssue.SigPasswordChoiceKey(c)]))];
        EncryptionOptions =
        [
            new(KeyFilePfxEncryption.Aes256Sha256, Localizer[L.CertificatesIssue.EncryptionAes]),
            new(KeyFilePfxEncryption.TripleDesSha1, Localizer[L.CertificatesIssue.EncryptionTripleDes]),
        ];
        OnPropertyChanged(nameof(PasswordChoices));
        OnPropertyChanged(nameof(EncryptionOptions));
        SelectedPasswordChoice = PasswordChoices.First(o => o.Value == choice);
        SelectedEncryption = EncryptionOptions.First(o => o.Value == encryption);
    }

    private void ForgetContent()
    {
        _content?.Dispose();
        _content = null;
        _pfxPassword?.Dispose();
        _pfxPassword = null;
        IsRead = false;
    }

    private void ClearBoxes()
    {
        PfxPasswordInput?.Clear();
        NewPasswordInput?.Clear();
        RepeatPasswordInput?.Clear();
    }

    private void Reset()
    {
        ForgetContent();
        ClearBoxes();
        PfxPath = null;
        _account = null;
        _owner = null;
        _templateName = null;
        _result = null;
        _writtenPath = null;
        NeedsOwnerConfirmation = false;
        IsOwnerConfirmed = false;
        SubjectText = TemplateText = ValidityText = ValidityWarning = SerialText = IssuerText = AccountText = OwnerText = ResultText = string.Empty;
        ShowPfxProblem(null);
        ShowPasswordProblem(null);
    }

    private void OnSessionChangedRows(object? sender, EventArgs e)
    {
        if (!IsDisposed)
        {
            RefreshHeld();
        }
    }

    private void RefreshHeld()
    {
        var held = Services.IssuanceSession.HeldPasswords;
        var rows = held.Select(h => HeldPasswords.FirstOrDefault(r => ReferenceEquals(r.Held, h)) ?? new HeldPasswordViewModel(this, h)).ToList();
        foreach (var row in rows)
        {
            Describe(row);
        }

        if (!rows.SequenceEqual(HeldPasswords))
        {
            HeldPasswords.ReplaceAll(rows);
        }
    }

    private void Describe(HeldPasswordViewModel row)
    {
        var password = row.Held.Password;
        row.CanUse = !password.IsCleared;
        if (password.IsCleared)
        {
            row.IsVisible = false;
        }

        row.FileName = Path.GetFileName(row.Held.SigPath);
        row.PasswordText = password.IsCleared ? Localizer[L.CertificatesIssue.PasswordCleared] : row.IsVisible ? password.Reveal() : KeyFilePassword.Mask;
        row.RefreshCommands();
    }

    /// <summary>Runs one operation of the page at a time; a failure is said on the line.</summary>
    private async Task ActAsync(string titleKey, OperationWrites writes, Func<OperationScope, Task> work)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        RefreshCommands();
        var title = Localizer[titleKey];
        try
        {
            using var operation = Status.Begin(title, new PageStatusLog(titleKey), canCancel: writes == OperationWrites.None, writes: writes);
            try
            {
                await work(operation).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                var code = ResultCode.Of(ex);
                operation.CompleteError(PageStatusText.Failure(title, Services.Errors.Translate(ex), null, code), new PageStatusLog(titleKey).WithCode(code));
            }
        }
        finally
        {
            _busy = false;
            if (!IsDisposed)
            {
                RefreshCommands();
            }
        }
    }
}
