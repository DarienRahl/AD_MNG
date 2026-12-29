# Phase 3 – spreadsheet editor over selected objects (stage 1, design)

Product text: `README.pl.md`, phase 3, *Edytor arkuszowy (jak Excel) nad wynikami listy: wklejanie z Excela, wypełnianie
w dół, zmiany trafiają do podglądu*; `README.md`, *Spreadsheet editor (like Excel) over list results*. This note designs
the first stage. It is binding for the three parts of section 13. No code here.

## 1. Stage 1: what it does, what it leaves out

**Does:**

- The selected objects of a list become rows. Chosen attributes become editable columns.
- Edit a cell, paste a block from Excel, fill down, clear, revert, undo and redo in the grid. Copy cells to Excel.
- Changed, invalid and conflicted cells are marked.
- *Next* builds one change plan from the changed cells. The preview is the only way to write. It executes and undoes.
- A value changed in the directory after it was read is a conflict. It is never overwritten without a decision.

**Leaves for later:** attributes with DN syntax (manager), numbers, dates, flags, countries, multi-valued attributes;
opening a whole container, a group or the basket; adding or removing rows; sorting and filtering rows; matching pasted
rows by a key column; export of the sheet to a file; remembering the chosen columns.

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| Read the selected DNs in batches, in list order | `ExtractionReader.ObjectsAsync` with `ExtractionSource.Objects` (internal, same assembly) |
| Read again by `objectGUID` | `LdapFilter.EqualGuid` batches, as `BasketReader.RefreshAsync` |
| Attribute facts | `ISchemaCatalog`, `SecretAttributes.IsSecret` |
| Friendly names, attribute picker items | `localizer.AttributeName`, `AttributeOption` |
| Clipboard text | `IClipboardService.ReadTable()`, `SetText` |
| Excel's tab-separated text | `Core/Batch/Creation/SpreadsheetText.SplitTsv`, `CellText` (normalize, error values, scientific notation) |
| Safe copy | `Core/Csv/SpreadsheetText.Cell`, `CsvCodec.RemoveFormulaProtection` |
| Value checks | `PlanValidation.NormalizeValue`, `ValidateValue` |
| One value per object into a plan | the pattern of `ValueAssignmentPlanner` (it names this editor): `PlanningContext`, `ObjectKeyResolver`, `ObjectPlanDraft`, `PlanValidation` |
| Preview, execution, results, undo, PowerShell | `ChangePlanPreviewViewModel` inside the window (as the mail addresses window), `ChangePlanPreviewBody` |
| When to ask for a typed confirmation | `ChangePlanRisk.NeedsTypedConfirmation` |
| Grid with columns built from the view model | `BulkSourceView` / `BulkCheckView` code-behind |

`ValueAssignmentPlanner` is not reused as it is: it takes one attribute, cannot clear, and does not know the value the
operator saw.

## 3. Rows and columns

**Rows.** Users (`inetOrgPerson` included), computers, groups and contacts of the selection. Managed service accounts
count as computers, as in the object lists and the value extraction. Other objects are left out and counted. At most
5,000 rows: the first 5,000 names of the selection are read and the window says so.

**Identity.** The first column is the object's name. It is frozen and read-only.

**Columns.** An attribute can be a column when all of these hold:

- the schema defines it, and it is not secret or confidential (`SecretAttributes.IsSecret`: passwords, LAPS, BitLocker);
- it is writable (not system-only, not constructed, not a back link);
- it is single-valued. One exception: `description` (multi-valued in the schema, single on accounts and groups);
- its syntax is a string (Unicode, case-ignore, case-exact, printable, IA5, numeric) or Boolean;
- it is not in this list: `cn`, `name`, `ou`, `dc`, `distinguishedName`, `objectClass`, `dNSHostName`, `c`, `co`,
  `legacyExchangeDN`.

The picker offers the attributes allowed for the classes of the rows. At most 20 columns.
Default columns, where offered: `displayName`, `title`, `department`, `company`, `telephoneNumber`,
`physicalDeliveryOfficeName`, `description`.

