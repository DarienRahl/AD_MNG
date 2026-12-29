using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.DnsZones.Review;

/// <summary>
/// The members of <c>DnsAdmins</c> or <c>DnsUpdateProxy</c>: the groups nested in it (from the graph), then one search of
/// <c>memberOf</c> and <c>primaryGroupID</c>, chunked, and the <c>member</c> values of those groups for members of other
/// domains of the forest. A broad group nested in it is listed instead of its members (Domain Users has all of them). The
/// first members are kept, broad and least privileged first; the rest are counted.
/// </summary>
internal static class DnsGroupMemberReader
{
    private const int Chunk = 50;

    private static readonly string[] Attributes =
    [
        Attr.Name, Attr.SamAccountName, Attr.ObjectClass, Attr.ObjectSid, Attr.MemberOf, Attr.PrimaryGroupId, Attr.UserAccountControl,
    ];

    public static async Task<DnsGroupFacts> ReadAsync(
        IDirectorySession session,
        DnsTrusteeClassifier classifier,
        DnsReviewGroup which,
        GroupNode group,
        int pageSize,
        int limit,
        CancellationToken cancellationToken)
    {
        var members = new Collector(limit);
        var queried = new List<GroupNode> { group };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { group.Dn };
        var children = Children(classifier.Graph);
        for (var i = 0; i < queried.Count; i++)
        {
            foreach (var child in children.GetValueOrDefault(queried[i]) ?? [])
            {
                if (!seen.Add(child.Dn))
                {
                    continue;
                }

                if (child.IsImplicit || (child.Sid is { } sid && classifier.IsBroadItself(sid)))
                {
                    members.Add(Broad(classifier, group, child));
                }
                else
                {
                    queried.Add(child);
                }
            }
        }

        var parts = new List<string>(queried.Count * 2);
        foreach (var node in queried)
        {
            parts.Add(LdapFilter.Equal(Attr.MemberOf, node.Dn));
            if (classifier.OwnRid(node.Sid) is { } rid)
            {
                // The primary group is not in memberOf.
                parts.Add(LdapFilter.Equal(Attr.PrimaryGroupId, rid.ToString(CultureInfo.InvariantCulture)));
            }
        }

        foreach (var chunk in parts.Chunk(Chunk))
        {
            var search = new DirectorySearch
            {
                BaseDn = session.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.Or(chunk),
                Attributes = Attributes,
                PageSize = pageSize,
            };
            await foreach (var found in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (found.Kind == ObjectKind.Group || found.ObjectSid is null || !seen.Add(found.DistinguishedName))
                {
                    continue;
                }

                var account = await PrivilegedAccessScanner.CompleteMemberOfAsync(session, found, cancellationToken).ConfigureAwait(false);
                members.Add(Member(classifier, group, account));
            }
        }

        // A domain local or universal group may hold accounts and groups of other domains of the forest. No foreign
        // security principal is made for them and they are not in this domain's partition, so the search above never
        // returns them: only the group's member values name them (ranged; all of them).
        var domain = DistinguishedName.Parse(session.Info.DefaultNamingContext);
        foreach (var node in queried)
        {
            await foreach (var dn in session.GetAllValuesAsync(node.Dn, Attr.Member, cancellationToken).ConfigureAwait(false))
            {
                if (DistinguishedName.TryParse(dn, out var parsed) && !parsed.DomainComponent.Equals(domain) && seen.Add(dn))
                {
                    members.Add(OtherDomain(classifier, group, node, dn, parsed.Name));
                }
            }
        }

        return new DnsGroupFacts(which, group.Dn, group.SamAccountName ?? group.Name, members.Count, members.Kept())
        {
            HasBroadMember = members.HasBroad,
            HasDomainController = members.HasDomainController,
            AllMembersTier0 = members.Count > 0 && members.AllTier0,
            OtherDomainMembers = members.OtherDomain,
        };
    }

    private static Dictionary<GroupNode, List<GroupNode>> Children(GroupGraph graph)
    {
        var children = new Dictionary<GroupNode, List<GroupNode>>();
        foreach (var node in graph.Nodes)
        {
            foreach (var parent in node.Parents)
            {
                if (!children.TryGetValue(parent, out var list))
                {
                    children[parent] = list = [];
                }

                list.Add(node);
            }
        }

        return children;
    }

