using AdMng.App.Controls;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.App.Views;

/// <summary>Icon and colour of a message dialog.</summary>
public enum MessageKind
{
    Information,
    Warning,
    Error,
    Question,
}

/// <summary>
/// Information, error and confirmation dialogs (the shell's replacement for MessageBox: Fluent styled, localized
/// buttons, copyable text). A typed confirmation enables the confirm button only after the operator typed
/// <see cref="ExpectedText"/> exactly. The close question of a window that works (<see cref="CloseQuestion"/>; the owner's
/// decision D-A) has labelled buttons - "Stop and close", optionally "Close and continue in the background", and
/// "Don't close" - and says which one was pressed in <see cref="Answer"/>.
/// </summary>
public sealed partial class MessageDialogViewModel : ObservableObject
{
    private MessageDialogViewModel(string title, string message, MessageKind kind, string confirmText, string? cancelText)
    {
        Title = title ?? string.Empty;
        Message = message ?? string.Empty;
        Kind = kind;
        ConfirmText = confirmText;
        CancelText = cancelText;
    }

    /// <summary>Raised by <see cref="ConfirmCommand"/> (true) and <see cref="CancelCommand"/> (false).</summary>
    public event EventHandler<bool>? CloseRequested;

    public string Title { get; }

    public string Message { get; }

    public MessageKind Kind { get; }

    public string Glyph => Kind switch
    {
        MessageKind.Error => Glyphs.Error,
        MessageKind.Warning => Glyphs.Warning,
        MessageKind.Question => Glyphs.Question,
        _ => Glyphs.Info,
    };

    /// <summary>Text of the confirm (or only) button.</summary>
    public string ConfirmText { get; }

    /// <summary>Text of the cancel button; null for a single-button dialog.</summary>
    public string? CancelText { get; }

    public bool HasCancel => CancelText is not null;

    /// <summary>
    /// Text of the third button: "Close and continue in the background" of a close question, or the alternative of a
    /// confirmation (<see cref="ConfirmationWithAlternative"/>); null without one.
    /// </summary>
    public string? ContinueText { get; private init; }

    public bool HasContinue => ContinueText is not null;

    /// <summary>True for the close question of a window that works: Enter and Esc both mean "Don't close".</summary>
    public bool IsCloseQuestion { get; private init; }

    /// <summary>
    /// The answer to a close question (<see cref="CloseAnswer.KeepOpen"/> until a button other than "Don't close" was pressed);
    /// for a confirmation with an alternative, <see cref="CloseAnswer.CloseAndContinue"/> is its third button.
    /// </summary>
    public CloseAnswer Answer { get; private set; }

    /// <summary>The confirm button performs a destructive action (red, and Enter/Esc both decline).</summary>
    public bool IsDestructive { get; private init; }

    /// <summary>Text the operator must type to confirm (null = no typed confirmation).</summary>
    public string? ExpectedText { get; private init; }

    public bool RequiresTypedConfirmation => ExpectedText is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial string TypedText { get; set; } = string.Empty;

    /// <summary>
    /// "Domena: contoso.test (CONTOSO\jan.kowalski)" above the message: the connection the dialog is about (set by the
    /// connection's dialog service; null without a connection, and for application errors whose connection is unknown).
    /// </summary>
    public string? ConnectionHeader { get; set; }

    /// <summary>The connection colour of the strip and the header (with <see cref="ConnectionHeader"/>).</summary>
    public Presentation.Connections.ConnectionColor? ConnectionColor { get; set; }

    public bool HasConnectionHeader => !string.IsNullOrEmpty(ConnectionHeader);

    /// <summary>Header, title and message for Ctrl+C.</summary>
    public string CopyText => HasConnectionHeader
        ? $"{ConnectionHeader}{Environment.NewLine}{Title}{Environment.NewLine}{Environment.NewLine}{Message}"
        : $"{Title}{Environment.NewLine}{Environment.NewLine}{Message}";

    public static MessageDialogViewModel Information(string title, string message, ILocalizer localizer) =>
        new(title, message, MessageKind.Information, Text(localizer, L.Common.Ok), null);

    public static MessageDialogViewModel Error(string title, string message, ILocalizer localizer) =>
        new(title, message, MessageKind.Error, Text(localizer, L.Common.Ok), null);

    public static MessageDialogViewModel Confirmation(string title, string message, bool destructive, ILocalizer localizer) =>
        new(title, message, destructive ? MessageKind.Warning : MessageKind.Question, Text(localizer, L.Common.Yes), Text(localizer, L.Common.No))
        {
            IsDestructive = destructive,
        };

    /// <summary>
    /// Yes/No with a third, labelled button between them (<paramref name="alternative"/>, e.g. "Export the list first"); a
    /// destructive one makes Enter and Esc decline, as <see cref="Confirmation"/> does.
    /// </summary>
    public static MessageDialogViewModel ConfirmationWithAlternative(string title, string message, string alternative, bool destructive, ILocalizer localizer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alternative);
        return new(title, message, destructive ? MessageKind.Warning : MessageKind.Question, Text(localizer, L.Common.Yes), Text(localizer, L.Common.No))
        {
            IsDestructive = destructive,
            ContinueText = alternative,
        };
    }

    /// <summary>
    /// The close question of a window that works: "Stop and close" (destructive), "Close and continue in the background" when
    /// <paramref name="canContinue"/>, and "Don't close" (Enter and Esc).
    /// </summary>
    public static MessageDialogViewModel CloseQuestion(string title, string message, bool canContinue, ILocalizer localizer) =>
        new(title, message, MessageKind.Warning, Text(localizer, L.CloseWork.StopAndClose), Text(localizer, L.CloseWork.KeepOpen))
        {
            IsDestructive = true,
            IsCloseQuestion = true,
            ContinueText = canContinue ? Text(localizer, L.CloseWork.CloseAndContinue) : null,
        };

    public static MessageDialogViewModel TypedConfirmation(string title, string message, string expectedText, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(expectedText);
        return new(title, message, MessageKind.Warning, Text(localizer, L.Ui.Confirm), Text(localizer, L.Common.Cancel))
        {
            IsDestructive = true,
            ExpectedText = expectedText,
        };
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm()
    {
        Answer = CloseAnswer.StopAndClose;
        CloseRequested?.Invoke(this, true);
    }

    /// <summary>"Close and continue in the background" of a close question, or the alternative of a confirmation.</summary>
    [RelayCommand]
    private void Continue()
    {
        Answer = CloseAnswer.CloseAndContinue;
        CloseRequested?.Invoke(this, true);
    }

    private bool CanConfirm() => ExpectedText is null || string.Equals(TypedText.Trim(), ExpectedText, StringComparison.Ordinal);

    [RelayCommand]
    private void Cancel()
    {
        Answer = CloseAnswer.KeepOpen;
        CloseRequested?.Invoke(this, false);
    }

    private static string Text(ILocalizer localizer, string key)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer[key];
    }
}
