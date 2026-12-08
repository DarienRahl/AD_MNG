using System.ComponentModel;
using AdMng.Presentation.Services;

namespace AdMng.App.Services;

/// <summary>
/// The edition of this process (docs/dev/microsoft-store.md D12): read once from its MSIX package identity
/// (<see cref="PackageIdentity"/>) - none for the zip edition, the package's family name and origin for the Microsoft Store
/// edition and a sideloaded test package. Application-wide singleton; the About box and the problem report show it.
/// </summary>
public sealed class AppDistribution : IAppDistribution
{
    public AppDistribution()
    {
        try
        {
            PackageFamilyName = PackageIdentity.CurrentFamilyName();
            PackageOrigin = PackageIdentity.CurrentFullName() is { } fullName ? PackageIdentity.OriginOf(fullName) : AppPackageOrigin.Unknown;
        }
        catch (Win32Exception)
        {
            // Windows answered with an unexpected error: the program runs as it does without a package; the report says so.
            PackageFamilyName = null;
            PackageOrigin = AppPackageOrigin.Unknown;
        }
    }

    public bool IsPackaged => PackageFamilyName is not null;

    public string? PackageFamilyName { get; }

    public AppPackageOrigin PackageOrigin { get; }

    public override string ToString() => IsPackaged ? $"MSIX {PackageFamilyName} ({PackageOrigin})" : "zip";
}
