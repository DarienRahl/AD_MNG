# Phase 3 – inactive accounts and computers: disable, note, move (design, stage 1)

Roadmap: README, *Phase 3*, "Wizards: inactive accounts and computers (disable → describe → move → delete later)".

Stage 1 finds inactive users and computers. It then disables them, writes a dated note into the description and moves
them to a quarantine OU that the operator chose. Everything goes through the change plan. Deleting is stage 2 and is not
part of this stage.

## 1. What exists and is reused

| Seam | Used for |
|---|---|
| `AccountStatus.Evaluate` | last logon, days since logon and creation, UAC flags |
| `ComputerReports.ComputersFilter` | computer accounts without managed service accounts |
| Account review U2 (`AccountReviewQuery`) | the inactivity rule (`lastLogonTimestamp` older than N days, or never and created N days ago or longer) and the privileged query |
| `PrivilegedGroupCatalog` | protected and high groups by SID |
| `PermissionOptionReader` | protected from accidental deletion (DACL only) |
| `DomainControllerReader` | optional exact `lastLogon` from all DCs |
| `PlanWizardViewModel`, `ChangePlanPreviewViewModel`, `ChangePlanRisk` | steps, preview, typed confirmation, execution, undo |
| `IChangePlanner`, `SetAccountEnabledOperation`, `MoveOperation`, `IRollbackPlanner` | disable, move, PowerShell, audit, undo |

The protected-group and privileged filters move from `AccountReviewQuery` (Presentation) to Core, so that both use them.
The account review behaves as before.

## 2. Scope of the stage

Does: users (`inetOrgPerson` included) and computers; the domain or one container; exclusions; the optional exact logon
check; disable, note and move in one change plan; undo.

Defers:

- Stage 2: list objects in the quarantine OU whose note is older than N days, still disabled, and delete them with a typed
  confirmation. Stage 1 writes the marker that stage 2 will read (chapter 5).
- Removing group memberships. Contacts and groups. Scheduled runs (Watchdog).
- "Hand over" from the computer review lists. The account review hands over since
  [p3-daily-small.md](p3-daily-small.md) 4.
- Creating the quarantine OU (use *New*). A list of excluded containers. Exporting the candidate list.

## 3. Data read (memory only)

All reads use the window's session, are asynchronous and cancellable. Filters and DNs are built with `LdapFilter` and
`DistinguishedName`. Searches are paged with the page size of the settings and streamed; *Stop* keeps nothing.

1. `objectSid` of the domain head, for the group SIDs.
2. The protected and high groups by SID and the groups nested in them, then one DN-only search of the scope:
   `adminCount=1`, or a nested member (`LDAP_MATCHING_RULE_IN_CHAIN`), or `primaryGroupID` of such a group (the RIDs of
   the protected groups and of the groups nested in them: the primary group is not listed in `memberOf`).
3. Candidates, one paged search of the scope (domain or container, with or without sub-OUs):
   - type: `(sAMAccountType=805306368)` for users, `ComputerReports.ComputersFilter` for computers;
   - activity: `lastLogonTimestamp <= now − N`, or no `lastLogonTimestamp` and `whenCreated <= now − N`;
   - enabled only, unless *Also already disabled accounts* is checked;
   - attributes: `objectClass`, `name`, `displayName`, `sAMAccountName`, `userPrincipalName`, `objectSid`,
     `userAccountControl`, `adminCount`, `isCriticalSystemObject`, `primaryGroupID`, `servicePrincipalName`, `pwdLastSet`,
     `lastLogonTimestamp`, `whenCreated`, `description`, `operatingSystem`.
4. Protection from deletion: `PermissionOptionReader` over the candidates, in batches of 100. Any entry of the protection
   on the object counts (also a partial one, or one whose parent cannot be read); a DACL that cannot be read is
   "protection unreadable".
5. Optional, on a button: `lastLogon` of the candidates from every DC (`DomainControllerReader.ReadWithListAsync`). A DC
   that fails is named; then the value is a lower bound, as it is when the DCs cannot be listed (only the window's DC is
   then asked). A later check never removes a logon that an earlier one saw.

## 4. Candidates and exclusions

N is the *Inactive for (days)* number: the program's setting by default, at least 30. `lastLogonTimestamp` is replicated
only when it is 9–14 days old, so a smaller number would be wrong. Sign-ins to Microsoft 365 do not update it. The window
says both.

**Never offered** (not listed): the operator's own account (`SessionInfo.BoundUserDn`; when it is not resolved, the bound
identity as `DOMAIN\name` or UPN); critical system objects; the built-in Administrator and Guest, `krbtgt` and
`krbtgt_*` (by RID or name); domain controllers (flags, or `primaryGroupID` 516 / 521 of a computer); the computer
account of Microsoft Entra Seamless single sign-on (`AZUREADSSOACC`, or the `autologon.microsoftazuread-sso.com` service
principal name). Managed service accounts and trust accounts are not read (and refused if they were). Objects already in
the quarantine OU are not listed.

