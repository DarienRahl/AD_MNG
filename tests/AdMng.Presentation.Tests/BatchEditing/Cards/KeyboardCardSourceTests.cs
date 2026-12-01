using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// Keyboard emulation as an <see cref="ICardSource"/> (design note docs/dev/phase3-card-assignment.md D17): the view's lines
/// go through <c>Submit</c> into a channel, classified as scan or typed by their timing (D4), and the walk reads them like
/// any other source.
/// </summary>
public sealed class KeyboardCardSourceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 30, 0, TimeSpan.Zero);

    private static KeyTiming Even(int count, int gap) => new(Enumerable.Range(0, count).Select(i => 1_000 + (i * gap)));

    [Fact]
    public async Task ALine_IsReadWithItsOriginGapAndTime()
    {
        var time = new ManualTimeProvider(Start);
        await using var source = new KeyboardCardSource(time: time);
        var token = TestContext.Current.CancellationToken;

        Assert.True(source.Submit("04A1B2C3", Even(8, 12)));
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.True(source.Submit("0bb2c3d4", Even(8, 180)));

        await using var reads = source.ReadAsync(token).GetAsyncEnumerator(token);
        Assert.True(await reads.MoveNextAsync());
        var scan = reads.Current;
        Assert.True(await reads.MoveNextAsync());
        var typed = reads.Current;

        Assert.Equal("04A1B2C3", scan.RawText);
        Assert.Null(scan.Uid);
        Assert.Equal(CardReadOrigin.KeyboardScan, scan.Origin);
        Assert.Equal(TimeSpan.FromMilliseconds(12), scan.LargestKeyGap);
        Assert.Equal(Start, scan.At);
        Assert.Equal("0bb2c3d4", typed.RawText);
        Assert.Equal(CardReadOrigin.KeyboardTyped, typed.Origin);
        Assert.Equal(TimeSpan.FromMilliseconds(180), typed.LargestKeyGap);
        Assert.Equal(Start.AddSeconds(2), typed.At);
    }

    [Fact]
    public void TheSource_IsTheKeyboard_AndItsNameIsNeverACardValue()
    {
        var source = new KeyboardCardSource();

        Assert.Equal(CardSourceKind.Keyboard, source.Kind);
        Assert.Equal("Keyboard", source.Name);
        Assert.Equal(KeyboardLineClassifier.DefaultScanGap, source.Classifier.ScanGap);
    }

    [Fact]
    public async Task ALearnedGap_DecidesTheNextLines()
    {
        await using var source = new KeyboardCardSource();
        var token = TestContext.Current.CancellationToken;
        var slow = Even(8, 70);

        source.Submit("04A1B2C3", slow);
        source.Classifier = source.Classifier.Learn([slow]);
        source.Submit("04A1B2C3", slow);

        var origins = new List<CardReadOrigin>();
        await foreach (var read in source.ReadAsync(token))
        {
            origins.Add(read.Origin);
            if (origins.Count == 2)
            {
                break;
            }
        }

        Assert.Equal([CardReadOrigin.KeyboardTyped, CardReadOrigin.KeyboardScan], origins);
    }

    [Fact]
    public async Task ALineThatDidNotComeKeyByKey_HasNoGap()
    {
        // A pasted, composed or corrected line has no timestamp per character: typed, and no "largest gap: 0 ms" in the live
        // preview.
        await using var source = new KeyboardCardSource();
        var token = TestContext.Current.CancellationToken;
        Assert.True(source.Submit("04A1B2C3", KeyTiming.None));
        Assert.True(source.Submit("04A1B2C3", Even(3, 10)));
        Assert.True(source.Submit("04A1B2C3", Even(10, 10)));

        await using var reads = source.ReadAsync(token).GetAsyncEnumerator(token);
        Assert.True(await reads.MoveNextAsync());
        var pasted = reads.Current;
        Assert.True(await reads.MoveNextAsync());
        var composed = reads.Current;
        Assert.True(await reads.MoveNextAsync());
        var corrected = reads.Current;

        Assert.Equal(CardReadOrigin.KeyboardTyped, pasted.Origin);
        Assert.Null(pasted.LargestKeyGap);
        Assert.Equal(CardReadOrigin.KeyboardTyped, composed.Origin);
        Assert.Null(composed.LargestKeyGap);
        Assert.Equal(CardReadOrigin.KeyboardTyped, corrected.Origin);
        Assert.Null(corrected.LargestKeyGap);
    }

    [Fact]
    public void AnEmptyLine_IsNotARead()
    {
        var source = new KeyboardCardSource();

        Assert.False(source.Submit(string.Empty, KeyTiming.None));
    }

    [Fact]
    public async Task Dispose_EndsTheReads_DropsTheQueuedLines_AndRefusesNewOnes()
    {
        var source = new KeyboardCardSource();
        var token = TestContext.Current.CancellationToken;
        source.Submit("04A1B2C3", Even(8, 10));

        await source.DisposeAsync();
        var read = new List<CardRead>();
        await foreach (var line in source.ReadAsync(token))
        {
            read.Add(line);
        }

        Assert.Empty(read);
        Assert.False(source.Submit("0BB2C3D4", Even(8, 10)));
        await source.DisposeAsync();
    }

    [Fact]
    public async Task Reading_StopsWhenTheTokenIsCancelled()
    {
        await using var source = new KeyboardCardSource();
        using var cancellation = new CancellationTokenSource();

        var reading = Task.Run(async () =>
        {
            await foreach (var _ in source.ReadAsync(cancellation.Token))
            {
            }
        }, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    [Fact]
    public async Task ALineSubmittedWhileTheWalkWaits_ArrivesAtOnce()
    {
        await using var source = new KeyboardCardSource();
        var token = TestContext.Current.CancellationToken;
        await using var reads = source.ReadAsync(token).GetAsyncEnumerator(token);

        var next = reads.MoveNextAsync();
        Assert.False(next.IsCompleted);
        source.Submit("04A1B2C3", Even(8, 10));

        Assert.True(await next);
        Assert.Equal("CardRead { Origin = KeyboardScan, Length = 8 }", reads.Current.ToString());
    }
}
