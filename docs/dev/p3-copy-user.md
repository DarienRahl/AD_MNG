# Phase 3 – copy a user (design, stage 1)

Roadmap: README, *Faza 3* (Phase 3), the bullet „Kopiuj użytkownika” (atrybuty kopiowalne wg schematu + członkostwa).
This note designs the first stage. It behaves like ADUC's *Copy…* where that is sensible. The App view came after it
(chapter 12).

## 1. What ADUC does

Checked against Microsoft's pages on 2026-12-25.

- ADUC copies what the schema marks. The mark is *Attribute is copied when duplicating user* (`searchFlags` bit
  `0x10`, [Search-Flags](https://learn.microsoft.com/en-us/windows/win32/adschema/a-searchflags)). A schema
  administrator can change it
  ([Copy a user account](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-r2-and-2008/cc771231(v=ws.10))).
- Marked by default, from the [schema reference](https://learn.microsoft.com/en-us/windows/win32/adschema/attributes):
  `accountExpires`, `logonHours`, `userWorkstations`, `userAccountControl`, `primaryGroupID`, `memberOf`,
  `homeDirectory`, `homeDrive`, `profilePath`, `scriptPath`, `company`, `department`, `manager`, `c`, `co`,
  `countryCode`, `l`, `st`, `postalCode`, `postOfficeBox`, `msRADIUSFramedIPAddress` and more.
- Not marked: `title`, `physicalDeliveryOfficeName`, `streetAddress`, `telephoneNumber`, `mobile`, `description`,
  `info`, `wWWHomePage`, `mail`, `employeeID`.
- Not attributes: the password check boxes of the wizard, the same container, the UPN suffix. The page above says: when
  the source is disabled, *Account is disabled* is how the operator enables the copy – the box starts like the source.
  *User cannot change password* is two deny entries in the permissions, not a flag.
- ADUC puts the new logon name into profile paths. The pages above do not describe the exact rule. A Windows domain must
  confirm it.

So the copy set comes from the live schema, not from a fixed list.

## 2. Scope of the stage

The stage does:

- Template: a user or `inetOrgPerson`. Computers, contacts, managed service accounts and trust accounts are refused.
- One new person per run in the view model. The Core takes a list, because it falls out of the F3 rows.
- Names from the F3 naming rules: the default F3 user profile of the target container, else the last used one, else
  *Standardowy*. Only its naming part is used (rules, UPN suffix, mail domain, counters, collisions, sanitizing). Its
  groups and password options are not used. A typed name is never changed; a taken one is an error.
- Target container: the template's parent, changeable.
- Copy of the schema-marked attributes, account options, expiry, logon hours, workstations, profile paths, manager and
  group memberships with the primary group.
- A typed or generated password; *User must change password at next logon* (on by default).
- One change plan: preview, validation, PowerShell, execution, audit, undo.

The stage defers (App views, menu items, palette, context menu, user documents and the `NEXT.md` paragraph came
later, together - chapter 12):

- Several people in one go in the UI (it needs a grid, a password per row, a canary and retry – that is F3's wizard).
- Retry of failed steps. The operator can undo and start again.
- The forest-wide check through the global catalog. The planner says *checked in the domain only*; the DC still refuses
  a duplicate UPN.
- Creating home folders, their permissions and logon script files.
- Memberships in other domains, dynamic auxiliary classes and their attributes.

## 3. What is copied

An attribute is copied when all of this holds (`UserCopyPolicy`): the schema marks it; it is not excluded below; the
class of the new object allows it; it is not system-only, constructed or a back link; it is not secret or confidential;
it is not binary (`logonHours` is the one exception).

Never copied, even when the schema marks it:

| Group | Attributes | Reason |
|---|---|---|
| Identity | `objectSid`, `sIDHistory`, `objectGUID`, `objectClass`, `objectCategory`, `cn`, `name`, `distinguishedName`, `sAMAccountName`, `sAMAccountType`, `userPrincipalName`, `givenName`, `sn`, `initials`, `middleName`, `displayName` | the new person's own; typed or computed |
| Mail | `mail`, `proxyAddresses`, `mailNickname`, `targetAddress`, `legacyExchangeDN`, `msExch*`, `msRTCSIP-*`, `showInAddressBook` | unique addresses; raw writes make half a mailbox |
| One person only | `employeeID`, `employeeNumber`, `uid`, `uidNumber`, `thumbnailPhoto`, `jpegPhoto`, `msRADIUSFramed*`, `msRASSavedFramed*` | unique per person; a static IP would clash |
| Credentials | every `SecretAttributes` value, `userCertificate`, `userSMIMECertificate`, `userPKCS12`, `altSecurityIdentities`, `msDS-KeyCredentialLink`, `msPKI*` | would copy access |
| Delegation | `servicePrincipalName`, `msDS-AllowedToDelegateTo`, `msDS-AllowedToActOnBehalfOfOtherIdentity` | would copy rights |
| Kept by the DC | `adminCount`, `isCriticalSystemObject`, `instanceType`, `systemFlags`, `nTSecurityDescriptor`, `lockoutTime`, `pwdLastSet`, `lastLogon`, `lastLogoff`, `lastLogonTimestamp`, `logonCount`, `badPwdCount`, `badPasswordTime` | not the operator's |
| Handled below | `userAccountControl`, `accountExpires`, `memberOf`, `member`, `primaryGroupID` | own rules, whether marked or not |

Every copied attribute is shown with its value and a check box (on). A value that points at the template itself
(`assistant`, `manager`) is dropped. A marked attribute that is excluded and that the template holds is listed as *not
copied* with its reason; secret and binary ones are never read, so they are not listed. `manager` is a copied attribute like
the others (marked by default); it is written through the F3 manager column.

Account options:

| Template has | New account |
|---|---|
| disabled | *Account is disabled* starts like the template (ADUC) |
| `DONT_EXPIRE_PASSWORD` | *Password never expires* starts on; *must change* is then off |
| deny *Change Password* for SELF or Everyone | *User cannot change password* starts on; written with the existing `ModifySecurity` step (two deny entries); *must change* is then off. Permissions not readable: off, with a note |
| `SMARTCARD_REQUIRED` | option starts on; a note says the DC replaces the password |
| `NOT_DELEGATED` | copied (it restricts) |
| `PASSWD_NOTREQD`, `ENCRYPTED_TEXT_PWD_ALLOWED`, `DONT_REQ_PREAUTH`, `USE_DES_KEY_ONLY`, `TRUSTED_FOR_DELEGATION`, `TRUSTED_TO_AUTH_FOR_DELEGATION`, `MNS_LOGON_ACCOUNT`, `SCRIPT`, `HOMEDIR_REQUIRED` | not copied (weaker or legacy); listed |

- **Expiry:** a future date is copied. A past date is not; a note says so. The operator can change it.
- **Logon hours and workstations:** `logonHours` as it is (hex in the plan), `userWorkstations`.
- **Paths** (`homeDirectory`, `homeDrive`, `profilePath`, `scriptPath`): `%username%` (any case) and a whole path
  segment equal to the template's logon name (also `name$` and `name.ext`) become the new logon name. The template's
  name anywhere else stays, with a warning. No folder or file is created.
- **UPN suffix:** the template's, when it is a suffix of the forest; else the profile's, when it is one; else the domain
  name. A profile's suffix that the forest does not have is dropped with a warning, as in the bulk creation wizard. A
  suffix outside the forest (typed, or written by a rule) is warned about by the F3 planner; the list the window shows
  never counts as the forest's.
- **Manager:** when marked and checked, through the F3 `Manager` column, so it is checked and a missing one is a warning.
- **Groups:** every direct `memberOf`, each with a check box. A privileged group (`PrivilegedGroupCatalog`, or
  `adminCount = 1`) starts unchecked, with a warning (question 1). A template with `adminCount = 1` gets a warning.
- **Primary group:** always shown. When it is not Domain Users: add the user to it, then set `primaryGroupID`, then
  remove the user from Domain Users if the template is not a member (setting the primary group makes AD list the user in
  Domain Users). Unchecked: Domain Users stays primary. When the group is not found, the primary group is not set (warning);
  when the window's account may not write Domain Users' members, the run warns before anything is written.

## 4. Data read (memory only)

All reads go to the window's session, off the UI thread, with a `CancellationToken`.

1. **Template:** one base read of `objectClass`, `cn`, `name`, `sAMAccountName`, `userPrincipalName`, `sAMAccountType`,
   `objectSid`, `userAccountControl`, `accountExpires`, `logonHours`, `adminCount`, `manager`, `primaryGroupID`,
   `nTSecurityDescriptor` (DACL) and the schema-marked candidates. Secret attributes are not asked for. `memberOf` is
   read with `GetAllValuesAsync` (ranged, so more than 1500 groups work). Without a loaded schema the copy stops with an
   error.
2. **Groups:** `DistinguishedNameBatch.Search` (100 per search, paged): `name`, `sAMAccountName`, `objectSid`,
   `groupType`, `adminCount`.
3. **Primary group and Domain Users:** one search each with `LdapFilter.EqualBinary("objectSid", …)` in the domain
   partition (one search when the primary group is Domain Users). The SID is the domain part of the template's SID plus the
   RID. A ranged answer for a multi-valued copied attribute is read again with `GetAllValuesAsync`.
4. **F3 computation:** container, permissions, uniqueness, password policy, groups and manager, as today.

The template is kept by the view model, in memory only, and dropped when the window closes. After the session ends the
window still shows what it read; nothing can be read or written any more.

## 5. Writing (rule 5)

The copy reuses `IBulkCreatePlanner`; F3 behaviour does not change.

1. `UserCopyPlanner` builds a `BulkCreateInput`: one table row per person (`givenName`, `initials`, `sn`), typed names
   only when typed (as edited cells, so they win over every rule and are never changed), the manager column, the checked
   copied attributes a naming rule refers to and that have no rule of their own (`{department}`), the profile's rules, and
   the options (password mode, enabled, must change, expiry, chosen groups). The *possible existing account* check looks at
   the typed `mail`, else at given name and surname.
2. `ComputeAsync` gives names, collisions, password policy and group checks. `BuildPlan` gives the F3 steps.
3. The planner then completes each object: copied attributes go into the Create step (a computed or typed value wins);
   account flags go into the enable step, or into a step of their own when the account stays disabled or has no password; it
   adds `ModifySecurity` and the primary group steps. An object with errors keeps the Create step only, as in F3.
4. `ObjectPlan.PowerShell` is set to null, so the generic export writes every step.

Step order: Create (disabled), ResetPassword, Modify (enable, flags, `pwdLastSet`), ModifySecurity, Modify (manager),
AddMember …, Modify (`primaryGroupID`), RemoveMember (Domain Users). The first failed step stops the object; a failed
password leaves a disabled account. Undo is the ordinary rollback (delete the account).

A typed or generated password for one person is F3's `SameForAll` mode. Several people use `Generate`, with the length
raised to the domain minimum when that is longer.

## 6. Core types – `AdMng.Core.Batch.Copying`

- `AttributeDefinition.IsCopiedOnDuplicate` (schema model; `SchemaLoader` reads bit `0x10`).
- `UserCopyPolicy` (static): the excluded attributes and `UserCopySkipReason`, what is read, the refused account flags, the
  default check box of a group (question 1, in one place) and the UPN suffix.
- `UserCopyPaths` (static): the substitution (`UserCopyPath`: the value and whether the template's name remains). The
  server of a UNC path is never rewritten; `name.ext` takes up to four letters or digits.
- Records: `UserCopyTemplate` (with `CanCopy`, `DefaultGroupDns`), `UserCopyAttribute`, `UserCopySkipped`, `UserCopyGroup`,
  `UserCopyFlags` (also the chosen options), `UserCopyPerson`, `UserCopyRequest` (`From(template, container, people)` starts
  it as the dialog does), `UserCopyRow` (the F3 row, the copied values and the copy's findings), `UserCopyComputation`.
  `ToString` prints counts and flags only.
- `IUserCopyReader` / `UserCopyReader(TimeProvider)`: reads a template through an `IDirectoryReader`. What cannot be copied
  is a template with an error issue, not an exception.
- `IUserCopyPlanner` / `UserCopyPlanner(IBulkCreatePlanner)`: `ComputeAsync(session, request, lookups, progress, ct)`
  and `BuildPlan(computation, sharedPassword, title)`.
- `UserCopyIssueCodes`: `TemplateNotFound`, `TemplateKindNotSupported`, `SchemaNotLoaded` (errors), `TemplateAdminCount`,
  `PermissionsNotReadable`, `TemplateExpired`, `FlagNotCopied` {0}, `GroupNotRead` {0}, `PrimaryGroupNotRead`,
  `PrivilegedGroupIncluded` {0}, `PrimaryGroupNotSet` {0}, `DomainUsersNotRemovable`, `TemplateNameInPath`,
  `ProfileUpnSuffixMissing` {0} {1}, `SmartCardReplacesPassword`. Each needs its `Issue.<code>` texts.
- `PasswordChangeRights` in `AdMng.Core.Security` (like `ComputerJoinRights`): the two deny entries of *User cannot
  change password* (`Forbid()`) and whether a permission list has them (`IsForbidden`). One definition, so later permission
  options can reuse it.

## 7. Presentation – `AdMng.Presentation.CopyUser`

- `CopyUserViewModel : WindowViewModelBase, IHasPageStatus`, created by
  `IDialogViewModelFactory.CreateCopyUser(sourceDn)`; the created account's DN is `CreatedDn` and the dialog result is
  true while that account exists, read after the close question (which waits for a run that is still writing). A close by
  the title bar has no result: the caller reads `CreatedDn`. Steps `CopyUserStep.Details` and `Preview`.
  - Details: names, UPN suffix, container (`PickContainerAsync`), options, password, copied attributes, groups, what is not
    copied, warnings (`Messages`, errors first).
  - A name follows the rules until it is typed; an emptied field follows them again. The account is computed once a first or
    last name (or a typed full name) is there, debounced by 300 ms, off the UI thread, with lookups without a forest reader.
  - The naming profile is `BulkCreateProfileStore.Select(User, container)`, its naming part only. A rule with
    `{$column:…}` has no sheet to read, so *Standardowy* takes the profile's place, with a note.
  - The UPN suffix shown is the one the account gets: the planner's choice, or that of a whole address a rule writes (a
    pick then goes back to the rule's). A whole address typed into the prefix is the logon name as it is, and no suffix is
    shown beside it; picking a suffix then takes the place of the typed one.
  - A home or profile folder that stays the template's (it does not contain the template's logon name) is said as a warning
    under the attribute and in `Messages`; it does not block (ADUC copies it without a word). `scriptPath` is not said: a
    shared logon script is normal.
  - *Next* reads everything again (`Refresh`, counter numbers kept), checks for errors, builds the plan and the child
    `Preview` (the existing `ChangePlanPreviewViewModel`: rows, PowerShell, execute, results, undo). The plan goes to the
    session it was computed in, never to another one (rule 4). `BackCommand` returns: not while the plan runs, and not while
    the account exists (undo makes it possible again).
- Status line: the window's while the fields are shown, the preview's while the plan is shown (`Front`), so the close
  question sees a running execution. A template that cannot be copied is the state of the window that lasts.
- Rows: `CopyAttributeViewModel`, `CopyGroupViewModel`, `CopySkippedViewModel`, `CopyUserMessage`.
- `IUserCopyReader` and `IUserCopyPlanner` are stateless singletons. The App view shows the view model (chapter 12).
- Strings: `L.CopyUser.cs` and one marked block in both resx files, `Issue.<code>` texts included. The captions of the
  fields come with the App view.

## 8. Secrets and privacy

- A typed password is read from `IPasswordInput` (password and confirmation) once, when *Next* is pressed. It is never a
  property. An empty one is accepted only for a disabled account, which is then created without a password. The password
  boxes are emptied once the account exists and when the window closes.
- A generated password (length 16, the domain minimum or the minimum of a chosen group's fine-grained policy, whichever is
  larger, without the account's names in it) is kept in a `SensitiveBuffer`. It is zeroed on a new one, on typing and on
  close. A string is made only for the plan, *Show* and `IClipboardService.SetSecret`; a string cannot be zeroed, so it
  lives no longer than the plan and its results. Once the account has it, it cannot be replaced or typed over.
- Closing (also with the preview's Close) asks when the account was created with a generated password that was never shown
  or copied; the undo of the creation takes the question away.
- Audit and PowerShell never hold a password (existing pipeline).
- Template data stays in memory. Nothing goes to settings (not even the template's DN) or to logs (counts only).

## 9. Tests

Core (`FakeDirectorySession`; `FakeSchema` marks Microsoft's default set, `FakeSchema.CreateForCopyUser` adds
`assistant`, `msRADIUSFramedIPAddress` and two custom attributes; `FakeDirectorySession.PrimaryGroupRules` swaps the
memberships as AD does when `primaryGroupID` is written):

- Policy: each excluded group, a custom marked attribute, an unmarked one. Paths.
- Reader: groups, primary group, privileged marks, cannot-change detection, no secret requested.
- Planner: plan, execute, read back (attributes, flags, permissions, manager, groups, primary group); three people; a
  failed step; undo; every step in the PowerShell text and no password in it; value-free `ToString`.

Presentation (`tests/AdMng.Presentation.Tests/CopyUser/`, `FakeSchema.CreateForCopyUser` through
`B2Harness.CreateAsync(copyUserSchema: true)`): defaults from the template, typed names win, a taken name, unchecked items
left out, the password read once, the buffer zeroed, expiry, the close question, undo, a failed read and check, session end,
resx pairs.

Only a real Windows domain can confirm:

- the same result as ADUC *Copy…* on one template (attribute set with Exchange marks, path rule);
- ADUC shows *User cannot change password* ticked;
- the primary group change and what happens to Domain Users;
- fine-grained password policies and *smart card required*;
- a delegated helpdesk account (may create users, may it write the permissions and memberships?).

## 10. Decisions for the owner

1. **Privileged groups of the template.** Proposed: unchecked by default, with a warning. ADUC copies them without a
   word. Other choices: checked as in ADUC, or never copied.
2. **Home folder.** ADUC creates it and sets its permissions. Proposed: not now. It is a write to a file server, a new
   network path that rule 4 does not allow today.

## 11. Implementation parts

**1. Core, with tests.** `AdMng.Core/Schema/SchemaModel.cs` (the flag), `AdMng.Directory/SchemaLoader.cs`, new
`AdMng.Core/Batch/Copying/` and `AdMng.Core/Security/PasswordChangeRights.cs`, `tests/AdMng.Testing/FakeSchema*.cs`,
`tests/AdMng.Core.Tests/Batch/Copying/`. Sections 3–6 and 9.

**2. Presentation, with tests** (built, after part 1). New `AdMng.Presentation/CopyUser/`, `Localization/L.CopyUser.cs`, the
resx blocks, `CreateCopyUser` in `Dialogs/DialogViewModelFactory.cs`, two registrations in
`ServiceCollectionExtensions.cs`, `tests/AdMng.Presentation.Tests/CopyUser/` and `ConnectionLifetimes.cs`. Sections
2, 7, 8 and 9. No file of `AdMng.App`.

## 12. App views (as built)

**Window** `AdMng.App/Views/CopyUserWindow` (modal, registered with `AddWindow`, opened by
`DialogService.ShowCopyUserAsync`, which returns `CreatedDn` also when the window was closed by its title bar). Details:
the template, the place, the names, the options and the password on the left (the whole pane disabled while the account
is checked); the findings as notes and the tabs *Copied attributes*, *Groups*, *Not copied* on the right. Preview: the
change title and the body of the change plan preview. That body is now `Views/ChangePlanPreviewBody` (notes, undo note,
tabs; it selects the results tab itself), hosted by `ChangePlanPreviewWindow` and by this window; the window has the one
status line, which is the preview's while the plan is shown, and the footer buttons *Back*, *Next* / *Execute* (action
buttons) and *Undo*, and one close button.

**The generated password** (`Views/GeneratedPasswordView`: masked, *Show*, *Copy*) is in both steps: under the password
boxes on Details and in a card above the plan on Preview, because the Details pane is gone once the account exists and the
close question (chapter 8) refers to a password that only this window can still show.

**Entry points** `ShellViewModel.CopyUserCommand` (`object.copyUser`, no shortcut; enabled for exactly one user or
inetOrgPerson): the context menu of the list and *Action* as *Copy…*, the palette as *Copy User…*
(`CommandDescriptor.MenuTitleKey`). The navigation tree lists containers only, so it has no user to offer it on. After
the window the shell locates `CreatedDn` (`LocateAsync`), in the container the operator chose.

**Tests** `tests/AdMng.Presentation.Tests/CopyUser/CopyUserCommandTests`, `tests/AdMng.App.UiTests/CopyUserWindowTests`
(template and lists, plan, execute and undo, generated password, refused template, the entry point end to end) and the
smoke test (the window of a disconnected connection).

