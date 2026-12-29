# Phase 6: rarer ADUC property tabs (first stage)

Design note. Written before the build; section 10 says what was built.
It covers the roadmap line *Rare ADUC tabs* of phase 6 (`README.md`, "Phase 6 – Delegation and governance").
The rules of [`CLAUDE.md`](../../CLAUDE.md) apply.

## 1. Scope

Three tabs of the property sheet that ADUC has and Sternik AD lacks. All are edited and applied like the other tabs.

| Tab (English / Polish) | Objects | Shown when |
|---|---|---|
| Dial-in / Telefonowanie | user, inetOrgPerson, computer | the schema defines `msNPAllowDialin` |
| UNIX Attributes / Atrybuty systemu UNIX | user, inetOrgPerson (all fields); group (GID only) | the schema defines `uidNumber` and `gidNumber` |
| Password Replication Policy / Zasady replikacji haseł | computer of a read-only domain controller (`PARTIAL_SECRETS_ACCOUNT`) | the schema defines `msDS-RevealOnDemandGroup` |

A tab needs a schema that was read. Without one the tab is not shown; the Attribute Editor still has the values.

The existing tabs do not show any of these attributes. The *Delegation* tab of a computer is a different thing and stays.

The stage defers:

- the RDS tabs (Environment, Sessions, Remote control, Remote Desktop Services Profile) and COM+. Their values live in
  `userParameters`, an undocumented blob;
- in Dial-in: caller ID (`msNPCallingStationID`), IPv6 attributes, and the "saved" attributes (`msRASSaved*`,
  `msNPSavedCallingStationID`);
- in UNIX: the NIS domain (`msSFU30NisDomain`), UNIX members of a group (`memberUid`, `msSFU30PosixMember`), computer
  objects, automatic choice of a free number;
- in the replication policy: the *Advanced* dialog (accounts that only authenticated, resultant policy for one account,
  prepopulating passwords) and a CSV export;
- FSMO roles and gMSA/dMSA from the same roadmap line.

## 2. Existing code to reuse

| Need | Use |
|---|---|
| Tabs, order, schema test | `PropertyPageFactory` |
| Fields, dirty marker, read-only reason, planner findings | `PropertyFieldViewModel`, `FieldsPageViewModel`, `FieldContext` |
| A tab with its own reads and status | `Pki.KeyCredentialsPageViewModel` (lazy read), `MembershipPageViewModel` (staged add and remove) |
| Applying | the sheet's `BatchRequest`, `IChangePlanner`, `ChangePlan`, `IBatchExecutor`, rollback. No new write path |
| Operations | `SetValuesOperation`, `AddValuesOperation`, `RemoveValuesOperation`. No new operation type |
| Picking a principal or a group | `IDialogService.PickObjectsAsync` |
| Names of many DNs | `DistinguishedNameBatch` |
| Large value lists | `IDirectoryReader.GetAllValuesAsync` (ranged), `RangedValues` |
| Well-known groups | `WellKnownRids`, `PrivilegedGroupCatalog` |
| Template braces in DNs | `TemplateLiteral.Escape` before `AddValuesOperation` |

## 3. Data read and written

Every read goes to the window's DC (rule 4). Every filter comes from `LdapFilter` (rule 3).

### 3.1 Dial-in

| Attribute | Meaning |
|---|---|
| `msNPAllowDialin` | `TRUE` = allow access, `FALSE` = deny, absent = control through NPS network policy |
| `msRADIUSServiceType`, `msRADIUSCallbackNumber` | callback: none, set by caller, always to a number |
| `msRADIUSFramedIPAddress` | static IPv4 address, stored as a signed 32-bit integer (first octet in the high byte) |
| `msRADIUSFramedRoute` | static routes, several values, `destination/prefix gateway metric` |

`msRADIUSServiceType` is not in the roadmap list. It is needed because the callback mode depends on it.

Rules for callback:

- read: a number means *always*; otherwise service type 4 means *set by caller*; otherwise *none*;
- *none*: clear the number; clear the service type only when it is 4;
- *set by caller*: service type 4, clear the number;
- *always*: service type 4 and the number. The number is required;
- a field that did not change writes nothing.

