# Phase 3 – mail addresses and Exchange mail attributes (design, stage 1)

Roadmap: README, *Faza 3* (Phase 3), the bullet *Mail / Exchange*: full `proxyAddresses` handling, forest-wide
uniqueness, `mail`, `mailNickname`, `targetAddress`, `extensionAttribute1–15`, hiding from address lists, bulk work on
addresses. This note designs the first stage. It writes AD attributes only. There are no Exchange server calls and no
PowerShell remoting.

## 1. What exists

| Seam | What it does | What it lacks |
|---|---|---|
| E-mail tab (`ProxyAddressesFieldViewModel`, `PropertyPageFactory.AddEmailPage`) | edits `mail`, `mailNickname`, `proxyAddresses`, `targetAddress`, hiding; keeps one primary `SMTP:` | no forest check; `mail` follows the primary only while the tab is edited |
| Change planner | uniqueness of `sAMAccountName`, UPN, `mail` | `mail` in the domain only; `proxyAddresses` not checked |
| Batch editor, CSV import | set, add, remove, find and replace of any attribute, templates | nothing keeps one primary or checks addresses |
| Bulk creation (F3) | primary `SMTP:`; uniqueness through the global catalog (`ForestScope`, `UniquenessScope`, `ConnectGlobalCatalogAsync`) | new objects only |
| Account review | *Hide in GAL* for checked accounts | – |
| `ExtractionSource` / `ExtractionReader` | objects of an OU (with sub-OUs), a group or a selection | – |
| `ChangePlanPreviewViewModel` | preview, execute (the whole plan, objects with errors skipped), results, undo, PowerShell | no include boxes: the recipients are chosen on the *Details* step |

The stage reuses all of them. It adds what is missing in Core and one view model for bulk address work.

## 2. Scope of the stage

The stage does:

- One parser and one set of rules for `proxyAddresses`, in Core.
- Four bulk operations in the change planner: add an alias, set the primary address, remove the aliases of a domain, set
  `mail` to the primary address.
- Address checks in the planner, with uniqueness across the forest.
- A reader of the targets with their current addresses and findings.
- A view model for a *Mail addresses* window: targets from a selection, an OU or a group; one action; the ordinary
  preview, execution and undo. The actions are the four above, plus *Hide from address lists* and *Show* (the existing
  `SetValuesOperation`, offered when the schema has `msExchHideFromAddressLists`).

The stage defers (the App view, menus, the palette, the user guide and the `NEXT.md` paragraph came with chapter 14):

- Turning the address checks on for the E-mail tab, the batch editor and CSV import. It changes what the operator sees
  there, so it comes with the views (question 3).
- The new operations in the batch editor's *Add operation* menu.
- An `extensionAttribute1–15` section on the E-mail tab. In bulk, the batch editor's *Set attribute* already writes
  `extensionAttribute1–15`, `mailNickname` and `targetAddress`. They need no new operation.
- A UPN change together with the primary address (question 1).
- The accepted domains of the Exchange organisation, deleted objects in the uniqueness check, a forest-wide report of
  address conflicts, mail-enabling objects.
- F3 and *Copy user* do not change.

## 3. Rules of addresses

- A value is `type:address`. An upper-case type marks the primary address of that type, a lower-case one a secondary.
- With any SMTP value there is exactly one `SMTP:`. The rest are `smtp:`.
- Operations touch `smtp:` / `SMTP:` values only. Every other value (`x500:`, `X500:`, `SIP:`, `x400:`, unknown types)
  stays byte for byte, in its place.
- Addresses are compared without case. A stored spelling is not rewritten for case alone.
- `mail` equals the primary SMTP address.
- `legacyExchangeDN` and every `msExch*` attribute except `msExchHideFromAddressLists` are never written.

Per action, for users, `inetOrgPerson`, contacts and groups (other kinds are skipped):

| Action | `proxyAddresses` | `mail` |
|---|---|---|
| Add alias | appends `smtp:new` unless the object has the address. No primary but a valid `mail`: also writes `SMTP:mail`, with a note. Neither: skipped, with a warning | unchanged |
| Set primary | the new address becomes `SMTP:` (an alias is promoted). The old primary (else the old `mail`) stays as `smtp:`, or is dropped when *keep the old address* is off | the new primary |
| Remove a domain's aliases | drops `smtp:` values of that domain. A primary in it stays, with a warning; so does a `mail` in it | unchanged |
| Set `mail` to primary | unchanged | the primary; no primary: skipped, with a warning |

The new address is *local part* `@` *domain*. The domain is typed or picked. The local part is either kept (the current
primary's, else `mail`'s) or a template in the batch editor's syntax, for example
`{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}`. A rendered part is cleaned with
`CreationNames.SanitizeIdentifier` (as F3 does). An empty or invalid result is an error of that object, and so is a
rendered `@` (the cleaning would remove it silently and give a wrong address).

