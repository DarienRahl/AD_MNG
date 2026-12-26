using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.DnsZones.Review;

/// <summary>
/// Every directory read of the DNS security review (docs/dev/n1b-dns-security.md 2): the zones of N1a with their access
/// lists, the group graph, the records of the forward and reverse zones (streamed, one pass, none kept), the accounts the
/// access lists name, the computer accounts when a zone has aging off, and the members of DnsAdmins and DnsUpdateProxy.
/// All on the session's DC (rule 4), nothing written, nothing stored. What cannot be read becomes a
/// <see cref="DnsReviewNotice"/>; other directory errors (a lost connection) propagate.
/// </summary>
public static class DnsReviewReader
{
    /// <summary>SIDs per <c>objectSid</c> search.</summary>
    private const int SidChunk = 50;

    /// <summary>Records between two progress reports.</summary>
    private const int ProgressEvery = 500;

    /// <summary><c>FLAG_CR_NTDS_DOMAIN</c>: a cross reference of a domain.</summary>
    private const int DomainFlag = 0x2;

    private static readonly string[] SidAttributes = [Attr.ObjectSid];

    private static readonly string[] TrusteeAttributes =
    [
        Attr.Name, Attr.SamAccountName, Attr.ObjectClass, Attr.ObjectSid, Attr.MemberOf, Attr.PrimaryGroupId, Attr.UserAccountControl,
    ];

    private static readonly string[] ComputerAttributes =
        [Attr.DnsHostName, Attr.SamAccountName, Attr.UserAccountControl, Attr.LastLogonTimestamp, Attr.WhenCreated];

