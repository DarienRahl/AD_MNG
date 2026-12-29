**English** · [Polski](../CERTYFIKATY.md)

# Certificate Services (AD CS) and the Certificates window in Sternik AD

This document describes stages P1 and P2a + P4a of Track P, the first part of stage P2b – one certificate from a request
file or for a server (chapter 25) – and the first part of stage P3 – repairs of the findings about certificate templates
(section 5.6). Stage **P1** is a **read-only overview of the forest's public key
infrastructure**, read live from the configuration partition over LDAP. Sternik AD shows the enterprise certification
authorities, the trusted root and intermediate CAs, the NTAuth store, the CRLs, the key recovery agents, the OIDs and
the certificate templates – with their flags decoded and with **who can really enroll in them**. It assesses the health
in the style of *Enterprise PKI* (`pkiview.msc`), the security against the ESC catalog (Certipy's numbering) and the
readiness for strong certificate mapping (KB5014754), and it adds three property tabs to accounts.

Stage **P2a + P4a** brings all of this together in a separate, large **Certificates** window. The window shows the
certificates published on accounts, the key files in a folder and the database of the certification authority. It
**issues document-signing certificates for many people at once** – on behalf of each of them, through the operator's
enrollment agent certificate, in `.pfx` files with a password for each person – and takes this work over from the
scripts the IT team used for it so far (without Cygwin and without OpenSSL). **This version does not create `.sig`
files** – they follow later (chapter 21). It also works with the CA itself: it approves and denies requests, revokes
certificates, takes a hold back and publishes CRLs. The plan of the whole track: [README, Track
P](../../README.md#track-p--certification-authority-ad-cs-and-certificates--p1-); technical design:
[docs/dev/p-certificate-services.md](../dev/p-certificate-services.md) (section 2 – P1, section 3 – P2a + P4a).

> **Status:** stage P1 is implemented and awaits a pilot on Windows Server AD with AD CS. Stage P2a + P4a is checked by
> tests on a fake directory and a fake CA, by tests of the `.pfx` files against OpenSSL on Linux, by tests of
> the CA client against a standalone CA installed in the Windows CI and by UI tests on Windows. It has not run in a
> domain with an enterprise CA yet: what only the lab will confirm is in chapter 24. The first part of P2b is checked by
> tests on a fake directory and CA and, in the Windows CI, by tests against a standalone CA and UI tests; the page has not
> run in a domain with an enterprise CA (section 25.8). The repairs of stage P3 are checked
> by tests on a fake directory and by UI tests on Windows – they have not run in a real domain yet either.

Rules that apply everywhere:

- **Changes only through the change plan.** The P1 documents change nothing in AD by themselves. Issuing a certificate
  (also from *Issue a certificate…*) and every action on the CA (approval, denial, revocation, taking a hold back, publishing a CRL) are change plan
  actions: preview, validation before the first call to the CA, the session log and – where possible – a rollback plan.
  An issuance cannot be undone: an issued certificate can only be revoked. Only a hold can be taken back. *Repair…* in
  the security review changes certificate templates only, also through the change plan, after the template name has been
  typed (section 5.6).
- **One domain controller and the CA you choose.** All LDAP reads go to the window's domain controller (people looked up
  by address across the forest – to the global catalog of the same controller). New is a DCOM/RPC connection to the
  server of the certification authority the operator chooses – with packet privacy (chapter 15). The program uses
  neither the CertEnroll enrollment policy nor the `/certsrv` enrollment pages and downloads nothing from AIA, CDP or
  OCSP URLs. Apart from that, as in P1: the TLS handshake with the LDAPS ports of the domain controllers and – only on a
  button – the check of the HTTP URLs taken from the certificates (chapter 10).
- **Nothing from the directory on disk except the files the operator asks for.** The PKI objects read, the rows of the
  CA database, the results of the folder scan and the results of an issuance exist only in the memory of the connection
  window. The `.pfx` files (and their `.bak_<time>` copies) in the folder the operator chose, the server's `.pfx` and the
  file written by *Save certificate…* are the operator's export.
  The program writes no folder ownership marker, no issuance journal and no certificate inventory: it reads the history
  live from the CA database and scans the folder anew every time. Any other file is created only when the operator
  chooses an export or *Save report…* and picks the file.
- **Keys and passwords in memory only.** The program creates a person's (and a server's) private key in memory, writes
  it only encrypted into a file and clears the buffers; the key never reaches the Windows certificate store. A file password
  is visible only on screen (masked, *Show*, *Copy*, a QR code) – never in a file, an e-mail, a report or a log. Key
  material from the directory (`userPKCS12`, the roaming credentials and other keys) is still never shown, copied or
  exported – not in the Attribute Editor and not in list columns either (chapter 8).

The examples come from the test domain `contoso.test` (NetBIOS name `CONTOSO`) with the invented CAs "Kontoso Główny CA"
(the root CA) and "Kontoso Wystawiający CA" (the issuing CA) and the people Łucja Żółć-Nowak (`lucja.zolc`), Jan de la
Cruz (`jan.delacruz`) and Grzegorz Brzęczyszczykiewicz (a disabled account).

## 1. What stages P1, P2a + P4a and P2b cover

| Page or tab | What it shows | Instead of |
|---|---|---|
| *Public Key Services* (overview, P1) | the enterprise CAs with their certificate, path and templates, the trusted CAs and NTAuth, the CRLs, the key recovery agents, the OIDs, the health, the LDAPS certificates of the domain controllers | `pkiview.msc`, *ADSI Edit*, `certutil` |
| *Certificate Templates* (P1) | every template of the forest with decoded flags and periods, the CAs that issue it, who can enroll and who can change the template, a comparison of two templates | `certtmpl.msc` (including the *Security* tab) |
| *AD CS security review* (P1) | the ESC1–5, 9, 13, 14, 15 and 17 findings with severity, condition, attack path, accounts and groups | `certipy find -vulnerable`, Locksmith |
| *Repair…* in the security review (P3, first part) | repairs of a certificate template through the change plan, with rollback (section 5.6) | changes by hand in `certtmpl.msc` |
| *Strong mapping and NTAuth readiness* (P1) | accounts with weak mappings, authentication templates without the SID extension, CAs outside NTAuth, LDAPS and KDC certificates of the domain controllers | manual checks following KB5014754 |
| The *Published Certificates*, *Name Mappings* and *Key Credentials* tabs (P1) | the certificates, explicit certificate mappings and Windows Hello / FIDO keys stored on the account | the ADUC tabs, *Attribute Editor* |
| *Start* (P2a + P4a) | the CAs with their health and your roles, pending requests, expiring certificates, the summary of the checks, the agent certificate | – |
| *In the directory* (P2a + P4a) | the certificates published on the accounts of a domain or OU, with their state and the revocation from the CRLs in AD | going through accounts by hand, `certutil -verify` |
| *In the folder* (P2a + P4a) | the key files of the root folder (`.pfx` and the `.sig` files of the old scripts) – read live, with the owner checked in AD | the certificate overview tab of the IT team's scripts |
| *In the CA database* (P2a + P4a) | issued, pending, failed and revoked certificates with filters on the CA side; approval, denial, revocation, taking a hold back, CRL publication | `certsrv.msc`, `certutil -view`, `-resubmit`, `-deny`, `-revoke`, `-crl` |
| *Issue for many people…* (P2a + P4a) | a wizard: people, CA and template, agent, files and passwords, the plan preview, results with passwords and a QR code | the IT team's scripts (`certreq`, CertEnroll; building the `.sig` files – not yet, chapter 21) |
| *Checks* (P2a + P4a) | expiring certificates, valid certificates of disabled accounts, several valid certificates of one person, folders of other people, `.bak` copies, risky templates | – |
| *Issue a certificate…* (P2b, first part) | one certificate: from a PKCS#10 request file of any system, or with a new key for a web server or a computer in a `.pfx` file; *Save certificate…* with the chain | `certreq`, *Submit new request* in `certsrv.msc` |

