# Track P, stage P2b – certificates from a request file and for servers (first stage)

Design note. Product text: README, *Track P*, *Issuing certificates* (`README.pl.md`: *Wystawianie certyfikatów*). It
builds on [p-certificate-services.md](p-certificate-services.md) section 3 (P2a + P4a): the CA client, the CA steps of
the change plan and the key-file handling. When the stage is built, an *As built* section is added and wins.

## 1. What the stage does

The Certificates window gets one page, **Wystaw certyfikat…** (*Issue a certificate…*), with two kinds.

- **From a request file.** A PKCS#10 request made on any system. The key stays where it was made.
- **New key for a server** (web server or computer). The operator types the subject and the names. The key is made in
  memory. A `.pfx` is written to the file the operator chose.

For both kinds the operator picks a CA and one of its templates. The page explains the template and says why a request
does not fit it. Sending is a change-plan step with preview, audit and rollback. The issued certificate is saved with
its chain from AD. A request from a file that waits for a manager is approved on **W bazie urzędu** as today. That page gets
**Zapisz certyfikat…**.

**Deferred** to later stages of P2b:

- a key in the Windows key store (for oneself or for this computer), renewal, self-signed certificates;
- certificates of domain controllers (LDAPS, KDC) and templates that allow signing in (section 11);
- on behalf of others for smart cards, PKCS#7 and CMC request files, CEP/CES, the Watchdog HTTPS hand-over;
- entry points on the CA node, a template or an account;
- ECDSA keys made by the program, a generated `.pfx` password, pending server requests.

## 2. Data

Read, on the window's DC only, with no new LDAP filter or attribute:

| What | Reader (existing) |
|---|---|
| enterprise CAs (`dNSHostName`, `certificateTemplates`), templates, CA certificates (`Certification Authorities`, `AIA`, enrollment services); paged | `IPkiSnapshotService.GetAsync` |
| host names of the domain controllers of the window's domain; paged | `IPkiSnapshotService.GetDomainControllersAsync` |
| domain and forest root DNS names | `SessionInfo` |
| ESC findings of templates (one account pass per window) | `CertificateLookups.GetFindingsAsync` |
| whether the CA can be reached, the operator's roles on it (MS-CSRA) | `ICaDatabaseService` |
| the request file the operator opened, at most 64 KiB | `IKeyFileStore.ReadAsync` |

Written:

| What | How |
|---|---|
| one request per plan | MS-WCCE submit, `CR_IN_PKCS10`; the only request attribute is `CertificateTemplate:<cn>` |
| the certificate file | an operator export through a save dialog: `.pem` (certificate and chain), `.p7b` (certificate and chain) or `.cer` (certificate only) |
| the `.pfx` (server kind) | the P2a order: a temporary `*.admng-tmp` file, an existing file renamed to `*.bak_<time>.pfx`, then the move |

No directory write, no new setting, no change of the CA's configuration.

In memory only: the request bytes and their decoded fields, the subject and names, the key (until sealed), the typed
password, the issued certificate, and the sealed `.pfx` bytes when writing them failed.

## 3. Reading a request file

`CertificateRequestReader` accepts PEM (`CERTIFICATE REQUEST` or `NEW CERTIFICATE REQUEST`), bare base64 and DER, with
or without a UTF-8 or UTF-16 byte order mark. It uses `CertificateRequest.LoadSigningRequest` and
`System.Formats.Asn1`. It gives the subject, the SAN entries by kind (DNS, IP, e-mail, URI, UPN, SID URL, other), the
key algorithm and size, the signature check, the template named inside, the requested purposes and the OIDs of other
extensions. It reads the extensions of both attributes that carry them (PKCS#9 `extensionRequest` and Microsoft's
`1.3.6.1.4.1.311.2.1.14`), so nothing the CA would read is left unshown. The structure is read strictly: a value left
over, a common name or alternative name in a string type that cannot be decoded, or a control character in one makes the
file no readable PKCS#10. Values of request attributes are never shown. A **challenge password** is only reported as
present. The DER goes to the CA unchanged.

Refused whatever the template is (`RequestRefusal`):

- not readable, not PKCS#10, or too large;
- the signature does not verify;
- a key that is neither RSA nor ECDSA, or RSA under 2048 bits;
- it claims a user identity: a UPN or another *other name* in the SAN, a SID URL, or the SID extension
  `1.3.6.1.4.1.311.25.2`;
- its attributes carry `SAN` or `CertificateUsage` name-value pairs, which a CA can apply without any extension (and
  which the page would not show);
- it asks for a CA certificate (basic constraints);
- no name at all (no CN and no SAN);
- a CN or DNS name of a domain controller or of the domain (DC certificates are a later stage).

## 4. Which templates fit

