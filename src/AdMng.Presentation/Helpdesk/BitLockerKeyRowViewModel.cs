using AdMng.Core.Helpdesk;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// One BitLocker recovery key of the computer page or the search window. The recovery password is only in
/// <see cref="Password"/>: read on demand, masked, copied through the protected clipboard path.
/// </summary>
public sealed partial class BitLockerKeyRowViewModel : ObservableObject
{
    private readonly IClipboardService _clipboard;
    private readonly INotificationService _notifications;
    private readonly ILocalizer _localizer;

    internal BitLockerKeyRowViewModel(
        BitLockerRecoveryKey key,
        ILocalizer localizer,
        TimeZoneInfo zone,
        IClipboardService clipboard,
        INotificationService notifications,
        Func<BitLockerKeyRowViewModel, CancellationToken, Task<string?>> read)
    {
        Key = key;
        _localizer = localizer;
        _clipboard = clipboard;
        _notifications = notifications;
        KeyId = key.RecoveryGuid is { } id ? id.ToString("D").ToUpperInvariant() : string.Empty;
        VolumeId = key.VolumeGuid is { } volume ? volume.ToString("D").ToUpperInvariant() : string.Empty;
        CreatedText = HelpdeskText.Moment(localizer, key.Created, zone);
        Password = new SecretValueViewModel(
            token => read(this, token),
            value => ClipboardCopy.Secret(_clipboard, _notifications, value, _localizer[L.Helpdesk.BitLockerPasswordCopied]));
    }

    /// <summary>The whole key ID, upper case; empty when it cannot be read.</summary>
    public string KeyId { get; }

    /// <summary>The first 8 characters of the key ID, as the recovery screen shows them.</summary>
    public string ShortKeyId => KeyId.Length >= 8 ? KeyId[..8] : KeyId;

    public string VolumeId { get; }

    public string CreatedText { get; }

    public DateTimeOffset? Created => Key.Created;

    /// <summary>The computer the key object is below.</summary>
    public string ComputerName => Key.ComputerName;

    public string ComputerDn => Key.ComputerDn;

    public string DistinguishedName => Key.DistinguishedName;

    /// <summary>That this account may not read the password, after a read that found none.</summary>
    [ObservableProperty]
    public partial string? Note { get; internal set; }

    public SecretValueViewModel Password { get; }

    internal BitLockerRecoveryKey Key { get; }

    /// <summary>The key ID is not a secret; it is copied like any other value.</summary>
    [RelayCommand]
    private void CopyKeyId() =>
        ClipboardCopy.Value(_clipboard, _notifications, _localizer, KeyId, _localizer[L.Helpdesk.BitLockerKeyId]);

    /// <summary>The key ID only.</summary>
    public override string ToString() => $"BitLockerKeyRowViewModel {{ {ShortKeyId} }}";
}
