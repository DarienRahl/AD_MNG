using System.Globalization;
using System.Security.Cryptography;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>
/// A byte buffer that holds key material or a password's bytes (docs/dev/p-certificate-services.md 3.7, rule 2) and is
/// zeroed when disposed. The buffer is never copied into a <c>string</c>; <see cref="Span"/> throws once it was disposed.
/// <see cref="ToString"/> prints the length only.
/// </summary>
public sealed class SensitiveBuffer : IDisposable
{
    private readonly byte[] _bytes;
    private int _disposed;

    /// <summary>A zero-filled buffer of <paramref name="length"/> bytes.</summary>
    public SensitiveBuffer(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _bytes = new byte[length];
    }

    /// <summary>Takes ownership of <paramref name="bytes"/> (the caller keeps no other reference).</summary>
    public SensitiveBuffer(byte[] bytes) => _bytes = bytes ?? throw new ArgumentNullException(nameof(bytes));

    /// <summary>A new buffer with a copy of <paramref name="bytes"/>.</summary>
    public static SensitiveBuffer Copy(ReadOnlySpan<byte> bytes) => new(bytes.ToArray());

    /// <summary>The number of bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>Whether <see cref="Dispose"/> zeroed the buffer.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>The bytes.</summary>
    /// <exception cref="ObjectDisposedException">The buffer was zeroed.</exception>
    public Span<byte> Span
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _bytes;
        }
    }

    /// <summary>Zeroes the bytes (idempotent).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            CryptographicOperations.ZeroMemory(_bytes);
        }
    }

    /// <summary>The length only (never content).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(SensitiveBuffer)}({_bytes.Length} B{(IsDisposed ? ", zeroed" : string.Empty)})");
}
