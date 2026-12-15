using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IKeyFileWriter"/> over <see cref="IKeyFileStore"/> (docs/dev/p-certificate-services.md 3.3, <i>Files</i>): the
/// <c>.pfx</c> (<see cref="KeyFilePkcs12"/>) and the <c>.sig</c> (<see cref="SigContainer"/>) sealed in memory, written to
/// temporary names in the person's folder, the earlier files renamed to <c>.bak_&lt;time&gt;</c>, the new files moved into place;
/// a failure before the last move deletes the temporary files and keeps the old ones. The <c>.sig</c> written is read back
/// with <see cref="SigContainer.Decrypt"/> before it is moved into place.
/// </summary>
public sealed class KeyFileWriter(IKeyFileStore store) : IKeyFileWriter
{
    private readonly IKeyFileStore _store = store ?? throw new ArgumentNullException(nameof(store));

    /// <inheritdoc />
    public Task<KeyFileWriteOutcome> WriteAsync(KeyFileWriteRequest request, HeldPrivateKey key, KeyFilePassword password, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"P2a A: KeyFileWriter.WriteAsync (3.3) – {_store.GetType().Name}.");

    /// <inheritdoc />
    public Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: KeyFileWriter.ReadPfxAsync (3.3).");
}
