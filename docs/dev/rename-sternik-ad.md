# Rename to Sternik AD – scope note

Status: **accepted by the owner** – every recommended answer of section 5 (RN-Q11 left as it is for now), recorded in
[ADR-0011](../en/adr/0011-product-name-sternik-ad.md); being built unit by unit (the *As built* lines of 3.1). The
owner's decision of 2026-12-08 (under RN-D9): the release is 1.0.0, and it names no earlier name – the transition lines
go before it. Written 2026-12-02, after release 0.17.0. The owner chose the product name **Sternik AD** for the desktop
program (today "AD Manager") on 2026-12-02 and checked it on the web for conflicts; it is also the name of the future
Microsoft Store listing ([microsoft-store.md](microsoft-store.md), D25). The Linux service (today "AdMng Watchdog")
becomes **Sternik Watchdog** (RN-Q1).

This note scopes the rename: where the old names are seen today (section 1), what changes and what stays (section 2),
the units of work and how each is checked (section 3), the risks (section 4) and the questions for the owner (section 5).
Decision ids are `RN-D…`, units `RN-U…`, risks `RN-R…`, questions `RN-Q…` (RN = rename; the plain letters are taken by
the roadmap tracks and stages).

**Principle.** Change what users and readers *see*; keep every *identifier* that installations, files, scripts, rules
and links depend on – unless there is a strong reason. Identifiers that stay: the namespaces and project names
`AdMng.*`, `AdMng.exe`, the settings folder `%APPDATA%\AdMng` and its file names, the export formats, the Debian packages
`admng-watchdog` / `admng-openwec` and their configuration files, system users, systemd unit names, the service account
`ADMNG-WD$`, the API routes and `X-AdMng-*` headers, the repository name `AD_MNG`, past release notes
`docs/releases/v*.md` and the ADR history. The full list is RN-D4.

**Coordination with the other notes.**

- [microsoft-store.md](microsoft-store.md) owns the MSIX identity, publisher, package file name, Store listing text and
  Store logos, and where the Store edition keeps its settings (its D14: the AppData behaviour under MSIX is measured in
  its unit M3 before anything is promised). It already uses the display name of RN-D1 (its D25) and keeps the `AdMng-`
  file names (RN-D7). Its D29 makes a title without "Active Directory Users and Computers" a precondition of the first
  submission – RN-D5 delivers it. Its listing copyright *© 2025–2026 AD_MNG contributors* follows RN-D6 / RN-Q4.
- [v5-settings.md](v5-settings.md) (settings renewal) keeps the folder `%APPDATA%\AdMng` (RN-D4). Two of its planned
  texts touch the rename: the Watchdog card's line *The AdMng Watchdog service this computer talks to.* / *Usługa AdMng
  Watchdog, z którą łączy się ten komputer.* (its 4.10) is written with "Sternik Watchdog" if it is built after RN-U1,
  and the guard of RN-U10 catches it otherwise; its export format marker `AdMng.Settings` is an identifier (stays), and
  its default file name `AdMng-settings-<date>.json` follows the file name rule of RN-D7.
  *As built:* the settings renewal was built before RN-U1 (one settings window with eleven categories), so the Watchdog
  card's line still names "AdMng Watchdog" in both `Strings` files and is renamed with the desktop strings in RN-U2; it
  added the guide pair `docs/USTAWIENIA.md` / `docs/en/SETTINGS.md` (5 lines with an old name each), which RN-U7 renames
  with the other guides (15 + 15 now); `AdMng-settings-<date>.json` and `AdMng.Settings` are built and listed as
  identifiers in ADR-0011 and the naming bullet of `CLAUDE.md`.
- [phase3-card-lookup.md](phase3-card-lookup.md) adds strings; they follow the naming rule once RN-U1 is in
  `CLAUDE.md`.

## 1. Inventory of the old names

Counted on commit `2645bc25` (branch `claude/active-directory-manager-w9v9i8`, 0.17.0 published) with the commands of
1.16. The counts outside history are the same as on `00d79a1d`; history grew by the three design notes written since.

Three kinds of finds, counted separately because a line-based search sees only the first:

- **Lines** that hold, on one line, `AD Manager` (and the Polish forms *AD Managera, AD Managerze, AD Managerem,
  AD Managerowi*), `AdMng Watchdog`, `AD Watchdog`, `AD_MNG:` (the program named by the repository name in notifications)
  or the user agent token `ADManager"`.
- **Wrapped** names: the two words split by a line break, often with a comment or quote marker in between
  (`AdMng` / `/// Watchdog`, `AdMng` / `> Watchdog`). 27 in 15 files outside history.
- **`AD_MNG` used as the program's name** in running text ("the Watchdog tab in AD_MNG"), as opposed to the repository
  (`github.com/DarienRahl/AD_MNG`, "AD_MNG contributors", "the AD_MNG repository") or lab identifiers.

Not counted: identifiers (`AdMng.exe`, `admng-watchdog`, `AdMng-Watchdog-Admins`, `X-AdMng-*`, the GPO names
`AdMng - WEF` …) and "ManageEngine ADManager Plus" (a competitor in `docs/RESEARCH.md` and ADR-0004).

### 1.1 Totals by place

| Place | Lines | Files | Wrapped | `AD_MNG` as name | Treatment (section 2) |
|---|---:|---:|---:|---:|---|
| `Strings.resx` + `Strings.pl.resx` (desktop UI) | 162 | 2 | – | – | change (81 keys per language) |
| `CommandStrings*.resx` (PowerShell commands) | 4 | 2 | – | – | change |
| `NotificationStrings*.resx` (Watchdog mail and Teams) | 14 | 2 | – | (in the lines) | change |
| `src/**/*.cs` – code strings that reach a user or a file | 54 | 29 | – | – | change |
| `src/**/*.cs` – SQL comments of the applied migrations `Migration0001`–`0007` | 7 | 7 | – | – | keep (history, N4 of the review) |
| `src/**/*.cs` – comments and XML docs (incl. one trailing comment, `SmtpSettings.cs:35`) | 137 | 93 | 2 | 5 | sweep (RN-U11) |
| other `src` files (XAML and csproj comments, help XML, Windows deploy scripts, `appsettings.json`) | 22 | 12 | – | 1 | help XML changes; comments in RN-U11; Windows 0.2.0 leftovers stay |
| `tests/**` | 179 | 87 | 1 | 6 | assertions follow; sample data of stored configuration stays |
| `README.md` + `README.pl.md` | 217 | 2 | 12 | 16 | change, with transition lines |
| user guides `docs/*.md` (Polish) | 207 | 14 | 5 | 13 | change; `RESEARCH.md` stays (RN-D13) |
| user guides `docs/en/*.md` (English) | 208 | 14 | 5 | 13 | change; `RESEARCH.md` stays |
| `docs/assets` (banners, icon set README) | 11 | 3 | – | – | change |
| `docs/releases/NEXT.md` (draft, template text only) | 4 | 1 | – | – | change |
| `packaging/admng-watchdog` (without changelog) | 21 | 14 | – | (repository) | change texts, keep names; **conffiles stay byte-identical** (RN-D12) |
| `packaging/admng-openwec` (without changelog) | 7 | 6 | 1 | (repository) | defer (RN-Q9); its conffile stays byte-identical |
| `tools/release` | 13 | 3 | – | (repository) | change |
| `tools/icon` | 5 | 2 | – | – | change (+ regenerate) |
| `tools/testlab` (scripts and READMEs) | 30 | 13 | – | 2 | READMEs change; lab data may stay (RN-U4) |
| `.github/workflows` | 10 | 2 | – | – | titles and step names change; asset names stay |
| `CLAUDE.md`, `CONTRIBUTING.md`, `NOTICE`, `Directory.Build.props`, `Directory.Packages.props` | 13 | 5 | 1 | 3 | change (props comments in RN-U11) |
| **Outside history** | **1325** | **303** | **27** | | |
| History: `docs/dev` design notes | 156 | 17 | 7 | 18 | keep, except the index and `releasing.md` |
| History: ADRs `docs/adr`, `docs/en/adr` | 63 | 6 | 3 | 8 | keep; new ADR-0011 pair |
| History: release notes `docs/releases/v*.md` | 219 | 19 | 6 | 1 | keep |
| History: `packaging/*/debian/changelog` | 36 | 2 | 2 | – | keep old entries |
| **History** | **474** | **44** | | | |

The whole-file proof of 1.16 (G1) finds **1500 matches in 319 files** outside history today, every kind together,
`AD_MNG` in repository URLs included; RN-U10 turns it into a check with an allow list.

### 1.2 Desktop UI strings – `src/AdMng.Presentation/Resources/Strings(.pl).resx`

81 keys per language name the program or the service (53 "AD Manager", 28 "AdMng Watchdog"; both languages have the
same keys). The Polish file has 22 inflected forms (19 *AD Managera*, 2 *AD Managerze*, 1 *AD Managerowi*) – those need
a person, not a search and replace (RN-D3). No value contains `AD_MNG` (`WatchdogLocalizationTests.cs:157` already
asserts it).

| Kind | Keys | Representative (EN file:line) |
|---|---:|---|
| Program's own name, About, version, start-up failure | 4 | `App.ShortTitle` :71 ("AD Manager"), `Ui.About` :2095, `Shell.VersionToolTip` :1966, `Ui.StartupFailed` :2154 |
| Messages to users: transports, Watchdog codes, test message, SMTP password hint | 33 | `UserMessages.TransportHint` :9294, `UserMessages.SampleSubject` :9375 ("AD Manager – test message" – an e-mail subject that reaches mailboxes), `UserMessages.Code.watchdog.*` (13 keys) |
| Readiness check texts | 8 | `Readiness.WindowsNotWindows` :20664, `Readiness.LapsNone` |
| PowerShell window (welcome lines, trusted mode, policies, status) | 6 | `PowerShell.Welcome.Help` :25704 (seen in screenshot 44) |
| Group Policy (copy, cleanup, settings report, findings, backups, plan issues) | 12 | `GpoSettings.ReportNote` :17323 ("Report written by AD Manager" – lands in exported HTML) |
| Watchdog tab | 4 | `Watchdog.Ui.OpenInAdMng` :6597 ("Show in AD Manager" – seen in screenshot 10), `Watchdog.Ui.UserMessagingEnabled` :9684 |
| Problem report | 3 | `ProblemReport.Heading` :19849, `ProblemReport.Watchdog` :19912 |
| Correspondence (Outlook elevated, import, delivery hint) | 3 | `Correspondence.Outlook.Code.outlook.elevated` :13037 |
| Others (filters file, event logs, computers, remote actions, release catalogue, window background) | 8 | `Filters.InvalidFile`, `EvtLog.NotSupported`, `Computers.ToolsNotAvailable` |

Findings beyond the counts:

- **The window title does not carry the product name.** `App.Title` (:74) is "Active Directory Users and Computers"
  (PL "Użytkownicy i komputery usługi Active Directory"); the main window title is `{domain} – {account} – App.Title`,
  or `App.Title` alone without a connection (`src/AdMng.Presentation/Shell/ShellViewModel.cs:188-191`), the connection
  window "New connection – App.Title" (`src/AdMng.App/Connections/ConnectionNavigator.cs:89`, the same in
  `SmokeTest.cs:268`), the start-up failure box caption `App.Title` (`src/AdMng.App/App.xaml.cs:109`). See RN-D5. Tests
  assert this title, not an old name, so a search for the old names does not find them (1.8, G9).
- `Readiness.Doc.WatchdogRoles` and `Readiness.RemedyWatchdogRole` name the role groups `AdMng-Watchdog-Admins` /
  `-Viewers` – identifiers in customers' directories (configured by SID), they stay.
- `Readiness.WebView2Disabled` shows the environment variable `ADMNG_UI_NO_WEBVIEW2` – an identifier, stays.
- `Watchdog.Ui.OpenInAdMngHint` says the button opens a **deleted** object in the AD Recycle Bin – the reason for the
  wording of RN-D14.

### 1.3 PowerShell command strings – `src/AdMng.PowerShell/Resources/CommandStrings(.pl).resx`

2 keys per language: `Context.Missing` :59 ("…only in an AD Manager PowerShell window…"), `Search.Secret` :176.

### 1.4 Watchdog notification strings – `src/AdMng.Watchdog.Core/Resources/NotificationStrings(.pl).resx`

7 keys per language; the service also uses a third name, "AD Watchdog", and the repository name "AD_MNG":

| Key (EN file:line) | Today | Seen in |
|---|---|---|
| `Card.OpenInWatchdog` :395 | Open in AD Watchdog | Teams card button |
| `Card.TestTitle` :410 | AD Watchdog test message | Teams test card, **and the `message` field of the test webhook** (`Webhooks/WebhookPayloadFormatter.cs:102`, also its `Title` :104) – SIEM receivers see it |
| `Kind.Test.Sentence` :1508 | This is a test message of AD Watchdog. | test e-mail and card |
| `Email.InAdMng` :782, `Email.InAdMngList` :785 | In AD_MNG: Tools → Watchdog → event no. {0} | every alert e-mail |
| `Email.ServiceStopped` :791, `Subject.ServiceStopped` :1928 | AdMng Watchdog stopped – check systemctl status admng-watchdog | **no production code uses them** (only `NotificationStringsTests.cs:31,167`); they are the planned texts of design 12.1, and the visible text today is the journald line of `admng-watchdog-failed.service:10` (1.13) – no stop e-mail exists |

Code defaults and literals of the service that reach mail, Teams, webhooks or logs:

| Place | Today |
|---|---|
| `src/AdMng.Watchdog.Contracts/Configuration/GeneralSettings.cs:5` | `InstanceName = "AD Watchdog"` (status line in the Watchdog tab, test body, Teams header, webhook `instance`) |
| `src/AdMng.Watchdog.Contracts/Configuration/NotificationSettings.cs:6` | `SubjectPrefix = "[AD Watchdog]"` (every e-mail subject and the HTML event page title) |
| `src/AdMng.Watchdog.Core/Formatting/NotificationContext.cs:36,39`, `StartupChecks.cs:82` | the same two values as fallbacks |
| `src/AdMng.Watchdog.Core/Formatting/AdaptiveCards/TeamsAlertCardFormatter.cs:50,78,122,187`, `TeamsDigestCardFormatter.cs:27` | Teams fallback text `"AD Watchdog: " + title` (notification preview on phones) |
| `src/AdMng.Watchdog.Core/Configuration/ConfigurationMigration.cs:20` | `MigrationAccount = "AdMng Watchdog"` (the "changed by" of automatic config migrations, shown in the config audit) |
| `src/AdMng.Watchdog.Service/Hosting/StartupChecks.cs:502` | journald line "AdMng Watchdog {Version} started (instance {Instance})." |
| `src/AdMng.Watchdog.Service/Hosting/StartupFailureLog.cs:15` | "AdMng Watchdog: the service could not be configured…" |
| `src/AdMng.Watchdog.Service/Notifications/HttpChannelSender.cs:19` | `User-Agent: AdMng-Watchdog/{version}` on every Teams and webhook POST (RN-D2) |

The values in the first two rows are **stored**: the Watchdog tab sends the whole configuration back on every save, so
every configured installation has `"instanceName": "AD Watchdog"` and `"subjectPrefix": "[AD Watchdog]"` in its database;
a new default reaches only unconfigured installations and "reset to default" (`GET /config/defaults`). Unconfigured
installations use the defaults at version 0, and the start-up migrations save only stored documents. The desktop
program has no field for either value (only the API). See RN-D10.

### 1.5 Code strings that reach the UI, a file or another system (outside resx)

54 lines in `src/**/*.cs` (the line-based count of 62 also holds the 7 SQL comments of the migrations and the trailing
comment `SmtpSettings.cs:35`). The ones outside the Watchdog service (1.4) and the PowerShell engine (1.6):

| Place | Today | Reaches |
|---|---|---|
| `src/AdMng.Presentation/UserMessages/UserMessageTransports.cs:87-88` | `"AdMng Watchdog (host)"` | composer status line, session log "server" column |
| `src/AdMng.Core/Batch/PowerShellExporter.cs:99`, `src/AdMng.Presentation/Computers/RemoteScripts.cs:42` | `# Generated by AD Manager - review before running.` | exported `.ps1` scripts |
| `src/AdMng.Remote/RemoteCommands.cs:71` | task description "AD Manager: Group Policy refresh of the logged-on users" | Task Scheduler on the remote computer (the task name `AdMng-UserPolicyRefresh-*` stays) |
| `src/AdMng.Presentation/GroupPolicy/AdministrativeTemplates/PolicyTemplatePackageLoader.cs:226` | `User-Agent: ADManager/1.0` | HTTP requests to the Edge, Chrome and Firefox template downloads |
| `src/AdMng.Core/GroupPolicy/Management/GroupPolicyPlanner.CopySettings.cs:151,226,624` | issue default texts "…by AD Manager." | plan issues (the UI shows the resx text of the code; the literal shows where a code has no text) |
| `FilterLibrary.cs:95`, `ViewLibrary.cs:110`, `UserMessageTemplateLibrary.cs:171`, `CorrespondenceTemplateLibrary.cs:302,307` | `FormatException("Not an AD Manager … file.")` | caught by the view models (e.g. `SavedFiltersViewModel.cs:143`), which show the resx text; change for the proof |
| `src/AdMng.App/SmokeTest.PowerShell.cs:51` | "The commands of AD Manager are…" | CI log of the smoke test |

