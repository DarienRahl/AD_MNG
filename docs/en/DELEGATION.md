**English** · [Polski](../DELEGATION.md)

# Delegation of control in Sternik AD (phase 6)

Two tools that answer and change who may do what in an organizational unit or in the domain: **Delegate Control** (ADUC's
*Delegate Control…* wizard) grants common tasks to users and groups, and the **delegation review** lists the access
entries that are not defaults and removes the ones you choose. Both read live from the window's domain controller, keep
what they read only in the memory of the window, and write only through a change plan with a preview, a conflict check and
undo. Technical design: [docs/dev/p6-delegation.md](../dev/p6-delegation.md).

## 1. How to open the windows

- the context menu of the domain or of an organizational unit in the tree: *Delegate Control…* and *Delegation review…*;
- the *Action* menu and the command palette (Ctrl+K): the same two commands. They act on the selected OU or domain row of
  the list, else on the container of the current list, else on the selected tree node, and are disabled when none of these
  is an OU or the domain.

*Delegate Control* is a modal window. The delegation review is one per connection window: a second call brings it forward
and gives it the new root (not while it reads). After a disconnect or a new connection the windows no longer read; open
them again.

## 2. Delegate Control

On the left are the OU or domain, the **users, groups and computers** that get the rights (*Add…* opens the object picker;
*Remove* or the Delete key takes one out) and the **tasks**. On the right is the exact list of entries that the choice
would write, updated as you change it.

| Task | What it writes (allow entries) |
|---|---|
| Create, delete and manage user accounts | create and delete `user` objects in the container and below; full control of the `user` objects below |
| Reset user passwords and force a change at next logon | the *Reset Password* right and reading and writing `pwdLastSet` on `user` objects |
| Read all user information | read all properties of `user` objects |
| Create, delete and manage groups | create and delete `group` objects in the container and below; full control of the `group` objects below |
| Modify the membership of a group | read and write `member` on `group` objects |
| Join computers (create computer objects) | create `computer` objects in the container and below |
| Manage Group Policy links | read and write `gPLink` and `gPOptions` on the container and below |

The entries follow the templates of ADUC's wizard as they are published; they have not been compared with a real ADUC.

**Next** reads the permissions of the container again and shows the change plan. An entry that the object already has, or
that another chosen entry covers, is not written again, so the preview can show fewer entries than the list; when nothing
is missing there is nothing to change. The preview also says that objects with inheritance turned off (protected accounts
among them) do not get the entries. **Execute** adds the missing entries to the permissions (the DACL) of the OU or domain
only: the owner, inherited entries, auditing and the inheritance setting are not touched, and the domain controller passes
the new entries on to the objects below. *Undo* in the same window takes out what was added.

You need the right to change the permissions of the container; without it the preview says so.

**Warnings.** A principal that is a single account and not a group (delegate to a group, so that the rights follow its
members) gets a warning; a distribution group or a contact cannot hold rights and stops the plan. The domain's DNS name
has to be typed before the plan runs, and again before its undo, when:

- the container is Tier 0 or holds Tier 0 objects (domain controllers, accounts with `adminCount = 1`, Tier 0 groups and
  their members) – the domain itself always counts;
- a principal is Tier 0 or a member of a Tier 0 group;
- a principal is a group that nearly everybody is in (Domain Users, Domain Computers, Domain Guests, *Users*…);
- these checks could not run.

## 3. Delegation review

**Root** is the whole domain (*Whole domain*) or an OU (*Choose…*). Nothing is read until **Review** (F5). Two options
change what is read:

| Option | Off (the default) | On |
|---|---|---|
| *All objects, not only the domain, OUs and containers* | the domain, OUs and containers | every object below the root |
| *Default and managed entries too* | only delegations | every explicit entry, with its class |

Rows appear while the read runs; the status line counts the objects and the entries. While it runs the *Review* button is
**Cancel**: it keeps what was read and says that the list is not complete. The review stops at 50,000 entries and asks for a smaller root. Objects whose permissions
did not come back are counted.

