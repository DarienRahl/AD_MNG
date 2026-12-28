namespace AdMng.Core.PasteList;

/// <summary>What the operator says a pasted list holds (docs/dev/p3-paste-list.md 4).</summary>
public enum ListContent
{
    /// <summary>Decided per entry by its shape (<see cref="ListShape"/>).</summary>
    Automatic,

    /// <summary><c>sAMAccountName</c>; a <c>DOMAIN\</c> prefix is allowed.</summary>
    LogonName,

    /// <summary><c>userPrincipalName</c>.</summary>
    Upn,

    /// <summary><c>mail</c> and the SMTP values of <c>proxyAddresses</c>.</summary>
    Mail,

    /// <summary><c>employeeID</c>.</summary>
    EmployeeId,

    /// <summary><c>displayName</c> and <c>name</c>.</summary>
    Name,

    /// <summary><c>distinguishedName</c>.</summary>
    DistinguishedName,
}
