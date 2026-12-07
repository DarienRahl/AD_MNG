using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki;

/// <summary>
/// The <i>Certyfikaty</i> section of the settings window (P1 decision 2, docs/dev/p-certificate-services.md 2.5; the K1
/// <c>ComputerSettingsViewModel</c> pattern): <i>Próg ostrzeżenia o wygasaniu certyfikatów</i> of end-entity certificates
/// (default 30 days) and the separate threshold of CA certificates (default 180 days), both 1–3650. Only the two numbers are
/// stored (settings, never directory data); the PKI documents re-evaluate their health rows when they change.
/// </summary>
public sealed partial class PkiSettingsViewModel : ObservableObject
{
    private readonly DialogServices _services;

    /// <param name="services">The window's services.</param>
    /// <param name="source">The settings the section shows (the settings window's draft); null: the stored settings.</param>
    public PkiSettingsViewModel(DialogServices services, AppSettings? source = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Load(source ?? services.Settings.Current);
    }

    /// <summary>Sets the fields from <paramref name="source"/> in place (a reset or an import of the settings window).</summary>
    public void Load(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var current = source.Pki;
        ShowInTree = current.ShowInTree;
        CertificateExpiryWarningDays = current.CertificateExpiryWarningDays;
        CaCertificateExpiryWarningDays = current.CaCertificateExpiryWarningDays;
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

    /// <summary>What the thresholds mean (the CRL rule included).</summary>
    public string Hint => _services.Localizer[L.Pki.SettingsHint];

    /// <summary>Localized range error of the section, or null.</summary>
    public string? Error => Invalid?.Message;

    /// <summary>
    /// The first value of the section that is not valid - the card of the settings window that shows it (its catalog id, D11:
    /// <em>Show</em> opens it) and the localized message - or null.
    /// </summary>
    internal (string CardId, string Message)? Invalid =>
        Range(L.Pki.SettingsCertificateDays, CertificateExpiryWarningDays) is { } certificate ? ("pki.certificateExpiry", certificate)
        : Range(L.Pki.SettingsCaDays, CaCertificateExpiryWarningDays) is { } ca ? ("pki.caCertificateExpiry", ca)
        : null;

    /// <summary>Writes the section into <paramref name="settings"/> (the settings window's Save).</summary>
    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Pki.ShowInTree = ShowInTree;
        settings.Pki.CertificateExpiryWarningDays = CertificateExpiryWarningDays;
        settings.Pki.CaCertificateExpiryWarningDays = CaCertificateExpiryWarningDays;
        settings.Pki.Normalize();
    }

    /// <summary>The two numbers only (settings, not directory data).</summary>
    public override string ToString() => $"{nameof(PkiSettingsViewModel)}({CertificateExpiryWarningDays} d, CA {CaCertificateExpiryWarningDays} d)";

    private string? Range(string labelKey, int value) =>
        value is < PkiSettings.MinWarningDays or > PkiSettings.MaxWarningDays
            ? _services.Localizer.Format(L.Settings.OutOfRange, _services.Localizer[labelKey], PkiSettings.MinWarningDays, PkiSettings.MaxWarningDays)
            : null;
}
