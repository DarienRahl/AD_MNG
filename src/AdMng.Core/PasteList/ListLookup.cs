using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.PasteList;

/// <summary>
/// Looks the entries of a list up in the window's domain, on the session's domain controller (docs/dev/p3-paste-list.md 4
/// and 5): users, computers, groups and contacts. Every filter and DN goes through <see cref="LdapFilter"/>; nothing is
/// written and nothing is kept, the results are streamed per batch.
/// </summary>
public static class ListLookup
{
    /// <summary>Entries of one batch (of one search).</summary>
    public const int BatchSize = 50;

    /// <summary>Candidates kept per entry.</summary>
    public const int MaxCandidates = 50;

    private const string SmtpPrefix = "smtp:";

    /// <summary>The attributes an entry can be matched against, in the order shown.</summary>
    private static readonly string[] Identifiers =
    [
        Attr.DistinguishedName, Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.ProxyAddresses, Attr.EmployeeId,
        Attr.DisplayName, Attr.Name,
    ];

    /// <summary>
    /// The attributes of the lookup that the schema marks confidential: they are neither searched nor read, and the window
    /// says so.
    /// </summary>
    public static IReadOnlyList<string> ConfidentialAttributes(ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return [.. Identifiers.Append(Attr.Department).Append(Attr.UserAccountControl)
            .Where(a => a != Attr.DistinguishedName && SecretAttributes.IsSecret(a, schema))];
    }

    /// <summary>
    /// The results of the entries, one list per batch of <see cref="BatchSize"/> entries in their order. An entry that has
    /// no attribute left to search (its identifier is confidential) gets no result: it was not checked. Cancellation throws;
    /// the lists already returned stay valid.
    /// </summary>
    /// <exception cref="ArgumentException">No object type, an unknown type or content.</exception>
    /// <exception cref="DirectoryException">A search failed.</exception>
    public static IAsyncEnumerable<IReadOnlyList<ListLookupResult>> ReadAsync(
        IDirectoryReader reader,
        IReadOnlyList<ListEntry> entries,
        ListLookupOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Types == ExtractionObjectTypes.None || (options.Types & ~ListLookupOptions.AllTypes) != 0)
        {
            throw new ArgumentException("At least one known object type is required.", nameof(options));
        }

