**English** · [Polski](../WIZARDS.md)

# Guided operations in Sternik AD (phase 3)

The guided operations: the **surname change** of one user, the **UPN suffix change** of many accounts, **copying
memberships** from one account to others, and **inactive accounts and computers** (disable, note, move, and delete later).
Each works in two steps – the data and the choices, then the change plan with a preview – and writes nothing before
*Execute*. Technical design: [docs/dev/p3-wizards.md](../dev/p3-wizards.md) (chapters 1–3),
[docs/dev/p3-inactive-wizard.md](../dev/p3-inactive-wizard.md) (chapter 5) and
[docs/dev/p3-inactive-delete.md](../dev/p3-inactive-delete.md) (chapter 5.7).

## 1. Surname change

### 1.1 How to open the window

Select **one** user account (`user` or `inetOrgPerson`) and choose:

- the context menu of the object list: **Change surname...**;
- *Action → Change surname...*;
- the command palette (Ctrl+K): **Change surname...** (command `object.changeSurname`).

The command is not available with several objects selected, or for computers, contacts, groups and service accounts.

### 1.2 The new name

On the left of the window:

- **New surname** and **New given name** – an empty box keeps the current one.
- **How values are proposed**:
  - *Keep the account's format* (default) – the old given name and surname are replaced in the current values:
    `Kowalska Anna` becomes `Nowak Anna`, `a.kowalska` becomes `a.nowak`. In logon names and addresses Polish and other
    letters with marks are turned into Latin ones. A value that holds neither the old given name nor the old surname stays as it is.
  - *Naming rules* – the values of the naming profile of the account's container, else the one used last, else *Standard*
    ([chapter 5.1 of the account creation guide](CREATING-ACCOUNTS.md#51-naming-profile)); the window names it. Rules with
    a counter or a sheet column are not used; a field without a usable rule is proposed as in the first mode.
- **Keep the old address as an alias** (checked) – the former primary address stays as `smtp:`. The box is shown when the
  account has an e-mail address.

Below, the window says how far the uniqueness of new logon names and addresses will be checked: in the whole forest (with
several domains through the global catalog of the window's domain controller) or in this domain only.

### 1.3 The values of the account

On the right there is one row for: the last name, the first name, the display name, the common name (the object's name in
the directory – the account is renamed), the user logon name (UPN – the suffix stays), the e-mail (`mail` and the primary
address – the domain stays) and the pre-Windows 2000 logon name.

Each row has a **Write** box, the current value, the **New** value (proposed, and you can change it) and a note. A value
you type stays when the surname changes again; an emptied box gets a proposal again at the next change. *Write* cannot be
checked when the value would change nothing.

**The pre-Windows 2000 logon name is unchecked by default** – once you check it, the window warns: the person signs in
with the new name, and whatever uses the old one (folders, scripts, applications, cached sign-in) is affected.

A user logon name (UPN) must be `name@suffix`; without a suffix *Next* says so.

### 1.4 Preview, execution, undo

*Next* reads the account once more. If it changed since the window was opened, the proposals are renewed and you have to
check them and press *Next* again – nothing is planned from old values.

The change plan in the same window shows the rows of the changes, the notes, the PowerShell equivalent and *Execute* (Enter
does not press it). Checked are: the uniqueness of the UPN and the `SMTP:` addresses, of the object name in the container
and of the pre-Windows 2000 name in the domain. Warnings speak of a changed pre-Windows 2000 name, of a required smart card
and of service principal names when the UPN changes, and of a home folder, profile or script path that still holds the old
name (folders and scripts are not renamed). After the execution there are the results and *Undo*. *Back* returns to the
fields as long as the plan is not running and nothing written by it is left undone.

## 2. UPN suffix change

### 2.1 How to open the window

The window changes the part of the logon name (UPN) after the last `@` for many accounts at once. Where the accounts come
from depends on where you open it:

- the context menu of the object list, *Action* or the command palette (Ctrl+K), **Change UPN suffix...** (command
  `object.changeUpnSuffix`): a selection with at least one user takes the selected objects (other kinds are left out and
  counted); one selected container takes its accounts with all sub-OUs; with nothing selected, the container shown in the tab;
- the context menu of a container in the tree, **Change UPN suffix...**: that container with all sub-OUs;
- with one group selected, **Change UPN suffix of members...** (in the palette *Change UPN suffix of group members...*,
  command `object.changeMemberUpnSuffix`): the members of the group, also through nested groups; members of other domains
  are not found.

A saved view and search results are not sources of their own (the filter of a view would be lost): select their rows. In a
very large container, selected rows that are still loading are left out, with a warning.

### 2.2 Accounts and the new suffix

Only users and `inetOrgPerson` accounts are read; disabled ones are included and marked. On the left, under the source:

- **New UPN suffix** – typed, or picked from the list: the DNS names of all domains of the forest and its additional UPN
  suffixes, each with the number of accounts of the list that have it. A leading `@` is fine.
- **Change only the suffix** – *Any suffix* (default) or one of the current suffixes of the accounts; accounts with another
  suffix are skipped.

Below, the window says how far the uniqueness of the new logon names will be checked, and what may depend on the old name
(sign-in to Microsoft 365, certificates that carry the logon name, keytabs).

Each row on the right has a box, the current and the new logon name, what happens and notes (disabled, a required smart
card, service principal names):

| What happens | Box |
|---|---|
| Will change | checked |
| Protected account (the built-in Administrator or `adminCount = 1`) | unchecked – check it to change it |
| Conflict: two accounts of the list would get the same logon name, or one of them already has it | unchecked |
| Skipped: no logon name with a suffix; another suffix than the filter; the new suffix already; a service principal as logon name (`/` before `@`); `krbtgt` | none |

A box you set stays while the state of the account stays. The status line gives the totals. **F5** reads the accounts
again; a read that was stopped or failed leaves no list, so nothing is planned from a part of it.

### 2.3 Preview, execution, undo

*Next* builds a plan for the checked accounts. The planner reads the current logon name of each account again and checks
that the new one is free: in the whole forest, in a forest with several domains through the global catalog of the
window's domain controller. An account whose new name is taken gets an error and stays as it is; the others go on. A
required smart card and service principal names get a warning; without a global catalog the plan says that the name was
checked in this domain only. The plan changes `userPrincipalName` only – neither `mail` nor addresses (for those there is
the [*E-mail addresses* window](E-MAIL.md)). *Execute* (not by Enter), the results and *Undo* work as in every plan;
*Back* returns to the fields as long as the plan is not running and nothing written by it is left undone. From then on the
accounts sign in with the new logon name.

## 3. Copying memberships

### 3.1 How to open the window

Select **one** source account – a user (`user` or `inetOrgPerson`) or a computer – and choose:

- the context menu of the object list: **Copy memberships...**;
- *Action → Copy memberships...*;
- the command palette (Ctrl+K): **Copy memberships...** (command `object.copyMemberships`).

### 3.2 Groups and accounts

On the left: the source account and the **Accounts to add**. *Add accounts...* opens the object picker (users,
`inetOrgPerson`, computers; several can be selected). The source account cannot be a target. *Remove* or the Delete key
takes an account off the list. An account that cannot get memberships (for example one that no longer exists) shows why and
is not counted.

On the right: the **Groups of the source account**, each with a box, the number of target accounts already in it (*Already a
member: 1 of 3*) and a note. Privileged groups are unchecked by default. Below the list: **Not copied** – the primary group
and *Domain Users*. Groups of other domains cannot be read; a warning gives their number.

### 3.3 The change plan

*Next* shows a plan that **only adds** the accounts to the chosen groups: existing memberships stay and nothing is removed
from any group. A privileged group you checked gets a warning in the plan. *Execute* (not by Enter), the results and *Undo*
work as in every plan; undo removes only what was added.

## 4. Data, permissions and limitations

- The data of accounts and groups lives only in the window's memory; nothing goes to disk (not even the naming profile
  used). It is gone when the window closes.
- Writes use the permissions of the account the window is connected with; without them the object gets an error in the
  results.
- The UPN suffix change is for users and `inetOrgPerson`: UPN suffixes set on single OUs are not offered, clashes with
  implicit logon names (`sAMAccountName@domain`) and with objects in the Recycle Bin are not checked, `mail` and addresses
  are not changed, an account without a logon name is not given one, and a saved view is not a source.
- The surname change works for one person at a time and does not cover: contacts, `mailNickname`, SIP and X.500 addresses,
  `targetAddress`, or the names of home and profile folders.
- Copying memberships removes no memberships, does not change the primary group and does not see groups of other domains.
- To be confirmed in the pilot on Windows Server AD (verified on a fake directory; the interface tests pass on Windows): the
  rename together with the attribute changes on a delegated helpdesk account, the domain controller refusing a duplicate
  UPN or SPN, the global catalog search in a forest with several domains, the suffix change of a large OU, and what
  Exchange, Microsoft Entra Connect and smart card logon do with the new values.

## 5. Inactive accounts and computers

The window finds inactive user and computer accounts, and for the ones you check it **disables** them, **adds a dated
note** to the description and **moves** them to a quarantine OU that you choose. Nothing is deleted here – what stayed
in the quarantine is deleted later, by hand, in a window of its own ([5.7](#57-deleting-after-quarantine)).

### 5.1 How to open the window

- *Tools → Inactive accounts…* or the command palette (Ctrl+K): **Inactive accounts…** (command `tools.inactiveAccounts`)
  – the whole domain is searched;
- the context menu of a domain, organizational unit or container in the tree, **Inactive accounts…** – that container is
  searched;
- *Account review*, the lists *Inactive*, *Never logged on* and *Disabled*: the button **Inactive accounts wizard…** takes
  the selected accounts (the whole list when nothing is selected). The window then says above the fields how many accounts it
  got; **Find** reads them again with the wizard's own search and applies its own rules, so only those that the wizard would
  find by itself are listed (inactive for its number of days, enabled – unless disabled ones are searched too – and none of
  those it never offers). The note says how many accounts are not listed. The same rules as always decide what is checked, not
  the fact that an account was handed over. From the *Disabled* list the option *Also already disabled accounts* starts on. The
  whole domain is searched, and only users. **Search all accounts** removes the limit to the accounts that were handed over,
  and the list. The fields stay as they are, so **Computers** stays unchecked until you check it.

### 5.2 The search

On the left: **Search in** (*Choose container…* or *Whole domain*; for a container the box *Including the containers
below*), **Users** (`inetOrgPerson` included) and **Computers**, **Also already disabled accounts** and **Inactive for
(days)** – by default the number of the program's settings, from 30 to 3650. Nothing is read until you press **Find**
(F5). The accounts appear while they are read; *Stop* leaves no list.

Inactive means a `lastLogonTimestamp` older than the number of days, or no logon at all for an account created at least
that long ago. The attribute is replicated only when it is 9–14 days old (hence at least 30), and sign-ins to Microsoft 365
do not update it. **Check all domain controllers** reads the exact `lastLogon` from every controller: an account that did
sign in recently is unchecked. A controller that cannot be read is named, and the values are then only a lower bound; so
they are when the list of domain controllers itself cannot be read (only the window's controller is then asked, and the
column *Exact last logon* says *other DCs not asked*). A logon
seen by an earlier check stays when you check again.

A change of what is searched (container, types, disabled ones, number of days) drops the list; search again.

### 5.3 Which accounts are checked

**Never listed:** the account the window is connected with, critical system objects, the built-in Administrator and Guest,
`krbtgt` and `krbtgt_*`, domain controllers, trust accounts and managed service accounts, the computer account of
Microsoft Entra Seamless single sign-on (`AZUREADSSOACC` – it looks inactive, but disabling it breaks single sign-on), and
objects already in the quarantine OU.

**Listed but unchecked,** with the reason in the column *Why not checked*:

| Reason | How it can be checked |
|---|---|
| Privileged account (`adminCount = 1` or a member of a protected group) | only by hand |
| Protected from accidental deletion (would not be moved), or the protection cannot be read | only by hand |
| Logged on recently (a domain controller saw it, or *Next* found a newer logon) | only by hand |
| Already has a quarantine note | only by hand |
| Service account: a user with a service principal name (SPN) or a password that never expires; a failover cluster object | by hand, or switch off *Leave unchecked → Service accounts* |
| Created recently (by default within 180 days) | by hand, or switch off |
| Password changed within the inactivity period (the account is probably used) | by hand, or switch off |

The switches of *Leave unchecked* change only the boxes, not the list, and are not remembered. **Select suggested** checks
the rows without a reason that counts (never a privileged or protected one), **Clear** unchecks all of them. The status
line gives the totals: listed, checked, privileged, protected and disabled already. A click on a column header sorts the
rows; a double-click on a row (or Enter) opens its properties.

### 5.4 Quarantine and the note

- **Quarantine OU** (*Choose OU…*) – an OU or container of this domain, other than the domain itself and not inside *Domain
  Controllers* (`Builtin` and `LostAndFound` are refused too). *Next* checks it again. The program's settings remember it.
  Create a new OU first (*New*).
- **Note added to the description** – one line of at most 200 characters (by default "Disabled: inactive account"). The
  description is never overwritten or shortened; it gets an addition:
  `old description | note [Sternik AD quarantine 2026-12-28; from OU=Biuro,OU=Firma]`. The marker
  `[Sternik AD quarantine …]` is always the same, in any interface language, and must not be typed into the note.
- **Note where the object was** (on by default) – adds `from …`, the container the object was moved from.

### 5.5 Preview, execution, undo

*Next* reads the checked accounts again. If one is gone, was moved, signed in later or has a new reason, the row shows the
new state, its box is cleared and nothing is planned – check the list and press *Next* again.

For every account the plan has the disable and the note (one operation), then the move; if the first fails, the object stays
where it is. An object **protected from accidental deletion** that you checked by hand is disabled and noted but not moved
(the program never removes the protection). A checked privileged account gets a warning too. If the quarantine OU already
holds an object of the same name, or two objects to be moved have the same name, those objects get an error and are not
changed at all. So is a description that would not fit in the attribute or has several values.

*Execute* (Enter does not press it) asks you to type the number of objects, because objects are moved. Then there are the
results and *Undo*, which moves the objects back, restores the descriptions and enables the accounts – while the window is
open. Later the note in the description is what you have: the date and the container the object came from.

### 5.6 Data and limitations

- The search results live only in the window's memory; only the chosen quarantine OU (stored relative to the domain), the
  note text and the numbers of days go to disk.
- You need the permissions to disable accounts, write the description and move objects; without them the object gets an
  error in the results.
- Not there yet: removing group memberships, contacts and groups, handing accounts over from the *Computer review*,
  exporting the list.
- In a child domain the window does not see membership of groups of the forest root domain (`adminCount` still counts).
- Not confirmed on a Windows Server domain: how `lastLogonTimestamp` behaves, the nested membership queries and the reading
  of permissions with many objects, delegated permissions, the domain controller refusing to move protected objects and
  the effect of the move on group policies. The interface tests pass on Windows.

### 5.7 Deleting after quarantine

*Tools → Delete quarantined accounts…* or the command palette (Ctrl+K): **Delete quarantined accounts…** (command
`tools.quarantineDelete`; there is no item in the tree). The window lists the accounts that have stayed in the quarantine OU
for a long time and deletes the ones you check. Nothing is deleted on its own, and there is no schedule.

**The list.** Choose the **quarantine OU** (*Choose OU…*; remembered together with the one of the wizard) and **In
quarantine for more than (days)** (90 by default, from 30 to 3650), then press **Find** (F5). Listed are the disabled
users and computers of the OU and of the OUs below it whose description holds a note of the wizard (5.4) older than that
number of days; the day is that of the newest note. The accounts that are never listed (5.3) are not listed here either.
The status line says how many were noted too recently.

**Which have a box.** Nothing is checked after *Find*. These accounts are listed **without a box**, with the reason in the
column *Why not*:

- privileged (`adminCount = 1` or a member of a protected group);
- protected from accidental deletion, or the protection cannot be read (to delete it, first clear *Protect object from
  accidental deletion* in its properties);
- a child object is protected, its protection cannot be read, or it is a user, computer, group or managed service account;
- a logon on or after the day of the note (`lastLogonTimestamp`; after *Next* also the exact `lastLogon`);
- a password set on or after the day of the note;
- created after the day of the note (the note cannot be its own).

**Select all eligible** checks the rows without a remark. Two kinds need a tick of your own: **service accounts** (a
service principal name, a password that never expires, a failover cluster object) and **accounts with child objects**. The
column *Child objects* shows their number and kinds, for example the BitLocker recovery information below a computer. Such
a box is off until **Also delete child objects** is switched on (off every time the window opens); deleting the computer
then deletes its recovery keys. The program never reads a recovery password. **Clear** unchecks all rows.

**Next and Execute.** *Next* reads the OU and the checked accounts once more (the same object at the same place, still
disabled, the same description, the same child objects, no new reason) and the last logon from all domain controllers. If
anything differs, the rows show it, their boxes are cleared and nothing is planned. A domain controller that does not
answer does not block; the preview says how many answered, or that the list of domain controllers could not be read and
only the window's controller was asked (the column then says *other DCs not asked*). *Execute* (Enter does not press it)
always asks you to type the number of objects. Without the AD Recycle Bin it then asks once more (Enter answers *No*). Then
the accounts are read once again: a change deletes nothing (go *Back* to the list, which shows it), and a read that fails or
is stopped deletes nothing either, after which *Execute* can be pressed again. Nothing is deleted either when that last read
can ask fewer domain controllers than *Next* did (the list can no longer be read, or a controller that answered no longer
does): go *Back* and press *Next* again, and the preview says what can be read.

**There is no undo.** The program cannot undo a delete, and the window has no *Undo* button. Only the **AD Recycle Bin**
brings objects back (*Tools → AD Recycle Bin…*, Ctrl+Shift+R), for as long as it keeps them (the preview says the number of days when it can
be read), child objects together with their parent. **When the AD Recycle Bin is off** (or its state cannot be read), the
window shows a warning bar: a deleted object cannot be restored in full – group memberships, most attributes and the
password are lost. Every other delete confirmation of the program warns the same.

**Data and limitations.**

- The list lives only in the window's memory; only the quarantine OU (stored relative to the domain) and the number of days
  go to disk.
- You need the right to delete the objects (and their child objects); without it the object gets an error in the results.
- The change engine does not compare values before a delete. The reads above are the last checks: a change or a logon in the
  moment between the last read and the delete is not seen. A child object added in that moment to an account that is deleted
  with its child objects goes with it.
- Not there yet: scheduled or automatic deletion, removing group memberships first, contacts and groups, the DNS records and
  DHCP leases of deleted computers, exporting the list.
- Not confirmed on a Windows Server domain: how the last logon looks after months in quarantine, whether delegated operators
  can read the protection of BitLocker recovery objects (if not, the computer has no box), the rights for deleting an object
  with its child objects, reading how long the Recycle Bin keeps objects, and restoring a deleted computer with its child
  objects. The interface tests of this window pass on Windows in CI.
