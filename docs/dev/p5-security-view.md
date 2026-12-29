# Phase 5: read-only Security view of an object (first stage)

Design note. Written before the build. An "as built" part is added when the stage is done (sections 6a, 6b and 6c).
It covers the roadmap item *Security tab (view only)* of phase 5 (`README.md`, "Phase 5 – Helpdesk+ and security").
The rules of [`CLAUDE.md`](../../CLAUDE.md) apply.

## 1. Scope

The ADUC Security tab of one object, readable. The stage builds Core and Presentation. Nothing is visible yet.

It shows:

- the owner, and whether inheritance from the parent is disabled (protected DACL);
- every entry of the DACL, in DACL order: principal name, allow or deny, rights in words, what it applies to,
  explicit or inherited, and from which object it is inherited when that can be told exactly;
- a mark on risky entries;
- a mark on entries that belong to the settings of [p5-acl.md](p5-acl.md), and the state of those settings;
- a filter, grouping by principal, and a CSV export that the operator asks for.

It never writes to the directory.

It defers:

- the App view (the tab), so also the entry in `PropertyPageFactory`;
- the SACL (auditing). It is never asked for;
- effective access. A mark is about one entry, not about what a person can do in the end;
- editing permissions;
- names for SIDs of trusted forests (that needs LSA, not LDAP) and for `sIDHistory` values;
- marking the entries that come from the class default (`defaultSecurityDescriptor`);
- a report over many objects, and a `Get-Acl` export.

## 2. Existing code to reuse

| Need | Use |
|---|---|
| Parsing the descriptor | `SecurityDescriptorSummary.TryParse` and `SecurityDescriptorAce`. No second parser |
| Protected DACL | `DaclEditor.IsProtected` |
| Reading a DACL with SD flags | `DirectorySearch.SecurityDescriptorParts` and `DaclReads` |
| Generic rights | `DirectoryAccessMask.Normalize` |
| Object-type GUIDs | `AclObjectTypes.ReadAsync` (schema and `CN=Extended-Rights`) |
| The managed settings | `PermissionOptionRules` and `PermissionOptionReader` |
| Rights in words | `AceText.Rights` |
| Well-known names | `TrusteeNames.WellKnown` |
| Global catalog | `IDirectoryConnector.ConnectGlobalCatalogAsync`, wrapped in `ReadOnlyDirectoryReader` |
| CSV | `ICsvCodec` with formula protection, `CsvFiles.WriteAsync`, `IFileDialogService` |
| A tab that reads by itself | `HelpdeskPageViewModel` |

`DirectoryAclGrantSource` (U4b) is not used. It hides default entries and merges entries into grants. A view must show
every entry.

Three small additions to existing types:

- `SecurityDescriptorSummary.HasDacl` (DACL present bit and a DACL offset). The stored summary values do not change.
- `AclObjectTypes`: also read `displayName` of the control access rights, and give it by GUID. Names and kinds that
  other callers use do not change.
- `PermissionOptionReading.ManagerSid`, so that the manager's entry can be marked.

## 3. Data read

Everything goes to the window's DC (rule 4). Every filter comes from `LdapFilter` and every DN from
`DistinguishedName` (rule 3). Everything stays in memory, in the page that shows it.

