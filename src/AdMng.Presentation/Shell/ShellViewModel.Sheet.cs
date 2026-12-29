using AdMng.Core.Sheets;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Edit in a sheet" (docs/dev/p3-sheet-editor.md 10): the entry point of the window. Nothing here reads or writes: the window
// reads the selected objects itself, every write goes through its change plan, and the lists follow the change notification of
// the executor. The command has no shortcut and stands in the Action menu, the object list's context menu and the palette
// directly before the batch editor.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] SheetStateCommands => [ShowSheetEditorCommand];

    /// <summary>Connected, and the selection holds at least one object that can be a row of the sheet.</summary>
    private bool CanShowSheetEditor() => IsConnected && CurrentSelection.Any(r => SheetAttributes.IsRowKind(r.Kind));

    /// <summary>
    /// <em>Edytuj w arkuszu…</em>: the selected objects in the list's order. Those of other kinds are left out and counted by
    /// the window; selected rows that a virtual list has not read yet are left out, with a warning.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowSheetEditor))]
    private async Task ShowSheetEditorAsync()
    {
        if (!CanShowSheetEditor() || Sessions.Current is null)
        {
            return;
        }

        var loading = SelectedRowsStillLoading();
        if (loading > 0)
        {
            _notifications.Show(NotificationSeverity.Warning, Localizer.Format(L.Sheet.SkippedLoading, loading));
        }

        await _dialogs.ShowSheetEditorAsync(new SheetStart(OrderedSelection().Select(r => r.Dn))).ConfigureAwait(true);
    }

    private IEnumerable<CommandDescriptor> SheetCommandDescriptors() =>
    [
        new("object.sheetEditor", L.Sheet.Command, L.CommandCategories.Object, string.Empty, ShowSheetEditorCommand)
        {
            DisabledReason = _ => CanShowSheetEditor() ? null : Localizer[L.Sheet.CommandDisabled],
        },
    ];
}
