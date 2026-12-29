# Track V – Interface renewal (look, motion, icons) – design note

Status: **proposal for the owner** (2026-11-10), of which stages V1 and V2 are built since, and the settings part of V5
ahead of V3 and V4 (V5a, designed in [v5-settings.md](v5-settings.md)) – their as-built records are in section 8 and win
where they differ from the plan; V3, V4, the rest of V5, V6 and V7 are not implemented. It plans a renewal of the AD
Manager interface so that the look partly, and the ease of use strongly, match the reference the owner named: *Harden
System Security* and *AppControl Manager* (WinUI 3) – "it is about the animations and so on" – with a new icon set.

Sources and how to read the numbers:

- **The study** = the static reading of the reference repository done for this plan (about 640 lines, kept outside the
  repository; cited here as "study §n" with the reference's own file paths: `ACM/` = AppControl Manager, `HSS/` =
  Harden System Security, `CC/` = their shared code). Nothing of the reference was built or run, so what is said about
  how it *feels* is inferred from its XAML and C#.
- **Our tree** = this repository at commit `9f74ca3` (release 0.15.0 plus tidy-ups), counted with `wc`/`grep` on the
  sources (build output excluded).
- **The SDK** = the WPF runtime pack 10.0.12 in the NuGet cache of the build machine (`PresentationFramework.dll`,
  `PresentationFramework.Fluent.dll`), inspected by decompiling and by reading its theme dictionaries.
