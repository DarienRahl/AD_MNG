using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Extract values" (docs/dev/p4-extract-values.md): the entry points of the window. Nothing here reads or writes: the window
// reads when the operator asks it to.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] ExtractionStateCommands => [ExtractValuesCommand, ExtractMemberValuesCommand];

    private bool CanExtractValues() => IsConnected;

    private bool CanExtractMemberValues() => IsConnected && CurrentSelection is [{ Kind: ObjectKind.Group }];

    /// <summary>
    /// <em>Wyciągnij wartości…</em>: the window with the source of the place it was asked for. <paramref name="target"/> is the
    /// DN of a container or the node of a saved view (the tree's context menus); without one (menus and palette) the selection
    /// of the list is the source - a single container stands for itself - else the saved view shown, else the current
    /// container (the one shown, selected in the tree, or the domain).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExtractValues))]
    private async Task ExtractValuesAsync(object? target)
    {
        if (Sessions.Current is not { } session)
        {
            return;
        }

        var start = target switch
        {
            string dn => ExtractValuesStart.ForContainer(dn),
            ViewNodeViewModel { SavedView: { } view } => ExtractValuesStart.ForSavedView(view.Id),
            _ => ExtractionStartHere(session),
        };
        await _dialogs.ShowExtractValuesAsync(start).ConfigureAwait(true);
    }

    /// <summary><em>Wyciągnij wartości członków…</em>: the members of the one group selected.</summary>
    [RelayCommand(CanExecute = nameof(CanExtractMemberValues))]
    private Task ExtractMemberValuesAsync() => CurrentSelection is [{ Kind: ObjectKind.Group } row]
        ? _dialogs.ShowExtractValuesAsync(ExtractValuesStart.ForGroup(row.Dn))
        : Task.CompletedTask;

    private ExtractValuesStart ExtractionStartHere(IDirectorySession session)
    {
        switch (CurrentSelection)
        {
            case [{ IsContainer: true } container]:
                return ExtractValuesStart.ForContainer(container.Dn);

            case { Count: > 0 }:
                WarnAboutRowsStillLoading();
                return ExtractValuesStart.ForSelection(OrderedSelection().Select(r => r.Dn));
        }

        if (SelectedDocument?.Location is { Kind: ListLocationKind.View, ViewId: { } id } && _views.FindView(id) is not null)
        {
            return ExtractValuesStart.ForSavedView(id);
        }

        return ExtractValuesStart.ForContainer(CurrentContainerDn ?? session.Info.DefaultNamingContext);
    }

    /// <summary>
    /// A virtual list selects rows it has not read yet; their objects are not known and so are not part of the source. The
    /// window shows how many objects it has, and this says why that can be fewer than the rows selected.
    /// </summary>
    private void WarnAboutRowsStillLoading()
    {
        var loading = SelectedDocument is { IsVirtual: true, SelectedItems: { } items }
            ? items.OfType<ObjectRowViewModel>().Count(r => r.IsPlaceholder)
            : 0;
        if (loading > 0)
        {
            _notifications.Show(NotificationSeverity.Warning, Localizer.Format(L.Extraction.SkippedLoading, loading));
        }
    }

    private IEnumerable<CommandDescriptor> ExtractionCommandDescriptors()
    {
        const string obj = L.CommandCategories.Object;
        yield return new("object.extractValues", L.Extraction.Command, obj, string.Empty, ExtractValuesCommand);
        yield return new("object.extractMemberValues", L.Extraction.MembersCommand, obj, string.Empty, ExtractMemberValuesCommand)
        {
            MenuTitleKey = L.Extraction.MembersMenuCommand,
        };
    }
}
