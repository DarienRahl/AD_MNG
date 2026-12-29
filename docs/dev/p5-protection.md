# Phase 5: protection from deletion for new objects, PowerShell, delete and move

Design note of the first stage. Written before the build. Where this note and a later "as built" chapter disagree, "as built"
wins. It picks up what [p5-acl.md](p5-acl.md) section 11 left for later. It covers the bullet of roadmap phase 5 about
ACL-based fields (`README.md`, "Phase 5 – Helpdesk+ and security"). The rules of [`CLAUDE.md`](../../CLAUDE.md) apply.

## 1. Scope

**The stage does**

1. The two boxes of the *New object* dialog work. *Protect container from accidental deletion* for a new organizational
   unit, ticked by default, as in ADUC. *User cannot change password* for a new user.
2. `New-AdmOrganizationalUnit -ProtectedFromAccidentalDeletion`, `$true` by default, as in RSAT. It goes through the
   pending plan. The owner asked for this.
3. Delete and move previews warn when a target is protected, or an object inside a subtree that is deleted with its content.
4. The PowerShell export writes `Set-ADObject -ProtectedFromAccidentalDeletion` where a plan protects or unprotects.

**The stage defers**

- Blocking such a delete or move. The stage only warns (section 12, decision 1).
- The box for other new objects. The dialog creates no other container, and ADUC offers the box for containers only.
- The bulk creation wizard, CSV creation and *Copy user*. *Copy user* already copies *cannot change password*.
- Warnings for deletes that are not planned by the change planner: GPOs, WMI filters, DNS records, undo of created
  objects, the Recycle Bin.
- Tier 0 badges and the ACL editor.

## 2. Seams reused (no second one)

| Need | Existing seam |
|---|---|
| The entries, their state and delta | `PermissionOptionRules` (`ForObject`, `ForParent`, `ObjectState`) |
| A permission step of a new object | `AclPlanning.ForNewObject`, `PlannedChange.AceRequirements` (the executor computes the delta again from the DACL it reads) |
| The entry on the parent | `ParentProtection`, `IsParentEntry`, the ordering of `PermissionOptionPlanning.PlanParentsAsync` (containers first) |
| A read of one DACL | `DaclReads` (DACL only), `PermissionOptionReader.ParentAttributes` |
| Preview, execute, audit, undo | `ChangePlan`, `BatchExecutor`, `RollbackPlanner`, the preview views |
| New OU in the PowerShell window | `NewAdmOrganizationalUnitCommand`, `NewObjectOperation`, `PendingCreationPlanner`, `PendingPlanComposer` |
| Delete and move of every path | `ChangePlanner` (`PlanDeleteAsync`, the move of `PlanReadAsync`): shell, batch editor, computer review, quarantine, pending plan |
| Progress and Stop in the list | `PageStatusHolder.Begin` (`OperationScope.Token`) of the list document |

## 3. The *New object* dialog

- **Organizational unit.** The box is enabled and ticked. The plan is the `Create` step, then a `ModifySecurity` step of the
  new object (deny Everyone Delete and Delete subtree). The parent container gets its own plan object first (deny Everyone
  Delete all child objects) when its DACL lacks the entry, as for existing objects.
- **User and `inetOrgPerson`.** The *cannot change password* box is enabled. Its `ModifySecurity` step comes directly after
  `Create`, before the password and the enabling, so a failed step leaves the account disabled.
- *Cannot change password* together with *must change password at next logon* (unless *password never expires*) is refused,
  as ADUC does. Nothing is planned.
- A parent whose DACL cannot be read or written blocks the creation. The message says to untick the box.
- A plan with a parent entry runs one object at a time, in plan order. When the creation then fails, the entry may already
  be on the parent. The dialog says so.

## 4. Delete and move warnings

"Protected" means: an explicit deny of Delete or Delete subtree for Everyone on the object itself. Inherited entries do not
count, as for the check box. One of the two rights is enough (warn rather than miss).

| Plan | Read | Finding on the step |
|---|---|---|
| Delete of an object | its DACL | `ProtectedFromDeletion` (the DC normally refuses it, see below), `ProtectionUnknown` |
| Delete with the subtree | its DACL and every DACL below | also `ProtectedContent` (count and up to five names), `ContentProtectionUnknown` (count) |
| Move | its DACL | `ProtectedFromMove` (the DC may refuse it), `ProtectionUnknown` |

All are warnings. A step that already has errors is not read. Objects that the account cannot list are not seen; the guide
says so. `ProtectedContent` has two arguments, the count and up to five names; `ContentProtectionUnknown` has the count.
The DC refuses the delete only while the parent's entry denies *Delete child* too (otherwise the right on the parent
suffices), so the message of `ProtectedFromDeletion` says *normally*.

