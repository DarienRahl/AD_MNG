using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Cards;

/// <summary>What became of one attribute of a lookup.</summary>
public enum CardSearchState
{
    /// <summary>Searched with at least one form (a thorough read: read in full).</summary>
    Searched,

    /// <summary>The schema of the domain has no such attribute: nothing is searched instead (T6 – the lookup never falls back).</summary>
    NotInSchema,

    /// <summary>A kind no card number is searched in (<see cref="CardAttributeKind.Unsupported"/>).</summary>
    Unsupported,

    /// <summary>A supported kind, but no form of the number fits its characters and length range.</summary>
    NoForm,
}

/// <summary>One attribute of a lookup, how it was searched and with how many equality terms (<em>What was searched</em>, L7).</summary>
/// <param name="Name">The LDAP name (the schema's spelling when the schema has it).</param>
/// <param name="Kind">Its kind (<see cref="CardAttributeKind.Unsupported"/> when not in the schema).</param>
/// <param name="State">Searched or why not.</param>
/// <param name="Terms">The forms sent for it.</param>
public sealed record CardSearchedAttribute(string Name, CardAttributeKind Kind, CardSearchState State, int Terms);

/// <summary>A stored value that means the looked-up card (L6).</summary>
/// <param name="Attribute">The attribute it was found in.</param>
/// <param name="StoredValue">The value as stored (a card value: shown, never logged).</param>
/// <param name="Reading">
/// How the stored value was read (<see cref="CardValueReadings.TokenOf"/>), or <see cref="CardOwnerSearch.ExactReading"/>
/// when the DC returned the entry and no reading confirms it (a matching rule the readings do not model).
/// </param>
/// <param name="Number">The number of the query it matched; null for <see cref="CardOwnerSearch.ExactReading"/>.</param>
public sealed record CardOwnerMatch(string Attribute, string StoredValue, string Reading, CardLookupNumber? Number)
{
    /// <summary>Names the attribute and the reading only (rule 1).</summary>
    public override string ToString() => $"CardOwnerMatch {{ Attribute = {Attribute}, Reading = {Reading} }}";
}

/// <summary>One owner of the looked-up card: the entry as read (L8's attributes, no photo), its name and every match.</summary>
/// <param name="Entry">The person (user, inetOrgPerson or contact) with <see cref="CardOwnerSearch.ResultAttributes"/> and the searched attributes.</param>
/// <param name="Name">displayName, else cn, else the RDN value.</param>
/// <param name="Matches">The stored values that mean the card, in the order of the searched attributes and the numbers.</param>
public sealed record CardOwnerHit(DirectoryObject Entry, string Name, IReadOnlyList<CardOwnerMatch> Matches)
{
    public string DistinguishedName => Entry.DistinguishedName;

    /// <summary>A reading confirms the hit (not only <see cref="CardOwnerSearch.ExactReading"/>).</summary>
    public bool IsConfirmed => Matches.Any(m => m.Reading != CardOwnerSearch.ExactReading);

    /// <summary>Names the kind and the match count only: names, DNs and values are directory data (rule 1).</summary>
    public override string ToString() => $"CardOwnerHit {{ Kind = {Entry.Kind}, Matches = {Matches.Count} }}";
}

/// <summary>The answer of a lookup (L5–L7).</summary>
public sealed record CardOwnerResult
{
    /// <summary>One per owner, sorted by name.</summary>
    public IReadOnlyList<CardOwnerHit> Owners { get; init; } = [];

    /// <summary>The attributes of the request, in its order, each with how it was searched.</summary>
    public IReadOnlyList<CardSearchedAttribute> Attributes { get; init; } = [];

    /// <summary>The forms of the query's numbers (<see cref="CardLookupCandidates.Forms"/>).</summary>
    public int FormCount { get; init; }

    /// <summary>The size limit was reached: at least that many people hold the value (L7, <em>Too many</em>).</summary>
    public bool LimitReached { get; init; }

    /// <summary>The answer of <see cref="CardOwnerSearch.SearchEveryValueAsync"/>.</summary>
    public bool Thorough { get; init; }

    /// <summary>No attribute could be searched (not in the schema, an unsupported kind, no form fits): nothing was asked of the DC.</summary>
    public bool NothingSearched => !Attributes.Any(a => a.State == CardSearchState.Searched);

    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() =>
        $"CardOwnerResult {{ Owners = {Owners.Count}, Attributes = {Attributes.Count}, Forms = {FormCount}, LimitReached = {LimitReached}, Thorough = {Thorough} }}";
}

