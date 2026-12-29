# Phase 3 – delete after quarantine, and the Recycle Bin warning (design, inactive accounts stage 2)

Roadmap: README, *Phase 3*, "Wizards: inactive accounts and computers (disable → describe → move → delete later)".
Stage 1 ([p3-inactive-wizard.md](p3-inactive-wizard.md)) disables, notes and moves. This stage deletes, later and only
by hand. It also adds a warning to the delete confirmations for forests without the AD Recycle Bin.

## 1. Scope

Does:

- lists the accounts of one quarantine OU that are disabled and carry a wizard note older than N days (default 90);
- deletes the ones the operator checks, through the change plan, after a new read of each;
- shows child objects and deletes them only after an explicit choice;
- warns on every delete confirmation when the AD Recycle Bin is off.

Defers: scheduled or automatic deletion; removing group memberships first; contacts and groups; DNS records and DHCP
leases of deleted computers; export of the list; restoring from this window (*Tools → Recycle Bin* does it); an entry
in the tree context menu.

## 2. What exists and is reused

| Seam | Used for |
|---|---|
| `QuarantineReader` | privileged filter, read by DN, protection in batches, `QuarantineAccount` |
| `QuarantineRules.ExclusionOf`, `IsServiceAccount` | accounts that are never listed; the service account mark |
| `QuarantineNote.MarkerPrefix`, `NewestDate` | the marker and its date |
| `QuarantineTarget` | which OU can be chosen |
| `PermissionOptionReader` | protection from accidental deletion, also of child objects |
| `DomainControllerReader` | exact `lastLogon` from all DCs |
| `IChangePlanner`, `DeleteOperation` | the delete; it already refuses critical objects, RID 500 and 502, DC accounts, and children without the subtree |
| `PlanWizardViewModel`, `ChangePlanPreviewViewModel` | steps, preview, typed confirmation, execution |
| `SessionInfo.RecycleBinEnabled`, `RecycleBin.ReadLifetimeAsync` | the Recycle Bin and for how long it keeps objects |

## 3. Data read (memory only)

All reads use the window's session, are asynchronous and cancellable, and are paged and streamed. Filters and DNs are
built with `LdapFilter` and `DistinguishedName`. *Stop* keeps nothing.

1. The quarantine OU: `QuarantineTarget.IsAllowedAsync`.
2. The privileged accounts below the OU, as in stage 1.
3. Candidates, one search of the OU with its sub-OUs: users (`inetOrgPerson` included) and computers
   (`ComputerReports.ComputersFilter`) that have the disable bit in `userAccountControl` and match
   `description=*[Sternik AD quarantine *`. Attributes: those of `QuarantineReader.Attributes`, and `objectGUID`.
4. Child objects, one search of the OU with `(objectClass=*)` and the attribute `objectClass` only (the read by DN makes
   one such search below each account). Each entry below a candidate, on any level, is its child object.
5. Protection from deletion of the candidates and of their child objects (`PermissionOptionReader`: the DACL, the name and
   the few other attributes it always asks for). No attribute of BitLocker recovery information is ever requested, so no
   recovery password.

## 4. Which accounts can be deleted

N is *In quarantine for more than (days)*: default 90, from 30 to 3650. An account is old enough when
`today − newest note date > N` (local dates).

**Not listed:** enabled accounts; no well-formed note; a note not old enough (the window says how many there are);
everything `ExclusionOf` names (own account, built-in accounts, critical system objects, domain controllers, the Entra
single sign-on account, trust accounts, managed service accounts).

**Listed without a box, with the reason** (never deleted here; shown so that the operator sees why they stay):

- privileged (`adminCount = 1` or a member of a protected group);
- protected from accidental deletion, or the protection cannot be read;
- a child object is protected, its protection cannot be read, or it is a user, computer, group or managed service
  account;
- a logon on or after the note date (`lastLogonTimestamp`; after *Next* also the exact one);
- a password set on or after the note date;
- created after the note date (the note cannot be its own).

**Listed with a box:** every other account. **Nothing is checked after *Find*.** *Select all eligible* checks the rows
with no remark. Two kinds need a tick by hand:

