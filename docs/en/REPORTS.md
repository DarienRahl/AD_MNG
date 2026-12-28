**English** · [Polski](../REPORTS.md)

# Reports in Sternik AD (phase 4)

Three read-only reports: **Large groups** (the groups of the domain by their number of members), **Object counts per OU**
(users, computers, groups and contacts in each organizational unit) and **Membership of several users** (the groups of
chosen accounts, direct and through nesting). They are read live from the window's domain controller, change nothing in
the directory and keep their results only in the memory of the window. Technical design:
[docs/dev/p4-reports.md](../dev/p4-reports.md).

## 1. How to open the windows

- *Tools → Large groups…*, *Tools → Object counts…* and *Tools → Membership of several users…*;
- the command palette (Ctrl+K): *Large groups…*, *Object counts…*, *Membership of several users…*;
- object counts only: the context menu of an organizational unit, a container or the domain in the tree, and in a list the
  context menu of one selected container and the *Action* menu (*Object counts…*, in the palette
  *Object counts of the selected container…*). That container is then the scope of the window;
- the membership report of the selected users: the context menu of the list and the *Action* menu (*Membership report…*,
  in the palette *Membership report of the selected users…*).

Each window is one per connection window – the command brings an open one forward. After a disconnect or a new connection
the window no longer reads; open it again.

## 2. Large groups

The **scope** is the whole domain or a chosen container (*Choose container…*, *Whole domain*). **Read** first counts the
accounts of the domain by their primary group, then reads the groups – rows appear while it runs and are ordered by size,
largest first, when it ends. *Cancel* stops the read: the rows read so far stay (the list is incomplete and cannot be
exported).

**Direct members** are the values of the `member` attribute (all of them, also in very large groups) plus the accounts that
have the group as their **primary group** – what ADUC shows on the *Members* tab. Both parts have a column of their own.

**Filters** work on the rows already read, without a new read: the minimum number of direct members (empty box – any
number), the kind of group (all, security, distribution) and a part of the name or logon name (case and diacritics are
ignored).

**Count nested members** – for the selected groups: users, computers, groups, contacts and other objects through nested
groups and primary groups. The group itself is not counted. Objects of other domains of the forest are not found, so a
nested count can be lower than the direct one. *Cancel* keeps the groups already counted.

**What to do with groups:** *Properties* (Enter or double-click), *Show in the tree* (the group's container in the main
window), *Batch edit...* and *Add to basket* – for the selected groups, or for all rows shown when none is selected.
Changes go through a change plan with a preview, as always.

## 3. Object counts per OU

**Read** counts the users (disabled accounts included), computers, groups and contacts of the domain or of a chosen
container. The rows are the scope, every organizational unit (empty ones too) and every other container that holds
something, in tree order and indented by level. Each row shows the numbers **directly in the container** and **with
sub-containers**. *Hide empty containers* hides the rows without any object. *Cancel* keeps no numbers: partial numbers
would be wrong.

**From a row:** *Show in the tree* (Enter or double-click; not for the domain itself) and *Extract values...* for the
objects of that container ([EXTRACT-VALUES.md](EXTRACT-VALUES.md)).

## 4. Membership of several users

The report answers which groups chosen accounts are in, and by which way. The **list of users** on the left (at most
200, each once) is made:

- from the **selection** of a list (*Membership report…*) – its users and `inetOrgPerson` objects are taken, the window
  counts the rest as left out; an open window gets the users of the next selection added;
- from the **basket** (*Add from basket*; the basket is read again);
- from a **pasted list** (*Add from list*): logon names, UPNs, e-mail addresses, employee IDs, names or DNs, one per line,
  or a table copied from a spreadsheet (the program picks the column of names; columns headed as passwords are not read).
  Ambiguous, not found and not valid entries are listed below the list; choosing among several matches is done in *Paste a
  list* ([PASTE-LIST.md](PASTE-LIST.md)), and the result is added from the basket.

*Remove* (the Delete key) and *Clear* change the list. **Read** (F5) reads the accounts, their groups and the groups of
those groups, and *Cancel* leaves no report at all – a partial one would be wrong. Groups that the domain controller did not
return (another domain, no rights) are counted and the report says so. *Everyone* and *Authenticated Users* are not shown.

**Two views:**

- **Matrix** – a row per group, a column per user: *direct*, *primary group*, *nested* or empty. The column of the group
  stays in place while you scroll sideways.
- **List with paths** – a row per user and group with the shortest path, for example
  `Jan Kowalski → GG_IT → DL_Wszyscy`.

**Filters** work without a new read: *All groups*, *Common to all users* or *Differences*, and *Security groups only*.

**What next:** *Properties* (Enter or double-click a user in the list on the left, or a row of a group), *Batch edit
users…* and *Batch edit groups…*, *Add users to basket* and *Add groups to basket* – for the selected items, or for all of
them when nothing is selected. After the list of users changes, the result stays on screen as outdated: until the next read
it can be neither exported nor passed on.

## 5. Export and privacy

*Export CSV…* writes to the file you choose what is shown (after the filters, in the shown order), with headers in the
program's language and protected against spreadsheet formulas. The membership report has two exports: *Export matrix
(CSV)…* (group, type, DN and a column per user) and *Export list (CSV)…* (account, group, type, how, path, group DN).
Names and DNs go only into that file – the program writes them to no file of its own, not to its settings and not to its
logs; the pasted text is not saved either. F5 reads again.

## 6. Limitations and pilot

- The reports include no groups or objects of other domains of the forest.
- The membership report is about user accounts (not computers), at most 200 at a time, and shows only the shortest path to
  each group.
- An account with limited rights that may not read the `member` attribute of a group sees it as empty – the domain
  controller reports no error.
- Not yet checked on a Windows Server domain: how long reading groups with many thousand members and the scan of primary
  groups take in a large domain, how long a nested count of groups the size of *Domain Users* takes, and whether the
  numbers agree with ADUC and PowerShell. Nobody has looked at the windows on screen yet, and their Windows UI tests have
  not been run.
- For the membership report it is also still to be confirmed how the domain controller returns `memberOf` of universal and
  domain local groups in a forest with several domains.
