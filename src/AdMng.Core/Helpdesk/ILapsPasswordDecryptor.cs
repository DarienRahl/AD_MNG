using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// Decrypts the protected data of an encrypted Windows LAPS password (DPAPI-NG, which exists only on Windows). The App
/// provides it later; without one the value is reported as encrypted.
/// </summary>
public interface ILapsPasswordDecryptor
{
    /// <summary>
    /// The clear bytes (the LAPS JSON in UTF-16LE), owned and disposed by the caller; null when the signed-in account cannot
    /// decrypt the value. An implementation throws nothing that carries the value or its bytes.
    /// </summary>
    Task<SensitiveBuffer?> DecryptAsync(ReadOnlyMemory<byte> protectedData, CancellationToken cancellationToken);
}
