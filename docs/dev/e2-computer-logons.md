# Track E – who logged on to a computer (design, first stage)

Roadmap: README, *Track E*, analysis 6 (*Where and when a user logged on, who logged on to a computer*), stage E2. This
note designs the computer half of it. It builds on [e-event-logs.md](e-event-logs.md) (the reader, the runner, the audit
evidence) and on the account history of [e2-dc-history.md](e2-dc-history.md). It adds no new transport, no new project
and no new way to read a log.

No Windows computer was read while writing this note. What the events really look like is for a pilot.

## 1. What stage 1 does

The operator picks a **computer**. The program reads two logs of **that computer** and shows one tab, *Logons on
&lt;name&gt;*, with a list of **sessions**:

| Column | What |
|---|---|
| Account | `DOMAIN\name` (a local account shows the computer name as its domain) |
| Kind | at the console, Remote Desktop, cached credentials, run as, a program's logon, unknown |
| Start, end | local time. A missing start reads *before the range or not logged* |
| State | *logged off*, *ended by a restart*, *ID used again*, or *no logoff logged* (also *locked*, *disconnected*) |
| Client | the client's address, and its name when a reconnect gave one. *Local* for the console |
| Source | the Security log, the Remote Desktop log, or both |
| Logon ID | as logged; an administrator with UAC has two |

It is read-only. There is no LDAP write and no change plan.

**Deferred** (say so in the guide):

- Network, batch and service logons (types 3, 4, 5, 8, 9), unlock (7, 13) and cached Remote Desktop (12).
- Failed logons (4625): the failed-logon analysis reads them.
- Many computers at once, or "where did this account log on" across computers.
- DNS names of client addresses, HTML export, an entry point on the computer's *Status* page.
- The DCs' view of the same logons: *History in DC logs* shows it.

## 2. What is read