/// <summary>A lookup: the query and the attributes to search (the walk's attribute first, then up to two more, T8).</summary>
/// <param name="Query">A valid query (<see cref="CardLookupQuery.IsValid"/>).</param>
/// <param name="Attributes">1–<see cref="CardOwnerSearch.MaxAttributes"/> attributes; a repeated name (case ignored) is dropped.</param>
public sealed record CardOwnerSearchRequest(CardLookupQuery Query, IReadOnlyList<string> Attributes)
{
    /// <summary>The card settings' output format: its fixed width adds forms (<see cref="CardLookupCandidates.For"/>).</summary>
    public CardOutputFormat StoredFormat { get; init; } = CardOutputFormat.Default;

    /// <summary>The most entries the search returns (L5: 20).</summary>
    public int SizeLimit { get; init; } = CardOwnerSearch.DefaultSizeLimit;

    /// <summary>Sorts the owners by name (default: the invariant culture, case ignored).</summary>
    public IComparer<string>? NameComparer { get; init; }

    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() => $"CardOwnerSearchRequest {{ {Query}, Attributes = {Attributes.Count}, SizeLimit = {SizeLimit} }}";
}

/// <summary>Progress of a thorough read: the stored values of <paramref name="Attribute"/> read so far.</summary>
public sealed record CardStoredValuesProgress(string Attribute, int Read);

/// <summary>
/// <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md L5–L7, L14): who holds a card, read live from the
/// DC. Only reads: it takes an <see cref="IDirectoryReader"/>, and every call of one lookup goes to that reader (rule 4).
/// </summary>
/// <remarks>
/// <para><see cref="FindAsync"/> sends one subtree search from the default naming context with
/// <c>(&amp;(objectCategory=person)(|&lt;terms&gt;))</c> – the forms of <see cref="CardLookupCandidates"/> each attribute takes,
/// built with <see cref="LdapFilter"/> only (rule 3) – limited to <see cref="CardOwnerSearchRequest.SizeLimit"/> entries.
/// Persons only: users, inetOrgPersons and contacts, never computers (L14). What the DC returned is checked with a
/// <see cref="CardHolderIndex"/> of its own (L6), so the lookup, the walk and the planner read values alike; an entry no
/// reading confirms is still returned, with <see cref="ExactReading"/>.</para>
/// <para><see cref="SearchEveryValueAsync"/> is the thorough search of L7: D12's one presence read per attribute
/// (<see cref="CardHolderIndex.ReadAsync"/>), the numbers looked up in memory and the index dropped at once, then the entry
/// of each owner read with <see cref="IDirectoryReader.GetAsync"/>. Nothing of either is kept or written anywhere (rule 1);
/// <c>thumbnailPhoto</c> is never read here (the window reads photos per hit, L8).</para>
/// </remarks>
public static class CardOwnerSearch
{
    /// <summary>The size limit of a lookup (L5).</summary>
    public const int DefaultSizeLimit = 20;

    /// <summary>The walk's attribute and up to two lookup attributes (T8).</summary>
    public const int MaxAttributes = 3;

    /// <summary>The reading of a match no reading confirms (L6).</summary>
    public const string ExactReading = "exact";

    /// <summary>What a lookup reads of each owner besides the searched attributes (L5, L8): names, organization, account state.</summary>
    public static IReadOnlyList<string> ResultAttributes { get; } =
    [
        Attr.ObjectGuid, Attr.ObjectClass, Attr.DisplayName, Attr.Cn, Attr.Name, Attr.SamAccountName, Attr.UserPrincipalName,
        Attr.Department, Attr.Title, Attr.Company, Attr.Office, Attr.EmployeeId,
        .. AccountStatus.Attributes,
    ];

    /// <summary>The filter of a lookup: <c>(&amp;(objectCategory=person)(|(a=v1)(a=v2)…(b=v1)…))</c>, every value escaped.</summary>
    /// <exception cref="ArgumentException">No term at all.</exception>
    public static string FilterFor(IEnumerable<(string Attribute, IReadOnlyList<string> Values)> terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var equalities = terms.SelectMany(t => t.Values.Select(v => LdapFilter.Equal(t.Attribute, v))).ToList();
        if (equalities.Count == 0)
        {
            throw new ArgumentException("A lookup needs at least one term.", nameof(terms));
        }

        return LdapFilter.And(LdapFilter.Equal(Attr.ObjectCategory, "person"), LdapFilter.Or(equalities));
    }

