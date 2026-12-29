**English** · [Polski](../PILOTAZ.md)

# Sternik AD pilot – checklist

Almost everything Sternik AD can do has been verified with tests on a fake directory, in the Samba lab and in UI tests on
Windows. **What has not been verified yet is whatever requires a real Windows Server AD**: Windows domain controllers,
GPMC and clients applying Group Policy, event logs read over RPC, remote actions, certification authorities (AD CS),
classic Outlook and Exchange. This document guides you through the pilot: preparation, the readiness check, scenarios
with expected results, and how to report problems. The detailed checklists of the Sternik Watchdog service and of
Correspondence are in their guides (links below) – we do not repeat them here.

> Start with a **test domain** or an account with limited permissions. Every change in AD and SYSVOL goes through a
> change plan preview with rollback, but the pilot is meant precisely to confirm compatibility with Microsoft tools.

---

## 1. Environment

| Item | Recommendation |
|---|---|
| Domain controllers | at least two: Windows Server 2025 and Windows Server 2022 (different functional levels to check), one of them the PDC emulator |
| Administrator workstation | Windows 11 24H2/25H2, an account with permissions to the test OU (separately: a helpdesk account with limited permissions) |
| Test computers | a Windows 11 workstation and a member server in the test OU – for remote actions, Group Policy and event logs |
| Sternik Watchdog (optional) | Debian 13 according to [WATCHDOG-LINUX.md](WATCHDOG-LINUX.md) |
| Correspondence (optional) | classic Outlook with an Exchange profile (on-premises or Exchange Online) |
| Certificate Services (optional, P1, P2a + P4a) | AD CS with a root CA and an issuing enterprise CA, CRLs published in AD and at an HTTP URL; deliberately vulnerable template copies only in the test domain (lab recipe: [WATCHDOG-LINUX.md, 1.7](WATCHDOG-LINUX.md#17-a-certification-authority-in-the-lab-optional)); for issuing: a signing template and an enrollment agent template, an agent certificate for a test operator, enrollment-agent restrictions, one operator with the officer's role and one without, a workstation with and without RSAT, Windows Server 2016 for the 3DES `.pfx` file, the organization's signing application ([CERTIFICATES.md, chapters 23 and 24](CERTIFICATES.md#23-preparing-the-ca--for-the-team-that-runs-ad-cs)) |
| Card reader (optional) | an Elatec TWN4 MultiTech in keyboard emulation on the administrator workstation, a dozen MIFARE Classic 1K cards (some with a printed number) and, if there is one, the badge system's view of the numbers it stores; for *Find card owner* a few people whose cards another system has stored in the directory (in the owner's test AD: in `uLLegPracCSN`) |
| Comparison tools | GPMC, `gpresult /h`, `secedit`, LockoutStatus and EventCombMT, Event Viewer, ADUC/ADAC, PowerShell `ActiveDirectory` and `GroupPolicy`; for the PKI: `pkiview.msc`, `certtmpl.msc`, `certlm.msc`, `certutil`, Certipy (`certipy find -vulnerable`) and Locksmith |

Sternik AD files are not digitally signed yet: SmartScreen, AppLocker or WDAC may block `AdMng.exe` – for the duration of
the pilot you need an exception for the program folder or the file hash (`SHA256SUMS.txt` from the release).

## 2. Preparation and readiness

1. On the domain controllers and test computers, enable what the features need (details in the guides):
   - remote actions – WinRM ([COMPUTERS.md, chapter 5](COMPUTERS.md#5-enabling-winrm-on-computers-with-group-policy));
   - event logs – the "Remote Event Log Management" firewall rule group, the operator account in the Event Log Readers
     group, auditing on the DCs ([EVENT-LOGS.md, chapter 2](EVENT-LOGS.md#2-requirements)).
2. Run **Tools → Check environment readiness…** – first *Quick check*, then *Full check* with a test computer. Every
   error and warning has a hint on what to do. Save the report (HTML) as a baseline.
3. Note the Sternik AD version (bottom right corner) and the operating system versions.

## 3. Scenarios

Enter the results in the table in chapter 5. *Compare with* – the Microsoft tool the result is supposed to match.

### 3.1 Everyday work (Phases 1–3)

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| A1 | Connection with the current account and with another account (Kerberos, signing and sealing; LDAPS) | connection without warnings, the DC and the security method shown in the status bar | – |
| A2 | Large OU (10,000+ objects), scrolling, search-as-you-type | first page < 300 ms on a LAN, the window does not freeze | ADUC |
| A3 | Property pages of a user, group, computer (country, logon hours, account expiration, group scope) | the same values as in ADUC | ADUC |
| A4 | Helpdesk account: fields without permissions | read-only fields, understandable messages (access denied, password policy) | ADUC |
| A5 | Bulk editing of 50 accounts with preview, execution and *Undo* | changes as in the preview, rollback restores the state | PowerShell |
| A6 | AD Recycle Bin: deleting and restoring an account and an OU with its subtree | objects and memberships come back | ADAC |
| A7 | "No directory data on disk": after the work, review `%APPDATA%\AdMng` and `%TEMP%` | only settings (profiles without passwords, view definitions, message templates and their images) and the Correspondence journal (address hashes, times, subjects) | – |
| A8 | *Multiple accounts…* in a test OU: about 20 rows pasted from Excel (mobile phone, given name, surname, department, e-mail), the *Numbered accounts (kd201…)* profile, the UPN suffix, a group; *Check*, *Preview*, *Execute*, *Copy table with passwords…*; logon with one account on the test workstation; finally *Undo* | numbers from the first free one, UPNs and attributes as in the *Check* step, accounts enabled with a forced password change and the group membership; the first logon forces a password change; the undo deletes all created accounts (with the AD Recycle Bin enabled they go to the Recycle Bin) | ADUC, `Get-ADUser -Properties *` |
| A9 | The same sheet in the wizard opened with an account that has delegated account creation in the OU but no right to reset passwords | the execution stops after the first account (*Stopped after the first account…*), that account stays disabled and without groups, the other rows are not run | ADUC |
| A10 | Closing a window during an execution: the batch editor with 300 objects (e.g. the description), three times – *Stop and close*, *Close and continue in the background*, *Don't close*; then the main window closed while an execution runs in the background, and *Disconnect* while one runs in the background | *Stop and close*: the object in progress finished, the window closes after the end, then a yellow notification of the main window "Executing “…” in … was stopped: N of 300 objects done, failed: 0, …" (with failures a dialog with their reasons instead; no notification of the editor with its counts); *background*: the window goes at once, the row in the list of background operations runs to its end, a notification of the main window (failures – a dialog with their reasons); *Don't close*: nothing changes; the main window asks once, lists the background execution, offers no background and closes after the objects in progress ended; *Disconnect* waits for their end; every change in the session log | session log, `Get-ADUser -Properties description` |
| A11 | Recycle Bin: restoring two objects with an account the DC refuses one of them for; during it *Stop* in the status line, then closing the window; a second time closing the window with *Stop and close* while the restore is just ending | no question (the stop came first), the window closes after the end of the restore; only after it closed the main window shows the dialog with the failures (the domain, the object and the reason, the session log sentence) – it does not vanish with the closed window; the second time the window closes after the list was read again, and the main window says the outcome | session log, ADAC |
| A12 | Assigning cards (only with a card reader): 11 users of a test OU selected – 10 without a card and one who already holds a card in `serialNumber`, stored the way the badge system stores it – *Assign cards…*; the check scan with any card twice, then *Compare with a stored card* on the person with the card, *Use this format*, *Confirm and start*; then the 10 cards one after another; *Preview*, *Execute*; compare the stored values with the badge system and with the numbers printed on the cards | the two reads give the same text, and the readings include the printed number; *Compare* lists the setting that reproduces the stored value; every scan gives the program's tone and moves on to the next person, the *Last* line names the card and the person; the preview has 10 changes, the stored values are in the badge system's format | the badge system, `Get-ADUser -Properties serialNumber` |
| A13 | Duplicate check: in the *Attribute Editor* store the number of one card on a test account in reversed decimal (`3283263748` for `04A1B2C3`) and of another card on a second account in lower case with colons (`0b:b2:c3:d4`); in a new walk scan those two cards for other people; *Preview* | both rows are *In use* with the holder, the stored value and the reading (*decimal, reversed*; *hex*); the preview shows both as errors and writes nothing for them | `Get-ADUser -LDAPFilter '(serialNumber=*)' -Properties serialNumber` |
| A14 | Corrections: *Undo last scan* (Ctrl+Z) twice in a row; a card held at the reader for a few seconds; a scan while another user's property sheet is in front with the cursor in *Description*; on the *Preview* step a scan with *Execute* focused | Undo takes back the last two cards and makes their person current again; the repeated reads are dropped with *Same card again – ignored* and no tone; the property sheet's field gets its text back, *OK* is not pressed, nothing is written, and the card window comes to the front with the attention tone and *A card was read into "…" and was not used. The field was restored*; on *Preview* nothing is executed and the window says *A card was read while the window was not ready – it was not used. Go Back to assign more cards* | session log |
| A15 | After A12: *Undo* in the results; before that, another operator adds a second value to one of the 10 people | the 10 cards are removed; at the person with the other operator's value only the card goes, and the added value stays | `Get-ADUser -Properties serialNumber`, session log |
| A16 | The walk over Remote Desktop (the reader on the local computer, the program in the remote session): *Check the reader…*, then 5 cards | note the *Largest gap* of the check; with the gap it learned the scans are not marked *Typed by hand* – if they are, note it | – |
| A17 | The largest domain available: *Assign cards…* for one user; time *Reading the cards already assigned (serialNumber)* in the status line and scan while it runs | the read ends (note the time and the count); scans meanwhile are *Checking…* and become *Scanned* or *In use* when it ends; the window does not freeze | – |
| A18 | Find card owner (only with a card reader; in the owner's test AD the card numbers are in `uLLegPracCSN`): *Tools → Find card owner…* (Ctrl+Shift+K); ⚙ → *Also look in* `uLLegPracCSN` (the card attribute stays `serialNumber`), *Apply*; scan the cards of three people whose numbers are in `uLLegPracCSN`, one card that is nobody's (then *Search every stored value*) and one of the three cards again, typed by the number printed on it; if *Also look in* does not offer `uLLegPracCSN`, note its syntax in the *Attribute Editor* ([CARDS.md, chapter 12](CARDS.md#12-card-attributes-and-their-formats)) | *Attributes searched: serialNumber, uLLegPracCSN*; each of the three cards shows its person – photo, name, logon name, department, account state – with the card line `uLLegPracCSN = … (…)` and the accepted tone (two tones for a disabled, locked-out or expired account); *Assign a new card…* is off with *The card was found in uLLegPracCSN; Assign cards writes serialNumber – the old card would stay in uLLegPracCSN*; the card nobody has: *No one in … has this card in serialNumber, uLLegPracCSN*, the low tone, *What was searched* lists the numbers, and *Search every stored value* ends with the same answer; the typed number finds the same person when the printed number is one of the card number's forms of [CARDS.md, chapter 4](CARDS.md#4-matching-the-number-printed-on-a-card) (otherwise note what is printed), and *Recent lookups* marks it *Typed by hand* | the *Attribute Editor* (`uLLegPracCSN` of the three people), the badge system |
| A19 | *Use this format* from a hit (only with a card reader; a test OU): on a test account, store a card the way the badge system stores it, in the attribute *Assign cards…* writes and in a format other than the program's (e.g. reversed decimal `3283263748` in `serialNumber` while the program writes hex); in *Find card owner* scan that card and press *Use this format for assigning cards*; then *Assign cards…* for a second test account without a card – one new card, *Preview*, *Execute* – and scan that new card in *Find card owner* | the hit says *Stored as Decimal, Reversed, without leading zeros* (or the format the badge system uses); after *Use this format* the button is gone and *Assign cards…* starts without the check scan; the new card is stored in the same format as the first one; the lookup finds the second account with the same *Stored as* and the accepted tone | the *Attribute Editor*, `Get-ADUser -Properties serialNumber` |
| A20 | Lookup time in the largest domain available: the attributes of A18; scan a card that is someone's and a card that is nobody's, three times each (take the card away between the reads), then *Search every stored value* for the second; ask a schema administrator whether the searched attributes are indexed (`searchFlags` bit 0 – the PowerShell command in [CARDS.md, chapter 12](CARDS.md#12-card-attributes-and-their-formats)) | note the time from the scan to the answer (target: within 1 s), whether the attributes are indexed, and the time and count of *Reading the stored cards (…) – … read*; the window does not freeze, and a new scan during a lookup replaces it | – |
| A21 | A desk session (only with a card reader): *Find card owner* open as the only card window during an hour of ordinary work in the main window; *Open properties* of a result, then a scan while that property sheet is in front with the cursor in *Description*; if the desk uses a password manager, its auto-type into the connect window or *Reset Password…* while the lookup is open | the property sheet's field gets its text back, *OK* is not pressed, nothing is written; the lookup comes to the front with the attention tone and *A card was read into "…" and was not used. The field was restored*, and that card is not looked up – the next scan in the lookup is; the auto-typed Enter is stopped (*Check that window – a password field is never read, so it was not restored*) – note whether this hinders the desk (there is no switch that turns the guard off); typing by hand in other windows works as usual | session log |

**Creating multiple accounts – to be confirmed on Windows domain controllers** (the fake directory of the tests and the
Samba lab with one domain in the forest cannot settle this; details:
[CREATING-ACCOUNTS.md, chapter 12](CREATING-ACCOUNTS.md#12-limitations-and-pilot)):

- a forest with several domains: the uniqueness of UPNs and addresses checked through the global catalog of the window's
  controller (*Uniqueness of UPNs and addresses: the whole forest (global catalog on …)*), *checked in the domain only*
  when the controller is not a global catalog, and the forest-wide UPN uniqueness check that Windows performs itself at
  write time (error 0x21C8 → *The UPN may already be used in another domain of the forest.*);
- uniqueness of the object name in a container for different types (e.g. a group *Księgowość* next to an organizational
  unit *Księgowość*);
- computer accounts: KB5020276 (joining to a prepared account by someone outside the administrators) and KB5008102 (the
  rules for the `$` character), the "disabled → random password → enabled" sequence and the *New Computer* window (K1),
  which creates the account enabled without a password;
- the RID pool running out with a large batch (the low-pool warning, errors of the following accounts, *Retry failed*);
- logging on with a new account through another controller before replication has finished;
- an OU administrator with delegated permissions but without the right to reset passwords – the stop after the first
  account (scenario A9).

**Assigning cards – to be confirmed on Windows domain controllers and with the reader** (A12–A21 need a card reader;
the Samba lab cannot settle this; details: [CARDS.md, chapter 10](CARDS.md#10-limitations-and-pilot)):

- who can read `serialNumber`: `Get-ADUser <account> -Properties serialNumber` with an ordinary user account, and whether
  the attribute belongs to a property set (`attributeSecurityGUID` of `CN=Serial-Number` in the schema); in the Samba lab
  it belongs to none, is not indexed and is not in the global catalog;
- informational, nothing in the program depends on it: whether equality matching of `serialNumber` is case-sensitive –
  `Get-ADUser -LDAPFilter '(serialNumber=0bb2c3d4)'` for a value stored as `0BB2C3D4` (the Samba lab matches it
  case-exactly);
- the names of the TWN4 settings in Elatec's configuration tool ([CARDS.md, chapter 2](CARDS.md#2-the-reader));
- for *Find card owner*: the syntax of the test AD's `uLLegPracCSN` (text syntaxes and *Numeric String* are searched;
  *Integer*, *Large Integer* and *Octet String* not yet), the shape of its values next to the TWN4's output in Notepad,
  and whether it is confidential or indexed (`searchFlags` 128 and 1) –
  [CARDS.md, chapter 12](CARDS.md#12-card-attributes-and-their-formats).

### 3.2 Computers (K1)

[COMPUTERS.md, chapter 7](COMPUTERS.md#7-limitations-and-pilot): remote actions with an account other than the Windows
account, restart with a message, refreshing user policy, launching tools (`mmc`, Event Viewer), preparing a computer
account and joining the domain (KB5020276), inventory consistent with `Get-ADComputer`.

### 3.3 Group Policy (K2–K7)

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| G1 | New GPO, link to the test OU, order, enforcement, blocking inheritance | GPMC shows the same; `gpresult /h` on the test computer | GPMC, `gpresult` |
| G2 | Security filtering and delegation | GPMC reports no inconsistent folder permissions | GPMC |
| G3 | Backup in Sternik AD → restore in GPMC and vice versa | settings and permissions restored | GPMC |
| G4 | Administrative Templates: several policies (Windows, Edge), save | `Registry.pol` gives the same settings in GPMC; the client applies them | GPMC, `gpresult` |
| G5 | Central store update (Windows 11 / Edge package) | differences before saving, a copy of the previous version | – |
| G6 | Security settings: restricted group, user right, password policy, advanced audit policy | GPMC shows them as its own; `secedit /analyze` and `gpresult` on the client | GPMC, `secedit` |
| G7 | "What the computer will get" model for a test computer | list of GPOs and winning settings as in *Group Policy Modeling* and `gpresult` | GPMC, `gpresult` |
| G8 | The *Settings* tab and *HTML report…* | names and values as in the GPMC report (`Get-GPOReport`) | `Get-GPOReport` |
| G9 | Group Policy diagnostics (full) | accurate findings; *Fix…* works through the plan preview | knowledge of the domain |
| G10 | *GPO settings search*: a setting (e.g. the minimum password length), a value, a technical key, an account (name and SID) | the same GPOs and values as *Find* in the GPMC editor; the winning value consistent with `gpresult /h` | GPMC (*Find*), `gpresult` |
| G11 | *Copy to another GPO…*: an ADMX policy, a user right, a security setting and a drive mapping into a test GPO; then *Undo* | GPMC shows the copied settings as its own; `gpresult /h` on the test computer applies them; after the undo they are gone; a GPP password is refused with a reason | GPMC, `gpresult` |
| G12 | *Merge with…* of two test GPOs linked to the same OU | the settings in the target GPO, the link of the merged GPO replaced, the merged GPO disabled; `gpresult /h` shows no change in effect; *Undo* restores the previous state | GPMC, `gpresult` |
| G13 | *GPO cleanup*: every proposal (empty, unlinked, disabled, with a single setting, duplicates, merge candidates) | proposals consistent with what GPMC shows; *Delete GPO…* offers a backup and refuses when the GPO has changed since the analysis | GPMC |

Limitations and details: [GROUP-POLICY.md, chapter 15](GROUP-POLICY.md#15-limitations-and-pilot).

### 3.4 Event logs (E)

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| E1 | Reader: the *Security* channel of all DCs from the last 24 hours, filter by account | the same events as in Event Viewer; the log coverage is given | Event Viewer |
| E2 | A computer without the firewall rule / an account outside *Event Log Readers* | a clear cause and a hint | – |
| E3 | Locking out a test account from a test computer (wrong password 5×), then *Find the lockout source…* | source: the test computer; the state on all DCs consistent with LockoutStatus | LockoutStatus, EventCombMT |
| E4 | A service or scheduled task with an old password of the test account | *Check the source computer* points to the service or task | – |
| E5 | Failed logons: several accounts with a wrong password from one computer | a *Password spraying* or *Password guessing* finding | Event Viewer |
| E6 | An `.evtx` file saved on a DC ("Save All Events As…") | events and descriptions as in Event Viewer | Event Viewer |
| E7 | A test account: created, password reset, added to a group, locked out and unlocked, then *History in DC logs…* with *Include service tickets* | the changes with time, actor and domain controller as in Event Viewer; the logons with the computer and address they came from; the fields of 4768, 4769, 4776 and 4625 understood | Event Viewer |
| E8 | A test group: a member added and removed on two different DCs, then *History in DC logs…* | both entries, each with the DC where the change was made and who did it | Event Viewer |
| E9 | A test service account with an SPN, RC4 only (*supported encryption types* without AES), and an account whose password is older than the domain's AES keys; request a ticket (e.g. `klist get` with the service's SPN), then *Hardening readiness* for the last hour | a ticket row with RC4 (service, account, address) and the accounts with the reasons *no AES allowed* and *password older than the AES keys*; the names of the 4768 and 4769 fields (ticket, session key, pre-authentication type) understood | Event Viewer |
| E10 | Access a domain controller's share by IP address (NTLM), then *Hardening readiness* → *NTLM* | 4624 rows (with the NTLM version) and 4776 rows (without one) with the account and workstation; anonymous logons only counted | Event Viewer |
| E11 | On a test DC set `16 LDAP Interface Events` = 2; an unsigned bind and a simple bind in clear text (e.g. `ldp.exe` on port 389), run the check, then restore the level | the client with its address, identity and binding type; the DC row with the summaries 2886–2888; the order of the values in 2886–2889 as the events describe it; note whether *Event Log Readers* can read the *Directory Service* log | Event Viewer |
| E12 | *Hardening readiness* with one DC unreachable and with Kerberos auditing switched off on a test DC | an empty table says that the read is incomplete (never that nobody uses it); the note and the audit table name the DC; write down the time a busy DC takes | – |
| E13 | A test workstation: log on at the console, lock and unlock, log off; log on as another account over Remote Desktop, disconnect, reconnect from a second computer, log off; a `runas` of a third account; then restart it with a session open, and *Logons on this computer…* | every session with its kind, start, end and client address as in Event Viewer; the administrator with UAC is one row with two logon IDs; a session of the two logs is one row; the restarted session is *ended by a restart*; note the field values that did not match and what a Remote Desktop reconnect logs | Event Viewer |
| E14 | The same computer with an account that is only in *Event Log Readers*, then with the firewall rule group off, then with *Other Logon/Logoff Events* auditing off | what can be read is shown and what cannot has a clear cause in *Coverage and audit* (whether *Event Log Readers* reads the Remote Desktop log: note it); with auditing off the tab never says that nobody logged on; write down the time a week of a busy computer takes | Event Viewer |

Limitations: [EVENT-LOGS.md, chapter 10](EVENT-LOGS.md#10-limitations-and-pilot).

### 3.5 Certificate Services (P1, P2a + P4a)

Scenarios P1–P8 are read-only; create the deliberately vulnerable templates and ACL entries only in the test domain and
remove them after the pilot. Scenarios P9–P23 (the *Certificates* window, issuing and the CA) issue and revoke
certificates and write key files – run them only on the test domain's CA, with test accounts and in a test folder.

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| P1 | *Public Key Services* in a domain with a root and an issuing CA: CAs, trusted CAs and NTAuth, CRLs, the *Health* tab; then *Check HTTP URLs* | the states of the CA certificates, the AIA and CDP locations and the base and delta CRLs as in *Enterprise PKI*; the HTTP URLs are contacted only after the button | `pkiview.msc` |
| P2 | *Certificate Templates*: the default templates and their copies (schema versions 1–4) – flags, periods, providers, *Issued by*, *Who can enroll* and *Who can change the template*, also with a deny entry and a nested group | the same properties and permissions as in the console; account counts consistent with the membership | `certtmpl.msc`, `Get-ADGroupMember -Recursive` |
| P3 | *AD CS security review* on an unchanged, default PKI – from a window of the root domain and of a child domain | no findings; the *Privileges* tab (*Account review*) without delegations on PKI objects | Certipy, Locksmith |
| P4 | Deliberately vulnerable template copies (ESC1, ESC2, ESC3, ESC4, ESC9, ESC13, ESC15, ESC17), a write right on a PKI container for a test group (ESC5), a weak mapping on a test Tier 0 account (ESC14) | every `certipy find -vulnerable` and Locksmith finding for the ESCs of the LDAP list has a counterpart; differences only those of [CERTIFICATES.md, chapter 5.4](CERTIFICATES.md#54-differences-from-certipy-find--vulnerable-and-locksmith); CSV and HTML export on request | `certipy find -vulnerable`, Locksmith |
| P5 | The *LDAPS certificates* tab on all DCs (an RODC and a global catalog too), one DC without an LDAPS certificate, a workstation without internet access | the certificate and chain as in the DC's computer store; a DC without a certificate – *DC without an LDAPS certificate (the TLS handshake failed)*; nothing is downloaded | `certlm.msc` on the DC |
| P6 | *Strong mapping and NTAuth readiness* with *Check LDAPS certificates*: an account with a weak and one with a strong mapping, a CA outside NTAuth publishing a logon template, a logon with a test certificate | rows consistent with reality; the logon result consistent with the assessment (under full enforcement a weak mapping is refused) | KDC events 39/40/41 in the *System* log of the DC |
| P7 | The *Published Certificates*, *Name Mappings* and *Key Credentials* tabs of a user with an S/MIME certificate from Outlook, a mapping created by the ADUC tab and a Windows Hello for Business key | the same certificates and mappings as in ADUC; the ADUC mapping marked as weak; the keys consistent with `msDS-KeyCredentialLink` | ADUC (*Advanced Features*), `Get-ADUser -Properties *` |
| P8 | The Attribute Editor and a saved view with an `msPKIAccountCredentials` column on an account with roaming credentials | the value only as the mask, *Edit* and *Copy* disabled, the list CSV with the mask | – |
| P9 | The *Certificates* window: open it from the *Public Key Services* node, from *Tools → Certificate Services (AD CS)*, from the palette (`pki.window`, `pki.caDatabase`) and from a group's context menu (*Issue certificates…*); the same from a second connection window; close the connection window | one window per connection window, opened on the right page; the four P1 documents work as pages as before; the wizard has the group's members; the window closes with the connection window | – |
| P10 | *In the directory* for a test OU with accounts holding certificates: S/MIME from Outlook (*Publish to GAL*), a revoked, a held, an expired certificate and a valid one on a disabled account | the states match the CA database; a revocation with its reason and date; the same certificate in both attributes – one row; after a CRL expired – *revocation unknown* | `certsrv.msc`, `certutil -verify`, ADUC |
| P11 | *In the folder* on a copy of a folder the scripts built: people's sub-folders with `.sig`, a `.pfx` without a `.sig`, `.bak_` copies, a `_logs` folder, `_owner.txt`, a hidden file, a symbolic link to the parent folder | the states as in the scripts' overview; a lone `.pfx` – *.pfx file (not opened)*, state *unknown*, not a problem; `_logs` and `.bak_` skipped (visible with *Show .bak copies*); the link not followed; the owners checked in AD; the program asks for no password | the scripts' certificate overview, File Explorer |
| P12 | *Issue for many people…* for three people of a test OU (one disabled) from a template prepared as in [CERTIFICATES.md, chapter 23](CERTIFICATES.md#23-preparing-the-ca--for-the-team-that-runs-ad-cs), the window connected with the current Windows account; one agent certificate on a smart card | the disabled account unticked; the certificates issued; in `certsrv.msc` the person as *Requester Name*, the agent as *Caller Name*; sub-folders and files named as by the scripts (`.pfx` only, no new `.sig`); every `.pfx` imports on the test workstation with the password shown; Windows asks for the card's PIN; `.sig` is nowhere in the wizard, the preview, the results or the report | `certsrv.msc`, `certutil -dump` |
| P13 | People added by e-mail address: a primary address, an alias from `proxyAddresses`, a UPN that differs from `mail`, an address of another domain of the forest, an address without an account, a text without `@`; the wizard on a DC that is no global catalog | matches across the forest (on a DC without the global catalog – only in the window's domain, with a note); an address without an account and a text without `@` – row errors | `Get-ADUser -Filter`, `Get-ADObject` on the global catalog |
| P14 | Templates that do not fit: without the agent signature, without key export, with an ECDSA key; templates with a warning: the subject in the request, manager approval, *keyEncipherment* | the first three disabled with the reason (ECDSA: *not supported in this version*); the warnings in the step and in the preview | `certtmpl.msc` |
| P15 | A re-issue for a person of P12 and for a person whose folder the scripts made (with `_owner.txt` and `.sig`); then a folder with another person's `.sig` swapped in and a lone `.pfx` | the old `.pfx` with `.bak_<time>`, the `.sig` files unchanged; the previous certificate is not revoked (the preview says so for the folder with `.sig`); another person's folder – the row stopped; a lone `.pfx` – must be ticked by hand | `certsrv.msc` |
| P16 | A template with manager approval: a run for two people, one request approved on *In the CA database* with an officer's account, then *Disconnect* with the second request pending and *Deny these requests* | the first person gets the files right after the approval, with the password shown before; *Disconnect* asks, and the second request is denied in the CA database | `certsrv.msc` |
| P17 | Passwords: *Show*, *Copy* and paste, the clipboard history (Win+V) and the clipboard after 60 s; a QR code with a test phone number scanned with a phone; your own password with one person (11 characters, then 12); closing the window before a password was shown | the password is not in the clipboard history, after 60 s the clipboard is empty; the message is ready to send, without diacritics, one SMS; 11 characters – refused; your own password cannot be shown; the window asks before closing, and opened again shows the same passwords | a phone, Win+V |
| P18 | *In the CA database* on a database with thousands of rows: the *Issued*, *Pending*, *Failed* and *Revoked* views with filters (template, requester, *expires within 30 days*); *Stop*; the same with an account without the officer's role | the same rows as `certutil -view` with the same restriction; the window does not freeze; the officer's actions disabled with the reason | `certutil -view -restrict`, `certsrv.msc` |
| P19 | Actions: a revocation with the reason *certificate hold* and its unrevocation, a revocation from a chosen moment, approving and denying a request, publishing a CRL with a CA administrator's account and with an account without that role | the state in the CA database as in the preview; without the role – the action disabled with the reason; the new CRL in `CN=CDP` visible in the overview and on *In the directory*; the session log has every step | `certsrv.msc`, `certutil -view` |
| P20 | The `.pfx` with 3DES and with AES-256 (of P12) on Windows Server 2016; a `.sig` file built with the current script from the program's `.pfx` file (the program creates no `.sig` files) | Windows Server 2016 imports the 3DES `.pfx`, and not the AES-256 one; the signing application opens the `.sig` built by the script | the signing application, Windows Server 2016 |
| P21 | A window connected with another account than the Windows account; a workstation without RSAT | the CA pages and the wizard say which Windows account they would use and send nothing; without RSAT issuing works, while roles, views and officer actions are not supported | – |
| P22 | "Nothing but the key files": after P12–P20 go through `%APPDATA%\AdMng`, `%TEMP%`, `%APPDATA%\Microsoft\Crypto\Keys`, `%APPDATA%\Microsoft\Crypto\RSA`, `certmgr.msc` (*Personal*, *Certificate Enrollment Requests*) and the root folder | in the root folder only `.pfx` and `.bak_` files are new; no new `.sig`, `_owner.txt`, journal or inventory (the scripts' old files stay untouched); nothing new in the key containers and certificate stores; in the settings only the issuance settings of chapter 9 | Process Monitor, `certmgr.msc` |
| P23 | *Checks* after P10–P20 | a valid certificate of a disabled account, several valid certificates of one person, an agent template without approval and pending requests are listed (a lone `.pfx` is no check); *Revoke…* leads to the plan (with a number to type for a final reason) | – |

Include the work with the *Certificates* window in scenario A7: apart from the key files in the root folder and the
exports you chose, no file is created. Limitations and details: [CERTIFICATES.md, chapter
11](CERTIFICATES.md#11-limitations-and-pilot), the lab and what is not confirmed yet: [chapter
24](CERTIFICATES.md#24-the-lab--a-windows-test-domain).

### 3.6 Sternik Watchdog and Correspondence

- **Watchdog:** checklist
  [WATCHDOG-LINUX.md, chapter 7](WATCHDOG-LINUX.md#7-pilot--checklist) – forwarding events from the DCs to
  OpenWEC, "who and from where", GPO "was → is" content, notifications.
- **Correspondence:** checklist
  [CORRESPONDENCE.md, chapter 14](CORRESPONDENCE.md#14-pilot-checklist) – classic Outlook 32- and 64-bit,
  sending as and on behalf of, images, voting, on-premises Exchange and Exchange Online.

### 3.7 PowerShell window (R1, R2a, R2b)

The window itself changes nothing in AD: the commands that change objects only collect operations in a plan, which the
operator executes. Nobody has seen it on a screen yet, so the first scenarios are about looking. Run it once with a helpdesk
account and once with the pilot administrator; scenarios PW13–PW15 in a test OU, because they change objects.

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| PW1 | *Tools → PowerShell…* and **Ctrl+Shift+P** from two connection windows; type `Get-AdmUser -Department 'IT' -Pro` and press **Tab**; look at the window in the light, dark and High Contrast themes at 125 %–200 % scaling | one window per connection, the domain, DC and account in the title; the colours read well, the caret stays on the text, the completion list opens at the caret and does not leave the screen | – |
| PW2 | `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer` with several filters (also `-Properties`, `-SearchBase`), 20 objects compared one by one | the same objects and values as in the program's lists and the Attribute Editor; dates in local time, flags as names | the program's lists, `Get-ADUser` |
| PW3 | `Get-AdmGroupMember <group> -Recursive` for a group with nested groups (and a cycle); with `-ExcludeGroups` | the same list as *All (nested)* on the *Members* page; `-ExcludeGroups` gives only accounts and computers | `Get-ADGroupMember -Recursive` |
| PW4 | `Search-AdmObject` with values containing `(`, `)`, `*`, `\` and Polish letters (create such objects in the test OU) | only the objects with exactly that value (or `-Match StartsWith`); no extra results | – |
| PW5 | `Get-AdmUser … \| Out-AdmGrid`: sort, filter, **Enter** on a row, **Ctrl+C** into Excel, *Export list…*; `Export-AdmList` with a path, without a path (*Save As*), onto an existing file | the grid and the CSV hold the same values; a formula in a value (`=1+1`) is not run in Excel; an existing file is replaced only with `-Force` | the object list |
| PW6 | Turn on transcription (then script block logging) by Group Policy for the pilot account, open the window, run a command | before the first command the window says what the policies record and where; the transcript holds the commands and the results; the window does not try to avoid it | the GPO, the transcript folder, the *PowerShellCore/Operational* log |
| PW7 | A machine with WDAC or AppLocker enforcing ConstrainedLanguage | the window stays constrained, the *Trusted mode* switch is disabled with the reason, Sternik AD's commands and the window's `ForEach-Object` work | `$ExecutionContext.SessionState.LanguageMode`; `1, 2 \| ForEach-Object { $_ * 2 }` |
| PW8 | The trusted mode: turn it on, define a function with a .NET call (`function Get-Tmp { [System.IO.Path]::GetTempPath() }`) and call it, turn the mode off, call it again; then `cls` and `exit 3`; close the window, open a new one | a question that names the domain first and also says that turning the mode off starts a new session; the title and a note say *trusted mode*; while it is turned off the status line says *Turning the trusted mode off…* for a moment, the window says the session is new, and `Get-Tmp` is not recognized; `cls` clears the window, `exit 3` names the exit code and the window stays open; the new window is constrained again | – |
| PW9 | A command that returns 100,000 objects, then **Stop**; close the window while a command runs | the window stays responsive, Stop ends the read at the DC, closing asks the question; after closing no file with directory data is left in the profile and *Temp* (the engine's AppLocker check creates and deletes two `__PSScriptPolicyTest_*` files in *Temp* when the first window opens – a comment line, no directory data) | Process Monitor |
| PW10 | Narrator or NVDA on the window | the command line, the output and the status line are read; an error or a warning line is read with *Error:* / *Warning:* first; the completion list is not announced (known) | – |
| PW11 | `while ($true) { 'x' }`, then click **Stop** with the mouse; again, and stop it with **Ctrl+C**; once more, press **Ctrl+L** while the lines arrive, then **Stop** | the window keeps taking clicks and keys while the lines pour in, Stop and Ctrl+C end the command within a second, Ctrl+L empties the output without an error message (only an automated test has flooded the window so far) | – |
| PW12 | Without any script block logging policy and without a `ScriptBlockLogging` section in your own `powershell.config.json`, on a computer where the PowerShell 7 event provider is registered (PowerShell 7 installed from the MSI package with its default options, or `RegisterManifest.ps1` from PowerShell 7's folder run as an administrator): run `Write-Output 'Add-Type'`; then turn on *Turn on PowerShell Script Block Logging* (PowerShell Core) by Group Policy, restart Sternik AD and run `Get-AdmUser <account>` | without the policy the first line is a warning 4104 in the log (`Add-Type` is a word of the engine's list); with the policy the window's note says that script block logging is on, and every line you run, the second one included, is in the log (event 4104) | the *PowerShellCore/Operational* log |
| PW13 | In a test OU: `Get-AdmUser -SearchBase '<OU>' \| Disable-AdmAccount`, `Add-AdmGroupMember`, `Move-AdmObject`, `Remove-AdmObject` (a test account), then the panel of the plan, **Preview…** and `Invoke-AdmPlan`; in the preview press **Enter** first, then *Execute* | before *Execute* nothing changes in AD (check in the program); the panel counts changes and objects and warns of deletes and moves; **Enter** does not execute the plan; after the execution the succeeded objects leave the plan, and the session log and the PowerShell history have their entries; *Undo* works | the object list, the session log |
| PW14 | In the default mode: `([adsi]'LDAP://<DN of a test account>').SetInfo()`, `[cimsession]::Create('<DC>')`; then the same with the trusted mode on | in the default mode both are refused (*… only on core types in this language mode*) and nothing changes in AD; in the trusted mode they work as in PowerShell | the *Attribute Editor* |
| PW15 | In a test OU: `New-AdmUser 'Test Nowy' -SamAccountName test.nowy -Path '<OU>' -GeneratePassword -Enabled $true`, a few people from a file through `Import-Csv … \| New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit`, `New-AdmContact`, `Set-AdmAccountPassword` (a test account: `-GeneratePassword` and `-NewPassword (Read-Host -AsSecureString 'Password')`); then **Preview…** and *Execute*; the same over LDAPS; a password too weak for the domain; the first logon of a new account; a UPN taken in another domain of the forest (if there is one) | before *Execute* nothing changes in AD; after the execution the objects exist, the accounts created with `-Enabled $true` are enabled and ask for a new password at the first logon; generated passwords are only on the *Passwords* tab, no password is in the results or the history; a weak password is refused with the reason; for a UPN of another domain the window warns that it checks only its own (note what the DC does); the creation rights the preview reports agree with what the DC accepts | ADUC, *Attribute Editor* |

Limitations and details: [POWERSHELL.md, chapter 13](POWERSHELL.md#13-limitations-and-pilot).

### 3.8 Interface renewal (V1, V2, V5a)

Nobody has looked at the new look (V1), the new feedback (V2) and the new settings window (V5a) on a screen yet: the
automated tests on Windows check properties, layout and the model, not how the program looks and what is heard. These
scenarios are about looking – run them in the light, dark and High Contrast themes, at 100 %, 125 %, 150 % and 200 %
scaling, in a large and in a narrowed window. Closing a window during a write (the question with three answers) is
covered by A10 and A11; while you run them, also look at the question itself: does the text wrap, is what is running
listed one per line, and in what order does the main window ask its questions (first about what is running, then about
unsaved tab changes and generated passwords).

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| I1 | *Settings → General → Appearance*: *Icons* (*Colour*, *Monochrome*) and *Background* (*Follow the theme*, *Solid* – takes effect after a restart); look at the tree, the object list, the tabs, the details pane, the connect window and the property sheet of an enabled, a disabled and a locked account | the icons are sharp and easy to tell apart at every scaling, a disabled and a locked account have their badge; in High Contrast the icons are always monochrome, in the system colours; on Windows 11 with *Follow the theme* the Mica background shows between the panels, *Solid* turns it off; the settings window itself – scenario I9 | – |
| I2 | *Motion*: opening a document and switching tabs, opening the details pane, a notification in the corner of the window, pointing at an icon button; then *Motion: Off*, *Follow Windows* with the Windows "Animation effects" turned off, and a remote desktop session | the motion is short (a quarter of a second at most) and delays nothing – the keyboard and the mouse work from the first moment; the text of a list in a document that moves stays sharp; a new document is seen moving, not only its end; without motion nothing moves except the progress ring; in a remote session without hardware acceleration there is no motion | – |
| I3 | The status line: reading a large OU (A2) with *Stop*, then *Refresh*; a read that fails (e.g. the domain controller is unreachable), with *Retry*; a property save the domain controller refuses to the helpdesk account (A4); switching the property tabs quickly | *Working* with the ring appears only after a moment, so a quick operation does not flash; the status line does not disappear when it has nothing to say – the content under it does not move; a result longer than the line wraps to three lines at most, a longer one ends with an ellipsis and a tooltip with the whole text; the kind of message shows by its icon and word, not only by its colour; the text reads well on the attention and error backgrounds in every theme | – |
| I4 | Buttons that cancel themselves: *Find Now* (the *Find* window), *Compare* (*Compare with an object in another connection…*), *Exact last logon (all DCs)* (*Computer review*), *Preview* of the batch editor – press, then press again at once | the button turns into *Cancel* with a ring at once, and after the press says *Stopping…* until the operation ends; the button has a fixed width (what *Stopping…* needs – the Polish *Zatrzymywanie…* is the longest), so nothing next to it moves – and its width does not look odd next to the other buttons | – |
| I5 | Stopping an execution in the status line: *Reset Password…* for 20 selected accounts and the batch editor with 300 objects – *Stop* in the status line while they run | the object in progress is finished (no account is left with a new password and without the forced password change); the line says how many were done, and the sentence wraps to two or three lines and can be read; the progress of the password reset is in its status line only (a window without a taskbar button of its own), that of the batch editor also on its taskbar button | session log, ADUC |
| I6 | Empty lists, placeholder rows and pills: an empty organizational unit; a quick filter that hides every object; the *Find* window without results; the GPO list with a search that matches nothing; the certificate template list with filters that match nothing; the first opening of a large OU; the environment readiness report (chapter 2) | in the middle of the list a large picture, one sentence and one action (*Refresh*, *Clear the filter*, *Clear the search*, *Clear the filters*); the action chosen with the keyboard (Tab, Enter) leaves the focus in the list; in the *Find* window the sentence of the empty list agrees with the window's status line; on the first read grey placeholder rows under the column headers (12 at most) stand out from the background in every theme and stand still without motion; in the readiness report the pill (picture and word) before the title of every check reads well in the dark theme and in High Contrast (an outline), and does not cut its word in a narrow window | – |
| I7 | The taskbar: the batch editor with 300 objects, switching to another program while it runs; the same with the window minimized, in a remote desktop session and with an auto-hidden taskbar; a read that fails (e.g. the domain controller is unreachable) in a window with its own button (*Computer review*, the AD Recycle Bin); the change plan preview and *Reset Password…* | the window's button shows a green bar with how much is done, or a moving bar when it is not known how much is left, and it goes when the operation ends; after an operation that left a lasting state (e.g. the list could not be read) the bar is yellow or red until the window says something else; the main window shows the progress of the tab in front; dialogs without a button of their own (the plan preview, the password reset) show their progress in their status line only, and the main window's button does not take it over | – |
| I8 | Narrator or NVDA: the object list (a read, a stop, an error), *GPO settings search* (type a word, then pause), the readiness report, an empty list | a new message of the status line is read by itself; a changed count in the summary is read once, without interrupting the speech, about 0.8 s after the last change – not after every character – and only in the active window; a pill is read by its state word; an empty list by its sentence and the name of its action | – |
| I9 | The settings window (*Tools → Settings*, Ctrl+,) at 1366 × 768 with 125 % scaling and in a large window, in the light, dark and High Contrast themes: go through all eleven categories from the list and with Ctrl+Tab; search *smtp*, *appearance* (in the Polish interface *wyglad* – only the interface language is searched) and *theme* and open a result with Enter; change *Inactive after (days)* and *CSV separator*, restore one with the card's button, then *Restore defaults in this category* and *Restore all defaults…* without and with the box, and finally *Cancel*; export the settings, import the file on a second computer and save; Narrator or NVDA in the list of categories, on the cards and in the search results | the window fits on the screen and the list of categories does not scroll; the page header with the chapter of the guide stays in place while the cards scroll; the *Custom* and *Not set* marks read well in every theme; the dot of unsaved changes and the error sign show not only by their colour; the card found is expanded, has the cursor and is highlighted for about 2 s (without motion – by an outline); *Cancel* asks *Discard unsaved changes (N)?*, and Enter and Esc answer "no"; after *Restore all defaults…* without the box the sender, the SMTP server and the card attribute stay; the export file holds no password, Watchdog address or pin, and the import on the second computer does not take a pinned SMTP certificate and says so; the screen reader names the category with its number of unsaved changes and the card with its description | – |

What exactly was not looked at is listed in the design note [v-interface-renewal.md](../dev/v-interface-renewal.md) (the
*Not seen on a screen* points of stages V1 and V2), and for the settings window in
[v5-settings.md](../dev/v5-settings.md) (section 9, the *Only the Windows CI confirms* points); the window is described
in [SETTINGS.md](SETTINGS.md). The PowerShell window has its own scenarios (3.7).

### 3.9 Microsoft Store edition

The package for the Microsoft Store (MSIX) holds the same `AdMng.exe` as the zip archive. Every CI run installs a
test-signed copy on Windows Server 2025, runs the smoke test in it and looks from outside the package where its files go;
what the runner cannot show – Start, the three Windows tools, Outlook, WebView2, Office's clipboard, a roaming or FSLogix
profile – is checked here. Install the edition from the Store once it is published, or a test-signed copy as
`tools/packaging/test-msix-install.ps1` installs it. Run the scenarios with the pilot administrator and with the helpdesk
account; MS2 and MS3 need two computers (or two Windows accounts): one where the zip edition ran before, one where it never
ran.

| # | Scenario | Expected result | Compare with |
|---|---|---|---|
| MS1 | Start the program from Start and as `AdMng` from a console (or **Win+R**); *Help → About* and *Help → Report a problem…*; Process Explorer: the current directory of `AdMng.exe` started from Start; in the PowerShell window `Get-Location` | it starts both ways; *About* says *Edition: Microsoft Store (MSIX)*, the report *Edition: MSIX package, family …, origin Store* (a test-signed copy: *DeveloperSigned*); note the current directory Start gives (CI sees only that of the program that starts it); the PowerShell window is in *Documents* | – |
| MS2 | Where the zip edition ran before (`%APPDATA%\AdMng` exists): start the Store edition, change a setting (the theme), close it, start the zip edition; then send a message through Correspondence in one edition and look for it in the other's "already sent" journal | the Store edition starts with the zip edition's settings and journal, and the zip edition sees the change: the two editions share `%APPDATA%\AdMng` (measured in CI: writes into a folder that exists in the real `%APPDATA%` reach the real files) | `%APPDATA%\AdMng\settings.json` |
| MS3 | Where the zip edition never ran: start the Store edition, change a setting, *Settings → Saved data → Settings folder → Open folder*, *Correspondence → Check Outlook* (the journal's folder); sign out and in again – also on an RDS/VDI host with FSLogix, and with a roaming profile on a second computer | measured in CI: the settings go to the package's private copy `%LOCALAPPDATA%\Packages\<family>\LocalCache\Roaming\AdMng`, which the program sees as `%APPDATA%\AdMng` and File Explorer does not – note what *Open folder* shows; expected: the settings stay after signing out on an ordinary computer, are lost at sign-out with FSLogix (it deletes `LocalCache`) and do not roam | – |
| MS4 | Uninstall the Store edition (*Settings → Apps*) after MS2 and after MS3 | after MS2 `%APPDATA%\AdMng` stays with its settings and journal; after MS3 the settings go with the package | – |
| MS5 | *Computers*: Remote Desktop, Computer Management and Event Viewer for a computer, once with the window's own account and once with an entered credential | each tool starts and connects as in the zip edition | the zip edition |
| MS6 | *Correspondence*: a message with inline images and attachments through classic Outlook, also with Click-to-Run Microsoft 365 Apps | Outlook is started or attached, the message has its images and attachments, and the temporary files are deleted after saving (measured in CI: the Store edition's `%TEMP%` is the real one, which other programs see) | the zip edition |
| MS7 | *Group Policy*: *Update templates…* from Windows' MSI package and from Office's administrative templates | the templates are unpacked and loaded | the zip edition |
| MS8 | The message preview (WebView2), and an image pasted from Word or Outlook into a message | the preview shows the message; the pasted image appears | the zip edition |
| MS9 | The PowerShell window: `Export-AdmList list.csv` and open the file in Excel; then `Export-AdmList` into a new folder under `%APPDATA%` | the first file is in *Documents* and opens; the second is not seen by Excel or File Explorer (the package's own storage) – in this edition, export to *Documents* or a share | – |
| MS10 | Windows Server 2022 or 2025, and Windows 10/11 LTSC: the Store, or `winget install <Store ID> -s msstore` | note whether the Store edition installs; where it does not, use the zip edition | – |

What CI measured, and the decision about a settings folder of the Store edition's own, are in the design note
[microsoft-store.md](../dev/microsoft-store.md) (section 7, *As built (M3)*, and Q8).

## 4. Reporting problems

**Help → Report a problem…** creates a description without directory data: the program and system version, the connection
method (without server and account names), the readiness check results as codes and the latest entries of the diagnostic
log as message templates (without values). Attach it to the report together with the scenario number, the steps and what
the Microsoft tool showed. Pass on screenshots and exports with names from the directory only in accordance with the
organization's rules.

## 5. Results

| # | Date | Version | Result (match / differences / error) | Notes and report number |
|---|---|---|---|---|
| A1 | | | | |
| … | | | | |

The pilot ends when all A, G, E, P, PW, I and MS scenarios (A12–A21 only with a card reader, MS only with the Microsoft
Store edition) and the computer checklist of section 3.2 (and the Watchdog and Correspondence checklists, if used) have the
result "match" or reported and fixed differences; the version can then be considered ready for production.
