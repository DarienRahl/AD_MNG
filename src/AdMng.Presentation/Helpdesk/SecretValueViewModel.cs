using AdMng.Core.Schema;
using AdMng.Presentation.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// One secret of a helpdesk page or window: a LAPS password or a BitLocker recovery password. It is read from the DC only
/// when the operator asks (<em>Show</em> or <em>Copy</em>), kept in memory only while it is shown, masked otherwise and
/// copied only through the protected clipboard path (<see cref="ClipboardCopy.Secret"/>). <see cref="Clear"/> drops it:
/// on refresh, when the sheet or window closes and when the session ends. A read that was still running then is
/// discarded. The value is never logged, stored or put in a message, and <see cref="ToString"/> never shows it
/// (CLAUDE.md rules 1 and 2).
/// </summary>
public sealed partial class SecretValueViewModel : ObservableObject
{
    private readonly Func<CancellationToken, Task<string?>> _read;
    private readonly Func<string, bool> _copy;

    // Replaced by Clear: a read that ends with another source than it started with is out of date. Never disposed - code
    // that still holds the token may register on it.
    private CancellationTokenSource _lifetime = new();

    // The lifetime the running read of "Show" and of "Copy" started in, or null. Both commands stay on while they read, so
    // this is what makes a second press do nothing; a read that Clear dropped does not hold back the next one.
    private CancellationTokenSource? _showing;
    private CancellationTokenSource? _copying;
    private string? _value;
    private bool _enabled = true;

    /// <param name="read">
    /// Reads the value from the directory; null when there is none (the owner says why) or the read failed (the owner
    /// said so). It never throws.
    /// </param>
    /// <param name="copy">Puts the value on the clipboard the protected way.</param>
    internal SecretValueViewModel(Func<CancellationToken, Task<string?>> read, Func<string, bool> copy)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _copy = copy ?? throw new ArgumentNullException(nameof(copy));
    }

    /// <summary>The value while it is shown, otherwise the mask (also before anything was read).</summary>
    public string Text => _value ?? SecretAttributes.Mask;

    /// <summary>The value is shown.</summary>
    public bool IsRevealed => _value is not null;

    /// <summary>Reads the value and shows it.</summary>
    /// <remarks>
    /// The command, like <em>Copy</em>, stays on while it reads: a disabled button loses the keyboard focus, and Enter
    /// would then press the default button of the window (OK of a sheet, Search of the key search).
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanShow), AllowConcurrentExecutions = true)]
    private async Task ShowAsync()
    {
        var lifetime = _lifetime;
        if (ReferenceEquals(_showing, lifetime))
        {
            return;
        }

        _showing = lifetime;
        try
        {
            var value = await _read(lifetime.Token).ConfigureAwait(true);
            if (value is not null && ReferenceEquals(lifetime, _lifetime))
            {
                _value = value;
                Changed();
            }
        }
        finally
        {
            if (ReferenceEquals(_showing, lifetime))
            {
                _showing = null;
            }
        }
    }

    /// <summary>Masks the value and drops it.</summary>
    [RelayCommand(CanExecute = nameof(IsRevealed))]
    private void Hide()
    {
        _value = null;
        Changed();
    }

    /// <summary>
    /// Copies the value. A value that is not shown is read for the copy and not kept.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopy), AllowConcurrentExecutions = true)]
    private async Task CopyAsync()
    {
        var lifetime = _lifetime;
        if (ReferenceEquals(_copying, lifetime))
        {
            return;
        }

        _copying = lifetime;
        try
        {
            var value = _value ?? await _read(lifetime.Token).ConfigureAwait(true);
            if (value is not null && ReferenceEquals(lifetime, _lifetime))
            {
                _copy(value);
            }
        }
        finally
        {
            if (ReferenceEquals(_copying, lifetime))
            {
                _copying = null;
            }
        }
    }

    /// <summary>Drops the value and cancels a read that still runs.</summary>
    internal void Clear()
    {
        var previous = _lifetime;
        _lifetime = new CancellationTokenSource();
        previous.Cancel();
        _value = null;
        Changed();
    }

    /// <summary>The session ended: drops the value and turns the commands off.</summary>
    internal void Disable()
    {
        _enabled = false;
        Clear();
    }

    /// <summary>Whether the value is shown - never the value.</summary>
    public override string ToString() => $"SecretValueViewModel {{ Revealed = {IsRevealed} }}";

    private bool CanShow() => _enabled && !IsRevealed;

    private bool CanCopy() => _enabled;

    private void Changed()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsRevealed));
        ShowCommand.NotifyCanExecuteChanged();
        HideCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
    }
}
