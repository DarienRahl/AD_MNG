# Phase 4 – two read-only reports (stage 1, design)

Product text (Polish): `README.pl.md`, phase 4, bullet *Raporty na żywo* (*duże grupy i liczności OU*) and the line
*raport efektywnego członkostwa wielu użytkowników*; English: `README.md`, *Live reports* and *effective membership
report for multiple users*. This note designs the **first stage** and names the contracts. It is binding for the two
implementers (section 9). No code here.

## 1. Stage 1: what it does, what it leaves out

**Does** (Core and Presentation, tested, nothing visible yet):

- **Large groups:** every group of the domain (or of one container) with its number of direct members. Nested counts
  only on request, for the chosen groups.
- **Container counts:** per OU and container the users, computers, groups and contacts, directly in it and with all
  sub-containers.
- **Effective membership:** up to 200 users (selection, basket, pasted list). Every group of each user: direct, through
  nesting and through the primary group. A matrix (group by user) and a list with the path.
- Each report: explicit CSV export and hand-off to the batch editor or the basket.

**Leaves for later:** App windows, menus, palette, tree, UI tests, product docs and `NEXT.md`; `.xlsx` and HTML
output; members and groups of other domains of the forest; computer accounts in the membership report; all paths to a
group (only the shortest is shown); counts of disabled accounts. Empty groups already have a quick filter.

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| Filters and DNs | `LdapFilter`, `DistinguishedName` |
| Type filters, kinds | `ExtractionReader.TypeFilter` (same assembly), `ObjectKind.ToLdapFilter()`, `BasketItem.TypeOf` |
| Objects by DN | `DistinguishedNameBatch` (100 DNs per search) |
| Nested groups and shortest path | `GroupGraph` (constructor, `Reach`, `PathTo`), `PrivilegePathStep` |
| All values of a ranged attribute | `IDirectoryReader.GetAllValuesAsync`, as `ExtractionReader` |
| Pasted list | `ListInput`, `ListLookup` |
| Basket | `BasketService` (`RefreshAsync` before use, `AddAsync`) |
| CSV | `ICsvCodec` (`protectFormulas: true`), `CsvFiles.WriteAsync`, `DialogServices.CsvExport`, `ListExportSnapshot.SuggestFileName` |
| Window, status, Stop | `WindowViewModelBase`, `IHasPageStatus`, `PageStatusHolder`, `OperationScope` |
| Hand-offs | `ShowBatchEditorAsync`, `ShowPropertiesAsync`, `IObjectLocator`, `ExtractValuesStart.ForContainer` |

## 3. Directory reads

All reads use the window's session (one DC, rule 4). Nothing is written. Searches are paged (`AppSettings.PageSize`
unless said) and processed as the pages arrive. Each operation can be stopped.

### 3.1 Large groups

1. Domain SID: base read of the domain head (`objectSid`; `PrimaryGroupCounts` reads it and gives the RID of a group).
2. Primary group members: one paged search of the domain, `(primaryGroupID=*)`, attribute `primaryGroupID` only. Kept:
   a count per RID. This comes first, so that every group row is complete when it appears.
3. Groups: paged search under the base, `(objectCategory=group)`, attributes `name`, `sAMAccountName`, `objectSid`,
   `groupType`, `member`. Page size is `min(PageSize, 100)`, because member values come with each entry. The values are
   counted. When the DC returns a range (`member;range=0-1499`), all values are counted through ranged retrieval. No
   member DN is kept. A group deleted before its range is read is left out of the report.

*Direct members* = values of `member` + accounts that have the group as primary group (what ADUC shows on *Members*).
Both parts are shown. Only domain groups (`S-1-5-21-…`) get the second part.

**Nested count**, per chosen group: first the groups inside it (`memberOf` in chain, `objectCategory=group`,
`objectSid`). Then one search of the domain: `memberOf` in chain OR `primaryGroupID` = the RIDs of this group and of
its nested groups (only RIDs that have primary members), attribute `objectClass` only. Counted per kind (users,
computers, groups, contacts, other). The group itself is not counted. Objects of other domains are not found, so a
nested count can be lower than the direct one; the window says so.

### 3.2 Container counts

1. OUs: paged subtree search under the base (default: the domain), `(objectCategory=organizationalUnit)`, no
   attributes. So empty OUs get a row.
