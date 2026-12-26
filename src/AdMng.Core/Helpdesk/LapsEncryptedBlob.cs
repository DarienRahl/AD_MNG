using System.Buffers.Binary;
using System.Globalization;
using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// The value of <c>msLAPS-EncryptedPassword</c>: update time (high DWORD, low DWORD), length of the protected data, flags
/// (all little endian), then the DPAPI-NG blob. Parsed without decrypting.
/// </summary>
public sealed class LapsEncryptedBlob
{
    private const int HeaderLength = 16;

    private LapsEncryptedBlob(DateTimeOffset? updateTime, uint flags, ReadOnlyMemory<byte> protectedData)
    {
        UpdateTime = updateTime;
        Flags = flags;
        ProtectedData = protectedData;
    }

    /// <summary>When the computer set the password, null when the header has none.</summary>
    public DateTimeOffset? UpdateTime { get; }

    public uint Flags { get; }

    /// <summary>The DPAPI-NG blob (the decryptor's input).</summary>
    public ReadOnlyMemory<byte> ProtectedData { get; }

    /// <summary>False when the value is too short or its length field does not fit.</summary>
    public static bool TryParse(ReadOnlyMemory<byte> value, out LapsEncryptedBlob? blob)
    {
        blob = null;
        var span = value.Span;
        if (span.Length <= HeaderLength)
        {
            return false;
        }

        var high = BinaryPrimitives.ReadUInt32LittleEndian(span);
        var low = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(span[12..]);
        if (length == 0 || length > span.Length - HeaderLength)
        {
            return false;
        }

        var time = AdConvert.FromFileTime(unchecked((long)(((ulong)high << 32) | low)));
        blob = new LapsEncryptedBlob(time, flags, value.Slice(HeaderLength, (int)length));
        return true;
    }

    /// <summary>The length only.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(LapsEncryptedBlob)}({ProtectedData.Length} B)");
}