| Read | How |
|---|---|
| The object | base read: `objectClass`, `name`, `nTSecurityDescriptor` with SD flags owner and DACL |
| Managed settings | `PermissionOptionReader.ReadAsync` (the object, its parent, the group's manager) |
| Domain SID | base read of the domain head, `objectSid` |
| Object types | the loaded schema, and one paged search of `CN=Extended-Rights` |
| Principal names | `objectSid` OR filters, 50 SIDs per search, domain partition: `objectSid`, `name`, `sAMAccountName`, `objectClass` |
| Other domains of the forest | the same filter on the global catalog port of the same DC, only for SIDs not found |
| Inheritance source | base read of each ancestor, only when there are inherited entries: DACL only, `name`, `instanceType` |

The order is: entries first (with SIDs), then the names of the window's domain, then those of the global catalog, then
inheritance sources. A slow name lookup does not hold the list, and a slow or blocked catalog does not hold the names
already read. Each step takes a `CancellationToken`.

### Status of the read

| Status | When | What is shown |
|---|---|---|
| Read | owner and DACL came back | everything |
| Not found | the object is gone | a message |
| Not readable | no descriptor came back | a message (the account may lack *read permissions*) |
| Malformed | the parser refuses it | a message, no entries |
| No DACL | a descriptor without a DACL | a warning: either none is set (everyone has full access), or it was not returned |

An empty DACL is not "No DACL": it gives nobody a right, and the view says so.

### Names

- Well-known SIDs without an object (Everyone, SELF, SYSTEM …) are named by the program. No search.
- Only domain SIDs (`S-1-5-21-…`) and built-in groups (`S-1-5-32-…`) are searched at all.
- Built-in groups (`S-1-5-32-…`) are searched, so the name is the domain's own.
- A foreign security principal object is not a name. Its SID stays.
- The global catalog is asked only for domain SIDs (`S-1-5-21-…`) of another domain, and only when the DC reports
  `isGlobalCatalogReady`.
- A SID that nothing names stays a SID. A failed lookup is a note, never an error of the page.

### What an entry applies to

From the flags and the inherited object type. `OI` means nothing in AD and is ignored.

| Flags | Text |
|---|---|
| no `CI`, no `IO` | this object only |
| `CI` | this object and all descendant objects |
| `CI`, `IO` | all descendant objects |
| `CI`, `NP` / `CI`, `NP`, `IO` | this object and child objects / child objects only |
| with an inherited object type | the same, with "descendant (or child) *class* objects" |
| `IO` without `CI` | no object |

Entries with a condition (callback ACE types) are marked *conditional*.

### Inheritance source

AD does not store where an inherited entry comes from. The program walks up from the parent:

- a match is an explicit entry of the ancestor with `CI` and the same type, SID, object type, inherited object type and
  rights (generic rights mapped). With `NP` only the parent can match;
- the nearest match wins. A second identical entry takes the next match, or none;
- with `NP` the inherited entry must also not pass on (no `CI`);
- without `NP` a copy that does not pass on (no `CI`) is matched only as the effective half of a split: the ancestor's
  entry has generic rights, and the inherit-only copy that keeps them (`CI`, `IO`, `ID`) is among the object's entries.
  Otherwise it may be the creator's copy of a *CREATOR OWNER* entry, which a higher ancestor granting the creator the
  same rights would seem to explain;
- the walk ends after a protected DACL, after a naming context head (`instanceType`, or a naming context the session
  knows), or at a DACL that cannot be read. A protected object or a naming context head has no walk at all;
- conditional entries get no source: their conditions are not compared;
- no match gives "source not determined" (for example when *CREATOR OWNER* was replaced by the creator).

A wrong source is worse than none, so the match is strict.

### Risk marks

Only allow entries whose trustee is a broad principal: Everyone, Anonymous, Network, Authenticated Users, `Users`,
`Guests`, `Pre-Windows 2000 Compatible Access`, *Domain Users*, *Domain Computers*, *Domain Guests* (of any domain).
Entries that apply only to descendants count too; an entry that applies to no object (`IO` without `CI`) does not.

| Level | Rights |
|---|---|
| High | full control, change permissions, change owner, delete, delete subtree, create or delete child objects, write all properties, all extended rights, reset password, the replication rights (Get-Changes, -All, -In-Filtered-Set) |
| High | write of a sensitive attribute, alone or through its property set: `member`, `userAccountControl`, `servicePrincipalName`, `msDS-KeyCredentialLink`, `msDS-AllowedToActOnBehalfOfOtherIdentity`, `msDS-GroupMSAMembership`, `altSecurityIdentities`, `gPLink`, `scriptPath` |
| Warning | write of any other property or property set, any validated write |

Also: a broad principal as owner is High, and *No DACL* is a warning.
Read rights, *Change password*, other single extended rights and deny entries are not marked. So the default entries
of users, computers and the domain head should stay quiet. A test checks that. A DNS zone, where Authenticated Users
may create records by default, is marked on purpose.

### Managed settings

An explicit entry that applies to this object is marked when it is:

- the protection from deletion: deny Everyone, delete or delete subtree;
- the protection of children: deny Everyone, delete child objects (on a container);
- *cannot change password*: deny Everyone or SELF, change password;
- *manager can update the membership list*: allow the manager's SID, write `member`.

The states (on, partial, off) are those of `PermissionOptionReader`, so they agree with the check boxes.

## 4. Types (contracts)

### Core, `AdMng.Core/SecurityView/`

| Type | Meaning |
|---|---|
| `SecurityViewReader` | takes an `IDirectoryReader`; reads one object into a `SecurityViewReading` |
| `SecurityViewStatus` | the table above |
| `SecurityViewReading` | status, DN, name, kind, owner SID, protected, entries, object types, setting states |
| `PermissionEntry` | position, allow or deny, SID, rights, object type, inherited object type, flags, conditional, scope, risk, settings |
| `PermissionScope` | this object, descendants (none, children, all), class GUID; pure, from the flags |
| `PermissionRisk`, `PermissionRiskRules` | level and reason; pure rules |
| `ManagedSetting`, `ManagedSettingRules` | the four marks; pure rules on top of `PermissionOptionRules` |
| `PrincipalNameResolver` | takes the domain reader and, optionally, a function that opens the catalog reader; batched names |
| `ResolvedPrincipal`, `PrincipalNames` | SID, name, account name, domain, kind, DN, found in the catalog; the names of one lookup and whether a search failed |
| `InheritanceSourceFinder`, `InheritanceSource` | the walk up; the source of each inherited entry (DN and name) |

### Presentation, `AdMng.Presentation/SecurityView/`

| Type | Meaning |
|---|---|
| `SecurityPageViewModel` | the tab (`HelpdeskPageViewModel`): reads on first activation; owner, notes, settings, rows, filter, grouping, export |
| `PermissionEntryRowViewModel` | the localized texts of one entry |
| `PrincipalGroupViewModel` | one principal with its rows, highest risk, allow and deny counts |
| `SecurityViewText` | principals, rights, scope, source, risk and setting texts |
| `SecurityViewExport` | the CSV file |

Filter: text (principal and rights), one principal, allow or deny, show inherited, risky only.
Grouping: off (DACL order) or by principal.

Words for rights: `AceText.Rights` gets an optional name lookup for object types, and names the class in *create* and
*delete child*. A property is shown by its schema display name and LDAP name (the LDAP name alone when the two are the
same). A class, an extended right or a property set is shown by a localized name for the common ones, else by the name
the directory gives (English), else by GUID. An entry limited to an object type is never called full control.

CSV: the rows as shown (filter applied, in the order of the groups when grouped). Columns: object DN, owner, owner SID,
inheritance disabled, principal, SID, allow or deny, rights, raw mask, object type GUID, applies to, inherited,
inherited from (the name, as shown), risk, setting. Formula protection is on.

## 5. Secrets and privacy

- No secrets. No new network path: the global catalog of the same DC is allowed by rule 4.
- Descriptors, names, DNs and SIDs are directory data: memory only, never in diagnostic logs.
- Types with directory values override `ToString` with the type name or counts.
- The only file is the CSV the operator asks for.

## 6. Tests

- Core (fake directory): each status; the read asks for owner and DACL only and writes nothing; scope table; risk
  table, including quiet default DACLs; marks on `AddPermissionOptionSample`; names (batches, built-ins, foreign
  principal, unknown SID, catalog with `FakeGlobalCatalogReader`, no catalog); source (parent, grandparent, protected
  object between, `NP`, *CREATOR OWNER* and a higher grant to the creator, unreadable ancestor, naming context head,
  duplicates).
- Presentation: texts in `en` and `pl`, filter (also Polish letters) and grouping, names that arrive late, cancel,
  session end, CSV content and a name that starts with `=`.
- Lab (skipped without `ADMNG_TEST_LDAP_*`): read an object of the run's own OU with a set and an inherited entry; names
  and source are found. A generic entry and a *CREATOR OWNER* entry of an OU give the copies of section 3; the creator's
  copy gets no source.

Only a real Windows domain can confirm:

- that entries, scopes and *Inherited from* agree with ADUC's *Advanced Security Settings* (ADUC merges some rows);
- the catalog lookup in a forest with two domains (the lab has one);
- what a DC returns to an account without *read permissions*;
- the display names of extended rights and property sets;
- conditional entries (Dynamic Access Control).

## 6a. As built: Core

- The global catalog is opened by a function the caller gives (`Func<CancellationToken, Task<IDirectoryReader?>>`), so
  nothing connects when every SID is named. It is called at most once per lookup, only for SIDs of other domains that the
  domain did not have, and only when the DC reports `isGlobalCatalogReady`. The caller owns the session it opens. A
  `DirectoryException`, `NotSupportedException` or `ObjectDisposedException` of the catalog is
  `PrincipalNames.CatalogLookupFailed` (after a cancel it is the cancel).
- The lookup has two steps: `ResolveDomainAsync`, whose result lists in `CatalogSids` what is left to ask the catalog, and
  `ResolveCatalogAsync`, which adds those names. `ResolveAsync` is both.
- `SecurityViewReading` also carries `ObjectTypes` (`AclObjectTypes`), `Options` (`PermissionOptionReading`, the states of
  the check boxes), `DomainSid` (give it to the resolver) and `PrincipalSids` (owner and trustees). Status is `Read` only
  with a DACL; the other statuses have no entries. `OwnerRisk` is set also for `NoDacl`.
- `PermissionEntry` keeps the parsed ACE (`Ace`) and gives `Qualifier` (null for a type that is neither allow nor deny),
  `Rights` (generic rights mapped) and `IsConditional`.
- `AclObjectTypes` got `PropertySetName` and `DisplayName` (by rightsGuid).
- `InheritanceSourceFinder` answers a dictionary by entry position; a missing position means "source not determined".
- The fake directory's search with the SD flags control now returns a descriptor without a DACL as one without a DACL (it
  returned nothing).
