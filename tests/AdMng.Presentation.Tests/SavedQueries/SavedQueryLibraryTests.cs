using AdMng.Core.Directory;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.SavedQueries;

public class SavedQueryLibraryTests
{
    private const string Root = SavedQueryFolders.RootId;
    private const string Nc = "DC=contoso,DC=test";

    private static (ViewLibrary Library, InMemorySettingsStore Settings) Create()
    {
        var settings = new InMemorySettingsStore();
        return (new ViewLibrary(settings), settings);
    }

    private static SavedQueryDefinition Query(string name, string filter = "(objectClass=user)", string baseDn = "{domain}", SearchScope scope = SearchScope.Subtree) =>
        new(name, null, baseDn, scope, filter);

    private static SavedQueryBranch Branch(string name, IReadOnlyList<SavedQueryDefinition> queries, params SavedQueryBranch[] folders) =>
        new(name, folders, queries);

    private static async Task<SavedQueryFolder> FolderAsync(ViewLibrary library, string name, string parent = Root)
    {
        var result = await library.CreateFolderAsync(name, parent);
        Assert.Null(result.Problem);
        return result.Folder!;
    }

    [Fact]
    public async Task Folders_AreCreated_Renamed_AndRefusedForBadOrTakenNames()
    {
        var (library, _) = Create();
        var changed = 0;
        library.Changed += (_, _) => changed++;

        var konta = await FolderAsync(library, "  Konta  ");
        var sub = await FolderAsync(library, "Wyłączone", konta.Id);

        Assert.Equal("Konta", konta.Name);
        Assert.Equal(Root, konta.ParentId);
        Assert.Equal(konta.Id, sub.ParentId);
        Assert.Equal(2, changed);
        Assert.Equal(QueryFolderProblem.NameTaken, (await library.CreateFolderAsync("KONTA", Root)).Problem);
        Assert.Equal(QueryFolderProblem.NameEmpty, (await library.CreateFolderAsync("  ", Root)).Problem);
        Assert.Equal(QueryFolderProblem.NameTooLong, (await library.CreateFolderAsync(new string('x', 129), Root)).Problem);
        Assert.Equal(QueryFolderProblem.NotFound, (await library.CreateFolderAsync("x", "gone")).Problem);

        // The same name elsewhere is fine; renaming to another case of its own name too.
        await FolderAsync(library, "Konta", sub.Id);
        Assert.Null(await library.RenameFolderAsync(konta.Id, "KONTA"));
        Assert.Equal("KONTA", library.QueryFolders.Single(f => f.Id == konta.Id).Name);
        await FolderAsync(library, "Komputery");
        Assert.Equal(QueryFolderProblem.NameTaken, await library.RenameFolderAsync(konta.Id, "komputery"));
        Assert.Equal(QueryFolderProblem.NotFound, await library.RenameFolderAsync("gone", "y"));
    }

    [Fact]
    public async Task Folders_DepthAndCountAreLimited()
    {
        var (library, settings) = Create();
        var parent = Root;
        for (var i = 0; i < SavedQueryFolders.MaxDepth; i++)
        {
            parent = (await FolderAsync(library, $"l{i}", parent)).Id;
        }

        Assert.Equal(QueryFolderProblem.TooDeep, library.CheckNewFolder(parent));
        Assert.Equal(QueryFolderProblem.TooDeep, (await library.CreateFolderAsync("x", parent)).Problem);

        await settings.UpdateAsync(
            s => s.QueryFolders = [.. Enumerable.Range(0, SavedQueryFolders.MaxFolders).Select(i => new SavedQueryFolder($"f{i}", $"n{i}", Root))],
            TestContext.Current.CancellationToken);
        Assert.Equal(QueryFolderProblem.TooMany, library.CheckNewFolder(Root));
        Assert.Equal(QueryFolderProblem.TooMany, (await library.CreateFolderAsync("x", Root)).Problem);
    }

