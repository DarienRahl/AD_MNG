using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// ADUC's permission-based options of the selected objects (design note docs/dev/p5-acl.md):
/// <c>object.permissionOptions</c> opens the window with the state of each option and a choice for it - category Object,
/// no shortcut, in the context menu of the list and the Object menu. For one object the check boxes of its properties do
/// the same.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The descriptor of the window (spliced into the palette with the other object commands).</summary>
    private IEnumerable<CommandDescriptor> PermissionCommandDescriptors() =>
    [
        new("object.permissionOptions", L.PermissionOptions.Command, L.CommandCategories.Object, string.Empty, ShowPermissionOptionsCommand),
    ];

    /// <summary>The command above, re-evaluated when the selection changes.</summary>
    private IRelayCommand[] PermissionStateCommands => [ShowPermissionOptionsCommand];

    /// <summary><em>Permission options…</em>: the window for the selected objects (one window per call, as ADUC's dialogs).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task ShowPermissionOptionsAsync()
    {
        var selection = CurrentSelection;
        return selection.Count == 0 ? Task.CompletedTask : _dialogs.ShowPermissionOptionsAsync(Dns(selection));
    }
}
