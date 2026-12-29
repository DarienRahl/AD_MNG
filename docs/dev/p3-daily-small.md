# Small additions for daily work (design, stage 1)

Roadmap: README, tracks U2 and K, *Phase 3* (inactive accounts wizard), *Phase 4* and *Phase 5*. These are small gaps
that already have their seams in the code. Stage 1 is read-only for the new data. The only writes are the ones the
existing wizard already does, through the change plan.

## 1. What was checked

| Item | What the roadmap and the code say | Stage 1 |
|---|---|---|
| (a) Bad password count and last bad password per DC in account review lists | README U2 and Phase 5 say it is not built. `DomainControllerReader` and the lockout analysis already read `badPwdCount` and `badPasswordTime` on every DC. | Build it (chapter 3). |
| (b) Hand accounts from review lists to the inactive accounts wizard | README U2 says it is not built. [p3-inactive-wizard.md](p3-inactive-wizard.md) defers it. | Build it (chapter 4). |
| (c) Owner column (`managedBy`) in the computer review | The column exists, but only in the *End of support* and *Servers without owner* lists. The other lists do not have it. | Add it to the other lists (chapter 5). |
| (d) Command palette prefixes | README Phase 4 only names them. The sketch is in RESEARCH.md 7.6, not in the roadmap. | Not built (chapter 9). |
| (e) Group Policy commands disabled with the reason | [k-computers-and-gpo.md](k-computers-and-gpo.md) 5.2 describes it and records it as not implemented. It is not small. | Not built (chapter 9). |

## 2. Existing seams (reused, no new ones)

| Seam | Used for |
|---|---|
| `DomainControllerReader.ReadWithListAsync` | `badPwdCount` and `badPasswordTime` from every DC, and whether the DC list was read |
| `AccountReviewViewModel`: the exact last logon read, `AccountsStatus` | the same kind of read: button, Stop, status line, named failures |
| `AccountReviewColumns`, `AccountReviewFormatter` | two new columns |
| `InactiveAccountsStart`, `IDialogService.ShowInactiveAccountsAsync` | opening the wizard from the review |
| `QuarantineReader.ReadAsync`, `QuarantineRules` | the wizard's own search and rules |
| `DistinguishedNameBatch.Size`, `LdapFilter.Equal(distinguishedName, …)` | reading the handed accounts in batches |
| `ComputerReviewColumns.For`, `ResolveOwnersAndCreatorsAsync` | the owner column (owners are already resolved for every row) |

## 3. Bad password attempts on every DC (account review, *Locked* list)

**What the operator sees.** The *Locked now* list gets two columns, *Bad passwords (per DC)* and *Last bad password*. They
are empty until the button *Bad password attempts (all DCs)* is pressed. The button works on the selection, or on the whole
list when nothing is selected, like *Exact last logon*.

**Cells.** *Bad passwords (per DC)* lists the DCs with a count (`dc01…: 5; dc02…: 2`), then the DCs that do not have the
account (*not found*) or were not read (*not read*). When no DC that gave the account counts anything it says *None counted*
(*… on the DCs that answered* when some did not). *Last bad password* is the newest time with its DC, else *Never* (*Never on
the DCs that answered*), or *Unknown* when no DC gave the account. With an unread DC list both cells name the one DC and
*other DCs not asked*. The status line counts the accounts that have a count now.

**Read (memory only).** For the chosen accounts: `badPwdCount`, `badPasswordTime`. Neither is replicated. The current DC is
read through the window's session. Every other DC is read through its own short read-only session
(`DomainControllerReader`, at most 4 at a time). Filters are built by the reader (rule 3). Nothing is written.

**Rules.**

* The count is per DC and is never added up: the PDC emulator also counts failures that other DCs forward to it.
* A missing attribute or `0` means no attempt. Each attribute is taken on its own: a successful logon resets the count of
  a DC to `0` but keeps the time of the last bad password, so a time can stand next to a count of `0`.
* A DC that does not answer is named in the status line and in the cell (*not read*). *None* is then only *none on the DCs
  that answered*.
* An account a DC does not have (not replicated yet) is *not found* there.
* When the DC list cannot be read, only the window's DC is asked. The cell and the status line say so. Nothing claims the
  whole domain.
* A check run again drops the values. A change to a row (for example *Unlock*, which resets the counter) drops them for
  that row. They are never carried over. An account read again while the DCs answer gets none of that read's values; the
  status line then says how many, as an *attention*, and offers the read again (*counted now* does not speak for them).
* CSV export includes the two columns, like every column of the list.

**Core types.** `AdMng.Core/ActiveDirectory/BadPasswords.cs`: `BadPasswordOnServer` (server, state
`BadPasswordReadState` read / not found / not read, count, last attempt) and `BadPasswordReport` (`From` takes per DC the
server, the object it returned or null, and whether it was read; it gives the entries per server, the newest attempt
`LastAttempt`, `HighestCount` and `NotRead`; `Attributes` names the two LDAP attributes). Core does not know
`DomainControllerRead`, so Presentation maps it. `ToString` of an entry shows the state only.