    [Fact]
    public async Task Folders_MoveNeverIntoItself_NorOntoATakenName()
    {
        var (library, _) = Create();
        var a = await FolderAsync(library, "A");
        var b = await FolderAsync(library, "B", a.Id);
        var c = await FolderAsync(library, "C");
        await FolderAsync(library, "B", c.Id);

        Assert.Equal(QueryFolderProblem.IntoItself, await library.MoveFolderAsync(a.Id, a.Id));
        Assert.Equal(QueryFolderProblem.IntoItself, await library.MoveFolderAsync(a.Id, b.Id));
        Assert.Equal(QueryFolderProblem.NameTaken, await library.MoveFolderAsync(b.Id, c.Id));
        Assert.Equal(QueryFolderProblem.NotFound, await library.MoveFolderAsync(a.Id, "gone"));
        Assert.Null(await library.MoveFolderAsync(a.Id, c.Id));
        Assert.Equal(c.Id, library.QueryFolders.Single(f => f.Id == a.Id).ParentId);
        Assert.Null(await library.MoveFolderAsync(a.Id, Root));
        Assert.Equal(Root, library.QueryFolders.Single(f => f.Id == a.Id).ParentId);
    }

    [Fact]
    public async Task DeletingAFolder_RemovesItsContentAndColumnLayouts_UnlessItChangedSinceTheQuestion()
    {
        var (library, settings) = Create();
        var a = await FolderAsync(library, "A");
        var b = await FolderAsync(library, "B", a.Id);
        await library.SaveViewAsync(new SavedView { Id = "q1", Name = "1", QueryFolderId = a.Id });
        await library.SaveViewAsync(new SavedView { Id = "q2", Name = "2", QueryFolderId = b.Id });
        await library.SaveViewAsync(new SavedView { Id = "v", Name = "view" });
        await settings.UpdateAsync(
            s =>
            {
                s.ColumnLayouts[SavedView.LayoutKey("q2")] = [];
                s.ColumnLayouts[SavedView.LayoutKey("v")] = [];
            },
            TestContext.Current.CancellationToken);

        var counts = library.FolderContents(a.Id);
        Assert.Equal((2, 1), counts);

        await library.SaveViewAsync(new SavedView { Id = "q3", Name = "3", QueryFolderId = b.Id });
        Assert.Equal(QueryFolderProblem.Changed, await library.DeleteFolderAsync(a.Id, counts));
        Assert.Equal(2, library.QueryFolders.Count);
        Assert.Equal(QueryFolderProblem.NotFound, await library.DeleteFolderAsync(Root));

        Assert.Null(await library.DeleteFolderAsync(a.Id, library.FolderContents(a.Id)));

        Assert.Empty(library.QueryFolders);
        Assert.Equal(["v"], library.SavedViews.Select(v => v.Id));
        Assert.False(settings.Current.ColumnLayouts.ContainsKey(SavedView.LayoutKey("q2")));
        Assert.True(settings.Current.ColumnLayouts.ContainsKey(SavedView.LayoutKey("v")));
    }

    [Fact]
    public async Task Views_MoveUpAndDownWithinTheirFolder_AndMoveBetweenFolders()
    {
        var (library, _) = Create();
        var folder = await FolderAsync(library, "A");
        await library.SaveViewAsync(new SavedView { Id = "v1", Name = "v1" });
        await library.SaveViewAsync(new SavedView { Id = "q1", Name = "q1", QueryFolderId = folder.Id });
        await library.SaveViewAsync(new SavedView { Id = "v2", Name = "v2" });
        await library.SaveViewAsync(new SavedView { Id = "q2", Name = "q2", QueryFolderId = folder.Id });

        await library.MoveViewAsync("q2", -1);
        Assert.Equal(["v1", "q2", "v2", "q1"], library.SavedViews.Select(v => v.Id));
        await library.MoveViewAsync("q2", -1);
        Assert.Equal(["v1", "q2", "v2", "q1"], library.SavedViews.Select(v => v.Id));
        await library.MoveViewAsync("v2", -1);
        Assert.Equal(["v2", "q2", "v1", "q1"], library.SavedViews.Select(v => v.Id));

        Assert.True(await library.MoveViewToFolderAsync("v1", Root));
        Assert.Equal(Root, library.FindView("v1")!.QueryFolderId);
        Assert.True(await library.MoveViewToFolderAsync("v1", folder.Id));
        Assert.Equal(["q2", "q1", "v1"], library.SavedViews.Where(v => v.QueryFolderId == folder.Id).Select(v => v.Id));
        Assert.True(await library.MoveViewToFolderAsync("v1", null));
        Assert.Null(library.FindView("v1")!.QueryFolderId);
        Assert.False(await library.MoveViewToFolderAsync("v1", "gone"));
        Assert.False(await library.MoveViewToFolderAsync("gone", null));
    }