A route that does not parse stays as it is and is shown as text. It can be removed, not edited. A route parses when it is
three parts separated by white space, `a.b.c.d/0-32`, a gateway and a metric of 0 or more; any other value is kept as text.
New routes are built from destination, prefix length, gateway (default `0.0.0.0`) and metric (default 1). A typed address
is four decimal parts (leading zeros read as decimal); short forms are refused.

Operations: `SetValuesOperation` per changed attribute. An empty list clears.

### 3.2 UNIX attributes

| Attribute | Field | Check |
|---|---|---|
| `uidNumber` | number (users) | 0 to 2147483647 |
| `gidNumber` | number with the name of the group, and *Choose group…* (users); number (groups) | 0 to 2147483647 |
| `unixHomeDirectory`, `loginShell` | text (users) | schema syntax (IA5: ASCII only) |

Reads, both only while the tab is in use (they start when the tab is first shown and run again with later reads of the
object):

- the group of the current GID: `(&(objectCategory=group)(gidNumber=N))` in the domain, size limit 10. A typed number is
  looked up 300 ms after the last keystroke; an earlier lookup is cancelled;
- the account's direct groups with a GID (`memberOf`, `DistinguishedNameBatch`): a read-only list of name and GID. The
  primary group (`primaryGroupID`) is not in `memberOf`; it is found by `objectSid` (domain SID and that RID), added to
  the list and marked.

*Choose group…* reads `gidNumber` of the picked group and puts it in the field. A group without a GID is refused with a
message. A GID that no group has is shown as such; it is not an error.

Duplicates: the planner searches the domain for a written `uidNumber`
(`(&(|(objectCategory=person)(objectCategory=computer))(uidNumber=N))`) and, for a group, a written `gidNumber`
(`(&(objectCategory=group)(gidNumber=N))`). It adds a **warning** (`IssueCodes.Duplicate`; the same number written to
several objects of one run is `IssueCodes.DuplicateInBatch`, also a warning). The same applies to the bulk editor and CSV
import. A user's `gidNumber` may repeat.

### 3.3 Password replication policy

| Attribute | Meaning | Written |
|---|---|---|
| `msDS-RevealOnDemandGroup` | principals whose passwords may be cached (allowed) | add, remove |
| `msDS-NeverRevealGroup` | principals whose passwords are never cached (denied; wins) | add, remove |
| `msDS-RevealedList` | accounts whose secrets are on this RODC (computed by the DC) | never |

Allowed and denied are linked DN lists. They are written as additions and removals, never as a whole replace, so a
change made at the same time by someone else is kept. The planner does this for every multi-valued linked DN attribute
(`member` too): a removal and an addition of one list stay two changes of one modify request
(`AttributeEdit.ToChanges`); for other attributes such a mix is still a replace. Names and types of the entries are read in batches of 100.

The revealed list is read when the operator opens that part of the tab, with ranged retrieval, and shown in a virtualized
list with *Refresh*. `msDS-RevealedUsers` (metadata of the secrets) is never read.

Warnings (planner, both new `IssueCodes`):

- `RodcCachesPrivileged`: an addition to *allowed* of a privileged account or group (`adminCount=1`, a Tier 0 entry of
  `PrivilegedGroupCatalog`, the built-in Administrator, krbtgt, the account of a writable domain controller) or of a broad
  group (Domain Users, Domain Computers, *Users*, Authenticated Users, Everyone);
- `RodcDenyRemoved`: a removal from *denied* of a default entry (Administrators, Server Operators, Backup Operators,
  Account Operators, *Denied RODC Password Replication Group*, RID 572).

Both texts name the principal. A principal that cannot be read (another domain, deleted) gets no warning. The warnings
do not depend on the uniqueness check being on.

The sheet shows warnings only after Apply and a warning does not block. So the tab also asks for confirmation
(`ConfirmAsync`, destructive) when such an entry is added or removed. Declining leaves nothing staged, not even the
ordinary entries of the same pick. If the picked principals cannot be read, nothing is staged and the error is shown.
The operator is asked only for adding to *allowed* and removing from *denied*; removing a pending addition asks nothing.

A principal in both lists is marked: denied wins. Members of nested groups are not expanded.

## 4. Core types and view models

**Core** (`src/AdMng.Core/RareTabs/`):