**Presentation.** `AccountReviewColumns.BadPasswords`, `LastBadPassword`; `AccountReviewFacts.BadPasswords`,
`BadPasswordsOnlyServer`; `AccountReviewViewModel.ReadBadPasswordsCommand`, `ShowBadPasswords`. The command shares the
flag and the cancellation of the exact last logon read (one method runs both), so only one DC read runs at a time.
`AccountsStatus.IsWorking` is true for either read, so each button's running state follows its own command's `IsRunning`.

## 4. Hand accounts over to the inactive accounts wizard

**What the operator sees.** The *Inactive*, *Never logged on* and *Disabled* lists get the button *Inactive accounts
wizard…*. It takes the selection, or the whole list when nothing is selected. The wizard opens modal with a note: *N accounts
from the account review*. Nothing is read until *Find*, as today. *Search all accounts* removes the restriction.

**Rules.**

* The wizard reads the accounts again with its own search filter: user accounts, its own inactivity days, enabled only
  unless *Also already disabled accounts* is on. Never offered accounts, objects in the quarantine OU and the
  protection and privilege checks are as today.
* Only handed accounts that the wizard would offer are listed. Their check boxes follow the wizard's rules
  (`QuarantineRules.IsSuggested`). Nothing is checked only because it was handed over.
* The note says how many were not listed (not inactive for the wizard's days, disabled while the option is off, never
  offered, in the quarantine OU, or gone). Each handed account counts once, compared as DNs.
* *Search all accounts* removes only the restriction and drops the list; the check boxes and fields stay as they are.
* From the *Disabled* list the option *Also already disabled accounts* starts on. The scope is the whole domain, type
  *Users* only.
* The second read before the plan, the preview, the typed confirmation, execution and undo do not change.
* The handed DNs live only in the review row list, the start object and the two windows. They are never saved.
  `ToString` shows a count.

**Core.** `QuarantineCriteria.OnlyDistinguishedNames` (null = the whole scope; an empty list lists nothing).
`QuarantineReader.ReadAsync` then runs the candidate search once per `DistinguishedNameBatch.Size` (100) names: the usual
candidate filter AND an OR of `distinguishedName` terms, in the criteria's base and scope. A name is asked once (compared
as DNs), and a text that is not a DN is skipped. The privileged search, the protection reads and the second read before
the plan are unchanged. `ToString` shows only the number.

**Presentation.** `InactiveAccountsStart.AccountDns` and `IncludeDisabled`;
`InactiveAccountsViewModel.IsHandedOver`, `HandedOverText`, `SearchAllCommand` (drops the list);
`AccountReviewViewModel.HandToInactiveWizardCommand`, `ShowHandToInactiveWizard`.

## 5. Owner column in the computer review

`ComputerReviewColumns.For` adds `Owner` (`managedBy`, with *(disabled)* or *(deleted)* as today) to the *Releases*,
*Inactive*, *Never logged on*, *Unexpected container*, *Disabled* and *Without operating system* lists. It is the last of
the list's own columns, before *Container* (and before *Site* and *Address* once sites are resolved), as in the lists that
had it. No new read. CSV export includes it. No Core change.

## 6. Entry points, views and resources

| Where | What |
|---|---|
| `Views/AccountReviewWindow.xaml` | in the existing actions panel: `BadPasswordsButton` (`c:ActionButton`, Stop through `AccountsStatus`), `InactiveWizardButton`; no menu item and no toolbar restructuring |
| `Views/AccountReviewWindow.xaml.cs` | widths of the two new columns |
| `Views/InactiveAccountsWindow.xaml` | the hand-over note and *Search all accounts* above the search fields |
| Computer review window | no XAML change (columns are built from the view model) |

No new window, page or registration. The palette is not changed. Strings are en and pl, in one block marked
*Daily work – small additions* at the end of `Strings.resx` and `Strings.pl.resx`, with keys in `L`
(`AccountReview.*`, `AccountReviewStatus.*`, `Quarantine.*`).

## 7. Privacy and safety

* Nothing from the directory goes to disk except the CSV file the operator asks for. No settings change holds DNs.
* The session log records counts only. Status log copies carry numbers, not host or account names.
* A result from fewer DCs never claims the domain (the list-aware read).
* The hand-over writes nothing. Writes stay in the wizard's change plan (rule 5).
* The DC reads are only on demand. They open sessions to every DC with the window's credential (rule 4: one DC per
  session).
* Privileged and protected accounts are never checked by default in the wizard, whatever list they came from.

## 8. Tests