    [Fact]
    public async Task Import_ReusesFolders_SkipsIdenticalQueries_AndNeverOverwrites()
    {
        var (library, _) = Create();
        var konta = await FolderAsync(library, "konta");
        await library.SaveViewAsync(new SavedView { Id = "old", Name = "Wyłączone", Filter = "objectClass=user", QueryFolderId = konta.Id });
        var branch = Branch(
            "KONTA",
            [Query("Wyłączone"), Query("Wyłączone", "(objectClass=group)"), Query("Inne", baseDn: "OU=IT,{domain}", scope: SearchScope.OneLevel)],
            Branch("Archiwum", [Query("Stare"), Query("Stare")]));

        var plan = library.PlanImport(branch, Root);

        Assert.Null(plan.Problem);
        Assert.Equal(3, plan.Queries.Count);
        Assert.Equal(2, plan.Skipped);
        Assert.Equal("Archiwum", Assert.Single(plan.Folders).Name);
        Assert.Single(library.SavedViews);

        var added = await library.ImportQueriesAsync(branch, Root);

        Assert.Equal(3, added.Queries.Count);
        Assert.Equal(["konta", "Archiwum"], library.QueryFolders.Select(f => f.Name));
        Assert.Equal("objectClass=user", library.FindView("old")!.Filter);
        var other = library.SavedViews.Single(v => v.Name == "Inne");
        Assert.Equal(konta.Id, other.QueryFolderId);
        Assert.Equal("OU=IT,{domain}", other.BaseDn);
        Assert.Equal(SearchScope.OneLevel, other.Scope);
        Assert.Equal(library.QueryFolders[1].Id, library.SavedViews.Single(v => v.Name == "Stare").QueryFolderId);

        // Again: everything is there already.
        var again = library.PlanImport(branch, Root);
        Assert.Empty(again.Queries);
        Assert.Empty(again.Folders);
        Assert.Equal(5, again.Skipped);
    }

    [Fact]
    public async Task Import_AnUnnamedTopGoesIntoTheTarget_AndTooDeepFoldersAreFlattened()
    {
        var (library, _) = Create();
        var target = Root;
        for (var i = 0; i < SavedQueryFolders.MaxDepth - 1; i++)
        {
            target = (await FolderAsync(library, $"l{i}", target)).Id;
        }

        var deep = Branch(string.Empty, [Query("top")], Branch("a", [Query("in a")], Branch("b", [Query("in b")])));
        var added = await library.ImportQueriesAsync(deep, target);

        Assert.True(added.Flattened);
        var a = Assert.Single(added.Folders);
        Assert.Equal(("a", target), (a.Name, a.ParentId));
        Assert.Equal(target, library.SavedViews.Single(v => v.Name == "top").QueryFolderId);
        Assert.Equal(a.Id, library.SavedViews.Single(v => v.Name == "in b").QueryFolderId);
        Assert.Equal(SavedQueryFolders.MaxDepth, SavedQueryFolders.Depth(library.QueryFolders, a.Id));

        // At the last level there is no room for a folder: its queries come up, and the view is taken over.
        var flat = library.PlanImport(Branch("X", [Query("x")]), a.Id);
        Assert.Empty(flat.Folders);
        Assert.Equal(a.Id, Assert.Single(flat.Queries).QueryFolderId);
    }

    [Fact]
    public async Task Import_RefusesTooManyFolders_AndAGoneTarget()
    {
        var (library, settings) = Create();
        await settings.UpdateAsync(
            s => s.QueryFolders = [.. Enumerable.Range(0, SavedQueryFolders.MaxFolders - 1).Select(i => new SavedQueryFolder($"f{i}", $"n{i}", Root))],
            TestContext.Current.CancellationToken);
        var two = Branch(string.Empty, [Query("q")], Branch("new 1", [Query("a")]), Branch("new 2", [Query("b")]));

        Assert.Equal(QueryFolderProblem.TooMany, library.PlanImport(two, Root).Problem);
        var result = await library.ImportQueriesAsync(two, Root);

        Assert.Equal(QueryFolderProblem.TooMany, result.Problem);
        Assert.Empty(library.SavedViews);
        Assert.Equal(SavedQueryFolders.MaxFolders - 1, library.QueryFolders.Count);
        Assert.Equal(QueryFolderProblem.NotFound, library.PlanImport(two, "gone").Problem);
    }

