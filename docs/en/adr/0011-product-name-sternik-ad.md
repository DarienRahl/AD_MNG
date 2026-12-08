**English** · [Polski](../../adr/0011-nazwa-produktu-sternik-ad.md)

# ADR-0011: The product name – Sternik AD and Sternik Watchdog

- Status: **Accepted** (2026-12-07). Decisions of the project owner: the name **Sternik AD** for the desktop program was
  chosen on 2026-12-02 (the owner checked it on the web for conflicts); the owner then accepted every recommended answer
  of the scope note's questions RN-Q1 to RN-Q10 and left RN-Q11 (the maintainer address of the Debian packages) as it
  is for now
- Date: 2026-12-07 (the name chosen on 2026-12-02)
- Amended: 2026-12-08, the owner's decision – the release that carries the rename is **1.0.0** (there is no 0.18.0: read
  "0.18.0" below as 1.0.0), and nothing a user sees in 1.0.0 names the program or the service by an earlier name. The
  transition lines of RN-D9 go before that release – the ones until 1.0.0 and the sentence at the end of "Download and
  run" meant to stay; the paragraph of the `WATCHDOG-LINUX.md` pair names the identifiers without an earlier name,
  chapter 8 of the PowerShell guide names only the new host name, and the old anchors of RN-D13 go with the headings'
  old names. What an installation stored – the subject prefix `[AD Watchdog]`, the instance name, the configuration
  history's entries, the system user's description – is stated as a stored value, and the first comment lines of the
  three conffiles stay byte for byte (RN-D12). Since the decision covers the packaging texts, `admng-openwec` does not
  wait for its next rebuild either (RN-Q9): 1.0.0 builds it as Debian revision 2, with texts that name Sternik Watchdog.
  History keeps the old names ([rename-sternik-ad.md](../../dev/rename-sternik-ad.md), the owner's decision under RN-D9)
- Applies to: every name a user or a reader sees – the program's windows and messages, the service's notifications and
  logs, the descriptions of the Debian packages, the documentation; identifiers do not change (decision 4)
- Scope note: [`docs/dev/rename-sternik-ad.md`](../../dev/rename-sternik-ad.md) (inventory of the old names, decisions
  RN-D1 to RN-D17, the units of the rename RN-U1 to RN-U11, the risks; binding for the rename); the rule for new text is
  the *Naming* bullet in [`CLAUDE.md`](../../../CLAUDE.md)

## Context

Up to version 0.17.0 the desktop program was called "AD Manager" in its windows and documents, and some texts named it
after the repository, "AD_MNG" (an alert e-mail says "In AD_MNG: Tools → Watchdog → …"). The Linux service was "AdMng
Watchdog" in its packages and documents and "AD Watchdog" in its own notifications (the default subject prefix
`[AD Watchdog]`, the instance name, the Teams cards). The main window's title was not the product at all but the name
of Microsoft's snap-in, "Active Directory Users and Computers".

That gave the program three names and the service three, one of them close to the commercial "ManageEngine ADManager
Plus", and a title that hides the product in Alt+Tab, on the taskbar and in screenshots and can be read as passing for
the snap-in – which the planned Microsoft Store listing cannot have ([microsoft-store.md](../../dev/microsoft-store.md),
its decisions D25 and D29). On 2026-12-02 the owner chose **Sternik AD** (Polish *sternik* – helmsman) as the product
name, also for the Store listing.

The scope note counted about 1,500 places with an old name in some 320 files outside history, and many identifiers
that installations, stored data, scripts and other systems depend on: the file `AdMng.exe` and the settings folder
`%APPDATA%\AdMng`, export and clipboard formats, the keys and purposes that protect stored secrets, Debian packages with
configuration files that administrators edit, the service account and GPOs in customers' directories, API routes, mail
headers. A rename has to change what people see without breaking any of these.

## Decision

1. **Display names (RN-D1).** The program is **Sternik AD** in both languages; the service is **Sternik Watchdog**
   (RN-Q1). Short forms in context stay as they were: "Watchdog" for the tab, the menu item *Tools → Watchdog* and "the
   Watchdog" in running text. "Sternik" alone is not used as a name, and "Sternik AD" is never abbreviated. The
   PowerShell window is "the Sternik AD PowerShell window" and its host "Sternik AD PowerShell". `AD_MNG` is the name of
   the repository only, never of the program. The window titles end with the product name instead of "Active Directory
   Users and Computers": `contoso.com – CONTOSO\anna – Sternik AD`, without a connection "Sternik AD" (RN-D5, RN-Q2).
