using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// Scan or typed by timing (design note docs/dev/phase3-card-assignment.md D4): a line of 4 or more characters whose largest
/// gap between characters is at most the scan gap is a scan; the check scan (D6) learns the gap; the guard (D5) and the
/// window's behaviour (D4) share the same thresholds.
/// </summary>
public sealed class KeyboardLineClassifierTests
{
    /// <summary>Timestamps of <paramref name="count"/> characters <paramref name="gap"/> ms apart, from <paramref name="start"/>.</summary>
    private static KeyTiming Even(int count, int gap, int start = 1_000) =>
        new(Enumerable.Range(0, count).Select(i => start + (i * gap)));

    [Fact]
    public void KeyTiming_MeasuresTheLargestGapBetweenCharacters()
    {
        var timing = new KeyTiming([100, 112, 125, 190, 200]);

        Assert.Equal(5, timing.Count);
        Assert.Equal(65, timing.LargestGap);
        Assert.Equal(100, timing.First);
        Assert.Equal(200, timing.Last);
        Assert.Equal(0, new KeyTiming([42]).LargestGap);
        Assert.Equal(0, KeyTiming.None.LargestGap);
        Assert.Null(KeyTiming.None.Last);
    }

    [Fact]
    public void KeyTiming_SurvivesTheTickCountWrap_AndCountsAStepBackAsNoGap()
    {
        // TextCompositionEventArgs.Timestamp is Environment.TickCount: it wraps from int.MaxValue to int.MinValue.
        var wrapped = new KeyTiming([int.MaxValue - 5, int.MinValue + 4]);
        var backwards = new KeyTiming([500, 480, 490]);

        Assert.Equal(10, wrapped.LargestGap);
        Assert.Equal(10, backwards.LargestGap);
    }

    [Fact]
    public void KeyTiming_AppendAddsOneCharacter_AndToStringNamesCountsOnly()
    {
        var timing = KeyTiming.None.Append(10).Append(25);

        Assert.Equal([10, 25], timing.Timestamps);
        Assert.Equal("KeyTiming { Count = 2, LargestGap = 15 }", timing.ToString());
    }

    [Theory]
    [InlineData(8, 20, KeyLineKind.Scan)]
    [InlineData(8, 50, KeyLineKind.Scan)]
    [InlineData(8, 51, KeyLineKind.Typed)]
    [InlineData(4, 10, KeyLineKind.Scan)]
    [InlineData(3, 10, KeyLineKind.Typed)]
    [InlineData(14, 180, KeyLineKind.Typed)]
    public void Classify_ByLengthAndLargestGap(int length, int gap, KeyLineKind expected)
    {
        var classifier = new KeyboardLineClassifier();

        Assert.Equal(expected, classifier.Classify(new string('A', length), Even(length, gap)));
    }

    [Fact]
    public void Classify_OneSlowGapMakesTheLineTyped()
    {
        var classifier = new KeyboardLineClassifier();

        var timing = new KeyTiming([0, 10, 20, 30, 130, 140, 150, 160]);

        Assert.Equal(KeyLineKind.Typed, classifier.Classify("04A1B2C3", timing));
    }

    [Fact]
    public void Classify_TextThatDidNotComeKeyByKey_IsTyped()
    {
        // A pasted, composed or corrected line has a timestamp count other than its character count: not read key by key.
        var classifier = new KeyboardLineClassifier();

        Assert.Equal(KeyLineKind.Typed, classifier.Classify("04A1B2C3", Even(4, 5)));
        Assert.Equal(KeyLineKind.Typed, classifier.Classify("04A1B2C3", KeyTiming.None));
        Assert.Equal(KeyLineKind.Typed, classifier.Classify("04A1", Even(6, 10)));
    }

    [Fact]
    public void TheScanGap_IsFiftyByDefault_AndAlwaysBetweenThirtyAndAHundred()
    {
        Assert.Equal(50, KeyboardLineClassifier.Default.ScanGap);
        Assert.Equal(50, new KeyboardLineClassifier().ScanGap);
        Assert.Equal(30, new KeyboardLineClassifier(5).ScanGap);
        Assert.Equal(100, new KeyboardLineClassifier(400).ScanGap);
        Assert.Equal(70, new KeyboardLineClassifier(70).ScanGap);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(12, 30)]
    [InlineData(20, 30)]
    [InlineData(33, 50)]
    [InlineData(40, 60)]
    [InlineData(55, 83)]
    [InlineData(66, 99)]
    [InlineData(67, 100)]
    [InlineData(250, 100)]
    public void LearnedGap_IsOneAndAHalfTimesTheLargestMeasured_BetweenThirtyAndAHundred(int measured, int expected) =>
        Assert.Equal(expected, KeyboardLineClassifier.LearnedGap(measured));