- `DialInAccess`, `CallbackMode`, `DialInSettings` (read from a `DirectoryObject`; the operations of an edit);
- `FramedIpv4Address` (dotted text and stored integer), `FramedRoute` (parse and format, keeps the stored text);
- `UnixIdRules`, `UnixGroupReader` (by GID, the picked group, the `memberOf` groups with a GID);
- `PasswordReplicationRules` (is it an RODC, is a principal privileged, broad or a default deny; the attributes those
  checks read), `RevealedAccountsReader` (streams batches of named accounts);
- planner checks next to the uniqueness check (`Batch/Planning/RareTabValidation.cs`, run by `ChangePlanner` and
  `CsvImportPlanner`): duplicate UNIX numbers and the two RODC warnings;
- new `Attr` names, and the two `IssueCodes` with their `Issue.*` texts (a test requires a text for every code).

**Presentation** (`src/AdMng.Presentation/PropertySheets/`):

- Dial-in fields: `DialInAccessFieldViewModel`, `CallbackFieldViewModel`, `StaticAddressFieldViewModel`,
  `StaticRoutesFieldViewModel` (rows: `FramedRouteRowViewModel`) on a normal `FieldsPageViewModel` (`Pages.DialIn`);
- UNIX fields: `UnixIdFieldViewModel`, `UnixGroupFieldViewModel` (derives from it), `UnixGroupListFieldViewModel` (rows:
  `UnixGroupRowViewModel`) on a `FieldsPageViewModel` (`Pages.UnixAttributes`);
- `PasswordReplicationPageViewModel` (`Pages.PasswordReplication`) with `PrincipalRowViewModel` and
  `RevealedAccountRowViewModel`. Rows do not print names in `ToString`.

Two hooks are new on `PropertyFieldViewModel`: `ActivateAsync` (the tab was shown) and `EndOperations` (the sheet was
closed). `FieldsPageViewModel` passes both to its fields; only the UNIX group fields use them. The texts are under `L`
keys (`L.RareTabs`, three `L.Pages` entries) in the same resx block.

## 5. Views and entry points

The only entry point is the property sheet (double click, *Properties*, Alt+Enter, palette as today). No new menu item,
command, window or setting, so the menu tests and DI registrations do not change.

Tab order (ADUC): users get *Dial-in* and *UNIX Attributes* after *Member Of*. Computers get *Password Replication
Policy* after *Delegation* and *Dial-in* after *Managed By*. Groups get *UNIX Attributes* after *Managed By*.

Read-only reasons come from schema and effective permissions, as on the other tabs. The three staged lists are applied
with OK or Apply of the sheet.

`UnixGroupFieldViewModel` needs a template of its own (WPF takes the most derived type that has one). The App adds
templates for the new types in its own dictionary (`src/AdMng.App/RareTabs/RareTabTemplates.xaml`),
merged into the resources of the tab control of `PropertiesWindow.xaml` (the window's own resources are an implicit
dictionary that cannot take a merged one without re-indenting all of it). A merged dictionary cannot see the window's
resources with `StaticResource`, so `FieldChrome`, `SmallButton`, `SmallActionButton` and `ErrorText` are read with
`DynamicResource` there.

## 6. Privacy and safety

- Nothing is written to disk, registry or logs (rule 1). Values live in the view models and go with the sheet.
- The revealed list is sensitive. It is read on demand, never exported, copied only when the operator asks.
- No secret is read: no `msDS-RevealedUsers`, no password attributes. `msSFU30Password` is never requested.
- Every write goes through the change plan with validation, audit and rollback (rule 5). No write from a command.
- Never: replace a whole allow or deny list; change `msRADIUSServiceType` of another value without the operator changing
  callback; rewrite a route that was not edited; write to another DC.
- DNs and filters only through `DistinguishedName` and `LdapFilter`.

## 7. Tests and what only a real domain confirms

Tests use `FakeDirectorySession` with a new opt-in schema and sample data
(`FakeSchema.CreateWithRareTabs` / `WithRareTabs` in `FakeSchema.RareTabs.cs`; `FakeDirectoryBuilder.WithRareTabs` and
`AddRareTabsSample` in `FakeDirectoryBuilder.RareTabs.cs`), Polish names and `contoso.test`. Existing schemas do not
change, so existing page-list tests stay true.

