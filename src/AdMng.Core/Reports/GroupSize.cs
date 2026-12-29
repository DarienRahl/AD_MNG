using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Reports;

/// <summary>
/// One group of the <em>large groups</em> report with its number of direct members (what ADUC shows on <em>Members</em>).
/// It holds directory values, so <see cref="ToString"/> gives the counts only.
/// </summary>
public sealed record GroupSize
{
    public required string DistinguishedName { get; init; }

    public required string Name { get; init; }

    public string? SamAccountName { get; init; }

    /// <summary>The raw <c>groupType</c> (see <see cref="GroupTypes"/>); 0 when the attribute could not be read.</summary>
    public int GroupType { get; init; }

    /// <summary>RID of a group of this domain, null for one that is nobody's primary group (CN=Builtin).</summary>
    public uint? Rid { get; init; }

    /// <summary>The number of values of <c>member</c>.</summary>
    public int MemberValues { get; init; }

    /// <summary>The accounts whose primary group this is (they are not among the <c>member</c> values).</summary>
    public int PrimaryMembers { get; init; }

    /// <summary>Direct members: <see cref="MemberValues"/> and <see cref="PrimaryMembers"/>.</summary>
    public int Total => MemberValues + PrimaryMembers;

    /// <summary>A security group (false: a distribution group).</summary>
    public bool IsSecurity => GroupTypes.IsSecurity(GroupType);

    public override string ToString() => $"GroupSize({MemberValues} member values, {PrimaryMembers} primary members)";
}
