using AdMng.Core.ActiveDirectory;
using AdMng.Core.Schema;

namespace AdMng.Core.Extraction;

/// <summary>
/// Which attributes a value extraction may read, and the suggested columns. Secret and confidential values are never
/// extracted (stricter than the list export, which asks first), nor is binary content other than GUIDs and SIDs.
/// </summary>
public static class ExtractionAttributes
{
    /// <summary>
    /// True when the attribute may be a column: the schema defines it (so its confidentiality is known), it is not secret
    /// (<see cref="SecretAttributes.IsSecret"/>) and not binary, except <c>objectGUID</c> and <c>objectSid</c>. A name that
    /// is not a plain attribute name ("*", "+", an OID, a name with options) is not available.
    /// </summary>
    public static bool IsAvailable(string? name, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!IsName(name) || schema.FindAttribute(name!) is null || SecretAttributes.IsSecret(name!, schema))
        {
            return false;
        }

        return !schema.IsBinary(name!)
            || string.Equals(name, Attr.ObjectGuid, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, Attr.ObjectSid, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The common columns of the types, without repetitions, followed by the DN and the canonical path: the attributes the
    /// schema defines and allows. <c>DOMAIN\logon</c> needs the NetBIOS name of the domain; the caller leaves it out
    /// without one.
    /// </summary>
    public static IReadOnlyList<ExtractionColumn> Suggested(ExtractionObjectTypes types, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var result = new List<ExtractionColumn>();
        if (types.HasFlag(ExtractionObjectTypes.Users))
        {
            Add(Attr.Mail);
            Add(Attr.UserPrincipalName);
            Add(Attr.SamAccountName);
            AddKind(ExtractionColumnKind.DomainLogon);
            Add(Attr.DisplayName);
            Add(Attr.TelephoneNumber);
            Add(Attr.Mobile);
            Add(Attr.EmployeeNumber);
            Add(Attr.EmployeeId);
            Add(Attr.Department);
        }

        if (types.HasFlag(ExtractionObjectTypes.Computers))
        {
            Add(Attr.DnsHostName);
            Add(Attr.OperatingSystem);
            Add(Attr.OperatingSystemVersion);
            Add(Attr.LastLogonTimestamp);
            Add(Attr.SamAccountName);
            AddKind(ExtractionColumnKind.DomainLogon);
        }

        if (types.HasFlag(ExtractionObjectTypes.Groups))
        {
            Add(Attr.Mail);
            Add(Attr.SamAccountName);
            AddKind(ExtractionColumnKind.DomainLogon);
            Add(Attr.DisplayName);
            Add(Attr.Description);
            Add(Attr.ManagedBy);
        }

        if (types.HasFlag(ExtractionObjectTypes.Contacts))
        {
            Add(Attr.Mail);
            Add(Attr.DisplayName);
            Add(Attr.TelephoneNumber);
            Add(Attr.Mobile);
            Add(Attr.Department);
            Add(Attr.Company);
        }

        if (types != ExtractionObjectTypes.None)
        {
            AddKind(ExtractionColumnKind.DistinguishedName);
            AddKind(ExtractionColumnKind.CanonicalPath);
        }

        return result;

        void Add(string attribute)
        {
            if (IsAvailable(attribute, schema) && !result.Any(c => string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(ExtractionColumn.Of(attribute));
            }
        }

        void AddKind(ExtractionColumnKind kind)
        {
            if (!result.Any(c => c.Kind == kind))
            {
                result.Add(new ExtractionColumn(kind));
            }
        }
    }

    private static bool IsName(string? name) =>
        !string.IsNullOrEmpty(name) && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
