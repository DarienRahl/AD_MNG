using System.Windows;
using AdMng.App.Reports;
using AdMng.Presentation.Reports;

namespace AdMng.App.Services;

/// <summary>The read-only report windows of phase 4 (docs/dev/p4-reports.md): one of each per connection window.</summary>
public sealed partial class ToolWindows
{
    /// <summary>Singleton key of the large groups window (one per connection window: it reads that connection's domain).</summary>
    public const string LargeGroupsKey = "tools:large-groups";

    /// <summary>Singleton key of the object counts window (one per connection window).</summary>
    public const string ContainerCountsKey = "tools:container-counts";

    /// <summary>Singleton key of the membership report window (one per connection window).</summary>
    public const string MembershipReportKey = "tools:membership-report";

    /// <summary>"Large groups…" (modeless; an open one is activated).</summary>
    public Window ShowLargeGroups() => ShowSingleton(LargeGroupsKey, () => Factory.CreateLargeGroups());

    /// <summary>
    /// "Object counts…" (modeless; an open one is activated). <paramref name="containerDn"/>: the container to count, preset
    /// in the window (also in an open one); null keeps the window's choice.
    /// </summary>
    public Window ShowContainerCounts(string? containerDn = null)
    {
        var window = ShowSingleton(ContainerCountsKey, () => Factory.CreateContainerCounts(containerDn));
        if (containerDn is not null && window is ContainerCountsWindow { ViewModel: { IsDisposed: false } open })
        {
            open.StartAt(containerDn);
        }

        return window;
    }

    /// <summary>
    /// "Membership of several users…" and "Membership report…" (modeless; an open one is activated). The users of
    /// <paramref name="start"/> are listed in the window - added to an open one, whose result then waits for a new read.
    /// </summary>
    public Window ShowMembershipReport(MembershipReportStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        var created = _windows.FindOpen(MembershipReportKey) is null;
        var window = ShowSingleton(MembershipReportKey, () => Factory.CreateMembershipReport(start));
        if (!created && (start.Selection.Count > 0 || start.LeftOut > 0)
            && window is MembershipReportWindow { ViewModel: { IsDisposed: false } open })
        {
            open.AddAccounts(start);
        }

        return window;
    }
}
