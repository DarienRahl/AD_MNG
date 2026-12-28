using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Directory;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// Saved queries in the tree (docs/dev/p4-saved-queries.md): the folder template, the description of a query as its tool
/// tip, the context menus, the File menu, the name prompt and the preview of an import.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SavedQueriesUiTests
{
    [Fact]
    public Task TheTree_ShowsFoldersAndQueries_WithTheDescriptionAsToolTip() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("en");
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var tree = main.Shell.Tree;
        var (folder, query) = await AddSampleAsync(context);

        tree.ExpandQueryFolder(folder.Id);
        await UiWait.UntilAsync(() => Header(main, tree.FindViewNode(query.Id)) is not null, "the query's tree item");

        var root = Header(main, tree.SavedQueriesNode)!;
        Assert.Equal("Saved queries", root.Text);
        Assert.Equal(FontWeights.SemiBold, root.FontWeight);
        var folderName = Header(main, tree.FindQueryFolderNode(folder.Id))!;
        Assert.Equal("Konta_2024", folderName.Text);
        Assert.Equal(FontWeights.Normal, folderName.FontWeight);
        var queryName = Header(main, tree.FindViewNode(query.Id))!;
        Assert.Equal("Disabled accounts", queryName.Text);
        Assert.Equal("Accounts to review", ((FrameworkElement)queryName.Parent).ToolTip);
        Assert.Equal("Accounts to review", AutomationProperties.GetHelpText(ItemOf(main, tree.FindViewNode(query.Id))!));
        context.AssertHealthy();
    });

    [Fact]
    public Task TheTreeMenus_OfSavedQueries_OfferTheirActions_AndEscapeUnderscores() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("en");
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var shell = main.Shell;
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var (folder, query) = await AddSampleAsync(context);
        var other = views.QueryFolders.Single(f => f.Name == "Archiwum");
        var view = new SavedView { Name = "My view", Filter = "(objectClass=group)" };
        await views.SaveViewAsync(view);
        await UiWait.UntilAsync(() => shell.Tree.FindViewNode(view.Id) is not null && shell.Tree.FindViewNode(query.Id) is not null, "the views in the tree");

        List<MenuItem> Menu(TreeNodeViewModel node) => [.. TreeMenu.Create(node, shell, views, dialogs).OfType<MenuItem>()];

        // The root: new query and folder, the XML files, and all views as before.
        var root = Menu(shell.Tree.SavedQueriesNode);
        await UiTestSupport.WaitForIdleAsync();
        System.Windows.Input.ICommand[] rootCommands =
        [
            shell.NewQueryCommand, shell.NewQueryFolderCommand, shell.ImportSavedQueriesCommand, shell.ExportSavedQueriesCommand,
            shell.ImportViewsCommand, shell.ExportViewsCommand,
        ];
        Assert.Equal(rootCommands, root.Select(i => i.Command));
        Assert.Equal(["New query…", "New folder…", "Import from XML…", "Export to XML…", "Import views...", "Export views..."], root.Select(i => (string)i.Header));

        // A folder: also rename, move and delete; no views of the whole program. "_" in a name is no access key.
        var folderMenu = Menu(shell.Tree.FindQueryFolderNode(folder.Id)!);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(["New query…", "New folder…", "Rename…", "Move to", "Delete folder…", "Import from XML…", "Export to XML…"], folderMenu.Select(i => (string)i.Header));
        var move = folderMenu[3];
        Assert.True(move.IsEnabled);
        Assert.Equal(["Archiwum"], move.Items.OfType<MenuItem>().Select(i => (string)i.Header));
        var archiveMove = Menu(shell.Tree.FindQueryFolderNode(other.Id)!)[3];
        Assert.Equal(["Konta__2024"], archiveMove.Items.OfType<MenuItem>().Select(i => (string)i.Header));

        // A query keeps the view's actions, in the words of a query, and offers rename, move and export after them.
        var queryMenu = Menu(shell.Tree.FindViewNode(query.Id)!);
        await UiTestSupport.WaitForIdleAsync();
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        string[] queryActions =
        [
            L.Extraction.Command, L.SavedQueries.EditCommand, L.SavedQueries.DeleteCommand, L.Common.MoveUp, L.Common.MoveDown,
            L.SavedQueries.RenameCommand, L.SavedQueries.MoveToMenu, L.SavedQueries.ExportMenu,
        ];
        Assert.Equal(queryActions.Select(key => localizer[key]), queryMenu.Select(i => (string)i.Header));
        Assert.Equal(["Views", "Saved queries", "Archiwum"], queryMenu[6].Items.OfType<MenuItem>().Select(i => (string)i.Header));

        // A view under Views keeps its words; it can move into Saved queries.
        var viewMenu = Menu(shell.Tree.FindViewNode(view.Id)!);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Edit view...", (string)viewMenu[1].Header);
        Assert.Equal(["Saved queries", "Archiwum", "Konta__2024"], viewMenu[6].Items.OfType<MenuItem>().Select(i => (string)i.Header));

        // Moving through the menu item moves the query.
        var target = queryMenu[6].Items.OfType<MenuItem>().Single(i => (string)i.Header == "Archiwum");
        Assert.Same(shell.MoveQueryCommand, target.Command);
        target.Command.Execute(target.CommandParameter);
        await UiWait.UntilAsync(() => views.FindView(query.Id)!.QueryFolderId == other.Id, "the query in the other folder");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheFileMenu_HasTheQueryFiles_AfterExportViews() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("en");
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var file = LogicalTreeHelper.GetChildren(main.MainMenu).OfType<MenuItem>().First();
        var items = file.Items.OfType<MenuItem>().ToList();
        var ids = items.Select(CommandMenu.GetId).ToList();
        var export = ids.IndexOf("view.exportViews");
        Assert.Equal(["queries.importXml", "queries.exportXml"], ids.Skip(export + 1).Take(2));

        foreach (var item in items.Skip(export + 1).Take(2))
        {
            Assert.True(CommandMenu.Apply(item, main.Shell));
        }

        await UiTestSupport.WaitForIdleAsync();

        Assert.Same(main.Shell.ImportSavedQueriesCommand, items[export + 1].Command);
        Assert.Equal("Import queries (XML)…", items[export + 1].Header);
        Assert.Same(main.Shell.ExportSavedQueriesCommand, items[export + 2].Command);
        Assert.Equal("Export queries (XML)…", items[export + 2].Header);
        Assert.True(main.Shell.ImportSavedQueriesCommand.CanExecute(null));
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task TheNamePrompt_NamesItsBox_AndRefusesAName_WithTheReason(string language) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        var prompt = new NamePrompt(
            localizer[L.SavedQueries.NewFolderTitle],
            localizer[L.Views.Name],
            string.Empty,
            name => name == "Konta" ? localizer[L.SavedQueries.NameTaken] : null);
        var window = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.TextPrompt(prompt, localizer));
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(prompt.Title, window.Title);
        Assert.Equal(prompt.Label, window.MessageText.Text);
        Assert.Equal(prompt.Label, AutomationProperties.GetName(window.TypedInput));
        Assert.True(window.ConfirmButton.IsDefault);
        Assert.True(window.CancelButton.IsCancel);
        Assert.False(window.MessageScroll.Focusable);

        // Nothing typed: no reason, but no OK either.
        Assert.False(window.ConfirmButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, window.InputErrorNote.Visibility);

        window.TypedInput.Text = "Konta";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(window.ConfirmButton.IsEnabled);
        Assert.Equal(Visibility.Visible, window.InputErrorNote.Visibility);
        Assert.Equal(localizer[L.SavedQueries.NameTaken], window.InputErrorText.Text);

        window.TypedInput.Text = "Konta_2024";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.ConfirmButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, window.InputErrorNote.Visibility);
        ControlHost.Press(window.ConfirmButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.Result);
        context.AssertHealthy();
    });

    [Fact]
    public Task Import_ShowsALongPreviewThatScrolls_AndAddsTheQueriesAfterYes() => WpfTestHost.RunAsync(async () =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "AdMng-uitests-queries-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            var files = new ImportFiles(Path.Combine(folder, "queries.xml"));
            await using var context = await UiTestContext.CreateAsync("en", services => services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files)));
            var queries = Enumerable.Range(1, 30)
                .Select(i => new SavedQueryDefinition(
                    $"Query {i:00} with a long name that does not fit on one line of the preview",
                    null,
                    context.Directory.DomainDn,
                    SearchScope.Subtree,
                    "(&(objectCategory=person)(objectClass=user)(department=Finance)(title=*))"))
                .ToList();
            await File.WriteAllBytesAsync(files.FilePath, AducSavedQueryXml.Write(new SavedQueryBranch("Imported", [], queries)));
            await context.ConnectAsync();
            var main = await ShowMainAsync(context);
            var views = context.Services.GetRequiredService<ViewLibrary>();

            var asked = false;
            var drive = UiWait.DriveModalAsync<MessageDialogWindow>(async window =>
            {
                asked = true;
                await UiTestSupport.WaitForIdleAsync();
                Assert.Contains("Queries to add: 30", window.MessageText.Text, StringComparison.Ordinal);
                Assert.True(window.MessageScroll.ScrollableHeight > 0, "the preview scrolls");
                Assert.True(window.MessageScroll.Focusable);
                Assert.True(window.MessageScroll.ActualHeight <= 420.5);
                ControlHost.Press(window.ConfirmButton);
            });
            await main.Shell.ImportSavedQueriesCommand.ExecuteAsync(main.Shell.Tree.SavedQueriesNode);
            await drive;

            Assert.True(asked);
            Assert.Equal(30, views.SavedViews.Count(v => v.QueryFolderId is not null));
            Assert.Contains(views.QueryFolders, f => f.Name == "Imported");
            context.AssertHealthy();
        }
        finally
        {
            System.IO.Directory.Delete(folder, recursive: true);
        }
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<MainWindow> ShowMainAsync(UiTestContext context)
    {
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();
        return main;
    }

    /// <summary>A folder "Konta_2024" with one query and an empty folder "Archiwum".</summary>
    private static async Task<(SavedQueryFolder Folder, SavedView Query)> AddSampleAsync(UiTestContext context)
    {
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var folder = (await views.CreateFolderAsync("Konta_2024", SavedQueryFolders.RootId)).Folder!;
        await views.CreateFolderAsync("Archiwum", SavedQueryFolders.RootId);
        var query = new SavedView
        {
            Name = "Disabled accounts",
            Description = "Accounts to review",
            Filter = "(userAccountControl:1.2.840.113556.1.4.803:=2)",
            QueryFolderId = folder.Id,
        };
        await views.SaveViewAsync(query);
        await UiTestSupport.WaitForIdleAsync();
        return (folder, query);
    }

    private static TreeViewItem? ItemOf(MainWindow main, TreeNodeViewModel? node) =>
        node is null ? null : UiWait.Descendants<TreeViewItem>(main.NavigationTree).FirstOrDefault(i => ReferenceEquals(i.DataContext, node));

    /// <summary>The name in the node's own header (the items below it have other nodes).</summary>
    private static TextBlock? Header(MainWindow main, TreeNodeViewModel? node) =>
        ItemOf(main, node) is { } item
            ? UiWait.Descendants<TextBlock>(item).FirstOrDefault(t => ReferenceEquals(t.DataContext, node) && t.Text == node!.Name)
            : null;

    /// <summary>The open dialog of an import answers with one file.</summary>
    private sealed class ImportFiles(string filePath) : IFileDialogService
    {
        public string FilePath { get; } = filePath;

        public Task<string?> OpenFileAsync(string title, IReadOnlyList<FileFilter> filters) => Task.FromResult<string?>(FilePath);

        public Task<string?> SaveFileAsync(string title, string defaultFileName, IReadOnlyList<FileFilter> filters) => Task.FromResult<string?>(null);
    }
}
