using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The kind <i>Nowy klucz dla serwera</i>: the names, the subject, the password and the <c>.pfx</c> file.</summary>
public sealed partial class CertificatesRequestPageViewModel
{
    private static readonly char[] NameSeparators = [' ', ',', ';', '\t', '\r', '\n'];

    private string? _passwordProblemKey;

    /// <summary>The DNS names and IP addresses of the certificate.</summary>
    public BulkObservableCollection<ServerNameRowViewModel> Names { get; } = [];

    /// <summary>The box names are typed or pasted into (several at once).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddNameCommand))]
    public partial string NameInput { get; set; } = string.Empty;

    /// <summary>Why the list of names cannot be used (too many), else empty; each row says its own.</summary>
    [ObservableProperty]
    public partial string NamesProblem { get; private set; } = string.Empty;

    /// <summary>The CN, empty for the default (<see cref="CommonNameDefault"/>).</summary>
    [ObservableProperty]
    public partial string CommonName { get; set; } = string.Empty;

    /// <summary>"Domyślnie: www.contoso.test", empty without a name.</summary>
    [ObservableProperty]
    public partial string CommonNameDefault { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Organization { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OrganizationalUnit { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Locality { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string State { get; set; } = string.Empty;

    /// <summary>The two-letter country code.</summary>
    [ObservableProperty]
    public partial string Country { get; set; } = string.Empty;

    /// <summary>Why the subject cannot be built, one line per field; empty otherwise.</summary>
    [ObservableProperty]
    public partial string SubjectProblem { get; private set; } = string.Empty;

    /// <summary>The first password box of the view (read only when the preview is made).</summary>
    public IPasswordInput? PasswordInput { get; set; }

    /// <summary>The repeated password box.</summary>
    public IPasswordInput? RepeatPasswordInput { get; set; }

    /// <summary>Why the typed password is refused; empty otherwise.</summary>
    [ObservableProperty]
    public partial string PasswordProblem { get; private set; } = string.Empty;

    /// <summary>Where the <c>.pfx</c> goes (the operator chooses it).</summary>
    [ObservableProperty]
    public partial string PfxPath { get; set; } = string.Empty;

    public IReadOnlyList<Option<KeyFilePfxEncryption>> EncryptionOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EncryptionWarning))]
    public partial Option<KeyFilePfxEncryption>? SelectedEncryption { get; set; }

    public string EncryptionWarning =>
        SelectedEncryption?.Value == KeyFilePfxEncryption.TripleDesSha1 ? Localizer[L.CertificatesIssue.ThreeDesWarning] : string.Empty;

    /// <summary><i>Dodaj</i>: the typed names as rows.</summary>
    [RelayCommand(CanExecute = nameof(CanAddName))]
    private void AddName()
    {
        var typed = NameInput.Split(NameSeparators, StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in typed)
        {
            Names.Add(new ServerNameRowViewModel(Localizer, name, OnNamesChanged));
        }

        NameInput = string.Empty;
        OnNamesChanged();
    }

    private bool CanAddName() => !string.IsNullOrWhiteSpace(NameInput);

    [RelayCommand]
    private void RemoveName(ServerNameRowViewModel? row)
    {
        if (row is not null && Names.Remove(row))
        {
            OnNamesChanged();
        }
    }

    /// <summary><i>Przeglądaj…</i> of the <c>.pfx</c>.</summary>
    [RelayCommand]
    private async Task BrowsePfxAsync()
    {
        var path = await Services.Ui.Files
            .SaveFileAsync(
                Localizer[L.CertificatesRequest.PfxTitle],
                CertificateFileSaver.DefaultFileName(Subject().EffectiveCommonName(ValidNames()), KeyFileNames.PfxExtension),
                [new FileFilter(Localizer[L.CertificatesRequest.PfxFilter], "*" + KeyFileNames.PfxExtension)])
            .ConfigureAwait(true);
        if (path is not null && !IsDisposed)
        {
            PfxPath = path;
        }
    }

    partial void OnCommonNameChanged(string value) => UpdateServerTexts();

    partial void OnOrganizationChanged(string value) => UpdateServerTexts();

    partial void OnOrganizationalUnitChanged(string value) => UpdateServerTexts();

    partial void OnLocalityChanged(string value) => UpdateServerTexts();

    partial void OnStateChanged(string value) => UpdateServerTexts();

    partial void OnCountryChanged(string value) => UpdateServerTexts();

    partial void OnPfxPathChanged(string value) => RefreshActions();

    private void OnNamesChanged() => UpdateServerTexts();

    /// <summary>The names as they are sent: the rows that are not refused.</summary>
    private List<ServerName> ValidNames() => [.. Names.Select(r => r.Name).OfType<ServerName>()];

    private bool HasWildcardName() =>
        CommonName.Contains('*', StringComparison.Ordinal) || Names.Any(r => r.Text.Contains('*', StringComparison.Ordinal));

    private ServerSubject Subject() => new()
    {
        CommonName = CommonName,
        Organization = Organization,
        OrganizationalUnit = OrganizationalUnit,
        Locality = Locality,
        State = State,
        Country = Country,
    };

    /// <summary>Duplicates marked, the default CN, the subject's problems and what the template says about the names.</summary>
    private void UpdateServerTexts()
    {
        var seen = new HashSet<(ServerNameKind, string)>();
        foreach (var row in Names)
        {
            var name = ServerNames.Check(row.Kind, row.Text).Name;
            row.SetDuplicate(name is not null && !seen.Add((name.Kind, name.Value.ToLowerInvariant())));
        }

        NamesProblem = Names.Count > ServerNames.MaximumCount
            ? Localizer[L.CertificatesRequest.NameProblemKey(ServerNameProblem.TooMany)]
            : string.Empty;
        var names = ValidNames();
        var subject = Subject();
        var standard = (subject with { CommonName = null }).EffectiveCommonName(names);
        CommonNameDefault = standard is null ? string.Empty : Localizer.Format(L.CertificatesRequest.CommonNameDefault, standard);
        SubjectProblem = string.Join(
            Environment.NewLine,
            subject.Check(names).Select(p => Localizer.Format(L.CertificatesRequest.SubjectProblemKey(p.Kind), Localizer[L.CertificatesRequest.FieldKey(p.Field)])));
        if (IsServerKey)
        {
            UpdateSelectedTemplate();
        }

        RefreshActions();
    }

    private void BuildEncryptionOptions()
    {
        var chosen = SelectedEncryption?.Value ?? KeyFilePfxEncryption.Aes256Sha256;
        EncryptionOptions =
        [
            new(KeyFilePfxEncryption.Aes256Sha256, Localizer[L.CertificatesIssue.EncryptionAes]),
            new(KeyFilePfxEncryption.TripleDesSha1, Localizer[L.CertificatesIssue.EncryptionTripleDes]),
        ];
        OnPropertyChanged(nameof(EncryptionOptions));
        SelectedEncryption = EncryptionOptions.First(o => o.Value == chosen);
        OnPropertyChanged(nameof(SelectedEncryption));
        ShowPasswordProblem(_passwordProblemKey);
    }

    /// <summary>The password of the two boxes; false (and the problem shown) when they differ or it is refused.</summary>
    private bool TryReadPassword(out string password)
    {
        password = string.Empty;
        ShowPasswordProblem(null);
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

        password = first;
        return true;
    }

    private void ShowPasswordProblem(string? key)
    {
        _passwordProblemKey = key;
        PasswordProblem = key is null ? string.Empty : Localizer[key];
    }

    private void ClearPasswordBoxes()
    {
        PasswordInput?.Clear();
        RepeatPasswordInput?.Clear();
        ShowPasswordProblem(null);
    }
}
