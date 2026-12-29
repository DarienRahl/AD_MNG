using System.IO;
using AdMng.Presentation.Services;

namespace AdMng.App.Services;

/// <summary>
/// The edition of this process (docs/dev/microsoft-store.md D12), read once from its MSIX package identity (<see cref="PackageIdentity"/>):
/// the Microsoft Store edition (and a sideloaded test package) runs from its package's folder with that package's identity, and its
/// family name and origin are shown. Everything else is the zip edition – a process without package identity, or a zip
/// <c>AdMng.exe</c> that a program of another MSIX package started, which can inherit that package's identity as probe P6's child inherits
/// the Store package's (M3R). Application-wide singleton; the About box and the problem report show it. Reading it never stops the start:
/// the main window takes it in its constructor, so whatever Windows answers, the program runs and names the zip edition.
/// </summary>
public sealed class AppDistribution : IAppDistribution
{
    public AppDistribution()
        : this(PackageIdentity.Windows, AppContext.BaseDirectory)
    {
    }

    /// <param name="identity">The package identity of the process.</param>
    /// <param name="programFolder">The folder the program runs from (<see cref="AppContext.BaseDirectory"/>).</param>
    internal AppDistribution(IPackageIdentityReader identity, string programFolder)
    {
        ArgumentNullException.ThrowIfNull(identity);
        try
        {
            // Without package identity (every start of the zip edition) this is the one call.
            if (identity.FamilyName() is not { } family)
            {
                return;
            }

            if (IsInside(programFolder, identity.PackagePath()))
            {
                var origin = identity.FullName() is { } fullName ? identity.OriginOf(fullName) : AppPackageOrigin.Unknown;
                (PackageFamilyName, PackageOrigin) = (family, origin);
            }
            else
            {
                InheritedPackageFamilyName = family;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // An answer Windows should never give: the program runs as the zip edition does, and says so.
            (PackageFamilyName, PackageOrigin, InheritedPackageFamilyName) = (null, AppPackageOrigin.Unknown, null);
        }
    }

    public bool IsPackaged => PackageFamilyName is not null;

    public string? PackageFamilyName { get; }

    public AppPackageOrigin PackageOrigin { get; }

    public string? InheritedPackageFamilyName { get; }

    public override string ToString() =>
        IsPackaged ? $"MSIX {PackageFamilyName} ({PackageOrigin})"
        : InheritedPackageFamilyName is { } inherited ? $"zip (package identity inherited from {inherited})"
        : "zip";

    /// <summary>Whether <paramref name="programFolder"/> is <paramref name="packageFolder"/> or a folder inside it.</summary>
    private static bool IsInside(string programFolder, string? packageFolder)
    {
        if (string.IsNullOrWhiteSpace(packageFolder) || string.IsNullOrWhiteSpace(programFolder))
        {
            return false;
        }

        var program = Path.TrimEndingDirectorySeparator(Path.GetFullPath(programFolder));
        var package = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packageFolder));
        return string.Equals(program, package, StringComparison.OrdinalIgnoreCase)
            || program.StartsWith(package + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>What <see cref="AppDistribution"/> reads of the process's package identity (<see cref="PackageIdentity.Windows"/>; tests give
/// their own). Each member may throw what Windows answers.</summary>
internal interface IPackageIdentityReader
{
    /// <summary>The package family name, or null without package identity.</summary>
    string? FamilyName();

    /// <summary>The package full name, or null without package identity.</summary>
    string? FullName();

    /// <summary>The install folder of the package, or null without package identity.</summary>
    string? PackagePath();

    /// <summary>Where the installed package came from.</summary>
    AppPackageOrigin OriginOf(string fullName);
}
