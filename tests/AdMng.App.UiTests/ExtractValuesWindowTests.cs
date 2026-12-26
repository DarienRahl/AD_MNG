using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.Filters;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// "Extract values" (docs/dev/p4-extract-values.md) through the real window over the fake directory: the sources, columns,
/// format with its live preview, copy, file, recipes and the entry points that open the window. The binding-error listener
/// of the host is part of every test; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ExtractValuesWindowTests
{
    private const string SalesMail =
        "bartlomiej.kozlowski@contoso.test; pawel.lewandowski@contoso.test; zaneta.szymanska@contoso.test";

    [Fact]
    public Task TheWindow_ReadsAContainer_ShowsTheLivePreview_AndCopies() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        await context.ConnectAsync();
        var window = await OpenAsync(context, ExtractValuesStart.ForContainer(context.Company.SalesOu));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
        Assert.Equal("Extract values – contoso.test", window.Title);

        // The source is the container; only its fields are shown.
        Assert.Equal(ExtractionSourceKind.Container, window.SourceKindBox.SelectedValue);
        Assert.True(window.ContainerPanel.IsVisible);
        Assert.False(window.SavedViewBox.IsVisible);
        Assert.False(window.GroupPanel.IsVisible);
        Assert.False(window.SelectionNote.IsVisible);
        Assert.False(window.SourceNote.IsVisible);
        Assert.Equal(viewModel.ContainerText, window.ContainerText.Text);
        Assert.Equal(Core.Directory.SearchScope.Subtree, window.ScopeBox.SelectedValue);
        Assert.True(window.UsersBox.IsChecked);
        Assert.True(window.EnabledOnlyBox.IsChecked);
        Assert.Equal(viewModel.QuickFilters.Count, UiWait.Descendants<ToggleButton>(window.QuickFilterList).Count());
        Assert.False(window.SavedFilterPanel.IsVisible);

        // Nothing read yet: nothing to copy or save.
        Assert.True(window.NotReadHint.IsVisible);
        Assert.True(window.NoColumnsText.IsVisible);
        Assert.False(window.CopyButton.IsEnabled);
        Assert.False(window.SaveFileButton.IsEnabled);
        Assert.False(window.CopyPartButton.IsVisible);
        Assert.True(window.ReadButton.IsDefault);
        Assert.True(window.CloseButton.IsCancel);
        Assert.Same(viewModel.ReadCommand, window.ReadButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.ReadButton.CancelCommand);
        Assert.Same(viewModel.SaveFileCommand, window.SaveFileButton.Command);

        // A suggested column, then an attribute typed into the list; one with several values can have a row each.
        ControlHost.Press(SuggestionButton(window, Attr.Mail));
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 1, "the e-mail column");
        window.AttributeBox.Text = Attr.Description;
        ControlHost.Press(window.AddColumnButton);
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 2, "the description column");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(window.AttributeBox.Text);
        Assert.False(window.NoColumnsText.IsVisible);
        Assert.Equal(2, window.ColumnsList.Items.Count);
        var each = Assert.Single(UiWait.Descendants<CheckBox>(window.ColumnsList), box => box.IsVisible);
        each.IsChecked = true;
        Assert.True(viewModel.Columns[1].OneRowPerValue);

        ControlHost.Press(RowButton(window, "Move up", 1));
        await UiWait.UntilAsync(() => viewModel.Columns[0].Attribute == Attr.Description, "the column moved up");
        await UiTestSupport.WaitForIdleAsync();
        ControlHost.Press(RowButton(window, "Remove", 0));
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 1, "the column was removed");

        // The read, then the preview of the list.
        ControlHost.Press(window.ReadButton);
        await UiWait.UntilAsync(
            () => viewModel.HasResult && !viewModel.IsReading && !viewModel.IsPreparing && window.PreviewBox.Text == SalesMail,
            "the preview of the list");
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.NotReadHint.IsVisible);
        Assert.True(window.CountsTextBlock.IsVisible);
        Assert.StartsWith("Objects: 3.", window.CountsTextBlock.Text, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Done, line.Kind);
        Assert.Equal(TextWrapping.Wrap, window.PreviewBox.TextWrapping);
        Assert.True(window.CopyButton.IsEnabled);
        Assert.True(window.SaveFileButton.IsEnabled);

        // The format changes the preview without a new read; each format shows its own settings.
        window.FormatBox.SelectedValue = ExtractionFormatKind.Lines;
        await UiWait.UntilAsync(() => window.PreviewBox.Text.Contains(Environment.NewLine, StringComparison.Ordinal), "one per line");
        window.FormatBox.SelectedValue = ExtractionFormatKind.Table;
        await UiWait.UntilAsync(() => window.PreviewBox.Text.StartsWith("E-Mail Address", StringComparison.Ordinal), "the table");
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.HeadersBox.IsVisible);
        Assert.Equal(TextWrapping.NoWrap, window.PreviewBox.TextWrapping);
        window.FormatBox.SelectedValue = ExtractionFormatKind.Csv;
        await UiWait.UntilAsync(() => window.CsvPanel.IsVisible && !viewModel.IsPreparing, "the CSV settings");
        Assert.False(window.HeadersBox.IsVisible);
        Assert.Equal(viewModel.CsvDelimiter, window.CsvDelimiterBox.SelectedValue);

        window.FormatBox.SelectedValue = ExtractionFormatKind.CustomList;
        await UiWait.UntilAsync(() => window.SeparatorPanel.IsVisible && window.FormatNote.IsVisible, "no separator yet");
        Assert.False(window.CopyButton.IsEnabled);
        window.SeparatorBox.Text = " | ";
        await UiWait.UntilAsync(() => !window.FormatNote.IsVisible && window.PreviewBox.Text.Contains(" | ", StringComparison.Ordinal), "the separator");

        // A key column makes it a table: a list says why it cannot be written.
        window.KeyColumnBox.SelectedValue = ExtractionKeyColumn.DistinguishedName;
        await UiWait.UntilAsync(() => window.FormatNote.IsVisible, "a list needs one column");
        window.KeyColumnBox.SelectedValue = ExtractionKeyColumn.None;
        await UiWait.UntilAsync(() => !window.FormatNote.IsVisible, "the list is back");

        // Batches: the whole list at once, or one part at a time.
        window.FormatBox.SelectedValue = ExtractionFormatKind.SemicolonList;
        window.BatchSizeBox.Text = "2";
        await UiWait.UntilAsync(() => window.CopyPartButton.IsVisible && window.CopyPartButton.IsEnabled, "the part button");
        Assert.Equal("Copy part 1 of 2", window.CopyPartButton.Content);
        ControlHost.Press(window.CopyButton);
        await UiWait.UntilAsync(() => clipboard.Text == SalesMail, "everything is copied");
        ControlHost.Press(window.CopyPartButton);
        await UiWait.UntilAsync(
            () => clipboard.Text == "bartlomiej.kozlowski@contoso.test; pawel.lewandowski@contoso.test", "the first part");
        await UiWait.UntilAsync(() => Equals(window.CopyPartButton.Content, "Copy part 2 of 2"), "the next part");

        // Another choice of what is read: the preview stays, nothing can be copied until it is read again.
        window.ContactsBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(viewModel.IsOutdated);
        Assert.False(window.CopyButton.IsEnabled);
        Assert.False(window.SaveFileButton.IsEnabled);
        Assert.Equal(PageStatusKind.Attention, line.Kind);
        Assert.NotEmpty(window.PreviewBox.Text);
        context.AssertHealthy();
    });

    [Fact]
    public Task EverySource_ShowsItsFields_AndTheChoicesSurviveALanguageSwitch() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var domain = context.Services.GetRequiredService<Presentation.Session.ISessionManager>().Current!.Info.DefaultNamingContext;
        var views = context.Services.GetRequiredService<ViewLibrary>();
        await views.SaveViewAsync(new SavedView { Id = "sales", Name = "Sprzedaż", BaseDn = SavedView.ToPortableDn(context.Company.SalesOu, domain) });
        var filters = context.Services.GetRequiredService<FilterLibrary>();
        await filters.SaveAsync(new SavedFilter
        {
            Id = "warszawa",
            Name = "Warszawa",
            Definition = FilterDefinition.Of(new FilterCondition(Attr.City, FilterOperator.Equals, "Warszawa")),
        });

        var window = await OpenAsync(context, ExtractValuesStart.ForSavedView("sales"));
        var viewModel = window.ViewModel;
        Assert.Equal(ExtractionSourceKind.SavedView, window.SourceKindBox.SelectedValue);
        Assert.True(window.SavedViewBox.IsVisible);
        Assert.Equal("sales", window.SavedViewBox.SelectedValue);
        Assert.False(window.ContainerPanel.IsVisible);
        Assert.True(window.SavedFilterPanel.IsVisible);
        var filter = Assert.Single(UiWait.Descendants<CheckBox>(window.SavedFilterList));
        filter.IsChecked = true;
        Assert.True(viewModel.SavedFilterChoices.Single().IsSelected);

        ControlHost.Press(SuggestionButton(window, Attr.Mail));
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 1, "the e-mail column");
        window.FormatBox.SelectedValue = ExtractionFormatKind.Table;
        window.KeyColumnBox.SelectedValue = ExtractionKeyColumn.SamAccountName;
        ControlHost.Press(window.ReadButton);
        await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsReading && !viewModel.IsPreparing, "the read");

        // Another language: the combo boxes get new items and keep what was chosen.
        var appearance = context.Services.GetRequiredService<AppearanceService>();
        try
        {
            await appearance.SetLanguageCommand.ExecuteAsync("pl");
            await UiTestSupport.WaitForIdleAsync(rounds: 4);
            Assert.Equal("Wyciągnij wartości – contoso.test", window.Title);
            Assert.Equal(ExtractionSourceKind.SavedView, window.SourceKindBox.SelectedValue);
            Assert.Equal("sales", window.SavedViewBox.SelectedValue);
            Assert.Equal(ExtractionFormatKind.Table, window.FormatBox.SelectedValue);
            Assert.Equal(ExtractionKeyColumn.SamAccountName, window.KeyColumnBox.SelectedValue);
            Assert.Equal("Adres e-mail", viewModel.Columns.Single().Header);
            Assert.False(viewModel.IsOutdated);
        }
        finally
        {
            await appearance.SetLanguageCommand.ExecuteAsync("en");
            await UiTestSupport.WaitForIdleAsync();
        }

        // The members of a group and a selection.
        window.SourceKindBox.SelectedValue = ExtractionSourceKind.Group;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.GroupPanel.IsVisible);
        Assert.False(window.SavedViewBox.IsVisible);
        Assert.True(window.SourceNote.IsVisible);
        Assert.True(window.NestedBox.IsChecked);
        Assert.Equal(viewModel.GroupText, window.GroupText.Text);
        Assert.Same(viewModel.PickGroupCommand, window.PickGroupButton.Command);

        window.SourceKindBox.SelectedValue = ExtractionSourceKind.Selection;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.SelectionNote.IsVisible);
        Assert.False(window.GroupPanel.IsVisible);
        Assert.False(window.SourceNote.IsVisible);
        Assert.True(viewModel.IsOutdated);
        context.AssertHealthy();
    });

    [Fact]
    public Task SaveToFile_WritesTheListThroughTheFileDialog() => WpfTestHost.RunAsync(async () =>
    {
        var files = new PreparedSaveDialog { NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-uitest-{Guid.NewGuid():N}.txt") };
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files)));
        await context.ConnectAsync();
        var window = await OpenAsync(context, ExtractValuesStart.ForContainer(context.Company.SalesOu));
        var viewModel = window.ViewModel;
        ControlHost.Press(SuggestionButton(window, Attr.Mail));
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 1, "the e-mail column");
        ControlHost.Press(window.ReadButton);
        await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsReading && !viewModel.IsPreparing, "the read");
        try
        {
            ControlHost.Press(window.SaveFileButton);
            await UiWait.UntilAsync(
                () => !viewModel.IsSaving && window.PageStatus.Message.Contains(Path.GetFileName(files.NextSavePath!), StringComparison.Ordinal),
                "the file was written");

            Assert.Equal(SalesMail + Environment.NewLine, await File.ReadAllTextAsync(files.NextSavePath!));
            Assert.EndsWith(".txt", files.LastSuggestedName, StringComparison.Ordinal);
            Assert.Equal(PageStatusKind.Done, window.PageStatus.Kind);
        }
        finally
        {
            File.Delete(files.NextSavePath!);
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task ARecipe_IsSaved_Applied_AndDeletedAfterAConfirmation() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = await OpenAsync(context, ExtractValuesStart.ForContainer(context.Company.SalesOu));
        var viewModel = window.ViewModel;
        Assert.False(window.ApplyRecipeButton.IsEnabled);
        Assert.False(window.DeleteRecipeButton.IsEnabled);
        ControlHost.Press(SuggestionButton(window, Attr.Mail));
        await UiWait.UntilAsync(() => viewModel.Columns.Count == 1, "the e-mail column");

        window.RecipeNameBox.Text = "Adresy sprzedaży";
        ControlHost.Press(window.SaveRecipeButton);
        await UiWait.UntilAsync(() => window.RecipesBox.Items.Count == 1 && viewModel.SelectedRecipeId is not null, "saved");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(viewModel.SelectedRecipeId, window.RecipesBox.SelectedValue);
        Assert.True(window.ApplyRecipeButton.IsEnabled);

        window.FormatBox.SelectedValue = ExtractionFormatKind.Lines;
        ControlHost.Press(window.ApplyRecipeButton);
        await UiWait.UntilAsync(() => viewModel.FormatKind == ExtractionFormatKind.SemicolonList, "the recipe was applied");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(ExtractionFormatKind.SemicolonList, window.FormatBox.SelectedValue);

        var confirm = UiWait.DriveModalAsync<MessageDialogWindow>(async dialog =>
        {
            ControlHost.Press(dialog.ConfirmButton);
            await UiTestSupport.WaitForIdleAsync();
        });
        ControlHost.Press(window.DeleteRecipeButton);
        await confirm;
        await UiWait.UntilAsync(() => window.RecipesBox.Items.Count == 0, "the recipe was deleted");
        Assert.False(window.DeleteRecipeButton.IsEnabled);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheEntryPoints_OpenTheWindowWithTheSourceOfTheirPlace() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var domain = context.Services.GetRequiredService<Presentation.Session.ISessionManager>().Current!.Info.DefaultNamingContext;
        var views = context.Services.GetRequiredService<ViewLibrary>();
        await views.SaveViewAsync(new SavedView { Id = "sales", Name = "Sprzedaż", BaseDn = SavedView.ToPortableDn(context.Company.SalesOu, domain) });
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.GroupsOu));
        await UiTestSupport.WaitForIdleAsync();
        var document = shell.SelectedDocument!;
        var list = main.SelectedListView!.ListControl;
        list.SelectedItem = document.Items.Single(r => r.Dn == context.Company.GroupIt);
        await UiTestSupport.WaitForIdleAsync();

        // The context menu of the list: the selection, and the members of the group selected. The Action menu has both too.
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var extract = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.extractValues");
        var members = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.extractMemberValues");
        Assert.Same(shell.ExtractValuesCommand, extract.Command);
        Assert.Equal("Extract values...", extract.Header);
        Assert.Same(shell.ExtractMemberValuesCommand, members.Command);
        Assert.Equal("Extract values from members...", members.Header);
        Assert.True(members.IsEnabled);
        menu.IsOpen = false;
        var actionMenu = AllMenuItems(main.MainMenu).Select(CommandMenu.GetId).ToList();
        Assert.Contains("object.extractValues", actionMenu);
        Assert.Contains("object.extractMemberValues", actionMenu);
        Assert.NotNull(shell.CommandPalette.Find("object.extractValues"));

        await shell.ExtractMemberValuesCommand.ExecuteAsync(null);
        var window = await OpenedAsync();
        Assert.Same(main, window.Owner);
        Assert.Equal(ExtractionSourceKind.Group, window.ViewModel.SourceKind);
        Assert.Equal(context.Company.GroupIt, window.ViewModel.GroupDn);
        Assert.True(window.GroupPanel.IsVisible);
        await CloseAsync(window);

        // A selection of several objects is the source as it is.
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.SalesOu));
        await UiTestSupport.WaitForIdleAsync();
        document = shell.SelectedDocument!;
        list = main.SelectedListView!.ListControl;
        foreach (var row in document.Items.Take(2))
        {
            list.SelectedItems.Add(row);
        }

        await UiTestSupport.WaitForIdleAsync();
        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));
        await shell.ExtractValuesCommand.ExecuteAsync(null);
        window = await OpenedAsync();
        Assert.Equal(ExtractionSourceKind.Selection, window.ViewModel.SourceKind);
        Assert.Equal(2, window.ViewModel.SelectionCount);
        Assert.Equal("Selected objects: 2", window.SelectionNote.Text);
        await CloseAsync(window);

        // The tree: a container, then a saved view.
        var container = TreeMenu.Create(shell.Tree.DomainNode!, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ExtractValuesCommand));
        container.Command.Execute(container.CommandParameter);
        window = await OpenedAsync();
        Assert.Equal(ExtractionSourceKind.Container, window.ViewModel.SourceKind);
        Assert.Equal(shell.Tree.DomainNode!.Dn, window.ViewModel.ContainerDn);
        await CloseAsync(window);

        var viewNode = shell.Tree.ViewsNode.Children.OfType<ViewNodeViewModel>().Single(n => n.SavedView?.Id == "sales");
        var view = TreeMenu.Create(viewNode, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ExtractValuesCommand));
        view.Command.Execute(view.CommandParameter);
        window = await OpenedAsync();
        Assert.Equal(ExtractionSourceKind.SavedView, window.ViewModel.SourceKind);
        Assert.Equal("sales", window.ViewModel.SelectedViewId);
        await CloseAsync(window);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<ExtractValuesWindow> OpenAsync(UiTestContext context, ExtractValuesStart start)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateExtractValues(start);
        var window = (ExtractValuesWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    /// <summary>The window a command of the main window opened.</summary>
    private static async Task<ExtractValuesWindow> OpenedAsync()
    {
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<ExtractValuesWindow>().Any(w => w.IsVisible), "the window");
        var window = Application.Current.Windows.OfType<ExtractValuesWindow>().Single(w => w.IsVisible);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static async Task CloseAsync(ExtractValuesWindow window)
    {
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => !Application.Current.Windows.OfType<ExtractValuesWindow>().Any(), "the window closed");
    }

    private static Button SuggestionButton(ExtractValuesWindow window, string attribute) =>
        UiWait.Descendants<Button>(window.SuggestedList)
            .Single(b => b.CommandParameter is Option<ExtractionColumn> { Value.Kind: ExtractionColumnKind.Attribute } option
                && option.Value.Attribute == attribute);

    /// <summary>The button of the given automation name in the row of a chosen column.</summary>
    private static Button RowButton(ExtractValuesWindow window, string name, int row) =>
        UiWait.Descendants<Button>(window.ColumnsList).Where(b => AutomationProperties.GetName(b) == name).ElementAt(row);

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

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret) => SetText(secret);
    }
}
