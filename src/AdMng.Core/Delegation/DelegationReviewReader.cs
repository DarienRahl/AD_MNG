using System.Globalization;
using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.GroupPolicy;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Reports;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;

namespace AdMng.Core.Delegation;

/// <summary>What a review reads. <see cref="ToString"/> shows the options only.</summary>
public sealed record DelegationReviewRequest
{
    /// <summary>The OU or the domain whose subtree is reviewed.</summary>
    public required string RootDn { get; init; }

    /// <summary>Every object below the root, not only the domain, OUs and containers.</summary>
    public bool AllObjects { get; init; }

    /// <summary>Keep every explicit entry with its class, not only the delegations.</summary>
    public bool IncludeDefaults { get; init; }

    public override string ToString() => $"{nameof(DelegationReviewRequest)} {{ AllObjects = {AllObjects}, IncludeDefaults = {IncludeDefaults} }}";
}

/// <summary>
/// The rows of one part of a review, and the state of the run so far. It holds directory values: memory only, and
/// <see cref="ToString"/> shows counts.
/// </summary>
public sealed record DelegationReviewBatch
{
    /// <summary>The new rows, in the order of the objects read and of each DACL (the owner first).</summary>
    public required IReadOnlyList<DelegationEntry> Entries { get; init; }

    /// <summary>The names found since the last batch, by SID (case-insensitive).</summary>
    public required IReadOnlyDictionary<string, ResolvedPrincipal> Names { get; init; }

    /// <summary>What the object-type GUIDs of the entries mean (the same instance in every batch).</summary>
    public required AclObjectTypes ObjectTypes { get; init; }

    /// <summary>The window's domain SID, null when it could not be read.</summary>
    public string? DomainSid { get; init; }

    /// <summary>Objects read so far.</summary>
    public int ObjectsRead { get; init; }

    /// <summary>Objects so far whose descriptor did not come back or could not be read.</summary>
    public int ObjectsUnreadable { get; init; }

    /// <summary>The row limit was reached: the review is not complete and ends here.</summary>
    public bool LimitReached { get; init; }

    /// <summary>A search of the names failed (some SIDs stay SIDs).</summary>
    public bool NameLookupFailed { get; init; }

    /// <summary>Counts only.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(DelegationReviewBatch)} ({Entries.Count} entries, {ObjectsRead} objects)");
}

/// <summary>
/// Streams the non-default access entries of an OU or the domain and everything below it (docs/dev/p6-delegation.md 4):
/// one paged subtree search of the session's DC with the owner and the DACL (the SACL is never asked for), the class
/// defaults of the schema, the managers of the groups and the principal names. Only rows are kept, never descriptors;
/// nothing is written.
/// </summary>
public sealed class DelegationReviewReader
{
    /// <summary>The most rows of one review; a larger one asks for a smaller scope.</summary>
    public const int DefaultRowLimit = 50_000;

    /// <summary>The page of the search, and the objects per batch.</summary>
    public const int DefaultPageSize = 500;

    private const string CreatorSidAttribute = "mS-DS-CreatorSID";

    private const SecurityDescriptorRights Parts = SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl;

    private static readonly string[] Attributes =
    [
        Attr.ObjectClass, Attr.Name, Attr.ObjectSid, Attr.SamAccountName, Attr.AdminCount, Attr.UserAccountControl, Attr.ManagedBy,
        CreatorSidAttribute, Attr.NtSecurityDescriptor,
    ];

    private readonly IDirectoryReader _reader;
    private readonly Func<CancellationToken, Task<IDirectoryReader?>>? _openCatalog;
    private readonly int _pageSize;
    private readonly int _rowLimit;

