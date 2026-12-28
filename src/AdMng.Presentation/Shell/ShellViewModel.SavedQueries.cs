using System.Text;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>The parameter of <c>MoveQueryCommand</c> (a view) and <c>MoveQueryFolderCommand</c> (a folder).</summary>
/// <param name="Id">The id of the view or the folder that moves.</param>
/// <param name="FolderId">
/// The destination: a folder of <em>Saved queries</em>, <see cref="SavedQueryFolders.RootId"/> for its root, or null for
/// <em>Views</em> (views only).
/// </param>
public sealed record SavedQueryMove(string Id, string? FolderId);

/// <summary>A destination that <em>Move to</em> of the tree menu offers.</summary>
/// <param name="Label">The destination ("Views", "Saved queries" or the folder's path).</param>
/// <param name="Request">The command parameter.</param>
public sealed record SavedQueryMoveTarget(string Label, SavedQueryMove Request);

/// <summary>
/// The commands of <em>Saved queries</em> (docs/dev/p4-saved-queries.md): new query and folder, rename, move, delete, and
/// the XML files of saved queries. Nothing of this writes to the directory: a saved query is a setting.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The most queries the preview of an import lists.</summary>
    internal const int PreviewedQueries = 15;

    /// <summary>The most rejected entries the preview of an import lists.</summary>
    internal const int PreviewedRejections = 10;

    private const int PreviewedFilterLength = 80;
    private const string PathSeparator = " \u203a ";

    private IEnumerable<CommandDescriptor> SavedQueryCommandDescriptors() =>
    [
        new("queries.new", L.SavedQueries.NewQueryCommand, L.CommandCategories.View, string.Empty, NewQueryCommand),
        new("queries.newFolder", L.SavedQueries.NewFolderCommand, L.CommandCategories.View, string.Empty, NewQueryFolderCommand),
        new("queries.importXml", L.SavedQueries.ImportCommand, L.CommandCategories.View, string.Empty, ImportSavedQueriesCommand),
        new("queries.exportXml", L.SavedQueries.ExportCommand, L.CommandCategories.View, string.Empty, ExportSavedQueriesCommand),
    ];

    private IRelayCommand[] SavedQueryStateCommands => [ImportSavedQueriesCommand, ExportSavedQueriesCommand];

    /// <summary>"New query…": the view editor for a new query in the folder of the parameter or of the selected node.</summary>
    [RelayCommand]
    private Task NewQueryAsync(object? parameter) =>
        EditAndSaveViewAsync(new SavedView { QueryFolderId = TargetQueryFolder(parameter) }, isNew: true);

    /// <summary>"New folder…" under the folder of the parameter or of the selected node.</summary>
    [RelayCommand]
    private async Task NewQueryFolderAsync(object? parameter)
    {
        var parentId = TargetQueryFolder(parameter);
        if (_views.CheckNewFolder(parentId) is { } blocked)
        {
            await ShowQueryProblemAsync(blocked).ConfigureAwait(true);
            return;
        }

        var name = await _dialogs.AskNameAsync(new NamePrompt(
            Localizer[L.SavedQueries.NewFolderTitle], Localizer[L.Views.Name], string.Empty, n => FolderNameError(n, parentId, null))).ConfigureAwait(true);
        if (name is null)
        {
            return;
        }

        var result = await _views.CreateFolderAsync(name, parentId).ConfigureAwait(true);
        if (result.Problem is { } problem)
        {
            await ShowQueryProblemAsync(problem).ConfigureAwait(true);
            return;
        }

        Tree.ExpandQueryFolder(parentId);
    }

    [RelayCommand]
    private async Task RenameQueryFolderAsync(QueryFolderNodeViewModel? node)
    {
        if (node is null || node.IsRoot || _views.QueryFolders.FirstOrDefault(f => f.Id == node.FolderId) is not { } folder)
        {
            return;
        }

        var name = await _dialogs.AskNameAsync(new NamePrompt(
            Localizer[L.SavedQueries.RenameFolderTitle], Localizer[L.Views.Name], folder.Name, n => FolderNameError(n, folder.ParentId, folder.Id))).ConfigureAwait(true);
        if (name is null || name == folder.Name)
        {
            return;
        }

        if (await _views.RenameFolderAsync(folder.Id, name).ConfigureAwait(true) is { } problem)
        {
            await ShowQueryProblemAsync(problem).ConfigureAwait(true);
        }
    }

    /// <summary>Deletes a folder with everything in it, after a confirmation that names how much that is.</summary>
    [RelayCommand]
    private async Task DeleteQueryFolderAsync(QueryFolderNodeViewModel? node)
    {
        if (node is null || node.IsRoot || _views.QueryFolders.FirstOrDefault(f => f.Id == node.FolderId) is not { } folder)
        {
            return;
        }

        var counts = _views.FolderContents(folder.Id);
        var message = Localizer.Format(L.SavedQueries.DeleteFolderConfirm, folder.Name, counts.Queries, counts.Subfolders);
        if (!await _dialogs.ConfirmAsync(Localizer[L.SavedQueries.DeleteFolderTitle], message, destructive: true).ConfigureAwait(true))
        {
            return;
        }

        if (await _views.DeleteFolderAsync(folder.Id, counts).ConfigureAwait(true) is { } problem)
        {
            await ShowQueryProblemAsync(problem).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task MoveQueryFolderAsync(SavedQueryMove? move)
    {
        if (move?.FolderId is not { } target)
        {
            return;
        }

        if (await _views.MoveFolderAsync(move.Id, target).ConfigureAwait(true) is { } problem)
        {
            await ShowQueryProblemAsync(problem).ConfigureAwait(true);
            return;
        }

        Tree.ExpandQueryFolder(target);
    }

    /// <summary>Moves a view or query to a folder of <em>Saved queries</em> or back to <em>Views</em>.</summary>
    [RelayCommand]
    private async Task MoveQueryAsync(SavedQueryMove? move)
    {
        if (move is null)
        {
            return;
        }

        if (!await _views.MoveViewToFolderAsync(move.Id, move.FolderId).ConfigureAwait(true))
        {
            await ShowQueryProblemAsync(QueryFolderProblem.NotFound).ConfigureAwait(true);
            return;
        }

        if (move.FolderId is { } folder)
        {
            Tree.ExpandQueryFolder(folder);
        }
    }

    [RelayCommand]
    private async Task RenameViewAsync(ViewNodeViewModel? node)
    {
        if (node?.SavedView is not { } view)
        {
            return;
        }

        var title = Localizer[view.QueryFolderId is null ? L.SavedQueries.RenameViewTitle : L.SavedQueries.RenameQueryTitle];
        var name = await _dialogs.AskNameAsync(new NamePrompt(title, Localizer[L.Views.Name], view.Name, ViewNameError)).ConfigureAwait(true);
        if (name is null || name == view.Name || _views.FindView(view.Id) is not { } current)
        {
            return;
        }

        var renamed = current with { Name = SavedQueryFolders.CleanName(name) };
        await _views.SaveViewAsync(renamed).ConfigureAwait(true);
        ReloadViewTabs(renamed);
    }

    /// <summary>
    /// Reads a saved query XML file, shows what it would add to the folder of the parameter or of the selected node, and adds
    /// it only when confirmed. Nothing is run and nothing is overwritten.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task ImportSavedQueriesAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (Sessions.Current is not { } session)
        {
            return;
        }

        var namingContext = session.Info.DefaultNamingContext;
        var target = TargetQueryFolder(parameter);
        var title = Localizer[L.SavedQueries.ImportTitle];
        var path = await _files.OpenFileAsync(title, [new FileFilter(Localizer[L.SavedQueries.XmlFilter], "*.xml")]).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        SavedQueryImport parsed;
        try
        {
            var content = await LimitedFile.ReadAsync(path, AducSavedQueryXml.MaxFileBytes, cancellationToken).ConfigureAwait(true)
                ?? throw new SavedQueryFileException(SavedQueryFileProblem.TooLarge);
            var localizer = Localizer;
            parsed = await Task.Run(
                () => AducSavedQueryXml.Read(content, n => localizer.Format(L.SavedQueries.DefaultQueryName, n)),
                cancellationToken).ConfigureAwait(true);
        }
        catch (SavedQueryFileException ex)
        {
            await _dialogs.ShowErrorAsync(title, FileProblemText(ex.Problem)).ConfigureAwait(true);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(title, Errors.Translate(ex)).ConfigureAwait(true);
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var branch = WithPortableBases(parsed.Root, namingContext);
        var plan = _views.PlanImport(branch, target);
        if (plan.Problem is { } blocked)
        {
            await ShowQueryProblemAsync(blocked).ConfigureAwait(true);
            return;
        }

        var nothing = plan.Queries.Count == 0 && plan.Folders.Count == 0;
        var preview = ImportPreview(plan, parsed, target, nothing);
        if (nothing)
        {
            await _dialogs.ShowInfoAsync(title, preview).ConfigureAwait(true);
            return;
        }

        if (!await _dialogs.ConfirmAsync(title, preview, destructive: false).ConfigureAwait(true))
        {
            return;
        }

        var added = await _views.ImportQueriesAsync(branch, target).ConfigureAwait(true);
        if (added.Problem is { } problem)
        {
            await ShowQueryProblemAsync(problem).ConfigureAwait(true);
            return;
        }

        Tree.ExpandQueryFolder(target);
        _notifications.Show(
            parsed.Rejected.Count > 0 ? NotificationSeverity.Warning : NotificationSeverity.Success,
            Localizer.Format(L.SavedQueries.Imported, added.Queries.Count, added.Folders.Count, added.Skipped));
    }

    /// <summary>
    /// Writes a saved query XML file: the query of the parameter, the folder of the parameter or of the selected node, else
    /// all saved queries. The domain of the window takes the place of <c>{domain}</c>.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task ExportSavedQueriesAsync(object? parameter)
    {
        if (Sessions.Current is not { } session)
        {
            return;
        }

        var namingContext = session.Info.DefaultNamingContext;
        var export = (parameter ?? Tree.SelectedNode) switch
        {
            ViewNodeViewModel { SavedView: { } view } when parameter is not null => ViewLibrary.ToBranch(_views.FindView(view.Id) ?? view, namingContext),
            QueryFolderNodeViewModel folder => _views.ToBranch(folder.FolderId, namingContext),
            _ => _views.ToBranch(SavedQueryFolders.RootId, namingContext),
        };
        var title = Localizer[L.SavedQueries.ExportTitle];
        if (export.QueryCount == 0)
        {
            _notifications.Show(NotificationSeverity.Warning, Localizer[L.SavedQueries.NothingToExport]);
            return;
        }

        var path = await _files.SaveFileAsync(title, "queries.xml", [new FileFilter(Localizer[L.SavedQueries.XmlFilter], "*.xml")]).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(path, AducSavedQueryXml.Write(export.Branch)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(title, Errors.Translate(ex)).ConfigureAwait(true);
            return;
        }

        var message = Localizer.Format(L.SavedQueries.Exported, export.QueryCount, Path.GetFileName(path));
        if (export.WithoutFilters > 0)
        {
            message += " " + Localizer.Format(L.SavedQueries.ExportedWithoutFilters, export.WithoutFilters);
        }

        _notifications.Show(export.WithoutFilters > 0 ? NotificationSeverity.Warning : NotificationSeverity.Success, message);
    }

    /// <summary>
    /// Where <em>Move to</em> of a view, a query or a folder can go: <em>Views</em> (not for a folder), <em>Saved queries</em>
    /// and its folders, without the place it is in and without places a folder cannot go.
    /// </summary>
    public IReadOnlyList<SavedQueryMoveTarget> QueryMoveTargets(TreeNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        switch (node)
        {
            case ViewNodeViewModel { SavedView: { } view }:
            {
                var places = new List<(string? Id, string Label)>
                {
                    (null, Localizer[L.Tree.Views]),
                    (SavedQueryFolders.RootId, Localizer[L.SavedQueries.RootTitle]),
                };
                places.AddRange(FoldersInTreeOrder().Select(f => ((string?)f.Id, FolderPath(f.Id))));
                return [.. places
                    .Where(p => p.Id != view.QueryFolderId)
                    .Select(p => new SavedQueryMoveTarget(p.Label, new SavedQueryMove(view.Id, p.Id)))];
            }

            case QueryFolderNodeViewModel { IsRoot: false } folderNode:
            {
                var folders = _views.QueryFolders;
                if (folders.FirstOrDefault(f => f.Id == folderNode.FolderId) is not { } folder)
                {
                    return [];
                }

                var places = new List<(string Id, string Label)> { (SavedQueryFolders.RootId, Localizer[L.SavedQueries.RootTitle]) };
                places.AddRange(FoldersInTreeOrder().Select(f => (f.Id, FolderPath(f.Id))));
                return [.. places
                    .Where(p => p.Id != folder.ParentId && SavedQueryFolders.CanMove(folders, folder.Id, p.Id))
                    .Select(p => new SavedQueryMoveTarget(p.Label, new SavedQueryMove(folder.Id, p.Id)))];
            }

            default:
                return [];
        }
    }

    /// <summary>The folder a command applies to: that of its parameter, else that of the selected node, else the root.</summary>
    private string TargetQueryFolder(object? parameter) =>
        FolderOf(parameter) ?? FolderOf(Tree.SelectedNode) ?? SavedQueryFolders.RootId;

    private static string? FolderOf(object? node) => node switch
    {
        QueryFolderNodeViewModel folder => folder.FolderId,
        ViewNodeViewModel { SavedView.QueryFolderId: { } id } => id,
        _ => null,
    };

    private IEnumerable<SavedQueryFolder> FoldersInTreeOrder()
    {
        var folders = _views.QueryFolders;
        var comparer = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        IEnumerable<SavedQueryFolder> Below(string parentId) =>
            SavedQueryFolders.Children(folders, parentId).OrderBy(f => f.Name, comparer).SelectMany(f => Below(f.Id).Prepend(f));
        return Below(SavedQueryFolders.RootId);
    }

    private string FolderPath(string folderId) =>
        string.Join(PathSeparator, SavedQueryFolders.Path(_views.QueryFolders, folderId).Select(f => f.Name));

    private string? FolderNameError(string name, string parentId, string? folderId) =>
        _views.CheckFolderName(name, parentId, folderId) is { } problem ? QueryProblemText(problem) : null;

    private string? ViewNameError(string name) =>
        SavedQueryFolders.CleanName(name).Length == 0 ? QueryProblemText(QueryFolderProblem.NameEmpty)
        : name.Trim().Length > SavedQueryFolders.MaxNameLength ? QueryProblemText(QueryFolderProblem.NameTooLong)
        : null;

    private Task ShowQueryProblemAsync(QueryFolderProblem problem) =>
        _dialogs.ShowErrorAsync(Localizer[L.SavedQueries.RootTitle], QueryProblemText(problem));

    private string QueryProblemText(QueryFolderProblem problem) => problem switch
    {
        QueryFolderProblem.NameEmpty => Localizer[L.SavedQueries.NameEmpty],
        QueryFolderProblem.NameTooLong => Localizer.Format(L.SavedQueries.NameTooLong, SavedQueryFolders.MaxNameLength),
        QueryFolderProblem.NameTaken => Localizer[L.SavedQueries.NameTaken],
        QueryFolderProblem.TooDeep => Localizer.Format(L.SavedQueries.TooDeep, SavedQueryFolders.MaxDepth),
        QueryFolderProblem.TooMany => Localizer.Format(L.SavedQueries.TooManyFolders, SavedQueryFolders.MaxFolders),
        QueryFolderProblem.IntoItself => Localizer[L.SavedQueries.IntoItself],
        QueryFolderProblem.Changed => Localizer[L.SavedQueries.FolderChanged],
        _ => Localizer[L.SavedQueries.FolderGone],
    };

    private string FileProblemText(SavedQueryFileProblem problem) => problem switch
    {
        SavedQueryFileProblem.TooLarge => Localizer.Format(L.SavedQueries.FileTooLarge, AducSavedQueryXml.MaxFileBytes / (1024 * 1024)),
        SavedQueryFileProblem.TooMany => Localizer.Format(L.SavedQueries.FileTooMany, AducSavedQueryXml.MaxQueries, SavedQueryFolders.MaxFolders),
        SavedQueryFileProblem.NoQuery => Localizer[L.SavedQueries.FileNoQuery],
        _ => Localizer[L.SavedQueries.FileNotXml],
    };

    /// <summary>The bases of the file in portable form: a DN of the window's domain ends in <c>{domain}</c>; others stay.</summary>
    private static SavedQueryBranch WithPortableBases(SavedQueryBranch branch, string namingContext) => branch with
    {
        Folders = [.. branch.Folders.Select(f => WithPortableBases(f, namingContext))],
        Queries = [.. branch.Queries.Select(q => q with { BaseDn = SavedView.ToPortableDn(q.BaseDn, namingContext) })],
    };

    /// <summary>The text of the confirmation of an import: the counts, the target, the first queries and rejected entries.</summary>
    private string ImportPreview(SavedQueryImportPlan plan, SavedQueryImport parsed, string targetId, bool nothing)
    {
        var target = targetId == SavedQueryFolders.RootId
            ? Localizer[L.SavedQueries.RootTitle]
            : Localizer[L.SavedQueries.RootTitle] + PathSeparator + FolderPath(targetId);
        var text = new StringBuilder();
        text.AppendLine(Localizer.Format(L.SavedQueries.PreviewTarget, target));
        text.AppendLine(Localizer.Format(L.SavedQueries.PreviewQueries, plan.Queries.Count));
        text.AppendLine(Localizer.Format(L.SavedQueries.PreviewFolders, plan.Folders.Count));
        if (plan.Skipped > 0)
        {
            text.AppendLine(Localizer.Format(L.SavedQueries.PreviewSkipped, plan.Skipped));
        }

        if (parsed.Rejected.Count > 0)
        {
            text.AppendLine(Localizer.Format(L.SavedQueries.PreviewRejected, parsed.Rejected.Count));
        }

        var otherDomain = plan.Queries.Count(q => !q.BaseDn.Contains(SavedView.DomainPlaceholder, StringComparison.OrdinalIgnoreCase));
        if (otherDomain > 0)
        {
            text.AppendLine(Localizer.Format(L.SavedQueries.PreviewOtherDomain, otherDomain));
        }

        if (plan.Flattened)
        {
            text.AppendLine(Localizer.Format(L.SavedQueries.PreviewFlattened, SavedQueryFolders.MaxDepth));
        }

        AppendList(text, L.SavedQueries.PreviewListHeader, plan.Queries.Count, PreviewedQueries,
            plan.Queries.Select(q => $"\u2022 {q.Name}: {ShortFilter(q.Filter)}"));
        AppendList(text, L.SavedQueries.PreviewRejectedHeader, parsed.Rejected.Count, PreviewedRejections,
            parsed.Rejected.Select(r => $"\u2022 {r.Name}: {Localizer[ReasonKey(r.Reason)]}"));
        text.AppendLine();
        text.Append(Localizer[nothing ? L.SavedQueries.NothingToImport : L.SavedQueries.PreviewQuestion]);
        return text.ToString();
    }

    private void AppendList(StringBuilder text, string headerKey, int count, int limit, IEnumerable<string> lines)
    {
        if (count == 0)
        {
            return;
        }

        text.AppendLine();
        text.AppendLine(Localizer[headerKey]);
        foreach (var line in lines.Take(limit))
        {
            text.AppendLine(line);
        }

        if (count > limit)
        {
            text.AppendLine(Localizer.Format(L.SavedQueries.PreviewMore, count - limit));
        }
    }

    private static string ShortFilter(string filter)
    {
        var line = string.Join(' ', filter.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= PreviewedFilterLength)
        {
            return line;
        }

        var end = PreviewedFilterLength - 1;
        return line[..(char.IsHighSurrogate(line[end - 1]) ? end - 1 : end)] + "\u2026";
    }

    private static string ReasonKey(SavedQueryRejectionReason reason) => reason switch
    {
        SavedQueryRejectionReason.NoFilter => L.SavedQueries.ReasonNoFilter,
        SavedQueryRejectionReason.FilterTooLong => L.SavedQueries.ReasonFilterTooLong,
        SavedQueryRejectionReason.BadBaseDn => L.SavedQueries.ReasonBadBaseDn,
        _ => L.SavedQueries.ReasonBadFilter,
    };
}