**LDAP** (the window's DC only, rule 4):

- One `GetAsync` of the computer's DN: `objectClass`, `name`, `dNSHostName`. The host must be a full DNS name
  (`EventHostNames.IsHostName` and a dot), as the reader requires. Otherwise the tab says so and reads nothing.
- *Properties* of an account of a row: `EventLogServices.ResolveObjectAsync` by SID (existing, escaped filter); a
  session of the Remote Desktop log alone has no SID and is looked up by `DOMAIN\name`, which resolves only for the
  window's domain. A local account is not found, and the tab says so.

No paging and no other LDAP read.

**Event logs** (`EventLogHostRunner` over `IEventLogConnector`, MS-EVEN6, the window's credential). Two passes, one per
log, so that each log has its own coverage and error:

| Pass | Log | Queries |
|---|---|---|
| 1 | `Security` | 4624 and 4634 with `LogonType` 2, 10 or 11; then 4647, 4778, 4779, 4800, 4801, 4608, 1100 |
| 2 | `Microsoft-Windows-TerminalServices-LocalSessionManager/Operational` | 21, 23, 24, 25 |

Every query is an `EventLogQuery` with the time range. `EventQueryXml` builds the XPath; data values are only the three
logon types (rule 3). Pass 2 is skipped when pass 1 could not reach the computer at all (unreachable, no RPC, not
supported). A log that cannot be read (access denied, no such channel) is a row in *Coverage and access*; the other
log is still shown. This is the "if the reader allows" of the second log.

4608 (Windows is starting) and 1100 (the event log service stopped) are not sessions. They are there so that a session
ended by a power-off does not stay open for ever.

**Range**: last hour, last 24 hours, **last 7 days (default)**, own dates. The default is longer than in the other
analyses: a session often starts days before the question, and these queries return few records.

## 3. From events to sessions

The rules are pure Core code. Times are compared only as described.

1. **Ignore system accounts**: SIDs `S-1-5-7`, `-18`, `-19`, `-20`, `S-1-5-90-*` (window manager) and `S-1-5-96-*`
   (font driver). They log type 2 logons.
2. **A session** starts with a 4624. Two 4624 of one account and type whose `TargetLinkedLogonId` names the other's
   `TargetLogonId` (an administrator with UAC) are one session with two logon IDs.
3. Later events are matched by **logon ID** (4778 and 4779 name it `LogonID`) to the newest open session before them.
   A new 4624 with the ID of an open session closes that one as *ID used again*, and so does a record of another account
   (by SID, else by name). Records of an ID whose session ended (a 4634 after the 4647) are only kept with it.
4. The session **ends** at the first 4647 of one of its IDs, else when each of its IDs has a 4634.
5. A 4608 or 1100 after the start closes every open session as *ended by a restart*, at that time or before it. No
   event is matched across it. A 1100 followed by the 4608 of the same start (no session record between) counts as one
   restart.
6. An end, lock, disconnect or reconnect event with no 4624 makes a session **without a start**. Its client is what
   those events name. A limit: an administrator's two logons whose 4624 are both before the range show as two rows, as
   4634 carries no linked ID.
7. **Kind**: type 10 is Remote Desktop; 11 is cached credentials; 2 is at the console, but *run as* when
   `LogonProcessName` is `seclogo`, and a *program's logon* when it is `Advapi`. A session without a start takes the
   type of its 4634 when it is 10 or 11, else *unknown*: a type 2 4634 is also *run as* and a program's logon, so it only
   rules out Remote Desktop. A session of the Remote Desktop log alone is at the console when its address is `LOCAL`,
   else Remote Desktop, and *unknown* when no record of it gave an address (a 23 alone).
8. **Remote Desktop log**: 21 starts a session for its `SessionID`, 23 ends it, 24 disconnects, 25 reconnects. A new 21
   with the same ID closes the old one as *ID used again*, and so does a 23, 24 or 25 of another user (the logon of the
   new one was missed). A restart closes these too. A 24 or 25 after the 23 of the same user is only kept with the ended
   session: Windows writes a disconnect after a logoff.
9. **One row for one session**: a session of each log is merged when the account is the same (name without case; the
   domain equal, or both forms of the window's domain), the kinds agree (Remote Desktop with a client address, console
   with `LOCAL`, cached and unknown with either, but never a Remote Desktop one with a session that a type 2 4634 calls
   interactive) and the starts differ by 30 s at most. Without starts the ends are compared; without either, the last
   disconnect or reconnect (the same one of the two), so that a session older than the range is one row too. Pairs matched
   by starts go before those by ends, and those before those by disconnects (a restart gives every session it ends the
   same end); among equals the closest wins. Each session is used once. Kind and times come from the Security log. From either come: a
   missing start or end, a logged logoff instead of an end inferred from a restart, an unknown kind, and the latest
   client and disconnect state.
10. *Locked* and *disconnected* follow the last such event, and are shown only while no end is logged.

The list is newest first. A session with no end says **no logoff logged**, never "logged on". Who is logged on *now* is
what *Remote actions* answers, and the tab has a button for it.

## 4. What stays in memory, what is written

Records, sessions and notes stay in the tab. Closing the tab drops them. **Nothing is written** to settings, temp files
or logs; the range and the filters are not saved. The only file is a **CSV the operator asks for**
(`EventLogExport.ExportCsvAsync`: formula protection, the personal-data note in the first line), with the rows that
pass the filters, the range and what the read does not cover.

## 5. What the tab must say (audit and coverage)

| Events | Audit subcategory on that computer |
|---|---|
| 4624 | Logon (success) |
| 4634, 4647 | Logoff (success) |
| 4778, 4779, 4800, 4801 | Other Logon/Logoff Events (success) – off by default |
| 4608 | Security State Change (success) |
| 1100 and the Remote Desktop log | no audit setting |

- 4624 and 4634: `AuditEvidence.Probes` and `Evaluate`, as in the DC history (*seen*, *probably not audited*,
  *unknown*). *Show in model* (K5) on the computer.
- Lock and reconnect events are rare. One probe says *seen* or *cannot tell* (`SubcategoryEvidence`), never "not
  audited".
- A log reaches back only as far as its size allows. The coverage rows show the oldest event and warn when the range
  starts earlier (existing `EventLogHostRow`).
- Needs: the computer switched on; the account in its local *Event Log Readers* or *Administrators*; the firewall group
  *Remote Event Log Management* (off by default on client Windows). The existing access error texts say this.
- An empty list never means that nobody logged on. The note says which logs were read and what is incomplete (a failed
  log, Stop, records dropped past the memory limit, a log that does not cover the range).

## 6. Core (`AdMng.Core/EventLogs/Analysis`)

| Type | What |
|---|---|
| `LogonSessionKind`, `SessionEndKind`, `SessionSources` | enums of section 1 (the sources are flags) |
| `ComputerSession` | domain, name, SID, kind, start?, end?, end kind, first record, locked, disconnected, client address, client name, logon IDs, terminal session ID, sources, and the `EventRecordRef`s of each log separately (record IDs are per log). `SortTime` is the start, else the end, else the first record. `ToString()` without values |
| `ComputerLogonReport` | sessions newest first; how many have no logoff (`WithoutLogoffCount`); the restarts seen, newest first |
| `ComputerLogons` (static) | `SecurityQueries(from, to)`, `RemoteDesktopQueries(from, to)`, `RemoteDesktopChannel`, `Requirements`, `OtherLogonEventIds`, `OtherLogonProbe` and `OtherLogonEvidence` (the rare events, as `SubcategoryProbe` and `SubcategoryEvidence`), `Analyze(security, remoteDesktop, netBiosDomain, dnsDomain)`, `MergeTolerance` |

Reuse: `AnalysisRecords.Prepare` (dedupe and order), `EventCodes.NormalizeIpAddress` and `IsLocalAddress`, the logon type
texts (`EventCodeKind.LogonType`), `AuditEvidence`.

## 7. Presentation (`AdMng.Presentation`)

- `ComputerLogonsDocumentViewModel : EventLogDocumentBase, ISearchableDocument`, the pattern of
  `DcHistoryDocumentViewModel`: `TimePresetOptions` / `SelectedTimePreset` / `CustomFrom` / `CustomTo`,
  `OnlyWithoutLogoff` (a check box, so no choice list to rebuild), `SearchText`, `WindowText`, `Sessions` /
  `SelectedSession`, `SessionsNote`, `Notes`, `AuditRows`, `RareEventRows`, `HasResult`, `CanUseGroupPolicy`,
  `CanOpenRemoteActions`, `RunCommand`, `ExportCsvCommand`, `OpenAccountCommand`, `RemoteActionsCommand`
  (`IComputerDialogs`), `OpenLogCommand` (the reader preset to the computer, `EventLogLauncher.OpenReader`),
  `ShowInModelCommand`. Both passes are read before the sessions are shown (the second is small).
- The two source rows have the same host, so the document updates them by row, not by host name. When the computer was
  not reached, the second row carries the same error as the first. `EventLogDocumentBase` names a host once in "could not
  read …" when both of its rows failed.
- `SubcategoryEvidenceRow` takes the event IDs of the rare events (`ComputerLogons.OtherLogonEventIds`); those of the DC
  history stay the default.
- `ComputerLogonRows.cs`: `ComputerSessionRow` (localized texts; `ToString()` without values).
- `EventLogDocumentKind.ComputerLogons` (uses `ComputerDn`), `EventLogLauncher.OpenComputerLogons(dn, name)`,
  `EventLogServices.CreateComputerLogons(dn, name)`.
- `ShellViewModel.EventLogs.cs`: `OpenComputerLogonsCommand`, palette id `events.computerLogons` (category *Object*).
  The one selected computer, else one picked from AD. One tab per computer. It runs when it opens.
- `ComputerReviewViewModel.ShowLogonsCommand` (one selected row) and `IsLogonsAvailable` (for the menu item's
  visibility) through an optional `EventLogLauncher` that `ComputerViewModelFactory` passes in. The tab opens in the main window, as *Lockout source* does from the account review.
- Texts: `Localization/L.EventLogsComputerLogons.cs`, keys `EvtLogons.*`; dynamic keys in `EventLogText.AllKeys()`;
  one block per resx file between `Track E – logons on a computer : begin` and `end`.

## 8. Views and entry points

- `AdMng.App/EventLogs/ComputerLogonsView.xaml`, laid out like `DcHistoryView.xaml`: header with the actions, status
  line, range and filters, notes, tabs **Sessions** and **Coverage and audit**. Virtualized list.
- `MainWindow.xaml`: the `DataTemplate`; `events.computerLogons` after `events.computer` in the *Computer* submenu of
  *Action*. `ObjectListView.xaml`: the same place in the context menu. The submenu then has 9 items
  (`ComputerWindowsTests` counts them).
- `ComputerReviewWindow.xaml`: the context menu, after *Ping*. No new toolbar button (stage V3 restyles toolbars).
- No new window, so no window registration. The smoke test opens the document with the other event log documents;
  `XamlSourceTests` lists the view as a page with a status line.

## 9. Privacy and safety – what must never happen

- A record, account, address or host written to disk or to the diagnostic log (only the operator's CSV).
- A value from AD or from a log concatenated into XPath or an LDAP filter.
- A write of any kind, to AD or to a computer.
- A password or credential logged or kept (the existing connector's rule).
- "Logged on now", "nobody logged on" or "not audited" stated when the logs do not show it.
- A computer's logs read without the operator asking for that computer.

This is data about people. There is no reason prompt (the operator's decision for track E, 2026-11).

## 10. Tests

- **Core**: what each event sets in a session; system accounts dropped; the UAC pair; end by 4647 and by 4634; restart; sessions
  without a start; kinds; the Remote Desktop log alone; merge and no merge (other account, other kind, more than 30 s);
  `EventQueryXml.Build` accepts every query; the matcher selects the samples; `ToString()` without values.
- **Presentation** (`FakeEventLogConnector`, `FakeDirectorySession`; new samples in `AdMng.Testing`): a run; the second
  log denied or missing; the computer unreachable; no DNS name; not a computer; Stop; coverage warning; filters; language
  change; CSV with the note; one tab per computer; entry points including the computer review; keys in both languages.
- **App**: the view renders with data and no binding error; menu places and counts; smoke test. Windows CI only.
- **Only a real Windows domain can confirm**: field names and values of 4624, 4634, 4647, 4778, 4779, 4800, 4801 and
  of the Remote Desktop log; the order of the two UAC logons' logoffs; what a Remote Desktop reconnect logs (it may add a very short
  session); that 30 s is enough to merge; whether *Event Log Readers* may read the Remote Desktop log; volume.

## 11. Decisions for the owner (safe defaults built)

1. Ask for a reason before reading who used a computer (GDPR, employee monitoring)? **No**, as for the other event log
   analyses.
2. Later: show the last logged-on person for many computers at once (computer review)? **No**: stage 1 reads one
   computer, when asked.

## 12. Three parts

1. **Core and tests**: sections 3 and 6, the samples in `AdMng.Testing`, the Core tests.
2. **Presentation and tests**: section 7 with the resx blocks, the Presentation tests.
3. **App and documents**: section 8, smoke test, UI tests; a guide chapter *Logons on a computer* after chapter 6 of
   `docs/en/EVENT-LOGS.md` and `docs/DZIENNIKI-ZDARZEN.md` (later chapters move by one; fix their links) and its entry
   points in chapter 1; a pilot scenario in `PILOT.md` / `PILOTAZ.md`; README and README.pl.md (feature text and stage
   E2); a `## Nowe: ...` section in `docs/releases/NEXT.md` before `## Inne zmiany` with an English summary paragraph; an
   *As built* chapter here. All of it says that no Windows computer was read.

## 13. As built

All three parts are built. **No Windows computer was read.** The UI tests and the smoke test run only on Windows CI and
had not run when this was written (the projects build on Linux without warnings).

| Part | Where |
|---|---|
| Core | `AdMng.Core/EventLogs/Analysis/ComputerLogonModel.cs`, `ComputerLogons.cs`; samples `AdMng.Testing/EventLogs/EventLogSamples.ComputerLogons.cs`; `ComputerLogonsTests` |
| Presentation | `ComputerLogonsDocumentViewModel`, `ComputerLogonRows.cs`, `L.EventLogsComputerLogons.cs`, `events.computerLogons`, the computer review command; `ComputerLogonsDocumentTests` |
| App | `AdMng.App/EventLogs/ComputerLogonsView.xaml`, the `DataTemplate` of `MainWindow.xaml`, the items of the *Computer* submenu and of the context menus of the list and of *Computer review*, the smoke test, `ComputerLogonsUiTests`; `ComputerWindowsTests` counts 9 items; `XamlSourceTests` lists the view |
| Documents | chapter 7 of [EVENT-LOGS.md](../en/EVENT-LOGS.md) and [DZIENNIKI-ZDARZEN.md](../DZIENNIKI-ZDARZEN.md), pilot scenarios E13 and E14, the README files, `docs/releases/NEXT.md` |

The view follows `DcHistoryView.xaml`: header with the actions (*Check*, *Remote actions*, *Event log of this computer*,
*Export to CSV*), status line, range and filters, notes, then the tabs **Sessions** (the account's properties button and the
list) and **Coverage and audit** (the two audit tables and the two logs). Where the build differs from sections 1 to 12:

- A *Logon ID* column is shown (section 1), so that a search by a logon ID says why a row matches.
- A Remote Desktop session that no record gave an address (a 23 alone) has the kind *unknown*.
- A 23, 24 or 25 of another user than the open session, or a Security record of another account on its logon ID, closes the
  session as *ID used again*.
- A 1100 followed by the 4608 of the same start is one restart.
- A session without a start takes no kind from a type 2 4634 (section 3, rule 7), and two sessions without starts and ends
  are merged by their disconnects and reconnects (rule 9).
- The rare events have no row when the *Security* log was not read and none of them was seen.
- Merging the logs also fills a missing start, takes a logged logoff over an end inferred from a restart and fills an unknown
  kind (section 3, rule 9).
- The sessions are shown once, after both logs are read.

Known limits, for a real domain to judge: an administrator's two logons whose 4624 are both before the range show as two
rows; a 1100 from a stop of the event log service without a reboot is read as a restart; and everything in section 10.