- Checked against the Samba lab: every inherited entry of an OU, a container and a user got a source, and no default entry
  is marked.

## 6b. As built: Presentation

`AdMng.Presentation/SecurityView/`. The page was built and tested before its view; section 6c says how it became
visible.

- `SecurityPageViewModel(context, csv, connector?)` reads in steps: entries (rows show SIDs), then the names of the
  window's domain, then those of the global catalog when some are left, then the sources of the inherited entries. The
  status line says which step runs, *Stop* works in each, and the export is off until the read ended. A *Stop* after the list is shown keeps it and adds a note that names and sources may be missing.
  A failed read of the sources keeps the list and the names and adds a note.
- The global catalog session is opened through `IDirectoryConnector.ConnectGlobalCatalogAsync` only when the resolver
  asks, handed over as `ReadOnlyDirectoryReader`, and closed after the lookup without being waited for (a close that hangs
  must not hold the page). Without a connector, trustees of other domains stay SIDs.
- `AceText.Rights` takes an optional lookup `(GUID, AceObjectTypeUse)`: the use (extended right, property, validated write,
  child class) decides which name a GUID has, because the `member` attribute and *Self-Membership* share one. Without the
  lookup the change preview reads as before, except that an object ACE with the full mask is no longer "full control".
- The localized names of the common rights and property sets are keyed by `rightsGuid`. Class names use the object kind
  names the program already has; other classes keep their LDAP name.