    [Fact]
    public void Learn_TakesTheLargestGapOfTheCheckReads_AndTheLearnedGapDecidesLaterLines()
    {
        // A reader over a slow link: its keys come 60-64 ms apart, so with the default 50 ms its lines read as typed.
        var slowReader = new KeyTiming([0, 60, 121, 185, 245, 305, 366, 427]);
        var secondRead = new KeyTiming([0, 61, 122, 183, 244, 305, 366, 427]);
        var classifier = KeyboardLineClassifier.Default;
        Assert.Equal(KeyLineKind.Typed, classifier.Classify("04A1B2C3", slowReader));

        var learned = classifier.Learn([slowReader, secondRead]);

        Assert.Equal(96, learned.ScanGap);
        Assert.Equal(KeyLineKind.Scan, learned.Classify("04A1B2C3", slowReader));
        Assert.Equal(KeyLineKind.Typed, learned.Classify("04A1B2C3", Even(8, 140)));
        Assert.Equal(50, classifier.ScanGap);
    }

    [Fact]
    public void Learn_FromAFastReader_TightensTheGap_SoAQuickTypistStaysTyped()
    {
        var fastReader = Even(8, 8);
        var quickTypist = Even(8, 45);

        var learned = KeyboardLineClassifier.Default.Learn([fastReader, fastReader]);

        Assert.Equal(30, learned.ScanGap);
        Assert.Equal(KeyLineKind.Scan, KeyboardLineClassifier.Default.Classify("12345678", quickTypist));
        Assert.Equal(KeyLineKind.Typed, learned.Classify("12345678", quickTypist));
    }

    [Fact]
    public void Learn_WithNoReads_IsRefused() =>
        Assert.Throws<ArgumentException>(() => KeyboardLineClassifier.Default.Learn([]));

    [Fact]
    public void IsScanRun_NeedsTheMinimumLengthAtScanSpeed()
    {
        var classifier = new KeyboardLineClassifier();

        Assert.True(classifier.IsScanRun(Even(6, 20), KeyboardLineClassifier.GuardRunLength));
        Assert.False(classifier.IsScanRun(Even(5, 20), KeyboardLineClassifier.GuardRunLength));
        Assert.True(classifier.IsScanRun(Even(4, 20), KeyboardLineClassifier.MinScanLength));
        Assert.False(classifier.IsScanRun(Even(6, 80), KeyboardLineClassifier.GuardRunLength));
    }

    [Fact]
    public void EndsScanRun_AnEnterWithinTheGapAfterAFastRun()
    {
        // D5: an Enter or Tab within the scan gap after a run of at least 6 characters at scan speed is cancelled.
        var classifier = new KeyboardLineClassifier();
        var run = Even(8, 15, start: 2_000); // last character at 2 105

        Assert.True(classifier.EndsScanRun(run, 2_140));
        Assert.True(classifier.EndsScanRun(run, 2_155));
        Assert.False(classifier.EndsScanRun(run, 2_156));
        Assert.False(classifier.EndsScanRun(Even(5, 15, start: 2_000), 2_070));
        Assert.True(classifier.EndsScanRun(Even(4, 15, start: 2_000), 2_050, KeyboardLineClassifier.MinScanLength));
        Assert.False(classifier.EndsScanRun(KeyTiming.None, 2_000, 0));
    }

    [Fact]
    public void IsLineEndEcho_WithinAHundredAndFiftyMilliseconds()
    {
        // D4 (d): a reader suffix such as Enter+Tab, or a repeat.
        Assert.True(KeyboardLineClassifier.IsLineEndEcho(10_000, 10_004));
        Assert.True(KeyboardLineClassifier.IsLineEndEcho(10_000, 10_150));
        Assert.False(KeyboardLineClassifier.IsLineEndEcho(10_000, 10_151));
        Assert.False(KeyboardLineClassifier.IsLineEndEcho(10_000, 9_990));
    }

    [Fact]
    public void LooksUnended_EightFastCharactersThenASecondOfSilence()
    {
        // D4 "No line end": a scan-speed run of 8 or more characters followed by 1 s of silence.
        var classifier = new KeyboardLineClassifier();
        var run = Even(8, 10, start: 5_000); // last character at 5 070

        Assert.False(classifier.LooksUnended(run, 6_069));
        Assert.True(classifier.LooksUnended(run, 6_070));
        Assert.False(classifier.LooksUnended(Even(7, 10, start: 5_000), 7_000));
        Assert.False(classifier.LooksUnended(Even(8, 120, start: 5_000), 9_000));
    }

    [Fact]
    public void PauseEndsLine_AfterThreeHundredMilliseconds()
    {
        // D4: "End lines after a pause" (300 ms) for readers set to send no line end.
        var run = Even(8, 10, start: 5_000); // last character at 5 070

        Assert.False(KeyboardLineClassifier.PauseEndsLine(run, 5_369));
        Assert.True(KeyboardLineClassifier.PauseEndsLine(run, 5_370));
        Assert.False(KeyboardLineClassifier.PauseEndsLine(KeyTiming.None, 9_000));
    }
}
