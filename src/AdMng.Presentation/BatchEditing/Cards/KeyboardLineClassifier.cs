namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>How a keyboard line arrived (design note docs/dev/phase3-card-assignment.md D4).</summary>
public enum KeyLineKind
{
    /// <summary>At reader speed: 4 or more characters, no gap larger than the scan gap.</summary>
    Scan,

    /// <summary>Any other line: accepted and marked "Typed by hand".</summary>
    Typed,
}

/// <summary>
/// Tells a reader in keyboard emulation from a person typing, by timing (design note docs/dev/phase3-card-assignment.md D4,
/// D5, D6). The card window's behaviour, the process-wide guard of stray scans and the walk use the same thresholds, so
/// they cannot disagree. Pure and immutable: a learned gap gives a new classifier.
/// </summary>
/// <remarks>
/// All times are milliseconds of <see cref="Environment.TickCount"/> (<c>TextCompositionEventArgs.Timestamp</c>); every
/// difference is taken unchecked, so the wrap of the tick count does not matter, and a time before the one it is compared
/// with is never "within" a window.
/// </remarks>
public sealed class KeyboardLineClassifier
{
    /// <summary>The scan gap until a check scan learned one (D4).</summary>
    public const int DefaultScanGap = 50;

    /// <summary>The smallest scan gap (D4: the learned gap is between 30 and 100 ms).</summary>
    public const int MinScanGap = 30;

    /// <summary>The largest scan gap.</summary>
    public const int MaxScanGap = 100;

    /// <summary>The shortest scan in the card window (D4).</summary>
    public const int MinScanLength = 4;

    /// <summary>The shortest run the guard stops in other windows (D5): a fast typist does not keep up 6 keys under the gap.</summary>
    public const int GuardRunLength = 6;

    /// <summary>An Enter or Tab with an empty box this soon after a line end is a reader suffix or repeat (D4 d).</summary>
    public const int LineEndEchoWindow = 150;

    /// <summary>The scan-speed run that, followed by <see cref="UnendedSilence"/>, means the reader sends no line end (D4).</summary>
    public const int UnendedRunLength = 8;

    /// <summary>The silence after such a run (D4: 1 s).</summary>
    public const int UnendedSilence = 1_000;

    /// <summary>"End lines after a pause": the silence that ends a line (D4: 300 ms).</summary>
    public const int PauseLineEnd = 300;

    /// <param name="scanGap">The largest gap between the characters of a scan, clamped to <see cref="MinScanGap"/>–<see cref="MaxScanGap"/>.</param>
    public KeyboardLineClassifier(int scanGap = DefaultScanGap)
    {
        ScanGap = Math.Clamp(scanGap, MinScanGap, MaxScanGap);
    }

    /// <summary>The classifier with the default gap.</summary>
    public static KeyboardLineClassifier Default { get; } = new();

    /// <summary>The largest gap between the characters of a scan, in milliseconds.</summary>
    public int ScanGap { get; }

    /// <summary>
    /// The scan gap the check scan sets (D6): 1.5 × the largest gap it measured, rounded up, between
    /// <see cref="MinScanGap"/> and <see cref="MaxScanGap"/>.
    /// </summary>
    public static int LearnedGap(int largestMeasured) =>
        Math.Clamp((int)Math.Min(((Math.Max(largestMeasured, 0) * 3L) + 1) / 2, int.MaxValue), MinScanGap, MaxScanGap);

    /// <summary>A classifier with the gap learned from the reads of a check scan (the largest gap of any of them).</summary>
    public KeyboardLineClassifier Learn(IEnumerable<KeyTiming> checkReads)
    {
        ArgumentNullException.ThrowIfNull(checkReads);
        var reads = checkReads.ToList();
        if (reads.Count == 0)
        {
            throw new ArgumentException("The check scan has no reads to learn from.", nameof(checkReads));
        }

        return new KeyboardLineClassifier(LearnedGap(reads.Max(r => r.LargestGap)));
    }

    /// <summary>
    /// A scan when the line has <see cref="MinScanLength"/> or more characters, each with its own timestamp, and no gap
    /// larger than <see cref="ScanGap"/>; else typed. A line with a timestamp count other than its character count (pasted,
    /// composed or corrected) did not come key by key and is typed.
    /// </summary>
    public KeyLineKind Classify(string text, KeyTiming timing)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(timing);
        return text.Length >= MinScanLength && timing.Count == text.Length && timing.LargestGap <= ScanGap
            ? KeyLineKind.Scan
            : KeyLineKind.Typed;
    }

    /// <summary>At least <paramref name="minimumLength"/> characters with no gap larger than the scan gap.</summary>
    public bool IsScanRun(KeyTiming run, int minimumLength)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Count >= minimumLength && run.LargestGap <= ScanGap;
    }

    /// <summary>
    /// An Enter or Tab at <paramref name="lineEnd"/> ends a scan (D5): the run is a scan run of at least
    /// <paramref name="minimumLength"/> characters (<see cref="GuardRunLength"/> in other windows,
    /// <see cref="MinScanLength"/> in the card window) and the key comes within the scan gap of its last character.
    /// </summary>
    public bool EndsScanRun(KeyTiming run, int lineEnd, int minimumLength = GuardRunLength) =>
        IsScanRun(run, minimumLength) && run.Last is { } last && IsWithin(last, lineEnd, ScanGap);

    /// <summary>
    /// The reader sends no line end (D4): a scan run of <see cref="UnendedRunLength"/> or more characters followed by
    /// <see cref="UnendedSilence"/> of silence at <paramref name="now"/>.
    /// </summary>
    public bool LooksUnended(KeyTiming run, int now) =>
        IsScanRun(run, UnendedRunLength) && run.Last is { } last && unchecked(now - last) >= UnendedSilence;

    /// <summary>An Enter or Tab with an empty box within <see cref="LineEndEchoWindow"/> of the previous line end (D4 d).</summary>
    public static bool IsLineEndEcho(int previousLineEnd, int timestamp) => IsWithin(previousLineEnd, timestamp, LineEndEchoWindow);

    /// <summary>"End lines after a pause" (D4): <see cref="PauseLineEnd"/> of silence after the last character ends the line.</summary>
    public static bool PauseEndsLine(KeyTiming run, int now)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Last is { } last && unchecked(now - last) >= PauseLineEnd;
    }

    /// <summary>The gap from <paramref name="from"/> to <paramref name="to"/>, unchecked; a step back counts as 0.</summary>
    internal static int Gap(int from, int to) => Math.Max(unchecked(to - from), 0);

    /// <summary>Whether <paramref name="to"/> comes at most <paramref name="window"/> ms after <paramref name="from"/> (never before it).</summary>
    private static bool IsWithin(int from, int to, int window)
    {
        var gap = unchecked(to - from);
        return gap >= 0 && gap <= window;
    }

    public override string ToString() => $"KeyboardLineClassifier {{ ScanGap = {ScanGap} }}";
}
