**English** · [Polski](../COMPARE.md)

# Comparing objects and OUs in Sternik AD

Two read-only comparisons within one domain: **two objects** (users, groups, computers, contacts) side by side, and **two
organizational units** (which objects are only in one, which differ and which are the same). Both read live from the
window's domain controller and keep the result only in the memory of the window. The only change they can start is the
existing *Copy memberships* wizard, with its preview. Technical design: [docs/dev/p4-compare.md](../dev/p4-compare.md).

Comparing an object with its match in another connection (another domain or forest) is a separate command, *Compare with
an object in another connection…*; it opens the same window as the comparison of two objects.

## 1. How to open the comparisons

| Comparison | Where |
|---|---|
| Two objects | Select exactly two objects, then *Action → Compare…*, the context menu of the list (also of quick search results) → *Compare…*, or the command palette (Ctrl+K) → *Compare two objects…* |
| Two objects found by *Find* | Select exactly two results in the *Find* window, context menu → *Compare…* |
| Two OUs | Context menu of an organizational unit in the tree → *Compare OUs…*, or the command palette → *Compare OUs…* |

Two users (also `inetOrgPerson`), groups, computers or contacts can be compared, and the two kinds may differ. A is the
first of the two in the order of the list. A disabled entry says why.

*Compare OUs…* takes OU A from the right-clicked OU; from the command palette it takes the selected container, else the
container shown. OU B is chosen in the window.

## 2. Two objects

The window shows the values of both objects side by side. The value columns are named after the two objects (with their
containers when both have the same name). Differences are marked with a background **and** a sign (`≠` different, `◀` only
in A, `▶` only in B) – never by colour alone.

- **Attributes** – by default only the differences. *Show volatile and identity attributes* adds the rest, *Compare
  addresses without the domain* and the filter box narrow or widen the list; the selected row lists all its values.
  Secret attributes are compared only by whether they are set, and are masked.
- **Membership** – the groups of each object: direct, primary and nested (*Show nested*, on by default).
- **Members** – only when both objects are groups. With one group, its `member` values are in *Attributes*.

Groups and members are matched by distinguished name: two objects of the same name in different containers are two rows.
Groups of other domains of the forest and memberships through foreign security principals are not listed.

**Copy** puts what the tabs show (with their filters) on the clipboard as tab-separated text, **Export CSV…** writes it to
a file you choose. **Refresh** (F5) reads both objects again. The status line says which objects were compared, or which
one no longer exists, and its *Stop* ends a read.

## 3. Adding the groups of one account to the other

When both objects are users, `inetOrgPerson` or computers, the *Membership* tab has **Add A's groups to B…** and
**Add B's groups to A…**. They are on when the source is a direct member of a group that the target is not in (Domain
Users and the primary group do not count – the wizard does not copy them).

They open the *Copy memberships* wizard with one source and one target. It works as always: it plans additions only,
shows the preview, leaves privileged groups unchecked and can be undone ([WIZARDS.md](WIZARDS.md)). After it closes, the
comparison is read again.

## 4. Two organizational units

Choose **OU A** and **OU B** (*Choose…*), set **Include sub-OUs** (on by default) and press **Compare**. Both OUs must be in
the domain of the window. The same OU twice is refused, and with *Include sub-OUs* so is an OU inside the other one –
its objects would be on both sides.

**What is compared:** users, computers, groups, contacts and organizational units below each OU (the OU itself is not).
An object is matched with the one of the same **path below the OU, name and type** (ignoring case). Each row is *only in
A*, *only in B*, *different* or *the same*.

**Compared attributes** (the checklist, remembered):

| Group | Attributes | Checked by default |
|---|---|---|
| Account and group options | `userAccountControl`, `accountExpires`, `userWorkstations`, `groupType` | yes |
| Memberships | `memberOf`, `primaryGroupID`, `member` | yes |
| Description and organisation | `description`, `displayName`, `title`, `department`, `company`, `physicalDeliveryOfficeName`, `manager`, `managedBy` | yes |
| Profile and logon script | `scriptPath`, `profilePath`, `homeDirectory`, `homeDrive` | no |

Values with several entries are compared as sets, dates as moments, "never" as one value, text with case. Distinguished
names are compared exactly: a manager in OU A and the manager of the same name in OU B are different objects, and so are
two groups of the same name in the two OUs.

**The result:** rows appear while the read runs; *only in A* rows come last, after the comparison of all of B. A finished
list is ordered by sub-OU path and name. The four boxes above the list show or hide the states, with their numbers (*the
same* is off at first). Below the list are the differing attributes of the selected *different* row. Double-click, Enter
or the context menu **Compare these two objects** opens the two-object window for a matched row.

**Copy** and **Export CSV…** take the rows shown: state, type, name, path in A, path in B, attribute, LDAP name, value in
A and value in B – one line for every differing attribute, one line for any other row.

**Stop** in the status line or **Cancel** on the button keeps the rows found so far and says that the comparison is **not complete**:
objects only in A are not listed, and the *Only in A* box has no number. The same after a failed read. Copy and export stay
off until a complete run.

## 5. Privacy and safety

- The comparisons only read. The one write is the *Copy memberships* wizard, started by you, through the usual change plan.
- Everything is read from one domain controller, the one of the window.
- Directory data stays in the memory of the window. It reaches the disk only through *Export CSV…*. The settings keep the
  switches and the names of the checked attributes, never a name, a distinguished name or a value.

## 6. Limitations and pilot

- Tested against a simulated directory only, not yet on a Windows Server domain: speed and paging on large OUs,
  memberships and members above 1500 values, and how a DC returns `memberOf` and `userAccountControl` remain to be checked.
- A value your account may not read looks like an empty one.
- Objects in OUs are matched by path, name and type; a renamed or moved object counts as only in A and only in B.
- Not compared: printers, shared folders and other kinds of objects, the OU objects A and B themselves and their Group
  Policy links, OUs of another connection, more than two objects. Comparisons are not saved.
