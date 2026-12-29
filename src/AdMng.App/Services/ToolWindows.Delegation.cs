using System.Windows;
using AdMng.App.Delegation;

namespace AdMng.App.Services;

/// <summary>The delegation review window of phase 6 (docs/dev/p6-delegation.md 8): one per connection window.</summary>
public sealed partial class ToolWindows
{
    /// <summary>Singleton key of the delegation review window (one per connection window: it reads that connection's domain).</summary>
    public const string DelegationReviewKey = "tools:delegation-review";

    /// <summary>
    /// "Delegation review…" (modeless; an open one is activated). <paramref name="containerDn"/>: the OU or domain to review,
    /// preset as the root (also in an open window, unless a read runs there); null keeps the window's choice.
    /// </summary>
    public Window ShowDelegationReview(string? containerDn = null)
    {
        var window = ShowSingleton(DelegationReviewKey, () => Factory.CreateDelegationReview(containerDn));
        if (containerDn is not null && window is DelegationReviewWindow { ViewModel: { IsDisposed: false } open })
        {
            open.StartAt(containerDn);
        }

        return window;
    }
}
