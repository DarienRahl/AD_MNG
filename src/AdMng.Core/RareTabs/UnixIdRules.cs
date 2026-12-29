using System.Globalization;

namespace AdMng.Core.RareTabs;

/// <summary>The numbers of the UNIX attributes <c>uidNumber</c> and <c>gidNumber</c> (docs/dev/p6-aduc-tabs.md 3.2).</summary>
public static class UnixIdRules
{
    public const int Minimum = 0;

    public const int Maximum = int.MaxValue;

    /// <summary>A number of 0 to 2147483647 in ASCII digits (no sign); surrounding white space is ignored.</summary>
    public static bool TryParse(string? text, out int value) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
