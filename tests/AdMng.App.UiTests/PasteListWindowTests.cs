using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.PasteList;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// "Paste a list" and the basket (docs/dev/p3-paste-list.md) through the real windows over the fake directory: the list, the
/// column of a table, the rows with their candidates, what goes to the basket, the basket with its hand-offs, and the entry
/// points. The binding-error listener of the host is part of every test; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class PasteListWindowTests
{
    [Fact]
    public Task TheRows_ShowFoundSeveralAndNotFound_AndTheChosenGoToTheBasket() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new TableClipboard();
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        await context.ConnectAsync();
        AddNamesake(context);
        var window = await OpenPasteAsync(context);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Equal("Paste a list – contoso.test", window.Title);
        Assert.True(window.RowsEmptyState.IsVisible);
        Assert.False(window.FindButton.IsEnabled);
        Assert.False(window.AddButton.IsEnabled);
        Assert.False(window.CopyNotFoundButton.IsEnabled);
        Assert.False(window.TablePanel.IsVisible);
        Assert.False(window.NotesHost.IsVisible);
        Assert.Equal("Basket (0)…", window.BasketButton.Content);
        Assert.True(window.FindButton.IsDefault);
        Assert.True(window.CloseButton.IsCancel);

        window.ListText.Text = "jan.kowalski@contoso.test\nJan Kowalski\nnie.ma.takiego";
        await viewModel.PendingRead;
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.RowsEmptyState.IsVisible);
        Assert.Equal(3, window.RowsList.Items.Count);
        Assert.True(window.FindButton.IsEnabled);
        Assert.Equal([StatusPillKind.Unknown, StatusPillKind.Unknown, StatusPillKind.Unknown], Enumerable.Range(0, 3).Select(i => Pill(window, i).Kind));

        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(
            () => !viewModel.IsFinding && viewModel.Rows[2].State == PasteListRowState.NotFound, "the entries were looked up");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal([StatusPillKind.Ok, StatusPillKind.Attention, StatusPillKind.Error], Enumerable.Range(0, 3).Select(i => Pill(window, i).Kind));
        Assert.Equal("Several matches", Pill(window, 1).Text);

        // The ambiguous row: two candidates with check boxes, none checked, one the same object as the first row.
        var boxes = Boxes(window, 1);
        Assert.Equal(2, boxes.Count);
        Assert.All(boxes, box => Assert.False(box.IsChecked));
        // Namesakes: a screen reader must tell their check boxes apart.
        Assert.Equal(
            ["Jan Kowalski, User, jan.kowalski, contoso.test/Firma/Pracownicy/IT", "Jan Kowalski, User, jan.kowalski2, contoso.test/Firma/Poczta"],
            boxes.Select(AutomationProperties.GetName).Order(StringComparer.Ordinal));
        Assert.Contains(UiWait.Descendants<TextBlock>(Row(window, 1)), t => t.IsVisible && t.Text == "Same object as row 1");
        Assert.Contains(UiWait.Descendants<TextBlock>(Row(window, 0)), t => t.IsVisible && t.Text == "jan.kowalski");
        Assert.Empty(Boxes(window, 0));
        Assert.Empty(Boxes(window, 2));

        ControlHost.Press(window.AddButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(PageStatusKind.Attention, line.Kind);
        Assert.Equal("Added to the basket: 1. Ambiguous entries without a choice: 1.", line.Message);
        Assert.Equal("Basket (1)…", window.BasketButton.Content);

        var namesake = Assert.Single(boxes, box => ((PasteListCandidateViewModel)box.DataContext).LogonName == "jan.kowalski2");
        namesake.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        ControlHost.Press(window.AddButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Added to the basket: 1. Already in the basket: 1.", line.Message);
        Assert.Equal("Basket (2)…", window.BasketButton.Content);

        ControlHost.Press(window.CopyNotFoundButton);
        await UiWait.UntilAsync(() => clipboard.Text == "nie.ma.takiego", "the entries not found were copied");

        // The basket button opens the basket window of this connection.
        ControlHost.Press(window.BasketButton);
        var basket = await OpenedAsync<BasketWindow>();
        Assert.Equal(2, basket.ItemsList.Items.Count);
        context.AssertHealthy();
    });

    [Fact]
    public Task APastedTable_ShowsItsColumns_AndAFileReplacesTheText() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new TableClipboard
        {
            Table = "Imię i nazwisko\tNazwa logowania\tE-mail\nJan Kowalski\tjan.kowalski\tjan.kowalski@contoso.test\n"
                + "Łukasz Wiśniewski\tlukasz.wisniewski\tlukasz.wisniewski@contoso.test",
        };
        var files = new PreparedSaveDialog { NextOpenPath = Path.Combine(Path.GetTempPath(), $"admng-uitest-{Guid.NewGuid():N}.txt") };
        await using var context = await UiTestContext.CreateAsync(configure: services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard));
            services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files));
        });
        await context.ConnectAsync();
        var window = await OpenPasteAsync(context);
        var viewModel = window.ViewModel;

        ControlHost.Press(window.PasteButton);
        await UiWait.UntilAsync(() => viewModel.Rows.Count == 2, "the clipboard was read");
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.TablePanel.IsVisible);
        Assert.Equal(["Every cell", "Imię i nazwisko", "Nazwa logowania", "E-mail"], window.ColumnBox.Items.Cast<object>().Select(TextOf));
        Assert.Equal(1, window.ColumnBox.SelectedValue);
        Assert.True(window.HeaderBox.IsChecked);

        window.ColumnBox.SelectedValue = 2;
        await UiWait.UntilAsync(() => viewModel.Rows.Count == 2 && viewModel.Rows[0].EntryText.Contains('@'), "the e-mail column");
        window.HeaderBox.IsChecked = false;
        await UiWait.UntilAsync(() => viewModel.Rows.Count == 3, "the header line is an entry");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, window.ColumnBox.SelectedValue);

        window.ContentBox.SelectedValue = ListContent.Mail;
        window.ComputersBox.IsChecked = false;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(ListContent.Mail, viewModel.Content);
        Assert.False(viewModel.IncludeComputers);

        // Another language: the combo boxes get new items and keep what was chosen.
        var appearance = context.Services.GetRequiredService<AdMng.App.Services.AppearanceService>();
        try
        {
            await appearance.SetLanguageCommand.ExecuteAsync("pl");
            await UiTestSupport.WaitForIdleAsync(rounds: 4);
            Assert.Equal("Wklej listę – contoso.test", window.Title);
            Assert.Equal(ListContent.Mail, window.ContentBox.SelectedValue);
            Assert.Equal(2, window.ColumnBox.SelectedValue);
            Assert.Equal("Koszyk (0)…", window.BasketButton.Content);
        }
        finally
        {
            await appearance.SetLanguageCommand.ExecuteAsync("en");
            await UiTestSupport.WaitForIdleAsync();
        }

        try
        {
            await File.WriteAllTextAsync(files.NextOpenPath!, "jan.kowalski", TestContext.Current.CancellationToken);
            ControlHost.Press(window.LoadFileButton);
            await UiWait.UntilAsync(() => viewModel.FileName is not null && viewModel.Rows.Count == 1, "the file was read");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Empty(window.ListText.Text);
            Assert.True(window.FileNoteText.IsVisible);
            Assert.Contains(Path.GetFileName(files.NextOpenPath!), window.FileNoteText.Text, StringComparison.Ordinal);
            Assert.False(window.TablePanel.IsVisible);
        }
        finally
        {
            File.Delete(files.NextOpenPath!);
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task TheBasket_ListsRemovesCopiesHandsOverAndClears() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new TableClipboard();
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        await context.ConnectAsync();
        var basket = context.Services.GetRequiredService<BasketService>();
        var window = await OpenBasketAsync(context);
        var viewModel = window.ViewModel;

        Assert.Equal("Basket – contoso.test", window.Title);
        Assert.True(window.ItemsEmptyState.IsVisible);
        Assert.False(window.CopyButton.IsEnabled);
        Assert.False(window.ClearButton.IsEnabled);
        Assert.False(window.EditButton.IsEnabled);
        Assert.False(window.MailButton.IsEnabled);
        Assert.True(window.CloseButton.IsCancel);

        await basket.AddAsync(
            [context.Company.JanKowalski, context.Company.LukaszWisniewski, context.Company.GroupIt], TestContext.Current.CancellationToken);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.ItemsEmptyState.IsVisible);
        Assert.Equal(3, window.ItemsList.Items.Count);
        Assert.Equal("Objects in the basket: 3. Users: 2, Groups: 1.", window.PageStatus.Message);
        Assert.True(window.CopyButton.IsEnabled);
        Assert.True(window.EditButton.IsEnabled);
        Assert.True(window.MailButton.IsEnabled);
        Assert.Same(viewModel.ShowMailAddressesCommand, window.MailButton.Command);
        Assert.False(window.RemoveButton.IsEnabled);

        // The copy menu of the window.
        var menu = window.CopyButton.ContextMenu!;
        ControlHost.Press(window.CopyButton);
        await UiWait.UntilAsync(() => menu.IsOpen, "the copy menu opened");
        var copyLogon = menu.Items.OfType<MenuItem>().Single(i => Equals(i.CommandParameter, AdMng.Presentation.Shell.CopyFormat.SamAccountName));
        Assert.True(copyLogon.IsEnabled);
        copyLogon.Command.Execute(copyLogon.CommandParameter);
        menu.IsOpen = false;
        await UiWait.UntilAsync(() => clipboard.Text is not null, "the logon names were copied");
        Assert.Contains("jan.kowalski", clipboard.Text!, StringComparison.Ordinal);
        Assert.Contains("GG_IT", clipboard.Text!, StringComparison.Ordinal);

        // Remove the selection.
        var group = viewModel.Items.Single(r => r.Item.Kind == AdMng.Core.Model.ObjectKind.Group);
        window.ItemsList.SelectedItems.Add(group);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.RemoveButton.IsEnabled);
        ControlHost.Press(window.RemoveButton);
        await UiWait.UntilAsync(() => window.ItemsList.Items.Count == 2, "the group was removed");

        // Change many: the objects are read again and become the targets of the batch editor.
        ControlHost.Press(window.EditButton);
        var batch = await OpenedAsync<BatchEditorWindow>();
        Assert.Equal(2, batch.ViewModel.TargetCount);
        batch.Close();
        await UiWait.UntilAsync(() => !Application.Current.Windows.OfType<BatchEditorWindow>().Any(), "the batch editor closed");

        // Extract values: the objects are the selection of the window.
        ControlHost.Press(window.ExtractButton);
        var extract = await OpenedAsync<ExtractValuesWindow>();
        Assert.Equal(2, extract.ViewModel.SelectionCount);
        extract.Close();
        await UiWait.UntilAsync(() => !Application.Current.Windows.OfType<ExtractValuesWindow>().Any(), "the extraction window closed");

        // Clear asks first.
        var confirm = UiWait.DriveModalAsync<MessageDialogWindow>(async dialog =>
        {
            ControlHost.Press(dialog.ConfirmButton);
            await UiTestSupport.WaitForIdleAsync();
        });
        ControlHost.Press(window.ClearButton);
        await confirm;
        await UiWait.UntilAsync(() => window.ItemsList.Items.Count == 0, "the basket was cleared");
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.ItemsEmptyState.IsVisible);
        Assert.False(window.ClearButton.IsEnabled);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheEntryPoints_AddTheSelection_AndOpenOneWindowEach() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var basket = context.Services.GetRequiredService<BasketService>();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.SalesOu));
        await UiTestSupport.WaitForIdleAsync();
        var document = shell.SelectedDocument!;
        var list = main.SelectedListView!.ListControl;
        Assert.False(shell.AddToBasketCommand.CanExecute(null));
        foreach (var row in document.Items.Take(2))
        {
            list.SelectedItems.Add(row);
        }

        await UiTestSupport.WaitForIdleAsync();

        // The context menu of the list, the Action menu, the Tools menu and the palette.
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var add = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.addToBasket");
        Assert.Same(shell.AddToBasketCommand, add.Command);
        Assert.Equal("Add to basket", add.Header);
        Assert.True(add.IsEnabled);
        menu.IsOpen = false;
        var mainMenu = AllMenuItems(main.MainMenu).Select(CommandMenu.GetId).ToList();
        Assert.Contains("object.addToBasket", mainMenu);
        Assert.Contains("tools.pasteList", mainMenu);
        Assert.Contains("tools.basket", mainMenu);
        Assert.NotNull(shell.CommandPalette.Find("tools.pasteList"));
        Assert.NotNull(shell.CommandPalette.Find("tools.basket"));

        await shell.AddToBasketCommand.ExecuteAsync(null);
        Assert.Equal(2, basket.Count);

        // One paste list window and one basket window per connection window, owned by it.
        await shell.ShowBasketCommand.ExecuteAsync(null);
        var basketWindow = await OpenedAsync<BasketWindow>();
        Assert.Same(main, basketWindow.Owner);
        Assert.Equal(2, basketWindow.ItemsList.Items.Count);
        await shell.ShowBasketCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Single(Application.Current.Windows.OfType<BasketWindow>());
        ControlHost.Press(basketWindow.PasteListButton);
        var paste = await OpenedAsync<PasteListWindow>();
        Assert.Same(main, paste.Owner);
        await shell.ShowPasteListCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Single(Application.Current.Windows.OfType<PasteListWindow>());
        context.AssertHealthy();
    });

    [Fact]
    public Task TheResultsOfFind_GoToTheBasket() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var basket = context.Services.GetRequiredService<BasketService>();
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateFind(null);
        var window = (FindWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        viewModel.NameText = "Kowalski";
        await viewModel.FindNowCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => viewModel.Results.Items.Count > 0, "the results");
        await UiTestSupport.WaitForIdleAsync();

        var list = window.ResultsView.ListControl;
        var item = Assert.Single(list.ContextMenu!.Items.OfType<MenuItem>(), i => ReferenceEquals(i.Command, viewModel.AddToBasketCommand));
        Assert.Equal("Add to basket", item.Header);
        Assert.False(viewModel.AddToBasketCommand.CanExecute(null));
        list.SelectedItem = viewModel.Results.Items.Single(r => r.Dn == context.Company.JanKowalski);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(viewModel.AddToBasketCommand.CanExecute(null));

        await viewModel.AddToBasketCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(context.Company.JanKowalski, Assert.Single(basket.Items).DistinguishedName);
        Assert.Equal("Added to the basket: 1.", viewModel.Status.Current.Message);

        // Organizational units cannot go to the basket: their results do not offer it.
        viewModel.ClearAllCommand.Execute(null);
        viewModel.Kind = viewModel.Kinds.Single(k => k.Value == FindKind.OrganizationalUnits);
        await viewModel.FindNowCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => viewModel.Results.Items.Any(r => r.Dn == context.Company.ItOu), "the organizational units");
        list.SelectedItem = viewModel.Results.Items.Single(r => r.Dn == context.Company.ItOu);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(viewModel.AddToBasketCommand.CanExecute(null));
        list.ContextMenu.PlacementTarget = list;
        list.ContextMenu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(item.IsEnabled);
        list.ContextMenu.IsOpen = false;
        context.AssertHealthy();
    });

    [Fact]
    public Task AddToBasket_IsOnOnlyForBasketObjects_SaysWhy_AndWritesNothing() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var anna = context.Directory.AddUser("Anna", "Nowak", context.Company.EmployeesOu);
        await context.ConnectAsync();
        var basket = context.Services.GetRequiredService<BasketService>();
        var toasts = context.Services.GetRequiredService<NotificationService>().Toasts;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.EmployeesOu));
        await UiTestSupport.WaitForIdleAsync();
        var list = main.SelectedListView!.ListControl;
        var document = shell.SelectedDocument!;
        ObjectRowViewModel RowOf(string dn) => document.Items.Single(r => r.Dn == dn);
        // The Action menu's item is asked through its command: while its submenu is closed, WPF reports it as enabled.
        var actionItem = Assert.Single(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.addToBasket");
        Assert.Same(shell.AddToBasketCommand, actionItem.Command);

        // Organizational units only: off in both menus, and the item of the context menu says why.
        list.SelectedItems.Add(RowOf(context.Company.ItOu));
        list.SelectedItems.Add(RowOf(context.Company.SalesOu));
        await UiTestSupport.WaitForIdleAsync();
        var add = await OpenContextMenuItemAsync(list, "object.addToBasket");
        Assert.False(add.IsEnabled);
        Assert.False(actionItem.Command.CanExecute(actionItem.CommandParameter));
        Assert.Equal("Select users, computers, groups or contacts", add.ToolTip);
        Assert.True(ToolTipService.GetShowOnDisabled(add));
        list.ContextMenu!.IsOpen = false;

        // With a user: on. The OUs are counted as not added, nothing is written.
        list.SelectedItems.Add(RowOf(anna));
        await UiTestSupport.WaitForIdleAsync();
        add = await OpenContextMenuItemAsync(list, "object.addToBasket");
        Assert.True(add.IsEnabled);
        Assert.True(actionItem.Command.CanExecute(actionItem.CommandParameter));
        Assert.Null(add.ToolTip);
        context.Directory.Session.ClearOperations();
        add.Command.Execute(add.CommandParameter);
        list.ContextMenu!.IsOpen = false;
        const string Said = "Added to the basket: 1. Not added, not a user, computer, group or contact: 2.";
        await UiWait.UntilAsync(() => toasts.Any(t => t.Message == Said), "the toast of Add to basket");
        Assert.Equal(anna, Assert.Single(basket.Items).DistinguishedName);
        Assert.Empty(context.Directory.Session.Writes);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<MenuItem> OpenContextMenuItemAsync(ListView list, string commandId)
    {
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        return Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == commandId);
    }

    /// <summary>A second user of the same name, so that the name matches two objects.</summary>
    private static void AddNamesake(UiTestContext context)
    {
        var ou = context.Directory.AddOu("Poczta", context.Company.CompanyOu);
        context.Directory.AddUser("Jan", "Kowalski", ou, new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "jan.kowalski2",
            [Attr.UserPrincipalName] = "jan.kowalski2@contoso.test",
        });
    }

    private static async Task<PasteListWindow> OpenPasteAsync(UiTestContext context)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreatePasteList();
        var window = (PasteListWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static async Task<BasketWindow> OpenBasketAsync(UiTestContext context)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateBasket();
        var window = (BasketWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static async Task<TWindow> OpenedAsync<TWindow>()
        where TWindow : Window
    {
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<TWindow>().Any(w => w.IsVisible), typeof(TWindow).Name);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return Application.Current.Windows.OfType<TWindow>().Single(w => w.IsVisible);
    }

    private static ListViewItem Row(PasteListWindow window, int index)
    {
        window.RowsList.UpdateLayout();
        return Assert.IsType<ListViewItem>(window.RowsList.ItemContainerGenerator.ContainerFromIndex(index));
    }

    private static StatusPill Pill(PasteListWindow window, int index) => Assert.Single(UiWait.Descendants<StatusPill>(Row(window, index)));

    private static List<CheckBox> Boxes(PasteListWindow window, int index) =>
        [.. UiWait.Descendants<CheckBox>(Row(window, index)).Where(b => b.IsVisible)];

    private static string TextOf(object item) => ((AdMng.Presentation.Infrastructure.Option<int>)item).Text;

    private static IEnumerable<MenuItem> AllMenuItems(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item))
            {
                yield return child;
            }
        }
    }

    /// <summary>A clipboard that offers a table and records what is put on it.</summary>
    private sealed class TableClipboard : IClipboardService
    {
        public string? Table { get; set; }

        public string? Text { get; private set; }

        public ClipboardContent? ReadTable() => Table is null ? null : new ClipboardContent(null, null, null, Table);

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret) => SetText(secret);
    }
}
