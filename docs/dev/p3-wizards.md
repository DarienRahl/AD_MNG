# Phase 3 – guided operations: surname change, UPN suffix change, copying memberships (design, stage 1)

Roadmap: README, *Phase 3*, the bullet *Wizards*. This stage takes three of them: surname change, UPN suffix migration and
copying memberships A → B. Each one ends in a preview of the change plan. Nothing is written before that. The inactive
accounts wizard is not part of this item.

## 1. What exists and is reused

| Seam | Used for |
|---|---|
| `IChangePlanner`, `BatchRequest`, `ChangePlanPreviewViewModel`, `IRollbackPlanner` | every write, preview, PowerShell, audit, undo |
| `RenameOperation` (`cn`), `SetValuesOperation` | the new name and names |
| `MailAddressList`, `MailAddressRules`, the address checks, `PlanningOptions.ForestReader` | the primary SMTP address, forest-wide SMTP uniqueness |
| F3 naming profiles (`BulkCreateProfileStore`), `CreationPatternSet`, `CreationValues.Finish`, `CreationNames.SanitizeIdentifier` | naming rules and transliteration |
| `UserCopyReader` group reading, `UserCopyPolicy.IsGroupSelectedByDefault`, `AddToGroupsOperation` | memberships |
| `ExtractionSource` and the object stream of `ExtractionReader`, `ForestScope` | accounts for the suffix change, the forest's domains |

The F3 planner is not used for the surname change. It plans new accounts, so it would report the person's own current
values as taken.

## 2. Scope of the stage

The stage does Core and view models for the three operations. Nothing visible: no App view, menu, palette command, tree
node, window registration, settings card, user document or `NEXT.md` paragraph.

Later parts added the three windows with their entry points (chapter 14).

Deferred, besides the views:

- Surname change of contacts and of several people at once. `mailNickname`, SIP and X.500 addresses, `targetAddress`.
  Renaming home and profile folders.
- A change of `mail` or addresses together with the UPN suffix (the mail addresses window does that).
- Clashes with implicit UPNs (`sAMAccountName@domain`) and with objects in the Recycle Bin.
- UPN suffixes set on single OUs.
- Memberships in other domains, removing memberships, changing the primary group.

## 3. Surname change (one user or `inetOrgPerson`)

Input: the new surname, optionally a new given name. The window proposes values. Every value can be edited and switched
off.

| Field | Written | Proposed from |
|---|---|---|
| Surname, given name | `sn`, `givenName` | the input |
| Display name | `displayName` | the current value |
| Full name | `cn` (rename, last step) | the current name |
| Logon name (UPN) | `userPrincipalName` | the current prefix; the suffix stays |
| E-mail, primary address | `mail`, `SMTP:` in `proxyAddresses` | the current primary address, else `mail`; the domain stays |
| Pre-Windows 2000 name | `sAMAccountName` | the current value. Off unless the operator asks. A warning explains why |

The old primary address stays as `smtp:`. A box (on) controls that. Without a current address nothing is proposed. When
`mail` and the primary address differ, the window says that both become the new address.

Two proposal modes:

- **Keep the account's format** (default). The old name is replaced inside the current value. `Kowalska Anna` becomes
  `Nowak Anna`, `a.kowalska` becomes `a.nowak`. Identifiers use the transliterated form (`Wiśniewska` → `wisniewska`).
  The search ignores case and the marks of Polish and other letters. A whole word wins, else the last match at a word end,
  else the last match (a name of one letter counts as a whole word only, of two not inside a word). The replacement takes
  the case of the match, and no marks when the value stores the name without them. A double surname is found in a login
  joined with `-`, `.`, `_` or nothing. A given name is replaced only as a whole word, never an initial. A value without the
  old name stays and is marked *does not contain the old name*. A name the value holds already (a second surname that
  contains the first, a value updated by hand, *Nowak (Kowalska)*) is not replaced, so that it is never written twice; a
  value where nothing else changes stays and is marked *already holds the new name*. An occurrence inside the old name does
  not count (*Nowak-Kowalski* to *Nowak* is replaced). A proposed `sAMAccountName` is cut to 20 characters.
- **Naming rules.** The F3 profile of the account's container (else the last used one, else *Standardowy*), rendered by
  `CreationPatternSet`. Rules with a counter or a sheet column are not used. A field without a usable rule falls back to
  the first mode. So a numbered account (`kd201`) keeps its number. The rule of the UPN is its prefix; the current suffix
  and mail domain stay.

A logon name the operator types needs a suffix (`name@suffix`); *Next* says so. An account whose logon name has no suffix
keeps that form.

The plan warns when `sAMAccountName` changes, and - when the UPN changes - about a required smart card and service
principal names. It notes a home folder, profile or script path that still holds the old logon name or surname.

## 4. UPN suffix change (many accounts)

