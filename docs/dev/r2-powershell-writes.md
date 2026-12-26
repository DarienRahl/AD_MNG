# Track R, stage R2, first stage – write commands that fill a pending change plan (design)

Product description: README, *Track R – PowerShell window*, the part on writes through the change plan. Decisions:
[ADR-0010](../en/adr/0010-powershell-window-embedded-engine.md). The engine this builds on:
[r1-powershell-window.md](r1-powershell-window.md). This stage is called **R2a** below. Where this note and a later
"as built" section disagree, "as built" wins.

## 1. Scope

**R2a does**

- Commands that change existing objects. They never write to AD. They add operations to the window's pending plan:
  `Set-AdmObject`, `Enable-AdmAccount`, `Disable-AdmAccount`, `Unlock-AdmAccount`, `Add-AdmGroupMember`,
  `Remove-AdmGroupMember`, `Move-AdmObject`, `Rename-AdmObject`, `Remove-AdmObject`.
- `Show-AdmPlan`, `Clear-AdmPlan`, `Invoke-AdmPlan`. `Invoke-AdmPlan` only asks the window to open the preview.
- The presentation side of the pending plan: its view model, the preview, the confirmation, the execution through the
  existing pipeline.

**R2a defers** (next stages)

- `New-AdmUser`, `New-AdmGroup` (creation needs a Core planner; today it lives in `NewObjectViewModel`).
- `Reset-AdmPassword` and every password. The preview window cannot show or export generated passwords.
- The plan panel and everything else in `src/AdMng.App`. Copying commands from the PowerShell history to the console.
- Named parameters beyond `-DisplayName` and `-Description`. Removing single objects from the plan.

**Nothing is visible yet.** The engine gets the commands only when `PowerShellSessionOptions.PlanHost` is set.
Nothing in `src/AdMng.App` sets it. So there is no menu entry, no user guide text and no paragraph in
`docs/releases/NEXT.md`.

## 2. Seams reused (do not build a second one)

| Need | Existing seam |
|---|---|
| What to change | `BatchOperation` records (`Core/Batch/Operations.cs`). No new operation type. |
| Live values, validation, permissions, uniqueness, protected objects | `ChangePlanner` and `PlanValidation` |
| Finding an object again by `objectGUID` | `ObjectKeyResolver` |
| `-Identity` | `AdmIdentity`, `AdmSearchPlan` (engine) |
| Preview, diff, PowerShell tab, execute, results, undo | `ChangePlanPreviewViewModel` with a ready `ChangePlan` |
| Execution, audit, change notification, PowerShell history | `IChangeCoordinator` → `IBatchExecutor` |
| Typed confirmation | The batch editor's rule and its text `L.Batch.ConfirmExecute` |
| Issue texts | `ErrorTranslator.TranslateIssue` |

## 3. Flow

1. A command resolves its identities with the window's **read-only** reader.
2. It adds the new operations to the operations the object already has in the plan (`PendingOperations.Append`). A later
   operation that makes an earlier one pointless replaces it: a second move or rename (the planner allows one of each), a
   second enable/disable, unlock or delete, a replace or clear of an attribute (over earlier changes of it), a membership
   change of the same group. A delete is not combined with other changes of the same object: the command refuses it.
3. It refuses cross-object conflicts (5.2). Then it asks the plan host to plan **only these objects**. The host reads
   live values on the window's session and DC. The engine never gets the session, so it cannot execute a plan.
4. An object with an error is refused, with the localized reason. Warnings are written as warnings. An object that ends
   with no change is not kept (and is removed if it was in the plan); one warning names them.
5. The set is updated in one step. If these objects changed meanwhile (for example *Clear*), nothing is added.
6. The command writes one row per change of each object, as the plan now holds it: object, change, before, after, note
   and distinguished name (`AdMng.PlanChange`). The planner keeps replaced or cleared values and added or removed values
   in two steps, so the rows come in that order. Enable/disable and unlock read as words; secret values are masked.
