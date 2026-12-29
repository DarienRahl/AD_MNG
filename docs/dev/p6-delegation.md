# Phase 6: delegation review and the Delegate Control wizard (first stage)

Design note. Written before the build; section 13 says what was built. It covers the first line of roadmap phase 6
(`README.md`, "Phase 6 – Delegation and governance"): *"Delegate Control" wizard and delegation review (non-default ACEs
per OU) with rollback*. The ACL editor of the same line is not part of it. The rules of [`CLAUDE.md`](../../CLAUDE.md)
apply.

## 1. Scope

The stage adds two windows.

| Window (English / Polish) | What it does |
|---|---|
| *Delegation review* / *Przegląd delegacji* | lists the non-default access entries of an OU or the domain and everything below it: principal, allow or deny, rights in words, what it applies to, the object it is set on. Filters, CSV export. Removes chosen explicit entries through a change plan |
| *Delegate Control* / *Deleguj kontrolę* | principals from the object picker and common tasks as in ADUC. Shows the exact entries. Writes them through a change plan |

Both have the preview, a conflict check and undo. Tier 0 containers and principals get a warning and a typed
confirmation.

The stage defers:

- the ACL editor: an arbitrary entry, editing rights, turning inheritance off, changing the owner;
- the AuthZ pre-check and effective access;
- wizard targets other than an OU and the domain (`CN=Users` and other containers, sites, single objects);
- ADUC's tasks for `inetOrgPerson`, the two Resultant Set of Policy tasks and custom templates;
- principals the object picker cannot pick: *Authenticated Users*, `SELF` and other well-known identities, and
  principals of other domains of the forest;
- the configuration and schema partitions, and other domains;
- the SACL. It is never asked for;
- ADMX policies and the operator event log (other lines of phase 6).

## 2. Existing code to reuse

| Need | Use |
|---|---|
| Parsing a descriptor | `SecurityDescriptorSummary.TryParse`, `SecurityDescriptorAce`. No second parser |
| Writing entries | `AceSpec`, `AclChange`, `DaclEditor` (`KeepsOrder`), `ChangeAction.ModifySecurity`, `BatchExecutor.Security.cs` |
| Effective delta of a plan | `AclPlanning.PlanAsync` |
| What is a default entry | the rules of U4b in `DirectoryAclScan`: default trustees, class `defaultSecurityDescriptor` (`Sddl.ParseDacl`), provisioning trustees. They move to a shared type (section 6) |
| Object-type names | `AclObjectTypes.ReadAsync` |
| Principal names | `PrincipalNameResolver` (global catalog of the same DC) |
| Inherited entries of the root | `InheritanceSourceFinder` |
| What an entry applies to | `PermissionScope` |
| Settings the program manages | `ManagedSettingRules` |
| Rights and scope in words | `SecurityViewText`, `AceText` |
| Privileged groups | `PrivilegedGroupCatalog` |
| Broad principals | `PermissionRiskRules.IsBroadPrincipal` |
| Plan, preview, undo | `IChangeCoordinator`, `ChangePlanPreviewViewModel`, `RollbackPlanner`, `ChangePlanRisk` |
| Wizard window | `PlanWizardViewModel` |
| Object and container pickers | `PickObjectsAsync`, `PickContainerAsync` |
| CSV | `ICsvCodec` with formula protection, `CsvFiles.WriteAsync`, as `SecurityViewExport` |
| Dialogs found by type | as `IPkiRepairDialogs`; the App's `DialogService.ShowPlanPreviewAsync` already exists |

## 3. The tasks and their entries

The entries follow the templates of ADUC's wizard (`delegwiz.inf`) as they are published. They have not been compared
with a real ADUC (section 10).

"Subtree" means flags `CI` (this object and all descendants). "Descendant X" means flags `CI | IO` with the inherited
object type X. Every entry is an allow entry.

| Task id | Task (English) | Entries (rights, object type, applies to) |
|---|---|---|
| `ManageUsers` | Create, delete and manage user accounts | create and delete child, `user`, subtree; full control, descendant `user` |
| `ResetPasswords` | Reset user passwords and force a change at next logon | control access *Reset Password*, descendant `user`; read and write property `pwdLastSet`, descendant `user` |
| `ReadUsers` | Read all user information | read property, descendant `user` |
| `ManageGroups` | Create, delete and manage groups | create and delete child, `group`, subtree; full control, descendant `group` |
| `ModifyMembership` | Modify the membership of a group | read and write property `member`, descendant `group` |
| `JoinComputers` | Join computers (create computer objects) | create child, `computer`, subtree |
| `LinkPolicies` | Manage Group Policy links | read and write property `gPLink`, subtree; read and write property `gPOptions`, subtree |

