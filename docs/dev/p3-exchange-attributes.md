# Phase 3 – Exchange attributes of mail recipients (design, stage 1)

Roadmap: README, *Faza 3* (Phase 3), the bullet *Mail / Exchange*: `mailNickname`, `targetAddress`,
`extensionAttribute1–15`, hiding from address lists, uniqueness across the forest. The `proxyAddresses` part is built
([p3-mail-addresses.md](p3-mail-addresses.md)). This stage adds the other attributes of a recipient and their checks. It
writes AD attributes only. There is no Exchange server call.

## 1. What exists

| Seam | What it does today | What it lacks |
|---|---|---|
| E-mail Addresses tab (`PropertyPageFactory.AddEmailPage`; users and contacts) | `mail`, `mailNickname`, `proxyAddresses`, `targetAddress`, hiding | no groups, no custom attributes, no forest check, no rules for alias and `targetAddress` |
| Address checks (`ChangePlanner.CheckMailAsync`, `PlanningOptions.CheckMailAddresses`) | `proxyAddresses` and `mail` unique through the global catalog (GC); format warnings for alias and `targetAddress` | alias and `targetAddress` may be taken twice; the checks run only for the *Mail addresses* window and for plans with a mail operation (surname change) |
| Batch editor (*Set attribute* and the other attribute operations) | offers `extensionAttribute1–15`, `mailNickname`, `targetAddress`, `msExchHideFromAddressLists` for users, contacts and groups | no address checks |
| Sheet editor (`SheetAttributes.IsColumn`: one value, string or Boolean) | offers the same attributes as columns | no address checks |
| CSV import | writes any mapped attribute | no address checks |
| `ForestCatalog` (`Presentation/Wizards`) | reads the forest and holds the read-only GC session of the window's DC | used by the wizards only |

So the stage adds **no new bulk operation**: the batch and sheet editors already write these attributes. Tests pin that.

## 2. Scope

The stage does:

- Two new sections of the E-mail Addresses tab, *Exchange* and *Custom attributes*. The tab also appears for groups.
- Rules for the alias and `targetAddress` on the tab.
- Uniqueness of a new `mailNickname` and `targetAddress` in the planner, like addresses.
- The address checks on every path that writes `proxyAddresses`, `mailNickname` or `targetAddress`: property sheet,
  batch editor, CSV import, sheet editor and the pending plan of the PowerShell window.
  [p3-mail-addresses.md](p3-mail-addresses.md) 2 deferred this.

The stage defers:

- Creating mail users and mail contacts, creating or enabling mailboxes, anything about remote mailboxes.
- Bulk creation (it still blocks `mailNickname` and `targetAddress`) and *Copy user*: no change.
- Accepted domains, deleted objects in the search, a report of the conflicts that already exist.
- `msExchExtensionAttribute16–45` and `msExchExtensionCustomAttribute1–5`.

## 3. The tab

It is shown as today: the session has the Exchange schema, or the object has `proxyAddresses`. Kinds: users,
`inetOrgPerson`, contacts and now groups (before *Object*; the group's *General* page and the tab share one `mail`
field). A field appears only when the schema has its attribute. Without Exchange the tab is as today.

| Section | Fields | Rules |
|---|---|---|
| (no header) | `mail`, `proxyAddresses` | unchanged |
| *Exchange* | policy note, `mailNickname`, `targetAddress`, `msExchHideFromAddressLists` | below |
| *Custom attributes* | `extensionAttribute1–15` | text, length from the schema, empty clears. Only with a read schema and when the object's classes allow them |

- **Alias:** a changed value must pass `MailAddressRules.IsAcceptedNickname`, else the field has an error. An old odd
  value that nobody touched blocks nothing.
- **`targetAddress`:** contacts and users without a mailbox (mail users), not groups. A typed address without a prefix
  gets `SMTP:`, and a typed `smtp:` becomes `SMTP:`. A changed value must be `SMTP:address`, else a field error. Clearing
  is allowed.
- **Mailbox accounts** (a user with `homeMDB` or `msExchRemoteRecipientType`): `targetAddress` is read-only. The reason
  says that a target address would redirect the account's mail.
