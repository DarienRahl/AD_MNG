using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Reports;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.Reports;

/// <summary>Where an account of the list stands against the last read.</summary>
public enum MembershipAccountState
{
    /// <summary>Added after the last read, or nothing was read yet.</summary>
    Pending,

    /// <summary>A user of the report.</summary>
    Read,

    /// <summary>No user of the domain: another kind of object, not found, or gone. It is not part of the report.</summary>
    LeftOut,
}

/// <summary>One account of the list of the report. It holds directory values: <see cref="ToString"/> counts only.</summary>
public sealed partial class MembershipAccountViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public MembershipAccountViewModel(string distinguishedName, string? name, string? logonName, bool isDisabled, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        DistinguishedName = distinguishedName;
        Key = Dn.KeyOf(distinguishedName);
        Name = name ?? (Dn.TryParse(distinguishedName, out var parsed) && !parsed.IsRoot ? parsed.Name : distinguishedName);
        LogonName = logonName;
        IsDisabled = isDisabled;
        Path = AddressResolver.ToDisplayPath(distinguishedName);
    }

    public string DistinguishedName { get; }

    /// <summary>The canonical path.</summary>
    public string Path { get; }

    /// <summary>The DN as a key: one account once.</summary>
    internal string Key { get; }

    /// <summary>The name; the RDN of the DN until the account was read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    public partial string Name { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    public partial string? LogonName { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    [NotifyPropertyChangedFor(nameof(Icon))]
    public partial bool IsDisabled { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial MembershipAccountState State { get; private set; }

    /// <summary>The logon name, else the name: the header of the account's column.</summary>
    public string DisplayName => string.IsNullOrEmpty(LogonName) ? Name : LogonName;

    /// <summary>The picture of a user, of a disabled one once the read said so.</summary>
    public ObjectIcon Icon => ObjectIcons.For(ObjectKind.User, IsDisabled, locked: false);

    /// <summary>"Read", "Left out: not a user of this domain" or "Not read yet" (and "Disabled" for a disabled user).</summary>
    public string StateText => State switch
    {
        MembershipAccountState.Read => IsDisabled ? _localizer[L.Reports.Membership.StateDisabled] : _localizer[L.Reports.Membership.StateRead],
        MembershipAccountState.LeftOut => _localizer[L.Reports.Membership.StateLeftOut],
        _ => _localizer[L.Reports.Membership.StatePending],
    };

    public override string ToString() => $"MembershipAccount({State})";

    internal void MarkRead(ReportAccount account)
    {
        Name = account.Name;
        LogonName = account.SamAccountName;
        IsDisabled = account.IsDisabled;
        State = MembershipAccountState.Read;
    }

    internal void MarkLeftOut() => State = MembershipAccountState.LeftOut;

    internal void MarkPending() => State = MembershipAccountState.Pending;

    internal void RefreshTexts() => OnPropertyChanged(nameof(StateText));
}

/// <summary>
/// An entry of a pasted list that was not added: ambiguous, not found, not valid, of another domain or not checked. It holds
/// the text the operator pasted: <see cref="ToString"/> names the status only.
/// </summary>
public sealed class MembershipUnresolvedViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public MembershipUnresolvedViewModel(string entry, ListLookupStatus? status, int matches, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        Entry = entry;
        Status = status;
        Matches = matches;
        _localizer = localizer;
    }

    /// <summary>The entry as pasted.</summary>
    public string Entry { get; }

    /// <summary>What became of it; null when it was not checked (the attribute is confidential).</summary>
    public ListLookupStatus? Status { get; }

    /// <summary>The number of users that matched an ambiguous entry.</summary>
    public int Matches { get; }

    /// <summary>Why it was not added.</summary>
    public string ReasonText => Status switch
    {
        ListLookupStatus.Ambiguous => _localizer.Format(L.Reports.Membership.EntryAmbiguous, Matches),
        ListLookupStatus.NotFound => _localizer[L.Reports.Membership.EntryNotFound],
        ListLookupStatus.NotValid => _localizer[L.Reports.Membership.EntryNotValid],
        ListLookupStatus.OtherDomain => _localizer[L.Reports.Membership.EntryOtherDomain],
        _ => _localizer[L.Reports.Membership.EntryNotChecked],
    };

    public override string ToString() => $"MembershipUnresolved({Status})";

    internal void RefreshTexts() => OnPropertyChanged(nameof(ReasonText));
}

