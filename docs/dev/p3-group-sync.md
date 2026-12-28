# Phase 3 – synchronise a group's members with a list or a query (stage 1, design)

Product text: `README.pl.md`, phase 3, *Synchronizacja członkostwa grupy z zapytania lub CSV (różnicowo, nigdy przez
nadpisanie `member`)*; `README.md`, *Group membership synchronization from a query or CSV*. This note designs the
**first stage** and names the contracts. It is binding for the two implementers (section 14). No code here.

## 1. Stage 1: what it does, what it leaves out

**Does** (Core and Presentation, tested, nothing visible yet):

- One group of the window's domain. One source of the wanted members: a list or a query.
- Compares it with the current **direct** members. Shows what to add, what to remove, what stays, what is left alone and
  why, and what in the list could not be resolved.
- Removing is a separate choice, off by default (section 7).
- Writes through the change plan as single *add member* and *remove member* steps, with preview and undo. `member` is
  never replaced.
- Warns about privileged groups.

**Leaves for later:** the App views, menus, palette, smoke and UI tests, user documentation; nested members as the
compared set; other domains of the forest (global catalog), adding foreign security principals; saved or scheduled
synchronisations; a report export of the comparison; changing primary groups; a check of group scope rules before the
plan (the DC refuses those).

No `docs/releases/NEXT.md` paragraph in stage 1: the user saw nothing yet. The App stage added the window ("As built (App)",
section 11) and its paragraph.

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| Text, `.txt`, `.csv`, `.xlsx` to entries, password columns | `ListInput`, `ListEntries` (`Core/PasteList`) |
| Entries to objects | `ListLookup`, `ListLookupResult`, `BasketItem` |
| The list in the window: paste, file, column, Find, choosing candidates | `PasteListViewModel` and `PasteListRowViewModel`, used as a child |
| Query | `ExtractionRequest` with `ExtractionSource.Query`, `ExtractionReader.ObjectsAsync` (internal, same assembly) |
| Saved view with its filters | `ExtractionRequestFactory` (source `SavedView`, one DN column) |
| Saved filters, typed LDAP filter | `SavedFilterPlan`, `LdapFilter.Validate` and `Wrap` |
| Members | `IDirectoryReader.GetAllValuesAsync` (ranged), `GroupMemberFilter.Build(dn, rid, nested: false)` |
| Privileged groups | `PrivilegedGroupCatalog.Match`, `LdapFilter.InChain(member)` |
| Protected accounts | `PlanValidation.IsProtectedAccount` |
| Writes | `IChangePlanner` with `AddToGroupsOperation` and `RemoveFromGroupsOperation`, `ChangePlanPreviewViewModel` |

## 3. The list source

- Read and looked up exactly as in *Paste a list* (`docs/dev/p3-paste-list.md` 3 to 5). Its password column rules apply.
- An ambiguous entry counts only for the candidates the operator checks. One or more may be checked.
- **Unresolved:** ambiguous with nothing checked, not found, not valid, other domain, not checked.
- **Left out of the input** (`ListEntries`): dropped entries, rows or columns, cut cells, Excel error cells, hidden rows,
  further sheets. Password columns do not count: they hold no identity.
- A lookup that was stopped or failed makes the source **incomplete**. Comparing needs a lookup that ran.

## 4. The query source

- Either a container (this level or the subtree) with, optionally, a typed LDAP filter or saved filters, or a saved view.
- The base must be in the window's domain (equal domain components; a child domain is another domain).
- A container source does **not** hide advanced-view objects: a hidden member must not look unwanted.
- *Enabled accounts only* is **off** by default (`ExtractionRequest.EnabledOnly` is true by default: set it).
- A failed or stopped read gives no comparison at all. Half a query result is never used. An object without a readable
  `objectGUID` fails the read too.
- A condition that reads a secret or confidential attribute is refused before any search: in the typed filter, the saved
  view's filter or the saved filters, whether the domain controller or the client evaluates it (attributes are told by
  their names). Without the right to read the attribute the result would be smaller without an error.

