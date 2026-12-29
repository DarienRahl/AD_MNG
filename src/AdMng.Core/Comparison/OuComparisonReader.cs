using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Reports;

namespace AdMng.Core.Comparison;

/// <summary>
/// Compares the users, computers, groups, contacts and OUs of two containers of one domain (docs/dev/p4-compare.md 3).
/// One paged search per base: A is read first and indexed, then B streams and each of its objects is matched at once.
/// Objects are matched by their RDNs below the base (the sub-OU path and the name) and their kind, all ignoring letter
/// case. Only reads; nothing is kept after the enumeration ends.
/// </summary>
public static class OuComparisonReader
{
    private const ExtractionObjectTypes Types = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers
        | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    /// <summary>Why the two bases of the request cannot be compared, or null. Reads nothing.</summary>
    public static OuComparisonRefusal? Check(IDirectoryReader reader, OuComparisonRequest request)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(request);
        DistinguishedName a;
        DistinguishedName b;
        try
        {
            a = ReportReads.CheckBase(reader, request.BaseDnA);
            b = ReportReads.CheckBase(reader, request.BaseDnB);
        }
        catch (ArgumentException)
        {
            return OuComparisonRefusal.OutsideDomain;
        }

        if (a.Equals(b))
        {
            return OuComparisonRefusal.SameBase;
        }

