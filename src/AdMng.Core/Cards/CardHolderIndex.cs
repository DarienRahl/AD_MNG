using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Cards;

/// <summary>An object that holds values of the card attribute: one entry per holder (D12).</summary>
/// <param name="ObjectGuid">Decides "another object" (a rename does not matter).</param>
/// <param name="DistinguishedName">The holder's DN.</param>
/// <param name="Name">displayName, else cn, else the RDN value.</param>
/// <param name="Values">The stored values of the attribute.</param>
public sealed record CardHolder(Guid ObjectGuid, string DistinguishedName, string Name, IReadOnlyList<string> Values)
{
    /// <summary>Names the value count only: names, DNs and values are directory data (rule 1).</summary>
    public override string ToString() => $"CardHolder {{ Values = {Values.Count} }}";
}

/// <summary>A stored value that means the looked-up card.</summary>
/// <param name="Holder">Who holds it.</param>
/// <param name="StoredValue">The value as stored.</param>
/// <param name="Reading">How the stored value was read (<see cref="CardValueReadings.TokenOf"/> or <see cref="CardUidKeyer.TextReading"/>).</param>
public sealed record CardHolderMatch(CardHolder Holder, string StoredValue, string Reading)
{
    /// <summary>Names the reading only (rule 1).</summary>
    public override string ToString() => $"CardHolderMatch {{ Reading = {Reading} }}";
}

/// <summary>
/// The cards already assigned in the domain, in memory (design note docs/dev/phase3-card-assignment.md D12): every reading
/// of every stored value, keyed by its bytes (<see cref="CardUidKeyer"/>), so a scan is checked with a dictionary lookup –
/// any separator, case and padding, whatever the window's own format is.
/// </summary>
/// <remarks>
/// Read once per window with <see cref="ReadAsync"/>: a paged subtree search of persons on the window's session (rule 4).
/// It lives in the view model only and is dropped with it; it is never written anywhere (rule 1).
/// </remarks>
public sealed class CardHolderIndex
{
    /// <summary>Holders read between two progress reports.</summary>
    private const int ProgressStep = 100;

    private readonly List<CardHolder> _holders = [];
    private readonly Dictionary<string, List<CardHolderMatch>> _byKey = new(StringComparer.Ordinal);

    /// <param name="attribute">The card attribute the holders were read for.</param>
    public CardHolderIndex(string attribute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attribute);
        Attribute = attribute;
    }

    public string Attribute { get; }

    /// <summary>The number of holders.</summary>
    public int Count => _holders.Count;

    /// <summary>The search filter of the read: <c>(&amp;(objectCategory=person)(attribute=*))</c>.</summary>
    public static string FilterFor(string attribute) =>
        LdapFilter.And(LdapFilter.Equal(Attr.ObjectCategory, "person"), LdapFilter.Present(attribute));

    /// <summary>
    /// Reads every person holding a value of <paramref name="attribute"/> with one paged subtree search from the default
    /// naming context of <paramref name="session"/>. Progress: the number of holders read so far (every 100 and at the end).
    /// </summary>
    public static async Task<CardHolderIndex> ReadAsync(
        IDirectoryReader session,
        string attribute,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var index = new CardHolderIndex(attribute);
        var search = new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = FilterFor(attribute),
            Attributes = [Attr.ObjectGuid, Attr.DisplayName, Attr.Cn, attribute],
        };
        await foreach (var found in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            var values = found.GetStrings(attribute);
            if (found.ObjectGuid is not { } guid || values.Count == 0)
            {
                continue;
            }

            index.Add(new CardHolder(guid, found.DistinguishedName, NameOf(found), values));
            if (index.Count % ProgressStep == 0)
            {
                progress?.Report(index.Count);
            }
        }

        if (index.Count == 0 || index.Count % ProgressStep != 0)
        {
            progress?.Report(index.Count);
        }

        return index;
    }

    /// <summary>The name a holder is shown with: displayName, else cn, else the RDN value.</summary>
    public static string NameOf(DirectoryObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.GetString(Attr.DisplayName) is { Length: > 0 } displayName ? displayName
            : entry.GetString(Attr.Cn) is { Length: > 0 } cn ? cn
            : entry.Name;
    }

    /// <summary>Adds a holder and every reading of its values.</summary>
    public void Add(CardHolder holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        _holders.Add(holder);
        foreach (var value in holder.Values)
        {
            foreach (var key in CardUidKeyer.Instance.KeysOf(value))
            {
                if (!_byKey.TryGetValue(key.Key, out var matches))
                {
                    _byKey[key.Key] = matches = [];
                }

                matches.Add(new CardHolderMatch(holder, value, key.Reading));
            }
        }
    }

    /// <summary>
    /// The stored values that mean the card the reader sent: one lookup of its bytes (<see cref="CardUidKeyer.KeyOf"/>, a UID
    /// of another length padded like a stored hex value).
    /// </summary>
    public IReadOnlyList<CardHolderMatch> Find(CardUid uid) =>
        _byKey.TryGetValue(CardUidKeyer.KeyOf(uid), out var matches) ? [.. matches] : [];

    /// <summary>
    /// The stored values that share a key with <paramref name="value"/> (any of its readings; "as sent" values), each
    /// stored value once, with the reading of its first shared key.
    /// </summary>
    public IReadOnlyList<CardHolderMatch> FindValue(string value)
    {
        var found = new List<CardHolderMatch>();
        foreach (var key in CardUidKeyer.Instance.KeysOf(value))
        {
            if (!_byKey.TryGetValue(key.Key, out var matches))
            {
                continue;
            }

            foreach (var match in matches)
            {
                if (!found.Exists(f => ReferenceEquals(f.Holder, match.Holder) && string.Equals(f.StoredValue, match.StoredValue, StringComparison.Ordinal)))
                {
                    found.Add(match);
                }
            }
        }

        return found;
    }
}