    [Fact]
    public async Task ToBranch_ResolvesTheDomain_KeepsTheTree_AndCountsTheLostFilters()
    {
        var (library, _) = Create();
        var a = await FolderAsync(library, "Żółte");
        var b = await FolderAsync(library, "Alfa", a.Id);
        await library.SaveViewAsync(new SavedView { Id = "1", Name = "one", BaseDn = "OU=IT,{domain}", Filter = "name=a", QueryFolderId = a.Id, QuickFilters = [QuickFilterKind.Disabled] });
        await library.SaveViewAsync(new SavedView { Id = "2", Name = "two", Description = "d", QueryFolderId = b.Id, SavedFilters = ["f"] });
        await library.SaveViewAsync(new SavedView { Id = "3", Name = "three", BaseDn = "OU=X,DC=fabrikam,DC=com", Scope = SearchScope.OneLevel, QueryFolderId = Root });
        await library.SaveViewAsync(new SavedView { Id = "v", Name = "a view under Views" });

        var all = library.ToBranch(Root, Nc);

        Assert.Equal((3, 2), (all.QueryCount, all.WithoutFilters));
        Assert.Equal(string.Empty, all.Branch.Name);
        Assert.Equal(["three"], all.Branch.Queries.Select(q => q.Name));
        Assert.Equal("OU=X,DC=fabrikam,DC=com", all.Branch.Queries[0].BaseDn);
        Assert.Equal(SearchScope.OneLevel, all.Branch.Queries[0].Scope);
        var folder = Assert.Single(all.Branch.Folders);
        var one = Assert.Single(folder.Queries);
        Assert.Equal(("Żółte", "OU=IT,DC=contoso,DC=test", "(name=a)"), (folder.Name, one.BaseDn, one.Filter));
        Assert.Equal("Alfa", Assert.Single(folder.Folders).Name);

        var single = ViewLibrary.ToBranch(library.FindView("2")!, Nc);
        Assert.Equal((1, 1), (single.QueryCount, single.WithoutFilters));
        Assert.Equal("d", Assert.Single(single.Branch.Queries).Description);
        Assert.Equal(0, library.ToBranch("gone", Nc).QueryCount);
    }