All seven tasks are offered on an OU and on the domain. `delegwiz.inf` offers *Join a computer* on the domain only
(section 11).

Full control is written as `0xF01FF`, not as generic all. The GUIDs are the fixed ones of the base schema, the same in
every forest:

| Name | GUID |
|---|---|
| class `user` | `bf967aba-0de6-11d0-a285-00aa003049e2` |
| class `group` | `bf967a9c-0de6-11d0-a285-00aa003049e2` |
| class `computer` | `bf967a86-0de6-11d0-a285-00aa003049e2` |
| attribute `member` | `bf9679c0-0de6-11d0-a285-00aa003049e2` |
| attribute `pwdLastSet` | `bf967a0a-0de6-11d0-a285-00aa003049e2` |
| attribute `gPLink` | `f30e3bbe-9ff0-11d1-b603-0000f80367c1` |
| attribute `gPOptions` | `f30e3bbf-9ff0-11d1-b603-0000f80367c1` |
| extended right *Reset Password* | `ExtendedRightIds.ResetPassword` |

They are checked against the schema of the Samba lab (`DelegationLabTests`).

## 4. The review

### 4.1 Read options

The operator chooses the root (an OU or the domain; container picker) and two options. Nothing is read until *Review* is
pressed.

| Option | Off (default) | On |
|---|---|---|
| *All objects* | the domain, OUs and containers | every object below the root |
| *Default and managed entries too* | only delegations are kept | every explicit entry is kept, with its class |

### 4.2 Data read

Everything goes to the window's DC (rule 4). Filters come from `LdapFilter`, DNs from `DistinguishedName` (rule 3).

| Read | How |
|---|---|
| Domain head | base read: `objectSid`, `wellKnownObjects` (Users, Computers, Domain Controllers) |
| Forest root SID | base read of `RootDomainNamingContext`: `objectSid`; unknown when it cannot be read |
| The root | a base read of its own with the same attributes; it is skipped in the subtree search |
| The subtree | one paged subtree search, page 500, SD flags owner and DACL. Filter on `objectClass`: `organizationalUnit`, `container` (its subclasses too, so the GPO containers), `builtinDomain`, `domainDNS`; with *All objects* every object. Attributes: `objectClass`, `name`, `objectSid`, `sAMAccountName`, `adminCount`, `userAccountControl`, `managedBy`, `mS-DS-CreatorSID`, `nTSecurityDescriptor` |
| Class defaults | schema, `lDAPDisplayName` and `defaultSecurityDescriptor`, only for classes not read yet |
| Object types | `AclObjectTypes.ReadAsync`, once |
| Managers | base read of `objectSid` per distinct `managedBy` of a group |
| Principal names | `PrincipalNameResolver`, 50 SIDs per search, then the global catalog for other domains |
| Sources of the root's inherited entries | `InheritanceSourceFinder`, on a reading built from the root's descriptor (`SecurityViewReader` would read the object types and the managed settings a second time) |

Rows arrive page by page with the number of objects read. *Stop* keeps what was read and says that the list is not
complete. Only rows are kept, never descriptors. The read stops at 50 000 rows and asks for a smaller scope. An object
whose descriptor does not come back (or comes back without a DACL) is counted; the window says how many.

### 4.3 What a default entry is

Each entry gets one class. The first rule that matches wins.

| # | Class | Rule | Shown by default | Removable |
|---|---|---|---|---|
| 1 | Inherited from above | inherited, and only on the root; default trustees left out | yes | no |
| 2 | Managed setting | `ManagedSettingRules` (protection from deletion, cannot change password, manager updates members) | no | no, use the check boxes |
| 3 | Schema default | matches the `defaultSecurityDescriptor` of the object's structural class, as U4b matches it | no | no |
| 4 | Provisioning | an **allow** entry of Account and Print Operators on `CN=Users` and `CN=Computers`, of Group Policy Creator Owners on `CN=Policies` | no | no |
| 5 | Built-in trustee | an **allow** entry of U4b's default trustees (`SYSTEM`, `SELF`, the creator and owner identities, Administrators, the DC, Enterprise, Schema and Domain Admins and Key Admins groups, the object itself) | no | no |
| 6 | **Delegation** | everything else | yes | yes |