2. Objects: paged subtree search under the base, filter = the four types (disabled accounts included), attribute
   `objectClass` only. Each object adds to the tally of its parent DN, then is dropped.

Rows are the base, every OU, and every other container that is an ancestor of a counted object (for example
`CN=Users`) or lies between an OU and the base. The count with sub-containers is the row's own count plus all rows
below it. Rows come in tree order, names in culture order.

### 3.3 Effective membership

1. Accounts by DN in batches: `objectClass`, `name`, `sAMAccountName`, `objectSid`, `primaryGroupID`, `memberOf`,
   `userAccountControl`. Only users (and `inetOrgPerson`); everything else is counted as *left out*.
2. Primary groups: one search by `objectSid` for the distinct SIDs (domain SID + `primaryGroupID`), group attributes
   as in step 3.
3. Upward walk: the `memberOf` values not read yet are read with `DistinguishedNameBatch` (`objectClass`, `name`,
   `sAMAccountName`, `objectSid`, `groupType`, `memberOf`). Their `memberOf` values are the next round. It stops when
   nothing is new. Read DNs are remembered, so a cycle ends. A DN that returns nothing (other domain, no right) is
   counted as *not read*.
4. `GroupGraph` is built from the groups read. Per account: `Reach(memberOf, primary group SID, includeImplicit:
   false)`. *Direct* = one step through `memberOf`; *Primary* = one step, the primary group; *Nested* = longer path.

Ranged `memberOf` values are completed. We do not use `LDAP_MATCHING_RULE_IN_CHAIN` here: it gives no path and needs
one expensive search per user. The walk reads every group once for all users. Distribution groups are listed (the view
can hide them). *Everyone* and *Authenticated Users* are not listed.

### 3.4 Memory

Everything lives in the window's view model. It is dropped when the window closes, the session ends or a new read
starts. Stopping:

- Large groups: the rows read so far stay, marked *incomplete*. Each row is correct. CSV export is off (a file would
  not say it is incomplete).
- Nested counts: counted rows keep their numbers.
- Container counts and membership: no result (partial numbers are wrong numbers).

## 4. Core contracts – `AdMng.Core/Reports/`

| Type | Content |
|---|---|
| `PrimaryGroupCounts` | `ReadAsync(reader, pageSize, progress, token)`; `Of(rid)`, `RidOf(groupSid)` (null outside the domain), `Accounts` |
| `GroupSize` | DN, name, `sAMAccountName`, group type flags, RID or null, `MemberValues`, `PrimaryMembers`, `Total` |
| `LargeGroupsReader` | `ReadAsync(reader, baseDn, primaryCounts, pageSize, token)` to `IAsyncEnumerable<GroupSize>` |
| `NestedMemberCounter` | `CountAsync(reader, group, primaryCounts, pageSize, token)` to `NestedMemberCounts` (users, computers, groups, contacts, other, `Total`) |
| `ObjectTally` | users, computers, groups, contacts, `Total` |
| `ContainerCount` | DN, is OU, depth below the base, `Direct` and `WithSubcontainers` (`ObjectTally`) |
| `ContainerCountReader` | `ReadAsync(reader, baseDn, pageSize, progress, token)` to rows in tree order |
| `MembershipReportReader` | `ReadAsync(reader, accountDns, pageSize, progress, token)` to `MembershipReport`; `MaxAccounts` = 200; progress = accounts and groups read |
| `MembershipReport` | accounts (`ReportAccount`, in the order asked for), groups (`ReportGroup`, one instance each, by name), per account its `ReportMembership` entries (`Memberships`, `MembershipOf(group)`: group, `MembershipHow`, path of `PrivilegePathStep`), `LeftOut`, `NotRead` |
| `MembershipHow` | Direct, Primary, Nested |

Rules: `MaxAccounts` counts different DNs and is checked before any search (more throws; the view model cuts and says
so). A base DN outside the session's domain (another domain, an application or the configuration partition) is refused
with an `ArgumentException` before any search. Every type that holds names or DNs has a `ToString()` with counts only.

## 5. Presentation contracts – `AdMng.Presentation/Reports/`

