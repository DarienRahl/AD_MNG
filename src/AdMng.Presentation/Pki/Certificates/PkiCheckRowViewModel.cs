using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One row of <i>Kontrole</i> (docs/dev/p-certificate-services.md 3.6): the check, its severity, what it names (account, file, CA,
/// request, serial, template, finding, the days) and its page; the actions it offers (<see cref="CanRevoke"/>,
/// <see cref="CanCreateSig"/>, <see cref="CanReissue"/>, <see cref="CanOpenFolder"/>, <see cref="CanOpenAccount"/>). The texts are
/// built when shown (rule 1). <see cref="ToString"/> prints the kind, severity and count only.
/// </summary>
public sealed class PkiCheckRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal PkiCheckRowViewModel(PkiCheckRow row, ILocalizer localizer)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    }

    /// <summary>The row as the rules gave it.</summary>
    public PkiCheckRow Row { get; }

    public PkiCheckKind Kind => Row.Kind;

    public IssueSeverity Severity => Row.Severity;

    public string SeverityText => _localizer[DisplayNames.IssueSeverityKey(Row.Severity)];

    /// <summary>The check's title.</summary>
    public string Title => _localizer[L.CertificatesInventory.CheckKey(Row.Kind)];

    /// <summary>What the row names, joined by " · " (the account, the file, the CA, the request, the serial, the template, the days).</summary>
    public string Details => string.Join(" · ", DetailParts().Where(p => p.Length > 0));

    /// <summary>The page the row navigates to.</summary>
    public PkiPageKind TargetPage => PageOf(Row.Target);

    /// <summary>The page's name.</summary>
    public string TargetText => _localizer[L.CertificatesWindow.PageKey(TargetPage)];

    /// <summary><i>Odwołaj…</i>: a valid certificate the CA can revoke (a disabled account, a requester without an account, a superseded signing certificate).</summary>
    public bool CanRevoke => Row.Kind is PkiCheckKind.ValidOnDisabledAccount or PkiCheckKind.RequesterWithoutAccount or PkiCheckKind.SeveralValidSigningCertificates
        && Row.Ca is not null && (Row.RequestId is not null || Row.SerialNumber is not null);

    /// <summary><i>Utwórz .sig…</i>: a <c>.pfx</c> without <c>.sig</c>.</summary>
    public bool CanCreateSig => Row.Kind == PkiCheckKind.PfxWithoutSig && Row.Path is not null;

    /// <summary><i>Wystaw ponownie…</i>: an expiring certificate of a known account.</summary>
    public bool CanReissue => Row.Kind is PkiCheckKind.ExpiringInDirectory or PkiCheckKind.ExpiringInFolder or PkiCheckKind.ExpiringInCaDatabase
        && Row.AccountDn is not null;

    /// <summary><i>Otwórz folder</i>: a row about a file or folder of the key files.</summary>
    public bool CanOpenFolder => Row.Path is not null && Row.Target is PkiCheckTarget.InFolder or PkiCheckTarget.SigFromPfx;

    /// <summary><i>Otwórz konto</i>.</summary>
    public bool CanOpenAccount => Row.AccountDn is not null;

    /// <summary>The reason <i>Odwołaj…</i> offers first: <i>zastąpiony</i> for a superseded certificate, else <i>zaprzestanie działalności</i>.</summary>
    public CaRevocationReason SuggestedReason => Row.Kind == PkiCheckKind.SeveralValidSigningCertificates
        ? CaRevocationReason.Superseded
        : CaRevocationReason.CessationOfOperation;

    /// <summary>The literal text filter matches the title or what the row names.</summary>
    public bool Matches(string filter) => CertificateTexts.Matches(filter, Title, Details, SeverityText, TargetText);

    /// <summary>The language changed.</summary>
    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The kind, severity and count only.</summary>
    public override string ToString() => $"{nameof(PkiCheckRowViewModel)}({Row.Kind}, {Row.Severity}, {Row.Count})";

    /// <summary>The page of a check's target.</summary>
    public static PkiPageKind PageOf(PkiCheckTarget target) => target switch
    {
        PkiCheckTarget.InDirectory => PkiPageKind.InDirectory,
        PkiCheckTarget.InFolder => PkiPageKind.InFolder,
        PkiCheckTarget.CaDatabase => PkiPageKind.CaDatabase,
        PkiCheckTarget.Templates => PkiPageKind.Templates,
        PkiCheckTarget.SecurityReview => PkiPageKind.SecurityReview,
        PkiCheckTarget.Overview => PkiPageKind.Overview,
        PkiCheckTarget.Issue => PkiPageKind.Issue,
        PkiCheckTarget.SigFromPfx => PkiPageKind.SigFromPfx,
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    private IEnumerable<string> DetailParts()
    {
        yield return Row.AccountDn is { } dn ? PkiDisplay.LeafName(dn) : string.Empty;
        yield return Row.Path ?? string.Empty;
        yield return Row.Ca is { } ca ? _localizer.Format(L.CertificatesInventory.DetailCa, ca.ConfigString) : string.Empty;
        yield return Row.RequestId is { } id ? _localizer.Format(L.CertificatesInventory.DetailRequest, id) : string.Empty;
        yield return Row.SerialNumber is { Length: > 0 } serial ? _localizer.Format(L.CertificatesInventory.DetailSerial, serial) : string.Empty;
        yield return Row.TemplateCn is { Length: > 0 } template ? _localizer.Format(L.CertificatesInventory.DetailTemplate, template) : string.Empty;
        yield return Row.FindingCode is { Length: > 0 } finding ? _localizer.Format(L.CertificatesInventory.DetailFinding, finding) : string.Empty;
        yield return Row.Count > 1 || Row.Kind == PkiCheckKind.BackupCopies ? _localizer.Format(L.CertificatesInventory.DetailCount, Row.Count) : string.Empty;
        yield return DaysPart();
    }

    private string DaysPart() => (Row.Kind, Row.Days) switch
    {
        (_, null) => string.Empty,
        (PkiCheckKind.PendingRequests, { } days) => _localizer.Format(L.CertificatesInventory.DetailWaiting, days),
        (PkiCheckKind.BackupCopies, { } days) => _localizer.Format(L.CertificatesInventory.DetailOldest, days),
        (PkiCheckKind.CrlNearNextUpdate, >= 0 and var days) => _localizer.Format(L.CertificatesInventory.DetailNextUpdate, days),
        (_, var days) => CertificateTexts.Days(_localizer, days),
    };
}
