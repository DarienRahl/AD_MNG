using System.ComponentModel;
using System.Runtime.InteropServices;
using AdMng.Presentation.Services;

namespace AdMng.App.Services;

/// <summary>
/// The MSIX package identity of this process - the Microsoft Store edition runs with one, the zip edition without
/// (docs/dev/microsoft-store.md D12). Read through <c>GetCurrentPackageFullName</c>, <c>GetCurrentPackageFamilyName</c> and
/// <c>GetCurrentPackagePath</c> of kernel32, where <c>APPMODEL_ERROR_NO_PACKAGE</c> means "not packaged", and
/// <c>GetStagedPackageOrigin</c> of kernelbase (where its page names it); no WinRT. The smoke test asks for it with
/// <c>--expect-packaged</c> (D8); <see cref="AppDistribution"/> gives it to the About box and the problem report.
/// </summary>
internal static class PackageIdentity
{
    /// <summary>What a <c>GetCurrentPackage…</c> call answers when the process has no package identity.</summary>
    public const int AppModelErrorNoPackage = 15700;

    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;

    private delegate int PackageString(ref uint length, char[]? buffer);

    /// <summary>The identity of this process as Windows answers it, for <see cref="AppDistribution"/>.</summary>
    public static IPackageIdentityReader Windows { get; } = new WindowsReader();

    /// <summary>
    /// The full name of the package this process runs from (<c>&lt;name&gt;_&lt;version&gt;_x64__&lt;publisher id&gt;</c>),
    /// or null when it has no package identity.
    /// </summary>
    /// <exception cref="Win32Exception">Windows answered with another error.</exception>
    public static string? CurrentFullName() => Read(GetCurrentPackageFullName);

    /// <summary>The family name of the package (<c>&lt;name&gt;_&lt;publisher id&gt;</c>), or null without package identity.</summary>
    /// <exception cref="Win32Exception">Windows answered with another error.</exception>
    public static string? CurrentFamilyName() => Read(GetCurrentPackageFamilyName);

    /// <summary>The install folder of the package (<c>…\WindowsApps\&lt;full name&gt;</c>), or null without package identity.</summary>
    /// <exception cref="Win32Exception">Windows answered with another error.</exception>
    public static string? CurrentPath() => Read(GetCurrentPackagePath);

    /// <summary>
    /// Where the installed package <paramref name="fullName"/> came from; <see cref="AppPackageOrigin.Unknown"/> when Windows does
    /// not say (an error, or a Windows without the function).
    /// </summary>
    public static AppPackageOrigin OriginOf(string fullName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        try
        {
            return GetStagedPackageOrigin(fullName, out var origin) == ErrorSuccess && Enum.IsDefined((AppPackageOrigin)origin)
                ? (AppPackageOrigin)origin
                : AppPackageOrigin.Unknown;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return AppPackageOrigin.Unknown;
        }
    }

    /// <summary>The string a <c>GetCurrentPackage…</c> function gives: the length first, then the text into a buffer of it.</summary>
    private static string? Read(PackageString call)
    {
        uint length = 0;
        var result = call(ref length, null);
        if (result == AppModelErrorNoPackage)
        {
            return null;
        }

        if (result != ErrorInsufficientBuffer)
        {
            throw new Win32Exception(result);
        }

        var buffer = new char[length];
        result = call(ref length, buffer);
        if (result != ErrorSuccess)
        {
            throw new Win32Exception(result);
        }

        // The length counts the terminating null character.
        return new string(buffer, 0, (int)length - 1);
    }

    private sealed class WindowsReader : IPackageIdentityReader
    {
        public string? FamilyName() => CurrentFamilyName();

        public string? FullName() => CurrentFullName();

        public string? PackagePath() => CurrentPath();

        public AppPackageOrigin OriginOf(string fullName) => PackageIdentity.OriginOf(fullName);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, [Out] char[]? packageFullName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, [Out] char[]? packageFamilyName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackagePath(ref uint pathLength, [Out] char[]? path);

    // Its page names Kernelbase.dll (onecoreuap.lib), not kernel32 as the GetCurrentPackage… pages do (MV, D12).
    [DllImport("kernelbase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetStagedPackageOrigin(string packageFullName, out int origin);
}
