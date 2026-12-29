using AdMng.Core.Dhcp;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// One option value, of the server or as the clients of a scope get it. Built in the language of the moment: a language
/// switch builds the rows again. <see cref="ToString"/> shows the number of the option only.
/// </summary>
public sealed class DhcpOptionRowViewModel
{
    internal DhcpOptionRowViewModel(DhcpOptionValue option, DhcpOptionOrigin origin, ILocalizer localizer)
    {
        Option = option;
        Origin = origin;
        OriginText = localizer[L.Dhcp.OriginKey(origin)];
        ValueText = DhcpDisplay.OptionValue(localizer, option);
    }

    public DhcpOptionValue Option { get; }

    public int OptionId => Option.OptionId;

    /// <summary>The name the server gives the option.</summary>
    public string Name => Option.Name ?? string.Empty;

    /// <summary>The values joined; the lease time as a duration.</summary>
    public string ValueText { get; }

    public DhcpOptionOrigin Origin { get; }

    public string OriginText { get; }

    /// <summary>Vendor class, user class and policy, when the value has them.</summary>
    public string ClassText => string.Join(", ", new[] { Option.VendorClass, Option.UserClass, Option.PolicyName }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>Router, DNS servers, DNS domain or lease time (not a vendor class's number): listed first.</summary>
    public bool IsMain => DhcpOptions.IsStandard(Option) && DhcpOptions.IsMain(Option.OptionId);

    public override string ToString() => $"DhcpOptionRow({OptionId})";
}
