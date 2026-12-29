# Sternik AD – developer notes

Modern, fast replacement for ADUC (dsa.msc). WPF on .NET 10 with the Fluent theme, live LDAP via
System.DirectoryServices.Protocols. The main page `README.md` is in English and `README.pl.md` is its Polish version –
keep both in sync (same sections and order; Polish docs link to `README.pl.md`). The product docs are in Polish in
`docs/` and in English in `docs/en/` (same headings, numbering and order – update both; English file names:
`COMPUTERS.md` = `KOMPUTERY.md`, `EVENT-LOGS.md` = `DZIENNIKI-ZDARZEN.md`, `GROUP-POLICY.md` = `ZASADY-GRUPY.md`,
`CORRESPONDENCE.md` = `KORESPONDENCJA.md`, `PILOT.md` = `PILOTAZ.md`, `CERTIFICATES.md` = `CERTYFIKATY.md`,
`CREATING-ACCOUNTS.md` = `ZAKLADANIE-KONT.md`, `GOALS.md` = `CELE.md`, `CARDS.md` = `KARTY.md`,
`SETTINGS.md` = `USTAWIENIA.md`, `ADUC-TABS.md`, `COMPARE.md`, `DELEGATION.md`, `DHCP.md`, `DNS.md`, `E-MAIL.md`, `EXTRACT-VALUES.md`, `GROUP-SYNC.md`, `HELPDESK.md`, `PASTE-LIST.md`, `POWERSHELL.md`, `REPORTS.md`,
`SAVED-QUERIES.md`, `SHEET.md`
and `WIZARDS.md` (the same name in both folders, no entry in `check_docs.py`), ADRs under `docs/en/adr/`); the test lab READMEs are `README.md` (English) and `README.pl.md`.
`tools/docs/check_docs.py` (CI job `checks`) verifies the pairs and every relative link. The English UI points to
`docs/en/` (`Readiness.Doc.*` and `Settings.Doc.*` in `Strings.resx`).
Code, comments, commit messages and these notes are in English.

## Non-negotiable rules