Source: a selection, an OU (with or without sub-OUs) or a group. Users and `inetOrgPerson` only. The operator picks the
new suffix from `uPNSuffixes` and the DNS names of all domains of the forest. A filter *from suffix* (default: any) narrows
the accounts.

Only the part after the last `@` changes (a UPN without a suffix counts as none). Each row shows the current UPN, the new one and one of these states:

| State | Default |
|---|---|
| will change | checked |
| no UPN; other suffix than the filter; already the new suffix | skipped |
| UPN is a service principal (`/` in the prefix); `krbtgt` | skipped |
| built-in Administrator or `adminCount = 1` | unchecked, warning |
| same new UPN twice in the list (an account that has it already counts) | conflict, shown at once |

Disabled accounts are included and marked. A warning goes to accounts with `SMARTCARD_REQUIRED` or a service principal
name. The view notes that sign-in to Microsoft 365, certificates that carry the UPN and keytabs can depend on the old one.
Conflicts with the directory show in the plan preview.

## 5. Copying memberships (A → one or several accounts)

Source and targets: users, `inetOrgPerson` and computers. The source is never a target.

- The groups are the source's `memberOf`. The primary group and Domain Users are shown as not copied.
- Privileged groups (`PrivilegedGroupCatalog` or `adminCount = 1`) start unchecked, as in *Copy user*. Checking one adds a
  warning to the plan (`PrivilegedGroupIncluded`).
- Each group says how many targets already have it.
- Add only. The request is one `AddToGroupsOperation`. An existing membership is a no-op. Undo removes only what was added.
- Groups of other domains cannot be read here. A warning counts them (`GroupNotRead`).

## 6. Data read (memory only)

All reads go to the window's session, asynchronous and cancellable. Every filter uses `LdapFilter`. Searches are paged.

| Operation | Reads |
|---|---|
| Surname | one base read: `objectClass`, `cn`, `givenName`, `sn`, `initials`, `displayName`, `sAMAccountName`, `sAMAccountType`, `userPrincipalName`, `mail`, `proxyAddresses` (ranged), `userAccountControl`, `adminCount`, `servicePrincipalName`, `homeDirectory`, `profilePath`, `scriptPath`, plus the attributes the naming rules name |
| Suffix | the source stream of `ExtractionReader`: `name`, `displayName`, `sAMAccountName`, `userPrincipalName`, `userAccountControl`, `adminCount`, `objectSid`, `servicePrincipalName`; streamed to the window in steps with progress and *Stop*; a stopped read leaves no list |
| Memberships | source: one base read, `memberOf` (ranged), the groups in batches of 100 (`name`, `sAMAccountName`, `objectSid`, `groupType`, `adminCount`), the primary group and Domain Users by `objectSid`; targets: the same batches of 100 for `objectClass`, `name`, `sAMAccountName`, `sAMAccountType`, `userAccountControl`, `objectSid`, `memberOf` (ranged), `primaryGroupID` |
| Forest | `ForestScope.ReadAsync`; `uPNSuffixes` of `CN=Partitions`; the global catalog of the same DC (rule 4) only with several domains and a ready GC |

## 7. Writing and checks (rule 5)

| Operation | Request | Uniqueness |
|---|---|---|
| Surname | `SetValuesOperation` (`sn`, `givenName`, `displayName`, `sAMAccountName`, `userPrincipalName`), `SetPrimaryMailAddressOperation`, `RenameOperation` (escaped with `TemplateLiteral`) | UPN and SMTP forest-wide, `cn` in the container, `sAMAccountName` in the domain |
| Suffix | `ChangeUpnSuffixOperation` over the checked DNs | UPN forest-wide and inside the plan |
| Memberships | `AddToGroupsOperation` over the target DNs | none |

Two operations are new:

- `SetPrimaryMailAddressOperation(Address, KeepOldAsAlias)`: like `SetPrimaryMailOperation`, but with the exact address.
  A template would sanitize what the operator typed. It runs the address checks.
- `ChangeUpnSuffixOperation(NewSuffix, FromSuffixes)`: the planner reads the current UPN itself, so the change is computed
  from fresh values.

`PlanningOptions.CheckUpnForest` (off by default) makes the planner search new UPNs through `ForestReader` too. With
several domains and no global catalog it says *checked in this domain only*. Other windows behave as before. `cn` and
`sAMAccountName` use the existing checks.

For the surname change the window reads the account again on *Next*. If a current value changed since the window read it,
the proposals are renewed and the operator checks them again. Nothing is planned from stale values.

## 8. Core types

`AdMng.Core.Batch.Renaming`:

