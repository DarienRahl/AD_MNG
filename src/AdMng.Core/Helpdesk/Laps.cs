using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;

namespace AdMng.Core.Helpdesk;

/// <summary>The LAPS attributes of a computer account. The password attributes are secrets (<see cref="Schema.SecretAttributes"/>).</summary>
public static class LapsAttributes
{
    public const string WindowsExpiration = ComputerFacts.WindowsLapsExpiration;
    public const string WindowsPassword = "msLAPS-Password";
    public const string WindowsEncryptedPassword = "msLAPS-EncryptedPassword";
    public const string LegacyExpiration = ComputerFacts.LegacyLapsExpiration;
    public const string LegacyPassword = "ms-Mcs-AdmPwd";
}

/// <summary>Which LAPS stores the password.</summary>
public enum LapsSource
{
    WindowsLaps,
    LegacyLaps,
}

/// <summary>What a password read of one LAPS gave.</summary>
public enum LapsOutcome
{
    /// <summary>The password is in <see cref="LapsEntry.Secret"/>.</summary>
    Password,

    /// <summary>Only an encrypted value: it cannot be decrypted here.</summary>
    Encrypted,

    /// <summary>An expiry exists but no password comes back: the account may not read it (a DC does not say "access denied"),
    /// or the computer stored none.</summary>
    NotReadable,

    /// <summary>No password and no expiry: nothing is stored - or the account may read neither.</summary>
    NotStored,

    /// <summary>A value came back that is not in a format this program knows.</summary>
    UnknownFormat,
}

/// <summary>
/// One LAPS password with what is stored with it. The password lives only in memory; <see cref="ToString"/> names nothing.
/// </summary>
public sealed class LapsSecret
{
    public LapsSecret(string? account, string password, DateTimeOffset? updateTime)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        Account = account;
        Password = password;
        UpdateTime = updateTime;
    }

    /// <summary>The managed local account (<c>n</c> of Windows LAPS), null for legacy LAPS.</summary>
    public string? Account { get; }

    /// <summary>The password. Never logged, stored or put in a message.</summary>
    public string Password { get; }

    /// <summary>When the computer set the password, null when not stored.</summary>
    public DateTimeOffset? UpdateTime { get; }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(LapsSecret);
}

/// <summary>The result of one LAPS for one computer.</summary>
public sealed record LapsEntry
{
    public required LapsSource Source { get; init; }

    public required LapsOutcome Outcome { get; init; }

    /// <summary>Only with <see cref="LapsOutcome.Password"/>.</summary>
    public LapsSecret? Secret { get; init; }

    /// <summary>When the computer set the password, also of an encrypted one.</summary>
    public DateTimeOffset? UpdateTime { get; init; }

    /// <summary>When the password expires, null when not stored or zero.</summary>
    public DateTimeOffset? Expiration { get; init; }

    /// <summary>A decryptor was asked and this account cannot decrypt the value.</summary>
    public bool DecryptionFailed { get; init; }

    /// <summary>Source and outcome only.</summary>
    public override string ToString() => $"LapsEntry {{ Source = {Source}, Outcome = {Outcome} }}";
}

/// <summary>The passwords of a computer, one entry per LAPS the schema has.</summary>
public sealed record LapsReadResult(IReadOnlyList<LapsEntry> Entries)
{
    /// <summary>The entry of <paramref name="source"/>, null when the schema does not have it.</summary>
    public LapsEntry? Entry(LapsSource source) => Entries.FirstOrDefault(e => e.Source == source);

    /// <summary>Source and outcome of each entry only.</summary>
    public override string ToString() => $"LapsReadResult {{ {string.Join(", ", Entries)} }}";
}

/// <summary>What a computer's LAPS page shows before the operator asks for the password: the schema and the expiry times.</summary>
public sealed record LapsStatus
{
    /// <summary>The schema has Windows LAPS attributes.</summary>
    public required bool WindowsInSchema { get; init; }

    /// <summary>The schema has the legacy Microsoft LAPS attributes.</summary>
    public required bool LegacyInSchema { get; init; }

    /// <summary>The stored <c>msLAPS-PasswordExpirationTime</c> (FILETIME), null when the computer has none.</summary>
    public long? WindowsExpirationValue { get; init; }

    /// <summary>The stored <c>ms-Mcs-AdmPwdExpirationTime</c> (FILETIME), null when the computer has none.</summary>
    public long? LegacyExpirationValue { get; init; }

    /// <summary>Either LAPS is in the schema.</summary>
    public bool InSchema => WindowsInSchema || LegacyInSchema;

    public DateTimeOffset? WindowsExpiration => WindowsExpirationValue is { } value ? AdConvert.FromFileTime(value) : null;

    public DateTimeOffset? LegacyExpiration => LegacyExpirationValue is { } value ? AdConvert.FromFileTime(value) : null;
}
