# Microsoft Store edition – an MSIX package built in CI (design)

State: **accepted by the owner** – every recommended answer of Q1–Q16 in section 10 (Q8 waits for M3's measurement;
Q17–Q22, which the review against Microsoft's pages and its review round 1 raised, wait for the owner's answer, and Q1 –
Partner Center reported "Sternik AD" unavailable as a Store name; section 9 step 2 first rules out the owner's own
failed attempt – and Q6 are open again); being built unit by unit (the *As built* paragraphs of section 7); built: M1,
M2 (the package and its install test in CI), MV (the review against Microsoft's pages, section 12) and M3 (the program
knows its edition, the PowerShell window starts in Documents, and the install test measures F1 and F2: outcome O1, so
Q8 is the owner's with the facts and a recommendation; `%TEMP%` is not redirected, so M4 is not needed). **Since the
owner's decision of 2026-12-08 in the evening, 1.0.0 is released first, without the Store package**; the Store edition
comes later in a release of its own, with the review of M3's Store-only parts, Q8, M5, M6 and the identity (below). Written
2026-12-02 against 0.17.0 (`4c1fd247`). Decisions have ids **D1–D31**, open facts **F1–F2**, build units **M1–M8** and
**MV** (the letter M is not used by any phase or track), open questions **Q1–Q22**; section 9 is the owner's Partner
Center checklist, section 10 the open questions with a recommended answer each, section 12 says how the review of the
draft and the review against Microsoft's pages were applied. Decisions D28–D31 were added by the first review and stand
in the section they belong to. File:line references are to `4c1fd247`. The rename the note waits for is built since
([rename-sternik-ad.md](rename-sternik-ad.md), RN-U1–U11): the program is Sternik AD, and the identifiers the note keeps
(`AdMng.exe`, `%APPDATA%\AdMng`, the `AdMng-…` file names) stay ([ADR-0011](../en/adr/0011-product-name-sternik-ad.md)).
Where a unit found the note out of date, its *As built* paragraph says what was done instead.

**The owner's decision of 2026-12-08.** The next release is **1.0.0** – there is no 0.18.0 – and it is the **first
Store submission**: it carries the rename, everything built since 0.17.0 and the Store package, and it waits for M3, M4
(if P4 needs it), M5 and M6 and for the identity the owner copies from Partner Center (section 9 step 3). It does not
wait for code signing: the Store signs the package it distributes (D11), and the zip stays unsigned until SignPath is
ready. No text a user sees names the previous names any more in 1.0.0 (the rename note's unit V1 removes its transition
texts). The units run MV, M3, M4, M5, M6, V1; the owner's steps 1–6 of section 9 can run beside them from now on.

**The owner's decision of 2026-12-08 in the evening** overrides the packaging of the morning's: **1.0.0 is released now,
without the Store package**, and the Store edition comes later in a release of its own. What stays: the version is 1.0.0
(there is no 0.18.0), 1.0.0 does not wait for code signing (the zip stays unsigned), and no text a user sees names the
previous names. What moves after 1.0.0: the review of M3's Store-only parts (the install test, the AppData matrix, the
wording of F1 and F2), the owner's Q8, M5 (release integration), M6 (the privacy policy and the listing) and the identity
the owner copies into `identity.json`, which stays `null` until then. The CI job `msix` keeps building and install-testing
the package with the CI test identity on every push, and it must stay green: a green CI run is a release gate of 1.0.0
too. What 1.0.0 carries of M3 is what the zip edition runs – the edition line (*Edition: zip archive*), the problem
report's line and the PowerShell window in Documents (M3's review, section 7).

How sure each statement is:

