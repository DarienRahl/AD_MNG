using System.Globalization;
using System.Text;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Security;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.CopyUser;

// The password of the new account (docs/dev/p3-copy-user.md 8, rule 2). A typed one stays in the view's password boxes and
// is read only when the plan is made. A generated one is held in a SensitiveBuffer, zeroed on a new one, on typing and when
// the window closes; a string is made only for the plan, for Show and for the clipboard.
public sealed partial class CopyUserViewModel
{
    private const string Mask = "••••••••";

    private SensitiveBuffer? _generated;

    // The generated password was shown or copied: closing does not ask.
    private bool _handedOut;

    // Clearing the boxes raises the view's "typed" notification: it is not the operator.
    private bool _clearingBoxes;

    /// <summary>The password box (set by the view; read only when the plan is made).</summary>
    public IPasswordInput? PasswordInput { get; set; }

    /// <summary>The confirmation box (set by the view).</summary>
    public IPasswordInput? ConfirmPasswordInput { get; set; }

    /// <summary>The generated password's bytes (tests check that they are zeroed).</summary>
    internal Core.Pki.KeyFiles.SensitiveBuffer? GeneratedBuffer => _generated;

    /// <summary>The password of the new account is the generated one.</summary>
    public bool HasGeneratedPassword => _generated is not null;

    /// <summary>Show the generated password (the operator's choice).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayedPassword))]
    public partial bool IsPasswordRevealed { get; set; }

    /// <summary>The generated password when shown, else a mask; empty without one. Never logged.</summary>
    public string DisplayedPassword => _generated is null ? string.Empty : IsPasswordRevealed ? Text(_generated) : Mask;

    /// <summary>The length a generated password gets: 16, or what the domain or a password policy of a chosen group asks for.</summary>
    internal int RequiredPasswordLength
    {
        get
        {
            var length = Math.Max(PasswordGenerator.DefaultLength, _domainMinimum ?? 0);
            if (_computation is { } computation)
            {
                length = Math.Max(length, computation.Bulk.PasswordPolicy?.MinimumLength ?? 0);
                foreach (var policy in computation.Issues.Where(i => i.Code == BulkCreateIssueCodes.GroupPasswordPolicy && i.Arguments.Count >= 2))
                {
                    if (int.TryParse(policy.Arguments[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minimum))
                    {
                        length = Math.Max(length, minimum);
                    }
                }
            }

            return Math.Min(length, PasswordGenerator.MaximumLength);
        }
    }

    /// <summary>
    /// The view calls it when the operator types in a password box: the typed password takes the place of a generated one,
    /// which is zeroed.
    /// </summary>
    public void NotifyPasswordTyped()
    {
        if (!_clearingBoxes && !_accountExists && HasGeneratedPassword)
        {
            DiscardGeneratedPassword();
        }
    }

    /// <summary>A new password for the new account, without the account's names in it; the password boxes are emptied.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void GeneratePassword()
    {
        List<string> names = [SamAccountName.Trim(), GivenName.Trim(), Surname.Trim(), .. DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        var password = _passwords.Generate(RequiredPasswordLength, names);
        DiscardGeneratedPassword();
        _generated = new SensitiveBuffer(Encoding.UTF8.GetBytes(password));
        ClearPasswordBoxes();
        OnGeneratedPasswordChanged();
    }

    /// <summary>Copies the generated password as a secret (no history, cleared after a while).</summary>
    [RelayCommand(CanExecute = nameof(HasGeneratedPassword))]
    private void CopyPassword()
    {
        // A busy clipboard: the password was not handed out (the service warns the operator).
        if (_generated is { } generated && Services.Clipboard.SetSecret(Text(generated)))
        {
            _handedOut = true;
            Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.ResetPassword.PasswordCopied]);
        }
    }

    private void DiscardGeneratedPassword()
    {
        if (_generated is null)
        {
            return;
        }

        _generated.Dispose();
        _generated = null;
        _handedOut = false;
        IsPasswordRevealed = false;
        OnGeneratedPasswordChanged();
    }

    private void ClearPasswordBoxes()
    {
        _clearingBoxes = true;
        try
        {
            PasswordInput?.Clear();
            ConfirmPasswordInput?.Clear();
        }
        finally
        {
            _clearingBoxes = false;
        }
    }

    private void OnGeneratedPasswordChanged()
    {
        OnPropertyChanged(nameof(HasGeneratedPassword));
        OnPropertyChanged(nameof(DisplayedPassword));
        CopyPasswordCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsPasswordRevealedChanged(bool value)
    {
        if (value && HasGeneratedPassword)
        {
            _handedOut = true;
        }
    }

    private static string Text(SensitiveBuffer password) => Encoding.UTF8.GetString(password.Span);
}