- a service account (user with an SPN or "password never expires", cluster computer object);
- an account with child objects. Its box is off until **Also delete child objects** is switched on (off when the window
  opens, not saved). The row shows the number and kinds of the child objects (for example BitLocker recovery
  information).

## 5. Next, the plan and Execute

*Next* checks the OU again and reads every checked account again: the object at the same DN with the same `objectGUID`
(so still in the OU), still disabled, the same `description` values, no new reason, the same child objects. It also
reads `lastLogon` from all DCs. If anything differs, the rows are updated, those boxes are cleared and nothing is
planned. A DC that does not answer does not block; the preview says how many answered.

The plan has one `DeleteOperation` per account, with `IncludeSubtree` only for an account with child objects. An
account that got its first child object after the read then gives the planner's `HasChildren` error (or the DC refuses
the delete) instead of a silent tree delete. The delete planner adds:

- an error for an account that the rules above refuse, or that is outside the OU (defence in depth);
- a warning with the number of child objects that are deleted with the account.

The preview:

- the operator types the number of objects (always);
- Enter does not press *Execute* (`ExecuteByEnter = false`);
- there is **no Undo** button offered. A note says that the program cannot undo a delete and that only the AD Recycle
  Bin can bring objects back (with the number of days when it can be read), child objects together with their parent;
- when the Recycle Bin is off, the first note is the warning of chapter 6 instead;
- when the plan deletes BitLocker recovery information, a note gives the count.

On *Execute*, after the typed count:

1. when the Recycle Bin is off: a second question (Yes/No, destructive, so Enter answers No);
2. the checked accounts are read once more, as for *Next*. A change stops the run: nothing is deleted, a message says
   so, *Execute* is off and the operator goes *Back* to the list, which shows the change. A read that fails or is stopped
   deletes nothing; *Execute* can be pressed again.

The executor itself does not compare values for a delete. A change in the moment between step 2 and the delete is not
seen; so a child object added then to an account deleted with its subtree goes with it. The guide says this.

## 6. The warning on delete confirmations

The Recycle Bin state is `SessionInfo.RecycleBinEnabled`, read at connect. It is also false when it could not be read.
The feature cannot be switched off once on, so an old value can only warn too much.

When it is false, a text is put **before** the existing message: the AD Recycle Bin is not enabled (or could not be
read); a deleted object cannot be restored in full; group memberships, most attributes and the password are lost.

| Confirmation | Where |
|---|---|
| Delete from the list or the tree | `ShellViewModel.DeleteAsync` (more objects than the threshold go to the batch editor) |
| Delete in the computer review | `ComputerReviewViewModel.DeleteAsync` |
| Batch editor, also the undo of bulk creation | `BatchEditorViewModel`, when the plan deletes |
| Change plan preview: GPO, WMI filter, PowerShell pending plan, an undo that deletes, this wizard | `ChangePlanPreviewViewModel` |

The change plan preview shows the text as a note whenever the plan shown deletes (an undo plan too), and puts it before
the typed confirmation when there is one. A WMI filter is deleted from the preview without a typed confirmation, so the
note is what warns there.

With the Recycle Bin on, every text stays as it is now. DNS records, links and local items (views, filters, profiles)
are not deleted objects and get no warning.

## 7. Types

**Core, `AdMng.Core.Batch.Quarantine`** (`QuarantineReader` becomes `partial`):

- `QuarantineDeleteCriteria` (the OU and the page size);
- `QuarantineDeleteCandidate` (`QuarantineAccount`, `ObjectGuid`, `NoteDate`, child objects as `QuarantineDeleteChild` of
  DN, `ObjectKind` and protection, and the operator's `TimeZone` for the days of chapter 4; `ToString` gives counts and
  kinds only);
- `QuarantineReader.ReadQuarantinedAsync` (stream, whatever the age) and `ReadQuarantinedByDnAsync` (aligned with the
  DNs, null = gone, outside the OU or not a candidate any more); both refuse an OU that `QuarantineTarget.IsAllowedDn`
  refuses, before any read;
