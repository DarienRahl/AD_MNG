# Track E, stage E3 – hardening readiness (design)

Roadmap line (README, *Track E*, stage E3): *Kerberos and RC4, NTLM and NTLMv1, LDAP signing and channel binding – who
will stop working*. This note designs a first stage of it. It builds on [e-event-logs.md](e-event-logs.md) (reader,
runner, audit evidence) and [e2-dc-history.md](e2-dc-history.md) (a document that reads every DC in passes). It adds no
new project and no new transport.

## 1. What stage 1 does

One document tab per connection window: **Hardening readiness**. The operator picks a time range and which of three
parts to check, then presses *Check*. The program reads every DC of the window's domain. It changes nothing.

| Part | Answers | Read from |
|---|---|---|
| Kerberos | Which accounts, services and source addresses used RC4 or DES. Which accounts are limited to them by their settings or keys | *Security* 4768, 4769; LDAP |
| NTLM | Which accounts and workstations used NTLM, and NTLMv1 | *Security* 4624, 4776 |
| LDAP | Which clients bind without signing, or with a simple bind in clear text | *Directory Service* 2889, 2886–2888 |

Every part says what has to be logged, what each DC logs, and how much was read. Proposed fixes are **text only**.

**Deferred** (the guide says so):

- Logs of member servers and workstations. NTLM logons to them are only there.
- *NTLM/Operational* events (8001–8004 and the newer NTLM auditing).
- KDC events of the *System* log added by the updates that phase out RC4.
- LDAP channel binding (3039–3041, 3074, 3075).
- Trust accounts, other domains of the forest.
- The raw events behind a row, saved results, HTML export.
- Checking the audit policy of the DCs from the Group Policy model before the read (the tab shows what the logs prove).
- Any fix applied by the program (GPO, account attributes, the DC's diagnostic level).

## 2. What is read

### 2.1 LDAP (the window's DC only)

1. The domain SID: `objectSid` of the domain head.
2. **Since when AES keys exist**: `whenCreated` of *Read-only Domain Controllers* (`objectSid` = domain SID + `-521`).
   The group appears with the first DC that can make AES keys. A password set before that date has probably no AES
   key. This is a rule of thumb; the text says *probably*. No group or no date: the password age is not judged, and the
   tab says so.
3. **krbtgt** (`-502`), read on its own because the account is disabled.
4. **Accounts at risk**, one paged search of the domain (500 per page), enabled users and computers
   (`sAMAccountType` 805306368 / 805306369, not `userAccountControl` bit 2) with any of:
   - `USE_DES_KEY_ONLY`;
   - `msDS-SupportedEncryptionTypes` present without an AES bit (`0x8`, `0x10`);
   - `pwdLastSet` from 1 to the AES date (left out when the date is unknown).
5. **Accounts seen in the events** (services and clients of the window's domain, at most 200 names, 50 per search) by
   `sAMAccountName`, to show their settings and password age next to what the tickets show.

Attributes: `objectClass`, `objectSid`, `sAMAccountName`, `userAccountControl`, `msDS-SupportedEncryptionTypes`,
`pwdLastSet`, `lastLogonTimestamp`, `servicePrincipalName`, `operatingSystem`. Filters are built with `LdapFilter` only.

Reasons of an account: **DES only**, **no AES allowed**, **password older than AES keys**. The bits are applied again in
memory. A value without any ticket type bit (`0x1`–`0x10`) counts as not set; `0x20` only asks for AES session keys, so
`0x24` still allows no AES ticket. The filter for *no AES* is therefore "a DES or RC4 bit and no AES bit". An unset
attribute is **not** a reason: what the DC then allows depends on its updates and settings, and the program does not
guess it. The list holds at most 5 000 rows and says when it was cut.

### 2.2 Events

The runner (`EventLogHostRunner`, at most 4 DCs at once, FQDN, the window's credential) makes two passes, so that each
log has its own coverage and access result.

**Pass 1, *Security*** (only the checked parts):

| Query | Condition |
|---|---|
| 4768, 4769 ticket | `TicketEncryptionType` in `0x1`, `0x3`, `0x17`, `0x18` |
| 4768, 4769 session key | `SessionKeyEncryptionType` in the same values |
| 4768 pre-authentication | `PreAuthEncryptionType` in the same values |
| 4768, 4769 refused | `Status` = `0xE` or `0xe` (the DC supports none of the types: it fails already) |
| 4624 NTLM | `LmPackageName` in `NTLM V1`, `NTLM V2`, `LM` |
| 4776 | success |

The session key and pre-authentication fields exist only in the newer form of 4768/4769. On an older DC those queries
match nothing. The tab says that these two are seen only where the DC logs them. **The field names are not confirmed on
a real DC.**

One event can match two queries. The aggregator counts it once: the session key query skips a record with a weak
ticket type, the pre-authentication query skips one with a weak ticket or session key type, and both skip a refused
request (status `0xE`), which the refused query counts.

How to read the types: the **ticket** type follows the service's keys (for a TGT: krbtgt). The **pre-authentication**
type follows the signing-in account. The **session key** type can be caused by the client or the service.

**Pass 2, *Directory Service*** (LDAP part): 2889 in the chosen range; 2886, 2887, 2888 from at least 25 hours before the
end of the range, because the summaries are written once a day.

**Aggregate, do not buffer.** A busy DC can log far more than 50 000 such events, and a dropped event could be the only
one of an account. The runner gets an optional **sink**: with it, each record goes to the aggregator instead of the record
buffer. The aggregator keeps counts per group, first and last time and the DC names. At most 20 000 groups per table;
past that, events of new groups are counted as *not listed* and the tab says so.

**Audit evidence.** Reuse `AuditEvidence`: requirements 4768 and 4769 success and failure (Kerberos Authentication
Service, Kerberos Service Ticket Operations; a refused request is an audit failure, so without failure auditing it is
not seen at all), 4776 success (Credential Validation), 4624 success (Logon). The aggregator keeps one record per DC,
event ID and outcome as proof; `AuditEvidence.Probes` reads one unfiltered record for the rest. States: seen, probably
not audited, unknown.

**Range**: last hour, 24 hours (default), 7 days, own dates (`EventLogTimeWindows`). Not saved.

**Names for addresses**: as in the DC history (`IHostNameLookup`, at most 64, 8 at a time, 10 s).

**Stop**: keeps what was read and says it is partial (`MarkPartial`).

## 3. What each table shows

| Table | One row per | Columns | Note |
|---|---|---|---|
| Tickets (Kerberos) | account, service, source address, TGT or service ticket, where (ticket, session key, pre-authentication, refused), type | count, first, last, DCs | refused first, then DES, then RC4 by count |
| Accounts (Kerberos) | account | kind (user, service account, computer, krbtgt), reasons, types allowed, password set, last logon, seen in the tickets | *not seen* is always "not seen in what was read" |
| NTLM | account, workstation, address, version, 4624 or 4776 | count, first, last, DCs | NTLMv1 and LM first |
| LDAP clients | client address, identity, binding type | count, first, last, DCs | port removed from the address |
| LDAP per DC | DC | signing not required (2886), simple and unsigned binds of the last summary (2887), refused binds (2888), details logged (2889 seen) | |
| Domain controllers | DC and log | state, access error, oldest event, covers the range | plus the audit evidence |

Three facts the tab states next to the tables, not only in the guide:

- **NTLM**: a 4624 on a DC is a logon **to that DC**. It is the only event here with the NTLM version. A 4776 covers
  NTLM checks of domain accounts for any server, but has **no version**. So an empty NTLMv1 list does not mean that
  nobody uses NTLMv1.
- `ANONYMOUS LOGON` often shows as NTLM V1 although no NTLMv1 password is used. It is counted apart and not listed as a
  client that will stop.
- **LDAP**: 2889 is logged only when *16 LDAP Interface Events* is 2 or higher on that DC. A 2887 counts the 24 hours
  before it. With a count above zero and no 2889 it means *binds happen, their clients are not logged* only when the DC's
  log was read completely, the range starts at or before the counted 24 hours and the log reaches that far back. A range
  that starts later says *no 2889 in the range* and asks for a longer one; anything else says *cannot tell*. No event at
  all means: cannot tell.

**Never "nothing found" when nothing could be read.** With no DC read the text is *nothing could be read*. With some DCs
missing, a log that does not cover the range, a stopped run, events left out by the row limit, or a DC where a success
audit the table needs is not proven by a record (4768 and 4769, or 4624 and 4776), an empty table says that the read is
incomplete and counts the DCs. Binds that 2887 counts and no 2889 names are said instead of an empty LDAP client list.

**An unreadable DC list** (the configuration partition cannot be read, or holds no DC) leaves the window's DC alone, and
there may be others. A warning note and the status line say so, no empty table of the event logs speaks of all DCs and
the summary counts the DCs read without an *of N*.

**Proposed fixes** (text, under the selected row):

| Finding | Text |
|---|---|
| DES only | Clear *Use only Kerberos DES encryption types for this account*, enable AES, change the password |
| No AES allowed | Check that the system supports AES, enable AES on the account, change the password |
| Password older than AES | Change the password. krbtgt: twice, with a pause longer than the maximum ticket lifetime |
| RC4 ticket or session, account looks fine | Check the client or application (old keytab or library) |
| NTLMv1 / LM | Find the client by workstation; then *LAN Manager authentication level*: refuse LM and NTLM |
| NTLM (any) | Find why Kerberos is not used (access by IP address, missing SPN) before NTLM is blocked |
| LDAP bind | Use LDAPS or SASL signing in the application; then require signing on the DCs |

## 4. What stays in memory, what is written

Records, aggregates, account rows and DNS names stay in the tab. Closing it drops them. Nothing goes to settings, temp
files or logs. The only file is a **CSV the operator asks for** (`EventLogExport.ExportCsvAsync`: formula protection and
the personal-data note). One command exports the table shown, with the rows that pass the search.

No change plan: stage 1 has no write.

## 5. Core (`AdMng.Core/EventLogs/Analysis`)

| Type | What |
|---|---|
| `HardeningParts` | flags: Kerberos, Ntlm, Ldap (`All`) |
| `HardeningQueries` (static) | `Security(parts, from, to)` and `DirectoryService(parts, from, to)`: the queries of both passes as `HardeningQuery(Kind, Query)`; `Requirements(parts)` for `AuditEvidence`; `DirectoryServiceChannel`, `SummaryLookback` (25 h) |
| `HardeningAggregator` | `Add(HardeningQuery, record)` (thread-safe, never throws for odd data), `Snapshot()` → `HardeningEvents`; the row limit is a constructor argument (default `MaxGroups`, 20 000) |
| `HardeningEvents` | `KerberosUse`, `NtlmUse`, `LdapClientUse`, `LdapDcSummary` rows (sorted as in section 3), the anonymous count, the not-listed counts, the evidence records, `AccountNames(domainSid, dnsDomain)` (the names of step 5 of section 2.1); `ToString()` of every type without values |
| `EncryptionTypes` | [Flags] of `msDS-SupportedEncryptionTypes` |
| `AccountKeyRules` | pure: `Evaluate(entry, AES date)` → [Flags] `AccountKeyRisk` (`None` = no reason), `AllowedTypes`, `KindOf` |
| `AccountKeyReader` | the LDAP reads of 2.1 with `CancellationToken`: `ReadContextAsync` (domain SID, AES date, krbtgt), `ReadAtRiskAsync` (hands each account over as it arrives, returns whether the list was cut at 5 000), `ReadByNamesAsync`; results are `AccountKeyInfo` |

Reuse: `EventCodes` (encryption codes, address and workstation normalizing), `AnalysisCodes`, `AuditEvidence`.

What the Presentation has to keep in mind: the runner's sink gets the `EventLogQuery`, so the document keeps the
`HardeningQuery` behind each query (by reference) to call `Add`. A 4768 row can carry the NULL SID (a refused request),
then its `AccountSid` is null and `Realm` says which domain it is. An `AccountKeyInfo` matches a row by SID or by
sign-in name without regard to case. The evidence holds one record per DC and outcome, so the `RecordCount` of an
`AuditEvidenceEntry` made from it is at most 1: `AuditEvidenceRow` shows that number as a count, and this tab must not.

## 6. Presentation (`AdMng.Presentation/EventLogs`)

- `EventLogHostRunner`: the optional sink `(query, record)` of `RunAsync`. With it no record is buffered or dropped and
  `EventLogRunResult.Delivered` counts them (`Total` includes them). Without it nothing changes.
- `HardeningDocumentViewModel : EventLogDocumentBase, ISearchableDocument`: `TimePresetOptions` /
  `SelectedTimePreset` / `CustomFrom` / `CustomTo`, `CheckKerberos` / `CheckNtlm` / `CheckLdap` (all on; at least one),
  `SearchText`; the tabs: `SelectedSectionIndex` (Kerberos, NTLM, LDAP, domain controllers),
  `SelectedKerberosTableIndex` (tickets, accounts), `SelectedLdapTableIndex` (clients, per DC), `ShownTable`.
- The six tables, each with a selection and an empty-list text: `Tickets` / `SelectedTicket` / `TicketsNote`,
  `Accounts` / `SelectedAccount` / `AccountsNote`, `NtlmRows` / `SelectedNtlm` / `NtlmNote`, `LdapClients` /
  `SelectedLdapClient` / `LdapClientsNote`, `LdapDomainControllers` / `SelectedLdapDomainController` /
  `LdapDomainControllersNote`, and `Hosts` (the base collection: one row per DC **and log**, `Security` rows first,
  `KindText` names the log) / `SelectedHost` / `DomainControllersNote`.
- `Notes`, `AuditRows` (`AuditEvidenceRow`; its count is **not** shown), `NtlmCaveat`, `AnonymousCaveat`, `LdapCaveat`,
  `FixText` / `HasFix`, `WindowText`, `IsResolvingNames`, `CanUseGroupPolicy`.
- `RunCommand`, `ExportCsvCommand` (parameter: a `HardeningTable`, or none for `ShownTable`; the `Hosts` table is not
  filtered), `OpenAccountCommand` and `OpenServiceCommand` (properties of a row; the parameter or the selected row),
  `ShowInModelCommand` (an audit, DC or source row).
- One `FixText` follows the selection of the table on screen (`ShownTable`). A row picked in one table of a tab drops the
  selection of the other. A ticket row's fix uses the accounts that can cause its type (service for a ticket, client for
  pre-authentication, both for a session key or a refusal); "the settings show no reason" is said only when they were
  all looked up.
- Order of a run: the DC list (`EventLogServices.ReadDomainControllerListAsync`, which says whether it is the domain's
  list; a Stop before it keeps what is shown), LDAP accounts (shown at once, only with the
  Kerberos part), pass 1, pass 2, probes, accounts seen (names not listed already, those of the most events first), DNS
  names. Each step shows its result when it ends; the per-DC LDAP rows appear when pass 2 ends.
- A run stopped, given up (another DC) or failed after it showed something is said to be partial.
- The accounts table holds krbtgt when it has a reason or the tickets name it.
- `HardeningRows.cs`: localized rows; `ToString()` without values.
- `EventLogDocumentKind.Hardening`, `EventLogLauncher.OpenHardening()`, `EventLogServices.CreateHardening()`.
- `ShellViewModel.EventLogs.cs`: `OpenHardeningCommand`, palette id `events.hardening` (category *Tools*). One tab per
  window. It does not run by itself.
- Texts: `Localization/L.EventLogsHardening.cs`, keys `EvtHard.*`, dynamic keys added to `EventLogText.AllKeys()`, one
  resx block `Track E – hardening readiness` in both languages. Lists, the DC and log rows included, are rebuilt on a
  language change and selected values raised again. The DC and log rows are made again from the last report of each, so
  also during a run.
- Rows in `EventLogs/HardeningRows.cs`, fix texts in `EventLogs/HardeningFixes.cs`.
- *Not supported* banner as in the other event log documents (not Windows, simple bind).

## 7. Views and entry points

- `AdMng.App/EventLogs/HardeningView.xaml`: range, three boxes, *Check*, search, export; the notes above the tabs; tabs
  **Kerberos** (tickets, accounts), **NTLM**, **LDAP** (clients, per DC), **Domain controllers**. The fix text under the
  table. Virtualized lists, styles of `EventLogResources.xaml`.
- `MainWindow.xaml`: the `DataTemplate`; `events.hardening` after `events.failedLogons` in *Tools*. No context menu, no
  new window.
- Smoke test: opens the document with the other event log documents. `XamlSourceTests` lists the view.

## 8. Privacy and safety – what must never happen

- A record, account, address or row written to disk or to the diagnostic log (only the operator's CSV).
- A value from AD or from the operator concatenated into XPath or an LDAP filter.
- A write of any kind: no account change, no GPO change, no registry change on a DC.
- A password or credential logged or kept.
- "Nobody uses RC4 / NTLMv1 / unsigned LDAP" shown or implied. The tab only says what was seen in what was read.
- "Not audited" without an unfiltered probe on a log that covers the range.

The tables are data about people and systems. There is no reason prompt (the operator's decision for track E).

## 9. Tests

- **Core**: every query builds (`EventQueryXml.Build`); each event kind to its row; no double count; `0xE` refused;
  anonymous apart; address with port, IPv6, `::ffff:`; the group limit; account rules (each reason, unset attribute,
  unknown AES date, krbtgt); the LDAP filter against `FakeDirectorySession`.
- **Presentation** (fake connector with new samples): a full run; one DC denied; nothing readable; Stop keeps a partial
  result; coverage warning; 2887 without 2889; a part unchecked; language change; CSV with formula protection; one tab
  per window; all keys in both languages; the runner without a sink behaves as before.
- **App**: the view renders with data and without binding errors; menu place; smoke test. They run only on Windows CI;
  written in this stage, **not run yet**.
- **Only a real Windows domain can confirm**: the names and values of the newer 4768/4769 fields; the order of the data
  in 2886–2889; which audit subcategories are on by default; whether *Event Log Readers* may read *Directory Service*;
  the time a busy DC takes; the *Read-only Domain Controllers* date as the start of AES keys.

## 10. Decisions for the owner (safe defaults built)

1. Read member servers too (NTLM and NTLMv1 to them are only in their logs)? **Not in stage 1**; the tab says so.
2. Should the program raise the LDAP diagnostic level on the DCs itself (for 2889)? **No**, text only: it is a registry
   write on a DC.
3. Default time range: **24 hours**, as in the other analyses, or 7 days (more complete, much slower)?

## 11. Three parts

1. **Core and tests**: section 5, the samples in `AdMng.Testing`, the Core tests of section 9.
2. **Presentation and tests**: section 6 with the runner sink and the resx block, the Presentation tests.
3. **App and documents**: section 7, smoke test, UI tests; a guide chapter *Hardening readiness* (chapter 7) in
   `docs/en/EVENT-LOGS.md` and `docs/DZIENNIKI-ZDARZEN.md` (move the later chapters and fix links to them); pilot
   scenarios in `docs/PILOTAZ.md` and `docs/en/PILOT.md`; README rows in both languages; a `## Nowe: ...` section in
   `docs/releases/NEXT.md` before `## Sternik Watchdog` with an English summary paragraph; an *As built* chapter here.

## 12. As built

All three parts of section 11 are on the branch of this stage. What a reader should know beyond sections 1 to 10:

**Core and Presentation** are as sections 5 and 6 say, with these differences:

- The audit requirements include failure auditing for 4768 and 4769: a refused request is an audit failure.
- Audit evidence is kept per DC, channel, event ID and outcome. The session key and pre-authentication queries skip
  refused requests, so the refused query alone counts them. Only the ticket type bits `0x1` to `0x10` of
  `msDS-SupportedEncryptionTypes` count as set.
- The **fix text and the row actions follow the table on screen** (`ShownTable`), not the section: with the tickets table
  shown, a row picked earlier in the accounts table is not spoken of. So the view binds the two sub-tab indexes.
- An empty Kerberos or NTLM table is also called incomplete when a DC that was read has no record proving the success audit.
- From the review of this stage: an unreadable DC list is said and no table claims all DCs (section 3); *their clients are
  not logged* needs a read that covers the 24 hours of the 2887 (section 3); without the date of the AES keys the empty
  accounts table and the fix text of a row do not speak as if password ages had been judged.

**App** (`AdMng.App/EventLogs/HardeningView.xaml`):

- Header with *Check* (an action button that is its own *Stop*) and *Export to CSV…*; one status line; the range, the three
  boxes and the search; the range shown and *Looking up DNS names…*; the notes (expander, open); the tabs; the proposed fix
  in a card below the tabs, shown only when there is one.
- Tabs *Kerberos* (*Tickets*, *Accounts*), *NTLM* (with its two caveats), *LDAP* (with its caveat; *LDAP clients*, *LDAP
  per domain controller*) and *Domain controllers* (the DC and log table, a splitter, what the DCs prove to log). Result
  lists are virtualized `GridView` lists; NTLMv1/LM, refused tickets, accounts with a reason and DCs with unsigned or clear
  text binds are coloured, and the text says the same.
- *Account properties* (tickets also *Service account properties*) above the table it acts on; Enter does the same.
- *Show in model* is a button in the audit table (probably not audited) and in the per-DC LDAP table (signing not required
  or binds that need it).
- The audit table has no count column: its `CountText` is at most one record kept as proof.
- Menu *Tools → Hardening readiness…* (`events.hardening`) right after *Failed logons…*; no context menu, no window. The
  smoke test opens the tab; `XamlSourceTests` lists the view among the pages with a status line;
  `HardeningUiTests` covers the menu place, the tabs, the fix text, the search, a language switch and a window that cannot
  read event logs.

**Documents:** chapter 8 of [EVENT-LOGS.md](../en/EVENT-LOGS.md) and [DZIENNIKI-ZDARZEN.md](../DZIENNIKI-ZDARZEN.md) (7
until the chapter *Logons on a computer* was added; the later chapters moved on by one), pilot scenarios E9 to E12, the README and roadmap rows and a section in `docs/releases/NEXT.md`.

**Not run:** the App UI tests and the smoke test (Windows only; the project compiles with no warnings on Linux, and the
numbers the UI test asserts were checked against the view model with a throwaway probe).

**Not confirmed on a real Windows domain:** the names and values of the newer session key and pre-authentication fields of
4768 and 4769; the order of the values in 2886 to 2889; which audit subcategories are on by default; whether *Event Log
Readers* may read *Directory Service*; the time a busy DC takes; the creation date of *Read-only Domain Controllers* as
the start of the AES keys.
