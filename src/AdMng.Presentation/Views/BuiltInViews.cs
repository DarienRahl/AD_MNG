using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Views;

/// <summary>Built-in quick filter views (Search-ADAccount equivalents and common security reports).</summary>
public enum BuiltInViewKind
{
    LockedUsers,
    DisabledUsers,
    DisabledComputers,
    InactiveUsers,
    InactiveComputers,
    PasswordNeverExpires,
    MustChangePassword,
    NeverLoggedOn,
    ExpiringAccounts,
    ExpiredAccounts,
    EmptyGroups,
    PrivilegedAccounts,
    UsersWithoutManager,
    PasswordNotRequired,
    PreAuthNotRequired,
    UnconstrainedDelegation,
}

/// <summary>Definition of one built-in view. Filters with dates are computed at query time.</summary>
public sealed record BuiltInViewDefinition(
    BuiltInViewKind Kind,
    ObjectIcon Icon,
    IReadOnlyList<string> Columns,
    ListPostFilter PostFilter = ListPostFilter.None)
{
    public const string IdPrefix = "builtin:";

    public string Id => IdPrefix + Kind;

    /// <summary>Views whose title contains the number of inactive days.</summary>
    public bool UsesInactiveDays => Kind is BuiltInViewKind.InactiveUsers or BuiltInViewKind.InactiveComputers;

    /// <summary>Views whose title contains the number of days ahead of "expiring" (N5).</summary>
    public bool UsesExpiringDays => Kind is BuiltInViewKind.ExpiringAccounts;

    public string Title(ILocalizer localizer, QuickFilterDays days)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var key = DisplayNames.BuiltInViewKey(Kind);
        var arguments = TitleArguments(days);
        return arguments.Count == 0 ? localizer[key] : localizer.Format(key, [.. arguments]);
    }

    /// <summary>The number in the title, if it has one (kept with the location, so a language switch keeps it).</summary>
    private IReadOnlyList<object> TitleArguments(QuickFilterDays days) =>
        UsesInactiveDays ? [days.Inactive] : UsesExpiringDays ? [days.Expiring] : [];

    public string BuildFilter(DateTimeOffset now, QuickFilterDays days)
    {
        var users = QuickFilters.Users;
        var computers = QuickFilters.Computers;
        return Kind switch
        {
            BuiltInViewKind.LockedUsers => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.Locked, now, days)),
            BuiltInViewKind.DisabledUsers => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.Disabled, now, days)),
            BuiltInViewKind.DisabledComputers => LdapFilter.And(computers, QuickFilters.Build(QuickFilterKind.Disabled, now, days)),
            BuiltInViewKind.InactiveUsers => LdapFilter.And(users, QuickFilters.Inactive(now, days.Inactive)),
            BuiltInViewKind.InactiveComputers => LdapFilter.And(computers, QuickFilters.Inactive(now, days.Inactive)),
            BuiltInViewKind.PasswordNeverExpires => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.PasswordNeverExpires, now, days)),
            BuiltInViewKind.MustChangePassword => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.MustChangePassword, now, days)),
            BuiltInViewKind.NeverLoggedOn => LdapFilter.And(
                users,
                LdapFilter.Or(LdapFilter.NotPresent(Attr.LastLogonTimestamp), LdapFilter.Equal(Attr.LastLogonTimestamp, 0))),
            BuiltInViewKind.ExpiringAccounts => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.Expiring, now, days)),
            BuiltInViewKind.ExpiredAccounts => LdapFilter.And(users, QuickFilters.Build(QuickFilterKind.Expired, now, days)),
            BuiltInViewKind.EmptyGroups => QuickFilters.Build(QuickFilterKind.EmptyGroups, now, days),
            BuiltInViewKind.PrivilegedAccounts => LdapFilter.And(
                LdapFilter.Equal(Attr.AdminCount, 1),
                LdapFilter.Or(users, computers, QuickFilters.Groups)),
            BuiltInViewKind.UsersWithoutManager => LdapFilter.And(users, LdapFilter.NotPresent(Attr.Manager)),
            BuiltInViewKind.PasswordNotRequired => LdapFilter.And(
                users,
                LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.PasswordNotRequired)),
            BuiltInViewKind.PreAuthNotRequired => LdapFilter.And(
                users,
                LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.DontRequirePreauth)),
            BuiltInViewKind.UnconstrainedDelegation => LdapFilter.And(
                QuickFilters.Accounts,
                LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.TrustedForDelegation),
                LdapFilter.Not(LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.ServerTrustAccount))),
            _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
        };
    }

    /// <summary>
    /// The view as a static base filter plus the quick filter chip that carries its date threshold, post-filter or
    /// session facts (chips are evaluated at query time) - what "Save as view" stores, so a saved copy stays current
    /// instead of freezing today's dates (and keeps "locked out" exact and "empty groups" free of primary groups).
    /// Views without any of these: their filter, no chip.
    /// </summary>
    public (string Filter, QuickFilterKind? Chip) ToSavedDefinition(DateTimeOffset now, QuickFilterDays days) => Kind switch
    {
        BuiltInViewKind.LockedUsers => (QuickFilters.Users, QuickFilterKind.Locked),
        BuiltInViewKind.InactiveUsers => (QuickFilters.Users, QuickFilterKind.Inactive),
        BuiltInViewKind.InactiveComputers => (QuickFilters.Computers, QuickFilterKind.Inactive),
        BuiltInViewKind.ExpiringAccounts => (QuickFilters.Users, QuickFilterKind.Expiring),
        BuiltInViewKind.ExpiredAccounts => (QuickFilters.Users, QuickFilterKind.Expired),
        BuiltInViewKind.EmptyGroups => (QuickFilters.Groups, QuickFilterKind.EmptyGroups),
        _ => (BuildFilter(now, days), null),
    };

    /// <summary>
    /// The list location (subtree of the domain) with the filter computed for <paramref name="now"/>. "Empty groups"
    /// is the groups filter with its chip active instead: the chip is built when the list loads, with the domain SID
    /// that excludes the default primary groups (<see cref="QuickFilters.EmptyGroups"/>).
    /// </summary>
    public ListLocation ToLocation(ILocalizer localizer, string defaultNamingContext, DateTimeOffset now, QuickFilterDays days) => new()
    {
        Kind = ListLocationKind.View,
        BaseDn = defaultNamingContext,
        Scope = SearchScope.Subtree,
        Filter = Kind == BuiltInViewKind.EmptyGroups ? QuickFilters.Groups : BuildFilter(now, days),
        QuickFilters = Kind == BuiltInViewKind.EmptyGroups ? [QuickFilterKind.EmptyGroups] : [],
        Title = Title(localizer, days),
        TitleKey = DisplayNames.BuiltInViewKey(Kind),
        TitleArguments = TitleArguments(days),
        Icon = ObjectIcon.QuickFilter,
        ViewId = Id,
        ColumnLayoutKey = Id,
        DefaultColumns = Columns,
        PostFilter = PostFilter,
    };
}

