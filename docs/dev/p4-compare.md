# Phase 4 – comparing two objects and two OUs of one domain (design, stage 1)

The roadmap asks to compare two objects of the same connection, or entire OUs. The program already compares an object
with its match in another connection ([multi-window.md, chapter 8](multi-window.md#8-comparison-of-objects-between-two-connections)).
This stage reuses that window, readers and rules. It reads only. The one exception is the existing *Copy memberships…*
wizard, which the operator starts from the comparison.

## 1. What stage 1 does

* **Compare…** on exactly two selected users (also inetOrgPerson), groups, computers or contacts. The two kinds may
  differ. It opens the comparison window with both objects of this connection: *Attributes*, *Member of* and, for two
  groups, *Members*. Differences are highlighted as today.
* **Copy** puts what the tabs show on the clipboard as tab-separated text. **Export CSV…** works as today.
* **Add A's groups to B…** and **Add B's groups to A…** open the *Copy memberships* wizard with one source and one
  target. Offered when both objects are users, inetOrgPerson or computers.
* **Compare OUs…** on an OU: two OUs, one level or the whole subtree, matched objects, those only in one, those that
  differ in chosen attributes, counts, Stop, Copy and CSV export. A row with two objects opens the two-object window.

Deferred: more than two objects; adding missing group members (*Synchronise members…* does that); a free choice of
attributes; comparing the two OU objects themselves and their GPO links; matching across different sub-OUs; printers,
shared folders and other kinds; OUs of another connection; saved comparisons.

## 2. Two objects

### 2.1 Reading

Nothing new is read. `ComparisonReader` reads both objects (`*` and four constructed attributes), completes ranged
values and reads direct, primary and nested membership, and members of groups. All filters exist and use `LdapFilter`.
Both sides use this window's pinned session (rule 4), each through its own `ConnectionReadContext` (read only).

### 2.2 View model

`ObjectComparisonViewModel` gets a second constructor mode, the **pair** (`IsPair`): both DNs are given.

* No connection box, no matching rule, no candidates. It compares at once. *Refresh* reads the same two DNs again (also
  the action of a stopped comparison; *Compare* is disabled in a pair).
* Title: *Comparison: Jan Kowalski and Anna Nowak* (the window chrome adds the domain). The status line says which two
  objects were compared, or which one of them no longer exists.
* `ColumnHeaderA` / `ColumnHeaderB` name the value columns, the CSV headers and the copied text. In a pair they are the
  object names; equal names get the parent path. In the other mode they stay the connection labels.
* Members and groups are matched by DN (`MembershipEntry.Key` = DN key). One domain has no need for `GroupKey`, and two
  contacts with the same mail must not merge.
* The *Members* tab shows only when both objects are groups (`IsGroup`). With one group only, its `member` values stay
  in *Attributes*, so they are not lost.
* `CopyAllCommand`: the `ComparisonCsv` table with a tab as delimiter, formula protection on, secrets masked. It is
  offered in both modes.
* `CopyMembershipsToBCommand` / `CopyMembershipsToACommand`: enabled when the source has a direct group that the target
  does not have directly or as its primary group (Domain Users and the source's primary group do not count: the wizard
  does not copy them). `OffersMembershipCopy` says whether both are accounts. They call
  `IDialogService.ShowCopyMembershipsAsync(source, [target])` (the parameter is new; the factory already takes targets).
  After the wizard closes, the comparison is read again.

The wizard is unchanged. It plans add-only changes, previews, executes and undoes them (rule 5). It leaves out the
primary group and Domain Users and leaves privileged groups unchecked.

## 3. Two OUs

### 3.1 What is read

For each base: one paged search (the settings' page size), scope one level or subtree. The filter is built with
`LdapFilter.Or`: users, computers, groups and contacts as `ExtractionReader.TypeFilter`, plus organizational units.
The base itself is skipped. Requested: `objectClass` and the chosen attributes. A ranged value of a chosen attribute
(`member`, `memberOf`) is completed with `GetAllValuesAsync` only for a matched pair, and only after B's search has
ended: the pair is held back until then. Unmatched objects are never read again. An object that is gone when its values
are read is left out (its pair, if there is one, is then on one side only).

Both bases must be in the domain partition of the connection (`ReportReads.CheckBase`). The same base twice is refused.
In subtree scope, one base inside the other is refused. Any container can be chosen with the container picker. An
attribute outside the list of 3.3 and a page size below 1 are refused too, before any search.

### 3.2 Matching and states

The match key is **the sub-OU path below the base, the name (RDN value) and the kind**, all case-insensitive. The path
and the name are compared as RDNs (type and value), so a container and an OU of one name are different places and the key
is unique on each side. A user and an inetOrgPerson are different kinds. A row is *only in A*, *only in B*, *different*
or *same*.

A is read first and indexed. Then B streams: each B object is classified at once and its row appears; pairs held back
for ranged values (3.1) follow when B's search has ended. *Only in A* rows come last, so none appears when a search
fails or is stopped. The view sorts the finished list by path and name.

### 3.3 Attributes

A fixed checklist, remembered by LDAP name:

| Group | Attributes | Default |
|---|---|---|
| Account and group options | `userAccountControl`, `accountExpires`, `userWorkstations`, `groupType` | on |
| Memberships | `memberOf`, `primaryGroupID`, `member` | on |
| Description and organisation | `description`, `displayName`, `title`, `department`, `company`, `physicalDeliveryOfficeName`, `manager`, `managedBy` | on |
| Profile and logon script | `scriptPath`, `profilePath`, `homeDirectory`, `homeDrive` | off |

Values are compared with the rules of `ObjectDiffer`: multi-valued as sets, times as instants, "never" as one value,
text case-sensitive, DNs as DNs. A new method, `ObjectDiffer.CompareAttributes(a, b, names, options)`, compares
exactly the named attributes (also `memberOf` and `member`, which `Compare` leaves to the tabs), one item each, *same*
when neither side has the attribute. DN values are compared exactly: a manager in OU A and the namesake in OU B are
different objects, and so are the groups of one name in A and B as values of `memberOf`.

### 3.4 Core types (`AdMng.Core/Comparison/`)

* `OuComparisonAttributes` – the list above with its groups and defaults; `IsKnown`, and `Normalize` for a remembered
  choice.
* `OuComparisonRequest` – `BaseDnA`, `BaseDnB`, `IncludeSubOus`, `Attributes` (default: the defaults), `PageSize`.
* `OuComparisonRow` – `State` (`OuComparisonState`), `Kind`, `Name`, `SubPath` (from the base down, joined with `/`, a
  `/` in a name as `\/`; empty directly in the base), both DNs, and the differing `AttributeComparison` items
  (`Differences`). `ToString` has no name or value.
* `OuComparisonRefusal` – same base, nested bases, outside the domain.
* `OuComparisonReader` – `Check(reader, request)` returns a refusal or null; `ReadAsync(reader, request, progress, ct)`
  yields rows (`IAsyncEnumerable`), throws `ArgumentException` for a refused request before any search, and reports
  `OuComparisonProgress(ReadA, ReadB)` after each page and at the end of each search.

### 3.5 View model (`AdMng.Presentation/Comparison/OuComparisonViewModel`)

* Two bases with *Choose…* buttons (`PickContainerAsync`), *Include sub-OUs* (default on), the checklist, *Compare*.
  A refusal of 3.1 is a note (`RefusalText`) and keeps *Compare* disabled. The value columns are named after the two
  OUs that were read, with the parent path when the names are equal.
* Rows arrive in batches. Toggles show *only in A*, *only in B*, *different* (on) and *same* (off). Counts of all four;
  *only in A* has its count only in a complete result (the objects only in A are known when B was read to its end).
  A finished or stopped result is ordered by sub-OU path and name.
* The selected *different* row lists its attributes with `AttributeComparisonRowViewModel` (value A, value B, marks).
* *Compare these two objects* (double click) for a matched row of a comparable kind.
* *Copy* and *Export CSV…* take the rows shown: state, type, name, path A, path B, attribute, LDAP name, value A, value
  B. One line per differing attribute, one line for any other row.
* **Stop or a failed read** keeps the rows found so far and says that the comparison is not complete
  (`IncompleteMessage`): objects only in A are not listed. The status line at rest says it too, with what was found and
  no count of *only in A*. Copy and export stay off until a complete run. A new run
  drops the old rows first.
* The end of the session drops the result, as the reports do.
* Settings: `ComparisonSettings.OuSubtree` and `ComparisonSettings.OuAttributes`. Unknown names are dropped on load.
  The OU DNs are not remembered.

## 4. Views and entry points

| Entry | Where | Command |
|---|---|---|
| *Compare…* | *Action* menu, list context menu (also quick search results), command palette | `object.compareTwo` (`ShellViewModel.CompareTwoCommand`) |
| *Compare…* | context menu of the *Find* window's results | `FindViewModel.CompareCommand` |
| *Compare OUs…* | tree context menu of an OU, command palette | `object.compareOus` (`ShellViewModel.CompareOusCommand`) |

*Compare…* is enabled for exactly two loaded rows of comparable kinds; A is the first in list order. A disabled entry
says why. *Compare OUs…* takes A from the right-clicked OU, else from a selected container, else from the container
shown (else none); B is chosen in the window.

* `IObjectComparisonLauncher` gets `ComparePairAsync(dnA, dnB)` and `CompareOusAsync(baseDnA)` (null: chosen in the
  window); `DialogService` implements them. The factory gets `CreateObjectComparisonPair` and `CreateOuComparison`, and
  `CreateFind` hands the launcher to the *Find* window (`IsCompareAvailable`, `CompareDisabledReason`).
* `CompareObjectsWindow`: the connection and rule row hidden in a pair; headers from `ColumnHeaderA` / `B`; *Copy* in
  the footer; the two membership buttons on *Member of*.
* New `Views/CompareOusWindow`, modeless, one per launch, registered with `AddWindow`.

## 5. Privacy and safety

* The comparison code holds only `IDirectoryReader` (two objects) or uses only its read methods (OUs). The only write is
  the wizard's change plan.
* Directory data stays in memory. It reaches disk only through *Export CSV…*. Settings get switches and attribute names,
  never a DN, a name or a value.
* No name, DN or value goes to logs, status log entries or `ToString`. Status log entries carry counts and result codes.
* Secret attributes are compared by presence only and are masked in the window, the copy and the file. The OU list has
  no secret attribute; `ObjectDiffer` still masks one if the schema marks it so.
* One DC, no new connections, no new network path. Every read can be cancelled; nothing blocks the UI.
* A partial OU result must never be shown, copied or exported as complete.

## 6. Tests

* Core: `CompareAttributes`; the reader on the fake directory with Polish names – every state, sub-OU matching, both
  scopes, refusals before any search, ranged `member`, cancellation, no write in the operation log.
* Presentation: pair mode (headers, title, DN matching, members only for two groups, copy text, the wizard call and the
  re-read); the commands' enabled states and reasons; the *Find* command; the OU view model (rows, filters, counts, CSV,
  Stop, session end, remembered choices, no write).
* UI (Windows CI only): both windows without binding errors, the menu entries, the smoke test.

Only a real Windows domain can confirm: speed and paging on large OUs; ranged retrieval above 1500 values; how a value
the account may not read looks (it looks like an empty one); `memberOf` and `userAccountControl` as a DC returns them.

## 7. Decisions for the owner

Each has a safe default that stage 1 builds.

1. **Matching in a subtree.** Default: the same sub-OU path, name and type. The other way: name and type anywhere, with
   rules for several namesakes.
2. **Attributes of the OU comparison.** Default: the fixed checklist of 3.3. The other way: any attribute of the schema.
3. **DN values that point into the compared OUs.** Default: exact DNs differ. The other way: treat the same place in A
   and B as equal.

## 8. Work split

1. **Core with tests.** `ObjectDiffer.CompareAttributes` and the types of 3.4.
2. **Presentation with tests.** The pair mode, `OuComparisonViewModel`, the shell and *Find* commands, the launcher,
   factory and dialog service members, settings, resources (en, pl). The new `DialogService` methods and the test
   doubles come with this part, so that the solution builds after it. It also starts the section of
   `docs/releases/NEXT.md`, which `release.sh check` needs.
3. **App and documents.** Views, entry points, window registration (`OuComparisonViewModel` has no window until then),
   smoke test, UI tests, the user guide (`docs/COMPARE.md` and `docs/en/COMPARE.md`), README rows and roadmap lines in
   both languages, the rest of `docs/releases/NEXT.md`, and the *As built* chapter here.

## 9. As built

Stage 1 is built in Core (`AdMng.Core/Comparison/`), Presentation and App. Chapters 2 to 4 describe what the code does;
what differs from the first design or was decided while building it:

* **Two objects.** With one group only, its `member` values are added to *Attributes*. *Compare* is disabled in a pair;
  the action of a stopped comparison is *Refresh*. *Add A's groups to B…* does not count Domain Users and the primary group.
  In `CompareObjectsWindow` the elements of the connection and rule row and *Compare* are collapsed one by one, so
  *Refresh* stays where it was. The value column headers are bound to `ColumnHeaderA` / `B` and shown through a
  `TextBlock` template, so a `_` in an object name is not read as an access key.
* **Two OUs.** `Views/CompareOusWindow` has a row per OU with *Choose…*, the *Include sub-OUs* box, the checklist in an
  expander (closed at first), the four state boxes, the list with the differences below it, and *Copy*, *Export CSV…* and
  *Close* in the footer. *Compare* is not the default button: Enter on a row must not read again and drop the result.
  Enter, double-click and the context menu compare the two objects of a row.
* **Entry points.** *Compare…* is in the *Action* menu and the list's context menu before *Compare with an object in
  another connection…*, in the *Find* window's context menu (disabled entry says why) and in the palette. *Compare OUs…*
  is in the tree menu of organizational units only (not the domain, whose OUs would be inside it, nor containers) and in the
  palette. There is no button in the details pane.
* `ReportActions.ExportCsvAsync` got an optional dialog title, reused by the OU export.
  `IObjectComparisonLauncher.CompareOusAsync` takes a nullable base DN: the window opens with no OU A when the command has no
  container to start from.

**Tests.** Core and Presentation tests (fake directory, Polish names) pass on Linux. The Windows tests
(`tests/AdMng.App.UiTests/CompareSelectionAndOusUiTests.cs`, the additions to `HostTests` and `XamlSourceTests`) and the
smoke test's `SmokeTest.Compare.cs` are written and compiled but **not run yet**: they need Windows CI. Not checked against
a real Windows domain: what chapter 6 lists.

**User guide:** [docs/COMPARE.md](../COMPARE.md) and [docs/en/COMPARE.md](../en/COMPARE.md).
