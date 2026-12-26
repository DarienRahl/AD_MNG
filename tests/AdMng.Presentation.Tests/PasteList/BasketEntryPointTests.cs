using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.PasteList;

/// <summary>
/// The entry points of "Paste a list" and the basket (docs/dev/p3-paste-list.md): <c>tools.pasteList</c>, <c>tools.basket</c>
/// and <c>object.addToBasket</c> of the main window (no shortcuts), "Add to basket" of the Find results, and what the two
/// windows offer around them.
/// </summary>
public sealed class BasketEntryPointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(B2Harness Harness, BasketService Basket, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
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
    public async Task TheCommands_HaveNoShortcut_AndNamesInBothLanguages()
    {
        var (harness, _, shell) = await ConnectedAsync();

        var add = shell.CommandPalette.Find("object.addToBasket")!;
        var paste = shell.CommandPalette.Find("tools.pasteList")!;
        var basket = shell.CommandPalette.Find("tools.basket")!;

        Assert.Equal(L.CommandCategories.Object, add.CategoryKey);
        Assert.All([paste, basket], d => Assert.Equal(L.CommandCategories.Tools, d.CategoryKey));
        Assert.All([add, paste, basket], d => Assert.Equal(string.Empty, d.Shortcut));
        Assert.Same(shell.AddToBasketCommand, add.Command);
        Assert.Same(shell.ShowPasteListCommand, paste.Command);
        Assert.Same(shell.ShowBasketCommand, basket.Command);
        Assert.Equal(["Add to basket", "Paste a list…", "Basket…"], new[] { add, paste, basket }.Select(d => harness.Localizer[d.TitleKey]));
        var polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal(["Dodaj do koszyka", "Wklej listę…", "Koszyk…"], new[] { add, paste, basket }.Select(d => polish[d.TitleKey]));
    }

    [Theory]
    [InlineData("pl-PL", "wklej liste", "tools.pasteList")]
    [InlineData("pl-PL", "koszyk", "tools.basket")]
    [InlineData("en-US", "add to basket", "object.addToBasket")]
    public async Task ThePalette_FindsTheCommands(string culture, string query, string id)
    {
        var (harness, _, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        // The palette offers what can run: "Add to basket" needs a selection.
        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == id);
    }

    [Fact]
    public async Task TheWindowCommands_OpenThroughTheDialogService()
    {
        var (harness, _, shell) = await ConnectedAsync();

        await shell.ShowPasteListCommand.ExecuteAsync(null);
        await shell.ShowBasketCommand.ExecuteAsync(null);

        Assert.Equal(["pasteList", "basket"], harness.Dialogs.Shown);
    }

    [Fact]
    public async Task AddToBasket_TakesTheSelectionInTheOrderOfTheList_AndSaysWhat()
    {
        var (harness, basket, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        var first = document.Items[0];
        var second = document.Items[1];
        document.SelectedItems = new ObservableCollection<object> { second, first };
        Assert.True(shell.AddToBasketCommand.CanExecute(null));

        await shell.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal([first.Dn, second.Dn], basket.Items.Select(i => i.DistinguishedName));
        var toast = Assert.Single(harness.Notifications.Items);
        Assert.Equal((NotificationSeverity.Success, "Added to the basket: 2."), toast);

        await shell.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal("Added to the basket: 0. Already in the basket: 2.", harness.Notifications.Items[^1].Message);
        Assert.Equal(2, basket.Count);
    }

    [Fact]
    public async Task AddToBasket_RefusesOtherKinds_AndCountsObjectsThatAreGone()
    {
        var (harness, basket, shell) = await ConnectedAsync();

        // An OU alone is nothing to add; together with a user it is counted as refused.
        await SelectAsync(shell, harness.Company.EmployeesOu, harness.Company.SalesOu);
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        await SelectAsync(shell, harness.Company.CompanyOu, harness.Company.EmployeesOu);
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski, harness.Company.LukaszWisniewski);
        await harness.Session.DeleteAsync(harness.Company.LukaszWisniewski, subtree: false, Token);

        await shell.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal(harness.Company.JanKowalski, Assert.Single(basket.Items).DistinguishedName);
        var (severity, message) = Assert.Single(harness.Notifications.Items);
        Assert.Equal(NotificationSeverity.Warning, severity);
        Assert.Equal("Added to the basket: 1. No longer found: 1.", message);
    }

    [Fact]
    public void TheFeedback_NamesEveryThingLeftOut()
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));

        var (message, attention) = BasketFeedback.Added(
            localizer, new BasketDnResult(new Core.PasteList.BasketAddResult(1, 2, 3, 4), 5), loading: 6);

        Assert.True(attention);
        Assert.Equal(
            "Added to the basket: 1. Already in the basket: 2. Not added, not a user, computer, group or contact: 3. No longer found: 5. "
            + "The basket holds at most 10000 objects; not added: 4. Rows still loading were not added: 6.",
            message);
    }

    [Fact]
    public async Task ADisconnectWhileTheObjectsAreRead_AddsNothing_AndSaysNothing()
    {
        var (harness, basket, shell) = await ConnectedAsync();
        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = async operation =>
        {
            if (operation.Kind == FakeOperationKind.Search)
            {
                reached.TrySetResult();
                await release.Task;
            }
        };

        var adding = shell.AddToBasketCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);
        await shell.DisconnectCommand.ExecuteAsync(null);
        release.SetResult();
        await adding;

        Assert.Equal(0, basket.Count);
        Assert.Empty(harness.Notifications.Items);
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        Assert.False(shell.ShowPasteListCommand.CanExecute(null));
        Assert.False(shell.ShowBasketCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithoutABasket_TheCommandsAreOff()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);

        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        Assert.False(shell.ShowPasteListCommand.CanExecute(null));
        Assert.False(shell.ShowBasketCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheFindResults_GoToTheBasket()
    {
        var harness = await B2Harness.CreateAsync();
        var basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        using var find = new Presentation.Dialogs.FindViewModel(harness.Services, null, basket);
        find.NameText = "Kowalski";
        await find.FindNowCommand.ExecuteAsync(null);
        Assert.True(find.IsBasketAvailable);
        Assert.False(find.AddToBasketCommand.CanExecute(null));

        find.Results.SelectedItems = new ObservableCollection<object> { find.Results.Items.Single(r => r.Dn == harness.Company.JanKowalski) };
        Assert.True(find.AddToBasketCommand.CanExecute(null));
        await find.AddToBasketCommand.ExecuteAsync(null);

        Assert.Equal(harness.Company.JanKowalski, Assert.Single(basket.Items).DistinguishedName);
        Assert.Equal("Added to the basket: 1.", find.Status.Current.Message);
    }

    [Fact]
    public async Task FindWithoutABasket_DoesNotOfferIt()
    {
        var harness = await B2Harness.CreateAsync();

        using var find = new Presentation.Dialogs.FindViewModel(harness.Services, null);

        Assert.False(find.IsBasketAvailable);
        Assert.False(find.AddToBasketCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheWindows_ShowTheBasketCount_AndTheirEmptyState_AndOpenEachOther()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var paste = bed.CreatePaste();
        using var basket = bed.CreateBasket();

        Assert.Equal("Basket (0)…", paste.BasketText);
        Assert.Equal("Paste a list or load a file. Its entries appear here.", paste.EmptyMessage);
        Assert.StartsWith("The basket is empty.", basket.EmptyMessage, StringComparison.Ordinal);
        Assert.False(basket.IsCopyAvailable);

        await PasteListTestBed.ChangeTextAsync(paste, "jan.kowalski");
        Assert.Empty(paste.EmptyMessage);
        await bed.AddToBasketAsync(bed.Jan);

        Assert.Equal("Basket (1)…", paste.BasketText);
        Assert.Empty(basket.EmptyMessage);
        Assert.True(basket.IsCopyAvailable);

        await paste.ShowBasketCommand.ExecuteAsync(null);
        await basket.ShowPasteListCommand.ExecuteAsync(null);

        Assert.Equal(["basket", "pasteList"], bed.Harness.Dialogs.Shown);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Koszyk (1)…", paste.BasketText);

        var closed = new List<bool?>();
        paste.CloseRequested += (_, result) => closed.Add(result);
        basket.CloseRequested += (_, result) => closed.Add(result);
        await paste.CloseCommand.ExecuteAsync(null);
        await basket.CloseCommand.ExecuteAsync(null);

        Assert.Equal([false, false], closed);
    }

    [Fact]
    public async Task TheFactory_CreatesBothWindows_OverTheConnectionsBasket()
    {
        var harness = await B2Harness.CreateAsync();

        Assert.Throws<InvalidOperationException>(() => harness.Factory.CreatePasteList());
        Assert.Throws<InvalidOperationException>(() => harness.Factory.CreateBasket());
    }
}
