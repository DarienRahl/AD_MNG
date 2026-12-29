# Phase 3 – paste a list, and a basket of objects (stage 1, design)

Product text: `README.pl.md`, phase 3, *Koszyk obiektów z różnych OU, „wklej listę”*; `README.md`, *Basket of objects from
different OUs, "paste a list"*. This note designs the **first stage** and names the contracts. It is binding for the two
implementers (section 11). No code here.

## 1. Stage 1: what it does, what it leaves out

**Does** (Core and Presentation, tested, nothing visible yet):

- Takes a pasted text or a file (`.txt`, `.csv`, `.xlsx`). The entries are logon names, UPNs, e-mail addresses, employee
  IDs, display names or DNs. For a table the operator picks a column.
- Looks them up in the window's domain: users, computers, groups and contacts. Each row is found, ambiguous (the operator
  chooses), not found, not valid, of another domain, or not checked.
- Keeps a basket per connection window. It collects objects from different places. It is kept in memory only.
- Hands the basket to the batch editor, the extraction window, the mail addresses window, the message composer,
  correspondence and the clipboard.
- Copies the entries that were not found.

**Leaves for later:** the App windows, menus, *Add to basket* on lists and search results, smoke and UI tests; the global
catalog and other domains; fuzzy matching (initials, swapped name order, missing diacritics); a custom ID attribute
(question 1); the implicit UPN of an account without `userPrincipalName`; other object kinds in the basket (OUs,
containers); saved lists and saved baskets; a basket file.

No `docs/releases/NEXT.md` paragraph and no product docs: the user sees nothing yet.

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| Text, CSV and `.xlsx` to cells, header detection, 10 000 rows | `TableTextReader` and `InputTable` (`Core/Batch/Creation`), `ColumnSynonyms` |
| Clipboard, files | `IClipboardService.ReadTable`, `IFileDialogService.OpenFileAsync`, `CsvFiles.ReadTextAsync` |
| `Name <a@x>`, `mailto:` | `EmailAddressText.Extract` / `Normalize` |
| Filters and DNs | `LdapFilter`, `DistinguishedName`, `DistinguishedNameBatch` |
| Object types | `ExtractionObjectTypes`, `ObjectKind.ToLdapFilter()` |
| Attribute checks | `ISchemaCatalog.FindAttribute` (`IsIndexed`), `SecretAttributes.IsSecret` |
| Hand-off | `BatchEditorRequest`, `ExtractValuesStart.ForSelection`, `MailAddressesStart.ForSelection` (both use `ExtractionSource.Objects`), `IUserMessageLauncher`, `ICorrespondenceLauncher` |
| Copy | `ObjectCopyFormats`, `ClipboardCopy`, `ListClipboardText` |
| Follow changes | `IDirectoryChangeNotifier`, `ISessionManager.SessionChanged` |
| Windows | `WindowViewModelBase`, `IHasPageStatus` |

People readers: the address terms are those of `IssuancePeopleReader.FindByAddressAsync`. The batch and match-back
pattern is that of `ObjectKeyResolver` (internal, one key attribute, so not called). **Do not edit `Core/Pki`**: the
certificates stage works there.

## 3. Reading the input

- Pasted text goes through `TableTextReader.ReadClipboard`. So does a `.txt` file. A `.csv` file goes through
  `ReadDelimited`, an `.xlsx` file through `ReadXlsx`. Files up to 50 MiB. `ListInput.FromClipboard`, `FromCsv` and
  `FromXlsx` make these calls, so that the view model has one entry point per source.
- A `.csv` file whose first line starts with an unquoted DN is read line by line, like a `.txt` file: `ReadDelimited`
  would split the DN at its commas.
- **Table:** at least two columns and two rows. The operator picks one column, or *every cell*. Header detection is on,
  with a switch. The default column is the first with a header of a known identifier (logon name, UPN, e-mail, employee
  ID, DN), else the one with most addresses (with a dot in the domain, so that a password such as `Zima@2026` is none),
  else the first with a name header, else the first.
- A column with a password header (`hasło`, `password` …) is never read: its cells must not reach a search filter. This
  depends on neither header detection nor the header switch: a column is one when a cell of the first ten non-empty lines
  reads as a password header (a DN or an address does not). The first line of two cells or more can name a column as
  identifiers or names; below it, password words in that column are values (a group such as *Allowed RODC Password
  Replication Group*), and header detection does not take them for the header. The window says how many columns were not
  read.
