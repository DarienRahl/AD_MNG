using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;

namespace AdMng.Core.MailAddresses;

/// <summary>What the stored addresses of a recipient are inconsistent in.</summary>
[Flags]
public enum MailFindings
{
    None = 0,

    /// <summary>No <c>mail</c> and no SMTP value in <c>proxyAddresses</c>.</summary>
    NoAddress = 1,

    /// <summary>There is an address but no <c>SMTP:</c> value.</summary>
    NoPrimary = 2,

    /// <summary>More than one <c>SMTP:</c> value.</summary>
    SeveralPrimaries = 4,

    /// <summary>One <c>SMTP:</c> value, but <c>mail</c> is not it (or is empty).</summary>
    MailDiffers = 8,
}

/// <summary>
/// A user, contact or group with its mail attributes as read. It holds directory values, so <see cref="ToString"/> counts
/// only; it lives only as long as the window shows it.
/// </summary>
public sealed class MailRecipient
{
    public required string DistinguishedName { get; init; }

    /// <summary>displayName, otherwise the name of the object.</summary>
    public required string Name { get; init; }

    public required ObjectKind Kind { get; init; }

    public string? Mail { get; init; }

    public required MailAddressList Addresses { get; init; }

    public string? MailNickname { get; init; }

    public string? TargetAddress { get; init; }

    /// <summary><c>msExchHideFromAddressLists</c> is TRUE.</summary>
    public bool HiddenFromAddressLists { get; init; }

    /// <summary>An email address policy covers the recipient (<see cref="MailAddressRules.PolicyApplies"/>).</summary>
    public bool PolicyApplies { get; init; }

    public MailFindings Findings
    {
        get
        {
            var primaries = Addresses.PrimarySmtpCount;
            if (primaries == 0)
            {
                return !Addresses.HasSmtp && string.IsNullOrEmpty(Mail) ? MailFindings.NoAddress : MailFindings.NoPrimary;
            }

            if (primaries > 1)
            {
                return MailFindings.SeveralPrimaries;
            }

            return MailAddressRules.SameAddress(Mail, Addresses.PrimarySmtp) ? MailFindings.None : MailFindings.MailDiffers;
        }
    }

    /// <summary>The recipient of an object read with <see cref="MailAddressRules.RecipientAttributes"/>.</summary>
    public static MailRecipient From(DirectoryObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return new MailRecipient
        {
            DistinguishedName = obj.DistinguishedName,
            Name = obj.GetString(Attr.DisplayName) is { Length: > 0 } displayName ? displayName : obj.Name,
            Kind = obj.Kind,
            Mail = obj.GetString(Attr.Mail),
            Addresses = MailAddressList.From(obj.GetStrings(Attr.ProxyAddresses)),
            MailNickname = obj.GetString(Attr.MailNickname),
            TargetAddress = obj.GetString(Attr.TargetAddress),
            HiddenFromAddressLists = obj.GetBoolean(Attr.HideFromAddressLists) == true,
            PolicyApplies = MailAddressRules.PolicyApplies(obj),
        };
    }

    /// <summary>The kind, the number of addresses and the findings; no name and no address.</summary>
    public override string ToString() => $"MailRecipient({Kind}, {Addresses.Count} addresses, {Findings})";
}
