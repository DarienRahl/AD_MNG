namespace AdMng.Core.Cards;

/// <summary>
/// The serial number (UID) of a contactless card as bytes, in the order the reader sent them (design note
/// docs/dev/phase3-card-assignment.md D7). A MIFARE Classic 1K has a 4-byte NUID; 7- and 10-byte UIDs exist too.
/// </summary>
/// <remarks>
/// A card value is directory data of the walk: it lives in memory only (rule 1), so <see cref="ToString"/> names the length,
/// never the bytes. Equality compares the bytes.
/// </remarks>
public sealed class CardUid : IEquatable<CardUid>
{
    /// <summary>The longest UID kept: 10 bytes (20 hex digits, the longest MIFARE UID).</summary>
    public const int MaxLength = 10;

    private readonly byte[] _bytes;

    /// <param name="bytes">1 to <see cref="MaxLength"/> bytes, in the order the reader sent them.</param>
    public CardUid(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes), bytes.Length, $"A card UID has 1 to {MaxLength} bytes.");
        }

        _bytes = bytes.ToArray();
    }

    /// <summary>The number of bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>The bytes, in the order the reader sent them.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>A UID length of MIFARE cards: 4, 7 or 10 bytes.</summary>
    public bool IsMifareLength => IsMifareByteCount(Length);

    /// <summary>Whether <paramref name="byteCount"/> is a UID length of MIFARE cards (4, 7 or 10).</summary>
    public static bool IsMifareByteCount(int byteCount) => byteCount is 4 or 7 or 10;

    /// <summary>A copy of the bytes.</summary>
    public byte[] ToArray() => (byte[])_bytes.Clone();

    /// <summary>The same bytes in the reverse order.</summary>
    public CardUid Reverse()
    {
        var reversed = ToArray();
        Array.Reverse(reversed);
        return new CardUid(reversed);
    }

    /// <summary>The bytes as upper-case hex without separators – the key of <see cref="CardHolderIndex"/>.</summary>
    public string ToHex() => Convert.ToHexString(_bytes);

    public bool Equals(CardUid? other) => other is not null && _bytes.AsSpan().SequenceEqual(other._bytes);

    public override bool Equals(object? obj) => obj is CardUid other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    public static bool operator ==(CardUid? left, CardUid? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(CardUid? left, CardUid? right) => !(left == right);

    /// <summary>Names the length only: a card value is never logged (rule 1).</summary>
    public override string ToString() => $"CardUid {{ Length = {Length} }}";
}
