using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki;

/// <summary>
/// The <i>Certyfikaty</i> section of the settings window (P1 decision 2, docs/dev/p-certificate-services.md 2.5; the K1
/// <c>ComputerSettingsViewModel</c> pattern): <i>Próg ostrzeżenia o wygasaniu certyfikatów</i> of end-entity certificates
/// (default 30 days) and the separate threshold of CA certificates (default 180 days), both 1–3650. Only the two numbers are
/// stored (settings, never directory data); the PKI documents re-evaluate their health rows when they change. P2a (3.4): the root
/// folder of the key files (typed or pasted; the issuance wizard asks for it at the first run), the template of the last run, the
/// remembered agent certificate (shown by its thumbprint, <see cref="ForgetAgentCommand"/> forgets it), the length of generated
/// key-file passwords (12–64, default 12) and the default of <i>Wymuś zmianę hasła przy pierwszym użyciu</i> (off; the card
/// is shown only while <see cref="OffersSig"/>). The view binds
/// <see cref="KeyFileRoot"/>, <see cref="SigningTemplate"/>, <see cref="AgentText"/>, <see cref="KeyFilePasswordLength"/>,
/// <see cref="SigForcePasswordChange"/>, <see cref="ForgetAgentCommand"/> and <see cref="CertificatesHint"/>.
/// </summary>
public sealed partial class PkiSettingsViewModel : ObservableObject
{
    /// <summary>The settings card of the password length (its catalog id).</summary>
    private const string PasswordLengthCard = "pki.keyFilePasswordLength";

    private readonly DialogServices _services;
    private readonly CertificateFeatures _features;

    /// <param name="services">The window's services.</param>
    /// <param name="source">The settings the section shows (the settings window's draft); null: the stored settings.</param>
    /// <param name="features">What the program offers (the code's switch); null: <see cref="CertificateFeatures.Default"/>.</param>
    public PkiSettingsViewModel(DialogServices services, AppSettings? source = null, CertificateFeatures? features = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _features = features ?? CertificateFeatures.Default;
        Load(source ?? services.Settings.Current);
    }

    /// <summary>
    /// The section offers the setting of the <c>.sig</c> flag (<see cref="CertificateFeatures.SigFiles"/>): the view shows the
    /// card <c>pki.sigForcePasswordChange</c> only then. The stored value is kept either way.
    /// </summary>
    public bool OffersSig => _features.SigFiles;

    /// <summary>Sets the fields from <paramref name="source"/> in place (a reset or an import of the settings window).</summary>
    public void Load(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var current = source.Pki;
        ShowInTree = current.ShowInTree;
        CertificateExpiryWarningDays = current.CertificateExpiryWarningDays;
        CaCertificateExpiryWarningDays = current.CaCertificateExpiryWarningDays;
        KeyFileRoot = current.KeyFileRoot ?? string.Empty;
        SigningTemplate = current.SigningTemplate ?? string.Empty;
        EnrollmentAgentThumbprint = current.EnrollmentAgentThumbprint;
        KeyFilePasswordLength = current.KeyFilePassphraseLength;
        SigForcePasswordChange = current.SigForceChangeAtFirstUse;
    }

    /// <summary>
    /// <em>Public Key Services in the tree</em> (N12): the same value as the View menu's toggle, which stays the quick way
    /// (design note docs/dev/v5-settings.md D12).
    /// </summary>
    [ObservableProperty]
    public partial bool ShowInTree { get; set; }

    /// <summary>End-entity certificates (DC LDAPS, key recovery agents, published certificates), in days.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int CertificateExpiryWarningDays { get; set; }

    /// <summary>CA certificates (renewing a CA has to be planned), in days.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int CaCertificateExpiryWarningDays { get; set; }

    /// <summary>The root folder of the key files (3.3): a path the operator chose, empty until the first run asks.</summary>
    [ObservableProperty]
    public partial string KeyFileRoot { get; set; } = string.Empty;

    /// <summary>The <c>cn</c> of the template the last run used (empty: none yet).</summary>
    [ObservableProperty]
    public partial string SigningTemplate { get; set; } = string.Empty;

