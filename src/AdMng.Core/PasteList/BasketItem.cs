using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.PasteList;

/// <summary>
/// One object of the basket or one match of a list entry: what is shown and handed on, nothing else. It holds directory
/// values (memory only, rule 1), so <see cref="ToString"/> names the kind only.
/// </summary>
public sealed record BasketItem
{
    /// <summary><c>objectGUID</c>: the identity of the object, whatever happens to its DN.</summary>
    public required Guid Id { get; init; }

    public required string DistinguishedName { get; init; }

    public required ObjectKind Kind { get; init; }

    /// <summary>The <c>name</c> (what ADUC shows in the Name column).</summary>
    public required string Name { get; init; }

    public string? LogonName { get; init; }

    public string? Upn { get; init; }

    public string? Mail { get; init; }

    public string? Department { get; init; }

    public string? EmployeeId { get; init; }

    public bool IsDisabled { get; init; }

    /// <summary>Which of users, computers, groups and contacts the object is; <see cref="ExtractionObjectTypes.None"/> for another kind.</summary>
    public ExtractionObjectTypes ObjectType => TypeOf(Kind);

    /// <summary>
    /// The object type of a kind: managed service accounts are computer accounts, as in the object lists; other kinds (OUs,
    /// containers …) are <see cref="ExtractionObjectTypes.None"/>.
    /// </summary>
    public static ExtractionObjectTypes TypeOf(ObjectKind kind) => kind switch
    {
        ObjectKind.User or ObjectKind.InetOrgPerson => ExtractionObjectTypes.Users,
        ObjectKind.Computer or ObjectKind.ManagedServiceAccount or ObjectKind.GroupManagedServiceAccount => ExtractionObjectTypes.Computers,
        ObjectKind.Group => ExtractionObjectTypes.Groups,
        ObjectKind.Contact => ExtractionObjectTypes.Contacts,
        _ => ExtractionObjectTypes.None,
    };

    public override string ToString() => $"BasketItem({Kind})";

    /// <summary>Whether an attribute is in the schema and not confidential: only then it is searched or read.</summary>
    internal static bool IsReadable(ISchemaCatalog schema, string attribute) =>
        schema.FindAttribute(attribute) is not null && !SecretAttributes.IsSecret(attribute, schema);

    /// <summary>The attributes of an item (and <paramref name="extra"/>) that may be read.</summary>
    internal static string[] ReadAttributes(ISchemaCatalog schema, params string[] extra)
    {
        string[] optional =
        [
            Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.EmployeeId, Attr.Name, Attr.Department,
            Attr.UserAccountControl, .. extra,
        ];
        return [Attr.ObjectClass, Attr.ObjectGuid, .. optional.Where(a => IsReadable(schema, a))];
    }

    /// <summary>The item of a directory object; null without <c>objectGUID</c>.</summary>
    internal static BasketItem? From(DirectoryObject obj) => obj.ObjectGuid is not { } id
        ? null
        : new BasketItem
        {
            Id = id,
            DistinguishedName = obj.DistinguishedName,
            Kind = obj.Kind,
            Name = obj.Name,
            LogonName = obj.GetString(Attr.SamAccountName),
            Upn = obj.GetString(Attr.UserPrincipalName),
            Mail = obj.GetString(Attr.Mail),
            Department = obj.GetString(Attr.Department),
            EmployeeId = obj.GetString(Attr.EmployeeId),
            IsDisabled = obj.IsDisabled,
        };
}
