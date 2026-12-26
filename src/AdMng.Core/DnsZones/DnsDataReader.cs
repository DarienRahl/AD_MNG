using System.Buffers.Binary;
using System.Text;

namespace AdMng.Core.DnsZones;

/// <summary>
/// Reads the data of a record front to back. A read beyond the end sets <see cref="Failed"/> and returns an empty value;
/// nothing throws. Numbers are big-endian (network order).
/// </summary>
internal ref struct DnsDataReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _offset;

    /// <summary>A read went beyond the data or a name is not a <c>DNS_COUNT_NAME</c>.</summary>
    public bool Failed { get; private set; }

    /// <summary>All data was read.</summary>
    public readonly bool AtEnd => _offset == _data.Length;

    /// <summary>All data was read and no read failed: the data has exactly the expected layout.</summary>
    public readonly bool Complete => !Failed && AtEnd;

    public byte Byte()
    {
        var bytes = Bytes(1);
        return bytes.Length == 1 ? bytes[0] : (byte)0;
    }

    public ushort UInt16()
    {
        var bytes = Bytes(2);
        return bytes.Length == 2 ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : (ushort)0;
    }

    public uint UInt32()
    {
        var bytes = Bytes(4);
        return bytes.Length == 4 ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : 0;
    }

    public ReadOnlySpan<byte> Bytes(int count)
    {
        if (Failed || count < 0 || count > _data.Length - _offset)
        {
            Failed = true;
            return default;
        }

        var bytes = _data.Slice(_offset, count);
        _offset += count;
        return bytes;
    }

    /// <summary>Everything that is left (at least one byte).</summary>
    public ReadOnlySpan<byte> Rest()
    {
        if (AtEnd)
        {
            Failed = true;
            return default;
        }

        return Bytes(_data.Length - _offset);
    }

    /// <summary>A character string: one length byte and that many bytes.</summary>
    public ReadOnlySpan<byte> CharacterString() => Bytes(Byte());

    /// <summary>
    /// A <c>DNS_COUNT_NAME</c> (<c>MS-DNSP</c> 2.2.2.2.2): the length of what follows the label count, the label count, the
    /// labels (length byte and bytes) and a zero byte. Returns the fully qualified name with the trailing dot.
    /// </summary>
    public string Name()
    {
        var length = Byte();
        var count = Byte();
        var raw = Bytes(length);
        if (Failed)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(length);
        var position = 0;
        for (var i = 0; i < count; i++)
        {
            if (position >= raw.Length || raw[position] == 0 || raw[position] > raw.Length - position - 1)
            {
                Failed = true;
                return string.Empty;
            }

            DnsText.AppendLabel(builder, raw.Slice(position + 1, raw[position]));
            builder.Append('.');
            position += raw[position] + 1;
        }

        if (position != raw.Length - 1 || raw[position] != 0)
        {
            Failed = true;
            return string.Empty;
        }

        return builder.Length == 0 ? "." : builder.ToString();
    }
}