    /// <summary>The quick search of L5: one server-side search, then the check of L6. Nothing is asked when no attribute can be searched.</summary>
    /// <exception cref="ArgumentException">The query is not valid, or no or more than <see cref="MaxAttributes"/> attributes.</exception>
    public static async Task<CardOwnerResult> FindAsync(IDirectoryReader reader, CardOwnerSearchRequest request, CancellationToken cancellationToken)
    {
        var plan = Plan.Of(reader, request);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Terms.Count == 0)
        {
            return plan.Result([], limitReached: false, thorough: false, readNoForm: false);
        }

        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = FilterFor(plan.Terms),
            Attributes = plan.ReadAttributes,
            SizeLimit = request.SizeLimit,
        };
        var entries = new List<DirectoryObject>();
        await foreach (var entry in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            entries.Add(entry);
            if (entries.Count >= request.SizeLimit)
            {
                break;
            }
        }

        return plan.Result(Verify(entries, plan), entries.Count >= request.SizeLimit, thorough: false, readNoForm: false);
    }

    /// <summary>
    /// The thorough search of L7: every stored value of each attribute of a supported kind is read and checked in memory, so a
    /// format the quick search does not try is found too. <paramref name="progress"/> gets the values read per attribute.
    /// </summary>
    /// <exception cref="ArgumentException">The query is not valid, or no or more than <see cref="MaxAttributes"/> attributes.</exception>
    public static async Task<CardOwnerResult> SearchEveryValueAsync(
        IDirectoryReader reader,
        CardOwnerSearchRequest request,
        IProgress<CardStoredValuesProgress>? progress,
        CancellationToken cancellationToken)
    {
        var plan = Plan.Of(reader, request);
        cancellationToken.ThrowIfCancellationRequested();
        var holders = new List<(string DistinguishedName, List<CardOwnerMatch> Matches)>();
        var byGuid = new Dictionary<Guid, int>();
        foreach (var attribute in plan.ReadInFull)
        {
            var index = await CardHolderIndex.ReadAsync(
                reader, attribute, progress is null ? null : new AttributeProgress(attribute, progress), cancellationToken).ConfigureAwait(false);
            foreach (var number in plan.Candidates.Numbers)
            {
                foreach (var match in index.Find(number.Uid))
                {
                    if (!byGuid.TryGetValue(match.Holder.ObjectGuid, out var at))
                    {
                        byGuid[match.Holder.ObjectGuid] = at = holders.Count;
                        holders.Add((match.Holder.DistinguishedName, []));
                    }

                    holders[at].Matches.Add(new CardOwnerMatch(attribute, match.StoredValue, match.Reading, number));
                }
            }
        }

        var owners = new List<CardOwnerHit>();
        foreach (var (dn, matches) in holders.Take(request.SizeLimit))
        {
            if (await reader.GetAsync(dn, plan.ReadAttributes, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                owners.Add(new CardOwnerHit(entry, CardHolderIndex.NameOf(entry), matches));
            }
        }

        return plan.Result(owners, holders.Count >= request.SizeLimit, thorough: true, readNoForm: true);
    }

    /// <summary>L6: every reading of the returned values looked up by each number; an entry nothing confirms keeps its first value, <see cref="ExactReading"/>.</summary>
    private static List<CardOwnerHit> Verify(List<DirectoryObject> entries, Plan plan)
    {
        var matches = entries.Select(_ => new List<CardOwnerMatch>()).ToList();
        foreach (var (attribute, _) in plan.Terms)
        {
            var index = new CardHolderIndex(attribute);
            var owner = new Dictionary<CardHolder, int>(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < entries.Count; i++)
            {
                var values = entries[i].GetStrings(attribute);
                if (values.Count > 0)
                {
                    var holder = new CardHolder(entries[i].ObjectGuid ?? Guid.Empty, entries[i].DistinguishedName, CardHolderIndex.NameOf(entries[i]), values);
                    index.Add(holder);
                    owner[holder] = i;
                }
            }

            foreach (var number in plan.Candidates.Numbers)
            {
                foreach (var match in index.Find(number.Uid))
                {
                    matches[owner[match.Holder]].Add(new CardOwnerMatch(attribute, match.StoredValue, match.Reading, number));
                }
            }
        }

        var hits = new List<CardOwnerHit>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            foreach (var (attribute, _) in matches[i].Count == 0 ? plan.Terms : [])
            {
                if (entries[i].GetStrings(attribute) is { Count: > 0 } values)
                {
                    matches[i].Add(new CardOwnerMatch(attribute, values[0], ExactReading, null));
                    break;
                }
            }

            hits.Add(new CardOwnerHit(entries[i], CardHolderIndex.NameOf(entries[i]), matches[i]));
        }

        return hits;
    }

    /// <summary>The request checked against the schema: the candidates, each attribute's state and terms, what to read.</summary>
    private sealed class Plan
    {
        private Plan(CardOwnerSearchRequest request, CardLookupCandidates candidates, List<(CardSearchedAttribute State, AttributeDefinition? Definition, IReadOnlyList<string> Values)> attributes)
        {
            Request = request;
            Candidates = candidates;
            States = [.. attributes.Select(a => a.State)];
            Terms = [.. attributes.Where(a => a.State.State == CardSearchState.Searched).Select(a => (a.State.Name, a.Values))];
            ReadInFull = [.. attributes.Where(a => a.State.State is CardSearchState.Searched or CardSearchState.NoForm).Select(a => a.State.Name)];
            ReadAttributes = [.. ResultAttributes.Concat(ReadInFull).Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        public CardOwnerSearchRequest Request { get; }

        public CardLookupCandidates Candidates { get; }

        public IReadOnlyList<CardSearchedAttribute> States { get; }

        /// <summary>The attributes searched with forms, and their forms.</summary>
        public IReadOnlyList<(string Attribute, IReadOnlyList<string> Values)> Terms { get; }

        /// <summary>The attributes of a supported kind (a thorough read reads each).</summary>
        public IReadOnlyList<string> ReadInFull { get; }

        public IReadOnlyList<string> ReadAttributes { get; }

        public static Plan Of(IDirectoryReader reader, CardOwnerSearchRequest request)
        {
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.Query);
            ArgumentNullException.ThrowIfNull(request.Attributes);
            ArgumentOutOfRangeException.ThrowIfLessThan(request.SizeLimit, 1, nameof(request));
            if (!request.Query.IsValid)
            {
                throw new ArgumentException("The query has no card number to look up.", nameof(request));
            }

            var names = request.Attributes.Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count is 0 or > MaxAttributes)
            {
                throw new ArgumentException($"A lookup searches 1 to {MaxAttributes} attributes.", nameof(request));
            }

            var candidates = CardLookupCandidates.For(request.Query, request.StoredFormat);
            var attributes = new List<(CardSearchedAttribute, AttributeDefinition?, IReadOnlyList<string>)>();
            foreach (var name in names)
            {
                if (reader.Schema.FindAttribute(name) is not { } definition)
                {
                    attributes.Add((new CardSearchedAttribute(name, CardAttributeKind.Unsupported, CardSearchState.NotInSchema, 0), null, []));
                    continue;
                }

                var kind = CardAttributeKinds.Of(definition);
                var values = candidates.ValuesFor(definition);
                var state = kind == CardAttributeKind.Unsupported ? CardSearchState.Unsupported
                    : values.Count == 0 ? CardSearchState.NoForm
                    : CardSearchState.Searched;
                attributes.Add((new CardSearchedAttribute(definition.LdapName, kind, state, values.Count), definition, values));
            }

            return new Plan(request, candidates, attributes);
        }

        public CardOwnerResult Result(IReadOnlyList<CardOwnerHit> owners, bool limitReached, bool thorough, bool readNoForm)
        {
            var comparer = Request.NameComparer ?? StringComparer.InvariantCultureIgnoreCase;
            return new CardOwnerResult
            {
                Owners = [.. owners.OrderBy(o => o.Name, comparer).ThenBy(o => o.DistinguishedName, StringComparer.Ordinal)],
                Attributes = readNoForm
                    ? [.. States.Select(s => s.State == CardSearchState.NoForm ? s with { State = CardSearchState.Searched } : s)]
                    : States,
                FormCount = Candidates.Forms.Count,
                LimitReached = limitReached,
                Thorough = thorough,
            };
        }
    }

    private sealed class AttributeProgress(string attribute, IProgress<CardStoredValuesProgress> inner) : IProgress<int>
    {
        public void Report(int value) => inner.Report(new CardStoredValuesProgress(attribute, value));
    }
}
