using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The dialogs of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4; implemented by the App's dialog service of
/// the connection window, scoped, owned by the <i>Certyfikaty</i> window; Presentation registers an "unavailable" fallback that
/// answers <i>cancelled</i>). May be called from any thread.
/// </summary>
public interface ICertificateDialogs
{
    /// <summary>The system folder picker: the root folder of the key files or another folder of a run (null: cancelled).</summary>
    Task<string?> PickFolderAsync(string title, string? initialFolder);

    /// <summary>The open-file dialog of <i>Utwórz .sig z pliku .pfx…</i> (<c>*.pfx</c>, <c>*.p12</c>; null: cancelled).</summary>
    Task<string?> PickPfxAsync(string title, string? initialFolder);

    /// <summary><i>Otwórz folder</i>: Explorer with the file selected; false when it could not be shown.</summary>
    bool ShowInFolder(string filePath);

    /// <summary>The change plan preview of a CA action (modal). True when something was written to the CA.</summary>
    Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview);
}