- `QuarantineDeleteBlocks` (flags: `Privileged`, `Protected`, `ProtectionUnreadable`, `ChildProtected`,
  `ChildProtectionUnreadable`, `ChildAccount`, `LogonSinceNote`, `PasswordSetSinceNote`, `CreatedAfterNote`) and
  `QuarantineDeleteRules` (pure): `IsOldEnough`, `BlocksOf`, `HasChanged`, `MinDays`, `DefaultDays`, `MaxDays`. A row has
  a box when `BlocksOf` is `None`; `QuarantineRules.IsServiceAccount` and child objects ask for a tick by hand;
- `IQuarantineDeletePlanner` / `QuarantineDeletePlanner(IChangePlanner)` with `QuarantineDeletePlanRequest(candidates,
  OU, today, days)`: two planner runs (with and without the subtree), merged in the order of the request; an OU that is
  not allowed gives `QuarantineTargetInvalid` for every account;
- `QuarantineIssueCodes.QuarantineNotDeletable` (error) and `QuarantineDeletesChildren` (warning, {0} = count), both in
  `All`.

**Presentation:**

- `Wizards/QuarantineDeleteViewModel : PlanWizardViewModel`, rows `QuarantineDeleteRow`. Commands: *Find*
  (`ReadAgainCommand`), `ChooseQuarantineCommand`, `SelectEligibleCommand`, `ClearCommand`, `PropertiesCommand`, *Next*,
  *Back*, *Cancel*;
- `ChangePlanPreviewRequest.OfferUndo` (default true) and `BeforeExecute` (`Func<Task<bool>>?`, asked after the typed
  confirmation; false = nothing runs; after it the preview checks that it is still open and on its preview step).
  `ChangePlanPreviewViewModel.Invalidate()` (used by `BeforeExecute`) turns *Execute* off for a plan that is out of date;
- `Changes/RecycleBinWarning` (chapter 6; its text is `Quarantine.Delete.RecycleBinOff`). The preview's `Notes` are
  observable: they follow the plan shown (undo plans too) and the language;
- `InactiveAccountsSettings.DeleteAfterDays` (null = 90), in `SettingsCatalog.InternalState`. The OU is the saved
  `QuarantineContainer` of stage 1. No results and no switches are saved;
- `IDialogViewModelFactory.CreateQuarantineDelete`; texts `L.Quarantine` (keys `Quarantine.Delete.*`).

## 8. Views and entry points

`QuarantineDeleteWindow`, a modal window of the connection (`AddWindow`). Details step: on the left the OU, the days,
**Also delete child objects** and *Find*; on the right the list (box, name, type, logon name, noted on, last logon,
exact logon, child objects, why not, location). A warning bar shows while the Recycle Bin is off. Preview step:
`ChangePlanPreviewBody`, *Back*, *Execute* (never the default button), *Cancel* (*Close* while the plan is shown).

| Where | What |
|---|---|
| *Tools* menu, after *Inactive accounts…* | *Delete quarantined accounts…* (`tools.quarantineDelete`) |
| Command palette | the same command |

`IDialogService.ShowQuarantineDeleteAsync()` opens it. No shortcut, no tree menu item.

## 9. Privacy and safety

No directory data goes to disk; the settings keep the OU (portable DN) and the number of days. Logs get message keys and
counts.

These must never happen:

- a delete without the typed count, or by pressing Enter in the preview;
- a delete of an account that is enabled, outside the OU, without an old enough note, used since the note, changed since
  it was listed, or listed without a box in chapter 4;
- child objects deleted without the switch and the tick of their row;
- a BitLocker recovery password read;
- a removed protection from deletion;
- an *Undo* offered for a delete.

## 10. Tests

Core (`FakeDirectorySession`): the filter; each block and exclusion; the age boundary; child objects (BitLocker, a
protected child, an account as a child); plan with and without the subtree; execute; a child added after the plan.

Presentation: nothing checked after *Find*; the child switch; *Next* after each kind of change and a DC that fails;
typed count; `BeforeExecute` with the second question and the late change; no *Undo*; the warning on every confirmation
of chapter 6 with the Recycle Bin on and off; settings; resx pairs and issue texts.

