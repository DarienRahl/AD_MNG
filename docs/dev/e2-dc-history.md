# Track E, stage E2 (rest) – account and group history from DC logs (design)

Roadmap line (README, *Track E*, stage E2): *logon history, account and group changes in DC logs*. This note designs a
first stage of it. It builds on [e-event-logs.md](e-event-logs.md) (the reader, the connector, the runner, the audit
evidence). It adds no new transport, no new project and no new way to read a log.

## 1. What stage 1 does

The operator picks a **user** or a **group**. The program reads the *Security* logs of every DC of the window's domain
and shows one tab, *DC log history – &lt;name&gt;*:

| Subject | Lists |
|---|---|
| User (`user`, `inetOrgPerson`) | **Logons**: 4624, 4768, 4771, 4776, 4625 and, when asked, 4769 – time, DC, kind, result, source computer, IP. A short **Sources** summary (successes, failures, first, last). **Changes**: created, enabled, disabled, password changed (4723) or reset (4724), locked out, unlocked, logon name changed, deleted, added to or removed from a group – time, DC, who did it, target, member |
| Group | **Changes** only: member added, member removed – time, DC, who did it, member |

It is read-only. There are no LDAP writes and no change plan.

**Deferred** (say so in the guide):

- Computer accounts, gMSA and other service accounts (4741–4743), contacts.
- Object renames and moves (5139), attribute changes (5136), other directory changes, DCSync. "Renamed" in stage 1 is
  the logon name only (4781).
- Deleted accounts. The subject must exist now, so 4726 shows only for a restored account.
- Markers of privileged accounts and groups (U4).
- Entry points on property pages and in the account review. HTML export.
- Logons recorded only on member computers (the reader covers them). Logoffs.
- DCs of other domains of the forest.

## 2. What is read