- **Policy note:** when an email address policy covers the recipient (`MailAddressRules.PolicyApplies`), one warning line
  says that Exchange may overwrite the addresses and `mail`.

## 4. Checks

A plan with a mail operation runs the checks as today. For other plans a caller sets
`PlanningOptions.CheckMailAddresses` when `MailAddressRules.NeedsChecks` is true: an operation, a sheet column or a mapped
CSV column writes `proxyAddresses`, `mailNickname` or `targetAddress`. A change of `mail` alone behaves as today. The
checks of [p3-mail-addresses.md](p3-mail-addresses.md) 7 run unchanged. New:

| Code | Severity | When |
|---|---|---|
| `MailNicknameInUse` {alias} {owner} | error | another object has the new alias |
| `MailNicknameInBatch` {alias} | error | two objects of the plan would get it |
| `MailAddressInUse` (existing) | error | now also a new `targetAddress`: another object has its address in `targetAddress`, `proxyAddresses` or `mail` |
| `MailAddressInBatch` (existing) | error | now also for `targetAddress` |
| `MailTargetAddressOnMailbox` | warning | a `targetAddress` is written to an account with a mailbox |

- *New* means: differs from the object's own value without case. An untouched duplicate never blocks. The mailbox warning
  follows the same rule: clearing `targetAddress` or changing its case gives none.
- The object itself is told apart by `objectGUID`.
- A `targetAddress` of the form `SMTP:address` is searched, and so is an address without a type: the tab adds `SMTP:`, but
  the batch editor, CSV import and the sheet write what was typed. It has the format warning as well. Another form has
  that warning alone.
- A target address and a new `proxyAddresses` or `mail` value of the same address are one claim (two objects of a plan:
  `MailAddressInBatch`). The `targetAddress` of a found object counts only for the objects that write the address into
  `targetAddress`, so the check of `proxyAddresses` and `mail` is as before.
- Filters: `(mailNickname=a)`; for a target address
  `(|(proxyAddresses=smtp:a)(mail=a)(targetAddress=SMTP:a)(targetAddress=a))`, so that a stored value without a type is
  found too. 50 claimed values per search. Every value goes through `LdapFilter`.
- Reach, as for addresses (`MailAddressScope`): one domain; several domains through the GC port of the same DC; else this
  domain only with `MailCheckedInDomainOnly`. `mailNickname` or `targetAddress` that the schema does not put in the GC
  (`IsInGlobalCatalog`) is searched in this domain only, beside the GC search, with the same code on the attribute.
  `proxyAddresses` and `mail` are in the GC of every AD schema and are not asked; so is an attribute that the session's
  schema does not list. The code's text names no reason.
- With `CheckUniqueness` off nothing is searched. As today the check holds at planning time only.

## 5. Data and writes

**Read** (memory only, asynchronous, cancellable):

- Property sheet: the fields of the tab, plus `msExchPoliciesIncluded`, `msExchPoliciesExcluded`,
  `msExchRecipientDisplayType`, `msExchRecipientTypeDetails`, `homeMDB` and `msExchRemoteRecipientType`.
- Planner: `MailAddressRules.RecipientAttributes` (now with `homeMDB` and `msExchRemoteRecipientType`) and `objectGUID`
  of each target, the forest once, and the searches of chapter 4 (paged by the session).

**Write:** `SetValuesOperation` for `mailNickname`, `targetAddress`, `extensionAttribute1–15` and
`msExchHideFromAddressLists` from the tab; the existing operations elsewhere. Validation, preview (on the sheet: findings
on the fields), audit, PowerShell and undo come from the pipeline. Undo writes the old values back without these checks,
as today.

## 6. Types

Core:

- `MailAddressRules`: `CheckedAttributes`, `NeedsChecks(IEnumerable<BatchOperation>)`,
  `NeedsChecks(IEnumerable<string>)`, `NormalizeTargetAddress`, `HasMailbox(DirectoryObject)`, `CustomAttributes`.
  `NeedsChecks` of operations is also true for every mail operation: the planner checks those anyway, and the caller
  needs the forest reader for them.
