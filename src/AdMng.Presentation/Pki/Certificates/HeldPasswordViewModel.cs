using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One generated password of <i>Utwórz .sig z pliku .pfx…</i> that the connection keeps: the file it opens, the masked password
/// with <i>Pokaż</i> and <i>Kopiuj</i> (rule 2: the text is built when read, never kept).
/// </summary>
public sealed partial class HeldPasswordViewModel : ObservableObject
{
    private readonly CertificatesSigFromPfxPageViewModel _page;

    internal HeldPasswordViewModel(CertificatesSigFromPfxPageViewModel page, HeldKeyFilePassword held)
    {
        _page = page;
        Held = held;
    }

    internal HeldKeyFilePassword Held { get; }

    /// <summary>The <c>.sig</c> file's name.</summary>
    [ObservableProperty]
    public partial string FileName { get; set; } = string.Empty;

    /// <summary>The mask, the password (after <i>Pokaż</i>) or that it was cleared.</summary>
    [ObservableProperty]
    public partial string PasswordText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    /// <summary>The password was not cleared.</summary>
    [ObservableProperty]
    public partial bool CanUse { get; set; }

    internal void RefreshCommands()
    {
        ShowCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
    }

    /// <summary><i>Pokaż</i> / <i>Ukryj</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUse))]
    private void Show() => _page.TogglePassword(this);

    /// <summary><i>Kopiuj</i>: through <c>SetSecret</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanUse))]
    private void Copy() => _page.CopyPassword(this);

    /// <summary><i>Otwórz folder</i>.</summary>
    [RelayCommand]
    private void OpenFolder() => _page.OpenFolderOf(this);

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(HeldPasswordViewModel);
}