2. **The identifier form of the name (RN-D2).** Where a name cannot have a space: `SternikAD` (the desktop's user agent
   of the template downloads becomes `SternikAD/1.0`, and any future file or package names the Store note chooses); in
   URLs lower case with a hyphen, `sternik-ad`. No existing identifier is renamed to it (decision 4). The service's user
   agent `AdMng-Watchdog/{version}` of its Teams and webhook deliveries stays: customers' proxies, Teams Workflows and
   SIEM receivers may match it.
3. **Polish grammar (RN-D3).** "Sternik" is an ordinary Polish noun and is declined; "AD" never changes:

   | Case | Form | Example |
   |---|---|---|
   | nominative (*mianownik*) | Sternik AD | Sternik AD działa tylko w Windows. |
   | genitive (*dopełniacz*) | Sternika AD | do zamknięcia Sternika AD |
   | dative (*celownik*) | Sternikowi AD | (rare) |
   | accusative (*biernik*, a personal noun: = genitive) | Sternika AD | Uruchom Sternika AD bez „Uruchom jako administrator”. |
   | instrumental (*narzędnik*) | Sternikiem AD | połączenie ze Sternikiem AD |
   | locative (*miejscownik*) | never *w Sterniku AD* – write *w programie Sternik AD* | Dzienniki zdarzeń można czytać tylko w programie Sternik AD uruchomionym w Windows. |

   "Sternik Watchdog" is not declined; the head noun carries the case: *usługa Sternik Watchdog, usługi Sternik
   Watchdog, w usłudze Sternik Watchdog, przez usługę Sternik Watchdog*. Polish text is rewritten by reading, never by
   search and replace.
4. **What stays (RN-D4).** The name changes in text only; every identifier keeps its old form:

   | Stays | Why |
   |---|---|
   | namespaces, project and assembly names `AdMng.*`, `AdMng.slnx`, resx key names, XAML element names, pack URIs `/AdMng;component/…` | not seen by users; renaming churns every file and every open branch |
   | `AdMng.exe` | AppLocker and WDAC rules, firewall rules, pinned shortcuts, scripts, the CI smoke steps, the Store package's alias |
   | `%APPDATA%\AdMng` and its file names | existing settings, connection profiles, saved views and the Korespondencja journal must keep working |
   | file names: the release zip `AdMng-<version>-win-x64.zip`, the CI artifact `AdMng-win-x64`, the default save names `admng-problem-report-<time>.txt`, `admng-<time>.ps1` and `AdMng-settings-<date>.json`; a new default name that needs a program prefix uses `AdMng-` (RN-D7, RN-Q5) | download links, scripts and support instructions find them |
   | stored or exchanged formats: the export formats `AdMng.Views`, `AdMng.Filters`, `AdMng.MessageTemplates`, `AdMng.CorrespondenceTemplates`, `AdMng.Settings`; the clipboard formats `AdMng.*`; the journal header and its DPAPI entropy; the Watchdog's Data Protection application name, secret purpose and associated data; the Content-ID domain `@admng`; the MAPI properties `AdMngCampaign` / `AdMngKeys`; the PSDrive `ADMNG`; the environment variables `ADMNG_*`; the temp, task and WEC subscription names; the `*.admng-*.tmp` infix; the GPO backup sidecar `admng.json` | a change breaks reading data already stored, or a system that matches the name |
   | PowerShell command names `…-Adm…` and type names `AdMng.*` | typed habits, the guide, `Get-Member` output |
   | the Debian packages `admng-watchdog` and `admng-openwec`, their system users and groups, systemd units, paths (`/etc/admng-watchdog`, `/var/lib/admng-watchdog`), the commands `admng-watchdog` and `admng-watchdog-keytab`, the journald identifier | the apt upgrade path, monitoring, sudo rules, keytab permissions |
   | **the configuration files of the packages, byte for byte** – their comments keep "AdMng Watchdog" | an edited configuration file whose packaged version changes makes dpkg ask on upgrade; non-interactive upgrades fail and `unattended-upgrades` skips the package (RN-D12) |
   | the service account `ADMNG-WD$`, the role groups `AdMng-Watchdog-Admins` / `-Viewers`, the GPO names `AdMng - WEF`, `AdMng - inspekcja DC`, `AdMng - ograniczenia konta Watchdog`, the example host `admng-wd.contoso.com` | objects in customers' directories, configured by SID or addressed by name |
   | API routes, the `X-AdMng-*` headers of the API and of e-mail, the service's user agent `AdMng-Watchdog/{version}` | compatibility between versions; mail and transport rules, proxy allow-lists |
   | the subject prefix `[AD Watchdog]` and the instance name stored by installations configured before the rename | Outlook and Exchange rules and monitoring match them; only new installations get `[Sternik Watchdog]` (RN-D10) |
   | the repository name `AD_MNG`, the copyright holder "AD_MNG contributors" (RN-Q4) | links, badges and the signing project; a repository rename is a separate decision |
   | history: release notes `docs/releases/v*.md`, ADRs 0001–0010, design notes, the `RESEARCH.md` pair, old Debian changelog entries, the SQL comments of applied migrations, titles of published GitHub releases | history stays as written |