The list shows every template the chosen CA publishes. A template that does not fit stays visible and disabled, with
every reason. `RequestTemplateFit` is pure.

| Blocker (`RequestTemplateBlocker`) | Rule |
|---|---|
| `NamesFromDirectory` | `CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT` is not set. The CA would name the operator's own account, and whoever made the request would hold a key for it. |
| `AllowsSignIn` | Client Authentication, PKINIT, Smart Card Logon, KDC Authentication, Certificate Request Agent, Any Purpose or no purpose (EKUs and application policies together). A typed or foreign name could sign in. |
| `CertificationAuthority` | `CT_FLAG_IS_CA` or `CT_FLAG_IS_CROSS_CA` |
| `AuthorizedSignatures` | `msPKI-RA-Signature` ≥ 1 (this stage signs nothing) |
| `KeyAlgorithm` | the request's key (or the program's RSA key) is not what the template asks for |
| `KeyTooSmall` | below `msPKI-Minimal-Key-Size` |
| `OtherTemplateNamed` | the request names another template inside; the CA could follow the request instead of the choice |
| `ApplicationPoliciesOnVersion1` | the request carries application policies and the template is version 1 (ESC15) |
| `NotServerTemplate` | server kind: no Server Authentication |
| `ManagerApproval` | server kind: the key would have to wait |
| `KeyNotExportable` | server kind: the template does not allow key export |

Warnings: manager approval (file kind: the request will wait), a wildcard name, no SAN, e-mail or URI names, the
template's ESC findings, an existing `.pfx` that will be renamed, a wildcard that also stands for a domain controller's
name, and a chain of the CA that AD does not hold completely.

The page also says in sentences: the names come from the request; the CA sets purposes, key usage and validity from the
template; the minimum key size; export, approval and signatures; the validity period.

## 5. Server kind: names, key, file

