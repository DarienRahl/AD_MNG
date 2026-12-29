using AdMng.Core.Pki.Issuance;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One person of the step <i>Wyniki</i> (docs/dev/p-certificate-services.md 3.3, 3.4): a row of the connection's
/// <see cref="IIssuanceSession"/> – its state, the masked password with <i>Pokaż</i> and <i>Kopiuj</i>, and what can be done about
/// it (<i>Odbierz</i>, <i>Zapisz ponownie…</i>, <i>Odwołaj…</i>, <i>Sprawdź w bazie urzędu</i>). The password text is built when
/// it is read and never kept (rule 2).
/// </summary>
public sealed partial class IssueResultRowViewModel : ObservableObject
{
    private readonly CertificatesIssuePageViewModel _page;

    internal IssueResultRowViewModel(CertificatesIssuePageViewModel page, IssuanceOutcome outcome)
    {
        _page = page;
        Outcome = outcome;
    }

    /// <summary>The outcome the row stands for (the session's instance).</summary>
    internal IssuanceOutcome Outcome { get; set; }

    /// <summary>The person's display name, else the logon name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary><c>DOMAIN\sAMAccountName</c>.</summary>
    [ObservableProperty]
    public partial string Account { get; set; } = string.Empty;

    /// <summary>The state (the status glyph).</summary>
    [ObservableProperty]
    public partial IssuanceStatus Status { get; set; }

    /// <summary>"Wystawiony", "Oczekuje na zatwierdzenie"…</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>What happened and what can be done; empty for an issued row.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    /// <summary>The request ID on the CA, empty when unknown.</summary>
    [ObservableProperty]
    public partial string RequestIdText { get; set; } = string.Empty;

    /// <summary>The certificate's serial number, empty without a certificate.</summary>
    [ObservableProperty]
    public partial string SerialText { get; set; } = string.Empty;

    /// <summary>The certificate's first and last day.</summary>
    [ObservableProperty]
    public partial string ValidityText { get; set; } = string.Empty;

    /// <summary>The names of the written files and the number of renamed earlier files.</summary>
    [ObservableProperty]
    public partial string FilesText { get; set; } = string.Empty;

    /// <summary>The row has a password (generated or typed).</summary>
    [ObservableProperty]
    public partial bool HasPassword { get; set; }

    /// <summary>The password was typed by the operator: it is never shown back.</summary>
    [ObservableProperty]
    public partial bool IsTypedPassword { get; set; }

    /// <summary>The mask, the password (after <i>Pokaż</i>) or a note ("wyczyszczone").</summary>
    [ObservableProperty]
    public partial string PasswordText { get; set; } = string.Empty;

    /// <summary><i>Pokaż</i> is on.</summary>
    [ObservableProperty]
    public partial bool IsPasswordVisible { get; set; }

    /// <summary><i>Pokaż</i> and <i>Kopiuj</i> are offered (a generated, not cleared password).</summary>
    [ObservableProperty]
    public partial bool CanUsePassword { get; set; }

    /// <summary>The pending request can be retrieved.</summary>
    [ObservableProperty]
    public partial bool CanRetrieve { get; set; }

    /// <summary>The issued certificate's files can be written again.</summary>
    [ObservableProperty]
    public partial bool CanWriteAgain { get; set; }

    /// <summary>The revocation of the new certificate is offered (its files were not written).</summary>
    [ObservableProperty]
    public partial bool CanRevokeNew { get; set; }

    /// <summary>The CA database can tell what happened.</summary>
    [ObservableProperty]
    public partial bool CanCheckInCa { get; set; }

    /// <summary>The certificate it replaces still has to be revoked.</summary>
    [ObservableProperty]
    public partial bool CanRevokePrevious { get; set; }

    /// <summary>The QR code with a ready SMS is offered (a generated password that is shown).</summary>
    [ObservableProperty]
    public partial bool CanShowSms { get; set; }

    /// <summary>The folder of the files can be opened.</summary>
    [ObservableProperty]
    public partial bool CanShowFolder { get; set; }

    /// <summary>An action of the row runs.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>The full path of a written file (for <i>Otwórz folder</i>).</summary>
    internal string? FilePath { get; set; }

    /// <summary>Re-evaluates the row's commands.</summary>
    internal void RefreshCommands()
    {
        ShowPasswordCommand.NotifyCanExecuteChanged();
        CopyPasswordCommand.NotifyCanExecuteChanged();
        RetrieveCommand.NotifyCanExecuteChanged();
        WriteAgainCommand.NotifyCanExecuteChanged();
        GiveUpCommand.NotifyCanExecuteChanged();
        RevokeNewCommand.NotifyCanExecuteChanged();
        CheckInCaCommand.NotifyCanExecuteChanged();
        RevokePreviousCommand.NotifyCanExecuteChanged();
        ShowSmsCommand.NotifyCanExecuteChanged();
        ShowFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary><i>Pokaż</i> / <i>Ukryj</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUsePassword))]
    private void ShowPassword() => _page.TogglePassword(this);

    /// <summary><i>Kopiuj</i>: through <c>SetSecret</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanUsePassword))]
    private void CopyPassword() => _page.CopyPassword(this);

    /// <summary><i>Odbierz</i>.</summary>
    [RelayCommand(CanExecute = nameof(MayRetrieve))]
    private Task RetrieveAsync() => _page.RetrieveAsync(this);

    /// <summary><i>Zapisz ponownie…</i>: another root folder.</summary>
    [RelayCommand(CanExecute = nameof(MayWriteAgain))]
    private Task WriteAgainAsync() => _page.WriteAgainAsync(this);

    /// <summary><i>Porzuć klucz…</i>: the files of an issued certificate will not be written.</summary>
    [RelayCommand(CanExecute = nameof(MayWriteAgain))]
    private Task GiveUpAsync() => _page.GiveUpAsync(this);

    /// <summary><i>Odwołaj nowy certyfikat…</i>: the CA database page with the revocation panel.</summary>
    [RelayCommand(CanExecute = nameof(CanRevokeNew))]
    private void RevokeNew() => _page.RevokeNew(this);

    /// <summary><i>Sprawdź w bazie urzędu</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckInCa))]
    private void CheckInCa() => _page.CheckInCa(this);

    /// <summary><i>Odwołaj poprzedni…</i>: the plan of the <i>zastąpiony</i> revocation.</summary>
    [RelayCommand(CanExecute = nameof(MayRevokePrevious))]
    private Task RevokePreviousAsync() => _page.RevokePreviousAsync(this);

    /// <summary><i>Kod QR z SMS-em</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanShowSms))]
    private void ShowSms() => _page.ShowSms(this);

    /// <summary><i>Otwórz folder</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanShowFolder))]
    private void ShowFolder() => _page.ShowFolder(this);

    private bool MayRetrieve() => CanRetrieve && !IsBusy;

    private bool MayWriteAgain() => CanWriteAgain && !IsBusy;

    private bool MayRevokePrevious() => CanRevokePrevious && !IsBusy;

    /// <summary>The state only (never a name or a password).</summary>
    public override string ToString() => $"{nameof(IssueResultRowViewModel)}({Status})";
}