**What is listed as a delegation:** an explicit entry that is not part of the default security descriptor of its class, not
set up with the domain (Account and Print Operators on `CN=Users` and `CN=Computers`, Group Policy Creator Owners on
`CN=Policies`), not for a built-in principal (SYSTEM, SELF, creator and owner identities, Administrators, Domain,
Enterprise and Schema Admins, Key Admins, domain controllers, the object itself) and not a setting the program manages
(protection from accidental deletion, *user cannot change password*, *manager can update the membership list* – see
[HELPDESK.md](HELPDESK.md#5-permission-options)). Also listed: the entries the root inherits from above it, with their
source, and an owner who is not one of the built-in principals. A real domain head and `AdminSDHolder` hold entries that
Windows setup, or a product such as Exchange, added: they show as delegations, and a trustee that is not a principal of a
domain has the note *May have been set by Windows setup or another product*.

**Columns:** object, principal, allow or deny, rights in words, what they apply to, class of the entry, where an inherited
entry comes from, *Tier 0* for a Tier 0 object, note. The rows are in the order of the tree.

**Filters** work on the rows already read, without a new read: a text (object, principal or rights; case and diacritics
are ignored), allow or deny, one principal, Tier 0 objects only. **Group by principal** puts the rows under one heading
per principal (while a review is read, the rows are still shown without headings). **Export to CSV** writes the rows shown
to a file you choose, with the object DN, the SID, the access mask and the object type GUID besides the columns of the
list, and is protected against spreadsheet formulas; when the review was not complete it says so.

## 4. Removing entries

Tick the rows to remove (the Space key on a row), then **Remove selected…**. Only the explicit entries that are
delegations can be ticked: an inherited entry, an owner, a default, provisioned, built-in or managed entry and an entry
with a condition or flags the program cannot express cannot – the box of such a row says why. Rows hidden by a filter are
not removed.

An entry on a **Group Policy object** cannot be ticked either. The object's permissions are also set on its folder in
SYSVOL, and the review changes only the directory: the members of a removed group would keep write access to the folder.
Change them on the **Delegation** or **Scope** tab of the GPO (see [GROUP-POLICY.md](GROUP-POLICY.md)), which changes both.

The preview reads the permissions again. An entry that is already gone is not planned, and removing one entry removes every
identical explicit entry of the object. If the explicit entries of an object changed between the preview and the execution,
that object is not written: read again. The domain's DNS name has to be typed for a Tier 0 object, for a trustee that is
not a principal of a domain (for example *Everyone*) and for more objects than the confirmation threshold of the settings;
an object with `adminCount = 1` also gets the warning that AdminSDHolder restores its permissions within an hour.
**Undo** puts back what the step removed and keeps what others changed since. After the preview closes, the changed objects
are read again.

## 5. What is written and what stays private

Only the DACL of the chosen objects is written, and only through the change plan. Names, SIDs and DNs stay in memory and go
into a file only with your CSV export. The program writes nothing of a review to its settings, and its logs get counts and
message names only. No new network path is used: the window's domain controller, and its global catalog port for the names
of other domains of the forest.

## 6. Limitations and pilot

- Delegate Control works on organizational units and the domain only, not on `CN=Users`, other containers, sites or single
  objects (the review lists all of them).
- Principals are users, groups and computers of the domain: *Authenticated Users*, *SELF* and principals of other domains
  of the forest cannot be picked.
- There is no editor of arbitrary entries, no effective access, no custom task file and no auditing (SACL).
- Not yet checked on a Windows Server domain: that each task writes what ADUC writes and lets the delegate do it, how many
  entries of a fresh domain or of Exchange show as delegations, that AdminSDHolder behaves as the warning says, the
  `tokenGroups` and write permission of a delegated account, and time and memory on a large domain. Checked against the
  Samba test lab and the built-in fake directory only.
- Nobody has looked at the windows on screen yet, and their Windows UI tests have not been run.
