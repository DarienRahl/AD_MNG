using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AdMng.Core.Cards;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// A reader in keyboard emulation as a card source (design note docs/dev/phase3-card-assignment.md D17): the view hands
/// every finished line of the scan box to <see cref="Submit"/> (through the walk's <c>SubmitLine</c>), the line is told scan
/// or typed by its timing (D4) and queued, and the walk reads it from <see cref="ReadAsync"/> like any other source.
/// </summary>
/// <remarks>
/// The queue lives in memory only, and <see cref="DisposeAsync"/> drops what it still holds (rule 1); nothing here logs a
/// line. One walk reads the source at a time.
/// </remarks>
public sealed class KeyboardCardSource : ICardSource
{
    /// <summary>The name of the source – never a card value.</summary>
    public const string SourceName = "Keyboard";

    // One reader (the walk). Continuations run synchronously: a line submitted on the UI thread reaches the walk before
    // Submit returns, so the scan box never sees the walk lag behind it (a source on another thread hands its reads to the
    // UI thread through the walk's dispatcher).
    private readonly Channel<CardRead> _reads = Channel.CreateUnbounded<CardRead>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = true });
    private readonly TimeProvider _time;
    private KeyboardLineClassifier _classifier;

    /// <param name="classifier">Scan or typed (the settings' scan gap); null = the default gap.</param>
    /// <param name="time">The clock of <see cref="CardRead.At"/>; null = the system clock.</param>
    public KeyboardCardSource(KeyboardLineClassifier? classifier = null, TimeProvider? time = null)
    {
        _classifier = classifier ?? KeyboardLineClassifier.Default;
        _time = time ?? TimeProvider.System;
    }

    public CardSourceKind Kind => CardSourceKind.Keyboard;

    public string Name => SourceName;

    /// <summary>Tells scans from typed lines; replaced when a check scan learns a gap (D6).</summary>
    public KeyboardLineClassifier Classifier
    {
        get => Volatile.Read(ref _classifier);
        set => Volatile.Write(ref _classifier, value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>
    /// Queues one line of the scan box (the line end removed, nothing else changed): <see cref="CardReadOrigin.KeyboardScan"/>
    /// or <see cref="CardReadOrigin.KeyboardTyped"/> by <see cref="Classifier"/>, with its largest gap (none for a line that
    /// did not come key by key: a timestamp count other than the character count). False for an empty line and once the
    /// source is disposed.
    /// </summary>
    public bool Submit(string text, KeyTiming timing)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(timing);
        if (text.Length == 0)
        {
            return false;
        }

        var origin = Classifier.Classify(text, timing) == KeyLineKind.Scan ? CardReadOrigin.KeyboardScan : CardReadOrigin.KeyboardTyped;
        return _reads.Writer.TryWrite(new CardRead(text, null, origin, _time.GetUtcNow())
        {
            LargestKeyGap = timing.Count == text.Length ? TimeSpan.FromMilliseconds(timing.LargestGap) : null,
        });
    }

    /// <summary>The lines in the order they were submitted, until <paramref name="cancellationToken"/> or <see cref="DisposeAsync"/>.</summary>
    public async IAsyncEnumerable<CardRead> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var read in _reads.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return read;
        }
    }

    /// <summary>Ends the reads and drops the lines not read yet.</summary>
    public ValueTask DisposeAsync()
    {
        _reads.Writer.TryComplete();
        while (_reads.Reader.TryRead(out _))
        {
        }

        return ValueTask.CompletedTask;
    }

    public override string ToString() => $"KeyboardCardSource {{ ScanGap = {Classifier.ScanGap} }}";
}