| Type | Content |
|---|---|
| `LargeGroupsViewModel` | base (domain or picked container), Read; rows; client filters (minimum members, all / security / distribution, text); `CountNested`, `ExportCsv`, `EditInBatch`, `AddToBasket`, `Properties`, `ShowInTree` |
| `ContainerCountsViewModel` | base, `PickContainer`, Read; rows (depth, canonical path, both tallies); `HideEmpty`; `ExportCsv`, `ShowInTree`, `ExtractValues` |
| `MembershipReportStart` | how the window is opened: the users of a selection (DN and kind in; other objects only counted), or none |
| `MembershipReportViewModel` | accounts (add from selection, basket or pasted list; remove; clear), Read; matrix rows and list rows; group filter (all / common to all / differences), security groups only; `ExportMatrixCsv`, `ExportListCsv`, `EditAccountsInBatch`, `EditGroupsInBatch`, `AddAccountsToBasket`, `AddGroupsToBasket`, `Properties` |
| `AddAdMngReports()` | registers the three view models (transient); called by `AddAdMngPresentation` |

- All three are `WindowViewModelBase` with `IHasPageStatus`. No window registration, no commands in the shell.
- **Pasted list:** a text property and *Add from list*. `ListInput.FromClipboard`, the default column (every cell when
  that column is a password column, as *Paste a list* does), `ListLookup` with users only. Found users are added.
  Ambiguous and not found entries are listed; choosing a candidate is left to *Paste a list* and the basket.
- **Basket:** refreshed first; its users are added, the rest is counted as left out.
- **Accounts:** unique by DN, in the order added, at most 200; the window says how many did not fit. Objects of a
  selection that are no users take no place in the 200; the window says how many were left out. Changing the accounts
  makes the result outdated: it stays, export and hand-offs are off until the next read.
- **CSV:** headers and words localized, as the account review. Matrix: group, type, DN, one column per account
  (logon name), cell = direct / primary / nested or empty. List: account, group, type, how, path, group DN. The files
  hold what is shown (filters applied).
- **Session log:** no entry, as the account review export (decision 2). Settings: nothing new is stored.
- **Strings:** `L.Reports.cs` and one marked block in both `Strings*.resx`.
- **Operations:** one at a time per window; commands are off while one runs. Stop is the status line's `CancelCommand`.
  CSV export and hand-offs are off while something runs.
- **Selection:** the view hands each list's selected items over once and then only calls `NotifySelectionChanged`,
  as the other list windows do. The view model keeps those references until it is disposed and ignores rows that are
  no longer shown. The membership matrix and list have their own (`SelectedMatrixRows`, `SelectedListRows`), and
  `IsListShown` says which of the two is on screen.
- **Large groups while reading:** rows are appended as they arrive and sorted once, when the read ends.
- **Hand-offs:** large groups and membership groups take the selected rows, else every row shown; membership accounts
  take the selected accounts that are users of the report, else all of them. After a stopped large groups read the
  hand-offs still work (each row is correct); only the CSV export is off.
- **Base:** `UseDomain` goes back to the whole domain. A chosen base does not drop the shown result; the summary line
  names the base that was read.
- **End of the session:** the accounts and the pasted text go too, not only the result (they are directory values).
- **Notes under a pasted list** are shared with *Paste a list* (`PasteList/PasteListNotes`).

## 6. Secrets and privacy

- No secret or confidential attribute is read. No password is involved.
- Rule 1: directory values stay in memory or go to the CSV file the operator chose. No setting holds a DN or a name.
  Diagnostic logs and `PageStatusLog` entries hold message keys and counts only.
- The pasted text and the account list are directory values too. They are never saved.

## 7. Tests

**Core** (`tests/AdMng.Core.Tests/Reports/`, `FakeDirectorySession`, Polish sample names): ranged `member` count
(`MaxValueRange`); primary group counts; Builtin groups without RID; only the listed attributes are requested; nested
count with a cycle, with the primary members of a nested group and without the group itself; container tallies direct
and with sub-containers, empty OU, non-OU container, DN with a comma; membership direct, primary, nested, through a
distribution group, primary group nested in another group, cycle, shortest path, not-read DN, non-user left out, more
than 200 refused; cancellation; `ToString`.

**Presentation** (`tests/AdMng.Presentation.Tests/Reports/`): the three ways to add accounts; filters without a new
read; stop and session end as in 3.4; CSV content, encoding and formula protection; hand-offs pass the right DNs;
no values in the status log; registration and localization tests stay green.

## 8. What only a real Windows domain can confirm