- statements about this repository carry a `file:line` reference and were read in the code or the workflow files;
- statements about MSIX, the manifest schema, `makeappx`/`makepri`/`signtool`, Partner Center and the Store policies come
  from Microsoft documentation. **learn.microsoft.com could not be reached from the design session** (the host is outside
  the session's allowed network), so:
  - **[search]** marks a fact taken from web-search summaries of the page named in section 13 (not the full page);
  - **[verify]** marks a fact from memory. Nothing marked [verify] is a basis for a decision without a check: M2 checks it on
    the Windows runner, or the owner sees it in Partner Center;
  - the session that builds M2 should have learn.microsoft.com among its allowed hosts, so the [verify] items can be read
    on the full pages (the owner allows it in the environment's network settings).
- **MV (2026-12-08):** learn.microsoft.com was reachable. Four readers checked every [verify] item – and the [search]
  items beside them – on Microsoft's full pages: 91 items, 1 wrong, 38 partly right, 37 confirmed, 15 that no
  Microsoft page answers. Each correction is made where its statement stands, with an inline *MV* note; [verify] stays
  only where no page answers, with what settles it; section 12 lists the 39 corrections, the open items and the other
  findings with where each went.

## 1. Goal and the owner's words

Owner request (Polish, verbatim): *„jeszcze dodatkowo będę chciał wydać aplikację do sklepu Microsoft zgodnie z tą
instrukcją”*, followed by generic instructions written for a C++ app: register an individual developer account in Partner
Center (storedeveloper.microsoft.com, identity verification), *Apps and games → New product → MSIX or PWA app*, reserve the
name, read *Product management → Product identity* (`Name`, `Publisher`, `PublisherDisplayName`) for the manifest; package as
MSIX with a Visual Studio *Windows Application Packaging Project*, or a hand-written `AppxManifest.xml` with `runFullTrust` and
`makeappx.exe pack`, or the MSIX Packaging Tool; the install folder is read-only, so write only to `%APPDATA%`/`%LOCALAPPDATA%`;
the Store package need not be signed (the Store re-signs it); submission: pricing and availability, properties, age rating
(IARC), packages, store listings, submit; certification takes hours to 2–3 working days and `runFullTrust` may need a short
justification; every update raises the version, builds a new package, *Update* in Partner Center, users update automatically.

In English: publish the desktop program in the Microsoft Store. The instructions end with a question (which build
environment), which this note answers for our case: **not C++ and not Visual Studio** – a WPF app on .NET 10, built with the
`dotnet` CLI on Linux and Windows runners, published self-contained by `.github/workflows/release.yml`. The generic steps are
adapted below; the Partner Center part the owner does by hand is in section 9.

**The name.** The owner chose to rename the program from "AD Manager" to **Sternik AD** (2026-12-02); a scope note for the
rename was being written then and was not in the repository yet (written and built since, see the state line). This
note uses "Sternik AD" for everything the Store shows (D25) and keeps every identifier (`AdMng.exe`, `%APPDATA%\AdMng`,
the `AdMng-…` file names), as the rename plans to. Nothing of the Store submission waits for the rename except the name
reservation and the listing (section 9, D29).

## 2. What we start from (facts in the code)

| Fact | Where |
|---|---|
| The release publishes one self-contained single file for win-x64: `dotnet publish src/AdMng.App/AdMng.App.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:Version=<version> -o publish` | `.github/workflows/release.yml:248-253` (CI the same without `-p:Version`, `.github/workflows/ci.yml:146-149`) |
| No `IncludeNativeLibrariesForSelfExtract`, `IncludeAllContentForSelfExtract`, `EnableCompressionInSingleFile` or trimming anywhere: managed code runs from the bundle, native libraries lie beside the exe, **nothing is extracted to `%TEMP%` at run time** | searched in all `*.props`, `*.csproj`, `*.yml` |
| The zip holds the **top-level files** of the publish folder without `.pdb` (no `runtimes\` subfolders) plus `LICENSE` and `NOTICE`, and the unpacked zip is smoke-tested ("the program that ships is the one tested", audit DLR-3) | `release.yml:295-305` (the selection rule is `:304`), `release.yml:312-329` |
| Size: `AdMng.exe` 174.0 MB, the publish folder 196.2 MB (CI, Windows job of 2026-12-01, the line printed by the layout step); the CI artifact archive 82.4 MB | `ci.yml:159-170`; `docs/en/adr/0010-powershell-window-embedded-engine.md:219-222` |
| The CI artifact `AdMng-win-x64` is the whole `publish/` folder, 14 days; the release artifact `release-files` is `dist/`, 7 days | `ci.yml:171-175`, `release.yml:330-334` |
| The Windows jobs have a 100-minute limit with a written budget (tests at their limits 85, the rest about 10) | `ci.yml:56-64`, `release.yml:197-200` |
| Runner: `windows-latest` is today the image `windows-2025-vs2026`, Microsoft Windows Server 2025, build 10.0.26100. *MV:* `windows-latest`, `windows-2025` and `windows-2025-vs2026` are one image (20261129.326.1); its readme lists the Windows SDK (10.1.26100.9457, installed 10.0.26100.0), not the single tools – M2's run listed them (D1) –, and announces that the `vs2026` label is deprecated from December 2026 (the image's name may change) and that D: is formatted with ReFS from 30 November 2026 (packages install to C:, so nothing changes for us) | CI logs of 2026-12-01 (image header and the R1 measurement line of the PowerShell engine tests); the runner image's readme (`actions/runner-images`, `Windows2025-VS2026-Readme.md`) |
| The PowerShell engine runs from the single file; `$PSHOME` = the program's folder (`AppContext.BaseDirectory`), where `powershell.config.json` (excluded from the bundle) and `AdMng.PowerShell.dll-Help.xml` lie | `src/AdMng.PowerShell/PowerShellEnvironment.cs:56-70`, `src/AdMng.App/AdMng.App.csproj:42-44`, `src/AdMng.PowerShell/Commands/AdmCommands.cs:42-47`, `docs/en/adr/0010-powershell-window-embedded-engine.md:193-214` |
| The engine reads package identity only in `Utils.IsMSIXInstallation`, whose only caller is the console host (`Microsoft.PowerShell.ConsoleHost`), which AD_MNG does not use – the engine behaves the same in a package; only `$PSHOME` moves | review of the draft: IL scan of `System.Management.Automation` 7.6.10 |
| The smoke test asserts `$PSHOME` = `AppContext.BaseDirectory` and the config file there | `src/AdMng.App/SmokeTest.PowerShell.cs:100-117` |
| No code sets the PowerShell runspace's location: the runspace opens at `PowerShellSession.cs:587` and nothing calls `SetLocation`; `Set-Location` is only on the allow-list. So the location is the process's current directory, and `Export-AdmList` resolves a relative path against it; the guide shows one (`Export-AdmList existing.csv`) | `src/AdMng.PowerShell/PowerShellSession.cs:576-593`, `src/AdMng.PowerShell/Guards/CommandGuards.cs:38`, `src/AdMng.PowerShell/Commands/ExportAdmListCommand.cs:104-110`, `docs/en/POWERSHELL.md:230` |
| Settings: `%APPDATA%\AdMng` (`--settings-dir` overrides it; the smoke test uses `%TEMP%\AdMng-smoke-<guid>`) | `src/AdMng.App/Services/AppPaths.cs:15-19`, `src/AdMng.App/StartupOptions.cs:4-10`, `src/AdMng.App/SmokeTest.cs:91,99` |
| How the settings folder is written: `settings.json` as `settings.json.tmp` + `File.Move(…, overwrite: true)`; the journal `correspondence/journal.txt` is **appended in place** (`FileMode.Append`), pruned by a temporary file + move, renamed aside to `journal-<date>.old` after a key reset; `journal.key` by a temporary file + move; `message-images/` gets new files | `src/AdMng.Presentation/Settings/JsonSettingsStore.cs:150-153`, `src/AdMng.Presentation/Correspondence/CorrespondenceJournal.cs:22-24,405-411,458-472,476-492,584-602`, `src/AdMng.Presentation/UserMessages/MessageImageStore.cs:38,58` |
| The journal folder is shown to the operator ("Sprawdź Outlooka") | `CorrespondenceJournal.cs:72-73` |
| DPAPI, CurrentUser scope, for the journal key | `src/AdMng.App/Correspondence/DpapiKeyProtector.cs:25,34` |
| Temp files: WebView2 user-data folder `%TEMP%\AdMng-WebView2-<pid>-<guid>` | `src/AdMng.App/Services/WebView2Host.cs:33,117-118,135` |
| Temp files **opened by another process**: Outlook inline images `%TEMP%\AdMng-Outlook-<pid>-<random>\…` passed by path to `Attachments.Add` in Outlook's process | `src/AdMng.Outlook/OutlookTempFiles.cs:8-13,24-26`, `src/AdMng.Outlook/OutlookMailBuilder.cs:573-587` |
| Temp files **written by another program**: the ADMX package extractor copies an MSI or EXE into `Directory.CreateTempSubdirectory("admng-admx-")` and runs `msiexec /a` or the Office extractor on it. A downloaded Edge CAB is written to `%TEMP%\admng-<guid>.cab` but unpacked **in our process** through Windows' cabinet library (no tool runs) | `src/AdMng.App/GroupPolicy/WindowsPolicyPackageExtractor.cs:10-27,49,200`, `src/AdMng.Presentation/GroupPolicy/AdministrativeTemplates/PolicyTemplatePackageLoader.cs:253-262` |
| Temp files **read from another program**: Office clipboard images `%TEMP%\msohtmlclip<n>\…` | `src/AdMng.Presentation/UserMessages/PastedImageFileSource.cs:6-13,25-27` |
| Process launches: `mstsc.exe`, `mmc.exe compmgmt.msc`, `eventvwr.exe` from `Environment.SystemDirectory` – `Process.Start` with `__COMPAT_LAYER=RunAsInvoker`, or `CreateProcessWithLogonW(LOGON_NETCREDENTIALS_ONLY)` with the window's credential; the default browser (`UseShellExecute`) for the loopback preview and the WebView2 download page. No launch of `cmd.exe` or `powershell.exe`, no relaunch of itself | `src/AdMng.Remote/WindowsLocalToolLauncher.cs:11-20,44-85,86-110`, `src/AdMng.Remote/RemoteCommands.cs:133-145`, `src/AdMng.App/Services/LoopbackBrowserPreview.cs:71`, `src/AdMng.App/Controls/HtmlPreviewView.xaml.cs:273` |
| COM late binding to classic Outlook: `GetActiveObject`, else `Activator.CreateInstance` | `src/AdMng.Outlook/OutlookClient.cs:333-371` |
| Registry: reads only (PowerShell policies, Windows build); no write anywhere in the app | `src/AdMng.App/PowerShell/WindowsPowerShellPolicySource.cs:31-34`, `src/AdMng.App/Readiness/WindowsComputerInfo.cs:46`; no `CreateSubKey`/`SetValue` on a `RegistryKey` in `src/` outside the Watchdog |
| Internet: only on request – vendor ADMX downloads (Edge, Chrome, Firefox via `api.github.com`), pinned hosts – and *Check HTTP URLs* of the PKI overview (AIA/CDP/OCSP, no credentials) | `src/AdMng.Core/GroupPolicy/AdministrativeTemplates/VendorTemplateCatalog.cs:32-40,48-66`; README privacy policy `README.md:3671-3681` |
| **No self-update**: no updater in the code; the engine's update check is off (`POWERSHELL_UPDATECHECK=Off`); the README says "no automatic updates" | `src/AdMng.PowerShell/PowerShellEnvironment.cs:49-50`, `README.md:289,3680` |
| Logging: the Debug provider and the in-memory buffer of the problem report (`DiagnosticLoggerProvider`); no file log | `src/AdMng.App/AppHost.cs:77-82` |
| Version: `VersionPrefix` 0.17.0; the About box and the problem report show `AppVersion.Display` ("0.17.0 (abc1234)"); the About text is built in the main window's code-behind | `Directory.Build.props:12-15`, `src/AdMng.Presentation/Shell/AppVersion.cs:5-24`, `src/AdMng.App/Views/MainWindow.xaml.cs:391-394`, `src/AdMng.Presentation/Diagnostics/ProblemReportViewModel.cs:45` |
| The window title is the name of Microsoft's snap-in: `App.Title` = "Active Directory Users and Computers" / "Użytkownicy i komputery usługi Active Directory", used in the main and connection window titles | `src/AdMng.Presentation/Resources/Strings.resx:74-75`, `Strings.pl.resx:74-75`, `src/AdMng.Presentation/Shell/ShellViewModel.cs:188-191`, `src/AdMng.App/Connections/ConnectionNavigator.cs:89` |
| Without a domain the program shows only the connection window (connect, delete a profile, find domain controllers); settings, the language, the theme and *About* are in the main window, after connecting | `src/AdMng.App/Views/ConnectWindow.xaml`, `MainWindow.xaml.cs:391-394` |
| Runs as invoker, never elevates; Windows 10/11 compatibility GUID; `longPathAware` | `src/AdMng.App/app.manifest:8,15` |
| Supported systems: Windows 10 22H2 / Windows 11 / Windows Server 2019+ | `README.md:3479` |
| Not signed yet; SignPath Foundation signing in preparation; signed MSI planned in phase 7; "an installer next to the zip" is a 1.0 criterion – *owner, 2026-12-08: 1.0.0 does not wait for signing, and the road to 1.0 of GOALS is rewritten in V1 (its criteria become goals after 1.0)* | `README.md:3498-3500,3654-3664`, `README.md:883-891`, `docs/en/GOALS.md:99-103` |
| The README's *Privacy policy* is a subsection of *Code signing policy* and opens with SignPath Foundation's template sentence | `README.md:3654,3671-3674` (and `README.pl.md:3573,3590-3593`) |
| New dependencies need an OSI licence (SignPath requires open source); the Windows App SDK licence was found not to be OSI | `CLAUDE.md` (Conventions, License), `docs/dev/v-interface-renewal.md:199` |
| The app icon: SVG sources rendered by Node + Playwright + Pillow into `AdMng.ico` and `docs/assets/admng-icon-256.png` | `tools/icon/build-icon.sh:2-5,31-32`, `tools/icon/admng-icon.svg`, `tools/icon/admng-icon-small.svg` |
| README pictures: seven are 1440×900 (01, 02, 10, 23, 29, 32, 36), the other seven smaller (measured); CI renders any set on demand in English or Polish (*Run workflow*, `screenshots_language`) | `docs/assets/screenshots/`, `ci.yml:9-17,205-219` |
| Release files are listed in the notes by `notes.py downloads()` and counted in `releasing.md` ("six files"); in the two-step release the notes are rendered at *publish* time, while the build uses the commit named by the marker | `tools/release/notes.py:92-113`, `docs/dev/releasing.md:37-46,97-98` |
| `release.sh check` runs `check_docs.py` and `check_release.py` only; there are no Python tests under `tools/` | `tools/release/release.sh:175-180` (`run_checks`) |

## 3. Packaging (D1–D11, D30)

**D1. Tools: `makeappx.exe`, `makepri.exe` and `signtool.exe` of the Windows SDK on the Windows runner, driven by two
PowerShell scripts.** `tools/packaging/build-msix.ps1` stages the files, fills the manifest, makes `resources.pri` and packs
the `.msix`; `tools/packaging/test-msix-install.ps1` signs a copy with a throwaway certificate, installs it, runs the packaged
smoke test and uninstalls it. CI and the release call the same two scripts. The SDK folder is found at run time (the newest
`%ProgramFiles(x86)%\Windows Kits\10\bin\10.*\x64\makeappx.exe`).
- The image is known (section 2: `windows-2025-vs2026`); whether its Windows SDK has all three tools is **[verify]** and is
  the first thing M2 checks (its first CI run lists the SDK folders) – *settled in M2: all three and the certification
  kit are there (10.0.26100), so the fallback below is not used (M2's As built). MV: the image's readme lists only the
  Windows SDK (10.1.26100.9457, installed 10.0.26100.0), not the single tools or the kit, so M2's run is the proof, and
  each run of the job `msix` repeats it (`Find-WindowsSdkTool` fails when a tool is missing)*.
- **Fallback** if a tool is missing: the NuGet package `Microsoft.Windows.SDK.BuildTools`, which carries the same tools. Its
  licence is Microsoft's, **not OSI**. It would be a build tool only – fetched by the script from nuget.org with a pinned
  version and a pinned SHA-256, unpacked into the runner's temp folder, never a `PackageReference`, nothing of it in any
  package – and only with the owner's consent (**Q16**).
- **Windows App Certification Kit.** M2 runs `appcert.exe test` on the package as a **non-blocking** diagnostic and keeps its
  XML report as an artifact (the kit lies under `Windows Kits\10\App Certification Kit` – *settled in M2: the image has
  `appcert.exe` 10.0.26100 there, run as `appcert.exe reset`, then `appcert.exe test -appxpackagepath <package>
  -reportoutputpath <xml>` (M2's As built)*). Partner Center runs its own checks; the kit's report tells us early what
  they may flag (for example the names `msiexec`, `mmc.exe` in the binary, if its *blocked executables* test applies to
  full-trust apps – *settled in M2: it does; it lists the process-launch functions and the PowerShell engine's names in
  the full-trust package as FAIL, which does not count against the overall PASS (M2's As built). MV: Microsoft lists it
  among the kit's "current optional tests" of desktop apps, "informational only and will not be used to evaluate your
  app during Microsoft Store onboarding" – so it is no certification risk; the kit runs as an administrator in an
  interactive session and writes an HTML and an XML report, as on the runner*).
- *Not taken:* a Windows Application Packaging Project (`.wapproj`) – it needs Visual Studio's MSBuild (not `dotnet build`)
  and would break `dotnet build AdMng.slnx` on Linux (`CLAUDE.md`, Commands). Single-project MSIX (`EnableMsixTooling`) – it
  comes with the Windows App SDK build tooling, whose licence is not OSI (`docs/dev/v-interface-renewal.md:199`). The MSIX
  Packaging Tool – a GUI wizard, not reproducible in CI. Partner Center's other app type, **"EXE or MSI app"** – it needs an
  installer signed by a public certificate authority at a versioned HTTPS address, and the Store does not update such an app
  (the app or its installer must) – *MV: confirmed ("Publish your MSI/EXE app": a versioned HTTPS address whose binary
  never changes, every PE file signed by a CA of the Microsoft Trusted Root Program, a silent installer; "The Store does
  not provide these updates automatically"; MSI and EXE are not re-signed)*; we have neither a signed installer (phase
  7) nor an updater (D18), and MSIX gives automatic updates, so MSIX is the right type.

**D2. The package holds exactly the zip's program: the same single-file publish, the same top-level files, the same bytes.**
Content = the top-level files of `publish/` without `.pdb` (the selection rule of `release.yml:304`), `LICENSE`, `NOTICE`,
`AppxManifest.xml`, `Assets\*.png`, `resources.pri`.
- **One rule, written once.** The selection moves into a small script function (`tools/packaging/Select-ProgramFiles`, in the
  module the two MSIX scripts import) that the zip step of `release.yml` uses too. CI builds no zip, so the CI install test
  compares the package's file list with **the output of that function** for the CI publish folder, plus the four packaging
  items – not with a zip.
- **The release packs from the zip itself** (D9): the release's MSIX job unpacks `AdMng-<version>-win-x64.zip` and packs those
  files, so the package's program files are the zip's bytes by construction.
- **Signed program.** Once SignPath signs `AdMng.exe` (`README.md:3654-3664`), the MSIX is made from the **signed** exe (in the
  release: from the zip that holds it), or "the same bytes" no longer holds. Packing from the zip keeps this true without a
  further change.
- Why single file and not a folder publish:
  - it is the layout that is tested (smoke test, layout step, unpacked-zip smoke test) and red-teamed (R1): `$PSHOME` is the
    program's folder, no `Modules` folder exists beside the program, `Import-Module` is refused (ADR-0010 "The publish
    layout"). A folder publish would put `System.Management.Automation.dll` and the `runtimes\*\lib\net10.0\Modules` manifests
    into the package – a different engine layout that ADR-0010 never checked;
  - nothing is extracted at run time (section 2), so the read-only install folder costs nothing;
  - the cost: Store updates are differential by 64 KB blocks of the package's block map (*MV: confirmed – "only changed
    64 KB blocks are downloaded on update", the block map hashing each uncompressed block; said of MSIX updates in
    general*), and a single-file bundle
    shifts most blocks when any assembly changes, so each update is close to a full download (about the size of the
    compressed program, ~80 MB). Accepted; **Q11** revisits it with measurements.

**D3. The manifest is a committed template; the identity is a committed file, not repository variables.**
- `packaging/msix/AppxManifest.xml` with the placeholders `@IDENTITY_NAME@`, `@PUBLISHER@`, `@PUBLISHER_DISPLAY_NAME@`,
  `@DISPLAY_NAME@` and `@VERSION@` (the debian changelog already uses the `@VERSION@` style).
- `packaging/msix/identity.json`: `displayName`, `identityName` (Partner Center *Package/Identity/Name*, which Partner Center
  generates in the form `<digits><Publisher>.<App>`, e.g. `12345Example.SternikAD`), `publisher` (*Package/Identity/Publisher*,
  `CN=<GUID>`), `publisherDisplayName` (*Package/Properties/PublisherDisplayName*), `packageFamilyName` and `storeId` (for
  checks and the README link). All are public – the Store shows them, and every installed package carries them in its
  manifest – so they belong in the repository: reviewable in a commit, the same in every build of a tag, checked by
  `release.sh check`, available to forks. Repository variables would be invisible to `release.sh check`, to local builds and
  to a rebuild of an old tag.
- `identityName` allows only letters, digits, `.` and `-`, 3–50 characters (the schema's package name type) – *settled
  in M2 from the source of the schema's `Identity` page: so, and no device name such as `CON` or `COM1` (M2's As
  built)*; the underscore separates the fields of a package full name, so it never appears in a name. *MV: right but
  incomplete – the live Windows 10 page of `Identity` shows only a placeholder, and the Windows 8 page of the package
  schema (`appxmanifestschema/element-identity`) lists all of the rule: besides the device names (and `.`, `..`) a name
  cannot begin with a device name and a period (`con.`, `prn.`, `aux.`, `nul.`, `com1.`–`com9.`, `lpt1.`–`lpt9.`) or
  with `xn--`, cannot end with a period and cannot contain `.xn--`, in any case of the letters. Partner Center
  generates the name, so a valid name is expected, but `identity.json` is typed by hand: `check_msix.py identity` and
  `Get-MsixIdentity` of the module now refuse every such form (MV's As built, section 7).*
- The package family name is **computed, not trusted**: `<identityName>_<publisher id>`, where the publisher id is the first
  8 bytes of SHA-256 over the UTF-16LE `Publisher` string, read as 65 bits (a zero bit appended) in 13 groups of 5 over the
  alphabet `0123456789abcdefghjkmnpqrstvwxyz`. Checked in the design session against two known families: the Microsoft
  Corporation publisher gives `8wekyb3d8bbwe` and the Microsoft Windows publisher `cw5n1h2txyewy`. `check_msix.py` computes it
  and compares it with `packageFamilyName` (a mistyped value fails `release.sh check`).
- Until the owner has reserved the name, the identity fields are `null`. The script then packs with a **CI test identity**
  (`AdMng.CiTest`, `CN=AdMng CI Test`, `Sternik AD (CI test)`) so that M2 can be built and tested at once, and the release
  attaches **no** `.msix` (D10).
- Version: `X.Y.Z` → `X.Y.Z.0`. The fourth part is reserved for the Store and must be 0 (*MV: confirmed, with the other
  two rules below, on "App package requirements for MSIX app"*); each part ≤ 65535; a
  version with a suffix (`1.0.0-rc.1`) gets no Store package (its `1.0.0.0` would collide with the final `1.0.0`). Whether
  Partner Center accepts a first part of 0 (`0.18.0.0`): the web search found no rule against it, and the early validation
  of section 9 step 5 settles it (**Q10**) – *settled in M2 from the page's source: the first part cannot be 0, so no
  Store package before 1.0.0; sideloading takes 0.x (M2's As built). MV: confirmed on the live page, which adds that
  packages may be submitted in any order ("you are not limited to providing higher-versioned packages with each
  subsequent submission") and that the Store delivers the highest-versioned package a device qualifies for. The owner's
  decision of 2026-12-08 makes 1.0.0 the first Store package*.

The template (M2 checks every attribute name against the schema and the extension syntax – *settled in M2: makeappx packs
it with its schema validation on, and Windows registers the alias and starts the program through it (M2's As built)*):

```xml
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:uap3="http://schemas.microsoft.com/appx/manifest/uap/windows10/3"
         xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap uap3 desktop rescap">
  <Identity Name="@IDENTITY_NAME@" Publisher="@PUBLISHER@" Version="@VERSION@" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>@DISPLAY_NAME@</DisplayName>
    <PublisherDisplayName>@PUBLISHER_DISPLAY_NAME@</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources>
    <Resource Language="en-us" />
    <Resource Language="pl-pl" />
  </Resources>
  <Applications>
    <Application Id="AdMng" Executable="AdMng.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="@DISPLAY_NAME@" Description="Console for on-premises Active Directory"
                          BackgroundColor="transparent"
                          Square150x150Logo="Assets\Square150x150Logo.png" Square44x44Logo="Assets\Square44x44Logo.png">
        <uap:SplashScreen Image="Assets\SplashScreen.png" />
      </uap:VisualElements>
      <Extensions>
        <uap3:Extension Category="windows.appExecutionAlias" Executable="AdMng.exe" EntryPoint="Windows.FullTrustApplication">
          <uap3:AppExecutionAlias>
            <desktop:ExecutionAlias Alias="AdMng.exe" />
          </uap3:AppExecutionAlias>
        </uap3:Extension>
      </Extensions>
    </Application>
  </Applications>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
```

*After M1:* the `uap:SplashScreen` line is left out – the schema makes it optional and M1 renders no splash picture (M1's
*As built*).

**D4. Target device family: `Windows.Desktop`, `MinVersion="10.0.19041.0"`, `MaxVersionTested` = the build of the runner
the install test runs on.** 19041 is the base build of Windows 10 2004–22H2 (22H2 reports 19045), so the README's
"Windows 10 22H2" is covered without excluding the 21H2 LTSC builds that share it. `MaxVersionTested` starts at
`10.0.26100.0`, the build of today's runner (section 2); the install test prints the runner's build and fails when it is
newer than the template's value, so an image change is seen and the value follows it. What the Store edition does
**not** reach: Windows Server (no Microsoft Store app on Server – *MV: Microsoft states it only for Server 2019 ("The
Microsoft Store and the Microsoft Store for Business are not supported on Windows Server 2019"); for Server 2022 and
2025 no page says either way, so it stays an assumption* **[verify on a Server 2022/2025 test machine or the pilot]**),
Windows 10/11 LTSC (*MV: LTSC leaves out the in-box Windows apps and Microsoft says Store support "might be limited",
not that there is none*), and computers where the organization blocks the Store – the zip stays for them (D20). *MV:*
Windows Server 2019 cannot take the package at all, not even by sideloading: its build is 17763, below `MinVersion`
10.0.19041, and Microsoft's page on MSIX on Server 2019 lists `windows.appExecutionAlias` among the extensions it does
not support; the README's "Windows Server 2019+" holds for the zip only, which M7's text says.

**D5. Capabilities and extensions: `runFullTrust` and one app execution alias – nothing else.**
- `runFullTrust` (restricted capability): the app is a Win32 full-trust process (`EntryPoint="Windows.FullTrustApplication"`).
  Partner Center asks for a justification (text in section 5). An account may first have to be **allowed** to submit it
  (D21, section 9 step 5) – *MV: not any more: the justification goes on* Submission options *and the reviewers decide
  it in certification (D21, section 9 step 7)*.
- `windows.appExecutionAlias` with the alias `AdMng.exe`: the packaged program can be started by name from a console or
  `Win+R` **with arguments and with its package identity** – for operators (`AdMng --lang en`, `--settings-dir` for a second
  set of settings) and as the install test's fallback launch path (D8). Running `AdMng.exe` from its `WindowsApps` folder
  directly would start it *without* package identity **[verify]** – *settled in M2: not so, a direct start has the
  identity too (M2's As built). MV: no Microsoft page covers a direct start of an installed package's executable (the
  WinApp CLI page's "will not give it identity" is about loose files from a build folder), so the runner's observation
  of run 47983326517 is the only evidence; nothing relies on it.*
- *MV:* an app has at most one alias per application; when two installed apps register the same alias, the last one
  registered wins, and users can turn an alias off in Settings (*App execution aliases*). So `AdMng` typed in a console
  can start another program or none; M7's operator text says so and names the full path of the alias folder as the
  fallback.
- Not needed: `windows.fullTrustProcess` (that is for a UWP app starting a Win32 part), file type or protocol associations,
  a startup task, firewall rules (the loopback preview listens on 127.0.0.1 only), a COM server registration (the app is only a
  COM client), `allowElevation` (never elevates, `app.manifest:8`), the network capabilities `internetClient` /
  `privateNetworkClientServer` (a full-trust process is not limited by them – *MV: confirmed, the network capabilities
  "apply only to AppContainer apps"*; declaring them would only add lines to the Store page), and any virtualization
  element (D14).
- *MV:* for a `MinVersion` of 10.0.19041 or later Microsoft now prefers `uap10:RuntimeBehavior="packagedClassicApp"`
  with `uap10:TrustLevel="mediumIL"` on the `Application` to `EntryPoint="Windows.FullTrustApplication"`; the older
  form stays valid. The template keeps it: M2 installed, activated and certified the package with it, `check_msix.py`
  pins it, and a switch gains nothing for a desktop program – a later unit may switch together with the pin and an
  install test.
- No package dependencies: .NET is self-contained, WPF carries its own `*_cor3.dll` runtime copies, WebView2 is the system's
  Evergreen runtime (not a package dependency).

**D6. Visual assets: a minimal set, generated from the project's own SVG and committed; a check verifies them.**
- Generator: `tools/icon/build-msix-assets.sh`, the same renderer as `build-icon.sh` (Node + Playwright for the SVG, Pillow for
  padding and composition): `admng-icon-small.svg` for target sizes 16–24, `admng-icon.svg` for the rest. Output:
  `packaging/msix/Assets/`, committed like `AdMng.ico` (the renderer is not byte-reproducible, so CI does not re-render; it
  checks).
- The set is the minimum the manifest names, about 17 files (sizes are **[verify]** against "App icons and logos"; M1 adds a
  file only when the guidance or the WACK report asks for it) – *settled in M1*, which read the guidance and built 52
  files (M1's *As built*); *MV: the live page "Construct your Windows app's icon" (updated 2026-07-27) asks "at
  minimum" for the 100, 200 and 400 % scales of `Square44x44Logo` and `Square150x150Logo`, so MV adds the two 400 %
  pictures (176 and 600 px) – 54 pictures of `packaging/msix`, 53 of them in the package; and the kit's "App
  resources" test refuses a picture of 204,800 bytes or more, which `check_msix.py assets` now checks for the pictures
  of the package (the largest, the 600 px tile, has 83,360 bytes)*:

  | Manifest name | Use | Files (pixels) |
  |---|---|---|
  | `Square44x44Logo` | Start list, taskbar, title bar | `.scale-100`, `.scale-200` (44, 88); `.targetsize-16/24/32/48/256` and each again `_altform-unplated` (no accent-colour plate on the taskbar) – *settled in M1: 14 target sizes (16–256) × 3 variants (plated, `_altform-unplated`, `_altform-lightunplated`); MV: and `.scale-400` (176)* |
  | `Square150x150Logo` | medium tile (Windows 10 Start) | `.scale-100`, `.scale-200` (150, 300) – *MV: and `.scale-400` (600, the icon at 400)* |
  | `StoreLogo` | package logo | `.scale-100`, `.scale-200` (50, 100) – *settled in M1: `.scale-100/-125/-150/-200/-400` (50, 63, 75, 100, 200)* |
  | `SplashScreen` | named by the schema of `uap:VisualElements`, never shown for a desktop app – *settled in M1: optional, left out*; *settled in M2: `makeappx` takes the manifest without it (M2's As built)* | `.scale-100` (620×300) |
  | Store listing art (not in the package) | Partner Center *Store logos* | 300×300 app tile icon → `packaging/msix/listing/` |

  No wide, small or large tiles (optional, and Windows 11 has no tiles).
- Plated tiles: the icon at about 66 % of the tile, transparent background (`BackgroundColor="transparent"`), so the user's
  accent colour or the Start background shows behind it. Only our own art (`CLAUDE.md`: never third-party icons).
- `resources.pri` indexes **`Assets\` only**: the script copies `Assets\` and the manifest into a separate folder, runs
  `makepri createconfig /dq en-US_pl-PL` and `makepri new` there, and copies `resources.pri` into the staging folder – so
  makepri never walks the 170 MB program files – *settled in M2: a PRI is needed (makeappx refuses the manifest without
  it, because only the qualified files exist); built as `makepri createconfig /cf <file> /dq lang-en-US /pv 10.0.0 /o`
  with the config's `<packaging>` element removed (so one `resources.pri` holds every scale) and `makepri new /pr
  <folder holding Assets\ alone> /cf <file> /mn <manifest> /of resources.pri /o`; no staging folder – makeappx packs
  from a mapping file (M2's As built)*.
- `tools/packaging/check_msix.py` (Python standard library, run by `release.sh check` and so by the CI job `checks`): every
  asset the template names exists in every listed variant with the right pixel size (PNG header), the template is well-formed
  XML with exactly the five placeholders, `identity.json` is all-null or all-set with a `CN=` publisher, a valid
  `identityName` (D3) and a `packageFamilyName` equal to the computed one, and the version mapping of `VersionPrefix` is
  valid. It has a **self-test** (`check_msix.py --self-test`, also run by `release.sh check`): the PNG size reader on two tiny
  fixtures, the two known publisher ids of D3, a bad identity name, a suffix version, a part > 65535 – the repository has no
  Python test runner, so the check tests itself. *Built in M2 with more: the template check also pins where each
  placeholder stands, x64, the application with its pictures and its alias, the device family with `MinVersion` as the
  only dependency, the languages, and nothing beside them – no package-level extension (firewall rules, a COM server),
  no package dependency, nothing in `Properties` but the names and the logo (D5, D14) –, and `identity.json` also needs a
  Store ID (M2's As built)*.

**D7. Upload a plain `.msix`, not an `.msixupload`.** An `.msixupload` is a zip of the package and its `.appxsym`
symbols for Partner Center's crash stacks (*MV: confirmed – without the `.appxsym` Partner Center has no crash
analytics; the error for a package that is no `.msixupload` applies to UWP apps only*). We ship no symbols in the zip
either (`release.yml:302-304`), a plain `.msix` is accepted by the Packages page (*settled in M2 from the sources of
Microsoft's pages: the Packages page takes `.msix` and recommends `.msixupload` – M2's As built*), and one file is
simpler to check (`SHA256SUMS.txt`). Symbols are a later option (**Q14** discusses crash data).

**D8. The install test: a test-signed copy of exactly the uploaded package, installed on the Windows runner, started the way
Start starts it, runs the smoke test with package identity.** `test-msix-install.ps1`:
1. creates a throwaway code-signing certificate whose subject is **the manifest's `Publisher`** (the Store `CN=<GUID>` once
   D3's identity is set, else the CI test identity): `New-SelfSignedCertificate -Type Custom -Subject <Publisher>
   -KeyUsage DigitalSignature -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3","2.5.29.19={text}")` in
   `Cert:\CurrentUser\My` ("Create a certificate for package signing" – *settled in M2: that page's source gives the
   same line, and the runner signs and installs with it (M2's As built)*). Its private key never leaves the runner
   and is never exported; only the public `.cer` goes to `Cert:\LocalMachine\TrustedPeople` (the runner is an administrator);
2. copies the unsigned package and signs the copy (`signtool sign /fd SHA256 /sha1 <thumbprint>`); signing adds
   `AppxSignature.p7x` and changes no file of the program, so the test covers the bytes that are uploaded;
3. `Add-AppxPackage`, then `Get-AppxPackage` → install folder and family name (compared with the computed family name of D3);
4. **seeds** the AppData matrix of F1 (section 4): runs the **unpackaged** `AdMng.exe` of the staging folder with
   `--smoke-test --smoke-appdata seed <folder>`, which writes a settings file, a journal with its key and a message image
   through the program's own code into `%APPDATA%\AdMng-smoke-<guid>\` – the state a computer has after using the zip edition;
5. starts the packaged program through `IApplicationActivationManager::ActivateApplication(<family name>!AdMng,
   <arguments>)` – the path Start uses, so the process gets the working directory Windows gives a packaged app started
   from Start – with `--smoke-test --expect-packaged --smoke-report <workspace>\msix-smoke.txt --smoke-appdata probe
   <folder>`, waits for the process id it returns, and reads the report (the report file is the reliable channel;
   whether `ActivateApplication` passes the arguments was open – if it did not, the run would go through the alias of D5
   and the working-directory fact of probe P8 would move to the pilot) – *settled in M2: it passes them as given (`"two
   words"` as one argument), but the process gets the caller's working directory, not the one Start gives; M3's P8 sets
   the caller's directory or reads it on the pilot (M2's As built). MV: Microsoft documents the application user
   model id, the optional argument string, `AO_NOERRORUI` and the returned process id, and that the app is activated
   "in the current session" – not how a full-trust program receives the string or which working directory it gets: both
   are observations of the runner, not documented behaviour*;
6. checks from **outside** the package what F1 and F2 need (the AppData matrix, the temp probe file), prints the facts
   (Windows build, package size, install time, first-start time, the matrix table);
7. `Remove-AppxPackage`, checks again what is left (the matrix after uninstall; `%LOCALAPPDATA%\Packages\<family name>` gone),
   deletes the probe folders and removes the certificate from both stores. *MV: Microsoft says the per-user data stores
   go with the package, and for virtualized apps the redirected AppData and registry writes; writes to files that
   already existed in the real AppData and writes outside the package stay; `Remove-AppxPackage` removes the package
   for the current user (`-AllUsers` for all). No page names other residue – so P3 lists the whole
   `Packages\<family>` folder and the seeded real folder before and after (D14).*

Runner risks (*settled in M2: neither applies – the image allows sideloading (`AllowDevelopmentWithoutDevLicense` = 1),
and the runner account activates packages from its interactive session (M2's As built)*): sideloading a trusted package
on Windows Server 2025 (allowed by default since Windows 10 2004 / Server 2022 as remembered – *MV: Microsoft documents
that default for Windows 10 2004 and later and Windows 11 only; no page covers Server 2022 or 2025, and the pages of the
`AllowAllTrustedApps` policy still read "not configured" as off. The runner does not depend on it: its image turns
Developer Mode on, which allows sideloading*), and package activation from the runner's session. If activation cannot
work on the hosted runner, M2 keeps steps 1–3 and 7 (install and uninstall prove the package is valid), and the packaged
probe moves to the pilot (the Store subsection of the pilot checklist, M3) – said in the run's summary, not hidden.

**D9. Where it runs: a separate `msix` job in CI on every push, and a separate `msix` job in the release.**
- **CI** (`ci.yml`): job `msix`, `needs: windows`, `runs-on: windows-latest`, `timeout-minutes: 20` (*built with 15 after
  M2's measurement, 25 since M2's review round 2: the scripts' own bounds add up to about 19 minutes*); downloads the
  artifact `AdMng-win-x64` (the publish folder), applies the selection rule of D2, runs both scripts (version from
  `VersionPrefix`),
  uploads `AdMng-win-x64-msix` (the package and the WACK report, 14 days). The Windows job and its 100-minute budget
  (`ci.yml:56-64`) stay as they are; the `msix` job runs only when the Windows job uploaded its artifact (that is, when its
  steps up to the upload succeeded). Packaging problems are found on the push that causes them, not on release day.
  Expected cost: a few minutes of a second runner (download ~80 MB, pack ~200 MB, install, one smoke run of about 60 s,
  WACK) – *measured in M2: 3–4 minutes (build 7–12 s, the install test 138–186 s with two smoke runs and the kit, in five
  runs); the limit is 25 minutes, above the sum of the scripts' own bounds (M2's As built)*.
- **Release** (`release.yml`): the `plan` job gets an output `msix` (`true` when the version has no suffix and
  `packaging/msix/identity.json` **at the release commit** holds the Store identity – read with `git show <sha>:…`). Job `msix`,
  `needs: [plan, build]`, `if: needs.plan.outputs.msix == 'true'`, `timeout-minutes: 20`: downloads `release-files`, unpacks
  the zip, packs exactly its files (D2), runs the install test, uploads `release-msix` (7 days). The `release` job adds `msix`
  to its `needs`, accepts it as skipped (`needs.msix.result == 'success' || needs.msix.result == 'skipped'`), downloads
  `release-msix` when it ran, and `SHA256SUMS.txt` covers the package without change (`release.yml:480-488`). The build job's
  budget (`release.yml:197-200`) is not touched.

**D10. The Store package is attached to the GitHub release as `AdMng-<version>-win-x64.msix` – only when the plan's `msix`
output is `true` (D9).** The owner downloads it from the release page (the provenance is plain: the Store package is the
build of the tagged commit, with its checksum in `SHA256SUMS.txt`) and uploads it in Partner Center (section 9). The download
table says what it is for: *"Package for the Microsoft Store – uploaded in Partner Center; it does not install by double-click
(unsigned). To install, use the Store or the zip."* A workflow artifact alone was not chosen: it expires (7 days in
`release.yml`) and needs an Actions login. The file name keeps the `AdMng-` prefix of the zip (the rename keeps the release
file names).

**D11. No signing of the Store package; SignPath stays for the zip and a later sideload package.** The Store signs the package
it distributes (*settled in M2 from the sources of Microsoft's pages: the Store re-signs MSIX packages and needs no
certificate of a public CA – M2's As built*). A sideload `.msix` for Intune/ConfigMgr signed through SignPath
would need `Publisher` = the SignPath certificate's subject, i.e. a **different identity and package family** from the Store
one – a separate decision for phase 7, not part of this note.

**D30. The first real package is validated in Partner Center right after M2, before any submission.** As soon as
`identity.json` holds the Store identity, CI builds the package with it (D3). The owner uploads that CI package
(`AdMng-win-x64-msix` artifact; *MV: not that package, whose version 0.x the Store refuses, but the validation
candidate built from the same program – the bullets below and section 9 step 5*) to the *Packages* page of a
**draft** submission – Partner Center validates a package on
upload without submitting anything – and then deletes the draft (section 9 step 5). This settles early, without a
release: an identity mismatch, whether a version with first part 0 is accepted (Q10), whether the account may use
`runFullTrust` (D21) (*MV: not settled by an upload, below*), and – if Partner Center counts an uploaded package as
use – the name reservation's deadline.
Whether a deleted draft leaves anything behind (for example a version that later packages must exceed) is **[verify]**;
the CI package carries `VersionPrefix` (`Directory.Build.props:15`, today 0.17.0 – the version already released), which
is never above the next release's version, so the next release still has a number Partner Center accepts. *M2: Q10 is
settled – the Store takes no package whose first part is 0 (M2's As built) – so today's CI package (0.17.0.0) is refused
on its version, and the first submission waits for 1.0.0. Whether the same upload also reports identity or
`runFullTrust` problems is **[verify]** (MV: identity and name errors yes, `runFullTrust` no – below). So until 1.0.0
the owner either uploads the 0.x CI package and expects the version error, or builds a candidate on Windows with
`tools/packaging/build-msix.ps1 -Version 1.0.0` (from the unpacked zip, with the Store identity set) and uploads that
(*superseded by MV below: the candidate is 1.0.65535*); whether a deleted draft keeps that version from the first
submission stays **[verify]** above. Section 9 steps 2, 5 and 7 say so.*

*MV – what the upload shows, and the validation candidate.* Microsoft's pages settle the first question: the upload
reports identity and name errors (*"The name found in the package is not one of your reserved app names"*, a
`Publisher` or `Name` that does not match *Product identity*), but `runFullTrust` is only detected there – the
justification is entered on *Submission options* and the reviewers decide it in certification – so no upload can show
whether the account may use it (D21). The second question stays open: no Microsoft page says what a deleted draft
leaves behind; a user report on Microsoft Q&A (2025-12-04) quotes Partner Center refusing the same package full name
with other content after the package had been deleted, and *"Fix submission failures"* says a package with *"the exact
same package full name as another package you provided"* is refused. So 1.0.0 – the first real Store package, by the
owner's decision – must never be uploaded before its release, and the early validation uses a **validation
candidate** (*superseded 2026-12-08 in the evening: 1.0.0 has no Store package, the first one is a later release,
1.0.1 or higher, and the same holds for it – Q10*):
- a version no release ever has: candidate *n* (1 to 10) is **1.0.(65536 − n).0** – the first is **1.0.65535.0**, the
  next ones count down. It is above 1.0.0.0, as every other Store version is (the first part cannot be 0 and the fourth
  must be 0), and that does not hold 1.0.0 back: Microsoft's package requirements say packages may be submitted in any
  order, and the candidate is never submitted – its draft is deleted with it. Its full name differs from 1.0.0's, so a
  full name the deleted draft may keep blocks nothing a release needs; a second candidate with other content (for
  example after `identity.json` was corrected) takes the next number, because the first one's full name may be kept;
- `tools/packaging/build-msix.ps1 -ProgramFolder <program> -ValidationCandidate <n> -OutputFolder
  artifacts/msix-validation` builds it on a Windows computer with the Windows SDK (makeappx and makepri), in
  PowerShell 7 (`pwsh`; both scripts begin with `#Requires -Version 7.2`, review round 2 of MV), from the CI
  artifact `AdMng-win-x64` with `-AddFile LICENSE, NOTICE` or from an unpacked release zip: `Resolve-PackageBuild` of
  the module gives it the candidate's version, requires the Store identity (a candidate with the CI test identity tells
  nothing) and names it `AdMng-1.0.65535-validation-win-x64.msix`, so it is never taken for a release's package; the
  folder of its own keeps it out of `artifacts/msix`, whose newest package the install test's command takes (`CLAUDE.md`,
  the script's example);
- no release can take a candidate's version: `check_msix.py version` (in `release.sh check`) refuses a `VersionPrefix`
  of 1.0.65526 to 1.0.65535, and `Resolve-PackageBuild` refuses them as `-Version`; the module and the check hold the
  same ten (the self-test reads the module's line);
- the candidate may hold any recent build of the program – the CI artifact of the commit that set the identity is the
  natural one –, and it never stays in a submission: should a candidate ever be published, the Store would give it to
  every device (it would be the highest version) until a release above it. Section 9 step 5 says how to upload it and
  delete the draft.

## 4. App behaviour under MSIX (D12–D20, D28)

**D12. The program knows when it runs from a package, and says so in two places only.**
- `AdMng.App/Services/AppDistribution.cs`: `GetCurrentPackageFullName` / `GetCurrentPackageFamilyName` /
  `GetCurrentPackagePath` (kernel32, `LibraryImport`); `APPMODEL_ERROR_NO_PACKAGE` (15700) means "not packaged". Exposed to
  Presentation as `IAppDistribution { bool IsPackaged; string? PackageFamilyName; }` in
  `AdMng.Presentation/Services/PlatformServices.cs` next to `IAppPaths` (`:82`) (singleton, application-wide; not per
  connection).
- The About box adds one line, *Edition: zip archive* / *Edition: Microsoft Store (MSIX)* (`Ui.EditionArchive`,
  `Ui.EditionPackaged`, en + pl). The About text, built today in the main window's code-behind (`MainWindow.xaml.cs:393`),
  moves into a small Presentation helper (`AboutText.Build(localizer, version, distribution)`) so a Presentation test can
  check it in both editions; the code-behind only shows it.
- The problem report adds `Distribution` (archive / package + family name; the family name is public, no user data)
  (`ProblemReportViewModel.cs:45`).
- Nothing else branches on it, except the settings folder if Q8 chooses the package folder (D14) and the temp root if M4 is
  needed (D15). Store and sideloaded installs are not told apart (that needs WinRT `Package.SignatureKind`; not worth a
  Windows SDK target framework). *MV: the reason is weaker than written – `GetStagedPackageOrigin` (`appmodel.h`,
  Windows 8.1 and later) gives the origin without WinRT. Nothing needs it yet; M3 may add the origin to the problem
  report's `Distribution` line if it costs no more than the call. Its page names `Kernelbase.dll` (library
  `onecoreuap.lib`), not kernel32 as the* `GetCurrentPackage…` *pages do – M3's `LibraryImport` either checks that
  `kernel32.dll` exports it too or names `kernelbase.dll`.* *Built in M3: the origin is in the problem report's line,
  imported from `kernelbase.dll` (the runner gave* DeveloperSigned*), and the imports stay `DllImport` like every native
  call of the App (M3's As built).*
- *Review of M3 (M3R, 2026-12-08): identity alone does not make the Store edition.* A zip `AdMng.exe` that a program of
  another MSIX package starts can inherit that package's identity – P6's child inherited the Store package's –, and the
  first `AppDistribution` would then have named the zip edition *Microsoft Store (MSIX)*. The program is now the Store
  edition only when it runs from the folder of the package whose identity it has (`GetCurrentPackagePath`, the comparison
  of P2, a subfolder counted); otherwise it is the zip edition, and the problem report names the inherited identity
  (*Edition: zip archive (package identity inherited from …)*, `ProblemReport.DistributionArchiveInherited`,
  `IAppDistribution.InheritedPackageFamilyName`), because Windows may then keep its new files under AppData in that
  package's private folder. Reading the edition never stops the start (the main window takes it in its constructor): any
  error gives the zip edition, and without package identity it is one call. The smoke test holds the edition to the
  process (`SmokeTest.CheckEdition`): the zip edition without identity in every smoke run, the package's with
  `--expect-packaged` in the install test's two packaged runs.

**D13. The install folder is read-only – nothing needs to change.** The search for writes next to the program found none:
`AppContext.BaseDirectory` is used only to *read* `$PSHOME`'s `powershell.config.json` and the help file
(`PowerShellEnvironment.cs:61-70`, `AdmCommands.cs:42-47`, `SmokeTest.PowerShell.cs:110-111`); `Environment.ProcessPath`,
`Assembly.Location` writes and `AppDomain.BaseDirectory` writes do not occur in `src/AdMng.App`, `Presentation`, `Core`,
`Directory`, `Remote`, `EventLogs`, `Outlook`, `Mail`, `PowerShell`. The Watchdog uses `AppContext.BaseDirectory`
(`HealthCommand.cs:20`, `WatchdogHost.cs:31`) but is not in the package. `$PSHOME` becomes
`C:\Program Files\WindowsApps\<package full name>\`, which changes with each version – nothing stores it. The engine itself
does not behave differently in a package (section 2, IL scan). The packaged probe proves the rest (P2).

**D14. AppData: an open fact (F1), measured before anything is promised; the settings design follows the measurement (Q8).**

*What is known* **[search]**. Since Windows 10 1903 a packaged full-trust app's AppData is handled like this ("Behind the
scenes of packaged desktop apps", "Flexible virtualization"):
- **new** files and folders created in `AppData\Local`, `AppData\Local\Microsoft`, `AppData\Roaming` and
  `AppData\Roaming\Microsoft` go to a private per-user, per-package location (under
  `%LOCALAPPDATA%\Packages\<family>\LocalCache\…` **[verify the exact path]** – *measured in M3:*
  `LocalCache\Roaming\<folder>` and `LocalCache\Local\<file>`) – *MV: the pages list a fifth such
  root, `AppData\Roaming\Microsoft\Windows\Start Menu\Programs`; they name `LocalCache` as the place to look for
  redirected files and give a sub-path (`LocalCache\Local\VFS`) only for writes to protected system folders – none
  for redirected AppData writes, so P3 names no sub-path but lists the whole package folder (below)*;
- **changes to existing** files are made on the real files; deletes are allowed when the user has the right;
- reads look in the private location first, then fall back to the real folder; other programs see only the real folder;
- the private location is removed with the app.

Copy-on-write of *every* write, which the first draft of this note assumed, is the behaviour before 1903 – older than our
`MinVersion` (D4). Secondary sources **[search: Tech Community, Advanced Installer]** add that writes into a folder that
already exists in the real AppData reach the real folder, and that temp-folder writes are not redirected at all and are left
behind at uninstall.

*MV – Microsoft's pages disagree.* The two pages above now say that this redirection "applies only to virtualized
apps"; the overview of MSIX containerization (2026-04-15) says AppData writes "pass through for full-trust apps"; the
page of `desktop6:FileSystemWriteVirtualization` says virtualization is on unless that element turns it off. Which one
holds for our full-trust package only P3 can show – so the decision rule of Q8 below gets a third outcome, O3, for
the case that everything lands in the real folders.

*What is not known* – and matters for our files (section 2): what happens to
- `File.Move(temp, existing, overwrite: true)` when the temporary file is new (private) and the target exists in the real
  folder – the settings save (`JsonSettingsStore.cs:152-153`), the journal prune (`CorrespondenceJournal.cs:584-602`) and the
  journal key (`:405-411`);
- an append to an existing `journal.txt` (`:486-492`) – by the rule above it goes to the real file, shared with the zip
  edition;
- the rename aside of the journal (`:458-472`) and new files in an existing `message-images\`.

So on a computer that already ran the zip edition, settings and journal could end up **partly shared, partly diverged** – the
worst outcome, and one no document predicts. On a computer that never ran it, `%APPDATA%\AdMng` is new and everything is
probably private. Until the matrix below has run, the note makes **no** statement to users about shared settings, takeover
from the zip edition or what uninstall leaves; `CLAUDE.md` rule 1, the user guides, `NEXT.md`, D19 and the pilot
expectations are written in M3 from the results.

*The measurement – probe P3, the AppData matrix* (M3; seeded by the install test, D8 step 4):

| Step | Done by | Operation | Code path |
|---|---|---|---|
| seed | the **unpackaged** `AdMng.exe` | `settings.json`; `correspondence\journal.key` and `journal.txt` with two entries, one older than the retention; `message-images\` with one image | `JsonSettingsStore`, `CorrespondenceJournal` (with a time provider set back for the old entry), `MessageImageStore` |
| a | packaged probe | read every seeded file and compare with what the seed wrote | the same classes |
| b | packaged probe | load the journal (prunes the old entry: temporary file + move over the existing file), append one entry (in place) | `CorrespondenceJournal.LoadAsync`, `AppendAsync` |
| c | packaged probe | save settings (temporary file + move over the existing file) | `JsonSettingsStore` |
| d | packaged probe | a new image in the existing `message-images\` | `MessageImageStore` |
| e | packaged probe | a new folder with a file inside the seeded folder | `File.WriteAllText` |
| f | packaged probe | the same set in a **fresh** folder `%APPDATA%\AdMng-smoke-fresh-<guid>\` | the same classes |

For every file the probe reports its content hash and the final path of its handle (`GetFinalPathNameByHandle`). The install
test then, from outside the package: hashes the real files, lists the private location – *MV: the whole
`%LOCALAPPDATA%\Packages\<family>` tree (`AC`, `AppData`, `LocalCache`, `LocalState`, `RoamingState`, `SystemAppData`,
`TempState`), since no page names where redirected AppData writes land* –, prints one table "operation → real /
private / both / lost", and repeats the listing after `Remove-AppxPackage` (step 7). In M3 the matrix is **informational**
(the facts go into this note's *as built*); once Q8 is decided, the install test asserts the chosen behaviour.

*Measured in M3 (F1; the table is in M3's As built):* on Windows Server 2025 (build 26100) the packaged, full-trust
program writes **into a folder that exists in the real `%APPDATA%` on the real files** – the temporary file moved over the
existing one (the settings, the journal's prune), the append in place, a new image and a new folder in it (b–e) –, while a
folder **that does not exist there yet** (f) and a new file directly in `%APPDATA%` or `%LOCALAPPDATA%` (P6's parent files)
are created in the package's private `%LOCALAPPDATA%\Packages\<family>\LocalCache\Roaming\…` (`LocalCache\Local\…`),
which the program sees under the real path – the final path of its handle names `LocalCache` –, other programs do not, and
the uninstall removes; the package's own `LocalState` by its real path is a plain write (g). So the pages that apply the
redirection to full-trust apps hold, with the secondary sources' rule that a folder existing in the real AppData wins:
outcome **O1**, consistent – shared with the zip edition where it ran first, private where it did not. The seed's
settings, journal and image are read as written (a), and its journal key, protected outside the package, opens inside
it (P5). Q8 is the owner's, with the facts and a recommendation in section 10.

*The decision rule (Q8)*, applied to the results:
- **O1 – consistent**: with the seeded folder every operation (b–e) reaches the real files, with the fresh folder every one
  stays private. Behaviour then depends on history (shared if the zip edition ran first, private and removed at uninstall if
  not) but is never split. The owner may keep it and document it, or take O2's design for predictability.
- **O2 – split**: any operation of b–e lands in the private copy while another lands in the real folder. Then the plain
  `%APPDATA%\AdMng` is not used by the Store edition. **Candidate design:** in the packaged process `AppPaths` returns
  the package's own folder by its real path, `%LOCALAPPDATA%\Packages\<family>\LocalState` (what
  `ApplicationData.LocalFolder` returns – *MV: confirmed, and created at install*; computed from
  `GetCurrentPackageFamilyName`, no WinRT), a folder that exists before the app runs, so writes into it are plain writes
  **[verify by the probe]** (*MV: unproven – it lies under `AppData\Local`, one of the redirected roots, and no page
  exempts it; P3 writes into it and looks from outside* – *measured in M3: a plain write, seen from outside under its
  real path (P3 g)*). At the first start, when that folder has no `settings.json`
  and `%APPDATA%\AdMng\settings.json` can be read, the program copies the settings folder over **once** (an explicit
  copy of the same files – allowed by rule 1 – including the journal and its DPAPI key, which opens for the same user,
  P5). Every path the program shows (the journal folder of "Sprawdź Outlooka", `CorrespondenceJournal.cs:72-73`; V5a's
  *Open folder*) is then a real path Explorer can open. Uninstall removes the folder.
- **O3 – all real** (*MV*): every operation of b–e and of f reaches the real folders, nothing is private. The Store
  edition then shares `%APPDATA%\AdMng` with the zip edition like a second copy of the zip, and uninstall leaves the
  folder. Nothing to build; the owner may still take O2's design for one place per edition, which the guide can name.
- Either way: the private copy (or `LocalState`) lives under `%LOCALAPPDATA%` and **does not roam** with a roaming
  profile. *MV – FSLogix, from its troubleshooting page:* FSLogix 2210 and later delete `Packages\*\AC`,
  `SystemAppData`, `LocalCache`, `TempState` and `AppData` at every sign-out, "regardless of any redirections.xml
  configuration", and keep `LocalState` and `RoamingState`. So O1's private copies under `LocalCache` are lost at every
  sign-out on an FSLogix host, O2's `LocalState` survives – a jump host on RDS/VDI is a typical admin workstation, so
  the guide names it and recommends the zip there unless O2 is built. The other side of `LocalState` (Q8): Microsoft
  says `LocalFolder` "is backed up to the cloud", which the product declaration of D23 (backup to OneDrive **off**) has
  to keep away from settings that hold DNs and LDAP filters – `LocalCache` is not backed up.
- *Not taken:* `desktop6:FileSystemWriteVirtualization="disabled"` – it needs the restricted capability
  `unvirtualizedResources`, and Microsoft describes that element as intended only for certain PC games of Microsoft and
  partners **[search]** (*MV: "certain types of desktop PC games"*). Flexible virtualization
  (`virtualization:FileSystemWriteVirtualization` with `virtualization:ExcludedDirectories` such as
  `$(KnownFolder:RoamingAppData)\AdMng`) would share exactly our folder with the zip edition and roam, but it needs
  `unvirtualizedResources` too (Store approval case by case through Windows developer support, about five working days,
  denied without full information **[search]**) – kept as the last resort if pilot users on roaming profiles lose
  settings. *MV: weaker still than written – flexible virtualization was "introduced in Windows 11" (the element page
  gives build 20348), so Windows 10 22H2 would not have it; the approval is now asked for on *Submission options* and
  decided in certification – approval in advance goes through "your Microsoft account team" ("5 business days or
  longer"), which the capability page requires in a development sandbox and offers to those publishing a game to Xbox
  through ID@Xbox or as a managed partner, "whether or not you're using a development sandbox"; no page offers an
  account team to an Individual account, so this note reads that route as closed to it (D21) –, and Microsoft says
  the capability is "not intended to be used for other scenarios".*
- **Rule 1 is unchanged** in every outcome: the same files with the same content are written; only the place differs. The
  `CLAUDE.md` clause is written in M3 with the outcome.

**D15. Files another program opens must be visible to it – the packaged probe decides whether `%TEMP%` is virtualized (F2).**
Outlook (a separate process, outside the package) opens the inline images by the path our process wrote
(`OutlookMailBuilder.cs:583-587`); the Windows Installer writes the `msiexec /a` target that our process created; an operator's
`Export-AdmList` into a path under `AppData` would be invisible to Excel. Whether writes to `%TEMP%` (`%LOCALAPPDATA%\Temp`) are
redirected is **not settled** **[verify: P4 in M3]**: the general rule covers new files under `AppData\Local`, while an
MSIX tool vendor and a forum answer say `%TEMP%` is excluded and its files stay after uninstall **[search:
conflicting]**. So:
- M3's packaged probe (P4) writes a file into `Path.GetTempPath()` and the install test checks it **from outside the package**;
- if it is visible → nothing changes (M4 is dropped, the note's *as built* says so);
- if it is not → **M4**: one "shared temp root" for files handed to other programs. In the packaged process it is the package's
  own temp folder by its real path, `%LOCALAPPDATA%\Packages\<family name>\TempState` (what `ApplicationData.TemporaryFolder`
  returns – *MV: confirmed; Windows "may delete" it while the app is not running, which suits files handed to Outlook
  during a run*; computed from `GetCurrentPackageFamilyName`, because the WinRT API would need a Windows SDK target
  framework and its ~25 MB projection), elsewhere `Path.GetTempPath()`. Users: `OutlookTempFiles` (its constructor already
  takes `root`, `OutlookTempFiles.cs:24-26`) and `WindowsPolicyPackageExtractor` (`CreateTempSubdirectory` → a root
  parameter). The Edge CAB is **not** a user: it is unpacked in our own process (section 2). The probe then checks the new root
  from outside too. Outlook reads the folder because it runs as the same user (the folder's ACL grants the user) **[verify by
  P4b]** (*MV: no Microsoft page documents the access rights of `TempState` for a program outside the package; P4b opens
  a file there from an unpackaged process*). *MV: no Microsoft page settles F2 either – none excludes the temp folder
  from the redirected `AppData\Local`, and the containerization overview implies pass-through; P4 stays the test.*
- The PowerShell guide (chapter 5, *Exporting*) gets a sentence for the Store edition: export to Documents or a share, not
  into `AppData` (true either way). *Since the owner's decision of 2026-12-08 in the evening the sentence waits for the
  release that carries the package: 1.0.0's guide is read by zip users, for whom no Store edition exists (M3R took it out
  of the guide pair again; pilot scenario MS9 keeps the advice for a test-signed package).*
- *Measured in M3 (F2):* `%TEMP%`, a folder that exists in the real `AppData\Local`, is **not** redirected: a file written
  there and a file in a new folder there are seen from outside the package under their paths (P4), as F1's rule predicts.
  So Outlook and the Windows Installer see the files we hand them: **M4 is not needed** (M4's As built), and only the
  guide's sentence is written (with the Store release, above).

**D16. Everything else is unchanged in kind, and is proved where CI can prove it.**
- **Child processes** (`mstsc`, `mmc compmgmt.msc`, `eventvwr`, `msiexec /a`, the Office extractor, the WebView2 browser
  processes) start inside the package's context and see the same view of AppData **[verify]** (*MV: undocumented, and
  the documented default points the other way – breakaway from the package is the default "for processes for which no
  policy has been set", children of `Invoke-CommandInDesktopPackage` have no package context, and anything started
  through Explorer runs outside the package*). Probe P6 starts **the program itself** as a child – `AdMng.exe
  --smoke-child <file>` from `GetCurrentPackagePath`, which writes the file into `%TEMP%` and exits with 7 before any
  window or host is built – and the parent reads that file and the exit code. *MV: that alone proves little; the child
  also writes its own `GetCurrentPackageFamilyName` result (or 15700) and reads a file that only the parent's private
  view holds (written by the parent under a redirected root just before), so P6 says whether a child shares the
  package's context. It still says nothing about `mstsc`, `mmc` or `eventvwr` started through `ShellExecute`: those stay
  pilot items.* *Measured in M3 (P6): the program started again from the package's folder (`Process.Start`, so
  `CreateProcess`) runs with the package's identity – it reports the package's family name – and sees the parent's private
  files: a child created by `CreateProcess` runs in the package's context and shares its view.* No
  `cmd.exe` is started (the program starts none today, and the kit of D1 may flag one). A tool started through
  `CreateProcessWithLogonW` is created by the Secondary Logon service and may run outside the package – harmless, because it
  gets no file from us; the pilot checks all three tools with both kinds of account.
- **COM**: the Outlook engine's activation (`GetActiveObject`, `Activator.CreateInstance`, `OutlookClient.cs:345-371`)
  from a full-trust packaged process is **[verify]** (*MV: Microsoft's "Prepare to package" covers COM servers inside a
  package, not a packaged client of an outside server or the running object table*) – a **pilot item** (runners have no
  Outlook, and a stand-in COM server would prove little about Outlook, Click-to-Run Office included). The draft's WMI
  probe is dropped.
- **LDAP/Kerberos** (wldap32, SSPI), **WinRM/CIM** (`mi.dll` of Windows; the native shim lies beside the exe), **MS-EVEN6**
  (`wevtapi`), **DPAPI**, **registry reads**: no file system writes of ours, nothing changes; the pilot covers them as before.
- **WebView2**: its user-data folder in `%TEMP%` (`WebView2Host.cs:118`) is written by our process and by the runtime's browser
  processes. If `%TEMP%` is not redirected (F2), all see the real folder; if it is, the browser processes must run inside the
  package to see it **[verify]** (*MV: WebView2's pages give only the default user-data folders and say that Windows
  deletes a packaged Store app's user-data folders at uninstall*) – a **pilot item** (the message preview), and the
  stale-folder clean-up
  (`WebView2Host.cs:135-150`) is checked with it.
- **Office clipboard images** (`PastedImageFileSource`): files written by Outlook/Word into the real `%TEMP%` are read through
  the fall-back; the 8.3/final-path resolution of the temp folder is a pilot item.

**D17. Network: unchanged, and no capability is declared.** The vendor ADMX downloads and *Check HTTP URLs* happen only on the
operator's request (README privacy policy); a full-trust process is not limited by network capabilities (*MV:
confirmed – they "apply only to AppContainer apps"*).

**D18. Updates: the Store updates the package; the app never updates itself – and already does not.** No updater exists
(section 2). Windows applies a Store update when the app is not running or at its next start **[verify]**; a running window is
not disturbed. *MV: the second half is not so – MSIX does not change a package "while a process is using it", but the
system may close the app to update it: the element page of `uap17:UpdateWhileInUse` says only that it "Specifies
whether the OS should close the app for app updates, or if the update should be deferred" and states no default, and
the MSIX troubleshooting guide treats a forced close as an option of the deployment (`-ForceTargetApplicationShutdown`;
without it an update of a package in use fails with `ERROR_PACKAGES_IN_USE`) – so without the element, an updater may
force the app to close; only `<uap17:UpdateWhileInUse>defer</uap17:UpdateWhileInUse>` in `Properties` (Windows 11
24H2, build 26100, and later) defers an update to the app's next start or the next restart, and required OS updates
still close it. No page says what the Store client itself does. Whether to declare it is the owner's call (**Q17**);
without it, an update may close a window in the middle of the operator's work.* Nothing to remove for Store policy (*MV: the rule against updating
outside the Store is 10.2.5, and in the policies 7.20 (effective 22 October 2026) it covers games and Xbox products
only; D18 holds anyway*). The README's "no automatic updates" (`README.md:289` in *Security and
privacy*, `README.md:3680` in the privacy policy, and the same places in `README.pl.md`) becomes "the program does not update
itself; the Microsoft Store edition is updated by the Store" (M7).

**D19. First run: the same as the zip.** The Start menu gets the reserved display name; the first window is the connection
window. What the Store edition finds of the zip edition's settings depends on F1 and Q8 (D14) and is written in M3. No
first-run dialog about the edition. *M3: with Windows' behaviour (O1) it finds and shares the zip edition's settings where
`%APPDATA%\AdMng` exists and starts with defaults elsewhere; Q8 decides whether that stays.*

**D20. The zip stays, unchanged and first.** Reasons: Windows Server 2019/2022/2025 (common admin jump hosts) have no
Store **[verify]** (*MV: stated by Microsoft for Server 2019 only, D4; Server 2025 ships WinGet with the `msstore`
source, but no page documents Store installs there – `winget install <id> -s msstore` on the `windows-2025` runner can
try it once the app is live*); LTSC has none (*MV: LTSC leaves out the in-box apps; Store support "might be limited"*);
many organizations block the Store by policy; the zip runs without installation (USB stick, a locked-down jump host);
SignPath signing targets it; enterprise distribution (Intune/ConfigMgr) of a signed MSI or MSIX is phase 7. The Store
edition is a second door for Windows 10/11 desktops: an installation without SmartScreen warnings (the Store signs the
package), automatic updates, and deployment through Intune's Microsoft Store app type – *MV: confirmed as Intune's
"Microsoft Store app (new)", which covers MSIX desktop apps and needs the Intune Management Extension; Intune installs
Store apps even where the policy "Turn off the Store application" hides the Store from users. Its tie to winget's
`msstore` source is not stated, so the note no longer claims it.*

**D28. The PowerShell window starts in the user's Documents folder, in both editions.** A packaged desktop app started
from Start gets `C:\Windows\System32` as its working directory **[search: PSF "current working directory" page and forum
threads]** (*MV: Microsoft's pages say only that a packaged app does not get the working directory of its shortcut and
should set the directory it needs at run time; System32 stays an assumption that P8 or the pilot reads – D28's rule does
not depend on it*); the runspace's location is the process's current directory (section 2), so a relative
`Export-AdmList existing.csv` or `Start-Transcript -Path log.txt` would fail with access denied in the Store edition,
while the zip edition writes beside `AdMng.exe` (or into whatever folder a console started it from). CI cannot see this:
a launch through the alias inherits the runner's working directory. *Measured in M3 (P8): both CI starts give the
process the caller's current directory (`ActivateApplication` the step's, the alias the install test's), and the
PowerShell window starts in `C:\Users\runneradmin\Documents` in both; the directory Start gives is pilot scenario MS1.*
- Right after `runspace.Open()` (`PowerShellSession.cs:587`) – so for every runspace, also the new one when trusted mode is
  switched off – the session sets the location to `PowerShellSessionOptions.InitialLocation`, which the App fills with
  `Environment.GetFolderPath(SpecialFolder.MyDocuments)` (empty → not set; the Linux engine tests keep their behaviour).
- Why both editions: one rule, predictable for operators and the guide; writing beside the program was never intended (the
  zip often lies in Downloads or a read-only share). Q15 asks the owner.
- Tests: engine test of the initial location (Linux and Windows), probe P8 (`Environment.CurrentDirectory` and the runspace's
  location in the packaged run, reported – CI sees the Start path only if `ActivateApplication` is used, D8 step 5). Docs: the
  guide pair (chapter 5, *Exporting*: "a relative path is relative to Documents"), `NEXT.md`.

### The packaged probe (part of M3)

`src/AdMng.App/SmokeTest.Packaged.cs`, run by `--smoke-test` when the process has package identity; `--expect-packaged` makes
the absence of identity a failure (so a run that silently lost its identity cannot pass); `--smoke-report <file>` writes the
report to a file as well (the install test reads it); `--smoke-appdata seed|probe <folder>` drives P3; `--smoke-child <file>`
is P6's child. These options act only together with `--smoke-test` (or, for `--smoke-child`, exit at once), and
`StartupOptions` keeps ignoring what it does not know (`StartupOptions.cs:12`). The probe never touches the operator's
settings: it writes only probe folders it deletes, under names that start with `AdMng-smoke-`.

| Probe | Proves |
|---|---|
| P1 identity | `GetCurrentPackageFamilyName` succeeds; printed for the install test to compare with `Get-AppxPackage` and the computed family name |
| P2 install folder | `AppContext.BaseDirectory` is the package's `WindowsApps` folder (`GetCurrentPackagePath`); creating a file there fails with `UnauthorizedAccessException`; the existing engine checks (`$PSHOME`, config, help) pass there |
| P3 AppData matrix | F1 – the table of D14 (seeded folder a–e, fresh folder f), content hash and final path of every file; the whole `Packages\<family>` tree listed before and after uninstall (MV) |
| P4 temp | F2 – writes `%TEMP%\AdMng-smoke-visible-<guid>.txt`, reports path and final path, and leaves it for the install test to look for from outside (P4b: the same for the M4 root when it exists) |
| P5 DPAPI | `DpapiKeyProtector` protect/unprotect round trip, and the seed's journal key (protected outside the package) opens inside it |
| P6 child process | `AdMng.exe --smoke-child <file>` from the package path: exit code 7, and the parent reads the child's file; the child reports its own package family name (or 15700) and whether it sees a file only the parent's private view holds (MV) |
| P8 working directory | `Environment.CurrentDirectory` of the packaged process (informational) and the runspace's location after D28 (= Documents) |

(P7 of the draft, a WMI COM call, is dropped – D16.)

## 5. Store compliance and the listing (D21–D27, D29, D31)

**D21. Store policies that matter, and our answers** (Microsoft Store Policies – numbers from the current index as found
by search, the text of 10.3.2 from the archived version 7.11 **[search]**; the owner reads the current text when
submitting – *MV: read in full: the policies are version 7.20, published 15 September 2026, in force from 22 October
2026; 10.3.1 and 10.3.2 are unchanged from 7.11*):

| Policy | Our answer |
|---|---|
| 10.1 Distinct function, accurate representation | The listing says what the app is, that it needs an Active Directory domain, and that 0.x is a preview not yet piloted on production AD (the README's warning; *from 1.0.0 the warning as 1.0.0 states it, 5.1*). It never presents the app as a Microsoft product (D29). Screenshots show the real UI with the sample company `contoso.test` (invented people). |
| 10.2.2 No dynamic inclusion of code that changes the described function | The PowerShell window is a described function: it runs **only commands the operator types**, like any shell (PowerShell and Windows Terminal are in the Store themselves). The app never downloads or runs code on its own: ConstrainedLanguage, an allow-list of commands, no modules, script files refused (ADR-0010 `docs/en/adr/0010-powershell-window-embedded-engine.md:177`); the operator's own *trusted mode* (FullLanguage) asks first and says what it allows (`docs/en/POWERSHELL.md:345-352`). Said in the description and in the certification notes. |
| No self-update outside the Store (a 10.2 rule **[verify the number]**) – *MV: 10.2.5; in 7.20 it covers game products and products on Xbox only (7.11 applied it to all)* | D18 – none exists. |
| *MV:* 10.2.4 Dependency on non-integrated software | Allowed when the dependency is disclosed **at the beginning of the description**: the listing's description opens with what the program needs – an Active Directory domain, a domain controller it can reach, a domain account (5.1, 5.2), and *Additional system requirements* repeats it. |
| **10.3 Product is Testable** **[search]** | **The main certification risk.** The archived text says a product that needs a server must have that server working for the test, and asks for a working demo account in *Notes for certification*; Microsoft's product-declarations page says an app that cannot connect to a service it needs may fail certification **[search]** (*MV: for MSIX apps that sentence stands on "Manage submission options", beside the field for the notes*). Every feature needs a domain controller, and without one the app shows only the connection window (section 2). We cannot offer a test domain (D31). Decided before the first submission: **Q9**. |
| 10.5 Personal information / privacy policy | The app *accesses* personal data (directory data of people) on behalf of the operator's organization, keeps it in memory only, sends nothing to us, has no telemetry. A privacy policy URL is required for apps that access personal information – *MV: confirmed (10.5.1), and wider: "Desktop Bridge and Win32 products" must always have a privacy policy; it must say what is accessed, how it is used, stored and secured, to whom it is disclosed, which controls users have and how they can access their information* – D24. *Review round 1 of MV:* 10.5.3 asks for the "express written consent" of a person whose Personal Information a product publishes to a third party, withdrawable at any time, and ends: "If your product provides a customer with access to another person's Personal Information, this requirement would also apply". A directory console gives its operator access to colleagues' directory data, so a reviewer may read 10.5.3 onto it – **a certification risk beside 10.3**. Our answer, in the privacy policy (D24, M6) and the certification notes: the program gives an administrator access only to the directory of their own organization, which holds the data and authorises them; it collects nothing and publishes nothing to us or to any third party. |
| Restricted capability `runFullTrust` | The only one; justification text below. Partner Center threads of 2020–2022 report the upload error *"Your developer account isn't authorized to submit apps that use the runFullTrust capability"*, lifted by a Partner Center support request within about a working day **[search; may be outdated]**. *MV:* outdated – "Previously, we required you to contact support … We now allow you to provide this info in Partner Center as part of the submission process": the justification goes on *Submission options* (*Restricted capabilities*), and the reviewers decide it in certification, which adds time to the first submission (updates normally do not repeat it). *Review round 1 of MV:* approval in advance goes through "your Microsoft account team" ("5 business days or longer") – the capability page requires it for submissions in a development sandbox, offers it to those publishing a game to Xbox through ID@Xbox or as a managed partner, and allows it "whether or not you're using a development sandbox"; no page offers an account team to an Individual account publishing a desktop app, so this note reads the justification on *Submission options* as this product's only route (*review round 2 of MV: the note's reading, not a page's statement*). The upload only detects the capability (D30), so there is no support request to open. |

**`runFullTrust` justification** (Submission options → restricted capabilities; English):

> Sternik AD is a WPF desktop application (.NET 10, Win32) for administrators of on-premises Active Directory. It needs full
> trust to connect to domain controllers over LDAP with Kerberos (Windows LDAP and SSPI) using the operator's own or entered
> credentials; to read event logs of servers (MS-EVEN6) and manage computers over WinRM/CIM; to start the Windows tools Remote
> Desktop (mstsc.exe), Computer Management (mmc.exe) and Event Viewer for a chosen computer; to unpack Microsoft's Group
> Policy template installers (msiexec /a) on the operator's request; to automate classic Outlook through COM for messages the
> operator writes; and to host the PowerShell 7 engine for directory commands the operator types. None of this is possible in
> the app container. The app runs without elevation, installs no service or driver, collects no telemetry and never updates
> itself.

**Notes for certification** (English; the date is filled in when submitting; *MV: the field takes 2,000 characters on
the MSI/EXE page – the draft has about 1,300, with the sentence on 10.5.3 of review round 1*):

> <date> – Sternik AD is a console for Active Directory administrators. Every feature needs a domain controller reachable
> from the test computer and a domain account; without them the app shows its "Connect" window and, after a connection
> attempt, a message that no domain controller was found. We cannot offer a public test domain – exposing a domain controller
> to the internet would be unsafe. A recording of the app against our test domain (contoso.test, invented data) shows the main
> features: <URL>. If a reachable test environment is a condition for this kind of app, please tell us what you accept. The
> app has no telemetry; it connects only to the domain controllers and servers the operator chooses, and to the internet only
> on the operator's request: to download browser policy templates (Edge, Chrome, Firefox) and to check the HTTP addresses
> (AIA, CDP, OCSP) named in the forest's certificates, without credentials. The PowerShell window runs only commands typed by
> the operator; the app never downloads or runs code by itself. The app shows an administrator only the directory of their
> own organization, which holds the data and authorises them; it collects nothing and publishes nothing to us or to third
> parties. Source code: https://github.com/DarienRahl/AD_MNG (Apache-2.0).

**D31. No test domain for the reviewers.** A domain controller reachable from Microsoft's test computers means a DC on the
internet or a VPN for strangers – rejected for safety. The alternatives are a recording (the first submission) and, if
certification fails for lack of a test environment, a **demo connection** (M8): the sample company `contoso.test` in memory,
shipped in the program. That is a product change of its own – today the in-memory directory lives in the test library
(`tests/AdMng.Testing`, `FakeDirectorySession`, `FakeDirectoryBuilder.AddSampleCompany()`), and shipping it needs a design
note (what the demo may do, how it can never be mistaken for a real domain, rule 1, the change pipeline on a fake).

**D29. The program must not present itself as Microsoft's snap-in before the first submission.** Today the main and the
connection window are titled "Active Directory Users and Computers" (section 2) – the name of Microsoft's console. In the Store
this reads as passing for a Microsoft product (10.1, and Microsoft's trademark guidelines – *MV: confirmed, 10.1.1 and
the guidelines' rule against implying that Microsoft publishes or endorses a product*). The rename makes the
title "Sternik AD"; if the rename stalls, a small change of `App.Title` alone is a **precondition** of the first submission.
The listing screenshots are rendered after it.

**D22. Pricing free, all markets, discoverability after the pilot.** Free (Apache-2.0, the zip is free; a price would also make
the owner a trader under the EU DSA – Q2, Q6). All markets (nothing in the app is market-specific; Partner Center itself leaves
out embargoed markets **[verify]** – *MV: the default is every market, future ones included (240 listed); the page does
not say "embargoed", only that local laws "may prevent certain apps from being listed"*). Visibility: *public but not
discoverable (direct link only)* until the pilot criteria of GOALS 1.0 are met, then discoverable (**Q3**) **[verify the
option's name]** – *MV:* the names are *Audience*: **Public audience**; *Discoverability*: **Make this product
available but not discoverable in the Store**, with **Direct link only**. Microsoft advises **Private audience** for
pre-release testing, in so many words under the option *not discoverable*: "If your goal is to limit distribution to a
small, controlled audience (for example, internal testing or pre-release validation), do not use this option.
Instead, use Private audience" (*review round 2 of MV*) – only people of a known user group, signed in with
*personal* Microsoft accounts (work or school accounts cannot see it) –, and a product once submitted with Public
audience can never go back to Private. While the
product is not discoverable, the *Schedule* section of *Pricing and availability* takes no dates. Which audience the
first submission gets is **Q18**.

**D23. Properties.** Category **Utilities & tools** (Q7; the list is **[verify]** in Partner Center – *MV: the category
is "Utilities + tools", and its only subcategories, "Backup + manage" and "File managers", do not fit; "Developer tools"
(subcategories among them Networking, Servers and Utilities) and "Business" exist too; one subcategory and one secondary
category may be chosen; which to choose is* **Q19**). Privacy policy URL (D24), website
`https://github.com/DarienRahl/AD_MNG`, support `https://github.com/DarienRahl/AD_MNG/issues` (**[verify]** that issues
are open; else the repository URL – *MV: they are: the repository is public, not archived, with issues on*). Product
declarations **[verify the wording]** – *MV: the MSIX page's wording; the declaration about non-Microsoft drivers or NT
services exists on the MSI/EXE page only, so it is gone*: *"Windows can include this product's data in automatic backups
to OneDrive"* (on by default) → **off** (settings hold DNs and LDAP filters, allowed on the local disk by rule 1, not
meant for a cloud backup; with O2 of D14 also what keeps `LocalState` out of the backup); *"This product has been tested
to meet accessibility guidelines"* → off (no formal test); *"Customers can install this product to alternate drives or
removable storage"* (on by default) → leave on; *"This product allows users to make purchases, but does not use the
Microsoft Store commerce system"* → off (nothing is sold – the page's bullets read as if every product without
Microsoft's commerce should tick it, its title as being about purchases, so the owner reads it in Partner Center;
*review round 1 of MV: the page says literally "If your app does not use Microsoft Commerce, tick this box", so the
choice is* **Q22**);
*"This product supports pen and ink input"* → off; *"This product incorporates generative AI features"* → off. System
requirements: x64, keyboard and mouse; nothing else – *Additional system requirements* repeats the dependency of 10.2.4
(an Active Directory domain, a reachable domain controller, a domain account).

**IARC age rating** (answers, **[verify]** the questionnaire's wording – *MV: Microsoft describes only the flow (a
category first, then its questions); the wording is seen only in Partner Center, when the owner fills it in*): category
*utility / productivity*; violence, fear,
sexuality, gambling, language, controlled substances, crude humour → **No**; users interact or communicate → **Yes**;
shares the user's personal information with third parties → **No**; shares location → **No**; digital purchases → **No**;
unrestricted web browsing → **No** (the HTML preview loads no remote content). Expected: the lowest rating (3+ / PEGI 3 /
Everyone). "Users interact" is debatable – the app is not a service where its users meet – but the operator writes e-mails to
people from it, and the answer only adds an interactive-element notice; it never raises the rating. So the cautious answer
stays.

**D24. Privacy policy: a document pair for the Store; the README section stays as it is.**
- The README pair's *Privacy policy* (`README.md:3671-3681`, `README.pl.md:3590-3602`) is part of the *Code signing policy* that
  SignPath Foundation's terms ask for, and opens with their template sentence; it stays **verbatim** – shrinking it could
  break SignPath's conditions **[verify SignPath's terms]** (*MV: SignPath's sites were out of reach of the session's
  network; settled when SignPath's application is made*). It gets one link to the new pair.
- New pair `docs/PRYWATNOSC.md` + `docs/en/PRIVACY.md` (`DOC_NAMES` entry in `tools/docs/check_docs.py`, the name list in
  `CLAUDE.md`). Partner Center gets `https://github.com/DarienRahl/AD_MNG/blob/main/docs/en/PRIVACY.md` (one URL per product
  – *MV: confirmed, one entry for all markets, a URL or the text itself, and no default policy*; the English page links
  the Polish one).
- Content: the README section's text, then what the Store needs on top: who publishes; what the app accesses (directory data
  of people, read live for the operator's organization) and what it keeps (in memory while shown; on disk only the settings of
  rule 1 – listed – and where the Store edition keeps them, from F1/Q8); the two internet connections on request (template
  downloads, *Check HTTP URLs*); no telemetry, no advertising, no account with the publisher; the Store edition: Microsoft's
  own data collection for the Store and updates, and **Windows Error Reporting**: Partner Center can show the publisher crash
  data of Store apps **[verify what and with which consent]** (*MV: its health report shows failures with their stacks
  and rates from devices that send optional diagnostic data; dump files (CABs) only for failures on Windows Insider
  builds*); a memory dump could contain directory data in memory, so the publisher does not download crash dumps (Q14)
  and the organization's WER policy decides what is sent; contact (GitHub issues). *MV – what 10.5.1 asks besides,
  for M6 to word:* the controls users have over their information and how they can access it (here: the program keeps
  nothing of theirs
  beyond the settings of rule 1, which the operator sees and deletes in the settings folder; the directory data belongs
  to the organization's domain, which the program only reads and writes on the operator's order); and a sentence for
  10.5.3 – the program shows the operator other people's directory data only from their organization's own domain and
  publishes nothing of it to a third party (a message the operator sends goes to the addressee the operator chose).
  *Review round 1 of MV:* 10.5.3 is wider than publishing – it requires the express written consent of the person
  whose information is published, withdrawable at any time, and ends: "If your product provides a customer with access
  to another person's Personal Information, this requirement would also apply". A directory console gives exactly that
  access, so the sentence answers the access clause too, as M6 words it: the organization holds its directory data
  and authorises its operator to administer its own domain; the program gives the operator access only to that
  domain, collects nothing and publishes nothing to the publisher or to any third party. The certification notes say
  the same (D21's 10.5 row: a certification risk beside 10.3).

**D25. Name: "Sternik AD" – the program's new name.** The owner chose it for the program and for the Store (section 1).
It is distinctive, avoids "AD Manager" (generic, and close to ManageEngine's *ADManager Plus*), and does not lead with
"Active Directory" (a Microsoft trademark; Microsoft's trademark guidelines allow "… for Active Directory", not a name
led by it **[verify]**). *MV: that was wrong – Microsoft's trademark guidelines say that "everything about your app
(including developer name, app name, logo, description, screenshots, and other app collateral) must be unique to you and
free of Microsoft's Brand Assets", which include the names of Microsoft's software, products and services, registered or
not; "the only exception is that you may truthfully state whether your app is compatible or interoperable with a
Microsoft product or service within the text description about your app" ("for Active Directory" there, not in the
name). Microsoft's naming FAQ says "Do not use trademarked names", and 10.1.1 forbids a name that is "the same as"
another product's or misleading. "Sternik AD" names no Microsoft product – this reads "AD" as the common abbreviation,
not as a mark; Microsoft's trademark list (a PDF) was out of the session's reach, so the reading is* **[verify: the
trademark list; the first certification]**; *a name such as "Sternik AD for Active Directory" is out (Q1). The rule
covers the screenshots, their captions and the product features as well (D27, Q21).* The listing names the program
Sternik AD; its *Name* field is the reserved Store name (Q1, *review round 3 of MV*); it never names the old name.
Whether the name is free is seen only when reserving; the reservation waits for the rename to be confirmed (section 9
step 2; *the owner confirmed it with the decision of 2026-12-08, so the name can be reserved now*), and alternatives are
tried there (Q1). *Review round 2 of MV: on 2026-12-08* Check availability *reported "Sternik AD" unavailable (review
round 3: which may be the owner's own failed attempt of that day – section 9 step 2 rules it out first), so the Store
name is* **Q1** *again; the program's name stays Sternik AD, and the rules above hold for whatever the Store name
becomes.* The package identity's `Name` comes from Partner Center; the executable stays `AdMng.exe`, the alias
`AdMng.exe` (D5).

**D26. Listing texts live in the repository**, `packaging/msix/listing/en-us.md` and `pl-pl.md` (field by field, to paste), so
they change with the README in the same commit. The manifest declares `en-us` and `pl-pl`, so Partner Center asks for a listing
in both **[verify]** – *MV: partly; Partner Center shows the package's languages and requires a listing in one
language at least (the others can be removed), but policy 10.7 wants the description localized in every language the
product declares, so both listings are right*. Drafts in 5.1 and 5.2.

**D27. Store screenshots: the README pictures, no new screenshot set.** Desktop screenshots must be at least 1366×768
(*settled in M1*: Partner Center's *Screenshots and images* page, *"Desktop 1366 x 768 pixels or larger"*); seven README
pictures are 1440×900 (01, 02, 10, 23, 29, 32, 36 – section 2). The English listing
uses those seven; the Polish listing uses the same seven rendered in Polish by *Run workflow* with *screenshots* and
`screenshots_language: pl` (an artifact, nothing committed; `ci.yml:9-17,205-226`). Both sets are rendered **after** D29 (the
window title). A Store-specific set (more pictures, 1920×1080) waits until a listing needs it. *MV: up to 10
screenshots per language, PNG of at most 50 MB, at least 1366 × 768, captions of at most 200 characters. Review round
1 of MV: the trademark rule of D25 holds for them – no Microsoft product name and no Microsoft logo in the screenshots
or their captions, the only exception being a compatibility statement in the description's text (the screenshot page
itself says only "Don't add additional logos, icons, or marketing messages to your screenshots", the narrower rule).
The captions of 5.1 and 5.2 are worded without product names; the real UI the seven pictures show names the Microsoft
features the program works with (the tree's* Group Policy Objects *in all seven, the* Model Group Policy… *button,*
Group Policy Inheritance*, and more – Q21 lists them) – whether that UI text stays as it is, and what the product
features say, is* **Q21**. *Review round 2 of MV: the exception does not cover the pictures, so keeping them is a
certification risk; cropping cannot remove the tree (the rest is under 1366 px wide), so a set without those names
would be the Store-specific set above (Q21). M6 checks the seven pictures for a Microsoft logo and the captions for a
product name.*

### 5.1 Listing draft – English (en-us)

*MV:* the drafts below carry the review's corrections (the dependency first, no address in the description, the
keywords; *review round 1:* the captions and the product features without Microsoft product names, Q21). Two things M6
still words when it writes `packaging/msix/listing/`: the PREVIEW paragraph – the owner's decision of 2026-12-08 makes
1.0.0 the first Store package, so "version 0.x is a preview" no longer holds; M6 takes the README's warning as 1.0.0
states it (the rewrite of GOALS in V1) – and the keywords, after Q20.

- **Name:** Sternik AD (D25; *review round 2 of MV: the reserved Store name of* **Q1**). **Short description**
  (first lines on the page):
  *Sternik AD – a fast, modern console for on-premises Active Directory: users, groups, computers and OUs, bulk editing, the AD
  Recycle Bin, Group Policy, event logs and a PowerShell window. Live LDAP, no directory data on disk.*
- **Description:**

  > Requires an on-premises Active Directory domain: a domain controller this computer can reach and a domain account.
  >
  > Sternik AD is a Windows desktop console for administrators of on-premises Active Directory: a fast, modern alternative to
  > the classic administration consoles that also brings in the jobs that today need several separate tools.
  >
  > PREVIEW: version 0.x is a preview. It is tested automatically (unit tests, UI tests on Windows, integration tests against a
  > Samba AD domain controller) but has not yet been piloted on a production Windows Server domain – start with a test domain or
  > an account with limited rights.
  >
  > EVERYDAY ADMINISTRATION – domain tree, fast lists without the 2,000-object limit, search as you type, the familiar property
  > pages and helpdesk actions.
  > BULK EDITING – change hundreds of users, computers, groups or contacts at once, with a before → after preview, validation, a
  > report and undo.
  > ACCOUNTS FROM A SPREADSHEET – paste a sheet from HR; every row is checked before anything is written.
  > AD RECYCLE BIN – browse deleted objects and restore single objects or whole OU subtrees.
  > ACCOUNT AND PRIVILEGE REVIEW – locked-out, expiring and inactive accounts; every account with more rights than an ordinary
  > user, and where those rights come from.
  > COMPUTERS AND GROUP POLICY – inventory and remote actions over WinRM; create and link GPOs, edit settings from ADMX
  > templates, find a setting across all GPOs, see what a computer will get.
  > CERTIFICATE SERVICES – a read-only view of the forest's PKI, who can really enroll, an ESC security review.
  > EVENT LOGS – who locks out an account and from where, failed logons, across all domain controllers at once.
  > POWERSHELL WINDOW – PowerShell 7 next to the connection window: read commands on the same domain controller and account,
  > results in a grid. It runs only the commands you type.
  > MESSAGES TO USERS – e-mails from templates with account data, through SMTP, the Sternik Watchdog service or classic Outlook.
  >
  > SECURE BY DESIGN – Kerberos with signing and encryption, one domain controller per window, every change through a plan you
  > review first (preview, log, undo). No directory data is stored on this computer: everything is read live and kept in memory
  > only while it is shown. No telemetry, no advertising, no account with us.
  >
  > REQUIREMENTS – Windows 10 22H2 or Windows 11 (x64), network access to a domain controller and an Active Directory account.
  > Classic Outlook for the Outlook features; the Microsoft Edge WebView2 Runtime for the message preview. The optional Sternik
  > Watchdog change monitor runs on a Debian server and is installed separately.
  >
  > Open source under the Apache License 2.0.

  (No sentence sends readers to other downloads: the project page, linked as the website, says where the zip is. Whether a
  listing may point to outside distribution is **[verify]**; leaving it out costs nothing. The name of the watchdog follows the
  rename. *MV: no policy of 7.20 says either way, so it stays open and the description stays without it; the listing
  guidance says "Do not include … URLs in the description field", so the repository's address left the last line – it
  is the* Website *of D23. The first line discloses the dependency, as 10.2.4 asks.*)
- **Product features** (≤ 20, ≤ 200 characters each **[search: forum, verify]** – *MV: confirmed; the Store adds the
  bullets*; *review round 1 of MV: worded without Microsoft product names, the recommendation of* **Q21** *– the draft
  before had "AD Recycle Bin" in 4, "Group Policy" in 6, "WinRM" in 7, "AD CS" in 9, "PowerShell 7" in 10 and
  "classic Outlook" in 11; the description keeps them as compatibility statements*):
  1. Fast lists without the 2,000-object limit and search as you type
  2. Bulk editing with a before → after preview, validation, report and undo
  3. Create users, contacts, groups or computers from a spreadsheet
  4. Restore deleted objects and whole OU subtrees
  5. Review locked-out, expiring, inactive and privileged accounts
  6. Policy objects: create, link, edit ADMX settings, search all of them
  7. Computer inventory and remote actions
  8. Find the source of account lockouts across all domain controllers
  9. Read-only overview of the forest's certificate authorities with an ESC security review
  10. A command window for directory commands on the same domain controller and account
  11. E-mails to users from templates with account data
  12. Kerberos with signing and encryption; no directory data on disk; no telemetry
  13. English and Polish user interface, light and dark theme
- **Keywords** (*MV: Partner Center's name for the search terms: up to 7, each at most 40 characters, at most 21 words
  in all*): `LDAP`, `domain controller`, `user management`, `domain administration`, `bulk edit`, `account lockout`,
  `directory console` – the recommendation of **Q20** (13 words). The draft before MV had `Active Directory`,
  `Group Policy` and `AD Recycle Bin` among them. *MV – the policy wording:* 10.1.3 says keywords must "not use other
  product titles unless those products are also published by you", Microsoft's keyword guidance says "Avoid brand names
  (unless they're your own)", and 10.1.1 forbids a name or metadata "the same as" another product's or misleading; a
  truthful compatibility statement is allowed in the description. So the three names of Microsoft's products are a
  certification risk in the keywords and none in the description, which keeps them (Q20).
- **Screenshots** (D27) with captions: main window (light) *"Domain tree and fast lists"*; main window (dark) *"Dark theme"*;
  Watchdog event details *"Who changed what, and when"*; Group Policy *"Policies in the domain tree"*; administrative
  templates *"Policy settings from the latest ADMX templates"*; lockout source *"Who locks out an account, and from
  where"*; PKI overview *"The forest's certificate authorities at a glance"* (*review round 1 of MV: no Microsoft
  product name in a caption, D27 – the draft before had "Group Policy in the tree", "Group Policy from the latest ADMX
  templates" and "Certificate Services at a glance"*).
- **Store logos:** 300×300 app tile icon (D6). **Copyright and trademark info** (at most 200 characters): *© 2025–2026
  AD_MNG contributors. Active Directory and Windows are trademarks of the Microsoft group of companies; Sternik AD is
  not made or endorsed by Microsoft.* (162 characters; the holder follows the rename's decision about `Company`; *MV:
  the trademark sentence is new*). **Additional license terms:**
  `https://github.com/DarienRahl/AD_MNG/blob/main/LICENSE` alone (left empty, Microsoft's standard application licence
  terms would apply **[verify]** – *MV: confirmed; and a single URL is shown as a link, while text with a URL is shown
  as plain text, so the field holds the address alone – the LICENSE file names the Apache License 2.0 and NOTICE lies
  beside it*).
- **What's new in this version:** the first paragraph of the release's *English summary* (`docs/releases/vX.Y.Z.md`) –
  *MV: left empty for the first submission (there is no earlier version in the Store); at most 1,500 characters*.

### 5.2 Listing draft – Polish (pl-pl)

- **Nazwa:** Sternik AD (*review round 2 of MV: the reserved Store name of* **Q1**). **Krótki opis:**
  *Sternik AD – szybka, nowoczesna konsola lokalnej usługi Active Directory:
  użytkownicy, grupy, komputery i jednostki organizacyjne, edycja zbiorcza, Kosz AD, zasady grupy, dzienniki zdarzeń i okno
  PowerShell. Dane czytane na żywo, zero danych katalogu na dysku.* (*MV: 260 characters – Microsoft recommends at most
  270; the draft before MV had 273, the English one has 225.*)
- **Opis:**

  > Wymaga lokalnej domeny Active Directory: kontrolera domeny osiągalnego z tego komputera i konta domenowego.
  >
  > Sternik AD to konsola Windows dla administratorów lokalnej usługi Active Directory: szybka, nowoczesna alternatywa dla
  > klasycznych konsol administracyjnych, która łączy zadania, do których dziś potrzeba kilku osobnych narzędzi.
  >
  > WERSJA ZAPOZNAWCZA: wersje 0.x są zapoznawcze. Aplikacja jest testowana automatycznie (testy jednostkowe, testy UI na
  > Windows, testy integracyjne na kontrolerze Samba AD), ale nie przeszła jeszcze pilotażu na produkcyjnej domenie Windows
  > Server – zacznijcie od domeny testowej lub konta z ograniczonymi uprawnieniami.
  >
  > CODZIENNA ADMINISTRACJA – drzewo domeny, szybkie listy bez limitu 2000 obiektów, wyszukiwanie w trakcie pisania, znajome
  > karty właściwości i akcje helpdesku.
  > EDYCJA ZBIORCZA – zmiana setek użytkowników, komputerów, grup lub kontaktów naraz, z podglądem przed → po, walidacją,
  > raportem i cofaniem.
  > KONTA Z ARKUSZA – wklej arkusz z kadr; każdy wiersz jest sprawdzany, zanim cokolwiek zostanie zapisane.
  > KOSZ AD – przeglądanie i przywracanie usuniętych obiektów, pojedynczych albo całych poddrzew OU.
  > PRZEGLĄD KONT I UPRAWNIEŃ – konta zablokowane, z wygasającym hasłem i nieaktywne; każde konto z większymi prawami niż
  > zwykły użytkownik i skąd te prawa pochodzą.
  > KOMPUTERY I ZASADY GRUPY – inwentaryzacja i zdalne akcje przez WinRM; tworzenie i łączenie GPO, ustawienia z szablonów
  > ADMX, wyszukiwanie ustawienia we wszystkich GPO, podgląd „co dostanie komputer”.
  > USŁUGI CERTYFIKATÓW – przegląd PKI lasu tylko do odczytu, kto naprawdę może się zapisać, przegląd bezpieczeństwa ESC.
  > DZIENNIKI ZDARZEŃ – kto blokuje konto i skąd, nieudane logowania – ze wszystkich kontrolerów domeny naraz.
  > OKNO POWERSHELL – PowerShell 7 obok okna połączenia: polecenia odczytu na tym samym kontrolerze i koncie, wyniki w tabeli.
  > Uruchamia wyłącznie polecenia, które wpiszesz.
  > WIADOMOŚCI DO UŻYTKOWNIKÓW – e-maile z szablonów z danymi konta przez SMTP, usługę Sternik Watchdog albo klasycznego
  > Outlooka.
  >
  > BEZPIECZEŃSTWO OD PODSTAW – Kerberos z podpisywaniem i szyfrowaniem, jeden kontroler domeny na okno, każda zmiana przez plan
  > do przejrzenia (podgląd, dziennik, cofanie). Na tym komputerze nie zostają żadne dane katalogu: wszystko jest czytane na
  > żywo i trzymane w pamięci tylko na czas wyświetlania. Bez telemetrii, bez reklam, bez konta u nas.
  >
  > WYMAGANIA – Windows 10 22H2 lub Windows 11 (x64), dostęp sieciowy do kontrolera domeny i konto w Active Directory. Funkcje
  > Outlooka wymagają klasycznego Outlooka; podgląd wiadomości – Microsoft Edge WebView2 Runtime. Opcjonalny monitor zmian
  > Sternik Watchdog działa na serwerze Debian i instaluje się go osobno.
  >
  > Otwarte oprogramowanie na licencji Apache 2.0.

- **Funkcje produktu:** 1. Szybkie listy bez limitu 2000 obiektów i wyszukiwanie w trakcie pisania · 2. Edycja zbiorcza z
  podglądem przed → po, walidacją, raportem i cofaniem · 3. Zakładanie użytkowników, kontaktów, grup i komputerów z arkusza ·
  4. Przywracanie usuniętych obiektów i całych poddrzew OU · 5. Przegląd kont zablokowanych, wygasających,
  nieaktywnych i uprzywilejowanych · 6. Obiekty zasad: tworzenie, łączenie, ustawienia ADMX, wyszukiwanie we wszystkich ·
  7. Inwentaryzacja komputerów i zdalne akcje · 8. Źródło blokad kont ze wszystkich kontrolerów domeny ·
  9. Przegląd urzędów certyfikacji lasu tylko do odczytu z przeglądem bezpieczeństwa ESC · 10. Okno poleceń katalogu na
  tym samym kontrolerze i koncie · 11. E-maile do użytkowników z szablonów z danymi konta · 12. Kerberos z podpisywaniem i
  szyfrowaniem; zero danych katalogu na dysku; bez telemetrii · 13. Interfejs po polsku i angielsku, motyw jasny i ciemny
  (*review round 1 of MV: as the English ones, Q21 – the draft before had "z Kosza AD", "Zasady grupy", "przez WinRM",
  "AD CS", "PowerShell 7" and "klasyczny Outlook"*)
- **Słowa kluczowe:** `LDAP`, `kontroler domeny`, `zarządzanie kontami`, `administrator domeny`, `edycja zbiorcza`,
  `blokady kont`, `konsola katalogu` (*MV: the recommendation of Q20; the draft before MV had `Active Directory`,
  `zasady grupy` and `Kosz AD`*).
- **Zrzuty ekranu:** te same siedem obrazów w wersji polskiej (D27), podpisy: *Drzewo domeny i szybkie listy*; *Motyw
  ciemny*; *Kto co zmienił i kiedy*; *Zasady w drzewie domeny*; *Ustawienia zasad z najnowszych szablonów ADMX*; *Kto
  blokuje konto i skąd*; *Urzędy certyfikacji lasu w skrócie* (*review round 1 of MV: as the English captions – the
  draft before had "Zasady grupy w drzewie", "Zasady grupy z najnowszych szablonów ADMX" and "Usługi certyfikatów w
  skrócie"*).
- **Prawa autorskie i znaki towarowe:** *© 2025–2026 AD_MNG contributors. Active Directory i Windows są znakami
  towarowymi grupy Microsoft; Sternik AD nie pochodzi od firmy Microsoft ani nie jest przez nią polecany.* (174
  characters). **Dodatkowe postanowienia licencyjne:** the address
  `https://github.com/DarienRahl/AD_MNG/blob/main/LICENSE` alone, so that it is shown as a link.
- **Co nowego w tej wersji:** pierwszy akapit wstępu notatek wydania (`docs/releases/vX.Y.Z.md`); empty for the first
  submission.

## 6. Release process

- **Where it plugs in.** `release.sh` is unchanged: the version stays `VersionPrefix`, and `build-msix.ps1` derives `X.Y.Z.0`.
  `release.yml`: the `plan` output `msix` and the `msix` job (D9); `plan` already rejects malformed tags
  (`release.yml:140-144`); the `release` job attaches `dist/*` as today plus the package when the job ran. `ci.yml`: the `msix`
  job and its artifact (D9). `checks`: `check_msix.py` and its self-test through `release.sh check` (`ci.yml:49`).
- **Release notes.** `notes.py downloads()` adds the `.msix` row under the same condition as the workflow – no suffix
  and the Store identity set – read from `identity.json` **of the release commit**: in the two-step path the notes are
  rendered at *publish* time while the build uses the Prepare commit (`docs/dev/releasing.md:37-46`), so `notes.py`
  reads the file with `git show <marker sha>:packaging/msix/identity.json` when a marker is given, and from the working
  tree otherwise (the one-step path releases the commit that holds the notes). The checksum paragraph names the package;
  `releasing.md` "six files" becomes "seven files" in that case. `NEXT.template.md`, section *Aktualizacja z*: a line
  for the Store edition (*"Wersja ze sklepu Microsoft Store zaktualizuje się sama, gdy aktualizacja przejdzie
  certyfikację – zwykle w ciągu trzech dni roboczych od przesłania jej do sklepu"*) – added in M7, once the app is live.
  *MV: certification takes "up to three business days", counted from the owner's submission, not from the GitHub
  release, and publishing takes about 15 minutes more; the line said "1–3 days from the release".*
- **Ordering.** GitHub release first (as today), Store upload after it. Certification takes hours to about three working days
  (owner's text; *MV: confirmed, "up to three business days"; a restricted-capability review may add time*); in
  *Submission options* choose *publish automatically after certification* for patches and *manually* when the GitHub
  release notes need a coordinated announcement **[verify the option names]** – *MV:* the section is *Publishing hold
  options*, with **Publish this submission as soon as it passes certification** (the default), **Don't publish this
  submission until I select Publish now** and **Start publishing this submission on** a date at least 24 hours ahead.
  While the product is not discoverable (D22), the *Schedule* section takes no dates; the hold options still work.
- **No rollback in the Store.** A newer package can only be replaced by a higher version; the existing rule "a release that is
  really wrong gets a new patch version" (`docs/dev/releasing.md:124`) already fits. *MV: partly – a rollback for new
  acquisitions is documented: a new submission with the older package (packages may come in any order) stops new
  installs of the bad one; existing installs keep the bad version until a higher one ships. So a bad release gets a
  patch version, and the Store may meanwhile be set back to the previous package for new customers.*
- **What stays manual (on purpose):** the Partner Center submission (upload, *What's new*, submit), answering certification
  questions, the listing when features change (paste from `packaging/msix/listing/`), screenshots for releases that change the
  look.
- **Later automation (not now).** Partner Center's submission API, driven by the `msstore` CLI (`msstore publish`) or the
  Store's GitHub Action, needs an Entra ID app registration associated with the Partner Center account, its tenant id, client
  id and a client secret as GitHub secrets **[verify]**; that is a new secret with publishing rights, and the manual upload
  takes a few minutes per release. Revisit after a few releases (**Q13**). *MV: more is needed than written – an Entra
  tenant associated with the Partner Center account (its Global administrator associates it), the Entra application
  added to the account with the Manager role, and four secrets (tenant id, client id, client secret and the seller id
  `SELLER_ID`); the action is `microsoft/microsoft-store-apppublisher`; it publishes updates only (the first
  publication is made in Partner Center), of free products only; the sign-in is the Entra application's, not the
  owner's personal Microsoft account; and `msstore publish` discards changes staged in a draft submission. So it can
  start only after the first publication is live.*

## 7. Units (M1–M8, MV)

Every unit ends green on both CI runs (Linux checks and the Windows jobs) and with the docs it changes in both languages.
Sizes: S – a day or less, M – a few days, L – a week or more of an agent's work with CI rounds.

**M1 – Visual assets (S).** `tools/icon/build-msix-assets.sh`; `packaging/msix/Assets/*.png` (about 17 files) and
`packaging/msix/listing/*.png` rendered from `tools/icon/admng-icon*.svg`; `tools/packaging/check_msix.py` (asset part and
`--self-test`) in `release.sh check`. Tests: the check (every file, every size; a missing or resized file fails) and its
self-test, run by the `checks` job. Docs: `docs/assets/icons/README.md` (a paragraph: the MSIX assets come from the app icon's
SVG, how to regenerate), `CLAUDE.md` (the Icons bullet names the new script).

*As built (M1):* `tools/icon/build-msix-assets.sh` renders 52 pictures, committed: 51 in `packaging/msix/Assets/`, the
300 × 300 app tile icon in `packaging/msix/listing/app-tile-icon-300x300.png` (416 KB together, about 3 s). The renderer
is `build-icon.sh`'s: its embedded Node script moved into `tools/icon/render-svg.js`, which both scripts use (it also
refuses an SVG without `width="256" height="256"`, which it would otherwise render clipped); `build-icon.sh` renders
`AdMng.ico` and `admng-icon-256.png` to the same bytes through it as before (the committed `AdMng.ico` was rendered by
another Chromium and is left as it is). Pillow places the render on a transparent canvas. The list of pictures is one
table, `ASSETS` in `tools/packaging/check_msix.py`; the generator reads it through `check_msix.py --list-assets`, so a
new picture is one line and a re-render, and it deletes everything in `Assets/` that the list does not name – files of
any kind and folders, as the check refuses them – and the unlisted pictures of `listing/` (the listing texts of M6
stay). The check `assets` (run by `release.sh check`, so by the CI job `checks`, after `--self-test`) does more than D6
said: each picture must be a well-formed PNG (signature, IHDR first, the CRC of every chunk, IEND last, as much pixel
data as the header says), 8-bit RGBA (the transparent background), of its listed size, and nothing else may lie in
`Assets/` (M2 packs the whole folder) and no other picture in `listing/`. Where the note was silent or out of date:
- **The set follows Microsoft's guidance, not the remembered 17 files.** "Construct your Windows app's icon" lists the
  app list icon in 14 target sizes (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256; 16/24/32/48/256 as the bare
  minimum) under *Required*, and three files of each size "even if the icon is the same" – plated, `_altform-unplated`
  (dark theme) and `_altform-lightunplated` (light theme), without which "your icon will appear on a system icon plate".
  M1 builds all 42 (vector renders cost nothing; without them Windows scales the next larger size down, 48 → 36 px on a
  150 % taskbar). The package logo is required the same way – *"These assets are required to publish to the Microsoft
  Store"*, `StoreLogo` under *"Default / Dark theme (required)"* at 100, 125, 150, 200 and 400 % –, so M1 builds all
  five (50, 63, 75, 100 and 200 px, the icon filling the picture; the first round built only D6's 100 and 200 %, which
  verification round 1 found). Of the medium tile the guidance requires the 100 % file alone (*"Windows 11 does not use
  the tile assets, but currently at minimum the Medium tile assets at 100% are required to publish to the Microsoft
  Store"*); D6's 200 % stays beside it, and so do D6's `Square44x44Logo.scale-100/-200`, although the guidance calls the
  app list icon by scale optional (Windows 10 only). So every file the guidance marks required is built, plus those
  three optional ones of D6; left out are the other optional files – the app list icon and the medium tile at 125, 150
  and 400 %, the light-theme variants (`_altform-colorful_theme-light`), the small, wide and large tiles and the badge
  logo. The listing needs only the 1:1 app tile icon: Partner Center's *Screenshots and images* page *"strongly
  recommends"* it for apps and shows it instead of the package logo; poster and box art *"do not apply to apps"*.
- **No splash screen.** The schema reference of `uap:VisualElements` gives `uap:SplashScreen?` – zero or one –, and a
  desktop app never shows it; M2's template leaves the element out (the note under D3's template). If `makeappx` or the
  certification kit asks for it after all, M2 adds a 620 × 300 row to `ASSETS` and re-renders.
- **Composition** (D6 named only the tile's): the target-size icons, the app list icon and the package logo are the icon
  over the whole picture, drawn like the frames of `AdMng.ico` (the nine sizes both have are the same pixels), so the
  taskbar looks the same in both editions; the medium tile is the icon-based tile of Microsoft's Windows 10 tile
  guidance – *"your app's icon against a transparent background"* – with the icon at 100 of 150 px, two thirds. The
  icon-based tile names no margin, so its margins of 16.7 % follow the rule the same page gives for full-bleed tiles,
  *"at least 16% margins on each side"*. The simplified `admng-icon-small.svg` draws 16, 20 and 24 px (D6's "16–24", as
  in `AdMng.ico`), `admng-icon.svg` everything from 30 px.
- **`.gitattributes`** – `packaging/** text eol=lf` (for the Debian tree) turned the CR LF of the PNG signature into LF
  when a picture under `packaging/msix` was staged: the staged blob was one byte shorter and the check refused it ("not a
  PNG file"). `*.png binary` after it keeps every picture as it is; the 18 PNGs already in the repository were binary
  already and did not change.
- **No template yet**, so the check holds the pictures to `ASSETS` alone; M2's template check adds that every picture the
  template names has its files in `ASSETS`.
- `CLAUDE.md` got a Layout row `packaging/msix` now (the folder exists from M1; M2 adds the manifest and `identity.json`
  to it) and `check_msix.py` in the `tools/packaging` row; `releasing.md` (*Checks*, *Troubleshooting*), `CONTRIBUTING.md`
  and the `checks` job's comment name the new check.

Tests (test-first): `check_msix.py --self-test`, 293 cases – the PNG reader on two fixtures written by Pillow and by
ImageMagick (not by the test's own writer), eleven broken files (no signature, the signature's CR LF turned into LF, cut
off in and between chunks, a damaged byte, IHDR not first, no IEND, data after IEND, no pixel data, pixel data of
another size, pixel data that does not decompress), the check on a complete temporary tree and each fault alone (a
missing, resized, RGB-only or damaged picture, an unlisted picture, file or folder in `Assets/`, an unlisted picture in
`listing/`, a listing text that passes, every picture missing), the list itself (unique paths in the two folders, the
icon centred on whole pixels, its SVG present, each picture drawn from the SVG that `AdMng.ico` uses at that size – the
sizes `build-icon.sh` renders from `admng-icon-small.svg` are read from the script, not from the function that drew the
list –, everything the guidance marks required listed: the 42 app list files, the medium tile at 100 % and the package
logo in its five scales and pixel sizes; the `--list-assets` format) and the command line (an unknown check is refused
by name, the usage line). Seen failing first: against stubs 23 of 231 cases failed; `check_msix.py` and `release.sh
check` failed with 49 missing pictures before the first render; in round 2, 8 of 281 cases failed before the three
package logos and the command-line fix, and on a scratch copy with `app_icon`'s boundary moved to 30 px the three 30 px
pictures and the boundary case failed (the first round's case, which compared the list with `app_icon`, passed that
mutation), and with 30 also added to `build-icon.sh`'s small sizes the case on those sizes failed. The generator was run
twice in the first round: the second run wrote the same bytes, removed a stray `Square71x71Logo.scale-100.png` (which
the check had reported) and kept a listing text; in round 2 it wrote the 49 earlier pictures to the same bytes and
removed a stray `Assets/notes.txt` and `Assets/old/`, which the version before had left for the check to report.

*[verify] settled in M1, and how:* learn.microsoft.com is blocked from the session, but its pages' sources are public
repositories that `git` reaches through the session's proxy, so they were read in a sparse clone:
`MicrosoftDocs/windows-dev-docs` – `hub/apps/design/iconography/app-icon-construction.md` (the sizes, variants and
file-name qualifiers above, the package logo's five scales among them), `uwp/launch-resume/live-tile-icons.md` (the tile
margins) and `hub/apps/publish/publish-your-app/msix/screenshots-and-images.md` (the listing's logos; it also says that
desktop screenshots must be at least 1366 × 768 – D27's [verify], marked settled there; M6 builds the screenshot set on
it) – and `MicrosoftDocs/winrt-related` –
`winrt-related-src/schemas/appxpackage/uapmanifestschema/element-uap-visualelements.md` and
`element-uap-splashscreen.md` (the splash screen is optional). Still **[verify]**, for M2 on the runner: that
`resources.pri` is needed to pick among the qualified files and `makepri`'s syntax (D6), that `makeappx` takes the
manifest without a splash screen, and what the certification kit says about the pictures – *settled in M2: all three;
the kit's tests* App resources *and* Branding *pass (M2's As built)*.

*CI (M1):* pushed with M2's spike: CI run 47983326517 (commit `e5437f24`) is green in every job, its `checks` job
included.

**M2 – Package and install test in CI, with the CI test identity; the spike (M–L).** First, a throwaway CI run that lists
the SDK tools and the App Certification Kit on the image (D1; with Q16 if a tool is missing). Then
`packaging/msix/AppxManifest.xml`, `packaging/msix/identity.json` (all null), `tools/packaging/build-msix.ps1`,
`tools/packaging/test-msix-install.ps1`, the shared selection function used by the release's zip step too (D2),
`check_msix.py` (template, identity, family name, version mapping), the CI `msix` job and artifact (D9), the WACK report. The
packaged run uses today's `--smoke-test` plus `--smoke-report` and `--expect-packaged`, launched through
`ActivateApplication` (D8). The unit records in the note's *as built*: the tools on the image, whether sideload and
activation work on the runner, whether `ActivateApplication` passes arguments, whether exit code and handles pass through the
alias, what WACK reports, the package size and the time of the job. Tests: the CI job itself; `check_msix.py` self-test
cases; `StartupOptionsTests` for `--smoke-report` and `--expect-packaged`. Docs: `CLAUDE.md` (Layout row `packaging/msix`,
Commands: how to build and test the package on Windows), `docs/dev/README.md` row. **After M2 the owner can reserve the name and
validate the first package (section 9 steps 2–5).** *M2: steps 2–4 can be done now, step 2 timed against the planned
1.0.0; the upload of step 5 refuses today's 0.x CI package on its version (Q10, M2's As built), and the step says what
to do instead.*

*As built (M2):* the Store package is built and install-tested on every push whose Windows job uploads the program
(D9). `packaging/msix/AppxManifest.xml` is D3's template without the splash screen (M1); `packaging/msix/identity.json`
holds the six keys of D3, all `null`.
`tools/packaging/AdMng.Packaging.psm1` is the module of D2 – `Select-ProgramFiles` (the zip's rule, used by the zip
step of `release.yml` too), the package version, the identity with its computed family name, the template's filling,
the makeappx mapping file, the comparison of the installed files, the tool lookup, `Invoke-Tool` (each tool with its
bound), `Start-PackagedApplication` (`ActivateApplication`, bounded) and `Invoke-BoundedProcess` (the run through the
alias, bounded) –, tested by `AdMng.Packaging.Tests.ps1` (59 cases, plain PowerShell, also on Linux).
`build-msix.ps1` writes `AdMng-<version>-win-x64.msix`; `test-msix-install.ps1` runs D8's steps 1–3, 5 and 7 (it
fails when the package, its alias or its data folder is left after the uninstall) and the certification kit. The CI
job `msix` (`needs: windows`) downloads the publish folder, runs the module's tests and both scripts and keeps the
package with `msix-smoke.txt`, `msix-smoke-alias.txt` and `wack-report.xml` as the artifact `AdMng-win-x64-msix` (14
days). In the program: `--smoke-report <file>` (the console output goes into the file too, at
once – `SmokeReport`), `--expect-packaged` and the identity line of every smoke run (`SmokeTest.Packaged.cs`,
`Services/PackageIdentity.cs`). Where the note was silent or out of date:
- **The tools are on the image (D1, Q16 not needed).** The first CI run of the spike (47983326517) listed
  `windows-latest` = image `windows-2025-vs2026` version 20261129.326.1 (the name in the job's header; the spike printed
  its `ImageOS`, `win25-vs2026`, which also names the image's release), Windows Server 2025 Datacenter 10.0.26100.33828:
  Windows Kits `bin\10.0.26100.0\{x64,x86,arm64}` with `makeappx.exe` and `makepri.exe` 10.0.26100.9457 and
  `signtool.exe`, and `App Certification Kit\appcert.exe` 10.0.26100.9457; none of them on `PATH`, and the older folders
  `10.0.14393.0` to `10.0.17134.0` hold none. So the scripts take the newest `bin\10.*\x64`, and Q16's build-tools
  package is not used.
- **`resources.pri` is required, and makepri splits it unless told not to.** Without it `makeappx pack` refuses the
  manifest (*The file name "Assets\StoreLogo.png" ... doesn't exist in the package*, 0x80080204): the manifest names
  `Assets\Name.png`, and only the qualified files exist. `makepri createconfig /cf <file> /dq lang-en-US /pv 10.0.0 /o`
  (D6's `/dq en-US_pl-PL` is not used: the pictures carry no language, and a default language is all `/dq` needs)
  writes a `<packaging>` element with *autoResourcePackage* for language, scale and DirectX level, and `makepri new`
  then put the 125, 150, 200 and 400 % pictures into `resources.scale-*.pri` files for resource packages that a single
  `.msix` does not have. The script removes `<packaging>`, indexes a folder that holds `Assets\` alone (`/pr`, the
  manifest by `/mn`) and checks with `makepri dump` that every picture is a candidate of the one `resources.pri` (51).
- **No staging folder.** `makeappx pack /f <mapping> /p <package> /o` packs from a mapping file ("[Files]", then
  `"source" "path in the package"`), so the program is not copied; the semantic validation stays on.
- **The version (Q10 settled).** makeappx and `Add-AppxPackage` take `0.17.0.0` – sideloading works, although the
  schema page of `Identity` says the major part cannot be 0 (*MV: its source on GitHub says so; the live page does not*)
  –, but Microsoft's *App package requirements for MSIX app*
  (Package version numbering) says for Store packages: *"The other sections must be set to an integer between 0 and
  65535 (except for the first section, which cannot be 0)."* So the Store takes no `0.x.y.0`; by Q10's accepted
  answer the first Store submission waits for 1.0.0. `check_msix.py version` and `build-msix.ps1` say so for a 0.x
  version (with the Store identity set, the script writes a warning); CI keeps packing `VersionPrefix` for the install
  test. So D30's early validation refuses a 0.x CI package on its version; whether the same upload also reports
  identity or `runFullTrust` problems is **[verify]**. Section 9 step 5 gives the owner the two ways (upload the 0.x
  package and expect that error, or build a 1.0.0 candidate on Windows), step 2 times the name reservation against the
  planned 1.0.0, and step 7 says the first submission is 1.0.0 at the earliest (D30, Q10). *MV: the upload shows
  identity errors but not the `runFullTrust` decision, and a 1.0.0 candidate could take 1.0.0's full name before its
  release, so step 5 now uploads D30's validation candidate (1.0.65535), and 1.0.0 is the first submission by the
  owner's decision of 2026-12-08.*
- **The CI test identity's publisher display name** is the project's `Company` read from `Directory.Build.props`
  (Q6), as the Store identity's will be; its family name is `AdMng.CiTest_k1agkkzm36n6t`, which Windows gave and the
  module computed alike.
- **Both launch paths run (D8 step 5).** `ActivateApplication(<family>!AdMng, <arguments>, AO_NOERRORUI)` starts the
  packaged process and returns its id; the arguments arrive as given (`"two words"` as one argument), and the exit code
  is read from a handle opened at once (`SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE`, the last
  to stop it at its bound). Through the alias `%LOCALAPPDATA%\Microsoft\WindowsApps\AdMng.exe`, `Start-Process` with
  redirected standard output and error gets the process's output and its exit code (the spike's `-Wait` got the 7 of its
  stand-in); the install test starts it with `Invoke-BoundedProcess` – `Start-Process` without `-Wait`, the handle read
  at once so the exit code stays readable, at most 180 s, then stopped with its child processes. Both runs have package
  identity; the install test runs the smoke test both ways and requires `SMOKE TEST PASSED` and the identity line with
  the installed package's full name from each.
- **D5's [verify] was wrong:** the installed `AdMng.exe` started directly from its `WindowsApps` folder also runs with
  package identity on this Windows (spike, run 47983326517) – the alias is for operators, not for the identity.
- **D28/P8 needs another start:** a process started by `ActivateApplication` gets the caller's current directory
  (`D:\a\AD_MNG\AD_MNG`, the step's), so the install test does not see Start's directory, which is explorer's; M3's P8
  sets the caller's directory to explorer's before it activates, or reads it on the pilot.
- **Sideloading and the runner (D8's risks).** The image has `AllowDevelopmentWithoutDevLicense = 1`; a package signed
  with a certificate in `LocalMachine\TrustedPeople` installs in seconds (signature kind *Developer*; the spike's 5.6 KB
  stand-in in 0.9 s, the real program in 2.8–3.8 s in five runs), and
  `Remove-AppxPackage` takes the package, its alias and its data folder away. The runner account is an elevated
  administrator in the interactive session 2 with explorer running, so activation works on the hosted runner.
- **What makeappx and signtool add** beside the packed files: `AppxBlockMap.xml`, `AppxSignature.p7x` and
  `AppxMetadata\CodeIntegrity.cat`; the install test compares everything else with the program files, the manifest,
  `resources.pri` and the pictures, and the program files by their SHA-256 with the publish folder (D2's "same bytes").
- **The certification kit (D1).** `appcert.exe reset`, then `appcert.exe test -appxpackagepath <package>
  -reportoutputpath <xml>` (its usage text and Microsoft's page agree); it needs an administrator in an active user
  session, which the runner is, and it runs "without application deployment" on the signed copy after the uninstall.
  Its report is printed test by test with its messages; each test that does not pass becomes one warning annotation
  (its messages are in the log and the report – one per message had made about 33 annotations per push), and it never
  fails the job. The tests of the pictures, *App resources* and *Branding*, pass.
- **The application's side of D12 begins here:** `PackageIdentity.CurrentFullName()` (static, `GetCurrentPackageFullName`)
  is what M3's `AppDistribution` builds on; `SmokeTest.Packaged.cs` exists from M2 with the identity check and the
  report file, and M3 adds its probes there. It is a `DllImport`, like every native call of the App; D12's
  `LibraryImport` needs `AllowUnsafeBlocks` in the project, which M3 decides with `AppDistribution`.
- **The `msix` job runs also when a later step of the Windows job failed:** the Windows job has the output
  `program-artifact` (the id of its upload), and the `msix` job's condition is that output, not the job's result.

Measured in CI run 47988163471 on `46f825ec`, with the real program: the job `msix` took 3 minutes (build 8 s, the
install test 146 s). Every tool the two scripts start has its own bound – `makepri` 30 s per call (it took at most
0.1 s), `makeappx` 120 s (7.0 s here, 6–10 s in the five runs with the real program, 47988163471 to 48014718894),
`signtool` 60 s (2.0 s here, 2–3 s in the five runs), each smoke run 180 s, the kit's reset 120 s and its test 300 s –,
so a hanging tool ends its step and the package and the reports are still uploaded; the job's limit is 25 minutes,
above the sum of those bounds (about 19 minutes with the waits after a stop) and the rest of the job (under a minute).
`Add-AppxPackage` and `Remove-AppxPackage` are not tools the scripts start but calls to the deployment service, and
they have no bound of their own (2.8–3.8 s and 1.3–1.9 s in the five runs): a hang there is stopped only by the job's
limit, which then loses the artifact.
`AdMng-0.17.0-win-x64.msix` is 76.4 MiB (the 31 program files 192.3 MiB; the artifact `AdMng-win-x64-msix`, zipped with
the reports, 76.0 MiB – 79,724,640 bytes). Install 3.4 s, uninstall 1.3 s, nothing of the package left after it. Run
47993445040 on `9d001795` (the program of `5ece15c8`; `9d001795` changed only docs) measured install 3.2 s, smoke runs
of 55 s each, the kit 58 s and the install test 185 s. The smoke test ran with package identity from `C:\Program Files\WindowsApps\AdMng.CiTest_0.17.0.0_x64__k1agkkzm36n6t\` – `$PSHOME`
there, still the single file – in 46 s through `ActivateApplication` and 44 s through the alias (the English and Polish
passes 21–23 s and 17 s). The certification kit took 41 s: overall **PASS**, 23 tests PASS, and *Blocked executables*
FAIL without counting against the overall result. That test lists the process-launch functions `CreateProcessW` and
`ShellExecuteW` in `AdMng.exe` (`ShellExecuteExW` in WPF's `PenImc_cor3.dll`) and names such as `PowerShell`,
`powershell.exe`, `cmd.exe`, `reg`, `cscript`, `wscript`, `bash` and `MSBuild` in `AdMng.exe` (the embedded PowerShell
engine), `D3DCompiler_47_cor3.dll`, `pwrshplugin.dll` and the XML documentation files `AdMng*.xml` that the publish puts
beside the program (the zip ships them too) – the finding D1 expected. Whether Partner Center's own checks weigh it
shows at the first upload (section 9 step 5); M6's certification notes name the PowerShell window as the reason. *MV:
settled – Microsoft lists* Blocked executables *among the optional tests of desktop apps, "informational only and will
not be used to evaluate your app during Microsoft Store onboarding" (D1).* The DPI
test, for which the spike's stand-in got a WARNING (it declares no DPI awareness), passes (`app.manifest` declares
PerMonitorV2). The spike job was removed after this run; the job `msix` is what stays.

Tests (test-first): `StartupOptionsTests` (8 cases, Windows; they did not compile before the options existed, nor the
case of `CheckPackage` before it was internal); `check_msix.py --self-test` 382 cases (347 when written in
`5be5b255` – 41 of 346 failed against stubs, and a case for a template without capabilities then found an
operator-precedence bug of the capability check –; the CI family-name case of `5ece15c8`; five cases of the names'
places and the architecture from review round 1, which failed 5 of 353 before the check; 21 cases from review round 2
– the fixed values of D4, D5 and D26 and the version's summary for a suffix –, of which 18 failed before the check, the
other three, a newer `MaxVersionTested` and the summaries of 1.2.3 and 0.17.0, passing as they should; eight cases from
review round 3 – a package-level firewall-rules extension and COM server, a package dependency, the two virtualization
elements in `Properties`, an element of the application beside its pictures and the alias, and a `MaxVersionTested`
part above 65535 –, of which seven failed before the check, 375 of 382, the eighth, `10.0.65535.0`, passing as it
should); `AdMng.Packaging.Tests.ps1` 59 cases (42 after review round 1: run first without the module; mutations of the
`.pdb`
rule, of the appended bit of the publisher id and of the XML escaping each failed it; the three cases of
`Compare-PackageFiles` failed 2 of 39 with the rule that had counted `AppxManifest.xml` among the added files – a bug
the spike's second run, 47987755671, found on the runner; the order case and the two of `Invoke-BoundedProcess` from
review round 1 failed first on Linux, the bound's again with the `Kill` removed. Review round 2 added twelve: the eight
identity rules shared with `check_msix.py` (an empty or a padded value, a value that is no string, a Store ID of
another form, the two length limits, an unknown key and one that differs in case only) and the `Invoke-Tool` case
failed first – 9 of 54, the latter after 21.8 s for a child sleeping 20 s –; the reserved device names `CON` and
`com1` and an identity name of two characters (`ab`) passed before the change, as they should – the module already
refused them –, and a copy of the module with the device-name rule removed fails the first two; the quoting of `a\"b`
and `C:\x\"y z`, added to an existing case, fails a copy with the doubling of backslashes before a quote removed.
Review round 3 added five: the case that a tool's `started` line is printed although a child process still holds the
pipes failed first (54 of 55, on Linux), and four cases hold the other paths of the rewritten `Invoke-Tool` – the
exit code of a failing tool, with and without `-AllowFailure`, 80 KB of standard output before standard error, kept
whole and in order, and the bound –, which the old reading passed too). Both test sets also hold the CI test
identity's family name as Windows gave it on the runner.

*Review round 1 (M2):* the run through the alias had no bound of its own (`Start-Process -Wait`): a program hanging
before the smoke test's 120 s fail-safe would have held the step until the job's limit cancelled it, losing the
uninstall, the certificate's removal, the facts and the artifact – it is now `Invoke-BoundedProcess`, which also quotes
the arguments that `Start-Process` joins unquoted. Both runs require the installed package's full name in the identity
line (the alias run had taken any). `Select-ProgramFiles` had sorted a copy of the files (the cast made a new array): it
sorts them now, ordinal and case-insensitive – NTFS's order, the zip's before; on Linux `Get-ChildItem` gives another.
`check_msix.py template` pins the names' places and x64 (a display name written out, the two names swapped, or arm64
had passed). The kit's findings are one annotation per test. CLAUDE.md builds into `artifacts/msix`, which git ignores,
in a block of its own. The [verify] marks of D1, D3, D6, D7, D8, D9 and D11 that M2 settled carry inline notes, and D30,
M2's closing line and section 9 steps 2, 5 and 7 say what Q10 means for the owner.

*Review round 2 (M2):* two sentences above did not match the CI records: the second measured run is on `9d001795`
(the program of `5ece15c8`, which was pushed with it and never ran alone), and the certification kit gave the spike's
stand-in a WARNING for the DPI test, not a FAIL – both are corrected. `check_msix.py template` pins the application's
values and extensions, the device family and the languages that D4, D5 and D26 fix (an entry point `App.Main`, an
executable `Other.exe`, an alias `Sternik.exe`, `Windows.Universal`, a `MinVersion` of `10.0.22000.0` or a template
without `pl-pl` had passed) – not yet what D5 rules out outside the application (review round 3); `version` says "no
package" for a `VersionPrefix` with a suffix (it printed `None` and the 0.x reason). `signtool`, `makepri` and
`makeappx` had `Invoke-Tool`'s default of 600 s, which the 15-minute limit did not cover: every call now names its
bound, `Invoke-Tool` waits at most 5 s for output that a process left behind by the tool still holds, and the limit is
25 minutes, above the sum of the bounds. At its bound the `ActivateApplication` run is stopped with its child
processes, as the alias run is. The install test fails when the package's data folder is still there 10 s after the
uninstall (D8 step 7; it had only reported it). `Get-MsixIdentity` applies the rules of `check_msix.py identity`, and
the two point to each other. The opening line of M2's As built and the index row now say, as the `ci.yml` comment
does, that the job runs on the pushes whose Windows job uploads the program, and CLAUDE.md's install-test command takes
the newest package of `artifacts/msix`. CI run 48014718894 on `d44ddc5c` is green in every job; on the runner the
module's tests pass 54 of 54, and the `Invoke-Tool` case shows that the pipes are inherited on Windows too (none of the
tool's output was shown – the child's `started` line was lost – and the call returned after 5.4 s), so the hold the
round removed was not only theoretical; the job `msix` took 4 minutes (`makeappx` 9.7 s, the install test 186 s:
install 3.8 s, smoke runs of 57 and 58 s, the kit 57 s).

*Review round 3 (M2):* round 2's claim that `check_msix.py template` pinned the rest of what D5 fixes was too broad: the
check looked at the application only, so a package-level `Extensions` element (where firewall rules and a COM server
registration are declared), a `PackageDependency` and a virtualization element in `Properties` (`desktop6:` or flexible
virtualization) passed with "check_msix: OK". It now refuses any element of `Package` beside its six (a package-level
`Extensions` with its own message), anything in `Properties` beside the names and the logo, any dependency beside the
one `TargetDeviceFamily`, and anything in the application beside its `uap:VisualElements` and the alias's
`Extensions`; D14's last resort, flexible virtualization, would change the pin together with its restricted
capability `unvirtualizedResources`, which the capability pin refuses as well. `MaxVersionTested` takes no part above
65535, as the package version. `Invoke-Tool` read each stream with `ReadToEndAsync`, which gives nothing before the
stream ends: while a child process held the pipes, none of the tool's output was printed (run 48014718894 lost the
child's `started` line), and a tool's error text would have been lost the same way. It now reads both streams line by
line on its own thread – no delegate runs on another thread – and prints what arrived, with a notice that the output
may be incomplete; it returns the exit code, the output and whether it is complete. The tool times of the measured
paragraph are those of run 47988163471, with the ranges of the five runs beside them; D9 gives 3–4 minutes; and
`Add-AppxPackage` and `Remove-AppxPackage` are named as calls without a bound of their own (they are not started
processes, so `Invoke-Tool` cannot bound them; the job's limit stops a hang there, and the artifact is then lost).
CI run 48029096677 on `fd9ac0c9` is green in every job; on the runner the module's tests pass 59 of 59, and the
`Invoke-Tool` case now prints the child's `started` line before the notice, after 5.5 s; the job `msix` took 4 minutes
(`makeappx` 9.7 s, `signtool` 3.0 s, the install test 185 s: install 3.7 s, smoke runs of 57 and 56 s, uninstall
1.7 s, the kit 57 s).

*[verify] settled in M2, and how:* on the runner (the spike job of runs 47983326517 and 47988163471, the `msix` job of
47988163471): the tools and their versions, the certification kit and its command line, sideloading on Windows Server
2025, activation from the runner's session, that `ActivateApplication` passes the arguments, that the alias passes
handles and the exit code, that the direct start has identity, that `makeappx` takes the manifest without a splash
screen (M1's open point) and with its extension syntax (its schema validation on; the alias then works), that
`resources.pri` is needed and `makepri`'s syntax (D6), and that the kit passes the pictures (M1's open point). From the
sources of Microsoft's pages (read through git as in M1: `MicrosoftDocs/msix-docs`, `MicrosoftDocs/windows-dev-docs`,
`MicrosoftDocs/winrt-related`): the certificate of D8 step 1 (*Create a certificate for package signing*, the same
`New-SelfSignedCertificate` line), that the Store re-signs MSIX packages and needs no certificate of a public CA (D11;
*App package requirements for MSIX app*, *Code signing for Microsoft Store submissions*), that the *Packages* page takes
a plain `.msix` (D7; it recommends `.msixupload`), the version rule above (Q10) and the `Identity` name rule of D3 (3 to
50 letters, digits, periods and dashes, not a device name). Still **[verify]**: everything about Partner Center, the
Store's update behaviour and the policies (sections 5, 6, 9) – among them what a 0.x upload reports besides its version,
and whether a deleted draft keeps a version (D30) –, D1's "EXE or MSI app" type, the Store on Windows Server (D4), the
network capabilities of a full-trust process (D5), what an `.msixupload` holds (D7), D14–D17 (M3's probe and the pilot),
and the block-map size of updates (Q11). *MV read all of them on Microsoft's pages: what they settled stands as an
inline note where the statement is, and what no page answers is listed in section 12 with what settles it.*

**MV – Review against Microsoft's pages (S; between M2 and M3).** Apply the read-only check of every [verify] item
against learn.microsoft.com (2026-12-08; 91 items) to this note – each correction where its statement stands or with a
reason why not, the open items kept as [verify] with what settles them, the other findings weighed – and build what
a correction implies, test-first: the full rule of the `Identity` name (D3), the 400 % pictures (D6) and the
certification kit's size limit for them, and D30's validation candidate. The owner decisions the findings raise become
Q17–Q20; section 9 is rewritten for an owner who starts today. Review nits of M2 are fixed with it.

*As built (MV):* the record of the review – the 39 corrections and where each went, the open items, the other
findings – is section 12's *Review against Microsoft's pages*. In the code:
- `check_msix.py identity` and `Get-MsixIdentity` (through the new `Get-IdentityNameProblem`) refuse every form of an
  `Identity` name the Windows 8 schema page forbids (D3): a name that begins with a device name and a period or with
  `xn--`, ends with a period or contains `.xn--`, in any case of the letters;
- `ASSETS` lists `Square44x44Logo.scale-400.png` (176 px) and `Square150x150Logo.scale-400.png` (600 px, the icon at
  400), rendered by `build-msix-assets.sh` – which wrote the 52 earlier pictures to the same bytes –, so `ASSETS` has
  54 pictures, 53 of them in the package (`resources.pri` 53 candidates; the listing's 300 × 300 tile is uploaded in
  Partner Center and not packed); `check_msix.py assets` refuses a picture of the package of 204,800 bytes or more (the
  kit's *App resources* test; the listing's art is not packed and is not held to it);
- `build-msix.ps1 -ValidationCandidate <n>` builds D30's candidate through `Resolve-PackageBuild` of the module – the
  version 1.0.(65536 − n) for n of 1 to 10, the Store identity required, the name
  `AdMng-<version>-validation-win-x64.msix` –, and `check_msix.py version` refuses a `VersionPrefix` among those ten, as
  `Resolve-PackageBuild` refuses them as `-Version`; the self-test reads the module's line, so the two lists cannot
  drift;
- M2's review nits: `check_msix.py template` refuses an alias of another namespace beside the one
  `desktop:ExecutionAlias` (a `uap5:ExecutionAlias Alias="Sternik.exe"` in the same `uap3:AppExecutionAlias` had
  passed, D5) and anything in the alias's extension beside the one `uap3:AppExecutionAlias`; a self-test case holds
  the refusal of an unknown element of `Package` other than `Extensions` (deleting that branch had still passed
  382 of 382); a missing space after a comma is restored; `Invoke-Tool` takes `-ToolEncoding` (named
  `-OutputEncoding` until review round 1), and the three `makepri` calls read its output as UTF-16
  (`[Text.Encoding]::Unicode`) – the CI log of run 48029096677 showed `makepri`'s lines with a NUL after every
  character.

Tests (test-first): `check_msix.py --self-test` 427 cases (382 before). Against a copy of the check with the new
tests and the implementation of `ff1615dc` (only the new constants added) and `ff1615dc`'s module, 22 of 419 failed:
the nine new forbidden names, the two 400 % pictures (listed, and their sizes – four cases), the 204,800-byte limit, the
template case that now counts the third medium tile, the three alias cases (the `uap5` alias beside `AdMng.exe` had
passed; an alias `AdMng.exe` of another namespace and a second `uap3:AppExecutionAlias` were refused already, under
another message), the three candidate versions as `VersionPrefix` and the pin of the module's list. A copy with the
branch for unknown `Package` elements deleted fails the new `PhoneIdentity` case (426 of 427), and one with the old
alias check fails the three alias cases. `AdMng.Packaging.Tests.ps1` 98 cases (59 before): against `ff1615dc`'s module
with stubs for the two new functions (the old name rule with one message, the old version handling of `build-msix.ps1`)
and an `-OutputEncoding` that is taken but not used, 27 of 98 failed – the identity-name cases (the old rule refused
none of the nine new forms and gave one reason for the rest), the two new refusals of `Get-MsixIdentity`, every case
of the validation candidate and the UTF-16 case; the case that shows the NULs of the default decoding passes before
and after, as it documents what `-OutputEncoding` is for.

*Measured (MV):* CI run 48049944910 on `852afd65` is green in every job. On the Windows runner the module's tests pass
98 of 98 – the UTF-16 case shows a NUL after every character with the default decoding and the whole Polish line with
`-OutputEncoding` –, and `makepri`'s three calls now print plain text (*Writing PRI config file …*, *Index Pass
Completed.*, *Successfully Completed*) where run 48029096677 had printed every character followed by a NUL;
`resources.pri` has 53 candidates; the package is 76.5 MiB (the 31 program files 192.3 MiB, 53 pictures; `makeappx`
8.6 s, `signtool` 2.0 s); install 3.8 s, the smoke runs 51 s through `ActivateApplication` and 49 s through the alias,
uninstall 1.5 s, nothing of the package left; the certification kit PASS in 50 s, its *App resources* and *Branding*
tests passing with the two 400 % pictures, *Blocked executables* FAIL as before (informational, D1). The job `msix`
took 3.7 minutes.

*Review round 1 (MV):* the verification of MV found the note contradicting itself on Microsoft product names (D25
named the screenshots, D27 only logos, and the captions of 5.1 and 5.2 kept "Group Policy" and "Certificate
Services"), the package's picture count (54 is `ASSETS`, 53 are packed) and the advance approval of restricted
capabilities (only through a Microsoft account team, which no page offers to an Individual account), with nits; section
12 records each finding and where it went. In the code: `Invoke-Tool`'s `-OutputEncoding` is now `-ToolEncoding` –
the old name hid PowerShell's preference variable `$OutputEncoding` inside the function –, and a module case reads the
syntax tree of `build-msix.ps1` and requires `-ToolEncoding` on every `Invoke-Tool` call of `$makepri` (deleting it
from all three calls had still passed 98 of 98 module cases and 427 of 427 self-test cases). Tests:
`AdMng.Packaging.Tests.ps1` 99 cases (98 before); the renamed case and the new one failed first against the module
and script of `4b3dbf70` (97 of 99), and a copy with the switch removed from one call fails the new case alone (98 of
99, "line 101").

*Measured (review round 1 of MV):* CI run 48066188628 on `ed69b4b0` is green in every job. On the Windows runner the
module's tests pass 99 of 99 (the new case finds the three `makepri` calls with `-ToolEncoding`), `makepri`'s three
calls print plain text as in run 48049944910, `resources.pri` has 53 candidates, and the package is 76.5 MiB with 53
pictures (`makeappx` 9.7 s, `signtool` 2.5 s); install 3.8 s, the smoke runs 57 s through `ActivateApplication` and
55 s through the alias, uninstall 1.6 s, nothing of the package left; the certification kit PASS in 57 s (*Blocked
executables* FAIL as before, informational). The job `msix` took 4.2 minutes.

*Review round 2 (MV):* the second verification found Q21's recommendation resting on a false reading – it kept the
Microsoft names in the pictures' UI and would have answered a reviewer with the compatibility exception, which covers
only the description's text –, and nits: the checklist (the personal Microsoft account, the time of the ID check, the
reserved name as the manifest's display name, PowerShell 7 for step 5, Q22 and the privacy URL in step 6), the full
text of policy 10.14 in Q6, the visibility page quoted in Q18, the account team as the note's reading, D30's wording,
the package's own description, and section 13's missing pages; and the owner's *Check availability* reported "Sternik
AD" unavailable as a Store name, so Q1 is open again. Section 12 records each finding and where it went. In the code:
`build-msix.ps1` and `test-msix-install.ps1` begin with `#Requires -Version 7.2` – `Invoke-Tool` uses
`ProcessStartInfo.ArgumentList`, which the .NET Framework of Windows PowerShell 5.1 lacks, so step 5 run there failed at
the first `makepri` call –, and a module case reads both scripts' syntax trees and requires PowerShell 7.2 or later.
Tests: `AdMng.Packaging.Tests.ps1` 101 cases (99 before); the two new cases failed first ("no #Requires", 99 of 101).

*Measured (review round 2 of MV):* CI run 48088555063 on `9675b129` is green in every job. On the Windows runner the
module's tests pass 101 of 101 in PowerShell 7 – the job's `pwsh` takes both scripts with their `#Requires -Version
7.2` –, `makepri`'s three calls print plain text, `resources.pri` has 53 candidates, and the package is 76.5 MiB with 53
pictures (`makeappx` 8.5 s, `signtool` 2.2 s); install 3.3 s, the smoke runs 50 s through `ActivateApplication` and
49 s through the alias, uninstall 1.6 s, nothing of the package left; the certification kit PASS in 49 s (*Blocked
executables* FAIL as before, informational). The job `msix` took 3.7 minutes.

*Review round 3 (MV):* the third verification found that round 2's `#Requires -Version 7.2`, on the line directly above
the `<# … #>` block, had hidden both scripts' comment-based help – PowerShell's help parser took the two as one comment,
and `Get-Help` showed only the syntax: no synopsis, no description and no example, although section 9 step 5 sends the
owner to the example of `build-msix.ps1` –, and that section 9 step 2 had quoted Microsoft's reservation page in part
and concluded from the unavailable name that the Store name was open, without ruling out the owner's own failed attempt
of the same day. Section 12 records each finding and where it went. In the code: one blank line after `#Requires
-Version 7.2` in both scripts (`Get-Help` shows the synopsis again, with two and one examples, and `RequiredPSVersion`
stays 7.2), and a module case requires each script's syntax tree to give help with a synopsis and an example
(`Parser::ParseFile(…).GetHelpContent()`). Tests: `AdMng.Packaging.Tests.ps1` 103 cases (101 before); the two new cases
failed first against the scripts of `4c95b32d` (101 of 103, "GetHelpContent() is null").

*Measured (review round 3 of MV):* CI run 48108438068 on `2b42fe16` is green in every job – its first attempt's
integration job hit its 40-minute bound because the Samba lab's setup took 34 minutes (the Ubuntu mirror sent the
package lists at 77.9 kB/s, and the package installation then ran 30 minutes), and the re-run of that job passed with a
39-second lab setup. On the Windows runner the module's tests pass 103 of 103 in PowerShell 7 (both scripts give their
help to the syntax tree, and `#Requires -Version 7.2` still holds), `makepri`'s three calls print plain text,
`resources.pri` has 53 candidates, and the package is 76.5 MiB with 53 pictures (`makeappx` 7.1 s, `signtool` 2.6 s);
install 3.2 s, the smoke runs 46 s through `ActivateApplication` and 44 s through the alias, uninstall 1.5 s, nothing of
the package left; the certification kit PASS in 41 s (*Blocked executables* FAIL as before, informational). The job
`msix` took 3.4 minutes.

**M3 – Packaged mode in the app, the probe and the facts F1/F2 (L).** `AppDistribution` (App) + `IAppDistribution`
(Presentation) + DI registration (singleton; `HostTests` list); the About helper (D12) and the problem report field;
strings `Ui.EditionArchive`, `Ui.EditionPackaged`, `ProblemReport.Distribution…` in `Strings.resx` and
`Strings.pl.resx`; `SmokeTest.Packaged.cs` (P1–P6, P8) with `--smoke-appdata`, `--smoke-child`; the install test's
seeding, outside checks and matrix table (D8, D14); D28 (the PowerShell window starts in Documents). Then, from the
results: Q8 answered by the owner, the chosen settings behaviour built and asserted by the install test (O1: nothing to
build; O2: the package folder and the one-time copy in `AppPaths`/`AppHost`, M; O3: nothing to build). *MV:* P3 lists
the whole `Packages\<family>` tree before and after the uninstall (no page names where redirected writes land); P6's
child also reports its own package family name and whether it sees a file of the parent's private view (D16); P8 reads
the working directory Start gives, which Microsoft does not document (D28). Tests: Presentation tests of the About
helper and the problem report field with a fake `IAppDistribution`, `HostTests` (registration), engine test of the
initial location, `StartupOptionsTests`, the CI packaged run. Docs: this note's *as built* with the P3/P4/P8 facts and
the matrix; `CLAUDE.md` rule 1 clause for the Store edition (from the outcome); `docs/en/PILOT.md` + `docs/PILOTAZ.md` a
new subsection *Microsoft Store edition* (the next free number – 3.9 today; the card lookup adds rows A18–A21 to 3.1,
not a subsection): install from the Store or a test-signed package; the three local tools with both account kinds;
Outlook send with inline images and attachments, Click-to-Run Office; *Update templates* with the Windows MSI; WebView2
preview; pasting from Word/Outlook; settings with and without the zip edition used before, and after uninstall – the
expectations from F1; the guide pair of the PowerShell window (D28); `NEXT.md` lines (section 8).

*As built (M3):* the program knows its edition, the PowerShell window starts in Documents, and every push whose
Windows job uploads the program measures F1 and F2 in the install test. In the program: `Services/AppDistribution.cs`
(application-wide singleton; the `HostTests` list) reads the package identity once – `GetCurrentPackageFamilyName` and
`GetCurrentPackageFullName` of kernel32 through `PackageIdentity`, which also has `GetCurrentPackagePath` – and the
origin through `GetStagedPackageOrigin`; `IAppDistribution` with `AppPackageOrigin` is in `PlatformServices.cs`; the About
text is `AboutText.Build` (Presentation), which puts *Edition: zip archive* / *Edition: Microsoft Store (MSIX)* under the
version (`Ui.EditionArchive`, `Ui.EditionPackaged`; `Ui.AboutText` takes the line as `{2}`), and the problem report's
environment section names the edition with the family name and the origin (`ProblemReport.DistributionArchive`,
`DistributionPackaged`, `DistributionUnknown`, through an optional `IAppDistribution` of `ProblemReportServices`); D28 is
`PowerShellSessionOptions.InitialLocation`, set on every runspace after `Open` and filled by the App's
`PowerShellSessionFactory` with Documents; the probes are `SmokeTest.Packaged.cs` (P1, P2, P5, P6, P8),
`SmokeTest.AppData.cs` (the seed, P3 a–g, P4) and `SmokeChild.cs` (P6's child), driven by `--smoke-appdata seed|probe
<folder>` and `--smoke-child <file>`. In the install test (`test-msix-install.ps1`, D8 steps 4 and 6): the unpackaged
`AdMng.exe` seeds `%APPDATA%\AdMng-smoke-<id>`, the `ActivateApplication` run probes it, and the module's
`Get-AppDataOutcome` looks for every file from outside – the real path, a copy under `%LOCALAPPDATA%\Packages\<family>`
whose path ends as the file's does from its first `AdMng-smoke-…` part, both or neither –, prints one table with Q8's
rule (`Get-AppDataVerdict`), saves it as `msix-appdata.txt` in the artifact, lists the package's data folder before and
after the packaged run and what the probes left outside the package after the uninstall, and deletes it. The matrix is
informational (Q8 is not decided); the probes that the program relies on fail the run: the identity (P1), the program
folder (P2), DPAPI and the seed's journal key (P5), the child's exit code (P6), the PowerShell window in Documents (P8).
Where the note was silent or out of date:
- **D12's origin is built**, since it cost one call: `GetStagedPackageOrigin` is imported from `kernelbase.dll`, where its
  page names it (the runner resolved it: *DeveloperSigned*); a Windows without the export gives *Unknown*.
  `DllImport` as every native call of the App – `LibraryImport` would need `AllowUnsafeBlocks` for no gain.
- **Polish "Edycja"** for the edition (*Edycja: archiwum zip*), not "Wydanie", which the release notes use for a release.
- **The About text keeps the rename's transition line** ("Formerly AD Manager."); V1 removes it.
- **D28 does not touch the process's current directory**: the engine's location is its own (an engine test reads
  `Environment.CurrentDirectory` before and after); a folder that cannot be entered (a Documents folder on a share that is
  gone) leaves the runspace where it was, and a folder name with brackets is set literally.
- **The seed renders no window** (`--smoke-test --smoke-appdata seed` writes, prints and ends in about 6 s); P3, P4 and P6
  run only with `--smoke-appdata probe`, P1, P2, P5 and P8 in every packaged run (the alias run too).
- **P2's write test is informational**: no code writes into the program's folder (D13); the probe says whether a new file
  can be made there.
- **P6's child** finds the parent's files by convention, not by a second argument: the parent writes a file of the child
  file's name into `%LOCALAPPDATA%` and `%APPDATA%` (other bytes in each).
- **(g) writes into `LocalState` by its real path**, the folder of O2, and P4 also into a new folder in `%TEMP%`, as
  Outlook's images (`AdMng-Outlook-…`) and the template extractor (`admng-admx-…`) get one.
- **The first matching of private copies was wrong**: CI run 48135339715 took a file of the same name and bytes in the
  fresh folder's private copy (the same image, the empty lock file, the same settings) for a copy of d, g and a's lock file
  and printed "O2"; a copy now counts only when its path ends as the file's does from its first `AdMng-smoke-…` part,
  (g)'s folder has a name of its own (`AdMng-smoke-local-<id>`) and P6's two parent files hold other bytes. The next run
  (48141573388) stopped at a file named `AdMng-smoke-…` itself, whose one-part tail PowerShell had unrolled into a
  string under strict mode (fixed in `ab12bfb0`, and a failure of the table no longer skips the run through the alias).

*Measured (M3):* CI runs 48135339715 (on `45023939`) and 48141573388 (on `3fdd1c0b`, its re-run) on Windows Server 2025
Datacenter 10.0.26100.33828, with the CI test identity. The seed (unpackaged, about 6 s) wrote five files into
`%APPDATA%\AdMng-smoke-<id>`; the packaged run through `ActivateApplication` passed with every probe; where each file of the
probes is, seen from outside the package (the probe's own final path agrees in every row):

| Operation | File | Where it is |
|---|---|---|
| a – read the seed | `settings.json`, `correspondence\journal.key`, `journal.lock`, `journal.txt`, `message-images\<sha>.png` | each read with the seed's bytes |
| b – the journal: prune (temporary file + move) and append | `correspondence\journal.txt` | **real** – the seeded file holds the probe's bytes; the key was only read |
| c – the settings: temporary file + move over the seeded file | `settings.json` | **real** |
| d – a new image in the seeded `message-images` | `message-images\<sha>.png` | **real** |
| e – a new folder with a file in the seeded folder | `AdMng-smoke-new\new.txt` | **real** |
| f – the same set in a folder that did not exist | `AdMng-smoke-fresh-<id>\…` (6 files) | **private**: `Packages\<family>\LocalCache\Roaming\AdMng-smoke-fresh-<id>\…`; nothing at the real path |
| g – settings in the package's `LocalState` by its real path | `LocalState\AdMng-smoke-local-<id>\settings.json` | **real** (a plain write) |
| P4 – a file in `%TEMP%` and one in a new folder there | `AdMng-smoke-visible-<id>.txt`, `AdMng-smoke-visible-<id>\file.txt` | **real** – `%TEMP%` is not redirected |
| P6 – a new file directly in `%LOCALAPPDATA%` and in `%APPDATA%` | `AdMng-smoke-child-<id>.txt` | **private**: `LocalCache\Local\…` and `LocalCache\Roaming\…` |

So **F1 is outcome O1** (D14): consistent – a folder that exists in the real `%APPDATA%` is written in place, with every
kind of write the program makes, and a folder or file that does not exist there yet is the package's own, under
`LocalCache`. **F2: `%TEMP%` is not redirected**, so M4 is not built. The other probes: P1 – the family name
`AdMng.CiTest_k1agkkzm36n6t`, origin *DeveloperSigned*; P2 – the program runs from `C:\Program Files\WindowsApps\AdMng.CiTest_0.17.0.0_x64__k1agkkzm36n6t`,
and a new file there is refused (`UnauthorizedAccessException`, although the runner's account is an elevated
administrator); P5 – the DPAPI round trip works, and the journal key the unpackaged seed protected opens in the package
(no reset; the old entry pruned, one kept); P6 – the child ended with 7, reported the package's family name and saw both
of the parent's private files, and the parent read the child's file in `%TEMP%`; P8 – the current directory is the
caller's in both runs (`D:\a\AD_MNG\AD_MNG` through `ActivateApplication`, the install test's folder through the alias),
and the PowerShell window starts in `C:\Users\runneradmin\Documents`. The package's data folder held only
`Settings\roaming.lock` and `Settings\settings.dat` after the install, and after the packaged runs also the `LocalCache`
files above, `LocalState\…` and the private registry hive `SystemAppData\Helium\User.dat` (with `UserClasses.dat` and
their logs); the uninstall removed it at once. After the uninstall the seeded folder stayed with its seven files (the
seed's five, the probe's image and `new.txt`), and so did the temp file, the temp folder and the child's file; the fresh
folder, gone with the package's data, was never in the real `%APPDATA%`. The job `msix` took 4.1 minutes in run
48135339715 (the install test 175 s: the seed 6 s, install 3.7–4.6 s, the smoke runs 53 and 49 s, uninstall 1.7 s, the kit
53 s).

*Q8 for the owner:* the outcome is O1, so the choice is O1 as Windows does it or O2's folder; the facts and the
recommendation – **O2's design**, because with O1 a computer that never ran the zip edition keeps the settings in a
private copy that the program's *Open folder* and the journal's folder point past and that FSLogix deletes at every
sign-out – are in Q8's row of section 10. O2 is built only after the owner's answer (a unit of its own); with O1 kept,
nothing more is built and the guides describe both cases.

Tests (test-first): `AboutTextTests` (3) and five cases of `ProblemReportTests` with `FakeAppDistribution` (they did not
compile before the types; the Presentation tests pass 4,842 of 4,842); `InitialLocationTests` (5, the engine on Linux and Windows; the
location and a relative `Export-AdmList` path, the new runspace after the trusted mode, no location, a folder that is gone –
the first two failed first, the other three hold the old behaviour – and the process's directory untouched); UI tests
(Windows): `HostTests` (the registration, the unpackaged test process, the instance in a connection's problem report, the
`SharedApp` list), the PowerShell window in Documents, `StartupOptionsTests` (the two options, their refusals, the probe
paths and the derived names) and `PackagedProbeTests` (the seed, the probe without a package – every write real –, the
child and its refusal of another name) – none compiled before the code; `AdMng.Packaging.Tests.ps1` 124 cases (103
before): the 20 of the matrix functions failed first ("not recognized"), the case of copies in another probe folder failed
first (120 of 123: d "both", e "private" and the table), and the case of a file named `AdMng-smoke-…` itself failed first
with the runner's error.

*Review (M3R, 2026-12-08):* the parts of M3 that 1.0.0 ships – what every zip user runs – were reviewed against D12, D15,
D28 and `CLAUDE.md`, and three were wrong:
- **The edition came from the identity alone** – a zip `AdMng.exe` that a program of another MSIX package started would
  have been named *Microsoft Store (MSIX)* in the About box. Now the program's folder decides (D12's M3R bullet), and the
  problem report names an inherited identity (`ProblemReport.DistributionArchiveInherited`, en + pl).
- **`AppDistribution` caught only `Win32Exception`**: any other exception of a P/Invoke (a missing export, a length Windows
  never gives) would have stopped the main window, which takes the edition in its constructor. Every exception now gives
  the zip edition; without package identity the edition costs one call instead of two.
- **`NEXT.md`'s edition line** said the About box tells the zip archive from "a package from the Microsoft Store", and its
  PowerShell line linked to the guide's chapter 5, whose last sentence advised "the Microsoft Store edition": both told a
  1.0.0 user of an edition that does not exist (and `ROADMAP.md` names none). The line now says *Edition: zip archive*
  plainly and explains the report's inherited identity; the guide's sentence waits for the Store release (D15), and pilot
  scenario MS9 keeps the advice itself instead of pointing to the guide.

What holds: `IAppDistribution` is an application-wide singleton (`HostTests`, the `SharedApp` list) shown only by the
About box and the problem report, whose line carries no directory value; the strings are in both languages. D28's
`InitialLocation` takes Documents with `DoNotVerify`, so a Documents folder redirected to a share is not touched when the
path is read; the engine sets it literally (brackets); a folder that is gone, a drive or provider that does not exist, a
file or a path with a NUL character fail with `SessionStateException` types that `SetInitialLocation` catches (measured on
the Linux engine; the runspace then keeps the process's current directory, as the guide says); the runspace opens on a
pool thread, so a slow share delays only the PowerShell window; OneDrive's known-folder move gives a plain local path.
`--smoke-appdata` acts only with `--smoke-test`, and `--smoke-child` writes only a file named `AdMng-smoke-…` (a family
name and whether two files exist – no directory value) and ends before any host is built; a normal start never reads
either. Tests (test-first): `AppDistributionTests` (15 cases on Windows: no identity – one call –, the package's folder in
three spellings, an inherited identity from three folders, a subfolder of the package, five kinds of error at each of the
four calls, this unpackaged test process, `CheckEdition`), which did not compile before `IPackageIdentityReader`;
`ProblemReportTests` – the inherited identity in English and Polish and in `Collect`, which did not compile before
`ProblemReportDistribution` took it (CS1729) –; `AboutTextTests` (an inherited identity is the zip edition; it held from
the start); `HostTests` (the property of the registered instance).

*2026-12-08, evening:* the owner decided to release 1.0.0 first, without the Store package. The review of M3's
Store-only parts – the install test, the AppData matrix and the wording of F1 and F2 – and Q8 come with the Store units
after the release (M5, M6 and the owner's identity); until then the CI job `msix` keeps building and install-testing the
package with the CI test identity on every push, and it stays a release gate.

**M4 – Shared temp root (S–M; only if P4 shows `%TEMP%` redirected).** `ISharedTempRoot` (or a static on `AppDistribution`),
used by `OutlookTempFiles` and `WindowsPolicyPackageExtractor`; probe P4b. Tests: `AdMng.Outlook.Tests` already construct
`OutlookTempFiles` with a root – add one for the packaged root's stale clean-up; App test of the root selection with a fake
identity; the CI packaged run (P4b visible from outside). Docs: `docs/en/CORRESPONDENCE.md` + `docs/KORESPONDENCJA.md` (where
the temp files of the Store edition lie), `docs/en/POWERSHELL.md` + `docs/POWERSHELL.md` chapter 5 sentence (D15), `CLAUDE.md`
rule 1's Outlook sentence (*"temp files – in the Store edition in the package's TempState folder"*), `NEXT.md` line. If P4 shows
`%TEMP%` visible, M4 is closed with one *as built* sentence and only the PowerShell guide sentence is written.

*As built (M3): M4 is not needed* – P4 sees a file in `%TEMP%` and one in a new folder there from outside the package
(F2, D15); the PowerShell guide pair's chapter 5 sentence (export to Documents or a share, not into `AppData`) was written
in M3 and taken out again in M3R: it comes with the release that carries the package (D15).

**M5 – Release integration (M).** `release.yml`: the `plan` output and the `msix` job, the `release` job's `needs`, condition
and download (D9, D10); the zip step uses the shared selection function; `notes.py downloads()` row and checksum sentence with
`identity.json` read from the release commit (section 6); `releasing.md` (*What the workflow does*, *Afterwards* – seven files
when the Store identity is set –, new section *Microsoft Store* with the per-release steps of section 9); README pair *How a
release is made* (one clause: *"and the package for the Microsoft Store"*). Tests: `notes.py` cases for the row's condition
(suffix, null identity, set identity, a marker whose commit has another identity than the working tree); the release path is
checked by `release.sh <version> --dry-run` output and by the first real release (the CI job runs the same scripts on every
push). Docs: as listed, `NEXT.md` line. *MV:* if the owner takes Q17's recommendation, M5 also declares
`uap17:UpdateWhileInUse` `defer` in the template (with `uap17` among the ignorable namespaces), lets `check_msix.py
template` take that one element in `Properties`, and the CI install test shows that makeappx and Windows take it
**[verify on the runner]**.

*Owner decision 2026-12-08 (evening):* 1.0.0 ships without the Store package, so M5 is built after the release of 1.0.0,
for the release that carries the first package – the first Store submission, whose version is 1.0.1 or higher (1.0.0 has
no Store package and never gets one; section 9 steps 4, 5 and 7). D30's validation candidate 1.0.65535 stays valid: no
release takes 1.0.65526–1.0.65535 (`check_msix.py version`), and the candidate is never submitted. Until M5 is built,
`release.yml` attaches no `.msix` and `identity.json` stays `null` (D10): the release of 1.0.0 has the six files of
`releasing.md` (*Afterwards*) and the screenshots every major release X.0.0 carries (`AdMng-1.0.0-<picture>.png`). The
CI job `msix` keeps building and install-testing the package with the CI test identity on every push, a release gate of
1.0.0 like every other job.

**M6 – Store texts and the privacy policy (M, documents only).** `docs/PRYWATNOSC.md` + `docs/en/PRIVACY.md` (D24) with
`check_docs.py` `DOC_NAMES` and the `CLAUDE.md` name list; one link from the README pair's *Privacy policy* (the section itself
unchanged); `packaging/msix/listing/en-us.md` and `pl-pl.md` (5.1, 5.2, the justification and the certification notes).
Tests: `check_docs` (pair, links). Needs the rename's names (D25, D29) and F1's outcome (where the Store edition keeps its
files). *MV:* the privacy policy also says what 10.5.1 lists (the users' controls and how they access their
information) and has the sentence for 10.5.3 (D24); the listings open with the dependency of 10.2.4, carry no address
in the description, the trademark sentence in *Copyright and trademark info*, the keywords of Q20 and the category of
Q19, and the PREVIEW paragraph as 1.0.0 states it (5.1). *Review round 1 of MV:* the trademark rule of D25 and D27
holds for everything but the description's text – no Microsoft product name or logo in the screenshots' captions or
the product features (the drafts of 5.1 and 5.2 follow Q21's recommendation), and M6 checks the seven pictures for a
Microsoft logo; the sentence for 10.5.3 answers its access clause (D24), and the certification notes carry it.

**M7 – Go live (S; after the owner's first approved submission).** README pair *Download and run*: a *Microsoft Store*
paragraph with Microsoft's official badge (the image generated by Microsoft's badge tool and hot-linked, per Microsoft's badge
guidelines **[verify]**; English badge in `README.md`, Polish in `README.pl.md`) placed **after** the zip paragraph (D20), the
Store edition's differences (no Windows Server; where its settings are, from F1/Q8; updates from the Store); *MV: no
badge guidelines page was found on Learn, and Microsoft's FAQ describes the badge as "a web component"
(`ms-store-badge`) built from the Store ID, which a GitHub README cannot run – so M7 uses a picture the badge tool
offers if it offers one, else a plain link to the listing; the hosts of the badge tool were out of the session's reach.
The differences also name Windows Server 2019, where the package does not install at all (D4), and the alias that
users can turn off (D5)*;
`docs/en/GOALS.md` + `docs/CELE.md` (criterion 3 "an installer next to the zip": the Store edition counts for Windows 10/11
desktops, the signed MSI/MSIX for enterprises stays phase 7), README pair Phase 7 line, `NEXT.template.md` *Aktualizacja z*
line, the "no automatic updates" sentences of both READMEs (D18), `NEXT.md` "Nowe" section.

**M8 – Demo connection (L; only if certification fails for lack of a test environment, Q9).** Its own design note first
(D31), timeboxed by the owner. Not started before a rejection says it is needed.

Order: M1 → M2 → *owner: steps 2–5 of section 9* → M3 → (M4) → M5 → M6 → owner's first submission → M7; M8 only on a
rejection. M1–M3 do not need the owner's Partner Center values; M5's release attaches the Store package only once
`identity.json` is set (D10), so it can merge before. The first submission also waits for D29 (the window title) and for the
rename's listing names. *Since the owner's decision of 2026-12-08:* M1 → M2 → MV → M3 → (M4) → M5 → M6 → V1 (the
rename note's last unit) → **release 1.0.0** with the Store package → the owner's first submission (section 9 step 7) →
M7. The owner's steps 1–6 run beside the units from now on; 1.0.0 cannot attach the Store package before step 3 has put
the identity into `identity.json`. *Since the owner's decision of 2026-12-08 in the evening:* M1 → M2 → MV → M3 (with
its review M3R) → V1 → **release 1.0.0 without the Store package** → the review of M3's Store-only parts and Q8 → M5 →
M6 → the identity in `identity.json` → a later release with the Store package → the owner's first submission → M7.

## 8. Release-note lines (NEXT.md)

- M3 (*Inne zmiany*): *„**Wersja programu w oknie O programie.** Okno *O programie* i raport problemu podają, czy program
  działa z archiwum zip, czy z pakietu MSIX (wersja ze sklepu Microsoft Store w przygotowaniu).”*
- M3 (*Inne zmiany*, D28): *„**Okno PowerShell zaczyna w folderze Dokumenty.** Ścieżka względna, np.
  `Export-AdmList lista.csv`, oznacza teraz plik w Dokumentach, a nie w folderze, z którego uruchomiono program.”*
- M5 (*Inne zmiany*, only in a release that attaches the package): *„**Pakiet dla Microsoft Store.** Wydanie zawiera
  `AdMng-{{VERSION}}-win-x64.msix` – ten sam `AdMng.exe` co w archiwum zip, spakowany jako MSIX i sprawdzony w CI instalacją na
  Windows. Pakiet jest przesyłany do sklepu w Partner Center i nie instaluje się sam (nie jest podpisany); do instalacji ręcznej
  zostaje archiwum zip.”* English summary: *"The release adds the Microsoft Store package (MSIX) of the same AdMng.exe."*
- M4, if built (*Inne zmiany*): *„W wersji ze sklepu obrazy wiadomości dla Outlooka trafiają do prywatnego folderu tymczasowego
  pakietu, który Outlook widzi.”*
- M3 after Q8, if O2's design is built: one line saying where the Store edition keeps its settings and that it takes over the
  zip edition's settings once – worded from the measured behaviour.
- *As built (M3):* the first two lines are in `NEXT.md`, the first worded for 1.0.0, which carries the package (*"Edycja w
  oknie O programie"* – the About box names the edition, the problem report also the family name and the origin – without
  "w przygotowaniu"), the second with a link to the guide's chapter 5; the line after Q8 waits for the owner's answer.
  *M3R (2026-12-08, evening):* 1.0.0 carries no package, so the first line names the zip edition only (*Edycja: archiwum
  zip*) and the report's inherited identity, with no word of a Store edition; the M3 line above, with "w przygotowaniu"
  dropped, and the M5 line belong to the release that carries the package.
- M7 (*Nowe: Sternik AD w Microsoft Store*): where to find it, what differs from the zip edition (D14, D20), link to the listing.

## 9. Owner checklist (Partner Center)

*Rewritten by MV (2026-12-08) for an owner who starts today: with the owner's decision of 2026-12-08 (1.0.0 is the
first Store submission) and Microsoft's pages as MV read them. Steps 1–6 can be done now, beside the units; step 7
follows the release of 1.0.0.*

*Owner decision 2026-12-08 (evening):* 1.0.0 ships without the Store package. Steps 1–6 can still be done now; step 7
waits for the first release that carries the package – a later release, 1.0.1 or higher, after M5 and M6 –, and step 5's
validation candidate (1.0.65535) stays the only package uploaded before it.

One-time:

1. **Decide the account type and the publisher name (Q6) – before you register: neither can be changed later.**
   Partner Center fixes the publisher display name, the account type and the country or region at registration. The
   publisher display name is public: the Store shows it on the product's page, and every package carries it in its
   manifest (`PublisherDisplayName`, so `identity.json` too).
   - **Individual** (recommended, Q6): free. You publish under **your own name** – Microsoft's account page: "Choose
     an Individual account if you want to publish apps under your own name, or choose a Company account if you want to
     publish apps under the name of a registered legal business entity" –, so neither "AD_MNG" nor "Sternik AD" can be
     the publisher of an Individual account. Policy 10.14 says "Company accounts must be used for organizations,
     businesses, and any person acting in relation to their trade or profession", and asks for one too "if a
     reasonable consumer would interpret your application or publisher name to be that of a business entity" – the
     application's name counts as well as the publisher's (Q6 weighs both readings for this program). (The sign-up
     fills in what the ID check read – "Review your auto-filled information, and update if required" –; that is not
     what fixes the name.) It is meant for a single developer whose Store distribution is not related to a business,
     trade or profession.
   - **Company**: publishes under the name of a registered legal entity, with a DUNS number or business documents not
     older than 12 months. Under the EU Digital Services Act such an account is a **trader**, and its phone number,
     address and e-mail address appear on the product's page in some regions. There is no separate DSA question – the
     account type is the trader test.

   Then: storedeveloper.microsoft.com → *Get started for free* → *Individual developer* (or company), with a
   **personal** Microsoft account – **never a work or school account**: "Individual developer accounts must use a
   personal Microsoft account"; a Microsoft Entra work account can sign up only for a Company account, and finishing
   that onboarding onboards the whole Entra tenant (*Open a developer account*). Do every later step with the same
   account: on 2026-12-08 an attempt to reserve the name signed in with a work or school account failed because that
   account may not register applications in its organization's Entra directory (*review round 2 of MV*; step 2 first
   rules out that this attempt holds the name, *review round 3*). Identity check with a government photo ID and a
   selfie; no fee for either type. Many verification steps finish in minutes; those sent to manual review typically take
   2–5 business days, and nothing can be submitted before the account is verified – so this step should start now.
2. **Reserve the name – now.** *Apps and games → New product → MSIX or PWA app* → the name → *Check availability* →
   *Reserve product name*. The rename is confirmed (the decision of 2026-12-08), and the first release with the Store
   package (after 1.0.0 – the evening decision) can attach it only after this step and step 3. *Review round 2 of MV:*
   on 2026-12-08 *Check availability* reported **"Sternik AD" unavailable**, with the message (Partner Center in Polish,
   translated) "The name is unavailable. If this name was reserved for another product, update it so that it doesn't use
   this name. Write to reportapp@microsoft.com for help" – it does not say whether another developer holds the name or
   another product of the same account does. Microsoft's page says a name can be unavailable with no app of that name in
   the Store, "usually because another developer has reserved the name for their app but has not submitted it yet", and
   names two cases for contacting Microsoft: "If you are unable to reserve a name for which you hold the trademark or
   other legal right, or if you see another app in the Microsoft Store using that name, contact Microsoft" (*review
   round 3 of MV*: both cases, where round 2 quoted only the first). **First rule out the owner's own attempt** (*review
   round 3 of MV*): the same page offers *Reserve product name* only once *Check availability* has shown a name
   available, so if the failed attempt under the work or school account (step 1) got as far as that button, "Sternik AD"
   was free at that attempt – and the message begins with the case of a product of one's own:
   - **(a)** Sign in to Partner Center with the account of that attempt and look in *Apps and games* for a product that
     holds "Sternik AD", also among a product's names (*Product management → Manage app names*) **[verify: whether a
     reservation that failed at the Entra application registration leaves a product or a name behind]**.
   - **(b)** If there is one, delete the name there – *Delete*, confirmed with *Delete*; the name "will immediately
     become available for someone else to reserve and use", and "your app must have at least one reserved name", so a
     product whose only name it is gets another name first (*Manage app name reservations for MSIX app*) –, then run
     *Check availability* again with the personal account and reserve "Sternik AD".
   - **(c)** If there is none, or that account cannot open Partner Center at all, write to reportapp@microsoft.com, as
     the message says, naming the failed attempt of 2026-12-08 and the account it used.

   Only when this ends with the name held by someone else is the **Store name open (Q1)** – choose another Store name
   only after it: reserve the name the owner chooses there, one that *Check availability* accepts; the program's own
   name stays Sternik AD (its window title, D29). Write the date down: a reserved name that is **not used within three
   months** loses its reservation, and Microsoft does not say whether an uploaded package in a draft (step 5) counts as
   use **[verify: no page defines "used"]** – plan as if only the published first submission (step 7) does. If the
   reservation lapses before step 7, reserve again: a lapsed name is presumably free again, but only a *deleted* name is
   documented as becoming available to others at once – and compare *Product identity* with `identity.json` (step 3)
   again before the release: Microsoft does not say whether *Package/Identity/Name* survives a lapse. For any name
   chosen: no Microsoft product name in it (D25) and no descriptive text (10.1.1) – Q1.
3. **Copy the identity.** *Product management → Product identity*: *Package/Identity/Name*,
   *Package/Identity/Publisher*, *Package/Properties/PublisherDisplayName*, *Package Family Name (PFN)*, *Store ID* →
   into `packaging/msix/identity.json`, with the display name = the name reserved in step 2 (*review round 2 of MV*:
   the upload refuses a manifest whose display name is not a reserved name – *"The name found in the package is not
   one of your reserved app names"* –, and that one value fills both the package's `DisplayName` and the name Start
   shows, `uap:VisualElements/@DisplayName`) – a commit, or send them and it is committed for you. They are public
   values; `release.sh check` verifies them (the name's form, the family name computed from the name and the
   publisher, the Store ID's form).
4. **Wait for the CI run** of that commit: its `msix` job builds and install-tests the package with the Store identity
   (artifact `AdMng-win-x64-msix`). That package carries `VersionPrefix` – 0.17.0.0 until the release of 1.0.0, then the
   released version (1.0.0.0 after 1.0.0) until the next release –, so it proves the identity on Windows, not in
   Partner Center: do not upload it (the Store refuses a 0.x package for its first part 0, and from 1.0.0 on it carries
   a released version, whose Store package, if any, is that release's own); step 5's candidate is the package to
   upload.
5. **Validate a candidate in Partner Center (D30) – optional, recommended.** On a Windows computer with the Windows SDK
   (makeappx and makepri), in PowerShell 7 (`pwsh` – the Windows PowerShell 5.1 that Windows ships refuses the script),
   and a checkout of that commit: download the run's artifact `AdMng-win-x64` (the program) into a folder `publish`
   and run `tools/packaging/build-msix.ps1 -ProgramFolder publish -AddFile LICENSE, NOTICE -ValidationCandidate 1
   -OutputFolder artifacts/msix-validation` (the command of `CLAUDE.md` and of the script's
   example; without the SDK, ask for the candidate to be built in CI – a one-off step of the job `msix`). It writes
   `artifacts/msix-validation/AdMng-1.0.65535-validation-win-x64.msix`, version 1.0.65535.0, which no release ever has.
   In the product: **Start submission** → *Packages* → upload it → read the result. An identity or name error shows here
   (*"The name found in the package is not one of your reserved app names"*, a `Name` or `Publisher` that does not match
   *Product identity*); `runFullTrust` is only detected here – the reviewers decide it in certification (step 7). **Do
   not submit.** Then **Delete submission**: it removes the draft "and all its information", the candidate with it. If
   an error needs a corrected `identity.json`, repeat steps 3–5 with `-ValidationCandidate 2` – the next number, because
   Partner Center may keep the first candidate's full name and refuses it with other content. Never upload a release's
   package before its release, and never a 1.0.0 package: 1.0.0 has none (the evening decision).
6. **Prepare the first submission's draft – after step 5.** **Start submission** again and fill in what does not depend
   on the package; the draft keeps it until step 7 (fill it only after step 5's draft is deleted, or it is lost with
   it): *Pricing and availability* – free, markets: all (the default), *Audience* and *Discoverability* per **Q18**
   (recommended: *Public audience*, *Make this product available but not discoverable in the Store*, *Direct link
   only*) –, *Properties* – the category per **Q19**, the product declarations (D23, **Q22**) and the URLs of D23 (the
   privacy policy's URL resolves only once M6's `docs/en/PRIVACY.md` is on `main`: until then leave that field for
   step 7) –, *Age ratings* – the IARC answers of section 5.
7. **First submission – the first release with the Store package (1.0.1 or higher; the owner's decision of 2026-12-08 in
   the evening).** After that release (M5, M6 and step 3; the window title of D29 and the rename are in it since 1.0.0):
   download `AdMng-<version>-win-x64.msix` from the GitHub release and check its line in `SHA256SUMS.txt`. In the draft
   of step 6: *Packages* – upload it (device family: Desktop only), and no other package may stay on the page (a
   validation candidate would be the highest version and go to every device) –; *Store listings* – English and Polish,
   pasted from `packaging/msix/listing/` (M6), the screenshots of D27 (Q21), the logo from `packaging/msix/listing/`,
   *What's new* empty –; *Submission options* – under *Restricted capabilities* the `runFullTrust` justification of
   section 5, the *Notes for certification* with today's date and the recording's link, and the *Publishing hold
   options* of section 6 –; then **Submit for certification** on the app's overview page. Certification takes up to
   three business days, longer with the first review of `runFullTrust` and with the testability question (Q9); answer
   the reviewers' questions in Partner Center. All this before the reservation's three months run out (step 2). If
   certification fails for lack of a test environment: Q9.

Every release:

8. After the GitHub release: the app's page → *Product release* → **Start update** – the new submission copies the
   previous one –; *Packages*: upload the new `.msix` (the old one stays; removing it is optional – Partner Center flags
   redundant packages and offers to remove them); *Store listings*: *What's new* (5.1/5.2, at most 1,500 characters);
   **Submit for certification**. Users get the update from the Store automatically after certification, usually within
   three business days of the submission.

## 10. Open questions (with recommendations)

The owner accepted every recommendation of Q1–Q16 (2026-12-02). Q8 is decided after M3's measurement; Q16 means: the
build-tools package only as a build tool with a pinned version, fetched by the script and only if the runner lacks a
tool (M2's first run finds out – it did not, M2's As built). *MV (2026-12-08):* Microsoft's pages corrected Q1, Q6, Q7,
Q10 and Q13 – Q6's facts change the publisher name the owner had accepted, so **Q6 is open again** and must be decided
before section 9 step 1 –, and raised **Q17–Q20**, which wait for the owner; MV's review round 1 raised **Q21**
(Microsoft product names in the screenshots and the product features) and **Q22** (the purchases declaration). *Review
round 2 of MV:* Partner Center reported "Sternik AD" unavailable as a Store name (2026-12-08), so **Q1 is open again** –
*review round 3 of MV:* unless the check of section 9 step 2 finds that the owner's own failed attempt of that day holds
the name; Q21 now says that keeping the pictures as they are is a certification risk the compatibility exception does
not cover. *M3:* F1 is measured (outcome O1, D14), so **Q8 waits for the owner**, with the facts and a recommendation.

| # | Question | Recommendation |
|---|---|---|
| Q1 | The Store name – *open again (review round 2 of MV): Partner Center reported "Sternik AD" unavailable; review round 3: first rule out the owner's own failed attempt (section 9 step 2)* | **"Sternik AD"**, the program's new name (D25), was the recommendation; on 2026-12-08 *Check availability* reported it unavailable (section 9 step 2 – the message does not say whether another developer or another product of the same account holds it). **First, before any candidate** (*review round 3 of MV*): the same day an attempt to reserve the name under a work or school account failed at the Entra application registration (section 9 step 1), and Partner Center offers *Reserve product name* only after *Check availability* has shown a name available – so that attempt may hold the name itself. Section 9 step 2 (a)–(c) rules it out: look for a product with the name in that account and delete the name there, or write to reportapp@microsoft.com naming the failed attempt; if that frees the name, **"Sternik AD"** stays the recommendation and the rest of this row is moot. Only if it ends with the name held by someone else is the Store name another name the owner reserves, and the program's own name stays Sternik AD (the rename, the window title of D29). The Store name must pass *Check availability* and follows the rules MV found: never a Microsoft product name in it, not even "… for Active Directory" (Microsoft's trademark guidelines, D25 – the earlier fallback "Sternik AD for Active Directory" is gone), no "marketing or descriptive text" (10.1.1, so not "Sternik – AD console" either), never a name that starts with "Active Directory" and never "AD Manager". Candidates offered to the owner: "SternikAD", "Sternik AD Studio", "Sternik AD Admin". Recommendation, for the owner to decide: **"SternikAD"** if it is free – the program's name in the form the project already uses where a space cannot stand (`SternikAD`, the user agent `SternikAD/1.0`, CLAUDE.md), with no added word, and "AD" no longer a separate word that could read as a company suffix (Q6) –; then "Sternik AD Studio"; "Sternik AD Admin" last ("Admin" describes, which 10.1.1 counts against a name). The name reserved is `identity.json`'s `displayName` and so the name in Start and in the Store (section 9 step 3), beside "Sternik AD" in the window title and the docs: the naming rule of `CLAUDE.md` (ADR-0011) gets a line for it when it is chosen. Microsoft's reservation page points to contacting Microsoft in two cases: a name the owner "hold[s] the trademark or other legal right" to, or "another app in the Microsoft Store using that name" (*review round 3 of MV*). |
| Q2 | Free or paid | **Free.** The zip and the source are free; a price would add tax and DSA trader duties for little gain. |
| Q3 | Markets and visibility | **All markets; "direct link only" until the pilot of GOALS 1.0 is done**, then discoverable. Pilot users get the link. *MV: the options' names and the audience are Q18.* |
| Q4 | Where the privacy policy lives | **A new doc pair `docs/en/PRIVACY.md` / `docs/PRYWATNOSC.md`, linked on `main`** (D24); the README's privacy section stays word for word because of SignPath. |
| Q5 | Keep the zip | **Yes, first and unchanged** (D20): Windows Server, LTSC, blocked Store, no-install use, SignPath. |
| Q6 | Account type, publisher display name, DSA – **open again (MV); decide before section 9 step 1** | **Individual account** (free). *MV – the facts:* the account type, the publisher display name and the country are fixed at registration; an Individual account publishes under the owner's own name as the ID check gives it, so the public `PublisherDisplayName` of every package is that name – the project's name (`Company`, "AD_MNG") as publisher, which the owner had accepted, needs a Company account; a Company account needs a registered business (a DUNS number or business documents) and, as a DSA trader, shows its phone, address and e-mail on the product's page; the account type is the trader test, with no separate question. Policy 10.14 begins "Company accounts must be used for organizations, businesses, and any person acting in relation to their trade or profession" and asks for one too "if a reasonable consumer would interpret your application or publisher name to be that of a business entity" (*review round 2 of MV*). Two readings for the owner to weigh: a tool published as part of one's job may count as acting in relation to a trade or profession – this note reads an open-source program that is neither sold nor offered as a service, published by its author, as what an Individual account is for ("not related to a business, trade or profession", section 9 step 1), but the owner knows whether it is part of their work –; and "AD" is the abbreviation of a joint-stock company in Serbian, Macedonian and Bulgarian (a.d., АД), so the application name "Sternik AD" could read as a company's – a small certification risk for an Individual account, answered by the listing, which says what the program is (no change of the program's name implied; the Store name is Q1). Recommendation: **Individual, accepting the owner's own name as the Store's publisher**; Company only if a registered business exists and its contact details may be public. The CI test identity keeps `Company` of `Directory.Build.props`. |
| Q7 | Category | **Utilities & tools**; *Developer tools* or *Business* if the list in Partner Center fits better. *MV: superseded by Q19 (the category's name is "Utilities + tools", and none of its subcategories fits).* |
| Q8 | Where the Store edition keeps its settings – *measured in M3 (F1): outcome O1; the owner's call* | *Measured (D14, M3's As built):* writes into a folder that exists in the real `%APPDATA%` reach the real files, and a folder that does not exist there yet is created privately in `%LOCALAPPDATA%\Packages\<family>\LocalCache\Roaming` – so the Store edition **shares `%APPDATA%\AdMng` with the zip edition where the zip edition ran first** (the folder stays at uninstall) and **keeps a private copy where it did not** (removed at uninstall); `%TEMP%` is not redirected (F2). **Recommendation: O2's design – the Store edition's own folder, `%LOCALAPPDATA%\Packages\<family>\LocalState` by its real path, filled once from `%APPDATA%\AdMng` at its first start** (a unit of its own after this answer, size M: `AppPaths`/`AppHost` with `IAppDistribution`, the one-time copy of the settings folder with the journal and its key – P5 showed that a key the zip edition protected opens in the package –, the install test asserting the folder and the copy, `CLAUDE.md` rule 1, the guides, `NEXT.md`). Why, from the facts: (1) with O1 a computer that never ran the zip edition keeps the settings in `LocalCache\Roaming\AdMng`, while every path the program shows is `%APPDATA%\AdMng` – *Settings → Saved data → Open folder*, the journal's folder of *Check Outlook* – which File Explorer, outside the package, does not see (a write there lands in the real folder, which does not exist); (2) FSLogix deletes `LocalCache` at every sign-out and keeps `LocalState` (D14), so on an RDS/VDI jump host such a user would lose the settings at each sign-out; (3) one place for every Store user instead of one that depends on the computer's history; `LocalState` by its real path is a plain write (P3 g). Costs: after the copy the two editions diverge (a change in one is not seen in the other); `LocalState` is backed up to OneDrive unless D23's declaration is off (recommended off); neither `LocalState` nor `LocalCache` roams with a roaming profile (only the shared real folder of O1 does). Not taking it (keep O1, nothing to build): the guides describe both cases, *Open folder* and the journal's folder point to a folder File Explorer does not see on computers without the zip edition, and FSLogix hosts lose those settings at sign-out (pilot MS3). Shared settings through `unvirtualizedResources` stay out (D14). |
| Q9 | Reviewers cannot test without a domain (policy 10.3) | **Decide before the first submission.** Recommended: submit with the certification notes and a recording, **accepting that one rejection round may follow**; if it does, build the demo connection (M8, own design note, a time limit you set) and resubmit. Not recommended: building the demo first (a large product change for a risk that may not materialize) or giving reviewers a real domain (unsafe). *Review round 1 of MV:* the first submission has a second risk of this kind – policy 10.5.3 applies its consent requirement to a product that gives a customer access to another person's personal information, which a directory console does; the certification notes and the privacy policy answer it (D21, D24), and a rejection on it is answered the same way, not by a product change. |
| Q10 | When to submit the first time, and 0.x versions | **The first release after M5 with the identity set (e.g. 0.18.0 or later), as a preview with a direct link.** The early validation (section 9 step 5) shows whether `0.x.y.0` is accepted; if not, wait for 1.0.0 rather than invent a mapping that would break later. *Settled in M2: Microsoft's package requirements refuse a first part 0, so the first submission waits for 1.0.0 (M2's As built). The owner's decision of 2026-12-08: the next release is 1.0.0 and it is the first submission; the early validation uses D30's candidate 1.0.65535, never 1.0.0. Owner decision 2026-12-08 (evening): 1.0.0 ships without the Store package; the first Store submission is a later release, whose version is 1.0.1 or higher, and the validation candidate 1.0.65535 stays valid (section 7, M5; section 9 steps 4, 5 and 7).* |
| Q11 | Single file vs folder publish inside the package | **Single file now** (D2). After three Store updates, compare the download sizes Partner Center/Delivery Optimization report; a folder layout needs its own engine review (ADR-0010). |
| Q12 | ARM64 | **x64 only**; Windows 11 on ARM runs it emulated. An arm64 publish + `.msixbundle` later if users ask. |
| Q13 | Automating Store submissions | **Not now** (section 6): an Entra app and a publishing secret for a few minutes saved per release. *MV: and it cannot start before the first publication is live – the Store's action publishes updates of free products only, and needs an Entra tenant associated with the account, the application with the Manager role and four secrets (section 6).* |
| Q14 | Crash data in Partner Center | **Never download crash dumps (CABs) from Partner Center**, and say so in the privacy policy: a dump can hold directory data from memory (rule 1). Ship no symbols (D7). |
| Q15 | The PowerShell window's starting folder | **Documents, in both editions** (D28): a relative export path then lands in Documents; today it lands beside the program or wherever a console started it, and in the Store edition it would fail. |
| Q16 | If the runner lacks the packaging tools: use Microsoft's build-tools package (not open source, not shipped)? | **Yes, as a build tool only** – downloaded by the script with a fixed version and checksum, nothing of it in any file we publish (D1). Only asked if M2's first run finds a tool missing. |
| Q17 | *MV:* Should the package ask Windows to defer an update while the program runs (`uap17:UpdateWhileInUse` = `defer`, D18)? | **Yes, built in M5.** By default the system may close a running Sternik AD to update it, which can cut the operator's work in the middle – a batch of the change pipeline between two objects, a message not yet sent; `defer` moves the update to the program's next start or the next restart on Windows 11 24H2 (build 26100) and later, and required OS updates still close it. Older Windows ignores the element when its namespace is ignorable **[verify: makeappx and Windows on the runner take it; Windows 10 only in the pilot]**. Cost: one element, the `Properties` pin of `check_msix.py`, an install-test run. Not taking it: the guide says that a Store update may close the window. |
| Q18 | *MV:* Which audience does the first submission get – *Public audience* (with *not discoverable*, *Direct link only*) or *Private audience*? | **Public audience, not discoverable, direct link only**, discoverable after the pilot (Q3). This goes against what Microsoft's visibility page says under *not discoverable*: "If your goal is to limit distribution to a small, controlled audience (for example, internal testing or pre-release validation), do not use this option. Instead, use Private audience" (*quoted in review round 2 of MV*). But Private audience reaches only people of a known user group signed in with **personal** Microsoft accounts – the pilot's administrators work on computers with work accounts, which cannot see a private-audience app – and the program is public anyway (the zip and the source). Consequence: a product submitted with Public audience can never go back to Private. Not taking it: Private for the first submission with the owner's personal account as the only tester, Public in a later submission (which may go through certification again). |
| Q19 | *MV:* Category, subcategory and secondary category (replaces Q7) | **Primary "Utilities + tools" without a subcategory, secondary "Developer tools".** "Utilities + tools" is the category the owner accepted (Q7) and describes "apps which assist user in solving problems or completing specific tasks"; its only subcategories, "Backup + manage" and "File managers", do not fit, and a subcategory is optional. "Developer tools", whose subcategories include Servers, Networking and Utilities, is where server and network tools are browsed. Alternatives: primary "Developer tools" with the subcategory "Servers" (more specific, but the category is described as tools for developers), or "Business" (its subcategories are about running a business). Any later submission can change it. |
| Q20 | *MV:* Keywords – keep the names of Microsoft's products (`Active Directory`, `Group Policy`, `AD Recycle Bin`)? | **No – keep them in the description, not in the keywords** (5.1, 5.2: `LDAP`, `domain controller`, `user management`, `domain administration`, `bulk edit`, `account lockout`, `directory console`, and the Polish ones). Policy 10.1.3 says keywords must not use other products' titles unless the publisher publishes them, and Microsoft's keyword guidance says to avoid brand names that are not one's own; the description may say truthfully that the program is for Active Directory. A finding there costs a certification round, which Q9's testability question may already cost. Not taking it: keep the three and accept that certification may ask to remove them. |
| Q21 | *Review round 1 of MV:* Microsoft product names outside the description – in the screenshots' captions, the product features and the UI text the seven pictures show | **Captions and product features without them; the description keeps them; the pictures show the UI as it is – accepting a certification risk.** Microsoft's trademark guidelines want "everything about your app (including developer name, app name, logo, description, screenshots, and other app collateral)" free of Microsoft's brand assets – product names among them –, with one exception: a truthful compatibility statement "within the text description about your app" (D25, D27); the guidelines' approved example lists "Image/screenshots: <No Microsoft Content Featured>". Captions and features lose nothing by other words ("Policies in the domain tree", "Restore deleted objects and whole OU subtrees"); the description, short description included, names Active Directory, Group Policy, the AD Recycle Bin, PowerShell 7, classic Outlook and WebView2 as what the program works with, which is the exception, and so is the package's own description (`uap:VisualElements/@Description`, "Console for on-premises Active Directory", `packaging/msix/AppxManifest.xml:28`): a description of the app that states what it works with, as this note reads the exception. *Review round 2 of MV:* the pictures are not covered by the exception. All seven show the real program, which names the Microsoft features it administers: the tree's *Group Policy Objects* (the domain's container) in all seven, the *Group Policy* button and *Logon Name (pre-Windows 2000)* in 01 and 02, a *Group Policy link changed* event in 10, *Group Policy*, *Model Group Policy…*, *Group Policy Inheritance* and *GPMC* in 23, *Windows Components* and *At least Windows 10* in 29. Keeping them is defended only by 10.1's demand for an accurate representation – the pictures show the program as it is –, not by the exception: a certification risk beside Q9 and Q20. If a reviewer objects, the answer is another round with a Store set of pictures whose visible text names no Microsoft product (D27's Store-specific set, rendered by the screenshot tests with the domain's node collapsed and from views chosen for it, each picture checked), or accepting the round; cropping the seven does not do it – without the tree a 1440 × 900 picture is about 1,180 px wide, under the 1366 × 768 minimum (D27). The *Copyright and trademark info* sentence names Active Directory and Windows to disclaim them, which stays. Cost of the recommendation: nothing for the product now; possibly one certification round, and then the Store set. Not taking it: (a) the Store set before the first submission – no round from the pictures, at the cost of a change of the screenshot tests and pictures that show less of the program (M6); (b) the names in captions and features too – certification may ask to remove them (a round, as with Q20). |
| Q22 | *Review round 1 of MV:* The product declaration *"This product allows users to make purchases, but does not use the Microsoft Store commerce system"* (D23) – tick it or not? | **Leave it off.** The program sells nothing and has no purchases at all; the declaration's title and the paragraph under it (the App Developer Agreement's exception of 2015 for in-app purchasing without Microsoft's commerce) are about products that sell something, and ticking it would tell customers that the app takes payments outside the Store – a statement 10.1 would count as inaccurate. The page's line *"If your app does not use Microsoft Commerce, tick this box"*, read alone, says the opposite; if Partner Center or a reviewer asks for it, tick it then. Not taking it: tick it as the line literally says; what the Store then shows on the product's page is not documented. |

## 11. Interactions and what this note does not do

- **Rename to Sternik AD** (scope note in preparation then; written and built since, see the state line): owns the
  program's name and the window title (D29); this note owns the
  MSIX identity, the package file name, the Store listing text and the Store logo. The name reservation (section 9 step 2),
  the listings (M6) and the first submission wait for it; nothing of M1–M5 does. The rename keeps `AdMng.exe`,
  `%APPDATA%\AdMng` and the `AdMng-…` release file names, which this note relies on.
- [v5-settings.md](v5-settings.md) (settings as cards): its *Settings folder – {0}* card with *Open folder*
  (`IAppPaths.SettingsDirectory`, D13 there) shows the settings folder to the operator – in the Store edition that must be a
  folder Explorer sees, which O2's design of D14 gives; D14 holds for anything V5a adds under the settings folder, and its
  settings export/import are files the operator chooses (not AppData). If V5a adds a file other programs must open, it uses
  M4's root.
- [phase3-card-lookup.md](phase3-card-lookup.md): no interaction (no files, no processes); its pilot rows go into 3.1, the
  Store pilot subsection takes the next free number.
- SignPath: the MSIX is made from the signed exe once signing exists (D2); a SignPath-signed sideload MSIX/MSI is phase 7.
- Not in this note: a SignPath-signed sideload MSIX/MSI for Intune (phase 7, D11), winget manifests for the zip, an arm64
  build, the demo connection's design (M8), Store submission automation (Q13).

## 12. Review of the draft and how it was applied

The draft was reviewed on 2026-12-02 (about 45 file:line references checked, all true; a few small slips). Every finding was
checked again in the code or by web search before it was applied.

| Finding | Verdict | Where |
|---|---|---|
| B1 – the draft's AppData model is the pre-1903 behaviour; our temp + move and append writes are not covered by any document | **accepted** (search summaries of the two pages agree; the code paths re-read) | D14 rewritten as F1 with the probe matrix P3 and a decision rule; statements to users moved to M3; Q8 |
| S1 – testability is policy 10.3, not 10.8; the main rejection risk | **accepted** | D21, D31, certification notes, Q9 (decided before the first submission), M8 |
| S2 – `runFullTrust` may be refused at upload | **accepted** (search: several threads, 2020–2022) | D21, D30, section 9 step 5 |
| S3 – a reserved name lapses after three months | **accepted** (search: "Reserve your app's name") | section 9 steps 2 and 7 |
| S4 – validate a real package right after M2 | **accepted** | D30, section 9 steps 4–5 |
| S5 – packaged apps started from Start get System32 as working directory; relative exports would fail | **accepted** (code: no location is set; search: PSF page). The launch through `ActivateApplication` is taken; the alias is **kept** for operators and as the fallback launch path, not dropped | D28, P8, D8 step 5, D5, Q15 |
| S6 – keep the README privacy section verbatim (SignPath); name *Check HTTP URLs* | **accepted** (`README.md:3654,3671-3681`) | D24, certification notes, section 2 |
| S7 – CI time budget | **accepted** with a separate CI job. The suggestion to keep the release steps inline is **not taken**: a separate release job that packs from the unpacked zip gives the same bytes by construction and leaves the build job's budget alone | D9, D2 |
| S8 – runner image known; SDK tools unknown; BuildTools licence; WACK | **accepted** (image from the CI log of 2026-12-01) | D1, D4, M2, Q16 |
| S9 – the rename to Sternik AD | **accepted**; the owner has chosen the name, so the note uses it and holds the reservation until the rename is confirmed | section 1, D25, D29, Q1, section 11 |
| N1 – the Edge CAB is unpacked in our process | **accepted** (`WindowsPolicyPackageExtractor.cs:10-21`) | section 2, D15, M4 |
| N2 – P6 without `cmd.exe`; P7 proves little | **accepted** | D16, probe table |
| N3 – invalid identity name example; compute the family name | **accepted**; the algorithm checked against two known families | D3, D6 |
| N4 – logging has the in-memory buffer too | **accepted** (`AppHost.cs:77-82`) | section 2 |
| N5 – no Python test runner | **accepted** | D6 (`--self-test`), M1 |
| N6 – CI builds no zip | **accepted** | D2 |
| N7 – the two-step release renders the notes at publish time | **accepted** | D9 (`plan` reads the release commit), section 6 |
| N8 – the About text is in code-behind | **accepted** | D12, M3 |
| N9 – listing wording; IARC "users interact" | wording **accepted**; the IARC answer **kept** – reason in the IARC paragraph (it only adds a notice and is the cautious answer) | 5.1, 5.2, D23 |
| N10 – scope: Store screenshot set, asset count, makepri scope | **accepted** (the seven 1440×900 pictures re-measured) | D27, D6 |
| N11 – pilot subsection numbering | **accepted** (the card lookup adds rows to 3.1, not a subsection) | M3, section 11 |
| N12 – SignPath ordering | **accepted** | D2 |
| N13 – WebView2 browser processes | **accepted** | D16 |
| N14 – the journal path shown by "Sprawdź Outlooka" | **accepted** | D14 (O2 design), section 11 |
| N15 – off by one in `WebView2Host.cs` | **accepted** | section 2 |
| N16 – the "EXE or MSI app" type | **accepted** | D1 |
| Found while applying: without a domain the app shows only the connection window; the draft's certification notes promised settings and *About* without one | **fixed** | section 2, certification notes |
| Found while applying: the window title is the snap-in's name | **added** | D29 |

### Review against Microsoft's pages (MV, 2026-12-08)

learn.microsoft.com was reachable on 2026-12-08. Four readers – tools and manifest, run time, Store policy and listing,
Partner Center – checked every **[verify]** item of the note, and the [search] items beside them, on Microsoft's full
pages: **91 items – 1 wrong, 38 partly right, 37 confirmed, 15 that no Microsoft page answers.** Some questions were
checked twice (the Store on Windows Server, the network capabilities, the deleted draft, what an early upload reports,
the version rules, the badge). MV applied the result: each of the 39 corrections below stands where its statement is,
with an inline *MV* note; what the confirmed items settled is marked there too; the items no page answers keep
**[verify]** with what settles them; the other findings were weighed, and those that change a decision are listed with
what they changed. The owner decisions the findings raise are Q17–Q20; Q6 is open again.

| # | Correction | Verdict | Where |
|---|---|---|---|
| 1 | The runner's readme lists only the Windows SDK; M2's run proves the tools and the kit | partly | D1, section 2 |
| 2 | The full rule of the `Identity` name (prefixes, trailing period, `.xn--`) | partly | D3; built in `check_msix.py` and the module (MV's As built, section 7) |
| 3 | "No Store" is stated for Server 2019 only; 2022/2025 assumed | partly | D4, D20 |
| 4 | The 400 % pictures of the app list icon and the medium tile | partly | D6; built (54 pictures of `packaging/msix`, 53 in the package) |
| 5 | Argument delivery and the working directory of `ActivateApplication` are runner observations | partly | D8 step 5 |
| 6 | What survives `Remove-AppxPackage`; it removes per user | partly | D8 step 7, D14 (P3) |
| 7 | Sideloading by default is documented for Windows 10 2004+/11 only; the runner has Developer Mode | partly | D8 runner risks |
| 8 | The upload shows identity and name errors; `runFullTrust` is decided in certification | partly | D30, D21, section 9 step 5 |
| 9 | The pages disagree on full-trust AppData redirection; a fifth root; a third outcome for Q8 | partly | D14 (O3), Q8 |
| 10 | No sub-path for redirected AppData writes; P3 lists the whole package folder | partly | D14, probe table, M3 |
| 11 | Plain writes into `LocalState` stay unproven until P3 | partly | D14 (O2) |
| 12 | FSLogix's list of what it deletes at sign-out | partly | D14, Q8 |
| 13 | Flexible virtualization: Windows 11 only in practice; how it is approved; "not intended" | partly | D14 (not taken) |
| 14 | An update may close a running app; `uap17:UpdateWhileInUse` `defer` | partly | D18, M5, **Q17** |
| 15 | LTSC: in-box apps left out, Store support "might be limited" | partly | D4, D20 |
| 16 | Intune's "Microsoft Store app (new)", the Intune Management Extension; winget's `msstore` no longer claimed | partly | D20 |
| 17 | System32 as Start's working directory stays an assumption | partly | D28, M3 (P8) |
| 18 | No Microsoft product name in the app name at all; the Q1 fallback is gone | **wrong** | D25, Q1, section 9 step 2 |
| 19 | The self-update rule is 10.2.5, for games and Xbox only in 7.20 | partly | D21, D18 |
| 20 | "All markets" by default; "embargoed" is not Microsoft's word | partly | D22 |
| 21 | The visibility options' names; Private audience advised for pre-release; Public is final | partly | D22, section 9 step 6, **Q18** |
| 22 | "Utilities + tools" has no fitting subcategory; "Developer tools" and "Business" | partly | D23, **Q19** (Q7 superseded) |
| 23 | The MSIX declarations' wording; the drivers/NT services declaration is MSI/EXE only; purchases, pen and ink, generative AI | partly | D23 |
| 24 | One listing is required; 10.7 makes both right | partly | D26 |
| 25 | "Keywords": 7 × ≤ 40 characters, ≤ 21 words | partly | 5.1, 5.2 |
| 26 | Keywords may not use other products' titles; "Active Directory" and "Group Policy" are a risk | partly | 5.1, 5.2, **Q20** |
| 27 | Certification: up to three business days from the owner's submission | partly | section 6 (the `NEXT.template.md` line), section 9 step 8 |
| 28 | The publishing hold options' names; no Schedule dates while not discoverable | partly | section 6, D22 |
| 29 | Rollback for new acquisitions; existing installs need a higher version | partly | section 6 |
| 30 | The prerequisites of the Store's GitHub Action; updates of free products only | partly | section 6, Q13 |
| 31 | The publisher display name is fixed at registration; an Individual account publishes under the owner's name | partly | section 9 step 1, **Q6** |
| 32 | The account type is the DSA trader test; a trader's contact details are public | partly | section 9 step 1, Q6 |
| 33 | A lapsed name is presumably free; only a deleted one is documented as free at once | partly | section 9 step 2 |
| 34 | The button is *Start submission*; deleting the draft loses its answers, so step 6 follows step 5 | partly | section 9 steps 5 and 6 |
| 35 | As 8 | partly | section 9 step 5 |
| 36 | No support request: the justification goes on *Submission options*; approval in advance goes only through a Microsoft account team (development sandbox, ID@Xbox, managed partners), which no page offers to an Individual account – the note's reading (*review rounds 1 and 2*) | partly | D21, D14, section 9 steps 5 and 7 |
| 37 | The button is *Submit for certification*, on the app's overview page | partly | section 9 step 7 |
| 38 | The button is *Start update*; the submission copies the previous one | partly | section 9 step 8 |
| 39 | The old package is kept; removing it is optional | partly | section 9 step 8 |

None of the 39 was left out. The confirmed items are marked where they stand: D1's "EXE or MSI app" type and the kit's
command line, D2's 64 KB blocks, D3's version rules, D4's device family attributes, D5's alias syntax, `runFullTrust`
and the network capabilities, the splash screen, makepri, D7's `.msixupload` and plain `.msix`, D8's certificate and
`signtool` line, D11's re-signing, `GetCurrentPackageFamilyName`, `LocalState` and `TempState`, D16's registry reads,
the privacy policy rule (10.5.1, one URL per product), the snap-in title (D29), the open issues of the support URL, the
crash data of the health report, the product features' limits, the empty licence terms, and section 9's account,
reservation, three-month lapse, *Product identity* fields, version rules, free and direct-link options and automatic
updates.

**Still unverified** – no Microsoft page answers; each stays **[verify]** where it stands, with what settles it:

| Item | Where | What settles it |
|---|---|---|
| A direct start of the installed `AdMng.exe` has package identity | D5 | M2's run 47983326517 observed it; nothing relies on it |
| What a deleted draft leaves behind (a version, a full name) | D30 | Not needed for 1.0.0: Microsoft's package requirements say "you can submit these packages in any order; you are not limited to providing higher-versioned packages with each subsequent submission", so no version a draft left could hold 1.0.0 back; a full name it kept blocks only that candidate's own (the next candidate takes the next number). Section 9 step 5 is optional – an owner who wants no doubt skips it (*review round 2*) |
| *Review round 2:* whether `uap:VisualElements/@DisplayName` (the name Start shows) may differ from the reserved name in `Properties/DisplayName` | Q1, section 9 step 3 | `identity.json` has one `displayName` for both, and the template pins both to it; only an upload with the two names different (a validation candidate, step 5) would tell – and such a candidate needs a change first (*review round 3*): `build-msix.ps1` fills both from the one `@DISPLAY_NAME@`, and `check_msix.py template` refuses a template whose `uap:VisualElements/@DisplayName` is not `@DISPLAY_NAME@`, so the template, the check and `identity.json` would get a second name before such an upload; needed only if the owner wants Start to show "Sternik AD" under another Store name |
| *Review round 3:* whether the reservation that failed under a work or school account (2026-12-08, at the Entra application registration) left a product or a name that holds "Sternik AD" | Q1, section 9 step 2 | Partner Center with that account (step 2 (a)); if it shows nothing or cannot be opened, Microsoft's answer to reportapp@microsoft.com (step 2 (c)) |
| Whether `%TEMP%` writes are redirected (F2) | D15 | P4 in M3 – *settled in M3: not redirected (D15)* |
| Whether a program outside the package (Outlook) can read `TempState` | D15 | P4b in M3/M4 – *moot since M3: `%TEMP%` is not redirected, so M4 and its `TempState` root are not built* |
| Whether child processes run in the package's context | D16 | P6 (with MV's change) for our own child – *settled in M3: a child created by `CreateProcess` has the package's identity and its view* –; the pilot for `mstsc`, `mmc`, `eventvwr` (MS5) |
| COM activation of Outlook from the package | D16 | the pilot (runners have no Outlook) |
| WebView2's browser processes and the package | D16 | the pilot (the message preview) |
| No Store on Windows Server 2022/2025 | D4, D20 | a test machine or the pilot; `winget install -s msstore` on the runner once the app is live |
| The IARC questionnaire's wording | section 5 | the owner, in Partner Center |
| SignPath's terms on the README's privacy section | D24 | SignPath's application (their sites were out of the session's reach) |
| May the listing point to outside distribution | 5.1 | no rule either way; the description stays without it |
| Microsoft's badge guidelines | M7 | M7, with the badge tool (its hosts were out of the session's reach) |
| Does a package in a draft count as using the reserved name | section 9 step 2 | not defined; plan as if it does not |
| *Review round 1:* "AD" in "Sternik AD" is not one of Microsoft's marks | D25 | Microsoft's trademark list (a PDF out of the session's reach); the first certification |

**The other findings, weighed:**

| Finding | What it changed |
|---|---|
| *Blocked executables* is an optional, informational test | Settles M2's open point (D1, M2's As built): no certification risk |
| Microsoft prefers `uap10:RuntimeBehavior`/`TrustLevel` from 10.0.19041 on | Recorded at D5; the template keeps `EntryPoint="Windows.FullTrustApplication"` (valid, measured, pinned) |
| "The first part cannot be 0" is in the source of the `Identity` page, not on the live page | M2's As built says so; the Store's rule is on *App package requirements* |
| Windows Server 2019 cannot take the package (build 17763, no app execution alias) | D4; M7's text for the README's "Windows Server 2019+" |
| The runner image's `vs2026` label is deprecated from December 2026; D: becomes ReFS | Section 2; nothing to do now (packages install to C:) |
| Users can turn an alias off; the last app registered wins | D5; M7's operator text |
| The kit's *App resources* test refuses pictures of 204,800 bytes or more | Built: `check_msix.py assets` checks it (D6) |
| `GetStagedPackageOrigin` tells Store from sideloaded installs without WinRT | D12's reason corrected; M3 may report the origin |
| `LocalState` is backed up to the cloud, `LocalCache` is not but FSLogix wipes it | D14, D23, Q8 |
| `TempState` may be deleted while the app is not running | D15: fine for files handed to Outlook during a run |
| P6 as designed did not prove D16 | D16 and the probe table: the child reports its package family name and reads a file of the parent's private view |
| Intune installs Store apps even where the Store is turned off for users; Server 2025 ships WinGet with `msstore` | D20 |
| "Behind the scenes of packaged desktop apps" is now "Understanding how packaged desktop apps run on Windows" | Section 13 |
| No address in the description; 10.2.4's dependency first; the Polish short description over 270 characters; *What's new* empty at first; the licence terms as a bare URL; a trademark sentence | 5.1, 5.2, M6 |
| 10.5.1 wants the users' controls and access; Win32 products always need a policy; 10.5.3 | D21, D24, M6; *review round 1:* 10.5.3's access clause ("If your product provides a customer with access to another person's Personal Information, this requirement would also apply") – a certification risk beside 10.3, answered in D24, the certification notes and Q9 |
| The policies are 7.20; the MSIX source of "may fail certification" is *Manage submission options*; certification notes take 2,000 characters on the MSI page | D21, the certification notes |
| Screenshots: up to 10 per language, PNG ≤ 50 MB, ≥ 1366 × 768, captions ≤ 200 characters, no Microsoft logos | D27 |
| *Review round 1:* the trademark guidelines keep "everything about your app" – the screenshots and their captions, the product features, the logo, the names – free of Microsoft's product names, not only of its logos; the only exception is a compatibility statement in the description's text | D25 (the full quote), D27 (the same rule), 5.1 and 5.2 (captions and product features without the names), M6, **Q21** (captions, product features, the UI text the pictures show) |
| *Review round 1:* advance approval of a restricted capability goes through a Microsoft account team (development sandbox, ID@Xbox, managed partners) | D21, D14 and row 36: the justification on *Submission options* is this product's only route – the note's reading, since no page offers an account team to an Individual account (*review round 2*) |
| *Review round 1:* the purchases declaration's page says "If your app does not use Microsoft Commerce, tick this box" | D23, **Q22** |
| *Review round 1:* `uap17:UpdateWhileInUse`'s page states no default; the troubleshooting guide makes a forced close an option of the deployment | D18 (Q17 unchanged) |
| *Review round 1:* `GetStagedPackageOrigin` is in `Kernelbase.dll` (`onecoreuap.lib`) | D12: M3 checks the kernel32 export or names `kernelbase.dll` |
| Policy 10.14: a Company account when a name reads as a business's | Section 9 step 1, Q6 |
| The ID review takes 2–5 business days and blocks submissions; the first `runFullTrust` review adds time; the naming FAQ says "Do not use trademarked names"; automation needs the first publication | Section 9 steps 1 and 7, D25, Q13 |

**The partial work of the first MV session** (stopped before it committed) was read and taken where it was right: the
two 400 % pictures (re-rendered by `build-msix-assets.sh` to the same bytes), the name rule, the validation candidate
(`Resolve-PackageBuild`, `-ValidationCandidate`, the ten reserved versions), the 204,800-byte check, the alias check and
`-OutputEncoding`, with their tests (the case for an unknown element of `Package` and the restored space among them),
and the lines of `CLAUDE.md`, `releasing.md` and the icons' README. MV then saw every new case fail first against the
code of `ff1615dc` (and the `PhoneIdentity` case fail with the branch it holds deleted), re-wrapped the docs and wrote
this note's part.

**Review round 1 of MV (2026-12-08).** The verification of MV re-read the note against Microsoft's pages and the CI
log; every finding was checked again (the capability page, the policies 7.20, the account page, the element page of
`UpdateWhileInUse`, the troubleshooting guide, the product declarations and `GetStagedPackageOrigin` were fetched again;
the trademark guidelines' site refused the session's fetch, so their quotes are the verification's) and applied:

| Finding | Verdict | Where |
|---|---|---|
| Section 5 contradicted itself on Microsoft product names: D25 named the screenshots, D27 only logos, and the captions kept "Group Policy" and "Certificate Services" | **accepted** | D25 quotes the guidelines in full, D27 states the same rule, the captions of 5.1 and 5.2 are reworded, the product features follow **Q21** (new: captions, product features, the UI text the pictures show), M6, the table above; *round 2:* Q21's recommendation reworded – the exception covers only the description's text, so the pictures' UI is a risk (below) |
| "The package has 54 pictures" – 54 is `ASSETS`, 53 are packed | **accepted** | section 7 (MV's As built), D6, row 4 above |
| Advance approval of `runFullTrust` "through the account team" is not a route for this product | **accepted**, with the page's nuance: the account team's route may be used with or without a development sandbox, but only by those who have a Microsoft account team (ID@Xbox, managed partners) | D21, D14, row 36 above |
| Nits: the candidate's command without `-OutputFolder artifacts/msix-validation` (D30, section 9 step 5); D30's lead sentence and its M2 note without an MV marker; D18's "default" of `UpdateWhileInUse`; D12's kernel32; section 9 step 1's "auto-fill" as the reason; 10.5.3's access clause (D21, D24, the certification notes, Q9); D15's F2 without a literal [verify]; D25's reading of "AD"; D5's stale "allowed"; the purchases declaration as a question (**Q22**); step 2's identity after a lapsed reservation | **all accepted** | where each statement stands |
| Nits in the code: nothing pinned `-OutputEncoding` on the three `makepri` calls; the parameter's name hid PowerShell's `$OutputEncoding` | **accepted** | `Invoke-Tool -ToolEncoding`, a module case on the syntax tree of `build-msix.ps1` (section 7, *Review round 1 (MV)*) |

Q17's "By default the system may close a running Sternik AD" stays as the verification allowed: it says what may happen,
not what a default is.

**Review round 2 of MV (2026-12-08).** The second verification read the note against the trademark guidelines (its
copy of the page), the policies 7.20, the visibility, account, verification and package-requirement pages, *Fix
submission failures*, the capability page and the two scripts; the quotes that changed were read again on the pages
saved by the verification, and the seven pictures were looked at for the Microsoft names they show:

| Finding | Verdict | Where |
|---|---|---|
| Q21 kept the Microsoft names in the pictures' UI and would have answered a reviewer with the compatibility exception, which covers only "the text description about your app" – section 10 contradicted D25, D27 and the guidelines, whose approved example has "Image/screenshots: <No Microsoft Content Featured>" | **accepted**, with one correction: the finding's "01/02/10 could stay" does not hold – the tree shows the domain's *Group Policy Objects* in all seven pictures, 01 and 02 also the *Group Policy* button and *pre-Windows 2000*, 10 a *Group Policy link changed* event –, and cropping cannot help (without the tree a picture is about 1,180 px wide, under the 1366 px minimum); so the answer to an objection is a Store set rendered for it, or accepting the round | Q21 (recommendation, cost, "Not taking it"), D27 |
| Nits: step 6 without Q22; Q6 without 10.14's first sentence; section 13 without the pages of review round 1 and the trademark guidelines' URL; the account team stated as a fact; PowerShell 7 for step 5; step 3's fixed display name; the D30 row of the unverified list, "every other Store version" and D30's lead sentence; the package's own description; "AD" as a company suffix under 10.14; Q18 without the visibility page's words; the ID check's time and the privacy URL in steps 1 and 6 | **all accepted** | section 9 steps 1, 3, 5 and 6, Q6, Q18, D22, Q21, D14, D21, row 36, section 7, the unverified list, D30, section 13; in the code `#Requires -Version 7.2` in both scripts and a module case (section 7, *Review round 2 (MV)*) |
| Queued with the round: the owner's *Check availability* reported "Sternik AD" unavailable (2026-12-08); Individual accounts must sign up with a personal Microsoft account, and an attempt to reserve the name under a work or school account failed for want of the right to register applications | **applied** | Q1 (open again, the candidates and a recommendation for the owner), section 9 steps 1–3, D25, the *Name* of 5.1 and 5.2, the state line, the unverified list (the name Start shows) |

**Review round 3 of MV (2026-12-08).** The third verification ran `Get-Help` on both scripts (PowerShell 7.6) and read
the reservation page and *Manage app name reservations for MSIX app* again; this round fetched both pages again, and the
trademark guidelines too, which answered this time:

| Finding | Verdict | Where |
|---|---|---|
| `#Requires -Version 7.2` on the line directly above the `<# … #>` block hid both scripts' comment-based help (`Get-Help` showed only the syntax, `-Examples` nothing), and the module case of round 2 checked only `ScriptRequirements` | **accepted** | one blank line after `#Requires` in both scripts; a module case on each script's `GetHelpContent()` (section 7, *Review round 3 (MV)*) |
| Section 9 step 2 quoted the reservation page's contact sentence in part ("only" a name one holds the trademark to; the page also names "another app in the Microsoft Store using that name") and concluded that the Store name was open again – without ruling out the owner's own failed attempt of the same day, which may hold the name itself: *Reserve product name* is offered only after *Check availability* has shown a name available, and Partner Center's message begins with the case of the account's own product | **accepted** | section 9 step 2 (the full sentence; (a) look in the account of the failed attempt, (b) delete the name there – a product keeps at least one name –, (c) else reportapp@microsoft.com; another Store name only after that), step 1, Q1 (the check before the candidates; "Sternik AD" stays the recommendation if it frees the name), D25 ("Check availability reported it unavailable"), section 10's lead, the state line, the dev index row, the unverified list (a new row: what the failed attempt left) |
| Nits: D25's "The listing uses only 'Sternik AD'" while the listing's *Name* is the reserved Store name; section 13's trademark bullet said microsoft.com refused the fetch, and the page now answered with the three quotes word for word; the unverified row on the name Start shows did not say that a candidate with two different names needs the template, the check and `identity.json` changed first; the module case could check the scripts' help | **all accepted** | D25, section 13, the unverified list, the module case above |

## 13. Sources

- Repository files: as referenced in each decision; CI logs of the Windows job of 2026-12-01 (runner image, build, publish
  size).
- Microsoft documentation relied on from memory (learn.microsoft.com not reachable from the session; check each when building):
  "App manifest schema" (`Identity`, `TargetDeviceFamily`, `uap:VisualElements`, `uap3:AppExecutionAlias`,
  `desktop:ExecutionAlias`, `rescap:Capability`), "App capability declarations" (restricted capabilities), "Create an app
  package with the MakeAppx.exe tool", "Create PRI files with MakePri.exe", "Create a certificate for package signing", "Sign
  an app package using SignTool", "App icons and logos", "Package version numbering", "Create app Store listings", "App
  screenshots, images and trailers", "Age ratings", "Windows App Certification Kit", `IApplicationActivationManager`,
  Microsoft trademark guidelines, the Microsoft Store badge guidelines. *MV read them – and the pages below – in full.*
- Read in full in MV (2026-12-08; the review's record is in section 12), among them: [Identity (package schema for
  Windows 8)](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/appxmanifestschema/element-identity), [Construct
  your Windows app's icon](https://learn.microsoft.com/en-us/windows/apps/design/iconography/app-icon-construction),
  [Windows App Certification Kit
  tests](https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/windows-app-certification-kit-tests), [Windows
  Desktop Bridge app
  tests](https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/windows-desktop-bridge-app-tests), [App package
  requirements for MSIX
  app](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements), [Fix
  submission failures](https://learn.microsoft.com/en-us/windows/apps/publish/fix-submission-failures), [MSIX support on
  Windows Server 2019](https://learn.microsoft.com/en-us/windows/msix/msix-server-2019),
  [uap17:UpdateWhileInUse](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap17-updatewhileinuse),
  [App capability
  declarations](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations), [MSIX
  containerization overview](https://learn.microsoft.com/en-us/windows/msix/msix-containerization-overview),
  [Troubleshooting AppX/MSIX with FSLogix](https://learn.microsoft.com/en-us/fslogix/troubleshooting-appx-issues),
  [Microsoft Store Policies 7.20](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies), [Visibility
  options](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/visibility-options), [Categories
  and
  subcategories](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/categories-and-subcategories),
  [Product declarations for MSIX
  apps](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/product-declarations), [Additional
  information
  (keywords)](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-additional-information),
  [Manage submission
  options](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/manage-submission-options),
  [Configure the release
  schedule](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/configure-release-schedule),
  [Publish updates with GitHub
  Actions](https://learn.microsoft.com/en-us/windows/apps/publish/msstore-dev-cli/github-actions), [Partner Center
  account setup](https://learn.microsoft.com/en-us/partner-center/account-settings/partner-center-account-setup),
  [Business verification
  requirements](https://learn.microsoft.com/en-us/windows/apps/publish/store-business-verification-reqs), [Manage app
  name
  reservations](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/msix/manage-app-name-reservations),
  the runner image's readme (`actions/runner-images`, `images/windows/Windows2025-VS2026-Readme.md`), and the user
  report [Partner Center does not allow uploading
  …](https://learn.microsoft.com/en-us/answers/questions/5646390/microsoft-store-partner-center-does-not-allow-uplo)
  (Microsoft Q&A, 2025-12-04).
- Read in MV's review rounds 1–3 (2026-12-08) besides: [MSIX troubleshooting
  guide](https://learn.microsoft.com/en-us/windows/msix/msix-troubleshooting-guide),
  [GetStagedPackageOrigin](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getstagedpackageorigin),
  [Open a developer
  account](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account), [Prepare
  your developer account](https://learn.microsoft.com/en-us/windows/apps/publish/prepare-developer-account), [Reserve
  your app's
  name](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/reserve-your-apps-name) (MSIX),
  and the [Microsoft Trademark and Brand
  Guidelines](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks) (D25, D27, Q21 – microsoft.com
  refused the session's own fetch in round 2, so the quotes came from the verification's copy of the page; *review
  round 3:* the page answered on 2026-12-08, and its *App Guidelines* block has the note's three quotes word for
  word, its typographic apostrophe aside).
- Cross-checked by web search (summaries, not full pages):
  [Behind the scenes of packaged desktop apps](https://learn.microsoft.com/tr-tr/windows/msix/desktop/desktop-to-uwp-behind-the-scenes)
  (*MV: now titled "Understanding how packaged desktop apps run on Windows", the same address*),
  [Flexible virtualization](https://learn.microsoft.com/en-us/windows/msix/desktop/flexible-virtualization),
  [virtualization:FileSystemWriteVirtualization](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-virtualization-filesystemwritevirtualization),
  [desktop6:FileSystemWriteVirtualization](https://learn.microsoft.com/ro-ro/uwp/schemas/appxpackage/uapmanifestschema/element-desktop6-filesystemwritevirtualization),
  [MSIX file redirection question (Tech Community)](https://techcommunity.microsoft.com/discussions/msix-discussions/file-redirection-question/3970946),
  [MSIX temp folder access (Advanced Installer)](https://www.advancedinstaller.com/msix-temp-folder-access.html),
  [PSF current working directory](https://learn.microsoft.com/en-us/windows/msix/psf/psf-current-working-directory),
  [Troubleshooting AppX/MSIX with FSLogix](https://learn.microsoft.com/fslogix/troubleshooting-appx-issues),
  [Microsoft Store Policies](https://learn.microsoft.com/windows/uwp/publish/store-policies),
  [Microsoft Store Policies 7.11 (archive)](https://learn.microsoft.com/windows/apps/publish/store-policy-archive/store-policy-7-11),
  [Product declarations](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/product-declarations),
  [MSIX package not accepted at Partner Center (Tech Community)](https://techcommunity.microsoft.com/t5/msix/msix-package-not-accepted-at-partner-center/m-p/1106994),
  [A simpler and faster way to publish your Desktop Bridge applications (archive)](https://learn.microsoft.com/en-us/archive/blogs/appconsult/a-simpler-and-faster-way-to-publish-your-desktop-bridge-applications-on-the-microsoft-store),
  [Manage app name reservations](https://learn.microsoft.com/en-gb/windows/apps/publish/partner-center/manage-app-name-reservations),
  [Reserve your app's name](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/reserve-your-apps-name),
  [Package version numbering](https://learn.microsoft.com/nl-nl/windows/uwp/publish/package-version-numbering),
  [App package requirements](https://learn.microsoft.com/cs-cz/windows/uwp/publish/supported-languages),
  [GIMP's MSIX/Store how-to](https://developer.gimp.org/core/maintainer/accounts/msstore/),
  [Create Store listings for an MSIX app](https://learn.microsoft.com/en-gb/windows/apps/publish/publish-your-app/msix/create-app-store-listing),
  [Microsoft Q&A on screenshot sizes](https://learn.microsoft.com/en-us/answers/a/12790798),
  [Free developer registration for individual developers (Windows blog, 2025-09-10)](https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/),
  [Sign up as a developer](https://learn.microsoft.com/en-us/windows/apps/get-started/sign-up),
  [GitHub runner images](https://github.com/actions/runner-images/releases).
