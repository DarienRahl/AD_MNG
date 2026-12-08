using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AdMng.App.Services;

/// <summary>
/// The MSIX package identity of this process - the Microsoft Store edition runs with one, the zip edition without
/// (docs/dev/microsoft-store.md D12). Read through <c>GetCurrentPackageFullName</c> of kernel32, where
/// <c>APPMODEL_ERROR_NO_PACKAGE</c> means "not packaged"; no WinRT. The smoke test asks for it with
/// <c>--expect-packaged</c> (D8).
/// </summary>
internal static class PackageIdentity
{
    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;
    private const int AppModelErrorNoPackage = 15700;

    /// <summary>
    /// The full name of the package this process runs from (<c>&lt;name&gt;_&lt;version&gt;_x64__&lt;publisher id&gt;</c>),
    /// or null when it has no package identity.
    /// </summary>
    /// <exception cref="Win32Exception">Windows answered with another error.</exception>
    public static string? CurrentFullName()
    {
        uint length = 0;
        var result = GetCurrentPackageFullName(ref length, null);
        if (result == AppModelErrorNoPackage)
        {
            return null;
        }

        if (result != ErrorInsufficientBuffer)
        {
            throw new Win32Exception(result);
        }

        var buffer = new char[length];
        result = GetCurrentPackageFullName(ref length, buffer);
        if (result != ErrorSuccess)
        {
            throw new Win32Exception(result);
        }

        // The length counts the terminating null character.
        return new string(buffer, 0, (int)length - 1);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, [Out] char[]? packageFullName);
}
