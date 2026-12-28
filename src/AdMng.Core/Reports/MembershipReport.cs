using AdMng.Core.ActiveDirectory;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Reports;

/// <summary>How an account is a member of a group.</summary>
public enum MembershipHow
{
    /// <summary>The account is listed in the group's <c>member</c> (<c>memberOf</c>).</summary>
    Direct,

    /// <summary>The group is the account's primary group (<c>primaryGroupID</c>).</summary>
    Primary,

    /// <summary>Only through other groups.</summary>
    Nested,
}

/// <summary>A group some account of the report is a member of. It holds directory values: <see cref="ToString"/> shows none.</summary>
public sealed class ReportGroup
{
    public ReportGroup(string distinguishedName, string name, string? samAccountName, string? sid, int groupType)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(name);
        DistinguishedName = distinguishedName;
        Name = name;
        SamAccountName = samAccountName;
        Sid = sid;
        GroupType = groupType;
    }

    public string DistinguishedName { get; }

    public string Name { get; }

    public string? SamAccountName { get; }

    public string? Sid { get; }

    /// <summary>The raw <c>groupType</c> (see <see cref="GroupTypes"/>); 0 when the attribute could not be read.</summary>
    public int GroupType { get; }

    /// <summary>A security group (false: a distribution group).</summary>
    public bool IsSecurity => GroupTypes.IsSecurity(GroupType);

    public override string ToString() => $"ReportGroup({(IsSecurity ? "security" : "distribution")})";
}

/// <summary>One group of one account and the shortest path to it (account → … → group).</summary>
public sealed class ReportMembership
{
    public ReportMembership(ReportGroup group, MembershipHow how, IReadOnlyList<PrivilegePathStep> path)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(path);
        Group = group;
        How = how;
        Path = path;
    }

    public ReportGroup Group { get; }

    public MembershipHow How { get; }

    /// <summary>The steps from the account (first) to the group (last).</summary>
    public IReadOnlyList<PrivilegePathStep> Path { get; }

    public override string ToString() => $"ReportMembership({How}, {Path.Count} steps)";
}

/// <summary>One user of the report with every group it is a member of. <see cref="ToString"/> counts only.</summary>
public sealed class ReportAccount
{
    private readonly Dictionary<ReportGroup, ReportMembership> _byGroup;

    public ReportAccount(
        string distinguishedName, string name, string? samAccountName, bool isDisabled, IReadOnlyList<ReportMembership> memberships)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(memberships);
        DistinguishedName = distinguishedName;
        Name = name;
        SamAccountName = samAccountName;
        IsDisabled = isDisabled;
        Memberships = memberships;
        _byGroup = memberships.ToDictionary(m => m.Group);
    }

    public string DistinguishedName { get; }

    public string Name { get; }

    public string? SamAccountName { get; }

    public bool IsDisabled { get; }

    /// <summary>The groups of the account, by group name.</summary>
    public IReadOnlyList<ReportMembership> Memberships { get; }

    /// <summary>The membership in a group of <see cref="MembershipReport.Groups"/>; null when the account is not a member.</summary>
    public ReportMembership? MembershipOf(ReportGroup group) => _byGroup.GetValueOrDefault(group);

    public override string ToString() => $"ReportAccount({Memberships.Count} groups)";
}

/// <summary>
/// The effective membership of several users (memory only, CLAUDE.md rule 1): the accounts in the order asked for, the
/// groups any of them is a member of (by name, one instance per group) and what could not be read.
/// </summary>
public sealed class MembershipReport
{
    public MembershipReport(IReadOnlyList<ReportAccount> accounts, IReadOnlyList<ReportGroup> groups, int leftOut, int notRead)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(groups);
        Accounts = accounts;
        Groups = groups;
        LeftOut = leftOut;
        NotRead = notRead;
    }

    public IReadOnlyList<ReportAccount> Accounts { get; }

    public IReadOnlyList<ReportGroup> Groups { get; }

    /// <summary>Names asked for that are no user of the domain: another kind of object, not found, or not a DN.</summary>
    public int LeftOut { get; }

    /// <summary>Groups an account or group points at that the DC did not return (another domain, no right).</summary>
    public int NotRead { get; }

    public override string ToString() =>
        $"MembershipReport({Accounts.Count} accounts, {Groups.Count} groups, {LeftOut} left out, {NotRead} not read)";
}
