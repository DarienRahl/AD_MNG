using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// <em>Assign cards…</em> (design note docs/dev/phase3-card-assignment.md D1): <c>object.assignCards</c>, category Object, no
/// shortcut, in the Action menu and the object list's context menu directly after <c>object.batchEdit</c>. It opens the batch
/// editor in Cards mode with the selected users and inetOrgPersons in the list's order (the view's selection is in click
/// order, D3); the other selected objects are counted, and the window says how many were left out.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The commands whose CanExecute depends on the selection (refreshed with the other state commands).</summary>
    private IRelayCommand[] CardsStateCommands => [AssignCardsCommand];

    /// <summary>The descriptor of <c>object.assignCards</c> (spliced into the palette after <c>object.batchEdit</c>).</summary>
    private IEnumerable<CommandDescriptor> CardsCommandDescriptors() =>
    [
        new("object.assignCards", L.Cards.Command, L.CommandCategories.Object, string.Empty, AssignCardsCommand)
        {
            DisabledReason = _ => CanAssignCards() ? null : Localizer[L.Cards.CommandDisabled],
        },
    ];

    /// <summary><em>Assign cards…</em>: the card walk over the selected people, in the list's order.</summary>
    [RelayCommand(CanExecute = nameof(CanAssignCards))]
    private Task AssignCardsAsync()
    {
        if (!CanAssignCards())
        {
            return Task.CompletedTask;
        }

        var request = CardAssignmentRequest.From(OrderedSelection().Select(r => (r.Dn, r.Kind)));
        return request.HasPeople
            ? _dialogs.ShowBatchEditorAsync(new BatchEditorRequest([]) { Cards = request })
            : Task.CompletedTask;
    }

    /// <summary>Connected, and the selection has at least one user or inetOrgPerson (one is enough, D1).</summary>
    private bool CanAssignCards() => IsConnected && CurrentSelection.Any(r => CardAssignmentRequest.IsCardKind(r.Kind));
}
