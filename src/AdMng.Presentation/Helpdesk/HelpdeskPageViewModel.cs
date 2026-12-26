using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// A helpdesk page that reads by itself, in the session of its sheet only: once that session ended - or another one is
/// current, as after "Change domain controller" - it reads nothing more and <em>Refresh</em> is off.
/// </summary>
public abstract partial class HelpdeskPageViewModel : PropertyPageViewModel
{
    private bool _sessionEnded;

    private protected HelpdeskPageViewModel(FieldContext context, string key, string title)
        : base(context, key, title)
    {
    }

    /// <summary>The page may read (and write): its session is the current one and has not ended.</summary>
    private protected bool IsSessionCurrent => !_sessionEnded && ReferenceEquals(Context.Services.Sessions.Current, Context.Session);

    internal override void EndSession()
    {
        _sessionEnded = true;

        // A running read ends without a message.
        Status.Operation?.Dispose();
        RefreshCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Reads the page again (a page that shows secrets drops them).</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => ReloadAsync();

    private bool CanRefresh() => IsSessionCurrent;

    /// <summary>Reads the page; does nothing when the session is not current.</summary>
    /// <param name="sheetRead">The token of the sheet's read when the page is read again with the object.</param>
    private protected abstract Task ReloadAsync(CancellationToken sheetRead = default);
}