XAML: **no literal text** names the program; three comments do (`UserMessagesWindow.xaml:127`,
`WatchdogChannelsView.xaml:262`, `WatchdogEventDetailsView.xaml:4` – "open in AD_MNG"); every visible text comes from
resx.

### 1.6 The PowerShell window's engine (`src/AdMng.PowerShell`)

- `$Host.Name` = "AD Manager PowerShell" (`Hosting/WindowHost.cs:26`), `$Host.UI.RawUI.WindowTitle` the same
  (`Hosting/WindowHostRawUserInterface.cs:55`). The engine writes the host's name into the **"Host Name" field of the
  module logging event 4103** (the log context takes `EngineHostInterface.Name`), and the guide tells security teams so
  (`docs/en/POWERSHELL.md:425`, `docs/POWERSHELL.md:422`, chapter 8). Transcripts do **not** carry it: their header's
  "Host Application" is the process command line (`AdMng.exe …`), which stays. AppLocker does not look at it. See RN-D15.
- 20 English messages of guards and host shown as errors in the window, all "…in the AD Manager PowerShell window…":
  `Guards/CommandGuards.cs:90-121` (8), `Guards/InputGuard.cs:21-33` (5), `Guards/ReplacementCommands.cs:57,190`,
  `Guards/ScriptFileGuard.cs:19`, `PowerShellSession.cs:517`, `Hosting/WindowHost.cs:56`,
  `Hosting/WindowHostRawUserInterface.cs:62`, `Hosting/WindowHostUserInterface.cs:113`. The guide's trouble-shooting
  table quotes one of them (`docs/en/POWERSHELL.md:514`, `docs/POWERSHELL.md:511`).
- Help of `Get-AdmVersion`: `Help/AdMng.PowerShell.dll-Help.xml:7,11` (+ comment :2).
- Thread names "AD Manager PowerShell stop/completion stop/input parser" (`PowerShellSession.cs:1075,1088`,
  `Input/InputParser.cs:70`) – debugger only.
- Stays: the command names `…-Adm…`, the type names `AdMng.User/Computer/Group/Object` (`Formats/AdmFormats.cs:15`,
  seen in `Get-Member`), `Get-AdmVersion`'s property `ApplicationVersion` (no product name in output), the PSDrive
  `ADMNG` that exported scripts create (`src/AdMng.Core/Batch/PowerShellExporter.cs:323`).

### 1.7 Assembly attributes, manifest, icon, taskbar

| Item | Today | Seen in |
|---|---|---|
| `Directory.Build.props:12` `<Product>` | AD Manager – **for every assembly**, so also `AdMng.Watchdog.dll` and `admng-watchdog-keytab` of the service | exe Properties → Details "Product name"; AppLocker publisher rules once signed |
| `Directory.Build.props:13` `<Company>` | AD_MNG | Process Explorer, some inventory tools |
| `Directory.Build.props:14` `<Copyright>` | AD_MNG contributors | exe Properties → Details |
| `<AssemblyTitle>` (not set; SDK default = `AssemblyName` `AdMng`, `src/AdMng.App/AdMng.App.csproj:8`) | AdMng | **"File description"**: Task Manager process name, Explorer tooltip of `AdMng.exe`, firewall and "Open with" dialogs |
| `src/AdMng.App/app.manifest:3` | `name="AdMng.App"` | not shown – stays |
| `src/AdMng.App/AppHost.cs:73` `ApplicationName` | AdMng | internal (host) – stays |
| XAML pack URIs `/AdMng;component/…` (14 in `src`) | assembly name | not shown – one more reason `AssemblyName` stays |
| icon `src/AdMng.App/Assets/AdMng.ico` (sources `tools/icon/admng-icon*.svg`) | org-tree glyph, no text | stays (RN-Q6) |
| taskbar | `TaskbarItemInfo.Description` = connection label (`MainWindow.xaml.cs:384`), no tray icon, no AppUserModelID | nothing to change |

`release.yml:266` already reads `(Get-Item publish/AdMng.exe).VersionInfo` (product version only); RN-U2 makes it and
the CI smoke step assert the names (RN-D6).

### 1.8 Tests that assert names or the title

Test files with an old name, by project: Presentation.Tests 31, Watchdog.Core.Tests 18, Watchdog.Service.Tests 10,
Watchdog.Testing 5, App.UiTests 4, Core.Tests 4 (one assertion, `Batch/PowerShellExporterTests.cs:98`; the rest are
comments), PowerShell.Tests 4, Testing 4, Watchdog.IntegrationTests 3, Directory.IntegrationTests 2, Outlook.Tests 1,
Directory.DisposeProbe 1.

- **The ADUC title** (RN-D5; not found by a search for the old names – G9):
  `tests/AdMng.Presentation.Tests/Connections/ConnectionIdentityTests.cs:136,138`,
  `Shell/ShellChangeDomainControllerTests.cs:64`, `Shell/ShellViewModelTests.cs:28,1089`,
  `Localization/LocalizationTests.cs:106`, `tests/AdMng.App.UiTests/MainWindowTests.cs:328`, and the doc comment
  `src/AdMng.Presentation/Shell/ShellViewModel.cs:184`.