    private static DnsGroupMember Broad(DnsTrusteeClassifier classifier, GroupNode group, GroupNode child)
    {
        var self = new PrivilegePathStep(child.Dn, child.Name, PrivilegePathStepKind.Account);
        var path = classifier.Graph.Reach(self, child.Object.GetStrings(Attr.MemberOf), null, includeImplicit: false).PathTo(group);
        return new DnsGroupMember(child.Dn, child.Name, child.Object.Kind)
        {
            IsBroad = true,
            Path = path,
        };
    }

    /// <summary>A member known by its DN only (its name is the DN's first part), reached through <paramref name="through"/>.</summary>
    private static DnsGroupMember OtherDomain(DnsTrusteeClassifier classifier, GroupNode group, GroupNode through, string dn, string name)
    {
        var self = new PrivilegePathStep(dn, name, PrivilegePathStepKind.Account);
        var path = classifier.Graph.Reach(self, [through.Dn], null, includeImplicit: false).PathTo(group);
        return new DnsGroupMember(dn, name, ObjectKind.Unknown)
        {
            IsOtherDomain = true,
            Path = path,
        };
    }

    private static DnsGroupMember Member(DnsTrusteeClassifier classifier, GroupNode group, DirectoryObject account)
    {
        var sid = account.ObjectSid!;
        var uac = (UserAccountControl)(account.GetInt32(Attr.UserAccountControl) ?? 0);
        var isDc = (uac & (UserAccountControl.ServerTrustAccount | UserAccountControl.PartialSecretsAccount)) != 0;
        var self = new PrivilegePathStep(account.DistinguishedName, account.Name, PrivilegePathStepKind.Account);
        var primary = PrimaryGroupSid(classifier, account);
        var paths = classifier.Graph.Reach(self, account.GetStrings(Attr.MemberOf), primary, includeImplicit: false);
        var tier0 = isDc
            || classifier.IsTier0Elsewhere(sid)
            || (primary is not null && classifier.IsTier0Elsewhere(primary))
            || paths.Groups.Any(g => g.Sid is { } groupSid && classifier.IsTier0Elsewhere(groupSid));
        return new DnsGroupMember(account.DistinguishedName, account.Name, account.Kind)
        {
            IsDisabled = (uac & UserAccountControl.AccountDisable) != 0,
            IsDomainController = isDc,
            IsTier0Otherwise = tier0,

            // A foreign principal such as Anonymous Logon is broad by itself.
            IsBroad = classifier.IsBroadItself(sid),
            Path = paths.PathTo(group),
        };
    }

    public static string? PrimaryGroupSid(DnsTrusteeClassifier classifier, DirectoryObject account) =>
        classifier.DomainSid is { } domain && account.GetInt32(Attr.PrimaryGroupId) is { } rid
            ? string.Create(CultureInfo.InvariantCulture, $"{domain}-{rid}")
            : null;

    /// <summary>Counts the members and keeps the most telling ones, without keeping the whole list.</summary>
    private sealed class Collector(int limit)
    {
        private readonly List<DnsGroupMember> _members = [];

        public int Count { get; private set; }

        public bool HasBroad { get; private set; }

        public bool HasDomainController { get; private set; }

        public bool AllTier0 { get; private set; } = true;

        public int OtherDomain { get; private set; }

        public void Add(DnsGroupMember member)
        {
            Count++;
            HasBroad |= member.IsBroad;
            HasDomainController |= member.IsDomainController;
            AllTier0 &= member.IsTier0Otherwise;
            OtherDomain += member.IsOtherDomain ? 1 : 0;
            _members.Add(member);
            if (_members.Count >= (long)limit * 2)
            {
                Trim();
            }
        }

        public IReadOnlyList<DnsGroupMember> Kept()
        {
            Trim();
            return [.. _members];
        }

        private void Trim()
        {
            var kept = _members
                .OrderByDescending(m => m.IsBroad)
                .ThenBy(m => m.IsTier0Otherwise)
                .ThenByDescending(m => m.IsDomainController)
                .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.Dn, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .ToList();
            _members.Clear();
            _members.AddRange(kept);
        }
    }
}
