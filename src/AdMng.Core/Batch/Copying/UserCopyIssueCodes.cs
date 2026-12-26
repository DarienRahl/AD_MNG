namespace AdMng.Core.Batch.Copying;

/// <summary>
/// The issue codes of <em>copy user</em> (docs/dev/p3-copy-user.md 6), translated through <c>Issue.&lt;code&gt;</c> like
/// <see cref="IssueCodes"/>. A code with <c>{0}</c> takes its first <see cref="ValidationIssue.Arguments"/>; a code raised
/// with an attribute and no argument takes the attribute's display name. The codes of the reader are findings of the
/// template; the codes of the planner are findings of the run or of the created account.
/// </summary>
public static class UserCopyIssueCodes
{
    /// <summary>The template does not exist (error).</summary>
    public const string TemplateNotFound = "TemplateNotFound";

    /// <summary>The template is not a user or <c>inetOrgPerson</c> (computer, contact, managed service or trust account; error).</summary>
    public const string TemplateKindNotSupported = "TemplateKindNotSupported";

    /// <summary>The schema is not loaded, so the copied attributes are unknown (error).</summary>
    public const string SchemaNotLoaded = "SchemaNotLoaded";

    /// <summary>The template is protected by AdminSDHolder (<c>adminCount = 1</c>): it is, or was, a privileged account (warning).</summary>
    public const string TemplateAdminCount = "TemplateAdminCount";

    /// <summary>The template's permissions cannot be read: <em>User cannot change password</em> is left off (warning).</summary>
    public const string PermissionsNotReadable = "PermissionsNotReadable";

    /// <summary>The template's account has expired: the expiry date is not copied (info).</summary>
    public const string TemplateExpired = "TemplateExpired";

    /// <summary>An account option of the template is never copied; {0} its Windows name, e.g. <c>PASSWD_NOTREQD</c> (info).</summary>
    public const string FlagNotCopied = "FlagNotCopied";

    /// <summary>Groups of the template that could not be read (another domain, no right); {0} how many (warning).</summary>
    public const string GroupNotRead = "GroupNotRead";

    /// <summary>The primary group of the template could not be read: Domain Users stays primary (warning).</summary>
    public const string PrimaryGroupNotRead = "PrimaryGroupNotRead";

    /// <summary>The new account joins a privileged group; {0} the group's name (warning, on the account).</summary>
    public const string PrivilegedGroupIncluded = "PrivilegedGroupIncluded";

    /// <summary>The chosen primary group cannot be set, because the account is not added to it; {0} the group's name (warning).</summary>
    public const string PrimaryGroupNotSet = "PrimaryGroupNotSet";

    /// <summary>The window's account may not remove the new account from Domain Users after the primary group changes (warning).</summary>
    public const string DomainUsersNotRemovable = "DomainUsersNotRemovable";

    /// <summary>A copied path still holds the template's logon name; the attribute is the path (warning, on the account).</summary>
    public const string TemplateNameInPath = "TemplateNameInPath";

    /// <summary>
    /// The naming profile's UPN suffix is not in the forest, so the domain's name is used; {0} the profile's suffix, {1} the
    /// one used (warning).
    /// </summary>
    public const string ProfileUpnSuffixMissing = "ProfileUpnSuffixMissing";

    /// <summary><em>Smart card is required</em>: the domain controller replaces the password of the account (info, on the account).</summary>
    public const string SmartCardReplacesPassword = "SmartCardReplacesPassword";
}