Both sources use the same **object types**: users (the default), computers, groups, contacts. The types also limit what
may be removed (section 6). The target group itself is never a wanted member.

## 5. Reading the group

All reads use the window's session, one DC (rule 4). Nothing is written and nothing is kept outside the window.

- **The group:** `objectClass`, `objectGUID`, `objectSid`, `sAMAccountName`, `name`, `adminCount`. No group of the window's
  domain at the DN (nothing, another object, a DN of another domain, no readable `objectGUID`): there is no target.
- **`member`:** all values with ranged retrieval.
- **Member facts:** one paged subtree search of the domain: `(|(memberOf=group)(primaryGroupID=rid))`. The second part
  only when the group's SID is a domain SID. Attributes: those of `BasketItem`, plus `primaryGroupID` and
  `isCriticalSystemObject` and `objectSid`. Page size `AppSettings.PageSize`.
- A found object that is in neither `member` nor the primary group is a direct member too (from `memberOf`).
- A `member` value the search did not return is classed by its DN: another domain, a foreign security principal
  (below `CN=ForeignSecurityPrincipals`), else unreadable.
- **Query objects:** the same attributes, deduplicated by `objectGUID`.

An object is a current member when its `objectGUID` is among the found members or its DN is a `member` value.

## 6. The comparison

| Result | Meaning |
|---|---|
| Add | wanted, not a member |
| Keep | wanted, a direct member or a member through its primary group |
| Remove | a direct member, not wanted, with no reason to leave it alone |
| Leave alone | a member, not wanted, with a reason: it is **never** removed |

Reasons to leave alone (the first that applies):

1. Primary group (not listed in `member`).
2. Another domain.
3. Foreign security principal.
4. Unreadable.
5. Its object type is not among the chosen types. So a users list never removes nested groups or computers.
6. Protected: `isCriticalSystemObject`, RID 500 or 502, a domain controller account, or the signed-in account
   (`SessionInfo.BoundUserDn`; without it the logon name or the UPN of `BoundIdentity`).
7. A candidate of an ambiguous entry that is not decided.

## 7. Removing is a separate choice

Off by default. Its state comes from the comparison:

| State | When |
|---|---|
| Blocked | the source is incomplete, or it gave no object at all |
| Needs acknowledgement | any unresolved entry or anything left out of the input |
| Available | otherwise |

- *Blocked* cannot be overridden. Adding still works. A list whose rows are not one per entry counts as incomplete.
- The acknowledgement states the counts. It is reset by every new comparison.
- The Core enforces this too: building a plan with removals in a state that does not allow it throws.

## 8. Privileged groups

- One extra search finds the groups that contain the target: groups with
  `member:1.2.840.113556.1.4.1941:=target` (`LdapFilter.InChain`).
- The target and these groups are matched with `PrivilegedGroupCatalog` (default levels).
- **Privileged:** Tier 0 or High, or `adminCount = 1` on the target. A warning, and Execute asks to type the group's name.
- **Sensitive:** Elevated or Minor. A warning only.
- The highest level counts; among equals the group itself, then the first name. The domain SID comes from the group's SID
  (from the domain head for a group of `CN=Builtin`); the forest root's SID is that one in the root domain, else unknown.
- The warning names the group through which the right comes. Groups of the forest root that contain a child domain's group
  are not seen from the child domain.

Execute also asks for the name when the plan removes all members of the chosen types that the group has, or when it
changes more objects than `AppSettings.ConfirmationThreshold`.

## 9. Writing (rule 5)

- Adds: `BatchRequest(addDns, [AddToGroupsOperation([group])])`. Removals: the same with `RemoveFromGroupsOperation`.
  The two plans are joined into one `ChangePlan`, adds first. Nothing to add and nothing to remove: an empty plan.
- The executor sends one permissive add or delete of one `member` value per step. No step replaces `member`.
- The planner reads every target again. What is done already is a no-op. A member added after the comparison is not in
  the plan and stays.
- `ChangePlanPreviewViewModel` with `ExecuteByEnter = false` gives preview, execution, results, undo and PowerShell.

