**English** · [Polski](../../adr/0012-okno-certyfikaty-klucze-i-urzad.md)

# ADR-0012: Certificates on behalf of other people – keys in memory, key files and the CA connection

- Status: **Accepted** (2026-12-15). Decisions of the project owner of 14 and 15 December 2026 (section 3.1 of the
  implementation note); they concern stage P2a + P4a. **Amended 2026-12-25:** the `.sig` files come later (below)
- Date: 2026-12-15
- Amends: [ADR-0003](0003-no-local-data.md) (the key files of certificates issued on behalf of other people as the
  operator's export; their passwords and keys in memory only) and [ADR-0005](0005-session-pinned-to-dc.md) (a second
  network direction beside the domain controller: the certification authority the operator chooses); applies
  [ADR-0004](0004-one-change-pipeline.md) to the actions on the CA without changing it
- Applies to: the *Certificates* window, issuing for many people and the work with the CA
  ([CERTIFICATES.md](../CERTIFICATES.md)); rules 1, 2, 4 and 5 of `CLAUDE.md` are amended together with this decision
- Implementation note: [`docs/dev/p-certificate-services.md`](../../dev/p-certificate-services.md), section 3 (binding
  for stage P2a + P4a; subsection 3.14 records what was actually built)

## Context

The owner's IT team issues document-signing certificates with scripts: a PowerShell engine enrolls a certificate on
behalf of one person (an enrollment agent, CertEnroll), a WPF window starts it, and a bash script with OpenSSL in Cygwin
builds the `.sig` file – a key container for the signing application the organization uses. The scripts leave every
person's key in the operator's `CurrentUser\My` store, pass passwords through temporary files, write a journal and an
inventory with given names, surnames and e-mail addresses into the folder, build some LDAP filters without escaping
the values and read the CertEnroll enrollment policy from any domain controller.

The owner decided that Sternik AD replaces these scripts: certificates for many people at once, `.pfx` and `.sig` files
in a folder the operator chooses, a password for each person, a QR code with a ready text message, the history from the
CA database and full work with the CA already in the first version (stage P4 pulled forward as P4a). That does not fit
the rules so far:

- [ADR-0003](0003-no-local-data.md) – nothing from the directory on disk; only settings on disk, export at the explicit
  command; passwords are never stored or logged;
- [ADR-0005](0005-session-pinned-to-dc.md) and rule 4 – every read and write of a session goes to one domain controller,
  and the connections outside the session are named one by one;
- rule 5 – every change goes through the change plan, and a request to the CA is no LDAP write.

## Decision

1. **Keys for other people exist only in memory.** The program creates a person's RSA key in memory (the size from the
   template, at least 2048 bits), exports it once into a PKCS #8 buffer, seals it into the person's files and zeroes the
   buffer. The key never reaches a Windows key or certificate store: the program reads PKCS #12 files through
   `Pkcs12Info` or with `EphemeralKeySet` (a source test pins it). The key of a request that awaits approval and the key
   of a certificate whose files were not written live only in the memory of the connection window's scope and go with
   it, on disconnecting and on connecting as another account.
