using System.Windows.Controls;

namespace AdMng.App.Cards;

/// <summary>
/// The view of a card window of the keyboard (design note docs/dev/phase3-card-lookup.md L3): what the window's keyboard behaviour
/// (<see cref="Behaviors.CardScanInput"/>) needs from the element that holds the scan box – the card step of the walk
/// (<see cref="CardWalkView"/>) and the window of <em>Find card owner</em> (<see cref="CardOwnerWindow"/>). The view attaches itself
/// to the behaviour of its window when it is loaded and detaches when it is unloaded; lines go to the scan box only while it is
/// attached.
/// </summary>
internal interface ICardScanView
{
    /// <summary>The scan box: every character typed anywhere in the window goes here while the window takes lines (D4 b).</summary>
    TextBox ScanBox { get; }

    /// <summary>The line of the scan box: its characters with their times, and its end (D4 c, f).</summary>
    CardLineInput ScanLine { get; }

    /// <summary>
    /// The box of a typed entry while it is open – it ends its own lines, and its view model rejects a line at reader speed there
    /// (the walk's <em>Type a number…</em>) – else null.
    /// </summary>
    TextBox? OpenTypedBox { get; }

    /// <summary>
    /// Focuses the box the operator types into now. In a window that is not active only the window's logical focus moves: focusing
    /// an element of an inactive window activates it on Windows and would take the keyboard from where the operator works.
    /// </summary>
    void FocusInput();
}
