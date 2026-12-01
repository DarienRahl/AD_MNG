using AdMng.Core.Batch;

namespace AdMng.Core.Cards;

/// <summary>
/// "The same card" for <see cref="IValueAssignmentPlanner"/> and <see cref="CardHolderIndex"/>: values are the same when one
/// of their <see cref="CardValueReadings"/> gives the same bytes (design note docs/dev/phase3-card-assignment.md D12, D13).
/// </summary>
/// <remarks>
/// A key is the reading's bytes as upper-case hex (<see cref="CardUid.ToHex"/>). A reading always has 4, 7 or 10 bytes
/// (<see cref="CardValueReadings"/> pads a hex value), and <see cref="KeyOf"/> pads a UID of another length in the same way,
/// so the bytes a reader sent find a hex value written for them in the card's byte order, leading zeros or not. Where the
/// keys of a written value are more than its bytes (digits only, <c>Reversed</c> with another length), only
/// <see cref="CardHolderIndex.FindValue"/> of that value agrees with the planner (D12 as built). A value with no reading
/// (written "as sent", e.g. with letters) gets one key of its text with the separators removed and case ignored, reading
/// <see cref="TextReading"/>, so equal "as sent" values are still found; such a key never equals a reading's key.
/// </remarks>
public sealed class CardUidKeyer : IValueKeyer
{
    /// <summary>The reading of the key of a value that is neither hex nor decimal.</summary>
    public const string TextReading = "text";

    public static CardUidKeyer Instance { get; } = new();

    /// <summary>
    /// The key of a UID as the reader sent it (what <see cref="CardHolderIndex.Find(CardUid)"/> looks up): its bytes, a UID
    /// of another length than 4, 7 or 10 bytes left-padded with zeros like the hex reading of a stored value, so the
    /// program's own value of such a UID (any hex format in the card's order, leading zeros or not) is found.
    /// </summary>
    public static string KeyOf(CardUid uid)
    {
        ArgumentNullException.ThrowIfNull(uid);
        return uid.IsMifareLength ? uid.ToHex() : Convert.ToHexString(CardNumbers.LeftPadded(uid.Bytes));
    }

    /// <summary>
    /// One key per distinct reading bytes, in the order of <see cref="CardValueReadings.Of"/> (the first reading of equal
    /// bytes is kept), or the one text key of a value without readings (none for an empty value).
    /// </summary>
    public IReadOnlyCollection<ValueKey> KeysOf(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var keys = new List<ValueKey>(4);
        foreach (var reading in CardValueReadings.Of(value))
        {
            var key = reading.Uid.ToHex();
            if (!keys.Exists(k => string.Equals(k.Key, key, StringComparison.Ordinal)))
            {
                keys.Add(new ValueKey(key, reading.Token));
            }
        }

        if (keys.Count == 0 && CardValueReadings.Normalize(value) is { Length: > 0 } text)
        {
            keys.Add(new ValueKey(TextReading + ":" + text, TextReading));
        }

        return keys;
    }
}
