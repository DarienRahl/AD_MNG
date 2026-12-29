using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.EventLogs;

/// <summary>One session of the logons on a computer. Shown only while the tab is open (rule 1).</summary>
public sealed class ComputerSessionRow
{
    public ComputerSessionRow(ComputerSession session, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(zone);
        Session = session;
        AccountText = session.Domain is { Length: > 0 } domain ? domain + @"\" + session.Account : session.Account;
        KindText = localizer[EventLogText.LogonSessionKindKey(session.Kind)];
        StartText = session.Start is { } start
            ? EventLogText.Moment(localizer, start, zone)
            : localizer[L.EventLogsComputerLogons.StartNotLogged];
        EndText = session.End is not { } end
            ? string.Empty
            : session.EndKind is SessionEndKind.Restart or SessionEndKind.IdReused
                ? localizer.Format(L.EventLogsComputerLogons.EndAtOrBefore, EventLogText.Moment(localizer, end, zone))
                : EventLogText.Moment(localizer, end, zone);
        var state = new List<string> { localizer[EventLogText.SessionEndKey(session.EndKind)] };
        if (session.Locked)
        {
            state.Add(localizer[L.EventLogsComputerLogons.StateLocked]);
        }

        if (session.Disconnected)
        {
            state.Add(localizer[L.EventLogsComputerLogons.StateDisconnected]);
        }

        StateText = string.Join(", ", state);
        ClientText = session.ClientAddress is { } address
            ? session.ClientName is { } name ? $"{address} ({name})" : address
            : session.ClientName ?? (session.Kind == LogonSessionKind.Console ? localizer[L.EventLogsComputerLogons.ClientLocal] : string.Empty);
        SourceText = localizer[EventLogText.SessionSourceKey(session.Sources)];
        LogonIdsText = string.Join(", ", session.LogonIds);
    }

    public ComputerSession Session { get; }

    /// <summary><c>DOMAIN\name</c> as logged; for a local account the computer's name is the domain.</summary>
    public string AccountText { get; }

    public string KindText { get; }

    /// <summary>Local time, or that the start is before the range or not logged.</summary>
    public string StartText { get; }

    /// <summary>Local time ("no later than …" for a restart or a reused ID); empty when no end is logged.</summary>
    public string EndText { get; }

    /// <summary>"no logoff logged, locked".</summary>
    public string StateText { get; }

    /// <summary>The client's address and name; "local" at the console.</summary>
    public string ClientText { get; }

    /// <summary>The logs the session was read from.</summary>
    public string SourceText { get; }

    public string LogonIdsText { get; }

    public bool IsWithoutLogoff => Session.EndKind == SessionEndKind.NotLogged;

    /// <summary>The account may be looked up: by its SID, else by its domain and name (the Remote Desktop log has no SID).</summary>
    public bool CanOpenAccount => Session.Sid is not null || Session.Domain is not null;

    public string AutomationName => $"{AccountText}, {KindText}, {StartText}, {StateText}";

    /// <summary>Ctrl+F: the text is in a shown value, the SID or a logon ID (case-insensitive, ordinal).</summary>
    public bool Matches(string text) =>
        Contains(AccountText, text) || Contains(KindText, text) || Contains(StartText, text) || Contains(EndText, text)
        || Contains(StateText, text) || Contains(ClientText, text) || Contains(SourceText, text) || Contains(Session.Sid, text)
        || Contains(LogonIdsText, text);

    /// <summary>The kind and the end only.</summary>
    public override string ToString() => Session.ToString();

    private static bool Contains(string? value, string term) => value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
}
