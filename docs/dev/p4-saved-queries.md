# Phase 4 – saved queries in the tree and ADUC query files (stage 1, design)

Product text: `README.pl.md`, phase 4, bullet *Kreator zapytań*: "zapisane zapytania jako foldery w drzewie, import
zapytań zapisanych w ADUC (XML)". English: `README.md`, *Query builder*. This note designs the **first stage** and names
the contracts for three implementers (section 9). No code here; chapter 11 says what was built.

## 1. Stage 1: what it does, what it leaves out

**Does:**

- A saved query is a saved view. No second store. A view can be placed in the tree node **Saved queries** (*Zapisane
  zapytania*), directly or in a folder. Folders can be nested.
- Folders: new, rename, move, delete. Queries: new, edit, rename, move, delete, move up and down.
- The editor is the existing one (live filter check, *Test* counts on the domain controller, *Stop*).
- A query opens as a list, like a view: streaming, *Stop*, quick filters, sort, columns, export and all list actions.
- Import and export of saved queries as XML, in the form of the *Saved Queries* files of `dsa.msc` (section 5, **not
  verified** against a real export).
- The existing JSON export and import of views (`AdMng.Views`) also carries the folders.

**Leaves for later:** drag and drop in the tree; F2 and Delete keys on tree nodes; editing the description; showing the
folder path in the view choosers of *Extract values*, *Account review*, *Computer review* and *Group sync*; reading ADUC
columns; a one-time import from the ADUC console file; queries shared by a team (track T).

## 2. Seams to reuse (do not invent new ones)

| Need | Existing code |
|---|---|
| A query (name, base, scope, filter, columns, chips, sort) | `SavedView` (`Presentation/Views/SavedView.cs`) |
| Store, JSON export and import | `ViewLibrary` |
| Editor with filter check and test | `SavedViewEditorViewModel`, `IDialogService.ShowSavedViewEditorAsync` |
| Opening as a list | `ViewNodeViewModel` → `ShellViewModel.OnNodeActivated` → `SavedView.ToLocation` → `ObjectListViewModel` |
| Filter check, DNs | `LdapFilter.Validate` / `Wrap`, `DistinguishedName`, `SavedView.ToPortableDn` |
| Tree | `NavigationTreeViewModel.RebuildViews`, `TreeNodeViewModel`, `TreeMenu` (App) |
| Hardened XML loading | `AdMng.Core.GroupPolicy.GpoXml.Load` (no DTD, no resolver, depth and size limits) |
| Files, confirmations | `IFileDialogService`, `IDialogService.ConfirmAsync` / `ShowErrorAsync`, `INotificationService` |

## 3. Data, reads and writes

- **Directory:** nothing new. Opening or testing a query is the paged search that saved views already do, on the
  window's domain controller, with the list's attributes. **No directory write, so no change plan** (rule 5 is not
  touched).
- **Settings:** `AppSettings.QueryFolders` (id, name, parent id) and `SavedView.QueryFolderId`. `null` = the view stays
  under *Views* as today. `"root"` = directly under *Saved queries*. Otherwise a folder id. Names, DNs and filters only
  (rule 1).
- An older program ignores both fields and drops them when it saves the settings. The queries stay as views.
- **Files, only when the operator asks:** the XML file (section 5) and the `AdMng.Views` JSON file. Both are read fully
  into memory with a 4 MiB limit and dropped after use.
- **Memory only:** the parsed import until it is confirmed or declined.
- **Repair on load** (`AppSettings.Normalize`): a folder with an unknown parent or in a cycle moves to the root; a view
  with an unknown folder id moves to `"root"`; an empty id means `null`. Nothing is deleted by a repair.
- Several connection windows share the settings. Every folder operation checks its rules again inside
  `ISettingsStore.UpdateAsync`.

## 4. Core contracts – `AdMng.Core/SavedQueries/` (part 1)

- `SavedQueryFolder(Id, Name, ParentId)`.
- `SavedQueryFolders` (pure): `RootId = "root"`; limits `MaxFolders = 500`, `MaxDepth = 8`, `MaxNameLength = 128`;
  `Repair`, `Children`, `Subtree`, `Path`, `Depth`, `CanMove` (not into itself or below, depth kept; names are not
  checked), `FindChild` (by name, case ignored), `CleanName` (control characters and what XML cannot hold removed,
  trimmed, cut). The limits of creating a folder are checked by the caller.
