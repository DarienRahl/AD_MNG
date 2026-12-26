**English** · [Polski](../GROUP-SYNC.md)

# Synchronising group members in Sternik AD (phase 3)

The *Synchronise group members* window compares the members of one group with a list or a query and changes only the
difference: members are added, and – only if you choose it – removed. The group's `member` attribute is never replaced as
a whole, every member is its own step of a change plan with preview and *Undo*. Technical design:
[docs/dev/p3-group-sync.md](../dev/p3-group-sync.md).

## 1. How to open

- One group selected: its context menu or the *Action* menu, **Synchronise members…**; also in the command palette
  (Ctrl+K). The window starts with that group.
- **Tools → Synchronise group members…** (also in the palette) opens the window without a group: **Choose group…** picks
  it. Only a group of the domain of the window can be used.

## 2. The group and the source

The window reads the group and shows where it lies. For a privileged group, or a group that belongs to one, it warns at
once (section 4).

Choose **who should be a member**:

- **A pasted list or a file** – the list of the *Paste a list* window ([guide](PASTE-LIST.md)): paste or load it, choose
  the column of a table and press **Find**. An entry with several matches counts only for the matches you check.
- **A query: a container or an organizational unit** – this level or with all sub-OUs, optionally with an LDAP filter or
  saved filters. Objects hidden from the advanced view are included.
- **A query: a saved view** – its container, filter and chips.

**Object types** (users by default, computers, groups, contacts) apply to every source and also limit what may be
removed: a member of another type is left alone. **Enabled accounts only** is off by default, so that a disabled member of
the source does not look unwanted. A query that would read a secret or confidential attribute, or a base outside the
domain, is refused.

Press **Compare**. *Stop* in the status line or *Cancel* in the button stops it; a stopped or failed read shows nothing,
never half a result.

## 3. The comparison

| Result | Meaning |
|---|---|
| *To add* | in the source and not a member |
| *Not in the source* | a direct member that is not in the source and can be removed |
| *Stays* | in the source and a member (directly or through its primary group) |
| *Left alone* | a member that is not in the source and is never removed, with the reason |
| *Unresolved* | an entry of the list without an object: not found, several matches with none chosen, not valid, another domain or not checked |

A member is left alone when it is in the group through its primary group, belongs to another domain, is a foreign security
principal, cannot be read, is of a type that was not chosen, is a protected account (critical system objects, the built-in
Administrator and `krbtgt`, domain controller accounts, the account you signed in with) or matches an entry of the list
with several matches that is still open. **Show** limits the rows to one result; left-out parts of the input (dropped or
hidden rows, further sheets, error values) are listed above the rows.

## 4. Removing and privileged groups

Removing is off: **Remove the members that are not in the source** is chosen for every comparison anew.

- It is **blocked** when the list was not looked up to the end, the source gave no object, or an entry matches more
  objects than are listed. Adding still works.
- With unresolved entries or left-out parts it needs an **acknowledgement**: members they stand for would be removed.
- A note says when every member of the chosen types would be taken out.

A group that gives administrative rights (Tier 0 and *High* of the privileged access review, or `adminCount = 1`) is
warned of, and before *Execute* you type its name. A group of a lesser level (*Elevated*, *Minor*) gets the warning only.
The same name is asked for when all members of the chosen types are removed or when the plan changes more objects than the
confirmation threshold (Settings, 25 by default).

## 5. Preview, execution and undo

**Next** reads every target again and shows the change plan: one step per member added or removed (adds first), with the
PowerShell equivalent. **Execute** is never the button that Enter presses. After the run the comparison is old: **Back**
leads to the first step, and **Undo** reverses what was done.

A member that was added to the group after the comparison is not in the plan and stays. What is already done counts as
nothing to change.

## 6. Privacy

The list, the query, the members, the comparison and the plan exist only in the memory of the window. Nothing goes to disk
or to a log, a loaded file is read and never copied, and no password is read. The session log gets the usual membership
entries.

## 7. Limits and pilot

- Direct members of one group of the window's domain only: no nested members, no global catalog, no foreign security
  principals are added.
- The domain controller refuses what group scope rules do not allow; the window does not check them beforehand.
- A delegated operator who cannot read some objects or filter attributes gets a smaller query result without an error;
  the comparison then shows them as *Not in the source*. This is why removing is off and shown before it is planned.
- Checked by tests against a fake directory, not yet on a Windows Server domain controller. To check in the pilot: groups
  beyond 1500 members and the time to plan thousands of changes, members of trusted domains, and many parallel changes of
  one group.
