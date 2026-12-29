namespace AdMng.Core.Extraction;

/// <summary>The object types a value extraction reads (one or several).</summary>
[Flags]
public enum ExtractionObjectTypes
{
    None = 0,

    /// <summary>User accounts (inetOrgPerson included).</summary>
    Users = 1,

    /// <summary>Computer accounts (managed service accounts are computer accounts too, as in the object lists).</summary>
    Computers = 2,

    Groups = 4,

    /// <summary>Contacts: they have no account and no sAMAccountName.</summary>
    Contacts = 8,
}
