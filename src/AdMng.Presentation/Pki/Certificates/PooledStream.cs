using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// Runs a stream's producer on the thread pool and hands its batches to the consumer through a small bounded channel (rule 6: the
/// reading, parsing and the folder walk never run on the UI thread; the consumer – a page on the UI thread – only awaits the next
/// batch, and the producer waits while the consumer is behind). The consumer's token, or leaving the loop early, stops the producer;
/// the producer's exception reaches the consumer after the batches before it.
/// </summary>
internal static class PooledStream
{
    /// <summary>How many batches may wait for the consumer.</summary>
    private const int Capacity = 4;

    public static async IAsyncEnumerable<T> Run<T>(Func<CancellationToken, IAsyncEnumerable<T>> source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(Capacity) { SingleReader = true, SingleWriter = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var producer = Task.Run(async () =>
        {
            try
            {
                await foreach (var item in source(stop.Token).WithCancellation(stop.Token).ConfigureAwait(false))
                {
                    await channel.Writer.WriteAsync(item, stop.Token).ConfigureAwait(false);
                }

                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                channel.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);
        try
        {
            while (await channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (channel.Reader.TryRead(out var item))
                {
                    yield return item;
                }
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await producer.ConfigureAwait(false);
        }
    }
}
