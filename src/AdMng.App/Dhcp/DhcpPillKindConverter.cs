using System.Globalization;
using System.Windows;
using System.Windows.Data;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Feedback;

namespace AdMng.App.Dhcp;

/// <summary>
/// The pill of a DHCP state: a finding's severity, a scope's finding (none for a scope without one) and what a check of a
/// server said. The words next to it carry the meaning; the kind only chooses picture and colour.
/// </summary>
[ValueConversion(typeof(object), typeof(StatusPillKind))]
public sealed class DhcpPillKindConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => KindOf(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;

    /// <summary>The pill's kind of a state; <see cref="StatusPillKind.Unknown"/> for anything else.</summary>
    internal static StatusPillKind KindOf(object? value) => value switch
    {
        DhcpFindingSeverity.Error => StatusPillKind.Error,
        DhcpFindingSeverity.Warning => StatusPillKind.Attention,
        DhcpFindingSeverity.Information => StatusPillKind.Info,
        DhcpFinding finding => KindOf(finding.Severity),
        DhcpServerCheck.Answers => StatusPillKind.Ok,
        DhcpServerCheck.Failed => StatusPillKind.Error,
        DhcpServerCheck.Checking => StatusPillKind.Info,
        _ => StatusPillKind.Unknown,
    };
}
