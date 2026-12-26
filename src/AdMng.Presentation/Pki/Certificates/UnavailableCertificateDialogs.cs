using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The fallback <see cref="ICertificateDialogs"/> of Presentation (docs/dev/p-certificate-services.md 3.4), registered with
/// <c>TryAddScoped</c> in <c>AddAdMngPki()</c> until the App's dialog service of the connection window replaces it (item E): every
/// dialog answers <i>cancelled</i> – no folder, no file, no Explorer, nothing written to the CA.
/// </summary>
public sealed class UnavailableCertificateDialogs : ICertificateDialogs
{
    /// <summary>Cancelled.</summary>
    public Task<string?> PickFolderAsync(string title, string? initialFolder) => Task.FromResult<string?>(null);

    /// <summary>Cancelled.</summary>
    public Task<string?> PickPfxAsync(string title, string? initialFolder) => Task.FromResult<string?>(null);

    /// <summary>Not shown.</summary>
    public bool ShowInFolder(string filePath) => false;

    /// <summary>Cancelled: nothing was written to the CA.</summary>
    public Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview) => Task.FromResult(false);

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(UnavailableCertificateDialogs);
}
