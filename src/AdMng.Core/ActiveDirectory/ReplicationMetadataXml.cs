using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using AdMng.Core.Ldap;

namespace AdMng.Core.ActiveDirectory;

/// <summary>
/// The shared reading of the XML values of the constructed replication metadata attributes (<c>msDS-ReplAttributeMetaData</c>
/// and <c>msDS-ReplValueMetaData</c>): a hardened <see cref="XmlReader"/> (no DTD, no resolver, size limit) over a value that
/// Windows ends with a NUL character and writes without escaping <c>&amp;</c> (and the <c>\&lt;</c> of a DN) - both are
/// repaired first. <c>pbData</c>, the binary part of a DN-binary or DN-string value, is skipped unread.
/// </summary>
internal static partial class ReplicationMetadataXml
{
    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "pszAttributeName", "pszObjectDn", "dwVersion", "ftimeLastOriginatingChange", "ftimeCreated", "ftimeDeleted",
        "uuidLastOriginatingDsaInvocationID", "pszLastOriginatingDsaDN",
    };

    /// <summary>The fields of one value (child element name to trimmed text), null for an empty, oversized or malformed one.</summary>
    public static Dictionary<string, string>? Read(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            return null;
        }

        var sanitized = UnescapedAmpersand().Replace(value.Replace("\0", string.Empty, StringComparison.Ordinal), "&amp;");
        sanitized = EscapedLessThan().Replace(sanitized, "$1\\&lt;");
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            MaxCharactersInDocument = maxLength,
        };
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var reader = XmlReader.Create(new StringReader(sanitized), settings);
            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1)
                {
                    reader.Read();
                    continue;
                }

                // Both calls move to the next node themselves.
                var element = reader.LocalName;
                if (Fields.Contains(element))
                {
                    fields[element] = reader.ReadElementContentAsString().Trim();
                }
                else
                {
                    reader.Skip();
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return fields;
    }

    /// <summary>The text of a field, null when it is missing or empty.</summary>
    public static string? Text(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out var text) && text.Length > 0 ? text : null;

    public static int? Number(IReadOnlyDictionary<string, string> fields, string name) =>
        int.TryParse(Text(fields, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    public static DateTimeOffset? Time(IReadOnlyDictionary<string, string> fields, string name) =>
        DateTimeOffset.TryParse(Text(fields, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            ? time
            : null;

    /// <summary>A time where Windows writes 1601-01-01 for "never" (<c>ftimeDeleted</c> of a value that exists).</summary>
    public static DateTimeOffset? TimeOrNever(IReadOnlyDictionary<string, string> fields, string name) =>
        Time(fields, name) is { Year: > 1601 } time ? time : null;

    /// <summary>The invocation ID of the originating DC, null when missing or all zeros.</summary>
    public static Guid? InvocationId(IReadOnlyDictionary<string, string> fields) =>
        Guid.TryParse(Text(fields, "uuidLastOriginatingDsaInvocationID"), out var id) && id != Guid.Empty ? id : null;

    /// <summary>The DN of the server object of an NTDS Settings object (its parent), null when not known.</summary>
    public static string? ServerDnOf(string? dsaDn) =>
        dsaDn is not null && DistinguishedName.TryParse(dsaDn, out var dn) && dn.Parent is { IsRoot: false } server ? server.ToString() : null;

    [GeneratedRegex(@"&(?!(amp|lt|gt|quot|apos|#\d+|#x[0-9A-Fa-f]+);)", RegexOptions.CultureInvariant)]
    private static partial Regex UnescapedAmpersand();

    // A DN writes "<" as "\<" (an odd number of backslashes); a tag is never preceded by such a backslash.
    [GeneratedRegex(@"(?<!\\)((?:\\\\)*)\\<", RegexOptions.CultureInvariant)]
    private static partial Regex EscapedLessThan();
}
