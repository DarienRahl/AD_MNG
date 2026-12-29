using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PasteList;

namespace AdMng.Core.Reports;

/// <summary>
/// Users, computers, groups and contacts per OU and container, directly and with all sub-containers
/// (docs/dev/p4-reports.md 3.2). The objects are counted as the pages arrive and dropped; only the tallies per parent are
/// kept. Disabled accounts are counted. Nothing is written.
/// </summary>
public static class ContainerCountReader
{
    private const ExtractionObjectTypes AllTypes =
        ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    /// <summary>
    /// The rows in tree order (a container before what is in it, names in culture order): the base, every OU under it and
    /// every other container that holds counted objects or is above such a row.
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="baseDn">The domain or a container of it.</param>
    /// <param name="pageSize">LDAP page size.</param>
    /// <param name="progress">The number of objects counted so far.</param>
    /// <param name="cancellationToken">Stops the read; there is no result then (partial numbers are wrong numbers).</param>
    /// <exception cref="ArgumentException">Refused before any search: the base is not in the domain of the connection.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<IReadOnlyList<ContainerCount>> ReadAsync(
        IDirectoryReader reader, string baseDn, int pageSize, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var root = ReportReads.CheckBase(reader, baseDn);

        // The OUs first, so that empty ones get a row too.
        var organizationalUnits = new HashSet<DistinguishedName>();
        await foreach (var ou in reader.SearchAsync(Search(ObjectKind.OrganizationalUnit.ToLdapFilter(), []), cancellationToken).ConfigureAwait(false))
        {
            organizationalUnits.Add(ou.Dn);
        }

        var direct = new Dictionary<DistinguishedName, ObjectTally>();
        var objects = 0;
        var filter = ExtractionReader.TypeFilter(AllTypes, enabledOnly: false);
        await foreach (var obj in reader.SearchAsync(Search(filter, [Attr.ObjectClass]), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!obj.Dn.IsDescendantOf(root) || obj.Dn.Parent is not { } parent)
            {
                continue;
            }

            direct[parent] = direct.GetValueOrDefault(parent).With(BasketItem.TypeOf(obj.Kind));
            if (++objects % pageSize == 0)
            {
                progress?.Report(objects);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(objects);
        return Rows(root, organizationalUnits, direct);

        DirectorySearch Search(string searchFilter, IReadOnlyList<string> attributes) => new()
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = searchFilter,
            Attributes = attributes,
            PageSize = pageSize,
        };
    }

    private static List<ContainerCount> Rows(
        DistinguishedName root, HashSet<DistinguishedName> organizationalUnits, Dictionary<DistinguishedName, ObjectTally> direct)
    {
        // A row for the base, the OUs, the parents of counted objects and every container between them and the base.
        var children = new Dictionary<DistinguishedName, List<DistinguishedName>>();
        var rows = new HashSet<DistinguishedName> { root };
        foreach (var dn in organizationalUnits.Concat(direct.Keys))
        {
            for (var current = dn; current.IsDescendantOf(root) && rows.Add(current); current = current.Parent!)
            {
                if (!children.TryGetValue(current.Parent!, out var list))
                {
                    children[current.Parent!] = list = [];
                }

                list.Add(current);
            }
        }

        var order = new List<DistinguishedName>(rows.Count);
        var pending = new Stack<DistinguishedName>([root]);
        while (pending.TryPop(out var dn))
        {
            order.Add(dn);
            if (children.TryGetValue(dn, out var list))
            {
                // Pushed in reverse so that the first name is taken first.
                foreach (var child in list
                    .OrderByDescending(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ThenByDescending(c => c.ToString(), StringComparer.Ordinal))
                {
                    pending.Push(child);
                }
            }
        }

        // Children come after their parent, so going back adds each container to its parent once it is complete.
        var totals = new Dictionary<DistinguishedName, ObjectTally>();
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var dn = order[i];
            var total = totals.GetValueOrDefault(dn) + direct.GetValueOrDefault(dn);
            totals[dn] = total;
            if (dn != root)
            {
                totals[dn.Parent!] = totals.GetValueOrDefault(dn.Parent!) + total;
            }
        }

        return
        [
            .. order.Select(dn => new ContainerCount
            {
                DistinguishedName = dn.ToString(),
                IsOrganizationalUnit = organizationalUnits.Contains(dn),
                Depth = dn.Rdns.Count - root.Rdns.Count,
                Direct = direct.GetValueOrDefault(dn),
                WithSubcontainers = totals.GetValueOrDefault(dn),
            }),
        ];
    }
}
