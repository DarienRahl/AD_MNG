using System.Globalization;
using System.Text;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.SavedQueries;

public class SavedQueryCommandTests
{
    private const string Root = SavedQueryFolders.RootId;

    private static async Task<(ShellViewModel Shell, TestHarness Harness)> CreateShellAsync()
    {
        var harness = await TestHarness.ConnectedAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (shell, harness);
    }

    private static async Task<SavedQueryFolder> FolderAsync(ViewLibrary library, string name, string parent = Root) =>
        (await library.CreateFolderAsync(name, parent)).Folder!;

    private static string Xml(params string[] queries) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?><FOLDER><NAME>Konta</NAME>{string.Concat(queries)}</FOLDER>";

    private static string Query(string name, string filter, string? dn = "OU=IT,OU=Firma,DC=contoso,DC=test") =>
        $"<QUERY><NAME>{name}</NAME>{(dn is null ? string.Empty : $"<DN>{dn}</DN>")}<LDAPQUERY>{filter}</LDAPQUERY></QUERY>";

    private static async Task<string> WriteAsync(TempFolder folder, string content)
    {
        var path = Path.Combine(folder.Path, "queries.xml");
        await File.WriteAllTextAsync(path, content, Encoding.UTF8, TestContext.Current.CancellationToken);
        return path;
    }