- `NameChangeAccount`, `NameChangeReader.ReadAsync(reader, dn, extraAttributes, ct)`; `HasSameValues` for the stale check.
- `NameChangeInput(Surname, GivenName?, Mode, Rules)`, `NameChangeMode` (`KeepFormat`, `NamingRules`). `Rules` is a
  `NameChangeRules`, compiled from a profile's `BulkCreateRules` (`Compile(rules, kind, schema, now)`); its
  `ReferencedAttributes` are the extra attributes of the reader.
- `NameChangeProposer.Propose(account, input)` (pure) → `NameChangeProposal` of `NameChangeValue(Field, Current, Proposed,
  Origin)`; `NameChangeField`; `NameChangeOrigin` (`Replaced`, `Rule`, `Unchanged`, `AlreadyNew`, `None`).
- `NameChangeChoice` (the values to write, null = leave; `KeepOldAddress`).
- `INameChangePlanner` / `NameChangePlanner(IChangePlanner)`: builds the request, plans, adds the wizard's warnings.

`AdMng.Core.Batch.UpnSuffixes`:

- `UpnAccount`, `UpnAccountReader.ReadAsync(reader, ExtractionSource, ct)` (stream).
- `UpnSuffixRules` (pure): the new UPN, `UpnAccountState`, the default check box, duplicates in the list.
- `UpnSuffixList.ReadAsync(reader, ct)`.

`AdMng.Core.Batch.Copying`:

- The group reading of `UserCopyReader` moves to a shared `GroupMembershipReader`. *Copy user* behaves as before.
- `MembershipSource`, `MembershipTarget`, `IMembershipCopyReader` / `MembershipCopyReader`.
- `IMembershipCopyPlanner` / `MembershipCopyPlanner(IChangePlanner)`: the add-only request and the privileged warnings. It
  takes the `MembershipTarget`s as read and leaves out those that cannot receive and the source itself.

`AdMng.Core.Batch`: the two operations, `CheckUpnForest`, and `WizardIssueCodes` (with `All`, not added to `IssueCodes`,
so part 1 needs no resx entries): `UpnNone`, `UpnOtherSuffix`, `UpnServiceAccount`, `UpnSmartCard`,
`UpnServicePrincipalNames`, `UpnCheckedInDomainOnly`, `NameChangeSamAccountName`, `NameChangePathKeepsOldName`. The
membership findings reuse `PrivilegedGroupIncluded` and `GroupNotRead` of *Copy user* (their texts speak of the new
account and the account to copy; both are now worded for both uses). Every `ToString` prints counts, kinds and flags only.

## 9. Presentation – `AdMng.Presentation.Wizards`

All three are `WindowViewModelBase, IHasPageStatus` with the steps *Details* and *Preview*, one status line, *Next* /
*Back* and the existing preview, as in the mail addresses and *Copy user* windows. The abstract `PlanWizardViewModel` holds
that part: reading with *Stop* and *Read again* (a stopped or failed read leaves no data), *Next* that builds a plan and
shows it, *Back* (not while the plan runs, nor while something it wrote is not undone - a renamed object is followed by its
new DN), closing and the session's end. *Execute* is never pressed by Enter, and a preview of a plan with errors says how
many objects stay unchanged. `ForestCatalog` holds the forest and the global catalog session of the same DC and closes it
with the window or session; *Next* waits for it at most 20 seconds, then checks in this domain only. It is used by the
surname change and the suffix change (copying memberships checks no uniqueness).

- `SurnameChangeViewModel(userDn)`: the new surname and given name (empty: keep), the mode, one `NameFieldViewModel` per
  field (current, value, apply box, note), *keep the old address*. A typed value is not overwritten when the surname
  changes again; an emptied one is filled at the next renewal. A box cannot be checked when its value changes nothing; the
  logon name before Windows 2000 starts unchecked. Without a new name no proposal is applied - also not the naming rules',
  which would only rewrite the values as they are. The account is read again on *Next*: if a value changed, the proposals
  are renewed and nothing is planned; if it is gone, the window says it cannot be changed. A typed logon name without a
  suffix stays on this step with an error.
- `UpnSuffixViewModel(UpnSuffixStart)`: `UpnAccountRow` list with state and box, the suffix (picked from the forest's
  suffixes with counts, or typed and checked), the from-suffix filter with counts, totals. The rows are evaluated when the
  list is complete; a box the operator set stays while the state of its account stays. The start record holds an
  `ExtractionSource` (selection, container, group).
- `CopyMembershipsViewModel(sourceDn, targetDns)`: the source, the targets (add with the object picker, remove; the source
  is never one), `MembershipGroupRow`s with check boxes and the number of targets already in the group, the groups not
  copied. The chosen targets are kept across a failed read.

`IDialogViewModelFactory` gets `CreateSurnameChange`, `CreateUpnSuffixChange`, `CreateCopyMemberships`.

Strings: `L.Wizards.cs`, `Issue.<code>` texts, one block *P3 wizards* in both resx files (the two *Copy user* texts of
chapter 8 are reworded for both uses). The profile-to-rules mapping of *Copy user* is now `BulkCreateProfileStore.NamingRules`.
The App side is chapter 14.