- Inherited entries below the root are not listed. Their source is in the list or above the root.
- A deny entry of a default trustee is not covered by rule 5, so it is listed.
- An owner that is not a default trustee is a row *Owner*. It is never removable.
- A conditional entry (callback type) or one with flags `AceSpec` cannot express is listed but not removable.
- No entry of a Group Policy object (`objectClass` `groupPolicyContainer`; its `ObjectKind` from the classes is
  `Container`) is removable: the GPO's SYSVOL folder carries a copy of these permissions, which only the GPO permission
  editor keeps in step (`SyncGpoFolderSecurity`). Such a row has the kind `GroupPolicyContainer`, and `PlanRemoveAsync`
  refuses the object with `DelegationGroupPolicy` whatever the rows say.
- A real domain head and `AdminSDHolder` hold entries that Windows setup added beyond the schema default. Stage 1 does
  not guess them. They show as delegations. A row whose trustee is not a domain SID (`S-1-5-21-…`) carries the note *may
  have been set by Windows setup or another product*.

A row is marked **Tier 0** when its object is the domain head, the Domain Controllers OU or below it, `AdminSDHolder`,
has `adminCount = 1`, is a domain controller's account or is a Tier 0 group of `PrivilegedGroupCatalog`.

## 5. Writing (rule 5)

The only write is `ChangeAction.ModifySecurity`: one step per object, DACL only. Inherited entries, the owner, the SACL
and the protection flag are never touched. The DC passes the new entries on to the objects below by itself.

### 5.1 The wizard's plan

One `ObjectPlan` for the OU or domain. `Added` is every principal times every entry of the chosen tasks, `KeepsOrder`
set. `AclPlanning.PlanAsync` reduces it to what is missing. An entry that an existing or another chosen entry already
covers is not written, so the preview can show fewer entries than the list of section 7. Nothing missing gives "nothing
to change".

Reads: the target (`objectClass`, `name`, `sDRightsEffective`, DACL); each principal (`objectSid`, `objectClass`,
`groupType`, `sAMAccountName`, `name`, `adminCount`, `userAccountControl`, `primaryGroupID`, `tokenGroups`); for a group
principal, and when `tokenGroups` is empty, the groups that hold it (`member` in chain); the Tier 0 content of the target
(below). A principal is Tier 0 when it is a Tier 0 group, the built-in Administrator or krbtgt, a domain controller
account, has `adminCount = 1`, or is a member (nested) of a Tier 0 group.

| Finding | Kind |
|---|---|
| Principal without `objectSid` (a contact), a distribution group | error |
| DACL not readable, or `sDRightsEffective` without DACL | error |
| Principal is a user or computer account, not a group | warning |
| Target is Tier 0 or holds Tier 0 objects | warning, typed confirmation |
| Principal is Tier 0, or a member of a Tier 0 group | warning, typed confirmation |
| Principal is broad (Domain Users, Domain Computers, Domain Guests, …) | warning, typed confirmation |
| The Tier 0 checks could not run | warning, typed confirmation |

"Holds Tier 0 objects" is one subtree search with size limit 1: a domain controller account (`userAccountControl` bits),
`adminCount = 1`, a Tier 0 group by SID, or a member (in chain) of a Tier 0 group that is found by name (`DnsAdmins`).
The domain head and the Domain Controllers OU need no search.

A preview note says that objects with inheritance turned off (protected accounts among them) do not get the entries.

### 5.2 The removal plan

The chosen rows are grouped by object. One step per object; `Removed` holds the `AceSpec` of each chosen entry
(`AceSpec.FromAce`), `KeepsOrder` set. The DACL is read again; an entry that is already gone is not planned. A removed
entry takes every identical explicit entry with it (`DaclEditor`).

Warnings: the object has `adminCount = 1` (AdminSDHolder restores its DACL within an hour; the existing
`IssueCodes.AdminSdHolder`); the trustee is not a domain SID; the object is Tier 0. An object with `adminCount = 1` is
Tier 0 (4.3), so it gets both warnings and the typed confirmation.

### 5.3 Conflict check

The executor today applies a delta to whatever the DACL holds then. That stays the default. New:
`AclChange.ExpectsPlanned`, set by both plans above.

1. The executor reads the DACL and applies the delta in memory.
2. Nothing would change: success, nothing written (also a retry after a timeout whose write went through).
3. The explicit allow and deny entries differ from `PlannedFrom` (compared as a multiset): the step fails with
   `BatchExecutor.ConflictMessagePrefix` and writes nothing. `ErrorTranslator` already shows this as a conflict. The
   operator reads again.
