namespace AdMng.Core.Cards;

/// <summary>
/// The walk's markers that go to the plan as warnings (design note docs/dev/phase3-card-assignment.md D3, D13): each code
/// of <see cref="Batch.ValueAssignment.WarningCodes"/> becomes a warning without arguments, localized through
/// <c>Issue.&lt;Code&gt;</c>. "2 cards" is the planner's own <see cref="Batch.IssueCodes.SecondValue"/>.
/// </summary>
public static class CardIssueCodes
{
    /// <summary>The number was typed (or came at typing speed), not read by the reader.</summary>
    public const string TypedByHand = "CardTypedByHand";

    /// <summary>A scan of this walk was replaced by this one.</summary>
    public const string Replaced = "CardReplaced";

    /// <summary>The card was moved here from another person of this walk.</summary>
    public const string Moved = "CardMoved";

    /// <summary>Hex input with digits only (the reader may send decimal).</summary>
    public const string DigitsOnly = "CardDigitsOnly";

    /// <summary>A UID length other than 4, 7 or 10 bytes, accepted by "Accept other lengths".</summary>
    public const string UnusualLength = "CardUnusualLength";

    /// <summary>Every code, for the localization tests.</summary>
    public static IReadOnlyList<string> All { get; } = [TypedByHand, Replaced, Moved, DigitsOnly, UnusualLength];
}