- `MailIssueCodes`: `NicknameInUse`, `NicknameInBatch`, `TargetAddressOnMailbox`, all in `All`.
- `ChangePlanner.CheckMailAsync` becomes `internal`. `SheetPlanner` and `CsvImportPlanner` call it when the option is on;
  they then read `RecipientAttributes` and call `ValidateUniquenessAsync` with `includeMail: false`.

Presentation:

- `PropertyPageFactory.AddEmailPage`: the sections; called for groups too.
- `FieldViewModel`: optional hooks for extra read attributes, a lock reason from the object read, a check of the typed
  value and the stored form of it.
- `NoteFieldViewModel : PropertyFieldViewModel`: `Text`, `IsVisible` (`Label` names it); it never writes. It is made only
  beside an Exchange field and when the schema has a mark of a policy.
- `MailAddresses/AddressChecks`: one per window. It turns the checks on for a plan that needs them, opens a
  `ForestCatalog` at the first such plan and closes it with the window and at session end.
- `PropertySheetViewModel`: *Apply* goes through `AddressChecks`, plans only while the sheet's session is still the
  current one, and lists `MailCheckedInDomainOnly` among the sheet's findings.
- `BatchEditorViewModel` (and `CsvImportViewModel` through it) and `SheetEditorViewModel` (the factory gives it the
  connector): the same `AddressChecks`. Their previews already show findings per object.
- `Changes/PendingPlanViewModel` (the PowerShell window): the same `AddressChecks` for the plan of *Preview*; the
  connector comes with `PendingPlanServices`. The session's end stops a plan that waits for the catalog. The planning of a
  command runs on the pipeline thread, which does not wait for the UI thread that opens the catalog: it turns the checks on
  without the forest reader, so it searches this domain only (`MailCheckedInDomainOnly` is information, which a command
  does not write). *Preview* plans again with the catalog, and only that plan is executed.
- Strings: `L.ExchangeAttributes` (`ExchangeAttributes.*`); the note's name is `MailAddresses.Mark.Policy`.

## 7. Views and entry points

No new window, menu item, palette entry or shortcut; menu counts stay. The entry point is the E-mail Addresses tab of the
property sheet. `PropertiesWindow.xaml` gets a template for `NoteFieldViewModel`; the other fields use existing
templates. The smoke test checks that the new template exists and loads (as `SmokeTest.RareTabs.cs` does).

## 8. Privacy and safety

It must never happen that:

- the tab writes an `msExch*` attribute other than `msExchHideFromAddressLists`, or `homeMDB` or `legacyExchangeDN`;
- a value is written outside the change plan;
- a value goes anywhere but the window's DC and its GC port;
- an alias, address or custom value reaches settings, a file or a log. `ToString` of new types prints counts only.

The generic editors (attribute editor, batch, sheet, CSV) still write what the operator picks, as today.

## 9. Tests

Core (`FakeDirectorySession`; `FakeSchema.CreateForExchangeRecipients`, an opt-in extension of the mail fake schema with
`extensionAttribute1–15`, the mailbox marks and the GC marks):

- Alias and target address taken in the domain, in another domain through the GC, and by two objects of a plan; a case
  change only; the object's own values; an invalid target address; the mailbox warning.
- `NeedsChecks` per operation; `NormalizeTargetAddress`; `HasMailbox`; an attribute outside the GC.
- Sheet and CSV planners with the checks on and off.

Presentation:

- Sections per kind, with and without the Exchange schema; the note; the locked target address; alias errors.
- *Apply* writes exactly the changed attributes; a taken alias blocks with the finding on the field; the GC session is
  opened only when needed and closed.
- A duplicate alias stops the object in the batch editor, CSV import and sheet previews; the pickers offer the
  attributes. Strings in both languages; the existing tab tests pass unchanged.
- The pending plan: errors of another domain in the preview, no catalog for other attributes, a command's planning on this
  domain, a session that ends while the catalog is opened.

WPF UI tests (Windows CI only; written in part 3 and not run yet): the tab of a user, a contact and a group, in both
languages, without binding errors.

Only a real Windows domain with Exchange can confirm:

