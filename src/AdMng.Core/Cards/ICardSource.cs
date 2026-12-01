namespace AdMng.Core.Cards;

/// <summary>
/// A source of card reads (design note docs/dev/phase3-card-assignment.md D17). The walk reads every source in the same
/// way: keyboard emulation now (<c>KeyboardCardSource</c>, Presentation), PC/SC and COM in a later stage. No Windows types.
/// </summary>
public interface ICardSource : IAsyncDisposable
{
    CardSourceKind Kind { get; }

    /// <summary>"Keyboard", a reader name such as "Elatec TWN4 CCID 0", or "COM5" – never a card value.</summary>
    string Name { get; }

    /// <summary>The reads, until <paramref name="cancellationToken"/> is cancelled or the source is disposed.</summary>
    IAsyncEnumerable<CardRead> ReadAsync(CancellationToken cancellationToken);
}
