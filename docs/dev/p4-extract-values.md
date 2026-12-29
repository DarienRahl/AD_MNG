# Phase 4 – extract values from many objects (stage 1, design)

Product text (Polish): `README.pl.md`, phase 4, bullet *Wyciąganie wartości z całego OU (z podfolderami)*; English:
`README.md`, *Extracting values from an entire OU*. This note designs the **first stage** and names the contracts.
It is binding for the two implementers (section 9). No code here.

## 1. Stage 1: what it does, what it leaves out

**Does** (Core and Presentation, tested, nothing visible yet):

- Sources: a container (the OU alone or with all sub-OUs), a saved view, the members of a group (nested by default,
  direct on request), a list of objects (the selection of a list). A search result list is a query (base, scope,
  filter); Core takes it too, so it needs no new type later.
- Object types: users, computers, groups, contacts (one or several).
- Conditions: enabled accounts only (on by default), quick filters, saved filters of the filter builder.
- Columns: schema attributes, `DOMAIN\logon`, DN, canonical path; suggestions; several columns.
- Empty and repeated values are skipped and counted. A multi-valued attribute: one row per value, or all values joined.
- Formats with a live preview: `; ` list, one per line, comma list, own separator, batches of N, tab table (with or
  without headers), CSV (comma or semicolon, optional DN or `sAMAccountName` key column).
- Destination: clipboard, or a file the operator chooses.
- Recipes: save, apply, delete, by name.
- One session-log entry per copy or save.

**Leaves for later:** the App window, menus, tree and list context menus, palette entry, settings card and UI tests;
*open as object list*, *pass to bulk editing*, recipients of U1 / U5 messages (the result keeps every object's DN in
memory, so these can be added); export and import of recipes; a PowerShell command; members of other domains of the
forest (global catalog); removing the `smtp:` prefix of `proxyAddresses`; `.xlsx` output.

No `docs/releases/NEXT.md` paragraph and no product docs in this stage: the user sees nothing yet.

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| Filters and DNs | `AdMng.Core.Ldap.LdapFilter`, `DistinguishedName` |
| Type filters | `ObjectKind.ToLdapFilter()` (`AdMng.Core/Model/ObjectKind.cs`) |
| Quick filters, days | `QuickFilters`, `QuickFilterDays` (`Presentation/Lists/QuickFilters.cs`) |
| Saved filters | `FilterLibrary`, `SavedFilterPlan` (server part and client checks), `FilterContext` |
| Saved view to query | `SavedView.ResolveBaseDn`; the order of steps of `AccountReviewViewModel.ResolveScopeAsync` |
| Group members | `AccountReviewQuery.GroupMembersFilter` (nested + `primaryGroupID`); moves to Core (4.0) |
| Objects by DN | `DistinguishedNameBatch` (100 DNs per search) |
| All values of a large attribute | the logic of `DirectoryLookup.AllValuesAsync` (ranged retrieval) |
| Value text | `IAttributeFormatter` (dates, flags, GUID, SID), as list columns |
| Secrets | `SecretAttributes.IsSecret` |
| CSV | `ICsvCodec` (formula protection), `CsvFiles.WriteAsync` and `DialogServices.CsvExport` |
| Tab text protection | `ListClipboardText.Cell`; moves to Core (4.0) |
| Stoppable write, delete the partial file | `PowerShellGridViewModel.ExportAsync` |
| Library pattern | `FilterLibrary` / `ViewLibrary` |
| Window base, status line | `WindowViewModelBase`, `PageStatus` |
| Pickers | `IDialogService.PickContainerAsync`, `PickObjectsAsync` |

## 3. Directory reads

All reads go through the window's session (one DC, rule 4). Nothing is written to the directory.

- **Attributes:** only those of the chosen columns, the client-check attributes of saved filters, `objectClass`
  when a client check needs it, and `sAMAccountName` (always: key column and `DOMAIN\logon`). The DN comes with every
  entry. `DOMAIN` is `SessionInfo.DomainNetBiosName`; without it the column is not offered.