App: smoke test and UI test. They run on Windows only, so they are written but not run here.

Only a real Windows domain can confirm: how `lastLogonTimestamp` and `lastLogon` look after months in quarantine; who
can read the DACL of BitLocker recovery objects (delegated operators may not – the account then has no box); the rights
for a tree delete; the Recycle Bin read with a delegated account; restoring a deleted computer with its child
objects.

## 11. Decisions for the owner

1. Minimum days in quarantine? Default: 90 suggested, never less than 30.
2. Delete accounts that have child objects at all? Default: yes, with the switch and a tick per row.
3. A DC that cannot be asked for `lastLogon`: block the delete? Default: no, the preview warns.
4. Recycle Bin off: block the delete of this wizard? Default: no, strong warning and a second question.

## 12. Implementation parts

**1. Core, with tests.** Chapters 3–5 and 7 (Core): `Batch/Quarantine/`, `QuarantineReader.Delete.cs`, rules, planner,
issue codes. Also the `Issue.<code>` texts of the two new codes in both `Strings` files, so that the localization test
stays green. Tests in `tests/AdMng.Core.Tests/Batch/Quarantine/`.

**2. Presentation view models and services, with tests** (after part 1). `Wizards/QuarantineDelete*`, the two new
properties of the preview request, `RecycleBinWarning` with its call sites (chapter 6), settings, factory method, texts.
Tests in `tests/AdMng.Presentation.Tests/`. No file of `AdMng.App`.

**3. App and documents** (after part 2). Window, `AppHost`, `IDialogService` with `DialogService` and the test doubles,
the `ShellViewModel` command, *Tools* menu and palette, smoke test, UI tests (keep the menu adjacency and count tests
true); chapter 5 of `docs/WIZARDS.md` and `docs/en/WIZARDS.md` (a new section at its end, and the sentences that say
deleting is not built); README rows in both languages; a "## Nowe: …" section in `docs/releases/NEXT.md` before
"## Sternik Watchdog" with a paragraph in "## English summary"; an *As built* chapter here.

Texts of parts 1–3 go into one block at the end of both `Strings` files, between
`<!-- Roadmap phase 3 – quarantine deletion : begin -->` and `… : end -->`.

## 13. As built

All three parts are built. Chapters 3–7 describe the Core and Presentation code as it is (part 2 added
`ChangePlanPreviewViewModel.Invalidate()`, chapter 7). Part 3, the views and entry points:

- `Views/QuarantineDeleteWindow.xaml` (registered with `AddWindow`, opened modally by
  `DialogService.ShowQuarantineDeleteAsync`). Details step: the warning bar (error note style) over both columns while the
  Recycle Bin is off; on the left the quarantine OU with *Choose OU…*, the days, *Also delete child objects* and *Find*
  (F5; the default button until the accounts are listed), the error note pinned below; on the right *Select all eligible*,
  *Clear*, *Properties*, the list of chapter 8 and the empty state. A double-click or Enter opens the properties of a row, a
  click on a column header sorts (dates as dates, child objects by their number). The bar belongs to the Details step only:
  the preview has the same text as its first note. Preview step: `ChangePlanPreviewBody`, *Back*, *Execute* (never the
  default button; it is the *Cancel* of the last read of chapter 5 and of the delete) and *Close*; no *Undo* button. The
  focus starts on *Choose OU…* when no OU is remembered, else on *Find*.
- Entry points: `ShellViewModel.ShowQuarantineDeleteCommand` (`tools.quarantineDelete`), the *Tools* menu right under
  *Inactive accounts…* and the palette; off without a connection, with the reason. No tree menu item.
- Documents: chapter 5.7 of [WIZARDS.md](../WIZARDS.md#57-usuwanie-po-kwarantannie) and of its English version, the
  README rows in both languages and the draft of the release notes.
- The smoke test renders the window without a connection; the Windows UI tests (`QuarantineDeleteWindowTests`) run the
  list, the boxes, the sorting, the plan with its two questions without the Recycle Bin, and the entry points over the fake
  directory. They are written and build, but have not run (no Windows here).
- Not confirmed: what chapter 10 lists for a real Windows domain.