        return request.IncludeSubOus && (a.IsDescendantOf(b) || b.IsDescendantOf(a)) ? OuComparisonRefusal.NestedBases : null;
    }

    /// <summary>
    /// The rows of the comparison. A row of B comes as its object is read; a matched object whose <c>member</c> or
    /// <c>memberOf</c> came only in part (more values than the DC returns at once) is completed and compared after B's
    /// search has ended; the rows of objects only in A come last. An object that is gone when its values are read is left
    /// out. A stopped or failed read throws: no "only in A" row is returned then, because B may not have been read to the
    /// end.
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="request">The bases, the scope, the attributes and the page size.</param>
    /// <param name="progress">The numbers of objects read from A and B: after each page and at the end of each search.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="ArgumentException">
    /// Refused before any search: <see cref="Check"/> refuses the bases, or an attribute is not one of
    /// <see cref="OuComparisonAttributes"/>, or the page size is not positive.
    /// </exception>
    /// <exception cref="DirectoryException">A read failed (e.g. a base does not exist).</exception>
    public static IAsyncEnumerable<OuComparisonRow> ReadAsync(
        IDirectoryReader reader,
        OuComparisonRequest request,
        IProgress<OuComparisonProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Attributes, nameof(request));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.PageSize, nameof(request));
        if (Check(reader, request) is { } refusal)
        {
            throw new ArgumentException($"The bases cannot be compared: {refusal}.", nameof(request));
        }

        if (!request.Attributes.All(OuComparisonAttributes.IsKnown))
        {
            throw new ArgumentException("An attribute that the comparison of OUs does not know.", nameof(request));
        }

        var attributes = OuComparisonAttributes.Normalize(request.Attributes);
        return ReadCoreAsync(reader, request, attributes, progress, cancellationToken);
    }

    private static async IAsyncEnumerable<OuComparisonRow> ReadCoreAsync(
        IDirectoryReader reader,
        OuComparisonRequest request,
        IReadOnlyList<string> attributes,
        IProgress<OuComparisonProgress>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var baseA = DistinguishedName.Parse(request.BaseDnA);
        var baseB = DistinguishedName.Parse(request.BaseDnB);
        var filter = LdapFilter.Or(
            ExtractionReader.TypeFilter(Types, enabledOnly: false),
            ObjectKind.OrganizationalUnit.ToLdapFilter());

        // All of A, in the order read, and by match key.
        var inA = new List<SideA>();
        var byKey = new Dictionary<MatchKey, SideA>();
        var readA = 0;
        await foreach (var obj in reader.SearchAsync(Search(request.BaseDnA), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Place.Of(obj, baseA) is not { } place)
            {
                continue;
            }

            var entry = new SideA(obj, place);
            inA.Add(entry);
            byKey.TryAdd(place.Key, entry);
            if (++readA % request.PageSize == 0)
            {
                progress?.Report(new OuComparisonProgress(readA, 0));
            }
        }

        progress?.Report(new OuComparisonProgress(readA, 0));

        // B streams. Pairs with a partial value wait until the search has ended.
        var held = new List<(SideA A, DirectoryObject B, Place Place)>();
        var readB = 0;
        await foreach (var obj in reader.SearchAsync(Search(request.BaseDnB), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Place.Of(obj, baseB) is not { } place)
            {
                continue;
            }

            if (++readB % request.PageSize == 0)
            {
                progress?.Report(new OuComparisonProgress(readA, readB));
            }

            if (!byKey.TryGetValue(place.Key, out var a) || a.IsUsed)
            {
                yield return OnlyB(obj, place);
                continue;
            }

            a.IsUsed = true;
            if (IsPartial(a.Object, attributes) || IsPartial(obj, attributes))
            {
                held.Add((a, obj, place));
            }
            else
            {
                yield return Matched(reader, a, obj, attributes);
            }
        }

        progress?.Report(new OuComparisonProgress(readA, readB));

        foreach (var (a, b, place) in held)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var completeA = await CompleteAsync(reader, a.Object, attributes, cancellationToken).ConfigureAwait(false);
            var completeB = await CompleteAsync(reader, b, attributes, cancellationToken).ConfigureAwait(false);
            if (completeB is null)
            {
                // B was deleted: A, if it is still there, is only in A.
                a.IsUsed = completeA is null;
            }
            else if (completeA is null)
            {
                yield return OnlyB(completeB, place);
            }
            else
            {
                a.Object = completeA;
                yield return Matched(reader, a, completeB, attributes);
            }
        }

        foreach (var a in inA.Where(a => !a.IsUsed))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new OuComparisonRow
            {
                State = OuComparisonState.OnlyA,
                Kind = a.Place.Key.Kind,
                Name = a.Place.Name,
                SubPath = a.Place.SubPath,
                DistinguishedNameA = a.Object.DistinguishedName,
            };
        }

        cancellationToken.ThrowIfCancellationRequested();

        DirectorySearch Search(string baseDn) => new()
        {
            BaseDn = baseDn,
            Scope = request.IncludeSubOus ? SearchScope.Subtree : SearchScope.OneLevel,
            Filter = filter,
            Attributes = [Attr.ObjectClass, .. attributes],
            PageSize = request.PageSize,
        };
    }

    private static OuComparisonRow OnlyB(DirectoryObject obj, Place place) => new()
    {
        State = OuComparisonState.OnlyB,
        Kind = place.Key.Kind,
        Name = place.Name,
        SubPath = place.SubPath,
        DistinguishedNameB = obj.DistinguishedName,
    };

    private static OuComparisonRow Matched(IDirectoryReader reader, SideA a, DirectoryObject b, IReadOnlyList<string> attributes)
    {
        var snapshotA = new ObjectSnapshot(a.Object, reader.Info, reader.Schema);
        var snapshotB = new ObjectSnapshot(b, reader.Info, reader.Schema);
        IReadOnlyList<AttributeComparison> differences =
            [.. ObjectDiffer.CompareAttributes(snapshotA, snapshotB, attributes).Where(c => c.IsDifference)];
        return new OuComparisonRow
        {
            State = differences.Count > 0 ? OuComparisonState.Different : OuComparisonState.Same,
            Kind = a.Place.Key.Kind,
            Name = a.Place.Name,
            SubPath = a.Place.SubPath,
            DistinguishedNameA = a.Object.DistinguishedName,
            DistinguishedNameB = b.DistinguishedName,
            Differences = differences,
        };
    }

    /// <summary>True when a compared attribute has more values than the DC returned with the object.</summary>
    private static bool IsPartial(DirectoryObject obj, IReadOnlyList<string> attributes) =>
        attributes.Any(name => obj.TryGet(name, out var values) && ReportReads.IsPartial(values));

    /// <summary>The object with all values of its partial compared attributes; null when the object is gone by now.</summary>
    private static async Task<DirectoryObject?> CompleteAsync(
        IDirectoryReader reader, DirectoryObject obj, IReadOnlyList<string> attributes, CancellationToken cancellationToken)
    {
        var completed = new List<AttributeValues>();
        try
        {
            foreach (var name in attributes)
            {
                if (!obj.TryGet(name, out var values) || !ReportReads.IsPartial(values))
                {
                    continue;
                }

                var all = new List<object>();
                await foreach (var value in reader.GetAllValuesAsync(obj.DistinguishedName, name, cancellationToken).ConfigureAwait(false))
                {
                    all.Add(value);
                }

                completed.Add(new AttributeValues(name, all));
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return null;
        }

        return completed.Count == 0 ? obj : obj.With(completed);
    }

    /// <summary>The RDNs below the base in upper case (unique among the objects of a side) and the kind.</summary>
    private readonly record struct MatchKey(string RelativeDn, ObjectKind Kind);

    /// <summary>Where an object stands below its base.</summary>
    private sealed record Place(MatchKey Key, string Name, string SubPath)
    {
        /// <summary>Null for the base itself (and for anything not below it, which a search does not return).</summary>
        public static Place? Of(DirectoryObject obj, DistinguishedName baseDn)
        {
            var dn = obj.Dn;
            if (!dn.IsDescendantOf(baseDn))
            {
                return null;
            }

            var below = dn.Rdns.Take(dn.Rdns.Count - baseDn.Rdns.Count).ToList();
            var key = new MatchKey(string.Join(',', below.Select(r => r.ToString())).ToUpperInvariant(), obj.Kind);
            var subPath = string.Join('/', below.Skip(1).Reverse().Select(r => r.Value.Replace("/", "\\/", StringComparison.Ordinal)));
            return new Place(key, below[0].Value, subPath);
        }
    }

    /// <summary>An object of side A; <see cref="IsUsed"/> once an object of B took it (or it turned out to be gone).</summary>
    private sealed class SideA(DirectoryObject obj, Place place)
    {
        public DirectoryObject Object { get; set; } = obj;

        public Place Place { get; } = place;

        public bool IsUsed { get; set; }
    }
}