## 10. Secrets and privacy

There are no secrets and no passwords. Names, addresses, DNs and suffixes stay in memory and go with the window. Nothing is
saved in settings, not even the chosen suffix or the profile used. Logs get message keys and counts. The only file is an
export the operator asks for in the preview.

## 11. Tests

Core (`FakeDirectorySession`, `FakeGlobalCatalogReader`): name replacement (Polish letters, case, hyphens, initials, no
match); both proposal modes; counter rules never used; plan, execute, read back and undo (old address as `smtp:`,
`sAMAccountName` only when chosen); each collision, also in another domain; every suffix state, duplicates, undo; groups
(privileged, primary, ranged, other domain), add only, existing membership; value-free `ToString`; the *Copy user* tests
unchanged.

Presentation: proposals and typed values, stale values on *Next*, *Stop* and a failed read, the three plans into preview,
execute, undo and *Back*, global catalog opened only when needed and closed, session end, resx pairs and issue texts.

Only a real Windows domain can confirm: the rename plus attribute change with delegated rights; the DC's own refusal of a
duplicate UPN or SPN; the global catalog search across domains; what Exchange, Microsoft Entra Connect and smart card logon
do with the new values.

## 12. Decisions for the owner

1. Which proposal mode is the default: keep the account's format (proposed) or the naming rules?
2. An account without a UPN in the suffix change: skip (proposed) or set `sAMAccountName@new suffix`?

## 13. Implementation parts

**1. Core, with tests.** `AdMng.Core/Batch/Renaming/`, `Batch/UpnSuffixes/`, `Batch/Copying/` (shared group reader,
membership copy), `Batch/Operations.cs`, `Batch/Execution.cs`, `Batch/ChangePlanner*.cs`, `Batch/Planning/PlanValidation.cs`,
`Batch/WizardIssueCodes.cs`; tests in `tests/AdMng.Core.Tests/Batch/`. Chapters 3–8 and 11.

**2. Presentation, with tests** (after part 1). `AdMng.Presentation/Wizards/`, `Localization/L.Wizards.cs`, the resx blocks,
the factory methods, registrations of the stateless services, the profile-to-rules mapping of *Copy user* moved to
`BulkCreateProfileStore`, `tests/AdMng.Presentation.Tests/Wizards/`, `ConnectionLifetimes.cs`, `LocalizationTests.cs`, a row
in `docs/dev/README.md`. Chapters 9–11. No file of `AdMng.App`.

## 14. As built – the windows (App)

**Windows.** `SurnameChangeWindow`, `UpnSuffixWindow` and `CopyMembershipsWindow` (`AdMng.App/Views`) are modal windows of
the connection, registered with `AddWindow`, opened by `IDialogService.ShowSurnameChangeAsync` /
`ShowUpnSuffixChangeAsync` / `ShowCopyMembershipsAsync`. Each has the two steps of chapter 9 in one window, one status
line, the preview in `ChangePlanPreviewBody` and no default *Execute* button. F5 reads again. All three are in the smoke
test and have UI tests (Windows CI only); the view models and commands are tested on Linux.

**Entry points** (none has a shortcut; a selected row still loading counts for the one-account commands):

| Command | Menus | Enabled |
|---|---|---|
| `object.changeSurname` | list context menu, *Action*, palette | one user or inetOrgPerson |
| `object.copyMemberships` | list context menu, *Action*, palette | one user, inetOrgPerson or computer |
| `object.changeUpnSuffix` | list context menu, *Action*, palette, tree container menu | a selection with a user; one container; nothing selected in a shown container |
| `object.changeMemberUpnSuffix` | list context menu, *Action*, palette | one group |

**The UPN suffix change.** The source follows `UpnSuffixStart`: the tree's container and a single container row are
`ForContainer` (with sub-OUs), a selection with users is `ForSelection` (all selected rows, so that others show as *not
included*), a selected group's members are `ForGroup` (nested), with nothing selected the shown container. Rows still
loading are left out with a warning. A **saved view and a search result are not a source**: `UpnSuffixStart` has no LDAP
filter, and a view's base without its filter would change accounts that the view does not show. Their rows can be selected.
A future entry point needs an extra filter in `UpnSuffixStart` and in `UpnAccountReader`.

The view model gained `SourceText` (where the accounts come from), `EmptyText` (a source without accounts) and a guard: a
combo box whose items are replaced (a read, another language) loses its selection, and an editable one then reports an empty
text to its binding. While the choices are replaced, that is ignored and the chosen suffix and filter are put back, so that
neither the boxes the operator set nor the suffix are lost.

**Not verified.** The windows were never seen on screen; only the Windows CI runs their tests. Nothing was tried on a
Windows Server domain.
