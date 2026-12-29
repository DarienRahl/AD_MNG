namespace AdMng.Core.Security;

/// <summary>
/// schemaIDGUID values of the classes and attributes the delegation tasks name (docs/dev/p6-delegation.md 3). The base
/// schema fixes them, so they are the same in every forest.
/// </summary>
public static class SchemaIds
{
    /// <summary>The class <c>user</c>.</summary>
    public static readonly Guid User = new("bf967aba-0de6-11d0-a285-00aa003049e2");

    /// <summary>The class <c>group</c>.</summary>
    public static readonly Guid Group = new("bf967a9c-0de6-11d0-a285-00aa003049e2");

    /// <summary>The class <c>computer</c>.</summary>
    public static readonly Guid Computer = new("bf967a86-0de6-11d0-a285-00aa003049e2");

    /// <summary>The attribute <c>member</c>.</summary>
    public static readonly Guid Member = PermissionOptionRules.MemberAttribute;

    /// <summary>The attribute <c>pwdLastSet</c>.</summary>
    public static readonly Guid PwdLastSet = new("bf967a0a-0de6-11d0-a285-00aa003049e2");

    /// <summary>The attribute <c>gPLink</c>.</summary>
    public static readonly Guid GpLink = new("f30e3bbe-9ff0-11d1-b603-0000f80367c1");

    /// <summary>The attribute <c>gPOptions</c>.</summary>
    public static readonly Guid GpOptions = new("f30e3bbf-9ff0-11d1-b603-0000f80367c1");
}
