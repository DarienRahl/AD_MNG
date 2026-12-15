using System.Security.Cryptography;

namespace AdMng.Core.Security;

/// <summary>
/// Generates random passwords that satisfy the Active Directory complexity rules: at least one upper-case letter,
/// lower-case letter, digit and symbol, drawn from a cryptographically secure RNG. Characters that are easily
/// confused when read aloud or printed (<c>0 O o 1 l I |</c>) are never used, and neither are quotes, backslashes,
/// spaces, CSV delimiters or characters that trigger spreadsheet formula injection.
/// </summary>
/// <remarks>Thread-safe and stateless. Never logs; generated passwords only exist in the returned strings.</remarks>
public sealed class PasswordGenerator
{
    /// <summary>Shortest password that may be generated.</summary>
    public const int MinimumLength = 12;

    /// <summary>Longest password that may be generated (unicodePwd accepts up to 256 characters).</summary>
    public const int MaximumLength = 256;

    /// <summary>Length used when none is specified.</summary>
    public const int DefaultLength = 16;

    /// <summary>Shortest account/name token that must not appear in the password (AD complexity rule).</summary>
    private const int MinimumForbiddenTokenLength = 3;

    private const int MaxAttempts = 100;

    internal const string UpperCase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    internal const string LowerCase = "abcdefghijkmnpqrstuvwxyz";
    internal const string Digits = "23456789";
    internal const string Symbols = "!#$%&*?^_~";
    internal const string AllCharacters = UpperCase + LowerCase + Digits + Symbols;

    /// <summary>Shortest key-file password (docs/dev/p-certificate-services.md 3.2: the weak <c>.sig</c> key derivation).</summary>
    public const int KeyFileMinimumLength = 12;

    /// <summary>Longest key-file password (the <c>KeyFilePasswordLength</c> setting is clamped to 12–64).</summary>
    public const int KeyFileMaximumLength = 64;

    /// <summary>Default key-file password length (the owner's scripts: 12).</summary>
    public const int KeyFileDefaultLength = 12;

    // The KeyFile profile (3.3, decision 10): the owner's scripts' alphabet – no confusable i I l L 1 o O 0, symbols only
    // ! @ # $ % – 59 characters, every one GSM 7-bit (the SMS of the QR code).
    internal const string KeyFileUpperCase = "ABCDEFGHJKMNPQRSTUVWXYZ";
    internal const string KeyFileLowerCase = "abcdefghjkmnpqrstuvwxyz";
    internal const string KeyFileDigits = "23456789";
    internal const string KeyFileSymbols = "!@#$%";
    internal const string KeyFileCharacters = KeyFileUpperCase + KeyFileLowerCase + KeyFileDigits + KeyFileSymbols;

    /// <summary>Generates a password of <paramref name="length"/> characters.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Length outside <see cref="MinimumLength"/>..<see cref="MaximumLength"/>.</exception>
    public string Generate(int length = DefaultLength) => Generate(length, []);

    /// <summary>
    /// Generates a password that also does not contain any of <paramref name="forbiddenTokens"/> (case-insensitive),
    /// e.g. the sAMAccountName and the parts of the display name - AD rejects such passwords when complexity is on.
    /// Tokens shorter than three characters are ignored, as AD does.
    /// </summary>
    public string Generate(int length, IEnumerable<string?> forbiddenTokens)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, MinimumLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaximumLength);
        ArgumentNullException.ThrowIfNull(forbiddenTokens);
        var tokens = forbiddenTokens
            .Where(t => t is { Length: >= MinimumForbiddenTokenLength })
            .Select(t => t!)
            .ToArray();

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var candidate = GenerateCore(length);
            if (!tokens.Any(t => candidate.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Could not generate a password that avoids the forbidden tokens.");
    }

    /// <summary>
    /// A key-file password (the <c>KeyFile</c> profile of docs/dev/p-certificate-services.md 3.3): one character of each class
    /// of <c>KeyFileCharacters</c>, the rest from all 59, a CSPRNG with rejection sampling and a Fisher-Yates shuffle – into a
    /// <c>char[]</c> the caller zeroes (<c>KeyFilePassword</c>), never a <c>string</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Length outside <see cref="KeyFileMinimumLength"/>..<see cref="KeyFileMaximumLength"/>.</exception>
    public char[] GenerateKeyFile(int length = KeyFileDefaultLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, KeyFileMinimumLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, KeyFileMaximumLength);
        var chars = new char[length];
        chars[0] = Pick(KeyFileUpperCase);
        chars[1] = Pick(KeyFileLowerCase);
        chars[2] = Pick(KeyFileDigits);
        chars[3] = Pick(KeyFileSymbols);
        for (var i = 4; i < length; i++)
        {
            chars[i] = Pick(KeyFileCharacters);
        }

        // Fisher-Yates shuffle so the guaranteed characters are not at predictable positions.
        for (var i = length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return chars;
    }

    private static string GenerateCore(int length)
    {
        var chars = new char[length];
        try
        {
            chars[0] = Pick(UpperCase);
            chars[1] = Pick(LowerCase);
            chars[2] = Pick(Digits);
            chars[3] = Pick(Symbols);
            for (var i = 4; i < length; i++)
            {
                chars[i] = Pick(AllCharacters);
            }

            // Fisher-Yates shuffle so the guaranteed characters are not at predictable positions.
            for (var i = length - 1; i > 0; i--)
            {
                var j = RandomNumberGenerator.GetInt32(i + 1);
                (chars[i], chars[j]) = (chars[j], chars[i]);
            }

            return new string(chars);
        }
        finally
        {
            Array.Clear(chars);
        }
    }

    /// <summary>A uniform pick: <see cref="RandomNumberGenerator.GetInt32(int)"/> samples by rejection (no modulo bias).</summary>
    private static char Pick(string alphabet) => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