Where the operator sees them:

- **Previews** (batch editor, plan preview, pending plan): on the rows. The PowerShell commands write them as warnings.
- **Delete in the list with the content of an object:** before the typed confirmation the shell checks the selection and
  everything below it, with progress and Stop in the status line. The confirmation lists what was found and what could not
  be read. The plan does not check a second time.
- **Other direct changes** (delete without content, move, drag and drop, computer review): the coordinator asks one more
  question (default *No*) when the plan holds `ProtectedFromDeletion`, `ProtectedFromMove`, `ProtectedContent` or
  `ContentProtectionUnknown`. `ProtectionUnknown` alone does not ask; it shows as the usual warning.

## 5. PowerShell

**Command.** `-ProtectedFromAccidentalDeletion` defaults to `$true`. `$false` turns it off. Empty text of a CSV cell means
"not given", so `$true`. The refusal and the warning of R2b go. The plan of the OU is the same as in section 3. It is
refused when the parent's DACL cannot be read or written; the error then says that
`-ProtectedFromAccidentalDeletion $false` creates it.

The parent entry is a plan object without an `objectGUID`. `AdmPlanCmdlet` and `Show-AdmPlan` accept such an object. The
rows and the panel name the protection; a command also writes the row of the entry it needs on the parent.

**Export.** For an object's own protection step the script has `Set-ADObject -Identity $dn
-ProtectedFromAccidentalDeletion $true` (or `$false`). Other entries of the same step stay `Get-Acl`/`Set-Acl` lines. The
parent's entry keeps its `Set-Acl` lines; adding a rule that exists does nothing.

**Undo.** An undo of a created object must take the protection out before it deletes, or the DC refuses the delete.
`RollbackPlanner` therefore adds a `ModifySecurity` step before the `Delete`, also when the protecting step failed (a
request that got no answer may have reached the DC; with nothing to remove it writes nothing). The parent entry that the run
added is removed after it, by the existing rules. The undo of that undo (the preview offers it) writes nothing to the
deleted object and puts no entry back for it.

## 6. Data read and written

All on the window's session, so one DC. Filters by `LdapFilter.Present`, DNs by `DistinguishedName`.

| Read | Attributes | How |
|---|---|---|
| Parent of a new OU | `objectClass`, `name`, `nTSecurityDescriptor`, `sDRightsEffective` | base search |
| Each delete or move target | `nTSecurityDescriptor` | base search, bounded parallelism |
| Below a deleted object | `name`, `nTSecurityDescriptor` | paged subtree search, page 500, `(objectClass=*)` |

`nTSecurityDescriptor` is asked with the DACL flag only. Writes: `Create` and `ModifySecurity` (DACL only).

In memory only: a DACL is read, judged and dropped with its page. The result keeps counts and at most five names. Names go
into `ValidationIssue.Arguments` (screen), never into `Message`, a log or a file.

## 7. Core types (contracts)

| Type | Contract |
|---|---|
| `Security/DeletionProtection` (static) | `IsProtected(dacl)`; `Protects(PlannedChange)`: the step carries the deny requirement of the protection. |
| `Security/ProtectionScan` (record) | Checked, protected, unreadable, up to five names. `ToString` gives counts. |
| `Security/DeletionProtectionReader` | `ReadAsync(dn)`: protected, not protected or unreadable. `ScanBelowAsync(dn, IProgress<int>?, token)`: paged, cancellable, without the object itself. |
| `Batch/Planning/NewObjectPermissions` (public static) | `ProtectStep()`, `CannotChangePasswordStep()` and `AddParentEntriesAsync(reader, plan, checkPermissions, token)`: adds or merges the parent entry objects (containers first, `OneAtATime`) and puts the errors on the children. |
| `Batch/Planning/DeletionProtectionPlanning` (internal) | The warnings of section 4, called by `ChangePlanner`. |
| `PlanningOptions.CheckDeletionProtection` | Default true. |
| `IssueCodes` | The five codes of section 4, with `Issue.*` strings. |
| `NewObjectOperation.ProtectFromDeletion` | OU only; `PendingCreationPlanner` adds `ProtectStep()`, `PendingPlanComposer` calls `AddParentEntriesAsync`. |
| `RollbackPlanner`, `PowerShellExporter` | Section 5. |

## 8. Presentation

| Type | Change |
|---|---|
| `Dialogs/NewObjectViewModel` | `ProtectFromDeletion` (default true for an OU), `CannotChangePassword`, both `Is…Supported`, the refusal of section 3, `AddParentEntriesAsync`. Results are read from the object with the `Create` step, not from `Objects[0]`. |
| `Shell/ShellViewModel` | `DeleteAsync` with content: the check of section 4 before the typed confirmation. Stop deletes nothing. |
| `Changes/ChangeCoordinator` | The question of section 4. `ChangeRequest.DeletionProtectionChecked` turns the planner's check and the question off. |
| `Changes/PendingPlanViewModel` | "…, protected from deletion" for a new OU. |

## 9. Views and entry points

No new menu item, toolbar button, palette entry, window or page, so nothing to restructure. Only
`Views/NewObjectWindow.xaml` changes (two bindings and the hint under the box). The delete confirmations and the previews
show the new text through existing bindings.

## 10. Privacy and safety – what must never happen

- A directory write outside a change plan.
- A change or removal of an inherited entry.
- Removal of the parent's entry when protection is turned off. Only an undo removes what its own run added.
- "Nothing inside is protected" when a DACL was not read.
- A direct delete of protected content that the operator did not see.
- Names or DNs of protected objects in a log, settings or a file.

## 11. Tests

- **Core** (fake directory, part 1): the entries of a new OU and user; one parent entry for several new OUs, merged with a
  change of the parent; a blocked parent; warnings for target, subtree, move and unreadable DACLs; paging and cancel; undo of
  a created protected OU against a fake that refuses to delete a protected object (opt-in in `tests/AdMng.Testing`); export;
  the engine command, its rows and `Show-AdmPlan` with a parent entry.
- **Presentation** (part 2): dialog defaults, refusal and results; the delete confirmation and Stop; the coordinator's
  question; the pending plan text. Tests that create an OU or assert an exact delete text give their objects DACLs
  (`SetDefaultDacls`, `NewObjectSecurityDescriptor`).
- **App** (part 3, Windows only, not run yet): the two boxes; a delete confirmation that names a protected object. The
  existing UI tests that create an OU (`ObjectDialogTests`, `NewObjectStatusUiTests`, `CloseWhileWorkingUiTests`) need DACLs
  in their fake directory.

Only a real Windows domain can confirm:

- that ADUC shows the boxes of a new OU and user as ticked;
- that a delete with content really removes protected objects inside, and a move of a protected object is refused;
- that the creator can write the DACL of a new OU, and what a delegated account may do;
- what the exported script does, and whether `Set-ADObject` writes the parent's entry itself.

## 12. Decisions for the owner

Each has a safe default that the stage is built with.

1. A delete or move that hits protected objects: warn or block? Default: warn and ask (p5-acl section 8, decision 1).
2. A new OU whose parent's permissions cannot be written: refuse it, or create it unprotected with a warning? Default:
   refuse. The operator unticks the box or uses `$false`.
3. The check of a large subtree reads every DACL below the object. Should it stop after a number of objects? Default: no
   limit; Stop and Ctrl+C cancel it.

## 13. Implementation parts

1. **Core**, with tests: sections 3 to 7, the engine command with its help, strings and rows (as in R2b), the additions to
   `tests/AdMng.Testing`, the `Issue.*` strings (`en` and `pl`).
2. **Presentation**, with tests: section 8 and its strings.
3. **App and documents:** section 9, the smoke test if the windows need it, the UI tests (not run yet), the guide
   ([HELPDESK.md](../HELPDESK.md), [POWERSHELL.md](../POWERSHELL.md) and their English versions), the README rows and known
   limitations in both languages, the `## Nowe: …` section of `docs/releases/NEXT.md` (before `## Inne zmiany`, with a
   paragraph in `## English summary`), the "as built" chapter of this note and a line in the R2b note about its decision 2.

All strings are one block in both resx files, directly before `</root>`, marked `Roadmap phase 5 – protection`.

## 14. As built (1.4.0)

Only part 1 (section 13) is built: Core, the engine command and their tests. Sections 3 (the dialog boxes), 4 (the check
before the typed confirmation and the question of the coordinator), 8 and 9 are **not built yet**.

What a user sees today:

- `New-AdmOrganizationalUnit` protects the new unit by default.
- Plans of delete and move carry the warnings of section 4. Previews, the batch editor and the pending plan show them on
  the rows. A direct delete or move shows them as a notification after the confirmation, and the operation runs.
- The *New object* dialog is unchanged.
- The export and the undo are as in section 5.
- A direct delete with content reads the permissions of every object below after the typed confirmation, with no
  progress and no Stop (closing the window cancels it). The check before the confirmation (section 4) will move it there.

Known gaps for a later stage (found by the release review, both narrow): an undo of a created, protected unit that got
children meanwhile removes its protection and then the delete fails; an undo of an undo can put the parent's entry back
when some of the units were never created.