- Time of the group read with groups of many thousand members, and of the primary group scan in a large domain.
- Time of a nested count on *Domain Users*-sized groups.
- A delegated account: an unreadable `member` shows as 0 members, without an error.
- `memberOf` of universal and domain local groups as this DC returns it in a forest with several domains.
- A large domain: counts per OU against ADUC and PowerShell.

## 9. Work split

1. **Core:** section 4, with the Core tests.
2. **Presentation:** section 5, with the Presentation tests. Depends on part 1. No change in `src/AdMng.App`.

## 10. Decisions for the owner

1. Is the window's domain enough? Groups and members of other domains of the forest are not listed. Now: yes.
2. Should a CSV export of these reports leave a session log entry (without values), as *Extract values* does? Now: no,
   as the account review.

## 11. Views of stage 1 (as built)

The three windows are in `src/AdMng.App/Reports`: large groups, object counts and the membership report (11.1).

- **Windows:** one of each per connection window (`ToolWindows`, keys `tools:large-groups`, `tools:container-counts`,
  `tools:membership-report`); an open one is activated. All have *Read* (an action button, its own command's Cancel while
  it runs; F5 reads again) and the status line; large groups and object counts show the scope with *Choose container…*
  and *Whole domain*, a `ListView` with a `GridView` and the toolbar. The user guide is [REPORTS.md](../en/REPORTS.md).
- **Entry points:** `tools.largeGroups` and `tools.containerCounts` (*Tools* menu after *Correspondence*; palette after
  the account review; no shortcut, enabled while connected); `object.containerCounts` (the list's context menu and the
  *Action* menu, one selected container); the tree's context menu of a container passes its DN to
  `ShowContainerCountsCommand`.
- **Start container:** `IDialogService.ShowContainerCountsAsync(containerDn)` presets the base (`StartAt`), also in an
  open window; the domain's DN means the whole domain. Nothing is read until *Read*.
- **View model additions** for the views: row icons and indentation, the nested numbers as cells of their own,
  `EmptyActionText` (the empty list offers *Read* until a read ran), row commands enabled only with a row, no *Show in
  the tree* for the domain row (it has no parent to show it in), and `ShowsSkeleton` of the large groups (placeholder rows
  until the first group arrives; the object counts and the membership report show them while they read).
- **Large groups:** no sorting by column (the report is ordered by size); the minimum number of members is a text box
  whose empty box means any number.

### 11.1 Membership report

- **Entry points:** `tools.membershipReport` (Tools menu and palette, after object counts, no shortcut, enabled while
  connected) opens the window with no user; `object.membershipReport` (the list's context menu and the *Action* menu;
  enabled with at least one user in the selection) passes DN and kind of the selection as a `MembershipReportStart`
  (`IDialogService.ShowMembershipReportAsync`). An open window gets the users added (`AddAccounts`), which makes its
  result outdated; the Tools command adds nothing. Selected rows that are still loading are left out, with a warning.
  The report has no entry in the tree menu and no basket button of its own: the basket is read by *Add from basket*.
  In the *Tools* menu the three reports follow *Correspondence*, which keeps its place after the account review.
- **Layout:** left, the users (a `ListBox` with picture, logon name and state; *Add from basket*, *Remove*, *Clear*; the
  box of pasted entries with *Add from list*, the notes and the entries not added). Right, the group filter, *Security
  groups only*, *Read*, the toolbar (two exports, batch edit and basket for users and for groups) and two tabs; the list
  tab's `IsSelected` is bound to `IsListShown`.
- **Matrix:** a `DataGrid` with row and column virtualization; the group column is frozen, the type column follows and
  the code-behind adds one column per user from `MatrixColumns` (a `HeaderTemplate` shows the logon name as text, so an
  underscore is no access key; the columns are kept when the headers do not change). Sorting and the grid's own copy are
  off: the order is the view model's and the CSV export, which neutralizes formulas, is the way out. Enter is handled
  before the grid (which would move down).
- **Keyboard:** Enter or double-click opens the properties of a user or of the group of a row, Delete removes the chosen
  users, F5 reads again.
- **View model additions:** `EmptyActionText` (the empty result offers *Read* while users are listed and nothing was
  read), `AddAccounts(MembershipReportStart)` and the pictures of users and groups.
- **Not yet seen on screen**; the UI tests (`MembershipReportWindowTests`) run on Windows CI only.