    /// <summary>The thumbprint of the remembered agent certificate, null when none is remembered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AgentText))]
    [NotifyCanExecuteChangedFor(nameof(ForgetAgentCommand))]
    public partial string? EnrollmentAgentThumbprint { get; private set; }

    /// <summary>The length of generated key-file passwords (12–64).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int KeyFilePasswordLength { get; set; }

    /// <summary>The default of the per-run switch <i>Wymuś zmianę hasła przy pierwszym użyciu</i> (the <c>.sig</c> flag <c>00</c>).</summary>
    [ObservableProperty]
    public partial bool SigForcePasswordChange { get; set; }

    /// <summary>The remembered agent certificate as the card shows it (its thumbprint), or that it is chosen automatically.</summary>
    public string AgentText => EnrollmentAgentThumbprint is { Length: > 0 } thumbprint
        ? _services.Localizer.Format(L.CertificatesWindow.SettingsAgentThumbprint, thumbprint)
        : _services.Localizer[L.CertificatesWindow.SettingsAgentNone];

    /// <summary>What the thresholds mean (the CRL rule included).</summary>
    public string Hint => _services.Localizer[L.Pki.SettingsHint];

    /// <summary>What the settings of the issuance mean (the folder, the template, the agent certificate, the passwords).</summary>
    public string CertificatesHint => _services.Localizer[L.CertificatesWindow.SettingsHint];

    /// <summary>Localized range error of the section, or null.</summary>
    public string? Error => Invalid?.Message;

    /// <summary>
    /// The first value of the section that is not valid - the card of the settings window that shows it (its catalog id, D11:
    /// <em>Show</em> opens it) and the localized message - or null.
    /// </summary>
    internal (string CardId, string Message)? Invalid =>
        Range(L.Pki.SettingsCertificateDays, CertificateExpiryWarningDays) is { } certificate ? ("pki.certificateExpiry", certificate)
        : Range(L.Pki.SettingsCaDays, CaCertificateExpiryWarningDays) is { } ca ? ("pki.caCertificateExpiry", ca)
        : LengthRange() is { } length ? (PasswordLengthCard, length)
        : null;

    /// <summary>Writes the section into <paramref name="settings"/> (the settings window's Save).</summary>
    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Pki.ShowInTree = ShowInTree;
        settings.Pki.CertificateExpiryWarningDays = CertificateExpiryWarningDays;
        settings.Pki.CaCertificateExpiryWarningDays = CaCertificateExpiryWarningDays;
        settings.Pki.KeyFileRoot = KeyFileRoot;
        settings.Pki.SigningTemplate = SigningTemplate;
        settings.Pki.EnrollmentAgentThumbprint = EnrollmentAgentThumbprint;
        settings.Pki.KeyFilePassphraseLength = KeyFilePasswordLength;
        settings.Pki.SigForceChangeAtFirstUse = SigForcePasswordChange;
        settings.Pki.Normalize();
    }

    /// <summary>The two thresholds only (never the folder, the template or the thumbprint).</summary>
    public override string ToString() => $"{nameof(PkiSettingsViewModel)}({CertificateExpiryWarningDays} d, CA {CaCertificateExpiryWarningDays} d)";

    /// <summary><i>Zapomnij</i>: the next run chooses the agent certificate again (automatically when it can).</summary>
    [RelayCommand(CanExecute = nameof(HasAgent))]
    private void ForgetAgent() => EnrollmentAgentThumbprint = null;

    private bool HasAgent() => EnrollmentAgentThumbprint is not null;

    private string? LengthRange() =>
        KeyFilePasswordLength is < KeyFilePassword.MinimumLength or > KeyFilePassword.MaximumLength
            ? _services.Localizer.Format(L.Settings.OutOfRange, _services.Localizer[Settings.Catalog.SettingsCatalog.Card(PasswordLengthCard).TitleKey], KeyFilePassword.MinimumLength,
                KeyFilePassword.MaximumLength)
            : null;

    private string? Range(string labelKey, int value) =>
        value is < PkiSettings.MinWarningDays or > PkiSettings.MaxWarningDays
            ? _services.Localizer.Format(L.Settings.OutOfRange, _services.Localizer[labelKey], PkiSettings.MinWarningDays, PkiSettings.MaxWarningDays)
            : null;
}
