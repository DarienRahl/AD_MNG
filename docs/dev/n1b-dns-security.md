# Track N, stage N1b – DNS security review

Design note. Roadmap: [README – Track N](../../README.md#track-n--dns-and-dhcp-), "Security and health". N1a
([n-dns-dhcp.md](n-dns-dhcp.md)) built the readers this stage uses. This stage changes nothing in the directory and
makes no DNS server call.

## 1. Scope

### 1.1 What this stage does

A review of the AD-integrated zones, from LDAP on the window's DC, in the style of the AD CS security review: every
finding has a severity, a sentence about what was found, why it matters and what to do.

- Who may create or change records: the ACL and owner of every zone, and the ACLs of its records.
- `*` and `wpad` protection records: missing, or answering with an address.
- Zones with nonsecure dynamic updates.
- Zones with aging off that hold dynamic records which look stale.
- Members of `DnsAdmins` and `DnsUpdateProxy`.
- Core rules and Presentation view models, with tests. **Nothing visible**: no view, menu item, command, tree node or
  change in `src/AdMng.App`.

### 1.2 What it leaves for later

- The App view, its entry point and user documents (with a paragraph in `NEXT.md`): after the Certificates window – built
  since, see section 9.
- *Fix…* for a finding (N2, through the change plan).
- Other LDAP checks of the roadmap: DC locator records, dangling CNAMEs and delegations, SPNs without a record,
  records deleted by the server, zones in `CN=System`, zone scope containers, DHCP (N4).
- Checks that need the DNS server: global query block list, zone transfers, scavenging, plug-in DLL (N3).
- DNS rights in the *Uprawnienia* (U4b) tab, a readiness check line, an HTML report, account counts per group,
  names of another domain from the global catalog.

## 2. What is read

One session, one DC. No referrals. Every DN through `DistinguishedName`, every filter through `LdapFilter`. Paged
searches use the page size of the settings. Every step is cancellable and reports progress.

| Read | Filter and attributes |
|---|---|
| partitions and zones | `DnsZoneCatalogReader` of N1a; the review also asks for the zone DACL (SD flags owner + DACL) |
| object types | `AclObjectTypes.ReadAsync` (U4b) |
| domain SID, forest root SID | base reads of the domain heads, `objectSid` |
| domains of the forest | cross references of `CN=Partitions` with the domain flag (`systemFlags` 0x2), `nCName`: which zones are domain zones and which names belong to a child domain |
| group graph | `GroupGraph.ReadAsync` (U4) |
| records | per forward and reverse zone, one level, `(objectClass=dnsNode)`: `name`, `dnsRecord`, `dNSTombstoned`, `nTSecurityDescriptor` (owner + DACL) – one pass for all record checks |
| trustees not in the graph | `objectSid` OR searches, 50 per search: `name`, `sAMAccountName`, `objectClass`, `objectSid`, `memberOf`, `primaryGroupID`, `userAccountControl` |
| group members | OR of `memberOf` (the group and the groups nested in it) and `primaryGroupID`, the same attributes |
| members of other domains | `member` (ranged) of the group and of the groups nested in it |
| computers | only when a zone has aging off: all computer accounts (not the managed service accounts, as K1), `dNSHostName`, `sAMAccountName`, `userAccountControl`, `lastLogonTimestamp`, `whenCreated` |

**Memory only (rule 1).** Records are streamed and not kept. The review keeps counts and at most 20 example names per
finding. A new run, a session change or closing the tab drops everything. The only file is a CSV the operator asks for.

A partition not held by the DC, a zone or record the account may not read, a descriptor without a DACL, a missing group
or an unreadable computer list becomes a **note** ("not checked"). It never counts as "safe". So do:

- a zone that returns no node at all (a primary zone always has `@`): no record check says anything about it;
- an existing `*` or `wpad` node without a record: it is neither "missing" nor "answering";
- a zone without the dynamic update property (Samba provisions `_msdcs` without `dNSProperty`);
- an empty computer list (a domain has at least its controllers).

## 3. Rules

### 3.1 Trustees and rights

The U4 engine's parts are reused: `SecurityDescriptorSummary` (parser), `DirectoryAccessMask`, `AclObjectTypes`,
`GroupGraph`, `PrincipalClassifier` (Tier 0, broad, other). No second parser and no change to `DirectoryAclGrantSource`.

- Only allow ACEs count, as in U4b.
- **Tier 0** trustees are never reported: SYSTEM, domain controllers, Domain and Enterprise Admins, `DnsAdmins`,
  CREATOR OWNER and the like.
- **Broad** trustees: the classifier's set, plus a group that has a broad group nested in it. "Everyone, Anonymous or
  Guests" also means Domain Guests and a group with one of them nested.
- A finding lists one `PkiPrincipal` per trustee and right; full control stands alone.
- A user or computer named in an ACE or as owner is looked up, and is Tier 0 when it reaches a Tier 0 group.
- A SID of another domain stays unnamed. Its finding is *Information* with a note, and its message says the account
  could not be identified (the usual case is `DnsAdmins` of
  the forest root seen from a child domain). Delegations of such SIDs are a finding of their own, so they do not lower
  the delegations to local accounts of the same zone.

Rights that count: full control, write DACL, write owner, write properties (all, `dnsRecord`, `dNSTombstoned`,
`dNSProperty`, or an object type nothing names), delete (object, child, tree), create records (create child of any
class or of `dnsNode`).

- On a zone: ACEs on the zone itself, and inherited-by-children ACEs that reach `dnsNode` (note *applies to records*).
- On a record: only **explicit** ACEs (inherited ones are reported on the zone; `ProtectionRecordAnswers` uses both).
  The record's owner is not a finding; it is the account that registered it. Creating or deleting children means nothing
  on a node.

### 3.2 Findings

Severity is `PkiFindingSeverity` (Info, Low, Medium, High, Critical).

| Code | Condition | Severity |
|---|---|---|
| `NonsecureDynamicUpdate` | forward or reverse zone allows nonsecure updates | High; Critical for the domain zone and `_msdcs.*` |
| `AccountsCanCreateRecords` | forward or reverse zone: a broad trustee other than Everyone, Anonymous, Guests holds only *create records* | Info; note *factory setting* for Authenticated Users |
| `ZoneWritableByBroad` | a broad trustee holds any other right, or Everyone, Anonymous or Guests may create | Critical for full control, write DACL or owner; else High |
| `ZoneDelegated` | a trustee that is neither Tier 0 nor broad holds a right | Medium |
| `ZoneOwnerUnexpected` | the zone owner is not Tier 0 | Medium; High when broad |
| `RecordsWritableByBroad` | records (not `*`, `wpad`, `@`) with an explicit write right for a broad trustee; one finding per zone | High |
| `SensitiveRecordWritable` | `*`, `wpad` or `@` with an explicit write right for a broad or other trustee | High when broad, else Medium |
| `ProtectionRecordMissing` | a forward zone has no live `*` or `wpad` record (`_msdcs.*` zones skipped) | Low; note on `wpad`: the server's query block list may already block it |
| `ProtectionRecordAnswers` | `*` or `wpad` holds A, AAAA, CNAME, DNAME or NS | Medium; High when its owner is not Tier 0 or a broad trustee may write it |
| `AgingOffStaleRecords` | aging is off and at least *threshold* (default 1) dynamic records look stale | Low |
| `DnsAdminsMembers` | `DnsAdmins` has members (nested and primary group included) | High; Info when every member is Tier 0 anyway; Critical for a broad member |
| `DnsUpdateProxyMembers` | `DnsUpdateProxy` has members | Medium; High for a domain controller; Critical for a broad member |

Forwarders and stub zones get the ACL and owner rules only. So do root hints and trust anchors. No computer registers
records in them and `*` / `wpad` mean nothing there, so they get no `AccountsCanCreateRecords`. Zones being deleted are
skipped.

Who may write `*` or `wpad` (`ProtectionRecordAnswers`) comes from the record's own access list, inherited entries
included, so a record with inheritance turned off does not get the zone's entries. Only when that list was not read
are the zone's inheritable entries assumed.

**Group members** are accounts (users, computers, service accounts, foreign principals) reached through the group, its
nested security groups and their primary groups. An empty nested group is not a member. A broad group nested in it is
listed itself (Domain Users has every user), and nothing below it is read.

A domain local or universal group can also hold accounts and groups of other domains of the forest. No foreign
security principal is made for them and the window's DC does not hold them in this domain's partition, so only the
`member` values name them: a DN whose domain part is not the window's domain. They are listed by the first part of the
DN, not expanded, never Tier 0, counted, and a note says they were not checked. So a `DnsAdmins` with one of them is
never *Info*.

**Stale with aging off.** Time stamps are not refreshed then (roadmap), so their age proves nothing. A dynamic A, AAAA
or PTR record *looks stale* when the name it stands for (the node, or the PTR target) is in the window's domain and no
enabled, active computer has it. Computers are matched by `dNSHostName`, or by `sAMAccountName` for a direct child of
the domain. *Inactive* is K1's rule with the settings' `InactiveDays`. `@`, `gc`, `DomainDnsZones`, `ForestDnsZones`
and names starting with `_` are not judged. Names outside the domain are not judged and are counted; a name below
another domain of the forest (a child domain) is outside. Days are counted in UTC.

## 4. Contracts

Types with directory values override `ToString()` with codes and counts only.

### 4.1 Core – `AdMng.Core.DnsZones.Review`

| Type | Role |
|---|---|
| `DnsReviewOptions` | page size, inactive days, stale threshold, example limit (20), privilege level overrides (`Normalized()` brings them into range) |
| `DnsReviewStage`, `DnsReviewProgress` | stage (zones, principals, computers, records, groups), zones done and count, records read |
| `DnsReviewReader` | `ReadAsync(IDirectorySession, options, now, progress, ct)` → `DnsReviewSnapshot`; all directory reads; the records stage is reported before the first zone's records |
| `DnsReviewSnapshot`, `DnsZoneFacts`, `DnsZoneGrant`, `DnsRecordGrant`, `DnsSensitiveRecord`, `DnsRecordWriters` | the compact facts per zone: rights per trustee, `*` / `wpad` / `@`, broad record writers, stale count; trustees, group facts, notes |
| `DnsTrustee` | SID, name, class (`PrincipalClass`), DN (to open the account), *anyone*, *other domain*; a well-known principal has no name (the UI names it) |
| `DnsReviewGroup`, `DnsGroupFacts`, `DnsGroupMember` | members of `DnsAdmins` / `DnsUpdateProxy`: counts, flags over all members, the first members with their path (`PrivilegePathStep`) |
| `DnsReviewAnalyzer` | pure: `Analyze(snapshot)` → `DnsReviewResult` |
| `DnsReviewResult`, `DnsReviewNotice`, `DnsReviewNoticeCode` | findings (most severe first), notes (code and message arguments, listed on each code), zones and records checked, trustees by SID |
| `DnsFinding`, `DnsFindingCodes`, `DnsFindingCategory`, `DnsFindingNotes` | code, severity (`PkiFindingSeverity`), category (permissions, protection records, dynamic updates, aging, groups), zone DN and name, record name, group DN, message arguments (listed on each code), principals (`PkiPrincipal`, `Right` = a `DnsRight` name, account count -1), members, examples, total count, notes |
| `DnsRight`, `DnsAclEvaluator` | pure: ACEs and object types → rights per trustee, on the zone and on records (`Combine`, `Split`) |
| internal | trustee classification, computer index and stale rule, group member reader |

N1a readers gain **internal** overloads only: the SD parts to ask for, and an internal list of ACEs on `DnsZone` and
`DnsNode` (null when no DACL came back). Their public behaviour does not change.

### 4.2 Presentation – `AdMng.Presentation.DnsZones`

| Type | Role |
|---|---|
| `DnsReviewDocumentViewModel` | a `DnsDocumentBase`: load runs the review off the UI thread with progress and Stop; severity chips (`PkiSeverityChipViewModel`), zone filter (`DnsReviewZoneOption`, the zones with findings), text search (case and diacritics ignored); notes about what was not checked; a scope sentence (LDAP only, server settings not checked) |
| `DnsReviewRowViewModel` | severity, category, zone, record, title, message, explanation, what to do, principals (one line per trustee with its class and rights), members, examples, notes; `DnsReviewAccountLine` (text and DN to open), `DnsReviewHeadings` (*Copy*) |
| `DnsReviewRows` | pure: result → localized rows and "not checked" lines (at most 10 of one kind, the rest counted); takes the DNs of the conditional forwarders (no records to show) and the example limit |
| `DnsReviewText` | resource keys per code (`DnsFinding.<Code>.Title`, `.Message`, `.Explanation`, `.Recommendation`), the argument count per code, right, note, category and notice names, `AllKeys()` |
| `L.DnsReview` | keys of the view model |
| `DnsViewModelFactory.CreateReview()` | the only registration change; the shell calls it (section 9) |

`DnsDocumentBase` gains virtual texts for the title of the run, a failed run, a stopped run and the run-again action, so the
review says "Checking DNS security" and "Check again"; the zone and records documents are unchanged.

Commands: refresh, stop, *Show records* (`DnsRecordsRequest.ForZone` through `RequestDocument`; not for a group finding or a
conditional forwarder), *Open account* (property sheet: the group of a group finding, else the first trustee found in the
domain; a line passed as the parameter opens that account), *Copy*, *Export CSV* (`DnsExport`, formula protection, the shown
rows), *Clear filters*. Severity names and chip texts reuse `PkiEsc.Severity.*` and `PkiEsc.Chip.*`, trustee classes
`Pki.Class.*`. Every recommendation says what to do in the DNS or directory console. The review writes nothing (rule 5).

## 5. Secrets and privacy

No password, key or credential is read or taken. Zone and record names, addresses, account names and SIDs are directory
data: in memory only, never logged. The diagnostic log gets message keys, counts and result codes. Test data uses
`contoso.test`, documentation address ranges and Polish names.

## 6. Tests

- **Core**: evaluator vectors (mask, object types, inheritance), broad-by-nesting and account lookup, stale rule,
  every code with a positive and a negative case, notes for what could not be read, cancellation. The fake forest gets
  `AddSampleDnsReview()` (weak settings on top of `AddSampleDns()`, which existing tests use unchanged). A clean zone
  with factory ACLs gives only Info.
- **Lab** (`DnsZoneLabTests.Review.cs`, a partial of the N1a class, so the CI filter runs it): the provisioned zones give
  no false permission findings; a test zone with nonsecure updates, an `*` A record and a broad ACE gives the expected
  codes. The test removes what it made. Skipped without the DNS zones.
- **Presentation**: rows, chips and filters, Stop, session change, language switch, CSV, both languages have every key
  with matching placeholders.

Only a real Windows domain can confirm:

- the default ACLs of Windows zones and records, and that records written by secure dynamic update and by DHCP give no
  false findings;
- the ACL Windows puts on records of `DnsUpdateProxy` members (Samba does not do it);
- that time stamps stop being refreshed with aging off;
- `ForestDnsZones` seen from a child domain;
- the run time and traffic on large zones.

## 7. Decisions for the owner

Neither blocks the build. The defaults are used until answered.

1. How many stale-looking records make a zone with aging off a finding. Default: one.
2. Whether missing `*` and `wpad` records are reported in every forward zone, or only in the domain's zone. Default:
   every forward zone except `_msdcs.*`.

## 8. Work split

**Part 1 – Core.** `src/AdMng.Core/DnsZones/Review/`, the internal overloads of section 4.1 in the N1a readers,
`FakeDirectoryBuilder.Dns.cs` and `FakeSchema.Dns.cs`, tests in `tests/AdMng.Core.Tests/DnsZones/Review/`, the lab test.

**Part 2 – Presentation.** `src/AdMng.Presentation/DnsZones/DnsReview*.cs`, `L.DnsReview.cs`, `CreateReview()`, one
block in each of `Strings.resx` and `Strings.pl.resx` between the comments `Roadmap N1b – DNS security review : begin`
and `: end`, tests in `tests/AdMng.Presentation.Tests/DnsZones/`. It uses the Core types of part 1 and changes them
only where a test shows a fault.

## 9. As built – the views

**Entry points.** *Narzędzia → Przegląd bezpieczeństwa DNS…* (`tools.dnsReview`, under *Strefy DNS…*, also in the command
palette; no shortcut; needs a connection): `ShellViewModel.DnsZones.cs` keeps one review tab per window (`OpenDnsReview`);
it checks at once and selects the tab on a second use. *Pokaż rekordy* opens the records tab through
`DnsZonesServices.DocumentRequested`.

**View** (`src/AdMng.App/DnsZones/DnsReviewView.xaml`): the layout of *Przegląd bezpieczeństwa AD CS* – header with *Sprawdź
ponownie* (while it runs, its *Anuluj* is `StopCommand`) and CSV, status line, scope note and "not checked" notes, severity
chips, zone filter and search, the virtualized list (flat, most severe first) and the details beside it with *Otwórz* per
account or member of the domain, *Pokaż rekordy*, *Otwórz konto / grupę* and *Kopiuj* (also the context menu and Ctrl+C).
The severity dot and text styles moved to `src/AdMng.App/Pki/SeverityResources.xaml`, shared with the AD CS review.
The view model got `HasSelection` and `OpenText`.

**Tests.** `DnsShellTests` and `DnsReviewDocumentTests` (entry point and the two properties), `DnsReviewUiTests` (Windows
CI), the smoke test (`SmokeTest.DnsZones.cs`, disconnected). Guide: [DNS.md](../DNS.md#7-przegląd-bezpieczeństwa-dns),
English [en/DNS.md](../en/DNS.md#7-dns-security-review). Nothing has been seen on a screen; section 6 lists what only a
Windows domain can confirm.
