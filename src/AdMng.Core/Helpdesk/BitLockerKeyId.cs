using System.Diagnostics.CodeAnalysis;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// The key ID an operator reads off a recovery screen: the first 8 hexadecimal characters of the recovery GUID, or the whole
/// GUID. Not a secret.
/// </summary>
public sealed record BitLockerKeyId
{
    private BitLockerKeyId(string? prefix, Guid? guid)
    {
        Prefix = prefix;
        Guid = guid;
    }

    /// <summary>8 upper case hexadecimal characters, null when the whole GUID was given.</summary>
    public string? Prefix { get; }

    /// <summary>The whole recovery GUID, null when only the first characters were given.</summary>
    public Guid? Guid { get; }

    /// <summary>
    /// Accepts 8 hexadecimal characters or a GUID (with or without braces and dashes), surrounding spaces ignored; false
    /// for anything else.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out BitLockerKeyId? keyId)
    {
        keyId = null;
        var text = input?.Trim();
        if (text is null)
        {
            return false;
        }

        if (text.Length > 1 && text[0] == '{' && text[^1] == '}')
        {
            text = text[1..^1];
        }

        if (text.Length == 8 && text.All(char.IsAsciiHexDigit))
        {
            keyId = new BitLockerKeyId(text.ToUpperInvariant(), null);
            return true;
        }

        if (System.Guid.TryParseExact(text, "D", out var guid) || System.Guid.TryParseExact(text, "N", out guid))
        {
            keyId = new BitLockerKeyId(null, guid);
            return true;
        }

        return false;
    }

    /// <summary>The ID as typed, normalized.</summary>
    public override string ToString() => Prefix ?? Guid!.Value.ToString("D").ToUpperInvariant();
}
