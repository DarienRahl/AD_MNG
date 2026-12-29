using System.Collections;
using System.Globalization;
using System.Management.Automation;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Planning;

/// <summary>
/// The values of <c>Set-AdmObject</c>'s hashtables as the pending plan holds them (docs/dev/r2-powershell-writes.md 4): text,
/// numbers, booleans (<c>TRUE</c>/<c>FALSE</c>), GUIDs and arrays of them. Everything else is refused with a hint: empty text
/// and <c>$null</c> (use <c>-Clear</c>), dates and bytes.
/// </summary>
internal static class AdmPlanValues
{
    /// <summary>The values of <paramref name="value"/> as text; null with <paramref name="problem"/> (a message in <paramref name="culture"/>) when refused.</summary>
    public static IReadOnlyList<string>? ToTexts(string attribute, object? value, CultureInfo culture, out string? problem)
    {
        problem = null;
        value = Unwrap(value);
        var items = new List<object?>();
        switch (value)
        {
            case byte[]:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueBytes, attribute);
                return null;
            case string or IDictionary:
                items.Add(value);
                break;
            case IEnumerable enumerable:
                foreach (var item in enumerable)
                {
                    items.Add(Unwrap(item));
                }

                break;
            default:
                items.Add(value);
                break;
        }

        if (items.Count == 0)
        {
            problem = AdmText.Format(culture, AdmText.Keys.PlanValueEmpty, attribute);
            return null;
        }

        var texts = new List<string>(items.Count);
        foreach (var item in items)
        {
            var text = One(attribute, item, culture, out problem);
            if (text is null)
            {
                return null;
            }

            texts.Add(text);
        }

        return texts;
    }

    private static object? Unwrap(object? value) => value is PSObject wrapped ? wrapped.BaseObject : value;

    private static string? One(string attribute, object? item, CultureInfo culture, out string? problem)
    {
        problem = null;
        switch (item)
        {
            case null:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueEmpty, attribute);
                return null;
            case string { Length: 0 }:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueEmpty, attribute);
                return null;
            case string text:
                return text;
            case char character:
                return character.ToString();
            case bool flag:
                return flag ? "TRUE" : "FALSE";
            case Guid guid:
                return guid.ToString("D");
            case sbyte or short or ushort or int or uint or long or ulong:
                return Convert.ToString(item, CultureInfo.InvariantCulture);
            case DateTime or DateTimeOffset:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueDate, attribute);
                return null;
            case byte or byte[]:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueBytes, attribute);
                return null;
            default:
                problem = AdmText.Format(culture, AdmText.Keys.PlanValueType, attribute, item.GetType().Name);
                return null;
        }
    }
}
