using AdMng.Core.Extraction;
using AdMng.Core.PasteList;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Reports;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// The read-only report windows of phase 4 (docs/dev/p4-reports.md): their entry points. Nothing here reads or writes: a
// window reads when the operator asks it to.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] ReportStateCommands =>
    [
        ShowLargeGroupsCommand, ShowContainerCountsCommand, ShowSelectedContainerCountsCommand, ShowMembershipReportCommand,
        ShowSelectedMembershipReportCommand,
    ];

    private bool CanShowContainerCounts(string? containerDn) => IsConnected;

    private bool CanShowSelectedContainerCounts() =>
        IsConnected && CurrentSelection is [{ IsContainer: true }] && SelectedRowsStillLoading() == 0;

    private bool CanShowSelectedMembershipReport() =>
        IsConnected && CurrentSelection.Any(r => BasketItem.TypeOf(r.Kind) == ExtractionObjectTypes.Users);

    /// <summary><em>Large groups…</em>: the window of this connection (an open one is activated).</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowLargeGroupsAsync() => IsConnected ? _dialogs.ShowLargeGroupsAsync() : Task.CompletedTask;

    /// <summary>
    /// <em>Object counts…</em>: the window of this connection (an open one is activated). The menu of a container of the
    /// tree passes its DN, which the window takes as the container to count; without one the window keeps its choice.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowContainerCounts))]
    private Task ShowContainerCountsAsync(string? containerDn) =>
        IsConnected ? _dialogs.ShowContainerCountsAsync(containerDn) : Task.CompletedTask;

    /// <summary><em>Object counts…</em> of the one container selected in the list.</summary>
    [RelayCommand(CanExecute = nameof(CanShowSelectedContainerCounts))]
    private Task ShowSelectedContainerCountsAsync() => CurrentSelection is [{ IsContainer: true } row]
        ? _dialogs.ShowContainerCountsAsync(row.Dn)
        : Task.CompletedTask;

    /// <summary><em>Membership of several users…</em>: the window of this connection, with no user of its own.</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowMembershipReportAsync() =>
        IsConnected ? _dialogs.ShowMembershipReportAsync(MembershipReportStart.Empty) : Task.CompletedTask;

    /// <summary>
    /// <em>Membership report…</em> of the selection: its users (objects of other kinds are counted as left out, the window
    /// says so); an open window gets them added. Selected rows that are still loading are left out, with a warning.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowSelectedMembershipReport))]
    private Task ShowSelectedMembershipReportAsync()
    {
        if (!CanShowSelectedMembershipReport())
        {
            return Task.CompletedTask;
        }

        var loading = SelectedRowsStillLoading();
        if (loading > 0)
        {
            _notifications.Show(NotificationSeverity.Warning, Localizer.Format(L.Reports.Membership.SkippedLoading, loading));
        }

        return _dialogs.ShowMembershipReportAsync(MembershipReportStart.ForSelection(OrderedSelection().Select(r => (r.Dn, r.Kind))));
    }

    /// <summary>The descriptors of the three windows (spliced into the palette with the tool windows, after the account review).</summary>
    private IEnumerable<CommandDescriptor> ReportToolCommandDescriptors() =>
    [
        new("tools.largeGroups", L.Reports.LargeGroups.Command, L.CommandCategories.Tools, string.Empty, ShowLargeGroupsCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
        new("tools.containerCounts", L.Reports.Containers.Command, L.CommandCategories.Tools, string.Empty, ShowContainerCountsCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
        new("tools.membershipReport", L.Reports.Membership.Command, L.CommandCategories.Tools, string.Empty, ShowMembershipReportCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
    ];

    /// <summary>The descriptors of the reports of the selection (spliced into the palette with the object commands).</summary>
    private IEnumerable<CommandDescriptor> ReportObjectCommandDescriptors() =>
    [
        new("object.containerCounts", L.Reports.Containers.SelectedCommand, L.CommandCategories.Object, string.Empty, ShowSelectedContainerCountsCommand)
        {
            MenuTitleKey = L.Reports.Containers.Command,
            DisabledReason = _ => !IsConnected ? Localizer[L.Errors.NotConnected]
                : CanShowSelectedContainerCounts() ? null
                : Localizer[L.Reports.Containers.SelectOneContainer],
        },
        new("object.membershipReport", L.Reports.Membership.SelectedCommand, L.CommandCategories.Object, string.Empty, ShowSelectedMembershipReportCommand)
        {
            MenuTitleKey = L.Reports.Membership.SelectedMenuCommand,
            DisabledReason = _ => !IsConnected ? Localizer[L.Errors.NotConnected]
                : CanShowSelectedMembershipReport() ? null
                : Localizer[L.Reports.Membership.SelectUsers],
        },
    ];
}