**Read-only cells** (with the reason as tool tip): the schema does not allow the attribute for the row's classes; the
object holds more than one value; `sAMAccountName` of a computer; the object was not returned when the column was added
(it is gone, so nothing is known).

## 4. Reading, and what stays in memory

- All reads use the window's session: one DC (rule 4).
- Attributes read: `objectGUID`, `objectClass`, `name` and the columns. Nothing else. The first read asks for the default
  columns the schema allows as columns at all (the classes of the rows are known only afterwards); the columns shown are
  those the rows' classes offer.
- First read: by DN in batches of 100, filtered to the four types. It streams, shows progress and has Stop.
  A stopped or failed first read shows no sheet.
- A new column reads only that attribute, by `objectGUID` in batches of 50. Other values and edits stay.
- *Reload* (F5) reads all columns again, by `objectGUID` (renamed and moved objects are found). A row that is gone leaves
  the sheet and is counted. A stopped or failed reload changes nothing.
- Kept: values as read, values as edited, the undo history. Only in the window. Freed when it closes.
- Nothing is written to disk, settings or logs. The column choice is not remembered.
- `ToString()` of every type that holds values or DNs gives counts only.

## 5. The grid

Every edit goes through the Core document (section 8). One command is one undo step (at most 100 steps).

- **Typing.** The value is taken as typed, with the ends trimmed. An unchanged editor changes nothing. Empty means
  *clear the attribute*. Boolean cells accept TRUE/FALSE, 1/0 and PRAWDA/FAŁSZ.
- **Paste (Ctrl+V).**
  - Text only, split with Excel's quoting rule. Each cell is normalized and the export apostrophe is removed.
  - One copied cell and several selected cells: the value goes into all of them.
  - Otherwise the block starts at the top left of the selection. Paste adds no rows and no columns; the rest is counted.
  - **Blank pasted cells change nothing.** Clearing is explicit (Delete). This matches the CSV import default.
  - A block that starts in the name column must repeat the names of those rows. If one differs, **nothing** is pasted.
    This stops a list sorted in Excel from landing on the wrong objects.
  - Skipped and counted: read-only cells, Excel error values (`#N/D!`), cells over the length limit (the schema's, and
    for `sAMAccountName` of an account the 20 characters of the SAM).
  - Scientific notation (`4,8E+10`) is pasted, marked and counted.
  - A pasted value equal to the copy form of the current value (see *Copy*) keeps the current value, so a copied and
    pasted-back block does not flatten line breaks or add apostrophes.
- **Fill down (Ctrl+D).** In each selected column the top selected cell fills the other selected cells. A column whose top
  cell cannot hold a value of its own (not allowed, several values, not read) is left as it is; it would otherwise clear
  the cells below.
- **Clear (Delete)** empties the selected cells. **Revert** puts back the value as read.
- **Undo / redo (Ctrl+Z, Ctrl+Y)** change only the sheet, never the directory.
- **Copy (Ctrl+C).** The rectangle around the selection, tab-separated, each cell through
  `Csv/SpreadsheetText.Cell` (formula protection; line breaks become spaces).
- **Marks.** *Changed* (differs from the value read), *invalid* (length, syntax, Boolean), *conflict* (section 6),
  *check* (scientific notation). Each has a tool tip with the value as read or the reason. Never colour alone.

## 6. Conflicts

Two checks, both needed:

1. **Read → plan.** The planner reads each changed attribute again. If it differs from the value the sheet read, and is
   not already the new value, the object gets the error `Changed` and is skipped.
2. **Plan → execution.** The existing compare-and-swap of the executor.

*Reload* resolves a conflict. It keeps the edits and takes the fresh values as *read*. An edited cell whose value in the
directory changed, and is not the edited value, is marked **conflict**. The operator chooses *Keep my value* or *Revert*
(take the directory value). *Next* is disabled while a conflict is left. The status line counts them.

The mark stays until that decision: typing, pasting, filling or clearing over the cell changes the value but not the mark
(a value changed by someone else is never overwritten unasked). A value equal to the one in the directory ends the
conflict, because nothing is written. An edited cell that became read-only in the reload (several values now) is a
conflict that only *Revert* resolves.

