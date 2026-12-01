namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>The tones of the card walk (design note docs/dev/phase3-card-assignment.md D4).</summary>
public enum ScanTone
{
    /// <summary>A card was assigned: a short high tone.</summary>
    Accepted,

    /// <summary>A scan was rejected: a low tone.</summary>
    Rejected,

    /// <summary>Something needs a look (a late conflict, a stray scan, a question): two tones.</summary>
    Attention,
}

/// <summary>
/// Plays the walk's tones (D4). The App implementation plays WAV tones generated in memory (no sound file, not the Windows
/// sound scheme); hosts without sound use <see cref="SilentScanFeedback"/>. Every tone also has a visual twin, the flash of
/// the scan box, which the view shows whatever this does. Must not block: a tone is fire and forget.
/// </summary>
public interface IScanFeedback
{
    void Play(ScanTone tone);
}

/// <summary>Plays nothing (tests, the smoke test, hosts without sound).</summary>
public sealed class SilentScanFeedback : IScanFeedback
{
    public static SilentScanFeedback Instance { get; } = new();

    public void Play(ScanTone tone)
    {
    }
}
