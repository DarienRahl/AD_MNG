using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One row of <i>W folderze</i> (docs/dev/p-certificate-services.md 3.6): a person's <c>.sig</c> (with its <c>.pfx</c>), an older
/// copy, a <c>.bak</c> copy or a <c>.pfx</c> without <c>.sig</c> – the person folder, the file, the certificate's state and e-mail,
/// the owner check against AD and the folder's <c>.bak</c> copies. While the program offers no <c>.sig</c> files
/// (<see cref="CertificateFeatures.SigFiles"/>) a lone <c>.pfx</c> is the normal state of a folder: its kind says that the file is
/// not opened and it is no problem by itself. The texts are built from <see cref="Row"/> when shown (rule 1).
/// <see cref="ToString"/> prints the kind, state and owner state only.
/// </summary>
public sealed class FolderKeyFileRowViewModel : ObservableObject, ICertificateListRow
{
    private readonly ILocalizer _localizer;
    private readonly bool _offersSig;

    internal FolderKeyFileRowViewModel(FolderKeyFileRow row, ILocalizer localizer, bool offersSig)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _offersSig = offersSig;
    }

    /// <summary>The row as the scan gave it.</summary>
    public FolderKeyFileRow Row { get; }

    public CertificateState State => Row.State;

    public int? DaysLeft => Row.DaysLeft;

    /// <summary>
    /// A problem: anything but <i>ważny</i>, a folder of another person, a disabled account or no account. Without <c>.sig</c>
    /// files a lone <c>.pfx</c> (never opened, so <i>nieznany</i>) is a problem only for its owner; so is a <c>.sig</c> older
    /// than its <c>.pfx</c> (<see cref="FolderKeyFileRow.NewerPfxPath"/>), whose certificate the newer file replaced.
    /// </summary>
    public bool IsProblem => (Row.State != CertificateState.Valid && Row.NewerPfxPath is null && (_offersSig || Row.Kind != KeyFileRowKind.PfxWithoutSig))
        || Row.Owner is KeyFolderOwnerState.OtherPerson or KeyFolderOwnerState.AccountDisabled or KeyFolderOwnerState.NoAccount;

    /// <summary>The person folder's name (a <c>sAMAccountName</c> by the scripts' rule).</summary>
    public string Person => Row.FolderName;

    /// <summary>The account's DN when the folder's name resolved to one.</summary>
    public string? AccountDn => Row.AccountDn;

    /// <summary>The account's name (the DN's first value), else the certificate's subject.</summary>
    public string PersonName => Row.AccountDn is { } dn ? PkiDisplay.LeafName(dn) : CertificateTexts.Name(Row.Certificate?.Subject);

    /// <summary>The file the row is about (the <c>.sig</c>, else the <c>.pfx</c>), its name only.</summary>
    public string FileName => System.IO.Path.GetFileName(Row.SigPath ?? Row.PfxPath ?? string.Empty);

    /// <summary>The file <i>Otwórz folder</i> selects (else the person folder).</summary>
    public string? Path => Row.SigPath ?? Row.PfxPath ?? Row.FolderPath;

    /// <summary>The <c>.pfx</c> without <c>.sig</c> of <i>Utwórz .sig…</i>.</summary>
    public bool IsPfxWithoutSig => Row.Kind == KeyFileRowKind.PfxWithoutSig && Row.PfxPath is not null;

    /// <summary>What the row is; without <c>.sig</c> files a lone <c>.pfx</c> says nothing of them.</summary>
    public string KindText => _localizer[!_offersSig && Row.Kind == KeyFileRowKind.PfxWithoutSig
        ? L.CertificatesInventory.KindPfxNotOpened
        : L.CertificatesInventory.KindKey(Row.Kind)];

    public string StateText => CertificateTexts.State(_localizer, Row.State);

    /// <summary>What is wrong with the <c>.sig</c> itself (<i>Nieczytelny plik .sig</i>, <i>Nieznany nagłówek</i>), else empty.</summary>
    public string SigText => Row.Sig?.Status switch
    {
        SigReadStatus.Unreadable => _localizer[L.CertificatesInventory.SigUnreadable],
        SigReadStatus.UnknownHeader => _localizer[L.CertificatesInventory.SigUnknownHeader],
        _ => string.Empty,
    };

    public KeyFolderOwnerState Owner => Row.Owner;

    public string OwnerText => _localizer[L.CertificatesInventory.OwnerKey(Row.Owner)];

    /// <summary>The certificate's e-mail (subject <c>E=</c>, else the SAN).</summary>
    public string Email => CertificateTexts.Email(Row.Certificate);

    public string Subject => CertificateTexts.Name(Row.Certificate?.Subject);

    public string SerialNumber => Row.Certificate?.SerialNumber ?? string.Empty;

    public DateTimeOffset? NotAfter => Row.Certificate?.NotAfter;

    public string ValidToText => Row.Certificate is { } certificate ? PkiDisplay.Day(_localizer, certificate.NotAfter) : string.Empty;

    public string DaysText => CertificateTexts.Days(_localizer, Row.DaysLeft);

    public string RevocationText => CertificateTexts.Revocation(_localizer, Row.Revocation);

    /// <summary>"2 (najstarsza z 12.03.2026)" when the folder has <c>.bak</c> copies, else empty.</summary>
    public string BackupsText => Row.BackupCount > 0
        ? _localizer.Format(L.CertificatesInventory.FolderBackups, Row.BackupCount, PkiDisplay.Day(_localizer, Row.OldestBackup))
        : string.Empty;

    public bool Matches(string filter) => CertificateTexts.Matches(filter, Person, PersonName, FileName, Email, Subject);

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The kind, the state and the owner state only.</summary>
    public override string ToString() => $"{nameof(FolderKeyFileRowViewModel)}({Row.Kind}, {Row.State}, {Row.Owner})";
}
