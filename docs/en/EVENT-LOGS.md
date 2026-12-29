**English** · [Polski](../DZIENNIKI-ZDARZEN.md)

# Event logs in Sternik AD

Starting with track **E**, Sternik AD reads the event logs of domain controllers, servers and workstations, as well as
`.evtx` files – without Event Viewer and without installing anything – and **analyzes** them right away: **the lockout
source** (with a jump to the source computer), **failed logons** (password guessing, password spraying, account
enumeration, success after a series of failures), the **account and group history** (changes and logons of a user,
membership changes of a group), **logons on a computer** (who logged on to it, when, how and from where) and **hardening
readiness** (who will stop working without RC4, NTLMv1 or unsigned LDAP).
This is a **separate feature, independent of Sternik Watchdog**: the
Watchdog continuously collects selected DC events and keeps their history, whereas the event logs in Sternik AD are for
ad hoc investigation – any channel, any computer, history reaching as far back as the log itself.

Developer specification (in English): [dev/e-event-logs.md](../dev/e-event-logs.md).

---

## 1. Where it is in the program

| Place | What it gives |
|---|---|
| *Tools → Event logs…*, palette `events.open` | the **Event logs** tab (the reader, chapter 3) |
| *Tools → Failed logons…*, palette `events.failedLogons` | the **Failed logons** tab (chapter 5) |
| *Tools → Hardening readiness…*, palette `events.hardening` | the **Hardening readiness** tab (chapter 8) |
| The user's context menu, the *Account* tab in properties, *Account review* (locked accounts), palette `events.lockout` | **Find the lockout source…** – the **Lockout source – <account>** tab (chapter 4) |
| *Action*, the context menu of a user or group, palette `events.history` | **History in DC logs…** – the **DC log history – <name>** tab (chapter 6) |
| The computer's context menu, the *Status* page in properties, palette `events.computer` | **Event log of this computer** – the reader set to this computer (launching Event Viewer remains) |
| *Action → Computer*, the computer's context menu, the context menu of *Computer review*, palette `events.computerLogons` | **Logons on this computer…** – the **Logons on <name>** tab (chapter 7) |

Each tab belongs to its connection window and uses its credentials.

## 2. Requirements

- **Sternik AD running on Windows** and the window connected with a Windows account or domain credentials (Kerberos
  logon; a window connected with a distinguished name – a simple bind – cannot read logs). Computers are given by their
  **full DNS name** (`waw-pc001.contoso.test`) – Kerberos does not work with an IP address or a short name.
