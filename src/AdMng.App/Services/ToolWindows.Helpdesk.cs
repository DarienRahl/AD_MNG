using System.Windows;

namespace AdMng.App.Services;

/// <summary>The helpdesk windows of a connection window (docs/dev/p5-helpdesk.md): one of each per connection window.</summary>
public sealed partial class ToolWindows
{
    /// <summary>Singleton key of the BitLocker recovery key search (one per connection window).</summary>
    public const string BitLockerSearchKey = "tools:bitlocker-search";

    /// <summary>Singleton key of the password policies window (one per connection window).</summary>
    public const string PasswordPoliciesKey = "tools:password-policies";

    /// <summary>The search for a BitLocker recovery key by its ID (modeless; an open one is activated).</summary>
    public Window ShowBitLockerSearch() => ShowSingleton(BitLockerSearchKey, () => Factory.CreateBitLockerSearch());

    /// <summary>The password policies of the domain (modeless; an open one is activated).</summary>
    public Window ShowPasswordPolicies() => ShowSingleton(PasswordPoliciesKey, () => Factory.CreatePasswordPolicies());
}