4. Otherwise it writes.

Inherited entries are not compared. The undo plan does not set the flag (`Inverse()` drops it): it puts back or takes
out exactly what the step changed (`AppliedAcl`), and keeps what others changed since. `Inverse()` sets
`AclChange.AddsExactEntries`: an entry the step removed is written again even where another one with a wider mask covers
it (`DaclEditor` otherwise leaves a covered entry out), so that removing the wider one later does not take its rights with
it. This holds for the undo of every DACL step of the program.

### 5.4 Confirmation and undo

- *Execute* is never the Enter default (`ExecuteByEnter = false`).
- The typed confirmation is the domain's DNS name. It is asked for every finding marked *typed confirmation* above, for
  a removal on a Tier 0 object or of a trustee that is not a domain SID, and for more objects than the confirmation
  threshold.
- The undo of such a plan asks again (`UndoConfirmation`).
- Undo is `RollbackPlanner` as it is: the inverse of `AppliedAcl`.

## 6. Core types

New, `AdMng.Core/Delegation/`:

| Type | Meaning |
|---|---|
| `DelegationTask`, `DelegationTaskCatalog` | the seven tasks; `Entries(task, sid, name)` → `AceSpec` list (pure) |
| `DelegationPrincipal`, `DelegationPrincipalReader` | the picked principals: SID, name, kind, security group, Tier 0, broad |
| `DelegationTier0` | pure rules on an object or SID; the subtree check |
| `DelegationReviewRequest`, `DelegationReviewReader` | streams `DelegationReviewBatch` (`IAsyncEnumerable`) |
| `DelegationEntry`, `DelegationEntryClass` | one row: object DN, name and kind, trustee SID, the parsed ACE (none for *Owner*), scope, class, removable, Tier 0, source of an inherited entry |
| `DelegationPlanner`, `DelegationPlan` | `PlanGrantAsync`, `PlanRemoveAsync`: the `ChangePlan` and what needs a typed confirmation |

Changes to existing Core:

- `AdMng.Core/Security/DefaultAccessRules`: the default trustees, the schema default match and the reader of class
  defaults, moved out of `DirectoryAclScan`. U4b calls it. Its results must not change (its tests stay as they are).
- `AdMng.Core/Security/SchemaIds`: the class and attribute GUIDs of section 3.
- `AclChange.ExpectsPlanned` and the check in `BatchExecutor.Security.cs`.
- New `IssueCodes` for the findings of section 5, with `Issue.*` strings in `en` and `pl`.
- `DelegationReviewReader.ReadObjectsAsync` reads some objects of a review again after a removal (section 7).

Types with directory values override `ToString` with counts or the type name.

## 7. Presentation view models

New, `AdMng.Presentation/Delegation/`:

| Type | Meaning |
|---|---|
| `DelegateControlViewModel` (`PlanWizardViewModel`) | Details: the target, principals (add with the picker, remove), task boxes, the list of entries to be written, updated as the choice changes. *Next* plans and shows the preview |
| `DelegationReviewViewModel` (`WindowViewModelBase`, `IHasPageStatus`) | root, read options, *Review* and *Stop*, rows, filters, *Remove selected…*, *Export to CSV* |
| `DelegationEntryRowViewModel`, `DelegationText` | the localized texts of a row |
| `DelegationReviewExport` | the CSV file |
| `IDelegationDialogs` | `ShowDelegateControlAsync(containerDn)`, `ShowDelegationReviewAsync(containerDn?)`, `ShowPlanPreviewAsync(preview)`; found as `_dialogs is IDelegationDialogs` |

Filters: text (object, principal, rights), one principal, allow or deny, Tier 0 only. *Group by principal* as on the
Security tab, once the read ended; else the rows are in the order of the tree (as they arrive while the read runs). After
a removal the changed objects are read again.

Also:

- `ShellViewModel.Delegation.cs`: the two commands and their palette descriptors. The target is the parameter, else the
  one selected OU or domain row, else the current list's container, else the selected tree node (the order of the Group
  Policy commands, without sites). Disabled without a connection or such a target.
- `IDialogViewModelFactory.CreateDelegateControl` and `CreateDelegationReview`.
- `AceText`: names the classes of *create* and *delete child* and the attributes of section 3, and appends "descendant
  *user* objects" for an entry with an inherited object type. Entries of today's plans read as before. Without this the
  preview would not say the class. The preview also shows entries of the directory, so the inheritance text follows
  `PermissionScope`: an inherit-only entry says "child objects only", one that does not propagate further says *direct*.
