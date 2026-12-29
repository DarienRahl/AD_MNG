using System.Text;

namespace AdMng.Core.Batch.Copying;

/// <summary>A path of the template rewritten for one new account.</summary>
/// <param name="Value">The path to write.</param>
/// <param name="TemplateNameRemains">The template's logon name is still somewhere in it (a warning).</param>
public sealed record UserCopyPath(string Value, bool TemplateNameRemains)
{
    /// <summary>The flag only – a path is directory data.</summary>
    public override string ToString() => $"Copied path (template name remains={TemplateNameRemains})";
}

/// <summary>
/// The new logon name in the profile paths of a copied account (docs/dev/p3-copy-user.md 3): <c>%username%</c> (any case) and
/// a whole path segment equal to the template's logon name – also <c>name$</c> (a hidden share) and <c>name.ext</c> (a
/// script or profile version) – become the new logon name. The server of a UNC path is never rewritten. The template's name
/// anywhere else stays and is reported. No folder or file is created.
/// </summary>
public static class UserCopyPaths
{
    /// <summary>The variable ADUC accepts in a path field.</summary>
    public const string UserNameToken = "%username%";

    private const int MaxExtension = 4;

    /// <summary>
    /// <paramref name="value"/> for the account <paramref name="newName"/> instead of the template <paramref name="templateName"/>.
    /// An empty <paramref name="newName"/> (a row without a logon name) changes nothing.
    /// </summary>
    public static UserCopyPath Substitute(string value, string templateName, string newName)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(templateName);
        ArgumentNullException.ThrowIfNull(newName);
        if (newName.Length == 0)
        {
            return new UserCopyPath(value, Holds(value, templateName));
        }

        var unc = value.StartsWith(@"\\", StringComparison.Ordinal) || value.StartsWith("//", StringComparison.Ordinal);
        var result = new StringBuilder(value.Length + newName.Length);
        var remains = false;
        var index = 0;
        var segmentNumber = 0;
        while (index <= value.Length)
        {
            var end = value.AsSpan(index).IndexOfAny('\\', '/') is var at and >= 0 ? index + at : value.Length;
            var segment = value[index..end];
            var isServer = false;
            if (segment.Length > 0)
            {
                isServer = unc && segmentNumber == 0;
                segmentNumber++;
            }

            var (text, stays) = Segment(segment, templateName, newName, isServer);
            result.Append(text);
            remains |= stays;
            if (end == value.Length)
            {
                break;
            }

            result.Append(value[end]);
            index = end + 1;
        }

        return new UserCopyPath(result.ToString(), remains);
    }

    private static (string Text, bool Remains) Segment(string segment, string templateName, string newName, bool isServer)
    {
        if (segment.Contains(UserNameToken, StringComparison.OrdinalIgnoreCase))
        {
            var parts = SplitAtToken(segment);
            return (string.Join(newName, parts), parts.Any(p => Holds(p, templateName)));
        }

        if (!isServer && templateName.Length > 0)
        {
            if (string.Equals(segment, templateName, StringComparison.OrdinalIgnoreCase))
            {
                return (newName, false);
            }

            if (string.Equals(segment, templateName + "$", StringComparison.OrdinalIgnoreCase))
            {
                return (newName + "$", false);
            }

            if (ExtensionOf(segment, templateName) is { } extension)
            {
                return (newName + extension, false);
            }
        }

        return (segment, Holds(segment, templateName));
    }

    /// <summary>The text around every <see cref="UserNameToken"/>, whatever its case.</summary>
    private static string[] SplitAtToken(string segment)
    {
        var parts = new List<string>();
        var start = 0;
        while (segment.IndexOf(UserNameToken, start, StringComparison.OrdinalIgnoreCase) is var at and >= 0)
        {
            parts.Add(segment[start..at]);
            start = at + UserNameToken.Length;
        }

        parts.Add(segment[start..]);
        return [.. parts];
    }

    /// <summary>The <c>.ext</c> of <c>templateName.ext</c> (up to four letters or digits), or null.</summary>
    private static string? ExtensionOf(string segment, string templateName)
    {
        var length = segment.Length - templateName.Length - 1;
        return length is >= 1 and <= MaxExtension
            && segment.StartsWith(templateName + ".", StringComparison.OrdinalIgnoreCase)
            && segment.AsSpan(templateName.Length + 1).IndexOfAnyExcept("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789") < 0
                ? segment[templateName.Length..]
                : null;
    }

    private static bool Holds(string text, string templateName) =>
        templateName.Length > 0 && text.Contains(templateName, StringComparison.OrdinalIgnoreCase);
}
