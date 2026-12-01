using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// Resolves key values to directory objects with as few requests as possible (extracted from the CSV import planner for
/// the value planner, docs/dev/phase3-card-assignment.md D13): batched OR-filter searches of at most
/// <see cref="PlanValidation.LookupBatchSize"/> keys (objectGUID keys as binary filters), distinguishedName keys by direct
/// reads.
/// </summary>
internal sealed class ObjectKeyResolver
{
    private readonly PlanningContext _context;
    private readonly string _keyAttribute;
    private readonly ObjectKind? _kind;
    private readonly string? _searchBaseDn;
    private readonly IReadOnlyList<string> _attributes;
    private readonly Dictionary<string, List<DirectoryObject>> _matches = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ValidationIssue> _errors = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="context">The planning run.</param>
    /// <param name="keyAttribute">The attribute the keys are matched against.</param>
    /// <param name="kind">Restricts the lookups to one object kind (null: any).</param>
    /// <param name="searchBaseDn">Where to look the keys up (null: the domain).</param>
    /// <param name="attributes">The attributes read for every match.</param>
    public ObjectKeyResolver(PlanningContext context, string keyAttribute, ObjectKind? kind, string? searchBaseDn, IReadOnlyList<string> attributes)
    {
        _context = context;
        _keyAttribute = keyAttribute;
        _kind = kind;
        _searchBaseDn = searchBaseDn;
        _attributes = attributes;
    }

    private bool IsDnKey => string.Equals(_keyAttribute, Attr.DistinguishedName, StringComparison.OrdinalIgnoreCase);

    private bool IsGuidKey => string.Equals(_keyAttribute, Attr.ObjectGuid, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<DirectoryObject> GetMatches(string key) => _matches.TryGetValue(Normalize(key), out var list) ? list : [];

    public ValidationIssue? GetError(string key) => _errors.GetValueOrDefault(Normalize(key));

    public async Task ResolveAsync(IEnumerable<string> rawKeys)
    {
        var keys = new List<string>();
        foreach (var raw in rawKeys)
        {
            if (IsGuidKey && !Guid.TryParse(raw, out _))
            {
                _errors[raw] = PlanValidation.Error(IssueCodes.InvalidValue, $"'{raw}' is not a valid GUID.");
                continue;
            }

            if (IsDnKey && (!DistinguishedName.TryParse(raw, out var dn) || dn.IsRoot))
            {
                _errors[raw] = PlanValidation.Error(IssueCodes.InvalidValue, $"'{raw}' is not a valid distinguished name.");
                continue;
            }

            var key = Normalize(raw);
            if (!_matches.ContainsKey(key))
            {
                _matches[key] = [];
                keys.Add(key);
            }
        }

        if (IsDnKey)
        {
            await ResolveByDnAsync(keys).ConfigureAwait(false);
            return;
        }

        foreach (var chunk in keys.Chunk(PlanValidation.LookupBatchSize))
        {
            await SearchChunkAsync(chunk).ConfigureAwait(false);
        }
    }

    /// <summary>GUID keys are normalized to the "D" format; DN keys to their RFC 4514 form; others are kept.</summary>
    private string Normalize(string key)
    {
        if (IsGuidKey && Guid.TryParse(key, out var guid))
        {
            return guid.ToString("D");
        }

        return IsDnKey ? PlanningContext.Key(key) : key;
    }

    /// <summary>
    /// DN keys are read directly, but match only what a search would match: objects in the search base (default:
    /// the domain) of the requested kind. Other DNs become <see cref="IssueCodes.NotFound"/> row errors.
    /// </summary>
    private async Task ResolveByDnAsync(IReadOnlyList<string> keys)
    {
        var baseDn = _searchBaseDn ?? _context.Session.Info.DefaultNamingContext;
        if (!DistinguishedName.TryParse(baseDn, out var searchBase))
        {
            throw new ArgumentException($"The search base '{baseDn}' is not a valid distinguished name.", nameof(keys));
        }

        var inBase = new List<string>();
        foreach (var key in keys)
        {
            var dn = DistinguishedName.Parse(key);
            if (dn == searchBase || dn.IsDescendantOf(searchBase))
            {
                inBase.Add(key);
            }
            else
            {
                _errors[key] = PlanValidation.Error(IssueCodes.NotFound, $"'{key}' is outside the search base '{searchBase}'.");
            }
        }

        var results = new DirectoryObject?[inBase.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, inBase.Count),
            new ParallelOptions { MaxDegreeOfParallelism = _context.MaxDegreeOfParallelism, CancellationToken = _context.CancellationToken },
            async (index, token) =>
            {
                results[index] = await _context.Session.GetAsync(inBase[index], _attributes, token).ConfigureAwait(false);
            }).ConfigureAwait(false);

        for (var i = 0; i < inBase.Count; i++)
        {
            if (results[i] is not { } found)
            {
                continue;
            }

            if (MatchesKind(found))
            {
                _matches[inBase[i]].Add(found);
            }
            else
            {
                _errors[inBase[i]] = PlanValidation.Error(IssueCodes.NotFound, $"'{inBase[i]}' is not an object of the kind {_kind}.");
            }
        }
    }

    private async Task SearchChunkAsync(IReadOnlyList<string> chunk)
    {
        var keyFilter = IsGuidKey
            ? LdapFilter.Or(chunk.Select(k => LdapFilter.EqualGuid(Attr.ObjectGuid, Guid.Parse(k))))
            : LdapFilter.Or(chunk.Select(k => LdapFilter.Equal(_keyAttribute, k)));
        var search = new DirectorySearch
        {
            BaseDn = _searchBaseDn ?? _context.Session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = _kind is { } kind ? LdapFilter.And(kind.ToLdapFilter(), keyFilter) : keyFilter,
            Attributes = _attributes,
        };

        await foreach (var found in _context.Session.SearchAsync(search, _context.CancellationToken).ConfigureAwait(false))
        {
            foreach (var key in KeysOf(found))
            {
                if (_matches.TryGetValue(key, out var list) && !list.Any(o => DistinguishedName.AreEqual(o.DistinguishedName, found.DistinguishedName)))
                {
                    list.Add(found);
                }
            }
        }
    }

    private IEnumerable<string> KeysOf(DirectoryObject found)
    {
        if (IsGuidKey)
        {
            return found.ObjectGuid is { } guid ? [guid.ToString("D")] : [];
        }

        return found.GetStrings(_keyAttribute);
    }

    private bool MatchesKind(DirectoryObject found) => _kind switch
    {
        null => true,
        ObjectKind.User => found.Kind is ObjectKind.User or ObjectKind.InetOrgPerson,
        var kind => found.Kind == kind,
    };
}
