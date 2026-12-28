using System.Globalization;
using AdMng.Core.Ldap;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// The quarantine note in <c>description</c> (docs/dev/p3-inactive-wizard.md 5): the existing text, then
/// <c>| operator text [Sternik AD quarantine yyyy-MM-dd; from OU=…]</c>. The marker is fixed and not translated, so that a
/// later step can find the objects and the date in any language. Pure; no directory access.
/// </summary>
public static class QuarantineNote
{
    /// <summary>The fixed start of the marker; the date follows.</summary>
    public const string MarkerPrefix = "[Sternik AD quarantine ";

    /// <summary>The longest operator text.</summary>
    public const int MaxTextLength = 200;

    /// <summary>The longest <c>description</c> of Active Directory, used when the schema does not say.</summary>
    public const int MaxDescriptionLength = 1024;

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The operator text is one line of at most <see cref="MaxTextLength"/> characters that does not hold the marker itself
    /// (it would falsify the date a later step reads). Empty is allowed: the marker alone is written.
    /// </summary>
    public static bool IsValidText(string? text)
    {
        if (text is null)
        {
            return false;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= MaxTextLength
            && !trimmed.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')
            && !trimmed.Contains(MarkerPrefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The new <c>description</c>: the existing text unchanged, then the note.</summary>
    /// <param name="existing">The current description; null or empty when there is none.</param>
    /// <param name="text">The operator's text (<see cref="IsValidText"/>).</param>
    /// <param name="date">The date of the marker (the operator's local date).</param>
    /// <param name="origin">The container the object comes from (<see cref="OriginOf"/>); null or empty = not noted.</param>
    /// <exception cref="ArgumentException">The text is not valid.</exception>
    public static string Compose(string? existing, string text, DateOnly date, string? origin)
    {
        if (!IsValidText(text))
        {
            throw new ArgumentException("The note text is not valid.", nameof(text));
        }

        var day = date.ToString(DateFormat, CultureInfo.InvariantCulture);
        var marker = string.IsNullOrEmpty(origin) ? $"{MarkerPrefix}{day}]" : $"{MarkerPrefix}{day}; from {origin}]";
        var trimmed = text.Trim();
        var note = trimmed.Length == 0 ? marker : $"{trimmed} {marker}";
        return string.IsNullOrEmpty(existing) ? note : $"{existing} | {note}";
    }

    /// <summary>The newest date of the markers in the description values; null when they hold none.</summary>
    public static DateOnly? NewestDate(IEnumerable<string> descriptions)
    {
        ArgumentNullException.ThrowIfNull(descriptions);
        DateOnly? newest = null;
        foreach (var date in descriptions.SelectMany(Dates))
        {
            if (newest is null || date > newest)
            {
                newest = date;
            }
        }

        return newest;
    }

    /// <summary>The description values hold a marker of <paramref name="date"/>.</summary>
    public static bool HasDate(IEnumerable<string> descriptions, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(descriptions);
        return descriptions.SelectMany(Dates).Contains(date);
    }

    /// <summary>
    /// The container of an object without the domain part, e.g. <c>OU=Biuro,OU=Firma</c>; null for an object directly below
    /// the domain head, outside the naming context or with a DN that does not parse.
    /// </summary>
    public static string? OriginOf(string distinguishedName, string namingContext)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(namingContext);
        if (!DistinguishedName.TryParse(distinguishedName, out var dn) || dn.Parent is not { } parent
            || !DistinguishedName.TryParse(namingContext, out var domain) || !parent.IsDescendantOf(domain))
        {
            return null;
        }

        var portable = DistinguishedName.ToPortable(parent.ToString(), namingContext);
        return portable[..portable.LastIndexOf(',')];
    }

    /// <summary>The dates of the well formed markers of one value: a date followed by <c>]</c> or <c>;</c>.</summary>
    private static IEnumerable<DateOnly> Dates(string description)
    {
        var from = 0;
        while (from < description.Length)
        {
            var at = description.IndexOf(MarkerPrefix, from, StringComparison.Ordinal);
            if (at < 0)
            {
                yield break;
            }

            from = at + MarkerPrefix.Length;
            if (description.Length > from + DateFormat.Length
                && description[from + DateFormat.Length] is ']' or ';'
                && DateOnly.TryParseExact(description.AsSpan(from, DateFormat.Length), DateFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
            {
                yield return date;
            }
        }
    }
}
