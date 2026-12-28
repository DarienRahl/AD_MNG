using System.Collections.ObjectModel;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.Connections;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.PasteList;

/// <summary>
/// <em>Add to basket</em> of a list selection (docs/dev/p3-paste-list.md 6): offered only where it can do something, says why
/// it is off, counts what it left out - also the "Loading…" rows of a virtual list - and writes nothing to the directory.
/// </summary>
public sealed class AddToBasketSelectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(B2Harness Harness, BasketService Basket, ShellViewModel Shell)> ConnectedAsync()
    {
        var harness = await B2Harness.CreateAsync();
        var basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        var shell = harness.CreateShell(basket: basket);
        await shell.InitializeAsync();
        return (harness, basket, shell);
    }

    private static async Task SelectAsync(ShellViewModel shell, string containerDn, params string[] dns)
    {
        await shell.NavigateAsync(ListLocation.ForContainer(containerDn));
        var document = shell.SelectedDocument!;
        document.SelectedItems = new ObservableCollection<object>(dns.Select(d => (object)document.Items.Single(r => r.Dn == d)));
    }

    [Fact]
    public async Task ASelectionWithOtherKinds_AddsTheRest_SaysHowManyWereRefused_AndWritesNothing()
    {
        var (harness, basket, shell) = await ConnectedAsync();
        var anna = harness.Builder.AddUser("Anna", "Nowak", harness.Company.EmployeesOu);
        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.ItOu, harness.Company.SalesOu, anna);
        harness.Session.ClearOperations();

        await shell.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal(anna, Assert.Single(basket.Items).DistinguishedName);
        var (severity, message) = Assert.Single(harness.Notifications.Items);
        Assert.Equal(NotificationSeverity.Warning, severity);
        Assert.Equal("Added to the basket: 1. Not added, not a user, computer, group or contact: 2.", message);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task TheDisabledCommand_SaysWhy_AndTheReasonGoesWithASelection()
    {
        var (harness, _, shell) = await ConnectedAsync();
        var descriptor = shell.CommandPalette.Find("object.addToBasket")!;

        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.ItOu);

        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        Assert.Equal("Select users, computers, groups or contacts", descriptor.DisabledReason!(null));

        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);

        Assert.True(shell.AddToBasketCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.Equal(harness.Localizer[L.Errors.NotConnected], descriptor.DisabledReason!(null));
    }

    [Fact]
    public async Task ASelectionWithRowsStillLoading_AddsTheLoadedRows_AndSaysHowManyWereLeftOut()
    {
        var (harness, basket, shell) = await ConnectedAsync();
        var bulk = harness.Builder.AddOu("Masowe", harness.Company.CompanyOu);
        for (var i = 0; i < 120; i++)
        {
            harness.Builder.AddUser("Użytkownik", $"{i:0000}", bulk);
        }

        var document = shell.SelectedDocument!;
        document.VirtualThreshold = 50;
        document.VirtualPageSize = 10;
        await shell.NavigateAsync(ListLocation.ForContainer(bulk));
        Assert.True(document.IsVirtual);
        var rows = document.VirtualRows!;
        await B2Harness.WaitUntilAsync(() => Enumerable.Range(0, 10).All(i => rows.GetLoaded(i) is not null));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.VirtualListPage ? release.Task : Task.CompletedTask;
        List<ObjectRowViewModel> selected = [rows[1], rows[95], rows[3], rows[96]];
        Assert.Equal([false, true, false, true], selected.Select(r => r.IsPlaceholder));
        document.SelectedItem = selected[0];
        document.SelectedItems = selected;
        harness.Session.ClearOperations();

        await shell.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal([selected[0].Dn, selected[2].Dn], basket.Items.Select(i => i.DistinguishedName));
        Assert.Equal((NotificationSeverity.Warning, "Added to the basket: 2. Rows still loading were not added: 2."), harness.Notifications.Items[^1]);
        Assert.Empty(harness.Session.Writes);

        // Only rows that are still loading: there is nothing to add.
        document.SelectedItem = rows[95];
        document.SelectedItems = new List<ObjectRowViewModel> { rows[95], rows[96] };

        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        release.SetResult();
    }

    [Fact]
    public async Task FindResultsOfOrganizationalUnits_DoNotOfferIt()
    {
        var harness = await B2Harness.CreateAsync();
        var basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        using var find = new FindViewModel(harness.Services, null, basket);
        find.Kind = find.Kinds.Single(k => k.Value == FindKind.OrganizationalUnits);
        await find.FindNowCommand.ExecuteAsync(null);

        var row = find.Results.Items.Single(r => r.Dn == harness.Company.ItOu);
        find.Results.SelectedItems = new ObservableCollection<object> { row };

        Assert.False(find.AddToBasketCommand.CanExecute(null));
    }

    [Fact]
    public async Task ATabThatIsNotAnObjectList_DoesNotOfferIt()
    {
        var builder = new FakeDirectoryBuilder();
        var company = builder.AddSampleCompany();
        builder.AddSampleDns();
        await using var host = new ConnectionScopeHost(domains: [builder.Build()]);
        await using var window = host.CreateConnection();
        await window.ConnectAsync();
        var shell = window.Get<ShellViewModel>();
        await shell.InitializeAsync();
        await SelectAsync(shell, company.ItOu, company.JanKowalski);
        Assert.True(shell.AddToBasketCommand.CanExecute(null));

        await B2Harness.WaitUntilAsync(() => shell.ShowDnsZonesCommand.CanExecute(null));
        shell.ShowDnsZonesCommand.Execute(null);

        Assert.Null(shell.SelectedDocument);
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
    }
}
