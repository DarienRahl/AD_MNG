using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// The checks of the rarer ADUC tabs (docs/dev/p6-aduc-tabs.md 3.2 and 3.3), shared by the change planner and the CSV import
/// planner next to the uniqueness check: warnings only, so they never stop a change.
/// </summary>
internal static class RareTabValidation
{
    public static async Task ValidateAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        await WarnAboutReplicationPolicyAsync(context, drafts).ConfigureAwait(false);
        if (context.Options.CheckUniqueness)
        {
            await WarnAboutDuplicateUnixNumbersAsync(context, drafts).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A written <c>uidNumber</c>, or the <c>gidNumber</c> of a group, that is held by another object or written to several
    /// objects of the plan. A user's <c>gidNumber</c> repeats by design.
    /// </summary>
    private static async Task WarnAboutDuplicateUnixNumbersAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        var uids = Claims(drafts, Attr.UidNumber, _ => true);
        var gids = Claims(drafts, Attr.GidNumber, d => d.Kind == ObjectKind.Group);

        var accounts = LdapFilter.Or(
            LdapFilter.Equal(Attr.ObjectCategory, "person"),
            LdapFilter.Equal(Attr.ObjectCategory, ObjectClasses.Computer));
        await CheckAsync(context, Attr.UidNumber, accounts, uids).ConfigureAwait(false);
        await CheckAsync(context, Attr.GidNumber, LdapFilter.Equal(Attr.ObjectCategory, ObjectClasses.Group), gids).ConfigureAwait(false);
    }

    /// <summary>The numbers written to <paramref name="attribute"/> and the drafts that write each.</summary>
    private static Dictionary<int, List<ObjectPlanDraft>> Claims(
        IReadOnlyList<ObjectPlanDraft> drafts,
        string attribute,
        Func<ObjectPlanDraft, bool> applies)
    {
        var claims = new Dictionary<int, List<ObjectPlanDraft>>();
        foreach (var draft in drafts.Where(d => d.Current is not null && applies(d)))
        {
            foreach (var change in draft.AttributeChanges)
            {
                if (!string.Equals(change.Attribute, attribute, StringComparison.OrdinalIgnoreCase)
                    || change.Kind is not (AttributeChangeKind.Replace or AttributeChangeKind.AddValues))
                {
                    continue;
                }

                foreach (var value in change.NewValues)
                {
                    if (!UnixIdRules.TryParse(value, out var number))
                    {
                        continue;
                    }

                    if (!claims.TryGetValue(number, out var claimants))
                    {
                        claims[number] = claimants = [];
                    }

                    if (!claimants.Contains(draft))
                    {
                        claimants.Add(draft);
                    }
                }
            }
        }

        return claims;
    }

    private static async Task CheckAsync(
        PlanningContext context,
        string attribute,
        string objectFilter,
        Dictionary<int, List<ObjectPlanDraft>> claims)
    {
        foreach (var (number, claimants) in claims.Where(c => c.Value.Count > 1))
        {
            foreach (var draft in claimants)
            {
                draft.AttributeIssues.Add(PlanValidation.Warning(IssueCodes.DuplicateInBatch,
                    $"The value '{number}' of '{attribute}' is assigned to {claimants.Count} objects in this batch.", attribute));
            }
        }

        var reported = new HashSet<(ObjectPlanDraft, int)>();
        foreach (var chunk in claims.Keys.Chunk(PlanValidation.LookupBatchSize))
        {
            var search = new DirectorySearch
            {
                BaseDn = context.Session.Info.DefaultNamingContext,
                Filter = LdapFilter.And(objectFilter, LdapFilter.Or(chunk.Select(n => LdapFilter.Equal(attribute, n)))),
                Attributes = [attribute],
            };
            await foreach (var found in context.Session.SearchAsync(search, context.CancellationToken).ConfigureAwait(false))
            {
                if (found.GetInt32(attribute) is not { } number || !claims.TryGetValue(number, out var claimants))
                {
                    continue;
                }

                foreach (var draft in claimants.Where(d => !DistinguishedName.AreEqual(d.DistinguishedName, found.DistinguishedName)))
                {
                    if (reported.Add((draft, number)))
                    {
                        draft.AttributeIssues.Add(PlanValidation.Warning(IssueCodes.Duplicate,
                            $"The value '{number}' of '{attribute}' is already used by '{found.DistinguishedName}'.", attribute));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Password replication policy: a privileged or broad principal added to the allowed list, a default entry removed from
    /// the deny list. A principal that cannot be read gets no warning (the reference checks report missing objects).
    /// </summary>
    private static async Task WarnAboutReplicationPolicyAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        var principals = new Dictionary<string, DirectoryObject?>(StringComparer.OrdinalIgnoreCase);
        async Task<DirectoryObject?> ReadAsync(string dn)
        {
            var key = PlanningContext.Key(dn);
            if (!principals.TryGetValue(key, out var principal))
            {
                principal = DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot
                    ? await ReadPrincipalAsync(context, dn).ConfigureAwait(false)
                    : null;
                principals[key] = principal;
            }

            return principal;
        }

        foreach (var draft in drafts.Where(d => d.Current is not null))
        {
            foreach (var change in draft.AttributeChanges)
            {
                if (string.Equals(change.Attribute, Attr.RevealOnDemandGroup, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var dn in AddedDns(change))
                    {
                        if (await ReadAsync(dn).ConfigureAwait(false) is { } added
                            && (PasswordReplicationRules.IsPrivileged(added) || PasswordReplicationRules.IsBroad(added)))
                        {
                            draft.AttributeIssues.Add(PlanValidation.Warning(IssueCodes.RodcCachesPrivileged,
                                $"'{added.Name}' is privileged or very broad: its passwords could be cached on the read-only domain controller.",
                                change.Attribute) with { Arguments = [added.Name] });
                        }
                    }
                }
                else if (string.Equals(change.Attribute, Attr.NeverRevealGroup, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var dn in RemovedDns(change))
                    {
                        if (await ReadAsync(dn).ConfigureAwait(false) is { } removed && PasswordReplicationRules.IsDefaultDeny(removed))
                        {
                            draft.AttributeIssues.Add(PlanValidation.Warning(IssueCodes.RodcDenyRemoved,
                                $"'{removed.Name}' is a default entry of the deny list: without it its passwords may be cached on the read-only domain controller.",
                                change.Attribute) with { Arguments = [removed.Name] });
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Null when the principal cannot be read (deleted, another domain, no right): only a warning depends on it, so the
    /// change itself - taking such an entry off a list above all - goes ahead.
    /// </summary>
    private static async Task<DirectoryObject?> ReadPrincipalAsync(PlanningContext context, string distinguishedName)
    {
        try
        {
            return await context.Session.GetAsync(distinguishedName, PasswordReplicationRules.PrincipalAttributes, context.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral
            or DirectoryErrorKind.AccessDenied)
        {
            return null;
        }
    }

    private static IEnumerable<string> AddedDns(AttributeChange change) => change.Kind switch
    {
        AttributeChangeKind.AddValues => change.NewValues,
        AttributeChangeKind.Replace => change.NewValues.Where(n => !change.OldValues.Contains(n, DnStringComparer.Instance)),
        _ => [],
    };

    private static IEnumerable<string> RemovedDns(AttributeChange change) => change.Kind switch
    {
        AttributeChangeKind.RemoveValues => change.NewValues,
        AttributeChangeKind.Replace or AttributeChangeKind.Clear => change.OldValues.Where(o => !change.NewValues.Contains(o, DnStringComparer.Instance)),
        _ => [],
    };
}