**Listed but unchecked**, each with its reason:

| Reason | How it can be checked |
|---|---|
| Privileged (chapter 3, step 2) | only its own box |
| Protected from accidental deletion, or protection unreadable | only its own box |
| Logged on recently: the newest known logon is within N days (the exact one of step 5, or a newer `lastLogonTimestamp` that the second read of chapter 6 found) | only its own box |
| Already has a quarantine note | only its own box |
| Service account: a user with a service principal name or "password never expires"; a cluster computer object (`MSClusterVirtualServer` SPN) | its own box, or switch off *Exclude service accounts* |
| Created in the last M days (default 180) | its own box, or switch off |
| Password changed in the last N days (the account is probably used) | its own box, or switch off |

The switches are on when the window opens and are not saved. *Select suggested* checks only rows without a reason that
counts. It never checks a privileged or protected row. A box the operator set stays while the reasons of the row stay.

## 5. The note

The note is appended to the description. The existing text is never removed or shortened.

```
<existing text> | <operator text> [Sternik AD quarantine 2026-12-28; from OU=Biuro,OU=Firma]
```

- The operator text is one line of at most 200 characters; the default is a localized "Disabled: inactive account".
- `from …` is the object's container without the domain part. It can be switched off.
- The date is the operator's local date.
- The operator text must not contain the marker itself.
- The marker `[Sternik AD quarantine yyyy-MM-dd` is fixed and not translated, and is followed by `]` or `;`. Stage 2
  reads the newest one.
- A description that already holds today's marker is not changed again.
- Too long for `description` (schema `rangeUpper`, 1024), or more than one value: an error, and the whole object is
  left unchanged.

The preview shows the old and the new text. Execution uses compare-and-swap, so a text changed meanwhile is a conflict,
not an overwrite.

## 6. What is written

The request is `SetAccountEnabledOperation(false)`, `MarkQuarantineOperation` (new) and `MoveOperation`. Per object the
plan has one modify (`userAccountControl`, `description`) and then the move. A failed modify stops the object, so nothing
is moved without its note. Objects that move and objects that stay (protected) are planned in two runs of the change
planner, so that a name collision is checked among the movers only; the plan keeps the order of the request. A name that
already exists in the quarantine OU, or two movers with the same name, is an error of those objects (they are not changed
at all).

- The quarantine OU must be in the domain partition, be an OU or container, and be neither the domain head nor inside
  `OU=Domain Controllers` (`QuarantineTarget`, one rule for the window and the planner). The window checks it when it is
  chosen and again on *Next*; the planner gives every object of the plan an error otherwise.
- An account the wizard never offers has an error too, whatever the caller passed.
- A protected object the operator checked is disabled and noted but **not moved**; a warning says so. The program never
  removes the protection. One whose protection is unreadable is planned with the move (the DC refuses it if it is
  protected).
- A privileged object the operator checked gets a warning in the plan.
- *Execute* asks the operator to type the number of objects when `ChangePlanRisk` says so (any move does).
- *Undo* moves back, restores the description and enables. It is offered while the window is open. Later the operator
  uses the note.

*Next* reads the checked objects again. If one is gone, was moved, has a newer logon or has a new reason, the rows are
updated, those boxes are cleared, and nothing is planned (`ReadByDnAsync` and `QuarantineRules.Compare`; the exact logon
of the row counts for the second read too).

Preview notes: the GPOs of the quarantine OU apply after the move; the logon values were not checked on all DCs (when so);
how many privileged and protected objects are included.

## 7. Core types (`AdMng.Core.Batch.Quarantine`)

- `QuarantineCriteria` (base DN, scope, users, computers, days, include disabled, quarantine OU, page size;
  `Normalized` raises the days to 30).
- `QuarantineAccount` (the values read, `AccountStatus`, privileged, `QuarantineProtection`, exact last logon;
  `WithExactLastLogon` for step 5).
- `QuarantineReader.ReadAsync(reader, criteria, progress, ct)`: stream of accounts; `ReadByDnAsync(reader, dns, criteria,
  ct)` for the second read, aligned with the DNs (null = gone, moved, of another type or never offered). Takes a
  `TimeProvider`.
- `QuarantineReasons` (flags), `QuarantineExclusion`, `QuarantineChange`, `QuarantineRuleOptions` (days, M, the three
  switches) and `QuarantineRules` (pure): `ExclusionOf`, `ReasonsOf`, `IsSuggested` ("checked by default"), `Compare`,
  `IsInactive`, `IsServiceAccount`.
