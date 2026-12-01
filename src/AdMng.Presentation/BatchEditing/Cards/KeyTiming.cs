namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// When the characters of one keyboard line arrived (design note docs/dev/phase3-card-assignment.md D4): one timestamp per
/// character, in milliseconds, as <c>TextCompositionEventArgs.Timestamp</c> gives them (<see cref="Environment.TickCount"/>,
/// which wraps). The view collects them for the scan box; <see cref="KeyboardLineClassifier"/> tells a scan from a typed
/// line by them.
/// </summary>
/// <remarks>A timing is no card value: it is kept in memory only and never logged with the line (rule 1).</remarks>
public sealed class KeyTiming
{
    private readonly int[] _timestamps;

    /// <param name="timestamps">The timestamp of each character, oldest first.</param>
    public KeyTiming(IEnumerable<int> timestamps)
    {
        ArgumentNullException.ThrowIfNull(timestamps);
        _timestamps = [.. timestamps];
        for (var i = 1; i < _timestamps.Length; i++)
        {
            LargestGap = Math.Max(LargestGap, KeyboardLineClassifier.Gap(_timestamps[i - 1], _timestamps[i]));
        }
    }

    /// <summary>No characters (a line that did not come key by key).</summary>
    public static KeyTiming None { get; } = new([]);

    /// <summary>The timestamps, oldest first.</summary>
    public IReadOnlyList<int> Timestamps => _timestamps;

    /// <summary>The number of characters timed.</summary>
    public int Count => _timestamps.Length;

    /// <summary>The first character's timestamp, or null.</summary>
    public int? First => _timestamps.Length == 0 ? null : _timestamps[0];

    /// <summary>The last character's timestamp, or null.</summary>
    public int? Last => _timestamps.Length == 0 ? null : _timestamps[^1];

    /// <summary>
    /// The largest gap between two consecutive characters in milliseconds (0 for fewer than two). The difference is taken
    /// unchecked, so the wrap of the tick count does not matter; a step back counts as no gap.
    /// </summary>
    public int LargestGap { get; }

    /// <summary>This timing with one more character.</summary>
    public KeyTiming Append(int timestamp) => new([.. _timestamps, timestamp]);

    /// <summary>The counts only.</summary>
    public override string ToString() => $"KeyTiming {{ Count = {Count}, LargestGap = {LargestGap} }}";
}
