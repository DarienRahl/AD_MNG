using AdMng.Core.PasteList;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.PasteList;

/// <summary>
/// What "Add to basket" of a selection (a list or search results) says (docs/dev/p3-paste-list.md 6): the objects added, and
/// every one that was not and why. Counts only: no name or DN.
/// </summary>
internal static class BasketFeedback
{
    /// <summary>The sentence and whether something was left out (a warning then).</summary>
    /// <param name="localizer">Texts of the window.</param>
    /// <param name="outcome">What the basket made of the selection.</param>
    /// <param name="loading">Selected rows of a virtual list that were still loading (not part of the selection passed on).</param>
    public static (string Message, bool Attention) Added(ILocalizer localizer, BasketDnResult outcome, int loading)
    {
        var (result, missing) = outcome;
        var parts = new List<string> { localizer.Format(L.PasteList.Added, result.Added) };
        Add(L.PasteList.AlreadyThere, result.AlreadyThere);
        Add(L.PasteList.Refused, result.Refused);
        Add(L.PasteList.Missing, missing);
        if (result.Full > 0)
        {
            parts.Add(localizer.Format(L.PasteList.BasketFull, ObjectBasket.MaxItems, result.Full));
        }

        Add(L.PasteList.SkippedLoading, loading);
        return (string.Join(" ", parts), result.Refused > 0 || missing > 0 || result.Full > 0 || loading > 0);

        void Add(string key, int count)
        {
            if (count > 0)
            {
                parts.Add(localizer.Format(key, count));
            }
        }
    }
}