## 7. Writing (rule 5)

- Only changed cells are sent. An object without changed cells is not in the plan.
- Each object: one `Modify` step with `Replace` or `Clear` changes, old values as read by the planner. No other action.
- Checks of the planner: the column rules again (an attribute that may not be a column throws), `sAMAccountName` of a
  computer (`ReadOnlyAttribute`), schema, permissions, mandatory attributes, uniqueness of `sAMAccountName`,
  `userPrincipalName` and `mail` in the domain. With a changed `mailNickname` or `targetAddress` column the address checks
  of [p3-exchange-attributes.md](p3-exchange-attributes.md) 4 run too and cover `mail`.
- The preview runs with `ExecuteByEnter = false`. A typed confirmation (the number of objects) is asked when
  `ChangePlanRisk.NeedsTypedConfirmation` says so.
- Preview note when `mail` changes: `proxyAddresses` are not changed (use *E-mail addresses…*).
- *Back* returns to the sheet. After an execution or an undo it reloads first: written cells become clean, failed cells
  stay changed. A reload clears the grid's undo history.
- Closing with unwritten changes asks first.

## 8. Core

`AdMng.Core/Sheets/` (the folders and namespaces of this feature are `Sheets`: a namespace `AdMng.Core.Sheet` would hide
the test helper `Sheet(…)` of the contact import tests):

| Type | Content |
|---|---|
| `SheetAttributes` | the column rules, the offered names for a set of classes, the defaults, limits, applicability of a cell |
| `SheetObject` | `objectGUID`, DN, name, kind, classes, values of the asked attributes |
| `SheetReader` | `ReadAsync(reader, dns, attributes, ct)` and `ReadAgainAsync(reader, ids, attributes, ct)`, both streaming |
| `SheetDocument` | rows × columns: value read, value now, state; `Set`, `Paste`, `FillDown`, `Clear`, `Revert`, `KeepMine`, `Undo`, `Redo`, `CopyText`, `AddColumn`, `RemoveColumn`, `Rebase` (reload), `ToPlanRequest`; per cell `Text`, `ReadText`, `State`, `ReadOnlyReason`, `Issue` (why invalid); `Counts()` |
| `SheetCellRef`, `SheetCellState`, `SheetPasteResult` | a cell position (column -1 is the name column); flags; the cells written and counts of what was skipped |
| `SheetReadOnlyReason`, `SheetCounts` | why a cell cannot be edited; changed cells and objects, invalid, conflicts, to check |

Every editing operation returns the cells it changed, so the window updates those only.

`AdMng.Core/Batch/SheetPlanner.cs`: `ISheetPlanner.PlanAsync(session, SheetPlanRequest, options, progress, ct)` with
`SheetPlanRequest(Objects)`, `SheetObjectEdit(ObjectGuid, DistinguishedName, Row, Cells)`,
`SheetCellEdit(Attribute, Expected, Value)` (`null` = no value); the request has the plan's `Title`. Objects are resolved by
`objectGUID`. An attribute that may not be a column, or one edited twice for an object, throws before anything is read.

No UI types. No new issue codes (`Changed`, `NotFound` and `ReadOnlyAttribute` exist).

## 9. Presentation – `AdMng.Presentation/Sheets/`

| Type | Content |
|---|---|
| `SheetStart` | the selected DNs, in list order |
| `SheetEditorViewModel` | `WindowViewModelBase`, `IHasPageStatus`; steps *Sheet* and *Preview*; `Rows`, `Columns`, `AttributeChoices`; commands: add and remove column, reload, stop, paste, copy, fill down, clear, revert, keep mine, undo, redo, next, back, cancel. Cell commands take `IReadOnlyList<SheetCellRef>` |
| `SheetRowViewModel`, `SheetCellViewModel`, `SheetColumnViewModel` | name, `Cells[i]` (text, edit text, changed, invalid, conflict, check, read-only, tool tip), header |

