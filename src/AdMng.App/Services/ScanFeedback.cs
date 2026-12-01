using System.ComponentModel;
using System.IO;
using System.Media;
using System.Text;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Services;

/// <summary>
/// The tones of the card walk (design note docs/dev/phase3-card-assignment.md D4): <em>Accepted</em> a short high tone,
/// <em>Rejected</em> a low tone, <em>Attention</em> two tones. They are WAV PCM generated in memory when the application's one
/// instance is made (with <c>CardServices</c>, which the first connection window resolves) - no sound file is shipped, copied
/// or written (rule 1) - and played through <see cref="SoundPlayer"/>, which is part of the Windows desktop framework (no
/// package). Not <c>SystemSounds</c>: those follow the Windows sound scheme, which is often "No sounds" on admin servers, and the
/// reader beeps on every read, so a beep without the program's tone must mean that the scan went somewhere else.
/// </summary>
/// <remarks>
/// <para>A tone is fire and forget: it plays with <see cref="SoundPlayer.PlaySync"/> on a thread-pool thread, so the sound's
/// array stays pinned for as long as it plays (<see cref="SoundPlayer.Play"/> hands <c>PlaySound</c> a managed array for an
/// asynchronous play, which the collector may move meanwhile). A new tone stops the one that plays (one sound per process). A
/// failure of the sound system (no audio device, a remote session without audio) never reaches the walk.</para>
/// <para>Every tone has a visual twin, the flash of the card step, which follows the walk's <c>FeedbackGiven</c> and is shown
/// also with <em>Sounds</em> off; this class only plays. In a UI test run and in the smoke test it is muted: it raises
/// <see cref="Played"/> and plays nothing.</para>
/// </remarks>
public sealed class ScanFeedback : IScanFeedback, IDisposable
{
    /// <summary>The sample rate of the tones (mono, 16 bits).</summary>
    internal const int SampleRate = 22_050;

    // How loud the tones are (of full scale) and how long they fade in and out, so they start and end without a click.
    private const double Amplitude = 0.3;
    private const int FadeMilliseconds = 5;

    private readonly Dictionary<ScanTone, SoundPlayer> _players = [];
    private bool _disposed;

    /// <param name="muted">Play nothing (a UI test run, the smoke test): the tones are still told through <see cref="Played"/>.</param>
    public ScanFeedback(bool muted)
    {
        IsMuted = muted;
        if (muted)
        {
            return;
        }

        foreach (var tone in Enum.GetValues<ScanTone>())
        {
            var player = new SoundPlayer(new MemoryStream(Wave(tone), writable: false));
            player.Load();
            _players[tone] = player;
        }
    }

    /// <summary>The tones are not played (a UI test run, the smoke test).</summary>
    public bool IsMuted { get; }

    /// <summary>Raised with every tone asked for, muted or not (tests).</summary>
    internal event EventHandler<ScanTone>? Played;

    public void Play(ScanTone tone)
    {
        Played?.Invoke(this, tone);
        if (_disposed || !_players.TryGetValue(tone, out var player))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                player.PlaySync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or Win32Exception or ObjectDisposedException or IOException)
            {
                // No sound this time; the flash of the step still shows it.
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var player in _players.Values)
        {
            player.Dispose();
        }

        _players.Clear();
    }

    /// <summary>The parts of a tone: a frequency in Hz (0 = silence) and a length in milliseconds.</summary>
    internal static IReadOnlyList<(double Frequency, int Milliseconds)> PartsOf(ScanTone tone) => tone switch
    {
        ScanTone.Accepted => [(1568, 90)],
        ScanTone.Rejected => [(311, 260)],
        _ => [(880, 110), (0, 60), (660, 110)],
    };

    /// <summary>The tone as a WAV file in memory: RIFF, PCM, mono, 16 bits, <see cref="SampleRate"/>.</summary>
    internal static byte[] Wave(ScanTone tone)
    {
        var samples = new List<short>();
        var fade = SampleRate * FadeMilliseconds / 1000;
        foreach (var (frequency, milliseconds) in PartsOf(tone))
        {
            var count = SampleRate * milliseconds / 1000;
            for (var i = 0; i < count; i++)
            {
                var envelope = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)fade);
                var value = frequency <= 0 ? 0 : Math.Sin(2 * Math.PI * frequency * i / SampleRate) * Amplitude * envelope;
                samples.Add((short)Math.Round(value * short.MaxValue));
            }
        }

        var dataLength = samples.Count * sizeof(short);
        using var stream = new MemoryStream(44 + dataLength);
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + dataLength);
            writer.Write("WAVE"u8);
            writer.Write("fmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(dataLength);
            foreach (var sample in samples)
            {
                writer.Write(sample);
            }
        }

        return stream.ToArray();
    }

    public override string ToString() => $"ScanFeedback {{ IsMuted = {IsMuted} }}";
}