- **Filter:** `AND(types, extra filter, source filter)`, every value through `LdapFilter`.
  - *Types:* OR of the chosen kinds' `ToLdapFilter()`. *Enabled only* adds "not `userAccountControl` bit 2" to the
    users and computers parts only. Groups and contacts have no account state and stay.
  - *Quick filters and saved filters:* as on the object lists. A quick filter for accounts (inactive) leaves no
    groups or contacts, as on a list.
  - *Container:* like the container list, `showInAdvancedViewOnly=TRUE` objects are left out unless *Advanced
    Features* is on.
  - *Saved view:* base, scope and filter of the view, plus its quick filters and saved filters.
  - *Group members:* search the default naming context for `memberOf` (nested: `LDAP_MATCHING_RULE_IN_CHAIN`) OR
    `primaryGroupID` = the group's RID (read `objectSid` of the group first). Members of other domains are not found;
    the window says so.
  - *Objects:* batched OR of `distinguishedName`, `AND` the types. Objects that are gone, outside the domain or of
    another type are counted as *not included* (the source's names, without repetitions, minus the objects read).
- **Paging:** paged search, page size `AppSettings.PageSize`. Objects are streamed (`IAsyncEnumerable`), the count is
  shown while reading, *Stop* cancels. A stopped or failed read gives **no** result (a half list must not be pasted).
- **Large values:** a `;range=` answer is completed with `GetAllValuesAsync`.
- **Memory only:** the result lives in the window's view model. It is dropped when the window closes, the session
  ends or a new read starts. Changing the format, the key column or a multi-value option does not read again.
  Changing source, types, conditions or columns marks the result as outdated and needs a new read.

## 4. Core contracts – `AdMng.Core/Extraction/`

| Type | Content |
|---|---|
| `ExtractionObjectTypes` | flags: Users, Computers, Groups, Contacts |
| `ExtractionSource` | `Query(baseDn, scope)`, `GroupMembers(groupDn, nested)`, `Objects(dns)` |
| `ExtractionColumnKind`, `ExtractionColumn` | Attribute, DomainLogon, DistinguishedName, CanonicalPath; attribute name; `MultivalueMode` (EachValue, Joined) |
| `ExtractionKeyColumn` | None, DistinguishedName, SamAccountName |
| `ExtractionRequest` | source, types, enabled only, extra filter, client check (delegate) and its attributes, columns, page size |
| `ExtractionAttributes` | `IsAvailable(name, schema)`, suggested columns for the types |
| `ExtractionReader` | `ReadAsync(reader, request, formatter, culture, token)` to `IAsyncEnumerable<ExtractedObject>` |
| `ExtractedObject` | DN, `sAMAccountName` and, per column, the list of formatted values |
| `ExtractionTableBuilder`, `ExtractionTable` | objects, columns and key column to rows (DN + cells) and `ExtractionCounts` (objects, rows, without value, repeated); `Build(objects, columns, key, culture, keepOrder)` |
| `ExtractionFormat` | kind (SemicolonList, Lines, CommaList, CustomList, Table, Csv), own separator, batch size (0 = none), headers, CSV delimiter |
| `ExtractionText` | `Supports(table, format)`, clipboard parts (`PartCount`, `Part`, one per batch), file writer (stoppable), preview, count of values that contain the separator |

### 4.0 Two small moves into Core (no behaviour change)

- `AdMng.Core.Ldap.GroupMemberFilter` (nested or direct, plus primary group). `AccountReviewQuery.GroupMembersFilter`
  calls it.
- `AdMng.Core.Csv.SpreadsheetText.Cell` (tabs and line breaks to spaces, apostrophe before `= + - @` except
  numbers and phone numbers). `ListClipboardText.Cell` calls it.

### 4.1 Rules of the table builder

- A column is *available* when the schema defines the attribute (only then is its confidentiality known; "*", OIDs and
  names with options are refused), it is not secret (`SecretAttributes.IsSecret`, with the schema) and not binary,
  except `objectGUID` and `objectSid`. The reader **throws** for an unavailable column before any search, so a
  hand-edited recipe cannot read it; it also throws for `DOMAIN\logon` without a NetBIOS domain name.
- Only one column can be *EachValue* (no cartesian products; the builder throws for two). The others are joined with
  `; `.
- A row whose value columns are all empty is skipped and counted. The key column does not count as a value.
- A row equal to an earlier one in **all** cells (key included), ignoring case, is skipped and counted. With a DN key
  nothing is repeated, as expected.
- The key column, when chosen, is the first column of the output. Contacts have no `sAMAccountName`; their key cell
  is empty then (the DN key works for all).
- Rows are sorted by the first value column with the regional culture. The *Objects* source keeps the selection order.

### 4.2 Rules of the formats

- List kinds (`; `, lines, comma, own separator) need exactly one value column and no key. Table and CSV take any.
  The own separator must not be empty (`ExtractionText.Supports`).
- Every cell goes through `SpreadsheetText.Cell`; CSV uses `ICsvCodec.Write` with `protectFormulas: true`, the same
  as the list export. So a phone number stays unchanged in the lists and tables, and gets the apostrophe in CSV that
  the program's import removes again.
- Headers: table = the names shown in the window; CSV = LDAP names (`distinguishedName`, `sAMAccountName`,
  `canonicalName`, `domainLogon` for `DOMAIN\logon`), so the program's CSV import maps them.
- A batch is N rows. The clipboard gets one batch at a time (*copy part k of n*), each table or CSV part with the
  header line when on. A file gets all batches, with an empty line between list batches; table and CSV files ignore
  batches. A file ends with a line break, a clipboard part does not.
- Values that contain the separator are counted and reported (`;` for `; `, `,` for `, `, the own separator without
  the spaces around it). They are not changed.
- The preview is the start of the text that would be copied (at most 20 lines, long lines cut). The whole text is
  built only for *Copy* or *Save*, off the UI thread.

## 5. Presentation contracts – `AdMng.Presentation/Extraction/`

| Type | Content |
|---|---|
| `ExtractionRecipe`, `ExtractionRecipeSource` | name, id, source (container / saved view / group / selection), portable DN (`{domain}`) or view id, scope, nested, types, enabled only, quick filter kinds, saved filter ids, columns, key, format |
| `ExtractionSettings` (in `Settings/`) | `AppSettings.Extraction.Recipes`, at most 200, repaired by `Normalize`; a recipe that cannot be read (a name of a later version) is left out when the file is read, the rest of the file stays |
| `ExtractionRecipeLibrary` | singleton: list, find, save, delete, `Changed` |
| `ExtractionRequestFactory` | choices to `ExtractionRequest`; says when a view or filter no longer exists |
| `ExtractValuesStart` | how the window is opened (preset source: container DN, view id, group DN, selected DNs) |
| `ExtractValuesViewModel` | `WindowViewModelBase`, `IHasPageStatus`: choices, preview, counters; Read, Copy, CopyPart, SaveFile, SaveRecipe, ApplyRecipe, DeleteRecipe, PickContainer, PickGroup |
| `ExtractionColumnViewModel` | one chosen column (name, header, multi-value) |
| `AddAdMngExtraction()` | registers the library (singleton) and the view model (transient); called by `AddAdMngPresentation` |

- **Recipes never hold values.** A *selection* recipe stores no DNs: it runs on the selection of that moment. The
  quick filter day counts come from the settings of the moment, as for saved views. A recipe whose view or saved
  filter is gone refuses to run (dropping a condition would widen the result). `FilterLibrary` is not changed.
- **Settings catalog:** add `extraction.recipes` to `SettingsCatalog.InternalState` (kind Library). No card. Libraries
  are not part of the settings export.
- **File:** the dialog's default name follows `ListExportSnapshot.SuggestFileName`; `.csv` or `.txt`; CSV encoding and
  default delimiter from the settings; `.txt` and tab files are UTF-8 with BOM. *Stop* deletes the partial file.
- **Session log:** after a successful copy or save: action `ExtractValues`, the domain naming context as DN (as the other
  entries that are not about one object), *attribute* = the column names, *new value* = object count, value count and
  format. No values, object DNs, recipe name or file path. `SessionLogViewModel` localizes the action. The value count
  is the number of non-empty value cells (key column left out) of the rows that went to the clipboard or the file.
- **Copy:** *Copy* puts the whole result on the clipboard in one piece, whatever the batch size; *Copy part* puts the
  next batch and is offered when there is more than one.
- **Outdated result:** the table and preview stay (also when the format or the key column changes), *Copy* and *Save*
  are off and the status line says to read again. Returning to the choices that were read makes the result current.
  A saved view or filter changed in another window outdates the result too.
- **Window presets:** opened from a selection, all four object types are on and *enabled only* is off (the operator picked
  those objects). A missing saved filter of a recipe stays listed as selected, and a read is refused until the operator
  unticks it.
- **Disabled accounts:** a saved view whose quick filters include *Disabled* turns *enabled only* off (both together
  read nothing) and on again with another source, unless the operator set it in between. Any other read that finds
  nothing while only enabled accounts were read says so in the preview.
- **While a read or a save runs**, messages about choices and recipes (duplicate or unavailable column, recipe saved or
  refused) are toasts: the status line belongs to the operation, and showing a message there would end it.
- **Strings:** `L.Extraction.cs` and one marked block in both `Strings*.resx`.

## 6. Secrets and privacy

- Secret and confidential attributes are unavailable: not offered, and refused by the reader (stricter than the list,
  which asks before exporting them).
- Rule 1: directory values go only to the clipboard or to the file the operator chose. Settings hold recipes only
  (names, DNs, filters, attribute names). Diagnostic logs hold no values and no DNs.
- `ToString()` of every Core and view model type that holds values prints counts only.
- A list of personal data for a whole OU is created on purpose by the operator. The clipboard behaves as for *Copy
  as…* (see decision 1).

## 7. Tests

**Core** (`tests/AdMng.Core.Tests/Extraction/`, with `FakeDirectorySession` and Polish sample names): type and
enabled-only filters; group filter nested, direct and primary group; DN escaping (commas, `()*`, diacritics);
OneLevel and Subtree; selection order and *not included*; more objects than a page; ranged values; secret and binary
columns refused; client check; cancellation; table rules of 4.1; every format of 4.2, batches, headers, CSV read back
with `CsvCodec`, formula protection, phone numbers unchanged.

**Presentation** (`tests/AdMng.Presentation.Tests/Extraction/`): every source builds the right request; secrets are not
offered; preview changes without a new read; copy all and copy part; saved file content and BOM; stop; session end;
session-log entry without values or DNs; recipe round trip (portable DN, no selection DNs, missing view or filter
refuses); settings catalog, settings and localization tests stay green.

## 8. What only a real Windows domain can confirm

- Speed of nested group searches on large and deeply nested groups, and *Domain Users* through `primaryGroupID`.
- A subtree read of tens of thousands of objects with paging.
- A delegated account: unreadable attributes come back empty and are counted as *without value*.
- Pasting the `; ` list and batches into Outlook *To* and Teams; Excel opening the CSV with Polish settings.
- Clipboard behaviour for very large lists.

## 9. Work split

1. **Core:** section 4 and the two moves, with the Core tests. Also run the Presentation tests that cover
   `ListClipboardText` and the account review.
2. **Presentation:** section 5, with the Presentation tests. Depends on part 1. No change in `src/AdMng.App`.

## 10. Decisions for the owner

1. Should the extracted list be kept out of the Windows clipboard history and cloud clipboard? Now: no, as *Copy
   as…*.
2. Are there groups with members from other domains of the forest that must be listed? Now: only the window's domain,
   and the window says so.

## 11. App views (as built)

**Window** `AdMng.App/Views/ExtractValuesWindow` (modeless, one window per call, registered with `AddWindow`, opened by
`DialogService.ShowExtractValuesAsync` with an `ExtractValuesStart`). Left: recipes, source (the fields of the chosen
kind only), object types, conditions, columns (suggestion buttons, an editable list of the schema's attributes, the
chosen columns with *One row per value*, order and remove). Right: format settings (the separator, CSV delimiter and
header options only for the formats that have them), key column, batch size, the format notes, the counts and the
preview. One status line; *Read* and *Save to file* are action buttons (`IsReading`, `IsSaving` of the view model were
added for them). The attribute list is sorted by LDAP name and shows it first, so that typing a whole name completes to
it. Combo boxes bound to values that cannot be null use `KeepValueOnNullConverter`, and the view model raises the
chosen values again when it replaces the items.

**Entry points** `ShellViewModel.ExtractValuesCommand` (`object.extractValues`, no shortcut; enabled while connected)
and `ExtractMemberValuesCommand` (`object.extractMemberValues`; one group selected). The tree passes the DN of a
container or the node of a saved view; menus and palette take the selection of the list (one container stands for
itself; rows of a virtual list still loading are left out, said in a warning), else the saved view shown, else the
current container. The selection is in list order. Menus: the list's context menu and *Action* after *Copy as*; the
context menus of containers and saved views in the tree. There is no settings card (the design has none) and no entry in
the Find window.

**Tests** `tests/AdMng.Presentation.Tests/Extraction/ExtractValuesCommandTests` (sources of the entry points),
`tests/AdMng.App.UiTests/ExtractValuesWindowTests` (read, preview, formats, batches, copy, file, recipes, language
switch, entry points) and the smoke test (the window of a disconnected connection).