## 10. Core contracts – `AdMng.Core/GroupSync/`

| Type | Content |
|---|---|
| `GroupSyncTarget` | DN, `objectGUID`, name, logon name, SID, `GroupSyncPrivilege` |
| `GroupSyncPrivilege` | level (None, Sensitive, Privileged), catalog id, name of the group it comes through, `adminCount` |
| `GroupSyncMember` | DN, `BasketItem?`, through primary group, `GroupSyncKeepReason?` |
| `GroupSyncKeepReason` | the reasons of section 6 |
| `GroupSyncListRow` | status (null: not checked), checked objects, candidates |
| `GroupSyncGaps` | counts of each kind of unresolved entry and left-out part |
| `GroupSyncDesired` | wanted objects, undecided candidates, gaps, complete or not; `FromList`, `FromQuery` |
| `GroupSyncReader` | `ReadTargetAsync` (null: no group of this domain there), `ReadMembersAsync`, `ReadQueryAsync(reader, ExtractionRequest, …)` |
| `GroupSyncComparer` | `Compare(target, members, desired, types, session info)` to `GroupSyncComparison` |
| `GroupSyncComparison` | Add, Keep, Remove, LeftAlone, gaps, `GroupSyncRemovalState`, removes all of the chosen types |
| `GroupSyncPlanBuilder` | `BuildAsync(session, planner, comparison, removals wanted, acknowledged, options, title, progress, token)` |

Every type that holds a value or a DN overrides `ToString()` with kinds and counts only.

## 11. Presentation contracts – `AdMng.Presentation/GroupSync/`

| Type | Content |
|---|---|
| `GroupSyncViewModel` | `WindowViewModelBase`, `IHasPageStatus`; steps *Setup*, *Comparison*, *Preview* |
| *Setup* | group (`PickGroupCommand`, `SelectGroupAsync(dn)`), list or query, types, the list child, query choices, `CompareCommand` with Stop |
| *Comparison* | rows with a filter by result, counts, gap texts, `RemoveMissing` (off), `AcknowledgeGaps`, privilege warning, `NextCommand`, `BackCommand` |
| *Preview* | the `ChangePlanPreviewViewModel` |
| `GroupSyncRowViewModel` | result, reason, name, type, logon name, location, disabled |
| `AddAdMngGroupSync()` | registers the view model (transient); called by `AddAdMngPresentation` |

- A change of the group, the source, a query choice, the list, its choices or the types drops the comparison. For the
  list it goes when a read of it or a file load starts, not when the new list arrives, and neither comparing nor planning is
  possible until then.
- `CanChangeTypes` enables the type boxes: `CanEdit`, but not while the list is looked up.
- `CanChangeSource` enables the source box: `CanEdit`, but not while the list is looked up or a file is read, whose
  progress and Stop are on the list's status line.
- The list child is its own `PasteListViewModel` instance, disposed with the window. While the list is shown the status
  line is the child's (`Status.Front`). Add to it only what is needed, without restructuring (its views are built on
  another branch): the `ListEntries` that were read, and whether a lookup ran and ran to the end.
- After an execution the comparison is old: going on needs a new comparison.
- A lost session (also *Change domain controller*) drops everything read and disables the window.
- Strings: `L.GroupSync.cs` and one marked block in both `Strings*.resx`.
- No factory methods, commands, palette entries or settings. The App stage adds them.

### As built

- Three source kinds (`GroupSyncSourceKind`: list, container, saved view). A container takes the typed filter and the saved
  filters together (all ANDed); a saved view has its own.
- One type choice for both sources. It is kept equal with the list child's boxes both ways, so a member of a type the list
  does not look for is never taken for unwanted.
- The list child got four internal members: `ResultsChanged` (rows, results or checked candidates changed), `ReadEntries`,
  `LookupState` (not run, incomplete, completed) and `IsBeingReplaced` (it is read, or a file is loaded). Comparing needs
  a lookup of the rows as they are.
- An ambiguous entry with more matches than are listed (more than 50) makes the source incomplete: removing is blocked and
  the window says why, because the candidates that are not listed could not be kept.