    /// <summary>Reads what <see cref="DnsReviewAnalyzer"/> judges.</summary>
    /// <param name="session">The connection; every read goes to its DC.</param>
    /// <param name="options">Page size, inactive days, thresholds, level overrides.</param>
    /// <param name="now">The reference time of "inactive".</param>
    /// <param name="progress">Where the run is (counts only).</param>
    /// <param name="cancellationToken">Stops the run.</param>
    public static Task<DnsReviewSnapshot> ReadAsync(
        IDirectorySession session,
        DnsReviewOptions options,
        DateTimeOffset now,
        IProgress<DnsReviewProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);
        return new Run(session, options.Normalized(), now, progress, cancellationToken).ReadAsync();
    }

    /// <summary>A read that failed because the object is not there or not readable (not a lost connection).</summary>
    private static bool IsUnreadable(DirectoryException ex) =>
        ex.Kind is DirectoryErrorKind.AccessDenied or DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral;

    private static bool IsRecordZone(DnsZone zone) => zone.Kind is DnsZoneKind.Forward or DnsZoneKind.Reverse;

    /// <summary>One run; the state it gathers.</summary>
    private sealed class Run(
        IDirectorySession session,
        DnsReviewOptions options,
        DateTimeOffset now,
        IProgress<DnsReviewProgress>? progress,
        CancellationToken cancellationToken)
    {
        private readonly List<DnsReviewNotice> _notices = [];
        private readonly HashSet<string> _sids = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (string? Name, string? Dn)> _accounts = new(StringComparer.OrdinalIgnoreCase);
        private int _records;
        private int _zonesDone;
        private int _recordZones;

        public async Task<DnsReviewSnapshot> ReadAsync()
        {
            cancellationToken.ThrowIfCancellationRequested();
            Report(DnsReviewStage.Zones);
            var catalog = await DnsZoneCatalogReader
                .ReadAsync(session, options.PageSize, SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, cancellationToken)
                .ConfigureAwait(false);
            PartitionNotices(catalog);
            var zones = catalog.Zones.Where(z => z.Kind != DnsZoneKind.Deleted).ToList();
            _recordZones = zones.Count(IsRecordZone);

            Report(DnsReviewStage.Principals);
            var types = await AclObjectTypes.ReadAsync(session, options.PageSize, cancellationToken).ConfigureAwait(false);
            var (domainSid, rootSid) = await DomainSidsAsync().ConfigureAwait(false);
            var forestDomains = await ForestDomainsAsync().ConfigureAwait(false);
            var graph = await GroupGraph.ReadAsync(session, null, options.PageSize, cancellationToken).ConfigureAwait(false);
            var classifier = new DnsTrusteeClassifier(domainSid, rootSid, options.LevelOverrides, graph, options.PageSize);

            DnsComputerIndex? computers = null;
            if (zones.Any(z => IsRecordZone(z) && !z.Properties.AgingEnabled))
            {
                Report(DnsReviewStage.Computers);
                computers = await ComputersAsync().ConfigureAwait(false);
            }

            var facts = new List<DnsZoneFacts>(zones.Count);
            if (_recordZones > 0)
            {
                // Before the first zone: its records are what is being read from here on.
                Report(DnsReviewStage.Records);
            }

            foreach (var zone in zones)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fact = ZoneFacts(zone, types, forestDomains);
                if (IsRecordZone(zone))
                {
                    fact = await RecordsAsync(zone, fact, types, classifier, computers, forestDomains).ConfigureAwait(false);
                    _zonesDone++;
                    Report(DnsReviewStage.Records);
                }

                facts.Add(fact);
            }

            Report(DnsReviewStage.Groups);
            await LookUpTrusteesAsync(classifier).ConfigureAwait(false);
            var dnsAdmins = await GroupAsync(classifier, DnsReviewGroup.DnsAdmins, DnsReviewNoticeCode.DnsAdminsNotFound).ConfigureAwait(false);
            var updateProxy = await GroupAsync(classifier, DnsReviewGroup.DnsUpdateProxy, DnsReviewNoticeCode.DnsUpdateProxyNotFound).ConfigureAwait(false);

            return new DnsReviewSnapshot
            {
                Zones = facts,
                Trustees = Trustees(classifier),
                DnsAdmins = dnsAdmins,
                DnsUpdateProxy = updateProxy,
                Notices = _notices,
                RecordsRead = _records,
                StaleThreshold = options.StaleThreshold,
            };
        }

        private void Report(DnsReviewStage stage) =>
            progress?.Report(new DnsReviewProgress(stage, _zonesDone, _recordZones, _records));

        private void Note(DnsReviewNoticeCode code, string? zoneDn, params IReadOnlyList<string> arguments) =>
            _notices.Add(new DnsReviewNotice(code, arguments) { ZoneDn = zoneDn });

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private void PartitionNotices(DnsZoneCatalog catalog)
        {
            foreach (var partition in catalog.Partitions.Where(p => p.Status != DnsPartitionStatus.Read))
            {
                if (!partition.IsKnownDns)
                {
                    Note(DnsReviewNoticeCode.CustomPartitionNotRead, null, partition.Name);
                }
                else if (partition.Status == DnsPartitionStatus.NotHeld)
                {
                    Note(DnsReviewNoticeCode.PartitionNotHeld, null, partition.Name, string.Join(", ", partition.ReplicaServers));
                }
                else
                {
                    Note(DnsReviewNoticeCode.PartitionAccessDenied, null, partition.Name);
                }
            }
        }

        private async Task<string?> SidOfAsync(string dn)
        {
            try
            {
                return (await session.GetAsync(dn, SidAttributes, cancellationToken).ConfigureAwait(false))?.ObjectSid;
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                return null;
            }
        }

        private async Task<(string? Domain, string? Root)> DomainSidsAsync()
        {
            var nc = session.Info.DefaultNamingContext;
            var domain = await SidOfAsync(nc).ConfigureAwait(false);
            if (domain is null)
            {
                Note(DnsReviewNoticeCode.DomainSidNotRead, null);
            }

            var rootDn = session.Info.RootDomainNamingContext;
            var root = rootDn is null || DistinguishedName.AreEqual(rootDn, nc) ? domain : await SidOfAsync(rootDn).ConfigureAwait(false);
            return (domain, root);
        }

        /// <summary>The DNS names of the domains of the forest (from the cross references).</summary>
        private async Task<List<string>> ForestDomainsAsync()
        {
            var domains = new List<string>();
            try
            {
                var search = new DirectorySearch
                {
                    BaseDn = DistinguishedName.Parse(session.Info.ConfigurationNamingContext).Child("CN", "Partitions").ToString(),
                    Scope = SearchScope.OneLevel,
                    Filter = LdapFilter.And(
                        LdapFilter.Equal(Attr.ObjectClass, DnsAttributes.CrossRefClass),
                        LdapFilter.BitAnd(Attr.SystemFlags, DomainFlag)),
                    Attributes = [DnsAttributes.NamingContext],
                    PageSize = options.PageSize,
                };
                await foreach (var crossRef in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
                {
                    if (DistinguishedName.TryParse(crossRef.GetString(DnsAttributes.NamingContext), out var context) && !context.IsRoot)
                    {
                        domains.Add(context.DnsDomain);
                    }
                }
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                domains.Clear();
            }

            if (domains.Count == 0)
            {
                Note(DnsReviewNoticeCode.ForestDomainsNotRead, null);
            }

            return domains;
        }

        private async Task<DnsComputerIndex?> ComputersAsync()
        {
            var index = new DnsComputerIndex();
            try
            {
                var search = new DirectorySearch
                {
                    BaseDn = session.Info.DefaultNamingContext,
                    Scope = SearchScope.Subtree,
                    Filter = ComputerReports.ComputersFilter,
                    Attributes = ComputerAttributes,
                    PageSize = options.PageSize,
                };
                await foreach (var computer in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var active = DnsStaleRule.IsActive(
                        computer.AccountControl ?? UserAccountControl.None,
                        computer.GetFileTime(Attr.LastLogonTimestamp),
                        computer.GetGeneralizedTime(Attr.WhenCreated),
                        options.InactiveDays,
                        now);
                    index.Add(computer.GetString(Attr.DnsHostName), computer.GetString(Attr.SamAccountName), active);
                }
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                index = new DnsComputerIndex();
            }

            // A domain always has the accounts of its domain controllers: none means they are not visible, not that every
            // record is stale.
            if (index.Count == 0)
            {
                Note(DnsReviewNoticeCode.ComputersNotRead, null);
                return null;
            }

            return index;
        }

        private DnsZoneFacts ZoneFacts(DnsZone zone, AclObjectTypes types, List<string> forestDomains)
        {
            if (zone.OwnerSid is { } owner)
            {
                _sids.Add(owner);
            }
            else
            {
                Note(DnsReviewNoticeCode.ZoneOwnerNotRead, zone.Dn, zone.Name);
            }

            IReadOnlyList<DnsZoneGrant>? grants = null;
            if (zone.Aces is { } aces)
            {
                grants = DnsAclEvaluator.EvaluateZone(aces, types);
                _sids.UnionWith(grants.Select(g => g.Sid));
            }
            else
            {
                Note(DnsReviewNoticeCode.ZoneAclNotRead, zone.Dn, zone.Name);
            }

            if (IsRecordZone(zone) && zone.Properties.DynamicUpdate is null)
            {
                Note(DnsReviewNoticeCode.DynamicUpdateNotKnown, zone.Dn, zone.Name);
            }

            return new DnsZoneFacts
            {
                Dn = zone.Dn,
                Name = zone.Name,
                Kind = zone.Kind,
                IsDomainZone = zone.Name.StartsWith("_msdcs.", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(zone.Name, session.Info.DomainDnsName, StringComparison.OrdinalIgnoreCase)
                    || forestDomains.Contains(zone.Name, StringComparer.OrdinalIgnoreCase),
                DynamicUpdate = zone.Properties.DynamicUpdate,
                AgingEnabled = zone.Properties.AgingEnabled,
                OwnerSid = zone.OwnerSid,
                Grants = grants,
            };
        }

        /// <summary>One pass over the records of a zone: access lists, <c>*</c> / <c>wpad</c> / <c>@</c>, stale names.</summary>
        private async Task<DnsZoneFacts> RecordsAsync(
            DnsZone zone,
            DnsZoneFacts facts,
            AclObjectTypes types,
            DnsTrusteeClassifier classifier,
            DnsComputerIndex? computers,
            List<string> forestDomains)
        {
            var nodes = 0;
            var withoutAcl = 0;
            var empty = 0;
            var truncated = 0;
            var sensitive = new List<DnsSensitiveRecord>();
            var writers = new WriterList(options.ExampleLimit);
            var stale = new StaleList(options.ExampleLimit);
            var judge = computers is not null && !zone.Properties.AgingEnabled;
            var complete = true;
            try
            {
                await foreach (var node in DnsNodeReader
                    .ReadWithAccessAsync(session, zone, options.PageSize, cancellationToken)
                    .ConfigureAwait(false))
                {
                    nodes++;
                    var before = _records;
                    _records += node.Records.Count(r => r.Type != DnsRecordType.Tombstone);
                    if (node.IsTruncated)
                    {
                        truncated++;
                    }

                    var grants = node.Aces is { } aces ? DnsAclEvaluator.EvaluateRecord(aces, types) : null;
                    if (grants is null)
                    {
                        withoutAcl++;
                    }

                    var isEmpty = node.Records.Count == 0 && !node.IsTombstoned;
                    if (SensitiveName(node.Name) is { } name)
                    {
                        var all = node.Aces is { } list ? DnsAclEvaluator.EvaluateRecordEffective(list, types) : null;
                        sensitive.Add(Sensitive(node, name, grants, all, isEmpty));
                        if (isEmpty && name != "@" && zone.Kind == DnsZoneKind.Forward)
                        {
                            Note(DnsReviewNoticeCode.ProtectionRecordNotChecked, zone.Dn, zone.Name, name);
                        }
                        else if (isEmpty)
                        {
                            empty++;
                        }
                    }
                    else
                    {
                        if (isEmpty)
                        {
                            empty++;
                        }

                        if (grants is { Count: > 0 })
                        {
                            var broad = grants.Where(g => classifier.Classify(g.Sid) == Pki.PrincipalClass.Broad).ToList();
                            if (broad.Count > 0)
                            {
                                writers.Add(node.FullName, broad);
                                _sids.UnionWith(broad.Select(g => g.Sid));
                            }
                        }
                    }

                    if (judge)
                    {
                        stale.Judge(node, session.Info.DomainDnsName, forestDomains, computers!);
                    }

                    if (before / ProgressEvery != _records / ProgressEvery)
                    {
                        Report(DnsReviewStage.Records);
                    }
                }
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                complete = false;
            }

            // A primary zone always has its own records at "@": no name at all means they are not visible.
            var read = complete && nodes > 0;
            if (!read)
            {
                Note(DnsReviewNoticeCode.ZoneRecordsNotRead, zone.Dn, zone.Name);
            }

            if (withoutAcl > 0)
            {
                Note(DnsReviewNoticeCode.RecordAclNotRead, zone.Dn, zone.Name, Number(withoutAcl));
            }

            if (empty > 0)
            {
                Note(DnsReviewNoticeCode.RecordsWithoutData, zone.Dn, zone.Name, Number(empty));
            }

            if (truncated > 0)
            {
                Note(DnsReviewNoticeCode.RecordsTruncated, zone.Dn, zone.Name, Number(truncated));
            }

            if (stale.Outside > 0)
            {
                Note(DnsReviewNoticeCode.NamesOutsideDomainNotJudged, zone.Dn, zone.Name, Number(stale.Outside));
            }

            return facts with
            {
                RecordsRead = read,
                Sensitive = sensitive,
                BroadWriters = writers.ToFacts(),
                StaleRecords = stale.Count,
                StaleExamples = stale.Examples,
            };
        }

        private DnsSensitiveRecord Sensitive(
            DnsNode node,
            string name,
            IReadOnlyList<DnsRecordGrant>? grants,
            IReadOnlyList<DnsRecordGrant>? allGrants,
            bool isEmpty)
        {
            var live = node.IsTombstoned ? [] : node.Records.Where(r => r.Type != DnsRecordType.Tombstone).ToList();
            if (node.OwnerSid is { } owner)
            {
                _sids.Add(owner);
            }

            if (allGrants is not null)
            {
                // The entries set on the node are among them.
                _sids.UnionWith(allGrants.Select(g => g.Sid));
            }

            return new DnsSensitiveRecord
            {
                Name = name,
                IsLive = live.Count > 0,
                IsEmpty = isEmpty,
                Types = [.. live.Select(r => r.Type).Distinct().Order()],
                OwnerSid = node.OwnerSid,
                Writers = grants,
                AllWriters = allGrants,
            };
        }

        private static string? SensitiveName(string name) => name switch
        {
            "*" or "@" => name,
            _ => string.Equals(name, "wpad", StringComparison.OrdinalIgnoreCase) ? "wpad" : null,
        };

        /// <summary>
        /// The accounts named in access lists that are not groups of the graph: a user or computer of a Tier 0 group (a
        /// domain controller, a DnsAdmins member) is Tier 0.
        /// </summary>
        private async Task LookUpTrusteesAsync(DnsTrusteeClassifier classifier)
        {
            var lookup = _sids
                .Where(sid => classifier.IsOwnDomainSid(sid)
                    && classifier.Graph.FindBySid(sid) is null
                    && classifier.Classify(sid) == Pki.PrincipalClass.Other)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            try
            {
                foreach (var chunk in lookup.Chunk(SidChunk))
                {
                    var search = new DirectorySearch
                    {
                        BaseDn = session.Info.DefaultNamingContext,
                        Scope = SearchScope.Subtree,
                        Filter = LdapFilter.Or(chunk.Select(sid => LdapFilter.Equal(Attr.ObjectSid, sid))),
                        Attributes = TrusteeAttributes,
                        PageSize = SidChunk,
                    };
                    await foreach (var found in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
                    {
                        if (found.ObjectSid is not { } sid)
                        {
                            continue;
                        }

                        _accounts[sid] = (found.Name, found.DistinguishedName);
                        if (found.Kind != ObjectKind.Group && await IsTier0Async(classifier, found).ConfigureAwait(false))
                        {
                            classifier.AddTier0Account(sid);
                        }
                    }
                }
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                Note(DnsReviewNoticeCode.TrusteesNotRead, null);
            }
        }

        private async Task<bool> IsTier0Async(DnsTrusteeClassifier classifier, DirectoryObject found)
        {
            var uac = found.AccountControl ?? UserAccountControl.None;
            if ((uac & (UserAccountControl.ServerTrustAccount | UserAccountControl.PartialSecretsAccount)) != 0)
            {
                return true;
            }

            var account = await PrivilegedAccessScanner.CompleteMemberOfAsync(session, found, cancellationToken).ConfigureAwait(false);
            var self = new PrivilegePathStep(account.DistinguishedName, account.Name, PrivilegePathStepKind.Account);
            var primary = DnsGroupMemberReader.PrimaryGroupSid(classifier, account);
            var paths = classifier.Graph.Reach(self, account.GetStrings(Attr.MemberOf), primary, includeImplicit: false);
            return (primary is not null && classifier.Classify(primary) == Pki.PrincipalClass.Tier0)
                || paths.Groups.Any(g => g.Sid is { } sid && classifier.Classify(sid) == Pki.PrincipalClass.Tier0);
        }

        private async Task<DnsGroupFacts?> GroupAsync(DnsTrusteeClassifier classifier, DnsReviewGroup which, DnsReviewNoticeCode notFound)
        {
            var id = which == DnsReviewGroup.DnsAdmins ? "DnsAdmins" : "DnsUpdateProxy";
            var group = classifier.Graph.Nodes.FirstOrDefault(n => !n.IsImplicit
                && PrivilegedGroupCatalog.Match(n.Sid, n.SamAccountName, classifier.DomainSid, classifier.RootDomainSid)?.Id == id);
            if (group is null)
            {
                Note(notFound, null);
                return null;
            }

            try
            {
                var facts = await DnsGroupMemberReader
                    .ReadAsync(session, classifier, which, group, options.PageSize, options.ExampleLimit, cancellationToken)
                    .ConfigureAwait(false);
                if (facts.OtherDomainMembers > 0)
                {
                    Note(DnsReviewNoticeCode.OtherDomainMembersNotExpanded, null, facts.Name, Number(facts.OtherDomainMembers));
                }

                return facts;
            }
            catch (DirectoryException ex) when (IsUnreadable(ex))
            {
                Note(DnsReviewNoticeCode.GroupMembersNotRead, null, group.SamAccountName ?? group.Name);
                return null;
            }
        }

        private Dictionary<string, DnsTrustee> Trustees(DnsTrusteeClassifier classifier)
        {
            var result = new Dictionary<string, DnsTrustee>(StringComparer.OrdinalIgnoreCase);
            foreach (var sid in _sids)
            {
                var node = classifier.Graph.FindBySid(sid);
                var group = node is { IsImplicit: false } ? node : null;
                _accounts.TryGetValue(sid, out var account);
                result[sid] = new DnsTrustee(sid, group?.Name ?? account.Name, classifier.Classify(sid))
                {
                    Dn = group?.Dn ?? account.Dn,
                    IsAnyone = classifier.IsAnyone(sid),
                    IsOtherDomain = classifier.IsOtherDomain(sid),
                };
            }

            return result;
        }
    }

    /// <summary>The records of a zone that a broad trustee may change: how many, a few names, who.</summary>
    private sealed class WriterList(int limit)
    {
        private readonly List<string> _examples = [];
        private readonly Dictionary<string, DnsRight> _rights = new(StringComparer.OrdinalIgnoreCase);
        private int _count;

        public void Add(string name, IReadOnlyList<DnsRecordGrant> broad)
        {
            _count++;
            if (_examples.Count < limit)
            {
                _examples.Add(name);
            }

            foreach (var grant in broad)
            {
                _rights[grant.Sid] = DnsAclEvaluator.Combine(_rights.GetValueOrDefault(grant.Sid), grant.Rights);
            }
        }

        public DnsRecordWriters? ToFacts() => _count == 0
            ? null
            : new DnsRecordWriters(_count, _examples, [.. _rights.Select(p => new DnsRecordGrant(p.Key, p.Value))]);
    }

    /// <summary>The records that look stale while aging is off.</summary>
    private sealed class StaleList(int limit)
    {
        private readonly List<string> _examples = [];

        public int Count { get; private set; }

        public int Outside { get; private set; }

        public IReadOnlyList<string> Examples => _examples;

        public void Judge(DnsNode node, string domain, IReadOnlyList<string> forestDomains, DnsComputerIndex computers)
        {
            if (node.IsTombstoned || node.Name == "@")
            {
                return;
            }

            foreach (var record in node.Records)
            {
                // Only dynamic records: a static one is nobody's to refresh.
                if (record.IsStatic)
                {
                    continue;
                }

                var name = record.Type switch
                {
                    DnsRecordType.A or DnsRecordType.AAAA => node.FullName,
                    DnsRecordType.PTR => (record.Data as DnsNameData)?.Name,
                    _ => null,
                };
                if (name is null)
                {
                    continue;
                }

                switch (DnsStaleRule.Judge(name, domain, forestDomains, computers))
                {
                    case DnsHostJudgement.OutsideDomain:
                        Outside++;
                        break;
                    case DnsHostJudgement.LooksStale:
                        Count++;
                        if (_examples.Count < limit && !_examples.Contains(node.FullName))
                        {
                            _examples.Add(node.FullName);
                        }

                        break;
                }
            }
        }
    }
}