- Folder names are unique among siblings. Query names may repeat, as view names can today.
- `SavedQueryDefinition(Name, Description, BaseDn, Scope, Filter)` and `SavedQueryBranch(Name, Folders, Queries)`: the
  exchange tree. No Presentation types. `SavedQueryBranch.Flatten(levels)` moves deeper queries into the last allowed
  level: a file may nest folders deeper than `MaxDepth` allows below the target folder.
- `AducSavedQueryXml`: `Read(bytes, defaultName?)` → `SavedQueryImport(Root, Rejected, QueryCount)`; `Write(branch)` →
  UTF-8 bytes. A file that cannot be used throws `SavedQueryFileException` with a problem code only (no inner exception,
  no parser message): too large, not XML (also a DTD or too deep), too many (queries or folders), no query found (not
  even a rejected one). A rejected entry has a name and a reason code: no filter, bad filter, filter too long, bad base
  DN.
- Limits: 4 MiB, 1000 queries, filter 16 384 characters, base 4096, description 1024. Reading goes through
  `GpoXml.Load`.

## 5. The XML format

**Not verified.** No export made by `dsa.msc` was available when this note was written, and Microsoft publishes no
schema that we found. The element names below are an assumption. The reader is tolerant for that reason. The user guide
and the release note must say "not checked with `dsa.msc`" until a real file has been read and written back.

What the program writes:

```xml
<?xml version="1.0" encoding="utf-8"?>
<FOLDER>
  <NAME>Konta</NAME>
  <QUERY>
    <NAME>Wyłączone konta</NAME>
    <DESCRIPTION>Konta do przeglądu</DESCRIPTION>
    <DN>OU=Firma,DC=contoso,DC=test</DN>
    <SCOPE>subtree</SCOPE>
    <LDAPQUERY>(&amp;(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))</LDAPQUERY>
  </QUERY>
</FOLDER>
```

A single query without a folder name is written as a `QUERY` root. A scope other than one level is written as
`subtree`. Characters that XML cannot hold are removed from names and descriptions and written as `\xx` in filters and
DNs. `Write` does not check the limits of `Read`.

What the program reads:

- Element and attribute names are compared by local name, case ignored. The root may have any name.
- **A query** is a `QUERY` element with child elements, or any element with a direct filter child. Never an element
  named `FOLDER` or one with a direct `FOLDER` or `QUERY` (with children) child: it would be lost as one query.
- **Filter:** `LDAPQUERY`, `LDAPFILTER`, `FILTER` or `QUERYSTRING` (in this order); else, inside a `QUERY` element only,
  the first text outside `NAME` and `DESCRIPTION` that starts with `(` and is usable. Usable: it passes
  `LdapFilter.Validate`, has a `=` (every LDAP filter has one; `Users` would pass the check after wrapping) and no control
  character but tab and line breaks. The filter is kept in parentheses (`LdapFilter.Wrap`). Inside a `QUERY`, the search
  for filter, base and scope goes at most three levels down; else only direct children.
- **Name:** `NAME` child or `name` attribute. Missing: the caller's default name for the query's place in the file (from
  1, rejected ones counted), `#n` without one.
- **Description:** `DESCRIPTION` child or `description` attribute.
- **Base:** `DN`, `DNBASE`, `BASEDN` or `ROOT`; else, inside a `QUERY`, the first text that is a DN with `DC=` parts.
  Missing: the whole domain.
- **Scope:** `SCOPE` = `onelevel`, `one` or `1`, or `SUBCONTAINERS` = `false` or `0`: one level. Else the subtree.
- **Folder:** an element that is no query and holds queries, and is named `FOLDER` or has a `NAME`. Other elements are
  walked through (so is a `FOLDER` without a name). Empty named elements `FOLDER` are kept as empty folders. Folders of
  one parent with the same name (case ignored) are one folder.
- Anything else is ignored.

On import, a base DN of the current domain becomes `{domain}`. A DN of another domain is kept and counted in the preview.
DNs inside filters are never rewritten. On export, `{domain}` becomes the current domain. The format holds one filter:
quick filters and saved filters of a query are **not** exported, and the result message says how many queries lost them.

