using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The dynamic resource keys of the DNS security review (docs/dev/n1b-dns-security.md 4.2; modelled on
/// <c>PkiFindingText</c>): per finding code a title, a message (formatted with the code's
/// <see cref="DnsFinding.Arguments"/>), an explanation (why it matters) and a recommendation (what to do), and the names of
/// the rights, finding notes, categories and notices. Every key exists in English and Polish (the tests enumerate
/// <see cref="AllKeys"/>).
/// </summary>
public static class DnsReviewText
{
    /// <summary>
    /// The number of <see cref="DnsFinding.Arguments"/> of each code, as <see cref="DnsFindingCodes"/> lists them; the message
    /// of the code takes exactly these placeholders.
    /// </summary>
    public static IReadOnlyDictionary<string, int> ArgumentCounts { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [DnsFindingCodes.NonsecureDynamicUpdate] = 1,
        [DnsFindingCodes.AccountsCanCreateRecords] = 1,
        [DnsFindingCodes.ZoneWritableByBroad] = 1,
        [DnsFindingCodes.ZoneDelegated] = 1,
        [DnsFindingCodes.ZoneOwnerUnexpected] = 2,
        [DnsFindingCodes.RecordsWritableByBroad] = 2,
        [DnsFindingCodes.SensitiveRecordWritable] = 2,
        [DnsFindingCodes.ProtectionRecordMissing] = 2,
        [DnsFindingCodes.ProtectionRecordAnswers] = 3,
        [DnsFindingCodes.AgingOffStaleRecords] = 2,
        [DnsFindingCodes.DnsAdminsMembers] = 2,
        [DnsFindingCodes.DnsUpdateProxyMembers] = 2,
    };

    public static string TitleKey(string code) => "DnsFinding." + code + ".Title";

    public static string MessageKey(string code) => "DnsFinding." + code + ".Message";

    /// <summary>
    /// The codes whose message says "outside Tier 0", which cannot be said of a trustee of another domain: each has a
    /// second message (<see cref="UnidentifiedMessageKey"/>) with the same placeholders.
    /// </summary>
    public static IReadOnlyList<string> UnidentifiedCodes { get; } =
        [DnsFindingCodes.ZoneDelegated, DnsFindingCodes.ZoneOwnerUnexpected, DnsFindingCodes.SensitiveRecordWritable];

    /// <summary>The message for trustees that could not be identified.</summary>
    public static string UnidentifiedMessageKey(string code) => MessageKey(code) + ".OtherDomain";

    /// <summary>
    /// The message of a finding: the second one when all its trustees are of another domain (the analyzer then makes it
    /// information with the <see cref="DnsFindingNotes.OtherDomain"/> note).
    /// </summary>
    public static string MessageKey(DnsFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.Severity == PkiFindingSeverity.Info
            && finding.Notes.HasFlag(DnsFindingNotes.OtherDomain)
            && UnidentifiedCodes.Contains(finding.Code)
                ? UnidentifiedMessageKey(finding.Code)
                : MessageKey(finding.Code);
    }

    public static string ExplanationKey(string code) => "DnsFinding." + code + ".Explanation";

    public static string RecommendationKey(string code) => "DnsFinding." + code + ".Recommendation";

    public static string CategoryKey(DnsFindingCategory category) => "DnsReview.Category." + category;

    public static string RightKey(DnsRight right) => "DnsReview.Right." + right;

    /// <summary>The note of one flag of <see cref="DnsFindingNotes"/>.</summary>
    public static string NoteKey(DnsFindingNotes note) => "DnsReview.Note." + note;

    public static string NoticeKey(DnsReviewNoticeCode code) => "DnsReview.Notice." + code;

    /// <summary>The single flags of <see cref="DnsFindingNotes"/>.</summary>
    public static IReadOnlyList<DnsFindingNotes> Notes { get; } =
        [.. Enum.GetValues<DnsFindingNotes>().Where(note => note != DnsFindingNotes.None)];

    /// <summary>Every dynamic key of the review (both languages must have them).</summary>
    public static IEnumerable<string> AllKeys()
    {
        foreach (var code in DnsFindingCodes.All)
        {
            yield return TitleKey(code);
            yield return MessageKey(code);
            yield return ExplanationKey(code);
            yield return RecommendationKey(code);
        }

        foreach (var code in UnidentifiedCodes)
        {
            yield return UnidentifiedMessageKey(code);
        }

        foreach (var category in Enum.GetValues<DnsFindingCategory>())
        {
            yield return CategoryKey(category);
        }

        foreach (var right in Enum.GetValues<DnsRight>().Where(right => right != DnsRight.None))
        {
            yield return RightKey(right);
        }

        foreach (var note in Notes)
        {
            yield return NoteKey(note);
        }

        foreach (var code in Enum.GetValues<DnsReviewNoticeCode>())
        {
            yield return NoticeKey(code);
        }
    }
}