- `WizardPlan` gets `UndoConfirmation`.
- Strings in one block in both resx files, `Roadmap phase 6 – delegation`; keys in `L.Delegation.cs`.

CSV columns: object DN, object, kind, principal, SID, allow or deny, rights, raw mask, object type GUID, applies to,
class of the entry, inherited from, Tier 0. The rows as filtered. Formula protection on.

## 8. Views and entry points

- `AdMng.App/Delegation/DelegateControlWindow` (modal) and `DelegationReviewWindow` (modeless, one per connection
  window, through `ToolWindows`), both registered with `AddWindow` in `AppHost`.
- `DialogService.Delegation.cs` implements `IDelegationDialogs`. It is found by type, so it needs no registration.
- Tree context menu of the domain and of an OU: *Delegate Control…* and *Delegation review…*.
- *Action* menu: `object.delegateControl` and `object.delegationReview`, after `object.permissionOptions`.
- Command palette: the same two ids.
- Smoke test `SmokeTest.Delegation.cs`: both windows disconnected.
- `GroupPolicyWindowTests` counts the domain's tree menu items with the domain DN (9 today, 11 then).

## 9. Privacy and safety

- Descriptors, names, DNs and SIDs stay in memory with the window. Diagnostic logs and the status log get message keys
  and counts only (rule 1).
- The only file is the CSV the operator asks for. No setting stores a DN, a SID or a filter.
- No passwords. No new network path: the global catalog of the same DC is allowed by rule 4.

What must never happen:

- a write without the preview, or started by Enter;
- a change of an inherited entry, the owner, the SACL or the protection flag;
- removing a schema default, provisioning, built-in or managed entry;
- writing when the explicit entries changed since the preview;
- writing on a Tier 0 target, for a Tier 0 or broad principal, without the typed confirmation;
- a partial list shown as complete.

## 10. Tests and what only a real Windows domain can confirm

- Core, fake directory: the entries of every task; the classes of section 4.3 on a sample with defaults, a protected OU,
  a delegation, a deny, an owner and an inherited entry from above; paging and *Stop*; grant and removal plans (already
  present, already gone, not writable, every warning); inherited entries untouched; the conflict check (changed DACL,
  retry); undo of both; U4b unchanged.
- Lab (skipped without `ADMNG_TEST_LDAP_*`), in the run's own OU: delegate *Reset passwords* to a lab group, a member
  resets a password, the review lists the entries, removing them takes the right away, undo gives it back.
- Presentation: texts in `en` and `pl`, the live entry list, filters, confirmation text, CSV content and a name that
  starts with `=`, session end.
- App: UI tests on Windows only.

Only a real Windows domain can confirm:

- that each task writes what ADUC writes (compare *Advanced Security Settings*), and that the delegate can do the task;
- how many entries of a fresh domain and of Exchange show as delegations (section 4.3);
- that AdminSDHolder restores a protected account as the warning says;
- `sDRightsEffective` and `tokenGroups` for a delegated account;
- that the DC returns the written DACL as the conflict check expects;
- reading the descriptors of a large domain: time and memory.

## 11. Decisions for the owner

Each has a safe default. None blocks the build.

1. *Join computers* on an OU: ADUC's template offers it on the domain only. Default: offer it on both.
2. Tier 0 targets and broad principals: confirm by typing (as written here) or refuse. Default: typed confirmation.
3. Delegating to a single user account: allow with a warning, or groups only. Default: warn.
4. Removing entries whose trustee is not a domain SID (they may come from Windows setup): allow with the typed
   confirmation, or keep them read-only. Default: allow. A wrongly given *Everyone* entry is what a review is for.

## 12. Work split

1. **Core**, with tests: sections 3, 4, 5 and 6, the fake data in `tests/AdMng.Testing`, the lab test, the `Issue.*`
   strings.
2. **Presentation**, with tests: section 7 and its strings. Nothing is visible yet.
3. **App**, entry points and documents: section 8, window registration, smoke test, UI tests (written; not run yet, they
   need Windows), the guide `docs/DELEGATION.md` and `docs/en/DELEGATION.md` with matching headings, README rows in both
   languages, a *Nowe* section and the English summary paragraph in `docs/releases/NEXT.md`, this note's section 13 and
   its row in [docs/dev/README.md](README.md).

## 13. As built

### 13.1 Core (first part)