    [Fact]
    public async Task Palette_HasTheCommands_AndImportAndExportNeedAConnection()
    {
        var (shell, _) = await CreateShellAsync();
        var ids = shell.CommandDescriptors.Select(c => c.Id).ToList();
        Assert.Contains("queries.new", ids);
        Assert.Contains("queries.newFolder", ids);
        Assert.Contains("queries.importXml", ids);
        Assert.Contains("queries.exportXml", ids);
        Assert.True(shell.ImportSavedQueriesCommand.CanExecute(null));
        Assert.True(shell.ExportSavedQueriesCommand.CanExecute(null));

        var offline = TestHarness.Disconnected().CreateShell();
        Assert.False(offline.ImportSavedQueriesCommand.CanExecute(null));
        Assert.False(offline.ExportSavedQueriesCommand.CanExecute(null));
        Assert.True(offline.NewQueryCommand.CanExecute(null));
        Assert.True(offline.NewQueryFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task NewQueryAndFolder_GoIntoTheSelectedFolder_AndTheEditorSaysQuery()
    {
        var (shell, harness) = await CreateShellAsync();
        harness.Dialogs.Names.Enqueue("  Konta ");
        await shell.NewQueryFolderCommand.ExecuteAsync(null);
        var folder = Assert.Single(harness.Views.QueryFolders);
        Assert.Equal("Konta", folder.Name);
        Assert.Equal(Root, folder.ParentId);
        Assert.True(shell.Tree.SavedQueriesNode.IsExpanded);

        // A second folder of that name: the prompt refuses it (the real dialog keeps OK disabled).
        harness.Dialogs.Names.Enqueue("konta");
        await shell.NewQueryFolderCommand.ExecuteAsync(shell.Tree.SavedQueriesNode);
        Assert.Equal("A folder with this name already exists here.", Assert.Single(harness.Dialogs.RefusedNames));
        Assert.Single(harness.Views.QueryFolders);

        string? title = null;
        harness.Dialogs.ViewEditorHandler = editor =>
        {
            title = editor.WindowTitle;
            editor.Name = "Wyłączone";
            editor.Filter = "(userAccountControl:1.2.840.113556.1.4.803:=2)";
            editor.SaveCommand.Execute(null);
            return true;
        };
        shell.Tree.SelectSilently(shell.Tree.FindQueryFolderNode(folder.Id)!);
        await shell.NewQueryCommand.ExecuteAsync(null);

        Assert.Equal("New query", title);
        var query = Assert.Single(harness.Views.SavedViews);
        Assert.Equal(folder.Id, query.QueryFolderId);
        Assert.Contains(harness.Notifications.Items, n => n.Message == "Query 'Wyłączone' saved.");
        Assert.True(shell.Tree.FindQueryFolderNode(folder.Id)!.IsExpanded);

        // Editing it keeps its folder and says "Edit query".
        await shell.EditViewCommand.ExecuteAsync(shell.Tree.FindViewNode(query.Id));
        Assert.Equal("Edit query", title);
        Assert.Equal(folder.Id, Assert.Single(harness.Views.SavedViews).QueryFolderId);
    }

    [Fact]
    public async Task SaveAsView_FromAQuerysList_KeepsItsFolder()
    {
        var (shell, harness) = await CreateShellAsync();
        var folder = await FolderAsync(harness.Views, "Konta");
        await harness.Views.SaveViewAsync(new SavedView { Id = "q", Name = "Osoby", Filter = "(objectCategory=person)", QueryFolderId = folder.Id });
        shell.Tree.FindViewNode("q")!.IsSelected = true;
        await Lists.ObjectListViewModelTests.WaitUntilAsync(() => shell.SelectedDocument?.Location?.ViewId == "q" && !shell.SelectedDocument.IsLoading);
        harness.Dialogs.ViewEditorHandler = editor =>
        {
            editor.Name = "Kopia";
            editor.SaveCommand.Execute(null);
            return true;
        };

        await shell.SaveAsViewCommand.ExecuteAsync(null);

        Assert.Equal(folder.Id, harness.Views.SavedViews.Single(v => v.Name == "Kopia").QueryFolderId);
    }

    [Fact]
    public async Task RenameAndDeleteOfFoldersAndViews()
    {
        var (shell, harness) = await CreateShellAsync();
        var a = await FolderAsync(harness.Views, "A");
        var b = await FolderAsync(harness.Views, "B", a.Id);
        await harness.Views.SaveViewAsync(new SavedView { Id = "q", Name = "q", QueryFolderId = b.Id });
        await harness.Views.SaveViewAsync(new SavedView { Id = "v", Name = "v" });

        harness.Dialogs.Names.Enqueue("Alfa");
        await shell.RenameQueryFolderCommand.ExecuteAsync(shell.Tree.FindQueryFolderNode(a.Id));
        Assert.Equal("Alfa", harness.Views.QueryFolders.Single(f => f.Id == a.Id).Name);
        Assert.Equal("A", harness.Dialogs.NamePrompts[^1].Text);

        harness.Dialogs.Names.Enqueue("Zapytanie");
        await shell.RenameViewCommand.ExecuteAsync(shell.Tree.FindViewNode("q"));
        Assert.Equal("Rename query", harness.Dialogs.NamePrompts[^1].Title);
        Assert.Equal("Zapytanie", harness.Views.FindView("q")!.Name);
        harness.Dialogs.Names.Enqueue("Widok");
        await shell.RenameViewCommand.ExecuteAsync(shell.Tree.FindViewNode("v"));
        Assert.Equal("Rename view", harness.Dialogs.NamePrompts[^1].Title);

        // A query's delete says so.
        harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await shell.DeleteViewCommand.ExecuteAsync(shell.Tree.FindViewNode("q"));
        Assert.Contains("confirm:Delete the query 'Zapytanie'?", harness.Dialogs.Shown);
        Assert.NotNull(harness.Views.FindView("q"));

        // Declined: nothing is deleted. Confirmed: the folder with everything in it, after the numbers were named.
        harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await shell.DeleteQueryFolderCommand.ExecuteAsync(shell.Tree.FindQueryFolderNode(a.Id));
        // The resource's line break is CR LF in a Windows checkout.
        Assert.Contains(
            "confirm:Delete the folder 'Alfa'?\nSaved queries inside: 1. Subfolders: 1.",
            harness.Dialogs.Shown.Select(s => s.ReplaceLineEndings("\n")));
        Assert.True(harness.Dialogs.ConfirmDestructive[^1]);
        Assert.Equal(2, harness.Views.QueryFolders.Count);
        shell.Tree.SelectSilently(shell.Tree.FindQueryFolderNode(a.Id)!);
        harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await shell.DeleteQueryFolderCommand.ExecuteAsync(shell.Tree.FindQueryFolderNode(a.Id));
        Assert.Empty(harness.Views.QueryFolders);
        Assert.Equal(["v"], harness.Views.SavedViews.Select(x => x.Id));

        // The selected folder is gone: a new folder from the palette goes where the selection moved to.
        Assert.Same(shell.Tree.SavedQueriesNode, shell.Tree.SelectedNode);
        harness.Dialogs.Names.Enqueue("Beta");
        await shell.NewQueryFolderCommand.ExecuteAsync(null);
        Assert.Equal(("Beta", Root), (Assert.Single(harness.Views.QueryFolders).Name, harness.Views.QueryFolders[0].ParentId));

        // The root is not renamed or deleted.
        var prompts = harness.Dialogs.NamePrompts.Count;
        await shell.RenameQueryFolderCommand.ExecuteAsync(shell.Tree.SavedQueriesNode);
        await shell.DeleteQueryFolderCommand.ExecuteAsync(shell.Tree.SavedQueriesNode);
        Assert.Equal(prompts, harness.Dialogs.NamePrompts.Count);
    }

    [Fact]
    public async Task MoveTo_OffersThePlacesThatFit_AndMoves()
    {
        var (shell, harness) = await CreateShellAsync();
        var a = await FolderAsync(harness.Views, "A");
        var b = await FolderAsync(harness.Views, "B", a.Id);
        var c = await FolderAsync(harness.Views, "C");
        await harness.Views.SaveViewAsync(new SavedView { Id = "v", Name = "v" });
        await harness.Views.SaveViewAsync(new SavedView { Id = "q", Name = "q", QueryFolderId = b.Id });

        Assert.Equal(["Saved queries", "A", "A › B", "C"], shell.QueryMoveTargets(shell.Tree.FindViewNode("v")!).Select(t => t.Label));
        Assert.Equal(["Views", "Saved queries", "A", "C"], shell.QueryMoveTargets(shell.Tree.FindViewNode("q")!).Select(t => t.Label));
        Assert.Equal(["C"], shell.QueryMoveTargets(shell.Tree.FindQueryFolderNode(a.Id)!).Select(t => t.Label));
        Assert.Equal(["Saved queries", "C"], shell.QueryMoveTargets(shell.Tree.FindQueryFolderNode(b.Id)!).Select(t => t.Label));
        Assert.Empty(shell.QueryMoveTargets(shell.Tree.SavedQueriesNode));
        Assert.Empty(shell.QueryMoveTargets(shell.Tree.ViewsNode));

        await shell.MoveQueryCommand.ExecuteAsync(new SavedQueryMove("v", c.Id));
        Assert.Equal(c.Id, harness.Views.FindView("v")!.QueryFolderId);
        Assert.True(shell.Tree.FindQueryFolderNode(c.Id)!.IsExpanded);
        await shell.MoveQueryCommand.ExecuteAsync(new SavedQueryMove("q", null));
        Assert.Null(harness.Views.FindView("q")!.QueryFolderId);
        await shell.MoveQueryFolderCommand.ExecuteAsync(new SavedQueryMove(b.Id, c.Id));
        Assert.Equal(c.Id, harness.Views.QueryFolders.Single(f => f.Id == b.Id).ParentId);

        await shell.MoveQueryFolderCommand.ExecuteAsync(new SavedQueryMove(c.Id, b.Id));
        Assert.Equal("A folder cannot be moved into itself or into its subfolder.", Assert.Single(harness.Dialogs.Errors).Message);
    }

    [Fact]
    public async Task Import_ShowsWhatItWouldAdd_AddsNothingWhenDeclined_AndAddsWhenConfirmed()
    {
        var (shell, harness) = await CreateShellAsync();
        using var folder = new TempFolder();
        harness.Files.NextOpenPath = await WriteAsync(folder, Xml(
            Query("IT", "(objectCategory=person)"),
            Query("Obcy", "(objectClass=user)", "OU=X,DC=fabrikam,DC=com"),
            Query("Zepsute", "(objectClass=user")));

        harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);

        var preview = harness.Dialogs.Shown[^1];
        Assert.Contains("Target folder: Saved queries", preview, StringComparison.Ordinal);
        Assert.Contains("Queries to add: 2", preview, StringComparison.Ordinal);
        Assert.Contains("New folders: 1", preview, StringComparison.Ordinal);
        Assert.Contains("Not usable: 1", preview, StringComparison.Ordinal);
        Assert.Contains("With a search base outside this domain (kept as it is): 1", preview, StringComparison.Ordinal);
        Assert.Contains("• IT: (objectCategory=person)", preview, StringComparison.Ordinal);
        Assert.Contains("• Zepsute: invalid LDAP filter", preview, StringComparison.Ordinal);
        Assert.False(harness.Dialogs.ConfirmDestructive[^1]);
        Assert.Empty(harness.Views.SavedViews);
        Assert.Empty(harness.Views.QueryFolders);

        harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);

        var konta = Assert.Single(harness.Views.QueryFolders);
        Assert.Equal("Konta", konta.Name);
        Assert.Equal(["IT", "Obcy"], harness.Views.SavedViews.Select(v => v.Name));
        Assert.Equal("OU=IT,OU=Firma,{domain}", harness.Views.SavedViews[0].BaseDn);
        Assert.Equal("OU=X,DC=fabrikam,DC=com", harness.Views.SavedViews[1].BaseDn);
        Assert.All(harness.Views.SavedViews, v => Assert.Equal(konta.Id, v.QueryFolderId));
        Assert.Equal(
            (NotificationSeverity.Warning, "Imported queries: 2, new folders: 1, skipped: 0."),
            harness.Notifications.Items[^1]);

        // The same file again: nothing to add, and no question.
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.StartsWith("info:", harness.Dialogs.Shown[^1], StringComparison.Ordinal);
        Assert.Contains("Already there, skipped: 2", harness.Dialogs.Shown[^1], StringComparison.Ordinal);
        Assert.Equal(2, harness.Views.SavedViews.Count);
    }

