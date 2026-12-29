using System.Buffers;
using System.Globalization;
using System.Text;

namespace AdMng.Core.DnsZones;

/// <summary>
/// The text form of names and character strings. Anyone who may register a record chooses these bytes, so everything
/// that could act on the screen or in a file (control and formatting characters, invalid UTF-8) is written as <c>\DDD</c>
/// (RFC 1035 5.1).
/// </summary>
internal static class DnsText
{
    /// <summary>Appends one label of a name: <c>.</c> and <c>\</c> are escaped with a backslash.</summary>
    public static void AppendLabel(StringBuilder builder, ReadOnlySpan<byte> label) => AppendUtf8(builder, label, ".\\");

    /// <summary>A character string in double quotes: <c>"</c> and <c>\</c> are escaped with a backslash.</summary>
    public static string Quoted(ReadOnlySpan<byte> value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        AppendUtf8(builder, value, "\"\\");
        builder.Append('"');
        return builder.ToString();
    }

    /// <summary>A name read from the directory (<c>name</c> of a zone or node) with control characters escaped.</summary>
    public static string Printable(string name)
    {
        var safe = true;
        foreach (var rune in name.EnumerateRunes())
        {
            if (IsUnsafe(rune))
            {
                safe = false;
                break;
            }
        }

        if (safe)
        {
            return name;
        }

        var builder = new StringBuilder(name.Length + 8);
        Span<byte> bytes = stackalloc byte[4];
        foreach (var rune in name.EnumerateRunes())
        {
            if (IsUnsafe(rune))
            {
                AppendBytes(builder, bytes[..rune.EncodeToUtf8(bytes)]);
            }
            else
            {
                builder.Append(rune.ToString());
            }
        }

        return builder.ToString();
    }

    private static void AppendUtf8(StringBuilder builder, ReadOnlySpan<byte> utf8, string backslashed)
    {
        Span<char> chars = stackalloc char[2];
        while (!utf8.IsEmpty)
        {
            var status = Rune.DecodeFromUtf8(utf8, out var rune, out var consumed);
            if (status != OperationStatus.Done || IsUnsafe(rune))
            {
                AppendBytes(builder, utf8[..consumed]);
            }
            else
            {
                if (rune.IsAscii && backslashed.Contains((char)rune.Value, StringComparison.Ordinal))
                {
                    builder.Append('\\');
                }

                builder.Append(chars[..rune.EncodeToUtf16(chars)]);
            }

            utf8 = utf8[consumed..];
        }
    }

    private static void AppendBytes(StringBuilder builder, ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            builder.Append('\\').Append(value.ToString("D3", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>A character that could act on the screen or in a file (control and formatting characters and the like).</summary>
    public static bool IsUnsafe(Rune rune) => Rune.GetUnicodeCategory(rune) is
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate;
}