- On the computers being read (DCs too):
  - firewall rules from the **Remote Event Log Management** group (RPC, RPC endpoint mapper, named pipes) – preferably
    only from the subnet of the administrators' workstations;
  - the operator's account in the **Event Log Readers** group – sufficient for the *Security* channel, domain
    administrator permissions are not needed. On a DC it is worth using a separate domain group nested in *Event Log
    Readers* and treating it as Tier 0 (DC logs show administrators' actions).
- When something is missing, the tab says what: the computer does not respond, no RPC connection (firewall or the
  computer is off), access denied (group, channel permissions), no such channel, the computer rejected the query – always
  with a hint on what to do.
- **The analyses need auditing on the DCs**: lockouts 4740 – *User Account Management* (success); 4771 – *Kerberos
  Authentication Service* (failure); 4776 – *Credential Validation* (failure); 4625 – *Logon* (failure); 4624 – *Logon*
  (success). The tabs show whether these events are recorded at all (chapter 4). Auditing settings are changed in the GPO
  security settings editor
  ([GROUP-POLICY.md, chapter 10](GROUP-POLICY.md#10-security-settings-local-groups-rights-account-policies-auditing-services)).
  The account and group history needs more subcategories (chapter 6), the logons on a computer need auditing on that
  computer (chapter 7), and the hardening readiness needs more auditing and a diagnostic setting (chapter 8).

## 3. The reader – the "Event logs" tab

- **Sources:** all domain controllers (the PDC emulator highlighted), computers entered by full DNS name or picked from AD
  (*Pick from AD…*) and `.evtx` files (*Open .evtx file…*; the file is read from the oldest events). When the list of
  domain controllers cannot be read from the configuration partition, only the window's domain controller is listed as one
  (others can be added by full DNS name). The tab says so above the sources; once that controller is searched, the status
  line and the exports name what was read and claim nothing about other domain controllers.
- **Query:** the channel (a list of common channels or *Load channels* of the computer), time (*Last hour*, *Last 24
  hours* – the default, *Last 7 days*, *Custom*), identifiers (`4625, 4740, 4768-4771`), levels, providers, auditing of
  successes or failures, and for the *Security* channel also the account, SID, IP address and workstation. The program
  builds an XPath query from these and inserts the values safely (they cannot be used to change the query). **XPath mode
  (expert)** accepts your own expression after a syntax check; the target computer verifies the rest (in this mode the
  time range from the list does not apply).
- **Search** reads at most four computers at once, with progress for each; the status line under the header says how many
  sources are done and how many events were read, and its *Stop* (or *Search* itself, which is its *Cancel* while the read
  runs) stops the read on the target computers. A source that could not be read is named by the line; the reason is in the
  row of the source under *Coverage and access*. The same line serves the lockout investigation and the failed logons.
  Results: a shared **timeline** of all sources (newest first), at most 50,000 events – with more, the tab says how many
  were skipped and asks you to narrow the query. *Ctrl+F* filters the loaded events.
- **Event details:** all fields by name with explanations of the codes in plain language (e.g. `0xC000006A` – wrong password,
  Kerberos `0x18`, logon types, encryption types with weak RC4 and DES marked), accounts and SIDs linked to AD objects,
  **Show message** – the full description of the event read from the computer.
- **Coverage and access:** for each source the oldest event, the number of events, the size, the log mode (overwriting,
  archiving, no overwriting) and the warning *"DC01 reaches back only 6 hours"* when the range starts earlier than the
  log; on an error – the cause and a hint.
- **Saved queries:** name, channel, identifiers, levels, providers, conditions and XPath as typed, and the list of
  computers (without file paths and without values read from the logs).
- **Export** to CSV or HTML only to a file chosen by the operator; the file begins with a note that it contains personal
  data (accounts, addresses, computer names).

## 4. Lockout source

**Check** does in one step what usually takes LockoutStatus and EventCombMT:

1. Reads the account and the lockout policy (the domain policy or the account's fine-grained password policy – PSO).
2. On **every domain controller** reads the account state: locked or not, the bad password counter, the time of the last
   bad password and of the last logon; points to the DC where the lockout was recorded (the `lockoutTime` replication
   metadata).
3. Reads the *Security* logs of all DCs (the PDC emulator and the DC where the lockout was recorded first): lockouts
   4740, unlocks 4767, failed attempts 4771, 4776 and 4625 of this account in the range (by default 24 hours before the
   last lockout). Then on each DC that was read it briefly checks (one event of any account) whether the required events
   that were absent from the read are in the log at all, and reads the failed attempts of all accounts from a few of the
   most frequent sources (proxy server detection).
4. Shows:
   - **Summary** – whether the account is locked now and on which DCs, the last lockout, the lockout threshold and window.
   - **Sources of the attempts** in order of importance: the calling computer from 4740, the IP address from 4771, the
     workstation from 4776 and 4625 – with the number of attempts, bad passwords, attempts before the lockout, times,
     controllers and explained codes. Hints: *probably a proxy server* (Exchange, ADFS, NPS, Remote Desktop Gateway – by
     name or by many accounts from the same source), *domain controller – only relayed the attempt*.
   - **Timeline**, the table of **domain controllers** (account state and log coverage) and **notes**: missing calling
     computer, gaps in log coverage, a full log without overwriting, the oldest events skipped (memory limit), attempts
     despite the lockout (*most likely a saved password – service, scheduled task, mapped drive, phone*), time
     difference, threshold 0. A copy of an NTLM failure that another DC retried on the PDC emulator counts once. *Locked
     now* means the state at the moment of the check, also for a custom range.
   - **Auditing on the domain controllers**: for each DC and required event – *seen*, *no event of any account although
     the log covers the window – probably not audited* (only after a check without the account filter) or *unknown*; with
     a jump to the Group Policy model of the DC (*Show in model*) and to *Group Policy diagnostics*.
5. **Check the source computer** (for a computer or an IP address – the name is resolved through DNS): through remote
   actions ([COMPUTERS.md](COMPUTERS.md)) shows this account's **sessions**, **services** and **scheduled tasks** running as
   this account (with tasks that have a saved password marked); *Open remote actions* opens the computer's window.

**When the list of domain controllers cannot be read**, only the window's domain controller is asked about the account's
state, and the logs are read from it and from the controller where the lockout was recorded. The summary, the notes and the
exports name the controllers asked and never say that the account is not locked, or has no source of attempts, anywhere else.

**The counters of many accounts at once** are in *Account review* (*Tools → Account review…*): on the *Locked out now* list the
button **Bad password attempts (all DCs)** reads `badPwdCount` and `badPasswordTime` of the selected accounts (of the whole
list when nothing is selected) from every domain controller. The column *Bad passwords (per DC)* lists the controllers with a
count (`dc01…: 5; dc02…: 2`) and those that do not have the account or did not answer; *Last bad password* is the newest
attempt with its controller. The counts are not added up, because the PDC emulator also counts failures that other DCs forward
to it. A successful logon resets a controller's count but keeps the time of the last bad password. Without the right to read
these attributes a controller looks as if it counted no attempt. When the list of domain controllers cannot be read, only the
window's controller is asked and both columns say so. The read runs only on request, *Stop* leaves the list unchanged, and
unlocking an account drops its values. An account that changes while the controllers answer gets no values from that read; the
status line says how many, and you can read again. The columns are part of the CSV export.

A locked account can be unlocked with the ordinary command (through the change plan preview). When the window is
connected to Sternik Watchdog, *History in Watchdog* shows a longer history of account changes and lockouts.

## 5. Failed logons

For the chosen range (*Last hour*, *Last 24 hours*, *Last 7 days*) the tab reads the failures 4625, 4771, 4776 and 4768
from all DCs, and then successful logons only of the accounts that could have been guessed. Findings:

- **Password guessing** – many bad passwords of one account from one source;
- **Password spraying** – many accounts from one source in a short time, a few attempts per account (fewer than the
  password guessing threshold, so also "lockout threshold − 1"); one finding per source and continuous period;
- **Account enumeration** – many nonexistent names from one source; the names of nonexistent accounts are hidden until you
  click *Show* (they are sometimes passwords typed into the name field);
- **Success after failures** – a successful logon from the same source after a series of attempts.

Each finding has a severity, an explanation, accounts, numbers, times, codes and a list of events; the severity counters
filter the list, and there are also filters by kind and by text, *Top accounts*, *Top sources* and *Failure codes*.
**Thresholds** (expandable) change the sensitivity. The addresses of domain controllers are counted but are not findings
(DCs only relay attempts); a copy of an NTLM failure retried on the PDC emulator counts once, and a ticket denial for a
disabled, expired or locked-out account (4768 `0x12`) is counted but is not a password attempt. Auditing of successful
logons is checked separately, without the account filter (one event per DC). Caveats: NAT, VPNs and proxy servers combine
many users under one address, and the workstation name in 4776 is supplied by the client. When the list of domain
controllers cannot be read, only the window's domain controller is read: the summary, the notes and the exports say so, and
an empty list does not mean that there was no attack.

## 6. Account and group history

**History in DC logs…** answers what happened to an account and from where it logged on, and who changed the members of a
group, from the *Security* logs of every domain controller of the window's domain. It is read only.

**Where:** *Action → History in DC logs…*, the context menu of a user or group on a list and the command palette
(`events.history`). It takes the one selected user or group, else asks you to pick one from AD. There is one tab per
object; it reads when it opens, and *Check* (or F5) reads again.

**Range:** *Last hour*, *Last 24 hours* (the default), *Last 7 days* or *Custom* dates (the *To* day is read whole). *Include
service tickets (4769)* is off by default: there are very many of them, and they show which servers a person used.

### What is listed

| Object | Lists |
|---|---|
| User | **Changes**: account created (4720), enabled (4722), disabled (4725), password changed (4723) or reset (4724) – also the failed attempts –, locked out (4740), unlocked (4767), logon name changed (4781), deleted (4726, seen only for a restored account), added to or removed from a group. **Logons**: to a DC (4624, failed 4625), Kerberos ticket (4768), failed Kerberos pre-authentication (4771), NTLM check (4776) and, when asked, service ticket (4769), with a summary of the **sources** |
| Group | **Changes** only: member added or removed, for global, domain local and universal security and distribution groups (4728, 4729, 4732, 4733, 4746, 4747, 4751, 4752, 4756, 4757, 4761, 4762) |

- A change shows the time, the DC, who did it, the member, the object, the details (old and new logon name, the computer a
  lockout came from), success or failure and the event ID. *Properties of the group…* (in a group's history *Properties of
  the member…*), or Enter, opens the other object of a membership row.
- A logon shows the time, the DC, the kind, the result and the explained code, the source, the client address with its DNS
  name (looked up now, at most 64 addresses), the workstation, the logon type and the service. **Sources** counts successful
  and failed attempts from each source, with the first and the last.
- The **Result** list (*All*, *Successful*, *Failed*) narrows the logons and the sources; **Ctrl+F** narrows all three lists.
- *Export changes to CSV…* and *Export logons to CSV…* write the rows shown to a file you choose; the first line says that it
  holds personal data.

### How it reads

The changes of all DCs are read first and shown as soon as they are there, then the logons on the DCs that answered, then
short checks of what the DCs record. *Stop* keeps what was read and says that it is partial. The tab **Domain controllers**
shows each DC's state, events, coverage and error. Each of the two reads keeps at most 50,000 events; when more were found,
a note says so. An empty list never means that nothing happened: it says how many DCs were read and whether the read is
complete. When the list of domain controllers cannot be read, only the window's domain controller is read: the tab names it
instead of counting and claims nothing about the others.

### What must be audited

The advanced audit policy of the DCs (GPO security settings editor,
[GROUP-POLICY.md, chapter 10](GROUP-POLICY.md#10-security-settings-local-groups-rights-account-policies-auditing-services)):

| Events | Audit subcategory |
|---|---|
| 4624, 4625 | Logon (success, failure) |
| 4768, 4771 | Kerberos Authentication Service (success, failure) |
| 4769 (when asked) | Kerberos Service Ticket Operations (success) |
| 4776 | Credential Validation (success, failure) |
| 4720, 4722–4726, 4740, 4767, 4781 | User Account Management (success; failure for failed password changes and resets) |
| 4728, 4729, 4732, 4733, 4756, 4757 | Security Group Management (success) |
| 4746, 4747, 4751, 4752, 4761, 4762 | Distribution Group Management (success) |

The tab says what it saw. For logon events: *seen*, *probably not audited* (only after a check without the account filter,
on a log that covers the range) or *unknown*. For changes: *an event of this subcategory was read* or *it cannot be told
whether it is audited* – changes are rare, so a quiet DC proves nothing. *Show in model* opens the Group Policy model of
that DC.

### How far back a DC goes

A DC keeps its *Security* log only as far as the maximum size and the retention mode of the log allow; on a busy DC that can
be a few hours. The oldest event of each DC is shown in *Coverage and access*, and a warning appears when the range starts
earlier. A longer history needs a larger log (Group Policy) or a collector: when the window is connected to Sternik
Watchdog, *History in Watchdog* shows the changes of the object that the service has kept.

### What leaves no event, and what is not read

- A change of the primary group, and memberships removed because an account was deleted, leave no event; only the direct
  group of a membership change is logged, not what it means for nested groups.
- A logon with cached credentials asks no DC. A logon to a workstation or a server shows on a DC as a Kerberos ticket or an
  NTLM check; its 4624 is in that computer's log (read it with the reader, chapter 3).
- A change is logged only on the DC where it was made (a lockout also on the PDC emulator, so it can be listed twice), so a
  DC that could not be read can hide it.
- Events matched by the logon name (NTLM checks, 4625, failed ticket requests and service tickets) are searched by the
  current name: after a change of the logon name, those under the old name are not read. A 4776 names no domain, so an
  account of another domain with the same name can appear.
- The log compares these names letter case included, so only some forms are searched: the logon name as stored, all in
  lower case, all in upper case and with each part capitalised (`Jan.Kowalski`), and the UPN as stored, all in lower case
  and with the part before `@` capitalised. An event with the name typed any other way, such as `Jan.kowalski`, is not
  read, so an empty list does not mean that nobody tried to sign in under that name.
- Not in this stage: computer and service accounts, contacts, renames and moves of objects and changes of other attributes,
  deleted accounts, and DCs of other domains of the forest.

## 7. Logons on a computer

**Logons on this computer…** answers *who logged on to this computer, when, how and from where*, from the logs of the
computer itself. It is read only: there is no change plan and nothing in AD changes. The DCs' view of the same logons is
the account history (chapter 6).

**Where:** *Action → Computer → Logons on this computer…*, the same place in the context menu of a computer on a list, the
context menu of a computer in *Computer review*, and the command palette (`events.computerLogons`). It takes the one
selected computer, else asks you to pick one from AD. There is one tab per computer; it reads when it opens, and *Check*
(or F5) reads again. The computer needs a full DNS name in AD; without one nothing is read and the tab says so.

**Range:** *Last hour*, *Last 24 hours*, *Last 7 days* (the default – a session often starts days before the question) or
*Custom* dates (the *To* day is read whole).

### What is listed

One row per **session**, the newest first:

| Column | What it shows |
|---|---|
| Account | `DOMAIN\name`; a local account shows the computer name as its domain |
| Kind | at the console, Remote Desktop, cached credentials, run as, logon by a program, unknown |
| Start, End | local time. A start the logs do not hold reads *before the range or not logged*; an end found through a restart or a reused ID reads *no later than …* |
| State | logged off, ended by a restart, ID used again, or **no logoff logged**; also *screen locked* and *disconnected* |
| Client | the client's address (and its name, when a reconnect gave one); *local* for the console |
| Source | the Security log, the Remote Desktop log, or both |
| Logon ID | as logged (an administrator with UAC has two) |

- A session whose start the logs do not hold has the kind *unknown*, unless its logoff says Remote Desktop or cached
  credentials, or the Remote Desktop log shows it: an interactive logoff is also *run as* and a program's logon.
- *No logoff logged* does not mean that the account is still logged on: the log may be incomplete or the computer may have
  been switched off. **Remote actions** shows who is logged on now.
- *Only without a logged logoff* and **Ctrl+F** narrow the list. *Account properties* (or Enter) opens the account found in
  AD by its SID. A session seen only in the Remote Desktop log has no SID and is looked up by its name, for the window's
  domain only. A local account is not found, and the tab says so.
- *Event log of this computer* opens the reader (chapter 3) on the computer. *Export to CSV…* writes the rows shown, with
  the range and what was not read, to a file you choose; its first line says that it holds personal data.

### What is read

| Pass | Log | Events |
|---|---|---|
| 1 | *Security* | 4624 and 4634 with logon types 2, 10 and 11; 4647, 4778, 4779, 4800, 4801, 4608, 1100 |
| 2 | *Microsoft-Windows-TerminalServices-LocalSessionManager/Operational* | 21, 23, 24, 25 |

4608 (Windows is starting) and 1100 (the event log service stopped) are not sessions; they end a session that was open
before a restart. The events are matched by the logon ID in the Security log and by the session ID in the Remote Desktop
log, and a session found in both logs is one row when the account and the kind agree and the starts differ by at most 30
seconds (without starts the ends are compared, and without either the last disconnect or reconnect). The system's own
accounts (SYSTEM, the service accounts, the window manager and font driver) are left out.

Each log has its own coverage and error in the tab *Coverage and audit*. A log that cannot be read does not hide the other;
when the computer cannot be reached, the second log is not asked for. *Stop* keeps what was read and says that it is
partial. Each log keeps at most 50,000 events; when more were found, a note says so. An empty list never means that nobody
logged on: it says which logs were read and whether the read is complete.

**Not listed:** network, batch and service logons (types 3, 4, 5, 8, 9), unlocking (7, 13), cached Remote Desktop (12),
failed logons (chapter 5), and many computers at once. There are also no DNS names of client addresses, no HTML export
and no entry point on the computer's *Status* page.

### What the computer must audit

| Events | Audit subcategory on that computer |
|---|---|
| 4624 | Logon (success) |
| 4634, 4647 | Logoff (success) |
| 4778, 4779, 4800, 4801 | Other Logon/Logoff Events (success) – **off by default** |
| 4608 | Security State Change (success) |
| 1100, the Remote Desktop log | no audit setting |

For 4624 and 4634 the tab says *seen*, *probably not audited* (only after a check without a filter, on a log that covers
the range) or *unknown*. Lock and reconnect events are rare, so it only says that one was read or that it cannot be told.
*Show in model* opens the Group Policy model of the computer. The audit policy is set in the GPO security settings editor
([GROUP-POLICY.md, chapter 10](GROUP-POLICY.md#10-security-settings-local-groups-rights-account-policies-auditing-services)).

### What the read needs

The computer switched on; the operator's account in its local *Event Log Readers* or *Administrators* group; the firewall
rule group *Remote Event Log Management*, which client Windows has off by default (chapter 2). A log reaches back only as
far as its size allows: the coverage rows show the oldest event and warn when the range starts earlier.

## 8. Hardening readiness

**Hardening readiness** answers *who will stop working* when you turn off RC4 and DES, NTLMv1 (or NTLM) or unsigned and
clear text LDAP. It reads the logs of **every domain controller** of the window's domain for the chosen time range, and
the accounts in AD through the window's domain controller. It changes nothing: the proposed fixes are text only.

**Where:** *Tools → Hardening readiness…*, palette `events.hardening`. There is one tab per window and it does not run by
itself: choose the range (*Last hour*, *Last 24 hours* – the default, *Last 7 days*, *Custom*) and what to check
(*Kerberos: DES and RC4*, *NTLM and NTLMv1*, *LDAP without signing*), then press **Check**. Each step shows its result when
it ends; *Stop* keeps what was read and says that it is partial. A read of 7 days of a busy DC can take long.

### What the tab shows

| Tab | Table | One row per |
|---|---|---|
| Kerberos | **Tickets** | account, service, source address, TGT (4768) or service ticket (4769), where the weak type was (ticket, session key, pre-authentication, refused), type |
| Kerberos | **Accounts** | account: kind, reasons, encryption types set, password set, last logon, whether the tickets name it |
| NTLM | **NTLM** | account, workstation, address, version, event (4624 or 4776) |
| LDAP | **LDAP clients** | client address, identity, binding type (2889) |
| LDAP | **LDAP per domain controller** | DC: signing not required (2886), binds of the last summary (2887), refused binds (2888), whether clients are logged |
| Domain controllers | **Domain controllers** | DC and log: state, events read, coverage, warning, error; below it, whether each DC is seen to log the events needed (*seen*, *probably not audited*, *unknown*) |

- Events are **counted** as they arrive and none is kept, so a busy DC cannot push out the only event of an account. A table
  holds at most 20,000 rows; events of further rows are counted and a note says so.
- **Accounts** (read from AD, enabled users and computers, and krbtgt): *DES only*, *no AES allowed* (the attribute
  `msDS-SupportedEncryptionTypes` names DES or RC4 but no AES), *password older than the AES keys* (set before the
  *Read-only Domain Controllers* group was created – a rule of thumb, the account *probably* has no AES key). An unset
  attribute is **not** a reason: what a DC then allows depends on its updates and settings. The list holds at most 5,000
  accounts; up to 200 further accounts named in the tickets are looked up to show their settings.
- **Proposed fix** of the selected row of the table on screen: change a password, enable AES, find the client with an old
  keytab, refuse LM and NTLM, move the application to LDAPS or SASL signing. Nothing is applied.
- *Account properties* (and *Service account properties* for a ticket), or Enter, opens the account. *Show in model* opens the
  Group Policy model of a DC next to a DC that does not require signing or that is probably not auditing an event.
- **Ctrl+F** narrows the five result tables; **Export to CSV…** writes the table on screen (with the rows that pass the
  search) to a file you choose, with a note that it holds personal data.

### What has to be logged

On **every** domain controller. The tab says what it saw, what it could not tell and, only after a check without a filter on
a log that covers the range, what is *probably not audited*. It does not change any setting.

| Part | Events | Needs |
|---|---|---|
| Kerberos | 4768, 4769 | *Kerberos Authentication Service* and *Kerberos Service Ticket Operations*, success **and** failure (a request refused for want of a common type is a failure) |
| NTLM | 4624 | *Logon*, success |
| NTLM | 4776 | *Credential Validation*, success |
| LDAP clients | 2889 (*Directory Service*) | the diagnostic setting **`16 LDAP Interface Events` = 2** or higher (`HKLM\SYSTEM\CurrentControlSet\Services\NTDS\Diagnostics`) |
| LDAP summaries | 2886, 2887, 2888 | written by the DC itself, about once a day; read from at least 25 hours before the end of the range |

The audit policy is set in the GPO security settings editor
([GROUP-POLICY.md, chapter 10](GROUP-POLICY.md#10-security-settings-local-groups-rights-account-policies-auditing-services)).
Sternik AD does not raise the diagnostic level on the DCs: set it yourself for a while, run the check, then set it back
(it makes the *Directory Service* log grow quickly).

### How to read the result

- **Kerberos.** The type of a *ticket* follows the keys of the service (for a TGT: krbtgt), the *pre-authentication* type
  those of the account that signs in, and the *session key* type can be caused by the client or the service. The session key
  and pre-authentication types are seen only where the DC logs them (the newer form of 4768 and 4769). A *refused* row
  (status `0xE`) fails already.
- **NTLM.** A 4624 on a DC is a logon **to that DC**, and it is the only event here with the NTLM version. A 4776 covers NTLM
  checks of domain accounts for any server but has **no version**. So an empty NTLMv1 list does **not** mean that nobody uses
  NTLMv1. `ANONYMOUS LOGON` often shows as NTLM V1 without any NTLMv1 password; it is counted apart and not listed.
- **LDAP.** 2889 is logged only when `16 LDAP Interface Events` is 2 or higher. A 2887 counts the 24 hours before it: with a
  count above zero and no 2889, although the read covers all of those hours, binds happen but their clients are not logged.
  When the chosen range does not cover them (so with *Last hour*, and usually with the default 24 hours), the tab only says
  that the range holds no 2889 – choose *Last 7 days* then. No event at all means that it cannot be told.
- **An empty table never means that nothing is used.** With no DC read it says that nothing can be said; with a DC missing, a
  log that does not cover the range, a stopped run, rows left out or an audit setting not proven, it says that the read is
  incomplete.
- **The list of domain controllers.** When it cannot be read from the configuration partition, only the window's domain
  controller is checked; the tab says so in a note and on its status line and claims nothing about the others.

### What is not read

Logs of member servers and workstations (NTLM logons to them are only there), *NTLM/Operational* (8001–8004 and the newer
NTLM auditing), the KDC events of the *System* log added by the updates that phase out RC4, LDAP channel binding
(3039–3041, 3074, 3075), trust accounts and other domains of the forest. The events behind a row, saved results, HTML
export, a check of the DCs' audit policy from the Group Policy model before the read and applying a fix come later.

## 9. What Sternik AD writes to disk

Nothing from the event logs (rule 1): events, coverage, analysis results, DNS names and messages are only in the memory of
the tab while it is open; the program's diagnostic log does not contain event content. Only saved queries are stored
(chapter 3). Files are created only where the operator points (CSV and HTML export). The window's password is only in
memory (rule 2).

## 10. Limitations and pilot

- Verified with tests on fake logs (Polish accounts and computers, lockout, spraying and password guessing scenarios) and
  with UI tests on Windows; reading from real computers over RPC and from `.evtx` files – a pilot on Windows Server AD
  (comparison with LockoutStatus, EventCombMT and Event Viewer).
- Reading only over RPC; WinRM (summaries computed on the target computer) – later.
- The account and group history (chapter 6) is verified with tests on fake logs, not yet on a domain: a pilot on Windows
  Server AD must confirm the logged formats (the account and realm in 4769, the SID in a failed 4768, the case of names in
  4776 and 4625), which subcategories are on by default, the time and volume of a read on a busy DC, and that *Event Log
  Readers* is enough.
- The logons on a computer (chapter 7) are verified with tests on fake logs and a fake directory only: **no Windows
  computer was read**. A pilot must confirm the field names and values of 4624, 4634, 4647, 4778, 4779, 4800 and 4801 and
  of the Remote Desktop log, the order of the two logoffs of an administrator with UAC, what a Remote Desktop reconnect
  logs, that 30 seconds are enough to merge the two logs, whether *Event Log Readers* may read the Remote Desktop log, and
  how long a week of a busy computer takes.
- The hardening readiness (chapter 8) is verified with tests on fake logs and a fake directory, not yet on a domain: a
  pilot on Windows Server AD must confirm the names and values of the newer session key and pre-authentication fields of
  4768 and 4769, the order of the values in 2886–2889, which audit subcategories are on by default, whether *Event Log
  Readers* may read the *Directory Service* log, the time a busy DC takes, and that the creation date of *Read-only Domain
  Controllers* marks the start of the AES keys.
- Further track E analyses (LDAP channel binding, Group Policy on the computer, DC health, auditing integrity) – in the
  following stages (README, *Track E*).
