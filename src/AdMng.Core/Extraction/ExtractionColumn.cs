using System.Text.Json.Serialization;
using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Extraction;

/// <summary>What one column of an extraction holds.</summary>
public enum ExtractionColumnKind
{
    /// <summary>The values of a schema attribute that <see cref="ExtractionAttributes.IsAvailable"/> allows.</summary>
    Attribute,

    /// <summary><c>DOMAIN\logon</c>: the NetBIOS name of the domain and sAMAccountName.</summary>
    DomainLogon,

    /// <summary>The distinguished name.</summary>
    DistinguishedName,

    /// <summary>The canonical path (<c>contoso.test/Firma/IT/Jan Kowalski</c>).</summary>
    CanonicalPath,
}

/// <summary>How a column with several values is written.</summary>
public enum MultivalueMode
{
    /// <summary>One row per value (at most one column of a table, so that no cartesian product arises).</summary>
    EachValue,

    /// <summary>All values in one cell, joined with "; ".</summary>
    Joined,
}

/// <summary>One column of an extraction. It holds an attribute name, never a value.</summary>
/// <param name="Kind">What the column holds.</param>
/// <param name="Attribute">LDAP display name, for <see cref="ExtractionColumnKind.Attribute"/> only.</param>
/// <param name="Multivalue">How several values are written; applied by the table builder, so changing it needs no new read.</param>
public sealed record ExtractionColumn(ExtractionColumnKind Kind, string? Attribute = null, MultivalueMode Multivalue = MultivalueMode.Joined)
{
    /// <summary>A column of an attribute.</summary>
    public static ExtractionColumn Of(string attribute, MultivalueMode multivalue = MultivalueMode.Joined)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attribute);
        return new ExtractionColumn(ExtractionColumnKind.Attribute, attribute, multivalue);
    }

    /// <summary>
    /// The header of the column in a CSV file: the LDAP name (<c>domainLogon</c> for <c>DOMAIN\logon</c>,
    /// <c>canonicalName</c> for the canonical path), so the program's CSV import maps it.
    /// </summary>
    [JsonIgnore]
    public string LdapName => Kind switch
    {
        ExtractionColumnKind.DomainLogon => "domainLogon",
        ExtractionColumnKind.DistinguishedName => Attr.DistinguishedName,
        ExtractionColumnKind.CanonicalPath => Attr.CanonicalName,
        _ => Attribute ?? string.Empty,
    };
}

/// <summary>The key column a table or CSV output may start with, to tell the rows apart.</summary>
public enum ExtractionKeyColumn
{
    None,

    DistinguishedName,

    /// <summary>sAMAccountName (empty for contacts).</summary>
    SamAccountName,
}
