# Track N, stage N2 – DNS record changes through the change plan

Design note. Roadmap: [README – Track N](../../README.md#track-n--dns-and-dhcp-), *Changes through the change plan*.
It builds on [n-dns-dhcp.md](n-dns-dhcp.md): the N1 readers, parsers and views. This is the first DNS write stage.
Nothing of it has run against a Windows DNS server.

## 1. Scope

### 1.1 What this stage does

- Adds, changes and deletes **one record** of type A, AAAA, CNAME, PTR, TXT, MX or SRV.
- Only in forward and reverse **primary** zones stored in AD.
- Starts from a zone's records tab. Change and delete also work on search results.
- Every write is a change plan: preview, validation, execution, audit, report, PowerShell tab, undo.

### 1.2 What it leaves for later

- NS, SOA and all other types. They stay read-only.
- Zones: create, delete, properties, ACL, owner. Stub zones, forwarders, root hints, trust anchors.
- A PTR record made or removed together with an A or AAAA record.
- Raising the zone serial (the SOA record). A choice of aging per record.
- Many records at once, CSV import, paste. Nodes with more than 1 500 values (they cannot be changed).
- Fixes from the security review (`*`, `wpad`), the *DNS* tree node, DNS server calls (RPC, CIM), DHCP.

## 2. Data

### 2.1 Read while planning

Everything is read again when the plan is made, from the window's DC (rule 4). Rows on screen are never trusted. No
referrals. DNs are built with `DistinguishedName.Child`, filters with `LdapFilter` (rule 3).

| What | How |
|---|---|
| zone | `DnsZoneCatalogReader.ReadZoneAsync(session, zoneDn, …)` |
| node | base read of `DC=<name>,<zone DN>`: `objectClass`, `name`, `dnsRecord`, `dNSTombstoned`, `nTSecurityDescriptor` (owner only). Not found = a new name |
| zone apex | base read of `DC=@,<zone DN>`, `dnsRecord`: the SOA serial and minimum TTL |
| rights | `GetEffectivePermissionsAsync`: `dnsNode` creatable below the zone, `dnsRecord` writable on the node |
| domain controller names | paged subtree search of the domain: `(&(objectCategory=computer)(\|(…BitAnd 8192)(…BitAnd 67108864)))`, `dNSHostName` |
| owner of the node | one search by `objectSid`: is the owner a computer or a managed service account |

### 2.2 Written

Only `dnsNode` objects, only `dnsRecord` and `dNSTombstoned`. Never a zone, never a security descriptor, never an owner.

| Case | LDAP request |
|---|---|
| new name | add `dnsNode`: `objectClass`, the new `dnsRecord` value, `dNSTombstoned` = `FALSE` |
| add to a name | modify: add one `dnsRecord` value |
| add to a deleted name | modify: delete the tombstone value, add the new value, `dNSTombstoned` = `FALSE` |
| change | modify: delete the old value, add the new value |
| delete, other records stay | modify: delete that value |
| delete the last record | modify: delete the value, add one tombstone value, `dNSTombstoned` = `TRUE` (as the DNS server does; the object stays) |

Records that are not touched keep their bytes. The program does not rewrite them. A tombstone value found next to the
last record is replaced, so a deleted name keeps one. The apex is never marked as deleted.

### 2.3 Memory

Record bytes, names, targets, texts and owners live in the editor, the plan and the preview only. Nothing is cached.

## 3. Rules

### 3.1 The encoder

`DnsRecordEncoder` writes the header and data of [n-dns-dhcp.md 3.1](n-dns-dhcp.md#31-dnsrecord). It is the inverse of
`DnsRecordParser` for the seven types and for the tombstone. Its input is a structured **spec**, not the display text.
`DnsRecordSpec.TryDecode` reads a spec back from a parsed record. It returns null when the record cannot be written back
exactly: a label with `.`, `\` or unprintable characters, a string that is not UTF-8 or has control characters, or
header reserved bytes that are not zero. As the proof, the decoded spec is encoded again and must give the same bytes.
Such a record can be deleted (by its bytes) but not changed.

### 3.2 Header values

| Field | New record | Changed record |
|---|---|---|
| version, rank, flags | 5, `0xF0`, 0 | rank and flags of the old record |
| serial | the zone's SOA serial as read; the SOA record is **not** written | the same |
| TTL | typed; proposed: the SOA minimum TTL (3600 without one) | typed; proposed: the old TTL |
| timestamp | 0 (static) | 0 (static): scavenging never removes what an operator set |

A tombstone has version 5, the deletion time as data and every other header field 0.
Without a readable SOA record nothing is added or changed.

### 3.3 Name and data

- Name: relative to the zone. Empty, `@` and the zone name mean the apex. A trailing zone name is cut off. In a reverse
  zone a typed IP address becomes its reverse name.
- Labels: 1 to 63 UTF-8 bytes; letters (any alphabet), digits, `-`, `_`; no `-` first or last; `*` only as the whole
  first label. Full name at most 253 bytes.
- A: four-part IPv4 (`DnsSearchQuery.TryParseAddress`). AAAA: IPv6 without a zone index.
- CNAME, PTR, MX, SRV targets: a full name (the dot is added). One label alone gets a warning. SRV may use `.`. An IP
  address is refused as a target.
- Typed names and targets are put into composed form (NFC); a combining mark may follow a letter. An absolute name
  (with the final dot) outside the zone is refused.
- MX preference, SRV priority, weight and port: 0 to 65535. TTL: 0 to 2 147 483 647 seconds.
- TXT: one string per line, each at most 255 UTF-8 bytes; the whole data at most 65 535 bytes.
- CNAME: never at the apex, never next to another record of the name, and nothing next to a CNAME.
- A record with the same type and data already on the name is an error. A change that changes nothing is a no-op.

### 3.4 Protected and sensitive names

**Protected**: a warning in the preview and a typed confirmation, for add, change and delete.

- the apex `@` (NS and SOA there cannot be edited at all),
- DC locator names: every name of a `_msdcs.*` zone; names with a `_msdcs` or `_sites` label; `_ldap`, `_kerberos`,
  `_kpasswd`, `_gc` under `_tcp` or `_udp`; `gc`; `DomainDnsZones`, `ForestDnsZones` and names below them,
- the host name of a domain controller of the window's domain.

**Warnings only**: a record with a timestamp (for an addition: any record of the name), or a node owned by a computer or
managed service account (the client may register it again or overwrite it; the owner is not changed); `*` and `wpad` as
the first label; A or AAAA in a reverse zone, PTR in a forward zone. **Information**: a dynamic record becomes static; a
new name in a zone with secure updates only belongs to the operator's account, so a computer of that name cannot update
it.

**Every deletion** needs a typed confirmation: the full name of the record (the zone name for `@`). The plan's payload
says so for the step of an undo plan too (`DnsRecordChange.ConfirmationText`), where removing what was added is a
deletion; the preview has to ask it there as well (the existing window asks only on the first plan).

## 4. Change plan

A plan holds one object (the node) with one step, `ChangeAction.WriteDnsRecords`, and its payload
`PlannedChange.Dns` (`DnsRecordChange`, like `PlannedChange.CertificateAuthority`): zone name, node name, creates the
node or not, all values as read (*expected*), values *removed* and *added*, `dNSTombstoned` before and after, and whether
the name is protected.
`AttributeChange` is not used, and `dnsRecord` does **not** join `PipelineValues.HexEncodedAttributes`: the batch
editor, CSV import and attribute editor still cannot write it.

Add the new enum value **before** `IssueCertificate`: a test expects the six CA actions to be the last values.

- **Execution** (`BatchExecutor.Dns.cs`): for an existing node read it first. It must still be a `dnsNode` with exactly
  the expected values and `dNSTombstoned`. If not, fail with `ConflictMessagePrefix` and write nothing. Then send one
  modify with deletes and adds, so a value removed meanwhile also fails at the DC. A retry after a time-out that finds
  the wanted state counts as success. A new node that already exists is a conflict.
- **Undo** (`RollbackPlanner.Dns.cs`): the same step the other way round: expected = the state after, removed and added
  swapped, the old bytes restored exactly. The undo of a **new** name does not delete the object: it writes a tombstone,
  so a record registered there meanwhile is a conflict, not a loss. A deletion is undone by the values kept in the plan.
  The warnings of a protected name stay on the undo plan.
- **Audit and CSV report**: attribute `dnsRecord`, old and new as readable text (`DnsRecordText`), not hex; a second
  entry for `dNSTombstoned` when it is written.
- **PowerShell tab** (`ObjectPlan.PowerShell`, module `DnsServer`, `-ComputerName $server`):
  `Add-DnsServerResourceRecord…` and `Remove-DnsServerResourceRecord`. A change is a remove and an add. It is a
  reference: the cmdlets talk to the DNS service, not to LDAP. A TXT record of several strings is written with `dnscmd`
  (the cmdlets write one string). For a record that cannot be decoded exactly the script only warns: removing it by type
  would remove the name's other records. A script of DNS steps needs no ActiveDirectory module.

### 4.1 Issue codes (`DnsIssueCodes`, each with `All` and resx texts)

Errors: `DnsZoneNotEditable`, `DnsTypeNotEditable`, `DnsNameInvalid`, `DnsDataInvalid`, `DnsTtlInvalid`,
`DnsCnameConflict`, `DnsCnameAtApex`, `DnsDuplicateRecord`, `DnsRecordGone`, `DnsNodeTruncated`, `DnsSoaNotReadable`
(rights: the existing `CannotCreateChild` and `NotWritable`). Warnings: `DnsApexRecord`, `DnsLocatorRecord`,
`DnsDomainControllerName`, `DnsClientRecord`, `DnsWildcardOrWpad`, `DnsUnusualForZone`, `DnsTargetSingleLabel`.
Information: `DnsBecomesStatic`, `DnsNameOwnedByOperator`, and the existing `NoChange` for a change that changes
nothing. All findings are on the object; `DnsIssueCodes` documents their arguments.

## 5. Core types

| Type | Role |
|---|---|
| `AdMng.Core.DnsZones.Changes.DnsRecordSpec` | the data of one record; `DnsAddressSpec`, `DnsHostSpec` (CNAME, PTR), `DnsMxSpec`, `DnsSrvSpec`, `DnsTextSpec`; `TryDecode(DnsRecord)` |
| `DnsRecordHeader`, `DnsRecordEncoder` | `Encode(spec, header)`, `Tombstone(time)` |
| `DnsRecordRules`, `DnsProtectedNames`, `DnsIssueCodes` | section 3; `DnsRecordRules` also says which zones and types can be edited |
| `DnsRecordRequest` | add, change or delete: zone DN, node name, spec, TTL, the old value's bytes, the title; `Change` and `Delete` take the node's DN (`DnsNode.Dn`), not its escaped display name |
| `DnsRecordPlanner`, `DnsRecordPlan` | `PlanAsync(session, request, ct)` → `ChangePlan` and the text to type (or null) |
| `DnsRecordText`, `DnsPowerShell` | readable text of a value; the cmdlets of a step |
| `AdMng.Core.Batch.DnsRecordChange` | the payload of the step |

Request, spec and payload override `ToString()` with type and counts only.

## 6. Presentation (`AdMng.Presentation.DnsZones`)

| Type | Role |
|---|---|
| `DnsRecordEditorViewModel` | modal editor: add or change. Name and type are fixed for a change. Fields per type, TTL, live validation (a `…Error` property per field, null when fine or not used by the type), the full name shown. Result: a `DnsRecordRequest` |
| `IDnsDialogs` | `ShowRecordEditorAsync`, `ShowPlanPreviewAsync`; an unavailable fallback for hosts without windows |
| `DnsRecordsDocumentViewModel` (new partial `.Changes.cs`) | `AddRecordCommand`, `ChangeRecordCommand`, `DeleteRecordCommand`, why one is off (`…RecordDisabledReason`); plans off the UI thread with the status line and Stop; opens `ChangePlanPreviewViewModel` with notes and the typed text; reads the tab again after a change and selects the added or changed record, found by its bytes (the old one after an undo, else none: never another record of the name) |
| `DnsZonesServices` | also gets `BatchEngines`, `IDnsDialogs` and the planner (a singleton) |
| `ChangePlanPreviewRequest.UndoConfirmation` (`PlanConfirmation`) | the typed confirmation of the undo plan: for a DNS step its `ConfirmationText` |
| `PreviewBuilder` (`PreviewModels.cs`), `DirectoryChanges` | rows *before → after* per record and one for the state of the name (new, deleted, in use); a new node is *Created* |

*Add* needs an editable zone tab (off on a search tab). *Change* and *Delete* need a selected row with a record of the
seven types in an editable zone, not deleted, not truncated. A record that cannot be decoded exactly offers *Delete*
only. All three are off without a connection, while the tab is read, and while a change is edited, planned or previewed.
The editor proposes the SOA minimum TTL (3600 without an SOA record) from the apex as the tab read it; while the apex is
not read the field is empty and the planner takes the proposal. A session that ends while the editor is open or the plan
is made: nothing is previewed.

Preview notes: the DC written to; DNS servers see the change after replication and their next directory poll (default
3 minutes); secondary servers transfer it only after the serial grows.

## 7. Views and entry points

- Records tab header: *Add record…*, *Change…*, *Delete…*. The list gets a context menu with the same three, Enter and
  double click for *Change*, the Delete key for *Delete*.
- New window `DnsRecordEditorWindow`, registered with `AddWindow`; `DialogService.DnsZones.cs` implements `IDnsDialogs`
  (the preview window is the existing one, with `ExecuteByEnter = false`: it opens right after the editor, whose OK is
  the default button, and a second Enter must not write).
- No new menu, palette, tree or tab entry. Tools menu counts stay as they are.

## 8. Privacy and safety – what must never happen

- A write outside the change plan, or to anything but `dnsRecord` and `dNSTombstoned` of a `dnsNode`.
- A write over a node that changed since the preview.
- A change of NS or SOA records, a zone object, an ACL or an owner.
- A protected record or a deletion without its warning and typed confirmation.
- A name, address, text or owner in a log or on disk (a CSV the operator saves is the only file). The audit stays in
  memory.
- A DNS query or a connection to a DNS server.

## 9. Tests

- **Core**: round trips for every type and the tombstone (encode → parse → decode, and Samba-packed bytes → decode →
  encode); name and data rules; the planner on `FakeDirectorySession` with `AddSampleDns` (each row of 2.2, CNAME
  conflicts, protected names, rights, truncated node); executor conflict and retry; undo gives the old bytes back;
  audit, report, PowerShell.
- **Lab** (`DnsZoneLabTests.Writes.cs`, Samba, skipped without the DNS zones): add, change and delete through the
  pipeline in a test zone; `samba-tool dns query` shows the same data; undo; a change made by `samba-tool` in between is
  a conflict.
- **Presentation**: editor validation, command states, confirmation text, preview rows, refresh, resources.
- **UI** (Windows CI): the three commands, the editor, a preview; the smoke test renders the editor disconnected.

The Samba lab differs from Windows in one point that matters here: its DNS server removes the `dnsNode` object when it
deletes a name's last record, where the Windows server writes a tombstone. The program does what Windows does.

**Only a real Windows domain can confirm:**

- the DNS server picks up these LDAP writes at its poll, without a zone reload;
- serial numbers: the server accepts a record with the current SOA serial; what secondaries and `NOTIFY` do, since the
  SOA record is not written;
- the tombstone it writes and accepts, and when it removes the node;
- aging: a static record is never scavenged; what a client does after its record was changed or deleted;
- secure dynamic update on a name the operator created;
- the rights of *DnsAdmins* and of a plain user on zones and nodes;
- the `DnsServer` cmdlets of the PowerShell tab.

## 10. Decisions for the owner

Each has a safe default, built as written.

| Question | Default |
|---|---|
| D1. Is an added or changed record static? | yes, scavenging cannot remove it |
| D2. Raise the zone serial (write the SOA record)? | no, the SOA record is not touched |
| D3. Apex, DC locator and DC host records: block, or allow with a warning? | allow with a warning and a typed confirmation |
| D4. Offer the matching PTR record with A and AAAA? | not in this stage |

## 11. Work split

Other roadmap work edits the shared files at the same time (`ChangePlan.cs`, `BatchExecutor.cs`, `PreviewModels.cs`,
`Strings*.resx`): keep those edits small and additive. New resx entries go into one block between
`<!-- Track N – DNS writes : begin -->` and `<!-- Track N – DNS writes : end -->`, directly before `</root>`.

**Part 1 – Core, with tests.** `src/AdMng.Core/DnsZones/Changes/`, `Batch/DnsRecordChange.cs`, `Batch/ChangePlan.cs`,
`Batch/BatchExecutor.cs` and `BatchExecutor.Dns.cs`, `Batch/RollbackPlanner.cs` and `RollbackPlanner.Dns.cs`,
`Batch/BatchReportExporter.cs`, Core tests, the lab tests. Only one Presentation touch: the resx entries
`ChangeAction.WriteDnsRecords` (en, pl), because a localization test asks for every action.

**Part 2 – Presentation view models and services, with tests.** Section 6, the `L.*` keys and the strings (the issue
texts too, with `DnsIssueCodes.All` added to the localization test), registration, `ConnectionLifetimes`, Presentation
tests.

**Part 3 – App and documents.** Section 7; the registration, `SmokeTest.DnsZones.cs`, UI tests; `docs/DNS.md` and
`docs/en/DNS.md` (the title no longer says read-only; a new chapter *8. Record changes* before the chapter of what
is not covered, which becomes 9 – update the two README links to it); README rows in both languages; in
`docs/releases/NEXT.md` a `## Nowe: ...` section before `## Sternik Watchdog`, an English summary paragraph, and the
sentences there that call DNS read-only; an *As built* chapter here. `CLAUDE.md` is not edited.

## 12. As built

Sections 1 to 9 were built as written unless said below, in three commits after this note: Core, Presentation, then the
views and the documents. What a later reader needs on top:

- **Views (section 7).** The records tab header has the three buttons before *Refresh*; each gives its `…DisabledReason`
  as a tool tip (also shown on the disabled button) and as automation help text. The list's context menu has the same three
  commands, Enter and a double click change, the Delete key deletes. The editor (`AdMng.App/DnsZones/DnsRecordEditorWindow`)
  has no status line, because it starts no operation: a field's message stands under the field and an ended session is a
  note. A change shows the name and the type but cannot edit them. No menu, palette, tree or tab entry was added.
- **Dialogs.** `DialogService.DnsZones.cs` implements `IDnsDialogs`; the change plan preview is the window the Group Policy
  changes use. `AddAdMngDnsZones` takes the window's dialog service, so there is no registration of its own.
- **Tests.** Core and Presentation tests, the lab tests against Samba (`DnsZoneLabTests.Writes.cs`), the smoke test (the
  editor disconnected: every type, a new record and a change) and one UI test in `DnsUiTests` (buttons, context menu,
  editor, preview, typed confirmation). The UI test and the smoke test run only on Windows and have not run yet.
- **No CSV report button.** The change plan preview window has none (only the batch editor offers the report), so a DNS
  change is exported through the session log. `BatchReportExporter` knows the DNS step (section 4) for plans that reach it.
- **Undo title.** The title of an undo plan starts with the English "Rollback:" also in Polish. This is how
  `RollbackPlanner` already behaves; it was not changed here.
- **`CLAUDE.md`** still calls `AdMng.Core/DnsZones` a read-only model; it was left to the owner.