## Consequences

- **One release.** Every unit of the rename lands before 0.18.0 is cut; no release ships half renamed (RN-D16). A names
  check in `tools/docs/check_docs.py` with an allow file (RN-U10) then fails `tools/release/release.sh check` and the CI
  job `checks` when an old name appears outside the allowed places – including names split across lines and `AD_MNG`
  used as the program's name; the window title is held by tests, since no search for old names finds it.
- **Transition lines (RN-D9, RN-Q8).** "Sternik AD (formerly AD Manager)" / "Sternik AD (dawniej AD Manager)" and the
  same for the service stand under the README banner, in the About window, at the start of the Watchdog guides and in
  the long description of the Debian package until 1.0.0 and at least until 2027-03-01. Permanent: one sentence at the
  end of "Download and run" in the README pair, the paragraph of the `WATCHDOG-LINUX.md` pair on the names kept, the
  note on the stored prefix in the `WATCHDOG.md` pair and the line in `docs/dev/README.md` that notes written before
  0.18.0 use the old names.
- **Watchdog installations keep what they stored (RN-D10, RN-Q3).** New defaults are "Sternik Watchdog" and
  "[Sternik Watchdog]"; installations that saved a configuration keep "AD Watchdog" and "[AD Watchdog]" until an
  administrator changes them, in the Watchdog tab (two fields, RN-U5) or through the API. Notification texts that name
  the installation take its configured instance name, so one installation does not mix two names.
- **Security teams.** The PowerShell host name in the "Host Name" field of module logging event 4103 changes from "AD
  Manager PowerShell" to "Sternik AD PowerShell"; SIEM queries keyed on the old value must be adjusted. The release
  notes say so, and chapter 8 of the PowerShell guide names both values until 1.0.0 (RN-D15). Scripts that find the main
  window by its old title must use "Sternik AD" or the process name `AdMng.exe`.
- **File properties (RN-D6).** `Product` is "Sternik AD" for every assembly and "Sternik Watchdog" for the projects that
  ship only in the Debian package; `AdMng.exe` has the file description "Sternik AD", so Task Manager shows it. The CI
  checks both, and they are set before the first signed release, so AppLocker publisher rules made from signed files
  name the final product; SignPath Foundation is told the new name first (owner action).
- **Release titles (RN-D8).** New releases are titled "Sternik AD X.Y.Z"; published ones keep "AD Manager X.Y.Z", and
  the release workflow sets a title only when it creates a release.
- **Two names for one thing in a few places.** `apt show admng-watchdog` says "Sternik Watchdog", the package, paths and
  configuration file comments say `admng-` / "AdMng Watchdog"; the `WATCHDOG-LINUX.md` guide explains it. Accepted as
  the price of an upgrade without a transitional package.
- **Not part of this decision:** a new icon (RN-Q6 – the current one has no text), the repository name (RN-Q4), the
  maintainer address of the Debian packages (RN-Q11, left as it is for now), the `admng-openwec` texts, which wait for
  its next rebuild (RN-Q9; amended: rebuilt in 1.0.0), and the Store listing's identity and wording
  ([microsoft-store.md](../../dev/microsoft-store.md)).

## Alternatives considered

- **Renaming the identifiers with the name** (`SternikAD.exe`, a new settings folder, `sternik-watchdog` packages,
  namespaces) – rejected: it would lose settings, profiles and the journal, break AppLocker rules, scripts and stored
  secrets, and need transitional packages with a move of every path, user and unit; nobody sees these names.
- **"Sternik AD Watchdog" for the service** – longer, and "Watchdog" alone already names it in the tab, the menu, the
  role groups and the package (RN-Q1).
- **Migrating the stored subject prefix to the new name** – rejected: a silent change of the e-mail subject would break
  mail rules and monitoring that match "[AD Watchdog]" (RN-D10).
- **A second, renamed copy of the release zip** – rejected: twice the size, two checksums for one build and two names
  for one file (RN-D7).