- A one-column list that starts with a password header is not read at all. A list of names that starts with such words is
  read with a header word (`Name`, `Login`) above it.
- Known limits: a password column without any header cannot be recognised, nor one whose header is below the tenth
  non-empty line.
- **List:** anything else. No header detection (it could eat the first entry). Every cell is split on `;`. A `;` after a
  `\` does not split (DN escape). A comma never splits (DNs, `Nowak, Anna`). A first entry that is a known column header
  is dropped, and the window says so.
- From `Name <a@x>` the address is the entry. Quotes around an entry are removed.
- Line breaks inside a cell split too. A trailing `,` or `;` is removed.
- The same entry twice (ignoring case) is one row with a count. At most 10 000 entries. An entry over 2 048 characters is
  not valid. The window says when input was cut (entries, rows, columns, cells) or left out otherwise: hidden rows and
  further sheets of an `.xlsx` file, and Excel error values (`#N/A` …), which are read as empty
  (`InputTable.ErrorsInEmptyLines` counts those on lines that held nothing else).
- A cell holds at most 65 536 characters. A longer pasted line without tabs is split at `;` before it is read. The last
  piece of a cell the reader still cut is left out, because it is not what was typed.
- Known limit: the cell reader turns two spaces into one. A name with a double space may be not found.

## 4. Recognising an entry

The operator chooses what the list holds. *Automatic* is the default and decides per entry by its shape.

