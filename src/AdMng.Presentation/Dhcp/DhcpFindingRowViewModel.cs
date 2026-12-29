using AdMng.Core.Dhcp;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// One finding in words (docs/dev/n4-dhcp-read.md 3). Built in the language of the moment: a language switch builds the rows
/// again. <see cref="ToString"/> shows the kind only.
/// </summary>
public sealed class DhcpFindingRowViewModel
{
    internal DhcpFindingRowViewModel(DhcpFinding finding, ILocalizer localizer)
    {
        Finding = finding;
        SeverityText = localizer[L.Dhcp.SeverityKey(finding.Severity)];
        Text = Sentence(finding, localizer);
    }

    public DhcpFinding Finding { get; }

    public DhcpFindingKind Kind => Finding.Kind;

    public DhcpFindingSeverity Severity => Finding.Severity;

    public string SeverityText { get; }

    /// <summary>The finding in one sentence; on the server list it names the server.</summary>
    public string Text { get; }

    public override string ToString() => Kind.ToString();

    private static string Sentence(DhcpFinding finding, ILocalizer localizer)
    {
        if (finding.Kind is DhcpFindingKind.ServerNotAnswering or DhcpFindingKind.ServerWithoutComputer)
        {
            return localizer.Format(L.Dhcp.FindingKey(finding.Kind), finding.ServerName ?? string.Empty);
        }

        var scope = finding.ScopeName is { Length: > 0 } name
            ? localizer.Format(L.Dhcp.ScopeLabel, finding.ScopeId ?? string.Empty, name)
            : finding.ScopeId ?? string.Empty;
        var text = localizer.Format(
            L.Dhcp.FindingKey(finding.Kind),
            scope,
            DhcpDisplay.Percent(localizer, finding.Utilisation),
            DhcpDisplay.Number(localizer, finding.AddressesFree));
        return finding.ServerName is { Length: > 0 } server ? localizer.Format(L.Dhcp.OnServer, server, text) : text;
    }

    /// <summary>The most severe first, then by server and scope address.</summary>
    internal static IReadOnlyList<DhcpFindingRowViewModel> Order(IEnumerable<DhcpFinding> findings, ILocalizer localizer) =>
    [
        .. findings
            .OrderByDescending(finding => finding.Severity)
            .ThenBy(finding => finding.ServerName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(finding => finding.ScopeId, DhcpAddresses.Comparer)
            .Select(finding => new DhcpFindingRowViewModel(finding, localizer)),
    ];
}
