using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// One account or group of a finding's details: the line shown and the DN to open its property sheet (null when the account
/// is not in the window's domain, for example Authenticated Users). Directory data, in memory only.
/// </summary>
/// <param name="Text">"name · class · rights" of a trustee, or "name · kind · flags" of a group member.</param>
/// <param name="Dn">The DN to open, when the account was found.</param>
public sealed record DnsReviewAccountLine(string Text, string? Dn)
{
    /// <summary>Whether it can be opened (never the text or DN).</summary>
    public override string ToString() => $"{nameof(DnsReviewAccountLine)}({(Dn is null ? "no account" : "account")})";
}

/// <summary>
/// One finding of the DNS security review (docs/dev/n1b-dns-security.md 4.2): the list columns (severity, category, zone,
/// record, title, message, accounts) and the details (why it matters, what to do, the trustees with their rights, the group
/// members, example record names, notes). Texts in the UI language; directory values in memory only (rule 1) –
/// <see cref="ToString"/> prints the code, severity, category and count.
/// </summary>
public sealed class DnsReviewRowViewModel
{
    public required DnsFinding Finding { get; init; }

    public PkiFindingSeverity Severity => Finding.Severity;

    public DnsFindingCategory Category => Finding.Category;

    public string Code => Finding.Code;

    /// <summary>The zone of the finding, null for the group findings.</summary>
    public string? ZoneDn => Finding.ZoneDn;

    public required string SeverityText { get; init; }

    public required string CategoryText { get; init; }

    /// <summary>The zone name, empty for the group findings.</summary>
    public required string ZoneText { get; init; }

    /// <summary><c>*</c>, <c>wpad</c> or <c>@</c> of a finding about one record, else empty.</summary>
    public required string RecordText { get; init; }

    /// <summary>"contoso.test · wpad", a zone name or a group name.</summary>
    public required string ObjectText { get; init; }

    public required string Title { get; init; }

    /// <summary>What was found, with the finding's values.</summary>
    public required string Message { get; init; }

    /// <summary>Why it matters.</summary>
    public required string Explanation { get; init; }

    /// <summary>What to do in the DNS or directory console (the review changes nothing).</summary>
    public required string Recommendation { get; init; }

    /// <summary>The names of the trustees or members for the list column, "–" when the finding names none.</summary>
    public required string AccountsText { get; init; }

    /// <summary>The trustees with their class and rights.</summary>
    public required IReadOnlyList<DnsReviewAccountLine> Principals { get; init; }

    /// <summary>The members of a group finding with their kind, flags and membership path.</summary>
    public required IReadOnlyList<DnsReviewAccountLine> Members { get; init; }

    /// <summary>Names of some of the records of a finding about many.</summary>
    public required IReadOnlyList<string> Examples { get; init; }

    public required IReadOnlyList<string> NoteLines { get; init; }

    /// <summary>"and 5 more" under <see cref="Members"/>, empty when all are listed.</summary>
    public string MoreMembersText { get; init; } = string.Empty;

    /// <summary>"and 5 more" (or "the first 20 names are listed") under <see cref="Examples"/>, empty when all are listed.</summary>
    public string MoreExamplesText { get; init; } = string.Empty;

    public bool HasPrincipals => Principals.Count > 0;

    public bool HasMembers => Members.Count > 0;

    public bool HasExamples => Examples.Count > 0;

    public bool HasNotes => NoteLines.Count > 0;

    /// <summary>The zone has records to show (not a group finding, not a conditional forwarder).</summary>
    public required bool CanShowRecords { get; init; }

    /// <summary>The account or group <i>Open</i> shows when no line is picked: the group of a group finding, else the first trustee found.</summary>
    public string? OpenDn { get; init; }

    /// <summary>"Open account" or "Open group".</summary>
    public required string OpenText { get; init; }

    public bool CanOpen => OpenDn is not null;

    /// <summary>The finding's identity (code, zone, record, group): the selection is kept by it.</summary>
    public required string Key { get; init; }

    /// <summary>The texts the search looks in.</summary>
    public required string SearchText { get; init; }

    /// <summary>The details as plain text (<i>Copy</i>), with the headings in the UI language.</summary>
    public string DetailsText(DnsReviewHeadings headings)
    {
        ArgumentNullException.ThrowIfNull(headings);
        var lines = new List<string>
        {
            $"{SeverityText} · {CategoryText} · {Title}",
            ObjectText,
            string.Empty,
            headings.Message,
            Message,
            string.Empty,
            headings.Explanation,
            Explanation,
            string.Empty,
            headings.Recommendation,
            Recommendation,
        };
        Section(headings.Accounts, Principals.Select(p => p.Text), string.Empty);
        Section(headings.Members, Members.Select(m => m.Text), MoreMembersText);
        Section(headings.Examples, Examples, MoreExamplesText);
        Section(headings.Notes, NoteLines, string.Empty);
        return string.Join(Environment.NewLine, lines);

        void Section(string heading, IEnumerable<string> items, string more)
        {
            var list = items.ToList();
            if (list.Count == 0)
            {
                return;
            }

            lines.Add(string.Empty);
            lines.Add(heading);
            lines.AddRange(list);
            if (more.Length > 0)
            {
                lines.Add(more);
            }
        }
    }

    /// <summary>Code, severity, category and count only (no directory values).</summary>
    public override string ToString() => Finding.ToString();
}

/// <summary>The headings of a finding's details and the columns of the export, in the UI language.</summary>
public sealed class DnsReviewHeadings
{
    public required string Message { get; init; }

    public required string Explanation { get; init; }

    public required string Recommendation { get; init; }

    public required string Accounts { get; init; }

    public required string Members { get; init; }

    public required string Examples { get; init; }

    public required string Notes { get; init; }

    /// <summary>Localized headings only.</summary>
    public override string ToString() => nameof(DnsReviewHeadings);
}
