using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Sheets;

/// <summary>Why a cell of the sheet cannot be edited; the window shows it as the cell's tool tip.</summary>
public enum SheetReadOnlyReason
{
    /// <summary>The cell can be edited.</summary>
    None,

    /// <summary>The name column: it identifies the row and is never edited.</summary>
    Name,

    /// <summary>The schema does not allow the attribute for the classes of the row's object.</summary>
    NotAllowed,

    /// <summary>The object holds more than one value; a cell holds one.</summary>
    MultipleValues,

    /// <summary><c>sAMAccountName</c> of a computer (the computer's logon name is not renamed from a table).</summary>
    ComputerLogon,

    /// <summary>The object was not returned when the column was added (it is gone): nothing is known about the value.</summary>
    NotRead,
}

/// <summary>
/// The column rules of the spreadsheet editor (docs/dev/p3-sheet-editor.md 3): which objects are rows, which attributes
/// may be columns, the default columns, the limits and whether a cell can be edited. Pure: schema metadata and names only.
/// </summary>
public static class SheetAttributes
{
    /// <summary>The most rows of a sheet.</summary>
    public const int MaxRows = 5000;

    /// <summary>The most columns of a sheet, the name column not counted.</summary>
    public const int MaxColumns = 20;

    /// <summary>Attributes that are never columns whatever the schema says.</summary>
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.Cn, Attr.Name, Attr.Ou, Attr.Dc, Attr.DistinguishedName, Attr.ObjectClass, Attr.DnsHostName,
        Attr.Country, Attr.CountryName, "legacyExchangeDN",
    };

    /// <summary>The default columns, in their order; a column is shown where a class of the rows allows it.</summary>
    public static IReadOnlyList<string> Defaults { get; } =
    [
        Attr.DisplayName, Attr.Title, Attr.Department, Attr.Company, Attr.TelephoneNumber, Attr.Office, Attr.Description,
    ];

    /// <summary>
    /// What the first read asks for: the <see cref="Defaults"/> the schema lets be columns at all (which of them a row
    /// offers is known only after its classes are read, see <see cref="DefaultColumns"/>).
    /// </summary>
    public static IReadOnlyList<string> DefaultReadAttributes(ISchemaCatalog schema) =>
        [.. Defaults.Where(d => IsColumn(d, schema))];

    /// <summary>
    /// The kinds of objects that are rows: users (inetOrgPerson included), computers (managed service accounts are computer
    /// accounts, as in the object lists and the value extraction), groups and contacts.
    /// </summary>
    public static bool IsRowKind(ObjectKind kind) => kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Group
        or ObjectKind.Contact || IsComputerAccount(kind);

    /// <summary>A computer or a managed service account (its <c>sAMAccountName</c> is read-only in the sheet).</summary>
    public static bool IsComputerAccount(ObjectKind kind) =>
        kind is ObjectKind.Computer or ObjectKind.ManagedServiceAccount or ObjectKind.GroupManagedServiceAccount;

    /// <summary>
    /// True when the attribute may be a column: a plain name the schema defines, not secret or confidential, writable (not
    /// system-only, constructed or a back link), single-valued (<c>description</c> excepted), of a string or Boolean syntax
    /// and not one of the names the sheet never edits.
    /// </summary>
    public static bool IsColumn(string? name, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!IsName(name) || Excluded.Contains(name!) || schema.FindAttribute(name!) is not { } definition
            || SecretAttributes.IsSecret(name!, schema) || definition.IsReadOnly || Excluded.Contains(definition.LdapName))
        {
            return false;
        }

        if (!definition.IsSingleValued && !string.Equals(definition.LdapName, Attr.Description, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return definition.Syntax is AttributeSyntax.UnicodeString or AttributeSyntax.CaseIgnoreString
            or AttributeSyntax.CaseExactString or AttributeSyntax.PrintableString or AttributeSyntax.IA5String
            or AttributeSyntax.NumericString or AttributeSyntax.Boolean;
    }

    /// <summary>
    /// The attributes the picker offers for rows with these classes: every column attribute a class of one of them allows, by
    /// name (schema spelling), sorted.
    /// </summary>
    public static IReadOnlyList<string> Offered(IEnumerable<IReadOnlyList<string>> objectClasses, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(objectClasses);
        ArgumentNullException.ThrowIfNull(schema);
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var classes in objectClasses.DistinctBy(c => string.Join('|', c), StringComparer.OrdinalIgnoreCase))
        {
            foreach (var attribute in schema.GetAllowedAttributes(classes))
            {
                if (IsColumn(attribute, schema))
                {
                    names.Add(schema.FindAttribute(attribute)!.LdapName);
                }
            }
        }

        return [.. names];
    }

    /// <summary>The <see cref="Defaults"/> among the attributes <see cref="Offered"/> for these classes.</summary>
    public static IReadOnlyList<string> DefaultColumns(IEnumerable<IReadOnlyList<string>> objectClasses, ISchemaCatalog schema)
    {
        var offered = new HashSet<string>(Offered(objectClasses, schema), StringComparer.OrdinalIgnoreCase);
        return [.. Defaults.Where(offered.Contains)];
    }

    /// <summary>The attributes the schema allows objects with these classes, matched case-insensitively.</summary>
    public static IReadOnlySet<string> AllowedBySchema(IReadOnlyList<string> objectClasses, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(objectClasses);
        ArgumentNullException.ThrowIfNull(schema);
        return new HashSet<string>(schema.GetAllowedAttributes(objectClasses), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Why the cell of an object cannot be edited, or <see cref="SheetReadOnlyReason.None"/>. An object whose classes the
    /// schema does not know (an empty <paramref name="allowed"/>) is not restricted: the domain controller decides.
    /// </summary>
    /// <param name="kind">The object's kind.</param>
    /// <param name="allowed">The attributes its classes allow (<see cref="AllowedBySchema"/>).</param>
    /// <param name="attribute">The column's attribute.</param>
    /// <param name="values">The values the object holds.</param>
    public static SheetReadOnlyReason ReadOnlyReason(
        ObjectKind kind, IReadOnlySet<string> allowed, string attribute, IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(values);
        if (allowed.Count > 0 && !allowed.Contains(attribute))
        {
            return SheetReadOnlyReason.NotAllowed;
        }

        if (values.Count > 1)
        {
            return SheetReadOnlyReason.MultipleValues;
        }

        return string.Equals(attribute, Attr.SamAccountName, StringComparison.OrdinalIgnoreCase) && IsComputerAccount(kind)
            ? SheetReadOnlyReason.ComputerLogon
            : SheetReadOnlyReason.None;
    }

    private static bool IsName(string? name) =>
        !string.IsNullOrEmpty(name) && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