        if (!Enum.IsDefined(options.Content))
        {
            throw new ArgumentException("An unknown list content.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.PageSize, nameof(options));
        return ReadCoreAsync(reader, [.. entries], options, cancellationToken);
    }

    private static async IAsyncEnumerable<IReadOnlyList<ListLookupResult>> ReadCoreAsync(
        IDirectoryReader reader,
        ListEntry[] entries,
        ListLookupOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var lookup = new Lookup(reader, options);
        foreach (var batch in entries.Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return await lookup.ResolveAsync(batch, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>One value to search in one attribute for one entry.</summary>
    private sealed record Term(Row Row, string Attribute, string Value)
    {
        public override string ToString() => $"Term({Attribute})";
    }

    /// <summary>The state of one entry while its batch is read.</summary>
    private sealed class Row(ListEntry entry)
    {
        private readonly Dictionary<Guid, int> _byId = [];
        private readonly List<(BasketItem Item, HashSet<string> Attributes)> _candidates = [];

        public ListEntry Entry { get; } = entry;

        public ListLookupStatus? Refused { get; set; }

        /// <summary>At least one attribute was searched for the entry.</summary>
        public bool Searched { get; set; }

        public bool HasMatches => _candidates.Count > 0;

        public void Add(DirectoryObject obj, string attribute)
        {
            if (obj.ObjectGuid is not { } id)
            {
                return;
            }

            if (!_byId.TryGetValue(id, out var index))
            {
                index = _candidates.Count;
                _byId.Add(id, index);
                _candidates.Add((BasketItem.From(obj)!, new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
            }

            _candidates[index].Attributes.Add(attribute);
        }

        public ListLookupResult Result()
        {
            if (Refused is { } refused)
            {
                return new ListLookupResult(Entry, refused, [], 0);
            }

            var status = _candidates.Count switch
            {
                0 => ListLookupStatus.NotFound,
                1 => ListLookupStatus.Found,
                _ => ListLookupStatus.Ambiguous,
            };
            var matches = _candidates.Take(MaxCandidates)
                .Select(c => new ListMatch(c.Item, [.. Identifiers.Where(c.Attributes.Contains)]))
                .ToList();
            return new ListLookupResult(Entry, status, matches, _candidates.Count);
        }

        public override string ToString() => $"Row({_candidates.Count} candidates)";
    }

    /// <summary>What one run knows: the session, the options and the attributes of the schema.</summary>
    private sealed class Lookup
    {
        private readonly IDirectoryReader _reader;
        private readonly ListLookupOptions _options;
        private readonly string _types;
        private readonly string[] _attributes;
        private readonly Dn _domain;
        private readonly string _netBiosName;

        public Lookup(IDirectoryReader reader, ListLookupOptions options)
        {
            _reader = reader;
            _options = options;
            _types = ExtractionReader.TypeFilter(options.Types, enabledOnly: false);
            _attributes = BasketItem.ReadAttributes(reader.Schema, Attr.ProxyAddresses, Attr.DisplayName);
            _domain = Dn.Parse(reader.Info.DefaultNamingContext);

            // Without the NetBIOS name only the usual one (the first DNS label) is taken as this domain: an entry of
            // another domain must never find an account here.
            var netBios = reader.Info.DomainNetBiosName?.Trim();
            _netBiosName = string.IsNullOrEmpty(netBios) ? reader.Info.DomainDnsName.Split('.')[0] : netBios;
        }

        public async Task<IReadOnlyList<ListLookupResult>> ResolveAsync(ListEntry[] batch, CancellationToken cancellationToken)
        {
            var rows = batch.Select(e => new Row(e)).ToList();
            var terms = new List<Term>();
            foreach (var row in rows)
            {
                AddTerms(row, terms);
            }

            // Indexed attributes share one search; every other one gets its own, so that one unindexed term does not make
            // the whole OR a scan. DNs are a search of their own.
            var searches = terms
                .GroupBy(t => t.Attribute == Attr.DistinguishedName ? Attr.DistinguishedName
                    : _reader.Schema.FindAttribute(t.Attribute) is { IsIndexed: true } ? string.Empty
                    : t.Attribute)
                .Select(g => g.ToList())
                .ToList();
            var unclaimed = new List<List<Term>>();
            foreach (var search in searches)
            {
                var wanted = search.ToLookup(t => MatchKey(t.Attribute, ComparedValue(t)), StringComparer.OrdinalIgnoreCase);
                var attributes = search.Select(t => t.Attribute).Distinct().ToList();
                var stray = false;
                await foreach (var obj in _reader.SearchAsync(Search(search), cancellationToken).ConfigureAwait(false))
                {
                    var claimed = false;
                    foreach (var attribute in attributes)
                    {
                        foreach (var term in ValuesOf(obj, attribute).SelectMany(v => wanted[MatchKey(attribute, v)]))
                        {
                            term.Row.Add(obj, attribute);
                            claimed = true;
                        }
                    }

                    stray |= !claimed;
                }

                if (stray)
                {
                    unclaimed.Add(search);
                }
            }

            // The server compared something more loosely than the program: the entries without a match are asked for one
            // by one, and what the server then returns is theirs. Without this they would be "not found" by mistake.
            var unmatched = rows.Where(r => !r.HasMatches).ToHashSet();
            foreach (var term in unclaimed.SelectMany(s => s).Where(t => unmatched.Contains(t.Row)))
            {
                await foreach (var obj in _reader.SearchAsync(Search([term]), cancellationToken).ConfigureAwait(false))
                {
                    term.Row.Add(obj, term.Attribute);
                }
            }

            return rows.Where(r => r.Refused is not null || r.Searched).Select(r => r.Result()).ToList();
        }

        private DirectorySearch Search(List<Term> terms)
        {
            var search = terms[0].Attribute == Attr.DistinguishedName
                ? DistinguishedNameBatch.Search(_reader, terms.Select(t => t.Value).Distinct(StringComparer.OrdinalIgnoreCase), _attributes)
                : new DirectorySearch
                {
                    BaseDn = _reader.Info.DefaultNamingContext,
                    Scope = SearchScope.Subtree,
                    Filter = LdapFilter.Or(terms.Select(Filter).Distinct(StringComparer.Ordinal)),
                    Attributes = _attributes,
                };
            return search with { Filter = LdapFilter.And(_types, search.Filter), PageSize = _options.PageSize };
        }

        private static string Filter(Term term) =>
            LdapFilter.Equal(term.Attribute, term.Attribute == Attr.ProxyAddresses ? SmtpPrefix + term.Value : term.Value);

        // What is compared: DNs by their key, SMTP proxy addresses without their prefix, everything ignoring case.
        private static string MatchKey(string attribute, string value) => $"{attribute}\0{value}";

        private static string ComparedValue(Term term) =>
            term.Attribute == Attr.DistinguishedName ? Dn.KeyOf(term.Value) : term.Value;

        private static IEnumerable<string> ValuesOf(DirectoryObject obj, string attribute) => attribute switch
        {
            Attr.DistinguishedName => [Dn.KeyOf(obj.DistinguishedName)],
            Attr.ProxyAddresses => obj.GetStrings(attribute).Select(ProxyAddress.Parse).Where(p => p.IsSmtp).Select(p => p.Address),
            _ => obj.GetStrings(attribute),
        };

        private void AddTerms(Row row, List<Term> terms)
        {
            var entry = row.Entry;
            if (entry.IsTooLong || entry.Value.Length == 0)
            {
                row.Refused = ListLookupStatus.NotValid;
                return;
            }

            switch (_options.Content)
            {
                case ListContent.Automatic when entry.Shape == ListShape.DistinguishedName:
                case ListContent.DistinguishedName:
                    AddDn();
                    break;
                case ListContent.Automatic when entry.Shape == ListShape.DomainLogon:
                    AddLogon();
                    break;
                case ListContent.Automatic when entry.Shape == ListShape.Address:
                    Add(Attr.UserPrincipalName, entry.Value);
                    Add(Attr.Mail, entry.Value);
                    Add(Attr.ProxyAddresses, entry.Value);
                    break;
                case ListContent.Automatic:
                    AddSamAccountName(entry.Value);
                    Add(Attr.EmployeeId, entry.Value);
                    Add(Attr.DisplayName, entry.Value);
                    Add(Attr.Name, entry.Value);
                    break;
                case ListContent.LogonName when entry.Shape == ListShape.DistinguishedName:
                    row.Refused = ListLookupStatus.NotValid;
                    break;
                case ListContent.LogonName:
                    AddLogon();
                    break;
                case ListContent.Upn when entry.Shape == ListShape.Address:
                    Add(Attr.UserPrincipalName, entry.Value);
                    break;
                case ListContent.Mail when entry.Shape == ListShape.Address:
                    Add(Attr.Mail, entry.Value);
                    Add(Attr.ProxyAddresses, entry.Value);
                    break;
                case ListContent.Upn or ListContent.Mail:
                    row.Refused = ListLookupStatus.NotValid;
                    break;
                case ListContent.EmployeeId:
                    Add(Attr.EmployeeId, entry.Value);
                    break;
                case ListContent.Name:
                    Add(Attr.DisplayName, entry.Value);
                    Add(Attr.Name, entry.Value);
                    break;
            }

            void AddDn()
            {
                if (entry.Shape != ListShape.DistinguishedName)
                {
                    row.Refused = ListLookupStatus.NotValid;
                    return;
                }

                var dn = Dn.Parse(entry.Value);
                if (!dn.DomainComponent.Equals(_domain))
                {
                    row.Refused = ListLookupStatus.OtherDomain;
                    return;
                }

                terms.Add(new Term(row, Attr.DistinguishedName, dn.ToString()));
                row.Searched = true;
            }

            void AddLogon()
            {
                var value = entry.Value;
                var slash = value.IndexOf('\\', StringComparison.Ordinal);
                if (slash >= 0)
                {
                    if (entry.Shape != ListShape.DomainLogon)
                    {
                        row.Refused = ListLookupStatus.NotValid;
                        return;
                    }

                    if (!value.AsSpan(0, slash).Equals(_netBiosName, StringComparison.OrdinalIgnoreCase))
                    {
                        row.Refused = ListLookupStatus.OtherDomain;
                        return;
                    }

                    value = value[(slash + 1)..];
                }

                AddSamAccountName(value);
            }

            void AddSamAccountName(string value)
            {
                Add(Attr.SamAccountName, value);
                if (_options.Types.HasFlag(ExtractionObjectTypes.Computers) && !value.EndsWith('$'))
                {
                    Add(Attr.SamAccountName, value + "$");
                }
            }

            void Add(string attribute, string value)
            {
                if (BasketItem.IsReadable(_reader.Schema, attribute))
                {
                    terms.Add(new Term(row, attribute, value));
                    row.Searched = true;
                }
            }
        }
    }
}