- `mailNickname` and `targetAddress` in the GC and the search across domains;
- the marks of a mailbox and of an address policy;
- what Exchange does with the written values, and whether it accepts a duplicate alias;
- delegated rights to write these attributes;
- hiding and custom attributes in a hybrid after the sync.

## 10. Decisions for the owner

1. A taken alias: block the object (default) or only warn?
2. Should the tab, the batch editor, CSV import, the sheet editor and the PowerShell plan refuse a taken address or
   alias and a second primary? Default: yes, as [p3-mail-addresses.md](p3-mail-addresses.md) 12 proposed.
3. `targetAddress` of a mailbox account: read-only on the tab and a warning in bulk (default), or editable everywhere
   with a warning?
4. Should the generic editors warn about other `msExch*` attributes? Default: no change.

## 11. Implementation parts

**1. Core, with tests (done).** `MailAddresses/` (rules, codes, `NeedsChecks`), `Batch/ChangePlanner.Mail.cs`,
`Batch/SheetPlanner.cs`, `Batch/CsvImportPlanner.cs`, the fake schema, `tests/AdMng.Core.Tests/MailAddresses/`.
Chapters 4, 6 and 9. It also added the texts of the three new codes to the resx block
*Roadmap phase 3 – Exchange attributes* (en and pl), because a Presentation test asks for a text of every code.

**2. Presentation, with tests (done).** `PropertySheets/`, `BatchEditing/`, `Sheets/`, `MailAddresses/AddressChecks.cs`,
`Dialogs/DialogViewModelFactory.cs`, the rest of the resx block *Roadmap phase 3 – Exchange attributes* and the shorter
text of `Issue.MailCheckedInDomainOnly`, `tests/AdMng.Presentation.Tests/ExchangeAttributes/`. Chapters 3, 5, 6, 8 and 9.
No file of `AdMng.App`, so until part 3 the tab shows the note's class name in place of the note. The checks reach the
operator with this part, so the section of `docs/releases/NEXT.md` and its English summary paragraph are there already.

**3. App and documents (done).** The template and its smoke test check, the UI tests; a new chapter of
[docs/E-MAIL.md](../E-MAIL.md) and [docs/en/E-MAIL.md](../en/E-MAIL.md) about the tab and the checks; the rows of both
READMEs; the link to that chapter in the "Nowe: ..." section of `docs/releases/NEXT.md`; an "as built" chapter here.

## 12. As built

All three parts are built and tested against the fake directory. Nothing was seen on a screen: WPF does not run on Linux,
so the views are only compiled, and the smoke test and the UI tests of this stage were written and not run.

- **Core** (chapters 4 and 6) as designed: `AdMng.Core/MailAddresses/`, `Batch/ChangePlanner.Mail.cs`, the checks in
  `Batch/SheetPlanner.cs` and `Batch/CsvImportPlanner.cs`.
- **Presentation** (chapters 3, 5 and 6) as designed: the sections in `PropertySheets/PropertyPageFactory.cs`,
  `NoteFieldViewModel`, the field hooks, `MailAddresses/AddressChecks.cs` for the five writers, the strings of
  `L.ExchangeAttributes`. The property sheet also refuses a taken `proxyAddresses` value and lists the planner's address
  warnings, which it did not do before.
- **App** (chapter 7): `Views/PropertiesWindow.xaml` has a template for `NoteFieldViewModel` - a warning glyph that carries
  the line's name for screen readers, beside the sentence, collapsed unless the object read calls for it. Every other field
  uses the templates the sheet already had. `SmokeTest.ExchangeAttributes.cs` checks that the template exists and loads;
  `tests/AdMng.App.UiTests/ExchangeAttributes` opens the tab of a user, a contact and a group in both languages over the
  fake directory with the Exchange schema. No new window, menu item, palette entry, shortcut or registration.
- **Documents:** chapter 7 of [docs/E-MAIL.md](../E-MAIL.md) and [docs/en/E-MAIL.md](../en/E-MAIL.md), both READMEs and
  the draft of the release notes.

What a Windows domain with Exchange has to confirm is listed in chapter 9. The decisions of chapter 10 are still open;
their defaults are built.