Along the way P1 extends the *Privileges* tab of the *Account review* window (U4b): delegations are now also read from
the PKI containers in the configuration partition (sites still are not), with two new rights – *Edit a sensitive
property of the certificate template* and *Write altSecurityIdentities (explicit certificate mappings)*. The default
Windows PKI permissions (the forest root domain's administrators, *Cert Publishers*, the CA computer on its own objects)
are not reported.

**Not in these stages:** a key in the Windows store (issuing for oneself and for this computer), renewal, certificates of
domain controllers and templates that allow signing in, self-signed certificates and CEP/CES (further parts of P2b); repairs of PKI
objects, NTAuth, mappings and accounts and editing templates, permissions, NTAuth, mappings and keys (further parts of
P3); reading the configuration of the CA itself – and with it ESC6, ESC7, ESC8, ESC10, ESC11 and ESC16 – and the
anomaly view (P4b); the analysis of the KDC events, Watchdog rules and the key history from the Watchdog (P5). ESC12 is
outside the scope of the program. Sternik AD **neither signs documents nor verifies signatures** – people sign in the
signing application the organization uses (*Sign file* and *Verify signature* are a possible later stage). Nor does the
program print instructions for the person who gets a certificate.

## 2. The Certificates window

Everything this document describes is in one **Certificates** window. Every connection window has at most one such
window: opening it again only brings it forward. The window belongs to the connection window, works with its domain
controller and account and closes with it. It is large (about 1280 × 800) and can be resized. On the left is the list of
pages, on the right the selected page: header, status line, toolbar and content.

| Page | What it shows | Chapter |
|---|---|---|
| *Start* | the CAs with their health and your roles, pending requests, expiring certificates, the summary of the checks | 12 |
| *Public Key Services* | the overview of the forest's PKI | 3 |
| *Certificate Templates* | templates, flags, who can enroll | 4 |
| *AD CS security review* | the ESC findings | 5 |
| *Strong mapping and NTAuth readiness* | the readiness report | 6 |
| *In the directory* | the certificates published on accounts | 13 |
| *In the folder* | the key files of the root folder | 14 |
| *In the CA database* | the CA database and the actions on the CA | 15, 16 |
| *Issue for many people…* | the issuance wizard | 17–20 |
| *Issue a certificate…* | one certificate from a request file or for a server | 25 |
| *Checks* | problems from every source | 22 |

**How to open the window:**

- **Tree:** the **Public Key Services** node below the domain node (after the Group Policy nodes). Clicking the node
  opens the window on the *Public Key Services* page, and its three child nodes – *Certificate Templates*, *AD CS
  security review* and *Strong mapping and NTAuth readiness* – on their pages. The arrow keys only move through these
  nodes, and **Enter** opens the page of the selected one. Context menu (a right-click does not open the window): *Open*,
  and on the root node also the four commands of the menu.
- **View → Public Key Services in the tree** shows or hides the node (shown by default; the setting is shared by all
  windows; the same is in *Settings → Group Policy and certificates*).
- **Tools → Certificate Services (AD CS)**: *Public Key Services…*, *Certificate templates…*, *AD CS security review…*,
  *Strong mapping and NTAuth readiness…* – each opens the window on its page.
- **Context menu** of users, groups and organizational units (also of several selected objects): **Issue certificates…**
  opens the *Issue for many people…* wizard with those people – the members of the group or the users of the
  organizational unit (chapter 17.1).
- **Command palette** (Ctrl+K) – every page has its command:

| Page | Identifier | Group |
|---|---|---|
| *Start* | `pki.window` | *Tools* |
| *Public Key Services* | `pki.overview` | *Tools* |
| *Certificate Templates* | `pki.templates` | *Tools* |
| *AD CS security review* | `pki.security` | *Tools* |
| *Strong mapping and NTAuth readiness* | `pki.readiness` | *Tools* |
| *In the directory* | `pki.directory` | *Tools* |
| *In the folder* | `pki.folder` | *Tools* |
| *In the CA database* | `pki.caDatabase` | *Tools* |
| *Issue for many people…* | `pki.issue` | *Tools* |
| *Issue a certificate…* | `pki.request` | *Tools* |
| *Checks* | `pki.checks` | *Tools* |
| *Public Key Services in the tree* | `view.pkiNodes` | *View* |

The four P1 documents no longer open as tabs of the connection window – they are pages of the *Certificates* window and
work as before. The pages lead to one another: *Open template* goes to the *Certificate Templates* page with the
template selected, *Open CA* to the overview with the CA selected, and *Open account*, *Open group*, *Open computer* and
*Open object* open the object's property sheet.

**One read per window.** The pages use the same PKI read of the connection window (and one account count – chapter 4.2):
a second page does not read the directory again. *Refresh*, *Check again*, *Read again* or F5 on any P1 page reads
everything again, and the other pages show the new read. The *In the directory*, *In the folder* and *In the CA
database* pages read their data separately (chapters 13, 14 and 16). *Change Domain Controller...*, disconnecting and
closing the connection window drop the read from memory.

**Status line.** Each page has one status line under its header. At rest it gives the summary (what was read, when and
from where, the selected row). While a read runs it says what is being read and at which stage (*AD CS objects: 1,204*,
*accounts: 500*) and has a *Stop* button; the button that started the read (*Refresh*, *Check again*, *Read again*) is
its *Cancel* meanwhile. A read that failed stays on the line as the state of the page – an error with the reason and
*Retry* – and one that was stopped as an attention that the page may not show everything (the security review: that it
shows the results of the earlier check – chapter 5), with the same button that started the read (*Refresh*, *Check
again*, *Read again*); the state lasts until the page is read again. The check of the HTTP URLs (3.6), the check of the
LDAPS certificates (3.7, 6) and the check of the security review (5) say it the same way: the stage, *Stop* and – when
it fails or is stopped – the result on the line. Sentences that are true of the content for as long as it is shown (the
notes of the read, a CA outside NTAuth, a template whose rights were not evaluated, the scope of the review) are notes
next to it, not the line. A stopped check of the HTTP URLs or of the LDAPS certificates changes no result and offers its
own button (*Check HTTP URLs*, *Check LDAPS certificates*); a failed one offers *Retry*.

**Closing, disconnecting and unsaved passwords.** Generated passwords, the keys of pending requests and the keys of
certificates whose files were not written belong to the connection window, not to the *Certificates* window:

- While a generated password has been neither shown nor copied, or the program holds a key, the *Certificates* window
  asks before closing. It is only a reminder: a closed window loses nothing, and opened again it shows the same rows,
  passwords and keys. An issuance run that goes on after the window closed (*Close and continue in the background*)
  loses nothing either: its results go to the memory of the connection window.
- While the window itself is running something (e.g. an issuance run), closing asks only what to do with it, without
  this reminder – *Stop and close* stops at once.
- An unwritten server `.pfx` (section 25.5) is different: it belongs to the *Certificates* window, which asks before it is
  given up, also while the window is running something; a connection window that is being closed (and *Exit all*) asks too.
- A connection window that is being closed and **Disconnect** ask the same way and offer *Deny these requests* (chapter
  20.2); after the answer the passwords and keys are dropped from memory.
- When the window connects as another account or is disconnected, the passwords and keys are dropped too; a change of
  the domain controller keeps them. The passwords and keys of one session never reach the next.

## 3. The "Public Key Services" overview
 The status line under the header gives a summary (e.g. *Enterprise CAs: 2 · templates: 26 · trusted root CAs: 1 ·
NTAuth certificates: 1*) and where and when the data was read (*read from dc01.contoso.test, 10/13/2026 2:00 PM*). The
overview reads with one paged search of `CN=Public Key Services,CN=Services,CN=Configuration,…` including the security
descriptors. *Refresh*
(F5) reads again.

The **What the read observed** panel says what the read could not see – AD silently leaves out the objects the account
cannot read:

| Note | Meaning |
|---|---|
| *The Public Key Services container was not found – no AD CS in this forest* | a forest without AD CS (e.g. the Samba lab); the overview is empty |
| *Access to the Public Key Services container was denied – the PKI was not evaluated* | the window's account cannot read the container; nothing is assessed as "safe" |
| *A PKI object is not visible – it is missing or cannot be read* | a well-known container is missing (`CN=NTAuthCertificates`, `CN=Enrollment Services`, `CN=Certificate Templates`, `CN=Certification Authorities`, `CN=AIA`, `CN=CDP`, `CN=OID`, `CN=KRA`) |
| *The template's security descriptor could not be read – its rights were not evaluated* | no right to read the template's permissions; such a template is never treated as safe |
| *A certificate value is not valid DER* (and the same for a CRL) | the row stays, but without details |
| *The computer object of the CA server was not found* | the CA has no *Open computer* and *Remote actions…* |
| *The CA server is in another domain – its SID is unknown, so it counts as an account outside Tier 0* | a child domain window, the CA in the root domain (chapter 11) |
| *A trustee or a linked group could not be resolved in this window (another domain of the forest)* | a right or a group from another domain of the forest – the account count is unknown |

A transient controller error (server unavailable, busy) is a read error, not the message "no AD CS in this forest".

### 3.1 Enterprise CAs

The `CN=Enrollment Services` objects – columns *Name*, *Host*, *Valid to*, *Status*, *NTAuth* and *Templates*. The
details pane of the selected CA:

- **CA certificate** – subject, issuer, validity, public key, signature algorithm, serial number, thumbprint (SHA-1) and
  SHA-256, subject alternative name, intended purposes, CRL distribution points and authority information access; the
  number of certificates in `cACertificate` (renewals included – the newest one is shown).
- **Certification path** built only from the CA certificates stored in AD (issuer = subject, authority key identifier =
  subject key identifier): *(trusted root CA in AD)* at the end or *(the issuer's certificate is not in AD)*. Nothing is
  downloaded from the network.
- **Certificate templates to issue** (`certificateTemplates`) with the *Open template* button.
- **Certificate enrollment web services (CES)** from `msPKI-Enrollment-Servers`.
- **Open computer** and **Remote actions…** (K1, [COMPUTERS.md](COMPUTERS.md)) for the CA host – by the computer object
  found in the window's domain (by `dNSHostName`). A host from another domain of the forest: *The CA host belongs to
  another domain of the forest: open it from a window of that domain.*

### 3.2 Trusted CAs and NTAuth

The certificates of `CN=Certification Authorities` (*Trusted root CA*), `CN=AIA` (*Intermediate CA (AIA)*, *Cross
certificate (AIA)*) and `CN=NTAuthCertificates` (*NTAuth*) – columns *Store*, *Subject*, *Issuer*, *Valid to*, *Status*,
*Enterprise CA* (matched by the certificate's hash, not by name) and *Thumbprint*; details as in 3.1.

The NTAuth summary: *NTAuth certificates: 1 · enterprise CAs in NTAuth: 1 of 2*. An enterprise CA is in NTAuth when the
store holds any of its certificates. When a CA publishes logon templates (client authentication) but is not in NTAuth,
the overview warns: *Kontoso Główny CA issues logon certificates (Logowanie-Kartą) but is not in NTAuth: smart-card and
certificate logon with its certificates fails.*

### 3.3 CRLs

The lists of `CN=CDP` – columns *CA*, *Host*, *Kind* (*Base CRL*, *Delta CRL* with the number of its base CRL,
*Authority revocation list (ARL)*), *Number*, *Effective date*, *Next update*, *Revoked* and *Status*. A list is
assigned to its CA by issuer and key identifier, never by the container's name (`certutil` changes the CA names in
`CN=CDP` and `CN=AIA`). Revoked certificates are only counted – P1 does not show their serial numbers.

### 3.4 Key recovery agents and OIDs

- **Key recovery agents** (`CN=KRA`): *Agent*, *Subject*, *Issuer*, *Valid to*, *Status*. Key recovery is outside the
  scope of the program.
- **OIDs** (`CN=OID`): *Display name*, *Kind* (*Certificate template*, *Issuance policy*, *Application policy*,
  *Other*), *OID* and *Linked group* (`msDS-OIDToGroupLink`) with the *Open group* button. An issuance policy linked to
  a group puts that group into the Kerberos ticket of whoever logs on with such a certificate – see ESC13 in chapter 5.

### 3.5 Health

The **Health** tab assesses the PKI the way *Enterprise PKI* (`pkiview.msc`) does, for all CAs at once. Columns *CA*,
*Item*, *Status*, *Valid to*, *Location* and *Result* (the result of the HTTP check). Rows for every enterprise CA: *CA
certificate* (the newest one of `cACertificate`), the *AIA location* and *CDP location* of its certificate (where the
certificate and the CRL of its issuer are), its *Base CRL* and *Delta CRL* from `CN=CDP` and the *Delta CRL location*;
in addition the key recovery agent certificates and the NTAuth certificates.

| Status | Certificate | CRL |
|---|---|---|
| *OK* | valid, with more than the threshold left | at least `max(1 day, 20 % of the CRL's validity)` left until the next update |
| *Expiring* | at most as many days left as the threshold: 180 days for CA certificates, 30 days for the others (chapter 9) | less than `max(1 day, 20 %)` left |
| *Expired* | after `NotAfter` | after `nextUpdate` |
| *Unavailable* | object missing, value unreadable, a location without the issuer's certificate or a failed HTTP check | no CRL, a location without this CA's CRL or a failed HTTP check |
| *Unknown* | before `NotBefore` or a location that was not checked | a CRL without `nextUpdate` (never *Expired*) or before its effective date |

Locations:

- `ldap:///CN=…` (no host) – checked against what was read: a found object has its own state, a missing object or an
  object without this CA's certificate or CRL is *Unavailable*; a location outside `CN=Public Key Services` is
  *Unknown*.
- `ldap://host/…`, `file:` and UNC paths – *Unknown* (not checked): the program does not connect to another server.
- `http://` and `https://` – *Unknown* until the operator presses *Check HTTP URLs* (3.6).
- OCSP has no health row (as in `pkiview.msc`) – it is only on the *HTTP URLs* list.

On the status line of the tab: a summary (*OK: 9 · expiring: 1 · expired: 0 · unavailable: 1 · unknown: 4*) and, after the
HTTP URLs were checked, their count; above the list the thresholds used and – until the URLs were checked – a note that
their rows are *Unknown*. The states are computed **when shown** from the read, the current thresholds and the clock: every time the tab is
selected, after F5 and after the thresholds change in the settings – without reading the directory again.

### 3.6 Checking the HTTP URLs

The `http` and `https` URLs of the certificates (AIA – CA issuers, CDP – base CRL, delta CRL, OCSP) are checked **only
when the operator presses *Check HTTP URLs*** on the *Health* tab. Nothing is fetched otherwise.

- No credentials, cookies or pre-authentication reach the target server. When the workstation uses a proxy server, the
  requests go through it, and only the proxy gets the credentials of the Windows account.
- At most 3 redirects – each target checked by the same rules; 15 s per URL including the body; a body of up to 20 MB; 4
  URLs at a time.
- `file:`, UNC paths (they would send NTLM to the named host), `ldap://` (another controller) and URLs with a user name
  and password are never contacted: *Not checked (not an http/https URL)*.
- An AIA body must be a certificate (DER, PEM or a PKCS #7 bundle – its first CA certificate counts), a CDP body a CRL;
  for OCSP only reachability counts: every HTTP response is *OK* with its status code (P1 sends no OCSP request).
  Building the HTTPS chain downloads nothing.
- Results: the **HTTP URLs** list with the columns *Kind*, *Location* and *Result* (*OK*, *Not found (404)*, *HTTP
  error*, *No answer within 15 s*, *Larger than 20 MB*, *Not a certificate or CRL*, *The HTTPS handshake failed*, *The
  host name does not resolve*, *The connection failed*, *Not checked (not an http/https URL)*), and the health rows get
  their states. The fetched body is discarded right after it has been read; the results stay in the window's memory
  until F5.
- The progress (*Checking the AIA, CDP and OCSP addresses – 3 of 8…*) is on the status line of the tab; *Check HTTP URLs*
  is its *Cancel* meanwhile, and a stopped check does not change the results.

### 3.7 LDAPS certificates of the domain controllers

The **LDAPS certificates** tab checks the certificate every domain controller of the window's domain presents on its
LDAPS port:

- **When:** the first time the tab is opened, when *Check LDAPS certificates* is pressed and – once the tab has been
  opened, while the overview stays open – after F5 (in any PKI document of the window: F5 drops the probe results with
  the read) and after a change of the domain controller. Never in the background.
- **What:** a TCP connection to port 636 of every domain controller (and 3269 on global catalogs) and **only the TLS
  handshake** – no LDAP bind, no client certificate (the controller asks for one – the program offers none) and no
  application data. At most 4 controllers at a time, 5 s each; the window's controller first. The target is the name
  from `dNSHostName`, never an IP address.
- **Columns:** *Domain controller*, *Port* (*636* or *3269 (global catalog)*), *Result* (*LDAPS certificate presented*,
  *Host name not resolved*, *Port closed*, *DC without an LDAPS certificate (the TLS handshake failed)*, *No answer
  within 5 s*, *Not a valid host name*), *Checks*, *Valid to* and *KDC certificate*.
- **Status line:** the probe (*Checking the LDAPS certificates of the domain controllers…*) can be stopped – *Check LDAPS
  certificates* is its *Cancel* meanwhile, and a stopped probe does not change the results. The result is the rows and the
  summary (*Ports checked: 3; OK: 2; with a problem: 1.*). A probe that could not be made is not hidden by the tab: the
  line says why and offers *Retry*.
- **Checks** of the presented certificate: the name matches the controller (a DNS entry of the subject alternative name,
  without one the common name; a wildcard only as the whole first label), the domain name in the SAN (a warning only:
  *the domain name is not in the SAN (ldaps://contoso.test fails)*), the Server Authentication EKU (or no EKU), the
  validity (the threshold for certificates, not for CAs), a chain to a root CA published in AD and the issuer in NTAuth.
  The chain is built only from the certificates read from AD – without downloads and without the Windows certificate
  store, so the automatic root certificate update of Windows does not download anything either.
- **KDC certificate** is an indicator from the certificates published in `userCertificate` of the domain controller
  object (not from the LDAPS certificate and not from the KDC's own store – stage P4b reads that): *Ready (from the
  certificates published in AD)*, *No KDC Authentication EKU* (e.g. a certificate of the version 1 *Domain Controller*
  template: PKINIT works, but not with strict KDC validation), *Issuer not in the NTAuth store*, *Expired*, *Unknown –
  no certificate published in AD*.

## 4. Certificate templates

A list of all `CN=Certificate Templates` objects with the columns:

| Column | From |
|---|---|
| *Display name*, *Template name (cn)* | `displayName`, `cn` |
| *Schema*, *Version* | `msPKI-Template-Schema-Version` (1–4; missing = 1), `revision` and `msPKI-Template-Minor-Revision` |
| *Intended purposes* | the application policies of templates of version 2 and later (the CA issues the certificate from them), otherwise `pKIExtendedKeyUsage`; none = *Any purpose (no EKU)* |
| *Validity period*, *Renewal period* | `pKIExpirationPeriod`, `pKIOverlapPeriod` – in the largest unit that divides the period exactly: years (365 days), months (30 days), weeks, days, hours – as in `certtmpl.msc` |
| *Minimum key size, provider* | `msPKI-Minimal-Key-Size`, `pKIDefaultCSPs` (in priority order) |
| *Subject name* | *Supply in the request* or *Build from Active Directory information* |
| *CA manager approval*, *Authorized signatures* | the `CT_FLAG_PEND_ALL_REQUESTS` flag, `msPKI-RA-Signature` (missing = 0) |
| *Publish in AD*, *Superseded templates*, *Issuance policies* | `CT_FLAG_PUBLISH_TO_DS`, `msPKI-Supersede-Templates`, `msPKI-Certificate-Policy` |
| *Issued by* | the enterprise CAs that list the template in `certificateTemplates`; otherwise *not issued by any CA* |
| *Who can enroll* | the summary of 4.2 |

The status line gives the summary *26 templates, 2 not issued by any CA · accounts counted: 1,234* and the selected
template. Above the list: the search (Ctrl+F; name, OID, purpose, CA, trustee) and the *Only templates no CA issues* box.
The details pane of the selected template has the parts *General*
(template OID, application policies, extended key usage (`pKIExtendedKeyUsage`), policies an authorized signature must
carry, cryptographic providers), *Flags*, *Who can enroll* and *Who can change the template*. *Copy details* copies the
template's description to the clipboard, *Refresh* (F5) reads again. The count of the accounts is a stage of the read
(*counting the accounts: 500*) and can be stopped; when it fails, the line says that the list shows who may enroll but not
how many accounts that is, and offers *Retry*. A list without rows says why: *No template matches the filters.* with the
action *Clear the filters* (the search and *Only templates no CA issues*), and in a forest without templates *No
certificate templates were found.* with the action *Refresh*.

### 4.1 Flags

Four groups: *Subject name (msPKI-Certificate-Name-Flag)*, *Enrollment (msPKI-Enrollment-Flag)*, *Private key
(msPKI-Private-Key-Flag)* and *General (flags)*. Every bit that is set is a sentence in the UI language, e.g. *The
enrollee supplies the subject name in the request* or *The SID security extension (szOID_NTDS_CA_SECURITY_EXT) is not
added*; the technical name of the bit (`CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT`, `CT_FLAG_NO_SECURITY_EXTENSION` …) is in the
tooltip. General bits that the protocols ignore are marked *(obsolete, ignored)*. Bits the MS-CRTD specification does
not describe are shown as *Unknown bits: 0x…* (this includes `0x80` and `0x200` of the enrollment flag, which Certipy
lists). The private key fields *Minimum CA version* and *Minimum client version* are numbers, not flags.

### 4.2 Who can enroll and who can change a template

The rights are read from the template's DACL **the way Windows evaluates them** (AccessCheck): each right is decided by
the first ACE in the order of the list that applies to the account and covers that right – a deny ACE as well;
inherit-only ACEs and ACEs for other object classes are skipped, generic rights (GENERIC_*) are expanded.

- **Who can enroll:** *Enroll* and *Autoenroll* (also through *Full control*; *Autoenroll* alone does not enroll –
  *Enroll* is needed as well).
- **Who can change the template:** *Full control*, *Modify permissions*, *Modify owner*, *Write all properties*, *Write
  a security-relevant property* (for each of the nine attributes `msPKI-Certificate-Name-Flag`, `msPKI-Enrollment-Flag`,
  `pKIExtendedKeyUsage`, `msPKI-Certificate-Application-Policy`, `msPKI-RA-Signature`, `msPKI-RA-Application-Policies`,
  `msPKI-RA-Policies`, `msPKI-Certificate-Policy`, `msPKI-Template-Schema-Version` separately), *Write another property*
  and *Owner*. Rights nobody holds are left out.

First – at once – the trustees of the ACL are shown (names from AD). Then, in the background, **one pass over the
accounts of the domain** (*Counting accounts…*) expands the group memberships, nested and primary ones included: every
right and trustee gets the number of accounts (*412 accounts (+ 9 disabled)*), the first 20 accounts and an *In total*
row. There is one pass per window – the security review and the readiness report use it too – and it ends when the
window is closed or the controller changes. When counting fails, the trustee view stays with the reason.

Every trustee has a **class**, which decides the assessment in the security review:

| Class | Who |
|---|---|
| *Tier 0 / infrastructure* | the Tier 0 groups of the program's catalog and every account or group that belongs to them (nested too); SYSTEM, ENTERPRISE DOMAIN CONTROLLERS, SELF, CREATOR OWNER, Administrators; in every domain of the forest (by RID): the Administrator account (500), Domain Admins (512), Domain Controllers (516), Cert Publishers (517), Schema Admins (518), Enterprise Admins (519), Read-only Domain Controllers (521), Enterprise Read-only Domain Controllers (498), Key Admins (526), Enterprise Key Admins (527); the CA's computer account |
| *Broad group* | Everyone, Authenticated Users, ANONYMOUS LOGON, This Organization, INTERACTIVE, NETWORK, the built-in Users and Guests groups, and Domain Users (513), Domain Guests (514) and Domain Computers (515) of every domain of the forest |
| *Account or group outside Tier 0* | every other trustee |

The name of an account or group with the *Open* button opens its property sheet (all members of a group are on its
*Members* tab). A broad group shows the count only (*Broad group: practically every account belongs to it.*). A trustee
from another domain of the forest has *count unknown (another domain)*. A template whose descriptor could not be read
shows *The template's security descriptor could not be read: its rights are not evaluated (never treated as safe).*

### 4.3 Comparison and export

- **Compare…** opens the *Compare templates* pane inside the document: two templates selected in the list (Ctrl+click)
  or the selected one and a second one chosen in the pane (*with*). The rows in which they differ are highlighted;
  *Differences only* hides the others, *Differences: N* gives their number, *Close the comparison* closes the pane.
- **Export to CSV…** and **Export to HTML…** write the shown (filtered) templates to a file the operator picks. The CSV
  is protected against Excel formulas. The HTML report is a self-contained page (no scripts and no resources from the
  network) with the footer: *This report holds template names, OIDs, purposes and account names and counts of the
  directory. Keep it with the same care as the directory itself.*

## 5. AD CS security review

The **AD CS security review** document looks for configurations open to the known attacks on AD CS. When opened it uses
the window's PKI read and account count, reads the permissions of the PKI objects (containers, NTAuth, OID objects,
enrollment services, CA objects, the CA computer objects and Tier 0 accounts), resolves the accounts and groups and then
evaluates the rules – the status line shows which stage is running and lets you stop it (*Stop*). *Check again* (F5)
reads everything again and is its *Cancel* while a check runs (there is no separate button). Stopping does not remove the
rows shown; the line says that the tab shows the results of the earlier check until the check is repeated. The scope is
always shown above the list:

> Reads the templates, the PKI objects and the accounts over LDAP (ESC1–5, 9, 13, 14, 15, 17) and changes nothing.
> Assumes every CA grants Enroll to Authenticated Users; the CA's own settings (ESC6, 7, 8, 10, 11, 16) are checked in
> stage P4b.

A default Windows PKI raises no finding (*No vulnerable configuration found – a default Windows PKI raises no
finding.*). A default, updated CA adds the SID extension to the certificates whose subject is built from AD, so a
default forest raises neither ESC9 (the template flag is clear) nor ESC16 (P4b). In a forest without AD CS the list says
*There is no AD CS in this forest – nothing to review.*

### 5.1 Severities, filters and details

- **Severities:** *Critical*, *High*, *Medium*, *Low*, *Information*; the tiles with counters (*Critical: 2*, *High: 1*
  …) filter by severity.
- **Filters:** *Severity*, *Technique* (the ESC number), *Area* (*Certificate template*, *Certification authority*, *PKI
  object*, *Account*), *Template* (related templates too – an enrollment agent finding is shown with its target
  templates) and the search (*Search the findings (title, template, account, ESC)*, regardless of diacritics); *Clear
  filters*.
- **The list** is grouped by object (*Certificate template: Użytkownik-VPN-Podatny*), the groups by their most severe
  finding first. Columns: *Severity*, *ESC*, *Object*, *Accounts and groups*, *Finding*.
- **Details** of the selected finding: *Condition*, *Attack path*, *What to do*, *Affected object*, *Accounts and
  groups* (with the class, the right and the number of accounts; *another domain – number of accounts not known*),
  *Notes*, *Related objects* and *Identifiers* (*Certipy: ESC1 · Locksmith: ESC1 · MDI: –*).

### 5.2 Checks and finding codes

The enrollment rules (ESC1, 2, 3, 9, 13, 15, 17) concern a template **in which a trustee outside Tier 0 can enroll** –
it holds an effective *Enroll* right (also through *Full control* or all extended rights; *Autoenroll* alone is not
enough). The severity follows the most dangerous class: a broad group gives the highest severity of the rule, another
account or group *Medium*; ESC13 and ESC15 take the severity of the table whatever the class. Tier 0 trustees raise no
finding. The "Approval" column says what CA manager approval or a required authorized signature does: it suppresses the
finding, lowers it by one level (with a note) or does not protect (the attacker changes the template or the account).

| ESC | Finding code | Locksmith | When there is a finding | Severity | Approval |
|---|---|---|---|---|---|
| ESC1 | `EnrolleeSuppliesSubjectClientAuth` | ESC1 | the enrollee supplies the subject (*Supply in the request*) and the certificate allows client authentication (also smart-card logon, PKINIT, any purpose) | broad group: Critical, other: Medium | suppresses |
| ESC2 | `AnyPurposeOrNoEku` | ESC2 | the certificate is valid for any purpose (*Any Purpose* or no EKU) | Critical / Medium | suppresses |
| ESC3 | `EnrollmentAgentTemplate` | ESC3 | the template issues a Certificate Request Agent certificate; the *Related objects* list – besides the CAs that publish it – the templates that accept an agent's signature | Critical / Medium | suppresses |
| ESC3 | `EnrollmentAgentTargetTemplate` | ESC3 | a template of schema version 2 or later requires an enrollment agent's signature and allows client authentication | High with an agent template a broad group can use, Medium with another one, Low without an agent template | only manager approval suppresses |
| ESC4 | `TemplateWriteable` | ESC4 | a trustee outside Tier 0 holds *Full control*, *Modify permissions*, *Modify owner*, *Write all properties* or *Write a security-relevant property*, or owns the template; *Write another property* alone – Low | Critical / Medium | does not protect |
| ESC5 | `PkiObjectWriteable` | ESC5 | a trustee outside Tier 0 can change a PKI container, the NTAuth store, an OID object, an enrollment service, a CA object in `CN=AIA` / `CN=CDP` / `CN=Certification Authorities` or the CA's computer object (full control, permissions, owner, attribute writes, creating child objects, password reset, reading the LAPS password, resource-based constrained delegation …) | Critical / Medium | does not protect |
| ESC9 | `NoSecurityExtensionClientAuth` | ESC9 | a template with `CT_FLAG_NO_SECURITY_EXTENSION` (`0x80000`) allows client authentication | High / Medium | lowers |
| ESC13 | `IssuancePolicyLinkedToGroup` | ESC13 | an issuance policy of the template is linked to a group (`msDS-OIDToGroupLink`) and the certificate allows client authentication | Tier 0 group: Critical, other: High | lowers |
| ESC14 | `WeakExplicitMapping` | – | a Tier 0 account has a weak explicit certificate mapping (High); weak mappings of the other accounts – one aggregated finding (Low); a trustee outside Tier 0 can write `altSecurityIdentities` of a Tier 0 account (Critical / Medium) | up to Critical | does not protect |
| ESC15 | `SchemaV1EnrolleeSuppliesSubject` | ESC15/EKUwu | a template of schema version 1 with an enrollee-supplied subject (CVE-2024-49019) | Medium | lowers |
| ESC17 | `EnrolleeSuppliesSubjectServerAuth` | ESC17 | the enrollee supplies the subject and the certificate allows server authentication (also any purpose) | High / Medium | suppresses |

The finding code is fixed and not translated – it goes into the CSV export (the `Code` column) and lets you compare
results between runs. The *MDI* column (the Microsoft Defender for Identity assessment identifier) stays empty until a
real identifier is confirmed.

### 5.3 Notes

| Note | Meaning |
|---|---|
| *No enterprise CA publishes the template (exploitable once it is published)* | one level lower (never below *Information*) |
| *Assumes the CA grants Enroll to Authenticated Users (the CA's own security is read in stage P4b)* | on every enrollment finding: P1 does not read the CA's own security |
| *Depends on the CA's November 2024 update (checked in stage P4b)* | ESC15 – the attack does not work on an updated CA |
| *Manager approval or an authorized signature is required – one level lower* | ESC9, ESC13 and ESC15 on a template with approval |
| *pKIExtendedKeyUsage and the application policies differ* | the rule holds on only one of the two EKU sets (5.4) |
| *A write right on an object type nothing names (counted as security-relevant)* | ESC4: an ACE with an object type neither the schema nor the program knows – counted, to be safe, as dangerous |
| *No enrollment agent template others can use* | ESC3: a target template without an available agent template – severity *Low* |

Approval is applied first, then the unpublished template.

### 5.4 Differences from `certipy find -vulnerable` and Locksmith

The rules were compared with Certipy (commit 3ae3442) and Locksmith (commit 8b555bd). The review must find everything
both tools find for the ESCs of the LDAP list; the differences are deliberate:

- **Both EKU sets.** Certipy and Locksmith read only `pKIExtendedKeyUsage`, while the CA issues templates of version 2
  and later from the application policies (`msPKI-Certificate-Application-Policy`). The review checks both sets and
  raises a finding when the rule holds on either; when the result depends on the set, it adds the note
  *pKIExtendedKeyUsage and the application policies differ*.
- **Approval for ESC9, ESC13 and ESC15.** Certipy leaves these findings out when the template requires CA manager
  approval or an authorized signature; Locksmith always reports them. The review reports them one level lower with a
  note. For ESC1, ESC2, ESC3 and ESC17 approval suppresses the finding – as in both tools.
- **Graded ESC4.** Certipy reports only a write of all properties, Locksmith every write right except *Enroll* and
  *Autoenroll*. The review reports both cases: a write of all properties, of a security-relevant property or of an
  object type nothing names at the full severity, a write of another property as *Low*.
- **ESC15** follows Certipy's condition (schema version 1 and a subject from the request). Locksmith reports every
  version 1 template in which someone outside Tier 0 can enroll – on a CA without the update the requester of any such
  template can also add the *Certificate Request Agent* application policy (EKUwu → ESC3). The review keeps Certipy's
  condition so that the default *User* template raises no finding.
- **ESC17** follows Certipy's definition: server authentication or any purpose. Locksmith checks only the Server
  Authentication OID (`1.3.6.1.5.5.7.3.1`).
- **ESC1 and ESC2 together.** A template with a subject from the request and any purpose (or no EKU) raises both
  findings (as well as ESC3 and ESC17) – as in Certipy; the list groups them under one template.
- **ESC3 targets.** A template of schema version 1 with client authentication (e.g. the default *User*) is only a
  related target of the enrollment agent finding ("ESC3 Target Template" in Certipy), never a finding of its own.
- **Safe trustees** are Locksmith's `SafeUsers` set extended with the program's catalog of Tier 0 groups and the
  accounts that belong to them – which is why a default Windows PKI raises no finding.
- **The CA's security.** P1 does not read the *Enroll* right on the CA itself (P4b) and assumes the default
  *Authenticated Users*; the note on every enrollment finding says so.
- **Unpublished templates** are reported one level lower with a note – they become dangerous only once published.
- **The `CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT_ALT_NAME` flag (`0x10000`) alone** does not raise ESC1 – as in Certipy and
  Locksmith.
- **ESC6, ESC7, ESC8, ESC10, ESC11 and ESC16** need a read of the CA's configuration or of the domain controllers –
  stage P4b checks them; ESC12 is outside the scope of the program. The P1 review does not show these findings.
- **Trustees from another domain of the forest** are shown without an account count (*another domain – number of
  accounts not known*), and the account count in the message then has the form `N+`.

### 5.5 Navigation, copying and export

- *Open template* goes to the *Certificate Templates* document, *Open CA* to the overview with the CA selected, and
  *Open account*, *Open computer* and *Open object* open the property sheet (the accounts of ESC14 findings, the objects
  and CA computers of ESC5).
- *Copy* copies the selected finding to the clipboard.
- *Export to CSV…* and *Export to HTML…* write the **filtered** findings to a file the operator picks. The CSV
  (protected against formulas) has the columns severity, ESC, area, object, title, condition, attack path,
  recommendation, accounts and groups, notes, related objects, the Certipy, Locksmith and MDI identifiers and the
  finding code. The HTML report is a self-contained page with the filter line and the footer: *The report contains names
  of your directory objects. Store and share it like any other administrative document.*
- **The check itself changes nothing.** *Repair…* (5.6) repairs the findings about certificate templates; PKI objects,
  accounts and the settings of the certification authorities are changed by hand, in the Certificate Templates console
  (`certtmpl.msc`), in the object's permissions or on the CA.

### 5.6 Repairing findings about certificate templates

**Repair…** (the button in the details of the selected finding and the first command of the list's menu) repairs a
finding about **one certificate template** through the change plan. For findings the program does not repair, the button
is disabled and the reason stands under the buttons.

1. The *Repair template* window shows the finding and the repairs that fit it. **None is selected beforehand.** A repair
   that is not available is greyed out and says why (already set, the schema version of the template, the right comes
   only from inheritance or from the ownership, the permissions cannot be read). For removing rights there is a list of
   the accounts and groups outside Tier 0 with their numbers of enabled accounts: broad groups (*Domain Users*,
   *Authenticated Users*) are checked, the others are not.
2. **Prepare plan** reads the template and its permissions again from the domain controller and counts the enabled
   accounts that can enroll before and after the change (progress and *Stop*; every account of the domain is counted, so
   it takes a while in a large domain). Nothing is written. When there is nothing to change, the window says why.
3. **The change plan preview** shows what will change – settings and rights in words and the PowerShell equivalent – and
   the warnings: who loses the right to enroll and how many enabled accounts will be able to enroll, who can still enroll
   (and that the finding stays then, unless another checked change removes it), who keeps the right to enroll when the
   right to change is removed, who can still change the template, that approval holds autoenrollment requests too, and
   that the CA applies the change only after it has reloaded its templates. Executing needs the template name (`cn`)
   typed; Enter does not execute.
4. After executing, the review checks again. *Undo* in the preview restores the previous values and permission entries
   (the order of the explicit entries may differ, the access is the same). The undo can fail when the repair took away
   rights that you rely on yourself.

| Repair | What it writes on the template |
|---|---|
| *Require CA certificate manager approval* | the flag `CT_FLAG_PEND_ALL_REQUESTS` (`0x2`) in `msPKI-Enrollment-Flag` |
| *Build the subject from Active Directory* | clears `0x1` and `0x10000` in `msPKI-Certificate-Name-Flag`; when the template has no subject source at all, adds the directory path and the UPN (users) or the DNS name (computers) |
| *Add the SID security extension again* | clears `0x80000` in `msPKI-Enrollment-Flag` |
| *Require a signature of an enrollment agent* | `msPKI-RA-Signature` = 1 and `msPKI-RA-Application-Policies` = Certificate Request Agent – only on a version 2 template without such a policy |
| *Remove the right to enroll* | takes *Enroll* and *Autoenroll* from the checked accounts and groups in the access list (DACL) |
| *Remove the right to change the template* | takes the rights to write, delete, change the permissions and the owner from the checked accounts and groups |

Every change of a setting also raises the minor revision of the template by 1 (as `certtmpl.msc` does; the undo restores
the number); the program does not raise the major revision, so nobody enrolls again.

| Finding | Repairs |
|---|---|
| ESC1, ESC17 | approval, subject from AD, agent signature, removing enrollment |
| ESC2 | approval, agent signature, removing enrollment |
| ESC3 (both codes) | approval, removing enrollment |
| ESC4 | removing the right to change |
| ESC9 | SID extension, removing enrollment, approval (only lowers the severity) |
| ESC13 | removing enrollment, approval (only lowers the severity) |
| ESC15 | removing enrollment; approval and subject from AD are shown as not available – the finding concerns version 1 templates, whose settings are not edited |

**What *Repair…* does not repair** (and why):

- **ESC5** (PKI containers, NTAuth, OID objects, enrollment services, CA computers) and **ESC14** (mappings and accounts)
  – these are objects other than templates; a wrong entry on a PKI object can stop the CA.
- **ESC4 by ownership only** and **inherited rights** from a container: the program changes neither the owner nor the
  container.
- **ESC15 at its root** (the CA update of November 2024) and **the link of an issuance policy to a group (ESC13)** on the
  OID object.
- **ESC6, 7, 8, 10, 11, 12, 16** – settings of the CA, IIS, the domain controllers and the HSM (registry), which the
  program does not change.
- The program touches no deny entry, no owner, no inherited or further inherited entry and no right of a Tier 0 account.

## 6. Strong mapping and NTAuth readiness

A separate PKI document (this is not *Check environment readiness…* of stage S). It answers the question **who will not
be able to log on with a certificate** under full enforcement of strong certificate mapping (KB5014754) and without the
CA in NTAuth. The rows have the status *OK*, *Warning*, *Problem* or *Not checked*, a description and *What to do*; the
status line has the status counters, followed by when and where the report was read.

| Area | What it checks | Statuses |
|---|---|---|
| *Explicit certificate mappings (altSecurityIdentities)* | the accounts with mappings found by the account count (Tier 0 accounts first) | a weak mapping on an enabled Tier 0 account – *Problem*; on another account – *Warning*; only invalid values – *Warning*; accounts with strong mappings only – one *OK* row; Kerberos names are ignored |
| *Authentication templates and the SID extension* | published templates with client authentication in the application policies or in `pKIExtendedKeyUsage` | `CT_FLAG_NO_SECURITY_EXTENSION` – *Problem* (ESC9); the enrollee supplies the subject – *Warning* (the CA adds no SID, logon needs a strong explicit mapping); the others – one *OK* row |
| *Enterprise CAs and the NTAuth store* | every enterprise CA | in NTAuth – *OK*; outside NTAuth while publishing logon templates – *Problem* (with the list of templates); outside NTAuth without logon templates – *OK* |
| *LDAPS certificates of the domain controllers* | the result of the check of chapter 3.7 | a wrong name, no server authentication, not valid, port 636 closed or a failed handshake – *Problem*; expiring within the threshold, no chain to a CA in AD, no domain name, port 3269 closed, no answer, an unresolved name – *Warning*; not checked – *Not checked* |
| *KDC certificates (published on the domain controller objects)* | the certificates in `userCertificate` of every domain controller | ready – *OK* (expiring within the threshold – *Warning*); no KDC Authentication EKU – *Warning*; issuer outside NTAuth or expired – *Problem*; no published certificate – *Not checked*; read-only domain controllers are marked |
| *KDC events* | the events 39, 40, 41, 45 and 21 of the domain controllers | always *Not checked* – the event analysis comes in stage P5; until then filter the *System* log of every domain controller in the event log reader ([EVENT-LOGS.md](EVENT-LOGS.md)) |

- **Check LDAPS certificates** – the report connects to the domain controllers **only when this button is pressed** (the
  same TLS handshake as in 3.7). Otherwise it shows the result of an earlier check in the overview or *Not checked*. The
  check is on the status line and can be stopped; a stopped one does not change the results.
- *Read again* (F5) reads the PKI objects, the domain controllers and the accounts again.
- The rows have the buttons *Open account*, *Open template* and *Open CA*. Each area shows up to 100 rows (*… and N
  more*); *Copy* and *Export to CSV…* include all of them.
- The thresholds and the clock apply when shown – changing the thresholds in the settings rebuilds the report without
  reading.

## 7. Property tabs on accounts

Three read-only tabs – nothing can be changed on them (editing comes in a further part of P3). A tab is shown only when the schema knows
its attribute.

| Tab | User (and `inetOrgPerson`) | Computer | Contact |
|---|---|---|---|
| *Published Certificates* | after *Organization* | after *Status* | yes |
| *Name Mappings* | yes | yes | – |
| *Key Credentials* | yes | yes | – |

The tabs are in the order of the table, before the *Member Of* tab.

### 7.1 Published Certificates

The certificates of `userCertificate`, then of `userSMIMECertificate` (the PKCS #7 bundles Outlook stores are unpacked
to the user's certificates). The tab reads them only once it is opened; *Refresh* reads again. The certificates of every
account of a domain or an organizational unit at once, with their revocation state, are on the *In the directory* page
of the *Certificates* window (chapter 13).

- Columns: *Issued To* (the common name, without it the UPN, the e-mail address or the first DNS name of the SAN),
  *Issued By*, *Intended Purposes* (the names of known EKUs, otherwise the OID; no EKU = *All (no EKU)*), *Valid To*,
  *Status* (*Valid*, *Expiring (N days left)* – by the threshold for certificates –, *Expired*, *Not yet valid*),
  *Template*, *Thumbprint* (SHA-1) and *Attribute*.
- *Certificate details*: subject, issuer, serial number, valid from and to, intended purposes with their OIDs, template,
  the user principal name, e-mail address and DNS names of the SAN, the SID from the SAN URL (strong mapping) and from
  the security extension, public key, signature algorithm, SHA-1 and SHA-256.
- The template's name comes from the template extension in the certificate; the program reads the display name from
  `CN=Certificate Templates` on the window's controller (one search).
- **Copy to File…** writes the certificate (DER, `.cer`) to a file the operator picks; **Copy thumbprint**.
- A value that is not a certificate has the row *Unreadable value (not a certificate)*.

### 7.2 Name Mappings

The explicit certificate mappings of `altSecurityIdentities` with their strength under KB5014754:

| Form | Kind | Strength |
|---|---|---|
| `X509:<I>…<SR>…` | *Issuer and serial number* (the serial number in reversed byte order) | *Strong* |
| `X509:<SKI>…` | *Subject key identifier* | *Strong* |
| `X509:<SHA1-PUKEY>…` | *SHA1 hash of the public key* | *Strong* |
| `X509:<I>…<S>…` | *Issuer and subject* | *Weak* |
| `X509:<S>…` | *Subject only* | *Weak* |
| `X509:<RFC822>…` | *E-mail address (RFC822)* | *Weak* |
| anything else (e.g. `<SR>` without `<I>`) | *Not a valid mapping* | *Invalid* |

The *X.509 certificates* list has the columns *Mapping*, *Strength (KB5014754)*, *Issuer* and *Subject or identifier*
(for the form with a serial number: *Serial number …* in the certificate's byte order); a separate *Kerberos names* list
shows the `Kerberos:` values. Above the lists the warnings: *Weak mappings: N. Under full enforcement of strong
certificate binding (KB5014754) the domain controller refuses them…* and *Invalid values: N (the KDC ignores them).*
*Copy* copies the selected value as stored. The ADUC *Name Mappings* tab creates weak forms only.

### 7.3 Key Credentials

The key metadata of `msDS-KeyCredentialLink` (Windows Hello for Business, FIDO keys, device keys): *Key ID* (Base64),
*Device ID*, *Source* (*Active Directory*, *Microsoft Entra ID*), *Usage* (e.g. *Windows Hello for Business (NGC)*,
*FIDO security key*), *Created*, *Last logon (approximate)* and *Remarks* (*Unreadable entry*, *The key hash does not
match (the entry was changed)*). The tab never shows the key itself. The warning: *An entry nobody enrolled may be a
Shadow Credentials attack: whoever wrote it can log on as this account.* The buttons *Copy key ID* and *Copy device ID*.
The key history from the Sternik Watchdog service comes in stage P5.

## 8. Key material: the Attribute Editor and lists

These attributes are **never** shown, copied, edited or exported: `userPKCS12`, `msPKIAccountCredentials`,
`msPKIDPAPIMasterKeys`, `msFVE-KeyPackage`, `msDS-ManagedPassword`, `supplementalCredentials`,
`msLAPS-EncryptedPassword`, `msLAPS-EncryptedPasswordHistory`, `msLAPS-EncryptedDSRMPassword`,
`msLAPS-EncryptedDSRMPasswordHistory` and every other secret attribute (known by name or confidential in the schema)
that the schema gives a binary syntax.

- **Attribute Editor:** the value is `••••••••` (or *<not set>*), the row is read-only with a lock and the reason
  *Confidential value (key material): never shown, copied or edited*; the *Edit* and *Copy* buttons are disabled, the
  value editor does not open and no change of the attribute can be staged.
- **Lists:** the column chooser does not offer these attributes, and a column from a saved view shows the mask, which is
  all the CSV export writes; Ctrl+C leaves such a column out, as it does every secret column. In a list cell the mask
  goes by the names above (the column chooser offers no binary attribute anyway).
- **Operator-readable secrets** – the clear-text LAPS password, the BitLocker recovery password and confidential text
  attributes – work as before: masked, revealed deliberately and copied through the secure clipboard. Whether to mask
  them like the keys is a question for the team.
- `userPKCS12` is also a secret attribute for the Sternik Watchdog service: the service rejects a configuration that
  would watch it.

## 9. Settings

*Tools → Settings → Group Policy and certificates*, the **Certificates** section ([SETTINGS.md, chapter
9](SETTINGS.md#9-group-policy-and-certificates)):

- **Certificate expiry warning (days)** – 30 by default: the LDAPS and KDC certificates of the domain controllers, the
  key recovery agent certificates, the certificates published on accounts and, in the *Certificates* window, the
  *expiring* states of the *In the directory*, *In the folder*, *In the CA database* and *Checks* pages.
- **CA certificate expiry warning (days)** – 180 by default (renewing a CA has to be planned).
- **Public Key Services in the tree** – on by default; the same as *View → Public Key Services in the tree*.

Both values: 1–3650 days. A CRL has a fixed rule: it is *expiring* when less than 20 % of its validity, at least one
day, is left. The thresholds apply when shown: a change re-evaluates the states in the open documents at once, without
reading the directory.

Four issuance settings (P2a + P4a) – the wizard's defaults, which every run can change:

| Setting | Default | What it does |
|---|---|---|
| **Key file root folder** | none – the wizard asks on the first run | the folder that holds the people's sub-folders (chapter 18.1); a local path or a network share; also the folder of the *In the folder* page |
| **Signing certificate template** | none | the name (`cn`) of the template used last – the wizard offers it next time |
| **Enrollment agent certificate** | none | the thumbprint of the agent certificate chosen last (chapter 17.3) |
| **Generated password length** | 12 | 12–64 characters (chapter 19) |

The root folder and the agent certificate depend on the computer and the operator, so an export of the settings leaves
them out. The `.pfx` encryption (AES-256 or 3DES) is not a setting – it is chosen for every run. The settings hold no
data of people or certificates – only the thresholds, the node toggle, the folder path, the template name, the agent
certificate's thumbprint and the password length.

## 10. Privacy and network

| Connection | To | When | What is sent |
|---|---|---|---|
| LDAP (Kerberos, signing and encryption) | the window's domain controller | opening a PKI page, F5, opening a property tab, *In the directory*, the wizard's people, the check of the folder owners, *Repair…* | queries for the PKI objects, templates, accounts, groups, domain controllers and `crossRef` objects; after a repair plan is confirmed – the write of the flags, the minor revision and the permissions of one template |
| LDAP to the global catalog (port 3268, or 3269 with LDAPS) | the same domain controller, when it is a global catalog | the wizard: people added by e-mail address | a query for the account by `mail`, `userPrincipalName` and `proxyAddresses` across the forest – read only |
| TLS handshake, ports 636 and 3269 | every domain controller of the window's domain | the *LDAPS certificates* tab (3.7): first opening, the button, F5 (on any P1 page) and a change of the controller once the tab has been opened; the readiness report – only its button | only the TLS handshake records: no LDAP bind, no client certificate, no application data |
| HTTP and HTTPS | the AIA, CDP and OCSP URLs of the certificates in AD | only after *Check HTTP URLs* (3.6) | a GET request without credentials and cookies (the proxy gets the Windows credentials) |
| DCOM/RPC (port 135 and the dynamic RPC ports), with packet privacy | the server of the certification authority you choose | *Start* and *In the CA database* (roles, views), the wizard (enrollment-agent restrictions, roles, submitting requests), *Retrieve*, the actions on the CA | certificate requests (a PKCS#10 in a CMS signed with the agent certificate), queries of the CA database with filters, the actions of an officer and an administrator (chapter 15) |
| SMB | the file server of the root folder, when it is a network share | *In the folder*, writing key files | file listings and encrypted key files – a path you chose, never an address taken from AD |
| Remote actions (WinRM) | the CA host | only after *Remote actions…* (K1) | as in [COMPUTERS.md, chapter 4](COMPUTERS.md#4-remote-actions-winrm-kerberos) |

None of these connections fetches anything by itself: building chains (the overview, the TLS probe, HTTPS, the agent
certificate, a CRL) uses only the CA certificates read from AD and reaches neither the AIA URLs nor the Windows
certificate store. The program uses neither the CertEnroll enrollment policy (its LDAP read would leave the window's
session) nor the `/certsrv` pages and reads neither the configuration nor the registry of the CA (P4b).

**Data:**

- The PKI read, the account count (counts, the first 20 names, the accounts with mappings), the findings, the TLS probe
  results and the HTTP results are **only in the memory of the connection window** – shared by its PKI pages, dropped on
  a change of the domain controller, on disconnecting and on closing the window; F5 reads them again. The property tabs
  keep their values only while the property sheet is open.
- Likewise **only in memory** are the rows of the CA database, the CRL index, the results of *In the directory* and *In
  the folder*, the results of an issuance, the passwords, the keys of pending requests and the content of the QR code, and
  the choices, account counts and plan of the *Repair template* window.
- Only **the files the operator asks for** reach the disk:
  - key files: the people's `.pfx` files in the root folder the operator chose, with folder and file names
    from the account, and the earlier files renamed to `*.bak_<time>.*` (chapter 18);
  - exports to the file the operator picks: CSV and HTML of the templates and of the security review, CSV of the
    readiness report, `.cer` from the *Published Certificates* tab, the report of an issuance run (*Save report…*:
    person, request ID, serial number, validity, file names, outcome – **never a password**), CSV of the session log.
    The HTML reports have a footer about the directory data;
  - from one certificate (chapter 25): the server's `.pfx` (and an earlier file renamed to `*.bak_<time>.*`) and the
    certificate file of *Save certificate…*.
- The program **does not write** a folder ownership marker (it only reads an old `_owner.txt`), an issuance journal, a
  certificate inventory, a QR picture, passwords or a results file. It reads the issuance history live from the CA
  database.
- **The session log** (audit) has one entry per step: the CA (the configuration string `<host>\<name>`), the person's
  DN, the action, the template and what changed (request ID, serial number, disposition, revocation reason) – never a
  key or a password.
- The settings hold only the thresholds, the node toggle and the four issuance settings (chapter 9). To the diagnostic
  log the pages write only the copy of the messages of their status line – the message key, counts, durations and the
  result code, without the names of CAs, templates, people, paths and certificates – and the PKI types print
  (`ToString()`) only kinds and counts – never a subject, thumbprint, DN, URL, serial number, password or key.
- None of this goes to the Sternik Watchdog service.

## 11. Limitations and pilot

Limitations of stage P1:

- **No read of the CA's configuration.** The *Enroll* right on the CA itself is assumed (*Authenticated Users*), the
  state of the November 2024 update (ESC15) and the CA configuration (ESC6, ESC7, ESC8, ESC11, ESC16) are unknown – P4b.
  ESC12 is out of scope.
- **No read of the domain controllers.** The strong mapping enforcement on the DC
  (`StrongCertificateBindingEnforcement`, the Schannel `CertificateMappingMethods`, ESC10) and the KDC certificate store
  – P4b/K1; the KDC indicator relies only on the certificates published in AD. The analysis of the KDC events 39, 40,
  41, 45 and 21 – P5.
- **OCSP** – only reachability, no OCSP query; from a PKCS #7 bundle at an AIA URL the first CA certificate counts. The
  health row of a CA concerns the newest certificate of `cACertificate`.
- **A child domain's window:** the computers of CAs from the forest root domain are not recognized (*The CA server
  belongs to another domain…*), so their permissions on the CA objects count as a non-Tier 0 account; trustees from
  other domains of the forest have no account count; the TLS probe checks only the domain controllers of the window.
- **Only certificate templates are repaired** (5.6): no editing of templates, permissions, NTAuth, mappings and keys
  (further parts of P3). A repair plan does not warn when it takes away rights that the operator relies on. The key
  history from the Watchdog on the *Key Credentials* tab – P5.
- The `0x80` and `0x200` bits of the enrollment flags are shown as unknown (MS-CRTD does not list them), and the
  `CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT_ALT_NAME` flag alone does not raise ESC1 – to be reassessed in P3/P4b.
- *Open* on a group opens its property sheet, not its *Members* tab directly. The readiness report has no HTML export
  and shows up to 100 rows per area.

Limitations of stage P2a + P4a:

- **The CA only with the Windows account.** In this version the program reaches the CA through the Windows components
  `certcli` and `certadm` with the Windows account you are signed in with (like the scripts). In a window connected with
  another account the CA pages and the wizard say which Windows account they would use and send nothing; a window with a
  simple bind (a DN) has no Windows account. The connection with the window's credentials comes once the lab confirms it
  (chapter 15).
- **Fixed limits of the CA client:** 2 minutes for every call (the connection too), 5 seconds to close a CA session, a
  retry every 150 ms for at most 30 s when the CA is busy (chapter 15).
- **A computer without the CA tools (`certadm`)** issues certificates, but reads no roles, database views or
  enrollment-agent restrictions and runs no officer actions (chapter 15).
- **RSA keys only.** A template that asks for another algorithm (e.g. ECDSA in a version 4 template) is *not supported
  in this version*.
- **No `.sig` files.** This version issues `.pfx` files only; the `.sig` file for the signing application follows later
  (chapter 21). A re-issue for a person whose folder holds an old `.sig` file does not change it and does not revoke its
  certificate (chapter 20.1).
- **A folder with only a `.pfx` does not say whose it is** (e.g. after the program issued into it): a re-issue into it
  has to be ticked by hand, and the program does not revoke the previous certificate by itself – it cannot read it from
  a file without the password (chapters 18.2 and 20.1).
- **The keys of pending requests are only in the memory of the connection window.** Disconnecting, closing the
  connection window or connecting as another account drops them; a certificate issued later for such a request is
  useless – deny the request or revoke the certificate (chapter 20.2).
- **Group:** members from other domains of the forest are not added. **Enrollment-agent restrictions** name templates
  and groups (not organizational units); their evaluation in the preview is a hint – the CA has the final word.
- **Tier 0 accounts** (protected by AdminSDHolder) do not get the certificate published to AD (KB 281271).
- **In the directory:** the search for accounts with certificates uses no index, so on a large domain it can take long
  (*Stop* works); old `userCertificate` values of superseded templates (KB 2884551) are shown as they are. The program
  knows revocations only from the CRLs published in AD and from the CA database.
- The window, the wizard and the screenshots are checked by the Windows CI only.

**To be confirmed in a pilot on Windows Server AD with AD CS** – the tests' fake directory (CAs, templates with Polish
names, a deliberately vulnerable template for every ESC rule and a safe counterpart, a fake CA) and the Samba lab (no AD
CS: only empty PKI containers and the LDAPS probe of the `localhost` controller) cannot settle it; scenarios and
results: [PILOT.md, chapter 3.5](PILOT.md#35-certificate-services-p1-p2a--p4a), the lab of stage P2a + P4a: chapter 24.

- the health status matches `pkiview.msc` in a domain with at least two CAs (a root and an issuing CA, base and delta
  CRLs, `ldap:///` and `http://` locations);
- the properties and permissions of every template match `certtmpl.msc` (flag sentences, periods, *Enroll* and
  *Autoenroll* with denials and nested groups), also on real AD values (negative `msPKI-*` masks,
  `msPKI-RA-Application-Policies` of version 4 templates, `CN=OID` as an `msPKI-Enterprise-Oid` object, `0x00`
  placeholder values, `crossCertificatePair`, CA names changed by `certutil`);
- on deliberately vulnerable templates the review finds everything `certipy find -vulnerable` and Locksmith find
  (differences as in 5.4), and a default Windows PKI – also from a child domain's window – raises no finding and no
  delegation in the *Privileges* tab;
- the TLS probe on Windows controllers: a client certificate request in the SChannel handshake, a controller without an
  LDAPS certificate (*DC without an LDAPS certificate*), port 3269 of the global catalog, an RODC, a chain to a CA from
  AD without internet access;
- the KDC indicator against the certificate the KDC really uses (the *Kerberos Authentication*, *Domain Controller
  Authentication* and version 1 *Domain Controller* templates);
- the HTTP URL check through a proxy server and with real AIA, CDP and OCSP URLs;
- the account tabs against ADUC and `Get-ADUser`: S/MIME certificates stored by Outlook, mappings from the ADUC tab
  (weak), Windows Hello for Business and Entra ID keys (identifiers and dates);
- the masking of `userPKCS12`, `msPKIAccountCredentials` and `msPKIDPAPIMasterKeys` in the Attribute Editor and in a
  saved view's column on a Windows Server schema;
- the time of the account count on a large domain (tests: 100,000 generated accounts in about a second);
- issuing for many people, the `.pfx` files, the CA database and the actions on the CA – the points of chapter 24.

## 12. The Start page

The first page of the window collects what needs attention:

- **The enterprise CAs** of the forest – each with its health from the overview (chapter 3.5) and your roles on it
  (chapter 15). When the CA calls cannot work in this window (e.g. the window is connected with another account than the
  Windows account), the page says why and which Windows account they would use.
- **Pending requests** awaiting approval – their number and the oldest ones.
- **Certificates that expire within the threshold** (chapter 9) – on accounts in AD, in the root folder and in the CA
  database.
- **The summary of the checks** (chapter 22) and **the validity of your enrollment agent certificate** (chapter 17.3).
- The buttons **Issue certificates for many people…** and **Issue a certificate from a request or for a server…**
  (chapter 25).

## 13. In the directory

The page shows the certificates **published on accounts**: in `userCertificate` and in `userSMIMECertificate` (the
PKCS #7 bundles Outlook stores are unpacked to the user's certificates). The scope is the window's domain or an
organizational unit. The accounts are read by a paged search from the window's domain controller, and the rows appear as
they come; *Stop* ends the read.

- **One row per certificate of an account** – also when the same certificate is in both attributes (Outlook's *Publish
  to GAL*). A value that is not a certificate has a row in the *unknown* state.
- **Columns:** account, subject, template (the name from the PKI read), issuer, serial number, validity, purpose,
  thumbprint, the state of the certificate and the state of the account (disabled).
- **States:** *not yet valid*, *valid*, *expiring* (within the threshold of chapter 9), *expired*, *revoked* (with the
  reason and date) or *revocation unknown*.
- Superseded templates can leave old values in `userCertificate` (KB 2884551) – the page shows them as they are.

**Revocation from the CRLs in AD.** The program builds a revocation index from the CRLs the overview reads from `CN=CDP`
anyway (base and delta CRLs). The signature of every CRL is checked with the CA certificate from AD; a CRL whose
signature does not verify is not used. A certificate is matched to its CRL through the CRL distribution point in the
certificate, so partitioned CRLs (`CRLPartitionIndex` of Windows Server 2025 CAs) are told apart. The answer is
*revoked*, *not revoked* or **unknown** – when AD has no CRL of that issuer and partition (the distribution point may
not publish to LDAP), the CRL is past its next update, its signature does not verify or a delta CRL is missing. A
revocation for any reason but *certificate hold* is final, also from a CRL past its next update; a hold counts only from
current CRLs, because a delta CRL may take it back. Nothing is downloaded from the network.

**Cost.** The certificate attributes are not indexed, so on a large domain the search goes through every account of the
scope. How long that takes on a real, large domain is a lab item.

## 14. In the folder

The page shows **the key files in the root folder** (the setting of chapter 9 or a folder chosen for the page). The
folder is scanned **live, in the background and streamed, anew every time** – there is no inventory file and no cache.

- **What is read:** the key files in the folder and its sub-folders (at most 8 levels), hidden and system files
  included: the `.pfx` files and the `.sig` files the old scripts left (this version creates none). The operating
  system's own files (`desktop.ini`, `Thumbs.db`, `.DS_Store`, `._*` from Macs) are not read. The scan never enters a
  symbolic link or a junction. It skips the `.bak_` copies (unless you tick *Show .bak copies*), a `_logs` folder of the
  old scripts and the program's temporary files.
- **A `.sig` file** is read without a password: its certificate is in clear (chapter 18.5). A hand-made file that has a
  PEM certificate in its first 64 KiB but another first line has the note *unknown header*; any other is *unreadable*. A
  `<base>_<time>.sig` file the old scripts wrote when the original was locked is shown with the person as an older copy.
- **A lone `.pfx` file** (no `.sig` file next to it) is a row *.pfx file (not opened)* in the *unknown* state: the
  program never asks for a password to scan a folder. Such a row does not count as a problem.
- **A `.sig` file older than its `.pfx` file** (by more than a minute, e.g. after a re-issue) no longer describes that
  `.pfx` file. Its row is an *older copy* with the certificate of the `.sig` file: the state of that certificate alone
  does not make it a problem, and *Checks* does not report it as expiring in the folder. The `.pfx` file then has a row
  of its own, *.pfx file (not opened)*.
- **States** (as in the scripts' overview): *inactive* (not yet valid), *expired*, *expiring* (within the threshold),
  *valid*, *unknown*; and *revoked* (from the CRL index or the CA database).
- **The owner in AD:** the sub-folder's name is the person's `sAMAccountName`; the program looks that account up and
  compares it with the certificate in the file by the rule of chapter 18.2: *another person*, *account disabled*, *no
  account*.
- **A person's `.bak` copies:** their number and the date of the oldest.
- Problems come first (the state, then the days left), above the list are the totals per state, a filter field (literal
  text in the person, the file and the e-mail address) and the *Only problems* box. Enter or a double-click is **Open
  folder** – File Explorer with the file selected.
- A sub-folder that cannot be listed is one *unknown* row; a root folder that cannot be listed is an error on the status
  line with *Retry*.

## 15. The connection to the certification authority

The *Start*, *In the CA database* and *Issue a certificate…* pages, the issuance wizard and *Retrieve* connect to the enterprise CA you choose
from the PKI read (`<dNSHostName>\<CA name>`). The connection is DCOM/RPC – port 135 and the dynamic RPC ports of the CA
server – with packet privacy, so a CA that enforces encrypted requests (the ESC11 fix) should accept it too (a lab
item, chapter 24, item 1). The window has one session per CA; it closes with the connection window.

**Account.** In this version the program calls the CA through the Windows components `certcli` (requests) and `certadm`
(roles, database, actions) – with **the Windows account you are signed in with**:

| Connection window | CA calls |
|---|---|
| connected with the current Windows account | work |
| connected with another account (e.g. an administrative account with a password) | do not work: the pages and the wizard name the Windows account they would use and send nothing |
| with a simple bind (a DN) | do not work: there is no Windows account |

The connection with the window's credentials (an own DCOM or RPC client) comes once the lab confirms which way works
(chapter 24).

**Roles.** The program asks every CA for your roles and enables only the actions they allow; the others are disabled
with the reason:

| Role on the CA (the *Security* tab in `certsrv.msc`) | What it allows in the program |
|---|---|
| *Read* | the views of the CA database; the three roles below give them too |
| *Request Certificates* | issuing – neither the officer's nor the administrator's role includes it |
| *Issue and Manage Certificates* – officer | approving and denying a request, revocation, taking a hold back |
| *Manage CA* – administrator | publishing a CRL |

An officer whom the CA's certificate manager restrictions do not allow to manage a requester gets a denial for that
person: the message says that the officer's role is missing or that the CA's restrictions exclude this requester.
Whether someone without the officer's role sees every row of the database or only their own is a lab item.

**Fixed limits** (not in the settings):

- **2 minutes** for every CA call, the connection too, counted from the moment the call is queued on the session. That
  is more than RPC needs to report an unreachable server (20–45 s) and more than a CRL publication or a view batch on a
  busy CA. A call that waited in the queue too long or was cancelled before it started is not sent at all – the row says
  that the request was not sent.
- **5 seconds** to close a CA session. A call stuck in DCOM finishes in the background, and the window does not wait for
  it.
- A CA that answers "busy" gets the same call again **every 150 ms for at most 30 s**.
- A failed connection to a CA during a run is remembered until the run ends – the other people of that run do not try
  again.

**A computer without the CA tools.** `certcli` is part of Windows, `certadm` part of the remote administration tools of
the CA (RSAT, *Certification Authority Tools*) and of the CA server. Without `certadm` the program **issues**
certificates, but reads no roles, database views or enrollment-agent restrictions and runs no officer actions – the
pages say that this is not supported on this computer. That `certadm` comes only with RSAT is a lab item.

**Errors** have a readable description and a numeric code: the CA server does not answer; access denied (no membership
of *Certificate Service DCOM Access* on the CA server, or no *Read* or *Request Certificates* role); you are not an
officer (for this requester); the enrollment-agent restrictions do not allow the issuance (`0x80094009` on submitting a
request); denied by the policy module; the CA does not issue this template; no such request or serial number; another CA
error; no answer within 2 minutes; cancelled; not supported in this window.

## 16. In the CA database

The page reads **the database of the chosen CA** live – instead of `certsrv.msc` and `certutil -view`.

### 16.1 Views and filters

| View | Request disposition in the CA database |
|---|---|
| *Issued* | 20 – issued |
| *Pending* | 9 – under submission (awaiting approval) |
| *Failed* | 30 – error, 31 – denied |
| *Revoked* | 21 – revoked |

These are the values `certutil -view` and `certsrv.msc` use.

- **Columns:** request ID, disposition, submission date, resolution date, requester (`Request.RequesterName` – the
  person on an on-behalf issuance), caller (`Request.CallerName` – the agent), status code and message, revocation date,
  the date the revocation takes effect, revocation reason, serial number, template (the name from the PKI read), valid
  from and to, common name, e-mail address and certificate hash. The certificate itself is read only in a row's details.
- **Filters on the CA side** (the CA returns only the matching rows): template, requester (exactly `DOMAIN\logon`),
  *expires within N days*, a range of submission dates, request ID.
- **Streamed:** the rows come in batches and are appended to a list that draws only the visible rows; *Stop* ends the
  read between batches. A database of 100,000 rows does not block the window.
- **A person's history** (before issuing and on the rows of *In the directory* and *In the folder*): the issued and
  pending rows whose requester is the person's `DOMAIN\logon` – who (the agent) issued and when, until when the
  certificate is valid, also certificates made by the scripts or by someone else.

### 16.2 Actions

Every action is a **change plan** with a preview and the session log. Right before planning the program reads the
selected rows and your roles again, and after the action it reads the changed row again. **A revocation with a final
reason** (any but *certificate hold*) and **a large action** – on more requests and certificates than the *Ask for
confirmation above (objects)* setting – ask you to type their number in the preview.

| Action (name in the plan preview) | Role | Can be undone | Equivalent in the preview |
|---|---|---|---|
| *Approve a pending request* | officer | no – the certificate is issued | `certutil -config … -resubmit <ID>` |
| *Deny a pending request* | officer | no | `certutil -config … -deny <ID>` |
| *Revoke a certificate* – with a reason | officer | only *certificate hold* | `certutil -config … -revoke <serial> <reason>` |
| *Unrevoke a certificate* – takes a hold back | officer | yes (hold again) | `certutil -config … -revoke <serial> unrevoke` |
| *Publish a CRL* – base or delta | CA administrator | no | `certutil -config … -crl` |

**Save certificate…** (on an issued certificate) reads it from the database and writes it, with its chain from AD, to the
file you choose (section 25.6). It is an export, not an action on the CA.

- **Revocation reasons:** *unspecified* (0), *key compromise* (1), *affiliation changed* (3), *superseded* (4),
  *cessation of operation* (5) and *certificate hold* (6) – effective now or from a chosen moment. A certificate on hold
  can be revoked only with a final reason; it cannot be put on hold again.
- **The preview** names the CA, the request ID or serial number, the person (from the requester or the certificate) and
  the template and says plainly what cannot be undone. The `certutil` equivalent has a comment where the command does
  something else than the step: a revocation from a chosen moment (`certutil -revoke` revokes now) and publishing the
  base CRL alone (`certutil -crl` also publishes a delta when the CA has one).
- When you approve a request that an issuance run of this connection window submitted, the program retrieves it at once
  and writes the person's files (*Retrieve*, chapter 20.2).
- **Session log:** one entry per step – the CA as the server, the person's account (when the requester cannot be found
  in AD: the CA's enrollment service object), the action, the template, the request ID, the serial number, the
  disposition and the reason before and after.

## 17. Issuing for many people

The **Issue for many people…** page issues document-signing certificates to people in AD – one or many at once – **on
behalf of each of them** (*enroll on behalf of*). A person's data comes from their AD account, and your enrollment agent
certificate signs the request, so the person does nothing. For every person the program creates a key in memory, sends
the request to the CA and writes the issued certificate with the key into that person's `.pfx` file, protected by their
password. The CA and the template must be prepared first (chapter 23).

The wizard has the steps **People**, **CA and template**, **Agent**, **Files and passwords**, the plan preview and
**Results**.

### 17.1 People

- **Where from:** the main window's selection (users only), the members of a group (nested ones too, and those whose
  primary group it is – in the window's domain), the users of an organizational unit with its subtree, or e-mail
  addresses – typed (Enter adds an address) or pasted (one per line).
- **An e-mail address** is looked up as the scripts did: in `mail`, `userPrincipalName` and `proxyAddresses` (`smtp:`) –
  across the forest, through the global catalog of the same domain controller. When the window's controller is not a
  global catalog, only in the window's domain (the step says so). A text that is no address is a row error; an address
  without an account too; several accounts open the object picker.
- **A check of every row:** a **disabled** account (a warning; the row starts unticked), an account without `mail` and
  without a UPN (a warning), a Tier 0 account (a warning – an account protected by AdminSDHolder also does not get the
  certificate published to AD), an account of another domain of the forest (information with the domain's name), the
  state of the person's folder – the owner and the existing files (chapter 18.2).
- **The person's history** from the CA database shows whether and when the person already got a certificate (chapter
  16.1).

### 17.2 CA and template

The list of templates is the templates of the PKI read that an enterprise CA issues. You choose the CA yourself
(`<host>\<CA name>`), and when only one CA issues the template, the program chooses it. The CA's health is shown with
it.

A template **can be chosen** only when it:

- has schema version 2 or later and requires **one authorized signature** with the application policy *Certificate
  Request Agent* (`1.3.6.1.4.1.311.20.2.1`);
- allows **exporting the private key**;
- uses an **RSA** key – a version 4 template with another algorithm is *not supported in this version*.

The other templates are on the list, disabled, with the reason. The agent signature requirement also means that nobody
enrolls in such a template on their own or through autoenrollment.

**Warnings** (the template can be chosen; the preview repeats them):

- the subject is supplied in the request (*Supply in the request*) – not ESC1, but *anyone with the Enroll right on this
  template can get a signing certificate in any name*;
- the template's ESC findings from the security review (chapter 5);
- CA certificate manager approval – the requests will pend (chapter 20.2);
- a key usage with *keyEncipherment*: a certificate published in `userCertificate` lets Outlook encrypt mail to a key
  the person may lose – a signature-only key is recommended;
- no *Document Signing* (`1.3.6.1.4.1.311.10.3.12`) and no *Secure Email* policy.

The program remembers the template used last (chapter 9).

### 17.3 Agent

The list of enrollment agent certificates from `CurrentUser\My` and `LocalMachine\My` – with the *Certificate Request
Agent* policy and a private key. A smart card certificate is in `CurrentUser\My` too; Windows asks for the PIN when the
program signs a request with it. A key in `LocalMachine` may need the program to run as an administrator – the row says
so.

Every row has the validity (from – to), the chain to a CA in AD (built only from certificates in AD, without downloads)
and the revocation state from the CRLs in AD when it is known. An expired or not yet valid certificate stays on the list
with its state. Only a certificate that is valid now, chains to AD, is not known as revoked and needs no administrator
rights can sign.

**The automatic choice:**

1. the certificate remembered last (chapter 9), if it still fits;
2. otherwise the one certificate whose e-mail address (in the subject's `E=` or in the alternative name) equals the
   `mail` of the window's account;
3. only when the address matches none – the one certificate with your UPN.

When there is not exactly one such certificate, you choose from the list – the program never picks "the last one left".
The step shows when the chosen certificate expires.

### 17.4 Files and passwords

- **Root folder** – the setting of chapter 9 or another folder for this run (local or a network share).
- **The .pfx encryption** – AES-256 (default) or **3DES** with a warning – only for old software: Windows Server 2016,
  old Java and macOS (chapter 18.4).
- **Passwords** – random, one per person, the length from the setting; or your own – only with one person (chapter 19).

### 17.5 Preview and execution

**The plan preview** has one object per person with the issuance step (it does not revoke the previous certificate –
chapter 20.1). **Everything is checked before the first call to the CA:**

- the template (chapter 17.2), the folder and file names (chapter 18.1), the owner of an existing folder (chapter 18.2),
  the person's account (chapter 17.1), the agent certificate – still in the store and still valid;
- your roles (chapter 15): without *Request Certificates* on the issuing CA every issuance step is an error;
- whether the CA can be reached from this window – when not (chapter 15), the preview says why and nothing is sent;
- the CA's **enrollment-agent restrictions**, read once per run: a person your restrictions do not allow to be issued
  this template is a row error; restrictions without any entry exclude everyone; a CA without restrictions adds the ESC3
  note of the review (every agent can issue for everyone); restrictions that cannot be read (your role, or a computer
  without `certadm`) give the note *enrollment-agent restrictions not checked*. The CA has the final word anyway.

The preview repeats the template's warnings, says which fields the CA takes from AD anyway (the subject built from AD,
the SID extension), which files will be renamed to `.bak` and that **an issuance cannot be undone** – the certificate
can only be revoked. A typed password is masked. The PowerShell equivalent is an INF file for `certreq` with
`RequesterName = DOMAIN\logon`, `certreq -new -cert <agent thumbprint>` and `certreq -submit -config "<host>\<CA>"` –
with the note that `certreq` leaves the key in the operator's store and writes no key file. No password is in the
equivalent or in the plan's export.

**Changed ticks.** After you tick or untick the owner of a folder the program makes the preview again. While the preview
does not match the ticks – also when making it was stopped or failed – nothing can be run, and the wizard offers **Make
the preview again**.

**Confirmation by number.** A run for more people than the *Ask for confirmation above (objects)* setting asks you to
type that number before it runs.

**Execution.** Certificates are issued to the people in turn, one person after another. A person with an error is
skipped, and one failure does not stop the others. A person's files are written in their issuance step, right after the
CA issued the certificate. **Stop** ends the run after the current person – the program does not interrupt that person's
CA calls, because an interrupted submission could leave an issued certificate without its key. With an agent certificate
on a smart card Windows may ask for the PIN. While it runs, the list of background operations shows the counts and the
last person finished, and the result rows arrive when the run ends.

### 17.6 Results

One row per person: *issued*, *pending* (with the request ID), *denied* (with the CA's message), *error*, *files not
written* or *the CA may have issued the certificate* – with the serial number, the validity, the file names and the
password (chapter 19). Buttons:

- **Open folder** – File Explorer with the `.pfx` file selected;
- **Show**, **Copy**, **Clear passwords** and the QR code (chapter 19);
- **Retrieve**, **Save again…**, **Check in the CA database** – on rows without finished files (chapter 20);
- **Issue more** – a new run with the same options;
- **Save report…** – CSV to the file you pick: person, request ID, serial number, validity, file names and
  outcome – **never a password**.

Every step is in the session log (chapter 10) – without the key and without the password.

## 18. Key files

### 18.1 Folder layout and file names

The naming rules are carried over from the scripts one to one, so existing folders keep working:

```
<root folder>\<sAMAccountName>\<base>.pfx
```

- **The sub-folder** is named after the person's `sAMAccountName` as it is.
- **The base name** is the first letter of the given name and the surname, both folded as below; when they are missing,
  in turn: the surname, the `sAMAccountName`, the display name, the part of `mail` before `@` (folded) and last the
  `sAMAccountName` as it is.
- **Folding:** lower case; `ą→a ć→c ę→e ł→l ń→n ó→o ś→s ź→z ż→z`; other diacritics removed; whitespace → `.`; everything
  outside `a–z`, `0–9`, `.`, `_` and `-` removed; several dots in a row → one; dots at the start and end removed.

| Person | Sub-folder | Files |
|---|---|---|
| Łucja Żółć-Nowak | `lucja.zolc` | `lzolc-nowak.pfx` |
| Jan de la Cruz | `jan.delacruz` | `jde.la.cruz.pfx` |

Before anything is written the program checks the paths: no reserved device name (`CON`, `PRN`, `AUX`, `NUL`,
`COM1`–`COM9`, `LPT1`–`LPT9`), no trailing dot or space, the whole path at most 259 characters (also on a
`\\server\share` share and with a `\\?\` path). A name that fails is a row error.

### 18.2 The folder's owner

The same logon name can belong to two people: in two domains of the forest, or after someone left and a newcomer got
their logon name. That is why the program checks that an existing folder belongs to the person – in the preview, before
the first call to the CA, and again right before the files are written:

1. **The `<base>.sig` file** of the old scripts (when it is missing – another `.sig` file of the folder, not a `.bak`
   copy): the SID from the certificate in the file (the security extension or the SID URL in the alternative name)
   compared with the account's `objectSid`; without a SID – the user principal name from the certificate with
   `userPrincipalName`, then the e-mail address (from the alternative name or `E=`) with `mail`. Another person's
   certificate in any `.sig` file of the folder is a mismatch.
2. **The old scripts' `_owner.txt` file**, when there is no readable `.sig`: its `SamAccountName=`, `UserPrincipalName=`
   and `Mail=` lines compared with the account. The program only reads this file – it never writes or refreshes it.
3. **A folder that does not exist, or an empty one** (the operating system's files, e.g. `desktop.ini` and `Thumbs.db`,
   do not count) – fine.
4. **A folder with files but no proof at all** (e.g. a lone `.pfx` file) – the row has the note *the folder's owner
   cannot be confirmed* and must be ticked by hand. This includes the folders the program wrote `.pfx` files into
   before: a file without the password does not tell it.

A mismatch stops that person's row. The SID also catches a reused logon name, which the scripts' marker missed.

### 18.3 Writing the files

A person's files are written in their issuance step, **after** the CA issued the certificate:

1. the new file is written into the person's folder under a temporary name (`*.admng-tmp`, encrypted content only) and
   read back;
2. the old `.pfx` file gets the name `<base>.bak_<date>_<time>.pfx`, e.g. `lzolc-nowak.bak_20261215_143005.pfx` (the
   operator's local time, as in the scripts);
3. the temporary file gets its final name.

The program does not change or rename a `.sig` file of the old scripts.

A failure before the last step undoes the changes in reverse order: the temporary file goes, and the old files stay as
they were. A file locked by another program is a row error with *Save again…* (to the same or another folder). Nothing
is deleted at the next restart of the computer and nothing needs administrator rights. The program sets no permissions
on files or folders – the IT team takes care of the root folder's permissions (chapter 23, step 6). The `.bak` copies
accumulate in the folders; *In the folder* and *Checks* show their number and age.

### 18.4 The .pfx file

PKCS #12 with the person's certificate, the chain (the issuing CA and its parent CAs – certificates from AD, nothing is
downloaded) and the private key, with the friendly name `EOBO - <display name>` (as the scripts set it):

| Encryption | Parameters | For whom |
|---|---|---|
| **AES-256** (default) | PBES2: AES-256-CBC, PBKDF2-HMAC-SHA256; MAC HMAC-SHA256; 2048 iterations | Windows 10/11, Windows Server 2019 and later, current Java and macOS |
| **3DES** (with a warning) | `pbeWithSHAAnd3-KeyTripleDES-CBC`, SHA-1 MAC, 2000 iterations | Windows Server 2016, old Java and old macOS |

The file's safety rests mostly on the password, which is why it has at least 12 characters, and only the people who
issue certificates should be able to read the root folder. The program reads `.pfx` files only in memory and never
imports them into the Windows certificate store.

### 18.5 The .sig files of the old scripts

The old scripts wrote a `.sig` file next to the `.pfx` file – a key container for the signing application the
organization uses. **This version of the program neither creates nor changes `.sig` files** (chapter 21). It reads only
the certificate in them, which is in clear, without a password and without the key: on the *In the folder* page (chapter
14) and when it checks a folder's owner (chapter 18.2).

## 19. Passwords and the QR code

**A random password** – one per person:

- no easily confused characters (`i I l L 1 o O 0`), symbols only `! @ # $ %`, at least one upper-case letter,
  lower-case letter, digit and symbol; a cryptographic random number generator;
- the length from the setting (12–64, 12 by default);
- made at execution, right before the request is submitted. A request that awaits approval gets, at *Retrieve*, the
  password its row already showed.

**Your own password** – only for a run with one person: two fields, at least 12 printable ASCII characters without
spaces. The program never shows it again, copies it or puts it into a QR code; it is not in the report, the plan's
export or the PowerShell equivalent.

**Passwords in the results:**

- the password column has a fixed-width mask – it does not give away the password's length;
- **Show** on a row reveals the password (**Hide** masks it again);
- **Copy** puts the password on the clipboard, kept out of the clipboard history and the cloud clipboard, and clears the
  clipboard after 60 s;
- **Clear passwords** removes the passwords from the rows;
- no e-mail, file, report column or printout with a password.

**A QR code with a ready text message** – after *Show* on a random password:

1. type the person's phone number – every time; the program neither takes it from AD nor remembers it; spaces, dashes,
   dots and brackets are removed, a leading `+` stays, the number has 3–15 digits;
2. the program shows a QR code with the content `SMSTO:<number>:<text with the password>`; the text is in the window's
   language and without diacritics, so that the message fits into one SMS;
3. scan the code with a phone – the messaging app opens with the message ready; press *Send*.

The QR code exists only in memory (no picture file) and goes with *Hide*, with the next row and with the window. Neither
the number nor the code is stored anywhere.

**A reminder on closing:** while a random password has been neither shown nor copied, the window asks before closing
(chapter 2).

## 20. Re-issue and requests without a certificate

### 20.1 Re-issue

On a re-issue the old `.pfx` file gets the suffix `.bak_<time>` (chapter 18.3). **In this version a re-issue does not
revoke the previous certificate:**

- a `.sig` file of the old scripts stays as it is and the person may keep using it, so its certificate stays valid (the
  preview says so and names the file); on the *In the folder* page it is from then on an older copy (chapter 14);
- the program cannot read a certificate from a lone `.pfx` file without its password.

When the previous certificate is not needed any more, revoke it on the *In the CA database* page (chapter 16) or from
*Checks* (several valid certificates of one person, chapter 22). A revocation with the reason *superseded* cannot be
undone.

### 20.2 Pending requests

When the template requires CA certificate manager approval, the row says *pending* and gives the request ID:

- that person's key is held in the memory of the connection window while the connection is open – also after the
  *Certificates* window closed;
- an officer approves the request on the *In the CA database* page (this window retrieves it at once) or in
  `certsrv.msc`;
- **Retrieve** fetches the certificate by the request ID, writes the files with the password the row already showed and
  drops the key from memory;
- closing the connection window, **Disconnect** and connecting as another account ask first and offer **Deny these
  requests** – a certificate issued later for a lost key is useless and must be denied or revoked.

A row *issued – not retrieved* is a request the CA issued whose certificate did not come back in the answer. The program
holds its key the same way, and *Retrieve* fetches the certificate. The CA does not allow such a request to be denied –
*Deny these requests* skips it, and its certificate must be revoked once it is retrieved or found in *In the CA
database*.

### 20.3 No answer, denial and files not written

- **No answer within 2 minutes:** the submitted request may have reached the CA, so the row says *the CA may have issued
  the certificate* and offers **Check in the CA database** – by the request ID, and without one by the requester and the
  time of the run. A request that never left the queue (chapter 15) is an ordinary failure.
- **Denial or error:** the CA's message. The code `0x80094009` on submitting a request means: *the CA's enrollment-agent
  restrictions do not let this agent issue this template for this person*. Template and DCOM access errors have their
  own descriptions (chapter 15).
- **An error on the program's side** (no agent certificate, a cancelled smart card PIN, a `LocalMachine` key without
  administrator rights): the request was not sent, and the row says why – the CA is not to blame.
- **Files not written** after the issuance: the key stays in memory, and the row offers **Save again…** (also to another
  folder) and the revocation of the new certificate.

### 20.4 Rollback

After a plan has run, *Undo* offers a rollback plan – with a preview, like every plan:

- an issued certificate → its revocation (*unspecified*); the new files stay in the folder, and the earlier ones keep
  their `.bak` names;
- a pending request → its denial, but only while it pends (the CA will not deny *issued – not retrieved* requests);
- a hold → unrevoking (taking the hold back), and unrevoking → putting the certificate on hold again;
- an approval, a denial, any other revocation and a CRL publication cannot be undone (the preview says so).

## 21. .sig files – in a later version

This version issues **`.pfx` files only**. The `.sig` file – the key container for the signing application the
organization uses – and creating one from an existing `.pfx` file follow in a later version, when the owner provides the
application that reads `.sig` files and describes how it works (the decision of 25 December 2026). Until then the
*Certificates* window has no page, command or setting for creating `.sig` files. It only reads the `.sig` files the old
scripts left (chapters 14 and 18.2) and changes nothing in them; where the signing application needs a `.sig` file for a
new `.pfx` file, build it outside the program for now, as before (the pilot confirms it).

## 22. Checks

The page combines three sources – the directory, the folder and the CA database – and shows the problems. Every row
leads to its page, many offer an action right away:

| Check | Action |
|---|---|
| certificates that expire within the threshold – in AD, in the folder, in the CA database (without the ones already renewed; in the folder from the `.sig` files, without those older than their `.pfx` file – a `.pfx` file is never opened) | go to the page |
| valid certificates of **disabled accounts** | *Revoke…* |
| valid certificates whose requester is no longer in AD | go to *In the CA database* |
| several valid signing certificates of one person (e.g. the previous one after a re-issue) | *Revoke…* |
| folders of another person, unreadable `.sig` files of the old scripts | *Open folder* |
| the people's `.bak` copies (number and age) | *Open folder* |
| a published signing template with the subject in the request (the impersonation warning) and an agent template without manager approval (ESC3) | *Open template* |
| your agent certificate close to its end | – |
| pending requests, the oldest first | go to *Pending* |
| a CRL in AD close to its next update | *Open CA* |

Errors come first, then the rows in the order of the pages, then by the days left. The requester checks work only when
the program can find the requesters in AD (the domain's NetBIOS name → the domain → the account).

## 23. Preparing the CA – for the team that runs AD CS

The organization runs its own CA, so the templates, the agent certificates, the restrictions and the roles are prepared
once by the team that administers it. The program only checks whether what it finds fits (chapter 17.2) and changes
nothing in the CA or in the templates. The steps (the names of `certtmpl.msc` and `certsrv.msc`):

1. **The signing template** – a duplicate of a user signature template (schema version 2 or later):
   - the application policies *Document Signing* and, when people are to sign mail too, *Secure Email*; no *Client
     Authentication*;
   - a signature-only key (*digitalSignature*, *nonRepudiation*; purpose *Signature*); RSA 2048 or more;
   - *Allow private key to be exported*; no key archival;
   - the subject name *Build from this Active Directory information* with the e-mail address and the UPN in the
     alternative name (recommended – *Supply in the request* raises the impersonation warning);
   - *Issuance Requirements*: **1 authorized signature** with the application policy *Certificate Request Agent*;
   - the *Enroll* right for the agents' group (whose right the CA checks – the agent's or the person's – is a lab item);
   - the template issued by the CA (*Certificate Template to Issue*).
2. **The enrollment agent template** – a duplicate of the *Enrollment Agent* template: *Enroll* only for the IT group,
   **CA certificate manager approval** (issued to a few people once in a while – it also removes the lasting *Medium*
   ESC3 finding the review reports for an agent template without approval), a short validity period.
3. **An agent certificate** for every operator – in `CurrentUser\My` or on a smart card.
4. **The enrollment-agent restrictions** on the CA (*CA properties → Enrollment Agents*): the agents' group may issue
   the signing template only for the staff groups. Restrictions name templates and groups, not organizational units; by
   default there are none (the ESC3 note of the review).
5. **The roles on the CA** (the CA's *Security* tab): *Request Certificates* for the agents' group, *Issue and Manage
   Certificates* for those who approve, deny and revoke, *Manage CA* for those who publish CRLs. On the CA server the
   operators must be in the local group *Certificate Service DCOM Access* (SID `S-1-5-32-574`), and TCP port 135 and the
   dynamic RPC ports must be open from their computers to the CA server.
6. **The root folder** – a share of the IT department that only the people who issue certificates can read and write.
   The program sets no permissions, and the `.bak` copies accumulate in the folders (*In the folder* shows them).

Then in the program: *Issue for many people…* → *CA and template* shows the template as one that can be chosen, and
*Agent* the agent certificate with its chain to AD.

## 24. The lab – a Windows test domain

Samba has no AD CS, so issuing and the CA database are checked in a separate Windows test domain. The recipe:
[WATCHDOG-LINUX.md, chapter 1](WATCHDOG-LINUX.md#1-test-domain--recipe) with the enterprise CA of [chapter
1.7](WATCHDOG-LINUX.md#17-a-certification-authority-in-the-lab-optional) (DC01 with an Enterprise Root CA), extended
with:

- the signing template and the agent template of chapter 23 and an agent certificate for a test operator;
- the CA's enrollment-agent restrictions;
- two test operators: one with the officer's role and one without;
- a Windows 10/11 workstation with the program – once with RSAT, once without;
- Windows Server 2016 to check the `.pfx` file with 3DES;
- the signing application the organization uses, once its name is known (`.sig` files – in a later version, chapter
  21).

**The lab tests** of the CA client (`tests/AdMng.CertificateAuthority.Tests`) read the variables `ADMNG_TEST_CA_CONFIG`
(`<host>\<CA name>`), `ADMNG_TEST_CA_TEMPLATE` (the signing template's name), `ADMNG_TEST_CA_AGENT_THUMBPRINT` (the
thumbprint of the agent certificate in `CurrentUser\My`) and `ADMNG_TEST_CA_STANDALONE` (`1` – a standalone CA without
templates); without them they are skipped.

**What the automated tests check:**

- on Linux (CI, the job `key-files`): the parameters of `.pfx` files in both encryptions and their compatibility with
  `openssl`, reading the `.sig` files of the old scripts, file names with Polish letters, the
  folder's owner, passwords, the request and its CMS wrapper, the CRL index, and the issuance plan and its execution on
  a fake directory and a fake CA;
- on Windows (CI, the job `windows`): all unit tests, among them the window's model, the actions on the CA in the change
  plan and the CA client against a fake, and also the window's interface, the smoke test and that reading and writing
  key files leaves nothing in the key and certificate stores of the profile;
- on Windows with a standalone CA installed on the CI machine (the job `ca-lab`): connection and roles, approval and
  denial, retrieval, a hold and taking it back, a revocation from a chosen moment (dates in UTC), CRL publication, the
  views and the requester filter, the restrictions as a result, and for chapter 25 a PKCS#10 request sent to the CA,
  approved and retrieved, and a `.pfx` with its key. Templates and on-behalf issuance cannot be checked on a standalone
  CA.

**What only the lab will confirm:**

1. which way of connecting works with the window's credentials and packet privacy, also against a CA that enforces
   encrypted requests (the flags `IF_ENFORCEENCRYPTICERTREQUEST` and `IF_ENFORCEENCRYPTICERTADMIN`); whether `certadm`
   is there without RSAT; whether DCOM works from the Microsoft Store edition;
2. that the CA accepts the program's request (compared with the one `certreq -new` makes from an INF file with
   `RequesterName`), whether the template extension alone suffices, and that `certsrv.msc` shows the person as the
   requester and the agent as the caller; the smart card PIN prompt;
3. whose *Enroll* right the CA checks on an on-behalf request – the agent's or the person's;
4. the enrollment-agent restrictions: the answer `0x80094009`, the call that reads them and the account the CA takes as
   the agent;
5. a pending request approved in the window and retrieved; what someone without the officer's role sees; revocation,
   unrevocation and CRL publication with each role, and the new CRL in `CN=CDP`;
6. the AES-256 `.pfx` file imported on Windows 10/11 and Windows Server 2019 or later and refused on Windows Server
   2016, where the 3DES one works; old Java and the macOS Keychain if they are needed;
7. nothing left behind: no key container in the profile, nothing in *Certificate Enrollment Requests* or in
   `CurrentUser\My` after a run;
8. a `.sig` file built with the current script from the program's `.pfx` file works in the organization's signing
   application;
9. Office and Acrobat accept a *Document Signing* certificate;
10. partitioned CRLs of a Windows Server 2025 CA in the revocation index; the time of the *In the directory* page on a
    large domain;
11. the repairs of templates (5.6): the domain controller accepts the write with delegated rights, the CA loads the change
    (a rolled-back minor revision too), `certtmpl.msc` opens the changed template, enrollment and autoenrollment behave as
    the warnings say, and Certipy and Locksmith no longer report the finding.

Pilot scenarios: [PILOT.md, chapter 3.5](PILOT.md#35-certificate-services-p1-p2a--p4a).

## 25. One certificate: from a request file or for a server

The first part of stage **P2b** (design: [docs/dev/p2b-certificate-issuance.md](../dev/p2b-certificate-issuance.md)): the
**Issue a certificate…** page of the *Certificates* window. It replaces `certreq -submit` and *Submit new request* in
`certsrv.msc`, and – for servers – INF files and pulling the key out of the Windows store.

### 25.1 Two kinds

| Kind | What you do | Where the key is |
|---|---|---|
| *From a request file* | open a PKCS#10 request made on any system (IIS, `certreq`, OpenSSL, a network device) | stays where it was made; the program never sees it |
| *New key for a server* (web server or computer) | type the names and the subject | made in memory, written only to the `.pfx` file you choose, then wiped |

The page opens from the window's page list, the command palette (`pki.request`, *Issue a certificate from a request or
for a server…*) and a button with the same name on *Start*. There is no new tree or menu item. Sending a request is a
change plan step: preview, checks before the first call to the CA, the session log and a way back (revocation or denial).
It needs a window connected with the Windows account (chapter 15) and the *Request Certificates* role on the CA.

### 25.2 The request file

Type the path or choose it with *Browse…*; *Read* (or Enter) reads the file. The program takes PEM
(`CERTIFICATE REQUEST` and `NEW CERTIFICATE REQUEST`), bare base64 and DER, with or without a byte order mark, up to
64 KiB. It shows the subject, the alternative names, the key, whether the request's signature verifies, the template
named inside, the purposes the request asks for and the identifiers of other extensions. A challenge password
(`challengePassword`) is only reported as present – never read or shown; the values of other attributes are not shown
either. The CA gets the same request, unchanged.

No template takes a request that (the reasons appear under the file):

- is not a readable PKCS#10 or is larger than 64 KiB;
- has a signature that does not verify, a key that is neither RSA nor ECDSA, or an RSA key shorter than 2048 bits;
- claims to be a user: a UPN or another *other name* (`otherName`), a SID URL or the SID extension
  (`1.3.6.1.4.1.311.25.2`) – such a certificate could sign in as somebody else;
- carries `SAN` or `CertificateUsage` pairs in its attributes, which a CA can apply without any extension and which the
  page would not show;
- asks for a CA certificate;
- has no name at all (no CN and no alternative name);
- names a domain controller or the domain itself (domain controller certificates are a later stage).

### 25.3 CA and template

The CA list holds the enterprise CAs of the forest. For the chosen CA the page shows **every template it publishes**: the
ones that take the request first, the others disabled, with every reason:

| Reason | Why |
|---|---|
| the names come from Active Directory | the CA would name your account, and whoever made the request would hold a key for it |
| it allows signing in (or has no purpose limit) | *Client Authentication*, smart card logon, KDC, *Certificate Request Agent*, any purpose or none: a typed or foreign name could sign in |
| it is a certification authority template | |
| it needs authorized signatures | this stage signs nothing |
| another key algorithm, or a key shorter than required | the request's key (or the program's RSA key) is not what the template asks for |
| the request names another template | the CA could follow the request instead of the choice |
| a version 1 template and a request with application policies | ESC15 |
| for a server: no server authentication, it needs a certificate manager's approval, or the key cannot be exported | the key would go into a file, or would have to wait for a manager |

Under the list the page says in sentences what the chosen template asks for (where the names come from, purposes, key,
export, approval, signatures, validity) and warns: the request will wait for a certificate manager (file kind), a name
with an asterisk, no alternative name, e-mail or URI names, security findings of the template (chapter 5). Whether you
have the *Enroll* right on the template is checked by the CA when the request is sent – the page neither assumes it nor
hides templates.

### 25.4 A new key for a server

- **DNS names and IP addresses** – at least one, at most 100. You can paste several at once (separated by spaces, commas,
  semicolons or new lines). The labels of a DNS name hold letters, digits and hyphens (not at their ends, up to 63
  characters, 253 in all); an asterisk only as the whole first label, before at least two more labels. A name with other
  letters (for example Polish ones) is sent in punycode – the page shows how. An IP address must be written in full;
  unspecified, multicast and broadcast addresses are not accepted.
- **Subject:** CN (the first DNS name by default, else the first address; when it is longer than 64 characters you type a
  shorter one), O, OU, L, S and C (two letters). The name of a domain controller (full, short and object name) or of the
  domain is refused.
- **Key:** RSA of the template's size (at least 2048 bits), made only when the plan runs.
- **Password:** typed twice (at least 12 printable ASCII characters without spaces, as in chapter 19). The program never
  shows it, stores it or puts it in the preview, the script or the log.
- **`.pfx` file:** you choose it. It holds the key, the certificate and the CA chain from AD; the friendly name is the CN;
  the encryption is AES-256, 3DES only for old software (with a warning). An existing file of that name gets the
  `.bak_<time>` suffix (section 18.3). Before anything goes to the CA the program checks the path and that the folder
  takes a file.

### 25.5 Preview, sending and results

*Preview and send…* shows the CA, template, names, key and file; *Execute* is not the default button, so Enter does not
send, and a wildcard name must be typed. Before anything is sent the program checks that the CA can be reached, the
*Request Certificates* role, the request or the names, the template fit, the password and the path. The PowerShell
equivalent is `certreq -submit -config … -attrib "CertificateTemplate:<name>"` (for a server also the INF file of
`certreq -new`; `certreq` leaves the key in the Windows store and makes no `.pfx`).

| The CA's answer | From a request file | For a server |
|---|---|---|
| certificate issued | success; *Save certificate…* (when the answer carries no certificate, the program retrieves it once by its ID) | the certificate must match the new key; the `.pfx` is written; the key is wiped. When the certificate does not come back or does not match, there is no file: revoke it |
| the request waits for approval | success; *Open in the CA database* | failure: the key is dropped; deny the request in the CA database (approval templates are refused, so only a CA policy does this) |
| denied or error | the CA's message | the same; the key is wiped |
| no answer | the CA may have issued the certificate – check in the CA database | the same; if it did, revoke the certificate |
| file not written | – | the encrypted bytes of the file stay in memory: *Save .pfx again…* |

The result stands above the form, with the buttons *Save certificate…*, *Save .pfx again…*, *Open in the CA database*,
*Open folder* and *New request*.

**An unwritten `.pfx`** is the only copy of the key. The *Certificates* window asks before it closes whether to give it
up; a disconnect, a change of domain controller and a reconnect keep it while the window stays open. Closing the
connection window, or *Exit all*, asks the same. Once it is given up, the bytes are lost and the certificate has to be
revoked and issued again.

**The session log** holds the CA, the enrollment service object, the action, the template, the request ID, the state and
the serial number – no names from the request and no paths. **Undo:** certificate issued → revocation (*unspecified*),
request pending → denial.

### 25.6 Save certificate

*Save certificate…* is in the page's result and on *In the CA database* for an issued certificate. It writes to the file
you choose: `.pem` (certificate and chain), `.p7b` (certificate and chain) or `.cer` (the certificate alone). The chain
comes from the CA certificates in AD – nothing is downloaded from the network; the page says so when AD does not hold the
whole chain. It is your export, not a change plan action: it writes only the chosen file and never a key.

### 25.7 Preparing the templates

For the team that administers AD CS (the program changes nothing in templates):

- a template with the subject name *Supply in the request* and only a purpose that does not sign in – *Server
  Authentication* for a server; no *Client Authentication*, no authorized signatures;
- for the server kind: *Allow private key to be exported* (the built-in *Web Server* template does not allow it – make a
  copy of it) and no certificate manager approval; requests from a file may wait for approval;
- the *Enroll* right on the template for the people who issue, and the *Request Certificates* role on the CA (chapter 23,
  item 5);
- the template issued by the CA (*Certificate Template to Issue*).

### 25.8 What is not here and what a Windows domain will confirm

Later parts of P2b: a key in the Windows store (for oneself or for this computer), renewal, self-signed certificates,
certificates of domain controllers (LDAPS, KDC) and templates that allow signing in, enrollment on behalf of others for
smart cards, PKCS#7 and CMC request files, CEP/CES, handing the HTTPS certificate to the Sternik Watchdog service, entry
points from the CA node, a template and an account, ECDSA keys made by the program, a generated `.pfx` password and
pending server requests.

To be confirmed in a domain with an enterprise CA (chapter 24):

- the CA takes the subject and the alternative names from a PKCS#10 sent with `CertificateTemplate` (version 1 and newer
  templates);
- what it does with purposes and other extensions inside a request, and which codes it returns for a refusal;
- approval of a waiting request and then *Save certificate…*;
- request files of IIS, `certreq`, OpenSSL and network devices;
- the `.pfx` imported into IIS, and the `.pem` and `.p7b` on the servers that use them;
- that the chain from AD is complete and that DCOM works under the Windows account.
