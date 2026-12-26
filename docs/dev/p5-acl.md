# Phase 5: permission-based account options (first stage)

Design note. Written before the build; section 10 says what was built.
It covers one bullet of roadmap phase 5 (`README.md`, "Phase 5 – Helpdesk+ and security").
The rules of [`CLAUDE.md`](../../CLAUDE.md) apply.

## 1. Scope

The three options of ADUC that are not attributes but entries (ACEs) in the DACL:

| Option | Objects |
|---|---|
| *Protect object from accidental deletion* | any object except the domain head |
| *User cannot change password* | users and inetOrgPerson |
| *Manager can update membership list* | groups |

The stage builds Core and Presentation view models. Nothing is visible in the program yet; the views are section 11.

It does:

- reads the current state from `nTSecurityDescriptor`, DACL only,
- changes it only through the change plan, with preview, validation, audit, rollback and the PowerShell export,
- works for one object or many.

It defers:

- App views: the check boxes on the *Object*, *Account* and *Managed By* tabs, the two disabled boxes of the *New object*
  dialog (ADUC ticks protection for a new OU), a context menu command, an operation in the batch editor.
- A warning in the delete and move preview when the object is protected (the DC already refuses).
- `Set-ADObject -ProtectedFromAccidentalDeletion` and similar cmdlets in the export. The existing `Get-Acl`/`Set-Acl`
  lines already write these changes.
- The read-only Security tab, Tier 0 badges, the ACL editor.

## 2. The ACEs

| Option | Where | ACE |
|---|---|---|
| Protect | the object | deny, Everyone (`S-1-1-0`), Delete and Delete subtree (`0x10040`), this object only |
| Protect | its parent | deny, Everyone, Delete all child objects (`0x2`), this object only |
| Cannot change password | the user | two deny object ACEs, SELF (`S-1-5-10`) and Everyone, control access (`0x100`), `ab721a53-1e2f-11d0-9819-00aa0040529b` |
| Manager can update | the group | allow object ACE, SID of the `managedBy` object, write property (`0x20`), `member` (`bf9679c0-0de6-11d0-a285-00aa003049e2`) |

