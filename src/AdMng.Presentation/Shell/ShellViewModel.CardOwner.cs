using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// <em>Find card owner…</em> (design note docs/dev/phase3-card-lookup.md L1): <c>tools.cardOwner</c>, category Tools, Ctrl+Shift+K,
/// enabled when connected, after <em>PowerShell…</em>; it opens the lookup window of this connection. And <em>Show in the
/// tree</em> of the connection's windows (L9): the shell answers its connection's <see cref="IObjectLocator"/> with
/// <see cref="LocateAsync"/>.
/// </summary>
public sealed partial class ShellViewModel
{
    // The connection's locator (scoped, like the shell); null in hosts without one.
    private IObjectLocator? _locator;

    /// <summary>The descriptor of <c>tools.cardOwner</c> (spliced into the palette after <c>tools.powershell</c>).</summary>
    private IEnumerable<CommandDescriptor> CardOwnerCommandDescriptors() =>
    [
        new("tools.cardOwner", L.CardOwner.Command, L.CommandCategories.Tools, "Ctrl+Shift+K", ShowCardOwnerCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
    ];

    /// <summary><em>Find card owner…</em>: the lookup window of this connection (an open one is activated).</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowCardOwnerAsync() => IsConnected ? _dialogs.ShowCardOwnerAsync() : Task.CompletedTask;

    /// <summary>Answers <em>Show in the tree</em> of the connection's windows until the shell is disposed.</summary>
    private void AttachObjectLocator(IObjectLocator? locator)
    {
        _locator = locator;
        if (locator is not null)
        {
            locator.Requested += OnObjectLocatorRequested;
        }
    }

    private void DetachObjectLocator()
    {
        if (_locator is not null)
        {
            _locator.Requested -= OnObjectLocatorRequested;
            _locator = null;
        }
    }

    private void OnObjectLocatorRequested(object? sender, string distinguishedName) =>
        _ = _lists.Dispatcher.RunAsync(() => LocateAsync(distinguishedName).Forget());
}