    [Fact]
    public async Task Json_CarriesTheFolders_OlderFilesStillImport_AndImportNeverOverwrites()
    {
        var (library, _) = Create();
        var a = await FolderAsync(library, "A");
        var b = await FolderAsync(library, "B", a.Id);
        await FolderAsync(library, "Empty");
        await library.SaveViewAsync(new SavedView { Id = "1", Name = "in B", QueryFolderId = b.Id });
        await library.SaveViewAsync(new SavedView { Id = "2", Name = "view" });
        var json = library.ExportJson();

        var (other, _) = Create();
        var existing = await FolderAsync(other, "a");
        var parsed = ViewLibrary.ParseImport(json);
        Assert.Equal(3, parsed.Folders.Count);
        Assert.Equal(2, await other.ImportAsync(parsed.Views, parsed.Folders));

        Assert.Equal(["B", "Empty", "a"], other.QueryFolders.Select(f => f.Name).Order(StringComparer.Ordinal));
        var imported = other.QueryFolders.Single(f => f.Name == "B");
        Assert.Equal(existing.Id, imported.ParentId);
        Assert.Equal(imported.Id, other.SavedViews.Single(v => v.Name == "in B").QueryFolderId);
        Assert.Null(other.SavedViews.Single(v => v.Name == "view").QueryFolderId);

        // A subset takes only the folders that lead to it.
        var subset = ViewLibrary.ParseImport(library.ExportJson([library.FindView("1")!]));
        Assert.Equal(["A", "B"], subset.Folders.Select(f => f.Name).Order(StringComparer.Ordinal));

        // A file of an older version has no folders, and a view of an unknown folder goes to the root of Saved queries.
        var old = ViewLibrary.ParseImport("""{"format":"AdMng.Views","version":1,"views":[{"id":"x","name":"stary","filter":"(a=b)","baseDn":"{domain}"}]}""");
        Assert.Empty(old.Folders);
        Assert.Null(Assert.Single(old.Views).QueryFolderId);
        var lost = ViewLibrary.ParseImport("""{"format":"AdMng.Views","version":1,"views":[{"name":"q","filter":"(a=b)","baseDn":"{domain}","queryFolderId":"nowhere"}]}""");
        Assert.Equal(Root, Assert.Single(lost.Views).QueryFolderId);

        // Older exports without folders are unchanged: no "folders" member when there are none.
        var (plain, _) = Create();
        await plain.SaveViewAsync(new SavedView { Id = "p", Name = "p" });
        Assert.DoesNotContain("\"folders\"", plain.ExportJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void Json_WithMoreFoldersThanThereMayBe_IsRefused()
    {
        static string FileWith(int folders) =>
            "{\"format\":\"AdMng.Views\",\"version\":1,\"views\":[],\"folders\":[" + string.Join(',', Enumerable.Repeat("{}", folders)) + "]}";

        Assert.Equal(SavedQueryFolders.MaxFolders, ViewLibrary.ParseImport(FileWith(SavedQueryFolders.MaxFolders)).Folders.Count);
        Assert.Throws<FormatException>(() => ViewLibrary.ParseImport(FileWith(SavedQueryFolders.MaxFolders + 1)));
    }

    [Fact]
    public void Settings_RepairTheFolderTree_AndTheFolderOfViews_WithoutDeleting()
    {
        var settings = new AppSettings
        {
            QueryFolders =
            [
                new SavedQueryFolder("a", "A", "b"),
                new SavedQueryFolder("b", "B", "a"),
                new SavedQueryFolder("c", "C", "nowhere"),
                null!,
            ],
            SavedViews =
            [
                new SavedView { Id = "1", Name = "1", QueryFolderId = "a" },
                new SavedView { Id = "2", Name = "2", QueryFolderId = "gone" },
                new SavedView { Id = "3", Name = "3", QueryFolderId = " " },
                new SavedView { Id = "4", Name = "4" },
                new SavedView { Id = "5", Name = "5", QueryFolderId = Root },
            ],
        };

        settings.Normalize();

        Assert.Equal(3, settings.QueryFolders.Count);
        Assert.All(settings.QueryFolders, f => Assert.Equal(Root, f.ParentId));
        Assert.Equal(["a", Root, null, null, Root], settings.SavedViews.Select(v => v.QueryFolderId));
    }

    [Fact]
    public async Task Settings_RoundTripFoldersThroughTheFile_AndAFileWithoutThemLoads()
    {
        using var paths = new TempAppPaths();
        var store = new JsonSettingsStore(paths);
        await store.LoadAsync(TestContext.Current.CancellationToken);
        var library = new ViewLibrary(store);
        var folder = await FolderAsync(library, "Zapytania – łódzkie");
        await library.SaveViewAsync(new SavedView { Id = "1", Name = "q", QueryFolderId = folder.Id });
        var changed = 0;
        library.Changed += (_, _) => changed++;

        // Unrelated settings do not look like a change of the folders.
        await store.UpdateAsync(s => s.AddRecentContainer(Nc), TestContext.Current.CancellationToken);
        Assert.Equal(0, changed);

        var reread = new JsonSettingsStore(paths);
        await reread.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(folder, Assert.Single(reread.Current.QueryFolders));
        Assert.Equal(folder.Id, Assert.Single(reread.Current.SavedViews).QueryFolderId);

        await File.WriteAllTextAsync(
            Path.Combine(paths.SettingsDirectory, JsonSettingsStore.FileName),
            """{ "savedViews": [ { "id": "v", "name": "old" } ] }""",
            TestContext.Current.CancellationToken);
        var older = new JsonSettingsStore(paths);
        await older.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Empty(older.Current.QueryFolders);
        Assert.Null(Assert.Single(older.Current.SavedViews).QueryFolderId);
    }
}