## 4. What Exchange may overwrite

- An **email address policy** sets the primary address, aliases and `mail` of the recipients it covers when it is
  applied, for example by `Update-EmailAddressPolicy` or an edit with Exchange tools
  ([Email address policies](https://learn.microsoft.com/en-us/exchange/email-addresses-and-address-books/email-address-policies/email-address-policies)).
  So a change written to AD may be reverted later.
- The program reads whether a policy covers the recipient: the object has `msExchPoliciesIncluded`,
  `msExchRecipientDisplayType` or `msExchRecipientTypeDetails`, and `msExchPoliciesExcluded` does not hold
  `{26491CFC-9E50-4857-861B-0CB8DF22B5D7}` (the mark of *Automatically update email addresses* off). Then the plan warns.
  The program never writes these attributes (question 2). The mark must be confirmed on a real Exchange.
- **Hybrid:** for a synchronised account, on-premises AD is the source. The cloud changes after the next sync. The
  program cannot see that.

## 5. Data read (memory only)

All reads are asynchronous, cancellable and paged. Nothing goes to disk, settings or logs (CLAUDE.md rules 1, 6).

1. **Targets:** `ExtractionReader`'s source reading (made `internal`, reused): OU with or without sub-OUs, group members
   or a list of DNs (batches of 100). Types: users, contacts, groups. Disabled accounts are included (shared mailboxes
   are disabled accounts). Attributes: `objectClass`, `name`, `displayName`, `mail`, `proxyAddresses`, `mailNickname`,
   `targetAddress`, `msExchHideFromAddressLists` and the four of chapter 4. Ranged values are completed.
2. **Planning:** the planner's own base read per target, with the same mail attributes and those the template names.
3. **Forest:** `ForestScope.ReadAsync` once per plan.
4. **Uniqueness:** only the addresses a plan writes anew. An SMTP address:
   `(|(proxyAddresses=smtp:a)(mail=a))`. Another type: `(proxyAddresses=value)`. Every value goes through `LdapFilter`;
   50 addresses per search, page size 500; `objectGUID`, `name`, `displayName`, `mail`, `proxyAddresses`. New means:
   - in `proxyAddresses`, an SMTP address that none of the object's SMTP values had (its `mail` does not count: another
     object may have the same `mail`, so `SMTP:` of it is searched), another type a value not among its values;
   - every changed `mail`, also one the object holds in `proxyAddresses` (another object may have it as `mail`).

   The object itself is told apart by `objectGUID`. With `PlanningOptions.CheckUniqueness` off nothing is searched.
   - One domain: the window's session, the domain's naming context.
   - Several domains and the DC is a ready global catalog: the GC port of the same DC (rule 4), empty base, with the
     forest root as fallback (as F3 does).
   - Several domains without it: this domain only. Each affected object says so.
5. **Domain choices:** the domains of the targets' addresses (with counts), the domain name and the UPN suffixes
   (`UpnFieldViewModel.ReadUpnSuffixesAsync`).

## 6. Writing (rule 5)

The operations are ordinary `BatchOperation`s. One object gets one Modify step. `proxyAddresses` is always a **Replace
of the whole list** (never add or remove of single values), so the executor sends it as compare-and-swap: two
promotions of addresses the object already has cannot leave two primaries. Permissions, protected objects, schema lengths, preview, audit, PowerShell
(`Set-ADObject -Replace`) and undo come from the existing pipeline. A second run changes nothing.

Limits: the directory does not enforce unique addresses, so the check holds at planning time only. A value that somebody
else **adds** between preview and execution survives the compare-and-swap (a new primary address stays beside ours). The
directory matches values without case, so a change of the prefix only (`SMTP:` to `smtp:`) by somebody else is no
conflict: the later write wins.

## 7. Checks (`MailIssueCodes`)

The checks run when the plan holds one of the four operations, or `PlanningOptions.CheckMailAddresses` is on (off by
default, so existing windows behave as before).

| Code | Severity | When |
|---|---|---|
| `MailPrimaryCount` | error | `proxyAddresses` is written and has SMTP values but not exactly one `SMTP:` (also when it was so before); *Set `mail` to primary* on several |
| `MailAddressInvalid` | error | a new SMTP address (chapter 5) or a changed `mail` is not a valid address (`UserMessageRules.TryParseAddress`, local part 64, 256 in all) |
| `MailAddressInUse` {address} {owner} | error | another object holds it |
| `MailAddressInBatch` {address} | error | two objects of the plan would get it |
| `MailCheckedInDomainOnly` | info | several domains, no global catalog |
| `MailPrimaryFromMail` | info | `SMTP:mail` is added |
| `MailNoPrimary` | warning | nothing to work from; the object is skipped |
| `MailPrimaryInRemovedDomain`, `MailInRemovedDomain` | warning | see chapter 3 |
| `MailDiffersFromPrimary` | warning | after the change `mail` is not the primary |
| `MailTargetAddressFormat` | warning | a new `targetAddress` is not `SMTP:address` (the prefix in any case) |
| `MailNicknameCharacters` | warning | a new `mailNickname` has a space, `@` or another character Exchange refuses |
| `MailPolicyMayOverwrite` | warning | chapter 4 |

With the checks on, the domain-only `mail` check of `ValidateUniquenessAsync` is skipped, so nothing is said twice.
The findings carry the values their texts name as arguments: the address (`MailAddressInvalid`, `MailAddressInBatch`,
`MailPrimaryFromMail`), the address and the owner (`MailAddressInUse`), the domain (the two `…InRemovedDomain`).

## 8. Core types – `AdMng.Core.MailAddresses`

- `ProxyAddress` (record): `Prefix`, `Address`, `Value`, `Type`, `IsPrimary`, `IsSmtp`, `Parse`.
- `MailAddressList` (immutable): `From(values)`, `Values`, `PrimarySmtp`, `PrimarySmtpCount`, `Contains`, `AddAlias`,
  `SetPrimary(address, keepOld)`, `RemoveDomain(domain)`.
- `MailAddressPattern(LocalPartTemplate, Domain)`; an empty template keeps the local part.
- `MailAddressRules` (static): valid address and domain, nickname and `targetAddress` form, the kinds the operations
  apply to, the recipient attributes read, the policy mark.
- `MailRecipient` (`From(DirectoryObject)`): DN, name, kind, `mail`, `MailAddressList`, nickname, `targetAddress`,
  hidden, policy active, `MailFindings` (flags: `NoAddress`, `NoPrimary`, `SeveralPrimaries`, `MailDiffers`).
- `MailAddressReader.ReadAsync(reader, source, types, ct)`: streams `MailRecipient`.
- `MailAddressScope.For(forest, hasForestReader)`: the `UniquenessScope`, used by the planner and the view model.
- `MailIssueCodes` (with `All`). Not added to `IssueCodes`, so part 1 needs no resx entries.
- In `AdMng.Core.Batch`: `AddMailAliasOperation(Address)`, `SetPrimaryMailOperation(Address, KeepOldAsAlias = true)`,
  `RemoveMailDomainOperation(Domain)`, `AlignMailOperation`; `PlanningOptions.CheckMailAddresses` and
  `PlanningOptions.ForestReader`.

`ToString` of every type that holds addresses prints counts and types only.

## 9. Presentation – `AdMng.Presentation.MailAddresses`

- `MailAddressesStart(Source, Types)` (`ForSelection`, `ForContainer`, `ForGroup`; kinds other than users, groups and
  contacts are left out). `MailAddressesViewModel : WindowViewModelBase, IHasPageStatus`, created by
  `IDialogViewModelFactory.CreateMailAddresses(start)`. The App opens it (chapter 14).
- Two steps, as *Copy user* has: `Details` and `Preview`.
  - Details: the rows (`MailRecipientRow`: name, kind, primary, `mail`, alias count, hidden, under a policy, findings, and a
    box that leaves the recipient out of the plan), totals in the status line, the action (`MailAction`: `AddAlias`,
    `SetPrimary`, `RemoveDomain`, `AlignMail`, `Hide`, `Show`), domain (`MailDomainChoice`, with the number of recipients),
    local part template, *keep the old address*, the scope note, the note about Exchange and hybrid, one error text.
  - Rows stream in (200 at a time) with progress and *Stop*. A stopped or failed read leaves **no** rows and offers *Read
    again*: nothing is planned from half a list.
  - *Next* checks the fields, waits for the global catalog that is still connecting (20 s at most), builds a `BatchRequest`
    over the included rows' DNs, plans it off the UI thread with the checks on (with *Stop*), and shows the existing
    `ChangePlanPreviewViewModel` with notes (the scope of the check, the recipients with errors, Exchange). Its *Execute* is
    not the default button. A plan with no change and no warning stays on *Details* ("nothing to change").
  - *Back* returns while nothing has run, and after an undo that put back everything written (an undo of the undo takes it
    away again); not while the plan runs or once the session ended.
- *Hide* writes `msExchHideFromAddressLists` = `TRUE`; *Show* clears it, as the E-mail tab does.
- The global catalog session is opened only for a forest with several domains on a ready GC. It is kept as a
  `ReadOnlyDirectoryReader` and closed with the window or when its session ends (as `BulkCheckViewModel` does).
- `ProxyAddressViewModel` takes its parsing from `ProxyAddress`. The tab behaves as before.
- Strings: `L.MailAddresses.cs`, `Issue.<code>` texts, one marked block in both resx files.

## 10. Secrets and privacy

There are no secrets. Addresses and names stay in memory and go when the window closes. No address, domain or template
is saved in settings or written to a log. The only file is an export the operator asks for in the preview.

## 11. Tests

Core (`FakeDirectorySession`, `FakeGlobalCatalogReader`; a new `FakeSchema.Mail.cs` for the mail attributes,
`FakeSchema.CreateForMail()`):

- `ProxyAddress` and `MailAddressList`: other prefixes unchanged, one primary, case, order.
- Each operation: plan, execute, read back, undo, second run is a no-op; template errors; skipped kinds.
- Checks: each code. A taken address in the domain, in another domain through the GC, as `mail` only; two objects of the
  batch; the object's own address; a changed list since the preview (conflict).
- Checks off: an ordinary plan on `proxyAddresses` is as before.

Presentation (`B2Harness` with `mailSchema`): selection and OU sources, findings in both languages, domain choices, each
action into the preview, execute and undo, *Back*, GC opened only when needed, waited for and closed, session end, *Stop*
while reading and while checking, a failed read, the `ToString`s, resx pairs; the existing E-mail tab tests unchanged.

Only a real Windows domain (and Exchange) can confirm:

- a case-only change (`SMTP:` to `smtp:`) written as delete and add in one request;
- the global catalog search across domains;
- the policy mark, and what Exchange does with the written values afterwards;
- hiding in a hybrid (Microsoft Entra Connect may need `mailNickname`);
- delegated rights to write these attributes.

## 12. Decisions for the owner

1. Should a new primary address also become the UPN? Proposed: not in this stage.
2. A recipient under an email address policy: warn only (proposed), leave it unchecked by default, or let the program
   switch the policy off?
3. Should the next stage block, in the E-mail tab and the batch editor too, a second primary or a taken address?
   Proposed: yes.

## 13. Implementation parts

**1. Core, with tests.** New `AdMng.Core/MailAddresses/`; `Batch/Operations.cs`, `Batch/Execution.cs`,
`Batch/ChangePlanner.cs` (made `partial`) and a new `Batch/ChangePlanner.Mail.cs`, `Batch/Planning/PlanValidation.cs`
(the skip), `Extraction/ExtractionReader.cs` (`internal`); `tests/AdMng.Testing/FakeSchema.Mail.cs`,
`tests/AdMng.Core.Tests/MailAddresses/`. Chapters 3–8 and 11.

**2. Presentation, with tests** (after part 1). New `AdMng.Presentation/MailAddresses/`, `Localization/L.MailAddresses.cs`,
the resx blocks, `CreateMailAddresses` in `Dialogs/DialogViewModelFactory.cs`, `PropertySheets/ProxyAddressesField.cs`,
`tests/AdMng.Presentation.Tests/MailAddresses/`, the harness's `mailSchema` and the issue codes in
`Localization/LocalizationTests.cs`. Chapters 2, 9–11. No file of `AdMng.App`.

## 14. As built: the views

- `AdMng.App/Views/MailAddressesWindow` (modal, 1200 × 760) hosts the view model as *Copy user* does: the Details step
  (the fields of the action, the notes about the check and Exchange and the error on the left; the recipients in a
  `ListView` with a box per row on the right, an `EmptyState` for a source without recipients) and the Preview step over
  `ChangePlanPreviewBody`. The domain is an editable combo box without text search, so a typed domain is never completed
  to one of the list; the view model keeps the typed text when the choices are replaced. *Execute* is not the default
  button. F5 reads again.
- Entry points: `object.mailAddresses` (list context menu, *Action* menu, palette, context menu of every container of the
  tree) and `object.memberMailAddresses` (one group selected; list context menu, *Action* menu, palette); no shortcut. A
  single selected container stands for itself with its sub-OUs, a selection with users, groups or contacts is the list of
  its objects (other kinds are counted as not included), with nothing selected it is the container the list shows. Rows of
  a virtual list still loading are left out with a warning; a selection of only such rows is no source (the command is
  disabled), and the members command needs the group to be the only row selected. In the menus the two commands stand
  after *Permission options…*, so *Assign cards…* stays directly after the batch editor.
  `IDialogService.ShowMailAddressesAsync` shows the window; the lists follow the change notification of the executor, so
  the shell refreshes nothing itself.
- The rows got `MarksText` (hidden from the address lists, under an email address policy), the view model `EmptyText`.
- User guide: [docs/E-MAIL.md](../E-MAIL.md) and [docs/en/E-MAIL.md](../en/E-MAIL.md) (the same file name in both).
- Tests: `MailAddressesCommandTests` (Presentation), `MailAddressesWindowTests` (WPF, Windows CI), `XamlSourceTests`
  list, smoke test.