- Sizes and durations marked **(ours)** are proposals of this note; everything else carries its source.
- No Windows machine was available: nothing below was seen on a screen. What that leaves open is listed in
  [Not established](#not-established).

## Baseline: what we have today

| Fact | Value | Where |
|---|---|---|
| XAML of the WPF app | 86 files, 31,607 lines (39 windows, 42 user controls, 4 dictionaries, `App.xaml`) | `src/AdMng.App` |
| Code-behind | 82 files, 6,631 lines | `src/AdMng.App/**/*.xaml.cs` |
| Other App code (services, behaviours, converters, smoke test) | 81 files, 11,751 lines | `src/AdMng.App` |
| Largest views | `PropertiesWindow.xaml` 2,340 · `CorrespondenceWindow.xaml` 1,742 · `MainWindow.xaml` 1,506 (+744 code-behind) · `BatchEditorWindow.xaml` 1,505 · `AccountReviewWindow.xaml` 1,116 · `SettingsWindow.xaml` 1,037 | `src/AdMng.App/Views`, `Correspondence` |
| Presentation layer (no WPF reference, `net10.0`) | 498 files, 122,036 lines; of these 208 `*ViewModel*` files with 72,197 lines | `src/AdMng.Presentation` |
| View-model tests | 2,077 test methods | `tests/AdMng.Presentation.Tests` |
| UI tests | 70 files, 16,068 lines, 312 test methods; 43 of them in 10 `ScreenshotTests*` files; 12 README pictures | `tests/AdMng.App.UiTests`, `docs/assets/screenshots` |
| How UI tests find elements | in process on one STA thread (`Infrastructure/WpfTestHost.cs`); generated `x:Name` fields (`InternalsVisibleTo`), `Descendants<T>()` (189 uses) with `.Name ==` (107 uses); one `AutomationId` in the whole app | same |
| Names and descriptions in XAML | 1,954 `x:Name`, 1,006 `AutomationProperties.Name`, 491 `ToolTip` attributes | `src/AdMng.App` |
| UI strings | 8,042 keys, English and Polish | `src/AdMng.Presentation/Resources/Strings*.resx` |
| Styles | 39 resource keys `Ad.*` (styles, converters, templates) in `Themes/Controls.xaml`, 12 keys in `Themes/Watchdog.xaml`; banners `Ad.ErrorBar` 47 uses in 34 files, `Ad.WarningBar` 59 in 41; `Ad.Card` 66 in 38 | `src/AdMng.App/Themes` |
| Colours | 0 literal hex colours in XAML – all brushes come from Fluent keys | `src/AdMng.App` |
| Literal sizes | over 100 literal `FontSize` attributes (10, 11, 12, 13, 15 …), 16 literal `CornerRadius` (2, 3, 4, 6, 9) | `src/AdMng.App` |
| Lists | 91 `GridView` lists in 43 files, 2 `DataGrid`; `ProgressBar` 66 uses in 43 files | `src/AdMng.App` |
| Motion | no `Storyboard`, animation or `VisualStateManager` of our own anywhere; no read of `SystemParameters.ClientAreaAnimation` or `HighContrast` | `src/AdMng.App` |
| Icons | Segoe Fluent Icons glyphs (`Controls/Glyphs.cs`, about 60 glyphs), drawn for objects by `Controls/ObjectIconView.cs` with disabled/locked badges | `src/AdMng.App/Controls` |
| Shell | menu bar (5 menus, 131 `MenuItem`s), toolbar with address and search box, tree, document tabs, details pane, status bar with activity popup, toasts, Ctrl+K palette (about 60 registered commands, 93 command ids in XAML) | `Views/MainWindow.xaml`, `Presentation/Shell` |
| Packages of the App | `Microsoft.Extensions.Hosting`, `CommunityToolkit.Mvvm`, `Microsoft.Web.WebView2` | `src/AdMng.App/AdMng.App.csproj` |
| Shipping form | `AdMng-<version>-win-x64.zip`: one self-contained single-file `AdMng.exe` plus a few native libraries; not signed yet | `README.md`, *Download and run* |
| Supported systems | Windows 10 22H2, Windows 11, Windows Server 2019 and newer | `README.md`, *Download and run* |

What the installed WPF Fluent theme offers (SDK, verified):

- `ThemeMode` (`None`/`Light`/`Dark`/`System`) is still marked `[Experimental("WPF0001")]`; only
  `Services/ThemeService.cs` uses it.
- **Backdrop.** The internal `WindowBackdropManager` gives every themed window the Mica backdrop
  (`DWMSBT_MAINWINDOW`) when the OS is Windows 11 22H2 or newer, the window does not use `AllowsTransparency` and the
  app-context switch `DisableFluentThemeWindowBackdrop` is off; under High Contrast it removes the backdrop. There is
  **no public API** to choose another kind. Windows 10 22H2 and Windows Server 2019/2022 are below that build, so
  they get the plain theme background (`ApplicationBackgroundBrush`, `#FAFAFA` light / `#202020` dark).
- **High Contrast** has its own dictionary (`Themes/Fluent.HC.xaml`) with the same 616 colour keys as light and dark,
  loaded whenever `SystemParameters.HighContrast` is true.
- **Resources we can build on:** 20 `Card*`, 16 `Layer*`, 24 `Accent*`, 25 `SystemFill*` (success, caution, critical,
  attention with background variants), 45 `Text*`, 55 `Control*` keys; `ControlCornerRadius` 4, `OverlayCornerRadius`
  and `PopupCornerRadius` 8; text styles Caption 12, Body 14, BodyStrong 14, Subtitle 20, Title 28, TitleLarge 40,
  Display 68; `AccentButtonStyle`; icon font `Segoe Fluent Icons, Segoe MDL2 Assets`; text box minimum height 32,
  list row minimum height 40, button padding `11,5,11,6`.
- **Styled controls (59 dictionaries):** Button, Calendar, CheckBox, ComboBox, ContextMenu, DataGrid, DatePicker,
  Expander, Frame, GridSplitter, GridView, GroupBox, Hyperlink, Label, ListBox, ListView, Menu, PasswordBox,
  ProgressBar, RadioButton, RichTextBox, ScrollBar, Slider, StatusBar, TabControl, TextBox, ToggleButton, ToolBar,
  ToolTip, TreeView, Window and their parts.
- **Not there** (no control class and no style): NavigationView, InfoBar, InfoBadge, TeachingTip, BreadcrumbBar,
  AnimatedIcon, ContentDialog, AutoSuggestBox, ToggleSwitch, ProgressRing, a title-bar control, settings cards, and
  the WinUI theme transitions (entrance, reposition, add/delete).
- **Motion already in the theme:** storyboards in 14 control styles (Expander, ComboBox, ScrollBar, Calendar,
  TreeViewItem, ProgressBar and others); the usual durations are 167 ms, 160 ms, 100 ms and 250 ms; the Expander
  uses the key splines `0,0,0,1` and `1,1,0,1` – the same curves the reference uses for its expander. Button,
  list item, text box, check box and window styles contain no storyboard.
- **System settings WPF exposes:** `SystemParameters.ClientAreaAnimation`, `MinimizeAnimation`, `MenuAnimation`,
  `UIEffects`, `HighContrast`, `IsRemoteSession`, `IsSlowMachine`, `PowerLineStatus`.

## 1. Goals and measures

What gets easier for an administrator, each with the sign by which we will know:

| # | Goal | Measurable sign |
|---|---|---|
| G1 | Find any function by name instead of by menu | Ctrl+K, a few letters, Enter reaches every command, page and settings section: a test enumerates the command registry, the document types and the settings sections and finds each in the search index |
| G2 | Always know whether it worked | every document page and tool window has exactly one status line, in the same place (a XAML source test counts them); no operation started through the common helper ends without a status (view-model test) |
| G3 | Nothing looks frozen, everything long can be stopped | an operation shows "in progress" within 200 ms and, when it lasts longer than 1 s, can be cancelled from the button that started it; every such operation has a UI test "cancel returns control" |
| G4 | Recognise kind and state at a glance | every `ObjectIcon` value has a colour icon and a glyph fallback (test over the enum); a state is never carried by colour alone: badge plus text |
| G5 | Every page explains itself | every document type has a one-sentence description and a guide link in both languages; the link checker resolves each target in `docs/` and `docs/en/` |
| G6 | One look | no literal colour (already 0), `FontSize`, `CornerRadius` or `Duration` outside `Themes/` (today over 100 + 16 + 0); a XAML source test enforces it |
| G7 | Motion that explains and never delays | every animation is in the catalogue of section 5, takes its timing from tokens, and is off under the system setting; routine motion is at most about 300 ms |

What must not get worse:

- **Speed with thousands of rows.** Budgets in section 7; the baseline is measured before V1 changes anything.
- **Keyboard work.** Every gesture of today keeps working (a test compares the gesture list of the command
  registry before and after each stage); the menu access keys stay until the owner decides otherwise (question 3).
- **Tests.** The 312 UI tests and 2,077 view-model tests stay green; `x:Name`s are kept; a test is changed only
  when the element it looked at was replaced, never deleted without a successor; binding errors stay at zero.
- **The rules of `CLAUDE.md`.** In particular rule 1: the search index, the home page and "recent" lists hold
  nothing but what the settings may hold today (names, DNs and filters of saved views); status texts go to the
  diagnostic log only as value-free templates.
- **Delivery.** Still one self-contained `AdMng.exe` in a zip, no installer needed, no new native dependency.
- **Accessibility.** The count of automation names does not drop; High Contrast keeps working.

## 2. What we take from the reference

The study's main finding: the good feel comes mostly from **consistency** – every page has the same skeleton, every
command the same shape, every list the same model – and only then from motion, which is mostly stock WinUI (study,
summary 1–6). That half is independent of the UI technology and is where most of this plan's effort goes.

| Pattern (evidence in the reference) | What it gives the user | Our equivalent | Stage |
|---|---|---|---|
| Page skeleton: status line, toolbar card, content (`HSS/Pages/Protects/UAC.xaml:9-26`; `InfoBarV2` 221 mentions) | after two pages you know where to look | `StatusLine`, `ToolbarCard`, content – in this order on every `IShellDocument` page and tool window | V2, V3 |
| One status line with four severities; "in progress" not closable; every message also logged (`CC/Others/InfoBarSettings.cs:33-131`) | "did it work" is answered in one place and can be found again | `PageStatus` in Presentation; the control replaces `Ad.ErrorBar`/`Ad.WarningBar` (106 uses in 54 files); copy to the in-memory session log, value-free template to the diagnostic log | V2 |
| One command shape: disable, say what happens, run, result, re-enable (`HSS/ViewModels/MainWindowVM.cs:1103-1131`; one flag bound 392 times) | nothing can be double-clicked, nothing looks frozen | `OperationScope` helper in Presentation on top of today's activities | V2 |
| Cancellable button: Start, Cancel, Cancelling (`ACM/CustomUIElements/AnimatedCancellableButton.cs:895-916`); closing asks only while work is registered (`CC/TaskTracking.cs:27-50`) | stop where you started; no accidental exit | `ActionButton` with three states and a 150 ms content swap, no glow; the close question uses the existing activity list | V2 |
| Standard list toolbar: filter while typing, Total/Displayed, column chooser, export, selection menu (`HSS/CustomUIElements/MUnitListViewControl.xaml:198-512`; `ACM/CustomUIElements/ColumnSelector.xaml`) | every list behaves the same | `ListToolbar` over our `GridView` lists (91 in 43 files); reuses `ColumnChooserWindow` and the existing export | V3 |
| Copy everywhere (`ACM/Pages/Simulation.xaml:423-470`; Ctrl+C declared 22 times) | DNs and names go into tickets | already built (`docs/dev/phase1-copy.md`); V3 only audits new pages | V3 |
| Self-describing pages: description and "Guide" link (`CC/UI/IPageHeaderProvider.cs`; `ACM/MainWindow.xaml:1259-1319`) | the manual is one click away, at the right chapter | `PageHeader` with a description and a guide link per document, links per language like `Readiness.Doc.*` | V3 |
| Title-bar search with key caps, at most 8 results, navigate and highlight for 2 s (`ACM/MainWindow.xaml:244-343`; `ACM/WindowComponents/SearchPageCatalog.cs`; `MUnitListViewControl.xaml.cs:1100-1210`) | functions are found by name | the Ctrl+K palette and the object search merged into one box in the title bar; 2 s highlight of the target | V4 |
| Tall title bar, 48 px, with back, icon, title, search, actions (`ACM/MainWindow.xaml:185-211`; `ACM/MainWindow.xaml.cs:169-179`) | global actions always in the same place; one row saved | title bar on `WindowChrome`, with a plain row under the system title bar as fallback | V4 |
| Navigation pane with groups, footer and compact mode (`ACM/MainWindow.xaml:138-170`, `:492-553`; `HSS/MainWindow.xaml:459-648`) | the areas of the program are visible | an area strip next to the tree, or a pane – see 6.2, open question 2 | V4 |
| Home page that answers "what is the state" without a click (`HSS/Pages/Home.xaml:18-77`, `:278-1210`) | orientation right after start | a Home document per connection window | V4 |
| Settings as cards and expanders, the whole card is the target (`ACM/CustomUIElements/SettingsControl/SettingsCard.xaml`; `SettingsCardV2.cs:30-80`) | settings can be scanned; large targets | card style on the Fluent `Expander` plus click forwarding | V5 |
| One dialog style: safe default button, text states the consequence (`ACM/CustomUIElements/ContentDialogV2.cs:46-103`; `ACM/MainWindow.xaml.cs:2363-2375`) | fewer destructive mistakes | one style for `MessageDialogWindow` and the confirmations of `DialogService` | V5 |
| Teaching tips, rare (5), next to the control (`ACM/MainWindow.xaml:413-422`) | a control is explained where it is | `Popup`-based tip, each shown once | V5 |
| Status pills: colour, word, tooltip (`HSS/CustomUIElements/StatusIndicatorV2.cs:31-60`) | state readable without colour vision | `StatusPill` with the word always visible; badges on object icons | V2 |
| Entrance motion and 83 ms hover feedback (`HSS/App.xaml:87-103`; `SettingsCard.xaml`) | changes read as movement, controls feel alive | attached `Motion.*` behaviours and visual states in the `Ad.*` styles | V1 |
| Mica, light/dark/system, cards with 8 px corners and a 1 px stroke (`ACM/ViewModels/MainWindowVM-Shared.cs:108`; `HSS/App.xaml:55-62`) | the Windows 11 look | the Fluent theme's own backdrop, card tokens over `Ad.Card` | V1 |
| Icon system with a style setting; the reference's default is monochrome (`CC/AppSettings/Main.cs:268-278`; `HSS/ViewModels/MainWindowVM.cs:604-912`) | consistent icons, decoration is a choice | our own colour set (`Icon.*`) with glyph fallback and a setting | V1 |
| Shimmer placeholders and taskbar progress (`CC/ToolKits/Shimmer.cs:51`; `CC/Taskbar/TaskBarProgress.cs:28`) | "loading" differs from "empty" | `Skeleton` rows, `TaskbarItemInfo` | V2 |
| Tooltips as sentences, accessible names, access keys (434 tooltip and 422 automation strings in the HSS resources) | faster by keyboard, usable with a screen reader | a sweep over our 491 tooltips and 1,006 automation names | V3, V7 |
| Window remembers size and panes; breakpoints at 400/950/1300 px (`ACM/WindowComponents/NavigationService.cs:430-465`; `ACM/MainWindow.xaml:138-170`) | the program opens the way it was left | breakpoints 1000 and 1300 px (ours), layout kept in the settings as today | V4 |
| First-run "what is new" sheet (`ACM/CustomUIElements/FeatureHighlightsCarouselDialog.xaml.cs`) | new functions get noticed | a plain "What's new" card on Home that opens the release notes | V5 |

What we deliberately do not take, and why (study, *Things not to adopt*):

- **Any artwork** – icons, animation files, generated icon classes, pictures. They are Icons8 material licensed to that
  repository only (its `README.md:655-656`). Everything we draw is our own (`docs/assets/icons/`).
- **Decoration with per-frame rendering** – rainbow window border, title-bar animals, shader, glitch title, animated
  background, pointer spotlight. An admin tool runs over RDP and on jump hosts; this costs CPU and says nothing.
- **Six backdrop kinds with sliders and a background picture.** Three of them force the dark theme because light
  breaks. We offer the theme and at most "Mica where available / solid".
- **Animated icons as a default, and Lottie at all.** Even the reference defaults to monochrome; WPF has no
  `AnimatedIcon`, and a Lottie player would bring SkiaSharp as a new native dependency (see 3.5).
- **Card lists for object data.** A card takes the room of four or five table rows. Cards are for settings, tasks and
  overviews; directory objects stay in dense virtualized tables.
- **The hand-built table** (header buttons and 307 splitters) – it exists because WinUI 3 has no DataGrid; WPF lists
  already sort, resize and reorder.
- **The size of the reference's custom controls** (1,891 + 1,233 + 1,533 lines for status line, button and dialog).
  Most of it handles WinUI page unloading. We port the behaviour, not the code.
- **Showy routine motion** – 600–1000 ms tile animations, 800 ms "fly to" effects, staggered list entrances on every
  refresh, 400–450 ms disappearing. Fine on a page seen once, tiring on a screen used a hundred times a day.
- **Navigation sounds, web previews on hover, minimize to tray, a re-implemented caption menu.** No value for our
  users; the hover preview would load external pages from an admin workstation.
- **Hard-coded colours and unlocalized strings** – the reference has both; our conventions already forbid them.
- **The platform choices** – Windows 11 24H2 minimum, MSIX only, Native AOT, a preview SDK. They are the author's
  preferences, not needed for the look, and too narrow for admin workstations and servers.
- **An update check.** A program that phones home from an admin workstation needs its own decision; not in this track.

## 3. Technology decision (the owner's decision)

**Decided by the owner on 2026-11-10: option A1** – the WPF app is evolved in place with our own small controls. The
comparison below is kept as the record of why.

ADR-0001 chose WPF on .NET 10 with the built-in Fluent theme and rejected WinUI 3 for the lack of a mature DataGrid and
for its deployment. The reference is a WinUI 3 application, so the question is asked again here, fairly.

### 3.1 The options

- **A – evolve the WPF app in place.** Keep the views; add tokens, motion and the missing controls step by step.
  - **A1 – our own small controls** for what WPF lacks (status line, action button, page header, title bar, area
    strip, teaching tip, settings card).
  - **A2 – a vetted library.** The candidate is **WPF-UI** (NuGet `WPF-UI` 4.3.0, published 2026-05-04, licence
    expression MIT, targets `net10.0-windows7.0`, depends only on `WPF-UI.Abstractions`, MIT; `Wpf.Ui.dll` is
    6.5 MB). Its public API has NavigationView, InfoBar, BreadcrumbBar, TitleBar, Snackbar, ContentDialog,
    CardControl, CardExpander, AutoSuggestBox, ProgressRing, ToggleSwitch, FluentWindow and backdrop kinds
    None/Auto/Mica/Acrylic/Tabbed; it has **no** TeachingTip, InfoBadge or AnimatedIcon. It is a second theme system:
    its own theme manager (`ApplicationThemeManager`), its own window class, its own subclasses of `ListView`,
    `GridView`, `DataGrid`, `Button`, `MenuItem`, and embedded icon fonts.
- **B – a new WinUI 3 shell over the existing Presentation layer.** The view models (122,036 lines, no WPF types)
  stay; all views, App services and UI tests are written again on the Windows App SDK.
- **C – others worth naming.** *C1, hybrid:* host single WinUI controls in the WPF window (XAML Islands). It brings
  the Windows App SDK runtime and licence of B and the airspace limits of hosted content, for a few controls; not
  evaluated further. *C2, Avalonia* with a Fluent control library: a full rewrite of the views like B, on a
  framework ADR-0001 already set aside, to gain cross-platform support we do not need; not evaluated further.

### 3.2 Comparison

| Criterion | A1 – WPF, own controls | A2 – WPF with WPF-UI | B – WinUI 3 shell |
|---|---|---|---|
| Fidelity of the look | high for surfaces and type: the Fluent theme uses the same resource names (cards, layers, accent, text ramp); Mica on Windows 11 22H2+ comes from the theme | higher out of the box for navigation pane, title bar and dialogs | full – the same framework as the reference |
| Fidelity of the motion | medium: about a dozen animations built by hand (section 5); no reflow transitions, no connected animation, no animated icons | medium: the same, minus what its controls animate themselves (not inspected) | full: entrance and reposition transitions are one line each (study §3) |
| Ease of use (the larger half) | the same in all three: status line, command shape, list toolbar, search, page headers are design and view-model work | the same | the same |
| Effort | sum of the stages of section 8: about 15–26 weeks of one developer, in seven shippable steps; first visible gain after 1–2 weeks | saves building pane, title bar, status line and dialog (roughly 3–5 weeks), costs a migration: either all 86 XAML files move to its theme and controls, or two theme systems coexist | about 66,000 lines to write again before the first release – 31,607 XAML, 6,631 code-behind, 11,751 App code, 16,068 UI tests – plus the same design work as A; no shippable intermediate step |
| Risk | low to medium; highest in the title bar (`WindowChrome`, snap layouts, RDP) and in list performance with colour icons | medium to high: coexistence with `Application.ThemeMode` and with our 39 `Ad.*` styles based on Fluent styles is unverified; one maintainer organisation | high: no in-box DataGrid (the reference hand-builds its tables), implicit data templates and style triggers, which our XAML relies on, are not part of WinUI 3 (general knowledge, not checked here), the rich message editor rests on WPF `FlowDocument`; features stop or are built twice meanwhile |
| Tests and screenshots | kept: same harness, same names; screenshots re-rendered per stage | kept in principle; every test that names a replaced control type changes | all 312 UI tests and 43 screenshot tests rewritten on a different harness; the 2,077 view-model tests stay |
| Distribution | unchanged: one self-contained exe in a zip; Windows 10 22H2, 11, Server 2019+ | unchanged, about 6.5 MB larger | Windows App SDK inside the package (`Microsoft.WindowsAppSDK.Runtime` 2.6.5 is a 172 MB NuGet package; how much of it an x64 self-contained app carries was not measured); single-file publishing and Windows Server support not established |
| Accessibility | WPF UI Automation as today; our controls need peers and High Contrast themselves | depends on the library's peers (not inspected) | mature in-box controls |
| Licences | nothing new | MIT, compatible; the licence of the embedded icon fonts must be checked | `Microsoft.WindowsAppSDK` 2.6.5 ships under "Microsoft Software License Terms – Microsoft Windows App SDK" (licence file, not an OSI expression): this conflicts with our rule that new dependencies need an OSI-approved licence, and SignPath Foundation requires every component to be open source |

### 3.3 Recommendation

**A1 – evolve the WPF app in place with our own small controls.** Reasons:

1. Most of what makes the reference pleasant is consistency (study, summary), and that half costs the same in every
   technology; A delivers it in steps, the first after one or two weeks, while features continue.
2. The Fluent theme already gives the reference's surfaces: the same card, layer and accent resources, the same
   expander curves, Mica on Windows 11 22H2 and newer. What is missing is a handful of controls of modest size.
3. B would rewrite about 66,000 lines and all UI tests before the first user-visible gain, would lose the list
   controls ADR-0001 chose WPF for, and brings a dependency whose licence our own rules do not admit as written.
4. A2 would save a few weeks of control building and pay for them with a second theme system across 31,607 lines of
   XAML. It stays an option for **one** control: if the owner chooses the full navigation pane (6.2, N1), a
   two-day spike decides between building it and taking WPF-UI's.

What we give up with A1, plainly: the motion will be close, not identical. Reflow transitions of toolbars, connected
animations and animated icons are not planned.

**Evidence that would change the recommendation:**

- the owner requires the reference's motion exactly (reflow, connected animations, animated icons), not "close";
- the V1 spike shows that WPF cannot hold the budgets of section 7 with colour icons and entrance motion, or that
  the custom title bar cannot be made reliable on the supported systems;
- Microsoft withdraws or freezes the WPF Fluent theme (`ThemeMode` is still experimental in 10.0.12);
- the supported systems shrink to Windows 11 and the licence question of the Windows App SDK is settled with SignPath.

### 3.4 What option A must avoid so that B stays possible

- **No WPF types in Presentation** (already the rule). Every new concept – page status, operation scope, page
  header, navigation areas, search index, teaching tips, motion and icon preferences, home page – is a plain view
  model or service there, with tests on Linux. Under B only its view would be new.
- **No logic in code-behind, converters or behaviours** beyond presentation. `MainWindow.xaml.cs` (744 lines) should
  shrink, not grow.
- **Tokens named after the Fluent resource keys** WinUI also has (`CardBackgroundFillColorDefault…`,
  `ControlCornerRadius`), so a WinUI dictionary could supply them.
- **Icons keep SVG as the source of truth** (`docs/assets/icons/`); the XAML is generated and could be generated for
  another framework.
- **Navigation stays a model**: `IShellDocument`, the command registry and the area list live in Presentation; the
  shell only draws them.
- **No dependency of view models on WPF-only services** (`ICollectionView`, `CommandManager`, routed commands).

### 3.5 Other packages considered

- `Microsoft.Xaml.Behaviors.Wpf` 1.1.161 (MIT, targets `net10.0-windows7.0`): not needed – the app already has its
  own attached behaviours (`src/AdMng.App/Behaviors`).
- `LottieSharp` 2.4.3 (MIT) for animated icons: depends on `SkiaSharp.Skottie` and `SkiaSharp.Views.WPF` 2.88.9,
  targets `net8.0-windows7.0`; a native rendering library for decoration. Not planned.
- `iNKORE.UI.WPF.Modern` 0.11.0 (no licence expression in the package, only a licence URL; targets .NET 6) and
  `ModernWpfUI` 0.9.6 (MIT, newest target .NET 5): not considered further.

## 4. Design language

### 4.1 Colour and surface tokens

One dictionary, `Themes/Tokens.xaml` (new), holds semantic aliases; views use only the aliases. Each alias points at a
Fluent key, so light, dark and High Contrast follow from the theme's three dictionaries without code of ours.

| Token (ours) | Fluent key behind it | Use |
|---|---|---|
| `Ad.Surface.Window` | window backdrop, else `ApplicationBackgroundBrush` | the window behind everything |
| `Ad.Surface.Layer` | `LayerFillColorDefaultBrush` | tree column, details pane, document area |
| `Ad.Surface.Card` / `Ad.Stroke.Card` | `CardBackgroundFillColorDefaultBrush` / `CardStrokeColorDefaultBrush` | toolbar card, settings card, home card |
| `Ad.Stroke.Divider` | `DividerStrokeColorDefaultBrush` | separators |
| `Ad.Text.Primary` / `Secondary` / `Tertiary` | `TextFillColor…Brush` | text |
| `Ad.Accent` / `Ad.Accent.Text` / `Ad.Text.OnAccent` | `AccentFillColorDefaultBrush` / `AccentTextFillColorPrimaryBrush` / `TextOnAccentFillColorPrimaryBrush` | selection, primary button, links – the system accent, no palette of our own |
| `Ad.Status.Success` / `Caution` / `Critical` / `Attention` (+ `.Background`) | `SystemFillColor…Brush` and `…BackgroundBrush` | status line, pills, validation |
| `Ad.Focus` | `FocusStrokeColorOuterBrush` | focus rectangle |
| `Ad.Connection` | existing `Ad.ConnectionBrush` | identity colour of a connection window (`docs/dev/multi-window.md` 4.3) |

Rules: no literal colour anywhere (true today); a state is never told by colour alone; the icon palette
(`docs/assets/icons/README.md`) is for icons only and never used for text or surfaces.

As built (V1b): the aliases of this table were not introduced – views and styles name the Fluent keys with
`DynamicResource` and a source test keeps the set closed; `Themes/Tokens.xaml` holds only what the theme does not
have. The reason is in *V1b as built* (section 8).

Backdrop per system (the theme decides, we only add the setting):

| System | Backdrop | Note |
|---|---|---|
| Windows 11 22H2 and newer | Mica, from the Fluent theme | already applied by the theme to themed windows; whether our windows show it or cover it was not checked on a screen |
| Windows 10 22H2, Server 2019, Server 2022 | solid `ApplicationBackgroundBrush` | below the build the theme requires |
| Any system with High Contrast | none – system colours | the theme removes the backdrop |
| Setting *Background: solid* (ours) | solid | through the app-context switch behind `DisableFluentThemeWindowBackdrop`; the theme reads it once, so the setting applies at the next start; for RDP and slow machines |

### 4.2 Type ramp

The theme's ramp, named once: Caption 12, Body 14, Body strong 14 semibold, Subtitle 20, Title 28. Larger sizes are
used only on the home page. An administrator's tool also needs a **compact** size: `Ad.Text.Compact` 12 for list rows,
tree rows and details values **(ours)**. Monospace (`Consolas`) only for DNs, GUIDs, SIDs, filters and code. The
literal sizes 10, 11, 13 and 15 found today are mapped to the nearest ramp step.

### 4.3 Spacing, density, radii, elevation

- **Spacing** on a 4 px grid: 2, 4, 8, 12, 16, 24, 32. Page margin `16,12` (the reference uses `15,10,15,10`; ours is
  its neighbour on the grid). Button icon to text 8, glyph 16, toolbar spacing 8 (reference values).
- **Density.** The theme's defaults are roomy: control height 32, list row 40. `ObjectListView.xaml` already overrides
  them by hand (row minimum 0, header 28) and `MainWindow.xaml` overrides the text box padding. Tokens replace these
  local overrides:

  | Token | Compact (default, ours) | Comfortable (theme) |
  |---|---|---|
  | control height | 28 | 32 |
  | list and tree row | 26 | 40 |
  | column header | 28 | 32 |
  | card padding | 12 | 16 |
  | settings card minimum height | 56 | 68 (reference) |
  | pointer target minimum | 24 × 24 | 32 × 32 |

- **Radii**: control 4 (`ControlCornerRadius`), card, popup and toast 8 (`OverlayCornerRadius`), pill 12 at height
  24 (reference). The 14 px dialog corners with a glow of the reference are not taken; real windows keep the system
  corners. The literal radii 2, 3, 6 and 9 found today map to 4 or 8.
- **Elevation** – three levels, no fourth: 0 = page (no stroke); 1 = card (1 px stroke, no shadow); 2 = transient
  surface – popup, toast, teaching tip, palette (the theme's popup look). Dialogs and property sheets are real
  windows and get the system shadow. No `DropShadowEffect` on anything that contains a list: the subtree is then drawn
  through an intermediate surface, text in it loses ClearType and every change redraws the whole surface.

### 4.4 Icon system

The set is drawn in parallel (`docs/assets/icons/`, generated into `Themes/Icons.xaml` with keys `Icon.<Name>` and
`Controls/AppIcons.cs`). At the time of writing `icons.json` lists four groups: 28 object icons (user, computer,
server, domain controller, group, contact, organizational unit, container, domain, service account, printer, shared
folder, Group Policy, WMI filter, site, certificate and others, with *disabled* and *locked* variants), 25 area icons
(home, directory, search, recycle bin, bulk edit, account review, privileges, messages, correspondence, computers,
event logs, certificate authority, readiness, settings, activity, connection, PowerShell, DNS, DHCP and others),
5 statuses (ok, warning, error, info, unknown) and 6 overlays (disabled, locked, mail, service, add, review). That
covers the area strip, the home page and the status line of this plan. What V1 still has to check:

- every value of `ObjectIcon` maps to a key (`AppIcons.KeyFor`) – a test over the enum;
- "in progress" has no icon on purpose: it is shown by the progress ring, not by a picture;
- a monochrome glyph exists for every colour icon, for the *monochrome* style and for High Contrast.

Where which kind of icon:

| Kind | Where | Why |
|---|---|---|
| Colour icons (`Icon.*`) | things: object kinds in tree, lists, tabs, details and property sheet headers; areas in the strip and on Home; statuses in status line, pills and readiness lists; empty states | recognised by shape and colour before reading |
| Monochrome glyphs (`Glyphs.cs`) | actions: toolbar buttons, menu items, chevrons, sort arrows, close, search | take the text colour, stay quiet next to the data |

| Size | Use |
|---|---|
| 16 | list, tree, tab, menu row, pill |
| 20 | area strip, status line, settings card header |
| 24 | home card header, primary toolbar action |
| 32 | details pane header, search suggestion, dialog |
| 48 | property sheet header, empty state, connect window |

- **State badges** as in the set's rules: the base drawing plus an overlay in the bottom-right quadrant covering at
  least 40 % – a slate disc with a down arrow for *disabled*, an amber padlock for *locked* – and always the word in
  the row or tooltip.
- **Style setting** *Icons: colour / monochrome*. Monochrome is today's look. High Contrast always uses glyphs, so
  the system colours apply. Which one is the default is open question 4.
- **Drawing cost.** `ObjectIconView` stays a light element without template or bindings; it draws one shared, frozen
  drawing per kind and badge. At 16 px a 48-unit drawing is scaled to a third, so thin details blur: the set's rule
  "nothing thinner than 2.5 units" exists for this, and V1 checks 100, 125 and 150 % scaling on screenshots.
- **No animated icons.** At most, later, a refresh glyph that turns while a refresh runs (question 14).

### 4.5 Wording of status messages

- **Four severities with fixed titles**: *Working* (in progress, cannot be closed), *Done*, *Attention*, *Error*.
- **In progress** names the action and the scope: "Reading 2,314 accounts from Kraków…".
- **Done** says what happened, how many, and where the result is: "12 accounts disabled in contoso.test. The report
  is in the activity list." No "successfully".
- **Attention** says what was skipped, why, and what to do: "3 of 15 accounts skipped: no right to write. Sign in
  with another account or ask the owner of the OU."
- **Error** is built by one helper as "what we tried: why it failed. What to do next." A result code goes in
  parentheses at the end, never alone.
- Destructive results and confirmations name the domain (`docs/dev/multi-window.md` 4.5). Buttons are verbs with the
  count ("Disable 12 accounts"), the safe button is the default.
- Every text exists in English and Polish, with correct Polish plural forms (1 konto, 2 konta, 5 kont).
- The on-screen text may name objects; the copy for the diagnostic log is the message key with counts only (rule 1).

## 5. Motion

### 5.1 Tokens

All in `Themes/Motion.xaml` (new); no duration or easing is written anywhere else.

| Token | Value | Source |
|---|---|---|
| `Motion.Hover` | 83 ms | reference: brush change on hover (`SettingsCard.xaml`, `SegmentedStyles.xaml`) |
| `Motion.Press` | 120 ms | reference: small scale (`ACM/CustomUIElements/ScanLevelSelector.xaml.cs:318-319`) |
| `Motion.Swap` | 150 ms out, 150 ms in | reference: button content (`AnimatedCancellableButton.cs:895-916`) |
| `Motion.Fast` | 167 ms | reference: expander close; also the most common duration in the WPF Fluent theme |
| `Motion.Appear` | 250 ms | reference: status message fade in (`ACM/CustomUIElements/InfoBarV2.cs:229`) |
| `Motion.Disappear` | 167 ms | **ours** – the reference uses 400–450 ms, above our limit for routine motion |
| `Motion.Entrance` | 200 ms | **ours** – the reference uses the WinUI default, which its code does not state |
| `Motion.Expand` / `Motion.Collapse` | 333 ms / 167 ms | reference and the WPF Fluent `Expander` (same key splines) |
| `Motion.Highlight` | 2 s | reference: "look here" fade (`MUnitListViewControl.xaml.cs:1185-1191`) |
| `Motion.Shimmer` | 1600 ms loop | reference (`CC/ToolKits/Shimmer.cs:51`) |
| `Motion.HoverIntent` | 500 ms delay | reference (`HSS/CustomUIElements/LinkButtonV2.cs:44`) |
| `Motion.Ring` | 1 s per turn | **ours** – the progress ring (catalogue row 11); progress, not motion: not behind the switch |
| `Motion.WorkingDelay` | 150 ms delay | **ours** (V2b-5b) – the status line shows "Working" only after it, so an operation that ends at once never flashes; a delay, not a movement: not behind the switch |
| `Motion.SummaryThrottle` | 800 ms delay | **ours** (V2b-5b) – a screen reader is told a changed summary this long after its last change; a delay, not a movement: not behind the switch |
| `Motion.Offset.Page` / `Motion.Offset.Panel` | 24 px / 8 px | reference uses 50 px for pages and 24 px for panels; **ours** are smaller for a dense tool |
| `Motion.Ease.Enter` | cubic ease-out; key spline `0,0,0,1` | reference (`InfoBarV2.cs:189`, `SettingsExpander.xaml:166-227`) |
| `Motion.Ease.Exit` | cubic ease-in; key spline `1,1,0,1` | reference (`InfoBarV2.cs:1438`, `SettingsExpander.xaml`) |
| `Motion.Ease.Change` | quadratic ease in-out | reference: hover and content swap |

### 5.2 Catalogue

"Behaviour" means an attached property in `src/AdMng.App/Behaviors/Motion.cs` (new) that starts a storyboard; "VSM"
means visual states in a control template of `Themes/`.

As built (V1c): rows 1 (the icon button only), 4, 5 and 7 exist, and none of them is a storyboard or a visual state –
every motion is started from code by a behaviour, for the reason given in *V1c as built* (section 8). The column
*Built with* is the plan, not the code.

As built (V2a): rows 2 and 3 and the ring of row 11 exist, built the same way (`Motion.Swap`, `Motion.Play`,
`Motion.Turn`); of row 3 only the entrance of the new message. See *V2a as built* (section 8).

| # | Animation | Where | Trigger | What moves | Time, easing | What it tells | Built with | Performance rule |
|---|---|---|---|---|---|---|---|---|
| 1 | Hover and press feedback | `Ad.*` buttons, chips, cards, area strip | pointer over, pressed | opacity of a hover layer inside the template | Hover 83 ms, press at once; Change | "this can be clicked" | VSM (`CommonStates`) | opacity of one border only; the theme brush is never animated, so theme and High Contrast switches stay correct |
| 2 | Content swap of the action button | `ActionButton` | operation starts, cancel requested, ends | two contents cross-fade | Swap; Change | "running – press again to stop", then "stopping" | VSM states `Idle`/`Running`/`Cancelling` | no size animation: the button keeps the width of its widest state |
| 3 | Status message change | `StatusLine` | `PageStatus` changes | text and icon fade, 8 px rise | Appear in, Disappear out; Enter/Exit | "a result arrived" – without a pop-up | storyboard in the control | the line is always present and one line high while the page works, so content does not jump (a long result wraps – "V2b-1 as built") |
| 4 | Page entrance | document host, home page, settings page | a document opens or its tab is chosen | header and toolbar fade; content rises by Offset.Page | Entrance; Enter | "a new page replaced the old one" | behaviour `Motion.Entrance` on the host | one container, `RenderTransform` only; list content is moved, not faded (a fade renders the subtree off-screen and text loses ClearType meanwhile – to confirm in V1) |
| 5 | Panel entrance | details pane content, filter panel, expander body of ours | panel becomes visible | fade and rise by Offset.Panel | Fast; Enter | "this belongs to what you just chose" | behaviour `Motion.Entrance="Panel"` | not on selection change in a list (that is live data, rule 3 of 5.3) |
| 6 | Transient surface in and out | palette and search popup, teaching tip, in-window overlay | opens, closes | fade, 4 px drop **(ours)** | 120 ms in, 100 ms out **(ours)**; Enter/Exit | "this lies on top and will go away" | storyboard on `Popup` child | closes at once on Esc – the exit never delays focus return |
| 7 | Toast in and out | `ToastHost` | toast added, removed | slide 16 px from the right, fade | Appear, Disappear | "something happened elsewhere" | behaviour on the item container | at most three toasts on screen |
| 8 | Expander | Fluent `Expander` (31 uses) | expand, collapse | content slides | Expand, Collapse (theme) | "the group opens downwards" | the theme, unchanged | nothing of ours |
| 9 | "Look here" highlight | list row, settings card, tree node | navigation from search or from a result link | background tint fades to normal | Highlight | "this is what you searched for" | behaviour `Motion.Highlight` on the realized container after `ScrollIntoView` | one element; cleared when the container is recycled |
| 10 | Skeleton | list host while the first page loads | loading and no rows yet | gradient sweep over at most 12 placeholder rows (as built, V2b-5b: the rows breathe - an opacity pulse over `Motion.Shimmer` - after the 150 ms of the status line; *V2b-5b as built*) | Shimmer | "rows are coming" – not "empty" | opacity-mask animation (as built: opacity of the host of the rows, from `Motion.Pulse`) | removed from the tree when rows arrive or the window is minimized (as built: collapsed when rows arrive; since 0.16.1 the pulse stops while its window is minimized); static bars under reduced motion |
| 11 | Progress | `ProgressBar` (theme), ring in `ActionButton` and tab header | operation runs | indeterminate or bound value | theme; ring 1 s per turn **(ours)** | "busy", or "how far" | theme storyboard; small ring control | the only endless animations allowed are 10 and 11 |
| 12 | Area indicator | area strip | area changes | accent bar slides to the new item | Fast; Change | "you are now here" | `RenderTransform` animation | – |
| 13 | Refused drop | tree (`DropRefusedText`) | drop not allowed | text fades in and out | Fast | "not here, and why" | storyboard | – |

Not animated, on purpose: rows of a list (add, remove, reorder), toolbar reflow, window open and close (the system
does it), selection change, sorting, tab reordering, theme switch.

### 5.3 Rules

1. **Never delay input.** The logical state changes first (enabled, focus, selection, navigation); the animation
   only follows. Nothing is hit-test-disabled while it animates. A new interaction replaces a running animation.
2. **Nothing animates beyond the first screen of a virtualized list** – and nothing per row at all, except the one
   highlighted row. No staggering.
3. **No animation on live refresh.** List refresh, the Watchdog feed, VLV paging and selection-driven updates of the
   details pane apply at once. Only what the user just did animates.
4. **Routine motion is at most about 300 ms.** Exceptions: the theme's expander (333 ms), the highlight (2 s), the
   skeleton loop.
5. **Only opacity, `RenderTransform` and hover-layer opacity** are animated – never width, height or margin.
6. **One source.** A XAML source test (like today's `XamlSourceTests`) rejects `Duration=`, `KeySpline=` and easing
   elements outside `Themes/`.

### 5.4 Reduced motion

- Setting *Motion: follow Windows / on / off* (`MotionPreference` in `AppSettings`, default *follow Windows*).
- *Follow Windows* means on only while `SystemParameters.ClientAreaAnimation` is true (the Windows setting
  "Animation effects") and rendering is hardware accelerated (rendering tier above 0, `RenderCapability.Tier`).
  Changes are picked up live through `SystemParameters.StaticPropertyChanged`. Whether a remote session should
  default to off even when Windows reports animations on is open question 6.
- When off: behaviours set the final values directly (no zero-length storyboards), the skeleton shows static bars,
  the highlight is a static tint removed after 2 s, hover feedback switches at once. Progress stays – it is
  information.
- The theme's own storyboards (expander, combo box) are not ours to gate; whether they follow the Windows setting
  was not established. V7 decides whether the expander needs a template of ours.

### 5.5 Deterministic tests and screenshots

- A single `MotionService` (App, singleton) answers "is motion on". `WpfTestHost` and `--smoke-test` switch it off
  before the first window, so every test and every screenshot sees final values. The variable `ADMNG_UI_TESTS=1` is
  set by CI today but no code reads it; the service honours it as a third switch, so a manually started test run
  behaves the same.
- Tests of the motion itself turn it on explicitly and assert through the storyboard clock, not by waiting.
- Screenshot tests additionally assert that no animation clock is active when the picture is taken.

As built (V1c): the tests of the motion switch the static flag `Motion.IsEnabled` on in a scope and assert that an
animation was started on the element (`HasAnimatedProperties`); the screenshot writer asserts that the flag is off.

## 6. The renewed shell

### 6.1 Page skeleton

Every document page (the 6 template groups in `MainWindow.xaml`: object list, Watchdog, event logs, readiness, PKI,
Group Policy) and every tool window gets the same four parts, top to bottom:

1. **Page header** – title, one sentence, guide link (from 1300 px inline, below that behind a "?" button).
2. **Status line** – always present; one line of a fixed height, except for a result too long for it, which wraps
   to three lines at most (decided with the owner in V2b-1). Idle: a neutral summary ("2,314 objects, 12 selected") – this
   absorbs the `StatusText` bindings found in 32 XAML files. During and after an operation: the four severities.
3. **Toolbar card** – the page's commands; for lists the standard list toolbar.
4. **Content.**

The elements carry fixed names (`PageHeader`, `PageStatus`, `PageToolbar`, `PageContent`), so a source test can check
the skeleton and UI tests can find the parts the same way everywhere.

As built (V2a): `PageStatus` exists on two pages – the object list and the Find window – as a `c:StatusLine` over the
`PageStatusHolder` of the page view model; a source test keeps the list of converted pages. The status bar of the main
window no longer repeats the summary of a tab that has its own line. See *V2a as built* (section 8).
As built (V2b-1): also on the property sheet, the batch editor, the change plan preview, the AD Recycle Bin, the
account review and the comparison of objects. The main window itself has none – it is the shell, not a page; its
"busy" marks are progress rings (*V2b-1 as built*, section 8).
As built (V2b-2): also on the four dialogs that open a session or write one object – the Connect window, "Change domain
controller", "Reset Password" and "New Object" –, on the message window ("Send message to users"), on the settings
window (above its tabs), on the filter builder, the editor of a saved view, the session log, "Browse for Container" and
the object picker: nineteen views in all, and every window of `Views/` that has a status to say. The Logon Hours dialog
and the rendered preview of a message have none – they say what they say in notes – and are on the second list of the
source test, `ConvertedViewsWithoutAStatusLine` (*V2b-2 as built*, section 8).
As built (V2b-3, unit 1): the first document tabs after the object list – the list of GPOs, the Group Policy of a
container, one GPO and the WMI filters: twenty-three views. The base class of the Group Policy documents owns their
status, so the other six Group Policy tabs have the line as well, above the bars they keep until their units; the status
bar of the main window says nothing about a Group Policy tab any more (*V2b-3 as built*, section 8).
As built (V2b-3, unit 2): also the four documents with operations of their own – the settings search, the cleanup
advisor, the diagnostics and the model of a computer or a user: twenty-seven views, and the two editors are the only
Group Policy views that keep bars of their own (*V2b-3 as built*, section 8).
As built (V2b-3, unit 3): also the two editors of a GPO – the administrative templates and the security settings:
twenty-nine views. Every Group Policy document has its line and no banner now; what is left of the area are the windows
of unit 4 (*V2b-3 as built*, section 8).
As built (V2b-3, unit 4): also the four windows of the area that read or write something of their own – the GPO picker, the
comparison of two GPOs, the window that backs up, restores and imports GPOs, and the window that updates the ADMX templates
of the central store: thirty-three views. The WMI filter editor, the window that copies settings or merges two GPOs and the
name of a GPO start no operation and are on the second list of the source test, `ConvertedViewsWithoutAStatusLine`. With
that the Group Policy area has no banner and no progress bar left (*V2b-3 as built*, section 8).
As built (V2b-4, unit 1): the bulk creation wizard says its status in the line of the batch editor, in whose first step it
is hosted - no new line: its six views are on the second list of the source test, `ConvertedViewsWithoutAStatusLine`
(*V2b-4 as built*, section 8).
As built (V2b-4, unit 2): also the computer review and the remote actions window, the three event log documents and the
readiness tab - six more views with a line, thirty-nine in all; the restart dialog is on the second list (a note and no
line): fourteen converted views without one (*V2b-4 as built*, section 8).
As built (V2b-4, unit 3): also the four PKI documents - the overview, the templates, the readiness report and the security
review: forty-three views with a line, fourteen converted views without one. The base class of the PKI documents owns their
status, so the status bar of the main window says nothing about a PKI tab any more (*V2b-4 as built*, section 8).
As built (V2b-4, unit 4): also the Watchdog tab - one line for the tab, whose pages (the feed with its details pane, the rules,
the channels, the daily report, the status of the service, the sources and the save bar of the configuration) say their status
there: forty-four views with a line, twenty-seven converted views without one (*V2b-4 as built*, section 8).
As built (V2b-4, unit 5): also the Korespondencja window - one line above its tabs that says what the tab in front says (the
recipients, mailbox owners, preview, send and responses pages each own a holder, the window puts the one of the tab that is
shown in front of its own): forty-five views with a line, twenty-nine converted views without one - the report and the text
prompt of that folder start no operation and are on the second list. With that no view of the application has an
`Ad.ErrorBar`, an `Ad.WarningBar` or a progress bar that says status, and the sweep of V2b is over (*V2b-4 as built*,
section 8).

### 6.2 Navigation – open question 2

**Decided by the owner on 2026-11-10: N2** – the tree stays primary and a 48 px area strip is added.

AD Manager is tree-centred: the directory tree is the first column, and Group Policy and PKI already live in it as
nodes (`GroupPolicyNodeViewModel`, `PkiNodeViewModel` in the tree templates of `MainWindow.xaml`). Documents are tabs,
several open at once. The reference shows one page at a time, chosen in a navigation pane. Two ways to bring them
together:

- **N1 – the pane is the navigation.** A pane like the reference's (240 px open with labels and groups, 48 px
  compact) lists the areas; *Directory* is one of them and shows the object tree as the left column of its page.
  For: closest to the reference; areas are always visible with names; room for future tracks (DNS and DHCP,
  Microsoft 365, PowerShell). Against: four columns on a wide window (pane, tree, list, details) and too little
  width at 1366 px; Group Policy and PKI nodes must move out of the tree (a change of the navigation model in
  Presentation); "one page at a time" collides with document tabs; in WPF the pane is the largest single control
  to build (study: L–XL).
- **N2 – the tree stays primary, areas are a switcher.** A 48 px strip of area icons at the window's left edge (it
  looks like a compact navigation pane) with tooltips and a footer for activity and settings. Choosing an area
  scopes the tree to that area's roots (Directory: domain and saved views; Group Policy; Certificates) or, for
  areas without a tree (Watchdog, event logs, reviews, messages), activates or opens their tab. Tabs stay as they
  are. For: keeps the tree-centred work, the keyboard paths and most tests; costs 48 px; the tree model changes
  little. Against: looks less like the reference; names only as tooltips (and in search); at most about ten areas.

**Recommendation: N2**, with N1 reconsidered when tracks C or N add areas of their own. Under 1000 px the tree becomes
a flyout opened from a button; the strip stays.

**Owner's decision of 2026-12-15:** the *Certificates* area gets a window of its own before V3 and V4 – the
*Certificates* window of P2a + P4a
([p-certificate-services.md, section 3](p-certificate-services.md#3-p2a--p4a--the-certificates-window-signing-certificates-for-many-people-and-work-with-the-ca-design)),
built in today's style and restyled in V6 – so choosing the area opens that window, as the *Public Key Services* tree
node does from P2a + P4a on.

### 6.3 What moves out of today's menus

The five menus hold 131 items. Proposal (what stays reachable where):

| Today | Goes to |
|---|---|
| *File*: connect, new window, close, exit all | menu of the connection badge in the title bar; search |
| *Action*: object commands, *New*, *Copy as*, computer, Group Policy | toolbar card (*New*, *Actions*) and the context menu – they depend on the selection; search |
| *View*: filters, theme, language | filter toggle in the list toolbar; theme and language in *Settings – Appearance* |
| *Tools*: Watchdog, event logs, readiness, PKI, reviews, PowerShell history | area strip, Home, search |
| *Help*: guide, report a problem, about | "?" button in the title bar; Home card *This version* |

Whether the classic menu bar stays visible, appears on Alt, or goes, is open question 3. Until decided it stays: its
access keys are part of keyboard work, and tests address its items by name (`MainMenu`, `ConnectMenuItem`,
`ThemeMenu` …).

### 6.4 Home page after connecting

A document (`HomeDocumentViewModel`, one per connection window) that answers "where am I and what needs attention":
connection (domain, DC, account, security mode), the readiness summary (from the quick check that exists), quick
actions, pinned views, Watchdog status when configured, this version. It runs nothing heavy by itself: counters that
need a directory query have a *Run* button (rule 6). It stores nothing new (rule 1).

### 6.5 Title-bar search and the Ctrl+K palette

Today there are three inputs: the address box, the object search box with suggestions, and the Ctrl+K palette. The
renewal makes **one search box in the title bar**; Ctrl+K focuses it, so the shortcut and
`CommandPaletteViewModel` (fuzzy, diacritics-insensitive) stay. Results come in groups of at most 8 (reference):
*Commands*, *Pages and views*, *Settings*, *Objects*. Objects are a live, cancellable query on the window's DC with a
filter built by `LdapFilter` (rules 3, 4, 6), started after a short pause in typing. Choosing a result navigates and
highlights the target for 2 s. The address box stays in the page as the path of the tree location. While the box is
empty it shows the key caps "Ctrl" "K" (reference: `ACM/MainWindow.xaml:296-343`).

### 6.6 Settings as cards

`SettingsWindow.xaml` (1,037 lines, tabs *General*, *Messages*, *Computers*) becomes a page with a category list on
the left and cards on the right: icon, title, one line of description, the control; related options inside an
expander. The whole card operates its control. Settings sections are in the search index. The section names kept by
tests (`GeneralTab`, `MessagesTab`, `ComputersTab`, `PkiSection`, `OutlookSection`, `SalutationsSection`) stay as
names of the new sections.

*As built (V5a, ahead of V3 and V4):* a modal window, not yet a page – see *V5a as built* under V5 in section 8 and
[v5-settings.md](v5-settings.md).

### 6.7 Feedback, one place each

| Means | For | Behaviour |
|---|---|---|
| Status line | the result of what this page just did | stays until the next operation or until closed; "working" cannot be closed |
| Toast | something that finished elsewhere (another tab or window, a background job) | leaves after 5 s **(ours)**; errors stay until closed |
| Activity list | everything running or finished in this connection | as today |
| Dialog | a decision is needed | one style, see 6.8 |
| Teaching tip | a control that needs one explanation | shown once, light dismiss, can be shown again from settings |
| Progress | how far | in the action button, the tab header and the taskbar |
| Action button | start, cancel, cancelling | cancel where you started |
| Empty state | a list with no rows | 48 px icon, one sentence why, one action ("Clear filter") |
| Skeleton | the first page of a list is loading | at most 12 placeholder rows |

### 6.8 One dialog style, property sheet, multi-window

- **Dialogs** stay real windows (owner chain and modality per connection window are worked out in
  `docs/dev/multi-window.md` 3.6); one layout: title, text that states the consequence and names the domain,
  optional single check box, buttons right-aligned with the safe one as default. The existing `Ad.DialogButton`,
  `Ad.AccentDialogButton` and `Ad.DangerDialogButton` become the only button styles of dialogs.
  As built (V2b-2): a dialog that starts an operation of its own – or reads something that can fail, like the two
  pickers – has the status line at its top, above its fields, and its primary button is an action button when that
  operation can be stopped; a dialog with tabs has the line above them and shows there what the tab in front says; a
  dialog that only collects input has no line (*V2b-2 as built*, section 8, *Dialogs*).
  As built (V2b-3): the GPO picker, the comparison, the backup window and the central store window follow it; the WMI
  filter editor, the copy and merge window and the name of a GPO only collect input and have notes, no line (*V2b-3 as
  built*, section 8, *The windows*).
- **Property sheet** (`PropertiesWindow.xaml`, 2,340 lines) stays modeless and per connection: a header card (48 px
  icon with badge, name, state pills, copy buttons), the status line, then the pages. Whether the pages stay tabs
  across the top or become a list on the left is open question 11.
  As built (V2b-1): the status line is there, between today's header and the pages, for the window and for the page
  in front (*V2b-1 as built*, section 8); the header card is not.
- **Multi-window connections** keep their identity (`docs/dev/multi-window.md` 4): the custom title bar carries the
  connection colour and the domain-and-account title; each window remains one DI scope. New per-connection services
  (page status hub, search index, home document) are scoped and added to `ConnectionLifetimes.cs`; `MotionService`,
  icon style and theme are application-wide.
  As built (V2a): there is no page status hub – a status belongs to its page view model (*V2a as built*, section 8).

### 6.9 Wireframes

Legend: `[H]` home, `[D]` directory, `[G]` Group Policy, `[C]` certificates, `[E]` event logs, `[W]` Watchdog, `[R]`
reviews, `[M]` messages, `[A]` activity, `[S]` settings; `<` marks the selected item; `(u)`, `(g)` stand for object
icons, `(i)` for the status icon.

Main window, wide (from 1300 px), option N2:

```text
+--------------------------------------------------------------------------------------------------------------+
| [<] [>] (AD) contoso.test - CONTOSO\anna.zielinska   [ Search commands, objects  Ctrl+K ]    (2) [?]  _ [] X |
+--------------------------------------------------------------------------------------------------------------+
| [H]  | Directory                | [Kraków/Users x] [Account review x]                | (u) Łukasz Żak        |
| [D]< | v contoso.test           | Users                                  [?] Guide   |     User, enabled     |
| [G]  |   v Kraków               | Accounts in OU=Users,OU=Kraków.                    | [Copy v] [Reset pwd]  |
| [C]  |     > Users        <     | (i) 2 314 objects, 12 selected                     |                       |
| [E]  |     > Computers          | .------------------------------------------------. | Login    l.zak        |
| [W]  |   > Warszawa             | | [New v] [Actions v] Filter [_______] 2314/2314 | | Mail     l.zak@       |
| [R]  |   > Builtin              | | [Columns] [Export] [Select v]        [Refresh] | |          contoso.test |
| [M]  | Saved views              | '------------------------------------------------' | Office   Kraków       |
|      |   Locked accounts        | Name               Login       State     Changed   | Manager  Ż. Śliwa     |
|      |   Disabled computers     | (u) Łukasz Żak     l.zak       enabled   03.11     |                       |
|      |                          | (u) Żaneta Śliwa   z.sliwa     locked    28.10     | Member of (4)         |
|      |                          | (u) Paweł Wójcik   p.wojcik    disabled  12.09     |   Księgowość          |
|      |                          | (g) Księgowość     ksiegowosc  -         01.06     |   VPN                 |
|      |                          | ...                                                |                       |
|      |                          |                                                    |                       |
| [A]  |                          |                                                    |                       |
| [S]  |                          |                                                    |                       |
+--------------------------------------------------------------------------------------------------------------+
| contoso.test | DC01.contoso.test | Kerberos, signed and sealed                 2 activities [Activity]  v0.x |
+--------------------------------------------------------------------------------------------------------------+
```

Main window, narrow (under 1000 px): the tree is a flyout, the details pane a bottom drawer, the page description
hides behind "?":

```text
+----------------------------------------------------------------+
| [<] [>] (AD) contoso.test      [ Search  Ctrl+K ]       _ [] X |
+----------------------------------------------------------------+
| [H]  | [Tree v] contoso.test > Kraków > Users                  |
| [D]< | [Kraków/Users x] [Account review x]                     |
| [G]  | Users                                         [?]       |
| [C]  | (i) 2 314 objects, 12 selected                          |
| [E]  | [New v] [Actions v] Filter [______] [...]               |
| [W]  | Name               Login       State                    |
| [R]  | (u) Łukasz Żak     l.zak       enabled                  |
| [M]  | (u) Żaneta Śliwa   z.sliwa     locked                   |
|      | (u) Paweł Wójcik   p.wojcik    disabled                 |
| [A]  | ...                                                     |
| [S]  | [Details ^]  (u) Łukasz Żak - User, enabled             |
+----------------------------------------------------------------+
```

Home page (content area of the main window):

```text
+--------------------------------------------------------------------------------------------------------------+
| Home - contoso.test                                                                                [?] Guide |
| What this window is connected to and what needs attention. Nothing here is stored on disk.                   |
| (i) Connected 09:14. Quick readiness check: 1 warning.                                                       |
|                                                                                                              |
| .--------------------------------.   .--------------------------------.   .--------------------------------. |
| | Connection                     |   | Environment readiness          |   | Start here                     | |
| | contoso.test                   |   | OK    connection, directory    |   | [New user] [Multiple accounts] | |
| | DC01.contoso.test, site Kraków |   | Warn  WebView2 runtime missing |   | [Find]      [Reset password]   | |
| | CONTOSO\anna.zielinska         |   | --    SYSVOL, logs: not run    |   | [Account review]  [Computers]  | |
| | Kerberos, signed and sealed    |   |                                |   | [Recycle Bin]  [Group Policy]  | |
| | [Change DC] [New window]       |   | [Quick check] [Full check]     |   |                                | |
| '--------------------------------'   '--------------------------------'   '--------------------------------' |
|                                                                                                              |
| .--------------------------------.   .--------------------------------.   .--------------------------------. |
| | Pinned views                   |   | Watchdog                       |   | This version                   | |
| | Locked accounts                |   | Service reachable              |   | AD Manager 0.x                 | |
| | Disabled computers             |   | Last event 08:57               |   | What's new in this release     | |
| | Kraków / Users                 |   | 3 alerts since yesterday       |   | Keyboard shortcuts             | |
| |                                |   |                                |   | Report a problem               | |
| | [Manage views]                 |   | [Open Watchdog]                |   |                                | |
| '--------------------------------'   '--------------------------------'   '--------------------------------' |
+--------------------------------------------------------------------------------------------------------------+
```

Settings, page *Appearance*:

```text
+--------------------------------------------------------------------------------------------------------------+
| [<] Settings                               [ Search settings  Ctrl+K ]                                _ [] X |
+--------------------------------------------------------------------------------------------------------------+
| Appearance      <    | Appearance                                                              [?] Guide     |
| Lists                | How AD Manager looks on this computer. Applies to all windows at once.                |
| Connections          | (i) Saved.                                                                            |
| Messages             | .-----------------------------------------------------------------------------------. |
| Computers            | | (T) Theme                                              [ Follow Windows       v ] | |
| Certificates         | |     Light, dark or the Windows setting.                                           | |
| Watchdog             | '-----------------------------------------------------------------------------------' |
| About                | .-----------------------------------------------------------------------------------. |
|                      | | (I) Icons                                              [ Colour               v ] | |
|                      | |     Colour pictures or monochrome glyphs. High contrast always uses glyphs.       | |
|                      | '-----------------------------------------------------------------------------------' |
|                      | .-----------------------------------------------------------------------------------. |
|                      | | (M) Motion                                             [ Follow Windows       v ] | |
|                      | |     Follow Windows, always on or off. Off also stops the loading shimmer.         | |
|                      | '-----------------------------------------------------------------------------------' |
|                      | .-----------------------------------------------------------------------------------. |
|                      | | (D) Density                                            [ Compact              v ] | |
|                      | | v   Row height, paddings and the background (Mica where Windows offers it).       | |
|                      | '-----------------------------------------------------------------------------------' |
+--------------------------------------------------------------------------------------------------------------+
```

## 7. Accessibility, keyboard and performance budgets

**Keyboard**

- Everything reachable without a pointer; tab order equals visual order; F6 cycles the regions (title bar, area
  strip, tree, page, details, status bar).
- Ctrl+K search; Esc closes transient surfaces and returns focus where it was; access keys on toolbar actions; the
  shortcut of a command is shown in its tooltip and in search results.
- One page *Keyboard shortcuts* generated from the command registry (the reference has none – study §5.7).

**Screen reader and vision**

- The status line is a live region: polite for working and done, assertive for errors. As built (V2a): attention is
  assertive too, the summary is polite. As built (V2b-5b): a summary whose text changes while the page stays as it is
  (the count of a search) is announced once, politely, 800 ms after the last change, when its page is in front and its
  window is active; "Working" is announced when it is shown, not when the page says it (*V2b-5b as built*).
- Page titles are headings (`AutomationProperties.HeadingLevel`); every new control has an automation peer and a
  name; decorative icons stay out of the automation tree as `ObjectIconView` does today.
- Text contrast at least 4.5:1, icons and control borders at least 3:1, in light and dark; High Contrast uses only
  system colours and glyph icons.
- Pointer targets at least 24 × 24 px in compact density.
- Motion follows section 5.4.

**Performance budgets** – all measured on Windows CI against a baseline recorded before V1 (not available yet):

| What | Budget |
|---|---|
| Time to first rows when opening a container with 10,000 objects | not above the baseline |
| Elements per realized list row | glyph icons: unchanged; colour icons: at most the same count (one icon element per row) |
| Scrolling and live refresh of a virtualized list | no animation clock active |
| Time from start to a usable main window | at most baseline + 10 % |
| Entrance motion | never extends time to interactive: the page takes input at once |
| Size of `AdMng.exe` | at most + 1 MB for the vector icons; no new native library |
| Duration of the UI test run | at most baseline + 10 % |
| Binding errors | zero, as today |

## 8. Stages

Sizes are for one developer including tests, both languages and docs: **S** up to one week, **M** one to two weeks,
**L** three to five weeks. They add up the study's per-item estimates (its "Top 20" table); they are judgement, not
measurement. Each stage ships in one release and leaves the program consistent.

### V1 – Look: tokens, icons, surfaces, first motion (M)

The most visible gain for the least risk: no structure changes, no element is renamed.

- **Scope:** `Themes/Tokens.xaml` and `Themes/Motion.xaml`; `Behaviors/Motion.cs`; `MotionService`; settings
  *Icons*, *Motion*, *Background* (`AppSettings`, both languages); `ObjectIconView` draws `Icon.*` with glyph
  fallback; colour icons in tree, lists, tabs, details header, connect window; card surfaces for toolbar, details
  pane and document area; hover and press feedback in the `Ad.*` button styles; page and panel entrance; toast in
  and out; literal sizes replaced by tokens in the views touched. First: record the performance baseline.
- **Files:** `Themes/*`, `Controls/ObjectIconView.cs`, `Behaviors/`, `Services/`, `Views/MainWindow.xaml`,
  `ObjectListView.xaml`, `ConnectWindow.xaml`, `SettingsWindow.xaml`; `Presentation/Settings`.
- **Tests:** icon coverage over `ObjectIcon`; motion switch (off in the test host, final values); reduced motion and
  High Contrast fallbacks; source test for tokens; list render benchmark.
- **Screenshots and docs:** all 12 README pictures change (icons, surfaces); `ARCHITECTURE.md` UI chapter (both
  languages).
- **Exit criteria:** budgets of section 7 hold; every `ObjectIcon` has both icon kinds; no animation clock during
  scrolling; screenshots identical in two consecutive CI runs.
- **Risks:** drawing cost of colour icons in long lists; blur at 16 px on 125 % scaling; noise in screenshot
  reviews.

#### V1a as built (colour icons for things)

The first increment of V1; tokens, surfaces and motion follow in the next ones.

- **Setting.** `AppSettings.IconStyle` (`IconStylePreference`: `Colour` – the default and what a settings file
  without the value or with a value this version does not know loads as, `TolerantEnumJsonConverter<TEnum>`
  (called `IconStylePreferenceJsonConverter` until V1b made it generic), so such a file is not taken for corrupt – or
  `Monochrome`), chosen in *Settings › General › Appearance › Icons* next to the theme. The
  rule is the pure function `IconStyleRules.Effective(preference, highContrast)` in `AdMng.Presentation/Icons`:
  monochrome when chosen or when Windows High Contrast is on.
- **Switch.** `Services/IconStyleService` (application-wide singleton, like `ThemeService`; `AppearanceService`
  feeds it from the settings) writes the effective style to the application resource `Ad.IconStyle` and follows
  `SystemParameters.HighContrast` at run time. The icon elements read the resource through a private dependency
  property set with `SetResourceReference` (`AffectsRender`), so every icon of every open window of every connection
  is redrawn at once and no element subscribes to an event. Without the resource an element draws colour.
- **Drawing.** `ObjectIconView` draws `AppIcons.KeyFor(icon)` with `DrawingContext.DrawImage` into the `Size` square:
  the frozen `DrawingImage` of the resources, the same instance for every element (a static table by enum value
  saves the resource lookup per render), nothing cloned, measure and arrange unchanged, the square snapped to a
  device pixel of the element. *Disabled* and *locked* are their own pictures (`UserDisabled`, `UserLocked`,
  `ComputerDisabled`) with the overlay drawn in, so the glyph badges are drawn only in the monochrome style, which
  is today's code unchanged. `AreaIconView` (same shape: `IconKey` + fallback `Glyph`) is for pictures without an
  `ObjectIcon` value.
- **Dimmed rows.** A glyph is dimmed on a greyed row because it is drawn in the row's text colour (the object list
  shows disabled accounts in the secondary text colour; the theme greys disabled and pressed rows). A picture has
  its own colours, so it follows through its opacity (`IconDrawing.PictureOpacity`): next to full-strength text
  (alpha of the inherited `Foreground` at least 0.85 – the primary text colour is 0.89 on the light and 1 on the
  dark theme) it is drawn as it is, otherwise with the alpha of the text colour (secondary 0.62 / 0.77, tertiary
  0.45 / 0.53, disabled 0.36), never below 0.3. No property is added and nothing is pushed for full-strength rows.
- **Where.** Every existing use of `ObjectIconView` (tree, lists, tabs, details pane header, property sheet,
  pickers, document headers) shows the colour icon without a change in the views. Changed views: the document tabs
  use 16 px instead of 14 px, as do the pills of the chosen objects in the object picker (table in 4.4), the connect
  window has the *connection* picture at 48 px in its header, the group list of the bulk creation rules shows each
  group's object icon instead of one glyph.
- **Left as glyphs on purpose:** actions (toolbar, menus, chevrons, copy and close buttons), status and severity
  glyphs (error bars, the Watchdog connection state, list severities – they become status icons with the status line
  in V2), the well-known container badge and the loading mark in the tree, the mail glyph of the transport lines.
- **Not done here:** document headers keep 18 px (20 px comes with the page header of V3) and the property sheet
  header its present size; the domain controller rows of the connect window's server list have no icon yet; the
  check of 125 % and 150 % scaling on screenshots and the list render benchmark need Windows CI.

#### V1b as built (tokens and surfaces)

The second increment of V1; motion (`Themes/Motion.xaml`, behaviours, the *Motion* setting) follows in the next one.

- **Tokens.** `Themes/Tokens.xaml`, merged into the application resources before `Controls.xaml`, holds what the
  Fluent theme does not have: spacing (`Ad.Space.Page` 16,12 · `Card` 12 · `Toolbar` 4,2 · `Panel` 4), density
  (`Ad.Size.Control` 28 · `Row` 26 · `ColumnHeader` 28 · `PointerTarget` 24 · `PanelGap` 8), the type ramp
  (`Ad.FontSize.Caption` 12 · `Compact` 12 · `Body` 14 · `Subtitle` 20 · `Title` 28), radii (`Ad.Radius.Control` 4 ·
  `Card` 8 · `Pill` 12) and two `Border` styles, `Ad.Surface.Panel` and `Ad.Surface.Toolbar`. They are read with
  `StaticResource` (a token does not change while the application runs). `Controls.xaml` reads them where the value
  was the same (`Ad.Card`, `Ad.ErrorBar`, `Ad.Overlay`, `Ad.Title`, `Ad.DialogFooter`). No duration is a token here.
- **Colours are not aliased** (decided while building this increment, not one of the owner's decisions of
  section 9; it replaces the alias table of 4.1). A XAML alias – a
  `StaticResource` element as a dictionary entry with `x:Key` and `ResourceKey` – is resolved once and would keep the
  brush of the old theme after a live switch of light, dark or High Contrast. So styles and views keep
  `{DynamicResource <Fluent key>}`, which is what 3.4 asks for anyway (names equal to the Fluent keys), and a source
  test keeps the set closed: `XamlSourceTests.FluentBrushKeysInUse_AreTheDocumentedSet` lists the 24 Fluent brush
  keys in use and fails on a new one and on a brush read with `StaticResource`. Found on the way: the markup compiler
  of SDK 10.0 does not compile such an alias entry correctly at all (as the first entry of an implicit dictionary it
  is taken for the dictionary itself; as a later entry the key table of the BAML loses a key – checked by compiling a
  throwaway project and reading its BAML), so `XamlSourceTests.NoXamlFile_AliasesAResourceWithAnElement` forbids it
  for every kind of resource.
- **Surfaces in the main window.** The toolbar row (toolbar, address bar, quick search) is a card, `ToolbarCard`
  (`Ad.Surface.Toolbar`: card fill, 1 px card stroke, radius 8, padding 4,2; margin 8,0,8,8). The workspace
  (margin 8,0,8,8) is three panels of `Ad.Surface.Panel` (layer fill, 1 px card stroke, radius 8, padding 4) on the
  window background: `TreePanel` around the tree and its drop-refused note, `DocumentPanel` around the tab strip
  and the document host, and `DetailsPane`, which lost its own background and left border. The two splitters are
  the gaps: transparent, `Ad.Size.PanelGap` wide (they were 8 px wide before as well – the theme's minimum width
  beat the declared 5). No clip, opacity mask or effect: children are rectangles and WPF does not clip them to a
  rounded border, but the corner of a rectangular child is inside an outline of radius 8 once the child is inset
  by 8 × (1 − 1/√2) ≈ 2.4 px, so 4 px of padding keep every child inside (and nothing is drawn through an
  intermediate surface, 4.3). Menu, connection strip, status bar, toasts and palette are untouched; no element
  was renamed, the first splitter got a name (`TreeSplitter`).
- **Widths.** The panels take 26 px from a row (the two margins of 8, and border 2 + padding 8 of the document
  panel). The document views are fitted to the old document width – the Watchdog feed is laid out so that its four
  required columns (600 px) just fit a feed of about 634 px at the default 1360 × 840 (comment in
  `WatchdogEventsView.xaml`), and its test wants 260 px for the event title at 1440 × 900 – so the tree column is
  254 instead of 280 by default: a document is exactly as wide as before at every window size
  (`DesignTokenTests.MainWindow_ADocumentIsAsWideAsBeforeThePanels`), and the tree's content is 244 px (36 less). The minimums (tree 160, documents 320, details 200), the details width the
  code-behind remembers (300) and `UpdateDetailsPane` are unchanged; no width is stored in the settings. The height
  is not compensated: a document is 26 px lower (toolbar card 6 + 2, bottom margin 8, panel 10).
- **Literal sizes of the V1 views.** `MainWindow`, `ConnectWindow` and `SettingsWindow` read `Ad.FontSize.*` and
  `Ad.Radius.*`. Values that changed: the object name in the details pane and the section titles of the settings
  15 → 14; the DN in the details pane, the number on the Watchdog tab badge and the "never stored" note of the
  connect window 11 → 12; the corner of the virtual list badge 3 → 4. Left literal on purpose: every glyph size of
  the icon font, and the radius of the two pills (connection badge 11, tab badge 9; a pill's radius is half its
  height, the same as the chip toggle 13 at height 26).
- **Column header height.** A Fluent key cannot be given a token in XAML (a number resource cannot refer to another
  resource, and the alias is out, see above), so the attached property `b:Density.ColumnHeaderHeight` on the list
  writes `Ad.Size.ColumnHeader` under the theme's key `GridViewColumnHeaderMinHeight` into the list's own
  resources. Used by `ObjectListView`; the other 35 XAML files with the literal override follow with their stages.
- **Row heights are untouched.** The object list rows are `ObjectRowStyle` (based on the theme's grid view item
  style): `Height` 26, `MinHeight` 0 (the theme's 40 switched off), margin 0, padding 2,0 – equal to `Ad.Size.Row`
  but still literal; the Watchdog lists use `Wd.ListRow` with 28. Tree rows have no height rule (padding 2).
- **Setting *Background*.** `AppSettings.WindowBackground` (`WindowBackgroundPreference`: `Theme` – the default and
  what a missing or unknown value loads as – or `Solid`), chosen in *Settings › General › Appearance › Background*
  under *Icons*. `Services/WindowBackdrop.Apply` sets the application context switch
  `Switch.System.Windows.Appearance.DisableFluentThemeWindowBackdrop` for `Solid` and leaves it alone otherwise.
  It runs in `AppHost.InitializeAsync` – after the settings were loaded, before `AppearanceService` applies the
  theme mode of the settings and before any window exists – the same in the application, the smoke test and the UI
  tests. The theme reads the switch when the first window gets its style (a data trigger of the window style) and
  its backdrop (`WindowBackdropManager`, cached), not when `ThemeMode` is set in `App.xaml`, so this is early
  enough; a later change of the setting waits for the next start, which the hint under the box says. The JSON
  converter of the icon style became the generic `TolerantEnumJsonConverter<TEnum>` and serves both settings.
- **Settings window.** With the two appearance choices of V1 the content of the *General* tab is about 900 px high
  (added up from its XAML: six sections, not measured), more than a small or scaled screen shows, and a window
  sized to its content cannot be scrolled; the tab now scrolls at 600 px like the *Messages* and *Computers* tabs.
- **Tokens without a user yet:** `Ad.Size.Control`, `Ad.Size.Row`, `Ad.Size.PointerTarget`, `Ad.FontSize.Compact`,
  `Ad.FontSize.Title` and `Ad.Radius.Pill` are defined for the next stages (density of controls and rows, page
  header, pills).
- **Not done here:** `Themes/Watchdog.xaml` and the views outside the four of V1 keep their literals (source test
  G6 comes when they are converted); `Ad.Text.Compact` as a text style; the page margin `Ad.Space.Page` in the
  views; the double inset where a document view has its own 8 px margin inside the panel (page skeleton, V3).
  Nothing of this increment was seen on a screen: whether Mica shows through the panels as intended, the look of
  the 8 px gaps on hover, and the settings window height need the CI screenshots and a Windows 11 machine.

#### V1c as built (first motion)

The third increment of V1: the motion tokens, the one switch, the setting and the first four places that move. No
structure change, no element renamed.

- **Decision: motion is started from code, not written in XAML.** There is no `Storyboard`, no animation element
  and no visual state of ours in any XAML file. A storyboard inside a template is frozen with the template and
  cannot take a duration that is read when the motion starts, and reduced motion must set the final values directly
  (5.4), not run a zero-length storyboard; code does both in one place. So `Behaviors/Motion.cs` holds attached
  properties that start `DoubleAnimation`s with the durations, offsets and easings of `Themes/Motion.xaml`, read by
  key each time a motion starts, behind one switch (`Motion.IsEnabled`). The views only say *what* enters
  (`b:Motion.Entrance="Page"`), never how long or along which curve.
- **Tokens.** `Themes/Motion.xaml`, merged after `Tokens.xaml`: the table of 5.1 as resources – twelve `Duration`
  entries (`Motion.Hover` 83 ms · `Press` 120 · `Swap` 150 · `Fast` 167 · `Appear` 250 · `Disappear` 167 ·
  `Entrance` 200 · `Expand` 333 · `Collapse` 167 · `Highlight` 2 s · `Shimmer` 1.6 s · `HoverIntent` 500 ms),
  three offsets (`Motion.Offset.Page` 24 · `Panel` 8 · `Toast` 16 – the toast offset is the 16 px of catalogue
  row 7, a token now) and three easings (`Motion.Ease.Enter` cubic ease-out · `Exit` cubic ease-in · `Change`
  quadratic ease in-out; easing functions, not key splines). Used so far: `Hover`, `Fast`, `Appear`, `Disappear`,
  `Entrance`, the three offsets and the three easings; the other durations wait for their stages.
- **The one switch.** `MotionPreference` (`FollowWindows` – the default and what a missing or unknown value loads
  as – `On`, `Off`) in `AppSettings`; the pure rule `MotionRules.Effective(preference, windowsAnimations,
  hardwareAccelerated, forcedOff)` in `AdMng.Presentation/Motion`; `Services/MotionService` (application-wide
  singleton like `IconStyleService`, fed by `AppearanceService`) evaluates it with
  `SystemParameters.ClientAreaAnimation` and the rendering tier (`RenderCapability.Tier >> 16` above 0), follows
  both while the application runs (`SystemParameters.StaticPropertyChanged`, `RenderCapability.TierChanged`) and
  publishes the answer as the static `Motion.IsEnabled`. The flag is false while no service exists, so an element
  created without the host never animates. Forced off for the whole run: the environment variable
  `ADMNG_UI_TESTS=1`, `--smoke-test`, and `MotionService.ForceOff()`, which the smoke test and the UI test host
  call before the first window. The switch is read when a motion starts: switching it off lets a running motion
  (at most a quarter of a second) end and applies from the next one.
- **Reduced motion.** With the switch off every behaviour sets the natural final state directly – no clock is
  created at all; a dismissed toast is removed at once, as before V1c. Nothing is ever started on an element that
  is not visible. Progress bars are untouched. The theme's own storyboards (expander, combo box, scroll bar) are
  not gated, as 5.4 says.
- **Behaviours** (`Behaviors/Motion.cs`). They animate only `Opacity` and a `TranslateTransform` the behaviour
  puts on the element (an element that has a render transform of its own is not moved), never a size or a margin,
  and never touch `IsHitTestVisible` or `IsEnabled`. When a motion ends its clocks are removed
  (`BeginAnimation(property, null)`) and the transform is taken off: the element has its base values again and
  `HasAnimatedProperties` is false – nothing is left for scrolling or a screenshot to meet. A new motion replaces a
  running one where it stands.
  - `Motion.Shown` (bool): the hover layer – opacity to 1 or 0 over `Motion.Hover` with `Motion.Ease.Change`. At
    the end the value is written as a plain local value and the clock removed (the clock does not hold it).
  - `Motion.Entrance` (`MotionEntrance`: `None`, `Page`, `Panel`, `Toast`) with `Motion.EntranceTrigger`: plays when
    the element becomes visible (also when it is loaded visible) and when the trigger changes to a value that is
    not null. *Page*: rises by `Offset.Page` over `Motion.Entrance`, moved and never faded (a fade draws the subtree
    through an intermediate surface and the text of a list loses ClearType meanwhile). *Panel*: fades in and rises
    by `Offset.Panel` over `Motion.Fast`. *Toast*: fades in and slides in from the right by `Offset.Toast` over
    `Motion.Appear`. All with `Motion.Ease.Enter`.
  - `Motion.Leaving` (bool): fades out and slides right by `Offset.Toast` over `Motion.Disappear` with
    `Motion.Ease.Exit` and holds that end until the owner removes the element – the one place that keeps a clock,
    on an element that is about to go. An element on its way out does not enter again.
- **Where it moves.**
  1. *Icon buttons* (catalogue row 1). `Ad.IconButton` – and with it `Ad.SmallIconButton` and `Ad.CopyButton` – has
     the one control template of ours: a transparent border, inside it the border `HoverLayer`
     (`SubtleFillColorSecondaryBrush` with a 1 px outline of `ControlStrokeColorDefaultBrush`, opacity 0,
     `b:Motion.Shown` template-bound to `IsMouseOver`) and the content. The outline is for High Contrast: there the
     subtle fills are the button face colour, usually equal to the window colour, and the control stroke is the
     button text colour; in light and dark it is 6–7 % of black or white.
     Pressed switches the layer's fill to `SubtleFillColorTertiaryBrush`, disabled sets the content to
     `TextFillColorDisabledBrush`; neither is animated and no theme brush is ever animated. The style is still
     based on the theme's button (focus visual, sizes, tool tip on a disabled button). Seen at rest: a disabled icon
     button lost the theme's faint fill and outline and shows only its dimmed glyph; on hover the fill is the
     subtle one instead of the button fill, 1 px inside the button's edge (inside the transparent border).
  2. *Document* (row 4). The container of a document in `DocumentHost` has the page entrance (a style setter after
     the visibility setter). It becomes visible when its document is opened or its tab is chosen – and when the
     window is shown; nothing inside a document changes it, so a refresh, paging or a selection never replays the
     entrance (rule 3 of 5.3). `DocumentHost` clips to its bounds (`ClipToBounds`), because the document starts
     24 px below its place. The header and toolbar fade of row 4 waits for the page header of V3.
  3. *Details pane* (row 5). The pane's content (`DetailsPaneContent`, a name added for it) has the panel entrance:
     it plays when the pane is opened (Ctrl+D, or a tab with objects after the Watchdog tab), not when the selected
     object changes.
  4. *Toasts* (row 7). The root of the toast template has the toast entrance and `b:Motion.Leaving` bound to the
     new `ToastViewModel.IsLeaving`. `NotificationService.Dismiss` marks the toast as leaving and removes it after
     `Motion.Disappear` (a dispatcher timer; the same token the animation reads); with motion off, after the window
     closed, and when room is made for a new toast (the limit of four holds at every moment) it removes at once.
     Dismissing twice or while leaving does nothing more.
- **Setting *Motion*.** *Settings › General › Appearance › Motion* under *Background* (`MotionBox`, `MotionHint`):
  *Follow Windows*, *On*, *Off*; applied as soon as the settings are saved.
- **Where this differs from the plan of section 5.**
  - *Pressed goes through `Motion.Shown`.* The behaviour sets the layer's opacity as a local value, and a local
    value outranks a template trigger; a trigger that set the opacity itself would stop working on a button the
    pointer had visited. So the pressed trigger sets `b:Motion.Shown`, and a press from the keyboard (no pointer
    over the button) fades the layer in over `Motion.Hover` instead of showing it at once; the pressed fill
    switches at once. `Motion.Press` (the small scale of the reference) is not used.
  - *No visual states* – see the decision above; `CommonStates` of row 1 are a template binding and two triggers.
  - *Only the icon button.* `Ad.IconToggleButton`, `Ad.ChipToggleButton` and the dialog buttons keep the theme's
    templates in this increment: their checked and accent states are the theme's business, and a template of ours
    would have to redraw them.
- **Tests.** Presentation (run on Linux): the rule table, the settings round trip and unknown values, the view
  model choice, the texts. UI tests (`MotionUiTests`, Windows CI only, written without a screen): the tokens, the
  service, each behaviour with motion off (final values, `HasAnimatedProperties` false) and on (a test switches the
  flag on in a scope and asserts that an animation was started, never a frame), the template, the main window
  wiring and the toasts; the end of a motion is asserted against a clock of the test's own and skipped where
  animation clocks do not advance. `ScreenshotWriter` asserts that the switch is off when a picture is taken.
  Source tests: rule 6 of 5.3 (`XamlSourceTests.NoViewWritesAMotion`) and
  `MotionDictionary_IsTheOnlyPlaceOfDurationsAndEasings`, which also forbids storyboards in the dictionaries; the
  documented Fluent brush set has 27 keys (`ControlStrokeColorDefaultBrush`, `SubtleFillColorTertiaryBrush` and
  `TextFillColorDisabledBrush` added).
- **Left for V2 and later:** the action button and its content swap (row 2), the status line (3), transient
  surfaces (6), the "look here" highlight (9), the skeleton (10), the ring (11), the area indicator (12), the
  refused drop (13); hover feedback in the toggle and chip templates, the dialog buttons and cards; the header and
  toolbar fade of the page entrance; whether a remote session should default to off (open question 6).
- **Not seen, to confirm on Windows:** nothing of this was seen moving. Open: how sharp the text of a list stays
  while its document is moved (row 4's "to confirm in V1" stands); how much of the entrance of a *new* document is
  seen – its clock starts when the container becomes visible, so a first layout that takes as long as the entrance
  shows only its end (it never delays input, but may show no movement); the look of the subtle hover and pressed
  fills on the toolbar card, and of the outline alone in High Contrast.

### V2 – Feedback: status line, command shape, action button (L)

**Built.** Stage V2 is built and closed: V2a (the model and the controls, two pilot pages), V2b-1 to V2b-4 (the sweep over every
view, by area) and V2b-5a and V2b-5b (the old banners removed, then the owner's decisions built: the Stop that finishes the object in
progress, the delay before "Working", the throttled announcement of a summary, the glyph of a note, the status pill, the empty state and
the skeleton, taskbar progress and the close question; the glyph of a note was withdrawn again in 0.16.1). Every item of the scope
below exists and has a use. The figures are in *Counts* of *V2b-5b as built*; what is still open - the owner's questions and two things
to do - is *What is still open after V2*, below. The exit criteria are met as the as-built blocks define them (every page
that has something to say has exactly one line, counted by a source test; an operation shows its state within the 150 ms of the line and
the button that started it at once), and **by tests, not by looking: nothing of the stage was seen on a screen** (the *not seen on a
screen* part of every block).

- **Scope:** `PageStatus` and `OperationScope` in Presentation (with the session-log copy and the value-free log
  template); controls `StatusLine`, `ActionButton`, `StatusPill`, `EmptyState`, `Skeleton`; taskbar progress; the
  close question tied to running activities; replace `Ad.ErrorBar`/`Ad.WarningBar` (106 uses in 54 files),
  first in the shell, object lists and property sheet, then area by area; wording rules of 4.5 applied to the
  status strings.
- **Files:** `Presentation/Infrastructure` or `Services`, `Presentation/Changes`; `Controls/`, `Themes/`; most
  feature folders; `Strings*.resx`.
- **Tests:** view-model tests of status and operation scope (the bulk); one UI test per control; "cancel returns
  control" per long operation; tests that looked for the old banner elements follow.
- **Screenshots and docs:** pictures that show banners; a short "How AD Manager tells you what happened" section in
  the guides.
- **Exit criteria:** G2 and G3 of section 1; no window shows two banner styles.
- **Risks:** width of the sweep; many strings in two languages.

How the as-built record reads (cut in 0.16.1, audit DLR-10): each increment has its decisions, a table of what each window's
line says, its open questions and what was not seen on a screen, under its own headings. The numbered lists that code and
other docs cite keep their numbers – *Foundations* (V2b-1), *Dialogs* (V2b-2), *Group Policy documents* and *The windows*
(V2b-3), *Areas* (V2b-4). The narration of how a rule was proven by script, the lists of renamed and adapted tests, the
per-unit recounts and the Windows-run diaries were left to the commit messages (`git log -- docs/dev/v-interface-renewal.md`).
The reader's guide for whoever writes the next view is [v2-status-controls.md](v2-status-controls.md).

#### What is still open after V2

Until the end of V2b-5b this was *What V2b-5 has to do*, the list of what was left of the V2 scope when the sweep of V2b was
over: items 1, 2 and 8 were done in V2b-5a, items 3 to 7 and 9 in V2b-5b after the owner's decisions; what was done is not
repeated here.

- **Taken, no longer open.** The status line keeps its band of about 28 px also when it has nothing to say (decision 3 of
  V2b-5b; open since V2b-1 in every view with a line). The Stop of an execution finishes the object in progress (1); a changed
  summary is announced politely and throttled (2); a note may choose its glyph from the closed set (4; withdrawn in 0.16.1); the
  delay of about 150 ms before "Working" (5); `StatusPill`, `EmptyState` and `Skeleton`, each with a first use, taskbar
  progress and the close question of a running write (6). The "as of" text belongs to the summary as its detail, counts first
  and the time and the place last (V2b-3, *Group Policy documents* 15, followed by readiness and PKI). A hosted flow has the
  line of its host and a view with nothing but notes none. *Recalculate*, the sources of the central store, the three tests of
  the settings, the source buttons of the wizard, *Validate*, *Reload* and the preview buttons of the Watchdog stay plain
  buttons with the Stop in the line – they never had a Stop of their own and share a holder with other buttons. After a
  stopped recompute of the wizard *Podgląd* plans from a current computation (the plan step computes again, and refuses when
  it cannot). The results of the exact last logon, the sites and the ping of the computer review are results of the line. A
  window whose pages differ in what they need says each state on the pages it is true for.
- **Still to do** (decided, not built): a mark in the tab header of a page that reads or failed while it was not shown (6.7);
  today a failed tab says so only when it is selected.
- **Still to do** (found in the review of 0.16.1, rare): `EmptyState` passes the focus on with `target.Focus()` also when only
  the window's focus was on its action and the keyboard focus is in a menu or a tool bar (a focus scope of its own) – a list
  that fills in the background then takes the keyboard focus out of the menu. Fix: `Focus()` only when the keyboard focus is
  on the action, `FocusManager.SetFocusedElement` otherwise, with a `ToolBar` case in `EmptyStateUiTests`. (It also focuses
  the `ListView` itself, where `ObjectListView.FocusList` would focus the selected row.)
- **Still the owner's – from V2b-5b.** Questions the four units left, to be answered after the screens were seen; none of them
  blocks R1 or V3:
  1. *Sequential plans.* "Finish the object" is not "finish the action": a new Group Policy object is the container with its
     files, the Machine and User containers and the link, so a Stop between two of them leaves a GPO that the undo has to
     remove (as before V2b-5b). Should a sequential plan finish as a whole?
  2. *The list of background operations* says only "Cancelled" for a stopped execution, with its counters; should its row say
     "stopped: 1 of 2" as the line does?
  3. *Stop in the line for a write.* What held Apply of the property sheet and OK of "New Object" back – the half-done
     account – is gone. Should they offer Stop in the line now? (Closing them during their write says "still working", which
     is true.)
  4. *The selection in the announced summary.* The summary of the object list and of the search tab carries "· N selected", so
     a selection that changes the text is announced after the quiet time. Should only the count of the list be told? To be
     decided after use with a screen reader.
  5. *The replication note* of the results of the bulk wizard – **decided in 0.16.1** (the owner's answer to audit ACV-7): an
     `Ad.Note.Info`, glyph and colour (its style switched by a data trigger); `c:AdNote.Icon` is removed.
  6. *Other empty lists.* The event logs, the failed logons, the PKI security review, the Group Policy diagnostics and the
     clean-up keep the `ListNote` that names the filters that hide the rows: should each become an `EmptyState` with an action
     of its own? And is the sentence of the `EmptyState` enough in the Find window, where the list has no line of its own and
     the line of the window says what the search did?
  7. *More pills.* Should the findings of the PKI security review and of the Group Policy diagnostics, and the channel and
     domain controller rows of the Watchdog status (narrow columns, the state in a tool tip), get a `StatusPill`?
  8. *A write on a page that is not in front* (the Korespondencja send on the *Sending* tab while another tab is shown) is asked
     about when the window is closed but is on neither the line nor the taskbar button. Should the button follow the busiest
     holder of the window instead of the line?
  9. *The main window asks twice in one case* – **decided by D-A:** one dialog about the writes of its tabs, of the windows it
     owns and of the connection's background work; the generated passwords and unsaved tabs keep their own questions after
     it. A write that cannot be stopped in an owned window (a property sheet that is saving) still keeps the main window open
     and says so.
  10. *The wait after Yes* – **decided by D-A:** the way not to wait is *Close and continue in the background* for an execution
      that may go on without its window; *Stop and close* still waits with no time limit (the owner's rule "never kill a write
      mid-step").
- **Still the owner's – from V2b-3 and V2b-4:**
  - whether the caution glyph of the notes that state how complete results are is too loud, and whether the information note
    of the templates in the secondary text colour is enough;
  - whether the press-time answers of the editors ("Type a name or choose one from the list.") and the answers to the profile
    commands of the wizard belong in the line, cleared by the next edit, or next to their buttons;
  - whether a domain without a central store offers *Update templates…* as the action of a state that lasts;
  - whether the accent "Changed settings: N (not saved)" under the title of an editor stays now that the summary says it;
  - whether a stopped remote action offers a link that reads the status of the computer;
  - whether the line names the sources a run could not read when the coverage panel shows the same in rows;
  - whether *Check again* of readiness is two actions for its two causes;
  - whether the failure of the templates' account count is an attention or an error; whether the HTTP check and the LDAPS
    probe also say "done" in the line; whether *Refresh* is the Cancel of a read the operator did not start; whether the
    sentence about HTTP addresses belongs in the line; whether a stopped security check keeps the count of its findings;
  - whether the Watchdog's stopped read of the feed keeps the old rows; whether the toast after a save, an acknowledgement and
    "Wyślij teraz" is still needed; whether the rollout mode is a state of the line; whether a connected card says
    "Połączono"; whether a test may replace the running test of another editor;
  - from the Korespondencja window: whether the reasons before a send, the address of a test and the errors of saving files
    leave their dialogs for the line; whether the footer keeps the state of Outlook next to the pages that say it; whether the
    message page needs a holder; whether the preview from Outlook says "done"; whether the journal that cannot be used belongs
    in a note of two pages instead of the line of every tab.
- **Still open in the controls and the model** (known limits, no decision asked yet):
  - *The same message on two pages:* switching between two tabs that say a message of the same key changes the text without
    the entrance motion and without a live region event (the control compares kind and key).
  - *Reports are not coalesced:* an operation that reports per object (planning thousands of objects) updates the line as
    often.
  - *Reads that take no token:* the containers of the tree (the main window and the container picker – the picker's read
    therefore has no Stop), the two short reads before a send, the checks of "New Object".
  - *Said twice, or said elsewhere:* the toast of the main window after an execution, a restore or a send repeats what the line
    of the window that ran it says; an export and a copy to the clipboard still answer with a toast in every converted window,
    not in its line (also the toast after a backup, which is all the operator learns when the backup window closes itself,
    and the eleven press-time answers of the two Group Policy editors, which were sorted and left).
  - *Buttons whose operation is stopped in the line only:* the test message, the three tests of the settings, *Find Now* and
    *Check Names* of the object picker (and its OK), *Save changes…* of the two editors, *Recalculate*, *Browse…* of the backup
    window, the six sources of the central store window – plain buttons with the Stop in the line for now (above: they never
    had a Stop of their own and several action buttons over one holder each need a flag); 6.7's "cancel where you started"
    would make them action buttons, which is the owner's to ask for.
  - *Long results in narrow dialogs:* a failed connect with its advice does not fit three lines at 560 px – a shorter advice for
    the line, or a fourth line.
  - *A window without a session:* the lasting "session ended" takes the place of the summary and covers what the page in front
    says, so counts that are still true (the session log, the report of a send; in the message window the counts of the
    preview and the report) are not shown, nor is what the editor says about a paste (the remarks of the paste under the
    content still are). To be decided with the rest of "what a window without a session still does".
  - *A failed read in the tree* is said by the line of the container picker only for the selected container; a container
    opened with its expander alone, and every container of the main window's tree, says it with a glyph in its row.
  - *Tab order:* in the dialog-like windows and the dialogs the status line is declared after the footer (as in the Find
    pilot), so its link and close button follow the footer buttons – to be put right with the page skeleton of V3 (section 7).
  - *Language:* the property sheet computes its lasting state from its conditions and says it again after a language switch;
    the Group Policy windows do the same for the states they compute (a conflict under the edits, "changed elsewhere", the end
    of the session, the summary); in the other converted windows a failure that lasts keeps the language it was said in, and
    only "the session of this window ended" and "not connected" follow the switch at once. A result – "Central store
    updated…", a stopped backup – always stays in the language it was said in. The Connect window and the filter builder and the saved view editor
    do not follow a switch at all (they are modal, and the settings cannot be opened over them).
  - *Tests:* summaries show the time of day, so README pictures of converted windows differ with every screenshot run – a fixed
    clock for the UI tests would end that.


#### V2a as built (status line and action button)

The first increment of V2: the model of "what a page says", the two controls that show it, and two pilot pages.
Everything else kept its banners until V2b; `StatusPill`, `EmptyState`, `Skeleton`, taskbar progress and the close
question came in V2b-5b.

##### V2a: the model and its decisions

- **Model** (`AdMng.Presentation/Feedback`, no WPF type). `PageStatus` is the immutable value: a kind (`Idle` – the
  neutral summary – or one of the four severities `Working`, `Done`, `Attention`, `Error`), the text for the screen, a
  `PageProgress` (indeterminate or a fraction, only for `Working`), at most one `PageStatusAction` (label and
  command), `CanClose`, and the copy for the diagnostic log (`PageStatusLog`: message key, counts, `ResultCode`). The
  fixed title is not part of the value: the view takes it from the kind (`PageStatusText.Title`), so no page can give
  a severity another name. `PageStatusHolder` is the observable holder a page view model owns
  (`IHasPageStatus.Status`): `SetIdle` (the summary, shown whenever nothing else is), `Begin` (an operation), `Show`
  (a result), `Clear`, and the commands `CloseCommand` and `CancelCommand` (V2b-1 added `SetLasting` and `Front`).
  `OperationScope` is one running operation: `Token`, `Report`, `Cancel`, `Complete…`, `Dispose`.
- *No hub and no service.* 6.8 planned a per-connection "page status hub". A status never leaves its page (what
  finished elsewhere is a toast, what runs in the connection is the activity list), so the holder is created by the
  page view model and dies with it; nothing was added to `ConnectionLifetimes.cs`. The only thing that comes from the
  connection scope is the logger, through the scoped `ObjectListServices.StatusLog`.
- *A second operation replaces the running one* (its token is cancelled, what it says later is ignored): a new
  location, F5 or a sort must take effect at once, and refusing would make navigation wait for a 50,000 object
  container. A page whose operation must not be interrupted keeps its command disabled while it runs – the command's
  business, not the holder's.
- *"Working" exists only through a scope.* `Show` refuses a `Working` status; `Begin` is the only way in, and a scope
  that is disposed without a completion ends as the summary. With `using var scope = Status.Begin(…)` no path out of a
  method can leave the page in "working".
- *Cancel answers first.* `Cancel` puts "Stopping…" on the page and only then cancels the token; the operation still
  ends itself (normally as `Attention`: what was stopped and what to do). The first completion stands; a second one, a
  report after the end and everything a replaced operation says are ignored.
- *Threads.* The holder is a UI-thread object like every view model; a scope may be used from any thread and hands what
  changes the page to the UI dispatcher.
- *The log copy cannot carry a value* (rule 1 of `CLAUDE.md`). `PageStatusLog` holds a resource key and numbers;
  `ResultCode` can only be made from numbers and names the program produced (LDAP result code, Win32 error, error kind,
  exception type – never a server message). Every new message that is not the summary is logged once with the key as
  the event name (event ids 5200 + kind; error, warning, information, debug by kind); a new count of the same message
  is not logged again. `PageStatus.ToString()` is the kind and the log copy.
- *One shape of a text.* `PageStatusText.Failure(tried, reason, next, code)` builds "what we tried: why it failed. What
  to do next. (code)"; `PageStatusText.Objects` and `Count` form counts with the plural rule the program already had
  (`CorrespondenceText.Plural`: one, few, many – 1 obiekt, 2 obiekty, 5 obiektów); `PageStatusText.Name` is what a
  screen reader hears ("Error: …").
- **Strings.** The block *V interface renewal (V2)* of `Strings.resx` / `Strings.pl.resx`: the four titles (Working /
  Trwa, Done / Gotowe, Attention / Uwaga, Error / Błąd), "Stopping…", the name of an empty line, the three plural forms
  of "object", the texts of the pilots (`List.Status.*`, `Find.Status.Hint`). "Stop", "Retry", "Refresh", "Cancel" and "Close" are the existing keys.
- **Motion and tokens.** `Motion.Swap` (catalogue row 2: one content of a swap, shown or hidden over `Motion.Swap`),
  `Motion.Play` with `MotionEntrance.Status` (row 3: fade and rise by `Motion.Offset.Panel` over `Motion.Appear`,
  played once from code) and `Motion.Turn` (row 11: the ring, once per `Motion.Ring`, 1 s). `Turn` is the one motion
  not behind the switch – progress is information (5.4) – so its caller turns only while visible.
  `Ad.Size.StatusLine` (28) in `Themes/Tokens.xaml`.

##### V2a: the controls and their decisions

The rule "only string keys in `Controls.xaml`" holds for our own controls: `StatusLine` and `ActionButton` take
`Ad.StatusLine` and `Ad.ActionButton` by a resource reference set in their constructors.

- `ProgressRing` – the theme has none. A light element (no template, outside UI Automation): a faint full circle and
  an arc in the inherited text colour – a quarter that turns while the progress is not known, or the part done,
  standing still. It turns also with motion off and has a clock only while it is active *and* visible (`IsTurning`).
- `StatusLine` – shows a `PageStatus` in a band of `Ad.Size.StatusLine`, always present (since V2b-1 a result wraps to
  three lines at most): the picture of the severity (`Icon.StatusInfo`, `StatusOk`, `StatusWarning`, `StatusError`
  through `AreaIconView` at 20 px, glyphs as fallback; the ring while an operation runs), the fixed title in
  semibold, the message with an ellipsis and the whole text as its tool tip, the action as a link (`Ad.LinkButton`:
  accent text colour *and* an underline), and a close button (`Ad.SmallIconButton`, 24 × 24) only for what may be
  closed. Summary and running operation have no fill, the summary is in the secondary text colour; done, attention
  and error have the theme's status backgrounds. The control computes read-only properties (`Kind`, `Title`,
  `Message`, `IconKey`, `IsWorking`, `HasAction`, `CanClose` …) and the template only lays them out. It is a live
  region (`AutomationControlType.StatusBar`, name "Error: …", "Status" when empty): polite for summary, working and
  done, assertive for attention and error; a new message raises the live region event, a new count of the same message
  does not (a changed summary does since V2b-5b – once, after a quiet time). Its own words follow a language switch at
  once.
- `ActionButton` – a `Button` with the theme's template and a content template with three contents in one cell: its
  content (with an optional `Glyph`) at rest, ring + "Cancel" while the operation runs, ring + "Stopping…" after that.
  All three stay in the layout and differ only in opacity (`Motion.Swap`), so the button has the width of its widest
  state and nothing animates a size. A press at rest runs `Command`, while running `CancelCommand`, while stopping
  nothing.
- *Bound through plain properties* – `Command`, `CancelCommand`, `IsRunning`, optional `IsCancelling` – not through a
  scope-producing command: a page adopts the button by changing its XAML only, with or without a holder. With a holder
  the flags are `Status.IsWorking` and `Status.IsCancelling`; without one the button remembers that Cancel was pressed
  until the operation ended or the view model reports that the cancellation is over while something still runs.
- *It keeps the keyboard focus by staying enabled* while the operation runs, whatever the start command says
  (`IsEnabledCore`), and for one dispatcher turn after the press and after the end (WPF looks for a new focus at input
  priority; the hold ends at background priority). "Stopping…" is an enabled button that ignores the press and is not
  hit-test visible; UI Automation is told that it is not enabled.
- *Enter starts, it never cancels.* As the default button it gets Enter from anywhere in the window; while the
  operation runs that is ignored unless the button itself has the focus.
- *UI Automation:* a normal button and a leaf, named by what a press does now – "Find Now", "Cancel: Find Now",
  "Stopping…".
- *One trigger per property in the content template:* two data triggers that set the same property fall back to the
  template's value between them, and the behaviours start a motion on every change; each busy content and ring is
  switched by exactly one trigger, the content at rest by `IsBusy`.

##### V2a: the pilots

| Page | What the line says |
|---|---|
| Object list (`Views/ObjectListView.xaml`, `Lists/ObjectListViewModel`) | The element `PageStatus` between the header and the filter chips, full width, over `Status.Current`: the summary (`StatusText`, the selection joined by " · "); a load as the operation ("Reading “Kraków”…", then with the objects read so far; Stop – the load's token is the operation's); a stopped load as attention with Refresh; a failed load as an error with Retry that cannot be closed; a deleted container as a lasting attention; a virtual list's page error. `StatusText`, `SelectionText` and `CancelLoadCommand` are unchanged for their other users. The loading row and the error bar are gone, so the rows no longer move when a load starts or ends (they start 30 px lower). |
| Status bar of the main window | `ShellViewModel.StatusBarText` / `StatusBarSelectionText` are empty for a tab that is `IHasPageStatus` and equal to `StatusText` / `SelectionText` for the others. Connection, domain controller, security, activities, version and the virtual list badge stay. |
| Find window (`Views/FindWindow.xaml`, `Dialogs/FindViewModel`) | One line at the top over the results list's holder (`FindViewModel.Status` is `Results.Status`): what to do before the first search, the running search, the summary, a stopped or failed search, and the lasting error that the session of the window ended. The list inside has no line (`ObjectListView.ShowStatusLine="False"`). *Find Now* is an action button over `FindNowCommand` / `StopCommand`; the separate *Stop* is gone. |

##### V2a: where it differs from the plan

- *Catalogue row 2:* no visual states – one attached property per content and data triggers (the decision of V1c).
  *Row 3:* only the entrance of the new message; the old message does not fade out first, because the line would have
  to keep showing a status the page no longer has.
- *Section 7* said "polite for working and done, assertive for errors": attention is assertive too; the summary is
  polite (announced when it changes only since V2b-5b, decision 2).
- *6.7, progress:* in the action button and the status line; the tab header keeps its loading mark; the taskbar came
  in V2b-5b.
- *4.1:* one more Fluent brush in the closed set, `SystemFillColorSuccessBackgroundBrush` (28 keys). In High Contrast
  the status backgrounds are the window colour: the severity is told by the glyph and the title alone.

##### V2a: tests

Presentation (Linux, the bulk): `Feedback/PageStatusTests`, `PageStatusHolderTests`, `Lists/ObjectListStatusTests`,
`Dialogs/FindStatusTests`. UI (Windows CI, properties and view model state, never pixels): `ProgressRingUiTests`,
`StatusLineUiTests`, `ActionButtonUiTests` (with `LanguageScope`, `MotionScope`, `ControlHost`), `StatusLinePilotTests`.
Source rule: `XamlSourceTests.APageWithAStatusLine_SaysItsStatusThere_AndNowhereElse` – a view on `PagesWithAStatusLine`
has exactly one status line named `PageStatus` over `Status.Current`, and a view with a status line must be on the list.

##### V2a: not seen on a screen

The look of the line on the status backgrounds in light and dark and in High Contrast; whether the info picture next to
the summary is too loud in a dense window; the ring at 14 px in a button and at 16 px in the line (stroke 1.75 and 2 px);
the cross-fade of the button contents and the entrance of a message; the width of the Polish "Zatrzymywanie…", which
makes *Znajdź teraz* wider than the buttons next to it; that a ring keeps its clock while the window is minimized (a
minimized window still counts as visible).

#### V2b: the sweep, in figures

At the end of V2a the XAML had 43 uses of `Ad.ErrorBar` and 58 of `Ad.WarningBar` in 51 files, and 65 progress bars
(counted by a script, comments excluded). Each increment took, as error bars + warning bars and progress bars:

| Increment | What | Banners | Progress bars |
|---|---|---|---|
| V2b-1 | seven core windows | 16 + 13 | 23 |
| V2b-2 | the twelve remaining windows of `Views/` and the rendered preview of a message | 10 + 9 | 10 |
| V2b-3 | Group Policy: ten documents and six windows | 7 + 17 | 8 |
| V2b-4 | the other seven areas, five units (`BulkCreate/` 3 + 5 and 2; `Computers/`, `EventLogs/`, `Readiness/` 2 + 7 and 7; `Pki/` 2 + 2 and 4; `Views/Watchdog/` 2 + 4 and 7; `Correspondence/` 1 + 1 and 3) | 10 + 19 | 23 |

**Left: no `Ad.ErrorBar`, no `Ad.WarningBar` and no status progress bar in any view.** The two style definitions went
in V2b-5a; the one progress bar of the row of an activity in `MainWindow.xaml` stays. Of the 72 banners sorted up to
V2b-3, 37 were status, 34 notes and one both (of 33 error bars 27 status and 6 notes – findings of a check that runs
while the operator types; of 39 warning bars 10 status, 28 notes, one both). The per-view lists of `XamlSourceTests`
(`PagesWithAStatusLine`, `ConvertedViewsWithoutAStatusLine`) hold each other out; the final figures are *Counts* in
*V2b-5b as built*. Document tabs dropped out of `StatusBarText` as they were converted (the ten Group Policy documents
in V2b-3; the event log documents, readiness, the four PKI documents and the Watchdog tab in V2b-4). The recipe of a
page is the foundations of V2b-1, for a dialog the *Dialogs* of V2b-2; the reader's version is
[v2-status-controls.md](v2-status-controls.md).

#### V2b-1 as built (the core windows)

Seven core windows in three units: unit 1 built what the sweep needs beyond V2a and converted the property sheet; unit
2 added the execution of a change plan as an operation (foundation 9) and converted the batch editor, the change plan
preview and the main window; unit 3 converted the AD Recycle Bin, the account review and the comparison of objects.

##### V2b-1: Foundations (what every later unit follows)

1. *Sort first.* Every `Ad.ErrorBar`, `Ad.WarningBar` and `ProgressBar` of a view is one of three things. **Status** –
   what the window did or is doing (reading, a read that failed, an operation that was stopped or finished, "the
   session of this window ended", "this was changed elsewhere"): it goes to the status line. **Note** – a sentence
   that belongs to one field or section and is true for as long as that content is shown (a validation text, a finding
   of the planner, "these mappings are weak"): it stays where it is. **Progress of a row** – how far one item of a
   list is: it stays in its row. The test: *is this the answer to something the operator just did, or to something the
   window is doing?* Then it is status. The same holds for what never was a banner: a count line of a page is its
   summary (`SetIdle`), an error text that reports a failed read is status.
2. *A state that lasts* – `PageStatusHolder.SetLasting(PageStatus?)`. "Could not be read", "was deleted", "is out of
   date" are true for as long as the page shows what it shows; with a second operation on the same page a plain
   `Show(…, canClose: false)` would be wiped by that operation and gone for good when its result is closed. The lasting state takes the place of the summary: it is
   said whenever nothing else is, cannot be closed, an operation and its result cover it for their time, and it is
   back when the result is closed or the operation ended without a message. A new state is said at once, also in place
   of a result; while an operation runs it is kept and said when the operation is over. Setting an *equal* state again
   (kind, text, action) changes nothing, so a view model has **one** method that computes the most important of its
   conditions and calls it whenever one changes (`PropertySheetViewModel.UpdateLasting` / `LastingState`). Only an
   attention or an error can last. `Show`/`Complete…` with `canClose: false` stays right for a page with one operation.
   Every window has one condition from its base class: `WindowViewModelBase.SessionEndedStatus`, "the session of this
   window ended", the first condition a window checks.
3. *Several sources in one window: the page in front* – `PageStatusHolder.Front`. A window whose tabs say something of
   their own gives **every page view model a holder** (the localizer, the dispatcher and the logger of the scoped
   services – `Services.Lists.StatusLog`) and tells **its own holder** which page is shown: `Status.Front =
   selectedPage?.Status`, before the page is activated. The one line stays bound to the window's holder; `Current` is
   then, in this order: (1) the window's own running operation, or its own error that cannot be closed; (2) otherwise
   whatever was said last, by the window or by the page in front, that is not a summary (a page says its status again
   when it comes to the front; a new count of the same message is not "saying it again"); (3) otherwise the summary of
   the page in front or, when it has none, of the window. A status that is not shown stays in its holder.
   `CloseCommand` closes what is shown in the holder that said it; a "Stop" in the line is the command of the holder
   whose operation it is. `IsWorking`, `IsCancelling`, `Operation`, `CancelCommand` are about the holder's **own**
   operation, so an action button binds to the holder whose operation it starts. A page in front may have a part in
   front of its own (the "All (nested)" list of the membership pages, through a two-way `SelectedIndex` binding). No
   hub and no service came back; nothing was added to `ConnectionLifetimes.cs`.
4. *Operations that must not replace one another.* `Begin` replaces the operation that runs on that holder. Two
   operations that can overlap live in two holders (the window and a page; a page and a part of it), or the second is
   refused by its command, or – when the second only *follows* the first – it waits for it and takes the line then
   (`WhenOverAsync`). Two holders when the two things belong to two places the operator can look at (a list and what
   is done with its selection, two tabs). An operation that *contains* a step that is an operation elsewhere does not
   begin a second scope (the read after Apply belongs to "Saving…", `PropertySheetViewModel._saving`). A "latest wins"
   token (`SerialCancellation`) is linked with the token of the scope.
5. *The shape of an operation.* `using var scope = Status.Begin(text, new PageStatusLog(key));` and the token from the
   scope. After every `await`: `scope.IsEnded` means replaced or disposed – say nothing, touch nothing. A cancellation
   with `scope.IsCancelling` is the operator's Stop: complete as attention – what was stopped, what the page may lack,
   and the command that starts it again as the action. A cancellation through a linked token (the window's read
   ended, a newer request) ends without a message. A failure that leaves the content empty or stale is the state of
   the page: `SetLasting(error with Retry)`, and the operation ends without a message. A failure that leaves the content
   as it was is a result: `CompleteError`. A result that is the content itself (a list that was read) is no message:
   set the summary. A flag like `IsLoading` is ended only by the operation that owns the page (keep the scope in a
   field and compare). A closed window disposes what still runs (`Status.Operation?.Dispose()`), its pages too.
6. *Words.* `PageStatusText.Failure(tried, reason, next, code)` for errors and for "what was skipped: why";
   `PageStatusText.Progress(localizer, done, total)` – "12 of 300" / "12 z 300" – after what it does ("Saving the
   accounts: 12 of 300…": no noun follows the numbers), with `PageProgress.Of(done, total)` and a log copy with the two
   numbers. The ring shows the part done and stands still; it stays one message. Reports are not coalesced: an
   operation that reports from a worker thread more than a few times a second reports per batch. New strings go to the
   block *V interface renewal (V2)* as `<Window>.Status.*` with one class of `L` per window (`L.PropertySheetStatus`);
   "Press Retry to try again." is the shared `Feedback.RetryNext`. Names of servers and objects are on screen only.
7. *Looks* (`Themes/Controls.xaml`; its header says where each kind of feedback goes). **Notes**: `Ad.Note.Info`,
   `Ad.Note.Attention`, `Ad.Note.Error` on a `ContentControl` whose content is the text (a wrapping `TextBlock`, which
   keeps its name and its live setting) – the glyph of the severity in its status colour, then the content; no fill,
   no border; each severity has its own glyph. **Action buttons**: `Ad.AccentActionButton` for the primary action of
   a window, `Ad.DialogActionButton` and `Ad.AccentDialogActionButton` with the metrics of the dialog buttons; another
   size is a local style based on `Ad.ActionButton` (`SmallActionButton` of the property sheet). The inline validation
   texts in the critical colour and the field findings of the property sheet were notes before and were not touched.
8. *Tests.* Presentation: record every change of `Status.Current` (kind and text) and assert the sequence; a slow
   domain controller is `FakeDirectorySession.Latency` (cancellable), a failing one `FailNext` or an exception from
   `BeforeOperation`. Never lower the latency while a call may still be on its way to it – hold the call in
   `BeforeOperation` instead. UI (Windows CI): one file per window in the style of `PropertySheetStatusUiTests`,
   asserting only states that last until the test changes them. The view goes on `PagesWithAStatusLine`.
9. *The execution of a change plan* – `Changes/ExecutionStatus`. A window that executes a plan through the coordinator
   says it with this one helper: `using var execution = ExecutionStatus.Begin(Status, Localizer, title,
   ConfirmationDomain, plan.Objects.Count);` **before** the step changes, every activity the coordinator hands to its
   `started` callback goes to `execution.Follow(activity)`, and the end is `execution.Complete(result, next, action)`
   or `execution.Fail(reason, code)`. Working: "Executing “Disable accounts” in contoso.test: 12 of 300…" (", failed: 2"
   once something failed) as one message whose ring shows the part done (the total is every object of the plan, as in
   the list of background operations). The Stop of the line and the Cancel of the action button cancel the activity;
   an activity cancelled in the list of background operations makes the line say "Stopping…"; an operation that merely
   ends never cancels the activity. Closing the window may let the execution go on without it (D-A, *D-A repair as
   built*): the run leaves the window (`IWindowRun`, `execution.LeftWindow`) and the coordinator says how it ended; a
   window whose result must stay says why with `execution.StaysWithWindow(...)`. Several activities one after another
   add up. Results name the domain (4.5): **done** "“…” was executed in contoso.test: 12 objects changed. The report is
   in the list of background operations."; **attention** when executed in part or stopped (objects done of how many,
   failed, that the one that ran was finished – V2b-5b – then the window's own advice and action); **error** when
   nothing was changed or the plan could not be executed (reason and result code). It only *says* what happens: the
   pipeline is untouched (rule 5).

##### V2b-1: what each window says

| Window | Holders | At rest | Operations | Results, states that last | Notes (stay in place) |
|---|---|---|---|---|---|
| Property sheet (`Views/PropertiesWindow.xaml`; `PropertySheets/`, the pages of `Computers/` and `Pki/`) | the window; a holder per page, in front while shown; the nested list a part of its page | "Read from dc01.contoso.test · as of 12:03:05" or the summary of the page in front ("Groups: 12", "Published certificates: 2", "No key credentials.", "5 objects") | the read of the object, with Stop; "Saving the changes to “…”…" without Stop; the read of a page (attribute editor, "All (nested)", the two reads of a computer's *Stan* page, the account check on all DCs), with Stop | done "The changes to “…” were saved in contoso.test. …", nothing had to be saved; attention: nothing saved and why, a save cancelled in the activity list, a stopped read (Refresh), not every DC answered; error: could not save, could not read a page (Retry). Lasting, most important first: session ended; could not be read (Retry) or no longer exists; deleted while open; read stopped (Refresh); changed elsewhere with pending changes (Refresh) | name mappings (weak, invalid) `Ad.Note.Attention`; planner findings, validation texts, read-only reasons unchanged. Line 8 px in; window 720 → 754 px |
| Batch editor and CSV import (`Views/BatchEditorWindow.xaml`; `BatchEditorViewModel`, `CsvImportViewModel`) | the window; the source of step 1 (`SourceStatus`: the selected objects – `_targetsStatus` – or `CsvImportViewModel.Status`), in front exactly while step 1 is shown (`OnStepChanged`) | step 1 "3 objects · User: 2, Group: 1" or "users.csv · 120 rows, delimiter: ;"; step 2 the summary of the preview (follows the include boxes); step 4 the counts | "Reading the selected objects (3)…" / "Reading “users.csv”…" with Stop (in the line); checking (Preview, Retry failed, the wizard's Undo) "Checking the changes: 120 of 300…" with Stop; step 3 the execution | stopped check: "…nothing was changed. Press Retry…"; failed check: error with Retry; step 4 done / attention with *Retry failed* / error. Lasting: the read of the selected objects stopped or failed (Retry – `ReloadTargetsCommand`); a file that could not be read; session ended | `OperationsError` (delete combined with others), the delete operation's warning, the two notes above the preview (the undo plan; what the wizard's undo deletes): `Ad.Note.Attention`; card messages, `MappingError`, field messages unchanged. Window 760 → 796 px |
| Change plan preview (`Views/ChangePlanPreviewWindow.xaml`; `ChangePlanPreviewViewModel`) – every Group Policy operation is previewed and executed here | the window | "3 objects, 9 steps on dc01.contoso.test." | the execution, with Stop (*Execute* is the action button and the default button) | done; attention or error with "The reasons are in the list of results." and, where something was made, *Undo*. Lasting: session ended | after Undo `Ad.Note.Attention` "The undo plan is shown…" while that plan waits (`IsRollbackNoteShown`); request notes and row warnings unchanged. The window cannot be closed silently while it executes (D-A). Window 700 → 736 px |
| Main window (`Views/MainWindow.xaml`) | none – the shell is not a page; a document says its status in its own line | – | – | – | activity row bar: unchanged (progress of a row); quick search: a `ProgressRing` in place of the magnifier and `AutomationProperties.ItemStatus` "Searching…"; status bar: a 14 px `ProgressRing` next to "Running operations: 2"; "Protected account (adminCount=1)" in the details pane: `Ad.Note.Attention` |
| AD Recycle Bin (`Views/RecycleBinWindow.xaml`; `RecycleBinViewModel`) | the list (`ListStatus`, in front while the list is shown – `OnIsPreviewingChanged`) and the window | "12 objects · 0.21 s · as of 14:35:02" (" · 3 selected"); in the preview "3 of 4 objects will be restored." | the read, "…: 1,500 objects so far…" (per batch), with Stop – *Refresh* is its Cancel whoever started it; "Checking the objects to restore (3)…" with Stop; the restore (foundation 9) | read stopped: attention with Refresh (a result); check stopped / failed with Retry (the same restore, the same place); restore done / attention (each reason once, three at most, "What was not restored is still in the list.") / error. Lasting: the failed read of the list (Retry); session ended or no session | the forest note: `Ad.Note.Info` with the Recycle Bin, `Ad.Note.Attention` without; the findings of the preview unchanged. Window 660 → 696 px |
| Account review (`Views/AccountReviewWindow.xaml`; `AccountReviewViewModel`, `PrivilegedAccessViewModel`) | the window and its two tabs (`AccountsStatus`, `Privileges.Status`), the tab shown in front (`OnSelectedTabIndexChanged`) | per tab "As of 12:00 · 1,234 accounts read · 56 accounts with findings" (" · 3 selected") | the check (*Check* runs the one of the tab shown) is the window's: "Checking the accounts in the scope “…”…: read: 1,200, with findings: 56…", the *Privileges* variant and its last step "comparing with similar accounts"; the exact last logon of the *Account state* tab, with Stop | said by the tab it was for: stopped – attention with *Check*; failed – error with Retry for as long as the tab shows what it left; exact last logon done "…read on 3 of 3 domain controllers. Accounts that are active after all: 2.", attention "…Could not read from: dc02.contoso.test (Access is denied).", stopped "…the list was not changed.". Lasting: session ended | *Privileges* `NoticeText` (what a grant source could not read): `Ad.Note.Attention`; hints and parameter validation unchanged. Window 840 → 876 px |
| Comparison of objects (`Views/CompareObjectsWindow.xaml`; `ObjectComparisonViewModel`) | one holder, operations one after another | the object of side B the tabs show ("Found: CN=…"); before the first comparison with several connections "Choose the other connection" | "Comparing “…” with the connection fabrikam.test · FABRIKAM\anna.zielinska…" with Stop (*Compare* is its Cancel, whoever started it); then "Reading nested membership…" and, when asked, "Reading nested members…", each with Stop | stopped: attention with *Compare*; stopped nested read "…only direct membership is compared." with *Refresh*; failed nested read: error with Retry, closable. Lasting, most important first: session ended; the comparison could not be read (Retry); no pair and why ("Found 2 objects – choose one.", "Not found (rules tried: …).", "More than 50 – narrow the search.", "The object no longer exists in contoso.test.") | side B's card ("The connection … was closed", "changed its session – Refresh"), "No other connection is open…", "This is the same object seen by two accounts…": `Ad.Note.Attention`; membership footnotes unchanged. Window 780 → 816 px |

##### V2b-1: decisions per window

- **Property sheet.** *One computed lasting state* (`LastingState`), not one banner per condition: the line says the
  most important one, and a result of Apply covers it only until it is closed. *A read can be stopped, Apply cannot*
  (from the line): a read was "latest wins" only, its token is now linked with the operation's, and a stopped read is
  a state ("may not show everything", Refresh); planning and execution are not given the operation's token – the
  execution is an activity and can be cancelled there (rule 5). *Declining to overwrite* a value changed on the server
  ends "Saving…" without a message: the window is out of date and says so as its state. *A page read with the object*
  (the membership lists) starts no operation of its own but keeps its failure as its state, and its Retry is the
  sheet's Refresh (`FieldContext.Reload`); a page that reads when shown reads as an operation of its own, with the
  sheet's token linked in; *who was stopped says so* – a page says "stopped" only when the operator stopped *its*
  operation. *The nested list is a part of its page* with a holder in front while its inner tab is shown; the inner tab
  is remembered per page. *Reads on demand got a token* (the computer's *Stan* page, the account check);
  `LoadNestedCancelCommand` is gone; a closed sheet ends the reads of its pages. *The summary names the domain
  controller and the time of the read*: a sheet is modeless and shows what that one controller answered then (rule 4).
  *A result that does not fit the line wraps* (owner's decision of 2026-11-11, after an error with its reason and
  advice was cut in the 640 px sheet): done, attention and error wrap to three lines at most, the rest is in the tool
  tip and the accessible name; the line grows by 20 px per extra line and what lies under it moves once, when the
  result arrives; the summary and a running operation stay one line. In `Ad.StatusLine`: `MinHeight` instead of
  `Height`, title and message with a 20 px block line height and 4 px above and below, the message's `MaxHeight` three
  lines, the picture and the two buttons in the first line.
- **Batch editor.** *Two holders, the window and the source of step 1*: reading the selected objects and checking the
  changes can overlap (Preview is possible before the names arrived). *Which button cancels what*: both action buttons
  bind to the window's holder; *Preview* is running while `Status.IsWorking` (not `IsBusy`), *Execute* while
  `IsExecutingStep`, shown in steps 2 **and** 3 (`IsExecuteStep`) so the pressed button stays and is the Cancel of the
  execution; the source's read is stopped in the line. *A stopped or failed read of the selected objects is a state of
  the list*; a failed or stopped check is a result that can be closed. *Tokens*: the read of the objects, of a CSV file
  and the checks of *Retry failed* and the wizard's *Undo* became operations that can be stopped; `PreviewCancelCommand`
  is the same Stop; Back, closing and the end of the session cancel a check without a message. *Back and Undo take the
  result off the line*. *The toast after an execution stays*: it is the main window's, for which the execution finished
  elsewhere (6.7).
- **Change plan preview.** The result card said what the window just did, so it is the line's now; the card's
  sentence after Undo is a note that belongs to the plan only while it waits.
- **Main window.** The warning glyph of the note replaced the shield of the bar. The V2a rule for the status bar holds
  unchanged.
- **Recycle Bin.** *Two holders*: the list is read while a restore is checked or executed. *A failed read is the state
  of the list, a stopped one a result*; only a read the operator stopped says so (a newer read and the end of the
  session cancel without a word). *Refresh is the Cancel of the read, whoever started it* (`IsRunning` is
  `ListStatus.IsWorking`; it became glyph *and* text). *The read after a restore belongs to the restore*: the line
  says how the restore ended when the list is there. *A result leaves with the operator's next step* (Refresh, another
  filter, Back); a reload the window starts leaves it. *A failed restore is said in the line, not in a dialog* (which
  object failed why is in the report of the operation); a restore without failures is still a toast of the main
  window as well.
- **Account review.** *Three holders*: the check runs one at a time and belongs to the window (one *Check* for both
  tabs), what a check left belongs to its tab. *The Privileges tab reports through the window's operation*
  (`PrivilegedAccessCheck`: the scope, the name of the scope, the command that checks again), one operation for one
  piece of work; a scope that cannot be resolved leaves that tab as it was, with its own reason and no code. *The exact
  last logon is an operation of its tab*, with its button as Cancel; a check started meanwhile replaces it without a
  word; its result is in the line, not a toast or a dialog. The controllers that could not be read are named on screen
  with the reason of each (0.16.1, audit BCER-4: "Could not read from: dc02.contoso.test (The operation timed out);
  dc03.contoso.test (Access is denied).", `DomainControllerRead.DescribeFailures`, shared with the computer review);
  their number is in the log copy. Only a check the operator stopped says so.
- **Comparison.** *One holder, operations one after another*: the nested reads fill tabs of the same result; the read
  of nested members waits for nested membership (`WhenOverAsync`); a new comparison replaces whatever runs; ticking
  *Show nested members* during a comparison starts nothing (the comparison starts it when through). *Every comparison
  can be stopped, and Compare is its Cancel* (`Status.CancelCommand`, running while `IsRunning`); the nested reads are
  stopped in the line, and *Compare* replaces them; `CompareCancelCommand` is the same Stop. *Why the tabs are empty is
  a state, not a result* – kept as two statuses (`_failure`, `_outcome`) behind the end of the session
  (`UpdateLasting`); "choose one" goes with its candidates. *The summary is what the tabs show*, not what was matched
  last. *The end of the session ends "running"* (`OnSessionEnded` resets `IsRunning`). *The other side is a note, this
  side is the line.* *A state is said in the language of the moment* (the end of the session, in all three windows of
  unit 3); a failure stays as it was said. The texts of matching are the footer's, said as sentences; "choose one"
  counts in the plural form (`Comparison.Status.Ambiguous` with `PageStatusText.Objects`).

##### V2b-1: where it differs from the plan

6.8 describes the property sheet with a header card (48 px icon with badge, state pills, copy buttons): only the line
was placed; the header waits for V3/V6. 6.7 puts progress in the tab header too: the sheet's tab headers carry no mark
for a page that reads or failed (a failed tab says so when selected). **The wizard of the create mode** was converted
only in V2b-4 (unit 1), as `SourceStatus` of the create mode.

##### V2b-1: tests

Presentation: `Feedback/PageStatusSourcesTests`, `Dialogs/PropertySheetStatusTests`, `Changes/ExecutionStatusTests`,
`Dialogs/BatchEditorStatusTests`, `GroupPolicy/ChangePlanPreviewStatusTests`, `Dialogs/RecycleBinStatusTests`,
`AccountReview/AccountReviewStatusTests`, `Comparison/ObjectComparisonStatusTests`. UI (Windows CI): `NoteUiTests`,
`PropertySheetStatusUiTests`, `BatchEditorStatusUiTests`, `ChangePlanPreviewStatusUiTests`, `MainWindowFeedbackUiTests`,
`RecycleBinStatusUiTests`, `AccountReviewStatusUiTests`, `CompareObjectsStatusUiTests`; the line of a window with a page
in front and the wrapping of a result (`TheSummaryAndARunningOperation_AreOneLineOfAFixedHeight_AndWhatLiesUnderThemNeverMoves`, `AResultThatDoesNotFitTheLine_WrapsToThreeLinesAtMost_AndTheLineGrowsWithIt`) in `StatusLineUiTests`. A call held in `FakeDirectorySession.BeforeOperation` makes "1 of 2", "8 objects so far"
and "Stopping…" states that last until the test releases it.

##### V2b-1: not seen on a screen

- *Property sheet:* a wrapped result in the 640 px sheet (two or three lines on the caution or critical surface,
  picture and buttons in the first line); the note next to the old validation texts; the nested list's button
  ("Odśwież" grows to the width of "Zatrzymywanie…"); the time of day in the summary, now in two README pictures.
- *Batch editor, plan preview, main window:* the line between the step strip and the content (empty at rest in the CSV
  mode before a file was chosen, and in step 1 of the create mode); the footers without their texts; *Podgląd* / *Wykonaj* as wide as "Zatrzymywanie…";
  the card of the executing step without its bars; the three notes next to their content and the note in the narrow
  details pane (the shield is gone); the 14 px rings in the search box and the status bar; a long execution result wrapped above the
  results.
- *Recycle Bin, account review, comparison:* the line above the forest note, and that note without its card;
  *Refresh* with glyph and text next to the icon button that clears the filters; *Compare* and *Exact last logon (all
  DCs)* as wide as "Zatrzymywanie…"; the accent *Check* next to the scope; footers with buttons only; the comparison's
  notes (under the connection box, above the tabs, in the narrow card of a side); "Reading nested membership…" right
  after every comparison, which may only flash in a small domain; the long "Comparing “…” with the connection …" line cut
  with an ellipsis; the README picture of the comparison keeps its client size (1180 × 780), so its tabs are 36 px lower.

#### V2b-2 as built (the remaining windows of Views)

The twelve windows of `Views/` that still had banners, in three units. Unit 1: the four dialogs that open a session or
write one object – the Connect window, "Change domain controller", "Reset Password", "New Object" – and how a dialog
carries a status line (*Dialogs*, which the later units follow and extend). Unit 2: the window that sends messages to
users, the settings window and the Logon Hours dialog, with the rendered preview of a message the message window hosts.
Unit 3: the filter builder, the editor of a saved view, the session log and the two pickers. Nothing was added to the
model or the controls.

##### V2b-2: Dialogs (what every later dialog of the sweep follows)

1. *Where the line sits.* At the top of the dialog, above its fields: under the dialog's own header when it has one,
   otherwise first. Its side margin is the margin of the content less 8 px (content at 24 px: line at 16 px), so its
   picture stands over the left edge of the fields; 8 px above it (4 px under a header that ends with a gap of its own),
   the content 8 px under it (0 where its first element has a top margin).
2. *How it is declared.* In the dialog's `DockPanel` the footer comes first (`DockPanel.Dock="Bottom"`), then the header,
   then `c:StatusLine` (`DockPanel.Dock="Top"`), then the content; the tab cycle is fields, footer buttons, the action
   and the close button of the line. (Visual and tab order differ for the line – left for the page skeleton of V3.)
   `IsDefault` stays on the primary button, also as an action button; `IsCancel` stays on the dialog's own Cancel or
   Close – the Cancel of an operation never takes its place. The focus on open is untouched.
3. *Size.* A dialog with a fixed height is 36 px higher by default; one with `SizeToContent="Height"` grows by itself,
   and grows and shrinks with a result that wraps. Tests assert that movement (`GrowthOf`), never a height.
4. *A dialog that closes itself on success says nothing in its line*: the operation ends without a message
   (`scope.Complete(null)`, or disposed) before `RequestClose`; the operator learns what he learned before (the toast of
   the main window, a dialog of the opener). The line of such a dialog only says: working, stopped, why nothing was
   started, why it failed, its state that lasts.
5. *What is said when the button was pressed and nothing was started* (a field is empty, two passwords do not match) is
   status: an attention the operator can close, `PageStatusText.Failure(what was skipped, the reason)` – "Not
   connected: Enter the password.", "Nothing was created: Enter a name." – with the key of the reason as its log copy.
   A note is what the dialog computes from its fields for as long as they are shown (whether the logon name is free):
   it stays next to its field.
6. *An empty line.* A dialog has a summary only when it shows a list or a result; otherwise its line is empty at rest –
   present, one line high, without a picture.
7. *No session.* A dialog opened without a session, or whose session ended, says so as its state that lasts from the
   first moment (`UpdateLasting`: `SessionEndedStatus`, else "Not connected to a domain.").
8. *Action buttons in a footer.* The primary button of a dialog whose operation can be stopped is
   `Ad.AccentDialogActionButton`: `IsRunning` on the dialog's own flag for *that* operation, `CancelCommand` /
   `IsCancelling` on the holder that owns it. Two action buttons over one holder each need their own flag. A button
   whose operation cannot be stopped stays a `Button`. The separate cancel buttons (`Ad.CollapsedWhenDisabledButton`
   over a `…CancelCommand`) go; the cancel of a command stays the same Stop
   (`cancellationToken.Register(scope.Cancel)`).
9. *Stop must hold.* Where a step that can be stopped is followed by a write, check `scope.IsCancelling` after the step
   returned as well as in its `catch` ("Reset Password": Stop while the accounts are checked never resets a password).
10. *A short read after a picker* (the account that may join a computer) is no operation of its own: its failure is
    said with `Status.Show`, unless an operation runs – that one keeps the line.
11. *When a dialog gets no line at all.* A dialog that starts no operation – it collects input and hands it to its
    opener, and everything it says is computed from its fields – has no status: **no** `c:StatusLine`, its sentences
    become notes next to what they are about, and it goes on `XamlSourceTests.ConvertedViewsWithoutAStatusLine`, not on
    `PagesWithAStatusLine`. The question: does the dialog itself read or write something that takes time, or can it
    fail by itself? An error its *opener* gets back and shows is not the status of the dialog.
12. *A dialog with tabs* (the settings window). The line sits above the tab control, outside its scrolling, 8 px in
    from the window edge. A tab that says something of its own gets a holder, in front while it is shown (two-way
    `SelectedIndex`, foundation 3). On a tab with nothing to say the line is empty; another tab's result is said again
    when that tab is shown.
13. *What answers a press and is still a note* (the transport that does not fit, in the message window): "Nothing was
    sent: these messages have images and this AdMng Watchdog takes none" offers up to three ways out (a status has one
    action) and is true of these messages and this transport for as long as they are shown: a note next to its button,
    with its buttons; the line keeps what it showed. A sentence without a choice ("Enter the SMTP password") is status.
14. *"Busy" without a sentence in a dialog* (the images of a template being read): a `c:ProgressRing` (14 px, secondary
    text colour) next to the label of the place being filled, and the old sentence as
    `AutomationProperties.ItemStatus` of that place.
15. *A control that a converted window hosts* (`Controls/HtmlPreviewView.xaml`): its elements are in the window's
    visual tree, so a banner in it is a banner of the window. Its sentence follows the sorting of its host (a note: why
    the HTML source is shown), and the control goes on `ConvertedViewsWithoutAStatusLine`. Look for hosted controls
    (`grep '<c:'` and the local namespaces) before a window is called converted.
16. *The second list exists*: `XamlSourceTests.ConvertedViewsWithoutAStatusLine` – sorted, never overlapping
    `PagesWithAStatusLine` – with its test (since V2b-5a `AConvertedViewWithoutAStatusLine_HasNoStatusLine`; the banner
    and progress rules became one rule for every view).
17. *A dialog that works without a session* (the filter builder, the saved view editor). Its view model is no window
    view model, so it takes the UI dispatcher (required) and the status logger (optional) as constructor arguments,
    like the Connect window (`SavedFiltersViewModel`, `ShellViewModel` and the smoke test pass the dispatcher and the logger
    of their services; the container resolves them for the editor of a new view). "Not connected to a domain." is the answer to the press of *Test*, not a lasting error:
    Dialogs 7 is for a dialog that can do nothing without its session.
18. *A result goes with what it was about* (the test of a filter or a view): when the input changes – the filter; for a
    view also its search base and scope – the line is cleared (`Status.Clear()`), and a test that still runs ends
    without a word. The name or the description leave the result alone.
19. *A picker gets the line, not a ring, when its place can fail* ("Browse for Container"): the read behind its bar can
    fail, and a failed read is status. The ring stays for a place whose failure is said elsewhere (the toast of the
    quick search, a note). The marks in the rows of the tree stay in the row.
20. *A state that lasts and follows the selection* ("Browse for Container"): "The content of this container could not
    be read" is computed in the one `UpdateLasting` from the selected node's `LoadError`, behind "session ended" and
    "not connected", and is gone when another node is selected; its Retry is the node's own command.
21. *An operation the dialog cannot stop is begun with `canCancel: false`* (the read of the container tree, which the
    tree makes itself without a token). The dialog's own Cancel closes it at any time.
22. *The end of the session: the state first, then the operation.* `OnSessionEnded` calls `UpdateLasting()` before it
    disposes the running operation, so the line goes from "working" straight to "the session of this window ended";
    "busy" ends in the same call, not when the domain controller answers.

##### V2b-2: what each window says

| Window | Holders | At rest | Operations | Results, states that last | Notes (stay in place) |
|---|---|---|---|---|---|
| Connect (`Views/ConnectWindow.xaml`; `Connection/ConnectViewModel`) | one holder (no window view model: dispatcher required, `ILogger<PageStatusHolder>` optional) | nothing; "Domain controllers found: 2" once looked for | "Connecting to contoso.test…" (the DC when chosen, else the domain; never the account), "Looking for domain controllers of contoso.test…", each with Stop; *Connect* and *Find domain controllers* are action buttons (`IsConnecting`, `IsFindingDomainControllers`) | stopped: attention with the button's text; not started: "Not connected: Enter the password.", "The domain controllers were not looked for: …"; failed: "Could not connect to contoso.test: … (LDAP 49, 0x52E)" with the advice of `ErrorTranslator.ConnectHint` and **no** Retry; a failed search with Retry; success closes the window | "This profile is already open in the window …" unchanged |
| Change domain controller (`ChangeDomainControllerViewModel`) | the list (`ListStatus`, in front) and the window | "3 domain controllers" | the read of the list with Stop; "Connecting to dc02.contoso.test…" with Stop (*Change* is an action button; the dialog's *Cancel* closes and stops a running switch first; *Refresh* stays an icon button) | stopped switch "…the session stays connected to dc01…" with *Change*; failed switch with the reason, advice and "The session stays connected to …"; an alias of the current one: attention; success closes the dialog (toast of the main window). Lasting: the list stopped (Refresh) or could not be read (attention with the reason, the code and Retry – it was a warning bar without them); session ended or none | the hint under the name box unchanged. 600 → 636 px |
| Reset Password (`ResetPasswordViewModel`) | the accounts (`TargetsStatus`, in front) and the window | the counts of the result list after a reset ("Succeeded: 2, failed: 0, skipped: 0") | "Reading the accounts (2)…" with Stop; "Checking the accounts (2)…" with Stop, then the execution (foundation 9) with Stop; OK is an action button (`IsRunning` is `IsBusy`) | read stopped / failed with Retry; stopped while checking "…no password was reset." with Retry; not started "No password was reset: The passwords do not match." (planner reasons once each, three at most); done / attention / error with the domain. Lasting: no session | "the account is locked out", the hint about generated passwords, result row messages unchanged |
| New Object (`NewObjectViewModel`) | one | nothing | "Creating “Łucja Żak-Wąsowska” in contoso.test…" without Stop (`canCancel: false`; OK stays a plain button) | not created "Nothing was created: Enter a name." (fields, password, a taken name, plan findings); failed "Could not create “Projekty”: Access is denied. (AccessDenied)"; cancelled in the activity list before anything was written; for a computer the joiner's attention and error; success closes (toast, or the dialog of an account created in part). Lasting: no session | `PasswordOptionsWarning` `Ad.Note.Attention` under the two options; the logon name check unchanged |
| Message window (`Views/UserMessagesWindow.xaml`; `UserMessageComposerViewModel`, `…RichHtml.cs`) | the window and the editor (`EditorStatus`, in front exactly while the editor is shown, `OnStageShown`) | nothing in the editor; the counts of the preview ("Ready: 3 · With warnings: 1 · …", follow the check boxes); after a send the counts of the report | preparing the preview (*Preview*, F5, *Retry failed*, *Send without images*) "Reading the accounts (4) and preparing the messages…" with Stop; the test message with Stop (plain button); "Sending the messages: 12 of 300…" (", failed: 2", "– waiting to retry after a temporary failure") with Stop; the editor's "Pasting the formatted content…" with Stop | preparation stopped / could not be read: a result with Retry (the same accounts, `_lastPlanned`); a template that stops the plan: attention with the reasons; test message done / error / stopped; send done "The server accepted 300 messages for users of contoso.test…", attention in part or stopped (accepted, failed, not sent) or error, each with *Retry failed* when something can be prepared again; not started: no SMTP password, no address for test messages, no transport; editor results ("Pasted: 2 image(s)…", "Nothing was pasted: …", stopped). Lasting: session ended or none | template findings `Ad.Note.Error` under the editor; the transport that does not fit `Ad.Note.Attention` with its three buttons (Dialogs 13); images that could not be read `Ad.Note.Attention` with *Remove missing images*; "Loading the template's images…" a ring (Dialogs 14); the preview's fallback note (Dialogs 15). 820 → 856 px |
| Settings (`Views/SettingsWindow.xaml`; `SettingsViewModel`, `UserMessageSettingsViewModel`) | the "E-mail messages" tab's holder, the window's holder has it in front (`SelectedTabIndex`, `MessagesTab`) | empty; the window has no state that lasts (it never acts in a session) | the connection test "Testing the connection to smtp.contoso.com:587…", the test message, "Connecting to Outlook…" – each with Stop in the line, one after another (`IsTesting`, `IsLoadingOutlookAccounts`); the buttons stay plain | test done "…works: encrypted (Tls13), authentication: LOGIN." / error with the transport's stage and code; Outlook accounts done (how many, not which) / attention / error; stopped; not started (SMTP password, an invalid value) | why Save is not possible `Ad.Note.Error` above the buttons; the TLS choice `Ad.Note.Attention` with its check box; what the server showed stays as `TestDetails` |
| Logon Hours (`LogonHoursWindow.xaml`; `LogonHoursViewModel`) | **no status line** (Dialogs 11): it reads nothing, writes nothing | – | – | – | three `Ad.Note.Attention`: why the hours cannot be changed and a stored value the grid cannot show (above the grid), "No hour is permitted…" (under it, still announced) |
| Filter builder and saved view editor (`FilterEditorViewModel`, `SavedViewEditorViewModel`) | one each (Dialogs 17: dispatcher and logger as arguments) | nothing | "Counting the matching objects in contoso.test…" (the view: "…in “contoso.test/Firma/IT”…") with Stop; *Test* is a plain-style action button (`Ad.ActionButton`), *Save* stays the default | done "Matching objects in contoso.test: 42 (0.21 s)." (a result, goes when the filter changes – Dialogs 18); stopped with *Test*; failed with Retry (closable); not started "The filter was not tested: Not connected to a domain." | the filter that is not valid `Ad.Note.Error` (`ErrorNote`); condition issues and hints unchanged. Filter builder 720 → 756 px |
| Session log (`SessionLogViewModel`) | one (no operation) | "Entries: 12 of 40" (follows new entries, the filter, the language) | none | lasting: session ended (covers the count; a window opened without a session has no state – listing the log is its whole job) | export toasts and the file dialog unchanged. 640 → 676 px |
| Browse for Container (`ContainerPickerViewModel`; `ContainerNodeViewModel.LoadErrorCode`) | one | nothing | "Reading the containers of contoso.test…" without Stop (Dialogs 21) until the tree stands at the start container | lasting: session ended or "Not connected to a domain."; the selected container could not be read, with the reason, the code and Retry (Dialogs 20) | the row marks of the tree unchanged. 560 → 596 px |
| Object picker (`ObjectPickerViewModel`) | one; *Find Now*, *Check Names* and the name check of OK exclude one another (`IsSearching`) and stay plain buttons, Stop in the line | "Found: 12 objects" | "Searching in “contoso.test/Firma”…", "Checking the names (3)…", each with Stop | a cut list: attention "More than 500 objects match…" (closable, summary counts what is listed); names not resolved (three at most, `Picker.NotFound`, `Picker.Ambiguous`); stopped with the button's text; failed with Retry; a check that resolved everything and OK say nothing. Lasting: session ended (no "not connected": it always has its caller's session) | – . 640 → 676 px |

##### V2b-2: decisions per window

- **Connect.** *A failed bind offers no Retry*: its advice is nearly always to change something first, and a bind
  repeated with a wrong password counts towards the lockout; a stopped attempt offers *Connect*, a failed search Retry.
  *Nothing of the credential is in a text or a log copy* (an unexpected exception still shows its own message; the log
  copy has its type name only). *Choosing a profile closes a result.* The cancel of the command, used when the window
  closes while it connects, is the same Stop.
- **Change domain controller.** *What the warning bar said decided it: a read failed* – status, the state of the list,
  an attention (a name can still be typed), now with the reason and the code. *Two holders*: the list can be read while
  the operator switches. *The read can be stopped*; a stopped read shows what had arrived. *The session log entry is
  unchanged* (reason and advice on separate lines).
- **Reset Password.** *Two holders*; OK is never refused because of the read (a disabled default button would lose the
  focus). *The reset uses `ExecutionStatus`*, so it can be stopped from the window; the check got the operation's token
  and a Stop during it never proceeds to the execution (Dialogs 9); the line is at rest while the typed confirmation of
  several accounts is asked. *A Stop during the execution finishes the account it is working on* (V2b-5b): the line says
  "1 of 2 objects done, failed: 0, the one that ran was finished". *A password is never said* (the generated one is in
  its result row, masked until asked for).
- **New Object.** *One operation without Stop, like Apply of the property sheet* (the reads of its checks still run with
  `CancellationToken.None`; whether it now offers Stop – the half-done account is gone since V2b-5b – is the owner's
  question 3 in *What is still open after V2*). *`ExecutionStatus` is not used*: one object, no result that stays. The
  reads when the dialog opens and the logon name check stay silent, next to their fields. *A window without a session
  says so from the start.*
- **Message window.** *Two holders* (a paste can take long and *Preview* can be pressed meanwhile). *One holder for the
  preparation, the test message and the send* (their commands exclude one another). *Which button cancels what*:
  *Preview* running while `IsPlanning`, *Send* while sending (shown in the preview **and** while sending,
  `IsSendStep`), both through the window's holder; *Paste formatted content* while `IsPasting` through the editor's; the
  test message and a preparation no visible button started are stopped in the line; `CancelSendCommand` is the same
  Stop. *A read that failed or was stopped is a result, not a state*: the window shows what it showed before. *Stop
  holds* (Dialogs 9). *Tokens*: the test message has its operation's token; the plan's "latest wins" token is linked;
  how messages are planned, sent and logged did not change. *A send is said three times, each for its reader*: the line,
  the report, the toast of the main window. *The end of the session* ends a preparation without a word; a send or a test
  goes on and says how it ended; *Retry failed* is not offered then. *A new attempt takes what the line said about the
  one before with it* (`EnsureTransportAsync`); *Back* closes what the line said about the step that is left. *What may
  be named*: the domain and the operator's own address for test messages – never a recipient, a subject, the content,
  the SMTP password or user name. Keys `MessageWindow.Status.*` (`L.MessageWindowStatus`) – `UserMessages.Status.*` is the family of the states of a planned message; the editor's results are the texts its row had (`UserMessages.Rich.*`); `MessageWindow.SendingHint`
  is what the sending stage says now that its bar is gone. The two short reads before a send (`RefreshTransportAsync`,
  `FitsTransportAsync`) stay silent with `CancellationToken.None` (Dialogs 10).
- **Settings.** *Both banners are notes* (validation texts, and what the insecure choice means while it is chosen).
  *The tab owns the holder, the window shows it.* *Three operations, one after another, on one holder; the buttons stay
  plain, Stop is in the line* (three action buttons over one holder would each need a flag). *Tokens*: the three calls
  have their operation's token; closing the window ends them (`EndOperations`); an Outlook read answered after Stop
  leaves the list (Dialogs 9), a connection test answered after Stop says its result (it changes no setting). *No result
  code of ours for a failed test* – the transport's own ("smtp.notSupported"). *The SMTP password is in no text.* The
  tabs scroll from 564 px instead of 600.
- **Filter builder and saved view editor.** *The count is a result, not the summary* (it answers a press and is true
  only of the filter tested). *The number stands after a colon* – after a verb the Polish noun would need a case the
  plural helper does not have („pasuje do 42 obiektów”). *A filter that changes ends its test* (the view: also the search
  base and the scope). *Stop holds.*
- **Session log.** That the session ended is the state, the count its summary, so the window has a line although it
  starts nothing. *The state covers the count* while the entries are still there – the known price of one line.
- **Browse for Container.** *A status line, not a ring* (Dialogs 19): a failed read was a 12 px glyph whose reason only a
  pointer could read. *No Stop* (Dialogs 21). *The failure belongs to the container the operator looks at* (Dialogs 20):
  the walk to the start container ends at a container that could not be read and selects it; Retry reads that container
  again. *The node carries the code of its failure* (`ContainerNodeViewModel.LoadErrorCode`, a `ResultCode` next to
  `LoadError`) – the one touch of a class the main window shares. A container opened with its expander without being
  selected says a failed read only in its row.
- **Object picker.** *The buttons stay plain, Stop is in the line* – a departure from Dialogs 8 on purpose (OK starts
  "return the choice"). *Both operations can be stopped* (their "latest wins" token is linked). *A check adds nothing
  until it is through* (the unique matches are chosen together at the end, so "no object was added" is true). *A list
  that was cut is an attention the operator can close.* *The end of the session ends "busy" at once* and takes *Find
  Now* and *Check Names* away.

##### V2b-2: where it differs from the recipe

The rendered preview is a control of `Controls/`, hosted by the correspondence window too; its bar was converted here
(Dialogs 15). The transport that does not fit is a note although it answers a press (Dialogs 13). The test message got
Stop without an action button. With a Watchdog service that does not answer, the message window says nothing until its
client gives up (the short reads take no token).

##### V2b-2: tests

Presentation: `Session/ConnectStatusTests`, `Dialogs/ChangeDomainControllerStatusTests`,
`Dialogs/ResetPasswordStatusTests`, `Dialogs/NewObjectStatusTests`, `UserMessages/UserMessageComposerStatusTests`,
`UserMessages/UserMessageSettingsStatusTests`, `Filters/FilterEditorStatusTests`, `Views/SavedViewEditorStatusTests`,
`Dialogs/SessionLogStatusTests`, `Dialogs/ContainerPickerStatusTests`, `Dialogs/ObjectPickerStatusTests` (every one
asserts that the log copies hold no address, name, password, filter or server text). The fake connector can hold or
fail a bind and a search, the fake transport a connect and a connection test, the fake Outlook client a connect. UI
(Windows CI): `ConnectStatusUiTests`, `ChangeDomainControllerStatusUiTests`, `ResetPasswordStatusUiTests`,
`NewObjectStatusUiTests`, `UserMessagesStatusUiTests`, `SettingsStatusUiTests`, `LogonHoursNotesUiTests`,
`FilterEditorStatusUiTests`, `SavedViewEditorStatusUiTests`, `ContainerPickerStatusUiTests`, `ObjectPickerStatusUiTests`,
`SessionLogStatusUiTests`.

##### V2b-2: not seen on a screen

- *The empty line (unit 1):* an empty band of 28 px at rest in the four dialogs; whether "Domain controllers found: 2"
  with the info picture is too loud. Only the Connect window is in the CI screenshots (`08-connect.png`).
- *Long results in narrow dialogs (unit 1):* about 65 characters of a result fit one line of the 560 px Connect window;
  a bind that fails with "the domain controller is not available" and its advice (some 250 characters) is cut in the
  third line and whole only in the tool tip; the same in "Change domain controller" (680 px). A shorter advice or a
  fourth line is a question for the owner (*What is still open after V2*).
- *The fields move (unit 1):* in the dialogs that size to their content a wrapped result moves every field down by 20
  or 40 px and back.
- *Widths (unit 1):* OK of "Reset Password" and *Change* as wide as "Zatrzymywanie…"; the Connect footer with one button;
  *Export results* at the left edge of its footer; the note of "New Object"; the header "Results" where the counts were.
- *Message window (unit 2):* the empty band above the transport row in the editor; *Preview* and *Send (300)* as wide
  as "Zatrzymywanie…"; the sending stage with a title and two sentences where the bar was; the four notes (several lines
  of template findings next to one glyph); the 14 px ring next to "Images in the content"; long send results (two lines
  at the default width, three at 860 px); three README pictures change.
- *Settings (unit 2):* the line above the tab strip, empty on every tab at rest and always on *General* and *Computers*;
  a test's answer at the top while its button is at the bottom of a long tab; the two notes.
- *Logon Hours (unit 2):* the three notes without their caution background.
- *The two editors (unit 3):* the empty band above the name; *Test* alone under the filter; several lines of filter
  findings next to one glyph; the count on the success background; a failed test in the 600 px view editor.
- *Session log (unit 3):* the count above the filter; "The session this window was opened in has ended…" one line at
  1140 px, two at 720 px, covering the count.
- *The two pickers (unit 3):* "Reading the containers…" at every opening of the 460 px "Browse for Container" (may only
  flash) and a two- or three-line error moving the tree; in the object picker what a search did is said away from the
  names box; "Not every name was resolved: …" three lines at 720 px; whether "Found: 12 objects" is too loud. None of
  the five is in a CI picture.
- *Known and left: a window without a session* – see *What is still open after V2*.

#### V2b-3 as built (Group Policy)

The Group Policy area – the views of `GroupPolicy/` with their view models in `Presentation/GroupPolicy` – in four
units. Unit 1 built what the area shares and converted its four plain documents (the list of GPOs, the Group Policy of a
domain, OU or site, one GPO with its tabs and health panel, the WMI filters); unit 2 the four documents that read or
compute something of their own (the settings search, the cleanup advisor, the diagnostics, the model of a computer or a
user); unit 3 the two editors of a GPO (administrative templates, security settings); unit 4 the six windows of the area.
Every Group Policy document is a tab of the main window and derives from one base class, so the decisions of that class
(*Group Policy documents*) hold for all ten; what the windows share is *The windows*. Nothing was added to the model or
the controls.

##### V2b-3: Group Policy documents

1. *The holder is the base class's.* `GroupPolicyDocumentBase` is `IHasPageStatus`: `Status` is created there (the
   localizer and the dispatcher of `GroupPolicyServices`, the logger `Gp.Ui.Lists.StatusLog`) and every document view
   binds its one line to it. A part of a document that says something of its own – a tab, a pane – gets a holder in
   front while it is shown (`Status.Front`), like the *Status* tab of a GPO
   (`GroupPolicyObjectDocumentViewModel.HealthStatus`).
2. *The status bar of the main window says nothing about a Group Policy tab* (the V2a rule needed no change).
3. *The summary* is `LoadedText` with `SelectionText` joined by " · " ("7 group policy objects, 1 with different
   versions in AD and SYSVOL · 2 selected"); the base follows both properties.
4. *The load is the operation of the document.* `LoadAsync` begins "Reading “Group Policy Objects”…" (`ReadingText`,
   virtual: the title of the document) with Stop; its token is the serial token of the base, the lifetime of the window
   and the token of the operation. A newer load replaces the running one without a word. A load with steps reports them
   through `LoadOperation` (the check of a GPO that opens on its *Status* tab says its stages in the line of the load).
   `IsLoading` is unchanged: the commands and the mark in the tab header follow it. *Refresh* stays an icon button – it
   never had a Stop of its own; the read is stopped in the line.
5. *What lasts is computed in one method of the base*, `UpdateLasting`, the most important first: **not connected**
   ("Not connected to a domain." – an error without an action); **the content cannot be shown** – the load failed
   ("Could not read “…”: reason. Press Retry to try again. (code)", Retry = `RefreshCommand`), or the load found the GPO
   or the container gone: `ShowUnavailable(key, action)` from `LoadCoreAsync` (the key is the sentence and its log copy,
   the action the one thing to do, "Delete the remaining folder"); **the load was stopped** ("Reading “…” was stopped: the
   tab may not show everything. Press Refresh to read it again." – a state, because a stopped load leaves the document as
   it was, or empty); then **what a kind of document adds**: override `DocumentLastingState` and call `UpdateLasting()`
   whenever its condition changes. `Error`'s setter is private: a document cannot say such a state without its key.
6. *SYSVOL and the PDC emulator are notes, not status* (reasons below). One control,
   `GroupPolicy/GroupPolicyNotes.xaml` (`SysvolNote`, `PdcPanel` with `PdcNote` and the link `ChangeDcButton`), hosted
   under the line of every document view.
7. *An operation the document starts speaks in the line of the document.* `GroupPolicyDocumentBase.Actions` is the
   window's `GroupPolicyActions` bound to the document's holder (`GroupPolicyActions.For(status)`; the scoped instance
   of the tree and the shell has `Status == null` and keeps the dialog and the toast). `RunAsync` – plan on the session's
   domain controller, then the change plan preview – says **working** "Rename GPO “…”: preparing the changes…" with Stop
   (planning can be stopped now, rule 6) and gives the line back to the document before the preview opens. When nothing
   comes of it: **attention** "… – nothing was changed: SYSVOL unavailable on dc01: …", **error** "… – nothing was
   changed: reason. Press Retry to try again. (code)", **attention** "… – nothing was changed: Preparing the changes was
   stopped. …" (a plan made although Stop was pressed is not previewed – Dialogs 9), each with **Retry**, which plans the
   *same* request again and goes on to the preview; **done** "…: nothing to change – the objects already have the
   requested values." where the toast was. What a helper says before a plan exists (a trustee without a SID, a read
   after the object picker that failed, the default GPOs that cannot be deleted) goes through
   `GroupPolicyActions.RefuseAsync(dialogTitle, operation, reason, logKey, code)`: the document's line when there is one
   and it is not working, else the dialog.
8. *The load and the planning share the holder and replace one another.* The commands that plan are disabled while the
   document loads; a load that starts while a plan is made (F5, an executed operation, a changed session, the language)
   ends that planning without a word. A load that loses the line to another operation says "stopped" as its state: a
   document is never silently stale. So a long operation that may run *while* the document reloads or plans is the load
   itself (4), or gets a holder of its own in front (1).
9. *The view.* Where the shared bars were: `<c:StatusLine x:Name="PageStatus" Margin="0,0,0,6" DockPanel.Dock="Top" …/>`
   over `Status.Current` / `Status.CloseCommand`, then `<gp:GroupPolicyNotes x:Name="DocumentNotes" DockPanel.Dock="Top"
   />`; visual order is tab order (header, line, notes, content). (A temporary third source-test list,
   `ViewsWithAStatusLineNotConvertedYet`, held the six views that still had bars of their own until units 2 and 3; it
   went with its test in unit 3.)
10. *Tests.* Presentation: `GroupPolicyHarness.CreateAsync(culture, statusLog)`; a slow domain controller is a call held
    in `FakeDirectorySession.BeforeOperation` (document reads run on pool threads; the planner's first read runs on the
    caller's thread – start such a command with `Task.Run`). UI: `GroupPolicy/GroupPolicyStatusUiSupport.cs`
    (`OpenMainAsync`, `OpenAsync<TDocument, TView>`, `AssertTheLineOf`, `AssertNoOldFeedback`, `AssertNoNotes`,
    `GrowthOf`, `HeldRead` – holds a read only on a pool thread; do not hold a planner's read in a UI test, fail it).
11. *A document whose `LoadCoreAsync` is a long read of its own* (the settings search, the cleanup advisor, the
    diagnostics; the model needs nothing of it): it takes the operation from `LoadOperation` and reports its stages –
    "Reading GPO folders: 12 of 300" with the part done, one log key (`GroupPolicy.Status.Reading`) with the two numbers,
    so a stage is no new message. *Stop* of the line, the *Cancel* of the button that started the read and the
    document's `Cancel()` (kept for code without the line) are the same operation; a stopped read leaves the shown
    results; a host without a line still says "cancelled" (`LoadedText`).
12. *The buttons that start such a read are action buttons*, one per kind of read (two buttons over one holder would
    both say *Cancel*): "Odśwież" / "Odczytaj wszystko ponownie", "Szybkie sprawdzenie" / "Pełne sprawdzenie"; the
    primary one of the cleanup and the diagnostics is `Ad.AccentActionButton`. Which one runs follows the load and the
    kind asked for (`IsRefreshing` / `IsReadingAll`, `IsAnalyzing` / `IsReadingAll`, `IsQuickChecking` /
    `IsFullChecking`) from the first moment. A reload that reads nothing shows the ring on "Odśwież" for that moment.
13. *A read that was stopped or failed is repeated by the action of the line, and by nothing else.* `RefreshAsync` is
    virtual; these three documents remember the interrupted request (`_interrupted`, apart from the pending
    `_requested`) and ask for it in their override – a plain reload only checks whether the results are stale. Keeping
    it pending would start a long check again behind the operator's back.
14. *"Group Policy changed in this window" is the state of the tab that lasts* (`DocumentLastingState`): an attention
    with the one action the old bar had – *Refresh* (the search), *Odśwież* (the cleanup), *Sprawdź ponownie* (the
    diagnostics); it follows the language (`UpdateLasting()` at the start of `OnCultureChanged`) and stands behind the
   common states.
15. *The summary may say when the content was read* (`SummaryDetail`): "Found settings: 1 (occurrences: 2) · GPOs
    searched: 7 · read 14.11.2026 10:44 · *selected occurrence*". The "as of" text is the summary by foundation 1; the
    parts are joined in the order count, as of, selection (a narrow tab cuts the selection; the tool tip has all); a part
    equal to the one before is said once.
16. *What was not read or evaluated is a note, with the caution look.* "What the index could not read", "what the
    analysis could not see", "what the check could not evaluate" and the model's former warning bar say how complete the
    results are: `Ad.Note.Attention` (`NotesBar`, a list of sentences in one note) above the results, under the notes of
    the base – the operator reads the line, why SYSVOL is not there, what the results lack, the results.
17. *The refusals of the actions of the settings tabs are said where the operator started them.* `GpoSettingsActions`
    (copy, remove, merge, unlink, the guarded delete) says "not connected" and "the GPO could not be read to compare it"
    through `RefuseAsync` – in the line of the cleanup or the search, in a dialog for the tree and the shell. Two stay
    dialogs on purpose: the list of the units that would change nothing (a list of reasons, not a sentence) and "the GPO
    changed since the analysis" (the advisor reads again at once, which would wipe the sentence). The repair runner of the
    diagnostics ("Napraw…") has the document's actions, so its plan is said in the tab's line.
18. *A document that edits what it shows* (the two editors): a file changed on SYSVOL under the edits is **the state of
    the document that lasts** – an attention that cannot be closed, with **Discard changes** as its action (not Refresh:
    a reload keeps the edits and the conflict; discarding asks first, the line destroys nothing by itself). The sentence
    is kept as `ConflictNote` with the server it names and follows a language switch at once. It stands behind "not
    connected" and a failed or stopped read, and is back when those are gone.
19. *What an editor says about the content is a note, and an editor's refusals stay toasts.* That a Registry.pol or a
    security file cannot be read, where the templates come from or that there are none, and what the audit pages leave
    open are notes (`Ad.Note.Attention`; the templates of a central store `Ad.Note.Info`) – a lasting "no central store"
    would take the place of the summary in every editor of a domain that has none. The answers to a press in a row
    ("Type a name or choose one from the list.", "Already listed.", "The value cannot be written to the file …"), the
    options kept invalid and "This editor does not list the setting …" are toasts as before.

##### V2b-3: why SYSVOL and the PDC emulator are notes

- *"SYSVOL unavailable"* looks like the answer to something the document did, but (a) it is about how complete the
  content is and why the commands that write SYSVOL are disabled – a sentence about the content, like "No other
  connection is open" of the comparison window; (b) a lasting state takes the place of the summary and cannot be closed,
  and for a connection opened with a distinguished name, or in a host without a SYSVOL writer, SYSVOL is never available –
  every Group Policy tab would say nothing else for the whole session, and the later states ("the results are out of
  date") would never be seen; (c) the line has nothing to offer for it (another domain controller or logon is not one
  action). What the document *did* about SYSVOL is still status: an operation that needs it says so (7).
- *The PDC note* is information – where the changes of this tab are made – not an attention, and only an attention or an
  error can last in the line; it has one optional way to act (a dialog): a note with a link in place, the first use of
  `Ad.LinkButton` outside the line. Shared bars before: `GroupPolicy/GroupPolicyBanners.xaml`, deleted.

##### V2b-3: The windows

The six windows of the area are `WindowViewModelBase` view models: the picker, the comparison, the backup window and the
central store window have a line; the WMI filter editor, the copy and merge window and the name of a GPO have none.

1. *Who gets a line.* A window that reads or writes something of its own, or can fail by itself. A window that only
   collects input and hands it to its opener gets none (*Dialogs* 11): what the opener does with it is said by the line
   of the *document* that opened it (`GroupPolicyActions.For`); opened from the tree or the shell it uses a dialog or a
   toast. The name of a GPO had no banner and is on `ConvertedViewsWithoutAStatusLine` as a guard.
2. *Where the line sits.* As in *Dialogs* 1 and 2: at the top, declared after the footer; footers hold buttons only now.
   The comparison puts the line under its header row (title, *only differences*, refresh), the other three at the very
   top – the backup window above its title, which repeats the window's. Default heights +36 px (picker 520 → 556, backup
   600 → 636, comparison and central store 680 → 716); a wrapped result moves the fields (`GrowthOf`).
3. *Holders.* Each window with a line owns one `Status` from `DialogServices`. The backup window has a second,
   `DetailsStatus`, in front while backups are listed: the read of the selected backup starts with every selection, also
   while the window plans.
4. *The plan up to the preview, and the line handed back* (as *Group Policy documents* 7): "Restore “…” from a backup:
   preparing the changes…" with Stop, then "– nothing was changed: why" with Retry; Stop holds. The backup window uses
   the documents' texts (`GroupPolicyStatus.Preparing`, `NotChanged`); the central store window its own, because its
   operation begins with the backup ("Preparing the update of the central store…", "Backing up the central store…",
   "The update was stopped: the central store was not changed. Press “Update…” to try again.").
5. *The read that belongs to the operation says the result.* After an update the central store window compares again as
   the last stage of the update, and "Central store updated: written files: 2. Open editors read the templates again.
   Backup written to …" is said when the new files are shown; when that comparison cannot be made its state is more
   important. A preview closed without executing after a backup: the line says the backup was written. A backup that
   ends well says nothing in the backup window: the window closes (*Dialogs* 4).
6. *Stop returns control for a read that no token can stop.* The listing of a folder of backups and the read of a backup
   – a sync call that may sit on a share that does not answer – run on pool threads and are waited for with
   `WaitAsync(token)`: Stop gives the window back at once; the thread runs on until the share answers (a Linux test holds
   a read with a FIFO, `GpoBackupStatusTests`). The read of the picker, the plan of the backup window and the backup and
   comparison of the central store window take their scope's token now; the planner of the central store takes none,
   and Stop holds after it.
7. *A stage is not a message.* The comparison as the last stage of a load or an update, and the templates in the
   comparison window, are reported under the key of the operation (`Report(text)` without a log copy keeps the key). A
   comparison an option starts is an operation of its own; started by a load it is its stage (a parent scope is passed
   down: one holder never has two operations that overlap).
8. *A sentence about the selected item is a note, not a state*: "This backup comes from another domain: restore it there,
   or import its settings into a GPO of this domain" (`OtherDomainText`) under the list while that backup is selected.
9. *A dialog that only collects input has notes*: the stored WMI queries that could not be read, more source GPOs than
   one copy takes, the settings that block a merge and the differences a merge changes – `Ad.Note.Attention` or
   `Ad.Note.Error` where a bar was; the error notes are findings of a check that runs while the operator chooses.
10. *"Not connected" from the start* (*Dialogs* 7) in the four windows with a line; a package can still be read without a
    session, and the line keeps saying why nothing can be compared or written.
11. *Log copies hold keys, counts and the kind of a failure* – never a GPO name, a folder, a domain, a server text, a
    download address or a package name (rule 1); the tests read the log of every window for exactly those.

##### V2b-3: what each document and window says

| View | Holders | At rest | Operations | Results, states that last | Notes |
|---|---|---|---|---|---|
| Group Policy Objects (`GroupPolicyObjectsView.xaml`; `GroupPolicyObjectsDocumentViewModel`) | the base's | "7 group policy objects, 1 with different versions in AD and SYSVOL" (· selection; "1 of 7 … shown" while searching) | the load; "New GPO “…”: preparing the changes…" (Copy, Rename, Delete, Import) | (7), (5) | the shared notes; "No GPO matches the search." stays a list hint |
| Group Policy of a domain, OU or site (`GroupPolicyScopeView.xaml`; `GroupPolicyScopeDocumentViewModel`) | the base's | "2 linked GPOs, 5 applied" | the load; "Link of “…”: preparing the changes…" (Up, Down, Enforced, Link Enabled, Delete Link, Link an Existing GPO, Create and link, Block Inheritance) | "The container no longer exists." (error without action, `ShowUnavailable(L.GroupPolicy.ContainerMissing)`) | – |
| One GPO (`GroupPolicyObjectView.xaml`, `GroupPolicyHealthPanel.xaml`; `GroupPolicyObjectDocumentViewModel`) | the base's and the *Status* tab's (`HealthStatus`, in front while shown) | "1 links, 14 settings"; on *Status* "Last check: full, 12.11.2026 14:32 – 2 findings" | the load (with the stages of the check when opened on *Status*); "Checking the GPO…" with its stages and Stop (the check the tab starts, or *Check again*, which stays a plain button) | stopped check: attention with *Check again* (a result: the earlier findings stay); failed check: lasting error of the tab with Retry; "The GPO no longer exists.", "…but its SYSVOL folder is still there." with *Delete the remaining folder* (`DeleteOrphanedFolderCommand`) | `HealthNote` (`Ad.Note.Attention`): a check that could not evaluate everything; the panel and the notes control have no line (*Dialogs* 15) |
| WMI Filters (`WmiFiltersView.xaml`; `WmiFiltersDocumentViewModel`) | the base's | "1 WMI filters" | the load; "New WMI filter “…”: preparing the changes…" (New, Edit, Delete) | (5) | – |
| GPO settings search (`GpoSettingsSearchView.xaml`; `GpoSettingsSearchDocumentViewModel`) | the base's | "Settings found: 1 (occurrences: 2) · GPOs searched: 7 · read 14.11.2026 10:44 · Default Domain Policy – Minimum password length"; a short query: "GPOs searched: 7 · read …" | "Reading “GPO settings search”…", then the index stages ("Reading GPOs and links…", "Reading GPT.INI versions: 3 of 7", "Reading GPO folders: 12 of 300", "Preparing the search…"); *Refresh* and *Read everything again* are the action buttons; "Copy settings to “…”: preparing the changes…" | stopped (earlier results stay), failed with Retry, "Group Policy changed in this window – the results may be out of date." with *Refresh*, (5) | `NotesBar` `Ad.Note.Attention` (GPOs not read, no SYSVOL, no templates, hidden values, other domains); `CapBar` "Narrow the search – 2,000 of 2,345 settings shown" `Ad.Note.Attention` |
| GPO cleanup (`GpoCleanupView.xaml`; `GpoCleanupDocumentViewModel`) | the base's | "16 proposals · Analysed GPOs: 16, settings read 14.11.2026 10:44 · Empty GPO – Cleanup – Empty" (with a filter "Proposals shown: 3 of 16 · …"; "Not analysed yet.") | the stages of the search and "Analysing the GPOs…"; *Refresh* (accent) and *Read everything again*; the plans of a proposal's actions (delete, unlink everywhere, disable, copy, remove the duplicate, merge) | as the search; stale: "Group Policy changed after the analysis – the proposals may be out of date." with *Refresh*; refusals in the line (17) | `NotesBar` `Ad.Note.Attention` |
| Group Policy diagnostics (`GroupPolicyDiagnosticsView.xaml`; `GroupPolicyDiagnosticsDocumentViewModel`) | the base's | "12 findings · Last check: full, 14.11.2026 10:44 · Versions in AD and SYSVOL differ" ("3 of 12 findings shown"; "Not checked yet.") | "Reading the GPOs, links and WMI filters…", "Reading the GPT.INI versions…", "Reading SYSVOL folders: 3 of 8", "Counting users and computers: 15", "Checking SIDs: 4 of 9", "Analysing the results…", "Reading the names of the principals…" with Stop; a quick check first when the tab opens; *Quick check* (accent) and *Full check*; *Fix…* plans in the line | as the search; stale: "Group Policy has changed since the last check – the results may be out of date." with *Check again* (at the depth of the findings) | `NotesBar` `Ad.Note.Attention` |
| What the computer gets (`GroupPolicyModelingView.xaml`; `GroupPolicyModelingDocumentViewModel`) | the base's | "Computer: 3 GPO, 12 settings; User: 1 GPO, 2 settings" ("No result – choose a computer or a user and click “Recalculate”.") | "Reading “What the computer gets – WAW-PC001”…" with Stop, no stages; *Recalculate* stays a plain button | stopped (the model of before stays, the export waits for a new one), failed (the tab is empty, Retry) | `NotesBar` `Ad.Note.Attention`; `StaleText` "The inputs changed – click “Recalculate”." stays under the inputs |
| The two editors (`AdministrativeTemplatesEditorView.xaml`, `SecuritySettingsEditorView.xaml`; `AdministrativeTemplates/AdministrativeTemplatesEditorViewModel`, `SecuritySettings/SecuritySettingsEditorViewModel`) | the base's only (no `Status.Front`, no `ExecutionStatus`) | "12 settings, 3 configured" / "Security settings: 14 defined", " · Changed settings: 1 (not saved)" once edited | "Reading “Administrative templates – GPO name”…" / "Reading “Security settings – GPO name”…" with Stop (the templates report "Reading the ADMX and ADML files…" under the load's key; the security files no stage – it would flash); "…: preparing the changes…" with Stop (*Save changes…* stays a plain button) | a save that came to nothing: "… – nothing was changed: why. …" with Retry, edits kept (`IsSaving` ends); lasting: (5), then the conflict "The settings of this GPO changed on dc01.contoso.test since you started editing. Saving will be refused as a conflict: discard your changes to see the current settings." with *Discard changes* (`_conflictServer`, rebuilt at the start of a language switch) | `FileNote` (an unreadable file), `DefinitionsNote` `Ad.Note.Info` / `DefinitionsMissingNote` `Ad.Note.Attention` (two siblings), `AuditNote` on its page: notes (19) |
| GPO picker (`GpoPickerWindow.xaml`; `GpoPickerViewModel`) | one | "Group policy objects: 12" ("3 of 12 … shown") | "Reading the group policy objects of contoso.test…" with Stop | stopped ("…the list is empty. Press “Retry”…") or failed, both with Retry, the state of the dialog (an empty list has no other explanation); session ended or none | – |
| Comparison of two GPOs (`GpoComparisonWindow.xaml`; `GpoComparisonViewModel`) | one, one scope through the whole `LoadAsync` | "12 differences in 140 items" (recomputed after a language switch) | "Comparing “A” with “B”…" with Stop, then the stage "Reading the administrative templates to name the policies…" (Export can be pressed then); Refresh stays an icon button | stopped before anything was shown: a lasting attention ("…the rows may be out of date…" when the rows of the comparison before are still shown); failed: a lasting error with Retry; stopped during the templates: a result ("…the policies are shown under their registry names"); a failed export a result, an error toast while the comparison still runs (0.16.1, audit GP-5); session ended or none | `Ad.Note.Attention` above the rows (SYSVOL unavailable, a GPO too large), which changes with the rows – a Refresh stopped or failed before it shows any keeps the note of the rows that stay (0.16.1) |
| Backup, restore and import (`GpoBackupWindow.xaml`; `GpoBackupViewModel`) | the window and `DetailsStatus` (the selected backup) | "Backups in the folder: 3" / "No backups in the folder"; nothing in a mode that lists none | "Reading the backups in the folder…", "Reading the backup of “…”…", "Backing up the GPOs: 1 of 3…", the plan (4); *Create backup* / *Restore…* / *Import…* is the action button (`Ad.AccentDialogActionButton`); *Browse…* stays a button; *Close* stays the cancel button, disabled meanwhile | a good backup closes the window; stopped "The backup was stopped: 1 of 3 GPOs were written…" with the backup button; failed "Could not back up 1 of 3 GPOs: reason. (code)"; SYSVOL not available before anything was written, with Retry; a stopped read of the folder is a result with Retry – the list and the state of a folder that could not be read stay, and the count follows only a read that ended well (0.16.1, audit GP-3); a plan's result goes with the backup it was made for (another selection takes it and its Retry off the line). Lasting: a folder that could not be read; a backup that could not be read or was stopped (the state of that selection); session ended or none | `OtherDomainText` (8) |
| Central store update (`CentralStoreUpdateWindow.xaml`; `CentralStoreUpdateViewModel`) | one: loading, comparing and updating never overlap | "To write: 2, unchanged: 1, skipped: 0" | "Reading the templates…" / "Downloading the templates of Microsoft Edge…" with Stop, then "Comparing with the central store…" (a stage; of its own when a language or an option changes); the update with Stop, *Update…* its action button (`IsUpdating`); the six sources stay plain buttons | a package that could not be read; a stopped load; a backup that could not be written; a stopped update; a backup written when the preview was closed; "Central store updated: …". Lasting: a comparison stopped or failed with Retry, and one a load took off the line when the load brings no package ("…interrupted by loading another package…", 0.16.1, audit GP-4); session ended or "Not connected to a domain." from the start | `StoreNote` "The domain has no central store yet: the update creates it." `Ad.Note.Attention` over the files; the package trust and skipped files unchanged |
| Three dialogs that only collect input (`WmiFilterEditorWindow.xaml`, `GpoCopySettingsWindow.xaml`, `NewGpoWindow.xaml`) | no line (*The windows* 1) | – | – | – | WMI editor `UnparsedNote` `Ad.Note.Attention`; copy `TooManySourcesBar` `Ad.Note.Error`; merge `BlockingBar` `Ad.Note.Error` and `WarningsBar` `Ad.Note.Attention`, each with its list inside |

##### V2b-3: decisions per view

- **One GPO.** *The Status tab has a holder of its own*: its check and the document's load can overlap. *A check that is a
  step of the load* (opened or reloaded on *Status*, on the load's SYSVOL connection) starts no operation of the tab.
  *A failed check is the state of the tab, a stopped one a result* (a failed check no longer puts its reason into `HealthNotes`). *The button that had a bar of its own is the action
  of the line* (one state, one sentence, one action).
- **The settings search.** The count of results is no longer a live region of its own: since V2b-5b the summary is
  announced once after the operator stops typing. The stale state is behind the failed and the stopped read; a reload
  that finds the results stale replaces the stopped state, and its *Refresh* reads (13).
- **The two editors.** *A conflict under the edits is the state of the tab, the rest are notes*: it concerns the whole
  document, makes Save fail and has one way out; it is rare and temporary. *The action is Discard changes, not
  Refresh* (`DiscardCommand`, which asks first). *The conflict is said in the language of the moment.* *The toasts
  stay* – eleven of them, sorted and left: (a) a result in the line stays until closed or the next operation, and
  editing is not an operation – "Type a name or choose one from the list." would stand over a corrected field for an
  hour; (b) "This editor does not list the setting …" answers a press in *another* tab and is raised inside the load,
  where a `Show` would cancel the load; (c) the options kept invalid belong to the unsaved edits, which this increment
  leaves (the row mark is the lasting cue). The header keeps the accent text with the number of changed settings.
- **The comparison of two GPOs.** One scope through the whole of `LoadAsync`, the stage of the templates included:
  ending it when the rows appeared would leave the names that arrive a moment later unannounced and unstoppable.
- **The central store window.** A comparison of its own (the window is not busy then) is the one that a load takes the
  line from: it is cancelled and the load records the interrupted state in case it brings no package; one that does
  compares itself and ends that state (0.16.1, audit GP-4). The comparison after an update keeps the window busy until it
  ended, and the update's result is said also when that comparison was stopped or failed, with its state under it.
  "Busy" ends with the generation of the load that started it (asking whether its token was cancelled could not tell a
  newer load from a Stop). `WriteBackup` – the seam that replaces the write of the backup in the tests – is internal,
  and `AdMng.Presentation` gives its internals to `AdMng.App.UiTests` (it was public until 0.16.1, audit GP-6). Log
  copies are the keys (`CentralStore.Loading`, `CentralStore.Downloading`, …).
- **The backup window.** The folder is remembered after a listing as before (`RememberFolderAsync`, also after a failing
  folder).

##### V2b-3: where it departs from the recipe

- *No `ExecutionStatus` in the documents*: the change plan preview executes and says it; the document says the planning
  before and the read after.
- *Repaired on the way*: a document that lost its session while loading stayed "loading"; `IsLoading` ends with the
  session now, in the call that says "not connected" (Dialogs 22).
- *Left as they were*: the error dialog of *History in Watchdog*, the toasts of the HTML report and of the copy to the
  clipboard on the *Settings* tab, the dialogs of the tree and the shell.
- *The base class got two touches in unit 2*: `SummaryDetail` (15) and a virtual `RefreshAsync` (13). The cancel of the
  three reading tabs moved to the line (the separate `_cancelRequested` and the source only it cancelled are gone); the
  wording of a stopped read is the base's generic one. The reads of these tabs begin before their own code (the base
  opens SYSVOL before `LoadCoreAsync`), so "Reading “…”…" is said until the first stage.
- *Unit 3*: a card became a note (`DefinitionsBar`, a card with a caution background); the information note is in the
  secondary text colour where the old glyph was in the accent colour.
- *Unit 4*: four L classes (`GpoPickerStatus`, `GpoComparisonStatus`, `GpoBackupStatus`, `CentralStoreStatus`); "Reading
  the folder" is waited for, not stopped (*The windows* 6); the validation texts of the three dialogs stay (they never
  were banners).

##### V2b-3: tests

Presentation: `GroupPolicy/GroupPolicyDocumentStatusTests`, `GroupPolicyHealthStatusTests`,
`Search/GpoSettingsSearchStatusTests`, `Cleanup/GpoCleanupStatusTests`, `Diagnostics/GroupPolicyDiagnosticsStatusTests`,
`GroupPolicyModelingStatusTests`, `AdministrativeTemplatesEditorStatusTests`, `SecuritySettingsEditorStatusTests`,
`GpoPickerStatusTests`, `GpoComparisonStatusTests`, `GpoBackupStatusTests`, `CentralStoreUpdateStatusTests`; the support
(`StatusRecorder`, `HeldDirectoryCall`, `ScriptedIndexService`) is in `GroupPolicy/GroupPolicyStatusTestSupport.cs`, and
`K7Harness.CreateAsync` takes a culture and a status log. UI
(Windows CI): `GroupPolicyObjectsStatusUiTests` (every Group Policy tab has its line and notes and the status bar says
nothing), `GroupPolicyScopeStatusUiTests`, `GroupPolicyObjectStatusUiTests`, `WmiFiltersStatusUiTests`,
`GpoSettingsSearchStatusUiTests`, `GpoCleanupStatusUiTests`, `GroupPolicyDiagnosticsStatusUiTests`,
`GroupPolicyModelingStatusUiTests`, `AdministrativeTemplatesStatusUiTests`, `SecuritySettingsStatusUiTests`,
`GpoPickerStatusUiTests`, `GpoComparisonStatusUiTests`, `GpoBackupStatusUiTests`, `CentralStoreUpdateStatusUiTests`,
`GroupPolicyDialogNotesUiTests`. Learned on the first Windows runs: a check that ends and takes a note with it moves the
content under the line (assert "did not move" only while the notes do not change); a UI test of an editor must not end
with unsaved edits (the main window's question outlives the test); GPMC writes `manifest.xml` hidden and Windows refuses
to overwrite a hidden file (clear the attribute first).

##### V2b-3: not seen on a screen

- *Every Group Policy tab is 34 px lower* under its header (the line and its 6 px); the search, the cleanup, the
  diagnostics and the model gained about 26 px back in unit 2 (their as-of or progress row and the model's bold summary
  went). `31-group-policy-model.png` and `35-gpo-cleanup.png` are made but not committed.
- *The notes*: "SYSVOL unavailable on dc01: …" as a glyph and a sentence where a caution bar was – quieter than the reason
  why half the toolbar is disabled; the PDC note with *Change Domain Controller…* as a link (its base line against the
  sentence, 3 px lower than the 24 px link; how it wraps); a list of sentences in one caution note where an information
  card stood – whether the caution glyph is too loud for "the quick check does not cover …"; the templates note
  (information with a central store, attention without – there in every editor of such a domain) with its two buttons
  and the problems expander now flush left. `29-administrative-templates.png` and `23-group-policy.png` change.
- *Flashes*: "Reading “…”…" at every reload, "…: preparing the changes…" before every preview, the ring on "Odśwież" at a
  reload that reads nothing, "Reading the ADMX and ADML files…" with the templates in memory, the working state of the
  picker, the comparison and the backup window at every opening.
- *Long results*: "Copy GPO “…” – nothing was changed: SYSVOL unavailable …" (about 170 characters), "Delete GPO “…” –
  nothing was changed: the GPO could not be read to compare it …", the editors' conflict, "Central store updated: …
  Backup written to \\pliki\…" (about 200 characters, cut in the third line at 900 px) and "Could not back up 1 of 3
  GPOs: …" wrap to two or three lines and move the content.
- *The header of the search, the cleanup and the diagnostics*: two action buttons and two export buttons in a narrow tab
  ("Odczytaj wszystko ponownie" as wide as "Zatrzymywanie…"). *The summary line is long*: the Polish summary of the
  search does not fit a 900 px tab and the selection is cut – whether the as-of text belongs there.
- *The Status tab of a GPO* without its progress row; *Delete the remaining folder* as a link in an error line.
- *The editors' header* still has the accent count of changed settings, and the line says it too.
- *The windows*: 36 px higher (still below the 728 px a 768 px display leaves); at their old minimum heights the lists
  have 34 px less; footers with right-aligned buttons only; the line of the backup window above its title; "Backing up
  the GPOs: 1 of 3…" in a 16 px ring as the only progress of a long backup; the merge window's two list notes; whether a
  note without a fill is enough for "why OK is disabled"; the central store window's "Not connected to a domain." from
  the first moment; `30-central-store-update.png` is made but not committed (34 px less for the list in 900 × 680).

#### V2b-4 as built (the remaining areas)

The areas left after Group Policy, in five units one after another: unit 1 the bulk creation wizard (`BulkCreate/`);
unit 2 the computer windows (`Computers/`: the review, the remote actions window, the restart dialog), the three event log
documents (`EventLogs/`) and the readiness tab (`Readiness/`); unit 3 the four PKI documents (`Pki/`; the certificate tabs
of the property sheet were converted in V2b-1); unit 4 the Watchdog tab (`Views/Watchdog/`); unit 5 the Korespondencja
window (`Correspondence/`), which closed the sweep. Nothing was added to the controls; the model got three factories of
`ResultCode`: `Remote` (the kind of a failed remote action), `Watchdog` (of a failed call of the service) and `Outlook` (of a
failed call of classic Outlook).

##### V2b-4: Areas (what each area decided)

1. *Bulk creation – a flow that another window hosts has the line of its host.* The wizard is the first step of the batch
   editor in create mode, so it has **no `StatusLine`**: the one line of that window says what the page of the step shown
   says (`BatchEditorViewModel.SourceStatus` is the wizard's holder), and the six views of the folder are on
   `ConvertedViewsWithoutAStatusLine`. Before a line goes into a view, ask who hosts it. *Notes:* the reading warnings, the
   question of a repeated paste (three buttons: a status has one action), why *Dalej* is not possible, the problems that
   concern every row, the notes under the results. *States that last:* only the check page has them (why there are no
   rows, stopped, out of date), computed in one method; the end of the session is the window's.
2. *Computers – a window that does several things one after another has one holder and a flag per button.* The review's
   check, exact last logon, sites and ping are operations of one holder that replace one another (the second kind refuses
   while one runs, a new check replaces a read); the four buttons are action buttons with a flag each (`IsRunning`,
   `IsReadingExact`, `IsResolvingSites`, `IsPinging`); the remote actions window the same with six (`IsReadingStatus` …
   `IsAbortingRestart`). *States that last:* the end of the session, no session, a check that failed, and in the remote
   window no DNS name or no remote actions in this host – states, not dialogs. An action that changes something (a policy
   refresh, a restart) is never repeated by a link; a read is (Retry). *Notes:* the age of the release catalogue (true while
   the end-of-support results are shown; as a state it would hide the summary for months). A window that only asks (the
   restart dialog) has a note and no line.
3. *Event logs – a family of documents shares the holder of its base class.* `EventLogDocumentBase` owns `Status`, so the
   reader, the lockout investigation and the failed logons say the same things in the same words. The run is the
   operation of the tab, its stages are one message ("sources: 2 of 3, events: 1,204" is a new count), and what it leaves
   is one of four results (the summary; an attention naming the sources not read; an attention with Refresh for a stopped
   run; an error with Retry). *Coverage* was sorted once: the state of each source stays in its row of "Coverage and
   access", *which sources the run could not read* is said by the line, how far back a log reaches stays in the rows and
   the notes of the analyses. *States that last:* not connected, the window cannot read event logs, and – in the lockout
   investigation – that the object is no account.
4. *Readiness – what lasts is computed from the facts, and the rows keep their results.* The checks are the operation of
   the tab with the area and how far (`PageProgress.Of`); the summary is what the last check found, then when and where.
   States: not connected, the connection changed after the shown check, the shown check was stopped – the last two with
   *Check again*.
5. *Certificates – a family of documents shares the holder of its base class, and a tab with an operation of its own has
   a holder in front.* `PkiDocumentBase` owns `Status` for the overview, the templates, the readiness report and the
   security review: the load is the operation, its stages one message, and what lasts is computed in one method (not
   connected, the read failed – Retry, the read was stopped – the document's own button text: *Odśwież*, *Sprawdź
   ponownie*, *Odczytaj ponownie* – and what a kind adds). The HTTP check and the probe of the domain controllers can run
   while the document is read, so the overview gives its health tab and its LDAPS tab a holder each, in front while shown;
   the readiness report has one holder and refuses the probe while it reads. *Notes:* what the read observed, a CA outside
   NTAuth, rights not evaluated, the scope of the review, what its check could not read, what the report is, why the HTTP
   rows are unknown. *Summary detail:* when and from where, and how many accounts were counted (V2b-3 *Group Policy
   documents* 15).
6. *Watchdog – one document that is a tab of pages: one line for the tab, a holder for every page with an operation of
   its own, the page in front, and a card that says which service and as whom.* The connection attempt is the tab's
   operation and what lasts while the connection does not work (an error with Retry or "Sprawdź certyfikat…", no address,
   interrupted live updates) its state. Every page that reads or writes the service owns a holder: the feed (the details
   pane in front of it), the configuration (in front of the four tabs that edit it; the digest, the rules and the channels
   have operations of their own, each in front of the configuration's), the status tab. A write to the service (a save, an
   acknowledgement, "Wyślij teraz", the retry of a dead delivery) has no Stop and no link; a read has Stop and Retry.
   *Notes:* the rollout mode, why the editors are read only, the findings of the service, the signing secret shown once,
   the hints of a delivery test, why the details of an event could not be read.
7. *Correspondence – a window of tabs of which only some talk to the directory: one line for the window, a holder for
   every page that says something of its own, and a state that lasts only on the pages it is true for.* The recipients,
   mailbox owners, preview, send and responses pages own a holder; the message page has none. *What lasts is told by who
   it is true for*: the end of the session is said by the two pages that read the directory, not by the window – sending
   through Outlook goes on, and a window's own error that cannot be closed (`SessionEndedStatus`) would cover a send that
   runs (foundation 3). That Outlook is not available is said by the send and the responses pages, with *Connect to
   Outlook* where connecting again can help; the footer keeps the connection state as an indicator. That the journal of
   addresses sent to cannot be used is the window's own – set at its first moment and never later (a state set after a
   page began an operation would be what was said last). *Operations:* the run, the two reads of Sent Items, the owner
   search and the read of the added owners, the preview from Outlook, the directory read, the reading of files – each
   with Stop; the buttons that start the run, the search, the two reads and the preview are action buttons with a flag
   each. *Notes:* what pasting left out, the chosen signature, the findings of the preview and where it came from.

##### V2b-4: what each view says

| View | Holders | At rest | Operations | Results, states that last | Notes |
|---|---|---|---|---|---|
| Bulk creation wizard (`BulkCreate/BulkCreateView.xaml` with `BulkSourceView`, `BulkColumnsView`, `BulkRulesView`, `BulkCheckView`, `BulkResultsView`; `BulkCreateViewModel` with `Source`, `Columns`, `Rules`, `Check`) | the batch editor's line under its step strip; two `Front`s: the window, the wizard (a holder that says nothing, `Step` → `Front`), the page; *Kolumny* has none | *Dane* "Wiersze: 120, kolumny: 7 - nagłówki rozpoznane"; *Sprawdzenie* the summary of the check | "Reading the pasted table…" / "Reading “users.xlsx”…" with Stop; "Updating the table…" without (`canCancel: false`: in memory, quick); "Checking the rows: 40 of 120…" with Stop (*Sprawdź ponownie* and *Numeruj od nowa* are action buttons, `CheckRunKind`); after the wizard the window's own line (preview, execution – `ExecuteCreateModeAsync` runs the canary and the rest as two activities of one `ExecutionStatus`, results) | *Dane*: attention "Nothing was pasted: …", "The header row was not changed: …", "The column was not added: …", a file without data rows; error "“users.xlsx” was not loaded: The file is larger than 50 MB. Choose another file."; stopped with the button that started it; the table of before always stays. *Nazwy i opcje*: the profile commands' answers as results; the joiner's attention or error (Dialogs 10). *Sprawdzenie*, as states: failed (Retry), "The rows were not checked: …" (no action), stopped and out of date (*Check again*) | the reading warnings, the repeated-paste question with its three buttons, why *Dalej* is not possible (`Ad.Note.Error`), `MappingError`, the problems of every row, one note per note of the results (canary, replication, accounts left disabled, the forest UPN hint) |
| Computer review (`ComputerReviewWindow.xaml`; `ComputerReviewViewModel`, `ComputerActions`, `ComputerSites`) | one, a flag per button | "As of 9:00 AM - 23 computers read - 23 computers in the reports" (" - 3 selected"); nothing before the first check | the check "Checking the computers in the scope “contoso.test”…: read: 1,200, with findings: 56…"; "Reading the exact last logon of the computers (12) on all domain controllers…" (indeterminate); "Finding the sites of the computers (300)…: 120 of 300…"; "Pinging SRV-APP02…"; each with Stop | check stopped (attention with *Check*); exact last logon done "…read on 2 of 2 domain controllers; 1 computers were active after all." ("Checked 500 of 800 computers." first when cut), attention "…Could not read from: dc02.contoso.test (The domain controller is not available).", stopped, failed with Retry; sites done "…280 of 300.", or once per check an attention with the subnets skipped for their names; stopped applies nothing; ping done "Ping srv-app02.contoso.test (10.10.1.15): 4 of 4 replies, average 3 ms.", attention without reply or stopped, error with nothing to ping. Lasting: session ended; no session; the check failed (Retry); a scope that cannot be resolved ("The computers were not checked: The saved view no longer exists.", no action or code) | the release catalogue's age `Ad.Note.Attention` between the scope and the parameters. 860 → 896 px |
| Remote actions window and restart dialog (`RemoteComputerWindow.xaml`, `RestartComputerWindow.xaml`; `RemoteComputerViewModel`, `RestartComputerViewModel`) | one, a flag per button (six) | "Connection: WinRM (HTTP 5985, Kerberos) as CONTOSO\admin" | "Reading the status of KRK-PC101…", "Reading the logged-on users of …", "Reading the services of …", "Refreshing Group Policy on …", "Scheduling the restart of …", "Cancelling the scheduled restart of …", each with Stop | a read ends without a message (the card and lists are its result); an action ends as done ("KRK-PC101: policy refreshed (computer policy processed 12:04)", "KRK-PC101 restarts in 15 min"); a stopped read with its button; a stopped action "…it is not known whether the computer received the request." without an action; a failed read with Retry, a failed action without. Lasting: session ended, no session, no DNS name, not a computer, could not read the computer ("…Access is denied. (LDAP 50)"), remote actions not available – `FindTargetAsync` returns a `TargetProblem` (sentence, log key, code: `Computers.TargetReadFailed [LDAP 50]`; until 0.16.1, audit BCER-6, every reason was logged as `Computers.NoDnsName`) | the restart dialog has no line: its validation sentence is `Ad.Note.Attention`. 780 → 816 px |
| Event log documents (`EventLogReaderView.xaml`, `FailedLogonsView.xaml`, `LockoutView.xaml`) | the base's (`EventLogDocumentBase`) | "7 events from 2 sources" with the selection joined; "Choose the sources and the query, then click Search." | "Reading the event logs - sources: 2 of 3, events: 1,204…"; the failed logons and the lockout with their stages ("- reading the domain controllers…", "- reading the failed logons, sources: …", "- reading the successful logons, accounts: 12…", "- reading the account…", "- analysing the events…"); "Loading the channels of dc01…"; all with Stop; the run buttons (`RunButton` of the three) and *Load channels* are action buttons (`IsSearching`, `IsLoadingChannels`) | sources not read: attention "…sources not read: 1 of 2 (dc02.contoso.test). The reason of each is in “Coverage and access”." (three names at most); stopped: attention with *Refresh* (the reader keeps what it read, `MarkPartial`; the analyses keep what they showed); failed: error with *Retry* (a result); channels done "dc01.contoso.test: 2 channels loaded."; a failed "Show in the model" closable, never over a run. Lasting: not connected; "Event logs can be read only in AD Manager running on Windows." or the simple-bind sentence (attention); what the run found it cannot show (`ShowUnavailable`: no account, an invalid range) until the next run | the coverage panel rows (`Hosts`), the analyses' notes, the query validation unchanged |
| Readiness (`ReadinessView.xaml`; `ReadinessDocumentViewModel`) | one, a flag per button (`IsQuickChecking`, `IsFullChecking`) | "OK: 20 - Warnings: 3 - Errors: 1 - Not checked: 9 - Last check: full, 3.11.2026 14:32, on dc01.contoso.test"; "Not checked yet. Start with the quick check." | "Full check: 5 of 8 - Event logs (E)…" with the part done and Stop | lasting, most important first: not connected; the connection changed after the shown check; the shown check was stopped ("…the checks it did not reach are shown as not checked…") – both with *Check again* | "Read only: …" and "The export names …" one `Ad.Note.Info` above the areas |
| PKI documents (`PkiOverviewView.xaml`, `PkiTemplatesView.xaml`, `PkiReadinessView.xaml`, `PkiSecurityReviewView.xaml`) | the base's (`PkiDocumentBase`); the overview's health and LDAPS tabs one each, in front while shown | overview "Urzędy przedsiębiorstwa: 2 · szablony: 26 · zaufane urzędy główne: 1 · certyfikaty NTAuth: 1 · odczytano z dc01.contoso.test, 13.10.2026 14:00 · Kontoso Wystawiający CA"; templates "Szablony: 26, niewystawiane przez żaden urząd: 2 · policzone konta: 1 234 · <template>"; readiness "OK: 4 · Ostrzeżenia: 3 · Problemy: 3 · Nie sprawdzono: 2 · Odczytano: … na dc01.contoso.test"; review "15 uwag · Ostatnie sprawdzenie: … · <finding>" ("Pokazano uwagi: 2 z 15") | "Wczytywanie „Usługi kluczy publicznych” – obiekty AD CS: 1 204…" with its stages (objects, template rights, accounts, domain controllers, the LDAPS probe when the tab was seen; the review "Sprawdzanie bezpieczeństwa AD CS – odczyt uprawnień obiektów PKI…", "rozpoznawanie kont i grup…", "ocena reguł ESC…") with Stop; *Refresh* is the Cancel of the read whoever started it (`IsRunning = IsLoading`); the health tab's "Sprawdzanie adresów AIA, CDP i OCSP – 3 z 8…" and the LDAPS tab's "Sprawdzanie certyfikatów LDAPS kontrolerów domeny…" | lasting: not connected (no action); read failed "Nie udało się wczytać „…”: … (ServerUnavailable)" with Retry; read stopped with the refresh action (the review: "…karta pokazuje wyniki wcześniejszego sprawdzenia, jeśli było…"); the templates' accounts not counted (attention with Retry, the rights stay). Tabs: a stopped check a closable attention "…wyników nie zmieniono…" with its button; a failed HTTP check a closable result; a failed probe the state of the LDAPS tab until the next probe; the health tab's summary is the counts of its states, the LDAPS tab's "Sprawdzone porty: 3; OK: 2; z problemem: 1." | `NtAuthWarning` and "rights not evaluated" `Ad.Note.Attention` in the details; "what the read observed" attention; the review's scope `Ad.Note.Info` and what its check could not read attention; the report's "read only" `Ad.Note.Info`; `HttpNote` `Ad.Note.Info` under the thresholds; `FilterText`, `CompareSummary` stay with their controls |
| Watchdog tab (`Views/Watchdog/WatchdogView.xaml` with `WatchdogConfigBar` and the pages `WatchdogEventsView` with `WatchdogEventDetailsView`, `WatchdogRulesView` with `WatchdogRuleEditorView`, `WatchdogChannelsView` with `WatchdogChannelEditorView`, `WatchdogDeliveryTestView` and `WatchdogSecretFieldView`, `WatchdogDigestView`, `WatchdogStatusView`, `WatchdogSourcesView`; `WatchdogCertificateTrustWindow` only asks and has no line; `WatchdogDocumentViewModel` with `Events` (`Events.Details`), `Config`, `Rules`, `Channels`, `Digest`, `ServiceStatus`, `Sources`) | the tab's (`Front = FrontOf(SelectedSubTab)`); the pages' as in *Areas* 6 (`WatchdogServices.CreateStatus()`, memory only) | the feed "Zdarzeń: 30 · niepotwierdzonych: 28 · stan na 10:30:00" (" · Zaznaczono: 3"); Rules, Channels, Digest, Sources the configuration's version (`VersionText`: "Wersja 7 · 14.10.2026 12:00 · CONTOSO\jan.kowalski"); the status tab "Stan odczytano 10:30:00" | "Łączenie z admng-wd.contoso.com:8443…" (no Stop); "Wczytywanie zdarzeń…", "Wczytywanie starszych zdarzeń (wczytano: 100)…" with Stop; "Potwierdzanie zdarzeń: 500 z 1 200…" without; the configuration's read and check with Stop, "Zapisywanie konfiguracji…" without; the previews with Stop, "Wyślij teraz" without; "Wysyłanie testu…" with Stop (*Wyślij test* an action button); the status tab's three reads one after another with Stop, "Ponowne kolejkowanie dostarczenia…" without | connection: an error that cannot be closed with Retry or "Sprawdź certyfikat…", no address (attention, no action), interrupted live updates (attention); feed read stopped or failed: the state of the page (empty and paused) with Refresh / Retry; older events stopped or failed: a closable result; configuration "Zapisano konfigurację (wersja 8)."; refused "Konfiguracja nie została zapisana – popraw zaznaczone pola."; lasting: nothing could be read or the read stopped before a configuration was loaded, someone else saved first (*Wczytaj ponownie*); a test done "Test zakończony powodzeniem (840 ms)." / error / "Nic nie zostało wysłane: …" / stopped ("nie wiadomo, czy cokolwiek dotarło…"); "Reguła nie została przywrócona: …" | `RolloutBanner` `Ad.Note.Attention` with *Zakończ tryb wdrożenia*; `ReadOnlyBar` attention plus `Ad.Note.Info` "the copy is redacted"; the service's findings as a list (glyph per row); the signing secret note with its box and copy button; the hints of a delivery test; the details pane: a `ProgressRing` in its header and `Ad.Note.Error` under the title; the rule preview's caption `PreviewText` ("12 zdarzeń, ok. 4 wiadomości…") stays |
| Korespondencja (`Correspondence/CorrespondenceWindow.xaml`; `CorrespondenceViewModel` with `RecipientsPageViewModel`, `MailboxOwnersPageViewModel`, `PreviewPageViewModel`, `SendPageViewModel`, `ResponsesPageViewModel`, and `OutlookConnectionViewModel`; `ReportWindow` and `TextPromptWindow` start no operation and have no line) | the window's (the journal, the signatures), `Front` follows `SelectedTab` (also the tab it starts on); a holder per page except the message page | *Odbiorcy* "Odbiorcy: 120 • do wysłania: 95 • pominięci: 20"; *Skrzynki* the counts of the matches; *Odpowiedzi* "Runs found: 1 - choose one and read its responses." or the votes; *Wiadomość* nothing | "Reading “contacts.csv”…", "Reading the files: 2 of 5…", "Reading 12 objects from the directory…"; "Searching for mailbox owners: 120 mailboxes, 4,210 persons read…", "Reading the owners (9)…"; "Building the preview in Outlook…"; "Sending messages: 12 of 95 · about 4 min left…" ("Saving drafts: …", "Sending the test: …"); "Searching “Sent Items”…", "Reading the responses…"; all with Stop | *Odbiorcy*: the import's sentence ("Read the file “contacts.csv” (CSV): 120 new, …", the files not read in the same sentence), "Loading was stopped after 2 of 5 files: …", "Nothing was added from the directory: Reading was stopped." with *Retry*, a failed directory read with the LDAP code and *Retry*; *Skrzynki*: stopped ("The list may be incomplete. Press “Retry” …"), no mailbox, "Nothing was searched: No objects were selected.", nobody to add, "Added to the recipients: mailboxes - 9, owners - 9." (said by the recipients page too), a failed search as a lasting error with *Retry*; *Podgląd*: "The preview could not be read from Outlook: … (NotResponding)"; *Wysyłka*: "Sending finished: 95 succeeded, 0 failed. …", attention with failures, a stop or five failures in a row (the button to press next, never a link), error when Outlook stopped the run, "Nothing was sent: …"; *Odpowiedzi*: errors and stopped reads with *Retry*. Lasting: the end of the session on the two directory pages; Outlook not available on the send and responses pages (`OutlookConnectionViewModel.UnavailableStatus`, *Connect to Outlook*); the journal that cannot be used (the window); the restarted journal and unreadable signatures are results | what pasting left out, the signature, the preview's findings and "from Outlook": `Ad.Note.Attention` / `Ad.Note.Info`; the footer's ring while the window loads; the validation before a send, a test address that is not valid, file errors, the journal report and the questions stay dialogs. 900 → 936 px (minimum 680 → 716) |

##### V2b-4: decisions per view

- **Bulk creation wizard.** *The line of the host, through two levels* (`BulkCreateViewModel` is `IHasPageStatus`; the
  batch editor's `SourceStatus` is that holder, `??` after the targets and the CSV import). *The end of the session is the
  window's*: `BatchEditorViewModel.OnSessionEnded` calls `BulkCreate.OnSessionEnded()` after
  `Status.SetLasting(SessionEndedStatus)` (Dialogs 22), and the check disposes its operation there. *Stop on a read that
  nothing can interrupt*: pasting and loading a file parse on the thread pool, Stop is `Task.Run(…).WaitAsync(token)`, the
  page is free at once and the late result is dropped (the table is applied only after the wait); test seam
  `BulkSourceViewModel.ReadGate`. The three source buttons (*Wklej*, *Wklej i zastąp*, *Wczytaj plik…*) stay buttons; the
  Stop of the line is theirs. *A press that came to nothing is an attention built from "what was skipped: why"*; a file
  that could not be read is an error with "Choose another file.", one read with nothing in it an attention. *The check is
  one operation, whoever asked for it* (entering the step, *Sprawdź ponownie*, an edit, an exclusion, the arrival of the
  global-catalog session); a newer one replaces the running one; the line's Stop also drops a recompute that still waits
  for its 300 ms (`OnStatusChanged` on `IsCancelling`; 0.16.1, audit BCER-5, owner's answer 10 – `StopCommand` is gone).
  *Sprawdź ponownie* is the Cancel of every check except the one *Numeruj od nowa* started (`CheckRunKind`). The planner
  reports at the start, every 250 rows and at the end. *Stopped, failed and out of date are states* (`UpdateLasting`: the
  failure, the stop, `IsStale`); "stopped" and "out of date" follow a language switch, a failure keeps its language. *The
  plan step never plans from a grid that is not current*: the check counts every change of its input (an edit, an
  exclusion, a revert, new pins, an earlier step, a new table, *Sprawdź ponownie*) and notes the count a computation was
  applied for (`IsGridCurrent`); the plan step (`EnsureCurrentAsync`; with `HasPendingRecompute` and `_stopped`) computes whenever the two differ and **refuses**
  with the check's own sentence when the grid is still not current afterwards (after the audit of V2b-4: a stopped, a
  failed, or a preview-cancelled recompute each left an old grid). *A result goes with what it was about* (another
  profile; the next action in the table). *The notes of the results do not repeat the window's result.* The profile
  result is said at the top of the window while *Zapisz* is at the bottom of a long step.
- **Computer review.** *One holder, one operation at a time, a flag per button*: *Check* may replace a read; a ping, a
  read and a second read refuse while something runs (`CanPing`); `IsPinging` follows the holder's operation. *The check is
  begun before its first await* so the button and the line agree. *The controllers that could not be read are named with
  their reasons* (0.16.1, audit BCER-4: a controller that refused is not one that is down). *The sites report how far
  they are* (`ComputerSites.ResolveAsync` with an optional `IProgress<int>`, about fifty reports, per batch). *A ping says
  its result in the line*: the review uses `TryPingAsync` (no toast), while `ComputerActions.PingAsync` (shell, property
  sheet) keeps its toast; `FindTargetAsync` likewise hands back the target or why there is none, and `ResolveTargetAsync`
  (tools, ping from the shell) is built on it and still opens its dialog. *The silent refresh after a change keeps its
  toast on failure* (it finished elsewhere, 6.7). The line's Stop reaches the check and both reads through the linked
  token (0.16.1: `StopCommand` and the extra cancels of `_runs` / `_reads` are gone).
- **Remote actions window.** *Reads end quietly, actions say what was done*; the window's action log stays (the history of
  what was done here; it still says "Cancelled."). *A stopped action says that nobody knows* and offers no link.
  *`ResultCode.Remote(RemoteErrorKind)`* ("WinRmNotAvailable", "AccessDenied"). *The dialog on opening is gone*:
  `InitializeAsync` puts why there is no computer into the state of the window. *The restart dialog starts no operation*.
- **Event log documents.** *The holder is the base class's*: `Status` and `RefreshCommand` (the Refresh of a stopped run
  and the Retry of a failed one; F5 is `RefreshAsync`), one `RunText` per run (its key is the operation's log key),
  `ReportStage` and `ReportSources`, `ShowUnavailable` and `SayFailure`. *A stage is not a message* (the log copy is the key
  with "done, total, events"; the stage texts are `EventLogsStatus.*`). *Coverage is said in two places that are not the
  same sentence* – which sources (the line, closable), why (the row, the panel opens by itself), how far back (rows and notes). *A failed run that leaves the tab as
  it was is a result; what the run found the tab cannot show is a state.*
- **Readiness.** *A cancelled check is a state, not a result*: the rows it did not reach say "not checked"; "stopped" and
  "the connection changed" are told apart by the cause, the connection wins. *The summary has the counts first, the time
  and the place last.* *Stop gives control back when the check does*: the checker honours the token between and inside
  checks, but one that sits in a call without a token (the SYSVOL folder, a blocking library call) ends when that call
  does; the line says "Stopping…" at once, and what was found before the stop is the report shown.
- **PKI documents.** *The base class owns the holder* (`Pki.Localizer`, `Pki.Dispatcher`, `Pki.Ui.Lists.StatusLog`): it
  begins the load before its first await, links the operation's token with the serial token and the lifetime, ends the
  operation after the state, and says "stopped" for any cancellation that came neither from a newer load nor from closing
  the window – so Stop and the replacement of a read by an operation of the same holder (the readiness probe) are told
  apart from F5. A document supplies `ReadingKey`, what was tried, the sentence of a stopped read, its refresh button's
  text and the detail of its summary; `ReportStage(key, count, progress)` (the stage texts are `PkiDoc.Status.Stage*`);
  `ProgressText` lives in the base. *The log copy
  is a key, a count and a code* (`PkiDoc.Status.Reading (500)`, `PkiDoc.Status.ReadFailed [ServerUnavailable]`,
  `PkiOverview.Status.HttpChecking (3, 8)`). *A read that probes is one operation*: the probe a read makes itself when the
  LDAPS tab was seen is a stage of the read; the probe the operator starts (the button, or the first time the tab is
  shown) is the tab's. The stopped checks say the results were *not changed* (the window's cache stores a check only when
  it ends). *The readiness probe is an operation of the one holder and the read refuses it* (`CanCheckLdaps` needs
  `!IsLoading`; a read that starts meanwhile replaces the probe without a word); the areas the read did not reach say "not
  read" (`OnLoadInterrupted`). *The templates' account pass is a stage of the load, and a pass that cannot count is the
  state of the tab* (`DocumentLastingState`). *Stopping the security check keeps the findings of the check before it.* *No
  "changed elsewhere / older than" state was made up*: the documents follow the window's cache and nothing measures the
  age of a read. Three small changes beyond how a result is said: `CanCheckLdaps`, the report's read passes a progress to
  the snapshot service, and the health tab got `HttpNote`. Strings `PkiDoc.Status.*`, `PkiOverview.Status.*`,
  `PkiTemplates.Status.*`, `PkiSecurity.Status.*` with `L.PkiDocumentStatus`, `L.PkiOverviewStatus`,
  `L.PkiTemplatesStatus`, `L.PkiSecurityStatus`.
- **Watchdog tab.** *The card says which service and as whom; the state is the line's*: the card keeps the host
  (credentials go only there – one test asserts it stands once on the tab), the account, the role, the level of detail and
  *Zmień adres*; it is collapsed while no address is known. *`Status` is the holder; the status tab is `ServiceStatus`*
  (the page's own `Status` of type `StatusDto` keeps its name). *The connection attempt is an operation without Stop* that
  ends right after the pages' reads began; a failure sets the state first (before the certificate dialog opens);
  `LiveError` is made from the failure when read, so the line follows a language switch. *A stopped read of the feed
  leaves it empty and paused* – the read has already cleared the poller's cursor and taken the new filter. *The writes to
  the service have no Stop and no link*; a write whose line was taken by a read says its failure with a toast. *The
  details pane's read is a ring and a note, its actions are the line's* (a read at every key press must not put "working"
  in a live region). *The configuration says its version; a conflict and a missing configuration are states*; the marker
  of unsaved edits stays at *Zapisz*; the toast after a save stays. *A delivery test is one operation of the channels tab;
  the stages are rows*; a test started while another runs replaces it. *The status tab reads one thing after another*
  (they were parallel). *"Reset to default" uses the line* instead of an error dialog, with a token and Stop.
  *`ResultCode.Watchdog(kind)`* ("Unreachable", "Forbidden", "Timeout", "ServerError"…), never what the service said; no
  host, account, event, recipient, address, rule or configuration value in a log copy, no secret in a text (rule 2).
  *Validate*, *Reload*, the preview buttons, *Odśwież* of the feed and the status tab and the save bar's buttons stay
  plain buttons with the Stop in the line. Every read that ran with `CancellationToken.None` takes its operation's token;
  the writes still pass none. `ChannelEditorViewModel`, `WatchdogRuleEditorViewModel`, `DeliveryTestViewModel` and
  `WatchdogDeliveryLogViewModel` take an optional holder (the tab's) and make their own standalone.
- **Korespondencja.** *The end of the session is the pages', and the line goes straight to it*:
  `CorrespondenceViewModel.OnSessionEnded` hands the state to the recipients and mailboxes pages ("Sending through Outlook
  still works.") and then ends what runs (`MailboxOwnersPageViewModel.OnSessionEnded` disposes the search), with no
  "Stopping…" – a test asserts that the line changes exactly once. *The state of Outlook is computed from the connection*:
  `UnavailableStatus` is null while Outlook is being connected; the preview does not need Outlook and says nothing until
  its button is pressed. *The send run is one operation however it was started, and Stop does not give control back
  before the message in flight*: `RunAsync` begins after the confirmation with "0 of N"; `StopCommand`, the line and the
  pressed button are the same Stop (`Status.Operation.Cancel()`); the run is not abandoned with a `WaitAsync` – the
  operator wants the count of what went; `CompleteRun` decides done / attention / error. The four buttons have their own
  flag (`IsTesting`, `IsCreatingDrafts`, `IsSendingMessages`, `IsRetrying`). *The reads of Sent Items and the preview
  return control at once and drop a late answer* (`WaitAsync(token)`, then `ThrowIfCancellationRequested`). *Quick actions
  never end a read* (`ReportStatus` shows a result in the line only while the page is not working: *Clear exclusions* must
  not cancel an import). *Reading files is one operation with Stop* (`Task.Run(…).WaitAsync(token)` per file; seam
  `RecipientsPageViewModel.ReadGate`). *The owner search lasts when it failed and is quiet when refused*; Stop says
  "stopped" only for the operator's Stop. *What was a dialog about an operation is its result* (the directory read, the
  files not read, no Downloads folder, nothing to send, Outlook cannot be used, no owner to add). *The preview's failure
  is no finding* (it is no longer in `Warnings`). *`ResultCode.Outlook(OutlookFailureKind)`* and the mapping of
  `OutlookException` in `ResultCode.Of` – never the code text, the step or the HRESULT; no address, name, subject, path,
  file or mailbox in a log copy. `SessionEndedStatus` is not the window's first condition here (above).

##### V2b-4: tests

Presentation: `BulkCreate/BulkSourceStatusTests`, `BulkRulesStatusTests`, `BulkCheckStatusTests`, `BulkCreateStatusTests`;
`Readiness/ReadinessStatusTests`, `EventLogs/EventLogStatusTests`, `Computers/ComputerReviewStatusTests`,
`Computers/RemoteComputerStatusTests`, `ComputerActionsTests`; `Pki/PkiOverviewStatusTests`, `PkiTemplatesStatusTests`,
`PkiReadinessStatusTests`, `PkiSecurityReviewStatusTests` (harness `Pki/PkiStatusTestSupport.cs`);
`Watchdog/WatchdogDocumentStatusTests`, `WatchdogEventsStatusTests`, `WatchdogConfigStatusTests`, `WatchdogPagesStatusTests`,
`WatchdogServiceStatusTests` (`WatchdogHarness` with a `ListLogger<PageStatusHolder>`; the fake client's `Hold`,
`HoldEvents`, `FailNext`); `Correspondence/CorrespondenceStatusTests`, `SendStatusTests`, `MailboxesStatusTests`,
`ResponsesStatusTests`, `RecipientsStatusTests`, `PreviewStatusTests` (a held Outlook call is `BeforeSend` or
`BeforeRead` blocking a pool thread; a held directory call `HeldDirectoryCall`); the three `ResultCode` factories in
`PageStatusTests`. UI (Windows CI): `BulkCreateStatusUiTests`, `ReadinessStatusUiTests`, `EventLogStatusUiTests`,
`ComputerStatusUiTests`, `PkiStatusUiTests`, `WatchdogStatusUiTests`, `Correspondence/CorrespondenceStatusUiTests`.

##### V2b-4: not seen on a screen

- *Bulk creation (unit 1):* the line over the wizard, an empty band on *Kolumny*; *Dane* without the bar and the bold
  summary; *Sprawdzenie* with two action buttons next to *Następny błąd* and *Kopiuj wiersze z błędami* ("Sprawdź ponownie"
  is wider than "Zatrzymywanie…", "Numeruj od nowa" is not), the scope of the check under the filter row; the reading
  warnings in one note with its own 88 px scroll; the repeated-paste note with three buttons that wraps in a narrow window;
  the note of *Nazwy i opcje* above the sections; long results (a long file name, the stopped-check sentence of about 150 characters, the stale sentence); the stale state
  for the 300 ms between *Back* and the recompute; the profile answers at the top while the buttons are at the bottom.
  `40-bulk-create-data.png` to `43-bulk-create-check.png` are made but not committed.
- *Computer review (unit 2):* the line in a window 36 px higher, empty before the first check; the four action buttons may
  wrap their row in a narrow window; the long results (the exact last logon with the controllers, the skipped subnets) wrap
  to three lines and push the list down.
- *Remote window (unit 2):* the six start buttons wrap onto a second row; "not known whether the computer got the request" is
  its longest sentence; the action log under it is unchanged and still says "Cancelled."; the restart dialog's note where a
  hand-made caution glyph was.
- *Event logs (unit 2):* the run button as wide as "Zatrzymywanie…", the small "Load channels" button may be cut in Polish;
  the sources not read are on the screen twice, once as a count and once as rows.
- *Readiness (unit 2):* the ring shows how many areas are done; "Check again" is one link for two causes; the long summary is
  cut in a narrow tab.
- *PKI (unit 3):* the long overview and readiness summaries cut in a narrow tab; the report's header with four buttons in a
  wrapping row, the review's accent *Sprawdź ponownie* without *Anuluj*; the health tab without its bold summary and HTTP
  sentence, the LDAPS tab with only the note about the KDC column under its button; switching tabs changes the line's text without the entrance motion when the key is the same; the notes where
  cards were; long results (about 150 characters) moving the tabs.
- *Watchdog (unit 4):* the card without the state word and its colours; a connected tab says no "Połączono" (an empty band
  under the card while nothing is read); the connection error of about 200 characters wraps to three lines; the rollout
  note with its button inside (a `DockPanel` as the content), the signing secret note, the findings as a list scrolling from
  140 px, the details pane's note; the lock glyph became the warning glyph; *Wyślij test* with "Anuluj" / "Zatrzymywanie…"
  (wider than the label); the 14 px ring in the details pane's header.
- *Korespondencja (unit 5):* the window 36 px higher (936 px, minimum 716 – may not fit a 768 px laptop screen); an empty band
  on the message tab; the footer without its left half; the counts above the tabs instead of under the grid, and a result
  covering them until closed; the action buttons in bars of the old size (padding 10,4, margin 0,0,6,6) may wrap one button
  earlier; *Wyślij* keeps its 140 px and accent; note glyphs 12 px where 14 px were; "Wysyłka przerwana: udane 12, …" (about
  190 characters) wraps; the journal state covers the counts of every tab (a host without a key protector; with DPAPI it
  should never appear).

#### V2b-5a as built (the old banners go, what lost its last user goes)

Items 1, 2 and 8 of the list that became *What is still open after V2* – the ones that needed no decision of the owner.
Nothing a user can see changed (no release note); a removed style that a view still used would have been a crash at run
time, so the proof was by script and by the Windows run.

##### V2b-5a: what was done

- **The banners (item 1).** `Ad.ErrorBar` and `Ad.WarningBar` are gone from `Themes/Controls.xaml`; its header comment
  says status line, note, action button, the bar of a row and the ring, and points at `docs/dev/v2-status-controls.md`.
  A script over every tracked file (with every way a key is read or defined, the lookups whose key is not a literal and
  the merged dictionaries) found no user left. The UI tests lost their look-ups of the two styles; what they guarded is
  one source rule for every view – since 0.16.1 (audit ACV-6) `XamlSourceTests.NoXamlFile_HasAProgressBarThatSaysStatus`
  (the only `ProgressBar` is the row of an activity in `Views/MainWindow.xaml`, the list `ProgressBarsOfARow`), with
  `ControlStyleUiTests` asserting at run time that the two styles are no resources and
  `EveryAdResourceKeyUsedInXaml_IsDefined` failing a view that names one. The test of the second list is
  `AConvertedViewWithoutAStatusLine_HasNoStatusLine`. The closed set of Fluent brush keys stayed at 28.
- **What lost its last user (item 2).** A **string** was removed only when no `L.<Class>.<Name>` reference, literal, XAML
  mention or dynamic key family could reach it (both resx files and the `L` constant together). A **member** was removed
  only when its class assigns and never reads it, no XAML binds it for that class, no string literal names it and the
  whole solution compiles without it. Removed: **39 strings** (among them `Batch.Planning`, `PlanPreview.Cancel`,
  `Comparison.Stop`, `Comparison.StatusAmbiguous`, `AccountReview.ExactDone`, `UserMessages.Rich.CancelPaste`, the old
  stage strings of the event logs, readiness and PKI, and `UserMessages.Stopping`, `.Reading`, `.Progress`,
  `.ProgressRetry`, `ChangeDc.ListUnavailable`), **3 commands** (`CancelPasteCommand`,
  `FindDomainControllersCancelCommand`, `CancelWorkCommand` of the backup window) and **22 properties** (the message
  window's `StatusText`, `ProgressText`, `ProgressValue`, `ProgressMaximum`; `ListNote` of "Change domain controller";
  `IsLoading` of the container picker; `ProgressValue` and `ProgressMaximum` of the send page; `ProgressValue` and
  `IsProgressIndeterminate` of the settings search, the cleanup advisor and the diagnostics; `HasError` of
  `GroupPolicyDocumentBase`; `ComputedRows` of the wizard's check; `ProfileStatus` of its rules step; `ProgressValue` of
  readiness; `PlanningCompleted` and `PlanningTotal` of the batch editor and `IsLoading` of its CSV import; `IsBusy` of the
  account review). A test that proved behaviour stayed and reads the line.
- **The developer page (item 8).** `docs/dev/v2-status-controls.md`, listed in `docs/dev/README.md`; the header comment of
  `Themes/Controls.xaml` points at it.

##### V2b-5a: kept, and why (as of 0.16.1)

Every member of the leftover lists is in one of these groups; making them locals is a refactoring of what the page says,
with its tests, not "lost its last user".

| Why it stays | Members |
|---|---|
| The view model reads it itself (the text it hands to the line, or logic) | `ErrorText`, `StatusText` of the Connect window and "Change domain controller"; `Error` of "Reset Password", "New Object" and the wizard's steps; `TestResultText`, `RichStatusText`, `Error` of the message window; `TestResult`, `TestSucceeded`, `OutlookAccountsText` of the settings; `TestResult` of the filter builder and the view editor (with `Views.Testing`, `Views.TestResult`); `StatusText` of the object picker (with `Picker.Found`, `Picker.TooMany`); `ConflictNote` of the two editors; `HealthStatusText`, `IsCheckingHealth` of a GPO; `OptionsError` of the wizard's rules step, `TotalRows` and `IsStale` of its check; `ProgressText`, `LastRunText`, `WasCancelled`, `IsStale` of readiness; `Error`, `StatusText`, `SelectionText`, `IsReading`, `AsOf` of the computer review; `ConnectionText` (it *is* the summary) and `Error` of the remote window; `LoadedText`, `ProgressText`, `IsSupported`, `NotSupportedText`, `Error` of the event log documents; `ProgressText`, `SummaryText`, `LastRunText`, `HealthSummaryText`, `LoadedText`, `Error` of the PKI documents; `Error`, `Message`, `PreviewError`, `ActionMessage`, `StateText`, `ConnectionMessage`, `HasConflict` of the Watchdog pages and tab; `StatusText`, `Error`, `ProgressText`, `SummaryText` of the Korespondencja window and its pages; of the V2b-1 windows: `Error`, `StatusText`, `SelectionText`, `IsLoading`, `IsBusy`, `PreviewSummary` of the Recycle Bin, `Error`, `StatusText`, `SelectionText`, `IsRunning`, `IsReadingDomainControllers` of the account review, `ErrorText`, `IsRunning` of the comparison, `LoadError`, `ApplyError`, `Error`, `IsLoading`, `IsDeleted`, `IsOutdated` of the property sheet and `IsNestedLoading` of its membership pages (the window's code-behind reads it), `Error`, `TargetSummary`, `IsLoadingTargets`, `PreviewSummary`, `ResultSummary` of the batch editor |
| The contract of the shell | `StatusText` and `SelectionText` of the documents (the shell reads them for a tab without a line; `ShellViewModel.StatusBarText` is tested) |
| Tests use them as their oracle and the line is another holder or a hop away | `FooterText` of the account review; `Summary` of the plan preview; `StatusText` (also the accessible name of the list of candidates) and `IsNestedLoading` of the comparison of objects; `ReadAtText`, `CountStatusText` of the PKI documents (`AssertNotSaidTwice` looks for them on the screen); `BannerMessage` of the Watchdog tab; `SummaryText` of the delivery test; `SessionEndedMessage` (the base class builds `SessionEndedStatus` from it) |
| Commands that are the Stop of a line | `Cancel()` and `CancelCommand` of the three reading Group Policy documents (settings search, cleanup, diagnostics), the mailboxes page and the PKI security review; `StopCommand` of the send page, the Recycle Bin and the account review; `CancelSendCommand` of the message window; `TestCancelCommand` of the filter builder and the view editor; `ConnectCancelCommand` (the window's `Closing` handler calls it); `PreviewCancelCommand` and `CancelExecutionCommand` of the batch editor |

Removed in 0.16.1, because no view bound them (the tests read `Status`): audit BCER-5 – `Cancel()` / `CancelCommand` of
the event log documents and readiness, `StopCommand` of the wizard's check step, the computer review and the remote window;
audit GP-6 – `StatusText` and `Error` of the backup window (with `GroupPolicy.BackupsFound`, `.NoBackups`,
`.BackupRunning`, `.BackupFailed`), `SummaryText`, `IsWorking`, `BusyText`, `ProgressText`, `ResultText`, `Error` of the
central store window, `IsLoading`, `Error`, `SummaryText` of the GPO comparison, `IsLoading`, `Error` of the GPO picker; the
audit note on the plan preview – `ResultText`, `ResultHasFailures`, `Error` of the plan preview with
`PlanPreview.ResultSucceeded`, `.ResultFailed`, `.SessionEnded`.

##### V2b-5a: not seen on a screen

Nothing of this changes a screen; the 27 UI test files that changed only lost look-ups of styles that no longer exist,
and the Windows run is their proof.

#### V2b-5b as built (the decisions of the owner, and what they changed)

The last increment of V2: what V2b-5a left for the owner, in four units, and the recount (unit 5). Not in it: the
PowerShell window (R1), the page skeleton (V3), releases.

##### V2b-5b: the owner's decisions

Given before V2b-5b and **confirmed by the owner on 25 November 2026** (audit question REL-V2B5B-DECISIONS of 0.16.1: the six
had been written down only by the model that built V2b-5b): all six stand as written, with their costs – after Stop an
account with hundreds of group steps still runs to its end, and *Stop and close* can wait for a SYSVOL that does not answer
(decision 1); the name a screen reader reads follows a changed summary about 800 ms late (decision 2). Decision 4 was
changed afterwards by the owner's answer to audit ACV-7.

1. **The Stop of an execution finishes the object in progress.** Nothing new is started, but the object whose changes
   already began gets all its changes. *Reason:* the operator presses Stop to keep what has not started from happening,
   not to leave one object broken (an account without "must change", a created account disabled and without its groups,
   a GPO container without its files). The first change of an object is still the operator's to stop, and a failed change
   still ends its object.
2. **A result that only changes the summary** (the count of a search, the number of rows) **is announced to a screen
   reader politely and throttled** – not on every keystroke. *Reason:* a user of a screen reader should hear that the
   search found 12 settings without hunting for the line, but a count that changes with every key would drown the speech.
3. **The status line keeps its fixed band (about 28 px) also when it has nothing to say; it does not collapse.** *Reason:*
   content must not move when an operation starts or ends; `EmptyState` is the answer for lists without rows. This closes
   the question of V2b-1, V2b-3 and V2b-4 in the controls, the dialogs and every view with a line.
4. **A note may choose its glyph from the closed icon set** (*reason given then:* the severity decides the colour, the
   subject the picture – the replication note of the bulk wizard is information). *Changed in 0.16.1* (the owner's answer to audit ACV-7): the
   glyph and the colour of a note come together – an information glyph in the caution colour told two severities at once.
   `c:AdNote.Icon` (`Controls/AdNote.cs`), its source rule and its tests are removed; the data trigger of `BulkResultsView`
   sets the replication note's `Style` to `Ad.Note.Info`, and `BulkCreateStatusUiTests` asserts the style, the glyph, the
   colours and that no note sets a `Tag` of its own. `NoteUiTests` keeps one check that each note style has the glyph the
   status line shows for its severity. `BulkCreateViewModel.ResultNotes` stays a list of `BulkResultNote(Text,
   IsInformation)`, whose `ToString()` names the kind and never the sentence. The protected account note of the details
   pane (`ProtectedNote`, `adminCount=1`) is an `Ad.Note.Attention`.
5. **A delay of about 150 ms before "Working" is shown.** *Reason:* an operation that ends at once (the read of nested
   membership after a comparison, the tabs of the property sheet, "preparing the changes…") must not flash a line and a
   ring; 150 ms keeps goal G3 (in progress within 200 ms).
6. **`StatusPill`, `EmptyState` and `Skeleton`, each with a first use; taskbar progress; the close question of running
   operations.** *Reason:* the control set of 6.7 is finished but no control is built without its place; a send or a long
   read shows its progress where the operator looks while he works in another window; a window closed during an
   operation asks instead of ending it silently.

##### V2b-5b: the Stop of an execution (decision 1, unit 1)

- *The rule* lives in `BatchExecutor.ExecuteObjectAsync`: the cancellation token is looked at only before the first change
  of an object that has not made one (`Cancelled` then means "nothing of it was changed"). Once the first change has
  succeeded the rest is executed whatever happens to the token; a failure still ends the object (`PartiallySucceeded`,
  `Failed`); `BatchOptions.StopOnFirstError` and `plan.Sequential` are as before; no new object is started
  (`TryEnterAsync` and the delay between objects still end with the token); objects running in parallel each finish.
  `ExecuteStepAsync` takes a *stop token* – the run's for the first change, `CancellationToken.None` for every later one.
- *Where a step can still be cancelled*: **(1)** the back-off between the retries of a directory request (`InvokeAsync`:
  Modify – two requests when it mixes replace and add/remove –, AddMember, RemoveMember, ResetPassword, Rename, Move,
  Delete, Create, Restore, ModifySecurity, the version write of a GPO transaction): the back-off after a *busy* answer is
  not interrupted, and the request itself never was; *after the audit of this increment:* a request that got **no
  answer** (`Timeout`, `ServerUnavailable`) is not sent again once a Stop was asked for, and a Stop ends the wait before
  its next attempt – the step ends with that error kind (not `Cancelled`: the DC may have applied it), so a Stop waits for
  the request in flight and the retries of a busy DC (about 3.5 s with the defaults) and no longer (before, up to
  (`MaxRetries` + 1) × 60 s per object in progress during an outage). **(2)** Opening SYSVOL (`OpenSysvolAsync`) and
  **(3)** the stage and verify phases of `GpoTransaction` and `PolicyDefinitionsTransaction` (WriteGpoFile,
  DeleteGpoFile, SetGpoVersion, WritePolicyDefinitionsFile, DeletePolicyDefinitionsFile) take the stop token, so they are
  cancelled only as the first change of their object (and then nothing was written); the switch of the transactions
  still ignores cancellation; CreateGpoFolder, SyncGpoFolderSecurity, SetGpoFolderSecurity and DeleteGpoFolder never took
  a token. An administrative templates plan stopped while its files were staged now commits the files and the version.
- *The result.* `BatchResult.FinishedAfterStopCount` – the objects a Stop found running and that were carried through
  (`ObjectResult`s of status `Succeeded` whose run was crossed by the cancellation; `BulkCreateResults.Merge` adds the
  counts) – the only addition to the result model. `WasCancelled` keeps its meaning (a Stop was asked for; the wizard's canary
  reads it to start no other row); `WasCutShort` (an object not started or a cancelled step) is what the line, the toasts,
  the activity row and `ChangeOutcome` follow, so a one-object plan whose Stop came while it ran reads "executed" and its
  caller's follow-up (the re-read after an unlock) happens.
- *The line.* `Changes.Status.CountsStopped` in three plural forms of the total: "Executing “Reset Password” in
  contoso.test was stopped: 1 of 2 objects done, failed: 0, the one that ran was finished." (Polish: "… zatrzymano:
  wykonano 1 z 2 obiektów, niepowodzenia: 0, obiekt, który był w toku, został dokończony."); the clause is
  `Changes.Status.Finished.One/Few/Many`, left out when the Stop came between two objects; the total is
  `Plan.ExecutableCount`; the log copy `Changes.Status.Stopped (done, failed, finished)`. `CorrespondenceText.PluralKey`
  is the plural rule for a sentence with more to fill in. Every window that executes through `ExecutionStatus` (Reset
  Password, the batch editor and the bulk creation, the Recycle Bin restore, the plan preview and its undo) says it
  unchanged. The property sheet and "New Object", stopped in the list of background operations, end as saved or created
  whenever the first change began.
- *Limits* (the owner's questions 1–3 in *What is still open after V2*): a sequential plan is several objects (a new GPO
  is the container, its files, the Machine and User containers and the link – a Stop between them leaves a GPO for the
  undo); the row of the list of background operations still says only "Cancelled"; Apply and "New Object" offer no Stop
  in the line.

##### V2b-5b: the delay before "Working" (decision 5, unit 2)

- *Where it lives.* `StatusFlow` (since 0.16.1 `Presentation/Feedback/StatusFlow.cs`, so the Presentation tests run it on
  every system): no WPF type, a clock behind the one-method `IStatusScheduler` (`DispatcherStatusScheduler` – a
  `DispatcherTimer` of the line's dispatcher at normal priority – in the application, `ManualStatusScheduler` in
  `tests/AdMng.Testing/Feedback`, linked into both test projects). `StatusLine` owns one flow and puts what it decides on
  the screen. The token is `Motion.WorkingDelay`, 150 ms, in `Themes/Motion.xaml` (next to `Motion.HoverIntent`, also a
  delay), read with `Motion.TimeOf` when an operation arrives. **It is not motion:** `Motion.IsEnabled` is not consulted; a
  missing or non-positive token means no delay.
- *The rule.* A Working status that arrives while the line shows anything else is held for the delay; the line keeps
  showing what it showed. If the operation ends first, the line goes straight to how it ended and the working look is
  never shown (not the kind, `IsWorking`, the ring or an announcement). What it ended as is a new message – the entrance
  and the announcement – unless it is the summary, also when it is the message already shown (a Retry that fails the same
  way, "Saved 1 object." twice, a state that lasts and is back: audit ACV-1). A second Working status during the delay
  replaces the first; the delay is not restarted. A Working status already shown is not delayed again by a new message, a
  stage or "Stopping…"; the next operation after anything not Working is.
- *What stays.* The model: `PageStatusHolder` says Working at once, `StatusLine.Status` is never late, `Kind`, `Title`,
  `Message`, `IsWorking` are what the line shows (`StatusLine.Shown`). The automation name and the live region event of
  Working come when it is shown. **The action button is not delayed**: it says "Cancel" and "Stopping…" at once, so for
  150 ms the button says "Cancel" while the line still says the summary (G3: the button at once, the line within 150 ms).
  Decision 3 holds: a page with an empty summary shows its empty 28 px band for those 150 ms.

##### V2b-5b: the announcement of a summary (decision 2, unit 2)

- *The rule* (`StatusFlow`, token `Motion.SummaryThrottle`, 800 ms, in `Motion.xaml`). When the line shows a summary and
  the page says another text, the text on the screen follows at once and the announcement is scheduled
  `SummaryThrottle` after this change; every further change restarts it, so a search box that counts after every letter
  is announced once. Nothing is announced for the very first summary of a page, an empty summary, a text the operator
  has heard already, a line that is not visible or whose window is not active (`MayAnnounceSummary`: `IsVisible` and
  `Window.IsActive` at the moment of the announcement; the text is then consumed), and not while a result or "Working" is
  shown – such a message cancels a summary that waits.
- *Unchanged.* A new message is announced at once: Done and Working politely, Attention and Error assertively; a new count
  of the same message is not. The summary after a Working that was *not* shown is a change of the summary.
- *The name follows the announcement*: while a changed summary waits, `AutomationProperties.Name` keeps the old text and
  takes the new one with the announcement (the control raises `Announced` and counts `Announcements` at that moment,
  whether or not a screen reader listens – `ListenerExists` is false in a test), so the throttle does not depend on whether a screen reader speaks a changed
  name of a live region by itself (nobody could check that on Linux; *Not seen on a screen*). A language switch sets the
  name at once.
- *The case that motivated it*: the settings search of the Group Policy area ("N settings found" is said once after the
  typing stops). The selection ("· 1 selected") is part of the same summary – the owner's question 4.

##### V2b-5b: the status pill, the empty state and the skeleton (decision 6, unit 3)

Three controls of `App/Controls`, each with a style in `Themes/Controls.xaml` that the control takes by itself, each with a
first use, and no colour, duration or animation of its own. How to choose among them is *Pill, empty state or skeleton?*
of [v2-status-controls.md](v2-status-controls.md).

- *`StatusPill`* (`Kind`: `Presentation/Feedback/StatusPillKind` – `Unknown`, `Ok`, `Info`, `Attention`, `Error`; `Text`).
  The picture of the kind at 16 px (`AreaIconView`; the glyph in the monochrome style and High Contrast) and the word, 22 px
  high, `Ad.Radius.Pill`; each kind has its own picture and glyph (`StatusUnknown` with the question mark), so meaning is
  never colour alone; the surface is the tint of the kind ("unknown" has none) with a 1 px `CardStrokeColorDefaultBrush`
  stroke for High Contrast. The word is the `AutomationProperties.Name`; one `Text` element, no focus, no pointer.
  *Uses:* every check and the worst result of every area of the readiness report (`ReadinessRowViewModel.PillKind`,
  `ReadinessGroupViewModel.PillKind`, `ReadinessText.PillKind`) and every health check of the Watchdog status tab
  (`WatchdogHealthCheckRowViewModel.PillKind`); the pills of a list are one column (`Grid.IsSharedSizeScope`,
  `SharedSizeGroup`). The channel and domain controller rows of the Watchdog status and its card headers keep their glyphs.
- *`EmptyState`* (`Icon` – an `ObjectIcon` at 48 px –, `Message`, `ActionText`, `ActionCommand`, `ActionParameter`).
  Collapsed while `Message` is empty; centred, at most 420 px wide, the sentence in the secondary text colour, the action
  the line's `Ad.LinkButton` (shown only with a label *and* a command); a group named by its sentence for a screen reader.
  Since 0.16.1 each use names its list as `FocusTarget`: when the action goes away while it has the focus, the focus goes
  to the list – the keyboard focus, or the window's focus in a window that is not active – and not to the window (audit
  ACV-3). The state of a list is one value, `Presentation/Feedback/EmptyListState` (`Message`, `Icon`, at most one
  `PageStatusAction`; `EmptyListState.None`), bound one way. *The rule of when a list is empty* (computed by the view
  model, tested on Linux): the read of the shown list **ended well** (a flag set when the load completes, cleared when a
  load begins; a stop or a failure leaves it off), nothing loads, no error, no rows – "could not be read" is the line's
  error, a stopped read the line's attention, the first read the skeleton's. *Uses:* the object list of the main window and
  of the Find window (`ObjectListViewModel.EmptyState`: "There are no items to show in this view." with Refresh; "No object
  matches the filter." with "Clear the filter" when a filter hides rows – a chip, or a quick filter text that hides rows
  that were read, so a text over an empty container is no such filter (on a very large container the text filters on the
  server and counts as soon as it is there); `ClearFiltersCommand` puts the text and every chip out and reads once, at
  once, when a server filter was on), the Group Policy objects (`GroupPolicyObjectsDocumentViewModel.EmptyState`: "No GPO
  matches the search." with "Clear the search", "There are no Group Policy objects in this domain." with Refresh) and the
  PKI templates (`PkiTemplatesDocumentViewModel.EmptyState`: "No template matches the filters." with "Clear the filters",
  "No certificate templates were found." with Refresh). The other lists with a `ListNote` keep it (the owner's question 6).
- *`Skeleton`* (`RowCount` 1–12, 8 by default; `RowHeight` 26; `IsActive`; read-only `IsShown`). The style holds the panel
  `PART_Rows`; the control builds the rows (a 16 px picture and three bars of fixed lengths that differ per row) as
  `Border`s of `Ad.Skeleton.Bar`. The bars are `ControlStrongFillColorDisabledBrush` (`#51000000` light, `#3FFFFFFF` dark:
  about 2.2:1 on the window background and the document panel's layer) with a 1 px `ControlStrokeColorDefaultBrush`
  outline that draws the bar in High Contrast (audit ACV-2: as first built they were the card stroke brush, about 1.14:1
  and 1.04:1, and a dark list showed blank space; the closed set has 29 keys with it). Collapsed while not active; **the
  bars appear after `Motion.WorkingDelay`** on the same `IStatusScheduler` seam; with motion `Motion.Pulse` runs one
  opacity animation on the host of the rows (down to 0.55 and back over `Motion.Shimmer`, 1.6 s each way) only while shown
  *and* visible, and since 0.16.1 stops while its window is minimized (`StateChanged`). Decorative: no peer, focus or
  pointer. *Use:* the object list, in the grid cell of the list under the column headers (top margin 29 px), 12 rows of
  26 px, `IsActive` bound to `ObjectListViewModel.ShowsSkeleton` – loading, the **first read of a location that is not the
  one shown** (set when a location is shown, cleared when a read of it ended well or put rows on screen – so after a read
  that failed or was stopped before its first row, Retry or Refresh is still its first read), no error, no row yet. A
  reload of a list that was shown (F5, a chip, a sort, `ReplaceLocationAsync`), a stopped and a failed read never show it.
  The opacity pulse instead of the sweep of 5.2 row 10 is the owner's instruction: no gradient, no opacity mask.
- *Decisions of the unit.* (1) The pill takes its kind from a view model property, never a converter in XAML
  (`StatusPillKindTests`). (2) The empty state is a value of the view model, not triggers in the view. (3) The delay of
  the skeleton is the control's: the model says "the first read runs" at once, as the holder says "Working". (4) No new
  colour: the bars use keys of the closed set (the card stroke brush as first built, the strong disabled fill since
  ACV-2). (5) The pill words and empty sentences are strings of both languages (`List.EmptyFiltered`, `List.ClearFilter`,
  `GpEditing.GpoNone`, `GpEditing.ClearSearch`, `PkiTpl.EmptyNone`, `PkiTpl.EmptyFiltered`, `PkiTpl.ClearFilters`; `List.Empty`
  and `Commands.Refresh` of before).

##### V2b-5b: taskbar progress and the close question (decision 6, unit 4)

Two answers to "this window works", both made of what the holder already says (`Current`, `Operation`) and the flag of the
operation.

- *Taskbar progress – what it shows.* `TaskbarProgressTracker` (`Presentation/Feedback`, tested on Linux with a fake clock)
  follows one holder and gives `State` (`TaskbarProgressState`: a `TaskbarProgressKind` – `None`, `Indeterminate`, `Normal`, `Paused`, `Error`, and a
  fraction). Working with a part done is `Normal` with that fraction; without a count, and while "Stopping…", it is
  `Indeterminate`. An operation that ended with a state that lasts keeps the button `Paused` (yellow) or `Error` (red) at the
  fraction where it stopped (a full bar when it had none) for as long as the page shows that state – **latched only when the
  progress had been on the button**. Everything else (the summary, a closable result, a state that lasts with no operation
  behind it, no holder) is `None`. The taskbar button of every window that has one shows it (18 of the 41 windows); a dialog
  without a button of its own (`ShowInTaskbar="False"`: the plan preview, Reset Password, the property sheet and 20 more)
  shows its progress in its status line only, and its owner's button does not take it over – the owner's decision of 25
  November 2026, final.
- *Which holder, and when.* The holder in front: a window with a line follows its holder (`Current` already includes
  `Front`); the main window follows the selected tab through `IHasFrontStatus.FrontStatus`; a window without a holder (the
  message dialogs) is never touched. Switching holders starts from nothing. **The delay is the line's**
  (`Motion.WorkingDelay`, handed in as a function): the button follows the line *as shown*.
- *Where it is wired.* `Behaviors/TaskbarProgress.cs`: `TaskbarProgress.Register()` adds one class handler for the
  `Loaded` event of every `Window`, called from `AppHost.InitializeAsync` (the application, the smoke test and every UI
  test). Per window one `Follower` (an attached property) owns a tracker, takes the view model's holder
  (`IHasFrontStatus`, else `IHasPageStatus`, else none; again when the `DataContext` changes) and puts `State` on
  `Window.TaskbarItemInfo` (the main window's carries the connection's dot; one is created when there is something to
  show). `Closed` ends it. Not motion. The known exceptions of the taskbar calls (`COMException`,
  `InvalidOperationException`, `Win32Exception`, `NotSupportedException`) are swallowed. `TaskbarProgress.Time`
  (`TimeProvider`) is the seam of the UI tests.
- *What is a write.* `OperationScope.Writes` (`OperationWrites`: `None` – a read, the default –, `Changes`, `Messages`,
  `Other`), set where the operation begins (`PageStatusHolder.Begin(..., canCancel, writes)`); `ExecutionStatus` sets
  `Changes` itself. Nothing is guessed from a name: every `Begin` of Presentation was read. **Writes:** the execution of a
  plan (batch editor and wizard, Reset Password, Recycle Bin restore, the Group Policy plan preview and its undo); the save
  of the property sheet and "New Object" (`Changes` that cannot be stopped); the sends of Korespondencja (drafts and the
  test message too), of the e-mail messages window (its test message too) and the test of a Watchdog channel
  (`Messages`); the update of the central store, the backup of GPOs, the remote commands that do something (refresh the
  policy, restart, abort the restart) and the Watchdog's writes – acknowledging, saving the configuration, queuing a
  digest, retrying a delivery, none of which can be stopped (`Other`). **Reads, by decision:** every list, check, preview,
  search, planning and connection attempt, the SMTP connection test, the wizard's file reads and its "Updating".
- *What the question does.* `RunningWork` (`Presentation/Feedback`, a localizer and an `IDialogService`) looks at the
  holders of the window's view models – the own holder, those listed through `IHasPageStatusParts` (the Korespondencja
  pages, the Watchdog sub-tabs, the e-mail messages tab of the settings, every tab of the shell) and everything in front of
  them – and only at operations whose `Writes` is not `None`. **A read** is no question: the window closes and the read is
  cancelled when the view model is disposed. **A write that can be stopped** is asked about with the title of the window,
  the text of the line and one sentence of what the stop does (`CloseWork.StopChanges`, `StopMessages`, `StopOther`;
  several writes are one question with the strongest sentence). *Stop* is the holder's own Stop – the line says
  "Stopping…", the token is cancelled, `ExecutionStatus` stops the activity – and the window closes **after the operation
  ended** (`OperationScope.Finished`), never in the middle of a step; *Don't close* keeps the window and the operation (the
  third answer of an execution, and the labelled buttons, came with D-A, below). A write that was stopped already is not
  asked about again: the window waits for its end. The windows that refused to close silently before (New Object, the
  property sheet while it applies, the store update) now say why. **A write that cannot be stopped** is no question: the
  window says it is still working (`CloseWork.Wait`, a notice) and stays open.
- *Where it is asked.* `WindowViewModelBase.CanCloseAsync` is no longer overridable: it asks `RunningWork` first and then
  the window's own questions in `CanCloseCoreAsync` (unsaved changes, generated passwords, "not while it is busy"). So every
  window the lifecycle (`WindowViewModelLifecycle`, `WindowViewModelHost`) closes – title bar, Alt+F4, a Close or Cancel
  button that asks `CanCloseAsync` – asks it, and the old questions of Korespondencja and the e-mail messages window are this
  one. `ShellViewModel.CloseTabAsync` asks it of a tab. The main window asks it first of its tabs and the windows it owns,
  then about the connection's background work (D-A: one question).
- *Decisions of the unit.* (1) The taskbar follows the line, not the model (the same delay). (2) A state that lasts is
  latched only when the progress was on the button. (3) `Writes` is a kind, not a boolean: the kind chooses the sentence.
  (4) One mechanism over holders for the main window, a tab and a window view model; `IHasPageStatusParts` for more holders
  than are shown. (5) `CanCloseAsync` is a template method so that no window can forget the question. (6) Closing waits for
  the end of the operation with no time limit: "never kill a write mid-step" is the owner's rule.
- *Limits* (the owner's question 8 and *What is still open after V2*): a write on a page that is not in front is asked
  about but is not on the button, as it is not in the line; a write that cannot be stopped keeps the main window open too;
  no time limit on the wait after Yes (a second close joins the pending one); the settings window saving its own settings
  is no write (no operation, a file); an operation that writes without a holder (the activity centre's own, an export, the
  clipboard) is not marked.

##### V2b-5b: counts (unit 5)

Recounted by a script over the tracked files, comments excluded (`XamlSourceTests` counts the same with its own
expressions).

- *Banners: none.* No XAML file names `Ad.ErrorBar` or `Ad.WarningBar` (89 XAML files: `App.xaml`, 5 dictionaries of
  `Themes/`, 83 views). They were 106 uses in 54 files when the stage was planned, 43 + 58 in 51 files at the end of V2a.
  **One** `ProgressBar` (the row of an activity in `Views/MainWindow.xaml`; 65 at the end of V2a); "busy" is a
  `ProgressRing` (5 elements in 4 views) or the ring of a line.
- *Views.* Of the 83 views **45 have a status line** (one `c:StatusLine` named `PageStatus` each: 20 in `Views/` with the
  Watchdog tab, 14 in `GroupPolicy/`, 4 in `Pki/`, 3 in `EventLogs/`, 2 in `Computers/`, one each in `Correspondence/` and
  `Readiness/`), **29 converted views have none** (the six views of the bulk wizard, the Watchdog pages and small windows, the
  dialogs that only collect input, the two small windows of Korespondencja, small views that hold notes, the rendered
  preview) and **nine never said a status** (the main window, `EventLogs/EventLogResources.xaml`,
  `GroupPolicy/GroupPolicyDiagnosticsResources.xaml`, `Controls/RichMessageEditor.xaml`, `ColumnChooserWindow`,
  `MessageDialogWindow`, `PowerShellHistoryWindow`, `ProblemReportWindow`, `SavedFiltersWindow`). 45 + 29 + 9 = 83. The two
  lists of `XamlSourceTests` are sorted, disjoint, every entry a view, and the views with a line are exactly the first
  list; the nine are on no list on purpose (a question for V3, which adds a header to every page).
- *The controls* (elements in the views' markup; an item template counts once): `StatusLine` 45 in 45 views; `ActionButton`
  62 in 32 (most in `CorrespondenceWindow` 8, `RemoteComputerWindow` 6, `ComputerReviewWindow` 4); `ProgressRing` 5 in 4;
  `StatusPill` 3 in 2 (`ReadinessView`, `WatchdogStatusView`); `EmptyState` 3 in 3 (`ObjectListView` – also the Find
  window's list –, `GroupPolicyObjectsView`, `PkiTemplatesView`); `Skeleton` 1 (`ObjectListView`); notes `Ad.Note.Info` 9
  in 9 views (11 in 11 at 0.16.1: the PowerShell window of R1 and the trigger of the bulk results), `Ad.Note.Attention` 55 in
  39, `Ad.Note.Error` 8 in 7. In no view, because they are set up once for all windows: taskbar progress (`TaskbarProgress.Register()`, called
  once by `AppHost.InitializeAsync`; it shows on the 18 windows that have a taskbar button, a dialog without one shows its
  progress in its status line only) and the close question (`WindowViewModelBase.CanCloseAsync`).
- *Strings and tests* (at the end of V2b-5b): 8,462 strings in each resx file (8,448 at the notes of 0.16.0: 17 added – the
  stopped sentence and its clause in three plural forms each, the four texts of the close question, the seven sentences and
  actions of the empty lists – and three removed); `AdMng.Core.Tests` 5,526 passed; `AdMng.Presentation.Tests` 3,666;
  `AdMng.App.UiTests` 613 test methods (Windows only).

##### V2b-5b: tests and what the Windows runs taught

- *Added.* Unit 1: `BatchExecutorStopTests`, the SYSVOL cases of `SysvolPipelineTests` and `TransactionCancellationTests`,
  the sentence in `ExecutionStatusTests`, the canary in `BulkCreateBatchEditorTests`;
  `FakeDirectorySession.BeforeOperationAsync` holds calls without blocking a thread. Unit 2: `StatusFlowTests` (pure logic,
  in `AdMng.Presentation.Tests` since 0.16.1; `Cancel` and its test were removed then – nothing called it, audit ACV-4),
  `StatusLineTimingUiTests` (the real control on a manual clock, and one test on the real clock). Unit 3:
  `StatusPillUiTests`, `EmptyStateUiTests`, `SkeletonUiTests` (with the contrast of the bars in the light, dark and High
  Contrast dictionaries since ACV-2), `ObjectListEmptyStateUiTests`, `ObjectListEmptyStateTests`, `StatusPillKindTests`,
  and two source rules (the three styles have no colour of their own; every pill, empty state and skeleton is bound to what
  makes it complete). Unit 4: `RunningWorkTests`, `TaskbarProgressTrackerTests`, `ShellRunningWorkTests`,
  `TaskbarProgressUiTests`, `CloseWhileWorkingUiTests`. Unit 5's prose test of the header of `Controls.xaml` was replaced
  in 0.16.1 (audit ACV-6) by `ControlStyleUiTests.EveryControlOfOurs_ThatDeclaresAStyleKey_TakesThatStyleByItself`.
- *Lessons of the Windows runs*, each written next to the test that learned it. **A press is not a call**:
  `ControlHost.Press` goes through the Invoke pattern, which posts the click at `Input` priority, below the `Normal` continuation of a finished call, so a test that presses
  Stop holds the call until it has *seen* the Stop take effect and releases it afterwards. The working look is 150 ms late,
  so a test waits for the line to say "Working" before it asserts "Stopping…" (the first scan of the UI tests missed two that
  waited for the model instead). A collapsed control has no template until it is laid out once. A test that moves a fake
  clock right after a recorded call waits until the code under test has created its timer (`TimerWatchingTime` in
  `WatchdogPollerTests`); the waits of the Watchdog presentation tests are on events with a bound of 60 s (the runner has
  stood still for 8 to 20 s per process). A style key that is wrong compiles and fails at run time: the new keys were proven
  by a script over the real XAML files.
- *For whoever shortens the Windows job.* The tests of this increment hold their calls and wait for events. The biggest
  outlier of *Slowest tests* was `TheDetailsPane_ShowsARing_…` (it waits for idle while a ring turns); the other 10 s event
  waits of `AdMng.Presentation.Tests` (PKI, event log, readiness, property sheet) could take the 60 s of
  `WatchdogTestWait` at no cost.

##### V2b-5b: not seen on a screen

Nothing of this increment was seen on a screen or a taskbar; the Windows CI tests assert properties, template parts,
geometry and the model, not pixels, and a screen reader was never heard. To confirm in light, dark and High Contrast:

- *The stopped line:* the new sentence wraps to two or three lines in the dialogs.
- *The delay and the announcement:* the 150 ms before "Working" and the empty band for that time; whether Narrator and NVDA
  treat a `LiveRegionChanged` of a polite status bar as speech, and whether they would also speak a changed name by itself
  (the CI windows are not activated).
- *The three controls:* the tint of the pill in the dark theme and its outline in High Contrast; the 48 px picture and the
  420 px sentence of the empty state; the grey of the placeholder bars on the layer colour, the 29 px offset under the column
  headers at other densities and the breathing of the rows; the width of the pill column in a narrow window; the sentence of
  the Find window's empty list, whose own line is switched off.
- *The taskbar and the question:* the button itself (also in a remote session and with the taskbar hidden), the yellow and
  the red of a state that lasts, the wording and wrapping of the close question with what is running listed one per line,
  and the order of the two questions of the main window.
- What V2a left unseen stays on its own list (*V2a: not seen on a screen*).

#### D-A repair as built (closing a window during an execution)

The owner's decision D-A on audit finding F2 (MEDIUM: the V2b-5b question offered only "stop and close?", the baseline let
an execution go on in the background): the close question of a window that executes a plan offers **three answers** –
*Stop and close* (the stop finishes the object in progress, the window closes once the execution ended), *Close and continue
in the background* (the window closes at once, the execution goes on to its end, and its outcome stays visible and
reachable: the activity row, a notification or dialog of the connection, the session log), and *Don't close*. Rule 5 and the
audit are unchanged: the execution was always an activity of the connection that the window only followed.

##### D-A: ownership, the report, the question

- *Ownership.* `OperationScope.Run` (`IWindowRun`, set by `ExecutionStatus` at `Begin`) is the execution a window follows.
  `IWindowRun.LeaveWindow` ends the operation without a word (the line shows its summary), stops following the activity and
  marks it *left*; the window's code returns on `execution.LeftWindow` after its await (the guard that replaced the
  `IsDisposed` checks of the batch editor, the plan preview, Reset Password and the Recycle Bin). `ActivityViewModel` keeps
  a window state – no window (its caller reports: `ApplyAsync`, the property sheet, New Object, the computer account
  reset), followed, left, returned – that changes atomically (`Interlocked`), so leaving and the coordinator's return are
  decided once (`TryReturnToWindow` is false only for a left activity). A part that starts after the run left (the next
  account of the wizard after a forced close) is marked left and not followed; the wizard checks its disposal before each
  first account.
- *The report.* The connection says how a run ended with the sentence of the line (`ExecutionOutcome`, extracted from
  `ExecutionStatus.Complete`): a notification when nothing failed (done, or stopped), else an error dialog with the lead, up
  to ten objects with their reasons, "…and N more" and `Changes.Status.SessionLogNext`; a failure as a whole is a dialog with
  the reason. `ChangeCoordinator.ExecuteCoreAsync` says it at once for a run that left its window; for a run whose result
  goes back to its window it keeps the same report on the activity (`ActivityViewModel.KeepReport`: a closure over the
  texts, never the result with its plan), and the window hands it on with `IWindowRun.WindowClosed`, which
  `WindowViewModelBase.Dispose` calls after the host closed the window for the runs its close looked at
  (`RunningWork.ConfirmCloseAsync` `reportOnClose`); it is dropped when the window stays or its line said the result before
  any close (`ExecutionStatus.Dispose`, `WindowStays`). So the failure dialog is asked for when the closing window is gone
  (the real `DialogService` owns a dialog by the active window of the connection). The kept report says what the window's
  line said (`ActivityViewModel.ReportInsteadOf`, `ReportFailureInstead` – for the wizard more than the last activity did).
  A window whose success toast is its whole report is not reported again (`ExecutionStatus.WindowNotifies`: the Recycle Bin
  and Reset Password when they showed it). The batch editor's results toast ("Succeeded: n, failed: f, skipped: s") says
  neither a stop nor a reason, so it is for an open window only (`ExecutionStatus.NotifyWhileOpen`: said at once when no
  close looks at the run, held while one does, left out when the window closes – the connection reports). The report is
  posted to a later turn of the UI thread (`IUiDispatcher.InvokeAsync`, `.Forget()`) and the dialog is not awaited, so it
  never holds the execution. An object changed only in part counts as changed (`Changes.Status.CountsPartly`).
- *The question.* `IDialogService.AskCloseAsync(title, message, canContinue)` with `CloseAnswer` (the labelled dialog
  `MessageDialogViewModel.CloseQuestion`: *Stop and close* destructive, Enter and Esc *Don't close*; a closed connection
  answers *Don't close*); every `RunningWork` question uses it. Three answers when every write is a run that can leave now
  (`CanLeave`) and need not stay (`MustStayReason`: `CloseWork.NoBackground.Passwords` – batch editor, wizard and Reset
  Password with generated passwords –, `.Caller` – the GPO plan preview, whose callers act on `ChangedDirectory` –,
  `.FirstAccount` – the wizard's canary); otherwise two, with the reasons under the sentence. The window's own questions
  (`CanCloseCoreAsync`) come after the answer and before anything is stopped or left when the background was offered, after
  the end otherwise. The window closes as answered, never kept against the answer and never refused without a word: a run
  whose result came back under the question, a window that is finishing (the Recycle Bin's re-read) and a run already
  stopping close after the window's code ended; in each of these cases, as after *Stop and close*, the run is handed on
  (`IWindowRun.ReportByConnection`, also for a run that must stay) and the connection says how it ended once the window
  closed. Only the window's own questions can still keep it (`WindowStays`). An answer that can no longer be honoured is
  asked again. An execution that lost the line is stopped through its run. A second close joins the pending one; a forced
  close (`Dispose`) lets every run leave so that the connection reports it.
- *The connection window.* `MainWindow.ConfirmClose` asks `RunningWork` once with `IConnectionWork` (the activity centre:
  running activities no window follows) – two answers and `CloseWork.NoBackground.Connection`, lines
  `CloseWork.BackgroundLine`; Stop stops them without a report (`StopBecauseTheConnectionCloses`, honoured by `ApplyAsync`
  too) and waits for their end, unbounded and asynchronous. It gives only its own reason. An owned window that is finishing
  is waited for. `Shell.CloseWindowWhileRunning` is gone. A write that cannot be stopped is the `Wait` notice before anything
  is listed.

##### D-A: what each window answers

| Window | Answers | Why |
|---|---|---|
| Batch editor (edit mode) | three; two with generated passwords (*Passwords*) | Results, Retry failed and Undo go with the window; generated passwords exist only in it |
| Bulk creation wizard | two during the first account (*FirstAccount*) and with generated passwords (*Passwords*); three for the rest | the canary loop is window code; the connection then reports the rest only |
| Reset Password | three with a typed password; two with generated ones (*Passwords*) | the check before the run is a read: closing ends it and nothing is reset; Cancel stays enabled |
| Recycle Bin restore | three | the window's own after-close report is gone; the re-read is skipped when the window closes after the run; its success toast is its report |
| Change plan preview (GPO) | two (*Caller*) | Close and Esc ask instead of being disabled; how far a stopped plan got is said by the connection after the window closed |
| Property sheet, New Object | none: the `Wait` notice | one object, a write that cannot be stopped, follow-ups that exist only in the window |
| Main window | two (*Connection*) | closing ends the scope; one question for tabs, owned windows and background work |
| `ApplyAsync`, computer actions | no question | already the connection's; listed by the main window |
| Tabs, Messages and Other writes | two (unchanged meaning) | no change plan, no run |

##### D-A: deviations signed off, and the rounds of verification

- *Deviations from the letter of D-A, signed off by the owner on 25 November 2026* (audit question D-A-DEVIATIONS of
  0.16.1: all five stand as built and as written here). (1) The property sheet and New Object keep the `Wait` notice: one
  object whose write cannot be stopped, follow-ups only in the window (the typed values kept on a refusal, the re-read,
  `ObjectChanged`, `CreatedDn` for the caller), and the save can last up to the request time-out (60 s) when the DC does not
  answer – during that time neither the sheet nor the main window can be closed. (2) The plan preview offers no background
  (its callers act on `ChangedDirectory` at once), and *Stop and close* between two objects of a GPO plan leaves a part to
  undo while the preview's Undo goes with the window. (3) Generated passwords keep the run in its window. (4) The wizard
  offers the background only after the first account. (5) A run that is already stopping is not asked about again: the
  window waits for its end and the connection says how it ended.
- *Found by the verifiers and fixed* (second round): a Recycle Bin restore whose result came back under the question was
  closed with *Stop and close* and reported nowhere; *Stop* pressed before the close left a silent wait and no report; the
  failure dialog would have been owned by the closing window; a stopped GPO plan preview closed without anyone saying how
  far it got; the connection window refused its close without a word while an owned window finished, and repeated the owned
  windows' reasons. (Third round): the batch editor dropped the connection's report after *Stop and close* (its own toast
  counted only what ran and never said a stop) – it now reports like every other window (`NotifyWhileOpen`), and the kept
  report is made again from the window's result, so the wizard stopped during its first account is "stopped: 1 of 5 objects
  done". The direct `Dispose` calls in the tests are named forced closes by the owner
  (`AForcedCloseByTheOwner_HandsTheRunToTheConnection` and two more).
- *Tests.* Presentation: `RunningWorkTests`, `ExecutionStatusTests`, `ActivityCenterViewModelTests`, `ChangePipelineTests`
  (`TheReportNeverHoldsTheExecution` uses a dialog double that blocks like the real one), and through the real close path
  (`TestWindowHost`): `BatchEditorStatusTests` (with `B2Harness.BeforeExecution`), `BulkCreateStatusTests`,
  `ResetPasswordStatusTests`, `RecycleBinStatusTests`, `ChangePlanPreviewStatusTests`, `PropertySheetStatusTests`,
  `WindowCloseTests`. Windows CI: `DialogWindowTests.TheCloseQuestion_HasThreeButtons_OrTwo_EnterAndEscKeepTheWindow`,
  `CloseWhileWorkingUiTests`, `MainWindowTests` and the smoke test (both dialogs in both language passes).

##### D-A: not seen on a screen

The three-button dialog, its wrapping with the reasons, the toast and dialog of a run reported without its window (which may
appear over another window of the connection – multi-window 3.6), and the main window's wait after *Stop and close*. That the
failure dialog comes after the closing window is gone is asserted on the model (`TestUiThread`, `TestWindowHost`) and by one
Windows UI test with the real `DialogService` and the real Recycle Bin window
(`CloseWhileWorkingUiTests.ARestoreStoppedInItsLine_ThenTheWindowClosed_TheRealFailureDialogComesAfterTheWindowClosed_AndIsNotOwnedByIt`).

### V3 – Page skeleton: header, toolbar card, list toolbar (L)

- **Scope:** `PageHeader` with description and guide link for every document type; `ToolbarCard`; `ListToolbar`
  (filter, Total/Displayed, columns, export, selection menu, selected count) on the document lists; the fixed part
  names of 6.1; compact density tokens everywhere; tooltip and access-key sweep on the pages touched; copy audit.
- **Files:** the document templates of `MainWindow.xaml` and their views (`EventLogs/`, `GroupPolicy/`, `Pki/`,
  `Readiness/`, `Views/Watchdog/`, `ObjectListView.xaml`); `Presentation` document view models; `Strings*.resx`. From
  P2a + P4a on, the `Pki/` documents are pages of the *Certificates* window and already carry the 6.1 part names; the
  window itself is restyled in V6.
- **Tests:** skeleton source test; description and guide link per document in both languages with link check; list
  toolbar tests on one list of each kind.
- **Screenshots and docs:** every document picture; guides get the same page names as the program.
- **Exit criteria:** G5; each page shows header, status, toolbar, content in this order.
- **Risks:** per-list differences (virtual lists, grouped lists) that resist one toolbar.

### V4 – Shell: title bar, search, areas, Home (L; the riskiest stage)

- **Scope:** custom title bar with the connection identity, back and forward, search, activity, help; unified
  search (6.5) with highlight; area strip (N2) or pane (N1) per the owner's decision; Home document; breakpoints
  and persisted layout; menus per 6.3.
- **Fallback:** if `WindowChrome` cannot be made reliable (snap layouts, RDP, High Contrast, Windows 10), the same
  content goes into a 40 px row under the system title bar. Nothing else depends on which.
- **Files:** `Views/MainWindow.xaml` and code-behind, `Presentation/Shell`, `Presentation/Navigation`,
  `Services/WindowService.cs`, `SmokeTest.cs`.
- **Tests:** `MainWindowTests`, `MultiWindowTests`, `NavigationTrackTests` updated; G1 index test; title bar tests
  (drag area, caption buttons, identity colour); narrow-width layout test.
- **Screenshots and docs:** the main-window pictures; README feature section and both READMEs' screenshots; the
  guides' "where is what" passages.
- **Exit criteria:** G1; every menu command of 0.15.0 is reachable by search and by at least one visible path; two
  connection windows remain distinguishable at a glance.
- **Risks:** `WindowChrome` on the supported systems; tests bound to menu items; habits of ADUC users.

### V5 – Settings as cards, one dialog style, teaching tips (M)

- **Scope:** one dialog layout; teaching tips for at most eight places; *What's new* card. The settings with categories
  and cards (6.6) were pulled ahead as **V5a** (below); what V5 still owes them is the move into the main window as a
  page, which comes with V4's shell.
- **Files:** `Views/MessageDialogWindow.xaml`, `Services/DialogService*.cs`, `Presentation/Dialogs`.
- **Tests:** `DialogWindowTests` follow; safe default button test over all confirmations.
- **Screenshots and docs:** dialog pictures.
- **Exit criteria:** every destructive confirmation defaults to the safe button and names the domain; every setting
  is found by search (met by V5a for the settings window).
- **Risks:** none left from the settings; the dialogs are many and small.

#### V5a as built (settings as cards, ahead of V3 and V4)

The owner asked to "substantially expand the program's settings, with clarity and the program's new style", so the
settings part of V5 was designed and built on its own, before V3 and V4: [v5-settings.md](v5-settings.md) is the design
(decisions D1–D20, new settings N1–N13, the owner's answers to its section 10) and its section 9 says, unit by unit,
what was built. In short:

- **The window** stays a modal dialog of the connection window (owner's answer 2), 960 × 680 DIP and resizable down to
  760 × 560: the search box and eleven categories in three groups on the left (`CategoryList`, selected by id), the page
  on the right (`SettingsPages`, a `TabControl` without a tab strip, a plain pane for UI Automation), the status line
  above both, the footer with the unsaved count, *Save* and *Cancel*. The page skeleton follows 6.1: a header (area
  icon, name as heading level 1, one sentence, the chapter of the guide `SETTINGS.md` / `USTAWIENIA.md` as text), then
  the cards in a `ScrollViewer`, so V3's `PageHeader` can replace the header without anything else moving.
- **New controls** that V3–V5 reuse: `SettingsCard`, `SettingsExpander`, `SettingsPages`; styles `Ad.SettingsCard`,
  `Ad.SettingsRow`, `Ad.SettingsExpander`, `Ad.SettingsNav`, `Ad.SettingsPages`, `Ad.Switch`, `Ad.SettingsResult`; the
  first use of `Motion.Highlight` (a search result's card, 2 s; an outline without motion).
- **The model** is a catalog of every setting (`Settings/Catalog/`: categories, cards, kinds P/C/L/S/T, export groups)
  that drives search, the *Custom* / *Not set* marks, the resets, the dirty-only Save, export and import, the palette
  entries `settings.<id>`, and a reflection test that no persisted setting is outside it.
- **Not done here and left where the note leaves it:** the settings as a page in the main window (V4); one dialog style
  for the confirmations of the window (V5); the *Guide* as a link (question 12 of section 9: the guides are not shipped
  and GitHub is not decided); remembering the window size (V4's persisted layout); a look at it on a screen – pilot
  scenario I9 (PILOT.md 3.8); the README picture `45-settings.png` is in the README pair since RN-U9 of the rename.

### V6 – The large windows (L)

- **Scope:** skeleton, cards, tokens and density in `PropertiesWindow` (2,340 lines), `CorrespondenceWindow`
  (1,742), `BatchEditorWindow` (1,505), `AccountReviewWindow` (1,116), `UserMessagesWindow` (905),
  `CompareObjectsWindow`, `RecycleBinWindow`, `ComputerReviewWindow`, the bulk-create wizard and the *Certificates*
  window of P2a + P4a (built before V3, the owner's decision of 2026-12-15); property sheet header card.
- **Tests and screenshots:** the window tests and pictures of each.
- **Exit criteria:** no window of the program is left in the old look; G6 holds for the whole app.
- **Risks:** sheer volume (about 11,000 lines of XAML); the rich message editor.

### V7 – Audit: accessibility, keyboard, performance, documentation (M)

- **Scope:** High Contrast and screen reader pass over every window; *Keyboard shortcuts* page; reduced-motion check
  on a remote session; budgets re-measured; final screenshot refresh; an ADR for the design language; guides in
  both languages brought in line.
- **Exit criteria:** all goals of section 1 hold with their tests in CI; the open points of *Not established* that
  concern shipped behaviour are closed.

### How the stages could interleave with the features (proposal)

**Decided by the owner on 2026-11-10:** V1 comes first, before R1. The rest of the table stays a proposal.

**Decided by the owner on 2026-12-15:** the certificates stage P2a + P4a – the *Certificates* window, signing
certificates for many people (.pfx and .sig files) and working with the CA
([p-certificate-services.md, section 3](p-certificate-services.md#3-p2a--p4a--the-certificates-window-signing-certificates-for-many-people-and-work-with-the-ca-design))
– comes before V3, in the next bigger release, so its row sits above V3; the window is built in today's style (the
V1/V2 parts and the fixed part names of 6.1) and restyled in V6 with the other large windows, the one window restyled
twice.

The agreed feature order is R1 (PowerShell window), then P2a + P4a (the *Certificates* window), then N (DNS and DHCP).
A renewal stage never blocks a feature, and a new feature window is written against the newest renewed parts, so
nothing is restyled twice except the *Certificates* window (restyled in V6):

| Release (in order) | Feature | Renewal | Why together |
|---|---|---|---|
| next | – | V1 | small, visible, sets tokens and icons before new windows appear |
| then | R1 | V2 | the PowerShell window is the first user of the status line and of "cancel where you started" |
| then | P2a + P4a | – | the owner's decision of 2026-12-15: before V3, built with the V1/V2 parts and the 6.1 part names, restyled in V6 |
| then | – | V3 | page skeleton before the next large feature |
| then | – | V4 | the shell change gets a release of its own |
| then | N (first stage) | V5 | new area in the strip; settings as cards |
| then | – | V6, V7 | the large windows, then the audit |

**As built:** V1, V2, R1 and V5a are built; P2a + P4a is next, then V3. The PowerShell window is the first window
written against the status line, the action button and the close question of V2 (the recipe is
`docs/dev/v2-status-controls.md`).

## 9. Open questions for the owner

**Decided on 2026-11-10:** question 1 – A1 (evolve the WPF app in place with our own controls); question 2 – N2 (the
tree stays primary, with the area strip); question 9 – V1 goes before R1. Until the owner says otherwise, V1 is built
with the recommended answers to the questions it touches: 4 (colour icons by default, monochrome as a setting),
6 (motion follows Windows) and 10 (Windows 10 and the server systems stay supported, with a solid background). The
other questions stay open until their stage.

1. **Technology:** do we evolve the WPF app in place with our own controls (A1, recommended), adopt WPF-UI (A2), or
   start a WinUI 3 shell (B)?
2. **Navigation:** does the tree stay primary with an area strip (N2, recommended), or do we build a navigation pane
   with the tree inside *Directory* (N1)?
3. **Menu bar:** keep it visible, show it only on Alt, or remove it once search and the area strip exist?
4. **Icons:** colour icons by default with monochrome as a setting (recommended), or the reverse as in the reference?
5. **Title bar:** a custom 48 px title bar with the search box (recommended), or the search in a row under the
   system title bar on every system?
6. **Motion in remote sessions:** follow Windows only (recommended), or default to off in every remote session?
7. **Density:** compact as the default with *comfortable* as an option (recommended), or compact only?
8. **After connecting:** open Home (recommended) or return to the place in the tree where the operator left off,
   with Home as a tab?
9. **Order:** may V1 go before R1 (recommended), or do the agreed features come first?
10. **Supported systems:** do Windows 10 22H2 and Server 2019/2022 stay supported through the renewal, accepting a
    solid background there instead of Mica?
11. **Property sheet:** pages as tabs across the top as today, or as a list on the left like the settings?
12. **Guide links:** open the guide on GitHub (needs internet access from the admin workstation) or ship the guides
    with the program?
13. **What's new:** the release notes in `docs/releases` are Polish only – do they become bilingual for the in-app
    card?
14. **Animated icons:** none (recommended), or a few hand-made ones later (refresh, done)?
15. **Dialogs:** real windows with one style (recommended), or in-window overlays like the reference?

## Not established

- How the reference and our renewed screens look and feel when running – nothing was run or seen.
- Whether our windows show the theme's Mica backdrop today or cover it with an opaque background.
- Whether Windows Server 2025 and remote sessions draw the backdrop, and whether a remote session reports
  `ClientAreaAnimation` as false by default.
- Whether the storyboards inside the WPF Fluent theme follow the Windows "Animation effects" setting.
- `WindowChrome` with the theme's backdrop: snap layouts, caption buttons, RDP, High Contrast, Windows 10.
- The drawing cost of colour vector icons in long virtualized lists, and the ClearType effect of opacity
  animations – both to be measured in V1.
- Today's baselines: time to first rows for 10,000 objects, start-up time, UI test run time, whether screenshots
  are identical between two runs, the main window's minimum size.
- WPF-UI beyond its NuGet metadata and public API: coexistence with `Application.ThemeMode`, behaviour of its list
  controls with our lists, accessibility of its controls, the licence of its embedded icon fonts, maintenance
  outlook.
- Windows App SDK: self-contained size for x64, single-file publishing of an unpackaged WinUI 3 app, WinUI 3 on
  Windows Server 2019/2022, UI test tooling, and SignPath Foundation's view of its licence.
- Whether our localization already has a helper for Polish plural forms.