- **Names** (`ServerNames`): DNS names and IP addresses, at least one, at most 100. A DNS label has letters, digits and
  hyphens, not at its ends (63 per label, 253 in all). `*.` is allowed only as the whole first label, with two labels
  after it. A name with other letters is converted to punycode and shown. An IP address is written in full (four decimal
  numbers, or IPv6) and is not unspecified, multicast or broadcast. The subject has CN (default: the first DNS name, else
  the first address; over 64 characters the operator types a shorter one), O, OU, L, S and C (two letters). The DC and
  domain name refusal of section 3 applies (a DC's full name, short name and object name).
- **Key**: RSA of `EoboRequestBuilder.KeySize(template)`, made at execution. `ServerRequestBuilder` builds the PKCS#10
  (`X500DistinguishedNameBuilder`, `SubjectAlternativeNameBuilder`, key usage digital signature and key encipherment).
- **Password**: typed twice, checked by `KeyFilePassword.Check` (at least 12 characters), carried in
  `PlannedChange.Password`, never shown back. `ChangePlan.ContainsPasswords` does not count it.
- **`.pfx`**: `KeyFilePkcs12.Build` (AES-256; 3DES as a warned choice), the chain from AD, friendly name = CN.
- **Before the CA call**: the path is valid (`KeyFileNames.CheckPath`) and the folder takes a file (the temporary file
  is created and deleted).

## 6. Change plan and outcomes

A new `ChangeAction.SubmitCertificateRequest` (appended at the end) with the payload
`CertificateAuthorityChange.Request` (`CertificateRequestStep`). One object (the CA's enrollment service), one step, `ChangePlan.OneAtATime`. Validation
before any CA call: the CA can be reached, the *Enroll* role, the refusals, the template fit, password and path
(`CertificateRequestPlanner`, which also checks the folder through `IKeyFileStore` and returns the wildcard to type as
`CertificateRequestPlan.TypedConfirmation`). The preview shows the CA, template, names, key and file. *Execute* is not
the Enter default (`ExecuteByEnter = false`). A wildcard name asks the operator to type it. PowerShell equivalent: `certreq -submit -config … -attrib
"CertificateTemplate:<cn>"`; for the server kind also the INF of `certreq -new`, with a note that `certreq` keeps the
key in the Windows store and writes no `.pfx`.

| The CA's answer | From a file | Server kind |
|---|---|---|
| issued | success; the page offers *Zapisz certyfikat…*; if the answer has no certificate, one retrieve by ID | the certificate must match the key; `.pfx` sealed and written; key zeroed |
| pending | success; a link to the request on *W bazie urzędu* | failure: the key is dropped; a link to deny the request. Approval templates are refused, so only a CA policy does this. |
| denied or error | failure with the CA's reason | the same; key zeroed |
| no answer | failure: the CA may have issued (`CertificateMayHaveBeenIssuedMessage`); a link to the CA database | the same; key zeroed; revoke it if issued |
| file not written | – | failure: only the sealed (encrypted) bytes stay in the page, for *Zapisz ponownie…*; closing the Certificates window asks first |

The failures carry fixed English messages of `BatchExecutor` (`CertificateMayHaveBeenIssuedMessage`,
`ServerRequestPendingMessage`, `PfxNotWrittenMessage`, `ServerCertificateFailureMessage`), which
`ErrorTranslator.TranslateCaFailure` translates (part 2). `CaStepOutcome` holds the CA's disposition message, the issued
certificate (`CertificateDer`) and, for the server kind, the `ServerCertificateOutcome`.

Audit: the CA's configuration string, the enrollment service DN, the action, the template, `RequestId; Disposition;
Serial`. No name from the request and no path. Rollback (`RollbackPlanner`): issued → revocation (*unspecified*);
pending → denial.

The Certificates window asks about unwritten `.pfx` bytes before it closes, also while something else writes. A
disconnect, a change of DC or a reconnect keeps them while the window stays open (the result then has no link into the CA
database of the other session). The connection window asks too before it closes (also *Exit all*): it closes the windows
it owns without their questions, so `MainWindow` looks for a `CertificatesViewModel` with `HasUnwrittenPfx` among them and
calls `ConfirmDiscardUnwrittenPfxAsync` after the question about running work. Given up, the bytes are lost and the
certificate is revoked and issued again.

## 7. Types

- `AdMng.Core/Pki/Requests/` (new): `CertificateRequestReader`, `CertificateRequestInfo`, `RequestName`,
  `RequestRefusal` (`RequestRefusals.Of`), `ProtectedNames` (DC and domain names), `ServerNames`, `ServerSubject`,
  `ServerRequestBuilder`, `RequestTemplateFit` (`RequestFacts`), `CertificateRequestStep`, `CertificateRequestPlanner`,
  `CertificateTargetFile` (path and folder check of a chosen file), `RequestIssueCodes`, `IServerCertificateIssuer`,
  `ServerCertificateOutcome`, `IssuerChain` (chain of a certificate from the snapshot, by signature),
  `CertificateFileEncoder`. Records have value-free `ToString()`, checked by the P1 record contract test.
- `AdMng.Core/Batch/`: the action; `CaStepOutcome.CertificateDer`, `.DispositionMessage` and `.ServerCertificate`; an
  optional `IServerCertificateIssuer` of `BatchExecutor`; the dispatch, audit, rollback and `CaPermissions` (*Enroll*)
  cases.
- `AdMng.Pki`: `ServerCertificateIssuer`. The write order of `KeyFileWriter` moved into `KeyFileReplacement`.
- `AdMng.Presentation/Pki/Certificates/`: `CertificatesRequestPageViewModel`, `RequestTemplateChoiceViewModel`,
  `ServerNameRowViewModel`, `RequestResultViewModel` (it keeps no password), `CertificateFileSaver` (also used by the CA
  database page), `ICaDatabaseService.PlanRequestAsync`, `PkiPageKind.Request`, `L.CertificatesRequest`, the preview
  cells.

## 8. Views and entry points

- The page list of the Certificates window: *Wystaw certyfikat…* after *Wystaw dla wielu osób…*.
- The command palette (`pki.request`) and a button on *Start*. No new menu or tree item, so the menu counts stay.
- *W bazie urzędu*: the row command *Zapisz certyfikat…* on issued certificates. It is not a plan action: it writes only
  the operator's file.
- App: `CertificatesRequestView`, its data template and page icon, the issuer in `AddAdMngPkiApp`, the smoke test and
  `CertificatesWindowUiTests` page lists.

## 9. Privacy and safety – must never happen

- A key or password in a log, audit, preview, script, report, clipboard, settings or any file but the chosen encrypted
  `.pfx` and its temporary file. A key in a Windows key store.
- A challenge password of a request shown or logged.
- A CA call without a confirmed preview.
- A certificate from this page that can sign in to the domain, or that names the operator's account.
- A template other than the chosen one; SAN or other names sent as request attributes.
- Request contents or file paths kept in settings.

`CLAUDE.md` rules 1 and 2 name only the keys and key files of P2a; their wording should add server keys (not changed by
this stage's work items). ADR-0012 gets one sentence, in both languages.

## 10. Tests, and what only a Windows domain confirms

Tests run against the fake directory, `FakeCertificateAuthority` and `FakeKeyFileStore`: the reader (every input form,
bad signature, every refusal, challenge password not exposed), names, the builder read back by the reader, every blocker
and warning, the planner (no CA call on an error, the password not counted), the executor (every row of section 6,
audit, rollback), chain and file formats read back, the issuer (PKCS#12 read with `Pkcs12Info`, `.bak`, write failure),
the view models and resx keys. `ca-lab` (standalone CA): a request of `ServerRequestBuilder` is read, submitted as
PKCS#10, approved, retrieved, and sealed with its key into a PKCS#12 that reads back. Windows UI tests and the smoke
test run only on Windows CI.

Only an enterprise CA in a Windows domain confirms:

- that it takes subject and SAN from a PKCS#10 sent with `CertificateTemplate` (version 1 and version 2+ templates);
- what it does with purposes and other extensions inside a request;
- its status codes for a refusal (key size, template, no *Enroll*);
- approval of a waiting request, then *Zapisz certyfikat…*;
- request files of IIS, `certreq`, OpenSSL and network devices;
- the `.pfx` imported into IIS, and the `.pem` and `.p7b` on the servers that use them;
- that the chain from AD is complete;
- DCOM to the CA under the Windows account (as P2a).

## 11. Decisions for the owner (safe default in bold)

1. Templates that allow signing in, with names from the request (for example a computer template with Client
   Authentication): **not offered**. Or offer them with DNS and IP names only and a typed confirmation.
2. Names of a domain controller or of the domain: **refused until the DC certificate stage**. Or allow them for
   server-only templates with a typed confirmation.
3. Server kind with a template that does not allow key export (the built-in *Web Server* does not): **refused**; the CA
   team makes a copy that allows export. Or allow it with a warning (the CA does not enforce the flag for a PKCS#10).
4. Server kind with manager approval: **not offered**. Or hold the key in memory like P2a, with *Odbierz* and a close
   guard.

## 12. Parts

1. **Core with tests**: section 7's Core and `AdMng.Pki` types, the change action and its executor, audit and rollback,
   the `ChangeAction.SubmitCertificateRequest` resx entries, samples in `tests/AdMng.Testing`, the `ca-lab` test.
2. **Presentation with tests**: the page view model, rows, file saver, the CA page command, the preview cells, the
   palette command, the *Start* button, the close question, texts (`Issue.<code>` of `RequestIssueCodes.All` and the
   fixed messages of section 6 included).
3. **App and documents**: the view, registration (`IServerCertificateIssuer` → `ServerCertificateIssuer`), smoke test, UI tests (not run yet until Windows CI), the guides
   `docs/CERTYFIKATY.md` and `docs/en/CERTIFICATES.md` (a new chapter 25 with matching headings), the README rows in
   both languages, ADR-0012, `docs/releases/NEXT.md`, and the *As built* section here.

## 13. As built

All three parts are done. What this section says wins over the text above.

- **Page** (`AdMng.App/Views/Pki/CertificatesRequestView`): the two kinds are radio buttons in the page's toolbar; the
  result of the last request stands above the form; then, in one column, the request file and what it says (or the names and
  subject of a server), the CA and the list of its templates (a template that cannot take the request stays listed,
  disabled, with every reason), the requirements and warnings, for a server the password, the `.pfx` file and the
  encryption, and *Preview and send…* (never a default button) with the reason when it is disabled.
- **A refused request** (section 3) leaves every template listed but none selectable; the notice above the list says so.
- **A server certificate that was issued but cannot go into a `.pfx`** (not returned, or not of the key) is headed
  *issued, no .pfx: revoke it*; a certificate that is not of the key cannot be saved.
- **A `.pfx` path** that is relative or names no file is its own issue (`RequestPfxPathNotFull`).
- **Passwords:** the view hands the two boxes to the view model (`IPasswordInput`); they are cleared after the preview that
  ran, when the operator switches to a request file and when the window closes.
- **Entry points:** the page is listed after *Issue for many people…* (icon `Server`, glyph `Add`), the palette command
  `pki.request`, a button on *Start*; *Save certificate…* stands with the row commands of the CA database page.
- **Registration:** `AddAdMngPkiApp` registers `ServerCertificateIssuer` (a stateless singleton over the registered
  `IKeyFileStore` and `TimeProvider`); the executor and the window's services take it through their optional parameters.
- **Tests:** the smoke test renders the page of a disconnected window; `CertificatesWindowUiTests` renders it in both
  languages, moves past it with Ctrl+Tab, opens it from the palette, and runs a request file and a server key through the
  preview over the fake CA; `XamlSourceTests` lists the view with the pages that have a status line. These Windows tests
  and the `ca-lab` test have been written but not run: they run only in the Windows CI.
- **Documents:** chapter 25 of `docs/CERTYFIKATY.md` and `docs/en/CERTIFICATES.md`, the READMEs, ADR-0012 and
  `docs/releases/NEXT.md`.

`CLAUDE.md` rules 1 and 2 still name only the P2a keys and key files (section 9): the lead's to amend.