- UI tests: `WatchdogViewTests.cs:408` ("Pokaż w AD Manager"), `SettingsStatusUiTests.cs:267`,
  `UserMessagesRichHtmlWindowTests.cs:201`, `ScreenshotTestsPowerShell.cs:32-33` (the screenshot's PL/EN caption).
- `src/AdMng.App/SmokeTest*.cs` – no title assertion; one message (1.5).
- Presentation.Tests: `Watchdog/WatchdogLocalizationTests.cs:148-160` (`Texts_NameTheProductAsAdManager`, asserts both
  button texts), `Diagnostics/ProblemReportTests.cs:61,87,149`, the user agent
  `GroupPolicy/CentralStoreUpdateTests.cs:289`.
- PowerShell.Tests: `CommandCatalogTests.cs:126`, `HostRoutingTests.cs:393` (`$Host.Name`),
  `Reading/WindowCommandsTests.cs:183`, one more file with comments.
- Watchdog tests: "AD Watchdog" in 31 files, mostly configured sample data; the default prefix in
  `Rules/DefaultConfigurationFactoryTests.cs`, `IntegrationTests/EndToEnd/ServiceEndToEndTests.cs:99`, the GECOS line in
  `Service.Tests/Hosting/PackagingFilesTests.cs:97`, the stop text in `Core.Tests/Formatting/NotificationStringsTests.cs:167`.
- Test **method names** with the old name appear in CI reports: `Texts_NameTheProductAsAdManager`,
  `TheLimits_EqualAdManagers`, `AMessageRenderedLikeAdManagerDoes_IsAccepted_AndDelivered`,
  `AMessageWithoutImages_AsAnOlderAdManagerSendsIt_…`, `TheServicesBody_IsTheBodyOfAdManagersDirectSmtp` (RN-U11).
- Lab identifiers that stay: the OU descriptions "AD_MNG integration tests" and "AD_MNG PowerShell engine lab tests"
  (`LabFixture.cs:33`, `LabCleanupTests.cs:19`, `PowerShellLabFixture.cs:81`) – the lab clean-up finds earlier runs by
  them (`LabRunOwner.Find`).

### 1.9 README pair

`README.md` 111 lines (75 "AD Manager", 37 "AdMng Watchdog"), `README.pl.md` 106; wrapped names: 4 and 8
(`README.md:224,2205,2856,2863`, `README.pl.md:33,222,1134,1657,2708,2790,2797,2867`); `AD_MNG` as the program's name:
8 lines each (`README.md:268,442,903,931,950,1154,3454,3652`, `README.pl.md:266,440,897,923,941,1137,3379,3571`). Places:

- banner `<img alt>` :8, the features intro :40, the "How it works" Mermaid labels :74, :82 and the two bullets :93, :95;
- headings `### 🛡 AdMng Watchdog – change monitoring` :260, `### AD Manager vs. ADUC` :296,
  `### AdMng Watchdog – AD change monitor 🟡` :896 (linked from `docs/ROADMAP.md:20` / `docs/en/ROADMAP.md:20`);
- picture alt texts :369 ("AdMng Watchdog – event details"), :379 ("PowerShell window – AD Manager's read commands");
- download section :3492-3531: the asset name `AdMng-<version>-win-x64.zip`, the CI artifact **AdMng-win-x64**, the old
  `AdMng-Watchdog-0.2.0-win-x64.zip` – identifiers (RN-D7); the program name around them changes;
- privacy policy :3671-3682 (heading "Privacy policy" stays – it is the Store's privacy URL candidate), footer `<sub>`;
- "Code signing policy" names SignPath Foundation (:3501, :3656-3660) – no product name, but SignPath must be told
  (owner action, section 3);
- badges (:13-15) carry only the repository path `DarienRahl/AD_MNG`, no product name.

### 1.10 User guides `docs/` and `docs/en/`

207 + 208 lines in 14 + 14 files, plus 5 + 5 wrapped names (`docs/ARCHITECTURE.md:50`, `DZIENNIKI-ZDARZEN.md:106`,
`POWERSHELL.md:345`, `ZASADY-GRUPY.md:168,721`; `docs/en/ARCHITECTURE.md:50`, `CORRESPONDENCE.md:700`,
`POWERSHELL.md:54,541`, `WATCHDOG.md:519`) and 13 + 13 lines with `AD_MNG` as the program's name. Largest:
`WATCHDOG-LINUX.md` 59 (EN 60), `WATCHDOG.md` 38 (EN 37), `POWERSHELL.md` 27 (EN 26), `KORESPONDENCJA.md` 26 /
`CORRESPONDENCE.md` 25, `ZASADY-GRUPY.md` 12 / `GROUP-POLICY.md` 14, `PILOTAZ.md` 10. Polish inflected forms: 91 in the
guides and 39 in `README.pl.md` (e.g. `POWERSHELL.md` 18 *AD Managera*, `WATCHDOG-LINUX.md` 14 *AD Managerze*).

- `AD_MNG` as the program's name: `ARCHITECTURE.md` :582, 586, 605, 615, 627 (EN :587, 591, 610, 620, 632), `WATCHDOG.md:9`
  "AD Manager (AD_MNG)" (both languages), and `RESEARCH.md` (H1 "Raport z badań – AD_MNG" and 6 more lines, the same in
  English) – RESEARCH is a dated report (13 October 2026), treated as history (RN-D13).
- Headings that carry a name: every guide's H1 ("Dzienniki zdarzeń w AD Managerze", "AD Manager – goals"…),
  `DZIENNIKI-ZDARZEN.md:129` / `EVENT-LOGS.md:128` "6. What AD Manager writes to disk", `ZASADY-GRUPY.md:796` /
  `GROUP-POLICY.md:798`, `KORESPONDENCJA.md:511` / `CORRESPONDENCE.md:523`, `PILOTAZ.md:154` / `PILOT.md:156`,
  `WATCHDOG.md:486` / `docs/en/WATCHDOG.md:489` "5.8 Messages to users (from AD Manager)" (linked from README :978 and
  README.pl :968), `WATCHDOG.md:584` / `:593` "6. The Watchdog tab in AD Manager", `WATCHDOG-LINUX.md:3366` / `:3431`
  "6. AD Manager". The 21 `Readiness.Doc.*` strings name chapters by number and title; none of those titles carries
  the product name (chapter 2.3 names the role groups, which stay), so they need no change.
- **GPO names the guides tell administrators to create and later address by name**: `'AdMng - WEF'`,
  `'AdMng - inspekcja DC'`, `'AdMng - ograniczenia konta Watchdog'` – 14 lines in each `WATCHDOG-LINUX.md`
  (`New-GPO -Name`, `Set-GPLink -Name`, `Set-GPRegistryValue -Name`, `Remove-GPO -Name`, the uninstall table). They exist
  in customers' domains; a renamed GPO in the guide would make the later `-Name` commands fail on existing installations.
  Identifiers – they stay (RN-D4).
- Examples the admin types: the sender `AD Watchdog <watchdog@contoso.com>` (`WATCHDOG.md:341`, `WATCHDOG-LINUX.md:90,3403`
  and the English lines) – example text, changes to `Sternik Watchdog <…>`. The guides keep the stored prefix
  `[AD Watchdog]` where they explain existing installations (RN-D10).
- The PowerShell guide's chapter 8 names the host for security teams (1.6) and chapter 11 quotes a guard message.

### 1.11 Design notes, ADRs, release notes

- `docs/dev`: 156 lines in 17 notes (`watchdog-linux-design.md` 37, `watchdog-spec.md` 32 – incl. 19 "AD Watchdog",
  `r1-powershell-window.md` 18, `u1c-u1d-…` 15, `k-computers-and-gpo.md` 12); the index `docs/dev/README.md:3` and
  `docs/dev/releasing.md:1,65,136` are living documents.
- ADRs: 63 lines in 0008, 0009, 0010 (both languages); ADR-0004 names "ManageEngine ADManager Plus".
- Release notes `v0.1.0`…`v0.17.0`: 219 lines; `NEXT.md` / `tools/release/NEXT.template.md`: the required heading
  `## AdMng Watchdog {{VERSION}}` (:23) and the update bullets (:29-30), the English summary hint (:45).

### 1.12 Repository files and tools

- `CLAUDE.md:1,17,27,29,41,83,107` (:1 and :17 use `AD_MNG` as the program's name, :41 is wrapped), `CONTRIBUTING.md:1`,
  `NOTICE:1` ("AD Manager (AD_MNG)"); `LICENSE` has no name.
- `tools/release/notes.py:33` (`REQUIRED_SECTIONS` holds "AdMng Watchdog"), `:101,103` (download table: "AD Manager –
  `AdMng.exe`…", "usługa AdMng Watchdog"), `:121` (finds the Watchdog section by its heading), `:2,144`;
  `tools/release/release.sh:2,16,107` (the Debian changelog line "Rebuilt for AD Manager <version>.");
  `tools/release/check_release.py` checks the draft's sections through `notes.py` (past notes are not checked).
- `.github/workflows/release.yml:500` (release title "AD Manager ${VERSION}", used by `gh release create` and also by
  `gh release edit` at :507 when the release already exists, e.g. a retried draft), `:550` (the **notes** job sets the
  same title again – it would rename an old release whose notes are corrected later), `:217` (log line), `:266` (reads
  the exe's `VersionInfo`), `:305-319` (asset names `AdMng-$version-win-x64.zip`, `AdMng-$version-<screenshot>.png` –
  identifiers); `ci.yml:150` (smoke step of the published app), `:173` (artifact `AdMng-win-x64`), `:176,179,185` (step
  names "Publish/Smoke test published AdMng Watchdog" – the Windows 0.2.0 build).
- `tools/icon/build-icon-set.py:2,858,1228,1325` – `:858` writes the header of the generated
  `src/AdMng.App/Controls/AppIcons.cs` ("Resource keys of the AD Manager icon set"), `:1228` the heading of the contact
  sheets `docs/assets/icons/preview-{light,dark}.png` (the PNGs show "AD Manager icon set"); `tools/icon/build-icon.sh:2`.
- `tools/testlab`: READMEs (`README(.pl).md:85,156,178,194-196`, `watchdog/README(.pl).md:3,5,46,48` – :46 "the Watchdog
  tab in AD_MNG", :48 the example subject "[AD Watchdog][WYSOKI] …", which comes from the default prefix because
  `configure-lab.sh` never sets `subjectPrefix`), script comments and log texts, lab data (`configure-lab.sh:79,85`
  instance name "AD Watchdog – laboratorium", sender).
- Tool descriptions that name the **repository** ("Documentation consistency checks of AD_MNG",
  `tools/docs/check_docs.py:309`; `check_release.py:162`; `tools/testlab/generate_ldif.py:2`, `setup-samba-dc.sh:2`) stay
  with the repository name (RN-Q4).

### 1.13 Packaging

| File | Today | Conffile? |
|---|---|---|
| `packaging/admng-watchdog/debian/control.in:11,14` | `Description: AdMng Watchdog - Active Directory change monitor`; "…is used by AD Manager." | no |
| `debian/control.in:4` (both packages) | `Maintainer: AD_MNG contributors <admng-watchdog@contoso.com>` – a placeholder address, shown by `apt show` (RN-Q11) | no |
| `debian/README.Debian:1`, `debian/copyright:2` (`Upstream-Name`) | AdMng Watchdog | no |
| `systemd/admng-watchdog.service:2`, `-keytab.service:2`, `-failed.service:5`, `admng-wec-rotate.service:2` | `Description=AdMng Watchdog - …` (shown by `systemctl status`; installed to `/usr/lib/systemd/system`) | no |
| `systemd/admng-watchdog-failed.service:10` | journald crit line "AdMng Watchdog zatrzymany – sprawdź systemctl status admng-watchdog" | no |
| `sysusers.d/admng-watchdog.conf:2` | GECOS "AdMng Watchdog" (sysusers never rewrites an existing user) | no |
| `bin/admng-watchdog:22,24,74`, `bin/admng-watchdog-functions:88` | "…in AD Manager" (fingerprint, secrets) | no |
| comments in `tmpfiles.d`, `bin/*` headers | AdMng Watchdog | no |
| `etc/ldap.conf:1` → `/etc/admng-watchdog/ldap.conf` | comment "AdMng Watchdog – private libldap configuration" | **yes** |
| `default/admng-wec-rotate:1` → `/etc/default/admng-wec-rotate` | comment "AdMng Watchdog – clean-up of the OpenWEC output files…" | **yes** |
| `packaging/admng-openwec/etc/openwec.conf.toml:1` → `/etc/openwec.conf.toml` | comment "OpenWEC configuration of AdMng Watchdog" | **yes** (of `admng-openwec`) |
| `packaging/admng-openwec/debian/control.in:13,15`, `README.Debian:1,4` (wrapped), `copyright:8`, `systemd/openwecd.service:5` | "…for AdMng Watchdog", `Description=OpenWEC Windows Event Collector (AdMng)` | no |
| man pages | none exist | – |

`debian/conffiles` of `admng-watchdog` lists `/etc/admng-watchdog/{appsettings.json,krb5.conf,ldap.conf,smb-client.conf}`
and `/etc/default/admng-wec-rotate`; administrators edit them (`SASL_SECPROPS`, `MAX_UNCONSUMED_*`). Any byte change of a
conffile an administrator has edited makes dpkg ask on upgrade; without `--force-conf*` a non-interactive upgrade fails
("EOF on stdin at conffile prompt") and `unattended-upgrades` skips the package. The three conffiles have not changed
since 0.17.0. See RN-D12.

### 1.14 Watchdog web and API

- API: routes `/api/v1/*`, headers `X-AdMng-Watchdog-Api`, `X-AdMng-Client` (`WatchdogRoutes.cs:7-8`), JSON carries the
  product name only through `StatusDto.InstanceName` (configured value). Stays.
- HTML event page `GET /events/{id}` (`EventPageEndpoint.cs`): its title is the e-mail subject, so it shows the
  configured `SubjectPrefix`; the 404 text names no product.
- Alert e-mail headers `X-AdMng-Severity`, `X-AdMng-Rule`, `X-AdMng-Event-Id` (`EmailAlertFormatter.cs:127-137`) – mail
  and transport rules may key on them. Stay.
- Windows 0.2.0 leftovers (compiled until removed, not shipped since 0.3.0): `Deploy/Install-AdMngWatchdog.ps1`,
  `Uninstall-…`, `Hosting/LoggingSetup.cs:19` event source "AdMng Watchdog", `appsettings.json:36` of the service project.
  Stay until removed.

### 1.15 Identifiers in files, headers, stores and other systems

Everything in this table stays (RN-D4); the "why" column is the reason a change would break something.

| Item | Where | Why it stays |
|---|---|---|
| Korespondencja journal header `AdMng.CorrespondenceJournal\t1` and DPAPI entropy `AdMng.CorrespondenceJournal` | `JournalEntry.cs:85`, `DpapiKeyProtector.cs:16` | **must stay** – a changed entropy makes the journal key unreadable |
| Watchdog Data Protection `ApplicationName = "AdMng.Watchdog"` | `Secrets/DataProtectionSetup.cs:19` | **must stay** – isolates the key ring; a change makes every stored channel secret unreadable |
| Watchdog secret purpose `"AdMng.Watchdog.Secrets.v1"` | `Secrets/SecretProtector.cs:16` | **must stay** – the stored secrets are protected under it |
| associated data `"AdMng.Watchdog.DataProtection|…"` of the key ring encryptor | `Secrets/SystemdCredentialXmlEncryptor.cs:64` | **must stay** – the encrypted key ring does not decrypt with other associated data |
| Content-ID domain `@admng` of inline images | `src/AdMng.Core/Messaging/Images/MessageImage.cs:17`, checked by the service (`UserMessageDtos.cs:23`) | contract between the desktop and the service: old and new versions must accept each other's messages |
| MAPI named properties `AdMngCampaign`, `AdMngKeys` on Sent Items | `src/AdMng.Outlook/OutlookMailBuilder.cs:40,43` | campaigns and votes are read back from messages already sent – renaming loses them |
| PSDrive `ADMNG` in exported scripts | `src/AdMng.Core/Batch/PowerShellExporter.cs:323` | scripts already exported and edited by operators |
| environment variables `ADMNG_UI_NO_WEBVIEW2` (shown in `Readiness.WebView2Disabled`), `ADMNG_WATCHDOG_CONFIG`, the prefix `ADMNG_WATCHDOG__` | `WebView2Host.cs:29`, `ConfigurationSetup.cs:17-18` | UI tests, lab scripts, systemd drop-ins (`Environment=ADMNG_WATCHDOG__…`) |
| GPO names `AdMng - WEF`, `AdMng - inspekcja DC`, `AdMng - ograniczenia konta Watchdog` | `WATCHDOG-LINUX.md` pair (1.10) | GPOs exist in customers' domains and are addressed by `-Name` |
| WEC subscription `admng-dc-security` | `WecSubscription.cs:19` | configured on the collector and seen by the DCs |
| GPO write leftovers `*.admng-*.tmp` | `GpoTransaction.cs:86` | the finding that cleans them up matches the infix, also for leftovers of older versions |
| GPO backup sidecar `admng.json` and its property `"admng"` (product version) | `GpmcBackupFormat.cs:30,309` | in backups operators keep; older versions read the property |
| Kerberos claim type `admng:sidSource` | `KerberosSidClaimsTransformation.cs:30` | internal to the service, but logged and tested; no reason to change |
| HTTP `User-Agent: AdMng-Watchdog/{version}` of the service | `HttpChannelSender.cs:19` | proxy allow-lists and webhook receivers may filter on it (RN-D2) |
| user messages `X-AdMng-Message: user-notification` | `AdMng.Mail/UserMimeMessageBuilder.cs:48`, `AdMng.Outlook/OutlookUserMessageTransport.cs:31` | mail rules |
| export formats `AdMng.Views`, `AdMng.Filters`, `AdMng.MessageTemplates`, `AdMng.CorrespondenceTemplates` (and the planned `AdMng.Settings`) | in files operators share | old and new versions read each other's files |
| clipboard formats `AdMng.DistinguishedNames`, `AdMng.ConnectionId`, `AdMng.RichMessageEditor`, `AdMng.HorizontalRule`; CF_HTML sentinels `admng-fragment-*` | runtime | exchanged between running versions |
| temp folders `AdMng-WebView2-*`, `AdMng-Outlook-*`, `admng-admx-*` | `%TEMP%` | stale clean-up matches the prefix |
| remote task name `AdMng-UserPolicyRefresh-*` | `RemoteCommands.cs:81` | clean-up on remote computers matches it |
| default save names `admng-problem-report-<time>.txt`, `admng-<time>.ps1` (PowerShell history) | `ProblemReportViewModel.cs:77`, `PowerShellHistoryViewModel.cs:80` | RN-D7: file names keep the identifier form |
| Watchdog: stored `InstanceName` / `SubjectPrefix`, config audit rows by "AdMng Watchdog" | database | stored values stay (RN-D10) |
| `X-Mailer`, footers, signatures | none set by the program; Message-IDs carry no name | – |

### 1.16 Reproducible commands

Run from the repository root. G1 reads whole files, so names split across lines are found; G2–G7 are line-based helpers.

```bash
# G1 – the proof: every old name outside history, whole files (wrapped names included), with file:line
python3 -I - <<'PY'
import fnmatch, re, subprocess
HIST = ["docs/releases/v*", "docs/adr/*", "docs/en/adr/*", "docs/dev/*", "packaging/*/debian/changelog"]
SEP = r"(?:[ \t]|\n[ \t]*(?:///?|#|>|\*|--)?[ \t]*)+"   # spaces, or a line break with a comment/quote marker
OLD = re.compile(rf"AD{SEP}Manager\w*|AdMng{SEP}Watchdog|AD{SEP}Watchdog|ADManager\b|\bAD_MNG\b")
files = [f for f in subprocess.run(["git", "ls-files"], capture_output=True, text=True).stdout.split("\n") if f]
hits, where = 0, set()
for f in files:
    if any(fnmatch.fnmatch(f, p) for p in HIST):
        continue
    try:
        text = open(f, encoding="utf-8").read()
    except (UnicodeDecodeError, OSError):
        continue
    for m in OLD.finditer(text):
        hits, _ = hits + 1, where.add(f)
        print(f"{f}:{text.count(chr(10), 0, m.start()) + 1}: {' '.join(m.group(0).split())}")
print(hits, "matches in", len(where), "files")
PY
# today: 1500 matches in 319 files (repository URLs and lab identifiers included)

OLD='AD Manager[a-ząćęłńóśźż]*|AdMng Watchdog|AD Watchdog|AD_MNG:|ADManager"'
HIST=(':!docs/releases/v*' ':!docs/adr' ':!docs/en/adr' ':!docs/dev' ':!packaging/*/debian/changelog')

# G2 – line totals by place (the numbers of 1.1), one place at a time (glob pathspecs: docs/*.md does not match docs/en)
git grep -cE "$OLD" -- . "${HIST[@]}" | awk -F: '{s+=$2; n++} END{print s" lines in "n" files"}'
git grep -cE "$OLD" -- ':(glob)docs/*.md'
git grep -cE "$OLD" -- ':(glob)docs/en/*.md'

# G3 – code strings vs comments in C# (the SQL comments of the migrations start with "--")
git grep -nE "$OLD" -- 'src/*.cs' 'tests/*.cs' | grep -vE '^[^:]+:[0-9]+:\s*(///|//|\*|--)'   # code
git grep -nE "$OLD" -- 'src/*.cs' 'tests/*.cs' | grep -E  '^[^:]+:[0-9]+:\s*(///|//|\*|--)'   # comments

# G4 – resx values by key (all three pairs)
python3 -I - <<'PY'
import glob, re, xml.etree.ElementTree as ET
old = re.compile(r"AD\s+Manager|AdMng\s+Watchdog|AD\s+Watchdog|AD_MNG")
for path in sorted(glob.glob("src/**/*.resx", recursive=True)):
    for data in ET.parse(path).getroot().iter("data"):
        value = data.findtext("value") or ""
        if old.search(value):
            print(f"{path}: {data.get('name')}: {' '.join(value.split())[:100]}")
PY
# prints 180 keys today: Strings 81 + 81, CommandStrings 2 + 2, NotificationStrings 7 + 7

# G5 – Polish inflected forms (22 in Strings.pl.resx, 91 in the guides, 39 in README.pl.md today)
git grep -ohE "AD Manager[a-ząćęłńóśźż]+" -- . "${HIST[@]}" | sort | uniq -c

# G6 – headings and the links that use their anchors
git grep -nE "^#{1,6} .*(AD Manager|AdMng Watchdog)" -- README.md README.pl.md ':(glob)docs/*.md' ':(glob)docs/en/*.md'
git grep -noE "\]\([^)]*#[^)]*(ad-manager|admng-watchdog)[^)]*\)" -- .

# G7 – repository URLs (for a later repository rename, RN-Q4)
git grep -c 'github.com/DarienRahl/AD_MNG' -- . ':!docs/releases'

# G8 – AD_MNG used as a name (not a URL, not the copyright holder, not a lab identifier)
git grep -nE '\bAD_MNG\b' -- . "${HIST[@]}" \
  | grep -vE 'github\.com/[^ )]*AD_MNG|shields\.io/[^ )]*AD_MNG|AD_MNG contributors|AD_MNG (integration tests|PowerShell engine lab)'

# G9 – the Microsoft snap-in title (RN-D5; not an old name, so G1 does not see it)
git grep -nE 'Active Directory Users and Computers|Użytkownicy i komputery usługi' -- src tests ':!*.resx'

# G10 – the conffiles are byte-identical to the last release (RN-D12; the tag is on the remote)
git fetch origin tag v0.17.0 --no-tags
git diff --quiet v0.17.0 -- packaging/admng-watchdog/etc packaging/admng-watchdog/default packaging/admng-openwec/etc \
  && echo "conffiles unchanged"
```

## 2. Decisions

**RN-D1 – Display names.** The program is **Sternik AD** in both languages; the service is **Sternik Watchdog**
(default, RN-Q1). Short forms in context stay as today: "Watchdog" for the tab, the menu item *Tools → Watchdog* and
"the Watchdog" in running text. "Sternik" alone is not used as a name, and "Sternik AD" is never abbreviated (no "SAD").
The PowerShell window is "the Sternik AD PowerShell window", its host "Sternik AD PowerShell". `AD_MNG` is the name of
the repository only, never of the program.

**RN-D2 – Identifier form of the new name, and user agents.** Where a name cannot have a space: `SternikAD` (the
desktop's user agent `SternikAD/1.0`, any future file or package names the Store note chooses); lower case with a
hyphen, `sternik-ad`, for URLs (a possible repository name, RN-Q4). No existing identifier is renamed to it (RN-D4).
The two user agents are treated differently on purpose:

- the desktop's template downloads `ADManager/1.0` → `SternikAD/1.0`: the requests go to Microsoft, Google and Mozilla
  download servers, which do not filter on it, and no customer system sees them except a web proxy that logs them;
- the service's Teams and webhook deliveries keep `AdMng-Watchdog/{version}`: they go to customers' proxies, Teams
  Workflows and SIEM webhook receivers, whose allow-lists and parsers may match the token. It is an identifier (like the
  package name it repeats).

**RN-D3 – Polish grammar.** "Sternik" is an ordinary Polish noun and is declined; "AD" never changes:

| Case | Form | Example |
|---|---|---|
| mianownik | Sternik AD | Sternik AD działa tylko w Windows. |
| dopełniacz | Sternika AD | do zamknięcia Sternika AD |
| celownik | Sternikowi AD | (rare) |
| biernik (personal noun, = dopełniacz) | Sternika AD | Uruchom Sternika AD bez „Uruchom jako administrator”. |
| narzędnik | Sternikiem AD | połączenie ze Sternikiem AD |
| miejscownik | **avoid** *w Sterniku AD* – write *w programie Sternik AD* | Dzienniki zdarzeń można czytać tylko w programie Sternik AD uruchomionym w Windows. |

"Sternik Watchdog" is not declined; the head noun carries the case: *usługa Sternik Watchdog, usługi Sternik Watchdog,
w usłudze Sternik Watchdog, przez usługę Sternik Watchdog* (as "AdMng Watchdog" today). Because of the 22 inflected forms
in `Strings.pl.resx`, 91 in the guides and 39 in `README.pl.md`, Polish texts are rewritten by reading, not by search and
replace, and the form *Sterniku AD* is rejected by the guard (RN-U10) and by the resx guard tests (RN-U2–U4).

**RN-D4 – What stays, and why.**

| Stays | Why |
|---|---|
| namespaces, project and assembly names `AdMng.*`, `AdMng.slnx`, resx key names (`Watchdog.Ui.OpenInAdMng`, `Email.InAdMng`), XAML element names, pack URIs `/AdMng;component/…` | not visible; renaming churns every file and every open branch |
| `AdMng.exe` | AppLocker/WDAC path and hash rules, firewall rules, pinned shortcuts, scripts, CI smoke steps, the Store package's alias (Store note D5) |
| `%APPDATA%\AdMng` and its file names (`AppPaths.FolderName`) | existing settings, profiles, saved views and the Korespondencja journal must keep working. Where the **Store edition** keeps its settings is not decided here: packaged apps get AppData file-system virtualization, and the Store note measures it first (its D14, F1) |
| the identifiers of 1.15: export formats, GPO sidecar, journal header and DPAPI entropy, Data Protection application name, secret purpose and associated data, Content-ID domain `@admng`, MAPI properties `AdMngCampaign`/`AdMngKeys`, PSDrive `ADMNG`, environment variables, clipboard formats, temp prefixes, task and WEC subscription names, the `*.admng-*.tmp` infix, the service's user agent | stored or exchanged data – a change breaks reading it or a system that matches it |
| PowerShell command names `…-Adm…` and type names `AdMng.*` | typed muscle memory, the guide, `Get-Member` output |
| Debian packages `admng-watchdog`, `admng-openwec`, system users, groups `admng-keytab`, systemd units, `/etc/admng-watchdog`, `/var/lib/admng-watchdog`, the `admng-watchdog` command and the journald identifier, `admng-watchdog-keytab` | apt upgrade path, monitoring, sudo rules, keytab permissions (renaming = a transitional package and migration of every path – out of scope) |
| **the conffiles, byte for byte** (`/etc/admng-watchdog/*`, `/etc/default/admng-wec-rotate`, `/etc/openwec.conf.toml`) – their comments keep "AdMng Watchdog" | an edited conffile whose packaged version changes makes dpkg ask on upgrade; non-interactive upgrades fail, `unattended-upgrades` skips the package (RN-D12) |
| service account `ADMNG-WD$`, recommended role groups `AdMng-Watchdog-Admins/-Viewers`, the GPO names `AdMng - WEF`, `AdMng - inspekcja DC`, `AdMng - ograniczenia konta Watchdog`, example host `admng-wd.contoso.com` | objects in customers' directories, configured by SID or addressed by name |
| API routes, `X-AdMng-*` headers (API and mail) | API compatibility between versions; mail and transport rules |
| repository name `AD_MNG`, the Company/Copyright holder "AD_MNG contributors", tool descriptions that name the repository, the lab OU descriptions | until the owner decides on the repository (RN-Q4); the lab clean-up finds old runs by their description |
| `docs/releases/v*.md`, ADRs 0001–0010, design notes, `docs/RESEARCH.md` pair, old Debian changelog entries, the SQL comments of the applied migrations, titles of published GitHub releases | history stays as written |
| release asset names and default save names (RN-D7) | download links, scripts, support instructions |
| Windows 0.2.0 hosting leftovers (1.14) | removed later with the Windows code; not shipped |

**RN-D5 – Window titles name the product.** `App.Title` becomes "Sternik AD" in both languages (the key stays), so the
main window reads `contoso.com – CONTOSO\anna – Sternik AD`, the window without a connection "Sternik AD", the connection
window "New connection – Sternik AD" and the start-up failure box caption "Sternik AD". Reason: today the title is the
name of Microsoft's snap-in ("Active Directory Users and Computers"), which hides the product in Alt+Tab, the taskbar
and screenshots and can be read as passing for the snap-in – not acceptable for a Store listing (Store note D29).
`App.ShortTitle` and `App.Title` then hold the same value; merging the keys is not part of the rename. The seven test
assertions and the doc comment of 1.8 change with it (G9 is empty afterwards).

**RN-D6 – Assembly attributes.** `Directory.Build.props` keeps one `<Product>` for every assembly, now "Sternik AD";
the projects whose output ships only in the Debian package – `src/AdMng.Watchdog.Service`, `src/AdMng.Watchdog.Keytab`
and `src/AdMng.Watchdog.Core` – set `<Product>Sternik Watchdog</Product>` in their csproj (the shared
`Watchdog.Contracts` and `Watchdog.Client` ship in both and keep the default). `src/AdMng.App/AdMng.App.csproj` sets
`<AssemblyTitle>Sternik AD</AssemblyTitle>` (Task Manager and Explorer show "Sternik AD" for `AdMng.exe`). `Company`
and `Copyright` stay "AD_MNG" / "AD_MNG contributors" until RN-Q4. Done before the first signed release, so AppLocker
publisher rules made from signed files name the final product. The check is permanent: the CI smoke step
(`ci.yml:150`) and the release step (`release.yml:266`) assert `VersionInfo.ProductName` and `FileDescription` are
"Sternik AD" and fail otherwise.

**RN-D7 – File names keep the identifier form.** The zip keeps the pattern **`AdMng-<version>-win-x64.zip`** (and the
screenshots `AdMng-<version>-NN-*.png`, the CI artifact `AdMng-win-x64`): the file names the program inside it
(`AdMng.exe`), like the `.deb` files name their packages, and existing download scripts keep working. A second, renamed
copy of the zip is not published (double size, two checksums for one build, confusion). The same rule for the names
the program proposes in a save dialog: the existing `admng-problem-report-<time>.txt` and `admng-<time>.ps1` stay
(support instructions and scripts look for them), and a new default name that needs a program prefix uses `AdMng-`, as
the settings export of `v5-settings.md` (`AdMng-settings-<date>.json`) already does; the other default names name their
content (`session-log-…`, `gpo-comparison.csv`) and are not affected. The download table, the release title and the
README call the program "Sternik AD". The future **MSIX** has no history to protect: its display name is "Sternik AD";
identity name, file name and publisher are decided in `microsoft-store.md` (which keeps the `AdMng-` prefix too, its D10).

**RN-D8 – Release titles.** New releases are titled "Sternik AD X.Y.Z" (`release.yml:500`). A title is set only when a
release is **created**: the `gh release edit` of an existing release (`release.yml:507`, a retried draft) and the
**notes** job (`release.yml:550`) stop passing `--title`, so re-running the workflow for an old tag or correcting the
notes of an old release does not rename it. Published releases keep their titles "AD Manager X.Y.Z".

**RN-D9 – Transition text.** Exact wording: EN "Sternik AD (formerly AD Manager)", PL "Sternik AD (dawniej AD
Manager)"; for the service "Sternik Watchdog (formerly AdMng Watchdog)" / "Sternik Watchdog (dawniej AdMng Watchdog)".

| Where | What | How long |
|---|---|---|
| README pair, the tagline under the banner | "**Sternik AD** (formerly AD Manager) – a fast, modern successor…" | until 1.0.0, not before 2027-03-01 |
| README pair, end of "Download and run" | one sentence: "Sternik AD was called AD Manager up to version 0.17.0, and Sternik Watchdog was AdMng Watchdog." / "Do wersji 0.17.0 Sternik AD nazywał się AD Manager, a Sternik Watchdog – AdMng Watchdog." | permanent (findability) |
| About dialog (`Ui.AboutText`) | last line "Formerly AD Manager." / "Dawniej AD Manager." | until 1.0.0 |
| first paragraph of `WATCHDOG.md`, `WATCHDOG-LINUX.md` (both languages) | the service transition text | until 1.0.0 |
| `WATCHDOG-LINUX.md` pair, a short paragraph | "names of files, packages, GPOs and the account are kept from the earlier name" (`admng-…`, `AdMng - WEF`, `ADMNG-WD$`) | permanent |
| `WATCHDOG.md` pair, notifications chapter | existing installations keep the stored prefix `[AD Watchdog]` and instance name (RN-D10) | permanent |
| `POWERSHELL.md` pair, chapter 8 | the host name in event 4103 is "Sternik AD PowerShell", "AD Manager PowerShell" before 0.18.0 (RN-D15) | until 1.0.0 |
| `debian/control` long description | last line " Formerly AdMng Watchdog." (`apt search` finds both names) | until 1.0.0 |
| release notes 0.18.0 | intro, bullets and English summary (3.2) | as written (history) |
| `docs/dev/README.md` | "Notes written before 0.18.0 call the program AD Manager and the service AdMng Watchdog." | permanent |
| GitHub repository description (owner, in Settings) | "Sternik AD (formerly AD Manager) – …" | until 1.0.0 |
| Microsoft Store listing | **no** old name (RN-R5) | – |

Every one of these lines is an entry of the guard's allow file (RN-U10); marker words in the text are not used, so the
wording can be natural ("nazywał się", "is now called", a quoted `[AD Watchdog]`). When the transition ends, its
entries are deleted with the lines – the guard fails on an entry that matches nothing.

**Owner decision 2026-12-08.** The release that carries the rename is **1.0.0** – there is no 0.18.0, so every "0.18.0"
of this note reads 1.0.0 – and nothing a user sees in 1.0.0 names the program or the service by an earlier name: the
README pair, the user guides `docs/*.md` and `docs/en/*.md` (not the ADRs), the strings, the packaging texts, `NOTICE`,
the release notes `NEXT.md` and the Debian changelog lines. The transition no longer runs until 1.0.0 and 2027-03-01;
it ends before 1.0.0: the tagline of the README pair, the About text's last line, the first paragraphs of the
`WATCHDOG.md` and `WATCHDOG-LINUX.md` pairs, the old host name in chapter 8 of the `POWERSHELL.md` pair, the last line
of `debian/control` (with its assertions in `test-deb-install.sh` and `PackagingFilesTests`) and the transition part of
`NOTICE` go, and so do two lines this table meant to keep: the README sentence at the end of "Download and run" and the
"names kept" paragraph of `WATCHDOG-LINUX.md`, which both now state the identifiers (`AdMng.exe`,
`AdMng-<version>-win-x64.zip`, `admng-…`, `ADMNG-WD$`, the GPO names) without an earlier name. The `NEXT.md` text of 3.2
is rewritten in the same way (a section on the names in windows, events and packages; the English summary's practical
sentences). What an installation stored stays a fact an administrator needs and is stated as a stored value, not as the
program's earlier name: the subject prefix `[AD Watchdog]` and the instance name (the `WATCHDOG.md` pair's 5.9 and
`NEXT.md`, "configured before version 1.0.0"), the configuration history's entries written before the update, the system
user's description and the user agent `AdMng-Watchdog/<version>`; the first comment lines of the three conffiles stay
byte for byte as well (RN-D12), since a changed conffile makes an upgrade ask on every server whose administrator edited
it. History keeps the old names: the release notes `docs/releases/v*.md`, ADRs 0001–0010 (ADR-0011 gets a dated line),
the design notes, the old changelog entries, and `docs/dev/README.md` keeps its line, now "Notes written before 1.0.0
…". The explicit old anchors of RN-D13 all spell an old name (`admng-watchdog-…`, `ad-manager-…`, `…-z-ad-managera`) and
go with the transition; no link of the repository outside the release notes of 0.4.0 and 0.6.0 used them, and those link
the files of their own tags. The owner changes the GitHub repository description.

**RN-D10 – Watchdog: stored configuration is not migrated.** The defaults become `InstanceName = "Sternik Watchdog"` and
`SubjectPrefix = "[Sternik Watchdog]"` (records, `NotificationContext` and `StartupChecks` fallbacks). Installations
that saved a configuration keep "AD Watchdog" / "[AD Watchdog]" until an administrator changes them – a silent new
subject would break Outlook/Exchange rules and monitoring that match "[AD Watchdog]". Changing them needs either the
API or the small fields of RN-U5 (RN-Q3). Texts of notifications that do not come from the configuration are built
from it where they name the installation, so an existing installation does not mix two names:

- the Teams fallback text uses `context.InstanceName` instead of the literal "AD Watchdog" – a phone preview matches the
  installation's own e-mails;
- `Card.TestTitle` becomes "{0} – test message" / "{0} – wiadomość testowa" and `Kind.Test.Sentence` "This is a test
  message of {0}." / "To jest wiadomość testowa usługi {0}.", both with the instance name – so the test webhook's
  `message`, which SIEM receivers see, follows the configured name too;
- `Card.OpenInWatchdog` becomes "Open in the browser" / "Otwórz w przeglądarce" (the same words as the e-mail link row;
  the button opens the HTML event page);
- `Email.InAdMng(List)` becomes "In Sternik AD: Tools → Watchdog → event no. {0}" / "W programie Sternik AD: Narzędzia
  → Watchdog → zdarzenie nr {0}" (it names the desktop program, not the installation);
- `Email.ServiceStopped` and `Subject.ServiceStopped` (unused, the planned texts of design 12.1) name "Sternik Watchdog"
  in step with the journald line of RN-D11;
- `ConfigurationMigration.MigrationAccount` becomes "Sternik Watchdog" (new audit rows only; old rows keep their text).

**RN-D11 – Watchdog logs.** journald texts follow the name: "Sternik Watchdog {Version} started…", the start-up failure
line and the crit line of `admng-watchdog-failed.service` ("Sternik Watchdog zatrzymany – sprawdź systemctl status
admng-watchdog"). The identifier `admng-watchdog`, the priority `crit` and the event ids stay – the release notes tell
operators to match on those, not on the text.

**RN-D12 – Debian texts change, names and conffiles stay.** `admng-watchdog`: `Description: Sternik Watchdog - Active
Directory change monitor`, "…used by Sternik AD", transition line (RN-D9), `Upstream-Name`, `README.Debian`, the four
unit `Description=` lines, the GECOS in `sysusers.d` (new installations only; existing users keep "AdMng Watchdog" –
harmless), wrapper messages, comments of files that are not conffiles. **The conffiles stay byte-identical**:
`etc/ldap.conf:1` and `default/admng-wec-rotate:1` keep their comment "AdMng Watchdog", and so does
`packaging/admng-openwec/etc/openwec.conf.toml:1` when `admng-openwec` is rebuilt (RN-Q9) – a comment is not worth a
conffile question on every server whose administrator edited the file (1.13). The three lines are allow-file entries,
G10 is part of RN-U4's check, and `PackagingFilesTests` gets a permanent test that the conffiles' SHA-256 equal a list
in the test, so changing a conffile is always a deliberate act with a release-note line. `release.sh` writes "Rebuilt
for Sternik AD <version>." from now on; old changelog entries stay. `admng-openwec` texts wait for its next rebuild with
a new Debian revision (RN-Q9): changing its description under the same version would publish two different packages
with one version.

**RN-D13 – Documents.** Updated: README pair, all user guides in `docs/` and `docs/en/` except `RESEARCH.md`,
`docs/assets` (banners, icon set README), the testlab READMEs, `CLAUDE.md`, `CONTRIBUTING.md`, `NOTICE` ("Sternik AD
(formerly AD Manager), repository AD_MNG"), `docs/dev/README.md`, `docs/dev/releasing.md`. Kept as written: design
notes, ADRs 0001–0010, release notes, and the `RESEARCH.md` pair – a research report dated 13 October 2026 that compares
"AD_MNG" with other products; it gets one sentence under its date table, "Written before the program was named Sternik
AD; AD_MNG here is the program." / "Napisany przed nadaniem nazwy Sternik AD; AD_MNG to tu program." (an allow-file
entry; the file itself is a path entry). New: **ADR-0011** pair (`docs/adr/0011-nazwa-produktu-sternik-ad.md`,
`docs/en/adr/0011-product-name-sternik-ad.md`) recording RN-D1 to RN-D4 – future agents read ADRs and `CLAUDE.md`, not
this scope note. Renamed headings keep their old anchors as explicit `<a id="…"></a>` until 1.0.0 (check_docs knows
explicit anchors), for: README "AdMng Watchdog – change monitoring", "AD Manager vs. ADUC", "AdMng Watchdog – AD change
monitor"; `WATCHDOG.md` 5.8 and 6; `WATCHDOG-LINUX.md` 6 (both languages). Headings that outside pages are likely to
link ("Privacy policy", "Code signing policy", "Download and run") do not change.

**RN-D14 – Self-references inside the program.** Where the program names itself inside its own window and the name
adds nothing, the text drops it instead of swapping it: `Watchdog.Ui.OpenInAdMng` "Show in AD Manager" (a button in the
program's own Watchdog tab) becomes **"Show object" / "Pokaż obiekt"** (RN-Q7) – not "Show in the tree", because a
deleted object opens the AD Recycle Bin (`Watchdog.Ui.OpenInAdMngHint`). `WatchdogViewTests.cs:408` and
`WatchdogLocalizationTests.cs:158-159` follow. Messages that explain a limit of the program ("…runs on Windows only",
"…does not read these files") keep the name.

**RN-D15 – PowerShell window.** `$Host.Name` and the raw UI title become "Sternik AD PowerShell", the guard messages
"…in the Sternik AD PowerShell window…". No saved script can depend on `$Host.Name` (the window runs no script files
and loads no profile), but **security monitoring can**: the engine writes the host name into the "Host Name" field of
module logging event 4103, and the guide tells security teams that these events name "AD Manager PowerShell". SIEM
queries and detections keyed on that value stop matching. Mitigation: a release-note bullet addressed to security teams
(3.2), and chapter 8 of both `POWERSHELL.md` guides names both values until 1.0.0 (RN-D9). "Host Application"
(`AdMng.exe` with its arguments) and transcripts do not change.

**RN-D16 – One release, guarded.** All units land before the next release is cut (0.18.0); no release ships half
renamed. RN-U10 adds a permanent check so the old names do not come back (agents copy wording from nearby text).

**RN-D17 – Code comments and test names.** Comments, XML docs and test method names that name the product are swept in
a separate, mechanical last unit (RN-U11, recommended): leaving ~190 comment lines with "AD Manager" invites new
user-visible text in the old name, and the five test names appear in CI reports. The SQL comments of the applied
migrations `Migration0001`–`0007` are not swept – they are applied scripts, i.e. history (no checksum is kept, so a
change would be harmless at run time, but pointless).

## 3. Units

| Unit | Content | Size | Depends on |
|---|---|---|---|
| RN-U1 | rule and record: ADR-0011 pair, `CLAUDE.md` naming bullet, `docs/dev/README.md` line, `CONTRIBUTING.md` title | S – docs ~150 lines | owner's answers to RN-Q1, RN-Q2 |
| RN-U2 | desktop strings, title, attributes, exe metadata checks | M – ~350 lines; ~40 test files | RN-U1 |
| RN-U3 | PowerShell window engine + the guide lines that quote it | S – ~80 lines | RN-U1 |
| RN-U4 | Watchdog service texts and packaging (conffiles untouched) | M – ~200 lines | RN-U1 |
| RN-U5 | (optional) Watchdog tab: instance name and subject prefix fields | M – ~200 lines | RN-U4, RN-Q3 |
| RN-U6 | README pair, banners, icon set, testlab READMEs, `NOTICE` | M – ~300 lines (217 + 12 wrapped + 16 `AD_MNG`) | RN-U2–U4 |
| RN-U7 | user guides PL and EN | L – ~440 lines in 28 files (415 + 10 wrapped + 10 `AD_MNG` lines of `ARCHITECTURE.md`), 91 Polish inflections | RN-U2–U4 |
| RN-U8 | release tooling and workflows, `NEXT.md` heading | S – ~40 lines | RN-U2 (paragraph in NEXT.md) |
| RN-U9 | README pictures | S – one CI run | RN-U2, RN-U3 on the branch |
| RN-U10 | names guard, allow file and the final proof | S–M – ~150 lines of check + ~60 allow entries | all above |
| RN-U11 | (recommended) comment and test-name sweep | M mechanical – ~190 lines in ~135 files + 3 wrapped + 5 test names | RN-U10 (then tighten the guard) |

### 3.1 Unit details and checks

Every unit ends with `dotnet build AdMng.slnx` at **0 warnings**, `tools/release/release.sh check` (versions, notes
draft, Polish/English pairs, links and anchors, resx key parity) and a push with green CI (Linux and Windows jobs). Every
unit that rewrites Polish text lists in its commit message the inflected forms it rewrote (G5 before and after), and a
second reader goes over exactly those spots – 22 in `Strings.pl.resx` (RN-U2), 39 in `README.pl.md` (RN-U6), 91 in the
guides (RN-U7).

**RN-U1 – Rule and record.** ADR-0011 pair (status, context, decision RN-D1–D4, consequences). `CLAUDE.md`: first line
"Sternik AD – developer notes", the program named "Sternik AD" in rule 1 (today "AD_MNG (App, Presentation, …)"), a
"Naming" bullet under Conventions (display names, identifier form, what stays, the Polish declension table in short, "AD_MNG is
the repository, never the program"), "AdMng Watchdog" → "Sternik Watchdog" in rules 1–2 and the layout table (incl. the
wrapped name at :41). *Check:* check_docs (ADR pair by number, links).
*As built:* ADR-0011 pair (`docs/adr/0011-nazwa-produktu-sternik-ad.md`, `docs/en/adr/0011-product-name-sternik-ad.md`:
status with the owner's answers, context, decisions 1–4 = RN-D1–D4 with RN-D5's title in decision 1, consequences,
alternatives; the identifier table also lists what the settings renewal built – `AdMng.Settings`,
`AdMng-settings-<date>.json`). `CLAUDE.md`: title, rule 1 (the program, the service host and "Sternik AD's user
messages"), rule 2 (the name that was wrapped is on one line, :42; rules 1 and 2 rewrapped to 120 columns), the layout
row of `Watchdog.Contracts` (:84), the comment of the Watchdog test commands (:108), and a *Naming* bullet under
Conventions (:165); the inventory's line numbers of `CLAUDE.md` had moved by one (the `SETTINGS.md` pair line of the
settings renewal). `docs/dev/README.md`: the intro names Sternik AD and Sternik Watchdog, the permanent RN-D9 line with
a link to ADR-0011, the rows of this note and of the Watchdog specification without old names. `CONTRIBUTING.md`: the
title and a short *Names* bullet that points to `CLAUDE.md` and the ADR. Left in these files on purpose, entries of
RN-U10's allow file: the naming bullet of `CLAUDE.md` (it names the old names as history and the rejected form
*w Sterniku AD*), the RN-D9 line of `docs/dev/README.md`; the ADR pair is history (`docs/adr/*`, `docs/en/adr/*`) and
quotes both too.

**RN-U2 – Desktop strings, title and attributes.** 81 keys × 2 in `Strings(.pl).resx` (RN-D3 by reading; RN-D5
`App.Title`; RN-D9 About line; RN-D14 button); code strings of 1.5 (transport label, script headers, task description,
user agent `SternikAD/1.0`, issue defaults, format exceptions, smoke message); `Directory.Build.props` Product, the
Watchdog projects' Product, App `AssemblyTitle` (RN-D6). Tests: the ADUC-title assertions of 1.8 (G9), Presentation.Tests
(31 files with an old name), Core.Tests (`PowerShellExporterTests.cs:98`), UI tests of 1.8;
`WatchdogLocalizationTests.Texts_NameTheProductAsAdManager` becomes a guard test over both `Strings` files: no value
contains an old name (the whole-value form of G1's pattern, so a wrapped name is caught too) or *Sterniku AD*, except
`Ui.AboutText`'s transition line. Exe metadata: the smoke step of `ci.yml:150` and the step of `release.yml:266` assert
`ProductName` and `FileDescription` "Sternik AD" (RN-D6). Adds the rename paragraph to `NEXT.md` (3.2). *Check:* Core,
Presentation, Remote tests on Linux; Windows CI: `AdMng.App.UiTests` (`ADMNG_UI_TESTS=1`, titles in `MainWindowTests`,
`WatchdogViewTests`), the published `AdMng.exe --smoke-test` and the new metadata assertion; G9 prints nothing.
*As built:* `Strings(.pl).resx` 85 keys × 2: the 83 with an old name (the inventory's 81 and two texts of the settings
window built since – the Watchdog category line of `v5-settings.md` 4.10, `Settings.Category.watchdog.Description`, and
`Settings.Card.messages.transport.Description`), `App.Title` and `Ui.AboutText` (the RN-D9 line at its end). Polish by
reading: of the 19 *AD Managera*, 18 → *Sternika AD* (two of them as *ze Sternika AD*) and 1 → *programu* (below); 2 *AD
Managerze* → *w programie Sternik AD*, 1 *AD Managerowi* → *Sternikowi AD*, an undeclined *AD Manager* in an oblique
case → *Sternika AD* or *w programie Sternik AD*; "Sternik Watchdog" outside the nominative gets its head noun (*usługi,
w usłudze, przez usługę, z usługą Sternik Watchdog*). `Settings.WindowBackgroundHint` says "the program" / "programu"
like `Settings.RestartNote` (D19 of the settings note: settings texts do not name the product). Code strings of 1.5 (the
format exceptions with "a Sternik AD … file"), the user agent `SternikAD/1.0`; `Product` "Sternik AD" in
`Directory.Build.props`, "Sternik Watchdog" in the csproj of `Watchdog.Service`, `.Keytab` and `.Core`, `AssemblyTitle`
"Sternik AD" in the App's. The guard is `tests/AdMng.Presentation.Tests/Localization/ProductNameTests.cs` (G1's
whole-value pattern except the RN-D9 line, the allowed forms of the new names per language – which rejects *Sterniku AD*
and a declined "Sternik Watchdog" –, the two titles, the assemblies' attributes); `Texts_NameTheProductAsAdManager`
became `WatchdogLocalizationTests.OpenInAdMng_NamesTheObject_NotTheProgram`, so RN-U11 renames four test names, not
five. Also: `Watchdog.Service.Tests/Hosting/ProductNameTests.cs` (the three service projects, the two shared ones keep
"Sternik AD"), `HostTests.The_program_file_names_the_product` (Windows), the remote task's description in
`RemoteCommandsTests` and the remote script header in `RemoteComputerViewModelTests`; `SettingsCatalogTests` keeps the
settings cards free of the product's name in any case. Exe metadata: the smoke step of `ci.yml` and the smoke step of
`release.yml` fail unless `ProductName` and `FileDescription` are "Sternik AD". `NEXT.md`: the section *Nowa nazwa:
Sternik AD* with the paragraph and the window bullet of 3.2 (also Task Manager and the file properties), and two more
bullets – the *Pokaż obiekt* button and the user agent. G9 prints nothing; G4 finds in `Strings` only `Ui.AboutText`.
Left for their units: the screenshot caption in `ScreenshotTestsPowerShell.cs` (RN-U3), comments and XAML comments
(RN-U11), the README pair and guides that quote the old texts, e.g. *Pokaż w AD Manager* (RN-U6, RN-U7).
*Review, round 1:* the Polish transport line and send confirmation of the message window put "Sternik Watchdog (host)",
the transport's language-neutral description, straight after *przez*; they read *Wysyłka przez usługę Sternik Watchdog
(…)* and *Wysłać wiadomości (…) przez usługę Sternik Watchdog (…)* now (`UserMessages.ViaWatchdog` and the new
`UserMessages.WatchdogDescription`, "{0}" in English; a composer test in both languages), and `ProductNameTests` rejects
a Polish preposition right before "Sternik Watchdog"; `MainWindow_FollowsThemeAndLanguageSwitchesAtRuntime` reads the
View menu's *Theme* item before and after the switch, since the title is the same in both languages; the seven comments
that quoted *Pokaż w AD Manager* say *Pokaż obiekt*; `Readiness.RemedyDefaultGpos` names the command *Restore from
Backup…* / *Przywróć z kopii zapasowej…* instead of “Kopie zapasowe”, which the English text quoted in Polish;
`UserMessages.TransportHint` reads *…przez usługę Sternik Watchdog, jeśli obsługuje wysyłkę, …*, and the *Pokaż obiekt*
bullet of `NEXT.md` says where the button opens the object and that it needs a connection to its domain.

**RN-U3 – PowerShell window.** `CommandStrings(.pl).resx` 2 × 2, the 20 guard and host messages, `$Host.Name`, raw UI
title, help XML, thread names; the `POWERSHELL.md` pair: chapter 8 names both host names (RN-D15), chapter 11 quotes the
new message. Guard test in PowerShell.Tests over `CommandStrings`. Adds the security-team bullet to `NEXT.md` (3.2).
*Check:* `dotnet test tests/AdMng.PowerShell.Tests` on Linux and Windows CI (`HostRoutingTests` `$Host.Name`,
`CommandCatalogTests`, `WindowCommandsTests`, `CommandHelpTests`), smoke test (`SmokeTest.PowerShell`).
*As built:* `CommandStrings(.pl).resx` 2 × 2: `Context.Missing` "…only in a Sternik AD PowerShell window…" / "…w oknie
PowerShell programu Sternik AD…", `Search.Secret` keeps the program's name (a limit of the program, RN-D14); the 20
guard and host messages say "…the Sternik AD PowerShell window…", `$Host.Name` and the raw UI title are "Sternik AD
PowerShell", the three thread names follow, the help of `Get-AdmVersion` says "Shows the versions of Sternik AD…" and
"…tells which version of Sternik AD and of the PowerShell engine this window runs…" (and its file's comment), and the
captions of screenshot 44 say *polecenia odczytu Sternika AD* / *Sternik AD's read commands*. Polish by reading: 1
*AD Managera* → *programu Sternik AD* (`Context.Missing`), 1 → *Sternika AD* (the caption), the nominative *AD Manager*
of `Search.Secret` → *Sternik AD*. The guard is `tests/AdMng.PowerShell.Tests/ProductNameTests.cs`: both
`CommandStrings` files (G1's whole-value pattern, the allowed forms of RN-D3, the two texts that keep the name),
`$Host.Name` and the title, 18 refusals the engine shows on Linux (every guard, the description of
`$PSModuleAutoLoadingPreference`, the host's refusal of a nested prompt, a single key and a credential prompt – each
names "the Sternik AD PowerShell window"), the help file and `Get-Help Get-AdmVersion`, and a scan of every string
literal in `src/AdMng.PowerShell` (the thread names, the script file message the engine shows on Windows only, the
replacement commands' message outside a session of the window; comments are RN-U11's) with a test of the scan itself;
`HostRoutingTests`, `CommandCatalogTests` and `WindowCommandsTests` follow. The guide pair, only the lines that quote
the engine: chapter 8 gives *Sternik AD PowerShell* as the *Host Name* of event 4103, *AD Manager PowerShell* up to
version 0.17.0 (the RN-D9 line, until 1.0.0; "up to version 0.17.0" like the README sentence of RN-D9, where its table
says "before 0.18.0"), and `AdMng.exe` as its *Host Application*; chapter 11 quotes *… is not available in the
Sternik AD PowerShell window*. The rest of both guides – the title and the running text that names the program, in
chapters 8 and 11 too – is RN-U7's (read with the whole guide). `NEXT.md`: the security bullet of 3.2. Done before: the
smoke test's message (1.5, RN-U2); left: the engine's comments (`AdmCmdlet`, `PowerShellSession`,
`PowerShellEngineConsumer.props`, …) for RN-U11. Entries for RN-U10's allow file: that chapter 8 line of both guides,
and the old names the guard itself holds (its doc comments and the strings its scan test plants).

**RN-U4 – Watchdog and packaging.** `NotificationStrings(.pl).resx` 7 × 2 (RN-D10, the two test texts with the instance
name), defaults and fallbacks, Teams fallback through `InstanceName`, `MigrationAccount`, journald texts (RN-D11);
packaging texts of 1.13 except the conffiles (RN-D12), the failed-unit line together with `Email.ServiceStopped`;
Product of the Watchdog projects if not done in RN-U2; `release.sh` changelog line. The conffile hash test in
`Service.Tests/Hosting/PackagingFilesTests.cs`. Tests: Watchdog.Core.Tests (`NotificationStringsTests:167`,
`DefaultConfigurationFactoryTests`, card fallback and test-card tests, webhook test payload), Service.Tests
(`PackagingFilesTests:97` GECOS), IntegrationTests (`ServiceEndToEndTests:99` – the lab test configures its own prefix or
asserts the new default). Tests that used the default prefix only by accident pin "[AD Watchdog]" in their sample
configuration – it is what real installations keep. Guard test over `NotificationStrings`. Lab: `configure-lab.sh`
**pins** `.notifications.subjectPrefix = "[AD Watchdog]"` next to its instance name "AD Watchdog – laboratorium", so the
lab runs the path of an existing installation (stored values kept) and the example subject in
`tools/testlab/watchdog/README(.pl).md:48` stays true; the end-to-end test covers the new default. Adds the Watchdog
bullets to `NEXT.md` (3.2). *Check:* `dotnet test` of Watchdog.Core.Tests and Watchdog.Service.Tests; G10 ("conffiles
unchanged"); CI `.deb` build, lintian and the install test on Debian 12 and 13 (`test-deb-install.sh`, plain
containers without systemd), which gains three assertions: `dpkg-query -W -f='${Description}' admng-watchdog` starts with
"Sternik Watchdog", `grep '^Description=Sternik Watchdog' /usr/lib/systemd/system/admng-*.service` matches the four
units, and `getent passwd admng-watchdog` has the GECOS "Sternik Watchdog" (a fresh install); the lab scenario
(`run-watchdog-lab.sh --reset --background && configure-lab.sh --test && lab-scenario.sh --verify`) with Mailpit
subjects still "[AD Watchdog]…".
*As built:* `NotificationStrings(.pl).resx` 7 × 2 – `Card.OpenInWatchdog` "Open in the browser" / "Otwórz w
przeglądarce" (the words of `Email.OpenInBrowser`), `Card.TestTitle` "{0} – test message" / "{0} – wiadomość testowa"
(the test card and the test webhook's `message` and title format it with the instance name), `Kind.Test.Sentence` "This
is a test message of {0}." / "To jest wiadomość testowa usługi {0}." (its {0} was already the object's name, which for
the nameless service object is the instance name), `Email.InAdMng(List)` "In Sternik AD: Tools → Watchdog…" / "W
programie Sternik AD: Narzędzia → Watchdog…", `Email.ServiceStopped` and `Subject.ServiceStopped` "Sternik Watchdog
stopped…" / "Sternik Watchdog zatrzymany…". Polish by reading: the file held no declined form of an old name (G5 finds
none before or after); the seven Polish values used the undeclined "AD Watchdog" after *w*, as a genitive and after
*usługi*, the repository's name after *W* and the nominative *AdMng Watchdog zatrzymany* – they read *Otwórz w
przeglądarce*, *{0} – wiadomość testowa*, *usługi {0}*, *W programie Sternik AD* and *Sternik Watchdog zatrzymany*.
Code: the defaults `InstanceName = "Sternik Watchdog"` and `SubjectPrefix = "[Sternik Watchdog]"`, the fallbacks of
`NotificationContext` and `StartupChecks`, the Teams fallback text `<instance>: …` of the alert, burst, follow-up and
digest cards (`TeamsAlertCardFormatter.Fallback` takes the context), the test card whose fallback text is its title and
whose header has no second line with the bare instance name, `MigrationAccount` "Sternik Watchdog", the journal lines
"Sternik Watchdog {Version} started (instance …)." and "Sternik Watchdog: the service could not be configured…"; the
Windows 0.2.0 event source (`LoggingSetup.EventLogSource`, the project's `appsettings.json`, the deploy scripts) stays
(1.14). Packaging, `admng-watchdog` only (RN-Q9): `Description:` and "…used by Sternik AD." with the last paragraph
`Formerly AdMng Watchdog.` (RN-D9), `README.Debian`, `Upstream-Name`, the four units' `Description=`, the crit line
"Sternik Watchdog zatrzymany – sprawdź systemctl status admng-watchdog" (= the Polish `Email.ServiceStopped`, a test
holds them together), the GECOS "Sternik Watchdog", the wrapper's three "…in Sternik AD" and the comments of `bin/*`,
`sysusers.d` and `tmpfiles.d`; not changed: the five conffiles and `openwec.conf.toml` (G10: "conffiles unchanged"), the
`Maintainer:` line (RN-Q11), the repository and copyright holder. `release.sh` writes "Rebuilt for Sternik AD
<version>." Tests: the guard `tests/AdMng.Watchdog.Core.Tests/Formatting/ProductNameTests.cs` (both files against G1's
whole-value pattern; the allowed forms of RN-D3 and exactly the four keys that name a product; the preposition rule; the
e-mail line and the Teams button; the test card, webhook and sentence with an instance name; the Teams preview of four
cards; the defaults and fallbacks beside a stored "[AD Watchdog]"; `MigrationAccount`) – 10 of its 11 cases failed
before the texts (the preposition guard passed, with its positive control); `Watchdog.Service.Tests`: `ProductNameTests`
gains the journal lines and a scan of every string literal of the five Watchdog projects (except the SQL comments of the
applied migrations and the Windows event source), `PackagingFilesTests` the package and unit names, the crit line, the
GECOS, a scan of every file of the package that is not a conffile or the changelog (G1's pattern; allowed only on their
own lines – the transition line, the maintainer line, the source address and copyright holder of `debian/copyright` and
where `README.Debian` points to the repository – which `TheKeptOldNames_AreKeptOnlyOnTheirOwnLines` holds) and
`TheConffiles_AreTheShippedOnes` (SHA-256 of the six conffiles both packages list in `debian/conffiles`); the literal
scanner of RN-U3's guard moved to `tests/AdMng.Testing/SourceCode/CSharpStringLiterals.cs`, shared by both guards.
Samples that used the default prefix by accident pin "[AD Watchdog]" (`FormattingSamples`, `NotificationHarness`,
`ReevaluationPipelineTests`, `PipelineEndToEndTests`); `ServiceEndToEndTests` (a fresh lab service) asserts
"[Sternik Watchdog]", `DeliveryTesterTests` the Teams test card "Sternik Watchdog – wiadomość testowa".
`test-deb-install.sh`: the description and its transition line, the four `admng-*.service` units, the GECOS. Lab:
`configure-lab.sh` pins "[AD Watchdog]", `lab-scenario.sh --verify` accepts only e-mails with that prefix, and the four
log texts of `run-watchdog-lab.sh` say "Sternik Watchdog" (texts no unit owned); the lab data (OU descriptions, sender)
stay. `NEXT.md`: the four Watchdog bullets of 3.2 (with the start line, the GECOS, the Teams preview, button and e-mail
line) and a fifth on the database and the migration account, under the old heading; the update bullet no longer says the
service is unchanged, and the section no longer starts with "Bez zmian w działaniu", so the download table points to it.
Guides: only the two lines per language of `WATCHDOG-LINUX.md` 5.1 and 5.4 that quote the crit line. Left: the heading
`## AdMng Watchdog {{VERSION}}` and the labels of the update bullets (RN-U8, with `notes.py`); the 0.18.0 release must
pass `--watchdog-note` lines, since the default entry says "No change in how the service works" (a TODO comment under
the Watchdog heading of `NEXT.md` says so, and `release.sh` refuses to release while it is left); the testlab READMEs
(RN-U6 – their example subject "[AD Watchdog][WYSOKI] …" stays true); the rest of the guides (RN-U7); comments in `src`
and the lab scripts (RN-U11); for RN-U10's allow file the two conffile comments of `admng-watchdog`, the transition line
of `control.in`, the pinned lab prefix and lab data, the stored-configuration samples of the tests and the old names the
guards hold. After the review of round 1: the doc comment of `AlertContent.AdMngHint` quotes the new e-mail line and
that of `EmailLayout.Links` calls it "the hint that points to Sternik AD" (an old quote would become the rejected
undeclined form under RN-U11's sweep), the outbox sample of a test e-mail in `SampleStatus` reads "[AD Watchdog]
Wiadomość testowa" like the subject of an installation that keeps its prefix, and the fifth `NEXT.md` bullet reads "w
*Historii zmian konfiguracji* automatyczne zmiany konfiguracji są teraz zapisywane na konto „Sternik Watchdog”".

**RN-U5 – (optional) Instance name and subject prefix in the Watchdog tab.** Two fields (General) with the existing
`GeneralValidator`, a hint that mail rules may match the prefix, strings × 2, view model and UI tests, `WATCHDOG.md`
pair. Lets administrators of existing installations switch to "Sternik Watchdog" when their rules are ready. If the
settings renewal (`v5-settings.md`) is built first, the fields go where it puts Watchdog settings. *Check:*
Presentation tests, UI test, config round trip against the in-process service tests.
*As built:* the settings renewal was built first, and its *Watchdog* category holds only this computer's settings (the
service address and the pinned certificate), while the two values belong to the service's configuration, which the
Watchdog tab edits through the API. No `general` setting had a field there before (only *End rollout mode* of the Rules
sub-tab saves `general.rolloutEnded`), so the fields are a card of their own, *Name in notifications* / *Nazwa
w powiadomieniach*, the first card of the *Channels and SMTP* sub-tab above the e-mail server: both values name the
installation in the channels of that page. `WatchdogNotificationNamesViewModel` (on `WatchdogChannelsViewModel`,
rebuilt with the other editors) writes each field alone and without surrounding spaces, so opening the card or editing
one value never rewrites the other, and shows the service's issues of `general.instanceName` and
`notifications.subjectPrefix` under the fields; `GeneralValidator` is unchanged (an empty instance name is `required`;
the prefix has no rule – an empty one is allowed, and the service cleans it for the header). Strings 5 × 2 (the title, a
hint where the instance name shows with the defaults of a new installation, the two labels, the prefix hint – mail rules
and monitoring may recognize notifications by the prefix, and test messages use the saved values, since the test
endpoints build their texts from the saved configuration); the prefix box carries that hint as its help text. Tests:
`WatchdogChannelsTests` 3 new and 2 extended (4 failed against a stub view model before it was written; the Viewer case
passed, as a read-only case must); `WatchdogViewTests.Admin_NotificationNames_AreEditedAboveTheEmailServer` and the
Viewer test (Windows CI only);
`ConfigApiTests.InstanceNameAndSubjectPrefix_MakeTheRoundTrip_AndAnEmptyInstanceNameIsRefused` over the in-process
service (a stored "[AD Watchdog]" is kept, a new pair saved, read back and named by the status, an empty name refused
with `general.instanceName` `required`) passed at once – the service needed no change; the shared
`SampleConfiguration` pins "[AD Watchdog]" beside its stored "AD Watchdog – Contoso", as a configuration saved before
0.18.0 has it. `WATCHDOG.md` pair: a new chapter 5.9 at the end of chapter 5 (no renumbering, so the links to 5.8 stay)
and the *Channels and SMTP* row of chapter 6; its sentence on the stored "AD Watchdog" / "[AD Watchdog]" is the
permanent stored-prefix line of RN-D9 and an entry of RN-U10's allow file in both languages. `NEXT.md`: a bullet under
the Watchdog heading. The screenshot of the sub-tab (`12-watchdog-channels.png`, a picture of the CI and of the
release assets, not of the READMEs) shows the card first from the next CI run; no README picture changes.

**RN-U6 – README pair and assets.** README pair (217 lines, the 12 wrapped names and the 16 lines with `AD_MNG` as the
program's name of 1.9; transition lines RN-D9; Mermaid labels; picture alt texts; download section keeps the asset
names; explicit old anchors RN-D13), `docs/assets/banner-{light,dark}.svg` (title, desc, the 72 px word mark
"Sternik AD", the chip "Sternik Watchdog" – about 24 px wider, the "EN · PL" chip moves right),
`docs/assets/icons/README.md`, `tools/icon/build-icon-set.py` texts → regenerate `AppIcons.cs` (`build-icon-set.py`; CI
runs `--check`) and the contact sheets (`--preview`, needs Node with Playwright; if not available, list the two PNGs as a
known leftover), `tools/icon/build-icon.sh`, testlab READMEs (both languages; :46 "the Watchdog tab in Sternik AD"),
`NOTICE`. *Check:* check_docs (README pair sections and order, links, anchors incl. `ROADMAP.md:20` pair), G1 on the
two READMEs prints only allow-file lines, `build-icon-set.py --check`, the banners viewed in a browser in both themes.
*As built:* the README pair had grown since the inventory: 131 matches of G1 in each file (6 of them the repository's
URLs and its copyright holder), 4 + 7 names split over a line break, 8 + 8 uses of `AD_MNG` as the program's name;
`README.pl.md` held 44 inflected forms (38 *AD Managera*, 4 of them split over a line break, 1 *AD Managerem*, 5 *AD
Managerze*), not 39. Polish by reading: 38 → *Sternika AD* (3 as *ze Sternika AD*), 1 → *Sternikiem AD*, 5 → *w
programie Sternik AD*; `AD_MNG` → *w programie Sternik AD*, *ze Sternika AD*, *Sternika AD*; "Sternik Watchdog" after a
preposition or in an oblique case gets its head noun (*przez usługę, z usługą, od usługi, alerty usługi*); two sentences
are reordered so the program cannot be read as the service (*gdy usługa jest starsza, Sternik AD zatrzymuje…*, *Sternik
AD bez połączenia z usługą działa…*; in English a comma). The tagline is "**Sternik AD** (formerly AD Manager) – a fast,
modern successor to the `dsa.msc` snap-in, with …" (the name in bold, the second dash a comma); the permanent RN-D9
sentence is the last paragraph before *How a release is made*, followed by one sentence that the file and package names
keep their earlier form. The old anchors use the form the README already had for `#-pobierz-i-uruchom`,
`<a name="…"></a>` on its own line before the heading; the ROADMAP pair still links one of them (RN-U7 renames its
text), and the links to `WATCHDOG.md` 5.8 keep its present anchor until RN-U7 renames that heading. The licence's "the
GPL does not cover the AD_MNG code" names the code of Sternik AD and Sternik Watchdog. The settings guide pair built
since added no README text with an old name; no 45-settings.png cell (RN-U9). Banners: measured, "Sternik Watchdog" is
as wide as "AdMng Watchdog" (Chromium 155.2 / 156.3 px, DejaVu Sans Bold 181.5 / 178.3, all inside the 190 px chip), so
no shape moves and the "EN · PL" chip stays. Node with Playwright was available, so the contact sheets were rendered;
they differ only in their heading. The lab README's `configure-lab.sh` row names the pinned "AD Watchdog – laboratorium"
and `[AD Watchdog]` of an installation configured before 0.18.0 (RN-U4), which explains the example subject. Entries for
RN-U10's allow file: the tagline and the permanent sentence of both READMEs, the first line of `NOTICE`, the lab's
pinned name and prefix in both `tools/testlab/watchdog/README*.md` (the `configure-lab.sh` row and the example subject),
and `AD_MNG contributors` with the repository URLs.

**RN-U7 – User guides.** 14 + 14 guides (H1 titles, named headings with explicit old anchors where linked, running
text, the wrapped names and `AD_MNG` lines of 1.10, examples `Sternik Watchdog <watchdog@contoso.com>`), Polish by
reading (RN-D3); `ARCHITECTURE.md` pair, `CELE.md` / `GOALS.md`, `ROADMAP.md` pair, `PILOTAZ.md` / `PILOT.md` (pilots
tick these lines); `RESEARCH.md` pair only the one sentence of RN-D13. **Not changed:** the GPO names in the
`WATCHDOG-LINUX.md` pair (14 lines each) and the stored prefix `[AD Watchdog]` where the guide explains existing
installations; the `WATCHDOG-LINUX.md` pair gets the "names kept" paragraph of RN-D9. *Check:* check_docs (same headings,
numbering and order in both languages; links), G1 on `docs/*.md` and `docs/en/*.md` prints only allow-file lines,
`git grep -c "'AdMng - " -- docs/WATCHDOG-LINUX.md docs/en/WATCHDOG-LINUX.md` still 14 and 14.
*As built, first half (the `WATCHDOG.md` and `WATCHDOG-LINUX.md` pairs):* G1 found 44 + 44 and 64 + 64 matches;
Polish forms by reading (RN-D3): `WATCHDOG.md` 6 *AD Managera* → *Sternika AD* (3 as *ze Sternika AD*), 4 *AD
Managerze* → *w programie Sternik AD*, 1 *AD Managerowi* → *Sternikowi AD*, 1 *AD Managerem* → *ze Sternikiem AD*;
`WATCHDOG-LINUX.md` 14 *AD Managerze* (11 → *w programie Sternik AD*, 1 → *ze Sternika AD*, 2 dropped with a statement
that was not true), 7 *AD Managera* → *Sternika AD*, 5 *AD Managerem* → *Sternikiem AD*; 20 + 25 undeclined *AD
Manager* → *Sternik AD* or, in an oblique case, *w programie Sternik AD*, *okna Sternika AD*; "AdMng Watchdog" in the
genitive gets its head noun (*pakiety usługi Sternik Watchdog*). The transition lines are the first paragraphs; 5.8,
6 and `WATCHDOG-LINUX.md` 6 keep their old anchors as `<a name="…"></a>` before the heading (the README's form, not the
`<a id>` of RN-D13), and the README pair's links to 5.8 use its new anchor. The "names kept" paragraph is the bullet
*Nazwy.* / *Names.* of the Linux guide's introduction; it names the three GPOs on one line, so `git grep -c "AdMng - "`
is 15 and 15 (the 14 lines, unchanged, and that bullet; the check above with the leading quote counts the 10 lines
that pass a GPO name to `-Name`, before and after). The guides have no *General* settings: RN-U5's fields are the card
*Nazwa w powiadomieniach* / *Name in notifications* (5.9 and chapter 6 of `WATCHDOG.md`, from RN-U5), and the Linux
guide now names it in 6.2 step 2 and in the list of 5.2. Also: the example sender, the Entra application *Sternik
Watchdog SMTP*, the descriptions the `New-ADGroup` / `New-ADComputer` commands set, the GPL sentence of 4.1; quoted UI
texts as they read today (*Przez usługę Sternik Watchdog*, *W kolejce usługi Sternik Watchdog…*, *Pokaż obiekt*);
"AD Manager 0.3.0 has no editor…" says "Sternik AD" without the version (still true), and two sentences that let the
program set the event retention were corrected (the `MinEventsDays` row, 0.3 point 5). Kept, entries of RN-U10's allow
file: the transition line of each of the four files, the stored *AD Watchdog* / *[AD Watchdog]* of 5.9, the event
source *AdMng Watchdog* of the Windows 0.2.0 service (`WATCHDOG.md` chapter 10), the repository URLs – G1 prints 6 +
6 + 5 + 5. Left for the second half: the other 13 + 13 guides (262 matches of G1, `USTAWIENIA.md` / `SETTINGS.md` among
them) and the `RESEARCH.md` sentence.
*As built, second half (the other 13 + 13 guides and the `RESEARCH.md` sentence):* G1 found 131 + 131 matches
(`POWERSHELL.md` 27, `KORESPONDENCJA.md` / `CORRESPONDENCE.md` 29, `ZASADY-GRUPY.md` / `GROUP-POLICY.md` 15,
`ARCHITECTURE.md` 10, `PILOTAZ.md` / `PILOT.md` 10, `KARTY.md` / `CARDS.md` 8, `DZIENNIKI-ZDARZEN.md` / `EVENT-LOGS.md`
7, `CELE.md` / `GOALS.md` 6, `CERTYFIKATY.md` / `CERTIFICATES.md` 6, `USTAWIENIA.md` / `SETTINGS.md` 5 – the pair the
settings renewal added –, `KOMPUTERY.md` / `COMPUTERS.md` 4, `ZAKLADANIE-KONT.md` / `CREATING-ACCOUNTS.md` 2,
`ROADMAP.md` 2 in each language). Polish by reading (RN-D3), G5 before: 44 *AD Managera*, 14 *AD Managerze*, 48 *AD
Manager* (so the guides held 38 + 58 = 96 inflected forms, not the 91 of 1.10); after: none but the RN-D9 line of
`POWERSHELL.md` chapter 8. 42 *AD Managera* → *Sternika AD*, 2 → *wbudowany w program Sternik AD* (*w Sternika AD* reads
badly); the 14 *AD Managerze* → *w programie Sternik AD* (8 titles among them: *Komputery w programie Sternik AD (etap
K1)*…); of the undeclined *AD Manager*, the titles *Architektura* and *Roadmapa* take *Sternika AD*, the quoted *plik
ustawień programu Sternik AD* keeps the apposition, 44 nominatives → *Sternik AD*; "AdMng Watchdog" in an oblique case
gets its head noun (*niezależna od usługi Sternik Watchdog*, *połączone z usługą Sternik Watchdog*); `AD_MNG` as the
program in `ARCHITECTURE.md` → *Sternik AD*, *w programie Sternik AD*, *przez Sternika AD* and, where it meant the
desktop projects, *Sternik AD (App, Presentation, Core)*. Quoted UI texts as they read today: *Przez usługę Sternik
Watchdog* / *Through Sternik Watchdog*, *Usługa Sternik Watchdog, z którą łączy się ten komputer.*, *To nie jest plik
ustawień programu Sternik AD.* (`Settings.Transfer.NotASettingsFile` with `App.ShortTitle`), *Sternik AD działa jako
administrator, a Outlook nie…* and *Sternik AD nie kopiuje ustawień tego rodzaju…* / *Sternik AD cannot copy this kind
of setting…*. The renamed headings – every title, `DZIENNIKI-ZDARZEN.md` 6, `ZASADY-GRUPY.md` 14, `KORESPONDENCJA.md`
*Jak Sternik AD znajduje właściciela*, `PILOTAZ.md` 3.6, `ARCHITECTURE.md` *Sternik Watchdog – usługa monitorująca* (and
their English twins) – get no old anchor: nothing in the repository links them (RN-D13 lists none of them; the release
notes link tagged files), so "where linked" applies to none; the ROADMAP pair links the README's new anchor of *Sternik
Watchdog – monitor zmian w AD* / *AD change monitor* (the old one stays in the README). The `RESEARCH.md` sentence of
RN-D13 is a paragraph of its own under the date table. Rewrapped lines keep a name on one line; the `POWERSHELL.md` pair
keeps its wider lines. G1 on `docs/*.md` and `docs/en/*.md` now prints 23 + 23 lines, all of them entries of RN-U10's
allow file: the 6 + 5 of the first half, the chapter 8 line of `POWERSHELL.md` (RN-U3) and the 11 of the `RESEARCH.md`
pair (a path entry; its new sentence included); `docs/releases/NEXT.md` (a path entry) is not a guide.

**RN-U8 – Release tooling and workflows.** `notes.py` (`REQUIRED_SECTIONS` "Sternik Watchdog", the section lookup
`:121`, download table texts – file names unchanged), `NEXT.template.md` and `NEXT.md` heading `## Sternik Watchdog
{{VERSION}}` and the update bullets **in the same commit**, `release.sh` texts, `release.yml` title, the `edit` without
`--title` and the notes job (RN-D8), `ci.yml` step names, `docs/dev/releasing.md`. *Check:* `tools/release/release.sh
check`, `tools/release/release.sh status`, `tools/release/release.sh 0.18.0 --dry-run` (renders the notes with the new
download table and section).
*As built:* `notes.py`: `REQUIRED_SECTIONS` and the section lookup (`:125` now) share one constant, `WATCHDOG_SECTION =
"Sternik Watchdog"` – a lookup left on the old heading would find nothing and call an unchanged package "zmiany opisuje
rozdział niżej"; the download table reads "Sternik AD – `AdMng.exe` …" and "usługa Sternik Watchdog – …" with every file
name unchanged; the docstring and `--help` name Sternik AD. Where the note was silent: `check_release.py` also holds
`NEXT.template.md` to the required sections, since `release.sh` starts the next draft from the template inside the
release commit, where a heading renamed in the draft only would have failed first – "in the same commit" is a check now
(it failed for both files with only `REQUIRED_SECTIONS` changed, and for the template alone with only `NEXT.md`
renamed). `NEXT.template.md` and `NEXT.md`: the heading, the update bullets **Sternik AD:** / **Sternik Watchdog:**
(nominatives; no inflected form of an old name in these files before or after) and the summary hint "Sternik AD
{{VERSION}} (preview) adds …"; the English summary line of 3.2, which no unit owned, stands under the TODO of `NEXT.md`,
which stays for the release's own paragraph. `release.sh`: the header that `--help` prints (its changelog line came with
RN-U4). `release.yml`: `title="Sternik AD ${VERSION}"` goes only to `gh release create`; the `gh release edit` of an
existing release and the notes job (`:515` and `:559` now – RN-U2's metadata assertion moved the lines) pass no
`--title`; the log line and the header comments follow. `ci.yml`: the steps *Publish Sternik Watchdog
(framework-dependent)* and *Smoke test published Sternik Watchdog* with their failure message (`:182–191` now) and the
comment of the `linux-package` job – the comments of both workflows too, which 1.1 counts under `.github/workflows`, so
RN-U11 finds none there; job, asset and artifact names are unchanged. `docs/dev/releasing.md`: the title, the section
names, the template rule and the title set only at creation, without quoting an old name (so the file needs no allow
entry). Checks: `release.sh check` passes and `release.sh status` runs; `release.sh 0.18.0 --dry-run` refuses in the
tree while the draft has its 7 TODO comments and an empty *Co dalej*, as it must; in a scratch clone with the TODO
comments removed it passes and renders `v0.18.0.md` with *Sternik Watchdog 0.18.0*, the new table ("zmiany opisuje
rozdział niżej": the section describes changes) and a fresh `NEXT.md` from the template, and two `--watchdog-note` lines
make the changelog entry. G1 on the unit's files: 43 matches before, 17 after, all for RN-U10's allow file – `NEXT.md`
(a path entry), the repository URL of `NEXT.template.md:9` and "Release consistency checks of AD_MNG."
(`check_release.py`, the repository, RN-Q4). Only a real release shows the title (0.18.0 is the first), and only the
Windows CI job the renamed step names.

**RN-U9 – README pictures.** CI job `readme-screenshots` (*Run workflow*, "Also commit the README pictures") on the
branch after RN-U2 and RN-U3: `10-watchdog-event-details.png` shows the renamed button, `44-powershell.png` the welcome
lines; the other pictures change only if the window title shows (it does not in off-screen renders) – the job commits
whatever differs. The caption strings in `ScreenshotTestsPowerShell.cs:32-33` change in RN-U3. *Check:* look at the
committed pictures; README alt texts match.

*As built:* after RN-U11, CI run 47971802952 (*Run workflow* with "Also commit the README pictures", English UI, every
job green) committed 8d792596 "README screenshots (en UI) from CI": the 13 pictures the README pair already showed,
re-rendered (a few hundred bytes each: the times in the status lines), and the new `45-settings.png` of the settings
renewal. Looked at: `44-powershell.png` has the welcome lines "Sternik AD's commands and the usual cmdlets work" and
"Get-Command *-Adm* lists Sternik AD's commands", `01-main-window.png`, `10-watchdog-event-details.png` and
`45-settings.png` show no old name (the off-screen renders have no window title). The README pair got the cell of
`45-settings.png` as a last row of the picture table ("Settings – the Lists and export category" / "Ustawienia –
kategoria Listy i eksport"); the other alt texts already said Sternik AD and Sternik Watchdog (RN-U6).

**RN-U10 – Names guard and proof.** A fourth check `names` in `tools/docs/check_docs.py` (beside `structure`, `links`,
`resx`), so `release.sh check` and the CI job `checks` run it:

- **Scope:** every file `git ls-files` lists that decodes as UTF-8 – code, resx, XAML, scripts, packaging, workflows,
  not only Markdown.
- **Pattern:** G1's whole-file pattern (spaces, or a line break with an optional `///`, `//`, `#`, `>`, `*` or `--`
  between the words): `AD Manager*`, `AdMng Watchdog`, `AD Watchdog`, `ADManager`, `AD_MNG`, and the Polish form
  `Sterniku AD` (RN-D3).
- **Allow file** `tools/docs/old-names.allow`, one entry per line, `#` comments; three kinds:
  - `<path glob>` – a whole file or folder: `docs/releases/v*.md`, `docs/releases/NEXT.md` (the notes of the rename quote
    the old names), `docs/adr/*`, `docs/en/adr/*`, `docs/dev/*` with `!docs/dev/README.md` and `!docs/dev/releasing.md`,
    `packaging/*/debian/changelog`, the `RESEARCH.md` pair, the Windows 0.2.0 leftovers (1.14);
  - `<path glob> | <text>` – an old name is allowed where it lies inside an occurrence of `<text>` in a matching file
    (`<text>` is matched with the same tolerance between words): the transition lines of RN-D9, the three conffile
    comments (RN-D12), the SQL comments of the migrations (`… | AdMng Watchdog database`), the stored-configuration
    samples in Watchdog tests and lab data (`tests/AdMng.Watchdog.* | AD Watchdog`, `tools/testlab/watchdog/* | AD
    Watchdog`), until RN-U11 the comments of `src` and `tests`;
  - `* | <text>` – anywhere: `github.com/DarienRahl/AD_MNG`, `shields.io/github/…/DarienRahl/AD_MNG`, `AD_MNG
    contributors`, `AD_MNG repository`, `AD_MNG integration tests`, `AD_MNG PowerShell engine lab tests`, `ManageEngine
    ADManager Plus`.
- **Stale entries fail:** an entry that matches nothing is an error, so the list shrinks with the text it allowed (the
  end of the transition, RN-U11).
- **Why an allow file and not inline markers:** the conffiles must not change by a byte (RN-D12), resx values and JSON
  have no comment that leaves the visible text alone, and one file shows reviewers every place the old name is kept.
- The check's own cases (no test project exists for `tools/docs`): the unit shows in its commit message that the check
  fails on a planted wrapped name, on a planted `Sterniku AD` and on a stale entry, and passes on the tree.

*Proof:* G1 of 1.16 and the new check print only allow-file matches; G9 prints nothing; G10 says the conffiles are
unchanged. The remaining list is pasted into the unit's commit message.
*As built:* `check_docs.py names` – `release.sh check` and the CI job `checks` run it; the job's comment and the
*Checks* list of `releasing.md` name it – reads every file `git ls-files` lists that decodes as UTF-8 (a CRLF line end
is read as LF, so a split name is found there too) with G1's pattern and *Sterniku AD*, and reports `file:line`, the
name and whether it is split over a line break. Where the note was silent: globs are Python's `fnmatch`, like G1's (`*`
crosses `/`, so `docs/dev/*` is the folder), and the last path entry that matches a file decides, so
`!docs/dev/README.md` takes the living index back out; a `!` entry is stale when it takes no listed file out; a text
entry counts as used only for a name no path entry allows, so the list's `* | ManageEngine ADManager Plus` would be
stale (every occurrence is in `RESEARCH.md`, an ADR or a design note) and is no entry. `tools/docs/old-names.allow`
holds 272 entries: history (10 path entries, two of them `!`), the RN-D9 transition lines (13; `NOTICE` split into its
transition part and `repository AD_MNG`), the permanent RN-D9 lines with the naming bullet of `CLAUDE.md` (7), what an
installation configured before 0.18.0 keeps (14: the stored prefix and instance name in the guide, the doc comments that
state them, the formatters' subject examples – those of the tests' stored samples –, the GECOS line of the install test,
the lab, the tests' samples), the three conffile comments, `admng-openwec`'s texts until its rebuild (7, RN-Q9), the
repository (12; the downloads badge carries it as `img.shields.io/github/downloads/DarienRahl/AD_MNG`, and the list's
`AD_MNG repository` reads `of the AD_MNG repository`), lab data and identifiers (6: the two `AD_MNG` purposes, the
Watchdog lab's `AdMng Watchdog integration tests`, the OU descriptions of `krb5-lab.sh` and `lab-scenario.sh`, and the
`adminDescription` of `tools/testlab/card-schema.ldf`, which the card owner lookup added after the inventory – lab data,
kept as RN-U4 kept the lab's), the Windows 0.2.0 service (5: `Deploy/*` as a path entry, its event source as texts, so
the rest of `LoggingSetup.cs` and `appsettings.json` is checked), the migrations' SQL comments (1), the guards (6: the
five guard test files and the pattern line of `check_docs.py`), and 188 entries for RN-U11 – one per comment that names
the program or the service in `src` and `tests`, per label or comment of `Directory.Packages.props` and per comment of
the lab scripts: the name with up to three words around it on its lines (generated), not the whole file, so a new
comment or string in such a file is still reported. The example sender of `SmtpSettings.cs` and
`UserMessageRequestValidator.cs` is among them (the example rule of 1.10); the comments that state stored values are not
(the sweep's mapping has no "AD Watchdog"). Proof: the check finds 1549 old names in 276 files, all allowed (1038 by the
history entries, 188 by RN-U11's); G1 815 matches in 224 files – 273 of them the lines of `tools/docs/old-names.allow`
itself (G1 reads every tracked file; the check skips its allow file), the other 542 in 223 files (the 541 before and
the check's own pattern line), all allow-file matches; G9 prints nothing; G10 "conffiles unchanged" (the commit
messages of the unit gave G1 as 542 in 223, without the allow file). The check failed on a planted wrapped name (a C# doc
comment, a Markdown quote), on a planted *Sterniku AD* (also split, in a new tracked file), on four stale entries and on
`NOTICE` without its transition, and passed on the tree (the runs are in the commit message).
*As built, round 2 (verification of RN-U10):* the check knows two kinds of names – G1's old names and the forms RN-D3
rejects, *Sterniku AD* and now a declined *Sternik Watchdog* (*Sternik* with the ending -a, -u, -owi or -iem before
*Watchdog*, split ones too) – and a path entry allows the old names only: the draft `NEXT.md`, the released notes and
the design notes may quote "AD Manager", but none of them may use a rejected form. Those are allowed only by text
entries, a section of their own for the places that state the rule (the locative line of the ADR-0011 pair, this note,
the comment of the three `ProductNameTests.cs`) and `check_docs.py`'s quoted form. The `docs/releases/NEXT.md` entry
stays a path entry until the release of 0.18.0 and is deleted in the next commit (`releasing.md`, *Afterwards*): text
entries for `NEXT.md` would be stale in the release commit itself, which moves the text to `v0.18.0.md` and runs the
check, and the path entry cannot go stale on its own, because the new draft's repository address keeps it in use.
Narrower entries: `tools/*.py | consistency checks of AD_MNG.` instead of `* | …`; the formatters' subject examples
read *For a configuration saved before 0.18.0: "[AD Watchdog] …"*, and their entries quote that clause; the card
schema's `adminDescription` reads *Sternik AD test lab only:* (nothing reads it; a lab that has the schema keeps the old
text) and has no entry. `CONTRIBUTING.md` names the check and the allow file; the matching lines of `CLAUDE.md` (the
`release.sh check` comment and the naming bullet) are left to the session. Proof after round 2: the check finds 1552
old names and rejected forms with this paragraph, all allowed by the 276 entries; G1 811 matches in 223 files – 272 of
them the allow file's own lines, the other 539 in 222 files (the 542 above without the three of `card-schema.ldf`),
all allow-file matches; G9 prints nothing; G10 "conffiles unchanged".
*As built, unit V1 round 2 (2026-12-09):* the path entry `packaging/*/debian/changelog` allows the history of the
changelogs only. The owner's decision under RN-D9 names the Debian changelog lines of 1.0.0, so the check holds the
entries of 1.0.0 and later to the rule: in `admng-watchdog`, whose versions are the program's, every entry of a version
from 1.0.0 on, the entry `@VERSION@` standing for `VersionPrefix` (while that is 0.x, it is the entry of the last 0.x
release, "Rebuilt for AD Manager 0.17.0", history); in `admng-openwec`, whose versions are OpenWEC's, its `@VERSION@`
entry (revision 2), not the older ones. A text entry still allows its text there (the maintainer's `AD_MNG
contributors` of the trailer line). `release.sh` runs the check before it commits, so a `--watchdog-note` that names an
earlier name stops the release. Proof (scratch worktrees of the tree): an old name planted in `admng-openwec`'s
`@VERSION@` entry, in the entry that `release.sh 1.0.0` writes from a note (also split over a line break) and in a
1.0.0-1 entry under a later version each failed, and passed before the rule; the tree, an old name in `admng-openwec`'s
revision-1 entry and the default entry "Rebuilt for Sternik AD 1.0.0." over the 0.17.0-1 entry pass; `release.sh 1.0.0
--dry-run --watchdog-note "Rebuilt for AD Manager users."` on a filled draft stopped with "the checks failed", and
without the note it passed.

**RN-U11 – Comment and test-name sweep (recommended).** Comments and XML docs in `src`, `tests`, csproj/props,
workflows and scripts (~190 lines in ~135 files of `src` and `tests`, the three wrapped names in
`src/AdMng.Core/Messaging/Transport.cs:20`, `src/AdMng.Watchdog.Service/Storage/SqliteOutboxStore.cs:10`,
`tests/AdMng.Watchdog.Service.Tests/Notifications/UserMessageInlineImageMimeTests.cs:16`, and the `AD_MNG` comments of
1.5/1.12): "AD Manager" / "AD_MNG" (the program) → "Sternik AD", "AdMng Watchdog" → "Sternik Watchdog" (English only, so
mechanical is safe), reviewed diff. `PlatformServices.cs:84` also gets the real folder name (`%APPDATA%\AdMng`, not
`AD_MNG`). The five test methods of 1.8 are renamed (`Texts_NameTheProduct`, `TheLimits_EqualTheDesktops`, …). Not
swept: the SQL comments of the migrations (RN-D17). The guard drops the comment entries. *Check:* build at 0 warnings
(XML docs), all tests unchanged in number and result.
*As built:* the sweep took the 188 places of the last section of `tools/docs/old-names.allow` (RN-U10's generated
per-comment entries) in 130 files – 93 in `src` (C# comments and XML docs, three XAML comments, the comments of five
csproj files and `PowerShellEngineConsumer.props`), 30 in `tests` (one csproj), the labels and comments of
`Directory.Packages.props` and the comments of six lab scripts: "AD Manager" and `AD_MNG` as the program → "Sternik AD",
"AdMng Watchdog" → "Sternik Watchdog", with the article ("an AD Manager window" → "a Sternik AD window",
"an AdMng Watchdog" → "a Sternik Watchdog"), the example sender of `SmtpSettings.cs` and
`UserMessageRequestValidator.cs` → "Sternik Watchdog <watchdog@contoso.com>", and `PlatformServices.cs:84` the real
folder `%APPDATA%\AdMng`. The three wrapped names (`Transport.cs:20`, `SqliteOutboxStore.cs:10`,
`UserMessageInlineImageMimeTests.cs:16`) are rewrapped so that the new name stands on one line, and the eight comment
lines that grew past 120 columns are rewrapped. Of the five test methods of 1.8, `Texts_NameTheProductAsAdManager` had
already gone with RN-U2 (`ProductNameTests`); the other four are `TheLimits_EqualTheDesktops`,
`AMessageRenderedLikeTheDesktopDoes_IsAccepted_AndDelivered`,
`AMessageWithoutImages_AsAnOlderDesktopSendsIt_IsSent_WithWhatU1cRefusesRemoved` and
`TheServicesBody_IsTheBodyOfTheDesktopsDirectSmtp`. Where the note was silent or out of date: the comments of the
Watchdog event details (view and view model) name the button by its text since RN-D14, "show object", instead of "open
in AD_MNG"; the comments of the Watchdog tab's glyph and view say "the Watchdog tab" (its name, RN-D1), and the two
fake-directory doc comments "Watchdog additions" / "Watchdog emulation", which keep their wrapping; the composer's
comment quotes today's Polish text "przez usługę Sternik Watchdog"; the private `ldap.conf` that `keytab-lab.sh` writes
for the lab says "Sternik Watchdog lab" (a lab file – the packaged conffile keeps its comment, RN-D12); the comment of
`AdMng.Watchdog.Service.csproj` keeps the Windows service name `AdMngWatchdog` of the 0.2.0 code (an identifier). The
guard is tightened: the 188 entries are deleted (276 → 89 entries), the allow file's header says that comments, XML docs
and test names are checked like any other text, and – where the note was silent, because G1's pattern cannot see a
CamelCase test name – the check also reports `AdManager` inside an identifier; test-first, the tree without the 188
entries and with the new form failed with 192 problems (the 188 comments and the four test names), and the check's own
two lines with the form have a guard entry. Not swept, with their entries: the doc comments that state what an
installation configured before 0.18.0 keeps, the SQL comments of the migrations, the Windows 0.2.0 leftovers and the
guards. Proof: the check finds 1375 old names before this paragraph, all allowed by the 89 entries; G1 432 matches in 99
files – 81 of them the allow file's own lines, the other 351 in 98 files (the 539 of RN-U10 round 2 without the 188) all
allow-file matches; G9 prints nothing; G10 "conffiles unchanged"; the build has 0 warnings and every test project on
Linux counts the same tests with the same results before and after (`AdMng.App.UiTests`, which only lost an old name in
a comment, runs on the Windows CI).

**Owner actions outside the code** (any time after RN-U6, before the first signed release):

- GitHub repository description, topics ("sternik-ad", "active-directory") and social preview image;
- tell **SignPath Foundation** the new product name before the first signed release – the project's display name and
  the `ProductName` of the signed files (RN-D6) – so the signing policy and the files agree;
- reserve "Sternik AD" in Partner Center (Store note, section 9 step 2);
- the Maintainer address of the Debian packages (RN-Q11).

### 3.2 `NEXT.md` text (Polish; the paragraph and the window bullet in RN-U2, the security bullet in RN-U3, the Watchdog bullets in RN-U4)

*Superseded by the owner's decision of 2026-12-08 (under RN-D9):* the text below is the planned one, kept as history;
`NEXT.md` of 1.0.0 says the same things without an earlier name – the section is *Nazwy w oknach, zdarzeniach
i pakietach*, the stored prefix and account name are stored values, and the English summary keeps only its practical
sentences.

```markdown
## Nowa nazwa: Sternik AD

Od tej wersji program nazywa się **Sternik AD** (dawniej AD Manager), a usługa – **Sternik Watchdog** (dawniej AdMng
Watchdog). Zmieniły się nazwy, które widać: tytuły okien (kończą się teraz nazwą programu zamiast „Użytkownicy
i komputery usługi Active Directory”), okno *O programie*, komunikaty, raport problemu, okno PowerShell, nagłówek
eksportowanych skryptów, powiadomienia usługi, opisy pakietów i dokumentacja. Bez zmian zostaje wszystko, na czym może
polegać instalacja albo skrypt: plik `AdMng.exe` i archiwum `AdMng-<wersja>-win-x64.zip`, folder ustawień
`%APPDATA%\AdMng` (ustawienia, profile połączeń, zapisane widoki i dziennik Korespondencji działają dalej), pliki
eksportu widoków, filtrów i szablonów (starsze i nowsze wersje czytają je nawzajem), polecenia `…-Adm…` okna
PowerShell, pakiety `admng-watchdog` i `admng-openwec` z ich plikami konfiguracyjnymi, jednostki systemd, konto
`ADMNG-WD$`, nazwy obiektów GPO z instrukcji, adresy API i nagłówki `X-AdMng-*`.

- **Dla zespołu bezpieczeństwa:** zdarzenie 4103 (rejestrowanie modułów PowerShell) podaje teraz w polu *Host Name*
  `Sternik AD PowerShell` zamiast `AD Manager PowerShell`. Reguły SIEM, które szukają starej nazwy, trzeba poprawić;
  pole *Host Application* (`AdMng.exe`) i transkrypcje się nie zmieniły.
- Skrypty, które szukają okna po tytule (np. AutoHotkey z „Active Directory Users and Computers”), trzeba przestawić na
  `Sternik AD` albo na nazwę procesu `AdMng.exe`.

## Sternik Watchdog {{VERSION}}

- Nowa nazwa w opisie pakietu i jednostek systemd oraz w dzienniku: wpis o zatrzymaniu usługi brzmi teraz „Sternik
  Watchdog zatrzymany – …”. Identyfikator `admng-watchdog`, priorytet `crit` i numery zdarzeń się nie zmieniły –
  monitoring, który szuka starego tekstu, przestaw na identyfikator.
- Pliki konfiguracyjne w `/etc/admng-watchdog` i `/etc/default/admng-wec-rotate` są bez zmian, więc aktualizacja nie
  pyta o nie (także w `unattended-upgrades`).
- Usługa z zapisaną konfiguracją wysyła powiadomienia z dotychczasowym przedrostkiem tematu (`[AD Watchdog]`) i nazwą
  instancji, więc reguły poczty działają jak dotąd; nowe instalacje dostają `[Sternik Watchdog]`. Wiadomość i karta
  testowa (także pole `message` testowego webhooka) podają teraz nazwę instancji.
- Nagłówek `User-Agent` wysyłek do Teams i webhooków zostaje `AdMng-Watchdog/<wersja>`, więc listy dozwolonych
  w proxy działają dalej.
```

English summary line: "AD Manager is now called **Sternik AD**, and AdMng Watchdog is **Sternik Watchdog**. Only the
names you see have changed: `AdMng.exe`, the settings folder `%APPDATA%\AdMng`, the Debian packages and their
configuration files, the service's API and the subject prefix of configured installations stay the same. Security
teams: PowerShell event 4103 now names the host `Sternik AD PowerShell`."

## 4. Risks

**RN-R1 – Links from outside.** Release asset URLs (`…/releases/download/vX.Y.Z/AdMng-X.Y.Z-win-x64.zip`) do not
change (RN-D7). Tag-pinned links in old release notes (`blob/v0.6.0/docs/WATCHDOG.md#58-…`) keep working. Links to the
current README or guides with an anchor of a renamed heading would land at the top of the page – explicit old anchors
(RN-D13) keep them working until 1.0.0. A repository rename (RN-Q4) is redirected by GitHub as long as no new
repository takes the name `AD_MNG`; it would change 3 links in each README, 2 in each `WATCHDOG.md`, 4 in each
`WATCHDOG-LINUX.md`, `NEXT.template.md:9`, `packaging/admng-watchdog/debian/copyright:3`, the badges, the SignPath
project, the Store note's licence URL and any Store support/privacy URL (G7).

**RN-R2 – Search engines and findability.** The old name stays findable through the permanent README sentence, the
unchanged repository name and old release titles, the transition lines until 1.0.0 and `apt search` (description line).
Search results update with the next crawl of the README; nothing is lost if both names appear on the main page.

**RN-R3 – Users' muscle memory.** The exe, its folder, menus, shortcuts, the Watchdog tab and the PowerShell command
names do not change. What changes: the window title (Alt+Tab, taskbar, tools that find the window by title – an
AutoHotkey script matching "Active Directory Users and Computers" stops matching; a release-note bullet, 3.2), and Task
Manager shows "Sternik AD" instead of "AdMng".

**RN-R4 – Debian package names.** Kept, so `apt upgrade` works with no transitional package. Cost: `apt show`
says "Sternik Watchdog" while the package and paths say `admng-` – documented in `WATCHDOG-LINUX.md` (RN-D9). A later
rename of packages would need `Replaces/Breaks/Provides`, conffile and data-directory moves, new users and unit names –
not planned.

**RN-R5 – The Store listing, trademarks and signing.** The listing uses only "Sternik AD"; it does not mention "AD
Manager" (close to the commercial "ManageEngine ADManager Plus" – Store metadata must not name other products, and the
rename is the moment to leave that proximity behind). "Active Directory" and "AD" are Microsoft trademarks; the listing
describes the program *for* Active Directory and never as a Microsoft product (wording owned by the Store note; the
owner checked the name, this is not legal advice). SignPath Foundation signs files whose `ProductName` changes with
this rename; it is told first (owner action, section 3).

**RN-R6 – Mail rules, monitoring and SIEM.** Mail rules: avoided for existing installations by RN-D10 (stored prefix
kept) and RN-D11 (identifiers kept); the journald text change is announced in the release notes. Proxies and webhook
receivers: the service's user agent stays (RN-D2). SIEM rules on PowerShell event 4103: the host name changes; announced
to security teams in the release notes and the guide (RN-D15).

**RN-R7 – Conffile prompts.** A sweep that "fixes" the comment of a conffile would make every edited server ask on
upgrade and stop unattended upgrades. Prevented by RN-D12: the conffiles are allow-file entries, G10 is part of RN-U4,
and the hash test in `PackagingFilesTests` fails on any change.

**RN-R8 – Parallel work.** Other agents write design notes and code at the same time. Units are small and land one by
one; RN-U2 and RN-U7 touch large shared files (`Strings*.resx`, guides) – each is done in one sitting after a fetch, and
units that add strings meanwhile follow the rule from RN-U1. The guard of RN-U10 catches what slips in afterwards.

**RN-R9 – Half-renamed release, or a rename the proof cannot see.** Prevented by RN-D16 and the whole-file guard: it
fails `release.sh check` while an old name is left outside the allow list, including names split across lines and
`AD_MNG` used as the program's name. What no pattern sees is the window title (G9) – checked by the tests of RN-D5.

## 5. Open questions for the owner

| Id | Question | Recommendation |
|---|---|---|
| RN-Q1 | Name of the service: "Sternik Watchdog", "Sternik AD Watchdog" or another? | **"Sternik Watchdog"** – short, keeps the familiar "Watchdog" (tab, menu, role groups, package), clearly part of the family |
| RN-Q2 | Window title: replace "Active Directory Users and Computers" with "Sternik AD" (RN-D5)? | **Yes** – the product becomes visible in Alt+Tab and screenshots, and the title no longer reads as Microsoft's snap-in (a precondition of the Store submission, Store note D29) |
| RN-Q3 | Existing Watchdog installations keep "[AD Watchdog]" until changed; add the two fields of RN-U5, or leave it to the API? | **Keep stored values and add RN-U5** – no silent change of mail subjects, and administrators get a supported way to switch |
| RN-Q4 | Rename the repository `AD_MNG` (e.g. to `sternik-ad`)? | **Not now.** If yes, do it once, before the Store submission (so Store URLs are final), together with Company/Copyright, the badges and the links of G7; GitHub redirects the rest |
| RN-Q5 | File names: keep `AdMng-<version>-win-x64.zip`, `admng-problem-report-…`, `admng-<time>.ps1` and `AdMng-` for new default names (RN-D7), or rename? | **Keep** – they name the `AdMng.exe` inside, like the `.deb` names; scripts and support instructions find them; revisit only with RN-Q4 |
| RN-Q6 | New icon or logo for the new name (a helm wheel)? | **Not in the rename** – the current icon has no text; a new mark is a design task of its own (and the Store note's logos) |
| RN-Q7 | "Show in AD Manager" in the Watchdog tab: "Show in Sternik AD" or the neutral "Show object" (RN-D14)? | **"Show object" / "Pokaż obiekt"** – the button is inside the program, and a deleted object opens the Recycle Bin, not the tree |
| RN-Q8 | How long do the transition lines stay (RN-D9)? | **Until 1.0.0, and not before 2027-03-01**; the README sentence, the "names kept" paragraph, the stored-prefix note and the `docs/dev` line stay for good. *Owner decision 2026-12-08: the release is 1.0.0 and it names no earlier name – every transition line goes before it, the README sentence and the "names kept" paragraph too (rewritten without the earlier name); the stored-prefix note stays as a stored value and the `docs/dev` line stays (RN-D9).* |
| RN-Q9 | `admng-openwec` texts: bump its Debian revision now or wait? | **Wait** for the next OpenWEC upgrade; the package is seen only by `apt show`; its conffile stays unchanged either way. *2026-12-08: the owner's decision under RN-D9 lists the packaging texts of 1.0.0, so 1.0.0 builds `admng-openwec` as Debian revision 2 (`tools/packaging/build-openwec-deb.sh`, a new changelog entry; the same upstream commit) with the description, `README.Debian`, the copyright comment, `openwecd.service` and the subscription example naming Sternik Watchdog; `openwec.conf.toml` stays byte for byte, and the release notes' download table takes the revision from the script (unit V1).* |
| RN-Q10 | Sweep code comments and test names (RN-U11)? | **Yes**, last – it stops agents from copying the old name into new text |
| RN-Q11 | The Debian packages name the maintainer `AD_MNG contributors <admng-watchdog@contoso.com>` – an example address (contoso.com is not ours), shown by `apt show`. Which address should be there? | **A real address the owner reads** (or a dedicated one for the project), set in both `control.in` while RN-U4 edits them; Debian expects a working maintainer address |

*Answers:* the owner accepted the recommendation of RN-Q1 to RN-Q10 (recorded 2026-12-07 in ADR-0011); RN-Q11: "leave
it for now" – the Maintainer address of both `control.in` does not change in RN-U4.

## 6. Not covered

The MSIX package, Store listing, Partner Center steps, Store artwork and where the Store edition keeps its settings
(`microsoft-store.md`); a new icon (RN-Q6); renaming identifiers, packages or the repository (RN-D4, RN-Q4); the
settings renewal (`v5-settings.md`) beyond keeping `%APPDATA%\AdMng` and its two texts named in the coordination list.
