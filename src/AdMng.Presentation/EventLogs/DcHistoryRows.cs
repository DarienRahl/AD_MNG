using System.Globalization;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Ldap;
using AdMng.Presentation.GroupPolicy.SecuritySettings;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.EventLogs;

/// <summary>Which logons of the history are shown.</summary>
public enum HistoryResultFilter
{
    All,
    Success,
    Failure,
}

/// <summary>One change of the account or of a group membership. Shown only while the tab is open (rule 1).</summary>
public sealed class DirectoryChangeRow
{
    /// <param name="change">The change.</param>
    /// <param name="ofGroup">The history is a group's: a membership change names the member, not the group.</param>
    /// <param name="localizer">The texts.</param>
    /// <param name="zone">The time zone of the times shown.</param>
    public DirectoryChangeRow(DirectoryChange change, bool ofGroup, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(localizer);
        Change = change;
        TimeText = EventLogText.Moment(localizer, change.Time, zone);
        DcText = EventHostNames.ShortName(change.DomainController) ?? change.DomainController;
        EventIdText = change.EventId.ToString(CultureInfo.InvariantCulture);
        KindText = localizer[EventLogText.ChangeKindKey(change.Kind, ofGroup, change.Succeeded)];
        ResultText = localizer[change.Succeeded ? L.EventLogs.AuditSuccess : L.EventLogs.AuditFailure];
        ActorText = change.ActorName ?? change.ActorSid ?? string.Empty;
        TargetText = change.TargetName ?? change.TargetSid ?? string.Empty;
        var membership = change.Kind is DirectoryChangeKind.MemberAdded or DirectoryChangeKind.MemberRemoved;
        MemberText = membership ? MemberName(change.MemberDn) ?? change.MemberSid ?? string.Empty : string.Empty;
        DetailsText = change.Kind switch
        {
            DirectoryChangeKind.Renamed => localizer.Format(L.EventLogsHistory.DetailRenamed, change.OldName ?? "–", change.NewName ?? "–"),
            DirectoryChangeKind.LockedOut when change.CallerComputer is { } caller => localizer.Format(L.EventLogsHistory.DetailCaller, caller),
            _ => string.Empty,
        };
        RelatedSid = membership ? (ofGroup ? change.MemberSid : change.TargetSid) : null;
    }

    public DirectoryChange Change { get; }

    /// <summary>Local time.</summary>
    public string TimeText { get; }

    public string DcText { get; }

    public string EventIdText { get; }

    public string KindText { get; }

    /// <summary>"success" or "failure" (a password change or reset that did not work).</summary>
    public string ResultText { get; }

    public bool IsFailure => !Change.Succeeded;

    /// <summary>Who did it.</summary>
    public string ActorText { get; }

    /// <summary>The account or group the record is about (for a user's membership change: the group).</summary>
    public string TargetText { get; }

    /// <summary>The member of a membership change (the name of its DN, else its SID); empty for other changes.</summary>
    public string MemberText { get; }

    public string? MemberDn => Change.MemberDn;

    /// <summary>The old and new logon name, or the computer a lockout came from.</summary>
    public string DetailsText { get; }

    /// <summary>
    /// The SID of the other object of a membership change – the member of a group's history, the group of a user's history –
    /// that <c>OpenMemberCommand</c> looks up; null for other changes.
    /// </summary>
    public string? RelatedSid { get; }

    public bool CanOpenMember => RelatedSid is not null;

    public string AutomationName => $"{TimeText}, {DcText}, {KindText}, {ActorText}, {(MemberText.Length > 0 ? MemberText : TargetText)}";

    /// <summary>Ctrl+F: the text is in a shown value (case-insensitive, ordinal).</summary>
    public bool Matches(string text) =>
        Contains(KindText, text) || Contains(TimeText, text) || Contains(DcText, text) || Contains(Change.DomainController, text)
        || Contains(EventIdText, text) || Contains(ResultText, text) || Contains(ActorText, text) || Contains(TargetText, text)
        || Contains(MemberText, text) || Contains(MemberDn, text) || Contains(DetailsText, text) || Contains(Change.ActorSid, text)
        || Contains(Change.MemberSid, text) || Contains(Change.TargetSid, text);

    /// <summary>The event ID and kind only.</summary>
    public override string ToString() => Change.ToString();

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;

    private static string? MemberName(string? dn) =>
        dn is null ? null : DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn;
}

/// <summary>One logon attempt of the account.</summary>
public sealed partial class LogonHistoryRow : ObservableObject
{
    public LogonHistoryRow(LogonEntry entry, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        Entry = entry;
        TimeText = EventLogText.Moment(localizer, entry.Time, zone);
        DcText = EventHostNames.ShortName(entry.DomainController) ?? entry.DomainController;
        EventIdText = entry.EventId.ToString(CultureInfo.InvariantCulture);
        MethodText = localizer[EventLogText.LogonMethodKey(entry.Method)];
        ResultText = localizer[entry.Succeeded ? L.EventLogs.AuditSuccess : L.EventLogs.AuditFailure];
        CodeText = entry.Result is { Value: not 0 } result ? EventLogText.CodeWithMeaning(localizer, result) : string.Empty;
        LogonTypeText = entry.LogonType is { } type && EventCodes.Describe(EventCodeKind.LogonType, type.ToString(CultureInfo.InvariantCulture)) is { } logonType
            ? EventLogText.CodeWithMeaning(localizer, logonType)
            : entry.LogonType?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        SourceText = EventLogText.Source(localizer, entry.Source);
        WorkstationText = entry.Workstation ?? string.Empty;
        AddressText = entry.Address ?? string.Empty;
        ServiceText = entry.Service ?? string.Empty;
    }