**LDAP** (the window's DC only):

- One `GetAsync` of the subject's DN: `objectClass`, `sAMAccountName`, `objectSid`, `userPrincipalName`, `objectGUID`,
  `name`, `displayName`.
- The DC list: `EventLogServices.ReadDomainControllersAsync` (existing; it marks the PDC emulator).
- *Properties* of a member of a row: `EventLogServices.ResolveObjectAsync` by SID (existing, escaped filter).

No paging is needed beyond what these helpers do.

**Event logs**: `EventLogHostRunner` over `IEventLogConnector` (MS-EVEN6, the window's credential, FQDN, at most 4 DCs
at once). Every query is an `EventLogQuery` with a time range and `EventDataCondition` values. The XPath is built by
`EventQueryXml` (rule 3).

| Pass | Queries on every DC |
|---|---|
| 1. Changes | User: 4720, 4722–4726, 4740, 4767, 4781 by `TargetSid`; 4728, 4729, 4732, 4733, 4746, 4747, 4751, 4752, 4756, 4757, 4761, 4762 by `MemberSid`. Group: the same member events by `TargetSid` |
| 2. Logons (user) | 4624 by `TargetUserSid`; 4768 and 4771 by `TargetSid`; failed 4768 by `TargetUserName`; 4776 and 4625 by `TargetUserName`; if asked, 4769 by `TargetUserName` = `name@REALM` |
| 3. Audit evidence | Small unfiltered probes, one record each (section 4) |

Names: the event log compares values case-sensitively. Reuse the forms the lockout plan already builds (as stored, lower,
upper, capitalized, UPN). Move that code from `LockoutInvestigation` to a shared internal class. Only the current name is
queried: after a logon name change, NTLM records (4776, 4625) under the old name are not read; the guide says so. A 4769
names the account and the realm, so its query asks for the sign-in name forms (not the UPN forms: the first part of a
UPN may be another account's sign-in name) with the DNS domain name in upper and in lower case; without the DNS domain
name there is no 4769 query.

On a DC, 4624 and 4625 are logons **to the DC itself**. A logon at a workstation or a server shows there as a Kerberos
ticket or an NTLM check. The guide says this too.

Two separate passes matter. The runner keeps the newest `EventLogLimits.MaxRecordsInMemory` (50 000) records of a pass.
Logons are many, changes are few. One pass would let logons push changes out. A DC that failed in pass 1 is not read in
pass 2.

**Range**: last hour, last 24 hours (default), last 7 days, own dates (the lockout document's rules). **4769** is a check
box next to the range, off by default.

**Streaming and Stop**: records are read in batches off the UI thread; each DC shows its state and count. The changes
are shown when pass 1 ends. Stop keeps what was read and says it is partial (`MarkPartial`, as the reader does).

**Names for addresses**: after the rows are shown, the distinct source addresses (not local, at most 64, 8 at a time) are
looked up in DNS with the existing `IHostNameLookup`. The name is labelled as a DNS name of now.

## 3. What stays in memory, what is written

Everything read stays in the tab: records, rows, summaries, DNS names. Closing the tab drops it. **Nothing is written**
to settings, temp files or logs; the range and the 4769 box are not saved either. The only file is a **CSV the operator
asks for** (`EventLogExport.ExportCsvAsync`: formula protection, the personal-data note in the first line) – one command
for the changes, one for the logons, each exporting the rows that pass the filters.

## 4. Audit policy and how far back a DC goes

The guide and the tab's note say this.

| Events | Advanced audit subcategory that must be on (on the DCs) |
|---|---|
| 4624 / 4625 | Logon (success / failure) |
| 4768, 4771 | Kerberos Authentication Service (success, failure) |
| 4769 | Kerberos Service Ticket Operations |
| 4776 | Credential Validation (success, failure) |
| 4720–4726, 4740, 4767, 4781 | User Account Management |
| 4728, 4729, 4732, 4733, 4756, 4757 | Security Group Management |
| 4746, 4747, 4751, 4752, 4761, 4762 | Distribution Group Management |

- **Logon events** are frequent. Use `AuditEvidence.Evaluate` and `Probes` as the lockout document does: seen, probably
  not audited (only after an unfiltered probe on a covered log), or unknown.
- **Change events** are rare. A quiet DC may have none for days. One probe per DC and subcategory (any of its event IDs,
  one record) says *seen* or *cannot tell* – **never** "not audited". *Show in model* (K5) is offered for the DC.
- **History** is only as long as each DC's Security log. Its size and overwrite mode decide; on a busy DC it can be
  hours. The *Coverage and access* panel shows the oldest event per DC and warns when the range starts earlier
  (existing `EventLogHostRow`).
- Each change is logged **only on the DC where it was made** (a lockout, 4740, also on the PDC emulator, so it can be
  listed twice with two DCs). A DC that was not read can hide a change. An empty list never means "nothing happened",
  and the summary says how many DCs were read.
- A longer history of changes is in Sternik Watchdog: *History in Watchdog* (`EventLogServices.History`, as in the
  lockout document).

No events at all for: a change of the primary group, memberships removed because an account was deleted, nested
membership (only the direct group is logged), and a logon with cached credentials (no DC is asked).

## 5. Core (`AdMng.Core/EventLogs/Analysis`)

| Type | What |
|---|---|
| `HistorySubject`, `HistorySubjectKind` | `new(Kind, Sid, SamAccountName)` with `UserPrincipalName`, `DnsDomain`, `NetBiosDomain`; `IsGroup`; `ToString()` without values |
| `DirectoryChangeKind`, `DirectoryChange` | Created, Enabled, Disabled, PasswordChanged, PasswordReset, LockedOut, Unlocked, Renamed, Deleted, MemberAdded, MemberRemoved; time, DC, event ID, succeeded (4723, 4724), actor name and SID, target name and SID, member DN and SID, old and new name, caller computer (4740), `EventRecordRef`. Names are `DOMAIN\name`, except the target of a 4740 (its domain field holds the caller computer) |
| `DirectoryChangeHistory` (static) | `Queries(subject, from, to)`; `Read(records, subject)` → deduplicated, newest first, records of another subject dropped; `AccountEventIds`, `MemberAddedEventIds`, `MemberRemovedEventIds`, `MemberEventIds`; `Subcategories(kind)`, `EventIdsOf(subcategory)`; `Probes(kind, records, from, to, hosts)` → `SubcategoryProbe` (host, subcategories, queries); `Evidence(kind, records, hosts)` → `SubcategoryEvidence` (host, subcategory, seen) |
| `LogonMethod`, `LogonEntry`, `LogonSourceSummary`, `LogonHistoryReport` | One attempt: time, DC, event ID, method (Kerberos ticket, service ticket, pre-authentication, NTLM, logon), succeeded, result `EventCode`, logon type, `AttemptSource`, workstation, address, service (4769). The report: entries newest first, sources (most failures first, then successes, then latest), `SuccessCount`, `FailureCount` |
| `LogonHistory` (static) | `Queries(subject, from, to, serviceTickets)`; `Requirements(serviceTickets)` (success and failure of 4776; 4769 only when asked) for `AuditEvidence`; `Analyze(records, subject, pdcEmulators)`; a group is rejected |
| `AccountEventNames` (internal) | The name forms and the in-memory account match, moved from `LockoutInvestigation` (behaviour unchanged) |

Reuse, do not copy: `AnalysisRecords.Prepare` (dedupe, order) and `PdcRetries` (an NTLM failure retried on the PDC
emulator is listed once), `ParsedSource.Of` (source), `EventCodes.ResultOf` (result), `AnalysisCodes.IsFailure`
(4769 is classified like 4768: audit keyword, else the status).
An attempt matched by its name (4625, a failed 4768 with the NULL SID, 4769) that names another domain or a computer is
dropped; 4776 has no domain (say so in the guide). A record with a real SID is the subject's only when the SID is.
The member event IDs match `SecurityEventCatalog` of the Watchdog; the service is not changed.

## 6. Presentation (`AdMng.Presentation/EventLogs`)

- `DcHistoryDocumentViewModel : EventLogDocumentBase, ISearchableDocument` – same base as the other documents (session,
  "not supported" banner, one run at a time, Stop, per-DC rows, status line). Members: `TimePresetOptions` /
  `SelectedTimePreset` / `CustomFrom` / `CustomTo`, `IncludeServiceTickets`, `IsGroup`, `ResultOptions` /
  `SelectedResult`, `SearchText`, `WindowText`, `Changes` / `SelectedChange` / `ChangesNote`, `Logons` /
  `SelectedLogon` / `LogonsNote`, `Sources`, `Notes`, `ChangeAuditRows`, `LogonAuditRows`, `IsResolvingNames`,
  `RunCommand`, `ExportChangesCsvCommand`, `ExportLogonsCsvCommand`, `OpenObjectCommand` (properties of the user or
  group), `OpenMemberCommand` (the other object of a membership row, found by its SID: the member in a group's history,
  the group in a user's), `WatchdogHistoryCommand`, `ShowInModelCommand` (an evidence or source row).
- The result filter narrows the logons and the sources; a change has no such choice. Ctrl+F narrows all three lists.
- The changes are shown as soon as pass 1 ends, the logons when pass 2 ends, the probes of both run last in one read.
  Stop before any log was read (the object, the DC list) leaves what an earlier run showed. A run that is given up (not
  stopped: another DC, a disconnect, a newer run that ends early) or fails during pass 2 keeps the changes shown and says
  that the logons were not read. *Domain controllers read*
  in the summary and the notes counts the DCs whose every pass completed; a DC whose log does not show that it covers
  the range is counted in a warning, and an empty list then says that the read is incomplete.
- The reverse DNS lookups start when the logons are shown and are not part of the run (Stop does not cancel them); a
  newer run or a closed tab does. A lookup is given 10 s.
- `DcHistoryRows.cs` – `DirectoryChangeRow`, `LogonHistoryRow`, `LogonSourceRow`, `SubcategoryEvidenceRow` (localized
  texts only; `ToString()` without values). Logon evidence uses the existing `AuditEvidenceRow`.
- `EventLogDocumentKind.History`, `EventLogDocumentRequest.ObjectDn`, `EventLogLauncher.OpenHistory(dn, name)`,
  `EventLogServices.CreateHistory(dn, name)`.
- `ShellViewModel.EventLogs.cs`: `OpenHistoryCommand`, palette id `events.history` (category *Object*). It takes the one
  selected user or group, else picks one from AD. One tab per object. The tab runs when it opens.
- Texts: `Localization/L.EventLogsHistory.cs`, keys `EvtHist.*`; new dynamic keys are added to `EventLogText.AllKeys()`.
  Both resx files get one block between `Track E – DC history : begin` and `end`. After a language change, lists are
  rebuilt and the selected values raised again.
- A subject that is not found, or is neither a user nor a group, uses `ShowUnavailable`.

## 7. Views and entry points

- `AdMng.App/EventLogs/DcHistoryView.xaml`: range and 4769 box, *Check*; the notes (above the tabs, so the warnings are
  seen on every tab, as in the lockout document); tabs **Changes**, **Logons** (with *Sources*), **Domain controllers**
  (evidence of changes and of logons, coverage). Virtualized lists, styles from `EventLogResources.xaml`. A group
  shows no *Logons* tab.
- `MainWindow.xaml`: the `DataTemplate`; `events.history` after `events.lockout` in the *Action* menu.
  `ObjectListView.xaml`: the same place in the context menu.
- No new window, so no window registration. The smoke test opens the document with the other event log documents.

## 8. Privacy and safety – what must never happen

- A record, row, name or address written to disk or to the diagnostic log (only the operator's CSV).
- A value from AD or from the operator concatenated into XPath or an LDAP filter.
- A write of any kind, to AD or to a computer.
- A password or credential logged or kept (the existing connector's rule).
- "No logons" or "no changes" shown as a fact when a DC failed, was stopped, dropped records or does not reach the range.
- "Not audited" concluded from a missing change event.
- Service tickets read without the box being checked.

Logon history is data about a person. There is no reason prompt (the operator's decision for track E, 2026-11).

## 9. Tests

- **Core**: each event ID to its kind, actor and names; the queries (SID and name forms, 4769 only when asked, names with
  quotes, `EventQueryXml.Build` accepts every query); the matcher selects exactly the subject's samples; other domain
  and other subject dropped; PDC retry counted once; sources summary; evidence never says "not audited" for changes;
  lockout tests unchanged. A test in `AdMng.Watchdog.Core.Tests` compares the member event IDs.
- **Presentation** (`FakeEventLogConnector`, `FakeDirectorySession`; new 4720–4781, member and 4769 samples in
  `EventLogSamples`): user and group runs; one DC denied; Stop keeps a partial result; coverage warning; language change
  keeps the choices; CSV with the note; one tab per object; not a user or group; all keys in both languages.
- **App**: view renders with data and without binding errors; menu places; smoke test (Windows CI).
- **Only a real Windows domain can confirm**: the exact field values (the name and realm in 4769, the SID in failed
  4768, `MemberName` as `-`, the case of names in 4776 and 4625), which subcategories are on by default, the time and
  volume on a busy DC, and that *Event Log Readers* is enough.

## 10. Decisions for the owner (safe defaults built)

1. Read service tickets (4769) by default? **No** – very many, and they show which servers a person used.
2. Ask for a reason before reading a person's history (GDPR, employee monitoring)? **No**, as for the lockout source.
3. History of deleted accounts (from the AD Recycle Bin or a typed name) in the next stage? **Not in stage 1.**

## 11. Three parts

1. **Core and tests**: section 5, the samples in `AdMng.Testing`, the Core and Watchdog tests of section 9.
2. **Presentation and tests**: section 6 with the resx block, the Presentation tests.
3. **App and documents**: section 7, smoke test, UI tests (keep the menu adjacency and count tests true); a guide chapter
   *Account and group history* in `docs/en/EVENT-LOGS.md` and `docs/DZIENNIKI-ZDARZEN.md` (same number; fix the links to
   the chapters after it); README rows in both languages; a `## Nowe: ...` section in `docs/releases/NEXT.md` before
   `## Sternik Watchdog` with an English summary paragraph; an *As built* chapter here.

## 12. As built

Parts 1 to 3 are done. What differs from the sections above, and what is not proven:

- **View** (`EventLogs/DcHistoryView.xaml`): the status line, the range, the 4769 box, the result filter and the search box
  in one wrap line, the range read, the notes, then the tabs. A group hides the 4769 box, the result filter, the *Logons*
  tab, the logon evidence and the logon export. Buttons: *Check* (Cancel while it runs), *Properties*, *History in
  Watchdog*, both exports, and *Properties of the group* (a user's history) or *of the member* (a group's) over the changes;
  Enter in the list does the same. Two new keys: `EvtHist.OpenGroup`, `EvtHist.OpenMember`. *Show in model* is offered on a
  logon evidence row that is probably not audited and on a change evidence row without a seen event, and only when the
  window has Group Policy services.
- **Entry points**: *Action* menu and the context menu of the object list, after *Find the lockout source…*; the command
  palette (`events.history`). No new window.
- **Tests**: `DcHistoryUiTests` (menu places, user and group histories, filters, search, a language switch) and the smoke
  test, which opens the document with the other event log documents; `XamlSourceTests` lists the view as a page with a
  status line. The UI tests and the smoke test run only on Windows CI and **have not run yet**; on Linux the app and the
  UI test project build without warnings.
- **Documents**: chapter *Account and group history* (6) in both guides (the two chapters after it moved to 7 and 8), the
  pilot scenarios E7 and E8, both READMEs and roadmaps, `docs/releases/NEXT.md`.
- **Still to be confirmed on a real domain**: section 9, last bullet.
