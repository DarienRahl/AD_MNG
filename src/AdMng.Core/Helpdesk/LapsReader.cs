using System.Security.Cryptography;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// Reads a computer's LAPS data from the window's DC. <see cref="ReadStatusAsync"/> asks only for the expiry times; the
/// password attributes are read by <see cref="ReadPasswordAsync"/> and nowhere else.
/// </summary>
public sealed class LapsReader(ILapsPasswordDecryptor? decryptor = null)
{
    /// <summary>The expiry times and what the schema has. No password attribute is requested.</summary>
    /// <exception cref="DirectoryException">The computer does not exist or cannot be read.</exception>
    public async Task<LapsStatus> ReadStatusAsync(IDirectoryReader reader, string computerDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(computerDn);
        var windows = InSchema(reader, LapsAttributes.WindowsExpiration, LapsAttributes.WindowsPassword, LapsAttributes.WindowsEncryptedPassword);
        var legacy = InSchema(reader, LapsAttributes.LegacyExpiration, LapsAttributes.LegacyPassword);
        var attributes = Known(reader, LapsAttributes.WindowsExpiration, LapsAttributes.LegacyExpiration);
        var computer = attributes.Count == 0 ? null : await GetAsync(reader, computerDn, attributes, cancellationToken).ConfigureAwait(false);
        return new LapsStatus
        {
            WindowsInSchema = windows,
            LegacyInSchema = legacy,
            WindowsExpirationValue = computer?.GetInt64(LapsAttributes.WindowsExpiration),
            LegacyExpirationValue = computer?.GetInt64(LapsAttributes.LegacyExpiration),
        };
    }

    /// <summary>
    /// The passwords, only when the operator asks. With both a clear and an encrypted Windows LAPS value the newer update time
    /// wins; the legacy password is an entry of its own.
    /// </summary>
    /// <exception cref="DirectoryException">The computer does not exist or cannot be read.</exception>
    public async Task<LapsReadResult> ReadPasswordAsync(IDirectoryReader reader, string computerDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(computerDn);
        var windows = InSchema(reader, LapsAttributes.WindowsExpiration, LapsAttributes.WindowsPassword, LapsAttributes.WindowsEncryptedPassword);
        var legacy = InSchema(reader, LapsAttributes.LegacyExpiration, LapsAttributes.LegacyPassword);
        var attributes = Known(
            reader,
            LapsAttributes.WindowsExpiration,
            LapsAttributes.WindowsEncryptedPassword,
            LapsAttributes.WindowsPassword,
            LapsAttributes.LegacyExpiration,
            LapsAttributes.LegacyPassword);
        if (attributes.Count == 0)
        {
            return new LapsReadResult([]);
        }

        var computer = await GetAsync(reader, computerDn, attributes, cancellationToken).ConfigureAwait(false);
        var entries = new List<LapsEntry>(2);
        if (windows)
        {
            entries.Add(await WindowsEntryAsync(computer, cancellationToken).ConfigureAwait(false));
        }

        if (legacy)
        {
            entries.Add(LegacyEntry(computer));
        }

        return new LapsReadResult(entries);
    }

    private static bool InSchema(IDirectoryReader reader, params string[] attributes) => Known(reader, attributes).Count > 0;

    /// <summary>The attributes the schema has (all of them when the session has no schema).</summary>
    private static IReadOnlyList<string> Known(IDirectoryReader reader, params string[] attributes) =>
        reader.Schema.Attributes.Count == 0 ? attributes : [.. attributes.Where(a => reader.Schema.FindAttribute(a) is not null)];

    private static async Task<DirectoryObject> GetAsync(IDirectoryReader reader, string dn, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
        await reader.GetAsync(dn, attributes, cancellationToken).ConfigureAwait(false)
        ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The computer does not exist.") { DistinguishedName = dn };

    private async Task<LapsEntry> WindowsEntryAsync(DirectoryObject computer, CancellationToken cancellationToken)
    {
        var expiry = computer.GetInt64(LapsAttributes.WindowsExpiration);
        var expiration = expiry is { } value ? AdConvert.FromFileTime(value) : null;
        var clearValue = computer.GetString(LapsAttributes.WindowsPassword);
        var encryptedValue = computer.GetBytes(LapsAttributes.WindowsEncryptedPassword);
        LapsSecret? clear = null;
        if (clearValue is not null)
        {
            LapsPasswordJson.TryParse(clearValue, out clear);
        }

        LapsEncryptedBlob? blob = null;
        if (encryptedValue is not null)
        {
            LapsEncryptedBlob.TryParse(encryptedValue, out blob);
        }

        LapsEntry Entry(LapsOutcome outcome, LapsSecret? secret = null, DateTimeOffset? updated = null, bool failed = false) => new()
        {
            Source = LapsSource.WindowsLaps,
            Outcome = outcome,
            Secret = secret,
            UpdateTime = updated ?? secret?.UpdateTime,
            Expiration = expiration,
            DecryptionFailed = failed,
        };

        if (blob is not null && (clear is null || IsNewer(blob.UpdateTime, clear.UpdateTime)))
        {
            if (decryptor is null)
            {
                return Entry(LapsOutcome.Encrypted, updated: blob.UpdateTime);
            }

            SensitiveBuffer? buffer;
            try
            {
                buffer = await decryptor.DecryptAsync(blob.ProtectedData, cancellationToken).ConfigureAwait(false);
            }
            catch (CryptographicException)
            {
                buffer = null;
            }

            if (buffer is null)
            {
                return Entry(LapsOutcome.Encrypted, updated: blob.UpdateTime, failed: true);
            }

            using (buffer)
            {
                return LapsPasswordJson.TryParseUtf16(buffer.Span, out var decrypted)
                    ? Entry(LapsOutcome.Password, decrypted, decrypted!.UpdateTime ?? blob.UpdateTime)
                    : Entry(LapsOutcome.UnknownFormat, updated: blob.UpdateTime);
            }
        }

        if (clear is not null)
        {
            return Entry(LapsOutcome.Password, clear);
        }

        if (clearValue is not null || encryptedValue is not null)
        {
            return Entry(LapsOutcome.UnknownFormat);
        }

        return Entry(expiry is null ? LapsOutcome.NotStored : LapsOutcome.NotReadable);
    }

    private static LapsEntry LegacyEntry(DirectoryObject computer)
    {
        var expiry = computer.GetInt64(LapsAttributes.LegacyExpiration);
        var password = computer.GetString(LapsAttributes.LegacyPassword);
        return new LapsEntry
        {
            Source = LapsSource.LegacyLaps,
            Outcome = !string.IsNullOrEmpty(password) ? LapsOutcome.Password : expiry is null ? LapsOutcome.NotStored : LapsOutcome.NotReadable,
            Secret = string.IsNullOrEmpty(password) ? null : new LapsSecret(null, password, null),
            Expiration = expiry is { } value ? AdConvert.FromFileTime(value) : null,
        };
    }

    private static bool IsNewer(DateTimeOffset? first, DateTimeOffset? second) => first is { } a && (second is not { } b || a > b);
}