    [Fact]
    public async Task Import_ListsAtMostFifteenQueriesAndTenRejections_AndShortensLongFilters()
    {
        var (shell, harness) = await CreateShellAsync();
        using var folder = new TempFolder();
        var queries = Enumerable.Range(1, 20).Select(i => Query($"q{i}", $"(description={new string('x', 200)}{i})"))
            .Concat(Enumerable.Range(1, 12).Select(i => Query($"bad{i}", "no filter here")));
        harness.Files.NextOpenPath = await WriteAsync(folder, Xml([.. queries]));
        harness.Dialogs.ConfirmAnswers.Enqueue(false);

        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);

        var preview = harness.Dialogs.Shown[^1];
        Assert.Contains("• q15:", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("• q16:", preview, StringComparison.Ordinal);
        Assert.Contains("… and 5 more", preview, StringComparison.Ordinal);
        Assert.Contains("• bad10:", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("• bad11:", preview, StringComparison.Ordinal);
        Assert.Contains("… and 2 more", preview, StringComparison.Ordinal);
        var listed = preview.Split('\n').Single(l => l.StartsWith("• q1:", StringComparison.Ordinal)).TrimEnd();
        Assert.Equal("• q1: ".Length + 80, listed.Length);
        Assert.EndsWith("…", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_UsesTheFolderOfTheNode_AndSaysWhyAFileCannotBeUsed()
    {
        var (shell, harness) = await CreateShellAsync();
        using var folder = new TempFolder();
        var target = await FolderAsync(harness.Views, "Cel");

        harness.Files.NextOpenPath = await WriteAsync(folder, "not xml <");
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal("The file is not a readable XML file (a DTD is not accepted).", harness.Dialogs.Errors[^1].Message);

        harness.Files.NextOpenPath = await WriteAsync(folder, "<FOLDER/>");
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal("No saved query was found in the file.", harness.Dialogs.Errors[^1].Message);

        harness.Files.NextOpenPath = await WriteAsync(folder, new string(' ', AducSavedQueryXml.MaxFileBytes + 1));
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal("The file is too large (limit 4 MB).", harness.Dialogs.Errors[^1].Message);

        harness.Files.NextOpenPath = Path.Combine(folder.Path, "missing.xml");
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal(4, harness.Dialogs.Errors.Count);
        Assert.Empty(harness.Views.SavedViews);

        harness.Files.NextOpenPath = null;
        await shell.ImportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal(4, harness.Dialogs.Errors.Count);

        // A file with a single query and no base: the whole domain, under the chosen folder.
        harness.Files.NextOpenPath = await WriteAsync(folder, Query("sam", "(objectClass=user)", dn: null));
        harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await shell.ImportSavedQueriesCommand.ExecuteAsync(shell.Tree.FindQueryFolderNode(target.Id));
        var view = Assert.Single(harness.Views.SavedViews);
        Assert.Equal((target.Id, "{domain}"), (view.QueryFolderId, view.BaseDn));
        Assert.Contains("Target folder: Saved queries › Cel", harness.Dialogs.Shown[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WritesTheTreeOrOneQuery_WithTheDomain_AndSaysWhichFiltersWereLost()
    {
        var (shell, harness) = await CreateShellAsync();
        using var folder = new TempFolder();
        harness.Files.NextSavePath = Path.Combine(folder.Path, "out.xml");

        await shell.ExportSavedQueriesCommand.ExecuteAsync(null);
        Assert.Equal((NotificationSeverity.Warning, "There are no queries to export."), harness.Notifications.Items[^1]);
        Assert.Null(harness.Files.LastDefaultFileName);

        var konta = await FolderAsync(harness.Views, "Konta");
        await harness.Views.SaveViewAsync(new SavedView { Id = "1", Name = "Wyłączone", BaseDn = "OU=IT,{domain}", Filter = "(objectClass=user)", QueryFolderId = konta.Id });
        await harness.Views.SaveViewAsync(new SavedView { Id = "2", Name = "Z chipem", QuickFilters = [QuickFilterKind.Disabled], QueryFolderId = Root });
        await harness.Views.SaveViewAsync(new SavedView { Id = "v", Name = "Widok", Filter = "(cn=x)" });

        await shell.ExportSavedQueriesCommand.ExecuteAsync(null);

        Assert.Equal("queries.xml", harness.Files.LastDefaultFileName);
        var read = AducSavedQueryXml.Read(await File.ReadAllBytesAsync(harness.Files.NextSavePath, TestContext.Current.CancellationToken));
        Assert.Equal(2, read.QueryCount);
        Assert.Equal("OU=IT,DC=contoso,DC=test", Assert.Single(Assert.Single(read.Root.Folders).Queries).BaseDn);
        Assert.Equal(
            (NotificationSeverity.Warning, "Exported queries: 2 to out.xml. 1 of them have quick or saved filters that are not in the file: the XML format holds one LDAP filter."),
            harness.Notifications.Items[^1]);

        // One query: from its node (also a view under Views), as a single QUERY element.
        await shell.ExportSavedQueriesCommand.ExecuteAsync(shell.Tree.FindViewNode("v"));
        var one = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(harness.Files.NextSavePath, TestContext.Current.CancellationToken));
        Assert.Contains("<QUERY>", one, StringComparison.Ordinal);
        Assert.DoesNotContain("<FOLDER>", one, StringComparison.Ordinal);
        Assert.Equal((NotificationSeverity.Success, "Exported queries: 1 to out.xml."), harness.Notifications.Items[^1]);

        // The selected folder, when the command has no parameter.
        shell.Tree.SelectSilently(shell.Tree.FindQueryFolderNode(konta.Id)!);
        await shell.ExportSavedQueriesCommand.ExecuteAsync(null);
        var branch = AducSavedQueryXml.Read(await File.ReadAllBytesAsync(harness.Files.NextSavePath, TestContext.Current.CancellationToken));
        Assert.Equal(("Konta", 1), (branch.Root.Name, branch.QueryCount));
    }

    [Fact]
    public async Task ImportViewsJson_HasASizeLimit_AndCarriesTheFolders()
    {
        var (shell, harness) = await CreateShellAsync();
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "views.json");

        await File.WriteAllTextAsync(path, new string(' ', ViewLibrary.MaxFileBytes + 1), TestContext.Current.CancellationToken);
        harness.Files.NextOpenPath = path;
        await shell.ImportViewsCommand.ExecuteAsync(null);
        Assert.Equal("The file is too large (limit 4 MB).", harness.Dialogs.Errors[^1].Message);

        await File.WriteAllTextAsync(
            path,
            """{"format":"AdMng.Views","version":1,"views":[{"name":"q","filter":"(a=b)","baseDn":"{domain}","queryFolderId":"f"}],"folders":[{"id":"f","name":"Z pliku","parentId":"root"}]}""",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            TestContext.Current.CancellationToken);
        await shell.ImportViewsCommand.ExecuteAsync(null);

        var imported = Assert.Single(harness.Views.QueryFolders);
        Assert.Equal("Z pliku", imported.Name);
        Assert.Equal(imported.Id, Assert.Single(harness.Views.SavedViews).QueryFolderId);
    }

    [Fact]
    public void Polish_HasEveryText()
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        foreach (var key in typeof(L.SavedQueries).GetFields().Select(f => (string)f.GetRawConstantValue()!))
        {
            Assert.DoesNotContain("[", localizer[key], StringComparison.Ordinal);
        }
    }
}
