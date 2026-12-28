using System.Windows;

namespace AdMng.App.Services;

/// <summary>"Paste a list" and the basket (docs/dev/p3-paste-list.md): one of each per connection window.</summary>
public sealed partial class ToolWindows
{
    /// <summary>Singleton key of the "Paste a list" window (one per connection window: it looks up on that connection).</summary>
    public const string PasteListKey = "tools:paste-list";

    /// <summary>Singleton key of the basket window (one per connection window: the basket is that of the connection).</summary>
    public const string BasketKey = "tools:basket";

    /// <summary>"Paste a list…" (modeless; an open one is activated).</summary>
    public Window ShowPasteList() => ShowSingleton(PasteListKey, () => Factory.CreatePasteList());

    /// <summary>The basket (modeless; an open one is activated).</summary>
    public Window ShowBasket() => ShowSingleton(BasketKey, () => Factory.CreateBasket());
}
