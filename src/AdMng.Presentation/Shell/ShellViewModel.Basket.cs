using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.PasteList;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Paste a list" and the basket (docs/dev/p3-paste-list.md): the entry points of the two windows and "Add to basket" of a
// selection. Nothing is written: the basket lives in memory only and writes go through the windows it hands objects to.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] BasketStateCommands => [ShowPasteListCommand, ShowBasketCommand, AddToBasketCommand];

    private bool CanUseBasket() => IsConnected && _basket is not null;

    // At least one selected object of a kind the basket takes (users, computers, groups and contacts).
    private bool CanAddToBasket() => CanUseBasket() && HasBasketSelection();

    // Selection leaves the "Loading…" rows of a virtual list out.
    private bool HasBasketSelection() => CurrentSelection.Any(r => BasketItem.TypeOf(r.Kind) != ExtractionObjectTypes.None);

    // Why "Add to basket" is off (the tool tip of the menu items): not connected, or nothing it can take is selected.
    private string? AddToBasketDisabledReason() => !IsConnected ? Localizer[L.Errors.NotConnected]
        : _basket is not null && !HasBasketSelection() ? Localizer[L.PasteList.NothingSelected]
        : null;

    /// <summary><em>Paste a list…</em>: the window of this connection (an open one is activated).</summary>
    [RelayCommand(CanExecute = nameof(CanUseBasket))]
    private Task ShowPasteListAsync() => CanUseBasket() ? _dialogs.ShowPasteListAsync() : Task.CompletedTask;

    /// <summary><em>Basket…</em>: the basket window of this connection (an open one is activated).</summary>
    [RelayCommand(CanExecute = nameof(CanUseBasket))]
    private Task ShowBasketAsync() => CanUseBasket() ? _dialogs.ShowBasketAsync() : Task.CompletedTask;

    /// <summary>
    /// <em>Add to basket</em>: reads the selected objects by DN and adds them, in the order of the list; the toast says how
    /// many were added and what was not. The read is abandoned when the session changes or the window closes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddToBasket))]
    private async Task AddToBasketAsync(CancellationToken cancellationToken)
    {
        if (_basket is not { } basket || Sessions.Current is not { } session || !CanAddToBasket())
        {
            return;
        }

        var loading = LoadingRowCount();
        var dns = OrderedSelection().Select(r => r.Dn).ToList();
        try
        {
            var outcome = await basket.AddAsync(dns, cancellationToken).ConfigureAwait(true);
            var (message, attention) = BasketFeedback.Added(Localizer, outcome, loading);
            _notifications.Show(attention ? NotificationSeverity.Warning : NotificationSeverity.Success, message);
        }
        catch (Exception ex) when (ex is OperationCanceledException or SessionEndedException)
        {
            // The session changed or the window closed meanwhile: the selection belongs to a list that is gone.
        }
        catch (Exception ex) when (ex is DirectoryException or ObjectDisposedException)
        {
            if (!cancellationToken.IsCancellationRequested && ReferenceEquals(Sessions.Current, session))
            {
                await _dialogs.ShowErrorAsync(Localizer[L.PasteList.AddFailed], Errors.Translate(ex)).ConfigureAwait(true);
            }
        }
    }

    /// <summary>The descriptor of <em>Add to basket</em> (spliced into the palette with the other object commands).</summary>
    private IEnumerable<CommandDescriptor> BasketCommandDescriptors() =>
    [
        new("object.addToBasket", L.PasteList.AddToBasketCommand, L.CommandCategories.Object, string.Empty, AddToBasketCommand)
        {
            DisabledReason = _ => AddToBasketDisabledReason(),
        },
    ];

    /// <summary>The descriptors of the two windows (spliced into the palette with the tool windows, after the CSV import).</summary>
    private IEnumerable<CommandDescriptor> PasteListCommandDescriptors() =>
    [
        new("tools.pasteList", L.PasteList.Command, L.CommandCategories.Tools, string.Empty, ShowPasteListCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
        new("tools.basket", L.PasteList.Basket.Command, L.CommandCategories.Tools, string.Empty, ShowBasketCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
    ];
}