/// <summary>Catalog of <see cref="BuiltInViewDefinition"/>s in display order.</summary>
public static class BuiltInViews
{
    public static IReadOnlyList<BuiltInViewDefinition> All { get; } =
    [
        new(BuiltInViewKind.LockedUsers, ObjectIcon.UserLocked, ColumnSets.Lockout, ListPostFilter.LockedOnly),
        new(BuiltInViewKind.DisabledUsers, ObjectIcon.UserDisabled, ColumnSets.Users),
        new(BuiltInViewKind.DisabledComputers, ObjectIcon.ComputerDisabled, ColumnSets.Computers),
        new(BuiltInViewKind.InactiveUsers, ObjectIcon.User, ColumnSets.Activity),
        new(BuiltInViewKind.InactiveComputers, ObjectIcon.Computer, ColumnSets.Activity),
        new(BuiltInViewKind.PasswordNeverExpires, ObjectIcon.User, ColumnSets.Users),
        new(BuiltInViewKind.MustChangePassword, ObjectIcon.User, ColumnSets.Users),
        new(BuiltInViewKind.NeverLoggedOn, ObjectIcon.User, ColumnSets.Activity),
        new(BuiltInViewKind.ExpiringAccounts, ObjectIcon.User, ColumnSets.Expiry),
        new(BuiltInViewKind.ExpiredAccounts, ObjectIcon.User, ColumnSets.Expiry),
        new(BuiltInViewKind.EmptyGroups, ObjectIcon.Group, ColumnSets.Groups),
        new(BuiltInViewKind.PrivilegedAccounts, ObjectIcon.User, ColumnSets.Search),
        new(BuiltInViewKind.UsersWithoutManager, ObjectIcon.User, ColumnSets.Users),
        new(BuiltInViewKind.PasswordNotRequired, ObjectIcon.User, ColumnSets.Users),
        new(BuiltInViewKind.PreAuthNotRequired, ObjectIcon.User, ColumnSets.Users),
        new(BuiltInViewKind.UnconstrainedDelegation, ObjectIcon.Computer, ColumnSets.Search),
    ];

    public static BuiltInViewDefinition? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
}
