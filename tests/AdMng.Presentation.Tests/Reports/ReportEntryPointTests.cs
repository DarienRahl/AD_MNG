using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.Audit;
using AdMng.Core.Csv;
using AdMng.Core.Model;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Reports;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Reports;

/// <summary>
/// The entry points of the report windows (docs/dev/p4-reports.md): <c>tools.largeGroups</c>, <c>tools.containerCounts</c>,
/// <c>object.containerCounts</c> (the one selected container), <c>tools.membershipReport</c> and
/// <c>object.membershipReport</c> (the users of the selection), with no shortcut, and what the windows need from their view
/// models.
/// </summary>
public sealed class ReportEntryPointTests
{
    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }

    private static async Task SelectAsync(ShellViewModel shell, string containerDn, params string[] dns)
    {
        await shell.NavigateAsync(ListLocation.ForContainer(containerDn));
        var document = shell.SelectedDocument!;
        document.SelectedItems = new ObservableCollection<object>(dns.Select(d => (object)document.Items.Single(r => r.Dn == d)));
    }

    [Fact]
    public async Task TheCommands_HaveNoShortcut_NamesInBothLanguages_AndTheirPlaces()
    {
        var (harness, shell) = await ConnectedAsync();
        var large = shell.CommandPalette.Find("tools.largeGroups")!;
        var counts = shell.CommandPalette.Find("tools.containerCounts")!;
        var selected = shell.CommandPalette.Find("object.containerCounts")!;

        Assert.All([large, counts, selected], d => Assert.Empty(d.Shortcut));
        Assert.Equal(L.CommandCategories.Tools, large.CategoryKey);
        Assert.Equal(L.CommandCategories.Tools, counts.CategoryKey);
        Assert.Equal(L.CommandCategories.Object, selected.CategoryKey);
        Assert.Equal("Large groups…", harness.Localizer[large.TitleKey]);
        Assert.Equal("Object counts…", harness.Localizer[counts.TitleKey]);
        Assert.Equal("Object counts of the selected container…", harness.Localizer[selected.TitleKey]);
        Assert.Equal("Object counts…", harness.Localizer[selected.MenuTitleKey!]);
        var polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Duże grupy…", polish[large.TitleKey]);
        Assert.Equal("Liczba obiektów…", polish[counts.TitleKey]);
        Assert.Equal("Liczba obiektów w zaznaczonym kontenerze…", polish[selected.TitleKey]);

        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("tools.accountReview") + 1, ids.IndexOf("tools.largeGroups"));
        Assert.Equal(ids.IndexOf("tools.largeGroups") + 1, ids.IndexOf("tools.containerCounts"));
        Assert.Equal(ids.IndexOf("object.extractMemberValues") + 1, ids.IndexOf("object.containerCounts"));
    }

    [Fact]
    public async Task TheMembershipCommands_HaveNoShortcut_NamesInBothLanguages_AndTheirPlaces()
    {
        var (harness, shell) = await ConnectedAsync();
        var tool = shell.CommandPalette.Find("tools.membershipReport")!;
        var selected = shell.CommandPalette.Find("object.membershipReport")!;

        Assert.All([tool, selected], d => Assert.Empty(d.Shortcut));
        Assert.Equal(L.CommandCategories.Tools, tool.CategoryKey);
        Assert.Equal(L.CommandCategories.Object, selected.CategoryKey);
        Assert.Equal("Membership of several users…", harness.Localizer[tool.TitleKey]);
        Assert.Equal("Membership report of the selected users…", harness.Localizer[selected.TitleKey]);
        Assert.Equal("Membership report…", harness.Localizer[selected.MenuTitleKey!]);
        var polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Członkostwo wielu użytkowników…", polish[tool.TitleKey]);
        Assert.Equal("Raport członkostwa zaznaczonych użytkowników…", polish[selected.TitleKey]);
        Assert.Equal("Raport członkostwa…", polish[selected.MenuTitleKey!]);

        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("tools.containerCounts") + 1, ids.IndexOf("tools.membershipReport"));
        Assert.Equal(ids.IndexOf("object.containerCounts") + 1, ids.IndexOf("object.membershipReport"));
    }

    [Fact]
    public async Task TheToolsCommand_OpensTheMembershipWindow_WithoutAUser()
    {
        var (harness, shell) = await ConnectedAsync();
        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);

        await shell.ShowMembershipReportCommand.ExecuteAsync(null);

        var start = Assert.Single(harness.Dialogs.MembershipStarts);
        Assert.Empty(start.Selection);
        Assert.Equal(0, start.LeftOut);

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.ShowMembershipReportCommand.CanExecute(null));
        Assert.Equal("Not connected to a domain.", shell.CommandPalette.Find("tools.membershipReport")!.DisabledReason!(null));
    }

    [Fact]
    public async Task TheCommandOfTheList_TakesTheUsersOfTheSelection_AndCountsTheRest()
    {
        var (harness, shell) = await ConnectedAsync();
        var descriptor = shell.CommandPalette.Find("object.membershipReport")!;

        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.ItOu);
        Assert.False(shell.ShowSelectedMembershipReportCommand.CanExecute(null));
        Assert.Equal("Select at least one user.", descriptor.DisabledReason!(null));

        // A group is no user; two users are the accounts, in the order of the list.
        await SelectAsync(shell, harness.Company.GroupsOu, harness.Company.GroupIt);
        Assert.False(shell.ShowSelectedMembershipReportCommand.CanExecute(null));

        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski, harness.Company.LukaszWisniewski);
        Assert.True(shell.ShowSelectedMembershipReportCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));
        await shell.ShowSelectedMembershipReportCommand.ExecuteAsync(null);

        var start = Assert.Single(harness.Dialogs.MembershipStarts);
        var shown = shell.SelectedDocument!.Items.Select(r => r.Dn).ToList();
        Assert.Equal(
            new[] { harness.Company.JanKowalski, harness.Company.LukaszWisniewski }.OrderBy(shown.IndexOf),
            start.Selection);
        Assert.Equal(0, start.LeftOut);
    }

    [Fact]
    public async Task TheToolsCommands_OpenTheirWindows_AndTheTreePassesItsContainer()
    {
        var (harness, shell) = await ConnectedAsync();

        await shell.ShowLargeGroupsCommand.ExecuteAsync(null);
        await shell.ShowContainerCountsCommand.ExecuteAsync(null);
        await shell.ShowContainerCountsCommand.ExecuteAsync(harness.Company.ItOu);

        Assert.Equal(["largeGroups", "containerCounts", "containerCounts"], harness.Dialogs.Shown);
        Assert.Equal([null, harness.Company.ItOu], harness.Dialogs.ContainerCountRequests);

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.ShowLargeGroupsCommand.CanExecute(null));
        Assert.False(shell.ShowContainerCountsCommand.CanExecute(null));
        Assert.Equal(
            "Not connected to a domain.",
            shell.CommandPalette.Find("tools.largeGroups")!.DisabledReason!(null));
    }

    [Fact]
    public async Task TheCommandOfTheList_IsForOneSelectedContainerOnly()
    {
        var (harness, shell) = await ConnectedAsync();
        var descriptor = shell.CommandPalette.Find("object.containerCounts")!;

        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);
        Assert.False(shell.ShowSelectedContainerCountsCommand.CanExecute(null));
        Assert.Equal("Select one organizational unit or container.", descriptor.DisabledReason!(null));

        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.ItOu, harness.Company.SalesOu);
        Assert.False(shell.ShowSelectedContainerCountsCommand.CanExecute(null));

        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.ItOu);
        Assert.True(shell.ShowSelectedContainerCountsCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));
        await shell.ShowSelectedContainerCountsCommand.ExecuteAsync(null);

        Assert.Equal([harness.Company.ItOu], harness.Dialogs.ContainerCountRequests);
    }

    [Fact]
    public async Task TheWindowOfAContainer_HasItPreset_AndReadsNothingByItself()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        using var window = bed.CreateContainers();

        window.StartAt(bed.Company.ItOu);

        Assert.Equal(bed.Company.ItOu, window.BaseDn);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", window.BaseText);
        Assert.False(window.HasResult);
        Assert.Empty(bed.Session.Operations);
        Assert.Equal("Read", window.EmptyActionText);

        // The domain itself is the whole domain, and nothing preset keeps the choice.
        window.StartAt(null);
        Assert.Equal(bed.Company.ItOu, window.BaseDn);
        window.StartAt(bed.Harness.Sessions.Current!.Info.DefaultNamingContext);
        Assert.Null(window.BaseDn);

        await window.ReadCommand.ExecuteAsync(null);
        Assert.Empty(window.EmptyActionText);
    }

    [Fact]
    public async Task TheFactory_BuildsTheThreeWindows_OverTheCurrentSession()
    {
        var harness = await B2Harness.CreateAsync();
        using var basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        var factory = new DialogViewModelFactory(
            harness.Services, harness.Engines, harness.Views, harness.AuditLog, new AuditLogExporter(new CsvCodec()), harness.PowerShell,
            harness.Theme, basket: basket);

        using var large = factory.CreateLargeGroups();
        using var counts = factory.CreateContainerCounts(harness.Company.ItOu);
        using var membership = factory.CreateMembershipReport(
            MembershipReportStart.ForSelection([(harness.Company.JanKowalski, ObjectKind.User)]));

        Assert.Equal("Large groups – contoso.test", large.WindowTitle);
        Assert.Equal("Object counts per OU – contoso.test", counts.WindowTitle);
        Assert.Equal(harness.Company.ItOu, counts.BaseDn);
        Assert.True(large.ReadCommand.CanExecute(null));
        Assert.Equal("Membership of several users", membership.WindowTitle);
        Assert.Equal([harness.Company.JanKowalski], membership.Accounts.Select(a => a.DistinguishedName));
        Assert.True(membership.ReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheRows_HavePicturesAndIndentation_AndRowCommandsNeedARow()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        using var large = bed.CreateLargeGroups();
        await large.ReadCommand.ExecuteAsync(null);

        Assert.False(large.PropertiesCommand.CanExecute(null));
        Assert.False(large.ShowInTreeCommand.CanExecute(null));
        large.SelectedItem = large.Rows.Single(r => r.Name == "GG_IT");
        Assert.True(large.PropertiesCommand.CanExecute(null));
        Assert.True(large.ShowInTreeCommand.CanExecute(null));
        Assert.Equal(ObjectIcon.Group, large.SelectedItem.Icon);
        Assert.Equal(ObjectIcon.GroupDistribution, large.Rows.Single(r => r.Name == "DL_Wszyscy").Icon);

        // Empty until counted.
        Assert.Null(large.SelectedItem.NestedTotal);
        await large.CountNestedCommand.ExecuteAsync(null);
        Assert.Equal(large.SelectedItem.Nested!.Total, large.SelectedItem.NestedTotal);
        Assert.Equal(large.SelectedItem.Nested.Users, large.SelectedItem.NestedUsers);

        using var counts = bed.CreateContainers();
        await counts.ReadCommand.ExecuteAsync(null);
        Assert.False(counts.ShowInTreeCommand.CanExecute(null));
        Assert.False(counts.ExtractValuesCommand.CanExecute(null));

        var domain = counts.Rows[0];
        Assert.Equal((ObjectIcon.Domain, 0d), (domain.Icon, domain.Indent));
        var it = counts.Rows.Single(r => r.DistinguishedName == bed.Company.ItOu);
        Assert.Equal((ObjectIcon.OrganizationalUnit, it.Depth * 16d), (it.Icon, it.Indent));
        Assert.True(it.Indent > 0);
        Assert.Equal(ObjectIcon.Container, counts.Rows.Single(r => r.Name == "Users").Icon);

        // The domain has no parent to be shown in; its values can be extracted.
        counts.SelectedItem = domain;
        Assert.False(counts.ShowInTreeCommand.CanExecute(null));
        Assert.True(counts.ExtractValuesCommand.CanExecute(null));
        counts.SelectedItem = it;
        Assert.True(counts.ShowInTreeCommand.CanExecute(null));
    }
}