Sources:
[protect an OU](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2003/cc739350%28v=ws.10%29),
[the Object tab](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-r2-and-2008/dd145376%28v=ws.11%29),
[set cannot change password](https://learn.microsoft.com/en-us/windows/win32/adsi/modifying-user-cannot-change-password-ldap-provider),
[read it](https://learn.microsoft.com/en-us/windows/win32/adsi/reading-user-cannot-change-password-ldap-provider),
[manager can update](https://learn.microsoft.com/en-us/archive/blogs/dsadsi/issues-while-setting-a-manageby-properties-of-a-group-object-in-active-directory)
(a Microsoft support blog; no reference page was found).

Turning an option off:

- Protect: take Delete and Delete subtree out of Everyone's deny ACEs on the object. Other rights in the same ACE stay
  (Windows may have merged it with *Delete all child objects*). The parent's ACE stays, as with ADUC: it may serve other
  children.
- Cannot change password: remove the two deny ACEs and add the two allow ACEs (Microsoft turns the type back to allow).
  Turning it on removes the matching allow ACEs, which the default DACL of a user has.
- Manager: take write property out of the manager's allow ACE for `member`. Other rights stay.

State of an option:

| State | Protect | Cannot change password | Manager can update |
|---|---|---|---|
| On | object and parent ACE | deny for SELF and Everyone | ACE for the current manager |
| Partial | object ACE (or one right of it) without the rest | one of the two (the user cannot change it; ADUC shows an empty box) | – |
| Off | no object right (the parent's ACE alone says nothing) | neither | no ACE |
| Not applicable | domain or partition head | not a user | not a group, no manager, manager not readable or without SID (a contact) |

"Unreadable" is a fifth state: no DACL came back (the object, or the parent of a protected one). Which ACEs count:

- only explicit allow and deny ACEs (never inherited ones) that apply to the object itself (not inherit-only);
- the object type must be the one of the table: a broader ACE (all extended rights, all properties, full control) is
  another delegation and is not this option, as for ADUC's check boxes;
- generic rights are mapped (`DirectoryAccessMask`);
- only ACEs without inheritance flags ("this object only") are edited. An explicit inheriting ACE (e.g. container
  inherit) also counts for the state but is never changed: if it still holds the option after the delta, the plan shows
  an error.

An option that already is in the wanted state is left alone (no clean-up of the other ACEs); "off" for a password option
that is off does not add the allow ACEs.

## 3. Data read

All reads use the window's session, so one DC (rule 4). Base reads only, no paging. Every DN comes from
`DistinguishedName` (rule 3). Everything stays in memory.

| Read | Attributes |
|---|---|
| Each object | `objectClass`, `name`, `nTSecurityDescriptor`, `sDRightsEffective`, `managedBy`, `pwdLastSet` |
| Each parent, once (protect) | `objectClass`, `name`, `nTSecurityDescriptor`, `sDRightsEffective` |
| Each manager, once | `objectSid`, `name` |

`nTSecurityDescriptor` is requested with `LDAP_SERVER_SD_FLAGS` = DACL only. Today a read asks for owner, group and
DACL, so `DirectorySearch` gets `SecurityDescriptorParts` and these reads are base searches. The write is already DACL
only (`ModifyOptions.SecurityDescriptorFlags`). Many objects are read with bounded parallelism and streamed.

## 4. Core types (contracts)

Reused: `ChangeAction.ModifySecurity`, `AclChange`, `AceSpec`, `DaclEditor`, `SecurityDescriptorSummary`,
`EffectivePermissions`, the audit entry and `RollbackPlanner`.

- `AdMng.Core/Security/`:
  - `PermissionOption`, `PermissionOptionState`, `PermissionOptionReason`.
  - `AceRequirement(Qualifier, TrusteeSid, ObjectType, Mask, Present)`: rights that must or must not be there.
  - `PermissionOptionRules` (pure): the requirements of an option for the object and for the parent, the state of a
    DACL, and `Delta(dacl, requirements)` → `AclChange`.
  - `PermissionOptionReader` (takes `IDirectoryReader`): streams one `PermissionOptionReading` per DN (name, kind, state
    and reason per option, manager name, whether the DACL may be written). `ToString` has no values.
  - `AclChange.KeepsOrder`: existing ACEs keep their bytes and order. A new deny ACE goes after the leading explicit deny
    ACEs, a new allow ACE before the first inherited ACE. For a canonical DACL this is today's result. `DaclEditor`
    reorders without the flag, as before. `Inverse()` and the executor's union keep it.
- `AdMng.Core/Batch/`:
  - `SetPermissionOptionOperation(PermissionOption Option, bool Enabled)`.
  - `PlannedChange.AceRequirements`. The step also carries the delta of plan time in `Acl` (preview, export). The
    executor computes the delta again from the DACL it reads, so changes of others are kept and the wanted state is
    reached. Audit and rollback use `AppliedAcl`, as today.
  - A planning part in `Batch/Planning/`, called by `ChangePlanner`.
- `AdMng.Core/Directory`: `DirectorySearch.SecurityDescriptorParts`.

Plan rules:

- One plan object per DN. The parent's ACE is a plan object of the parent, one per parent, and a step of its own
  (`PlannedChange.IsParentEntry`), the first step of that object. When the parent is also a target, its own security step
  stays separate and comes after its attribute changes: the steps of one object run one after another and each reads the
  DACL again, so no write loses the other, and another change of the parent that fails does not keep the entry from being
  written (with one merged step it did, and the children stayed partly protected, also after *Retry failed*).
- The plan objects that get a parent's ACE come first, a container before the ones below it (also a parent that is a
  target): a stopped run never leaves a child protected without its parent. A parent write that fails at run time does not
  stop its children; the results show it, and the children read as partly protected.
- A parent is written only for children that can run. A parent whose DACL cannot be read or written, or that is a target
  with errors, blocks its children: the object ACE alone does not protect (the right *Delete child* on the parent is
  enough to delete). A parent's "cannot apply" findings (a domain head selected with the OU below it) do not block: it
  still takes the entry, and the findings are warnings.
- Each such plan object says so (`ObjectPlan.ParentProtection`: the children it serves and the entry step;
  `ForChildrenOnly` when it is no target). So:
  - the preview ties the entry to its children: it is not excluded by itself and goes when all of them are excluded; a
    parent that is a target has its own changes as a second block that can be excluded without losing the entry;
  - *Retry failed* never passes such a container as a target: the children of an entry that was not written are planned
    again, those that did not fail only for the parent's entry (`BatchRequest.ParentEntryDns`);
  - an undo takes the entries out after the protection below them (reverse order, so the entry is also the last step of its
    object). The entry stays when the protection of one of the children could not be removed (the executor skips it) and, in
    the preview, when one of them is excluded. A retry never leaves the entry step out as done and never takes it for the
    container's own security step: the planner adds it only while the DACL lacks it.
- `managedBy` changed in the same request as the manager option: the new manager gets (or loses) the ACE, and the old
  manager loses it. A `managedBy` change without the option in the request does not touch the DACL (the sheet sends the
  option when the manager changes and the box is ticked). A manager who cannot be read (the replaced one, or the current
  one when turning off) gives a warning that their entry may remain, instead of "nothing to change".
- An option that cannot apply to an object (not applicable; no manager, or one without SID or not readable, when turning
  on) is an error when the request holds no other permission option that can apply to the object, else a warning: the
  other options are written. Without this, a computer in "protect + cannot change password" for a mixed selection would
  not be protected. Turning the manager option off without a manager is nothing to do.
- Errors (the object is skipped, other objects run): DACL not readable or not writable; the option still held by an
  inheriting ACE; *cannot change password* together with *must change password at next logon* (ADUC refuses this; the
  value after the request counts, also one already stored); an option together with delete, move or rename in one request;
  two opposite values of one option.
- The existing `adminCount=1` warning covers protected accounts: SDProp resets their DACL within an hour.
- New `IssueCodes` need their `Issue.*` strings in the Core part (`LocalizationTests` checks every code). The codes must
  not collide with those of the other planners (`Issue.ManagerNotFound` is the bulk creation's), so the manager codes are
  `GroupWithoutManager`, `GroupManagerNotReadable` and `GroupManagerWithoutSid`.

## 5. Presentation view models

In `AdMng.Presentation/Permissions/`.

| Type | Kind |
|---|---|
| `PermissionOptionFieldViewModel` | one check box of a property sheet (`PropertyFieldViewModel`); `bool?` value, null = partial; reads in `LoadDetailsAsync`; yields `SetPermissionOptionOperation`; read-only with a reason |
| `PermissionOptionsViewModel` | many objects: streaming read with progress and Stop, counts per option and state, a choice per option (leave, on, off), *Apply* through `IChangeCoordinator.ApplyAsync` (more than one object opens the preview); stops with its session |
| `PermissionText` | names of options, states and reasons |

- The field is **not** added to `PropertyPageFactory` and the view model is not registered or opened.
- The preview gets the names of the two rights (change password, write members) in `AceText` and localized names for
  Everyone and SELF.
- `PropertySheetViewModel` looks at all plan objects (errors, "nothing to save", result), not only the first: a
  protection adds one for the parent container. For one object nothing changes.
- The batch editor has no editor for `SetPermissionOptionOperation` (an operation in its menu is deferred, section 1),
  yet *Apply* for many objects opens it. It keeps such operations of its request as they are and puts them into every
  preview (`PresetOperationTexts` names them for a later view).

## 6. Secrets and privacy

- No secrets are involved. No new network path.
- Descriptors, manager names and SIDs are directory data: memory only, never in diagnostic logs (rule 1).
- The session log keeps what it keeps for `ModifySecurity` today: rights and SIDs, no names, in memory.

## 7. Tests

- Core, fake directory: states and requirements, the merged ACE (`0x10042`), a non-canonical DACL stays in order, one
  parent step for many children, a parent that is also a target, blocked parent, the conflicts, a DACL changed between
  plan and run, rollback, export, a read that asks for the DACL only.
- Lab (skipped without `ADMNG_TEST_LDAP_*`), in the run's own OU with unique names:
  - protect, the delete fails (LDAP 50), unprotect, the delete works, the parent ACE is still there;
  - cannot change password: another account's password change fails (LDAP 19) and works after turning it off. The test
    account gets `pwdLastSet = 0` directly, so no password age policy is needed;
  - the manager can add a member only with the option on.
- Presentation: states and counts, no operation when nothing changed, `ForcePreview` for many, strings in both languages.

A probe on the Samba lab for this note showed: the DC enforces all three; a tree delete of the parent also removes a
protected child; a deny for SELF alone already stops a password change. The lab tests
(`tests/AdMng.Directory.IntegrationTests/Integration/PermissionOptionLabTests.cs`) keep this: the DC refuses the delete
of a protected object (LDAP 50), a password change (delete and add of `unicodePwd`, LDAP 19) and the manager's member
change without the option, and returns the DACL alone for a read with the DACL flag.

Only a real Windows domain can confirm:

- that ADUC shows the same boxes for what the program writes, including merged ACEs and the partial states,
- that ADUC leaves the parent ACE when protection is turned off, and moves the manager's ACE when the manager changes,
- that the user cannot change the password at the Windows logon screen,
- what a delegated account may change, and `sDRightsEffective` for it,
- the exported `Set-Acl` script.

## 8. Decisions for the owner

1. **Deleting a subtree ignores the protection of objects inside it** (ADUC: *Use Delete Subtree server control*).
   Should the program warn about, or block, such a delete? It costs reading the DACL of every object in the subtree.
   Recommended: warn, in a later step.
2. **The parent's ACE after unprotecting.** It stops delegated accounts that only hold *Delete child* there from deleting
   unprotected objects. Keep it as ADUC does (recommended), or remove it when no protected child is left?

## 9. Work split

1. **Core**, with tests: sections 2 to 4, the additions to `tests/AdMng.Testing` they need (DACL-only search, default
   user DACLs, a managed group), the `Issue.*` strings (`en` and `pl`), the lab tests.
2. **Presentation**, with tests: section 5 and its strings. No paragraph in `docs/releases/NEXT.md` (nothing is visible).

All strings are one block in both resx files, directly before `</root>`, marked
`Roadmap phase 5 – permission-based options`.

## 10. As built

Sections 2 to 5 as above, with these details.

- **The field** (`PermissionOptionFieldViewModel`): `IsChecked` is the box, null while unread, partly set or unreadable
  (false for what does not apply, as ADUC shows it). It reads in `LoadDetailsAsync`; the fields of one load share the
  read (`FieldContext.ReadPermissionOptionsAsync`). With only the parent's DACL unreadable the box stays editable:
  turning protection off does not need it.
- **The manager box** is given the `managedBy` field of its page. Another manager with the box ticked moves the entry;
  clearing the manager unticks and locks the box and sends "off", so the old manager loses the entry. Back at the original
  (empty) manager the box is as read. Without the right to write the DACL it stays ticked and says that the old manager
  keeps the permission; replacing a manager who cannot be read says that an entry may remain.
- **Must change at next logon** turned on for an account that cannot change its password, with the box untouched, is
  refused by the sheet (`PropertyFieldViewModel.CheckRequest`): the planner reads no DACL for it. The finding is listed on
  the sheet and does not hold *Apply* down.
- **The window for many objects** (`PermissionOptionsViewModel`) closes once *Apply* hands several objects to the batch
  editor; one object is written directly and read again.
- **The sheet** names another object of the plan in front of its findings ("IT: access denied").

Left for later:

- The batch editor and the *Reset password* dialog do not refuse *must change at next logon* for an account that cannot
  change its password (only a request that also holds this option is checked).

## 11. As built: the views

The second stage adds what section 1 deferred, except the *New object* dialog.

- **Property sheets** (`PropertyPageFactory`): the box of *User cannot change password* is among the account options,
  right after *User must change password at next logon* (users and `inetOrgPerson`); *Manager can update membership
  list* is under the manager on the *Managed By* tab of groups; *Protect object from accidental deletion* ends the
  *Object* tab of every object (the domain head shows it locked with the reason). `PermissionOptionFieldViewModel` got
  `IsThreeState`: only a partly set option (or one that cannot be read) has a three-state box.
- **Window for the selection** (`Permissions/PermissionOptionsWindow`): the command `object.permissionOptions`
  (*Permission options…*, no shortcut) in the list's context menu, the *Action* menu and the palette, one modeless window
  per call. The choice of an option is a drop-down (`PermissionOptionChoiceViewModel.SelectedChoice`).
- **Batch editor**: an operation *Permission option* (`PermissionOptionEditorViewModel`: which option, on or off). It
  replaces the `_presetOperations` / `PresetOperationTexts` of section 5: what *Apply* hands over is now an ordinary,
  removable entry of the list of operations.
- Guide: chapter 5 of [HELPDESK.md](../en/HELPDESK.md#5-permission-options).

Left for later:

- The two boxes of the *New object* dialog (ADUC ticks protection for a new OU): the create path does not plan
  permission options.
- A warning in the delete and move preview about protected objects, in particular inside a subtree that is deleted with
  everything in it (section 8, decision 1).
- `Set-ADObject -ProtectedFromAccidentalDeletion` in the export, the Security tab, Tier 0 badges.
