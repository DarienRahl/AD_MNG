**English** · [Polski](../EXTRACT-VALUES.md)

# Extracting values from many objects in Sternik AD (phase 4)

The *Extract values* window collects one or more values from many objects at once – for example the e-mail addresses of
a whole organizational unit with its sub-OUs – and gives them in a format ready to paste into Outlook, Teams or Excel,
or saves them to a file. It changes nothing in the directory. Technical design:
[docs/dev/p4-extract-values.md](../dev/p4-extract-values.md).

## 1. How to open the window

- in the tree: the context menu of an organizational unit, a container, the domain or a saved view – **Extract
  values...**;
- in a list: the context menu of the selection or *Action* – **Extract values...** (the selection is the source; one
  selected container stands for that container);
- on a group: the context menu or *Action* – **Extract values from members...**;
- the command palette (Ctrl+K): *Extract values...* and *Extract values from group members...*.

With nothing selected the source is the saved view shown, otherwise the current container (the one shown in the list or
selected in the tree, else the domain). Every call opens a window of its own; the source can be changed there. Selected
rows of a very large container that are still loading are not part of the selection – the program says so; then choose
the whole container as the source. When only such rows are selected, the command is not available.

## 2. Source, types and conditions

**From where:**

- **Organizational unit or container** – this container only, or this container and all sub-containers; without
  *Advanced Features* the objects shown only in that mode are left out, as on the list;
- **Saved view** – its base, scope, filter, quick filters and saved filters;
- **Members of a group** – by default those of nested groups too, with the accounts whose primary group it is; members
  from other domains of the forest are not listed;
- **Selected objects** – those selected when the window was opened, in the order of the list.

**Which objects:** users, computers, groups, contacts – one type or several.

**Conditions:** *Enabled accounts only* (on by default; off for a selection, because you picked those objects), the quick
filters of the lists (e.g. inactive) and the saved filters of the filter builder.

## 3. Columns

The most common values of the chosen types are buttons (e-mail address, UPN, logon name, `DOMAIN\logon`, display name,
phones, employee number, department; for computers the DNS name and operating system; DN and path). Any other attribute
of the schema is typed by its LDAP name or picked from the list. Confidential values (passwords, LAPS, BitLocker keys,
attributes the schema marks confidential) and binary ones (except `objectGUID` and `objectSid`) are not available.

The arrows change the order of the columns. A multi-valued attribute goes into one cell (values separated by `; `) or,
with *One row per value* ticked, into rows of its own (in one column only). Rows without a value and repeated rows
(ignoring case) are skipped, and the window says how many there were.

**Read** reads the objects from the window's domain controller. The status line shows the progress; *Cancel* stops the
read and keeps nothing. Changing the source, types, conditions or columns afterwards needs a new read – until then
nothing can be copied or saved.

## 4. Format and preview

The format and the key column can be changed after the read; the preview (the start of what would go to the clipboard)
follows at once.

| Format | Use |
|---|---|
| List separated with `; ` | the "To" field of Outlook and Teams |
| One per line | tickets, scripts |
| Comma separated list, or your own separator | other programs |
| Table for Excel (tabs) | pasting into a sheet, with or without column names |
| CSV (comma, semicolon or tab) | a file or an import; a key column (DN or `sAMAccountName`) can be added |

Lists need exactly one column and no key column. When values contain the separator, the window says how many; the values
are not changed. Values that start with `=`, `+`, `-`, `@` get an apostrophe (formula protection; in lists and tables
numbers and phone numbers are left as they are).

**Rows per batch** (for example under a recipient limit): *Copy* still gives everything at once, and *Copy part 1 of N*
gives the batches one after another. In a list file an empty line separates the batches; tables and CSV files are not
split.

## 5. Copying and saving to a file

*Copy* puts the result on the clipboard as *Copy as* does (Windows clipboard history may keep it). *Save to file...*
writes `.txt` (UTF-8) or `.csv` with the encoding of the settings and the separator chosen in the window (by default the
one of the settings); a stopped save deletes the incomplete file. The session log records the column names, the number of objects and values and the format only – no values, DNs or
file name.

## 6. Recipes

The choices (source, types, conditions, columns, format) can be saved as a recipe under a name and brought back with
*Apply*. A recipe holds only attribute names, the DN of a container or group in portable form and the ids of views and
filters – never a value of the directory. A recipe of a selection runs on the objects the window was opened with. When
the saved view or filter of a recipe no longer exists, the recipe reads nothing (the result would be wider than
meant).

## 7. Privacy

The result exists only in the window's memory: it is gone after closing, disconnecting and a new read. Only a file you
ask for and the recipes (without values) reach the disk.

## 8. Limitations and pilot

- Not there yet: opening the result as an object list, passing it to bulk editing, using it as recipients of messages and
  correspondence, export of recipes, `.xlsx` files, removing the `smtp:` prefix of `proxyAddresses`.
- Tested against a fake directory, not yet against a Windows Server domain controller; the interface tests on Windows
  are written but have not run yet. To be confirmed there: the speed on large and deeply nested groups, *Domain Users* (primary group), tens of
  thousands of objects, and pasting into Outlook and Excel.
