using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.MailAddresses;

/// <summary>
/// One recipient of the mail addresses window: its addresses as read, what is inconsistent in them and whether the next
/// plan takes it. It holds directory values, so <see cref="ToString"/> counts only; it lives only as long as the window.
/// </summary>
public sealed partial class MailRecipientRow : ObservableObject
{
    private readonly Action<MailRecipientRow> _includedChanged;

    internal MailRecipientRow(MailRecipient recipient, ILocalizer localizer, Action<MailRecipientRow> includedChanged)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        _includedChanged = includedChanged;
        DistinguishedName = recipient.DistinguishedName;
        Name = recipient.Name;
        Kind = recipient.Kind;
        Primary = recipient.Addresses.PrimarySmtp;
        Mail = recipient.Mail;
        AliasCount = recipient.Addresses.Addresses.Count(a => a.IsSmtp && !a.IsPrimary);
        IsHidden = recipient.HiddenFromAddressLists;
        PolicyApplies = recipient.PolicyApplies;
        Findings = recipient.Findings;
        Domains =
        [
            .. recipient.Addresses.SmtpAddresses
                .Append(recipient.Mail ?? string.Empty)
                .Select(MailAddressRules.DomainOf)
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        RefreshTexts(localizer);
    }

    public string DistinguishedName { get; }

    public string Name { get; }

    public ObjectKind Kind { get; }

    /// <summary>The primary SMTP address, or null.</summary>
    public string? Primary { get; }

    public string? Mail { get; }

    /// <summary>The number of <c>smtp:</c> values.</summary>
    public int AliasCount { get; }

    public bool IsHidden { get; }

    /// <summary>An Exchange email address policy covers the recipient.</summary>
    public bool PolicyApplies { get; }

    public MailFindings Findings { get; }

    public bool HasFindings => Findings != MailFindings.None;

    /// <summary>"Użytkownik", "Grupa", "Kontakt".</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; } = string.Empty;

    /// <summary>The findings in words; empty without any.</summary>
    [ObservableProperty]
    public partial string FindingsText { get; private set; } = string.Empty;

    /// <summary>What Exchange says about the recipient: hidden from the address lists, under an email address policy; empty without any.</summary>
    [ObservableProperty]
    public partial string MarksText { get; private set; } = string.Empty;

    /// <summary>The next plan takes the recipient.</summary>
    [ObservableProperty]
    public partial bool IsIncluded { get; set; } = true;

    /// <summary>The domains of the recipient's SMTP addresses and <c>mail</c>, each once.</summary>
    internal IReadOnlyList<string> Domains { get; }

    internal void RefreshTexts(ILocalizer localizer)
    {
        KindText = localizer.ObjectKindName(Kind);
        var findings = new List<string>(1);
        if (Findings.HasFlag(MailFindings.NoAddress))
        {
            findings.Add(localizer[L.MailAddresses.FindingNoAddress]);
        }

        if (Findings.HasFlag(MailFindings.NoPrimary))
        {
            findings.Add(localizer[L.MailAddresses.FindingNoPrimary]);
        }

        if (Findings.HasFlag(MailFindings.SeveralPrimaries))
        {
            findings.Add(localizer[L.MailAddresses.FindingSeveralPrimaries]);
        }

        if (Findings.HasFlag(MailFindings.MailDiffers))
        {
            findings.Add(localizer[L.MailAddresses.FindingMailDiffers]);
        }

        FindingsText = string.Join(", ", findings);

        var marks = new List<string>(2);
        if (IsHidden)
        {
            marks.Add(localizer[L.MailAddresses.MarkHidden]);
        }

        if (PolicyApplies)
        {
            marks.Add(localizer[L.MailAddresses.MarkPolicy]);
        }

        MarksText = string.Join(", ", marks);
    }

    partial void OnIsIncludedChanged(bool value) => _includedChanged(this);

    /// <summary>The kind, the number of aliases and the findings; no name, DN or address.</summary>
    public override string ToString() => $"MailRecipientRow({Kind}, {AliasCount} aliases, {Findings})";
}