- `ISheetPlanner` is registered like `IValueAssignmentPlanner`; `BatchEngines.Sheet` carries it, so the window takes
  `(DialogServices, BatchEngines, SheetStart)`.
- A cell view model holds its position only and reads the `SheetDocument`; typing sets `EditText`. A row or column change
  gives the row a new `Cells` list (`Columns` is replaced too: the view rebuilds its columns on that).
- The cell commands take an `IReadOnlyList<SheetCellRef>` (the name column is `-1`); cells that are not in the sheet any
  more are left out, and an empty list says *Select the cells first*. `RemoveColumnCommand` takes the
  `SheetColumnViewModel`, `SelectedAttribute` is the LDAP name picked in `AttributeChoices`.
- While a cell editor is open the view sets `IsCellBeingEdited`: *Next* stays on, as the typed value is not in the sheet
  yet; it plans nothing without a change.
- *Back* after an execution reads the sheet again. Closing asks about the changed cells that were not written; what the
  preview's executions wrote and did not undo counts as written. The preview's execution does not go on without the
  window, so closing during it offers *Stop and close* or *Don't close*.
- One status line: reading with progress and Stop; counts (rows, changed cells and objects, invalid, conflicts, left
  out); what a paste did. While the preview is shown, the line is the preview's.
- Removing a column with changes asks first. It clears the undo history.
- When the session ends the window neither reads nor plans.
- A language change rebuilds headers, choices and texts; values and marks stay.
- Strings: `Sheet.*` keys (`Localization/L.Sheet.cs`), en and pl, in one block before `</root>` between
  `<!-- Roadmap phase 3 – sheet editor : begin -->` and `: end -->`.

## 10. App and entry points

- Command `object.sheetEditor`, *Edytuj w arkuszu…* / *Edit in sheet…*: *Action* menu, list context menu and palette,
  directly **before** `object.batchEdit` (tests assert that `object.assignCards` follows `batchEdit`). No shortcut.
- Enabled when connected and the selection holds a user, computer, group or contact. Rows still loading are left out with
  a warning.
- `ShellViewModel.Sheet.cs`, `IDialogService.ShowSheetEditorAsync`, `IDialogViewModelFactory.CreateSheetEditor`,
  `DialogService` (modal window), `AddWindow<SheetEditorViewModel, SheetEditorWindow>()`, the test dialog doubles.
- `Views/SheetEditorWindow.xaml`:
  - toolbar (paste, fill down, clear, revert, keep mine, undo, redo, reload) and the column picker with *Add* and
    *Remove column*;
  - a `DataGrid`: row and column virtualization, cell selection, frozen name column, no sorting, text columns built in
    code-behind and bound to `Cells[i]`, so typing starts an edit; the editor does not open in a read-only cell;
  - marks as cell style triggers, with an icon or weight besides colour;
  - the same commands in a context menu; Ctrl+V, Ctrl+C, Ctrl+D, Delete, Ctrl+Z, Ctrl+Y, F5 (a cell in edit mode keeps
    its own keys);
  - step *Preview*: `ChangePlanPreviewBody`, *Back*.
- A smoke test entry opens the window.

## 11. Privacy and safety: what must never happen

- A value, DN or name in a file, the settings, a diagnostic log or a `ToString()`.
- A secret, confidential or password attribute read, shown or offered as a column.
- A write without the preview, or to another session or DC.
- A value changed by someone else overwritten without *Keep my value*.
- An unchanged cell written.
- A sorted or shifted paste applied through the name column.
- A formula copied to Excel unprotected.

## 12. Tests and what only a real domain can confirm

- Core (fake directory): the column rules; read order, types, limits; every grid operation and its undo; each paste rule;
  reload and conflict states; the planner (no-op, clear, conflict, already applied, deleted object, renamed object,
  uniqueness, secret refused); execution and rollback through `BatchExecutor`.
- Presentation: load, Stop, failed read; commands and marks; *Next* and *Back*; reload after execution; close question;
  session end; language change; nothing in settings.
