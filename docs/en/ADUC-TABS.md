# Rarer property tabs: Dial-in, UNIX and password replication

Three tabs that *Active Directory Users and Computers* (ADUC) has and Sternik AD lacked. The values are read live from
the domain controller of the connection window, kept in memory only while shown and never written to disk. Changes go
through the change plan, as on the other tabs: validated, written to the session log and the PowerShell history. Design
note: [p6-aduc-tabs.md](../dev/p6-aduc-tabs.md).

## 1. Where the tabs are and when

The tabs are in the property sheet of an object (double click, *Properties*, Alt+Enter or the command palette). There is
no new command or window.

| Tab | Objects | When it shows |
|---|---|---|
| *Dial-in* | user, inetOrgPerson, computer | the schema defines `msNPAllowDialin` |
| *UNIX Attributes* | user, inetOrgPerson (all fields); group (GID only) | the schema defines `uidNumber` and `gidNumber` |
| *Password Replication Policy* | computer that is a read-only domain controller (RODC) | the schema defines `msDS-RevealOnDemandGroup` |

Without a schema that was read the tabs are not there – the attributes are still in the *Attribute Editor*.

## 2. Dial-in

- ***Network access permission*** (`msNPAllowDialin`): allow access, deny access, or control it through NPS network
  policy (the attribute is then removed).
- ***Callback options*** (`msRADIUSServiceType`, `msRADIUSCallbackNumber`): no callback, set by the caller, or always
  call back to a number. The last one needs the number.
- ***Static IP address*** (`msRADIUSFramedIPAddress`): an IPv4 address of four numbers; short forms are refused.
- ***Static routes*** (`msRADIUSFramedRoute`): the list of routes. A new one is added from four boxes: destination,
  prefix length (0–32), gateway (empty means 0.0.0.0) and metric (empty means 1). *Remove* (Delete) takes the selected
  one off. A value of an unknown form is shown as text: it can be removed, not edited.

Only the parts that were changed are written.

## 3. UNIX attributes

- ***User ID (UID)*** (`uidNumber`) and ***Primary group ID (GID)*** (`gidNumber`): numbers from 0 to 2147483647; an empty
  box clears the attribute. Next to the GID you see the name of the group that has it. *Choose group…* puts the GID of
  the picked group in the box; a group without a GID is refused with a message.
- ***UNIX home directory*** and ***Login shell*** (`unixHomeDirectory`, `loginShell`): ASCII text.
- ***Groups with a GID***: a read-only list of the account's direct groups that have a GID, with the primary group
  (marked). Double click, Enter or *Properties* opens the group.

A group has only its GID on this tab.

After *Apply* the program warns when another object of the domain already has the written `uidNumber`, or the `gidNumber`
of a group (or the same number is written to several objects at once). The warning does not block the write. The
`gidNumber` of a user may repeat. The same check runs in the bulk editor and in CSV import.

## 4. Password replication policy

The tab of a read-only domain controller has two parts.

***Policy.*** The list *Passwords may be cached* (`msDS-RevealOnDemandGroup`) and the list *Passwords are never cached*
(`msDS-NeverRevealGroup`). The denied list wins, and members of nested groups are not expanded here. *Add* picks users,
groups or computers, *Remove* (Delete) removes, *Properties* (Enter, double click) opens the entry. The changes wait,
marked, for *OK* or *Apply* and are written as additions and removals – never as a replacement of a whole list, so a
change made meanwhile by someone else is kept.

The program asks for confirmation when a privileged or very broad account or group (for example *Domain Users*) is to be
added to the allowed list, and when a default entry (for example *Administrators*) is to be removed from the denied
list. Declining stages nothing from that pick. After *Apply* the change plan says the same as a warning.

***Accounts with passwords on this controller.*** A read-only list (`msDS-RevealedList`), read only when that part is
opened; *Refresh* reads it again and, while it reads, the same button cancels. *Copy name* (Ctrl+C) copies the names of
the selected accounts.

## 5. Permissions and changes

A field you may not write is read-only, with a lock and the reason, as on the other tabs. Every write goes through the
change plan: validation, session log and PowerShell history. Like other changes from a property sheet, they cannot be
undone with one command yet – the session log shows the values before and after.

Only *OK* and *Apply* write. Nothing is written by looking at the tabs.

## 6. What the tabs do not do

- There are no Remote Desktop Services tabs (*Environment*, *Sessions*, *Remote control*) and no COM+ tab.
- *Dial-in* does not handle caller ID, IPv6 attributes or the "saved" values `msRASSaved*`.
- *UNIX* does not handle the NIS domain, UNIX members of a group (`memberUid`), computer objects or picking a free number
  for you.
- *Password Replication Policy* has no *Advanced* dialog (accounts only authenticated, resultant policy of one account,
  prepopulating passwords) and no CSV export. The attribute `msDS-RevealedUsers` is not read.

## 7. Limitations and pilot

The tabs have not been seen on a Windows Server domain yet. The tests run against the fake directory, and the interface
tests need Windows. A real domain with an NPS server and an RODC has to confirm:

- ADUC shows what Sternik AD wrote, and the other way round (static address, routes, callback mode), and NPS honours it;
- the auxiliary classes `posixAccount` and `posixGroup` let the UNIX attributes be written, and SSSD or winbind reads
  them as expected;
- the form and ranging of `msDS-RevealedList`, who may read it, and which delegated accounts may write each tab.