    public LogonEntry Entry { get; }

    public string TimeText { get; }

    public string DcText { get; }

    public string EventIdText { get; }

    /// <summary>"Kerberos ticket", "NTLM check".</summary>
    public string MethodText { get; }

    public string ResultText { get; }

    public bool IsFailure => !Entry.Succeeded;

    public string CodeText { get; }

    public string LogonTypeText { get; }

    public string SourceText { get; }

    public string WorkstationText { get; }

    public string AddressText { get; }

    public string ServiceText { get; }

    /// <summary>The address to look up in DNS: the client's, unless the DC itself was the source.</summary>
    public string? LookupAddress => Entry.Source.Kind == AttemptSourceKind.Local ? null : Entry.Address;

    /// <summary>The DNS name of the address now (reverse lookup), null until looked up or when it has none.</summary>
    [ObservableProperty]
    public partial string? HostName { get; set; }

    public string AutomationName => $"{TimeText}, {DcText}, {MethodText}, {ResultText}, {SourceText}";

    public bool Matches(string text) =>
        Contains(TimeText, text) || Contains(DcText, text) || Contains(Entry.DomainController, text) || Contains(EventIdText, text)
        || Contains(MethodText, text) || Contains(ResultText, text) || Contains(CodeText, text) || Contains(LogonTypeText, text)
        || Contains(SourceText, text) || Contains(WorkstationText, text) || Contains(AddressText, text) || Contains(ServiceText, text)
        || Contains(HostName, text);

    public override string ToString() => Entry.ToString();

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>The attempts from one source.</summary>
public sealed partial class LogonSourceRow : ObservableObject
{
    public LogonSourceRow(LogonSourceSummary summary, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(localizer);
        Summary = summary;
        var culture = localizer.Culture;
        KindText = EventLogText.SourceKind(localizer, summary.Source.Kind);
        Value = summary.Source.Value;
        SuccessesText = summary.Successes.ToString("N0", culture);
        FailuresText = summary.Failures.ToString("N0", culture);
        FirstText = EventLogText.Moment(localizer, summary.First, zone);
        LastText = EventLogText.Moment(localizer, summary.Last, zone);
    }

    public LogonSourceSummary Summary { get; }

    public string KindText { get; }

    public string Value { get; }

    public string SuccessesText { get; }

    public string FailuresText { get; }

    public string FirstText { get; }

    public string LastText { get; }

    /// <summary>The address to look up in DNS, for an address source.</summary>
    public string? LookupAddress => Summary.Source.Kind == AttemptSourceKind.IpAddress ? Summary.Source.Value : null;

    /// <summary>The DNS name of an address source now (reverse lookup), null until looked up or when it has none.</summary>
    [ObservableProperty]
    public partial string? HostName { get; set; }

    public string AutomationName => $"{KindText} {Value}, {SuccessesText}, {FailuresText}";

    public bool Matches(string text) =>
        Contains(KindText, text) || Contains(Value, text) || Contains(HostName, text) || Contains(FirstText, text) || Contains(LastText, text);

    public override string ToString() => Summary.ToString();

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>
/// Whether a change of an audit subcategory was seen on one DC: seen, or the program cannot tell – never "not audited", as
/// changes are rare (design note e2-dc-history.md 4).
/// </summary>
public sealed class SubcategoryEvidenceRow
{
    /// <param name="evidence">Seen or cannot tell.</param>
    /// <param name="localizer">The texts.</param>
    /// <param name="eventIds">The events of the subcategory that were read; null: those of the DC history.</param>
    public SubcategoryEvidenceRow(SubcategoryEvidence evidence, ILocalizer localizer, IReadOnlyList<int>? eventIds = null)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(localizer);
        Evidence = evidence;
        HostText = EventHostNames.ShortName(evidence.Host) is { Length: > 0 } shortName ? shortName : evidence.Host;
        SubcategoryText = localizer[SecuritySettingsText.AuditSubcategoryKey(evidence.Subcategory.Id)];
        EventsText = string.Join(", ", (eventIds ?? DirectoryChangeHistory.EventIdsOf(evidence.Subcategory)).Select(id => id.ToString(CultureInfo.InvariantCulture)));
        StateText = localizer[evidence.Seen ? L.EventLogsHistory.AuditSeen : L.EventLogsHistory.AuditCannotTell];
    }

    public SubcategoryEvidence Evidence { get; }

    public string Host => Evidence.Host;

    public string HostText { get; }

    public string SubcategoryText { get; }

    /// <summary>The event IDs of the subcategory that are read.</summary>
    public string EventsText { get; }

    public string StateText { get; }

    public bool IsSeen => Evidence.Seen;

    public string AutomationName => $"{HostText}, {SubcategoryText}, {StateText}";

    public override string ToString() => Evidence.ToString();
}
