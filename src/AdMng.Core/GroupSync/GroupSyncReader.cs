using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.GroupSync;

/// <summary>
/// Reads the group, its current direct members and the objects of a query from the session's domain controller
/// (docs/dev/p3-group-sync.md 4, 5 and 8). Every filter and DN goes through <see cref="LdapFilter"/>; nothing is written and
/// nothing is kept. A read that fails or is stopped throws, so there is never half a result.
/// </summary>
public static class GroupSyncReader
{
    private static readonly string[] GroupAttributes =
    [
        Attr.ObjectClass, Attr.ObjectGuid, Attr.ObjectSid, Attr.SamAccountName, Attr.Name, Attr.AdminCount,
    ];

    /// <summary>
    /// The group at <paramref name="groupDn"/> with its privilege, or null when there is no such group in the session's domain
    /// (nothing, another object, a DN of another domain or an unreadable <c>objectGUID</c>).
    /// </summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<GroupSyncTarget?> ReadTargetAsync(IDirectoryReader reader, string groupDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(groupDn);
        if (!Dn.TryParse(groupDn, out var dn) || dn.IsRoot || !IsInDomain(reader, dn))
        {
            return null;
        }

        var group = await reader.GetAsync(groupDn, GroupAttributes, cancellationToken).ConfigureAwait(false);
        if (group is not { Kind: ObjectKind.Group, ObjectGuid: { } id })
        {
            return null;
        }

        return new GroupSyncTarget
        {
            DistinguishedName = group.DistinguishedName,
            ObjectGuid = id,
            Name = group.Name,
            LogonName = group.GetString(Attr.SamAccountName),
            Sid = group.ObjectSid,
            Privilege = await ReadPrivilegeAsync(reader, group, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// The current direct members: all values of <c>member</c> (ranged retrieval), and one paged search of the domain for the
    /// objects that list the group in <c>memberOf</c> or have it as their primary group. A value of <c>member</c> the search did
    /// not return is classed by its DN.
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="target">The group.</param>
    /// <param name="pageSize">The page size of the search (<c>AppSettings.PageSize</c>).</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<IReadOnlyList<GroupSyncMember>> ReadMembersAsync(
        IDirectoryReader reader,
        GroupSyncTarget target,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var values = new List<string>();
        await foreach (var value in reader.GetAllValuesAsync(target.DistinguishedName, Attr.Member, cancellationToken).ConfigureAwait(false))
        {
            values.Add(value);
        }

        var domain = Dn.Parse(reader.Info.DefaultNamingContext);
        var foreignPrincipals = domain.Child("CN", "ForeignSecurityPrincipals");

        // primaryGroupID is a RID of the domain: a group of CN=Builtin (S-1-5-32-…) is nobody's primary group.
        var rid = DomainSidOf(target.Sid) is null ? null : AdConvert.GetRid(target.Sid);
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = GroupMemberFilter.Build(target.DistinguishedName, rid, nested: false),
            Attributes = BasketItem.ReadAttributes(reader.Schema, Attr.PrimaryGroupId, Attr.IsCriticalSystemObject, Attr.ObjectSid),
            PageSize = pageSize,
        };
        var members = new List<GroupSyncMember>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(Dn.KeyOf(obj.DistinguishedName)))
            {
                continue;
            }