## 6. View models (part 2)

- `ViewLibrary` (`ViewLibrary.Folders.cs`): `QueryFolders`; `CreateFolderAsync`, `RenameFolderAsync`, `MoveFolderAsync`,
  `DeleteFolderAsync` (with everything inside, and the column layouts of the deleted queries; given the counts of the
  confirmation it deletes nothing when they changed); `MoveViewToFolderAsync(viewId, folderId?)` (the view goes to the end
  of its new place); `MoveViewAsync` swaps with the next view **of the same folder**; `PlanImport` (the preview) and
  `ImportQueriesAsync` (the same rules inside the settings update; returns what was added); `ToBranch` for export.
  Refusals are a `QueryFolderProblem`.
- Import never overwrites. A folder with the same name under the same parent is reused. A query that is identical (name,
  base, scope, filter) to one already in its folder, or earlier in the file, is skipped and counted. The reader returns
  filters in parentheses, so the comparison wraps the stored filter too (`LdapFilter.Wrap`); the base is compared without
  case. Folders that would exceed `MaxDepth` below the target are flattened (`SavedQueryBranch.Flatten`); more than
  `MaxFolders` refuses the whole import.
- JSON: `AdMng.Views` version 1 gets an optional `folders` list, written only when there are folders (a subset export
  takes the folders that lead to its views). Old files import as before; a view of an unknown folder goes to the root of
  *Saved queries*. A folder of a file is the existing folder of the same name and parent.
- `SettingsCatalog`, card `data.views`: the path `queryFolders` joins `savedViews` and `pinnedContainers`.
- Tree: `NavigationTreeViewModel.SavedQueriesNode`, a `QueryFolderNodeViewModel` (`FolderId`, `IsRoot`) after *Views*
  and before the domain, as in ADUC. Folders first, sorted by name; then queries in their stored order. A rebuild keeps
  expanded folders and the selection. The node is there without a connection too. It starts collapsed; a new, moved or
  imported item opens its folder (`ExpandQueryFolder`). `ViewNodeViewModel.HelpText` is the description.
- `ShellViewModel.SavedQueries.cs`: `NewQueryCommand`, `NewQueryFolderCommand`, `RenameQueryFolderCommand`,
  `DeleteQueryFolderCommand`, `MoveQueryFolderCommand`, `MoveQueryCommand`, `RenameViewCommand`,
  `ImportSavedQueriesCommand`, `ExportSavedQueriesCommand`. Import and export need a connection (the DNs of the file).
  `MoveQueryCommand` and `MoveQueryFolderCommand` take a `SavedQueryMove(Id, FolderId)` (null folder = *Views*);
  `QueryMoveTargets(node)` lists the destinations for the *Move to* submenu (label and parameter).
- New query, new folder and import go into the folder of the command's parameter, else of the selected tree node, else the
  root. Export takes the query or folder of its parameter, else the selected folder, else everything (a selected query does
  not narrow it).
- *Save as view* on the list of a query keeps its folder. The editor's title says "query" for a view in *Saved queries*.
- `IDialogService.AskNameAsync(NamePrompt)`: title, label, initial text, validation. App: the text mode of
  `MessageDialogViewModel` (`TextPrompt`); the reason a text cannot be used shows under the box once something is typed,
  and OK is enabled only for a text that is accepted. Names of queries are limited to `MaxNameLength` in the rename
  prompt (the view editor has no limit, as before; the XML writer cuts).
- **Import flow:** open file → check size → parse off the UI thread → a confirmation that lists the counts, the target
  folder, up to 15 queries (name and shortened filter) and up to 10 rejected entries → add. Declining adds nothing. When
  nothing would be added, the same text is shown as a notice without a question.
- The JSON import gets the same size limit and refuses a file with more than `MaxFolders` folders (it is parsed on the UI
  thread).
- Strings: `L.SavedQueries` and one block in both resx files.

## 7. Views and entry points (part 3)

- `MainWindow.xaml`: a template for `QueryFolderNodeViewModel`; a tooltip on query nodes.
- Tree menu of *Saved queries* and of a folder: *New query…*, *New folder…*, *Rename…*, *Move to*, *Delete…* (folders
  only for the last three), *Import from XML…*, *Export to XML…*. The root also offers *Import views* and *Export views*.