- `QuarantineNote` (pure): `IsValidText`, `Compose`, `NewestDate`, `HasDate`, `OriginOf`.
- `QuarantineTarget`: `IsAllowedDn` (pure) and `IsAllowedAsync` (also reads the object's class).
- `MarkQuarantineOperation(Text, Date, RecordOrigin)` in `Batch/Operations.cs`; `ChangePlanner.Quarantine.cs` computes the
  value from the fresh description.
- `IQuarantinePlanner` / `QuarantinePlanner(IChangePlanner)` with `QuarantinePlanRequest(accounts, target, text, date)`:
  builds the request, drops the move of protected objects, checks the target, adds the warnings.
- `QuarantineIssueCodes` (with `All`): `QuarantineStaysInPlace`, `QuarantinePrivileged`, `QuarantineNoteTooLong`
  (arguments: length, maximum), `QuarantineDescriptionMultiValued`, `QuarantineNoteTextInvalid`,
  `QuarantineAlreadyNoted`, `QuarantineTargetInvalid`, `QuarantineNeverOffered`. Each needs an `Issue.<code>` text.
- `AdMng.Core.PrivilegedAccess.PrivilegedMemberFilters`: the filters moved from `AccountReviewQuery` (which delegates and
  builds the same strings), with `primaryGroupID` and nested groups for the wizard.

`ToString` prints counts and kinds only.

## 8. Presentation (`AdMng.Presentation.Wizards`)

- `InactiveAccountsViewModel : PlanWizardViewModel` (`.cs` and `.Plan.cs`), start record
  `InactiveAccountsStart(ContainerDn?)`, rows `InactiveAccountRow` (`IsIncluded`/`CanInclude`, name, type, logon name,
  last logon, exact logon, created, state, reasons, location; `IsGone` after the second read).
- Nothing is read on open (`InitializeAsync`). *Find* is `ReadAgainCommand`; it refuses no type, a number of days outside
  30–3650 and a container outside the domain. A change of what is searched (container, sub-containers, types, disabled
  ones, days) drops the list; the three switches and M only re-evaluate the rows. Users and computers are both searched
  when the window opens.
- The quarantine OU is chosen in the window; the domain itself, the domain controllers' OU, another partition and an
  object that is not an OU or container (`CN=Builtin`, `CN=LostAndFound`) are refused at once (the previous choice stays).
  Choosing it removes the rows inside it. *Next* checks it again, as it may have been deleted meanwhile.
- Commands: `ReadAgainCommand` (*Find*), `ChooseContainerCommand`, `UseWholeDomainCommand`, `ChooseQuarantineCommand`,
  `SelectSuggestedCommand`, `ClearCommand`, `CheckDomainControllersCommand`, `PropertiesCommand`, *Next*, *Back*, *Cancel*.
- *Check all DCs* is an operation of its own with *Stop*; *Find* and *Next* are off while it runs. The preview says that
  the last logon was not checked on all DCs unless the DCs could be listed and every one answered.
- The second read compares each checked account; a changed one is shown as it is now and unchecked, a gone one has no box,
  and nothing is planned.
- `PlanWizardViewModel` gets `PrepareReadAsync` (before *Read again*) and `IsOccupied` (an operation of the derived
  window); `WizardPlan` gets optional confirmation text and message (`Batch.ConfirmExecute`: the number of objects).
- `InactiveAccountsSettings` in `AppSettings`: `quarantineContainer` (portable DN), `noteText` (null = the default text of
  the UI language), `inactiveDays` (null = the program's setting), `recentlyCreatedDays` (null = 180). Saved on *Find*,
  on *Next* and when the quarantine OU is chosen. Each leaf is in `SettingsCatalog.InternalState` (not exported). No
  results, names or switches are saved.
- `IDialogViewModelFactory.CreateInactiveAccounts`. Texts: `L.Quarantine` (keys `Quarantine.*`), with the labels of the
  window under `Quarantine.View.*`, and `Issue.<code>` for the eight codes; one block in both `Strings` files.

## 9. Views and entry points

`InactiveAccountsWindow`: a modal window of the connection (`AddWindow`), Details step (criteria, list, quarantine OU and
note) and Preview step (`ChangePlanPreviewBody`), one status line, no default *Execute* button.

| Where | What |
|---|---|
| *Tools* menu, after the computer review | *Inactive accounts…* (`tools.inactiveAccounts`) |
| Command palette | the same command |
| Tree context menu of a domain, OU or container | the same command with that container as the scope |

`IDialogService.ShowInactiveAccountsAsync(start)` opens it. No shortcut.

## 10. Privacy and safety

No directory data goes to disk, settings excepted (a DN the operator chose). Names stay in memory and go with the window.
There are no passwords. Logs get message keys and counts.

These must never happen:

- a delete in this stage;
- a change to an unchecked or never-offered object;
- a privileged or protected object checked by default or by *Select suggested*;
- removed or shortened description text, or a disable without its note;
- removed protection from deletion.

Limitations to state in the guide: in a child domain, membership of forest-root groups is not seen (`adminCount` still
counts); `whenCreated` and `lastLogonTimestamp` are all that is known about use.

## 11. Tests

Core (`FakeDirectorySession`): each reason and the never-offered cases; note composing and parsing (Polish letters, empty,
existing marker, too long); filters; plan, execute, read back and undo; protected stays in place; the conflict of a changed
description; the account review tests unchanged.

Presentation: find and stop; defaults, switches and *Select suggested*; exact logon with a failing DC; the re-read on
*Next*; execute and undo; settings with a portable DN; session end; resx pairs and issue texts.

App: UI test and smoke test (Windows CI only).

Only a real Windows domain can confirm: how `lastLogonTimestamp` behaves; the in-chain query and the DACL reads on a large
domain; delegated rights for disable, note and move; the DC's refusal for protected objects; the effect of the move on
GPOs and of disable and re-enable on a computer.

## 12. Decisions for the owner

1. Record the original container in the note? Default: yes.
2. Is a user with "password never expires" a service account (excluded)? Default: yes.
3. A protected object the operator checked: disable and note without moving (default), or refuse it completely?
4. Build stage 2 (delete after N days in quarantine) next? Default: yes, as a separate stage.

## 13. Implementation parts

**1. Core, with tests.** `AdMng.Core/Batch/Quarantine/`, `Batch/Operations.cs`, `Batch/ChangePlanner*.cs`,
`PrivilegedAccess/PrivilegedMemberFilters.cs`, `AccountReviewQuery` delegating to it; tests in
`tests/AdMng.Core.Tests/Batch/`. Chapters 3–7.

**2. Presentation view models and services, with tests** (after part 1). `Wizards/InactiveAccounts*`, `WizardPlan`,
settings, factory method, `L.Quarantine.cs`, one resx block in both files, `LocalizationTests`,
`tests/AdMng.Presentation.Tests/Wizards/`. Chapters 4, 8. No file of `AdMng.App`.

**3. App and documents** (after part 2). Window, `AppHost`, `DialogService` and `IDialogService` with its test doubles,
`ShellViewModel` command, palette and `MainWindow.xaml` / `TreeMenu`, smoke test, UI tests (keep the menu adjacency
tests true); chapter 5 of `docs/WIZARDS.md` and `docs/en/WIZARDS.md` (appended, so existing anchors stay); README rows in
both languages; a "## Nowe: nieaktywne konta i komputery" section in `docs/releases/NEXT.md` before
"## Sternik Watchdog", with an English summary paragraph; an *As built* chapter here.

## 14. As built (part 3: views, entry points, documents)

- `Views/InactiveAccountsWindow.xaml` (registered with `AddWindow`, opened modally by
  `DialogService.ShowInactiveAccountsAsync`). Details step: on the left the search (with *Find*, the default button until
  the accounts are listed), the switches and the quarantine OU with the note, the error note pinned below them; on the right
  the list (*Select suggested*, *Clear*, *Check all domain controllers*, *Properties*) and the empty state. A double-click
  or Enter opens the properties of a row; a click on a column header sorts (ascending, descending, the order of the search
  again; dates sort as dates). The boxes are off while the domain controllers are read or the changes are checked. Preview
  step: `ChangePlanPreviewBody`, *Execute* and *Undo*, never the default button.
- Entry points: `ShellViewModel.ShowInactiveAccountsCommand` (`tools.inactiveAccounts`, parameter: the DN of a container,
  none = the domain), the *Tools* menu under the computer review, the palette, and the context menu of a domain, OU or
  container in the tree (also a pinned one). It is off without a connection and says why.
- The smoke test renders the window of the domain and of an OU without a connection; the Windows UI tests
  (`InactiveAccountsWindowTests`) run the search, the boxes, the sorting, the plan with its execution and undo, and the
  entry points over the fake directory. They are written and build, but have not run (no Windows here).
- Not built (chapter 2): group memberships, contacts and groups, the hand-over from the computer review. Stage 2 came
  later: [p3-inactive-delete.md](p3-inactive-delete.md).
- Added later: the *Inactive*, *Never logged on* and *Disabled* lists of the account review hand accounts over
  (`InactiveAccountsStart.AccountDns`, `QuarantineCriteria.OnlyDistinguishedNames`). The wizard reads them again with
  its own search and rules and says so above its fields, with *Search all accounts*
  ([p3-daily-small.md](p3-daily-small.md) 4).
