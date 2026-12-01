using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>Records the tones the card walk plays (design note docs/dev/phase3-card-assignment.md D4) instead of playing them.</summary>
internal sealed class RecordingScanFeedback : IScanFeedback
{
    private readonly List<ScanTone> _tones = [];

    /// <summary>The tones played, oldest first.</summary>
    public IReadOnlyList<ScanTone> Tones => _tones;

    public void Play(ScanTone tone) => _tones.Add(tone);
}
