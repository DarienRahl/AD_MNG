namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Track N, stage N1b (docs/dev/n1b-dns-security.md 4.2; prefix <c>DnsReview.</c>): the DNS security review document.
    /// The texts of the findings, rights, notes, categories and notices are dynamic families of
    /// <see cref="Presentation.DnsZones.DnsReviewText"/>; severities reuse the AD CS review's <c>PkiEsc.*</c> names and the
    /// filter texts reuse <see cref="L.DnsZones"/>.
    /// </summary>
    public static class DnsReview
    {
        public const string Title = "DnsReview.Title";

        /// <summary>The menu and command palette entry.</summary>
        public const string Command = "DnsReview.Command";

        /// <summary>The title of the run on the status line.</summary>
        public const string Checking = "DnsReview.Status.Checking";

        public const string CheckFailed = "DnsReview.Status.CheckFailed";

        /// <summary>{0} = <see cref="Checking"/>, {1} = <see cref="CheckAgain"/>.</summary>
        public const string Stopped = "DnsReview.Status.Stopped";

        public const string StageZones = "DnsReview.Status.StageZones";

        public const string StagePrincipals = "DnsReview.Status.StagePrincipals";

        public const string StageComputers = "DnsReview.Status.StageComputers";

        /// <summary>{0} zones done, {1} zones, {2} records read.</summary>
        public const string StageRecords = "DnsReview.Status.StageRecords";

        public const string StageGroups = "DnsReview.Status.StageGroups";

        public const string CheckAgain = "DnsReview.CheckAgain";

        /// <summary>What the review covers and does not (always shown).</summary>
        public const string ScopeNote = "DnsReview.ScopeNote";

        /// <summary>{0} findings, {1} zones, {2} records.</summary>
        public const string Summary = "DnsReview.Summary";

        public const string AllZones = "DnsReview.AllZones";

        public const string FilterPlaceholder = "DnsReview.FilterPlaceholder";

        public const string NoFindings = "DnsReview.NoFindings";

        public const string NoFindingsWithNotes = "DnsReview.NoFindingsWithNotes";

        public const string NoMatches = "DnsReview.NoMatches";

        /// <summary>The suggested file name of the CSV export; {0} = the domain.</summary>
        public const string FileName = "DnsReview.FileName";

        // ---- Actions ------------------------------------------------------------------------------------------------------

        public const string ShowRecords = "DnsReview.ShowRecords";

        public const string OpenAccount = "DnsReview.OpenAccount";

        public const string OpenGroup = "DnsReview.OpenGroup";

        public const string Copied = "DnsReview.Copied";

        /// <summary>The button next to a listed account or member.</summary>
        public const string OpenLine = "DnsReview.OpenLine";

        // ---- Columns and headings ------------------------------------------------------------------------------------------

        public const string ColumnSeverity = "DnsReview.Column.Severity";

        public const string ColumnCategory = "DnsReview.Column.Category";

        public const string ColumnZone = "DnsReview.Column.Zone";

        public const string ColumnRecord = "DnsReview.Column.Record";

        public const string ColumnFinding = "DnsReview.Column.Finding";

        public const string ColumnMessage = "DnsReview.Column.Message";

        public const string ColumnExplanation = "DnsReview.Column.Explanation";

        public const string ColumnRecommendation = "DnsReview.Column.Recommendation";

        public const string ColumnAccounts = "DnsReview.Column.Accounts";

        public const string ColumnMembers = "DnsReview.Column.Members";

        public const string ColumnExamples = "DnsReview.Column.Examples";

        public const string ColumnNotes = "DnsReview.Column.Notes";

        public const string ColumnCode = "DnsReview.Column.Code";

        /// <summary>The list column that holds the zone (and record) or the group of a finding.</summary>
        public const string ColumnObject = "DnsReview.Column.Object";

        /// <summary>The heading of the details beside the list, and what it says without a selection.</summary>
        public const string DetailsHeading = "DnsReview.DetailsHeading";

        public const string DetailsEmpty = "DnsReview.DetailsEmpty";

        // ---- Lines of the details ------------------------------------------------------------------------------------------

        /// <summary>{0} more entries than listed.</summary>
        public const string More = "DnsReview.More";

        /// <summary>{0} names listed (there are more).</summary>
        public const string FirstNames = "DnsReview.FirstNames";

        /// <summary>The right column of a principal that is the owner.</summary>
        public const string Owner = "DnsReview.Owner";

        /// <summary>The class column of a trustee of another domain.</summary>
        public const string OtherDomain = "DnsReview.OtherDomain";

        public const string MemberDisabled = "DnsReview.Member.Disabled";

        public const string MemberDomainController = "DnsReview.Member.DomainController";

        public const string MemberTier0 = "DnsReview.Member.Tier0";

        public const string MemberBroad = "DnsReview.Member.Broad";

        /// <summary>Instead of the kind of a member of another domain (not read).</summary>
        public const string MemberOtherDomain = "DnsReview.Member.OtherDomain";

        /// <summary>{0} = the groups between the member and the group.</summary>
        public const string MemberPath = "DnsReview.Member.Path";

        // ---- What was not checked ------------------------------------------------------------------------------------------

        /// <summary>{0} further notes of the same kind.</summary>
        public const string NoteMore = "DnsReview.NoteMore";

        /// <summary><see cref="Core.DnsZones.Review.DnsReviewNoticeCode.PartitionNotHeld"/> without a known holder; {0} = partition.</summary>
        public const string PartitionNoServer = "DnsReview.PartitionNoServer";
    }
}
