# Microsoft Store edition – an MSIX package built in CI (design)

State: **accepted by the owner** – every recommended answer of section 10 (Q8 waits for M3's measurement); being built
unit by unit (the *As built* paragraphs of section 7); built: M1 and M2 (the package and its install test in CI). Written 2026-12-02 against
0.17.0 (`4c1fd247`). Decisions have ids **D1–D31**, open facts **F1–F2**, build units **M1–M8** (the letter M is not
used by any phase or track), open questions **Q1–Q16**; section 9 is the owner's Partner Center checklist, section 10
the open questions with a recommended answer each, section 12 says how the review of the draft was applied. Decisions
D28–D31 were added by that review and stand in the section they belong to. File:line references are to `4c1fd247`. The
rename the note waits for is built since ([rename-sternik-ad.md](rename-sternik-ad.md), RN-U1–U11, for 0.18.0): the
program is Sternik AD, and the identifiers the note keeps (`AdMng.exe`, `%APPDATA%\AdMng`, the `AdMng-…` file names)
stay ([ADR-0011](../en/adr/0011-product-name-sternik-ad.md)). Where a unit found the note out of date, its *As built*
paragraph says what was done instead.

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
| Runner: `windows-latest` is today the image `windows-2025-vs2026`, Microsoft Windows Server 2025, build 10.0.26100 | CI logs of 2026-12-01 (image header and the R1 measurement line of the PowerShell engine tests) |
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
| Not signed yet; SignPath Foundation signing in preparation; signed MSI planned in phase 7; "an installer next to the zip" is a 1.0 criterion | `README.md:3498-3500,3654-3664`, `README.md:883-891`, `docs/en/GOALS.md:99-103` |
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
  kit are there (10.0.26100), so the fallback below is not used (M2's As built)*.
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
  the full-trust package as FAIL, which does not count against the overall PASS (M2's As built)*).
- *Not taken:* a Windows Application Packaging Project (`.wapproj`) – it needs Visual Studio's MSBuild (not `dotnet build`)
  and would break `dotnet build AdMng.slnx` on Linux (`CLAUDE.md`, Commands). Single-project MSIX (`EnableMsixTooling`) – it
  comes with the Windows App SDK build tooling, whose licence is not OSI (`docs/dev/v-interface-renewal.md:199`). The MSIX
  Packaging Tool – a GUI wizard, not reproducible in CI. Partner Center's other app type, **"EXE or MSI app"** – it needs an
  installer signed by a public certificate authority at a versioned HTTPS address, and the Store does not update such an app
  (the app or its installer must) **[verify]**; we have neither a signed installer (phase 7) nor an updater (D18), and MSIX
  gives automatic updates, so MSIX is the right type.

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
  - the cost: Store updates are differential by 64 KB blocks of the package's block map **[verify]**, and a single-file bundle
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
  built)*; the underscore separates the fields of a package full name, so it never appears in a name.
- The package family name is **computed, not trusted**: `<identityName>_<publisher id>`, where the publisher id is the first
  8 bytes of SHA-256 over the UTF-16LE `Publisher` string, read as 65 bits (a zero bit appended) in 13 groups of 5 over the
  alphabet `0123456789abcdefghjkmnpqrstvwxyz`. Checked in the design session against two known families: the Microsoft
  Corporation publisher gives `8wekyb3d8bbwe` and the Microsoft Windows publisher `cw5n1h2txyewy`. `check_msix.py` computes it
  and compares it with `packageFamilyName` (a mistyped value fails `release.sh check`).
- Until the owner has reserved the name, the identity fields are `null`. The script then packs with a **CI test identity**
  (`AdMng.CiTest`, `CN=AdMng CI Test`, `Sternik AD (CI test)`) so that M2 can be built and tested at once, and the release
  attaches **no** `.msix` (D10).
- Version: `X.Y.Z` → `X.Y.Z.0`. The fourth part is reserved for the Store and must be 0 **[search]**; each part ≤ 65535; a
  version with a suffix (`1.0.0-rc.1`) gets no Store package (its `1.0.0.0` would collide with the final `1.0.0`). Whether
  Partner Center accepts a first part of 0 (`0.18.0.0`): the web search found no rule against it, and the early validation
  of section 9 step 5 settles it (**Q10**) – *settled in M2 from the page's source: the first part cannot be 0, so no
  Store package before 1.0.0; sideloading takes 0.x (M2's As built)*.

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

**D4. Target device family: `Windows.Desktop`, `MinVersion="10.0.19041.0"`, `MaxVersionTested` = the build of the runner the
install test runs on.** 19041 is the base build of Windows 10 2004–22H2 (22H2 reports 19045), so the README's "Windows 10 22H2"
is covered without excluding the 21H2 LTSC builds that share it. `MaxVersionTested` starts at `10.0.26100.0`, the build of
today's runner (section 2); the install test prints the runner's build and fails when it is newer than the template's value,
so an image change is seen and the value follows it. What the Store edition does **not** reach: Windows Server (no Microsoft
Store app on Server **[verify]**), Windows 10/11 LTSC (no Store), and computers where the organization blocks the Store – the
zip stays for them (D20).

**D5. Capabilities and extensions: `runFullTrust` and one app execution alias – nothing else.**
- `runFullTrust` (restricted capability): the app is a Win32 full-trust process (`EntryPoint="Windows.FullTrustApplication"`).
  Partner Center asks for a justification (text in section 5). An account may first have to be **allowed** to submit it
  (D21, section 9 step 5).
- `windows.appExecutionAlias` with the alias `AdMng.exe`: the packaged program can be started by name from a console or
  `Win+R` **with arguments and with its package identity** – for operators (`AdMng --lang en`, `--settings-dir` for a second
  set of settings) and as the install test's fallback launch path (D8). Running `AdMng.exe` from its `WindowsApps` folder
  directly would start it *without* package identity **[verify]** – *settled in M2: not so, a direct start has the
  identity too (M2's As built)*.
- Not needed: `windows.fullTrustProcess` (that is for a UWP app starting a Win32 part), file type or protocol associations,
  a startup task, firewall rules (the loopback preview listens on 127.0.0.1 only), a COM server registration (the app is only a
  COM client), `allowElevation` (never elevates, `app.manifest:8`), the network capabilities `internetClient` /
  `privateNetworkClientServer` (a full-trust process is not limited by them **[verify]**; declaring them would only add lines
  to the Store page), and any virtualization element (D14).
- No package dependencies: .NET is self-contained, WPF carries its own `*_cor3.dll` runtime copies, WebView2 is the system's
  Evergreen runtime (not a package dependency).

**D6. Visual assets: a minimal set, generated from the project's own SVG and committed; a check verifies them.**
- Generator: `tools/icon/build-msix-assets.sh`, the same renderer as `build-icon.sh` (Node + Playwright for the SVG, Pillow for
  padding and composition): `admng-icon-small.svg` for target sizes 16–24, `admng-icon.svg` for the rest. Output:
  `packaging/msix/Assets/`, committed like `AdMng.ico` (the renderer is not byte-reproducible, so CI does not re-render; it
  checks).
- The set is the minimum the manifest names, about 17 files (sizes are **[verify]** against "App icons and logos"; M1 adds a
  file only when the guidance or the WACK report asks for it) – *settled in M1*, which read the guidance and built 52
  files (M1's *As built*):

  | Manifest name | Use | Files (pixels) |
  |---|---|---|
  | `Square44x44Logo` | Start list, taskbar, title bar | `.scale-100`, `.scale-200` (44, 88); `.targetsize-16/24/32/48/256` and each again `_altform-unplated` (no accent-colour plate on the taskbar) – *settled in M1: 14 target sizes (16–256) × 3 variants (plated, `_altform-unplated`, `_altform-lightunplated`)* |
  | `Square150x150Logo` | medium tile (Windows 10 Start) | `.scale-100`, `.scale-200` (150, 300) |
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
symbols for Partner Center's crash stacks **[verify]**. We ship no symbols in the zip either (`release.yml:302-304`), a
plain `.msix` is accepted by the Packages page (*settled in M2 from the sources of Microsoft's pages: the Packages page
takes `.msix` and recommends `.msixupload` – M2's As built*), and one file is simpler to check (`SHA256SUMS.txt`).
Symbols are a later option (**Q14** discusses crash data).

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
   the caller's directory or reads it on the pilot (M2's As built)*;
6. checks from **outside** the package what F1 and F2 need (the AppData matrix, the temp probe file), prints the facts
   (Windows build, package size, install time, first-start time, the matrix table);
7. `Remove-AppxPackage`, checks again what is left (the matrix after uninstall; `%LOCALAPPDATA%\Packages\<family name>` gone),
   deletes the probe folders and removes the certificate from both stores.

Runner risks (*settled in M2: neither applies – the image allows sideloading (`AllowDevelopmentWithoutDevLicense` = 1),
and the runner account activates packages from its interactive session (M2's As built)*): sideloading a trusted package
on Windows Server 2025 (allowed by default since Windows 10 2004 / Server 2022 as remembered), and package activation
from the runner's session. If activation cannot work on the hosted runner, M2 keeps steps 1–3 and 7 (install and
uninstall prove the package is valid), and the packaged probe moves to the pilot (the Store subsection of the pilot
checklist, M3) – said in the run's summary, not hidden.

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
(`AdMng-win-x64-msix` artifact) to the *Packages* page of a **draft** submission – Partner Center validates a package on
upload without submitting anything – and then deletes the draft (section 9 step 5). This settles early, without a release:
an identity mismatch, whether a version with first part 0 is accepted (Q10), whether the account may use `runFullTrust`
(D21), and – if Partner Center counts an uploaded package as use – the name reservation's deadline. Whether a deleted draft
leaves anything behind (for example a version that later packages must exceed) is **[verify]**; the CI package carries
`VersionPrefix` (`Directory.Build.props:15`, today 0.17.0 – the version already released), which is never above the next
release's version, so the next release still has a number Partner Center accepts.
*M2: Q10 is settled – the Store takes no package whose first part is 0 (M2's As built) – so today's CI package
(0.17.0.0) is refused on its version, and the first submission waits for 1.0.0. Whether the same upload also reports
identity or `runFullTrust` problems is **[verify]**. So until 1.0.0 the owner either uploads the 0.x CI package and
expects the version error, or builds a candidate on Windows with `tools/packaging/build-msix.ps1 -Version 1.0.0` (from
the unpacked zip, with the Store identity set) and uploads that; whether a deleted draft keeps that version from the
first submission stays **[verify]** above. Section 9 steps 2, 5 and 7 say so.*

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
  Windows SDK target framework).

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
  `%LOCALAPPDATA%\Packages\<family>\LocalCache\…` **[verify the exact path]**);
- **changes to existing** files are made on the real files; deletes are allowed when the user has the right;
- reads look in the private location first, then fall back to the real folder; other programs see only the real folder;
- the private location is removed with the app.

Copy-on-write of *every* write, which the first draft of this note assumed, is the behaviour before 1903 – older than our
`MinVersion` (D4). Secondary sources **[search: Tech Community, Advanced Installer]** add that writes into a folder that
already exists in the real AppData reach the real folder, and that temp-folder writes are not redirected at all and are left
behind at uninstall.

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
test then, from outside the package: hashes the real files, lists the private location, prints one table "operation → real /
private / both / lost", and repeats the listing after `Remove-AppxPackage` (step 7). In M3 the matrix is **informational**
(the facts go into this note's *as built*); once Q8 is decided, the install test asserts the chosen behaviour.

*The decision rule (Q8)*, applied to the results:
- **O1 – consistent**: with the seeded folder every operation (b–e) reaches the real files, with the fresh folder every one
  stays private. Behaviour then depends on history (shared if the zip edition ran first, private and removed at uninstall if
  not) but is never split. The owner may keep it and document it, or take O2's design for predictability.
- **O2 – split**: any operation of b–e lands in the private copy while another lands in the real folder. Then the plain
  `%APPDATA%\AdMng` is not used by the Store edition. **Candidate design:** in the packaged process `AppPaths` returns the
  package's own folder by its real path, `%LOCALAPPDATA%\Packages\<family>\LocalState` (what `ApplicationData.LocalFolder`
  returns **[verify]**; computed from `GetCurrentPackageFamilyName`, no WinRT), a folder that exists before the app runs, so
  writes into it are plain writes **[verify by the probe]**. At the first start, when that folder has no `settings.json` and
  `%APPDATA%\AdMng\settings.json` can be read, the program copies the settings folder over **once** (an explicit copy of the
  same files – allowed by rule 1 – including the journal and its DPAPI key, which opens for the same user, P5). Every path the
  program shows (the journal folder of "Sprawdź Outlooka", `CorrespondenceJournal.cs:72-73`; V5a's *Open folder*) is then a
  real path Explorer can open. Uninstall removes the folder.
- Either way: the private copy (or `LocalState`) lives under `%LOCALAPPDATA%` and **does not roam** with a roaming profile;
  with FSLogix profile containers package data may be discarded at sign-out unless the profile keeps it **[search: FSLogix
  troubleshooting page; verify]** – a jump host on RDS/VDI is a typical admin workstation, so the guide names it and
  recommends the zip there.
- *Not taken:* `desktop6:FileSystemWriteVirtualization="disabled"` – it needs the restricted capability
  `unvirtualizedResources`, and Microsoft describes that element as intended only for certain PC games of Microsoft and
  partners **[search]**. Flexible virtualization (`virtualization:FileSystemWriteVirtualization` with
  `virtualization:ExcludedDirectories` such as `$(KnownFolder:RoamingAppData)\AdMng`) would share exactly our folder with the
  zip edition and roam, but it needs `unvirtualizedResources` too (Store approval case by case through Windows developer
  support, about five working days, denied without full information **[search]**) – kept as the last resort if pilot users on
  roaming profiles lose settings.
- **Rule 1 is unchanged** in every outcome: the same files with the same content are written; only the place differs. The
  `CLAUDE.md` clause is written in M3 with the outcome.

**D15. Files another program opens must be visible to it – the packaged probe decides whether `%TEMP%` is virtualized (F2).**
Outlook (a separate process, outside the package) opens the inline images by the path our process wrote
(`OutlookMailBuilder.cs:583-587`); the Windows Installer writes the `msiexec /a` target that our process created; an operator's
`Export-AdmList` into a path under `AppData` would be invisible to Excel. Whether writes to `%TEMP%` (`%LOCALAPPDATA%\Temp`) are
redirected is **not settled**: the general rule covers new files under `AppData\Local`, while an MSIX tool vendor and a forum
answer say `%TEMP%` is excluded and its files stay after uninstall **[search: conflicting]**. So:
- M3's packaged probe (P4) writes a file into `Path.GetTempPath()` and the install test checks it **from outside the package**;
- if it is visible → nothing changes (M4 is dropped, the note's *as built* says so);
- if it is not → **M4**: one "shared temp root" for files handed to other programs. In the packaged process it is the package's
  own temp folder by its real path, `%LOCALAPPDATA%\Packages\<family name>\TempState` (what `ApplicationData.TemporaryFolder`
  returns **[verify]**; computed from `GetCurrentPackageFamilyName`, because the WinRT API would need a Windows SDK target
  framework and its ~25 MB projection), elsewhere `Path.GetTempPath()`. Users: `OutlookTempFiles` (its constructor already
  takes `root`, `OutlookTempFiles.cs:24-26`) and `WindowsPolicyPackageExtractor` (`CreateTempSubdirectory` → a root
  parameter). The Edge CAB is **not** a user: it is unpacked in our own process (section 2). The probe then checks the new root
  from outside too. Outlook reads the folder because it runs as the same user (the folder's ACL grants the user) **[verify by
  P4b]**.
- The PowerShell guide (chapter 5, *Exporting*) gets a sentence for the Store edition: export to Documents or a share, not
  into `AppData` (true either way).

**D16. Everything else is unchanged in kind, and is proved where CI can prove it.**
- **Child processes** (`mstsc`, `mmc compmgmt.msc`, `eventvwr`, `msiexec /a`, the Office extractor, the WebView2 browser
  processes) start inside the package's context and see the same view of AppData **[verify]**. Probe P6 starts **the
  program itself** as a child – `AdMng.exe --smoke-child <file>` from `GetCurrentPackagePath`, which writes the file into
  `%TEMP%` and exits with 7 before any window or host is built – and the parent reads that file and the exit code. No
  `cmd.exe` is started (the program starts none today, and the kit of D1 may flag one). A tool started through
  `CreateProcessWithLogonW` is created by the Secondary Logon service and may run outside the package – harmless, because it
  gets no file from us; the pilot checks all three tools with both kinds of account.
- **COM**: the Outlook engine's activation (`GetActiveObject`, `Activator.CreateInstance`, `OutlookClient.cs:345-371`) from a
  full-trust packaged process is **[verify]** – a **pilot item** (runners have no Outlook, and a stand-in COM server would prove
  little about Outlook, Click-to-Run Office included). The draft's WMI probe is dropped.
- **LDAP/Kerberos** (wldap32, SSPI), **WinRM/CIM** (`mi.dll` of Windows; the native shim lies beside the exe), **MS-EVEN6**
  (`wevtapi`), **DPAPI**, **registry reads**: no file system writes of ours, nothing changes; the pilot covers them as before.
- **WebView2**: its user-data folder in `%TEMP%` (`WebView2Host.cs:118`) is written by our process and by the runtime's browser
  processes. If `%TEMP%` is not redirected (F2), all see the real folder; if it is, the browser processes must run inside the
  package to see it **[verify]** – a **pilot item** (the message preview), and the stale-folder clean-up
  (`WebView2Host.cs:135-150`) is checked with it.
- **Office clipboard images** (`PastedImageFileSource`): files written by Outlook/Word into the real `%TEMP%` are read through
  the fall-back; the 8.3/final-path resolution of the temp folder is a pilot item.

**D17. Network: unchanged, and no capability is declared.** The vendor ADMX downloads and *Check HTTP URLs* happen only on the
operator's request (README privacy policy); a full-trust process is not limited by network capabilities **[verify]**.

**D18. Updates: the Store updates the package; the app never updates itself – and already does not.** No updater exists
(section 2). Windows applies a Store update when the app is not running or at its next start **[verify]**; a running window is
not disturbed. Nothing to remove for Store policy. The README's "no automatic updates" (`README.md:289` in *Security and
privacy*, `README.md:3680` in the privacy policy, and the same places in `README.pl.md`) becomes "the program does not update
itself; the Microsoft Store edition is updated by the Store" (M7).

**D19. First run: the same as the zip.** The Start menu gets the reserved display name; the first window is the connection
window. What the Store edition finds of the zip edition's settings depends on F1 and Q8 (D14) and is written in M3. No
first-run dialog about the edition.

**D20. The zip stays, unchanged and first.** Reasons: Windows Server 2019/2022/2025 (common admin jump hosts) have no Store
**[verify]**; LTSC has none; many organizations block the Store by policy; the zip runs without installation (USB stick, a
locked-down jump host); SignPath signing targets it; enterprise distribution (Intune/ConfigMgr) of a signed MSI or MSIX is
phase 7. The Store edition is a second door for Windows 10/11 desktops: an installation without SmartScreen warnings (the
Store signs the package), automatic updates, and deployment through Intune's Microsoft Store app type (winget's `msstore`
source) **[verify]**.

**D28. The PowerShell window starts in the user's Documents folder, in both editions.** A packaged desktop app started from
Start gets `C:\Windows\System32` as its working directory **[search: PSF "current working directory" page and forum
threads]**; the runspace's location is the process's current directory (section 2), so a relative `Export-AdmList existing.csv`
or `Start-Transcript -Path log.txt` would fail with access denied in the Store edition, while the zip edition writes beside
`AdMng.exe` (or into whatever folder a console started it from). CI cannot see this: a launch through the alias inherits the
runner's working directory.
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
| P3 AppData matrix | F1 – the table of D14 (seeded folder a–e, fresh folder f), content hash and final path of every file |
| P4 temp | F2 – writes `%TEMP%\AdMng-smoke-visible-<guid>.txt`, reports path and final path, and leaves it for the install test to look for from outside (P4b: the same for the M4 root when it exists) |
| P5 DPAPI | `DpapiKeyProtector` protect/unprotect round trip, and the seed's journal key (protected outside the package) opens inside it |
| P6 child process | `AdMng.exe --smoke-child <file>` from the package path: exit code 7, and the parent reads the child's file |
| P8 working directory | `Environment.CurrentDirectory` of the packaged process (informational) and the runspace's location after D28 (= Documents) |

(P7 of the draft, a WMI COM call, is dropped – D16.)

## 5. Store compliance and the listing (D21–D27, D29, D31)

**D21. Store policies that matter, and our answers** (Microsoft Store Policies – numbers from the current index as found by
search, the text of 10.3.2 from the archived version 7.11 **[search]**; the owner reads the current text when submitting):

| Policy | Our answer |
|---|---|
| 10.1 Distinct function, accurate representation | The listing says what the app is, that it needs an Active Directory domain, and that 0.x is a preview not yet piloted on production AD (the README's warning). It never presents the app as a Microsoft product (D29). Screenshots show the real UI with the sample company `contoso.test` (invented people). |
| 10.2.2 No dynamic inclusion of code that changes the described function | The PowerShell window is a described function: it runs **only commands the operator types**, like any shell (PowerShell and Windows Terminal are in the Store themselves). The app never downloads or runs code on its own: ConstrainedLanguage, an allow-list of commands, no modules, script files refused (ADR-0010 `docs/en/adr/0010-powershell-window-embedded-engine.md:177`); the operator's own *trusted mode* (FullLanguage) asks first and says what it allows (`docs/en/POWERSHELL.md:345-352`). Said in the description and in the certification notes. |
| No self-update outside the Store (a 10.2 rule **[verify the number]**) | D18 – none exists. |
| **10.3 Product is Testable** **[search]** | **The main certification risk.** The archived text says a product that needs a server must have that server working for the test, and asks for a working demo account in *Notes for certification*; Microsoft's product-declarations page says an app that cannot connect to a service it needs may fail certification **[search]**. Every feature needs a domain controller, and without one the app shows only the connection window (section 2). We cannot offer a test domain (D31). Decided before the first submission: **Q9**. |
| 10.5 Personal information / privacy policy | The app *accesses* personal data (directory data of people) on behalf of the operator's organization, keeps it in memory only, sends nothing to us, has no telemetry. A privacy policy URL is required for apps that access personal information **[verify]** – D24. |
| Restricted capability `runFullTrust` | The only one; justification text below. Partner Center threads of 2020–2022 report the upload error *"Your developer account isn't authorized to submit apps that use the runFullTrust capability"*, lifted by a Partner Center support request within about a working day **[search; may be outdated]**. Nothing found says a new free individual account may use it at once – the early validation (D30) finds out; if refused, the owner opens a support request (section 9). |

**`runFullTrust` justification** (Submission options → restricted capabilities; English):

> Sternik AD is a WPF desktop application (.NET 10, Win32) for administrators of on-premises Active Directory. It needs full
> trust to connect to domain controllers over LDAP with Kerberos (Windows LDAP and SSPI) using the operator's own or entered
> credentials; to read event logs of servers (MS-EVEN6) and manage computers over WinRM/CIM; to start the Windows tools Remote
> Desktop (mstsc.exe), Computer Management (mmc.exe) and Event Viewer for a chosen computer; to unpack Microsoft's Group
> Policy template installers (msiexec /a) on the operator's request; to automate classic Outlook through COM for messages the
> operator writes; and to host the PowerShell 7 engine for directory commands the operator types. None of this is possible in
> the app container. The app runs without elevation, installs no service or driver, collects no telemetry and never updates
> itself.

**Notes for certification** (English; the date is filled in when submitting):

> <date> – Sternik AD is a console for Active Directory administrators. Every feature needs a domain controller reachable
> from the test computer and a domain account; without them the app shows its "Connect" window and, after a connection
> attempt, a message that no domain controller was found. We cannot offer a public test domain – exposing a domain controller
> to the internet would be unsafe. A recording of the app against our test domain (contoso.test, invented data) shows the main
> features: <URL>. If a reachable test environment is a condition for this kind of app, please tell us what you accept. The
> app has no telemetry; it connects only to the domain controllers and servers the operator chooses, and to the internet only
> on the operator's request: to download browser policy templates (Edge, Chrome, Firefox) and to check the HTTP addresses
> (AIA, CDP, OCSP) named in the forest's certificates, without credentials. The PowerShell window runs only commands typed by
> the operator; the app never downloads or runs code by itself. Source code: https://github.com/DarienRahl/AD_MNG (Apache-2.0).

**D31. No test domain for the reviewers.** A domain controller reachable from Microsoft's test computers means a DC on the
internet or a VPN for strangers – rejected for safety. The alternatives are a recording (the first submission) and, if
certification fails for lack of a test environment, a **demo connection** (M8): the sample company `contoso.test` in memory,
shipped in the program. That is a product change of its own – today the in-memory directory lives in the test library
(`tests/AdMng.Testing`, `FakeDirectorySession`, `FakeDirectoryBuilder.AddSampleCompany()`), and shipping it needs a design
note (what the demo may do, how it can never be mistaken for a real domain, rule 1, the change pipeline on a fake).

**D29. The program must not present itself as Microsoft's snap-in before the first submission.** Today the main and the
connection window are titled "Active Directory Users and Computers" (section 2) – the name of Microsoft's console. In the Store
this reads as passing for a Microsoft product (10.1, and Microsoft's trademark guidelines **[verify]**). The rename makes the
title "Sternik AD"; if the rename stalls, a small change of `App.Title` alone is a **precondition** of the first submission.
The listing screenshots are rendered after it.

**D22. Pricing free, all markets, discoverability after the pilot.** Free (Apache-2.0, the zip is free; a price would also make
the owner a trader under the EU DSA – Q2, Q6). All markets (nothing in the app is market-specific; Partner Center itself leaves
out embargoed markets **[verify]**). Visibility: *public but not discoverable (direct link only)* until the pilot criteria of
GOALS 1.0 are met, then discoverable (**Q3**) **[verify the option's name]**.

**D23. Properties.** Category **Utilities & tools** (Q7; the list is **[verify]** in Partner Center). Privacy policy URL (D24),
website `https://github.com/DarienRahl/AD_MNG`, support `https://github.com/DarienRahl/AD_MNG/issues` (**[verify]** that issues
are open; else the repository URL). Product declarations **[verify the wording]**: *"Windows can include this app's data in
automatic backups to OneDrive"* → **off** (settings hold DNs and LDAP filters, allowed on the local disk by rule 1, not meant for
a cloud backup); *"tested to meet accessibility guidelines"* → off (no formal test); *"depends on non-Microsoft drivers or NT
services"* → off; *install to alternate drives* → leave on. System requirements: x64, keyboard and mouse; nothing else.

**IARC age rating** (answers, **[verify]** the questionnaire's wording): category *utility / productivity*; violence, fear,
sexuality, gambling, language, controlled substances, crude humour → **No**; users interact or communicate → **Yes**;
shares the user's personal information with third parties → **No**; shares location → **No**; digital purchases → **No**;
unrestricted web browsing → **No** (the HTML preview loads no remote content). Expected: the lowest rating (3+ / PEGI 3 /
Everyone). "Users interact" is debatable – the app is not a service where its users meet – but the operator writes e-mails to
people from it, and the answer only adds an interactive-element notice; it never raises the rating. So the cautious answer
stays.

**D24. Privacy policy: a document pair for the Store; the README section stays as it is.**
- The README pair's *Privacy policy* (`README.md:3671-3681`, `README.pl.md:3590-3602`) is part of the *Code signing policy* that
  SignPath Foundation's terms ask for, and opens with their template sentence; it stays **verbatim** – shrinking it could
  break SignPath's conditions **[verify SignPath's terms]**. It gets one link to the new pair.
- New pair `docs/PRYWATNOSC.md` + `docs/en/PRIVACY.md` (`DOC_NAMES` entry in `tools/docs/check_docs.py`, the name list in
  `CLAUDE.md`). Partner Center gets `https://github.com/DarienRahl/AD_MNG/blob/main/docs/en/PRIVACY.md` (one URL per product
  **[verify]**; the English page links the Polish one).
- Content: the README section's text, then what the Store needs on top: who publishes; what the app accesses (directory data
  of people, read live for the operator's organization) and what it keeps (in memory while shown; on disk only the settings of
  rule 1 – listed – and where the Store edition keeps them, from F1/Q8); the two internet connections on request (template
  downloads, *Check HTTP URLs*); no telemetry, no advertising, no account with the publisher; the Store edition: Microsoft's
  own data collection for the Store and updates, and **Windows Error Reporting**: Partner Center can show the publisher crash
  data of Store apps **[verify what and with which consent]**; a memory dump could contain directory data in memory, so the
  publisher does not download crash dumps (Q14) and the organization's WER policy decides what is sent; contact (GitHub issues).

**D25. Name: "Sternik AD" – the program's new name.** The owner chose it for the program and for the Store (section 1). It is
distinctive, avoids "AD Manager" (generic, and close to ManageEngine's *ADManager Plus*), and does not lead with "Active
Directory" (a Microsoft trademark; Microsoft's trademark guidelines allow "… for Active Directory", not a name led by it
**[verify]**). The listing uses only "Sternik AD", never the old name. Whether the name is free is seen only when reserving;
the reservation waits for the rename to be confirmed (section 9 step 2), and alternatives are tried there (Q1). The package
identity's `Name` comes from Partner Center; the executable stays `AdMng.exe`, the alias `AdMng.exe` (D5).

**D26. Listing texts live in the repository**, `packaging/msix/listing/en-us.md` and `pl-pl.md` (field by field, to paste), so
they change with the README in the same commit. The manifest declares `en-us` and `pl-pl`, so Partner Center asks for a listing
in both **[verify]**. Drafts in 5.1 and 5.2.

**D27. Store screenshots: the README pictures, no new screenshot set.** Desktop screenshots must be at least 1366×768
(*settled in M1*: Partner Center's *Screenshots and images* page, *"Desktop 1366 x 768 pixels or larger"*); seven README
pictures are 1440×900 (01, 02, 10, 23, 29, 32, 36 – section 2). The English listing
uses those seven; the Polish listing uses the same seven rendered in Polish by *Run workflow* with *screenshots* and
`screenshots_language: pl` (an artifact, nothing committed; `ci.yml:9-17,205-226`). Both sets are rendered **after** D29 (the
window title). A Store-specific set (more pictures, 1920×1080) waits until a listing needs it.

### 5.1 Listing draft – English (en-us)

- **Name:** Sternik AD (D25). **Short description** (first lines on the page):
  *Sternik AD – a fast, modern console for on-premises Active Directory: users, groups, computers and OUs, bulk editing, the AD
  Recycle Bin, Group Policy, event logs and a PowerShell window. Live LDAP, no directory data on disk.*
- **Description:**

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
  > Open source under the Apache License 2.0: https://github.com/DarienRahl/AD_MNG

  (No sentence sends readers to other downloads: the project page, linked as the website, says where the zip is. Whether a
  listing may point to outside distribution is **[verify]**; leaving it out costs nothing. The name of the watchdog follows the
  rename.)
- **Product features** (≤ 20, ≤ 200 characters each **[search: forum, verify]**):
  1. Fast lists without the 2,000-object limit and search as you type
  2. Bulk editing with a before → after preview, validation, report and undo
  3. Create users, contacts, groups or computers from a spreadsheet
  4. Restore deleted objects and whole OU subtrees from the AD Recycle Bin
  5. Review locked-out, expiring, inactive and privileged accounts
  6. Group Policy: create, link, edit ADMX settings, search all GPOs
  7. Computer inventory and remote actions over WinRM
  8. Find the source of account lockouts across all domain controllers
  9. Read-only AD CS overview with an ESC security review
  10. PowerShell 7 window on the same domain controller and account
  11. E-mails to users from templates (SMTP, Watchdog or classic Outlook)
  12. Kerberos with signing and encryption; no directory data on disk; no telemetry
  13. English and Polish user interface, light and dark theme
- **Search terms** (7 × ≤ 30 characters **[verify]**): `Active Directory`, `LDAP`, `Group Policy`, `user management`,
  `domain administration`, `AD Recycle Bin`, `bulk edit`. No names of other products (Microsoft consoles, competitors) in the
  name, the description or the search terms **[verify the policy wording]**.
- **Screenshots** (D27) with captions: main window (light) *"Domain tree and fast lists"*; main window (dark) *"Dark theme"*;
  Watchdog event details *"Who changed what, and when"*; Group Policy *"Group Policy in the tree"*; administrative templates
  *"Group Policy from the latest ADMX templates"*; lockout source *"Who locks out an account, and from where"*; PKI overview
  *"Certificate Services at a glance"*.
- **Store logos:** 300×300 app tile icon (D6). **Copyright:** *© 2025–2026 AD_MNG contributors* (the holder follows the rename's
  decision about `Company`). **Additional license terms:** *Apache License 2.0 –
  https://github.com/DarienRahl/AD_MNG/blob/main/LICENSE (see also NOTICE)* (left empty, Microsoft's standard application licence
  terms would apply **[verify]**).
- **What's new in this version:** the first paragraph of the release's *English summary* (`docs/releases/vX.Y.Z.md`).

### 5.2 Listing draft – Polish (pl-pl)

- **Nazwa:** Sternik AD. **Krótki opis:** *Sternik AD – szybka, nowoczesna konsola lokalnej usługi Active Directory:
  użytkownicy, grupy, komputery i jednostki organizacyjne, edycja zbiorcza, Kosz AD, zasady grupy, dzienniki zdarzeń i okno
  PowerShell. Dane czytane na żywo z kontrolera, zero danych katalogu na dysku.*
- **Opis:**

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
  > Otwarte oprogramowanie na licencji Apache 2.0: https://github.com/DarienRahl/AD_MNG

- **Funkcje produktu:** 1. Szybkie listy bez limitu 2000 obiektów i wyszukiwanie w trakcie pisania · 2. Edycja zbiorcza z
  podglądem przed → po, walidacją, raportem i cofaniem · 3. Zakładanie użytkowników, kontaktów, grup i komputerów z arkusza ·
  4. Przywracanie usuniętych obiektów i całych poddrzew OU z Kosza AD · 5. Przegląd kont zablokowanych, wygasających,
  nieaktywnych i uprzywilejowanych · 6. Zasady grupy: tworzenie, łączenie, ustawienia ADMX, wyszukiwanie we wszystkich GPO ·
  7. Inwentaryzacja komputerów i zdalne akcje przez WinRM · 8. Źródło blokad kont ze wszystkich kontrolerów domeny ·
  9. Przegląd AD CS tylko do odczytu z przeglądem bezpieczeństwa ESC · 10. Okno PowerShell 7 na tym samym kontrolerze i koncie ·
  11. E-maile do użytkowników z szablonów (SMTP, Watchdog lub klasyczny Outlook) · 12. Kerberos z podpisywaniem i
  szyfrowaniem; zero danych katalogu na dysku; bez telemetrii · 13. Interfejs po polsku i angielsku, motyw jasny i ciemny
- **Słowa kluczowe:** `Active Directory`, `LDAP`, `zasady grupy`, `zarządzanie kontami`, `administrator domeny`, `Kosz AD`,
  `edycja zbiorcza`.
- **Zrzuty ekranu:** te same siedem obrazów w wersji polskiej (D27), podpisy: *Drzewo domeny i szybkie listy*; *Motyw
  ciemny*; *Kto co zmienił i kiedy*; *Zasady grupy w drzewie*; *Zasady grupy z najnowszych szablonów ADMX*; *Kto blokuje
  konto i skąd*; *Usługi certyfikatów w skrócie*.
- **Prawa autorskie:** *© 2025–2026 AD_MNG contributors*. **Dodatkowe postanowienia licencyjne:** *Licencja Apache 2.0 –
  https://github.com/DarienRahl/AD_MNG/blob/main/LICENSE (zob. też NOTICE)*.
- **Co nowego w tej wersji:** pierwszy akapit wstępu notatek wydania (`docs/releases/vX.Y.Z.md`).

## 6. Release process

- **Where it plugs in.** `release.sh` is unchanged: the version stays `VersionPrefix`, and `build-msix.ps1` derives `X.Y.Z.0`.
  `release.yml`: the `plan` output `msix` and the `msix` job (D9); `plan` already rejects malformed tags
  (`release.yml:140-144`); the `release` job attaches `dist/*` as today plus the package when the job ran. `ci.yml`: the `msix`
  job and its artifact (D9). `checks`: `check_msix.py` and its self-test through `release.sh check` (`ci.yml:49`).
- **Release notes.** `notes.py downloads()` adds the `.msix` row under the same condition as the workflow – no suffix and the
  Store identity set – read from `identity.json` **of the release commit**: in the two-step path the notes are rendered at
  *publish* time while the build uses the Prepare commit (`docs/dev/releasing.md:37-46`), so `notes.py` reads the file with
  `git show <marker sha>:packaging/msix/identity.json` when a marker is given, and from the working tree otherwise (the one-step
  path releases the commit that holds the notes). The checksum paragraph names the package; `releasing.md` "six files" becomes
  "seven files" in that case. `NEXT.template.md`, section *Aktualizacja z*: a line for the Store edition (*"Wersja ze sklepu
  Microsoft Store zaktualizuje się sama po certyfikacji – zwykle w ciągu 1–3 dni od wydania"*) – added in M7, once the app is
  live.
- **Ordering.** GitHub release first (as today), Store upload after it. Certification takes hours to about three working days
  (owner's text); in *Submission options* choose *publish automatically after certification* for patches and *manually* when
  the GitHub release notes need a coordinated announcement **[verify the option names]**.
- **No rollback in the Store.** A newer package can only be replaced by a higher version; the existing rule "a release that is
  really wrong gets a new patch version" (`docs/dev/releasing.md:124`) already fits.
- **What stays manual (on purpose):** the Partner Center submission (upload, *What's new*, submit), answering certification
  questions, the listing when features change (paste from `packaging/msix/listing/`), screenshots for releases that change the
  look.
- **Later automation (not now).** Partner Center's submission API, driven by the `msstore` CLI (`msstore publish`) or the
  Store's GitHub Action, needs an Entra ID app registration associated with the Partner Center account, its tenant id, client
  id and a client secret as GitHub secrets **[verify]**; that is a new secret with publishing rights, and the manual upload
  takes a few minutes per release. Revisit after a few releases (**Q13**).

## 7. Units (M1–M8)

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
  schema page of `Identity` says the major part cannot be 0 –, but Microsoft's *App package requirements for MSIX app*
  (Package version numbering) says for Store packages: *"The other sections must be set to an integer between 0 and
  65535 (except for the first section, which cannot be 0)."* So the Store takes no `0.x.y.0`; by Q10's accepted
  answer the first Store submission waits for 1.0.0. `check_msix.py version` and `build-msix.ps1` say so for a 0.x
  version (with the Store identity set, the script writes a warning); CI keeps packing `VersionPrefix` for the install
  test. So D30's early validation refuses a 0.x CI package on its version; whether the same upload also reports
  identity or `runFullTrust` problems is **[verify]**. Section 9 step 5 gives the owner the two ways (upload the 0.x
  package and expect that error, or build a 1.0.0 candidate on Windows), step 2 times the name reservation against the
  planned 1.0.0, and step 7 says the first submission is 1.0.0 at the earliest (D30, Q10).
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
shows at the first upload (section 9 step 5); M6's certification notes name the PowerShell window as the reason. The DPI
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
and the block-map size of updates (Q11).

**M3 – Packaged mode in the app, the probe and the facts F1/F2 (L).** `AppDistribution` (App) + `IAppDistribution`
(Presentation) + DI registration (singleton; `HostTests` list); the About helper (D12) and the problem report field; strings
`Ui.EditionArchive`, `Ui.EditionPackaged`, `ProblemReport.Distribution…` in `Strings.resx` and `Strings.pl.resx`;
`SmokeTest.Packaged.cs` (P1–P6, P8) with `--smoke-appdata`, `--smoke-child`; the install test's seeding, outside checks and
matrix table (D8, D14); D28 (the PowerShell window starts in Documents). Then, from the results: Q8 answered by the owner, the
chosen settings behaviour built and asserted by the install test (O1: nothing to build; O2: the package folder and the one-time
copy in `AppPaths`/`AppHost`, M). Tests: Presentation tests of the About helper and the problem report field with a fake
`IAppDistribution`, `HostTests` (registration), engine test of the initial location, `StartupOptionsTests`, the CI packaged
run. Docs: this note's *as built* with the P3/P4/P8 facts and the matrix; `CLAUDE.md` rule 1 clause for the Store edition (from
the outcome); `docs/en/PILOT.md` + `docs/PILOTAZ.md` a new subsection *Microsoft Store edition* (the next free number – 3.9
today; the card lookup adds rows A18–A21 to 3.1, not a subsection): install from the Store or a test-signed package; the three
local tools with both account kinds; Outlook send with inline images and attachments, Click-to-Run Office; *Update templates*
with the Windows MSI; WebView2 preview; pasting from Word/Outlook; settings with and without the zip edition used before, and
after uninstall – the expectations from F1; the guide pair of the PowerShell window (D28); `NEXT.md` lines (section 8).

**M4 – Shared temp root (S–M; only if P4 shows `%TEMP%` redirected).** `ISharedTempRoot` (or a static on `AppDistribution`),
used by `OutlookTempFiles` and `WindowsPolicyPackageExtractor`; probe P4b. Tests: `AdMng.Outlook.Tests` already construct
`OutlookTempFiles` with a root – add one for the packaged root's stale clean-up; App test of the root selection with a fake
identity; the CI packaged run (P4b visible from outside). Docs: `docs/en/CORRESPONDENCE.md` + `docs/KORESPONDENCJA.md` (where
the temp files of the Store edition lie), `docs/en/POWERSHELL.md` + `docs/POWERSHELL.md` chapter 5 sentence (D15), `CLAUDE.md`
rule 1's Outlook sentence (*"temp files – in the Store edition in the package's TempState folder"*), `NEXT.md` line. If P4 shows
`%TEMP%` visible, M4 is closed with one *as built* sentence and only the PowerShell guide sentence is written.

**M5 – Release integration (M).** `release.yml`: the `plan` output and the `msix` job, the `release` job's `needs`, condition
and download (D9, D10); the zip step uses the shared selection function; `notes.py downloads()` row and checksum sentence with
`identity.json` read from the release commit (section 6); `releasing.md` (*What the workflow does*, *Afterwards* – seven files
when the Store identity is set –, new section *Microsoft Store* with the per-release steps of section 9); README pair *How a
release is made* (one clause: *"and the package for the Microsoft Store"*). Tests: `notes.py` cases for the row's condition
(suffix, null identity, set identity, a marker whose commit has another identity than the working tree); the release path is
checked by `release.sh <version> --dry-run` output and by the first real release (the CI job runs the same scripts on every
push). Docs: as listed, `NEXT.md` line.

**M6 – Store texts and the privacy policy (M, documents only).** `docs/PRYWATNOSC.md` + `docs/en/PRIVACY.md` (D24) with
`check_docs.py` `DOC_NAMES` and the `CLAUDE.md` name list; one link from the README pair's *Privacy policy* (the section itself
unchanged); `packaging/msix/listing/en-us.md` and `pl-pl.md` (5.1, 5.2, the justification and the certification notes).
Tests: `check_docs` (pair, links). Needs the rename's names (D25, D29) and F1's outcome (where the Store edition keeps its
files).

**M7 – Go live (S; after the owner's first approved submission).** README pair *Download and run*: a *Microsoft Store*
paragraph with Microsoft's official badge (the image generated by Microsoft's badge tool and hot-linked, per Microsoft's badge
guidelines **[verify]**; English badge in `README.md`, Polish in `README.pl.md`) placed **after** the zip paragraph (D20), the
Store edition's differences (no Windows Server; where its settings are, from F1/Q8; updates from the Store);
`docs/en/GOALS.md` + `docs/CELE.md` (criterion 3 "an installer next to the zip": the Store edition counts for Windows 10/11
desktops, the signed MSI/MSIX for enterprises stays phase 7), README pair Phase 7 line, `NEXT.template.md` *Aktualizacja z*
line, the "no automatic updates" sentences of both READMEs (D18), `NEXT.md` "Nowe" section.

**M8 – Demo connection (L; only if certification fails for lack of a test environment, Q9).** Its own design note first
(D31), timeboxed by the owner. Not started before a rejection says it is needed.

Order: M1 → M2 → *owner: steps 2–5 of section 9* → M3 → (M4) → M5 → M6 → owner's first submission → M7; M8 only on a
rejection. M1–M3 do not need the owner's Partner Center values; M5's release attaches the Store package only once
`identity.json` is set (D10), so it can merge before. The first submission also waits for D29 (the window title) and for the
rename's listing names.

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
- M7 (*Nowe: Sternik AD w Microsoft Store*): where to find it, what differs from the zip edition (D14, D20), link to the listing.

## 9. Owner checklist (Partner Center)

One-time:
1. **Account.** storedeveloper.microsoft.com → *Get started for free* → *Individual developer*, with a **personal** Microsoft
   account; identity check with a government photo ID and a selfie; the fee is waived for individuals **[search]**. Choose the
   **publisher display name** (public, goes into the manifest – Q6). If asked about **EU DSA trader status**, answer for
   yourself (a free, non-commercial app suggests non-trader; a trader's address and contact become public) **[verify that
   Partner Center asks]**. Can be done now.
2. **Reserve the name – when M2 is green and the rename is confirmed.** *Apps and games → New product → MSIX or PWA app* →
   **Sternik AD** (Q1; try the alternatives there if it is taken). A reserved name that is not used **within three months** is
   released **[search: "Reserve your app's name"]** – write the date down; the first submission (step 7) must come before it.
   Whether an uploaded package in a draft (step 5) counts as use is **[verify]**; plan as if it does not.
   *M2:* the first submission is 1.0.0 at the earliest (Q10, M2's As built), so time the reservation against the planned
   1.0.0: reserve at most three months before it, or reserve now and expect to reserve again if the name lapses first
   (whether a lapsed name is then free for anyone is **[verify]**).
3. **Copy the identity.** *Product management → Product identity*: *Package/Identity/Name*, *Package/Identity/Publisher*,
   *Package/Properties/PublisherDisplayName*, *Package Family Name (PFN)*, *Store ID* → into `packaging/msix/identity.json` (a
   commit, or send them and it is committed for you). They are public values; `release.sh check` verifies them.
4. **Wait for the CI run** of that commit: its `msix` job builds the package with the Store identity (artifact
   `AdMng-win-x64-msix` on the run's page).
5. **Validate the package early (D30).** In the product: *Start your submission* → *Packages* → upload the `.msix` from
   step 4 → read the result: accepted, or the error (identity, version 0.x, `runFullTrust`). **Do not submit.** Then
   delete the draft submission. *M2:* the version error is now expected – the Store takes no package whose first part is
   0, and the CI package carries `VersionPrefix` (today 0.17.0.0; Q10, M2's As built). Whether the same upload also
   reports identity or `runFullTrust` problems is **[verify]**. To validate those before 1.0.0, build a candidate on
   Windows instead – the release zip unpacked, then `tools/packaging/build-msix.ps1 -ProgramFolder <folder> -Version
   1.0.0` with the identity of step 3 committed – and upload that; whether the deleted draft then keeps 1.0.0 from the
   first submission is **[verify]** (D30). If the error says the account is not authorized for `runFullTrust`: open a
   support request in Partner Center (*Help + support*), quoting the justification text of section 5, and repeat step 5
   when it is lifted.
6. **Properties, age rating, pricing** – answers in section 5 (D22, D23, IARC) – can be filled in the draft any time.
7. **First submission** – after the first release with the Store package (M5 + identity), after D29 and the rename, and
   before the reservation's three months run out (*M2:* that release is 1.0.0 at the earliest, Q10): download
   `AdMng-X.Y.Z-win-x64.msix` from the GitHub release and check its line in `SHA256SUMS.txt`; *Start your submission* →
   *Pricing and availability* (free, all markets, direct link only – Q3), *Properties*, *Age ratings*, *Packages*
   (upload the `.msix`; device family Desktop), *Store listings* (English and Polish: paste from
   `packaging/msix/listing/`, screenshots of D27, logo from `packaging/msix/listing/`), *Submission options* (the
   `runFullTrust` justification and the certification notes with today's date and the recording's link) → *Submit to the
   Store*. Answer certification questions in Partner Center. If certification fails for lack of a test environment: Q9.

Every release:

8. After the GitHub release: open the app → *Update* (new submission) → *Packages*: upload the new `.msix` (remove the old one
   if Partner Center keeps it **[verify]**) → *Store listings*: *What's new* (5.1/5.2) → submit. Users get it automatically after
   certification.

## 10. Open questions (with recommendations)

The owner accepted every recommendation below. Q8 is decided after M3's measurement; Q16 means: the build-tools package
only as a build tool with a pinned version, fetched by the script and only if the runner lacks a tool (M2's first run
finds out).

| # | Question | Recommendation |
|---|---|---|
| Q1 | The Store name | **"Sternik AD"**, the program's new name (D25). Reserve it only once the rename is confirmed; if it is taken, "Sternik AD for Active Directory" or "Sternik – AD console" – never a name that starts with "Active Directory" and never "AD Manager". |
| Q2 | Free or paid | **Free.** The zip and the source are free; a price would add tax and DSA trader duties for little gain. |
| Q3 | Markets and visibility | **All markets; "direct link only" until the pilot of GOALS 1.0 is done**, then discoverable. Pilot users get the link. |
| Q4 | Where the privacy policy lives | **A new doc pair `docs/en/PRIVACY.md` / `docs/PRYWATNOSC.md`, linked on `main`** (D24); the README's privacy section stays word for word because of SignPath. |
| Q5 | Keep the zip | **Yes, first and unchanged** (D20): Windows Server, LTSC, blocked Store, no-install use, SignPath. |
| Q6 | Account type, publisher display name, DSA | **Individual account** (free). Publisher display name: the project's name as in `Company` (`Directory.Build.props:13`, today "AD_MNG"); if the rename changes `Company`, use the new one – decide both together, before step 3 of section 9, because the manifest carries it. DSA status is your own legal call – non-trader is plausible for a free app. |
| Q7 | Category | **Utilities & tools**; *Developer tools* or *Business* if the list in Partner Center fits better. |
| Q8 | Where the Store edition keeps its settings | **Decide after M3's measurement (F1).** If the measurement shows a split (O2): the Store edition keeps its own settings folder and takes over the zip edition's settings once at its first start (recommended). If it shows a consistent behaviour (O1): the same design is still recommended for predictability, but keeping Windows' default is acceptable. Shared settings through a special capability only if pilot users on roaming profiles lose settings. |
| Q9 | Reviewers cannot test without a domain (policy 10.3) | **Decide before the first submission.** Recommended: submit with the certification notes and a recording, **accepting that one rejection round may follow**; if it does, build the demo connection (M8, own design note, a time limit you set) and resubmit. Not recommended: building the demo first (a large product change for a risk that may not materialize) or giving reviewers a real domain (unsafe). |
| Q10 | When to submit the first time, and 0.x versions | **The first release after M5 with the identity set (e.g. 0.18.0 or later), as a preview with a direct link.** The early validation (section 9 step 5) shows whether `0.x.y.0` is accepted; if not, wait for 1.0.0 rather than invent a mapping that would break later. *Settled in M2: Microsoft's package requirements refuse a first part 0, so the first submission waits for 1.0.0 (M2's As built).* |
| Q11 | Single file vs folder publish inside the package | **Single file now** (D2). After three Store updates, compare the download sizes Partner Center/Delivery Optimization report; a folder layout needs its own engine review (ADR-0010). |
| Q12 | ARM64 | **x64 only**; Windows 11 on ARM runs it emulated. An arm64 publish + `.msixbundle` later if users ask. |
| Q13 | Automating Store submissions | **Not now** (section 6): an Entra app and a publishing secret for a few minutes saved per release. |
| Q14 | Crash data in Partner Center | **Never download crash dumps (CABs) from Partner Center**, and say so in the privacy policy: a dump can hold directory data from memory (rule 1). Ship no symbols (D7). |
| Q15 | The PowerShell window's starting folder | **Documents, in both editions** (D28): a relative export path then lands in Documents; today it lands beside the program or wherever a console started it, and in the Store edition it would fail. |
| Q16 | If the runner lacks the packaging tools: use Microsoft's build-tools package (not open source, not shipped)? | **Yes, as a build tool only** – downloaded by the script with a fixed version and checksum, nothing of it in any file we publish (D1). Only asked if M2's first run finds a tool missing. |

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

## 13. Sources

- Repository files: as referenced in each decision; CI logs of the Windows job of 2026-12-01 (runner image, build, publish
  size).
- Microsoft documentation relied on from memory (learn.microsoft.com not reachable from the session; check each when building):
  "App manifest schema" (`Identity`, `TargetDeviceFamily`, `uap:VisualElements`, `uap3:AppExecutionAlias`,
  `desktop:ExecutionAlias`, `rescap:Capability`), "App capability declarations" (restricted capabilities), "Create an app
  package with the MakeAppx.exe tool", "Create PRI files with MakePri.exe", "Create a certificate for package signing", "Sign
  an app package using SignTool", "App icons and logos", "Package version numbering", "Create app Store listings", "App
  screenshots, images and trailers", "Age ratings", "Windows App Certification Kit", `IApplicationActivationManager`,
  Microsoft trademark guidelines, the Microsoft Store badge guidelines.
- Cross-checked by web search (summaries, not full pages):
  [Behind the scenes of packaged desktop apps](https://learn.microsoft.com/tr-tr/windows/msix/desktop/desktop-to-uwp-behind-the-scenes),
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
