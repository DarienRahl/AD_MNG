using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using AdMng.Presentation.Pki.Certificates;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace AdMng.App.Services;

/// <summary>
/// The dialogs of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4). The folder picker and the change plan
/// preview are the ones of the Group Policy windows (<c>PickFolderAsync</c>, <c>ShowPlanPreviewAsync</c>): both are owned by the
/// window the operator works in, which is the <i>Certyfikaty</i> window while they use it. Added here: the <c>.pfx</c> file and
/// <i>Otwórz folder</i>.
/// </summary>
public sealed partial class DialogService : ICertificateDialogs
{
    /// <summary>The system open-file dialog for a PKCS #12 file.</summary>
    public async Task<string?> PickPfxAsync(string title, string? initialFolder)
    {
        var start = await StartFolderAsync(initialFolder).ConfigureAwait(true);
        string? file = null;
        await OnUiThreadAsync(() =>
        {
            // The format's name is the same in every language.
            var dialog = new OpenFileDialog { Title = title, Filter = "PKCS #12 (*.pfx;*.p12)|*.pfx;*.p12", CheckFileExists = true, Multiselect = false };
            if (start is not null)
            {
                dialog.InitialDirectory = start;
            }

            var owner = _windows.GetOwner();
            if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
            {
                file = dialog.FileName;
            }

            return file is not null;
        }).ConfigureAwait(true);
        return file;
    }

    /// <summary>
    /// <i>Otwórz folder</i>: File Explorer with the file (or folder) selected in its folder. False when Explorer could not be
    /// started or the path is not a full one. Nothing is read here: a share that does not answer never blocks the program.
    /// </summary>
    public bool ShowInFolder(string filePath)
    {
        ArgumentNullException.ThrowIfNull(filePath);

        // A Windows path holds no quotation mark: the argument of /select cannot be broken out of.
        if (_closed || !Path.IsPathFullyQualified(filePath) || filePath.Contains('"', StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer) { Arguments = $"/select,\"{filePath}\"", UseShellExecute = false });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or NotSupportedException)
        {
            // The kind only: a path names a person.
            _logger.LogWarning("A folder was not shown ({Kind}).", ex.GetType().Name);
            return false;
        }
    }
}