            var item = BasketItem.From(obj);
            var primary = rid is not null && obj.GetInt64(Attr.PrimaryGroupId) == rid;
            members.Add(new GroupSyncMember
            {
                DistinguishedName = obj.DistinguishedName,
                Item = item,
                ThroughPrimaryGroup = primary,
                KeepReason = primary ? GroupSyncKeepReason.PrimaryGroup : ReasonOfObject(obj, item, domain, foreignPrincipals),
            });
        }

        foreach (var value in values)
        {
            if (seen.Add(Dn.KeyOf(value)))
            {
                members.Add(new GroupSyncMember
                {
                    DistinguishedName = value,
                    KeepReason = ReasonOfDn(value, domain, foreignPrincipals) ?? GroupSyncKeepReason.Unreadable,
                });
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return members;
    }

    /// <summary>
    /// The objects of a query source (<see cref="ExtractionSource.Query"/>: a container or a saved view), each once. The
    /// request's columns are not read. Set <see cref="ExtractionRequest.EnabledOnly"/> to false and no advanced-view condition in
    /// <see cref="ExtractionRequest.ExtraFilter"/>: a member that is hidden must not look unwanted.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Refused before any search: no query source, no object type, a base outside the session's domain (a child domain is another
    /// domain), or a condition that reads a secret or confidential attribute (<see cref="ReadsSecretAttribute"/>).
    /// </exception>
    /// <exception cref="DirectoryException">A search failed, or an object has no readable <c>objectGUID</c>.</exception>
    public static async Task<IReadOnlyList<BasketItem>> ReadQueryAsync(
        IDirectoryReader reader,
        ExtractionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Source is not ExtractionSource.Query query)
        {
            throw new ArgumentException("The wanted members come from a query source.", nameof(request));
        }

        if (request.Types == ExtractionObjectTypes.None || (request.Types & ~ListLookupOptions.AllTypes) != 0)
        {
            throw new ArgumentException("At least one known object type is required.", nameof(request));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.PageSize, nameof(request));
        if (!Dn.TryParse(query.BaseDn, out var baseDn) || !IsInDomain(reader, baseDn))
        {
            throw new ArgumentException("The search base is not in the domain of the session.", nameof(request));
        }

        if (ReadsSecretAttribute(request, reader.Schema))
        {
            throw new ArgumentException("A condition reads a secret or confidential attribute.", nameof(request));
        }

        var checkAttributes = request.ClientCheck is null ? [] : request.ClientCheckAttributes;
        string[] attributes = [.. BasketItem.ReadAttributes(reader.Schema).Concat(checkAttributes).Distinct(StringComparer.OrdinalIgnoreCase)];
        var items = new List<BasketItem>();
        var seen = new HashSet<Guid>();
        await foreach (var obj in ExtractionReader.ObjectsAsync(reader, request, attributes, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.ClientCheck is { } check && !check(obj))
            {
                continue;
            }

            // Leaving it out would make a member look unwanted: a result with a hole in it is no result.
            var item = BasketItem.From(obj)
                ?? throw new DirectoryException(DirectoryErrorKind.AccessDenied, "An object of the query has no readable objectGUID.");
            if (seen.Add(item.Id))
            {
                items.Add(item);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return items;
    }

    /// <summary>
    /// A condition of the request reads a secret or confidential attribute, in the server filter
    /// (<see cref="ExtractionRequest.ExtraFilter"/>: typed, saved view and saved filters) or in the client check. Without the
    /// right to read such an attribute the domain controller gives fewer objects without an error, and the members that are
    /// missing from the result would look unwanted.
    /// </summary>
    /// <param name="request">The request of a query source.</param>
    /// <param name="schema">The schema of the domain (which attributes are confidential).</param>
    public static bool ReadsSecretAttribute(ExtractionRequest request, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(schema);
        IEnumerable<string> names = request.ClientCheck is null ? [] : request.ClientCheckAttributes;
        if (request.ExtraFilter is { } filter)
        {
            names = names.Concat(LdapFilter.NamedAttributes(filter));
        }

        return names.Any(a => SecretAttributes.IsSecret(a, schema));
    }

    private static async Task<GroupSyncPrivilege> ReadPrivilegeAsync(IDirectoryReader reader, DirectoryObject group, CancellationToken cancellationToken)
    {
        var domainSid = DomainSidOf(group.ObjectSid);
        if (domainSid is null)
        {
            var head = await reader.GetAsync(reader.Info.DefaultNamingContext, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
            domainSid = head?.ObjectSid;
        }

        // Without the forest root's SID (a child domain) the root-only RIDs are accepted in any domain.
        var rootDomainSid = reader.Info.RootDomainNamingContext is { } root && Dn.AreEqual(root, reader.Info.DefaultNamingContext) ? domainSid : null;
        var matches = new List<(PrivilegedGroupDefinition Definition, string? Through)>();
        Add(group, null);

        // The groups that contain the target, however deep.
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(ObjectKind.Group.ToLdapFilter(), LdapFilter.InChain(Attr.Member, group.DistinguishedName)),
            Attributes = [Attr.ObjectClass, Attr.ObjectSid, Attr.SamAccountName, Attr.Name],
        };
        await foreach (var container in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (!Dn.AreEqual(container.DistinguishedName, group.DistinguishedName))
            {
                Add(container, container.Name);
            }
        }

        // The highest right; among equals the group itself first, then by name.
        var best = matches
            .OrderByDescending(m => m.Definition.DefaultLevel)
            .ThenBy(m => m.Through is not null)
            .ThenBy(m => m.Through, StringComparer.OrdinalIgnoreCase)
            .Take(1)
            .ToList();
        var adminCount = group.IsProtectedByAdminSdHolder;
        var high = best is [{ Definition.DefaultLevel: >= PrivilegeLevel.High }];
        return new GroupSyncPrivilege
        {
            Level = adminCount || high ? GroupSyncPrivilegeLevel.Privileged
                : best.Count > 0 ? GroupSyncPrivilegeLevel.Sensitive
                : GroupSyncPrivilegeLevel.None,
            CatalogId = best.Count > 0 ? best[0].Definition.Id : null,
            ThroughGroup = best.Count > 0 ? best[0].Through : null,
            AdminCount = adminCount,
        };

        void Add(DirectoryObject candidate, string? through)
        {
            if (PrivilegedGroupCatalog.Match(candidate.ObjectSid, candidate.GetString(Attr.SamAccountName), domainSid, rootDomainSid) is { } definition)
            {
                matches.Add((definition, through));
            }
        }
    }

    /// <summary>The domain SID of a SID of the domain (S-1-5-21-…-RID); null for any other.</summary>
    private static string? DomainSidOf(string? sid)
    {
        var dash = sid?.LastIndexOf('-') ?? -1;
        var prefix = dash > 0 ? sid![..dash] : null;
        return PrivilegedGroupCatalog.IsDomainSid(prefix) ? prefix : null;
    }

    private static bool IsInDomain(IDirectoryReader reader, Dn dn) => dn.DomainComponent.Equals(Dn.Parse(reader.Info.DefaultNamingContext));

    /// <summary>Another domain or a foreign security principal, by the DN alone.</summary>
    private static GroupSyncKeepReason? ReasonOfDn(string dn, Dn domain, Dn foreignPrincipals)
    {
        if (!Dn.TryParse(dn, out var parsed))
        {
            return null;
        }

        return !parsed.DomainComponent.Equals(domain) ? GroupSyncKeepReason.OtherDomain
            : parsed.IsDescendantOf(foreignPrincipals) ? GroupSyncKeepReason.ForeignSecurityPrincipal
            : null;
    }

    /// <summary>The reason of an object that was read, in the order of precedence; null when it can be removed.</summary>
    private static GroupSyncKeepReason? ReasonOfObject(DirectoryObject obj, BasketItem? item, Dn domain, Dn foreignPrincipals)
    {
        if (ReasonOfDn(obj.DistinguishedName, domain, foreignPrincipals) is { } reason)
        {
            return reason;
        }

        if (obj.Kind == ObjectKind.ForeignSecurityPrincipal)
        {
            return GroupSyncKeepReason.ForeignSecurityPrincipal;
        }

        if (item is null)
        {
            return GroupSyncKeepReason.Unreadable;
        }

        return obj.GetBoolean(Attr.IsCriticalSystemObject) == true || PlanValidation.IsProtectedAccount(obj)
            ? GroupSyncKeepReason.Protected
            : null;
    }
}