2. **Key files are the operator's export** (amends ADR-0003, points 2 and 3). In the root folder the operator chose for
   the run the program writes a sub-folder for every person with the `.pfx` and `.sig` files; the names of the
   sub-folder and the files come from the account (`sAMAccountName`, the first letter of the given name and the
   surname), and renaming the earlier files to `*.bak_<time>.*` is part of that export. Nothing else: no folder
   ownership marker (the program only reads the scripts' old `_owner.txt`), no issuance journal, inventory or cache, no
   QR picture, no file with passwords or results. The program reads the history live from the CA database and scans the
   folder anew every time. The report of a run (CSV or HTML, never with a password) exists only when the operator saves
   it. The settings may hold the root folder, the name of the last template, the thumbprint of the operator's agent
   certificate, the password length and the default flag of the `.sig` file.
3. **Key file passwords live only in memory and on screen** (amends ADR-0003, point 5). A random password (an alphabet
   of 59 characters without easily confused ones, a cryptographic generator, at least 12 characters) is held in a
   `KeyFilePassword`, a `char[]` zeroed when cleared. A password the operator types (one person only, at least 12
   printable ASCII characters) stays in the change plan (`PlannedChange.Password`), masked in the preview like a reset
   password: it is a `string`, which cannot be zeroed, and lives as long as the plan and its results. For the call to
   the issuer it is copied into a `KeyFilePassword` that is zeroed after it; for a pending request and for files not yet
   written a second such copy is kept, to write the files with. The `ToString()` of every type that can carry a
   password prints kinds and counts only. A random password is shown masked, with *Show* and *Copy* (the clipboard kept
   out of the history and the cloud, cleared after 60 s), and as a QR code drawn in memory; a typed one is never shown
   again, copied or put into a QR code. No password reaches a file except the encrypted key files, a child process, the
   audit, the PowerShell equivalent of a plan, an exception, a log, an e-mail or a report.
4. **A second network direction: the certification authority** (amends ADR-0005). The LDAP reads stay with the window's
   one domain controller (the forest-wide search for people by address goes to the global catalog of the same
   controller, read only). New is a DCOM/RPC connection with packet privacy to the server of the enterprise CA the
   operator chooses from the PKI read: MS-WCCE (submitting and retrieving a request) and MS-CSRA (database views, roles,
   enrollment-agent restrictions, approval, denial, revocation, unrevocation, CRL publication). Never the CertEnroll
   enrollment policy, the `/certsrv` pages or downloads from AIA, CDP and OCSP URLs – the chains and CRLs come from AD.
   The first version calls the CA through `certcli` and `certadm` with the operator's Windows account, and only when the
   window is connected with that account; the connection with the window's credentials comes once the lab confirms it. A
   root folder on a network share is the operator's path, not an address taken from AD. Rule 4 of `CLAUDE.md` becomes a
   list of the connections outside the session.
5. **The actions on the CA are change plan actions** (in line with [ADR-0004](0004-one-change-pipeline.md)). Issuance,
   approval, denial, revocation, unrevocation and CRL publication have a preview, validation before the first call to
   the CA, an audit without secret values, a PowerShell equivalent (`certreq`, `certutil`) and – where possible – a
   rollback plan. An issuance cannot be undone (its undo is a revocation); only a hold is reversible. An issuance plan
   runs one person at a time; a person's files are written in their issuance step, and *Stop* takes effect between
   people, never during a call to the CA. *Create .sig from a .pfx file…* and the folder scan are not plan actions: they
   write nothing to the directory or the CA.

## Consequences

- Two new projects, used by the application only and never shipped in the Sternik Watchdog package: `AdMng.Pki` (the
  package `System.Security.Cryptography.Pkcs`, MIT; a project of its own because `AdMng.Watchdog.Core` uses
  `AdMng.Core`) and `AdMng.CertificateAuthority` (the CA client, Windows only at run time). QRCoder (MIT) draws the QR
  code. No external tool (`certreq`, OpenSSL, Cygwin) gets a key or a password; neither Cygwin nor OpenSSL is needed.
- The `.sig` format is the owner's and protects its key weakly (one SHA-256 hash per password guess); it will not change
  without the signing application. The password length (at least 12 characters; the setting cannot go lower) and the
  permissions of the root folder, which the organization sets – the program sets none –, protect it.
- The keys of pending requests are lost on disconnecting; the program asks first and offers to deny those requests.
- Tests: the compatibility of the `.sig` and `.pfx` files with `openssl` in the Linux CI (the job `key-files`), the CA
  client against a standalone CA in the Windows CI (the job `ca-lab`), a test that work with key files leaves nothing in
  the profile's stores; the rest are lab items (section 3.9 of the note, [CERTIFICATES.md, chapter
  24](../CERTIFICATES.md#24-the-lab--a-windows-test-domain)).
- The privacy policy gets no new connection to the internet: the certification authority is a server of the organization
  that the operator chooses.
- The diagnostic log still holds no values: counts and durations, never a person's name, serial number, thumbprint,
  path, template, password or key.
- Stage P2b (first part, [`p2b-certificate-issuance.md`](../../dev/p2b-certificate-issuance.md)) applies the same rules
  to the server certificates of *Issue a certificate…*: the key is made in memory, the typed password is never stored,
  and the `.pfx` (with its `.bak` copy) in the file the operator chose is the operator's export.

## Alternatives considered

- **Running the owner's scripts** (PowerShell, Cygwin and OpenSSL) as child processes – the password would have to reach
  another process (a command line, a file), and every operator's computer would need Cygwin. Rejected.
- **CertEnroll in the operator's context**, as the scripts do – the key stays in the operator's store, and the
  enrollment policy is read over LDAP outside the window's session. Rejected.
- **Writing `_owner.txt`** as a folder ownership marker – directory values stored for the program's own use. Rejected:
  the certificate in the folder's `.sig` file identifies the folder (SID, UPN, e-mail address).
- **An issuance journal of its own** (like the Correspondence journal, with hashes) – the owner chose the CA database as
  the history; a journal would be another exception to ADR-0003.
- **Enrollment through the `/certsrv` pages** – it needs the Web Enrollment role on the server (and with it the ESC8
  risk) and gives no database views or officer actions. Rejected.

## Amendment of ADR-0003 and ADR-0005

- **ADR-0003**, point 2: the key files of certificates issued on behalf of other people may be on disk too – in the
  folder the operator chose, with names from the account and the `.bak` copies (point 2 of this decision). Point 3:
  writing them and the report of a run are an export at the operator's explicit command. Point 5: the passwords of key
  files are never stored or logged, and the keys the program generates reach the disk only encrypted, in the key files
  (points 1 and 3).
- **ADR-0005:** the session still works with one domain controller. The calls to the certification authority are not
  part of the LDAP session and go to the one CA server the operator chose (point 4).

## Update of 2026-12-25 – `.sig` files later

The owner decided to leave adding the `.sig` out for now: it is added later, when the owner sends the application that
reads `.sig` files and describes how it works (decision 22 of the implementation note). The release of stage P2a + P4a
therefore issues `.pfx` files only. One switch that the code sets, never a user setting (`CertificateFeatures.SigFiles`,
off), hides writing `.sig` files, *Create .sig from a .pfx file…*, the forced-password-change setting and every `.sig`
wording; the code and its tests stay. The program still reads the `.sig` files that exist, to check whose folder it is
and to list the folder, and changes nothing in them. Until then points 2 and 5 concern `.pfx` files only, and a re-issue
revokes no previous certificate: a `.sig` file that stays in use holds it, and a `.pfx` cannot be read without its
password.