* **Core.** `BadPasswordReport`: several DCs, missing attribute and `0`, newest attempt, DC failed, account not found.
  `QuarantineReader` with `OnlyDistinguishedNames` on the fake directory with Polish names (also `CN=Kowalski\, Jan`
  and more than 100 names): only the handed accounts, same exclusions, filters escaped, inactivity and disabled rules,
  cancellation, no write.
* **Presentation.** Account review: the columns of the *Locked* list, the read from two DCs, a failed DC, an unread DC
  list, Stop, values gone after unlock and after a new check, CSV. Hand-over: buttons per list, selection or whole list,
  the start object. Wizard: handed accounts only, count of the not listed, *Search all*, disabled list. Computer review:
  the owner column in each list.
* **UI (Windows CI only).** Both windows without binding errors, the buttons' visibility per list, the wizard note. The
  smoke test already opens both windows; it also opens the wizard with handed accounts.

Only a real Windows domain can confirm: the values of `badPwdCount` and `badPasswordTime` on a DC and a read-only DC, and
whether a delegated account can read them (without the right they look like no attempt); how the counts look on the PDC
emulator; speed of the 100-name filter on a large domain.

## 9. Deferred

* **Command palette prefixes.** RESEARCH.md 7.6 sketches `>` commands, `@` objects (ANR) and `/` go to OU. The
  roadmap only names the feature, so it is not built.
* **Permission-aware Group Policy commands.** [k-computers-and-gpo.md](k-computers-and-gpo.md) 5.2 needs a read of
  `CN=Policies` and of each linked container, and write rights on every GPO, then reasons on many commands: the shell, the
  tree, three documents and the GPO document's actions. This is a stage of its own.
* Bad password columns on other review lists; hand-over from the computer review and from the *Privileges* tab; the
  account review's inactivity days carried into the wizard.

## 10. Decisions for the owner

Each has a safe default that stage 1 builds.

1. **Lists with the bad password read.** Default: *Locked now* only. The other way: also *Privileged with a problem* or all
   lists.
2. **Check boxes after a hand-over.** Default: the wizard's rules decide. The other way: check every handed account that
   can be checked.
3. **Inactivity days after a hand-over.** Default: the wizard's own remembered number. The other way: the review's number.
4. **Command palette prefixes.** Default: not built. The other way: build the sketch of RESEARCH.md 7.6 next.

## 11. Work split

1. **Core with tests.** `BadPasswordOnServer`, `BadPasswordReport`, `QuarantineCriteria.OnlyDistinguishedNames` and the
   batched search in `QuarantineReader`.
2. **Presentation with tests.** The account review read, columns and hand-over, the wizard's hand-over mode, the owner
   column, resources (en, pl) and `L` keys.
3. **App and documents.** XAML and code-behind, the smoke test line of chapter 8, UI tests, the user guide
   (`docs/DZIENNIKI-ZDARZEN.md` / `docs/en/EVENT-LOGS.md` chapter 4 for the bad passwords,
   `docs/WIZARDS.md` / `docs/en/WIZARDS.md` chapter 5 for the hand-over, `docs/KOMPUTERY.md` / `docs/en/COMPUTERS.md`
   chapter 1 for the owner column), the README rows and roadmap lines in both languages, bullets under *Inne zmiany* and
   the *English summary* of `docs/releases/NEXT.md`, and the *As built* chapter here.

## 12. As built (part 3: views, entry points, documents)

- `Views/AccountReviewWindow.xaml`: `BadPasswordsButton` (a `c:ActionButton` over `ReadBadPasswordsCommand`, its Stop and
  "Stopping" from `AccountsStatus`) after the lockout source button, `InactiveWizardButton` after the exact last logon.
  Each shows only on its lists. No menu item. The two DC read buttons bind their running state to their own command's
  `IsRunning`: `AccountsStatus.IsWorking` is true for either read, and the exact last logon button used it before.
- `Views/AccountReviewWindow.xaml.cs`: the two new columns are 280 and 220 wide.
- `Views/InactiveAccountsWindow.xaml`: `HandOverPanel` (an information note with `HandedOverText`, and `SearchAllButton`)
  above the search fields, shown while `IsHandedOver`. It is outside the fields that lock while the accounts are read; the
  button's command is off then.
- The computer review has no XAML change: its columns come from the view model.
- The smoke test also renders the wizard with one handed account. `DailyWorkUiTests` (Windows only; written and built, not
  run here) covers the visibility of the two buttons per list, a bad password read of two domain controllers into the cells
  (held on the second one: only the button that started it runs), and the hand-over from the inactive list into the wizard
  with its note, its search and *Search all accounts*.
- Documents: chapter 4 of `docs/DZIENNIKI-ZDARZEN.md` / `docs/en/EVENT-LOGS.md`, chapter 5 of `docs/WIZARDS.md` /
  `docs/en/WIZARDS.md`, chapter 1 of `docs/KOMPUTERY.md` / `docs/en/COMPUTERS.md`, both READMEs, and the draft of the release
  notes.