- The settings shown are those of `PermissionOptionReading` that apply to the object (on, partly set, off, cannot be
  read). *Protection of child objects* is a mark on an entry only.
- The filter and the grouping work on what is already read. The filter looks in the principal as shown, the name of its
  object (a person's full name), the SID and the rights. It ignores case and diacritics through `TextFolding`, not through
  the culture's comparison, which holds the Polish letters for letters of their own.
- A class that is the object type of a right other than create or delete child (dsacls `GA;computer`) is shown there as
  *(class “…”)*.
- Checked against the Samba lab (domain head, `CN=Users`, *Administrator*, *Domain Controllers*, in `en` and `pl`): all
  names, scopes and rights read well. A validated write whose right the lab's `CN=Extended-Rights` does not have is shown
  by its GUID.

## 6c. As built: App view

- `PropertyPageFactory` adds the page to every sheet right after *Object* (ADUC's order), shown always (the recommendation
  of section 7, question 1). The sheet passes the application's CSV codec and the connector to it (`PropertySheetViewModel.Csv`
  and `.Connector`, set by the dialog factory, carried by `FieldContext`).
- `AdMng.App/SecurityView/SecurityPageView` is the tab (a `UserControl` of its own; `PropertiesWindow` only templates the
  page with it). It has the owner and inheritance, the notes, the managed settings (headed *Permission options of this
  object*), the filter box (Enter moves to the list), the allow or deny and principal choices, the three switches, the
  virtualized list and *Export permissions to CSV*. The summary, the steps, a failed read and *Stop* are in the sheet's
  status line, as for the other tabs.
- The list shows one of two things: the rows, or – when grouped – the rows of the groups in their order with an expander
  per principal (`SecurityList`, a `ListCollectionView` whose group description is the view model's group).
- A risk mark is a status pill with the level and the reason next to it; the row's accessible name is the whole entry
  (`PermissionEntryRowViewModel.AccessibleName`), the group header's its name, counts and mark. *Risk* is the third
  column (after the principal and the access), so the marks are in view at the sheet's default width; the CSV keeps its
  own column order.
- The list takes the height the other parts leave. On a sheet too low for them and a list of its minimum height (the
  sheet's minimum is 460), the whole page scrolls; the list's height stays bounded, so it stays virtualized.
- Added for the view: `SelectedPrincipal` (a list control that loses its selection does not clear the filter),
  `EmptyState` with *Clear filters* when the filters hide every entry, and the texts of the pill and the tool tips.
- Tests: `SecurityPageSheetTests` (Presentation), `SecurityView/SecurityPageUiTests` (Windows UI; written, not run on
  Linux), the smoke test loads the view without a view model.

## 7. Decisions for the owner

Neither blocks this stage.

1. Show the tab always, or only with *Advanced Features* on, as ADUC does? Recommended: always, it only reads.
2. Should *Domain Users*, *Domain Computers* and the other broad groups be marked like Everyone and Authenticated
   Users? Recommended: yes (section 3).

## 8. Work split

1. **Core**, with tests: sections 2 to 4 (Core), fake additions in `tests/AdMng.Testing`, the lab test.
2. **Presentation**, with tests: section 4 (Presentation), the `AceText` change, strings (`en` and `pl`, one block
   marked `Roadmap phase 5 – security view`), localization keys (`L.SecurityView.cs`). The page is not added to
   `PropertyPageFactory`. No paragraph in `docs/releases/NEXT.md` (nothing is visible). Add this note to the table in
   [docs/dev/README.md](README.md).
