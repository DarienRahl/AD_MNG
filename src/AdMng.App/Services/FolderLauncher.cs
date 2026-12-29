using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using AdMng.Presentation.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AdMng.App.Services;

/// <summary>
/// Opens a folder in File Explorer (<em>Settings folder → Open folder</em> of the settings window, docs/dev/v5-settings.md D13).
/// Application-wide and stateless. A folder that does not exist yet (the settings were never saved) is created first, as the
/// settings store would; nothing is read or written in it.
/// </summary>
public sealed class FolderLauncher(ILogger<FolderLauncher>? logger = null) : IFolderLauncher
{
    private readonly ILogger<FolderLauncher> _logger = logger ?? NullLogger<FolderLauncher>.Instance;

    public bool Open(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        try
        {
            System.IO.Directory.CreateDirectory(folder);
            using var _ = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            // The kind only: a path is no directory value, yet it names the user's profile.
            _logger.LogWarning("The settings folder was not opened ({Kind}).", ex.GetType().Name);
            return false;
        }
    }
}