7. *Preview* (button or `Invoke-AdmPlan`) plans the **whole** set again with fresh values, on the window's session and
   DC. It opens the preview. Nothing runs before the operator presses Execute there.
8. After the preview closes, the operations of succeeded objects leave the set. Failed, cancelled and refused ones stay.

## 4. Commands (`src/AdMng.PowerShell`)

| Command | Parameters | Operations |
|---|---|---|
| `Set-AdmObject` | `-Identity`, `-DisplayName`, `-Description`, `-Remove`, `-Add`, `-Replace` (hashtables), `-Clear` | Applied in this order, as `Set-ADObject` does: `RemoveValues`, `AddValues`, `SetValues` (also the two named ones), `ClearAttribute` |
| `Enable-AdmAccount`, `Disable-AdmAccount` | `-Identity` | `SetAccountEnabled` |
| `Unlock-AdmAccount` | `-Identity` | `UnlockAccount` |
| `Add-AdmGroupMember`, `Remove-AdmGroupMember` | `-Identity` (one group), `-Members` | `AddToGroups` / `RemoveFromGroups` on each member |
| `Move-AdmObject` | `-Identity`, `-TargetPath` | `Move` |
| `Rename-AdmObject` | `-Identity` (one), `-NewName` | `Rename` |
| `Remove-AdmObject` | `-Identity`, `-Recursive` | `Delete` (`IncludeSubtree`) |
| `Show-AdmPlan`, `Clear-AdmPlan`, `Invoke-AdmPlan` | – | – |

- `-Identity` and `-Members` take a DN, `objectGUID`, SID, `sAMAccountName` or UPN. They bind from the pipeline, also by
  the property `DistinguishedName` (for `-Members` in the group commands). A write command **never picks one of several
  matches**.
- One command takes at most 5 000 objects (identities handed to it, repeats included). It collects the pipeline first and
  adds at the end. Stop adds nothing, and neither does a terminating error (`-ErrorAction Stop`). `Rename-AdmObject`
  takes one object.
- The write commands and `Clear-AdmPlan` support `-WhatIf` and `-Confirm`. With `-WhatIf` nothing is added.
- `Show-AdmPlan` plans the whole set again (reads only) and writes every object, with "will not run" and the warnings.
- Values of `Set-AdmObject`: strings, numbers, booleans (`TRUE`/`FALSE`), GUIDs and arrays of them. Empty text, `$null`,
  dates and bytes are refused with a hint. Braces stay literal: `AddValues` and `Rename` render templates, so the
  command doubles `{` and `}`.
