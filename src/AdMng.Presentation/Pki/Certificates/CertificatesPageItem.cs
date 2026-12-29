using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One entry of the <i>Certyfikaty</i> window's page list (docs/dev/p-certificate-services.md 3.4; the settings window's pattern: the
/// list is selected by <see cref="Id"/>, never by index). The view binds <see cref="Title"/>, <see cref="Description"/> (the tool tip
/// and the page header) and <see cref="StartsGroup"/> (a separator above it). The texts follow the language.
/// </summary>
public sealed class CertificatesPageItem : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal CertificatesPageItem(PkiPageKind kind, ILocalizer localizer)
    {
        Kind = kind;
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    }

    /// <summary>The page.</summary>
    public PkiPageKind Kind { get; }

    /// <summary>The page's id (<see cref="PkiPageIds.Of"/>): what the list selects.</summary>
    public string Id => PkiPageIds.Of(Kind);

    /// <summary>The page's name in the list and in its header.</summary>
    public string Title => _localizer[L.CertificatesWindow.PageKey(Kind)];

    /// <summary>The page's one sentence (the header, the list's tool tip).</summary>
    public string Description => _localizer[L.CertificatesWindow.DescriptionKey(Kind)];

    /// <summary>
    /// The page opens a group of the list (a separator above it): the P1 documents, the inventory (<i>W katalogu</i>, <i>W folderze</i>,
    /// <i>W bazie urzędu</i>), issuing (<i>Wystaw dla wielu osób…</i>, <i>Wystaw certyfikat…</i>, <i>Utwórz .sig z pliku .pfx…</i>) and <i>Kontrole</i>.
    /// </summary>
    public bool StartsGroup => Kind is PkiPageKind.Overview or PkiPageKind.InDirectory or PkiPageKind.Issue or PkiPageKind.Checks;

    /// <summary>The kind only.</summary>
    public override string ToString() => $"{nameof(CertificatesPageItem)}({Kind})";

    /// <summary>The language changed.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
    }
}