- UI (Windows CI only): the window opens without binding errors; columns follow the view model; paste through a test
  clipboard; a changed cell is marked; the preview step; menu items and their place; 5,000 rows stay virtualized.

Only a Windows domain can confirm: the DC's checks (permissions, lengths, `sAMAccountName` rules, Exchange attributes);
the error a Windows DC returns for a compare-and-swap on a changed value; reading 5,000 rows. Only a person at a screen
can confirm: the clipboard of the operator's Excel, typing and selection in the grid, the look of the marks.

## 13. Three parts

1. **Core with tests:** section 8, `tests/AdMng.Core.Tests/Sheets/`.
2. **Presentation with tests:** section 9 (view models, strings, planner registration),
   `tests/AdMng.Presentation.Tests/Sheets/`. No entry point yet, so the solution builds.
3. **App and documents:** section 10 (entry points with their Presentation tests, views, registration, smoke and UI
   tests); `docs/SHEET.md` and `docs/en/SHEET.md` (matching headings); README rows and phase 3 status in both languages;
   `## Nowe: edytor arkuszowy` in `docs/releases/NEXT.md` before `## Sternik Watchdog`, with a paragraph in the English
   summary; the *As built* chapter here.

## 14. Questions for the owner

Each has a default that stage 1 takes.

| Question | Default |
|---|---|
| Should a blank pasted cell clear the value, as in Excel? | No. Clearing is Delete |
| Are manager, account expiry or country needed as columns at once? | No. Text and Boolean only |
| Should the program remember the chosen columns (attribute names only)? | No |
| Is a required decision for every conflict right? | Yes |
| Should the sheet save to a CSV file? | No. Copy to Excel only |

## 15. As built (part 3)

**Entry points.** `ShellViewModel.Sheet.cs`: `object.sheetEditor` (*Edit in sheet…* / *Edytuj w arkuszu…*), no shortcut,
directly before `object.batchEdit` in the *Action* menu, the list's context menu and the palette, with a disabled reason
(*Select users, computers, groups or contacts*). Rows still loading are left out with the warning `Sheet.SkippedLoading`.
`IDialogService.ShowSheetEditorAsync` (modal), `IDialogViewModelFactory.CreateSheetEditor`,
`AddWindow<SheetEditorViewModel, SheetEditorWindow>()`, the dialog doubles of both test projects and the smoke test.

**The window** (`Views/SheetEditorWindow.xaml`):

- One text column per column of the view model, built in code-behind and bound to `Cells[i].EditText` (committed when the
  cell is left); the name column is frozen. The cell VM of a value cell is also the attached property
  `SheetEditorWindow.Cell`, which the triggers of the cell style read.
- Marks: a glyph and a font weight per mark (pencil = changed, question mark = check, error = invalid, warning =
  conflict), with a tint; read-only cells are grey. The tool tip is also the automation help text.
- `BeginningEdit` cancels in a read-only cell. Row headers are the row numbers.
- Toolbar and context menu: WPF raises `Click` before it runs a command, so the handlers commit an open editor first and
  set the selected cells as the parameter of the cell commands. *Remove column* takes the column of the current cell.
- Keys are handled by the window (`PreviewKeyDown`), so the grid's own copy and paste never run
  (`ClipboardCopyMode="None"`). They are left alone while a text box has the focus, and in the column picker except F5.
  Control with Alt (AltGr) is not a combination of the grid.
- A right click on a cell outside the selection selects it.
- A title bar close commits an open editor before the close question.
- The preview step hosts `ChangePlanPreviewBody` with *Back*, *Execute* and *Undo* in the footer, like the mail addresses
  window.

**Tests.** `tests/AdMng.Presentation.Tests/Sheets/SheetEditorEntryPointTests.cs` (the command and what opens the window);
`tests/AdMng.App.UiTests/SheetEditorWindowTests.cs` (columns, typing, paste, keys, conflict, plan and undo, columns and
language, right click, virtualization, menus). The UI tests compile here and run on Windows CI only; they have not been
run yet. Section 12 lists what only a domain or a person can confirm.
