using System.Globalization;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.SavedQueries;

public class SavedQueryTreeTests
{
    private const string Root = SavedQueryFolders.RootId;

    private static async Task<SavedQueryFolder> FolderAsync(ViewLibrary library, string name, string parent = Root) =>
        (await library.CreateFolderAsync(name, parent)).Folder!;

    [Fact]
    public async Task SavedQueries_ListFoldersByNameThenQueriesInTheirOrder_WithAndWithoutAConnection()
    {
        var harness = await TestHarness.ConnectedAsync();
        var tree = harness.CreateTree();
        await tree.InitializeAsync();
        var zet = await FolderAsync(harness.Views, "Zet");
        var alfa = await FolderAsync(harness.Views, "Łódź");
        await harness.Views.SaveViewAsync(new SavedView { Id = "b", Name = "b", QueryFolderId = Root, Description = "Opis" });
        await harness.Views.SaveViewAsync(new SavedView { Id = "a", Name = "a", QueryFolderId = Root });
        await harness.Views.SaveViewAsync(new SavedView { Id = "c", Name = "c", QueryFolderId = zet.Id });
        await harness.Views.SaveViewAsync(new SavedView { Id = "v", Name = "view" });

        Assert.Equal(["Saved queries"], tree.Roots.Skip(1).Take(1).Select(r => r.Name));
        Assert.Same(tree.SavedQueriesNode, tree.Roots[1]);
        Assert.Equal(["Łódź", "Zet", "b", "a"], tree.SavedQueriesNode.Children.Select(c => c.Name));
        Assert.Equal(["Quick filters", "view"], tree.ViewsNode.Children.Select(c => c.Name));
        Assert.Equal("Opis", tree.FindViewNode("b")!.HelpText);
        Assert.Null(tree.FindViewNode("a")!.HelpText);
        Assert.Equal("c", Assert.Single(tree.FindQueryFolderNode(zet.Id)!.Children).Name);
        Assert.Empty(tree.FindQueryFolderNode(alfa.Id)!.Children);
        Assert.True(tree.SavedQueriesNode.IsRoot);

        var disconnected = TestHarness.Disconnected();
        await disconnected.Views.SaveViewAsync(new SavedView { Id = "q", Name = "q", QueryFolderId = Root });
        var offline = disconnected.CreateTree();
        await offline.InitializeAsync();
        Assert.Equal([offline.ViewsNode.Name, offline.SavedQueriesNode.Name], offline.Roots.Select(r => r.Name));
        Assert.Equal("q", Assert.Single(offline.SavedQueriesNode.Children).Name);
    }

    [Fact]
    public async Task Rebuilds_KeepExpandedFolders_AndTheSelection_AndFollowTheLanguage()
    {
        var harness = await TestHarness.ConnectedAsync();
        var tree = harness.CreateTree();
        await tree.InitializeAsync();
        var outer = await FolderAsync(harness.Views, "Outer");
        var inner = await FolderAsync(harness.Views, "Inner", outer.Id);
        await harness.Views.SaveViewAsync(new SavedView { Id = "q", Name = "q", QueryFolderId = inner.Id });
        tree.ExpandQueryFolder(inner.Id);
        Assert.True(tree.SavedQueriesNode.IsExpanded);
        var activated = 0;
        tree.NodeActivated += (_, _) => activated++;
        tree.SelectSilently(tree.FindViewNode("q")!);

        await harness.Views.SaveViewAsync(new SavedView { Id = "z", Name = "z" });

        Assert.True(tree.FindQueryFolderNode(outer.Id)!.IsExpanded);
        Assert.True(tree.FindQueryFolderNode(inner.Id)!.IsExpanded);
        Assert.Equal("q", Assert.IsType<ViewNodeViewModel>(tree.SelectedNode).ViewId);
        Assert.Same(tree.SelectedNode, tree.FindViewNode("q"));

        // The selected folder stays selected too, and a query moved to Views is found there.
        tree.SelectSilently(tree.FindQueryFolderNode(inner.Id)!);
        await harness.Views.RenameFolderAsync(inner.Id, "Renamed");
        Assert.Equal("Renamed", Assert.IsType<QueryFolderNodeViewModel>(tree.SelectedNode).Name);
        tree.SelectSilently(tree.FindViewNode("q")!);
        await harness.Views.MoveViewToFolderAsync("q", null);
        Assert.Same(tree.FindViewNode("q"), tree.SelectedNode);
        Assert.Same(tree.ViewsNode, tree.SelectedNode!.Parent);
        Assert.Equal(0, activated);

        harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Zapisane zapytania", tree.SavedQueriesNode.Name);
    }

    [Fact]
    public async Task DeletingTheSelection_MovesItToTheNearestFolderThatIsLeft()
    {
        var harness = await TestHarness.ConnectedAsync();
        var tree = harness.CreateTree();
        await tree.InitializeAsync();
        var outer = await FolderAsync(harness.Views, "Outer");
        var middle = await FolderAsync(harness.Views, "Middle", outer.Id);
        var inner = await FolderAsync(harness.Views, "Inner", middle.Id);
        await harness.Views.SaveViewAsync(new SavedView { Id = "q", Name = "q", QueryFolderId = inner.Id });
        await harness.Views.SaveViewAsync(new SavedView { Id = "r", Name = "r", QueryFolderId = outer.Id });
        var activated = 0;
        tree.NodeActivated += (_, _) => activated++;

        // A selected query that goes with its folder and the folder above it.
        tree.SelectSilently(tree.FindViewNode("q")!);
        await harness.Views.DeleteFolderAsync(middle.Id);
        Assert.Same(tree.FindQueryFolderNode(outer.Id), tree.SelectedNode);

        // A selected query that is deleted itself.
        tree.SelectSilently(tree.FindViewNode("r")!);
        await harness.Views.DeleteViewAsync("r");
        Assert.Same(tree.FindQueryFolderNode(outer.Id), tree.SelectedNode);

        // The selected folder.
        await harness.Views.DeleteFolderAsync(outer.Id);
        Assert.Same(tree.SavedQueriesNode, tree.SelectedNode);
        Assert.True(tree.SavedQueriesNode.IsSelected);
        Assert.Equal(0, activated);
    }

    [Fact]
    public async Task OpeningASavedQuery_RunsItAsAList()
    {
        var harness = await TestHarness.ConnectedAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var folder = await FolderAsync(harness.Views, "IT");
        await harness.Views.SaveViewAsync(new SavedView
        {
            Id = "q",
            Name = "Ludzie z IT",
            BaseDn = "OU=IT,OU=Firma,{domain}",
            Filter = "(objectCategory=person)",
            QueryFolderId = folder.Id,
        });

        shell.Tree.ExpandQueryFolder(folder.Id);
        shell.Tree.FindViewNode("q")!.IsSelected = true;
        await Lists.ObjectListViewModelTests.WaitUntilAsync(() => shell.SelectedDocument?.Location?.ViewId == "q" && !shell.SelectedDocument.IsLoading);

        Assert.Equal("Ludzie z IT", shell.SelectedDocument!.Title);
        Assert.Equal(4, shell.SelectedDocument.Items.Count);
    }
}
