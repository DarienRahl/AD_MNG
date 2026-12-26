# Helpdesk: history, LAPS, BitLocker, password policy and permission options

Four read-only views for everyday support work, one write (*Expire now*, through the change plan) and the permission
options of accounts, groups and objects (chapter 5, also through the change plan). Everything is read live from the
domain controller of the connection window, kept in memory while it is shown and never written to disk. The design notes
are [p5-helpdesk.md](../dev/p5-helpdesk.md) and [p5-acl.md](../dev/p5-acl.md).

## 1. History of an object

**Where:** the *History* tab of the properties of any object.

- **Attributes**: when each attribute was last changed, on which domain controller (with its site) and in which version.
- **Linked values**: members, manager and other linked values with the object they point to, its state (*Present* or
  *Removed*), when it was added, removed and last changed, and on which domain controller. A deleted object is shown
  with the name it had and marked as deleted.
- Active Directory keeps **no old values and no author** in this metadata – the tab says so. For who changed what and
  from where use [Sternik Watchdog](WATCHDOG.md) or the event logs ([EVENT-LOGS.md](EVENT-LOGS.md)).
- At most 10 000 linked values are read; the tab says when there are more, and when some values could not be read.
- A domain controller that returns no metadata (the test lab's Samba, or missing permission) says so instead of showing
  an empty history.

The tab reads when it is first shown; its *Refresh* button reads it again.

## 2. LAPS

**Where:** the *LAPS* tab of the properties of a computer.

One card per LAPS that the schema has: **Windows LAPS** and **Microsoft LAPS (legacy)**, each with the expiry time
(highlighted when it has passed).

- The password is read **only when you press *Show* or *Copy password***. It is masked until then; *Hide* masks it
  again. After a read the card also shows the managed account and when the password was set.
- A password can be missing: the program says whether it may not be read, is not stored, is in a format it does not
  know, or is **encrypted** (Windows LAPS with password encryption). Sternik AD does not decrypt encrypted passwords
  yet – read them with the Windows tools (`Get-LapsADPassword`).
- ***Expire now*** sets the expiry time to the current moment, so the computer changes the password at its next policy
  processing (about an hour). It asks first, writes only the expiry attributes your account may write (and says which
  LAPS it leaves out), and goes through the change plan: the session log and the PowerShell history record it. The button
  is off when no expiry time is stored or you may not write it, and the tab says why.

The computer's *Status* tab still says only whether the computer has LAPS at all, without reading a password
([COMPUTERS.md, chapter 2](COMPUTERS.md#2-computer-properties)).

## 3. BitLocker recovery keys

### Keys of a computer

**Where:** the *BitLocker* tab of the properties of a computer.

One card per recovery key stored under the computer, newest first: the **key ID** (with a copy button), when it was
saved, the volume ID and the **recovery password**, read only on *Show* or *Copy password*. A computer without keys, or
an account that may not see them, gets the same sentence: the domain controller does not tell the two apart.

### Search by key ID

**Where:** *Tools → Find BitLocker recovery key…*, the command palette (Ctrl+K) or the context menu of the domain node
of the tree.

Type the **first 8 characters** of the key ID from the recovery screen, or the whole ID, and press *Search* (or Enter).
The whole domain is searched; no password is read. Each result shows its computer – *Computer properties* opens it – and
the same card as on the computer's tab. At most 100 results are shown; type the whole ID to narrow the search.

## 4. Password policy

### The policy of a user

**Where:** the *Password policy* tab of the properties of a user (or `inetOrgPerson`).

The policy that applies to the account: the **domain policy**, or a **fine-grained password policy** with its name and
precedence, and its settings (length, history, complexity, age, lockout threshold, duration and counter reset). When a
fine-grained policy applies but your account cannot read it, the tab says that the policy is unknown and **does not**
show the domain's settings as if they applied.

### The policies of the domain

**Where:** *Tools → Password policies…*, the command palette or the context menu of the domain node.

The domain password and lockout policy, and the fine-grained policies by precedence with their settings and the users and
groups they apply to. By default only Domain Admins can read the fine-grained ones; others see the sentence that there
are none or that they may not read them. F5 (or *Refresh*) reads again.

## 5. Permission options

Three options of ADUC that are not attributes but entries in the permissions of an object.

| Option | Where in the properties | Objects |
|---|---|---|
| *Protect object from accidental deletion* | *Object* tab | every object except the domain itself |
| *User cannot change password* | *Account* tab, among the account options | users and `inetOrgPerson` |
| *Manager can update membership list* | *Managed By* tab of a group, under the manager | groups with a manager |

- Each box is read from the permissions when the properties open. An option that is only partly set has a box with
  three states that shows the mixed (indeterminate) mark – it is not an unticked box – and the reason under it (for
  example only one of the two rights is denied, or the parent container has no entry); clicking goes through off and on
  back to what was read. Where an option does not apply, or your account may not change the permissions, the box is
  locked and says why. A locked box with the mixed mark is an option whose state could not be read (or is still being
  read).
- *Apply* goes through the change plan: it is checked first, and the session log records it with its PowerShell
  equivalent.
- Protecting an object changes its parent container too: an entry there denies deleting child objects. Turning
  protection off leaves that entry, as ADUC does.
- Changing or clearing the manager of a group moves the permission: the new manager gets it and the old one loses it.
- *User cannot change password* cannot be combined with *User must change password at next logon*.
- **Protection does not cover deleting a whole subtree.** *Also delete everything inside the containers (tree delete)*
  removes protected objects inside the container as well, and the program does not warn about it yet.
- A new organizational unit is not protected automatically (ADUC ticks the box in its dialog): tick it in the
  properties afterwards.

### Several objects

**Where:** *Permission options…* in the context menu of the list, the *Action* menu or the command palette (Ctrl+K), for
the selected objects. In the bulk editor the same is the operation *Permission option* (*Add operation*).

The window reads the selected objects and shows, for each of the three options, how many have it on, off or partly set,
cannot be read or are not applicable (with the reasons). Choose *Leave unchanged*, *Turn on* or *Turn off* for each and
press *Apply*. For several objects the bulk editor opens with the preview of the change plan – every entry that will be
added or removed, including the entry of a parent container – and executes it, with results, retry and undo, as any
other bulk change. For one object it is written at once. An option that cannot apply to one of the objects is reported
in the preview.

## 6. Secrets and privacy

- LAPS passwords and BitLocker recovery passwords are read only when you ask, one at a time, and never appear in logs,
  the status line, notifications, the session log, exports or problem reports.
- *Copy password* uses the protected clipboard path: the value is left out of the clipboard history and the cloud
  clipboard and removed after 60 seconds.
- Shown values are dropped on *Refresh*, on a new search, when the window or the properties close, when the object is
  deleted and when the session ends.
- Reading a password leaves no entry in the program's session log (whether the domain records such reads depends on its
  auditing).
- Your own account's rights apply. LAPS and BitLocker values are confidential attributes: what you may read is what has
  been delegated to you.

## 7. Limitations and pilot

The test lab has no Windows replication metadata and no LAPS schema, so only a Windows domain can confirm:

- the history of attributes and of group members, and reading many linked values,
- the Windows LAPS and legacy LAPS formats, what a helpdesk account gets back without the right, and that *Expire now*
  makes the computer change its password,
- the BitLocker recovery objects, the speed of the search over a large domain and the delegation of the recovery
  password,
- who can read fine-grained policies. If a domain controller gives an account that may not read them no information at
  all, the program cannot tell and shows the domain policy: check this in the pilot.
- the permission options: that ADUC shows the same boxes for what the program writes, including entries Windows merged
  and partly set options, that a user who cannot change the password is stopped at the Windows logon screen, what a
  delegated account may change, and the exported `Set-Acl` script.
