using System.Security.Cryptography;
using System.Text;
using AdMng.Core.Security;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>Why a typed key-file password is refused (docs/dev/p-certificate-services.md 3.2, 3.3).</summary>
public enum KeyFilePasswordProblem
{
    /// <summary>The password is acceptable.</summary>
    None,

    /// <summary>Fewer than <see cref="KeyFilePassword.MinimumLength"/> characters (the weak <c>.sig</c> key derivation, 3.2).</summary>
    TooShort,

    /// <summary>More than <see cref="KeyFilePassword.MaximumLength"/> characters.</summary>
    TooLong,

    /// <summary>A character outside printable ASCII without the space (<c>0x21</c>–<c>0x7E</c>).</summary>
    NotPrintableAscii,
}

/// <summary>
/// The password of one person's <c>.pfx</c> and <c>.sig</c> (docs/dev/p-certificate-services.md 3.3, decisions 9 and 10;
/// rule 2): a <c>char[]</c> that <see cref="Clear"/> zeroes, generated (<see cref="Generate"/>, the <c>KeyFile</c> profile of
/// <see cref="PasswordGenerator"/>) or typed by the operator for a run with one person (<see cref="FromTyped"/>). It lives
/// only in the result row and the <c>IssuanceSession</c> – never in a plan (a typed password is in
/// <c>PlannedChange.Password</c> until execution), a file other than the encrypted key files, the clipboard history, the
/// audit, a log or an exception. <see cref="ToString"/> prints the kind only – not even the length (the results grid shows a
/// fixed-width <see cref="Mask"/>). Thread-safe.
/// </summary>
public sealed class KeyFilePassword : IDisposable
{
    /// <summary>The shortest generated or typed password (3.2: about 70 bits from the 59-character alphabet).</summary>
    public const int MinimumLength = PasswordGenerator.KeyFileMinimumLength;

    /// <summary>The longest generated or typed password.</summary>
    public const int MaximumLength = PasswordGenerator.KeyFileMaximumLength;

    /// <summary>The default length (the <c>KeyFilePasswordLength</c> setting).</summary>
    public const int DefaultLength = PasswordGenerator.KeyFileDefaultLength;

    /// <summary>What a hidden password shows: a fixed width that does not reveal the length.</summary>
    public const string Mask = "••••••••••••";

    private readonly Lock _gate = new();
    private char[]? _characters;

    private KeyFilePassword(char[] characters, bool isGenerated)
    {
        _characters = characters;
        IsGenerated = isGenerated;
    }

    /// <summary>The password was generated (the close guard watches it; a typed one is never shown back).</summary>
    public bool IsGenerated { get; }

    /// <summary><see cref="Clear"/> zeroed the password.</summary>
    public bool IsCleared
    {
        get
        {
            lock (_gate)
            {
                return _characters is null;
            }
        }
    }

    /// <summary>A new random password of <paramref name="length"/> characters (the <c>KeyFile</c> alphabet of 3.3).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Length outside <see cref="MinimumLength"/>..<see cref="MaximumLength"/>.</exception>
    public static KeyFilePassword Generate(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, MinimumLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaximumLength);
        return new KeyFilePassword(new PasswordGenerator().GenerateKeyFile(length), isGenerated: true);
    }

    /// <summary>A copy of a typed password (the caller clears its own buffer).</summary>
    /// <exception cref="ArgumentException"><see cref="Check"/> refuses it (the message names the problem, never the text).</exception>
    public static KeyFilePassword FromTyped(ReadOnlySpan<char> typed)
    {
        var problem = Check(typed);
        if (problem != KeyFilePasswordProblem.None)
        {
            throw new ArgumentException($"The password is not acceptable: {problem}.", nameof(typed));
        }

        return new KeyFilePassword(typed.ToArray(), isGenerated: false);
    }

    /// <summary>Whether a typed password is acceptable: 12–64 printable ASCII characters without spaces (3.2).</summary>
    public static KeyFilePasswordProblem Check(ReadOnlySpan<char> typed)
    {
        if (typed.Length < MinimumLength)
        {
            return KeyFilePasswordProblem.TooShort;
        }

        if (typed.Length > MaximumLength)
        {
            return KeyFilePasswordProblem.TooLong;
        }

        foreach (var c in typed)
        {
            if (c is < '\x21' or > '\x7E')
            {
                return KeyFilePasswordProblem.NotPrintableAscii;
            }
        }

        return KeyFilePasswordProblem.None;
    }

    /// <summary>
    /// The password as a new string – only for <i>Pokaż</i> (a bound text), <c>IClipboardService.SetSecret</c> and the QR
    /// payload of a generated password. The caller never stores, logs or persists it.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The password was cleared.</exception>
    public string Reveal()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_characters is null, this);
            return new string(_characters);
        }
    }

    /// <summary>The UTF-8 bytes (ASCII for every acceptable password) in a buffer the caller disposes.</summary>
    /// <exception cref="ObjectDisposedException">The password was cleared.</exception>
    public SensitiveBuffer ToUtf8()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_characters is null, this);
            var buffer = new SensitiveBuffer(Encoding.UTF8.GetByteCount(_characters));
            Encoding.UTF8.GetBytes(_characters, buffer.Span);
            return buffer;
        }
    }

    /// <summary>A copy that is cleared on its own (a pending request holds one while the result row may clear its own).</summary>
    /// <exception cref="ObjectDisposedException">The password was cleared.</exception>
    public KeyFilePassword Clone()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_characters is null, this);
            return new KeyFilePassword([.. _characters], IsGenerated);
        }
    }

    /// <summary>Zeroes the characters (idempotent); <see cref="Reveal"/> and <see cref="ToUtf8"/> throw afterwards.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            if (_characters is { } characters)
            {
                CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(characters.AsSpan()));
                _characters = null;
            }
        }
    }

    /// <inheritdoc cref="Clear"/>
    public void Dispose() => Clear();

    /// <summary>The kind only – never the password or its length.</summary>
    public override string ToString() => $"{nameof(KeyFilePassword)}({(IsGenerated ? "generated" : "typed")}{(IsCleared ? ", cleared" : string.Empty)})";
}
