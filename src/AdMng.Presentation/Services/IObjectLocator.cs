namespace AdMng.Presentation.Services;

/// <summary>
/// <em>Show in the tree</em> from a window of the connection (design note docs/dev/phase3-card-lookup.md L9): the window asks,
/// the main window of the same connection answers – its shell opens the object's container and selects the object
/// (<c>ShellViewModel.LocateAsync</c>), and the App's main window comes to the front. One per connection window (scoped):
/// a request never reaches the main window of another connection.
/// </summary>
/// <remarks>Subscribers unsubscribe when they close. The DN is directory data: it is handed on in memory, never logged.</remarks>
public interface IObjectLocator
{
    /// <summary>An object was asked for (the argument is its DN), on the thread of <see cref="Request"/>.</summary>
    event EventHandler<string>? Requested;

    /// <summary>Asks the main window of this connection to show <paramref name="distinguishedName"/> in the tree and the list.</summary>
    void Request(string distinguishedName);
}

/// <summary>The default <see cref="IObjectLocator"/>: an event, nothing kept.</summary>
public sealed class ObjectLocator : IObjectLocator
{
    public event EventHandler<string>? Requested;

    public void Request(string distinguishedName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        Requested?.Invoke(this, distinguishedName);
    }

    /// <summary>Nothing of the requests (rule 1).</summary>
    public override string ToString() => nameof(ObjectLocator);
}