/// <summary>
/// One group of the matrix: a cell per account of the report, empty when the account is not a member. It holds directory
/// values: <see cref="ToString"/> counts only. Rebuilt when the filters or the language change.
/// </summary>
public sealed class MembershipMatrixRowViewModel
{
    internal MembershipMatrixRowViewModel(
        ReportGroup group, IReadOnlyList<MembershipHow?> values, IReadOnlyList<string> cells, ILocalizer localizer)
    {
        Group = group;
        Values = values;
        Cells = cells;
        TypeText = localizer.GroupTypeName(group.GroupType);
    }

    public ReportGroup Group { get; }

    public string Name => Group.Name;

    public ObjectIcon Icon => MembershipText.Icon(Group);

    public string TypeText { get; }

    public string DistinguishedName => Group.DistinguishedName;

    /// <summary>How each account is a member, in the order of the columns; null where it is not.</summary>
    public IReadOnlyList<MembershipHow?> Values { get; }

    /// <summary>"direct", "primary group", "nested" or empty, in the order of the columns.</summary>
    public IReadOnlyList<string> Cells { get; }

    public override string ToString() => $"MembershipMatrixRow({Values.Count(v => v is not null)} of {Values.Count} accounts)";
}

/// <summary>
/// One membership of the list: an account, a group, how and by which path. It holds directory values: <see cref="ToString"/>
/// names the kind only. Rebuilt when the filters or the language change.
/// </summary>
public sealed class MembershipListRowViewModel
{
    internal MembershipListRowViewModel(ReportAccount account, ReportMembership membership, ILocalizer localizer)
    {
        Account = string.IsNullOrEmpty(account.SamAccountName) ? account.Name : account.SamAccountName;
        AccountDn = account.DistinguishedName;
        Group = membership.Group;
        How = membership.How;
        TypeText = localizer.GroupTypeName(membership.Group.GroupType);
        HowText = MembershipText.How(localizer, membership.How);
        PathText = MembershipText.Path(localizer, membership.Path);
    }

    /// <summary>The logon name of the account, else its name.</summary>
    public string Account { get; }

    public string AccountDn { get; }

    public ReportGroup Group { get; }

    public string GroupName => Group.Name;

    public ObjectIcon Icon => MembershipText.Icon(Group);

    public string GroupDn => Group.DistinguishedName;

    public string TypeText { get; }

    public MembershipHow How { get; }

    public string HowText { get; }

    /// <summary>"Jan Kowalski → GG_IT → DL_Wszyscy" (the primary group is named as such).</summary>
    public string PathText { get; }

    /// <summary>What a screen reader says for the row: the account and the group (one group has a row per account).</summary>
    public string AccessibleName => $"{Account}, {GroupName}";

    public override string ToString() => $"MembershipListRow({How})";
}

/// <summary>The words of the membership report.</summary>
internal static class MembershipText
{
    public static ObjectIcon Icon(ReportGroup group) =>
        ObjectIcons.For(ObjectKind.Group, disabled: false, locked: false, securityGroup: group.IsSecurity);

    public static string How(ILocalizer localizer, MembershipHow how) => how switch
    {
        MembershipHow.Direct => localizer[L.Reports.Membership.Direct],
        MembershipHow.Primary => localizer[L.Reports.Membership.Primary],
        _ => localizer[L.Reports.Membership.Nested],
    };

    public static string Path(ILocalizer localizer, IReadOnlyList<PrivilegePathStep> path) => string.Join(
        " → ",
        path.Select(s => s.Kind == PrivilegePathStepKind.PrimaryGroup ? $"{s.Name} {localizer[L.PrivilegedAccess.PrimaryGroup]}" : s.Name));
}
