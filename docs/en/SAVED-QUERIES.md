**English** · [Polski](../SAVED-QUERIES.md)

# Saved queries in Sternik AD (phase 4)

The tree node **Saved queries** keeps LDAP queries in folders, much like *Saved Queries* of ADUC. A saved query is a
**saved view** (name, search base, scope, LDAP filter, also columns and sorting) placed in that node; the program has no
separate store for queries. Opening a query shows an ordinary list, and a query writes nothing to the directory. Technical
design: [docs/dev/p4-saved-queries.md](../dev/p4-saved-queries.md).

> **The XML format has not been checked with `dsa.msc`.** The XML import and export (chapters 4 and 5) rest on an assumed
> file layout – no file written by `dsa.msc` has been read yet, and no description of the format by Microsoft was found.

## 1. The tree node and its folders

- The node *Saved queries* is between *Views* and the domain, also without a connection. Folders come before queries, in
  alphabetical order; queries in the order in which they were saved (*Move up*, *Move down* changes it).
- The context menu of the node and of a folder: **New query…**, **New folder…**, **Import from XML…**, **Export to XML…**;
  in a folder also **Rename…**, **Move to** and **Delete folder…**; on the node itself also the export and import of all
  views (JSON). *New query* and *New folder* from the command palette (Ctrl+K) go into the folder selected in the tree, else
  directly into the node.
- One folder cannot hold two folders with the same name (letter case is ignored); names of queries may repeat. There can
  be at most 500 folders, nested at most 8 levels deep, and a name has up to 128 characters.
- **Delete folder…** also deletes the queries and subfolders. The program first says how many there are. This delete cannot
  be undone, so export an important folder first (chapter 4).

## 2. Queries

- **New query…** opens the same editor as a view: name, *Search in*, scope, the **LDAP filter** checked while typing and a
  *Test* button that counts the matching objects on the window's domain controller (it can be stopped). A query with an
  invalid filter cannot be saved.
- Clicking a query opens it in the current tab: the results arrive as they are read and can be stopped, and the list has
  what other lists have – filters, sorting, columns, export, the action menu. Changes made from the list go through the
  change plan, as everywhere. Selecting a folder shows nothing.
- *Save as view…* on the list of a query saves a copy in the same folder.
- The menu of a query: *Extract values…*, **Edit query…**, **Delete query**, *Move up* / *down*, **Rename…**, **Move to** (a
  folder, or back to *Views*) and **Export to XML…**. A saved view under *Views* has *Rename…*, *Move to* (so also into
  *Saved queries*) and *Export to XML…* in the same menu.
- A query with a description (it comes with an import) shows it in its tooltip; the editor does not change it.

## 3. JSON files (views)

*File → Export views…* and *Import views…* carry all views with their folders, quick filters, columns and sorting – the
most complete copy of the queries between computers that run Sternik AD. The definitions of saved filters that a view
refers to travel with the export of the filter builder. The file is at most 4 MB and holds at most 500 folders.

## 4. XML import and export

The XML import and export need a connection: the program replaces the domain of the window in the files with `{domain}`
and back.

### 4.1 Import

**File → Import queries (XML)…** (also in the menu of a folder and in the palette) asks for a file and **shows what it
would add**: the target folder (the selected one, or the node itself), the number of queries and new folders, up to 15
queries with their filters and up to 10 entries that cannot be used, with the reason. Only *Yes* adds anything.

- **Nothing is overwritten.** A folder of the same name is used again, and an identical query (same name, base, scope and
  filter) in the same folder is skipped.
- A search base in the window's domain is stored as `{domain}`; one in another domain stays as it is and is counted in the
  preview. Text inside filters is not changed.
- Folders nested deeper than the program allows are merged into the last allowed level.
- An import runs nothing: a filter acts only when someone opens or tests the query.

### 4.2 Export

**Export to XML…** writes one query (menu of the query), a folder with its content (menu of the folder; *File → Export
queries (XML)…* takes the folder selected in the tree) or all queries. The domain of the window takes the place of
`{domain}`. The format holds the name, description, base, scope and **one** LDAP filter: columns, sorting, quick filters
and saved filters are not in the file (the program says how many queries lost filters). For queries with filters the JSON
file (chapter 3) is better.

## 5. The XML file format

The layout the program **writes** (not checked with `dsa.msc`):

```xml
<?xml version="1.0" encoding="utf-8"?>
<FOLDER>
  <NAME>Accounts</NAME>
  <QUERY>
    <NAME>Disabled accounts</NAME>
    <DESCRIPTION>Accounts to review</DESCRIPTION>
    <DN>OU=Company,DC=contoso,DC=test</DN>
    <SCOPE>subtree</SCOPE>
    <LDAPQUERY>(&amp;(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))</LDAPQUERY>
  </QUERY>
</FOLDER>
```

A single query without a folder is a `QUERY` element on its own. The scope is `subtree` or `onelevel`.

The program **reads** more than it writes:

- element names without regard to letter case, under any root element; a `QUERY` with content, or an element with a filter
  inside, is a query; an element with a name and queries (or a `FOLDER`) is a folder; everything else is ignored;
- the filter from `LDAPQUERY`, `LDAPFILTER`, `FILTER` or `QUERYSTRING`; in a `QUERY` element also the first text that
  starts with `(` and is a valid filter;
- the base from `DN`, `DNBASE`, `BASEDN` or `ROOT` (in a `QUERY` also the first text that is a DN with `DC=`), without it
  the whole domain;
- one level from `SCOPE` = `onelevel`, `one` or `1`, or `SUBCONTAINERS` = `false` or `0`;
- the name and description from `NAME` and `DESCRIPTION` elements, or attributes of those names.

**Limits of a file** (a file is treated as untrusted): at most 4 MB, at most 1000 queries, a filter of at most 16,384
characters, a base of at most 4096 characters, a longer description is cut to 1024. A DTD and external entities are
rejected, and nesting is limited. An entry without a filter, with an invalid filter, a filter that is too long or an
invalid search base is listed in the preview as not usable and is not added.

## 6. Privacy

The settings (`%APPDATA%\AdMng`) keep only what the operator typed or an imported file held: names of folders and queries,
descriptions, bases (DNs) and LDAP filters. The program does not store the results of queries or any other directory data.
JSON and XML files are made only when the operator asks; they hold the same information, so look through them before
passing them on. Diagnostic logs get no names, DNs or filters.

## 7. Limits and pilot

- **Compatibility with `dsa.msc` is not checked.** Before production use, save one query in a folder in `dsa.msc` of a test
  domain (with made-up names), export it and import it into the program, then load a file exported by the program into
  `dsa.msc`. Filters written by the ADUC query builder may have a form that was not foreseen.
- There is no drag and drop in the tree and no F2 or Delete key on folders; the description of a query cannot be edited.
- The choosers of saved views in the windows *Extract values*, account review, computer review and group synchronisation
  list the queries without the folder path.
- ADUC columns and MMC console files (`.msc`) are not read. There are no queries shared by a team yet.
- An older version of the program does not know the folders: when it saves its settings, the folders are lost and the
  queries remain as ordinary views.
- Tested against a fake directory; the Windows UI tests are written but not run yet. It has not been run on a Windows Server
  domain.