- `Set-AdmObject` refuses every secret attribute (`SecretAttributes.IsSecret` with the session's schema).
- Command classes derive from `AdmPlanCmdlet`. They are listed in `AdmCommands.PlanCatalog`, not in `Catalog`, and are
  registered only with a plan host. Messages: `CommandStrings*.resx`. Help: the MAML file. Completers: the existing
  attribute and container completers on `-Clear` and `-TargetPath`.

## 5. Core types (contracts)

### 5.1 `Core/Batch/Pending`

| Type | Contract |
|---|---|
| `PendingTarget` | `ObjectGuid`, `DistinguishedName`, `Name`, `Kind` as read by the command. |
| `PendingChange` | A target and its operations in command order. |
| `PendingUpdate`, `PendingUpdateOutcome` | Target, previous and next operations (next empty: remove). Outcome `Applied`, `Changed`, `TooMany`. |
| `PendingOperations` | Pure rules of one object's operations: `IsAllowed` (no password reset, no value of a well-known secret attribute), `CanCombine` (delete), `Append` (step 2 of section 3). |
| `PendingChangeSet` | Thread-safe, memory only. One entry per object, in the order of its first command. `MaxObjects` = 5 000. `Snapshot`, atomic `TryUpdate` (compares the operation instances), `RemoveApplied` (only the operations that were planned), `Clear`, event `Changed`. Refuses what `IsAllowed` refuses. |
| `PendingConflicts` | Pure check, no reads (5.2). |
| `IPendingPlanComposer`, `PendingPlanComposer` | `ComposeAsync(IDirectorySession, changes, PlanningOptions, progress, token)` → `ChangePlan`. Reads only. |

Also: `ChangePlanRisk.NeedsTypedConfirmation(plan, threshold)` (more executable objects than the threshold, or a delete,
move or password reset); a helper that escapes a template literal; `IssueCodes.PendingPlanConflict` with its two resx
texts. `Core/PowerShell/IPowerShellPlanHost` is all the engine knows of the window's plan: `Changes`,
`PlanAsync(changes, token)`, `Describe(issue)` (localized) and `RequestPreview()` (returns at once; false when there is
nothing to show or nowhere to show it). The engine calls it on the pipeline thread and waits for `PlanAsync` there, so it
must not wait for the UI thread.

### 5.2 The composer

- Each object has its own operations. So `ChangePlanner` gets an internal entry (`PlanTargetsAsync`) that plans a list
  of (DN, `objectGUID`, operations) with one shared planning context.
- That entry reads each object at its DN and checks the `objectGUID`. If the DN changed, it searches by `objectGUID`
  (`ObjectKeyResolver`, batched) and reads the object where it is now. A missing object is a `NotFound` error (the plan
  keeps the name and kind the command read). A missing group or target container is the planner's usual error.
- It runs the checks across objects: two objects with the same new DN, duplicate unique values.
- **Conflicts** (the composer, with the objects' current DNs). An object that the plan deletes, moves or renames must not
  be needed by another object of the plan: not as an ancestor, not as a group of a membership change, not as a move target
  or its ancestor, not as a DN written to an attribute (`manager`, `member`). The dependent object gets an error
  (`PendingPlanConflict`). A command refuses a new change in either role. The operator makes two plans.
- The plan has `OneAtATime = true`: objects run one by one in plan order, and an error on one does not block others.
  `ObjectPlan.ObjectGuid` is set, so results can be matched to the set. It has no title; the window gives it one.

## 6. Presentation

- `Changes/PendingPlanViewModel` (one per PowerShell window) implements `IPowerShellPlanHost` and replaces
  `PowerShellPendingPlanState` in `PowerShellWindowViewModel.PendingPlan`. `IsVisible` and `OperationCount` stay (the
  App binds `IsVisible`). New: `ObjectCount`, `Summary` ("Pending plan: 3 changes, 2 objects."), `PreviewCommand`,
  `ClearCommand` (no question), `IsPreviewing`, `CanHost`. While the plan of a preview is made: `IsPlanning`,
  `PlannedCount`, `PlanningText` ("Checking the changes: 120 of 300…") and `CancelPreviewCommand` (no preview opens, the
  set stays). It is pinned to the window's session. Events from the pipeline
  thread go through `IUiDispatcher`. It is not in the `PowerShell` folder, because it reads the settings (confirmation
  threshold, parallelism).
- `Changes/IPendingPlanDialogs`: `ShowPlanPreviewAsync(ChangePlanPreviewViewModel)`, `Task<bool>` like the other preview
  dialogs, so one method of the App's dialog service serves all. The App implements it later. `RequestPreview` returns at
  once, so a script can go on after `Invoke-AdmPlan`: the preview plans the set it finds when it opens.
- `PowerShellServices` gets an optional `Changes/PendingPlanServices` (`BatchEngines`, composer, dialogs), built only
  when `IPendingPlanDialogs` is registered. `PowerShellSessionRequest` gets `PlanHost`, set only then. The App registers
  none, and its factory ignores the property.
- Preview composes the whole set off the UI thread and gives the plan the title *PowerShell change plan* (preview,
  activity, audit, history). A plan that cannot be made is shown as an error, and no preview opens. Typed confirmation by
  `ChangePlanRisk` with the batch editor's text (the batch editor uses the same method).
- After the preview closes, the objects in its `AppliedObjects` leave the set, but only the operations that were planned.
  `AppliedObjects` (new on `ChangePlanPreviewViewModel`) holds the objectGUIDs of the objects that succeeded in the
  execution of the given plan, not in an *Undo*; *Undo* does not bring a change back into the set. An object with nothing
  left to change is not executed (*Skipped*), so it stays until *Clear*.
- Closing the window with a non-empty plan asks before discarding it (also after the session ended). A window closed by
  force (the connection window closes) discards it without asking. After the session ends, Preview is disabled and
  planning for a command fails with the "session ended" text.

## 7. Data read from the directory

Everything is read live, held in memory and never written to disk or a log (rule 1). All reads go to the window's DC.

| Read | How |
|---|---|
| Identity | Base read of a DN, or a subtree search of the domain with an `LdapFilter` filter, size limit 2. Attributes `objectClass`, `name`, `objectGUID`. |
| Object values | Base reads of each object: `ChangePlanner.BaseAttributes`, `objectGUID`, the attributes of the operations, `memberOf` and `primaryGroupId` for membership. Ranged values are completed. |
| Rights | `allowedAttributesEffective` and the creatable child classes, as the planner reads them today. |
| References | Groups and target containers, once per planning run. |
| Checks | Uniqueness and new-DN searches, the one-level check of a delete without `-Recursive`, the batched `objectGUID` search of a moved object. They are the planner's own, with its paging and batch sizes. |

## 8. Secrets and privacy

- R2a carries no password. The set refuses password operations and `Set-AdmObject` refuses secret attributes.
- `ToString()` of `PendingTarget`, `PendingChange` and `PendingUpdate` gives counts and kinds only.
- The plan lives as long as the window. It is not saved, not restored and not shared between windows.
- Rows show directory values in the scrollback, like the read commands. Secret values are masked in any case.
- A line with a hashtable key such as `pwdLastSet` is not kept in the history (the existing rule for names with `Pwd`).
- In ConstrainedLanguage a script cannot reach the set or the session. Code of the trusted mode could add operations;
  the preview still shows them and waits for the operator.
- These commands protect against mistakes. The only boundary stays the account's rights in AD.

## 9. Tests

- **Core:** the set (order, merge, atomic update, cap, `RemoveApplied`, refused operations, value-free `ToString`); the
  conflicts; the composer on `FakeDirectorySession` (every operation, literal braces, moved and missing objects, execute
  and roll back); the risk rule; the escape helper.
- **Engine:** the default options, and a context built as the App builds it, have **no** write or plan command. With a
  fake host the session has exactly `Catalog` and `PlanCatalog`. Each command adds the right operations and **the
  directory records no write**. Errors, ambiguity, secret attributes, conflicts, no change, `-WhatIf`, pipeline input,
  the cap, Stop, both languages, help, ConstrainedLanguage.
- **Presentation:** preview and confirmation, removal of succeeded operations, kept failures, clear, close question,
  ended session, no plan host without dialogs, and no file of `src/AdMng.App` names `PlanHost` or `IPendingPlanDialogs`.

**Only a real Windows Server domain can confirm:** the rights the DC reports against what it then refuses
(protection from deletion, move and rename limits); `memberOf` beyond 1 500 values; objects of other domains of a
forest. The preview opened from the window has not been seen on a screen (that comes with the App stage).

## 10. Decisions for the owner

1. Is this first set right, or is `New-AdmUser`, `New-AdmGroup` or `Reset-AdmPassword` needed before the plan panel?
2. For the password stage: may a generated password be seen only in the results of the confirmation window (and its
   confirmed export), never in the console?

## 11. Implementation parts

1. **Core** (with the engine commands, which have no other home): section 5, the planner changes, `PlanHost`, the
   commands of section 4 with their rows, texts, help and completers, the Core and engine tests of section 9. **Done**
   (`Core/Batch/Pending`, `Core/PowerShell/IPowerShellPlanHost.cs`, `AdMng.PowerShell/Commands` and `Planning`); only the
   `Issue.PendingPlanConflict` texts are in `Strings*.resx` so far.
2. **Presentation** (needs part 1): section 6, the resx block, the batch editor's use of `ChangePlanRisk`, the
   Presentation tests. No change in `src/AdMng.App`. **Done** (`Changes/PendingPlan*.cs`, `IPendingPlanDialogs`,
   `Localization/L.PendingPlan.cs`; tests in `AdMng.Presentation.Tests/PowerShell`).
3. **App** (later): the panel of the plan in the PowerShell window, the preview window as `IPendingPlanDialogs`, the
   user guide and release note, and the removal of the test that keeps `src/AdMng.App` without a plan host. **Done**
   (section 12).

## 12. As built: the App stage

The write commands are on in the shipped program: `AppHost` registers `DialogService` as `IPendingPlanDialogs` (scoped), and
`PowerShellSessionFactory` hands `PowerShellSessionRequest.PlanHost` to the engine.

**Guards checked before turning them on.** No command of the window writes to the directory except through the plan and the
preview's *Execute*: the engine's commands get only a `ReadOnlyDirectoryReader` and the `IPowerShellPlanHost` (`Changes`,
`PlanAsync`, `Describe`, `RequestPreview` – none executes), the script cannot reach either object in ConstrainedLanguage, the
file writers, jobs, modules, `Invoke-Expression` and remote sessions are not in the session, and *Execute* is pressed by the
operator only. **One gap of R1 was found and closed:** on Windows the engine counts `DirectoryEntry` (`[adsi]`),
`DirectorySearcher`, `ManagementClass`, `ManagementObject`, `ManagementObjectSearcher` and `CimSession` as core types, so a
script of the default mode could write to AD with `SetInfo()` or WMI's LDAP provider, with the operator's Windows identity
and no plan. `Guards/ConstrainedTypeGuard` takes these types off `System.Management.Automation.CoreTypes` once per process,
before the first runspace (after the type accelerators, which the engine makes from the same list, exist, so the trusted
mode keeps the names). ConstrainedLanguage then refuses every method call and property set on such an object, however it was
made (cast, `-as`, parameter type, `ForEach-Object -MemberName`, `.ForEach()`, script method), and `New-Object` and `::new`
refuse to make one. The cast itself (`[adsi]'LDAP://…'`) still makes the object, because the engine converts text to these
types through cached conversions that do not ask; a property **read** of it then binds with the operator's identity (a read
outside the session, not a write). The guard fails closed: without the engine's list no session starts
(`ConstrainedTypeGuardTests` fail first on a new engine version). The trusted mode and console programs still write around the
plan, as the guide and the trusted mode's question say.

**The panel** (`PowerShellWindow`, bound to `PendingPlanViewModel`): the summary, *Preview…* (an `ActionButton`, its Cancel
while the plan is made), *Clear plan*, the note that nothing is written before *Execute*, `PlanningText`, the warnings and the
list of objects. New on the view model: `Items` (`PendingPlanItem`: icon, name, DN, the changes in words without attribute
values, the state and note of the last planning of exactly these operations) and `Warnings` (objects deleted, objects moved,
objects whose changes will not run). A row's planning is remembered from the engine's `PlanAsync` and from the preview, keyed
by the operation instances; the panel reads nothing itself. **Enter** or a double-click opens the object. Refreshes of many
changes in a row are coalesced.

**Added to what this note said.** The preview of this plan has no default button (`ChangePlanPreviewRequest.ExecuteByEnter`):
`Invoke-AdmPlan` can open it while the operator types, and one Enter would otherwise execute a small plan. The preview is
owned by the window the operator works in (the shared `ShowPlanPreviewAsync`), not always by the PowerShell window. The
welcome of a window with a plan says that the write commands only add to it. No command palette entry: the entry points are
the panel's button and `Invoke-AdmPlan`.

**Tests.** `AdMng.Presentation.Tests/PowerShell/PendingPlanTests` (rows, warnings, staleness, the welcome, Execute not
default), `AdMng.PowerShell.Tests/ConstrainedTypeGuardTests` (the ADSI and WMI cases skip off Windows),
`AdMng.App.UiTests/PowerShell/PendingPlanUiTests` and `SmokeTest.PowerShell` (the write commands and the refusals in the
published program). **Not verified:** the Windows-only tests have not run yet; nobody has seen the panel on a screen.