- Core: address conversion (`10.0.0.1` is 167772161, `192.168.1.1` is -1062731519), route parsing, the callback table,
  duplicate and RODC warnings, group lookups, ranged revealed list, rollback of each change.
- Presentation: which tab appears for which object and schema; operations of every field; Apply on the fake; read-only
  without permission; RODC confirmation; lazy revealed read; revert.
- UI: each page renders in both languages with no binding errors; the smoke test checks that each new view model type
  has a template.

Only a real Windows domain (with NPS and an RODC) can confirm:

- ADUC shows what Sternik AD wrote, and the other way round (address, routes, callback mode);
- NPS honours the callback and route values;
- the auxiliary classes `posixAccount`, `shadowAccount`, `posixGroup` let the planner accept the attributes;
- `msDS-RevealedList` content, ranging, and who may read it;
- permissive modify of the two linked lists, and which delegated accounts may write each tab;
- SSSD or winbind reads the UNIX values as expected.

## 8. Decisions for the owner

The safe default is taken until the owner says otherwise.

| Question | Default |
|---|---|
| Write ADUC's "saved" dial-in values (`msRASSaved*`) when an option is turned off? | No. Only the live attributes are written; saved ones are left as they are |
| Block adding privileged accounts to the RODC allowed list? | No block. Warning and confirmation (ADUC allows it) |
| Block a duplicate `uidNumber` or group `gidNumber`? | Warning only |
| Suggest the next free `uidNumber` / `gidNumber`? | No |

## 9. Parts

1. **Core with tests.** The types of section 4, the planner checks, the `Attr` names and the two `IssueCodes` with their
   texts, the opt-in fake schema and sample data. The texts open one block before `</root>` in `Strings.resx` and
   `Strings.pl.resx` (`<!-- Roadmap phase 6 – rare tabs : begin -->` … `<!-- Roadmap phase 6 – rare tabs : end -->`).
2. **Presentation with tests.** View models, factory changes, `L` keys and their texts in the same block.
3. **App and documents.** Templates and page registration, smoke test, UI tests, the guide `docs/ADUC-TABS.md` and
   `docs/en/ADUC-TABS.md` (same name, so no entry in `check_docs.py`), README rows (both languages), a
   `## Nowe: rzadsze karty właściwości` section in `docs/releases/NEXT.md` before `## Sternik Watchdog` with an English
   summary paragraph, and the "as built" chapter of this note.

## 10. As built

All three parts are built, tested against the fake directory only. Nothing was seen on a screen: WPF does not run on
Linux, and the UI tests and the smoke test of the views run on the Windows CI.

- **Core** (`src/AdMng.Core/RareTabs/`, `Batch/Planning/RareTabValidation.cs`) and **Presentation**
  (`PropertySheets/DialInFields.cs`, `UnixFields.cs`, `PasswordReplicationPage.cs`) as in section 4. Differences: the
  same UNIX number written to several objects of one run is a warning with `IssueCodes.DuplicateInBatch`; `IsPrivileged`
  also counts the account of a writable domain controller and `IsBroad` also *Users*, Authenticated Users and Everyone; the
  UNIX group list includes the primary group (found by `objectSid` and `primaryGroupID`) and marks it.
- **App** (`src/AdMng.App/RareTabs/`): `RareTabTemplates.xaml` has a template for every new field and page type (the
  routes, group and account lists and the replication tab's two parts are lists; the list of revealed accounts is
  virtualized). `RareTabListBehaviors.cs` holds what a dictionary cannot wire: a double click on a row and the selection of
  the revealed list for *Copy name*. Delete removes a route or a policy entry, Enter opens a row, Ctrl+C copies the
  selected account names. No new window, command, menu item or registration. `SmokeTest.RareTabs.cs` checks that every new
  type has a template of its own that loads; `tests/AdMng.App.UiTests/RareTabs` renders each tab over the fake directory
  in English and Polish.
- **Texts**: `L.RareTabs`, three `L.Pages` keys and the two `Issue.*` texts, in one block of both resx files.
- **Documents**: [ADUC-TABS.md](../ADUC-TABS.md) and its English twin.

Changes made from the property sheet cannot be undone from the session log yet, as for every other tab; the change plan
itself records them and Core tests show that its rollback restores the values.

Still to confirm in a real domain: section 7.
