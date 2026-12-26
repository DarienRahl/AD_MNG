using AdMng.Core.Security;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Permissions;

/// <summary>What a choice of <see cref="PermissionOptionsViewModel"/> does to one option.</summary>
public enum PermissionChoice
{
    /// <summary>The option is not touched.</summary>
    Leave,

    On,

    Off,
}

/// <summary>Localized names of the permission options, their states, reasons and choices (docs/dev/p5-acl.md).</summary>
public static class PermissionText
{
    public static string Option(ILocalizer localizer, PermissionOption option)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer[option switch
        {
            PermissionOption.ProtectFromDeletion => L.PermissionOptions.OptionProtectFromDeletion,
            PermissionOption.CannotChangePassword => L.PermissionOptions.OptionCannotChangePassword,
            PermissionOption.ManagerCanUpdateMembership => L.PermissionOptions.OptionManagerCanUpdateMembership,
            _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown permission option."),
        }];
    }

    public static string State(ILocalizer localizer, PermissionOptionState state)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer[state switch
        {
            PermissionOptionState.Off => L.PermissionOptions.StateOff,
            PermissionOptionState.On => L.PermissionOptions.StateOn,
            PermissionOptionState.Partial => L.PermissionOptions.StatePartial,
            PermissionOptionState.NotApplicable => L.PermissionOptions.StateNotApplicable,
            PermissionOptionState.Unreadable => L.PermissionOptions.StateUnreadable,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown state."),
        }];
    }

    /// <summary>A sentence why an option is not simply on or off; null for <see cref="PermissionOptionReason.None"/>.</summary>
    public static string? Reason(ILocalizer localizer, PermissionOptionReason reason)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var key = reason switch
        {
            PermissionOptionReason.None => null,
            PermissionOptionReason.DomainHead => L.PermissionOptions.ReasonDomainHead,
            PermissionOptionReason.NotAUser => L.PermissionOptions.ReasonNotAUser,
            PermissionOptionReason.NotAGroup => L.PermissionOptions.ReasonNotAGroup,
            PermissionOptionReason.NoManager => L.PermissionOptions.ReasonNoManager,
            PermissionOptionReason.ManagerNotFound => L.PermissionOptions.ReasonManagerNotFound,
            PermissionOptionReason.ManagerWithoutSid => L.PermissionOptions.ReasonManagerWithoutSid,
            PermissionOptionReason.ObjectNotFound => L.PermissionOptions.ReasonObjectNotFound,
            PermissionOptionReason.DaclNotReadable => L.PermissionOptions.ReasonDaclNotReadable,
            PermissionOptionReason.ParentNotReadable => L.PermissionOptions.ReasonParentNotReadable,
            PermissionOptionReason.RightMissing => L.PermissionOptions.ReasonRightMissing,
            PermissionOptionReason.ParentEntryMissing => L.PermissionOptions.ReasonParentEntryMissing,
            PermissionOptionReason.OneOfTwoEntries => L.PermissionOptions.ReasonOneOfTwoEntries,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown reason."),
        };
        return key is null ? null : localizer[key];
    }

    public static string Choice(ILocalizer localizer, PermissionChoice choice)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer[choice switch
        {
            PermissionChoice.Leave => L.PermissionOptions.ChoiceLeave,
            PermissionChoice.On => L.PermissionOptions.ChoiceOn,
            PermissionChoice.Off => L.PermissionOptions.ChoiceOff,
            _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "Unknown choice."),
        }];
    }
}
