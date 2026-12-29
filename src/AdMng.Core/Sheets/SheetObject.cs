using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;

namespace AdMng.Core.Sheets;

/// <summary>
/// One object of the sheet as read (docs/dev/p3-sheet-editor.md 4): identity and the values of the asked attributes. It holds
/// directory data, so <see cref="ToString"/> counts only.
/// </summary>
public sealed class SheetObject
{
    private readonly Dictionary<string, IReadOnlyList<string>> _values;

    public SheetObject(
        Guid objectGuid,
        string distinguishedName,
        string name,
        IReadOnlyList<string> objectClasses,
        IReadOnlyDictionary<string, IReadOnlyList<string>> values)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(objectClasses);
        ArgumentNullException.ThrowIfNull(values);
        ObjectGuid = objectGuid;
        DistinguishedName = distinguishedName;
        Name = name;
        ObjectClasses = objectClasses;
        Kind = ObjectKinds.FromObjectClasses(objectClasses);
        _values = new Dictionary<string, IReadOnlyList<string>>(values, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The identity: a rename or move does not change it.</summary>
    public Guid ObjectGuid { get; }

    /// <summary>The DN when the object was read.</summary>
    public string DistinguishedName { get; }

    /// <summary>The object's name (the RDN value, as the lists show it).</summary>
    public string Name { get; }

    public IReadOnlyList<string> ObjectClasses { get; }

    public ObjectKind Kind { get; }

    /// <summary>True when the attribute was asked for (with or without a value).</summary>
    public bool WasRead(string attribute) => _values.ContainsKey(attribute);

    /// <summary>The values of an asked attribute; empty when it has none or was not asked for.</summary>
    public IReadOnlyList<string> GetValues(string attribute) => _values.TryGetValue(attribute, out var values) ? values : [];

    public override string ToString() => $"SheetObject({_values.Count} attributes)";

    /// <summary>The object with the values of <paramref name="attributes"/> (those without a value as an empty list).</summary>
    internal static SheetObject From(DirectoryObject obj, IReadOnlyList<string> attributes) => new(
        obj.ObjectGuid!.Value,
        obj.DistinguishedName,
        obj.Name,
        obj.GetStrings(Attr.ObjectClass),
        attributes.ToDictionary(a => a, obj.GetStrings, StringComparer.OrdinalIgnoreCase));
}