    /// <param name="reader">The window's session.</param>
    /// <param name="openCatalog">The global catalog of the same DC for names of other domains (<see cref="PrincipalNameResolver"/>).</param>
    /// <param name="pageSize">The page of the search and the objects per batch.</param>
    /// <param name="rowLimit">The most rows of one review.</param>
    public DelegationReviewReader(
        IDirectoryReader reader,
        Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog = null,
        int pageSize = DefaultPageSize,
        int rowLimit = DefaultRowLimit)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowLimit);
        _reader = reader;
        _openCatalog = openCatalog;
        _pageSize = pageSize;
        _rowLimit = rowLimit;
    }

    /// <summary>
    /// The rows in parts, as the objects arrive (at least one part when the root is read). Names of other domains come with
    /// a last part without rows. Cancelling stops the read; the parts returned before stay correct but are not complete.
    /// </summary>
    /// <exception cref="ArgumentException">Refused before any search: the root is not in the domain of the connection.</exception>
    /// <exception cref="DirectoryException">A read failed; the root does not exist (<see cref="DirectoryErrorKind.NoSuchObject"/>).</exception>
    public IAsyncEnumerable<DelegationReviewBatch> ReadAsync(DelegationReviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ReportReads.CheckBase(_reader, request.RootDn);
        return ReadCoreAsync(request, cancellationToken);
    }

    /// <summary>
    /// Reads some objects of a review again, after a change: a base read of each, its rows classified as
    /// <see cref="ReadAsync"/> classifies them (inherited entries only for the root of <paramref name="request"/>). An object
    /// that does not exist any more has no rows. One part with the rows and the names, the global catalog's included.
    /// </summary>
    /// <param name="request">The request of the review the objects belong to (its root and whether it keeps defaults).</param>
    /// <param name="objectDns">The objects to read, each once.</param>
    /// <param name="types">What the object-type GUIDs mean, from the batches of the review.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="ArgumentException">The root or an object is not in the domain of the connection.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public async Task<DelegationReviewBatch> ReadObjectsAsync(
        DelegationReviewRequest request, IReadOnlyList<string> objectDns, AclObjectTypes types, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(objectDns);
        ArgumentNullException.ThrowIfNull(types);
        ReportReads.CheckBase(_reader, request.RootDn);
        var dns = objectDns.DistinctBy(DistinguishedName.KeyOf, StringComparer.Ordinal).ToList();
        foreach (var dn in dns)
        {
            ReportReads.CheckBase(_reader, dn);
        }

        var domain = await DelegationDomain.ReadAsync(_reader, cancellationToken).ConfigureAwait(false);
        var run = new Run(this, request, domain, types);

        // The root first: it is the one whose inherited entries are listed.
        var page = new List<DirectoryObject>();
        IReadOnlyDictionary<int, InheritanceSource>? sources = null;
        foreach (var dn in dns.OrderByDescending(dn => DistinguishedName.AreEqual(dn, request.RootDn)))
        {
            if (await DaclReads.GetAsync(_reader, dn, Attributes, Parts, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                continue;
            }

            if (page.Count == 0 && DistinguishedName.AreEqual(dn, request.RootDn))
            {
                sources = await RootSourcesAsync(found, cancellationToken).ConfigureAwait(false);
            }

            page.Add(found);
        }

        var batch = await run.ProcessAsync(page, sources, cancellationToken).ConfigureAwait(false);
        if (await run.CatalogNamesAsync(cancellationToken).ConfigureAwait(false) is not { } catalog)
        {
            return batch;
        }

        var names = new Dictionary<string, ResolvedPrincipal>(batch.Names, StringComparer.OrdinalIgnoreCase);
        foreach (var (sid, principal) in catalog.Names)
        {
            names[sid] = principal;
        }

        return batch with { Names = names, NameLookupFailed = catalog.NameLookupFailed };
    }

    private async IAsyncEnumerable<DelegationReviewBatch> ReadCoreAsync(
        DelegationReviewRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var domain = await DelegationDomain.ReadAsync(_reader, cancellationToken).ConfigureAwait(false);
        var root = await DaclReads.GetAsync(_reader, request.RootDn, Attributes, Parts, cancellationToken).ConfigureAwait(false)
            ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The object does not exist.");
        var types = await AclObjectTypes.ReadAsync(_reader, _pageSize, cancellationToken).ConfigureAwait(false);
        var run = new Run(this, request, domain, types);

        // The root by a base read of its own: its inherited entries are listed too, with their sources.
        var sources = await RootSourcesAsync(root, cancellationToken).ConfigureAwait(false);
        var page = new List<DirectoryObject> { root };
        var search = new DirectorySearch
        {
            BaseDn = root.DistinguishedName,
            Scope = SearchScope.Subtree,
            Filter = request.AllObjects
                ? LdapFilter.Present(Attr.ObjectClass)
                : LdapFilter.Or(new[] { ObjectClasses.OrganizationalUnit, ObjectClasses.Container, ObjectClasses.BuiltinDomain, ObjectClasses.DomainDns }
                    .Select(c => LdapFilter.Equal(Attr.ObjectClass, c))),
            Attributes = Attributes,
            SecurityDescriptorParts = Parts,
            PageSize = _pageSize,
        };
        await foreach (var found in _reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DistinguishedName.AreEqual(found.DistinguishedName, root.DistinguishedName))
            {
                continue;
            }

            page.Add(found);
            if (page.Count < _pageSize)
            {
                continue;
            }

            yield return await run.ProcessAsync(page, sources, cancellationToken).ConfigureAwait(false);
            page.Clear();
            sources = null;
            if (run.LimitReached)
            {
                break;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (page.Count > 0 && !run.LimitReached)
        {
            yield return await run.ProcessAsync(page, sources, cancellationToken).ConfigureAwait(false);
        }

        if (await run.CatalogNamesAsync(cancellationToken).ConfigureAwait(false) is { } last)
        {
            yield return last;
        }
    }

    /// <summary>
    /// The object is a Group Policy object. Its permissions are also those of its folder in SYSVOL, which only the GPO's own
    /// permission tabs keep in step, so its entries are listed but never removed here.
    /// </summary>
    internal static bool IsGroupPolicy(DirectoryObject obj) =>
        obj.GetStrings(Attr.ObjectClass).Contains(GroupPolicyAttributes.ContainerClass, StringComparer.OrdinalIgnoreCase);

    /// <summary>The sources of the root's inherited entries by their position in its DACL.</summary>
    private async Task<IReadOnlyDictionary<int, InheritanceSource>?> RootSourcesAsync(DirectoryObject root, CancellationToken cancellationToken)
    {
        if (root.GetBytes(Attr.NtSecurityDescriptor) is not { } descriptor
            || !SecurityDescriptorSummary.TryParse(descriptor, out var summary) || !summary!.HasDacl)
        {
            return null;
        }

        var reading = new SecurityViewReading
        {
            Status = SecurityViewStatus.Read,
            DistinguishedName = root.DistinguishedName,
            Name = root.Name,
            Kind = root.Kind,
            IsProtected = DaclEditor.IsProtected(descriptor),
            Entries = [.. summary.Aces.Select((ace, position) => new PermissionEntry { Position = position, Ace = ace, Scope = PermissionScope.Of(ace) })],
        };
        return await new InheritanceSourceFinder(_reader).FindAsync(reading, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The state of one review.</summary>
    private sealed class Run
    {
        private readonly DelegationReviewReader _owner;
        private readonly DelegationReviewRequest _request;
        private readonly DelegationDomain _domain;
        private readonly AclObjectTypes _types;
        private readonly PrincipalNameResolver _names;
        private readonly Dictionary<string, IReadOnlyList<SecurityDescriptorAce>> _defaults = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string?> _managers = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _asked = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _catalogSids = [];
        private int _rows;
        private int _objects;
        private int _unreadable;
        private bool _nameLookupFailed;

        public Run(DelegationReviewReader owner, DelegationReviewRequest request, DelegationDomain domain, AclObjectTypes types)
        {
            _owner = owner;
            _request = request;
            _domain = domain;
            _types = types;
            _names = new PrincipalNameResolver(owner._reader, owner._openCatalog);
        }

        public bool LimitReached { get; private set; }

        /// <summary>
        /// The rows of one page of objects. <paramref name="rootSources"/> is given for the page whose first object is the
        /// root (its inherited entries are listed), else null.
        /// </summary>
        public async Task<DelegationReviewBatch> ProcessAsync(
            IReadOnlyList<DirectoryObject> page, IReadOnlyDictionary<int, InheritanceSource>? rootSources, CancellationToken cancellationToken)
        {
            var parsed = new List<(DirectoryObject Object, SecurityDescriptorSummary Summary, bool IsRoot)>();
            for (var i = 0; i < page.Count; i++)
            {
                var obj = page[i];
                _objects++;
                if (obj.GetBytes(Attr.NtSecurityDescriptor) is { } descriptor
                    && SecurityDescriptorSummary.TryParse(descriptor, out var summary) && summary!.HasDacl)
                {
                    parsed.Add((obj, summary, i == 0 && rootSources is not null));
                }
                else
                {
                    _unreadable++;
                }
            }

            await ReadDefaultsAsync(parsed.Select(p => p.Object), cancellationToken).ConfigureAwait(false);

            var rows = new List<DelegationEntry>();
            foreach (var (obj, summary, isRoot) in parsed)
            {
                var managerSid = await ManagerSidAsync(obj, summary, cancellationToken).ConfigureAwait(false);
                AddRows(rows, obj, summary, managerSid, isRoot ? rootSources : null);
                if (_rows + rows.Count > _owner._rowLimit)
                {
                    LimitReached = true;
                    rows.RemoveRange(_owner._rowLimit - _rows, rows.Count - (_owner._rowLimit - _rows));
                    break;
                }
            }

            _rows += rows.Count;
            return Batch(rows, await ResolveAsync(rows, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>A last batch with the names of the global catalog; null when there are none to ask it.</summary>
        public async Task<DelegationReviewBatch?> CatalogNamesAsync(CancellationToken cancellationToken)
        {
            if (_catalogSids.Count == 0)
            {
                return null;
            }

            var asked = new PrincipalNames { Names = new Dictionary<string, ResolvedPrincipal>(), CatalogSids = [.. _catalogSids] };
            var found = await _names.ResolveCatalogAsync(asked, cancellationToken).ConfigureAwait(false);
            _nameLookupFailed |= found.CatalogLookupFailed;
            _catalogSids.Clear();
            return Batch([], found.Names);
        }

        private DelegationReviewBatch Batch(IReadOnlyList<DelegationEntry> rows, IReadOnlyDictionary<string, ResolvedPrincipal> names) => new()
        {
            Entries = rows,
            Names = names,
            ObjectTypes = _types,
            DomainSid = _domain.DomainSid,
            ObjectsRead = _objects,
            ObjectsUnreadable = _unreadable,
            LimitReached = LimitReached,
            NameLookupFailed = _nameLookupFailed,
        };

        private async Task<IReadOnlyDictionary<string, ResolvedPrincipal>> ResolveAsync(
            IReadOnlyList<DelegationEntry> rows, CancellationToken cancellationToken)
        {
            var sids = rows.Select(r => r.TrusteeSid).Where(sid => _asked.Add(sid)).ToList();
            var found = await _names.ResolveDomainAsync(sids, _domain.DomainSid, cancellationToken).ConfigureAwait(false);
            _nameLookupFailed |= found.DomainLookupFailed;
            _catalogSids.AddRange(found.CatalogSids);
            return found.Names;
        }

        private async Task ReadDefaultsAsync(IEnumerable<DirectoryObject> objects, CancellationToken cancellationToken)
        {
            var missing = objects.Select(StructuralClass).OfType<string>()
                .Where(c => !_defaults.ContainsKey(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (missing.Count == 0)
            {
                return;
            }

            var read = await DefaultAccessRules.ReadClassDefaultsAsync(
                _owner._reader, missing, _domain.DomainSid, _domain.RootDomainSid, _owner._pageSize, cancellationToken).ConfigureAwait(false);
            foreach (var name in missing)
            {
                _defaults[name] = read.TryGetValue(name, out var aces) ? aces : [];
            }
        }

        /// <summary>The SID of a group's manager, read once per DN and only when an entry could be the manager's.</summary>
        private async Task<string?> ManagerSidAsync(DirectoryObject obj, SecurityDescriptorSummary summary, CancellationToken cancellationToken)
        {
            if (obj.Kind != ObjectKind.Group || obj.GetString(Attr.ManagedBy) is not { Length: > 0 } manager
                || !summary.Aces.Any(a => a.IsAllow && !a.IsInherited && a.ObjectType == PermissionOptionRules.MemberAttribute))
            {
                return null;
            }

            if (!_managers.TryGetValue(manager, out var sid))
            {
                var found = await PermissionOptionReader.ReadManagerAsync(_owner._reader, manager, cancellationToken).ConfigureAwait(false);
                _managers[manager] = sid = found?.ObjectSid;
            }

            return sid;
        }

        private void AddRows(
            List<DelegationEntry> rows,
            DirectoryObject obj,
            SecurityDescriptorSummary summary,
            string? managerSid,
            IReadOnlyDictionary<int, InheritanceSource>? rootSources)
        {
            var dn = obj.DistinguishedName;
            var name = obj.Name;
            var kind = obj.Kind;
            // A GPO is a subclass of container: only its objectClass tells it apart.
            var gpo = IsGroupPolicy(obj);
            var rowKind = gpo ? ObjectKind.GroupPolicyContainer : kind;
            var own = obj.ObjectSid;
            var head = PermissionOptionRules.IsPartitionHead(_owner._reader.Info, dn, kind);
            var tier0 = DelegationTier0.IsTier0Object(obj, _domain);
            var structural = StructuralClass(obj);
            var creator = obj.GetBytes(CreatorSidAttribute) is { Length: >= 8 } bytes ? AdConvert.SidToString(bytes) : null;

            bool IsBuiltIn(string sid) => (own is not null && string.Equals(own, sid, StringComparison.OrdinalIgnoreCase))
                || DefaultAccessRules.IsDefaultTrustee(sid, _domain.DomainSid, _domain.RootDomainSid);

            if (summary.Owner is { } owner && !IsBuiltIn(owner) && !_domain.IsProvisioningTrustee(dn, owner))
            {
                rows.Add(Row(owner, null, DelegationEntryClass.Delegation));
            }

            for (var position = 0; position < summary.Aces.Count; position++)
            {
                var ace = summary.Aces[position];
                if (ace.IsInherited)
                {
                    // Listed on the root only; below it the source is in the list or above the root.
                    if (rootSources is not null && !(ace.IsAllow && IsBuiltIn(ace.Sid)))
                    {
                        rows.Add(Row(ace.Sid, ace, DelegationEntryClass.InheritedFromAbove) with
                        {
                            Source = rootSources.GetValueOrDefault(position),
                        });
                    }

                    continue;
                }

                var settings = ManagedSettingRules.Evaluate(ace, kind, head, managerSid);
                var entryClass = settings.Count > 0 ? DelegationEntryClass.ManagedSetting
                    : structural is not null && _defaults.TryGetValue(structural, out var defaults)
                        && DefaultAccessRules.MatchesSchemaDefault(defaults, ace, summary.Owner, creator) ? DelegationEntryClass.SchemaDefault
                    : ace.IsAllow && _domain.IsProvisioningTrustee(dn, ace.Sid) ? DelegationEntryClass.Provisioning
                    : ace.IsAllow && IsBuiltIn(ace.Sid) ? DelegationEntryClass.BuiltInTrustee
                    : DelegationEntryClass.Delegation;
                if (entryClass != DelegationEntryClass.Delegation && !_request.IncludeDefaults)
                {
                    continue;
                }

                rows.Add(Row(ace.Sid, ace, entryClass) with
                {
                    Settings = settings,
                    // A GPO's permissions have a second copy on its SYSVOL folder, which a removal here would not change.
                    Removable = entryClass == DelegationEntryClass.Delegation && !gpo && IsRemovable(ace),
                });
            }

            DelegationEntry Row(string sid, SecurityDescriptorAce? ace, DelegationEntryClass entryClass) => new()
            {
                ObjectDn = dn,
                ObjectName = name,
                ObjectKind = rowKind,
                TrusteeSid = sid,
                Ace = ace,
                Class = entryClass,
                IsTier0 = tier0,
            };
        }

        /// <summary>An explicit entry the pipeline can name exactly: allow or deny without condition, and no other flags.</summary>
        private static bool IsRemovable(SecurityDescriptorAce ace) =>
            (ace.Flags & ~AceSpec.AllowedFlags) == 0 && ace.Mask != 0 && AceSpec.FromAce(ace) is { } spec && AceSpec.IsValidSid(spec.TrusteeSid);

        private static string? StructuralClass(DirectoryObject obj) => obj.GetStrings(Attr.ObjectClass).LastOrDefault();
    }
}
