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
    [RelayCommand(CanExecute = nameof(CanShow))]
    private async Task ShowAsync()
    {
        var lifetime = _lifetime;
        var value = await _read(lifetime.Token).ConfigureAwait(true);
        if (value is null || !ReferenceEquals(lifetime, _lifetime))
        {
            return;
        }

        _value = value;
        Changed();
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
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyAsync()
    {
        var lifetime = _lifetime;
        var value = _value ?? await _read(lifetime.Token).ConfigureAwait(true);
        if (value is not null && ReferenceEquals(lifetime, _lifetime))
        {
            _copy(value);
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
