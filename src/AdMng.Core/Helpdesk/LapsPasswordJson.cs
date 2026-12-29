using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// The JSON of Windows LAPS: <c>{"n":"Administrator","t":"1d8161b5d45e0e7","p":"…"}</c> (account, update time as a
/// hexadecimal FILETIME, password) - the clear <c>msLAPS-Password</c> in UTF-8, and the decrypted
/// <c>msLAPS-EncryptedPassword</c> in UTF-16LE. Never throws for a malformed value; the message never carries the value.
/// </summary>
public static class LapsPasswordJson
{
    private const int MaxLength = 64 * 1024;

    /// <summary>The clear text attribute value.</summary>
    public static bool TryParse(string? json, out LapsSecret? secret)
    {
        secret = null;
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxLength)
        {
            return false;
        }

        var utf8 = Encoding.UTF8.GetBytes(json);
        try
        {
            return TryRead(utf8, out secret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(utf8);
        }
    }

    /// <summary>The decrypted bytes (UTF-16LE, with or without a terminating NUL). The copies made here are zeroed.</summary>
    public static bool TryParseUtf16(ReadOnlySpan<byte> utf16, out LapsSecret? secret)
    {
        secret = null;
        if (utf16.Length == 0 || utf16.Length % 2 != 0 || utf16.Length > MaxLength * 2)
        {
            return false;
        }

        var chars = new char[Encoding.Unicode.GetCharCount(utf16)];
        byte[]? utf8 = null;
        try
        {
            var count = Encoding.Unicode.GetChars(utf16, chars);
            while (count > 0 && chars[count - 1] == '\0')
            {
                count--;
            }

            utf8 = Encoding.UTF8.GetBytes(chars, 0, count);
            return TryRead(utf8, out secret);
        }
        finally
        {
            Array.Clear(chars);
            if (utf8 is not null)
            {
                CryptographicOperations.ZeroMemory(utf8);
            }
        }
    }

    private static bool TryRead(ReadOnlySpan<byte> utf8, out LapsSecret? secret)
    {
        secret = null;
        string? account = null, time = null, password = null;
        try
        {
            var reader = new Utf8JsonReader(utf8);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString();
                if (!reader.Read())
                {
                    return false;
                }

                if (reader.TokenType != JsonTokenType.String)
                {
                    reader.Skip();
                    continue;
                }

                switch (name)
                {
                    case "n":
                        account = reader.GetString();
                        break;
                    case "t":
                        time = reader.GetString();
                        break;
                    case "p":
                        password = reader.GetString();
                        break;
                }
            }

            if (reader.TokenType != JsonTokenType.EndObject || reader.Read())
            {
                return false;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }

        if (string.IsNullOrEmpty(password))
        {
            return false;
        }

        var updated = long.TryParse(time, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var fileTime)
            ? AdConvert.FromFileTime(fileTime)
            : null;
        secret = new LapsSecret(account, password, updated);
        return true;
    }
}