1. **No local directory data in the app.** Sternik AD (App, Presentation, Core, Directory) never writes directory
   content (objects, attribute values, search results, schema dumps, snapshots) to disk, registry, temp files or logs.
   Everything is read live from the DC and kept in memory only while displayed. Allowed on disk: settings (UI layout,
   language, connection profiles without passwords, saved views = names + DNs + LDAP filters, the Watchdog service URL),
   diagnostic logs WITHOUT directory values, files the operator explicitly exports, and the Korespondencja journal (U5,
   `<settings>/correspondence/`: keyed hashes of recipient addresses (for mailbox owner queries: of the address together
   with the mailbox's address or DN) – HMAC-SHA-256 with a per-user key protected by DPAPI – send times and the subjects
   as typed, its key, lock file and `journal-<date>.old` backups; no address, name or other directory value). The certificate files of P2b (the `.pfx` of a new server key, the issued `.pem` / `.p7b` / `.cer`) are written only where the
   operator chose, as an export. The key
   files of certificates issued on behalf of others are such an operator export (P2a, ADR-0012: one `.pfx` and one
   `.sig` per person in the folder the operator chose, folder and file names derived from the account; renaming an
   earlier file to `*.bak_<time>.*` is part of that export) – nothing else about them: no ownership marker (an old
   `_owner.txt` is read, never written), issuance journal or inventory (the history is read live from the CA database,
   the folder is scanned live); the run report only when the operator saves it, never with a password. Settings may
   hold the default key-file folder, the last template's name and the thumbprint of the operator's enrollment-agent
   certificate. Outlook gets images and attachments as temp files that are deleted once the item is saved (operator
   content, never directory values). The Microsoft Store edition (MSIX) writes the same files; where Windows puts them
   was measured in M3 (`docs/dev/microsoft-store.md` F1, F2): into the real `%APPDATA%\AdMng` when that folder exists
   (the zip edition ran first; it stays after uninstall), else into the package's private
   `%LOCALAPPDATA%\Packages\<family>\LocalCache\Roaming\AdMng`, which the program sees under the real path and the
   uninstall removes; its `%TEMP%` is the real one. Whether the Store edition gets a settings folder of its own is the
   owner's Q8.
   **Only exception:** the Sternik Watchdog service host (`src/AdMng.Watchdog.Service` and the store implementations it
   hosts) stores snapshots of watched attributes, GPO settings snapshots (never `cpassword` or other secrets), events,
   normalized DC log records (logon records 48 h), its outbox (alerts and, when switched on, Sternik AD's user messages
   – content deleted once sent) and the user-message audit (who, when, recipient count, address hash – no content) in
   its own data folder, under the conditions of ADR-0008 as amended by ADR-0009 (never secrets, retention, enforced
   permissions, encrypted channel secrets, diagnostic logs still value-free). On Linux (the only shipped platform from
   0.3.0) that folder is `/var/lib/admng-watchdog` (owner `admng-watchdog`, 0700, checked at every start). Second,
   short-lived place: the OpenWEC output files `/var/lib/openwec/out` (raw DC Security events, rotated hourly, deleted
   once the service has consumed them, unconsumed ones after 7 days / 8 GB); RAM only: `/run/admng-watchdog` (Samba
   cache, WEC progress). `AdMng.Watchdog.Keytab` writes only the keytab (rule 2) and
   `/var/lib/admng-watchdog-keytab/status.json` (own principal, kvno, times – no other directory data).
   `AdMng.Watchdog.Client`, `.Contracts`, `.Core` (outside the service host), Presentation and App stay under the strict
   rule – the WPF process never persists watchdog data.
2. **Never persist or log passwords.** `PlannedChange.Password`, `ResetPasswordOperation.FixedPassword` and credentials
   stay in memory; override `ToString()` on anything that carries them. The generated or typed passwords of `.pfx` /
   `.sig` files and the private keys the program generates for certificates it issues on behalf of others (P2a,
   ADR-0012) and for web servers and computers (P2b) stay in memory too: a key only until it is sealed into its files (buffers zeroed, never imported into a
   Windows key store – PKCS#12 is read through `Pkcs12Info` or with `EphemeralKeySet`); a generated password is shown
   masked with Show and Copy (`SetSecret`) and as an on-screen QR code rendered in memory, a typed one is never shown
   back (it stays in `PlannedChange.Password`, like a reset password), and neither ever reaches a file, a child process,
   the audit, the plan's PowerShell equivalent or a log. **Only exceptions:** (a) Sternik Watchdog channel credentials
   (SMTP password, OAuth client secrets, Teams/webhook URLs, webhook signing keys) are persisted solely through
   `ISecretStore` (ASP.NET Core Data Protection; on Linux the key ring is encrypted with the 32-byte key
   of the systemd encrypted credential `/etc/admng-watchdog/credentials/dp-key.cred` – TPM2 + host key or host key – the
   0.2.0 Windows service used DPAPI-NG to the gMSA), bound to their destination host; they are write-only through the
   API and never appear in the config JSON, logs, exceptions or `ToString()`; (b) the Kerberos keys (never the password)
   of the service account `ADMNG-WD$` in the keytab `/etc/admng-watchdog/admng-wd.keytab` (root:admng-keytab 0640),
   written only by `admng-watchdog-keytab` (ADR-0009); the random account password exists only in a zeroed in-memory
   buffer of that tool, and the TGT cache of the service is the tmpfs `/run/admng-watchdog`.
3. **Escape everything.** Build filters with `AdMng.Core.Ldap.LdapFilter`, DNs with `DistinguishedName`
   (`EscapeValue`, `Child`, `WithParent`). Never concatenate user input into filters/DNs.
4. **One DC per session.** All reads and writes of an `IDirectorySession` go to the same DC (a forest-wide lookup goes
   to the global catalog port of that DC). The only network paths outside the session are these:
   - the two of P1 (`docs/dev/p-certificate-services.md`, decision 1): the TLS handshake probe of the window's domain
     controllers (handshake only – no bind, no data, no downloads) and the HTTP check of AIA/CDP addresses, which runs
     only when the operator presses its button and sends no credentials to the target;
   - K1 CIM/WinRM and ping and the read-only DHCP calls of N4 over CIM/WinRM to the server the operator opens or checks
     (`AdMng.Remote`), E MS-EVEN6 (`AdMng.EventLogs`), U1 SMTP (`AdMng.Mail`), U5 Outlook COM
     (`AdMng.Outlook`), the ADMX downloads the operator asks for (K3) and the Watchdog API (`AdMng.Watchdog.Client`);
   - DCOM/RPC to the host of the CA the operator chose (P2a + P4a, ADR-0012, `AdMng.CertificateAuthority`): MS-WCCE
     (submit, retrieve) and MS-CSRA (views, roles, enrollment-agent restrictions, approve, deny, revoke, unrevoke, CRL
     publication) with packet privacy – never the CertEnroll enrollment policy and never AIA/CDP/OCSP downloads (chains
     and CRLs come from AD).
5. **Every write goes through the change-plan pipeline** (`IChangePlanner`/`ChangePlan` → `IBatchExecutor`),
   also single-object edits from property pages, so preview, validation, audit and rollback work everywhere.
   Certification-authority operations are plan actions too (`IssueCertificate`, approve, deny, revoke, unrevoke, CRL
   publication); file operations on key files without a directory or CA write are not.
6. **UI never blocks.** All directory calls are async with `CancellationToken`; long lists stream/virtualize.

## Layout

| Project | Target | Purpose |
|---|---|---|
| `src/AdMng.Core` | net10.0 | DN/filter primitives, AD flags & converters, object/schema model, contracts (`Directory/`, `Batch/`, `Templates/`, `Csv/`, `Formatting/`, `Audit/`) and their pure implementations; `Pki/` – the read-only AD CS model of P1 (`docs/dev/p-certificate-services.md`): PKI snapshot reader, certificate/CRL parsers, template flags and periods, enrollment rights evaluator, health rules, ESC analyzer, mapping and key credential parsers, the DC TLS probe contract (`Pki/Tls/`); the P2a + P4a parts of `Pki/` (`docs/dev/p-certificate-services.md` 3): `Pki/KeyFiles/` (the `.sig` container and its OpenSSL `enc` encryption, key file names, folder ownership, key-file passwords, the EOBO PKCS#10 builder, the SMS QR payload, the file store and writer contracts), `Pki/Ca/` (the CA client contracts – `ICertificateAuthorityClient`, sessions, dispositions, roles, views, errors –, the CA action planner, the requester resolver), `Pki/Issuance/` (the issuer contract, enrollment agents and their choice, the issuance planner, the people reader) and `Pki/Inventory/` (the rows, readers and rules of *W katalogu*, *W folderze* and *Kontrole*), `Pki/Requests/` (certificates from a PKCS#10 request file and for web servers and computers: the request reader, template fit, planner, chain and file encoder, the server issuer contract, `docs/dev/p2b-certificate-issuance.md`), plus `SigningTemplateFit`, `EnrollmentAgentRestrictionCheck` and `CrlRevocationIndex`; `Pki/Repair/` – the repairs of AD CS security findings on certificate templates, through the change plan (`docs/dev/p3-pki-remediation.md`); `PowerShell/` – the contracts between the PowerShell window's view model and its engine (`IPowerShellSession`, `IPowerShellPlanHost`, output items, completion, syntax spans, language mode; no PowerShell types); `Batch/Quarantine/` – the inactive accounts and computers wizard: criteria, reader, rules, the note and the planner of disable, note and move (`docs/dev/p3-inactive-wizard.md`), and the delete after quarantine (its reads, rules and planner, `docs/dev/p3-inactive-delete.md`); `Batch/Pending/` – the pending change plan of the PowerShell window (set, merge rules, conflicts, composer; new objects and password resets of R2b; `docs/dev/r2-powershell-writes.md`, `docs/dev/r2b-powershell-create.md`); `DnsZones/` – the DNS model of track N (`docs/dev/n-dns-dhcp.md`): `dnsRecord` and `dNSProperty` parsers, partition, zone and node readers, search; `DnsZones/Changes/` – record changes of stage N2 (the encoder, rules and planner; `docs/dev/n2-dns-writes.md`); `DnsZones/Review/` – the read-only DNS security review (`docs/dev/n1b-dns-security.md`); `Dhcp/` – the read-only DHCP model of N4: authorised servers from LDAP, scopes, options, leases and findings (`docs/dev/n4-dhcp-read.md`); `Extraction/` – values of many objects (`docs/dev/p4-extract-values.md`); `MailAddresses/` – `proxyAddresses`, `mailNickname` and `targetAddress` rules, the recipient reader and the address check codes of the mail work (`docs/dev/p3-mail-addresses.md`, `docs/dev/p3-exchange-attributes.md`); `Comparison/` – comparing two objects (also of two connections) and two organizational units (`docs/dev/p4-compare.md`); `Delegation/` – the delegation review and the *Delegate Control* wizard over `Security/` (`docs/dev/p6-delegation.md`); `SecurityView/` – the read-only security view of one object (`docs/dev/p5-security-view.md`); `Reports/` – large groups, object counts per container and the membership of several users (`docs/dev/p4-reports.md`); `RareTabs/` – the rarer ADUC property tabs *Dial-in*, *UNIX Attributes* and *Password Replication Policy* (`docs/dev/p6-aduc-tabs.md`); `SavedQueries/` – folders of saved queries and the ADUC saved query XML reader and writer (`docs/dev/p4-saved-queries.md`); `Sheets/` – the rows, reader and document of the spreadsheet editor, planned by `Batch/SheetPlanner.cs` (`docs/dev/p3-sheet-editor.md`); `PasteList/` – reading a pasted or loaded list, its lookup and the basket of objects (`docs/dev/p3-paste-list.md`); `Batch/Renaming/`, `Batch/UpnSuffixes/` and the membership copy in `Batch/Copying/` – the guided operations of phase 3 (surname change, UPN suffix change, copying memberships; `docs/dev/p3-wizards.md`); `GroupSync/` – synchronising a group's direct members with a list or a query: the reads, the comparison with its removal rules and the plan of add and remove member steps (`docs/dev/p3-group-sync.md`); `Helpdesk/` – replication history, LAPS, BitLocker recovery keys and password policy readers (`docs/dev/p5-helpdesk.md`) |
| `src/AdMng.Directory` | net10.0 | S.DS.P implementation of `IDirectoryConnector`/`IDirectorySession`; the DC LDAPS handshake probe (`Pki/SslStreamTlsProbe.cs`: TLS handshake only on 636/3269 – no LDAP bind, no client certificate, no application data, no chain downloads) |
| `src/AdMng.Presentation` | net10.0 | View models (CommunityToolkit.Mvvm), UI service interfaces, localization (resx en + pl), settings. **No WPF types.** |
| `src/AdMng.App` | net10.0-windows | WPF views (XAML), Generic Host/DI, Windows-only services |
| `src/AdMng.Remote` | net10.0 | Remote actions on computers (K1): CIM over WinRM (`Microsoft.Management.Infrastructure`, Kerberos with the window's credentials, never stored), ping, local tools (mstsc, Computer Management, Event Viewer); the read-only DHCP client of N4 (`CimDhcpClient`, `Get…` methods only); used by the App only, never shipped in the Watchdog package |
| `tests/AdMng.Remote.Tests` | net10.0 | Remote action tests (CIM mapping, error classification, host name checks, command lines) |
| `src/AdMng.Pki` | net10.0 | Key files and issuance of P2a (`docs/dev/p-certificate-services.md` 3, ADR-0012): the EOBO CMS (`SignedCms`), the PKCS#12 of the key files (`Pkcs12Builder` / `Pkcs12Info`, never loaded into a key store), the issuer (key → request → CMS → submit → seal → files), the server certificate issuer of P2b (key in memory → PKCS#10 → submit → `.pfx`), the root folder's file store and writer, the reader of the operator's enrollment-agent certificates; managed .NET, builds and tests on Linux, only the reader's hardware-key check is Windows-only (`CertGetCertificateContextProperty`, P/Invoke); a project of its own so that the Watchdog (which references `AdMng.Core`) never gets `System.Security.Cryptography.Pkcs`; used by the App only |
| `tests/AdMng.Pki.Tests` | net10.0 | Key file and issuance tests: CMS and PKCS#12 read back, the issuer and the executor against the fake CA and file store, the `openssl` interop of the `.sig` format (`Interop/make-sig.sh`, skipped without `openssl`; CI job `key-files`), a source test that no PKCS#12 reaches a key store, `KeyStoreFootprintTests` (Windows) |
| `src/AdMng.CertificateAuthority` | net10.0 | The CA client of P4a (ADR-0012): MS-WCCE and MS-CSRA over DCOM/RPC with packet privacy – `certcli` / `certadm` by late binding (no `COMReference`) on an STA worker with a COM message filter, under the Windows account until the lab picks the credential transport; fixed call time-out 2 min, dispose bound 5 s; HRESULT → `CaErrorKind`; Windows only at run time, used by the App only, never shipped in the Watchdog package |
| `tests/AdMng.CertificateAuthority.Tests` | net10.0 | CA client tests against a CLR fake of the COM objects (classification, column and disposition mapping, worker, queue rules, restrictions parser); `Lab/` – against a real CA (`ADMNG_TEST_CA_*`, skipped without them; CI job `ca-lab`: a throwaway standalone root CA on the Windows runner) |
| `src/AdMng.PowerShell` | net10.0 | The PowerShell window's engine (track R, `docs/dev/r1-powershell-window.md`, ADR-0010): the embedded PowerShell 7 (`Microsoft.PowerShell.SDK`), one runspace per window with a custom host, ConstrainedLanguage by default, the program's `…-Adm…` commands (the read commands; only with `PowerShellSessionOptions.PlanHost`, which `src/AdMng.App` sets from each window's pending plan (preview through `IPendingPlanDialogs`), also the R2a and R2b commands, which never write: they fill the window's pending change plan, `docs/dev/r2-powershell-writes.md`, `docs/dev/r2b-powershell-create.md`), command guards, completion, syntax and the history policy; sets the engine's environment before its first use so that it writes no file of its own (observed on Linux; on Windows the engine's AppLocker check writes the two `__PSScriptPolicyTest_*` files to `%TEMP%` and deletes them at once, once per process – no directory data); used by the App only (every consumer imports `PowerShellEngineConsumer.props`), never shipped in the Watchdog package; view models reach it through `AdMng.Core/PowerShell` |
| `tests/AdMng.PowerShell.Tests` | net10.0 | Engine tests against the real PowerShell engine, on Linux and Windows: session and streaming, host routing, language mode, guards, environment, the "no files" test (a child process: `tests/AdMng.PowerShell.Probe`, which names the folders of its engine; the test asserts it watches each: on Linux all lie in the child's redirected folders, on Windows it also compares the PowerShell folders of the user's profile before and after – that part passes in the Windows CI), the command list, completion, history policy; `Lab/` – the read commands against the lab DC over the real session of `AdMng.Directory` (skipped without `ADMNG_TEST_LDAP_*`) |
| `src/AdMng.EventLogs` | net10.0 | Event log reader (track E, `docs/dev/e-event-logs.md`): computers over MS-EVEN6 (`EventLogSession`, Kerberos with the window's credentials, never stored; FQDN only), `.evtx` files the operator chose; structured query, streamed batches, coverage, messages on demand, error classification; Windows only at run time, used by the App only |
| `tests/AdMng.EventLogs.Tests` | net10.0 | Event log reader tests (error classification, host checks, file queries, merge order, streaming pipeline, platform guards) |
| `src/AdMng.Outlook` | net10.0 | Classic Outlook through COM late binding (U5, `docs/dev/u5-outlook-correspondence.md`): one STA thread per session with a COM message filter, send / save as draft with inline images, attachments, send-as, on behalf, deferred delivery, voting, the preview Outlook builds, diagnostics, campaigns and votes from Sent Items, signature files, the U1 Outlook transport; Windows only at run time, used by the App only |
| `tests/AdMng.Outlook.Tests` | net10.0 | Outlook engine tests against a CLR fake of the object model (the code uses `dynamic`), error classification, STA worker, temp files, signatures |
| `src/AdMng.Mail` | net10.0 | Direct SMTP transport of user messages (U1, MailKit): TLS modes, certificate policy, authentication, failure classification; the SMTP password lives only in memory |
| `tests/AdMng.Mail.Tests` | net10.0 | SMTP transport tests (in-process test servers; Mailpit with `ADMNG_TEST_SMTP_*`) |
| `tests/AdMng.Testing` | net10.0 | Shared test library: `FakeDirectorySession` (in-memory directory with real LDAP modify semantics), `FakeDirectoryBuilder.AddSampleCompany()` |
| `tests/AdMng.Core.Tests`, `tests/AdMng.Presentation.Tests` | net10.0 | Unit tests (view models run against the real Core engines + fake directory) |
| `tests/AdMng.Directory.IntegrationTests` | net10.0 | Unit tests + integration tests against the lab DC (skipped without `ADMNG_TEST_LDAP_*`) |
| `tests/AdMng.Directory.DisposeProbe` | net10.0 | Child process of `CloseWhileRequestRunsTests` (audit finding DLR-4): closes sessions and plain S.DS.P connections against the lab DC while a large search builds its entries; exit code 134/139 means the double free of S.DS.P (`tools/testlab/README.md`) |
| `tests/AdMng.App.UiTests` | net10.0-windows | WPF UI tests (STA, off-screen windows, binding-error listener); run on Windows only |
| `src/AdMng.Watchdog.Contracts` | net10.0 | Sternik Watchdog event model, API DTOs, runtime configuration, routes, JSON (`WatchdogJson.Options`); no references |
| `src/AdMng.Watchdog.Core` | net10.0 | Watchdog engine (detection, attribution, rules, notification planning, formatters) against `Abstractions/` + `Model/` (frozen); `AddWatchdogCore()` |
| `src/AdMng.Watchdog.Service` | net10.0 (Sdk.Web, `AdMng.Watchdog`) | Watchdog service – from 0.3.0 the systemd unit `admng-watchdog.service` on Debian 12/13 (the Windows hosting code of 0.2.0 is still compiled until its removal, `docs/dev/watchdog-linux-design.md` 17): HTTPS + Kerberos API, job hosts, SQLite store, transports, OpenWEC file tailer, SYSVOL reader (smbclient) – the only project that stores directory data (ADR-0008, ADR-0009) |
| `src/AdMng.Watchdog.Keytab` | net10.0 (`admng-watchdog-keytab`) | Password rotation and keytab of the service account `ADMNG-WD$` (`init`, `rotate`, `verify`, `status`; MIT libkrb5 through P/Invoke) |
| `src/AdMng.Watchdog.Client` | net10.0 | HTTPS/Kerberos client of the watchdog API (`IWatchdogClient`), used by the WPF app |
| `tests/AdMng.Watchdog.Testing` | net10.0 | Shared watchdog test library: store contract tests, `InMemoryWatchdogStore`, fixtures, SMTP/HTTP sinks, fake client |
| `tests/AdMng.Watchdog.Core.Tests`, `tests/AdMng.Watchdog.Service.Tests` | net10.0 | Watchdog unit and in-process service tests (Linux and Windows) |
| `tests/AdMng.Watchdog.IntegrationTests` | net10.0 | Watchdog against the Samba lab + Mailpit (skipped without `ADMNG_TEST_LDAP_*`); keytab, GSSAPI, Negotiate, OpenWEC and SYSVOL lab tests |
| `packaging/admng-watchdog`, `packaging/admng-openwec` | – | Debian packaging: systemd units, sysusers/tmpfiles, maintainer scripts, conffiles (`appsettings.json`, `krb5.conf`, `ldap.conf`, `smb-client.conf`, `openwec.conf.toml`), the `admng-watchdog` wrapper, `wec-rotate`, nftables example |
| `packaging/msix` | – | Microsoft Store edition (`docs/dev/microsoft-store.md`): `AppxManifest.xml` (the manifest template with five `@PLACEHOLDERS@`), `identity.json` (the Store identity from Partner Center, all `null` until the owner sets it – the package is then built with the CI test identity), `Assets/` (the package's logos) and `listing/` (the Store listing's app tile icon), rendered by `tools/icon/build-msix-assets.sh` and committed |
| `tools/packaging` | – | `build-deb.sh` (admng-watchdog), `build-openwec-deb.sh` (admng-openwec from the pinned upstream commit + GPL source tarball), `test-deb-install.sh` (install test in plain Debian containers), `check_msix.py` (the Store package's sources: pictures, manifest template, identity, version; `--self-test`; run by `release.sh check`), `build-msix.ps1` and `test-msix-install.ps1` (the Store package and its install test, Windows; CI job `msix`), `AdMng.Packaging.psm1` (what they share with the release's zip step: `Select-ProgramFiles`, the package version and identity; tested by `AdMng.Packaging.Tests.ps1`) |

The watchdog is specified in `docs/dev/watchdog-spec.md` (v1) and, for everything the Linux service does,
`docs/dev/watchdog-linux-design.md` (stage B; it wins where they disagree). Product docs: `docs/WATCHDOG.md` (features)
and `docs/WATCHDOG-LINUX.md` (deployment), in Polish, with English versions in `docs/en/`.

## Commands

```bash
dotnet build AdMng.slnx                      # whole solution, works on Linux too (EnableWindowsTargeting)
dotnet test tests/AdMng.Core.Tests
dotnet test tests/AdMng.Presentation.Tests
# certificates (P2a + P4a): key files, issuance and the openssl interop of the .sig format (CI job "key-files"; the
# interop tests skip without openssl)
dotnet test tests/AdMng.Pki.Tests
dotnet test tests/AdMng.Core.Tests --filter "FullyQualifiedName~AdMng.Core.Tests.Pki"
# integration tests against the Samba lab (see tools/testlab/README.md)
export ADMNG_TEST_LDAP_SERVER=127.0.0.1 ADMNG_TEST_LDAP_USER='Administrator@contoso.test' ADMNG_TEST_LDAP_PASSWORD='P@ssw0rd!2026'
dotnet test tests/AdMng.Directory.IntegrationTests
# Sternik Watchdog (one project per `dotnet test` call)
dotnet test tests/AdMng.Watchdog.Core.Tests
dotnet test tests/AdMng.Watchdog.Service.Tests
# lab: Samba + Mailpit (tools/testlab/watchdog/README.md)
dotnet test tests/AdMng.Watchdog.IntegrationTests
dotnet run --project src/AdMng.Watchdog.Service --launch-profile Lab
tools/testlab/watchdog/run-watchdog-lab.sh --reset --background && tools/testlab/watchdog/configure-lab.sh --test \
    && tools/testlab/watchdog/lab-scenario.sh --verify      # lab scenario as in CI; --stop / --cleanup afterwards
eval "$(tools/testlab/watchdog/keytab-lab.sh env)"           # Kerberos env for KeytabLabTests/KerberosNegotiateTests
# Debian packages (Linux; version = VersionPrefix): admng-watchdog_<version>-1_amd64.deb in artifacts/deb
tools/packaging/build-deb.sh --output artifacts/deb
# admng-openwec_<upstream>-2~deb13_amd64.deb (+ GPL source tarball) – run inside rust:slim-trixie (12: slim-bookworm)
tools/packaging/build-openwec-deb.sh --release 13 --output artifacts/deb --source-tarball
# install test as in CI: docker run --rm --cap-add=NET_ADMIN -v "$PWD:/src:ro" debian:13 bash \
#   /src/tools/packaging/test-deb-install.sh /src/<admng-watchdog .deb> /src/packaging/admng-watchdog /src/<admng-openwec .deb>
# checks of versions, release notes, Polish/English document pairs, links, resx keys and the Store package's sources
# (python3 only; CI job "checks")
tools/release/release.sh check
# release (docs/dev/releasing.md): one commit "Release X.Y.Z" from docs/releases/NEXT.md, then git push starts release.yml
tools/release/release.sh status && tools/release/release.sh 0.16.0 --dry-run && tools/release/release.sh 0.16.0
tools/release/release.sh prepare 0.16.0   # two-step path: "Prepare X.Y.Z", git push, wait for a green CI run, then
tools/release/release.sh publish          # "Release notes X.Y.Z" with the marker of the Prepare commit, git push
```

```powershell
# Microsoft Store package (Windows, pwsh; CI job "msix"): AdMng-<version>-win-x64.msix from a publish folder into
# artifacts/msix, then the install test (an administrator: it trusts a throwaway certificate, installs, smoke-tests and
# removes the package); the module's tests run anywhere pwsh does (Linux too)
dotnet publish src/AdMng.App/AdMng.App.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
tools/packaging/build-msix.ps1 -ProgramFolder publish -AddFile LICENSE, NOTICE
tools/packaging/test-msix-install.ps1 -Package (Get-ChildItem artifacts/msix/*.msix | Sort-Object LastWriteTime | Select-Object -Last 1).FullName `
    -ProgramFolder publish -AddFile LICENSE, NOTICE                  # the newest package of artifacts/msix
# the owner's validation candidate (D30; needs the Store identity): 1.0.65535, never a release's version
tools/packaging/build-msix.ps1 -ProgramFolder publish -AddFile LICENSE, NOTICE -ValidationCandidate 1 -OutputFolder artifacts/msix-validation
tools/packaging/AdMng.Packaging.Tests.ps1
# the CA client against a real CA (Windows; CI job "ca-lab" installs a throwaway standalone root CA on the runner); an
# enterprise lab CA (docs/CERTYFIKATY.md 24) sets ADMNG_TEST_CA_TEMPLATE and ADMNG_TEST_CA_AGENT_THUMBPRINT instead of
# ADMNG_TEST_CA_STANDALONE; the tests skip without ADMNG_TEST_CA_CONFIG
$env:ADMNG_TEST_CA_CONFIG = "$env:COMPUTERNAME\<CA name>"; $env:ADMNG_TEST_CA_STANDALONE = '1'
dotnet test tests/AdMng.CertificateAuthority.Tests
```

The WPF app cannot run on Linux; it is compiled here and tested on Windows CI
(`AdMng.App.UiTests` with `ADMNG_UI_TESTS=1`, then the published `AdMng.exe --smoke-test`).
New windows: register with `services.AddWindow<TViewModel, TWindow>()` in `AppHost`, open them from
`Services/DialogService.cs`, and add them to `SmokeTest` and a UI test.

Every connection window is one DI scope (`docs/dev/multi-window.md`): services that touch a session, the change bus,
the audit log, activities, dialogs, toasts, the clipboard or window ownership are **Scoped**, and new windows are
created from the connection's scope (`IWindowService`). Never resolve a per-connection service from the root provider
and never register one as a singleton before `AddAdMngPresentation` (its `TryAddScoped` would lose). A scoped service
that subscribes to an application-wide event must unsubscribe in `Dispose`. Add new per-connection services to
`tests/AdMng.Presentation.Tests/Connections/ConnectionLifetimes.cs` (or the App list in `HostTests`).

## Conventions

- Warnings are errors (`Directory.Build.props`); keep builds at 0 warnings. Nullable enabled.
- Central package versions in `Directory.Packages.props` (no versions in csproj).
- File-scoped namespaces, `_camelCase` private fields, braces always, `var` where obvious.
- Public APIs get XML doc comments when the behaviour is not obvious.
- Tests: xUnit v3 `Assert`, no FluentAssertions. Fakes over mocking libraries.
- Polish test data with diacritics (ą ć ę ł ń ó ś ź ż) is intentional – keep it.
- License: Apache-2.0 (`LICENSE`, `NOTICE`); only `packaging/admng-openwec` is GPL-3.0, like OpenWEC itself. New
  dependencies need an OSI-approved license compatible with Apache-2.0 (signing through SignPath Foundation requires
  every component to be open source).
- README pictures (`docs/assets/screenshots`) are English UI screenshots rendered by `tests/AdMng.App.UiTests`
  (`ScreenshotTests*`, language from `ADMNG_SCREENSHOTS_LANGUAGE`) and committed by the CI job `readme-screenshots`
  (*Run workflow* with "Also commit the README pictures"); its file list must match the pictures both READMEs show.
- Icons: the colourful icon set is drawn for this project (`docs/assets/icons`: SVG sources in a restricted subset,
  palette and gallery in its README – never copy third-party icons). `tools/icon/build-icon-set.py` generates
  `src/AdMng.App/Themes/Icons.xaml` (`Icon.<Name>`) and `Controls/AppIcons.cs`; do not edit the generated files
  (`--check` runs in the CI job `checks`). The interface renewal is planned in `docs/dev/v-interface-renewal.md`.
  The application icon's SVG (`tools/icon/admng-icon*.svg`) is rendered through `tools/icon/render-svg.js` by
  `tools/icon/build-icon.sh` into `AdMng.ico` and by `tools/icon/build-msix-assets.sh` into the Microsoft Store
  pictures (`packaging/msix/Assets`, `packaging/msix/listing`); both results are committed, and
  `tools/packaging/check_msix.py` (in `release.sh check`) holds the Store pictures to its list `ASSETS` – after
  changing the icon, run both scripts.
- User-visible strings only via localization resources (`AdMng.Presentation/Resources/Strings*.resx`; the messages of
  the PowerShell window's `…-Adm…` commands – their errors, warnings and cell texts, in the window's language:
  `AdMng.PowerShell/Resources/CommandStrings*.resx` through `Reading/AdmText`; watchdog notifications:
  `AdMng.Watchdog.Core/Resources/NotificationStrings*.resx`), both `en` and `pl` entries required.
- Naming ([ADR-0011](docs/en/adr/0011-product-name-sternik-ad.md); the rename is scoped in
  `docs/dev/rename-sternik-ad.md`): in every text a user or reader sees, in both languages, the program is
  **Sternik AD** and the Linux service **Sternik Watchdog**; "Watchdog" alone for the tab, the menu item and in running
  text; never "Sternik" alone and no abbreviation. `AD_MNG` is the repository, never the program. "AD Manager",
  "AdMng Watchdog" and "AD Watchdog" are the names up to 0.17.0 and stay only in history (release notes
  `docs/releases/v*.md`, ADRs 0001–0010, design notes, old changelog entries); from 1.0.0 no user-facing text names
  them (the owner's decision of 2026-12-08). Where a name cannot have a space: `SternikAD` (user agent `SternikAD/1.0`),
  `sternik-ad` in URLs.
  Identifiers never follow the name: namespaces and projects `AdMng.*`, resx key names, `AdMng.exe`, `%APPDATA%\AdMng`
  and its files, file names (`AdMng-<version>-win-x64.zip`, `admng-problem-report-<time>.txt`, `admng-<time>.ps1`,
  `AdMng-settings-<date>.json`; a new default name that needs a program prefix uses `AdMng-`), export and clipboard
  formats (`AdMng.Views`, `AdMng.Settings`, …), the `…-Adm…` commands, the packages `admng-watchdog` and `admng-openwec`
  with their users, units and paths, their conffiles byte for byte (comments included), `ADMNG-WD$`, the role groups and
  GPO names of the guides, API routes, `X-AdMng-*` headers, the service's user agent `AdMng-Watchdog/{version}`, and the
  subject prefix `[AD Watchdog]` and instance name that configured installations stored. Polish: "Sternik" is declined,
  "AD" never – Sternik AD, Sternika AD (dopełniacz and biernik), Sternikowi AD, Sternikiem AD; never "w Sterniku AD",
  write "w programie Sternik AD"; "Sternik Watchdog" is not declined, the head noun carries the case (usługa / usługi /
  w usłudze Sternik Watchdog). Rewrite Polish text by reading it, never by search and replace.
- Every user-visible change adds its paragraph to `docs/releases/NEXT.md`, the draft of the next release notes
  (`docs/dev/releasing.md`); releases are made with `tools/release/release.sh`, never by editing the version by hand.
