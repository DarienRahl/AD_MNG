# Helpdesk: history, LAPS, BitLocker and password policy

Four read-only views for everyday support work, and one write (*Expire now*, through the change plan). Everything is
read live from the domain controller of the connection window, kept in memory while it is shown and never written to
disk. The design note is [p5-helpdesk.md](../dev/p5-helpdesk.md).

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

## 5. Secrets and privacy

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

## 6. Limitations and pilot

The test lab has no Windows replication metadata and no LAPS schema, so only a Windows domain can confirm:

- the history of attributes and of group members, and reading many linked values,
- the Windows LAPS and legacy LAPS formats, what a helpdesk account gets back without the right, and that *Expire now*
  makes the computer change its password,
- the BitLocker recovery objects, the speed of the search over a large domain and the delegation of the recovery
  password,
- who can read fine-grained policies. If a domain controller gives an account that may not read them no information at
  all, the program cannot tell and shows the domain policy: check this in the pilot.