| Shape (Automatic) or choice | Attributes searched |
|---|---|
| DN (parses and has a `DC=` part) | `distinguishedName`; outside the domain: *other domain* |
| `DOMAIN\logon` | `sAMAccountName`; another NetBIOS name: *other domain* |
| Address (one `@`, no spaces) | `userPrincipalName`, `mail`, `proxyAddresses` = `smtp:` + address |
| Anything else | `sAMAccountName`, `employeeID`, `displayName`, `name` |
| *Logon name* | `sAMAccountName` (a `DOMAIN\` prefix is allowed) |
| *UPN* / *E-mail* | `userPrincipalName` / `mail` and `proxyAddresses` |
| *Employee ID* / *Name* / *DN* | `employeeID` / `displayName` and `name` / `distinguishedName` |

A computer's `sAMAccountName` ends with `$`, so `PC01$` is searched too when computers are asked for. Values are matched
exactly. `*` is a literal character. A fixed choice that does not fit an entry (a word as a DN) makes it *not valid*.
When the session does not know the NetBIOS name of the domain, only the first DNS label counts as this domain: an account
of another domain must never be taken for one here.

## 5. Directory reads

- All reads use the window's session, one DC (rule 4). Nothing is written. **No global catalog** in this stage: every
  hand-off target works on the window's domain only.
- Object types: all four by default. Disabled accounts are found and marked, not filtered out.
- Paged subtree searches of the default naming context (`AppSettings.PageSize`): `AND(types, OR(terms))`, every value
  through `LdapFilter`. 50 entries per search. DN entries use `DistinguishedNameBatch`.
- Attributes the schema marks indexed share one search. Each other attribute gets its own search, so that one unindexed
  term (`employeeID` may be one) does not make the whole `OR` a scan.
- Read: `objectClass`, `objectGUID`, `sAMAccountName`, `userPrincipalName`, `mail`, `proxyAddresses`, `employeeID`,
  `displayName`, `name`, `department`, `userAccountControl`. Only those the schema has. A confidential one
  (`SecretAttributes.IsSecret`) is neither searched nor read, and the window says so
  (`ListLookup.ConfidentialAttributes`). An entry with no attribute left to search gets no result (*not checked*).
- **Match back:** each returned object is compared with the entries of the batch (ignoring case; `smtp:` removed; DNs by
  `DistinguishedName.KeyOf`). Each match records the attributes that matched.
- If the DC returns an object that no entry claims (AD compares some text more loosely than the program), the unmatched
  entries of that batch are searched one by one: only the values of the search that returned it, one search each. What
  the DC then returns for an entry is that entry's. This avoids a false *not found*.
- One match is *found*. More are *ambiguous*: nothing is chosen for the operator. At most 50 candidates are kept per
  entry, with the total count.
- Results arrive per batch. *Stop* keeps the finished rows; the others stay *not checked*.

## 6. The basket

- One per connection window. Unique by `objectGUID`, in the order added. Users, computers, groups and contacts; other
  kinds are refused and counted. Managed service accounts are computers, as in the object lists. At most 10 000.
- An item holds: GUID, DN, kind, name, logon name, UPN, e-mail, department, employee ID, disabled. Nothing else.
- Filled from found and chosen rows, and by DNs (`AddAsync`, for a list selection later).
- Changes made in the window: a deleted object leaves the basket, with everything below it; a moved or renamed one gets
  its new DN, also below a moved container. When such a change arrives while the items are being read again, they are
  read once more, so that an older answer does not bring an old DN back.
- Before every hand-off the items are read again by `objectGUID` (50 per search). This gives the current DNs and catches
  changes made elsewhere. Objects that are gone are removed and counted.
- Cleared when the window disconnects or gets another connection. Kept across *Change domain controller*
  (`DomainControllerSwitch.IsSwitch`: same domain and identity, another server, as for the tabs of the shell), so a
  connection to another domain or with another identity clears it too. Nothing is added while disconnected.
- *Clear* asks first (the basket is work collected from several places).
- A basket window of an ended session shows nothing; a new one shows what the basket still holds.

| Hand-off | Call | Items |
|---|---|---|
| Batch editor | `ShowBatchEditorAsync(new BatchEditorRequest(dns) { Title })` | all |
| Extract values | `ShowExtractValuesAsync(ExtractValuesStart.ForSelection(dns))` | all |
| Mail addresses | `ShowMailAddressesAsync(MailAddressesStart.ForSelection(dns))` | users, groups, contacts |
| Message to users | `IUserMessageLauncher.ShowComposerAsync(dns, null)`, off when not registered | users |
| Correspondence | `ICorrespondenceLauncher.ShowCorrespondenceAsync(new CorrespondenceRequest(dns))`, off when not registered | users, contacts |
| Copy | name, logon name, UPN, e-mail, DN (`ObjectCopyFormats`), or the rows as a table | all |

A command passes only its kinds and says how many items it left out and how many are gone. It is off when the basket has
no object of its kinds. Stop and a failed read pass nothing on. When every object is gone, *Copy* leaves the clipboard
as it was. Writes still go through the change plan of the target window (rule 5). The hand-offs need no new
`IDialogService` member (section 13 adds the two that open the windows).

## 7. Core contracts – `AdMng.Core/PasteList/`

| Type | Content |
|---|---|
| `ListContent` | Automatic, LogonName, Upn, Mail, EmployeeId, Name, DistinguishedName |
| `ListEntry`, `ListShape` | text as typed, value searched, recognised shape, repeat count |
| `ListInput`, `ListEntries` | `InputTable` (and a column, or every cell) to entries, with what was left out; default column; header word of a list; factories per source |
| `ListLookupOptions` | types, content, page size |
| `ListLookup` | `ReadAsync(reader, entries, options, token)` to `IAsyncEnumerable` of one result list per batch |
| `ListLookupResult` | entry, status (Found, Ambiguous, NotFound, NotValid, OtherDomain), matches, total count |
| `ListMatch` | a `BasketItem` and the attributes that matched |
| `BasketItem` | section 6 |
| `ObjectBasket` | add, remove, clear; a DN removed; a DN moved (descendants too) |
| `BasketReader` | read items by DN; refresh items by GUID, with those that are gone |

*Not checked* is the state of a row without a result. Every type that holds a value or a DN overrides `ToString()` with
kinds and counts only.

## 8. Presentation contracts – `AdMng.Presentation/PasteList/`

| Type | Content |
|---|---|
| `BasketService` | **scoped**: the `ObjectBasket` of the connection window; follows changes and the session; `Changed`; `Add` (found items) and `AddAsync` (by DN); `RefreshAsync`; `Dispose` unsubscribes |
| `PasteListViewModel` | `WindowViewModelBase`, `IHasPageStatus`: text, Paste, LoadFile, column, header switch, content, types, Find (with Stop), rows, AddToBasket, CopyNotFound |
| `PasteListRowViewModel` | status, entry, candidates with check boxes (none checked), "same object as row n" |
| `BasketViewModel` | `WindowViewModelBase`, `IHasPageStatus`: items, Remove, Clear, the hand-off and copy commands of section 6 |
| `AddAdMngPasteList()` | registers `BasketService` (scoped) and the view models (transient); called by `AddAdMngPresentation` |

- The rows appear as soon as the list is read, all *not checked*; the view can show what will be looked up. Any change of
  the text, the column, the header switch, the content or the types makes them *not checked* again. The text is read
  off the UI thread and the latest read wins; a file that was still being read does not replace a newer text. *Find* is
  off while a file that will replace the list is being read.
- *Copy not found* copies the rows that are *not found* (not those not valid, of another domain or not checked), each
  through `SpreadsheetText.Cell`: a pasted list may come from anywhere, and a spreadsheet must not run an entry.
- A lost session drops the results and disables the list and its options; the typed text stays.
- Add `BasketService` to `tests/AdMng.Presentation.Tests/Connections/ConnectionLifetimes.cs`.
- Strings: `L.PasteList.cs` and one marked block in both `Strings*.resx`.
- No factory methods, commands, palette entries or settings. The App stage adds them.

## 9. Secrets and privacy

- No password or secret is read. Confidential identifiers are left out, and so are password columns of the list
  (section 3).
- Rule 1: pasted text, results and the basket are in memory only. No setting, recipe, file, log value or session-log
  entry. A loaded file is read, never copied. Results go when a new lookup starts, the window closes or the session ends.
- The clipboard gets data only on an explicit *Copy*, as with *Copy as…*.

## 10. Tests

**Core** (`tests/AdMng.Core.Tests/PasteList/`, `FakeDirectorySession`, Polish sample names): splitting (`;`, tabs, `\;`,
quotes, `Name <a@x>`, header word, repeats); table column and default column; password columns (also under a header
that is not detected); what was left out; every shape and every fixed choice; escaping
(`*`, `()`, `\`, diacritics); found, ambiguous, not found, other domain, computer `$`; types; a confidential
`employeeID`; separate searches for unindexed attributes; more than one batch; the one-by-one fallback; the candidate
cap; cancellation; basket (unique, order, limit, move of a parent, refresh, gone).

**Presentation** (`tests/AdMng.Presentation.Tests/PasteList/`): paste and file to rows; Stop; choose and add; copy not
found; session end; basket kept on a DC change and cleared on disconnect; changes followed; each hand-off gets the right
DNs and kinds after a refresh; localization and lifetime tests stay green.

**Only a real Windows domain can confirm:**

- Speed for thousands of entries, above all for an unindexed attribute.
- Which text AD treats as equal (spaces, hyphens, Polish letters).
- A delegated account: unreadable attributes give *not found* or empty fields.
- What Excel and the Outlook *To* field really put on the clipboard.

## 11. Work split

1. **Core:** sections 3–7 (the logic), with the Core tests.
2. **Presentation:** section 8, with the Presentation tests. Depends on part 1. No change in `src/AdMng.App`.

## 12. Decisions for the owner

1. Which attribute holds the employee number: only `employeeID`, or also `employeeNumber` or a custom one? Now:
   `employeeID` only.
2. Do lists hold people from other domains of the forest? They could be shown (global catalog), but not edited from this
   window. Now: the window's domain only.
3. For the App stage: the basket as its own window, or as a panel of the main window? Proposed: its own window.

## 13. App stage (as built)

- Two modeless windows, one of each per connection window (`ToolWindows.PasteList.cs`): `PasteListWindow` and
  `BasketWindow` (the basket as its own window, question 3), opened from *Tools* and the palette (`tools.pasteList`,
  `tools.basket`; no shortcuts). `IDialogService` got `ShowPasteListAsync` and `ShowBasketAsync`; the factory
  `CreatePasteList` and `CreateBasket` (the view models are not resolved from the scope: a transient would be kept by it).
- *Add to basket* (`object.addToBasket`) is in the list's context menu, the *Action* menu and the palette, and in the context
  menu of the *Find* results. The toast (status line in *Find*) counts what was added, already there, refused, gone and
  still loading (`BasketFeedback`). The command is off when the selection has no user, computer, group or contact, and the
  disabled menu item says so. "Still loading" counts the "Loading…" rows in the view's selection (`Selection` leaves them
  out); the results of *Find* are never a virtual list.
- The basket's *E-mail addresses* button (`ShowMailAddressesCommand`) opens the mail addresses window with the users,
  groups and contacts read again (`PrepareMailAddressesAsync`).
- UI tests: `PasteListWindowTests`; the smoke test renders both windows disconnected.

