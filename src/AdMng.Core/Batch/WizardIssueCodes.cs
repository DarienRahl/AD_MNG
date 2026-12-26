namespace AdMng.Core.Batch;

/// <summary>
/// The issue codes of the guided operations (docs/dev/p3-wizards.md), translated through <c>Issue.&lt;code&gt;</c> like
/// <see cref="IssueCodes"/>. A code with <c>{0}</c> takes its first <see cref="ValidationIssue.Arguments"/>; a code raised
/// with an attribute and no argument takes the attribute's display name. They are not part of <see cref="IssueCodes"/>.
/// </summary>
public static class WizardIssueCodes
{
    /// <summary>UPN suffix change: the account has no UPN (or one without a suffix); nothing is changed (warning).</summary>
    public const string UpnNone = "UpnNone";

    /// <summary>UPN suffix change: the current suffix is not one of the suffixes to change from (info).</summary>
    public const string UpnOtherSuffix = "UpnOtherSuffix";

    /// <summary>UPN suffix change: the account is <c>krbtgt</c> or its UPN is a service principal; nothing is changed (warning).</summary>
    public const string UpnServiceAccount = "UpnServiceAccount";

    /// <summary>A changed UPN on an account that requires a smart card: the certificate may name the old one (warning).</summary>
    public const string UpnSmartCard = "UpnSmartCard";

    /// <summary>A changed UPN on an account with service principal names: keytabs may use the old one (warning).</summary>
    public const string UpnServicePrincipalNames = "UpnServicePrincipalNames";

    /// <summary>A forest of several domains without a global catalog: the new UPNs were checked in this domain only (info).</summary>
    public const string UpnCheckedInDomainOnly = "UpnCheckedInDomainOnly";

    /// <summary>
    /// Surname change: the pre-Windows 2000 name changes - the person signs in with the new one, and what uses the old name
    /// (folders, scripts, applications, cached sign-in) is affected (warning).
    /// </summary>
    public const string NameChangeSamAccountName = "NameChangeSamAccountName";

    /// <summary>Surname change: a home folder, profile or script path still holds the old logon name; it is not renamed (info).</summary>
    public const string NameChangePathKeepsOldName = "NameChangePathKeepsOldName";

    /// <summary>Every code (for the completeness test of the localized texts).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        UpnNone, UpnOtherSuffix, UpnServiceAccount, UpnSmartCard, UpnServicePrincipalNames, UpnCheckedInDomainOnly,
        NameChangeSamAccountName, NameChangePathKeepsOldName,
    ];
}