- Unresolved entries are rows of their own (result *Unresolved*, with the entry as typed); left-out parts of the input are
  only in the gap texts.
- A comparison that is dropped while it is made or while its changes are checked shows nothing but that the choices changed.
- After an execution the comparison is dropped; the plan stays until *Back*, which then leads to *Setup*. *Back* is off while
  the plan runs. A lost session drops everything read; a window that wrote keeps its results.
- Comparing reads the group again (its privilege may have changed). A saved view or filter that the comparison used and that
  changes drops it.
- Typed confirmation: the group's `name`.

### As built (App)

- `GroupSyncWindow` (modal, one per call) through `IDialogViewModelFactory.CreateGroupSync(groupDn)` and
  `IDialogService.ShowGroupSyncAsync(groupDn)`. Commands `object.syncMembers` (*Synchronise members…*, one group; context
  menu of the list, *Action* and palette) and `tools.groupSync` (*Synchronise group members…*, *Tools* and palette, no
  group). No shortcut.
- A window opened for a group reads it in `InitializeAsync` (`GroupSyncViewModel.StartGroupDn`).
- The list source is `PasteListBody`, the list of the *Paste a list* window factored out into a user control; its type
  boxes are hidden (`ShowTypes`), because the window has one choice of types for both sources.
- *Enter* is *Find* until the list was looked up, then *Compare* (`IsFindNext`, `IsCompareNext`); on the comparison it is
  *Next*; on the plan no button is the default.
- The result filter is bound through `SelectedResultFilter`: the "All" item holds a null value.
- The window's counts are the status line at rest; `RowsEmptyMessage` says why a filtered list is empty.
- User guide: `docs/GROUP-SYNC.md` and `docs/en/GROUP-SYNC.md`; release note in `docs/releases/NEXT.md`.

## 12. Secrets and privacy

- No password or secret is read. Password columns of a list are not read. Confidential identifiers are not searched.
- Rule 1: the list, the typed filter, the members, the comparison and the plan are in memory only. No setting, file or
  log value. A loaded file is read, never copied.
- The diagnostic log gets message keys and counts only. The audit log gets the usual membership entries.

## 13. Tests

**Core** (`tests/AdMng.Core.Tests/GroupSync/`, `FakeDirectorySession`, Polish sample names): add, keep, remove; every
reason to leave alone (including a child-domain DN and a unit where the search returns no member); primary group members;
types; more members than `MaxValueRange`; `member` unreadable but `memberOf` readable; query source with a client check,
enabled only off, advanced-view objects, the group itself; list gaps and incomplete lookup; every removal state, and that
the builder refuses removals without it; escaping of the group DN; privilege through nesting, `adminCount`, none; the
plan has adds first, only add and delete of `member`, and its undo swaps them.

**Presentation** (`tests/AdMng.Presentation.Tests/GroupSync/`): list and query to rows; removal off by default, blocked,
acknowledged; choosing an ambiguous candidate; changes drop the comparison; Stop; failed read; typed confirmation;
execution and undo on the fake; session end; `ToString` and log without values.

**Only a real Windows domain can confirm:**

- Groups beyond 1500 members, and the time to plan thousands of changes (each target is read).
- Members of trusted domains and foreign security principals in `member`.
- A delegated operator: objects or filter attributes that cannot be read give a smaller query result without an error.
  The comparison then shows them as removals. This is why removing is off and shown before it is planned.
- Refusals by group scope, and many parallel changes of one group.

## 14. Work split

1. **Core:** sections 3–10, with the Core tests.
2. **Presentation:** section 11, with the Presentation tests. Depends on part 1. No change in `src/AdMng.App`.

## 15. Decisions for the owner

1. With unresolved entries, is an acknowledgement enough to remove members, or should removing be blocked? Now: an
   acknowledgement.
2. Should a later stage save a query synchronisation (group, container or view, filter – names and DNs only) so that it
   can be run again? Now: nothing is saved.
3. Should the synchronisation remove members from privileged groups at all, or only add? Now: it removes, after the
   group's name is typed.