- Tree menu of a view or query: the existing items, then *Rename…*, *Move to* (*Views* or a folder) and *Export to
  XML…*. New items go at the **end**, so existing UI tests keep their order. Container menus do not change. A query in
  *Saved queries* says *Edit query…* and *Delete query*; a view under *Views* keeps its words.
- Menu headers built from folder names escape `_` (WPF reads it as an access key).
- *File* menu, after *Export views…*: *Import queries (XML)…*, *Export queries (XML)…*.
- Palette: `queries.new`, `queries.newFolder`, `queries.importXml`, `queries.exportXml`.
- No new window. The name prompt is added to the smoke test in both languages.
- Documents: `docs/SAVED-QUERIES.md` and `docs/en/SAVED-QUERIES.md`, README rows and the roadmap line in both languages,
  `docs/releases/NEXT.md`, and an "as built" chapter here.

## 8. Privacy and safety – what must never happen

- A query result or any value read from the directory is written to disk, settings or a log.
- A name, DN or filter goes into a diagnostic log. Logs hold counts and problem codes only. XML parser messages are not
  logged or shown: they can quote the file.
- A DTD or an external entity is processed; an import overwrites or deletes a query; a file is added without the
  confirmation.
- A filter runs by being imported. It runs only when the operator opens or tests the query.
- Deleting a folder happens without a confirmation that names the number of queries and subfolders.

## 9. The three parts

1. **Core** (section 4 and 5) with tests in `tests/AdMng.Core.Tests/SavedQueries/`: tree rules and repair; read of each
   accepted shape; malformed input (truncated, DTD, entity bomb, deep, too large, wrong encoding, no query); rejected
   entries; write then read gives the same tree.
2. **Presentation** (section 6) with tests: library operations and their limits; repair and settings round trip; JSON
   with and without folders; tree order, selection and expansion; every command with scripted dialogs and temporary
   files; export without a filter chip says so. Update the tree tests that list the roots.
3. **App and documents** (section 7) with UI tests: the folder template, the tree menus, the File menu items, the name
   prompt, a name with `_`.

**Only a real Windows domain can confirm:** that `dsa.msc` imports our XML and that we read its export; that real ADUC
filters (including the ones its query builder writes) pass the check and give the same objects in both tools.

## 10. Decisions for the owner (safe default chosen)

1. **Where do today's saved views live?** Default: they stay under *Views*; the operator moves them into *Saved queries*
   when wanted. Alternative: move all of them there.
2. **The XML format.** Needed: one query (better one folder) exported from `dsa.msc` of a test domain, with made-up
   names. Default until then: import with a preview and export, both marked "not checked with `dsa.msc`".
3. **Delete a folder that is not empty?** Default: yes, after a confirmation with the numbers, as in ADUC. Alternative:
   only empty folders.

## 11. As built (part 3: App, tests, documents)

- `MainWindow.xaml`: a template for `QueryFolderNodeViewModel` (the root in semibold, like *Views*) and a tooltip with the
  description on view and query nodes. *File* has the two XML commands after *Export views…*.
- `TreeMenu`: the menus of section 7. *Move to* is a submenu built from `QueryMoveTargets`, disabled when there is nowhere
  to go. Folder names in headers double `_`.
- `MessageDialogWindow`: the message scrolls above 420 units, so that a long import preview keeps its buttons on the
  screen; the area takes the keyboard focus only when it scrolls. This is the shared message dialog, so it holds for every
  long message.
- The smoke test renders the name prompt with a refused name in both languages.
- `tests/AdMng.App.UiTests/SavedQueriesUiTests.cs`: the folder template and the tooltip, the menus of the root, a folder, a
  query and a view, the File menu, the prompt in both languages and an import with its preview. **Written and compiled,
  not run** (Windows only).
- Guides: [SAVED-QUERIES.md](../SAVED-QUERIES.md) and [the English one](../en/SAVED-QUERIES.md).

Only the Windows CI can confirm the drawing and the dialogs; only a real Windows domain can confirm the XML format
(section 9). Left for later: what section 1 lists.
