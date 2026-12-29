**English** · [Polski](../SHEET.md)

# Spreadsheet editor in Sternik AD (phase 3)

The *Edit in a sheet* window shows the selected objects as rows and chosen attributes as columns that you edit like a
spreadsheet: type values, paste a block from Excel, fill down. The directory changes only through the change plan, with a
preview and *Undo*. Technical design: [docs/dev/p3-sheet-editor.md](../dev/p3-sheet-editor.md).

## 1. How to open it

With users, computers, groups or contacts selected in a list: the context menu or the *Action* menu, **Edit in sheet…**,
also the command palette (Ctrl+K). The command has no shortcut. Selected rows that the list is still loading are left
out with a warning. The window reads the objects from the domain controller of the window it was opened from.

## 2. Rows and columns

**Rows.** The users (also `inetOrgPerson`), computers, groups and contacts of the selection, in the order of the list.
Managed service accounts count as computers. Other objects are left out and counted in the status line. A sheet holds at
most 5,000 rows: the first 5,000 names of the selection are read and the window says so. The first column is the name of
the object: it is frozen and cannot be changed.

**Columns.** By default *Display name*, *Job Title*, *Department*, *Company*, *Telephone number*, *Office* and
*Description* – only those the schema allows for the kinds of objects in the sheet. Add another by choosing an
**Attribute** and pressing **Add column** (only that attribute is read); **Remove column** removes the column of the
current cell (it asks first when cells in it were changed) and clears the undo history. At most 20 columns.

A column can be a text or a Boolean (TRUE/FALSE) attribute with one value (exception: *Description*, which is multi-valued
in the schema but single on accounts and groups). A sheet has no read-only attributes, passwords, secret or confidential
attributes (LAPS and BitLocker included), nor `cn`, `name`, `ou`, `dc`, `distinguishedName`, `objectClass`,
`dNSHostName`, `c`, `co`, `legacyExchangeDN`.

**Read-only cells** (grey, with the reason in the tool tip): the kind of object has no such attribute, the object holds
several values, the logon name (`sAMAccountName`) of a computer, the object was not found when the column was added.

## 3. Editing in the grid

The keys act on the selected cells. While a cell is being edited they act in its text box, not on the sheet. The same
commands are on the bar above the grid and in the context menu.

| Action | How |
|---|---|
| Typing a value | start typing; Enter or Tab confirms, Esc drops it. Spaces at the ends are trimmed; an empty value clears the attribute. Boolean attributes also take 1/0 and PRAWDA/FAŁSZ |
| *Paste* | Ctrl+V |
| *Copy* | Ctrl+C |
| *Fill down* | Ctrl+D: in each selected column the top selected cell fills the others |
| *Clear* | Delete: clears the attribute |
| *Revert* | puts back the value as read |
| *Undo* and *Redo* | Ctrl+Z and Ctrl+Y: the sheet only (up to 100 steps), never the directory |
| *Reload* | F5 |

**Pasting from Excel.** Only text is pasted, split into cells as Excel does.

- One copied cell and several selected cells: the value goes into all of them. Otherwise the block starts at the top left
  of the selection. Pasting adds no rows and no columns; the rest is counted.
- **Blank pasted cells change nothing.** Delete clears.
- A block that starts in the name column must repeat the names of those rows. If one differs, **nothing** is pasted – so a
  list sorted in Excel cannot land on the wrong objects.
- Skipped and counted: read-only cells, Excel error values (`#N/D!`), values that are too long.
- Numbers in scientific notation (`4,8E+10`) are pasted and marked *to check*.

**Copying to Excel** gives the rectangle around the selection, protected against formulas; line breaks become spaces.
Cells copied and pasted back keep their original values.

## 4. Marks and conflicts

| Sign | The cell is |
|---|---|
| pencil | changed (differs from the value read) |
| question mark | changed, to check: it looks like scientific notation |
| error | holding an invalid value (length, syntax, TRUE/FALSE) |
| warning | in conflict: the value in the directory changed since it was read |

The tool tip of a cell shows the value as read or the reason. The status line counts the rows, changed cells and objects,
invalid values, conflicts and cells to check.

A **conflict** appears when, after *Reload*, an edited cell holds in the directory a value other than the one read before
(and other than the one typed). Choose **Keep my value** or **Revert** (takes the directory's value). *Next* stays off
while a conflict is left. Typing, pasting or filling does not remove the mark – somebody else's change is not overwritten
without asking. Objects deleted from the directory leave the sheet on a reload and are counted.

## 5. Writing: preview, execution and undo

**Next** reads the changed attributes once more and shows the change plan: one step per object, only with the changed
cells (the attribute is set or cleared). This is the only way to write.

- An object whose value changed in the directory since it was read has an error and is skipped; go back and use *Reload*.
- Checked: the schema, permissions, mandatory attributes, and the uniqueness of `sAMAccountName`, `userPrincipalName`
  and `mail` in the domain.
- A change in the `mailNickname` (alias) or `targetAddress` column also runs the
  [address checks](E-MAIL.md#71-a-taken-alias-or-address): a taken alias or address is an error, an alias Exchange would
  not take a warning; `mail` is then checked like an address, against `proxyAddresses` too and across the forest.
- A change of `mail` does not change `proxyAddresses` – for addresses use the [*E-mail addresses…* window](E-MAIL.md).
- With many objects (the threshold is in *Settings*) you type their number. Enter does not start the write.

**Execute** writes, **Undo** puts the previous values back. **Back** returns to the sheet: after an execution or an undo the
sheet is read again – written cells are clean, failed ones stay changed. Closing the window with changes that were not
written asks first.

## 6. Privacy

Values, names and DNs are only in the memory of the window and are gone when it closes. Nothing goes to disk, to the
settings or to the logs; the choice of columns is not remembered. The clipboard gets data only on *Copy*. The editor never
shows or reads passwords or secret attributes.

## 7. Limitations and pilot

- Only text and Boolean attributes are edited: no manager or other references to objects (DNs), numbers, dates, flags,
  countries or multi-valued attributes.
- The sheet does not open a whole container, a group or the basket, does not add or remove rows, does not sort, filter or
  match pasted rows by a key, and does not save to a file (use *Copy* for Excel).
- Verified with tests on a fake directory; and with UI tests on Windows.
  **Not yet tried on a Windows Server domain controller:** the controller's checks of permissions and value lengths, the
  rules of `sAMAccountName`, Exchange attributes, the error for a value changed during the write, reading 5,000 rows and
  pasting from Excel's clipboard on Windows.
