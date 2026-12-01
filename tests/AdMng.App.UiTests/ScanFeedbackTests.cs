using System.IO;
using System.Media;
using System.Reflection;
using AdMng.App.Services;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.UiTests;

/// <summary>
/// The tones of the card walk (docs/dev/phase3-card-assignment.md D4): WAV PCM generated in memory - no sound file - that the
/// Windows desktop framework's <see cref="SoundPlayer"/> takes without a package; <em>Accepted</em> short and high,
/// <em>Rejected</em> long and low, <em>Attention</em> two tones. A muted feedback (a UI test run, the smoke test) plays nothing
/// and still says what it was asked for. No test here plays a sound.
/// </summary>
public sealed class ScanFeedbackTests
{
    [Fact]
    public void EveryTone_IsAWaveFileTheSoundPlayerTakes()
    {
        SkipUnlessWindows();

        // The player checks the header only when it plays (Load copies the bytes): its own check is called here, so no test plays.
        var validate = typeof(SoundPlayer).GetMethod("ValidateSoundData", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(validate);
        foreach (var tone in Enum.GetValues<ScanTone>())
        {
            var wave = ScanFeedback.Wave(tone);

            // RIFF/WAVE, a PCM format chunk (mono, 16 bits, the sample rate), the data chunk and its length.
            Assert.Equal("RIFF"u8.ToArray(), wave[..4]);
            Assert.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4));
            Assert.Equal("WAVE"u8.ToArray(), wave[8..12]);
            Assert.Equal("fmt "u8.ToArray(), wave[12..16]);
            Assert.Equal(16, BitConverter.ToInt32(wave, 16));
            Assert.Equal(1, BitConverter.ToInt16(wave, 20));
            Assert.Equal(1, BitConverter.ToInt16(wave, 22));
            Assert.Equal(ScanFeedback.SampleRate, BitConverter.ToInt32(wave, 24));
            Assert.Equal(16, BitConverter.ToInt16(wave, 34));
            Assert.Equal("data"u8.ToArray(), wave[36..40]);
            Assert.Equal(wave.Length - 44, BitConverter.ToInt32(wave, 40));

            // The framework's player takes it: its header check passes, and it loads from memory (no package, no file).
            validate.Invoke(null, [wave]);
            using var player = new SoundPlayer(new MemoryStream(wave, writable: false));
            player.Load();
            Assert.True(player.IsLoadCompleted);
        }
    }

    [Fact]
    public void Accepted_IsShortAndHigh_Rejected_LongAndLow_Attention_TwoTones()
    {
        SkipUnlessWindows();
        var accepted = Assert.Single(ScanFeedback.PartsOf(ScanTone.Accepted));
        var rejected = Assert.Single(ScanFeedback.PartsOf(ScanTone.Rejected));
        Assert.True(accepted.Frequency > 1000 && accepted.Milliseconds <= 120);
        Assert.True(rejected.Frequency < 400 && rejected.Milliseconds > accepted.Milliseconds);
        Assert.Equal(2, ScanFeedback.PartsOf(ScanTone.Attention).Count(p => p.Frequency > 0));

        // Each part as long as it says (16-bit mono samples), with silence between the two tones of Attention.
        var attention = ScanFeedback.Wave(ScanTone.Attention);
        var samples = (attention.Length - 44) / 2;
        Assert.Equal(ScanFeedback.PartsOf(ScanTone.Attention).Sum(p => ScanFeedback.SampleRate * p.Milliseconds / 1000), samples);
        var middle = 44 + (2 * (ScanFeedback.SampleRate * (110 + 30) / 1000));
        Assert.Equal(0, BitConverter.ToInt16(attention, middle));
    }

    [Fact]
    public void AMutedFeedback_PlaysNothing_AndTellsTheTone()
    {
        SkipUnlessWindows();
        using var feedback = new ScanFeedback(muted: true);
        var played = new List<ScanTone>();
        feedback.Played += (_, tone) => played.Add(tone);

        feedback.Play(ScanTone.Accepted);
        feedback.Play(ScanTone.Attention);

        Assert.True(feedback.IsMuted);
        Assert.Equal([ScanTone.Accepted, ScanTone.Attention], played);
    }

    [Fact]
    public void AFeedbackThatPlays_LoadsItsTonesWhenItIsMade_AndLetsThemGoWhenDisposed()
    {
        SkipUnlessWindows();
        var feedback = new ScanFeedback(muted: false);
        Assert.False(feedback.IsMuted);
        feedback.Dispose();

        // After Dispose a tone is still told, and nothing is played or thrown.
        var played = new List<ScanTone>();
        feedback.Played += (_, tone) => played.Add(tone);
        feedback.Play(ScanTone.Rejected);
        Assert.Equal([ScanTone.Rejected], played);
    }

    private static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "The tones need the Windows desktop framework.");
}