`AdMng.Core/Delegation/` as in section 6, plus `DelegationDomain` (the domain's SIDs and the special containers, read
once per run). Decisions taken while building, beyond what is said above:

- `DelegationTask` is an enum; its names are the task ids of section 3. `DelegationTaskCatalog.Entries(tasks,
  principals)` gives the list the wizard shows (catalog order, each entry once). The wizard gets the principals' SIDs and
  names from `DelegationPrincipalReader`; `PlanGrantAsync` takes their DNs and reads them again.
- `DelegationReviewReader` yields a batch per 500 objects, each with its rows, the names found since the last one, the
  `AclObjectTypes`, the domain SID and the counts so far. Names of other domains come in a last batch without rows.
  Tree order is the view's job.
- An *Owner* row has class *Delegation* and no ACE (`DelegationEntry.IsOwner`).
- `DelegationPlanner` returns a `DelegationPlan`: the `ChangePlan` without a title, and `NeedsTypedConfirmation` for the
  findings. The confirmation threshold and the title are the caller's.
- Findings reuse `NotFound`, `NotApplicable`, `SecurityNotReadable`, `SecurityNotWritable` and `AdminSdHolder`; the new
  codes are `Delegation*` in `IssueCodes`.
- Tested on the fake directory and on the Samba lab: the DC enforces the delegation, the undo gives the right back, and
  the DC returns the written DACL as the conflict check expects. A real Windows domain is still unconfirmed (section 10).

### 13.2 Presentation (second part)

`AdMng.Presentation/Delegation/` as in section 7, with `AddAdMngDelegation` for the two view models. Nothing is visible
until the App implements `IDelegationDialogs`: without it both commands are disabled. Decisions taken while building,
beyond or different from what is said above:

- `AceText.Describe` names the classes and attributes of the tasks only for an entry of one of them; `AceText.Rights`
  without names reads as before. The removal preview gets the names the review read from the directory
  (`ChangePlanPreviewRequest.ObjectTypeName`), so an entry of any attribute or class is named.
- The removal preview names a well-known trustee as the list does; `DelegationPlanner` accepts a name without a domain
  for that.
- The review has no *done* message of its own: at rest the status line says the summary (entries, objects read, the root
  read), which follows the filters. The root in it and in the file name is the root that was read.
- *Remove selected* takes the chosen rows that are shown; a row hidden by a filter stays chosen and is not removed.
- After the preview closed, the objects of the plan are read again when it ran, or when the plan found an entry or an
  object already gone. An object whose read fails leaves the list, which then says it is not complete.
- A wizard principal that cannot get rights (distribution group, contact) stays in the list with a note; the preview
  says the error.

### 13.3 App, entry points and documents (third part)

`AdMng.App/Delegation/` (the two windows), `DialogService.Delegation.cs`, `ToolWindows.Delegation.cs` and
`SmokeTest.Delegation.cs`, as in section 8. Decisions taken while building, beyond or different from what is said above:

- The change plan preview of a removal needs no code of its own: `DialogService.ShowPlanPreviewAsync` of the Group Policy
  windows has the signature of `IDelegationDialogs`.
- Tree menu: the two items follow the certificate items of the domain and of an OU, before the helpdesk items of the
  domain, each group behind its separator. The domain's menu has 11 items with the domain DN.
- Grouping by principal: `DelegationList` (attached properties) gives the list a `ListCollectionView` over the rows of the
  view model's groups with one `Expander` header each; without grouping the list shows the view model's collection itself,
  so a read appends rows. There are no groups while a review is read (every part would build them anew and the list would
  jump); a group the operator closed stays closed when the groups are built again (a filter, the read after a removal).
- *Stop* of the review is the *Cancel* of the action button *Review*, as on every page with an action button; no string of
  its own.
- Keys: F5 reads (the review) or reads the container again (the wizard), Space ticks the focused row, Enter in the filter
  box goes to the list, Delete removes the focused principal. Neither *Review* nor *Remove selected* nor *Execute* is the
  Enter default.
- Strings added for the views: `Delegation.Control.NoPrincipals`, `Delegation.Control.RemoveName`,
  `Delegation.Column.Select`, `Delegation.Column.Note`.
- Guides: [`docs/DELEGATION.md`](../DELEGATION.md) and [`docs/en/DELEGATION.md`](../en/DELEGATION.md).
- Not run: the WPF UI tests (`tests/AdMng.App.UiTests/Delegation/`) and the smoke test, which need Windows. The XAML was
  checked against the view models and existing views only; nothing has been seen on a screen.
