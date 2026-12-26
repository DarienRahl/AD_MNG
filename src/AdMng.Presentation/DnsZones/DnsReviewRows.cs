using System.Globalization;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// Builds the rows and the "not checked" notes of the DNS security review from a <see cref="DnsReviewResult"/> (pure:
/// nothing is read). Principals without a name are named by their well-known SID, counts are written in the UI culture, the
/// findings keep the analyzer's order (most severe first).
/// </summary>
/// <param name="localizer">The UI language.</param>
/// <param name="result">The outcome of the review.</param>
/// <param name="zonesWithoutRecords">The DNs of the conditional forwarders (no records to show).</param>
/// <param name="exampleLimit">The review's <see cref="DnsReviewOptions.ExampleLimit"/>.</param>
internal sealed class DnsReviewRows(
    ILocalizer localizer,
    DnsReviewResult result,
    IReadOnlySet<string> zonesWithoutRecords,
    int exampleLimit)
{
    /// <summary>Notes of one kind shown before the rest are only counted.</summary>
    private const int NotesPerKind = 10;

    private const string SidPrefix = "S-1-";

    private const string Dash = "–";

    private readonly ILocalizer _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
    private readonly DnsReviewResult _result = result ?? throw new ArgumentNullException(nameof(result));
    private readonly IReadOnlySet<string> _zonesWithoutRecords = zonesWithoutRecords ?? throw new ArgumentNullException(nameof(zonesWithoutRecords));

    /// <summary>The headings of the details in the UI language (<i>Copy</i>).</summary>
    public static DnsReviewHeadings HeadingsFor(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return new DnsReviewHeadings
        {
            Message = localizer[L.DnsReview.ColumnMessage],
            Explanation = localizer[L.DnsReview.ColumnExplanation],
            Recommendation = localizer[L.DnsReview.ColumnRecommendation],
            Accounts = localizer[L.DnsReview.ColumnAccounts],
            Members = localizer[L.DnsReview.ColumnMembers],
            Examples = localizer[L.DnsReview.ColumnExamples],
            Notes = localizer[L.DnsReview.ColumnNotes],
        };
    }

    /// <summary>One row per finding, in the result's order.</summary>
    public IReadOnlyList<DnsReviewRowViewModel> Rows() => [.. _result.Findings.Select(Row)];

    /// <summary>What the review could not check, one line per note, at most <see cref="NotesPerKind"/> of one kind.</summary>
    public IReadOnlyList<string> Notices()
    {
        var lines = new List<string>();
        foreach (var kind in _result.Notices.GroupBy(n => n.Code).OrderBy(g => g.Key))
        {
            var notices = kind.ToList();
            lines.AddRange(notices.Take(NotesPerKind).Select(Notice));
            if (notices.Count > NotesPerKind)
            {
                lines.Add(_localizer.Format(L.DnsReview.NoteMore, Number(notices.Count - NotesPerKind)));
            }
        }

        return lines;
    }

    private DnsReviewRowViewModel Row(DnsFinding finding)
    {
        var severity = _localizer[PkiTextKeys.SeverityKey(finding.Severity)];
        var category = _localizer[DnsReviewText.CategoryKey(finding.Category)];
        var title = _localizer[DnsReviewText.TitleKey(finding.Code)];
        var message = Message(finding);
        var principals = Principals(finding);
        var members = finding.Members.Select(Member).ToList();
        var groupName = finding.GroupDn is null ? null : finding.Arguments.Count > 0 ? finding.Arguments[0] : string.Empty;
        var zone = finding.ZoneName ?? string.Empty;
        var record = finding.RecordName ?? string.Empty;
        var objectText = groupName ?? (record.Length > 0 ? $"{zone} · {record}" : zone);
        var notes = DnsReviewText.Notes
            .Where(note => finding.Notes.HasFlag(note))
            .Select(note => _localizer[DnsReviewText.NoteKey(note)])
            .ToList();
        var accounts = finding.GroupDn is not null
            ? finding.Members.Select(m => WellKnownOr(m.Name)).ToList()
            : finding.Principals.DistinctBy(p => p.Sid, StringComparer.OrdinalIgnoreCase).Select(p => Name(p.Sid, p.Name)).ToList();
        var openDn = finding.GroupDn ?? principals.FirstOrDefault(p => p.Dn is not null)?.Dn;
        return new DnsReviewRowViewModel
        {
            Finding = finding,
            SeverityText = severity,
            CategoryText = category,
            ZoneText = zone,
            RecordText = record,
            ObjectText = objectText,
            Title = title,
            Message = message,
            Explanation = _localizer[DnsReviewText.ExplanationKey(finding.Code)],
            Recommendation = _localizer[DnsReviewText.RecommendationKey(finding.Code)],
            AccountsText = accounts.Count == 0 ? Dash : string.Join(", ", accounts),
            Principals = principals,
            Members = members,
            Examples = finding.Examples,
            NoteLines = notes,
            MoreMembersText = finding.GroupDn is not null && finding.TotalCount > finding.Members.Count
                ? _localizer.Format(L.DnsReview.More, Number(finding.TotalCount - finding.Members.Count))
                : string.Empty,
            MoreExamplesText = MoreExamples(finding),
            CanShowRecords = finding.ZoneDn is { } dn && !_zonesWithoutRecords.Contains(dn),
            OpenDn = openDn,
            OpenText = _localizer[finding.GroupDn is null ? L.DnsReview.OpenAccount : L.DnsReview.OpenGroup],
            // The notes are part of it: a zone may be delegated to accounts of this domain and of another one (two findings).
            Key = string.Join(
                "\u001F", finding.Code, finding.ZoneDn ?? string.Empty, finding.RecordName ?? string.Empty, finding.GroupDn ?? string.Empty,
                ((int)finding.Notes).ToString(CultureInfo.InvariantCulture)),
            SearchText = string.Join(
                " ",
                [severity, category, title, message, objectText, .. accounts, .. principals.Select(p => p.Text), .. members.Select(m => m.Text), .. finding.Examples, .. notes, finding.Code]),
        };
    }

    /// <summary>
    /// The records of a finding about many are counted one per name, so their rest is a number; stale records are counted
    /// one per record (a name may have two), so only the limit can be said.
    /// </summary>
    private string MoreExamples(DnsFinding finding)
    {
        if (finding.Examples.Count == 0 || finding.TotalCount <= finding.Examples.Count)
        {
            return string.Empty;
        }

        if (finding.Code == DnsFindingCodes.RecordsWritableByBroad)
        {
            return _localizer.Format(L.DnsReview.More, Number(finding.TotalCount - finding.Examples.Count));
        }

        return finding.Examples.Count >= exampleLimit
            ? _localizer.Format(L.DnsReview.FirstNames, Number(finding.Examples.Count))
            : string.Empty;
    }

    private string Message(DnsFinding finding)
    {
        var count = DnsReviewText.ArgumentCounts.GetValueOrDefault(finding.Code);
        var arguments = Enumerable.Range(0, Math.Max(count, finding.Arguments.Count))
            .Select(i => (object)Argument(finding, i))
            .ToArray();
        return _localizer.Format(DnsReviewText.MessageKey(finding), arguments);
    }

    /// <summary>One argument as the message shows it: a count in the UI culture, an unnamed owner by its well-known name.</summary>
    private string Argument(DnsFinding finding, int index)
    {
        var argument = index < finding.Arguments.Count ? finding.Arguments[index] : string.Empty;
        return (finding.Code, index) switch
        {
            (DnsFindingCodes.RecordsWritableByBroad or DnsFindingCodes.AgingOffStaleRecords
                or DnsFindingCodes.DnsAdminsMembers or DnsFindingCodes.DnsUpdateProxyMembers, 1) => Count(argument),
            (DnsFindingCodes.ZoneOwnerUnexpected, 1) => WellKnownOr(argument),
            _ => argument,
        };
    }

    /// <summary>"Authenticated Users · Broad group · Write records, Create records", one line per trustee.</summary>
    private List<DnsReviewAccountLine> Principals(DnsFinding finding) =>
    [
        .. finding.Principals
            .GroupBy(p => p.Sid, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First();
                var kind = first.IsResolved
                    ? _localizer[PkiTextKeys.ClassKey(first.Class)]
                    : _localizer[L.DnsReview.OtherDomain];
                var rights = string.Join(", ", g.Select(Right).Distinct(StringComparer.Ordinal));
                var dn = _result.Trustees.TryGetValue(first.Sid, out var trustee) ? trustee.Dn : null;
                return new DnsReviewAccountLine($"{Name(first.Sid, first.Name)} · {kind} · {rights}", dn);
            }),
    ];

    /// <summary>The right of a principal; a principal without one is the owner.</summary>
    private string Right(PkiPrincipal principal)
    {
        if (principal.Right is not { } right)
        {
            return _localizer[L.DnsReview.Owner];
        }

        return Enum.TryParse<DnsRight>(right, out var value) && Enum.IsDefined(value) ? _localizer[DnsReviewText.RightKey(value)] : right;
    }

    private DnsReviewAccountLine Member(DnsGroupMember member)
    {
        var kind = member.IsOtherDomain ? _localizer[L.DnsReview.MemberOtherDomain] : _localizer.ObjectKindName(member.Kind);
        var parts = new List<string> { WellKnownOr(member.Name), kind };
        if (member.IsBroad)
        {
            parts.Add(_localizer[L.DnsReview.MemberBroad]);
        }

        if (member.IsDisabled)
        {
            parts.Add(_localizer[L.DnsReview.MemberDisabled]);
        }

        if (member.IsDomainController)
        {
            parts.Add(_localizer[L.DnsReview.MemberDomainController]);
        }

        if (member.IsTier0Otherwise)
        {
            parts.Add(_localizer[L.DnsReview.MemberTier0]);
        }

        // member → … → group: only the groups in between say something the line does not.
        if (member.Path.Count > 2)
        {
            var via = string.Join(" → ", member.Path.Skip(1).Take(member.Path.Count - 2).Select(Step));
            parts.Add(_localizer.Format(L.DnsReview.MemberPath, via));
        }

        // The window's DC holds no object of another domain to open.
        return new DnsReviewAccountLine(string.Join(" · ", parts), member.IsOtherDomain ? null : member.Dn);
    }

    private string Step(PrivilegePathStep step) => step.Kind switch
    {
        PrivilegePathStepKind.PrimaryGroup => $"{step.Name} {_localizer[L.PrivilegedAccess.PrimaryGroup]}",
        _ => WellKnownOr(step.Name),
    };

    private string Notice(DnsReviewNotice notice)
    {
        var arguments = notice.Arguments.ToList();
        if (notice.Code == DnsReviewNoticeCode.PartitionNotHeld && (arguments.Count < 2 || arguments[1].Length == 0))
        {
            return _localizer.Format(L.DnsReview.PartitionNoServer, arguments.Count > 0 ? arguments[0] : string.Empty);
        }

        if (notice.Code is DnsReviewNoticeCode.RecordAclNotRead or DnsReviewNoticeCode.RecordsWithoutData
            or DnsReviewNoticeCode.RecordsTruncated or DnsReviewNoticeCode.NamesOutsideDomainNotJudged
            or DnsReviewNoticeCode.OtherDomainMembersNotExpanded && arguments.Count > 1)
        {
            arguments[1] = Count(arguments[1]);
        }

        return _localizer.Format(DnsReviewText.NoticeKey(notice.Code), [.. arguments]);
    }

    /// <summary>A well-known principal's localized name for an argument or name that is only its SID.</summary>
    private string WellKnownOr(string name) =>
        name.StartsWith(SidPrefix, StringComparison.OrdinalIgnoreCase)
            ? PkiFindingRows.WellKnownName(_localizer, name) ?? name
            : name;

    private string Name(string sid, string? name) =>
        string.IsNullOrWhiteSpace(name) ? PkiFindingRows.WellKnownName(_localizer, sid) ?? sid : name;

    private string Count(string invariant) =>
        long.TryParse(invariant, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? Number(value) : invariant;

    private string Number(long value) => value.ToString("N0", _localizer.Culture);
}
