using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.DnsZones.Review;

/// <summary>
/// The trustee classes of the DNS review (docs/dev/n1b-dns-security.md 3.1), on top of the U4 / P1 classifier: Tier 0,
/// broad (the classifier's set plus a group that has a broad group nested in it) or other. <c>DnsAdmins</c> always counts
/// as Tier 0 for a trustee, and never for the question whether a member of it is Tier 0 by another membership.
/// </summary>
internal sealed class DnsTrusteeClassifier
{
    private const string EveryoneSid = "S-1-1-0";
    private const string AnonymousSid = "S-1-5-7";
    private const string GuestsSid = "S-1-5-32-546";

    private readonly PrincipalClassifier _trustees;
    private readonly PrincipalClassifier _members;
    private readonly HashSet<string> _nestedBroad;
    private readonly HashSet<string> _anyone;
    private readonly HashSet<string> _tier0Accounts = new(StringComparer.OrdinalIgnoreCase);

    public DnsTrusteeClassifier(
        string? domainSid,
        string? rootDomainSid,
        IReadOnlyDictionary<string, PrivilegeLevel> levelOverrides,
        GroupGraph graph,
        int pageSize)
    {
        DomainSid = domainSid;
        RootDomainSid = rootDomainSid;
        Graph = graph;
        _trustees = Classifier(levelOverrides, PrivilegeLevel.Tier0, pageSize);
        _members = Classifier(levelOverrides, PrivilegeLevel.High, pageSize);
        _nestedBroad = WithParents(graph.Nodes.Where(n => n.IsImplicit || (n.Sid is { } sid && _trustees.Classify(sid) == PrincipalClass.Broad)));
        _anyone = WithParents(graph.Nodes.Where(n => n.Sid is { } sid && IsAnyoneSid(sid)));
    }

    public string? DomainSid { get; }

    public string? RootDomainSid { get; }

    public GroupGraph Graph { get; }

    /// <summary>The class of a trustee.</summary>
    public PrincipalClass Classify(string sid)
    {
        if (_tier0Accounts.Contains(sid))
        {
            return PrincipalClass.Tier0;
        }

        var byRules = _trustees.Classify(sid);
        return byRules == PrincipalClass.Other && _nestedBroad.Contains(sid) ? PrincipalClass.Broad : byRules;
    }

    /// <summary>Everyone, Anonymous, Guests (also Domain Guests) or a group that has one of them nested.</summary>
    public bool IsAnyone(string sid) => IsAnyoneSid(sid) || _anyone.Contains(sid);

    /// <summary>A SID of a domain other than the window's.</summary>
    public bool IsOtherDomain(string sid) => _trustees.IsOtherDomain(sid);

    /// <summary>A SID that can be an object of the window's domain (searched by <c>objectSid</c>).</summary>
    public bool IsOwnDomainSid(string sid) => DomainSid is { } domain && sid.StartsWith(domain + "-", StringComparison.OrdinalIgnoreCase);

    /// <summary>An account found to reach Tier 0.</summary>
    public void AddTier0Account(string sid) => _tier0Accounts.Add(sid);

    /// <summary>Whether a group or account SID is Tier 0 without counting a membership of <c>DnsAdmins</c> itself.</summary>
    public bool IsTier0Elsewhere(string sid) => _members.Classify(sid) == PrincipalClass.Tier0;

    /// <summary>Whether a SID is broad by the classifier's own set (a group listed as such, not by nesting).</summary>
    public bool IsBroadItself(string sid) => _trustees.Classify(sid) == PrincipalClass.Broad;

    private PrincipalClassifier Classifier(IReadOnlyDictionary<string, PrivilegeLevel> overrides, PrivilegeLevel dnsAdmins, int pageSize)
    {
        var levels = new Dictionary<string, PrivilegeLevel>(overrides, StringComparer.OrdinalIgnoreCase)
        {
            ["DnsAdmins"] = dnsAdmins,
        };
        var options = new PrivilegedAccessOptions
        {
            DomainSid = DomainSid,
            RootDomainSid = RootDomainSid,
            LevelOverrides = levels,
            PageSize = pageSize,
        };
        return new PrincipalClassifier(DomainSid, RootDomainSid, options, Graph, []);
    }

    private static bool IsAnyoneSid(string sid) =>
        sid is EveryoneSid or AnonymousSid or GuestsSid
        || (PrincipalClassifier.DomainRid(sid) is { } rid && rid == WellKnownRids.DomainGuests);

    /// <summary>The SIDs of the nodes and of every group they are nested in.</summary>
    private static HashSet<string> WithParents(IEnumerable<GroupNode> seeds)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<GroupNode>();
        var queue = new Queue<GroupNode>();
        foreach (var node in seeds)
        {
            if (visited.Add(node))
            {
                queue.Enqueue(node);
            }
        }

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node.Sid is { } sid)
            {
                result.Add(sid);
            }

            foreach (var parent in node.Parents)
            {
                if (visited.Add(parent))
                {
                    queue.Enqueue(parent);
                }
            }
        }

        return result;
    }

    /// <summary>The domain RID of a SID of the window's domain, else null (primary group memberships).</summary>
    public uint? OwnRid(string? sid) =>
        sid is not null && IsOwnDomainSid(sid) && AdConvert.GetRid(sid) is { } rid ? rid : null;

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsTrusteeClassifier)}({_tier0Accounts.Count} Tier 0 accounts)");
}
