using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One row of <i>W katalogu</i> (docs/dev/p-certificate-services.md 3.6): one certificate of an account – the account, subject,
/// template, issuer, serial, validity, purpose, thumbprint, the state through the CRL index and the account's state. The texts are
/// built from <see cref="Row"/> when shown (rule 1: in memory only). <see cref="ToString"/> prints the state only.
/// </summary>
public sealed class DirectoryCertificateRowViewModel : ObservableObject, ICertificateListRow
{
    private readonly ILocalizer _localizer;

    internal DirectoryCertificateRowViewModel(DirectoryCertificateRow row, ILocalizer localizer)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    }

    /// <summary>The row as the reader gave it.</summary>
    public DirectoryCertificateRow Row { get; }

    public CertificateState State => Row.State;

    public int? DaysLeft => Row.DaysLeft;

    /// <summary>A problem: anything but <i>ważny</i>, or a certificate that still counts on a disabled account.</summary>
    public bool IsProblem => Row.State != CertificateState.Valid || Row.AccountDisabled;

    /// <summary>The account's DN.</summary>
    public string AccountDn => Row.AccountDn;

    /// <summary>The account's name (display name, else cn, else the DN's first value).</summary>
    public string Account => Row.AccountName ?? PkiDisplay.LeafName(Row.AccountDn);

    public string SamAccountName => Row.SamAccountName ?? string.Empty;

    public bool AccountDisabled => Row.AccountDisabled;

    /// <summary><i>Konto wyłączone</i>, else empty.</summary>
    public string AccountStateText => Row.AccountDisabled ? _localizer[L.CertificatesInventory.AccountDisabled] : string.Empty;

    /// <summary>The subject's common name (<i>Nieczytelny</i> for a value that does not parse).</summary>
    public string Subject => Row.Certificate is { } certificate ? CertificateTexts.Name(certificate.Subject) : _localizer[L.CertificatesInventory.Unreadable];

    public string Template => Row.TemplateName ?? Row.Certificate?.TemplateName ?? string.Empty;

    public string Issuer => CertificateTexts.Name(Row.Certificate?.Issuer);

    public string SerialNumber => Row.Certificate?.SerialNumber ?? string.Empty;

    public string Thumbprint => Row.Certificate?.Thumbprint ?? string.Empty;

    public DateTimeOffset? NotBefore => Row.Certificate?.NotBefore;

    public DateTimeOffset? NotAfter => Row.Certificate?.NotAfter;

    public string ValidFromText => Row.Certificate is { } certificate ? PkiDisplay.Day(_localizer, certificate.NotBefore) : string.Empty;

    public string ValidToText => Row.Certificate is { } certificate ? PkiDisplay.Day(_localizer, certificate.NotAfter) : string.Empty;

    /// <summary>"pozostało dni: 12" / "dni od wygaśnięcia: 3".</summary>
    public string DaysText => CertificateTexts.Days(_localizer, Row.DaysLeft);

    public string Purpose => CertificateTexts.Purpose(_localizer, Row.Certificate);

    public string StateText => CertificateTexts.State(_localizer, Row.State);

    /// <summary>The CRL index's answer (<i>Odwołany …</i>, <i>Nie wiadomo, czy odwołany (…)</i>).</summary>
    public string RevocationText => CertificateTexts.Revocation(_localizer, Row.Revocation);

    /// <summary>The attribute (<c>userCertificate</c>, with "również w userSMIMECertificate" for one in both).</summary>
    public string SourceText => Row.Source == DirectoryCertificateSource.UserSmimeCertificate
        ? "userSMIMECertificate"
        : Row.AlsoInUserSmimeCertificate ? "userCertificate, " + _localizer[L.CertificatesInventory.AlsoInSmime] : "userCertificate";

    public bool Matches(string filter) =>
        CertificateTexts.Matches(filter, Account, SamAccountName, Subject, Row.Certificate?.Subject, Template, Issuer, SerialNumber, Thumbprint,
            CertificateTexts.Email(Row.Certificate));

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The state only.</summary>
    public override string ToString() => $"{nameof(DirectoryCertificateRowViewModel)}({Row.State})";
}
