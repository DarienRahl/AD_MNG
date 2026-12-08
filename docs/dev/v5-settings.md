# V5a – Settings as cards: one settings window, more settings (design)

State: **accepted by the owner** (every answer of section 10 as recommended, D14 as amended), written against 0.17.0
(`00d79a1d`); **built** in units 1 to 5 (section 9, *As built*), nothing seen on a screen yet (pilot scenario I9). It
pulls the settings part of stage V5 of [v-interface-renewal.md](v-interface-renewal.md) (6.6 *Settings as cards*, the
6.9 wireframe *Settings, page Appearance*) forward and adds the settings the owner asked for. Decisions have ids
**D1–D20**, new settings **N1–N13**; section 9 is the build plan, section 10 the open questions with a recommended
answer each, section 11 says how the review of the draft was applied. The card owner lookup has its own note
([phase3-card-lookup.md](phase3-card-lookup.md), decisions L1–L14 and T1–T8); this note gives it its place in the
*Cards* category (D14) and nothing else. File:line references are to `00d79a1d`; `Settings/` means
`src/AdMng.Presentation/Settings/`, `SettingsWindow.xaml` means `src/AdMng.App/Views/SettingsWindow.xaml`; *card note*
means [phase3-card-assignment.md](phase3-card-assignment.md).
## 1. Goal and the owner's words

Owner (Polish, verbatim): *„dodatkowo pomyśl aby rozbuować zdecudowanie ustawienia programu uwzględniając przejrzystość
i nowy styl programu itp.”* – substantially expand the program's settings, keeping them clear and in the program's new
style. The same message asks for the card owner lookup (the test domain keeps the card serial number in
`uLLegPracCSN`), designed in its own note.

Done means, for the operator:

- one place for every choice the program remembers, in few enough categories to see them all at once, each choice with
  one sentence that says what it does;
- settings that today live only in `settings.json` or only behind a menu or a dialog can be seen and changed there;
- search, a mark on what differs from the default, restoring defaults that never wipes the environment's configuration,
  export and import;
- the look of the renewal (cards, icons, status line, notes, pills, empty state), light, dark and High Contrast,
  keyboard and screen reader.

## 2. What there is today

### 2.1 The window and its model

- `SettingsWindow.xaml` (1,126 lines): modal, 660 px wide, `ResizeMode="NoResize"`, `SizeToContent="Height"` (:19-23);
  three tabs *General*, *E-mail messages*, *Computers* (:101, :335, :929), each scrolling from 564 px (:107). *General*
  stacks six sections: Appearance (:110-200), Directory (:203-233), Batch operations (:236-259), View (:262-269),
  Watchdog pin (:272-296), Certificates (`PkiSection`, :299-331). The status line is above the tabs (:91-95), the error
  note above Save/Cancel (:74-83). Save is `IsDefault`, Cancel `IsCancel` (:57-66).
- `SettingsViewModel` (300 lines) reads `Current` once in its constructor (:90-106) and creates three sections –
  `UserMessageSettingsViewModel` (optional, :48-59), `ComputerSettingsViewModel` (:62-70), `PkiSettingsViewModel`
  (:73-81). Each section reads `services.Settings.Current` in **its own** constructor
  (UserMessageSettingsViewModel.cs:49, ComputerSettingsViewModel.cs:35, PkiSettingsViewModel.cs:21) and has `Error` and
  `Apply(AppSettings)`. `Messages` is get-only (:222) and is the `DataContext` of `MessagesTab` (SettingsWindow.xaml:335-338);
  the SMTP password box is wired once in the code-behind (SettingsWindow.xaml.cs:22-26). The tab shown is an
  `int SelectedTabIndex` whose value `MessagesTab = 1` puts the messages status in front (:30, :121-124).
- `SaveAsync` (:240-283) writes **every** field it shows in one `ISettingsStore.UpdateAsync`, applies language and theme,
  closes. `CancelAsync` closes without a word (:287-288). *Remove pin* waits for Save (`IsPinRemoved`, :268-271).
- Opened by *Tools → Settings* / Ctrl+, (`tools.settings`, ShellViewModel.Palette.cs:122) through
  `ToolWindows.ShowSettings` (src/AdMng.App/Services/ToolWindows.cs:127-132), `ShowDialog`, which disables every window
  of the UI thread ([multi-window.md](multi-window.md) 3.6).
- `JsonSettingsStore`: copy-on-write updates under a lock (JsonSettingsStore.cs:112-131), shared by all windows; every
  shell reacts to `Changed` (ShellViewModel.cs:928-953).

### 2.2 Inventory of every setting

Kind: **P** preference (a user choice with a default), **C** configuration of the environment (servers, addresses,
attributes, rules), **L** library (things saved with names), **S** remembered state (last run, history), **T** trust
decision (pins, confirmations). "File only" = no screen changes it.

| Setting (JSON path) | Stored | Shown / changed today | Default | Kind |
|---|---|---|---|---|
| `language`, `theme`, `iconStyle`, `windowBackground`, `motion` | AppSettings.cs:82-106 | SettingsWindow.xaml:126-185 | system, System, Colour, Theme, FollowWindows | P |
| `connectionProfiles[]` | AppSettings.cs:108, :256-276 | Connect window (ConnectViewModel.cs:510-534 save, :413-427 delete) | – | L |
| `connectionProfiles[].port` | AppSettings.cs:265 | **never read or written** (ConnectViewModel.cs:248-255 builds the options without it) | null | – |
| `lastProfileName` | :111 | ConnectViewModel.cs:207 preselects; deleting a profile clears it (:420-425) | null | S |
| `savedViews[]`, `pinnedContainers[]` | :114, :116 | ViewLibrary.cs:48-134, `view.importViews` / `view.exportViews` | – | L |
| `columnLayouts{}` | :119 | column chooser (ObjectListViewModel.cs:1791) | – | S |
| `showAdvancedFeatures`, `showDetailsPane` | :122, :124 | View menu / Ctrl+D (ShellViewModel.Commands.cs:720, :726) and SettingsWindow.xaml:262-269 | false, true | P |
| `liveUpdates`, `pageSize`, `inactiveDays` | :127, :130, :138 | SettingsWindow.xaml:203-233 | true, 500, 90 | P |
| `batchMaxParallelism`, `confirmationThreshold` | :132, :135 | SettingsWindow.xaml:236-259 | 4, 25 | P |
| `recentContainers[]` (DNs, max 30) | :141 | ShellViewModel.cs:803; 10 shown (ShellViewModel.Connection.cs:26) | – | S |
| `watchdog.serviceUrl` | WatchdogClientSettings.cs:13 | Watchdog tab, `SetAddressAsync` (WatchdogConnectionService.cs:230-256) | null | C |
| `watchdog.pinnedCertificateSha256` | :16 | trust dialog; removed in SettingsWindow.xaml:272-296 | null | T |
| `watchdog.lastSubTab`, `watchdog.filterPresets[]` | :19, :22 | Watchdog document | – | S, L |
| `accountReview.*` (parameters, checks, scope, check sets, privileges) | AccountReviewSettings.cs:59-67; PrivilegedAccessSettings.cs:46-59 | account review window | – | S, L |
| `computers.parameters` (incl. `endingSoonDays`), `.disabledReports`, `.scope` | ComputerSettings.cs:35-41 | computer review; `endingSoonDays` **also** in the Settings window (`EndingSoonDaysBox`, ComputerSettingsViewModel.cs:91-94, :194) | 90 days, … | S (`endingSoonDays` P) |
| `computers.placementRules[]`, `.releaseOverrides[]` | :43, :45 | *Computers* tab (SettingsWindow.xaml:1016-1121) | – | C |
| `computers.remoteTimeoutSeconds`, `.remoteUseHttps`, `.remotePort`, `.refreshUserPolicy` | :48-57 | :934-975 | 30, false, null, false | C |
| `computers.restartDelayMinutes`, `.restartMessage` | :60, :63 | :977-1014 | 10, null | P |
| `userMessages.fromAddress/fromName/replyTo/cc/testAddress` | UserMessageSettings.cs:91-103 | SettingsWindow.xaml:341-395 | null | C |
| `userMessages.defaultLanguage`, `.messagesPerMinute`, `.recipientsPerDay`, `.confirmationThreshold` | :105-115 | :397-441 | "pl", 30, 10,000, 10 | P |
| `userMessages.allowedLinkDomains`, `.transport`, `.outlookAccount`, `.outlookOnBehalfOfSender` | :118-135 | :397-504 | [], Automatic | C |
| `userMessages.timeZone` | :108 | **file only**; UserMessageServices.cs:106, DirectoryRowBuilder.cs:111 | `Europe/Warsaw` (UserMessageFields.cs:89) | C |
| `userMessages.renderedPreview` | :124 | **file only**; UserMessageComposerViewModel.RichHtml.cs:93 | true | P |
| `userMessages.smtp.*` (host, port, TLS, certificate check, auth, user name, EHLO) | UserMessageSettings.cs:20-46 | :506-642 | 587, STARTTLS required, system trust | C |
| `userMessages.smtp.insecureTlsConfirmed`, `.pinnedSha256` | :33, :38 | the same section | false, null | T |
| `userMessages.templates[]` | :138 | template library | – | L |
| `userMessages.salutations.*` | SalutationSettings.cs:20-44 | SettingsWindow.xaml:645-926 | SalutationData | C (lists L) |
| `savedFilters[]` | AppSettings.cs:159 | *Saved filters* (own export, SavedFiltersViewModel.cs:111) | – | L |
| `comparison.*` | ComparisonSettings.cs:13-22 | comparison window | – | S |
| `groupPolicy.showInTree` | GroupPolicySettings.cs:13 | View menu only (ShellViewModel.GroupPolicy.cs:235) | true | P |
| `groupPolicy.lastBackupFolder` | :16 | backup windows (GpoBackupViewModel.cs:113, :850) | null | S |
| `groupPolicy.backupCommentTemplate` ({0} = the date) | :19 | **file only**; GpoBackupViewModel.cs:114 | null | P |
| `groupPolicy.backupBeforeDelete` | :22 | delete confirmation only (GpoBackupViewModel.cs:115, :389-397) | true | P |
| `correspondence.subject … previewWidth`, `.lastDraft` | CorrespondenceSettings.cs:45-87, :98 | Correspondence window | – | S |
| `correspondence.downloadsPattern`, `.confirmationThreshold`, `.journalRetentionDays` | :89, :92, :95 | **file only** (RecipientsPageViewModel.cs:198, SendPageViewModel.cs:931, CorrespondenceViewModel.cs:284) | `*kontakty*.csv`, 20, 365 | P |
| `correspondence.templates[]`, `.builtInOverrides{}`, `.directoryFields[]`, `.mailboxes` | :101-107 | Correspondence window | – | L |
| `eventLogs.savedQueries[]` | EventLogSettings.cs:60 | event log document | – | L |
| `pki.showInTree` | PkiSettings.cs:16 | View menu only (ShellViewModel.Pki.cs:153) | true | P |
| `pki.certificateExpiryWarningDays`, `.caCertificateExpiryWarningDays` | :19, :22 | `PkiSection` | 30, 180 | P |
| `bulkCreate.profiles[]`, `.lastProfileIds{}` | BulkCreateSettings.cs:131-134 | the wizard | – | L, S |
| `cardAssignment.attribute`, `.format.*`, `.typedEncoding`, `.typedByteOrder`, `.scanGap` | CardAssignmentSettings.cs:145-171 | the card walk's pane | `serialNumber` (:146), hex, decimal, 50 ms | C |
| `cardAssignment.includePeopleWithCard`, `.sounds` | :148, :168 | the card walk's pane | off, on | P |
| `cardAssignment.confirmed` | :154 | the check scan (card note D6) | null | T |

Fixed values an operator may reasonably want to change: the request and connect time limits (Connection.cs:58, :61),
the "expiring" days (QuickFilters.cs:30, and the literal 30 in `Chip.Expiring` and `BuiltInView.ExpiringAccounts`),
the CSV separator and encoding (CsvFiles.cs:24-43), the "Copy as e-mail" separator (ObjectCopyFormats.cs:50), the toast
durations (src/AdMng.App/Services/NotificationService.cs:140-145), the filter chip row (on again at every start,
src/AdMng.App/Views/MainWindow.xaml.cs:396-401), the start (StartupOptions.cs has no connection choice), the first tab
after connecting (always the domain root, ShellViewModel.cs:270).

### 2.3 What the inventory shows

1. **Six settings exist only in the file** (`userMessages.timeZone`, `.renderedPreview`,
   `correspondence.confirmationThreshold`, `.journalRetentionDays`, `.downloadsPattern`,
   `groupPolicy.backupCommentTemplate`). The guides name the JSON keys only in the rule-1 table of what is stored where
   (docs/KORESPONDENCJA.md:660, docs/en/CORRESPONDENCE.md:675); no guide tells anyone to edit the file.
2. **Three only behind a menu or a dialog** (`groupPolicy.showInTree`, `pki.showInTree`, `groupPolicy.backupBeforeDelete`).
3. **Three "inactive" numbers** (lists, account review, computer review) and **three confirmation thresholds** (changes 25,
   messages 10, Correspondence 20): each right for its tool, none saying which is which.
4. **`connectionProfiles[].port` is dead.**
5. The window has outgrown its form: General alone holds six sections; long tabs scroll inside a fixed 564 px.
6. Save writes every field it shows (SettingsViewModel.cs:254-276). With more on one page, a value another window writes
   while the dialog is open – `groupPolicy.lastBackupFolder` when a backup started in window B finishes
   (GpoBackupViewModel.cs:850; background work goes on, multi-window.md 3.6) – would be overwritten by a stale copy.
7. **The card attribute default is `serialNumber`** (CardAssignmentSettings.cs:146). In the owner's domain it must be
   `uLLegPracCSN`; any reset that puts the default back writes cards to the wrong attribute, and the walk accepts it
   because `serialNumber` is in the schema.

## 3. Decisions

**D1. A modal window that fits the smallest supported screen.** The settings stay a modal dialog of the connection
window (ToolWindows.cs:127-132): a dialog keeps one writer at a time, Save closes it, and V4 moves the settings into the
main window as a page anyway (6.9), so a modeless window now would be built twice (question 2). Size 960 × 680 DIP,
`MinWidth` 760, `MinHeight` 560, `ResizeMode="CanResize"`, height capped to the work area. Budget at 1366 × 768 and
125 % (614 DIP high, about 576 DIP of work area under the taskbar): at `MinHeight` 560 the left column has about
560 − 31 (title bar) − 36 (status line) − 56 (footer) − 44 (search box) ≈ 393 DIP; 11 categories at 32 DIP and two
separators of 9 DIP need 370 DIP, so the list never scrolls. The error note sits in the right column (D2), so it never
takes height from the list.

**D2. Categories on the left, the page on the right, selected by id.**
- Left (240 px): the search box `SettingsSearchBox`, then `CategoryList` (a `ListBox`: list semantics for screen
  readers). Each item: the 20 px area icon (`AreaIconView`; a glyph in High Contrast and the monochrome style), the name,
  and at the right a dot glyph when the category has unsaved changes and the error glyph when it holds a value that is
  not valid (never colour alone: the automation name says it, D11).
- Right: the page host `SettingsTabs`, a `TabControl` subclass `SettingsPages` (src/AdMng.App/Controls) whose template has
  no tab strip and whose automation peer is a plain pane (`FrameworkElementAutomationPeer`), so a screen reader sees the
  shown page and no list of hidden tab items. Its `TabItem`s are the categories, declared inline, so every `x:Name`
  inside stays a generated field for the UI tests; each has `Tag` = the category id.
- Selection is by **id**, never by index: `SettingsViewModel.SelectedCategoryId` (string) is bound by `CategoryList`
  (`SelectedValuePath="Id"`) and by `SettingsTabs` (`SelectedValuePath="Tag"`). Indexes would point at the wrong page:
  the list hides *E-mail messages* without a messages host (SettingsWindow.xaml:338) and the host has an extra hidden
  `SearchResultsTab`. `SettingsViewModel.MessagesTab` (an int) becomes `MessagesCategory = "messages"`;
  `OnSelectedCategoryIdChanged` puts `Messages.Status` in front.
- Ctrl+Tab / Ctrl+Shift+Tab are **window-level** key bindings (`NextCategoryCommand`, `PreviousCategoryCommand`, skipping
  hidden categories): the `TabControl` handles them only when focus is inside it, and focus is often in the list.
- The status line stays above both columns (V2b-2 *Dialogs*; `SettingsStatusUiTests` asserts it is above
  `SettingsTabs`); the error note is at the bottom of the right column; the footer spans both.
- Kept names: `SettingsTabs`, `GeneralTab`, `MessagesTab`, `ComputersTab`, `PkiSection`, `OutlookSection`,
  `SalutationsSection`, `SaveButton`, `CancelButton`, `ErrorNote`, `ErrorMessage`, `PageStatus` and every control name of
  today's tabs.

**D3. Eleven categories in three groups.** The groups are separated by a line, with no header rows (they cost height
and say little). Appearance becomes a section of *General* (so *Settings → General → Appearance* in README.md:151 and
pilot row I1 stays true); Salutations an expander of *E-mail messages*; export and copy a section of *Lists and export*;
certificates a section of *Group Policy and certificates*; saved items and backup one category.

| # | Category (EN / PL) | id | `x:Name` | Icon | Holds |
|---|---|---|---|---|---|
| 1 | General / Ogólne | `general` | `GeneralTab` | `Icon.Settings` | language, start, notifications; section Appearance (theme, icons, background, motion) |
| 2 | Connections / Połączenia | `connections` | `ConnectionsTab` | `Icon.Connection` | saved connections (count, link), start location, time limits |
| 3 | Lists and export / Listy i eksport | `lists` | `ListsTab` | `Icon.Directory` | page size, days, live updates, panes, filter row; section Export and copy; your own columns, recent locations |
| 4 | Changes / Zmiany | `changes` | `ChangesTab` | `Icon.BulkEdit` | confirmation threshold, parallelism |
| – | *separator* | | | | |
| 5 | E-mail messages / Wiadomości e-mail | `messages` | `MessagesTab` | `Icon.Messages` | today's tab in expanders + preview and dates + salutations |
| 6 | Correspondence (Outlook) / Korespondencja (Outlook) | `correspondence` | `CorrespondenceTab` | `Icon.Correspondence` | threshold, journal, Downloads pattern |
| 7 | Cards / Karty | `cards` | `CardsTab` | `Icon.Card` | summary of the card attribute and format, lookup options, sounds |
| 8 | Computers / Komputery | `computers` | `ComputersTab` | `Icon.Computers` | today's tab in expanders |
| 9 | Group Policy and certificates / Zasady grupy i certyfikaty | `groupPolicy` | `GroupPolicyTab` | `Icon.GroupPolicy` | tree, backups; section Certificates (`PkiSection`) |
| 10 | Watchdog / Watchdog | `watchdog` | `WatchdogTab` | `Icon.Watchdog` | address (read-only), pinned certificate |
| – | *separator* | | | | |
| 11 | Saved data / Zapisane dane | `data` | `DataTab` | `Icon.Pinned` | what is saved and where it is managed; export, import, restore defaults, settings folder |

*E-mail messages* is hidden when the host registered no messages to users (as today). `Icon.Card` is the one new icon;
the card owner lookup note draws it (`docs/assets/icons/areas/card.svg`, its unit 5) – whichever is built first draws
it, through `tools/icon/build-icon-set.py`.

**D4. The page of a category.** In the order of the page skeleton (6.1): a header – the category icon at 28 px, the name
in `Ad.FontSize.Subtitle` as heading level 1, one sentence of description in secondary text, and at the right
*Guide* / *Przewodnik* (`Ad.LinkButton`) that opens the category's chapter of the new guide (unit 5; the English UI
opens `docs/en/SETTINGS.md`, like `Readiness.Doc.*`) – then the notes of the category (`Ad.Note.*`), then the cards in a
`ScrollViewer`, 4 px apart, under section headers (heading level 2) where a category has sections. At the bottom of the
scroll: *Restore defaults in this category* / *Przywróć domyślne w tej kategorii* (`Ad.LinkButton`, D9). V3's
`PageHeader` replaces the header later; nothing else changes. *As built (unit 5):* the *Guide* is a line of text under
the sentence, *Guide: docs/en/SETTINGS.md, chapter 3 “Lists and export”* / *Przewodnik: USTAWIENIA.md, rozdział 3 „Listy
i eksport”*, not a link button – the guides are not shipped with the program and opening them on GitHub is question 12
of [v-interface-renewal.md](v-interface-renewal.md), still open; the readiness check names its chapters the same way.

**D5. The card.** A control `SettingsCard` (`src/AdMng.App/Controls/SettingsCard.cs`, a `HeaderedContentControl`),
style `Ad.SettingsCard` in Themes/Controls.xaml:
- left: a 20 px glyph (`Glyph`, Segoe Fluent Icons via `Glyphs.cs`, text colour – colour pictures are for areas and
  things); the title (`Header`) and one line of description (`Description`, Caption, secondary, wraps); right: the
  control (`Content`), then the pill (D6) and the restore button (D9).
- surface `CardBackgroundFillColorDefaultBrush`, stroke `CardStrokeColorDefaultBrush`, `Ad.Radius.Card`, padding
  `Ad.Space.Card`, minimum height 56; hover from the V1 visual states.
- a click on the card outside its control focuses the control, and toggles it when it is a switch. The card is not a tab
  stop; its control is.
- `Ad.SettingsExpander`: the Fluent `Expander` restyled as a card (header = glyph, title, description, optional control
  – *Direct SMTP* shows the host); the body holds rows on a lighter surface with 1 px dividers. It replaces the section
  headers of *E-mail messages* and *Computers*.
- `Ad.Switch`: a `CheckBox` drawn as a switch with *On* / *Off* (*Włączone* / *Wyłączone*) next to it; automation stays a
  check box. Numbers stay `TextBox` with the unit after it (*days* / *dni*, *s*, *objects* / *obiektów*).

**D6. Two marks, two questions.**
- *Differs from the default* – only on **P** cards: an `Info` `StatusPill` *Custom* / *Własne*, tool tip
  *Default: 90* / *Domyślnie: 90*. A C card is expected to differ once configured (SMTP host, sender, placement rules),
  so a pill there would sit on every configured card; an empty C value shows *Not set* / *Nie ustawiono* in secondary
  text instead. "Zmienione" is not used: next to "Niezapisane zmiany" it reads as unsaved.
- *Changed in this window, not saved* – counted, not drawn per card: the footer says *Unsaved changes: {0}* /
  *Niezapisane zmiany: {0}* (hidden at 0, polite live region), and the category item shows its dot (D2). The colon form
  avoids Polish plural forms.
- A fresh settings file shows no pill and no unsaved change, and Save with no edit writes nothing (D10).

**D7. A catalog of settings.** `Settings/Catalog/SettingsCatalog.cs` (Presentation, no WPF): the categories (id, title,
description and icon keys, group, guide anchor) and one `SettingDescriptor` per card or expander row: id
(`lists.inactiveDays`), category, title, description and keyword keys, kind (P/C/L/S/T), **export group** (D15),
`Get(AppSettings)`, `Set(AppSettings, value)`, the value comparison (JSON of the value, so lists compare by content).
Defaults come from `new AppSettings()` – one source of truth with the property initializers. The catalog drives the
search (D8), the marks (D6), the resets (D9), the dirty-only Save (D10), export and import (D15), and a reflection test:
every persisted leaf of `AppSettings` is in the catalog or on an explicit internal-state list, and every leaf has a kind
and an export group (D20).

**D8. Search.** `SettingsSearchBox` – *Search settings (Ctrl+F)* / *Szukaj w ustawieniach (Ctrl+F)*.
- Titles of cards and categories match with `TextFolding.SubsequenceScore` (TextFolding.cs:50, the palette's matcher,
  diacritics-insensitive: *wyglad* finds *Wygląd*). Descriptions and keywords match only with `TextFolding.Contains`
  (TextFolding.cs:43): a subsequence over sentence-long descriptions would match nearly every card for *port* or *tls*.
- Only the interface language is searched. The Polish keywords carry the English technical words (LDAP, CSV, SMTP,
  TLS, WinRM, VLV, BOM, Mica, theme), so *SMTP* or *theme* finds its card in a Polish UI.
- While the box has text the right side shows the hidden `SearchResultsTab`: results grouped by category, each row with
  the category icon, title and description; *Results for "{0}": {1}* / *Wyniki dla „{0}”: {1}* (polite live region).
  No result: `EmptyState` *No setting matches "{0}".* / *Żadne ustawienie nie pasuje do „{0}”.* with *Clear search* /
  *Wyczyść wyszukiwanie*.
- **Enter** in the box opens the first result; Enter or a click on a row opens that one. Both handlers set
  `Handled = true`, so the `IsDefault` Save button never sees the Enter. Opening selects the category, scrolls the card
  into view, focuses its control and highlights the card for 2 s with the `Motion.Highlight` token
  (Themes/Motion.xaml:43; without motion a 2 px focus-coloured outline for the same time).
- **Esc** in the box with text clears it (handled); otherwise Esc is Cancel (D10).
- Ctrl+K (renewal G1, settings part): each category is a palette entry *Settings: Lists and export* / *Ustawienia:
  Listy i eksport* (ids `settings.<id>`, `TitleArguments`, `Parameter` = the category id); `ShowSettingsAsync` takes the
  category and the window opens on it. The cards reach the V4 unified search through the same catalog.

**D9. Restoring defaults never wipes the configuration.** Every reset changes only the draft; Save writes it, Cancel
drops it.
- **Per card:** a restore button (`Ad.SmallIconButton`, glyph Undo, name *Restore the default: Inactive after (days)*,
  tool tip *Restore the default (90)* / *Przywróć domyślne (90)*) on P **and** C cards, shown while the value differs
  from the default. This is the only reset of a C value.
- **Per category:** *Restore defaults in this category* resets the category's **P** descriptors only.
- **All:** the card *Restore all defaults* in *Saved data* has a check box, unticked by default: *Also the
  configuration: sender and SMTP server, card attribute and formats, WinRM, placement rules* / *Także konfigurację:
  nadawcę i serwer SMTP, atrybut i formaty kart, WinRM, reguły rozmieszczenia*. The button asks with `ConfirmAsync`
  (`destructive: true`, so Enter and Esc decline; IDialogService.cs:21). Title *Restore all defaults?* / *Przywrócić
  wszystkie ustawienia domyślne?*; text without the box: *Your preferences return to their defaults when you click Save.
  The configuration, saved items and trusted certificates are kept.* / *Twoje preferencje wrócą do wartości domyślnych
  po kliknięciu Zapisz. Konfiguracja, zapisane elementy i zaufane certyfikaty zostają.*; with the box: *Your preferences
  and the configuration – sender and SMTP server, card attribute and formats, WinRM, placement rules – return to their
  defaults when you click Save. Saved items and trusted certificates are kept.* / *Twoje preferencje i konfiguracja –
  nadawca i serwer SMTP, atrybut i formaty kart, WinRM, reguły rozmieszczenia – wrócą do wartości domyślnych po
  kliknięciu Zapisz. Zapisane elementy i zaufane certyfikaty zostają.* The box lives on the card because no dialog with
  a check box exists (IDialogService.cs:14-42); the one dialog style is V5's own work.
- Never reset: L, S, T, and `watchdog.serviceUrl` (D15). No "export first" button in the confirmation: export is on
  the same page and is disabled while there are unsaved changes (D15), which a reset in progress would contradict.

**D10. Save and Cancel; Save writes only what changed; sections reload in place.**
- Kept from today for three reasons in the code: numbers pass through values that are not valid (`Error`, :231-238);
  one change of Advanced Features reloads the tree of every window (ShellViewModel.cs:941-952); the SMTP tests read a
  password box that is never saved. Everything the page offers waits for Save – also *Restore default columns*,
  *Clear*, import and resets – as *Remove pin* does.
- The window keeps `_original` (a clone of `Current` at open, through the store's serializer). The **draft** is
  `_original` plus the window's own fields plus every section's `Apply`; it is recomputed after each edit (a clone and
  one comparison per descriptor; the file is a few kilobytes). `UnsavedCount` = descriptors where draft ≠ `_original`.
- Save sets **only the descriptors that differ** on the latest settings in one `UpdateAsync`, and calls nothing when
  none differs (fixes finding 6 of 2.3). Language and theme are applied after Save as today.
- Sections are never replaced. Each section (`UserMessageSettingsViewModel`, `ComputerSettingsViewModel`,
  `PkiSettingsViewModel`, the new `CardSettingsSummaryViewModel`) gets `Load(AppSettings source)`, which sets its fields
  in place; the constructors take the source `AppSettings` instead of reading `services.Settings.Current`. Resets and
  import build the new draft and call `Load` on every section and on the window's own fields. So `Messages` keeps its
  instance (the `TabItem`'s `DataContext`), the SMTP password box stays wired (SettingsWindow.xaml.cs:22-26), the
  `PropertyChanged` subscriptions (:51-81) and `Status.Front` stay valid, and a running SMTP test keeps its holder.
- **Unsaved changes are asked about.** Cancel, Esc and Alt+F4 go through `CanCloseCoreAsync` (the window's own question,
  IWindowViewModel.cs:165, :203): when `UnsavedCount > 0`, `ConfirmAsync(destructive: true)` asks *Discard unsaved
  changes ({0})?* / *Odrzucić niezapisane zmiany ({0})?*; Yes discards, Enter and Esc decline and the window stays.
  After Save the count is 0 and the window closes without a question.

**D11. Keyboard and screen reader.** Ctrl+, opens (unchanged); Ctrl+F and F3 focus the search box; focus starts in the
category list on the category opened. Tab order: search → categories → the page (one stop per card, expanders by their
header) → Save, Cancel. Enter is Save (`IsDefault`) except in multi-line boxes, the search box and the result list
(D8). Automation: category items *Lists and export, unsaved changes: 2* / *Listy i eksport, niezapisane zmiany: 2* and
*…, has a value that is not valid* / *…, zawiera niepoprawną wartość*; the control of a card is named by the card title
(`AutomationProperties.Name`), described by its description (`HelpText`) and carries *Custom* / *Własne* as `ItemStatus`
on P cards; the category header is heading level 1, sections and expander headers level 2; the search count and the
unsaved count are polite live regions; the error note stays assertive (SettingsWindow.xaml:80) and gets *Show* /
*Pokaż*, which selects the category and focuses the field. Unit 2 checks the window with Accessibility Insights (no
hidden tab item may be exposed, D2).

**D12. What moves in, what stays, what is linked.** A pane moves in when it holds choices set once (preferences,
configuration); it stays where it is when it holds the parameters of a run or a library edited in context. A link card
(*Open …*) closes the settings – through the same unsaved-changes question (D10) – and then runs the existing palette
command: `ShowSettingsAsync` returns the command id, `ShellViewModel` runs it if `CanExecute`.

| Pane or option | Decision | Why |
|---|---|---|
| GPO and PKI *in the tree* (View menu) | on the page **and** in the menu | same value; the menu stays the quick toggle |
| GPO *Back up before deleting* (delete dialog) | on the page **and** in the dialog | today it is only learned by unchecking it once |
| GPO backup comment, Correspondence threshold, journal retention, Downloads pattern, message time zone, formatted preview | move in | file only today |
| `computers.parameters.endingSoonDays` | stays in both places, as today | already in the Settings window (ComputerSettingsViewModel.cs:91-94) and in the review |
| Account review parameters, checks, scope, check sets, privileges | stay; link *Open account review* (`tools.accountReview`) | run parameters edited with their results |
| Computer review reports and scope | stay; link *Open computer review* (`tools.computerReview`) | same |
| Comparison rules and switches | stay, no link | view toggles of one window |
| Correspondence message options, templates, fields, mailboxes | stay; link *Open Correspondence (Outlook)* / *Otwórz Korespondencję (Outlook)* (`tools.correspondence`; the name of `Correspondence.Command`) | edited with the message |
| Watchdog service address and filters | stay in the Watchdog tab; address shown read-only with *Open Watchdog* (`tools.watchdog`) | changing it must go through `SetAddressAsync`, which clears the pin of another host (WatchdogConnectionService.cs:240-249) |
| Card attribute and formats | stay where a reader is in use; summary on the page (D14) | the example, the attribute notes and the live preview are computed by the walk |
| Saved connections | stay in the Connect window; counted with a link (section 4.2) | deleting must also clear `lastProfileName` (ConnectViewModel.cs:420-425); one place for it |
| Views, filters, naming profiles, event log queries, templates | stay; counted in *Saved data* | libraries edited where used |

**D13. *Saved data* – what this computer keeps.** One card per library with its count and where it is managed: *Saved
views: 7 · pinned containers: 2* (*Import…*, *Export…* – `view.importViews`, `view.exportViews`), *Saved filters: 4*
(*Manage…* – `tools.savedFilters`), *Account review check sets: 3* and *Privileged marks and rules: 12* (*Open account
review*), *Naming profiles: 2* (managed in *Create multiple accounts*), *Saved event log queries: 5* (*Open event logs*
– `events.open`), *Watchdog filters: 1*, *Message templates: 6*, *Correspondence templates: 2*. Counts come from the
settings only (rule 1). Then the cards of D15 and D9 and *Settings folder – {0}* / *Folder ustawień – {0}* with *Open
folder* / *Otwórz folder* (`IAppPaths.SettingsDirectory`). No clearing of `groupPolicy.lastBackupFolder`: remembered
state that needs no screen.

**D14. *Cards*: a summary and the lookup's options, one attribute.** The walk's editor is not hosted on the page: its
example, attribute notes and error are set by the walk (CardAssignmentViewModel.Settings.cs:172-178), its constructor is
internal and needs a schema-based choices delegate (CardSettingsDraftViewModel.cs:20-24), and a format changed on a page
without a reader only forces the next check scan (card note D6). The page shows:
- **Card attribute and format** (summary, `CardSettingsSummaryViewModel`): the attribute with its syntax from the window's
  schema and whose schema it is – *uLLegPracCSN · Unicode string · schema of contoso.test* / *uLLegPracCSN · ciąg
  Unicode · schemat domeny contoso.test* (without a session: the name only, and *Connect to see the attribute's type.* /
  *Połącz się, aby zobaczyć typ atrybutu.*); the reader input → the stored output; the attributes the lookup also
  searches; and the pill *Confirmed with a check scan* / *Potwierdzone skanem kontrolnym* (Ok) or *Not confirmed – the
  next card walk starts with a check scan* / *Niepotwierdzone – następne przypisywanie zacznie się od skanu kontrolnego*
  (Attention), from `CardAssignmentSettings.NeedsCheck` (:177). Note: *Change the attribute and the format where the
  reader is: in Find card owner (⚙) or in Assign cards (Settings…).* / *Atrybut i format zmieniasz tam, gdzie jest
  czytnik: w wyszukiwaniu właściciela karty (⚙) albo w Przypisz karty (Ustawienia…).* Button *Find card owner…* /
  *Znajdź właściciela karty…* (the lookup's command, once built).
- **Owner's decision (2 December 2026): the card attribute is settable on this page too** (*„Zapisywanie karty do ma być
  ustawialne”*). Next to the summary the *Cards* category has the attribute picker of the card lookup note's T5 (the same
  builder and groups; it needs the window's schema – without a session it is disabled with *Connect to choose the card
  attribute.* / *Połącz się, aby wybrać atrybut kart.*) and the *Also look in* pickers; a change of the attribute marks
  the format not confirmed (the next walk starts with a check scan, card note D6). Only the reader's formats stay where a
  reader is (Find card owner ⚙, Assign cards → Settings…); the note under the summary says so.
- **One attribute.** The lookup searches `cardAssignment.attribute` – the attribute the walk writes – plus at most two
  optional extra attributes (`LookupAttributes`, lookup note T8); never a second, independent card attribute. In the
  owner's domain both therefore use `uLLegPracCSN`. Equality matching differs by syntax (the lab found that Samba matches
  `serialNumber` case-exactly, card note :741), so the summary always shows the syntax.
- **Show photos** (lookup note T8) and **Sounds** (`cardAssignment.sounds`, `Cards.SoundsHint`) as switches: they need
  no reader and no schema.
- The setting is global while the attribute list comes from one window's schema; the summary says which domain's
  schema it read. Per-domain card settings are the lookup note's question 3.

**D15. Export and import, version 1.** Two cards in *Saved data*.
- **File:** JSON with the store's serializer options – `{"format": "AdMng.Settings", "version": 1, "app": "0.18.0",
  "groups": [...], "settings": { …a partial AppSettings… }}`, the marker pattern of views and filters (ViewLibrary.cs:19,
  :97-110). Default name `AdMng-settings-2026-12-02.json`; no computer or user name in it.
- **Groups** (each descriptor has one, D7):
  - *Preferences and configuration* – always: every P and C descriptor except those below.
  - *E-mail: sender and server* / *E-mail: nadawca i serwer* – a check box **ticked** by default, shown in the export
    step: `userMessages.fromAddress`, `.fromName`, `.replyTo`, `.cc`, `.testAddress`, `.smtp.*` (user name included –
    an account name, not a secret; never a password, none is stored). These are the operator's own addresses, so the
    box says so before the file is written.
  - *Connections (domain, server, account name – never a password)* / *Połączenia (domena, serwer, nazwa konta – nigdy
    hasło)* – unticked.
  - *Not exported:* every L (views and filters have their own export, `view.exportViews` and SavedFiltersViewModel.cs:111;
    templates keep their images outside settings.json; `correspondence.directoryFields` / `.mailboxes` are libraries of
    the Correspondence window), every S, every T, and `watchdog.serviceUrl`.
- **Trust travels with its value or not at all.** `smtp.certificate = PinnedSha256` without this computer's pin reads as
  `SystemTrust`; an insecure TLS mode without this computer's confirmation reads as `StartTlsRequired`; the line says so
  (*The SMTP certificate pin and the TLS warning are confirmed on each computer – check E-mail messages → Direct SMTP.* /
  *Przypięcie certyfikatu SMTP i ostrzeżenie o TLS potwierdza się na każdym komputerze – sprawdź Wiadomości e-mail →
  Bezpośrednio przez SMTP.*).
- **Import:** a file over 5 MB or with another `format` is refused (*This is not a settings file of {0}.* / *To nie jest
  plik ustawień programu {0}.*, `{0}` = `L.App.ShortTitle`). The content is deserialized into a fresh `AppSettings` and
  `Normalize()`d (unknown enum names read as defaults); only the descriptors of the groups present and chosen are put
  into the **draft**, and every section reloads through `Load` (D10). A value equal to the draft's is no change, so
  importing the same file twice changes nothing the second time. The line: *Imported settings: {0} (categories: {1}) –
  not saved yet. Check them and click Save.* / *Zaimportowane ustawienia: {0} (kategorie: {1}) – jeszcze niezapisane.
  Sprawdź je i kliknij Zapisz.* Cancel drops the import.
- **Export** writes the saved settings; while there are unsaved changes the button is disabled with the reason *Save or
  cancel your changes first.* / *Najpierw zapisz albo anuluj zmiany.*
- Libraries in the file (with each library's own parser, `LdapFilter.Validate` / `IsValidBase` like ViewLibrary.cs:117,
  and identical items skipped – the views import gives an existing id a new id, ViewLibrary.cs:129) are a later version.

**D16. Connect at once – only for the first window at program start (N1).** `ConnectViewModel.Initialize()`
(ConnectViewModel.cs:193-215) runs for every Connect window: the first one at start (App.xaml.cs:101 →
ConnectionWindowManager.cs:89-99), Ctrl+Shift+N (ShellViewModel.Connection.cs:114) and after Disconnect
(ShellViewModel.Commands.cs:767 → DialogService.cs:171-173 → ConnectionNavigator.cs:67-96 → ConnectWindow.xaml.cs:49).
So the decision is not taken there:
- `App.Start` reads Shift (`Keyboard.Modifiers`, App side) and passes one bool, `connectAtOnce = !shift`, only to the
  first `OpenNewConnection(connectAtOnce)`; the navigator hands it to that one Connect window; every later window,
  Ctrl+Shift+N and Disconnect pass false.
- `ConnectViewModel.ConnectAtStartAsync()` (Presentation, no WPF) runs Connect only when `startup ==
  ConnectWithLastProfile`, the preselected profile is `lastProfileName` and its authentication is
  `AuthenticationMode.CurrentUser` (Connection.cs:7) – no password is ever needed. A failure leaves the Connect window
  open with its status line, as a failed Connect does today.
- `--smoke-test` never auto-connects: it does not go through `App.Start` (App.xaml.cs:43-46), and a test says so.

**D17. The time zone is chosen by name and stored as IANA.** On Windows `TimeZoneInfo.GetSystemTimeZones()` returns
Windows ids while the stored default is `Europe/Warsaw` (UserMessageFields.cs:89): a combo of system ids would match
nothing and Save would write another id – a pill and an unsaved change with no edit. The combo lists display names; the
selection maps with `TimeZoneInfo.TryConvertIanaIdToWindowsId` / `TryConvertWindowsIdToIanaId` as the Watchdog's
TimeZoneResolver.cs:76-81 does; the IANA id is stored. A stored id that maps to nothing is listed as its own entry, so
opening and saving never changes it. The card names both users: messages and Correspondence (DirectoryRowBuilder.cs:111).

**D18. Light, dark, High Contrast.** Only Fluent brush keys of the documented set (XamlSourceTests.cs:32,
`FluentBrushKeysInUse_AreTheDocumentedSet`); the selected category has an accent bar **and** semi-bold text; pills and
notes are the existing styles; area icons switch to glyphs by themselves (`IconStyleRules.Effective`); no literal
size, colour, radius or duration (the V1 source tests).

**D19. Strings.** All in `Strings*.resx` under `Settings.*` (`Settings.Category.<Id>`, `Settings.Card.<Id>.Title`,
`.Description`, `.Keywords`), en and pl; `L.Settings` grows nested classes per category. New texts say *the program* /
*program* instead of the product name; where the name is needed it is `{0}` = `L.App.ShortTitle` in the nominative
only (as MainWindow.xaml.cs:393), so the pending rename needs no new strings and Polish never declines it.

**D20. What the tests keep true.**
- The reflection test (D7) fails when a property is added to the settings without a descriptor or an internal-state
  entry, or a leaf has no kind or export group – no setting is ever file-only by accident.
- `SerializedSettings_NeverContainPasswords` (tests/AdMng.Presentation.Tests/Settings/SettingsTests.cs:187) extends to
  the export file.
- Every descriptor round-trips its default; every category and card has title and description in en and pl; the search
  finds every card by its title in each language.
- Every new setting reaches every window after Save (`Changed`), one test per setting.
- Opening and saving with no edit leaves `settings.json` byte-identical.
- Polish counts read right with 1, 2, 5 and 22 (the colon forms of D6 and D15).
- New per-connection App services are added to `ConnectionLifetimes.cs` (or the App list in `HostTests`) unless they
  stay static and pure.

## 4. The page, category by category

New card ids in **bold**; existing controls keep their names and labels (resx key given where the text is unchanged).

**4.1 General** – *What the program does when it starts, how it tells you things and how it looks.* / *Co program robi
po uruchomieniu, jak informuje o zdarzeniach i jak wygląda.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| Language (`LanguageBox`) | Language – The language of the interface. Messages to users have their own default language. | Język – Język interfejsu. Wiadomości do użytkowników mają własny język domyślny. | combo, system |
| **general.start** (N1) | When the program starts – Show the Connect window, or connect at once with the last connection if it uses your Windows account. | Po uruchomieniu – Pokaż okno połączenia albo od razu połącz ostatnim połączeniem, jeśli używa Twojego konta Windows. | combo *Show the Connect window* / *Pokaż okno połączenia* (default), *Connect at once (last connection)* / *Od razu połącz (ostatnie połączenie)*; note while chosen: *Hold Shift while the program starts to see the Connect window. Only the first window connects at once; a new window and Disconnect always show the Connect window.* / *Przytrzymaj Shift podczas uruchamiania, aby zobaczyć okno połączenia. Od razu łączy się tylko pierwsze okno; nowe okno i Rozłącz zawsze pokazują okno połączenia.* |
| **general.notifications** (N2) | Notifications – How long the notices in the corner of the window stay. Errors stay longer. At most four are shown; a new one replaces the oldest. | Powiadomienia – Jak długo widać komunikaty w rogu okna. Błędy zostają dłużej. Widać najwyżej cztery; nowy zastępuje najstarszy. | combo *Normal (5–12 s)* / *Standardowo (5–12 s)* (default), *Longer (10–24 s)* / *Dłużej (10–24 s)*, *Until I close them* / *Aż je zamknę* |

Section *Appearance* / *Wygląd* (`ToolsUi.SettingsAppearance`):

| Card | EN | PL | Control, default |
|---|---|---|---|
| Theme (`ThemeBox`) | Theme – Light, dark or as set in Windows. | Motyw – Jasny, ciemny albo jak w systemie Windows. | combo, System |
| Icons (`IconStyleBox`) | Icons – Colour pictures or one-colour symbols. High contrast always uses the symbols. | Ikony – Kolorowe obrazki albo jednobarwne symbole. Duży kontrast zawsze używa symboli. | combo, Colour |
| Background (`WindowBackgroundBox`) | Background – The Mica material of Windows 11 or a solid colour. | Tło – Materiał Mica systemu Windows 11 albo jednolity kolor. | combo, Theme; `Ad.Note.Info` while changed: *Takes effect after the program is restarted.* / *Zmiana zadziała po ponownym uruchomieniu programu.* |
| Motion (`MotionBox`) | Motion – Follow Windows, always on or always off. Progress indicators always stay. | Animacje – Zgodnie z Windows, zawsze włączone albo zawsze wyłączone. Wskaźniki postępu działają zawsze. | combo, Follow Windows; `Settings.MotionHint` in its expander |

**4.2 Connections** – *Saved connections, what opens after connecting and how long the program waits for a domain
controller.* / *Zapisane połączenia, co otwiera się po połączeniu i jak długo program czeka na kontroler domeny.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| **connections.saved** | Saved connections – Saved: {0}. Add, change and delete them in the Connect window; a password is never saved. | Zapisane połączenia – Zapisane: {0}. Dodajesz, zmieniasz i usuwasz je w oknie połączenia; hasło nigdy nie jest zapisywane. | link *New connection in a new window…* (`session.newWindow`, `L.Commands.NewConnectionWindow`) |
| **connections.startLocation** (N7, question 3) | Open after connecting – The container the first tab shows. | Po połączeniu otwórz – Kontener pokazany w pierwszej karcie. | combo *The domain* / *Domenę* (default, as today), *The last container of that domain* / *Ostatni kontener tej domeny*, *A pinned container* / *Przypięty kontener* (+ the pinned containers) |
| Expander *Advanced* / *Zaawansowane*: **connections.requestTimeout** (N3) | Time limit of one request – Seconds a domain controller may take to answer one request. The domain controller's own limit (usually 120 s) still applies. Applies to the next connection. | Limit czasu zapytania – Ile sekund kontroler domeny może odpowiadać na jedno zapytanie. Własny limit kontrolera domeny (zwykle 120 s) nadal obowiązuje. Działa od następnego połączenia. | number 15–120, 60 s |
| **connections.connectTimeout** (N4) | Time limit of connecting – Seconds before a domain controller that does not answer is reported. Applies to the next connection. | Limit czasu łączenia – Po ilu sekundach niedostępny kontroler domeny zostanie zgłoszony. Działa od następnego połączenia. | number 3–60, 10 s |

**4.3 Lists and export** – *How object lists read and show the directory, and how they are exported and copied.* /
*Jak listy obiektów czytają i pokazują katalog oraz jak są eksportowane i kopiowane.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| LDAP page size (`PageSizeBox`) | LDAP page size – Objects a domain controller sends in one page. AD sends at most 1000. | Rozmiar strony LDAP – Ile obiektów kontroler domeny wysyła w jednej stronie. AD wysyła najwyżej 1000. | number 50–5000, 500 |
| Inactive after (days) | Inactive after (days) – Used by the quick filter and the built-in view "Inactive". The account and computer reviews keep their own number. | Nieaktywne po (dniach) – Używane przez szybki filtr i wbudowany widok „Nieaktywne”. Przeglądy kont i komputerów mają własną liczbę. | number 1–3650, 90 |
| **lists.expiringDays** (N5) | Expiring within (days) – Used by the quick filter and the built-in view "Expiring accounts". The account review keeps its own number. | Wygasające w ciągu (dni) – Używane przez szybki filtr i wbudowany widok „Wygasające konta”. Przegląd kont ma własną liczbę. | number 2–365, 30 |
| Refresh lists automatically (`Settings.LiveUpdates`) | – The open container refreshes itself when someone else changes its objects. | – Otwarty kontener sam się odświeża, gdy ktoś inny zmieni obiekty. | switch, on |
| **lists.filterChips** (N6) | Quick filter row – The row of filters above object lists, in every window (also in the View menu). | Wiersz szybkich filtrów – Filtry nad listami obiektów, we wszystkich oknach (także w menu Widok). | switch, on |
| Details pane (`Commands.ToggleDetailsPane`) | – The summary of the selected object on the right (Ctrl+D). | – Podsumowanie zaznaczonego obiektu po prawej (Ctrl+D). | switch, on |
| Advanced Features (`AdvancedFeaturesBox`) | – Shows system containers such as System and LostAndFound, as in ADUC. | – Pokazuje kontenery systemowe, np. System i LostAndFound, jak w ADUC. | switch, off |
| **lists.columns** (N13) | Your own columns – Lists with columns you chose: {0}. | Własne kolumny – Listy z wybranymi przez Ciebie kolumnami: {0}. | button *Restore default columns* / *Przywróć domyślne kolumny* (on Save) |
| **lists.recent** (N13) | Recent locations – Containers you opened recently: {0}. | Ostatnie lokalizacje – Ostatnio otwierane kontenery: {0}. | button *Clear* / *Wyczyść* (on Save) |

Section *Export and copy* / *Eksport i kopiowanie*:

| Card | EN | PL | Control, default |
|---|---|---|---|
| **export.csvSeparator** (N8) | CSV separator – The character between columns in exported CSV files. | Separator CSV – Znak między kolumnami w eksportowanych plikach CSV. | combo *As in the Windows regional settings ({0})* / *Jak w ustawieniach regionalnych Windows ({0})* (default), *Semicolon (;)* / *Średnik (;)*, *Comma (,)* / *Przecinek (,)*, *Tab* / *Tabulator* |
| **export.csvEncoding** (N9) | CSV encoding – UTF-8 with a byte order mark (BOM) opens correctly in Excel. | Kodowanie CSV – UTF-8 ze znacznikiem BOM otwiera się poprawnie w Excelu. | combo *UTF-8 with BOM (Excel)* / *UTF-8 z BOM (Excel)* (default), *UTF-8 without BOM* / *UTF-8 bez BOM* |
| **export.mailSeparator** (N10) | E-mail address separator – Between the addresses of "Copy as → E-mail address" and when copying the addresses of group members. | Separator adresów e-mail – Między adresami w „Kopiuj jako → Adres e-mail” i przy kopiowaniu adresów członków grupy. | combo *Semicolon (Outlook)* / *Średnik (Outlook)* (default), *Comma* / *Przecinek*, *One per line* / *Jeden w wierszu* |

**4.4 Changes** – *When the program asks before it writes, and how much it writes at once.* / *Kiedy program pyta przed
zapisem i ile zapisuje naraz.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| Ask for confirmation above (objects) | – Above this number a change opens its preview and asks you to type the number. Deleting, moving and resetting passwords always ask. | – Powyżej tej liczby zmiana otwiera podgląd i prosi o wpisanie liczby. Usuwanie, przenoszenie i resetowanie haseł pytają zawsze. | number 1–100,000, 25 |
| Parallel batch operations | – How many objects a batch changes at the same time on the domain controller. | – Ile obiektów operacja zbiorcza zmienia jednocześnie na kontrolerze domeny. | number 1–16, 4 |

**4.5 E-mail messages** (`MessagesTab`) – *Who sends messages to users, how, and with which limits.* / *Kto wysyła
wiadomości do użytkowników, jak i z jakimi limitami.* Today's fields (SettingsWindow.xaml:341-926), unchanged in
behaviour, in expanders that keep today's section names: *Sender* / *Nadawca*, *Limits and safety* / *Limity i
bezpieczeństwo*, *How messages are sent* / *Sposób wysyłki* (`OutlookSection` inside), *Direct SMTP* / *Bezpośrednio
przez SMTP* (header shows the host; the tests inside, the status line says how they ended), *Salutations* / *Zwroty
grzecznościowe* (`SalutationsSection`), and the new *Preview and dates* / *Podgląd i daty*:

| Card | EN | PL | Control, default |
|---|---|---|---|
| **messages.renderedPreview** (N11) | Formatted preview – Shows HTML messages as they will look (embedded browser). Off shows the HTML source only. | Podgląd sformatowany – Pokazuje wiadomości HTML tak, jak będą wyglądać (wbudowana przeglądarka). Wyłączony pokazuje tylko źródło HTML. | switch, on |
| **messages.timeZone** (N11, D17) | Time zone of dates – Dates in messages and in Correspondence ("your password expires on …") are written in this time zone. | Strefa czasowa dat – Daty w wiadomościach i w Korespondencji („hasło wygasa …”) są zapisywane w tej strefie. | combo of display names, (UTC+01:00) Warsaw |

**4.6 Correspondence (Outlook)** – *Policies of Correspondence. The message options are set in its window.* / *Zasady
Korespondencji. Opcje wiadomości ustawia się w jej oknie.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| **correspondence.threshold** (N11) | Ask for confirmation above (messages) – Above this number sending asks you to type the number. | Pytaj o potwierdzenie powyżej (wiadomości) – Powyżej tej liczby wysyłka prosi o wpisanie liczby. | number 1–100,000, 20 |
| **correspondence.journal** (N11) | Keep the "already sent" journal (days) – How long the journal remembers who got a message. A shorter time forgets sooner. | Przechowuj dziennik „już wysłane” (dni) – Jak długo dziennik pamięta, kto dostał wiadomość. Krótszy czas szybciej zapomina. | number 1–3650, 365 |
| **correspondence.downloads** (N11) | File from Downloads – "Load CSV from Downloads" reads the newest file matching this pattern. | Plik z Pobranych – „Wczytaj CSV z Pobranych” czyta najnowszy plik pasujący do tego wzorca. | text, `*kontakty*.csv` |
| link | Open Correspondence (Outlook) | Otwórz Korespondencję (Outlook) | `tools.correspondence` |

**4.7 Cards** – *The card reader and card numbers – used to assign cards and to find their owners.* / *Czytnik i numery
kart – używane przy przypisywaniu kart i wyszukiwaniu ich właścicieli.* D14: the summary card, *Show photos* /
*Pokazuj zdjęcia* (*The card owner lookup shows the person's photo from the directory; it is never saved.* /
*Wyszukiwanie właściciela karty pokazuje zdjęcie osoby z katalogu; nigdy nie jest zapisywane.*; once the lookup is
built), *Sounds* / *Dźwięki* (`Cards.Sounds`, `Cards.SoundsHint`).

**4.8 Computers** (`ComputersTab`) – *Remote actions, restarts and the computer reports.* / *Zdalne akcje, ponowne
uruchomienia i raporty komputerów.* Today's tab (SettingsWindow.xaml:929-1123) in expanders with its headers
(`Computers.Settings.RemoteHeader`, `RestartHeader`, `OverridesHeader`, `PlacementHeader`); `EndingSoonDaysBox` stays;
link *Open computer review* / *Otwórz przegląd komputerów*.

**4.9 Group Policy and certificates** – *Group Policy and public key services in the tree, backups and expiry
warnings.* / *Zasady grupy i usługi kluczy publicznych w drzewie, kopie zapasowe i ostrzeżenia o wygasaniu.*

| Card | EN | PL | Control, default |
|---|---|---|---|
| **groupPolicy.showInTree** (N12) | (`GroupPolicy.ToggleTreeCommand`) – The Group Policy nodes under the domain (also in the View menu). | – Węzły zasad grupy pod domeną (także w menu Widok). | switch, on |
| **groupPolicy.backupBeforeDelete** (N12) | Back up before deleting – Deleting a GPO first makes a backup of it. | Kopia przed usunięciem – Usunięcie obiektu zasad grupy najpierw tworzy jego kopię. | switch, on |
| **groupPolicy.comment** (N11) | Backup comment – Proposed for each new backup; {0} is the date. | Komentarz kopii – Proponowany dla każdej nowej kopii; {0} to data. | text ≤ 500, empty |

Section *Certificates* / *Certyfikaty* (`PkiSection`): **pki.showInTree** (N12, `Pki.ToggleTreeCommand`, switch, on) and
today's thresholds (`CertificateExpiryBox`, `CaCertificateExpiryBox`) with `PkiSettingsViewModel.Hint`.

**4.10 Watchdog** – *The AdMng Watchdog service this computer talks to.* / *Usługa AdMng Watchdog, z którą łączy się
ten komputer.* **watchdog.address** read-only (*Not set* / *Nie ustawiono*) with *Open Watchdog* / *Otwórz Watchdog*;
today's pin (`PinnedCertificateText`, `RemovePinButton`, SettingsWindow.xaml:272-296) as a card. *Settings → Watchdog*
in WATCHDOG.md:661 and WATCHDOG-LINUX.md:3388 becomes true.

**4.11 Saved data** – *What you saved on this computer, where to manage it, and how to move or reset your settings.
Nothing read from the directory is kept.* / *Co zapisano na tym komputerze, gdzie tym zarządzać i jak przenieść albo
przywrócić ustawienia. Nic odczytanego z katalogu nie jest przechowywane.* D13, then:

| Card | EN | PL | Control |
|---|---|---|---|
| **data.export** | Export settings – Save your preferences and configuration to a JSON file. Passwords and trusted certificates are never in it. | Eksportuj ustawienia – Zapisz preferencje i konfigurację w pliku JSON. Nie ma w nim haseł ani zaufanych certyfikatów. | check boxes of D15, button *Export…* / *Eksportuj…* |
| **data.import** | Import settings – Load settings from a file. You can check them before you save. | Importuj ustawienia – Wczytaj ustawienia z pliku. Przed zapisaniem możesz je sprawdzić. | button *Import…* / *Importuj…* |
| **data.reset** | Restore all defaults – Your preferences return to their defaults. Saved items and trusted certificates are kept. | Przywróć wszystkie domyślne – Preferencje wracają do wartości domyślnych. Zapisane elementy i zaufane certyfikaty zostają. | check box of D9, button *Restore all defaults…* / *Przywróć wszystkie domyślne…* |
| **data.folder** | Settings folder – {0} | Folder ustawień – {0} | button *Open folder* / *Otwórz folder* |

Footer: left *Unsaved changes: {0}* / *Niezapisane zmiany: {0}* (hidden at 0); right *Save* (accent, default) and
*Cancel*. Title stays `Settings.TitleShared`.

## 5. New settings (N1–N13)

| # | Setting (JSON) | Default, range | Where it acts | Why | Risk and its limit |
|---|---|---|---|---|---|
| N1 | `startup` = `ShowConnectWindow` \| `ConnectWithLastProfile` | ShowConnectWindow | D16 | daily start one click shorter for one-domain operators | wrong domain: only Windows-account profiles, only the first window, Shift skips; title and colour say where |
| N2 | `notificationDuration` = `Normal` \| `Longer` \| `UntilClosed` | Normal | `NotificationService.DurationOf` (NotificationService.cs:140-145): ×1, ×2, no timer | WCAG 2.2.1 *Timing Adjustable*; magnifier users | "until closed" is still pushed out by the fifth toast (`MaxVisible` 4, :58, :88-93) – the description says so |
| N3 | `connection.requestTimeoutSeconds` | 60, 15–120 | `ConnectionOptions.RequestTimeout` (Connection.cs:58), set in ConnectViewModel.cs:248-255; *Change domain controller* reuses the session's options (SessionManager.cs:193) | slow WAN links | it is also the server-side `SearchRequest.TimeLimit` (LdapDirectorySession.cs:810), the bind wait (LdapConnectionFactory.cs:83) and the abandon time (min(timeout, 15 s), LdapDirectorySession.cs:73); AD's MaxQueryDuration (120 s by default) caps the server side, hence the upper bound; advanced expander |
| N4 | `connection.connectTimeoutSeconds` | 10, 3–60 | `ConnectionOptions.ConnectTimeout` (Connection.cs:61; LdapConnectionFactory.cs:250) | quicker failover, or patience on VPN | too low reports reachable DCs as down; lower bound 3 s |
| N5 | `expiringDays` | 30, 2–365 | `QuickFilters.Build` (QuickFilters.cs:30), `BuiltInViews.cs:68`; `Chip.Expiring` and `BuiltInView.ExpiringAccounts` get `{0}`; passed with `inactiveDays` as one `QuickFilterDays` record where `inactiveDays` is passed today (ObjectListViewModel.cs:851, ShellViewModel.cs:882, ShellViewModel.Commands.cs:591, NavigationTreeViewModel.cs:185, ComputerReviewViewModel.cs:1043) | the 30 is hard-coded in code and two strings | none; the minimum 2 keeps "w ciągu {0} dni" grammatical; the account review keeps its own 30 (AccountChecks.cs:68) |
| N6 | `showFilterChips` | true | moves from the per-window `ViewState` (MainWindow.xaml.cs:396-401) to a shell property; the toolbar toggle writes the setting and **every window follows**, as Ctrl+D does (ShellViewModel.Commands.cs:726) | today it comes back on at every start | none |
| N7 | `startLocation` = `Domain` \| `LastContainer` \| `Pinned`, `startPinnedDn` | Domain | the first tab of `ShellViewModel.InitializeCoreAsync` (ShellViewModel.cs:270-300): the first entry of `recentContainers` under the session's naming context, or the chosen pinned container; a DN that is not under it or no longer exists opens the domain, with an info line | daily start in the operator's OU | stores DNs only, like `recentContainers` (rule 1 allows them); only if the owner says yes (question 3) |
| N8 | `csvSeparator` = `Automatic` \| `Semicolon` \| `Comma` \| `Tab` | Automatic | one helper `CsvFiles.Delimiter(IRegionalSettings, AppSettings)` replacing the 27 calls of `CsvFiles.ListSeparator(…)` in Presentation (all of them write; PowerShellWindowActions.cs:126 keeps an explicit `-Delimiter` first); reading a CSV keeps detecting | an English UI with a Polish Excel; files for scripts | a separator Excel does not expect gives one column; Automatic stays the default |
| N9 | `csvEncoding` = `Utf8Bom` \| `Utf8` | Utf8Bom | `CsvFiles.WriteAsync` (CsvFiles.cs:32-43, 23 callers); the two writers that open their own `StreamWriter` move onto it: the list export (ShellViewModel.Commands.cs:509) and the Watchdog events export (WatchdogEventsViewModel.cs:468) | some tools choke on the BOM | Excel guesses the encoding without a BOM – the description says so |
| N10 | `mailSeparator` = `Semicolon` \| `Comma` \| `NewLine` | Semicolon (`"; "`) | `ObjectCopyFormats.Separator` (ObjectCopyFormats.cs:50, :84), MembershipPages.cs:244 | Outlook wants `;`, web mail and Thunderbird `,` | none |
| N11 | surfaced: `userMessages.timeZone`, `.renderedPreview`, `correspondence.confirmationThreshold`, `.journalRetentionDays`, `.downloadsPattern`, `groupPolicy.backupCommentTemplate` | as today | as today (2.2) | file only today | a shorter journal forgets sent addresses sooner (said in the description; applies at the next journal load, CorrespondenceViewModel.cs:301) |
| N12 | surfaced: `groupPolicy.showInTree`, `pki.showInTree`, `groupPolicy.backupBeforeDelete` | as today | as today | menu or dialog only | none |
| N13 | actions: clear `recentContainers`, clear `columnLayouts` | – | ShellViewModel.Connection.cs:26, ObjectListViewModel.cs:1791 | privacy of a shared workstation; a column chooser mess | irreversible after Save: both wait for Save and are counted as unsaved changes |

Left out: the VLV threshold (`DefaultVirtualThreshold`, ObjectListViewModel.Virtual.cs:24) – internal tuning, and a DC
without VLV keeps streaming whatever the threshold (:16-19); a *comfortable* density (V3 defines the tokens first);
remembering the window size (V4's persisted layout); a default export folder (the file dialogs remember); clearing the
last GPO backup folder.

## 6. What must not become a setting

| Not a setting | Why (rule, code) |
|---|---|
| Saving a password, "remember me", the SMTP password | rule 2; `SerializedSettings_NeverContainPasswords` |
| Any cache, offline copy, saved search results, a card number, a lookup result or photo | rule 1; card note D16 |
| Turning off the change plan, its preview, or the typed confirmation of deletes, moves and password resets; a threshold of 0 | rule 5; risky operations ignore the threshold (BatchEditorViewModel.cs:645), the minimum stays 1 (AppSettings.cs:250) |
| Reading from or writing to more than one DC | rule 4 |
| Lab switches: accept any TLS certificate, simple bind without protection | `AllowUntrustedCertificate`, `AllowInsecureSimpleBind` (Connection.cs:67, :73) are lab-only by design |
| The PowerShell window's trusted mode remembered | ADR-0010 |
| LDAP pool size, paged searches per connection, abandon timeout, VLV threshold, debounce intervals | tied to DC limits and the audited pool (LdapConnectionPool.cs, DLR-4); tuning, not operator decisions |
| CSV in an ANSI code page | silent loss of characters outside the code page |
| A diagnostic log file | src/AdMng.App/AppHost.cs:77-83 – diagnostics never go to files |
| Importing a trust decision (Watchdog pin, SMTP pin, insecure TLS, check scan) or the Watchdog address | confirmed on the computer that uses it; the address only through `SetAddressAsync` (D15) |

## 7. Rules 1–6

1. **No directory data on disk.** N1–N13 are choices; N7 stores DNs as `recentContainers` already does; counts in
   *Saved data* are computed, not stored; the export holds settings only, without L, S and T; the card summary shows
   the attribute's schema type, never a card value.
2. **No passwords.** None added; the export test asserts it.
3. **Escaping.** No filter or DN is built here; N5 changes a number inside `QuickFilters`, which builds with
   `LdapFilter`; N7 compares DNs with `DistinguishedName`.
4. **One DC per session.** N3 and N4 only change time limits of the same pinned session; the card summary reads the
   schema the session already holds.
5. **Change plan.** No directory write here.
6. **UI never blocks.** Export and import are async file operations with a cancellation token; nothing reads the
   directory except N7's existence check of the start DN, which is the first tab's own read. *As built:* it is one
   async base read of the start DN by the shell, before the first tab's own read (an extra read, under the connection's
   lifetime; the default *the domain* makes none). Export and import take no cancellation token: the file is a few
   kilobytes (an import reads at most 5 MB), as the saved filters' export does.

## 8. Fit with the roadmap

- It pulls the **settings part of V5** (6.6; the V5 exit criterion "every setting is found by search") ahead of V3 and
  V4. It adds `SettingsCard`, `SettingsPages`, `Ad.SettingsCard`, `Ad.SettingsExpander`, `Ad.Switch` and the first user
  of `Motion.Highlight`, which V3–V5 reuse; the page header follows the 6.1 order so V3's `PageHeader` drops in.
- **Stays in V5:** one dialog style and the safe-default test over every confirmation (D9 uses `ConfirmAsync` as it is);
  teaching tips; the *What's new* card. **Stays in V4:** settings as a page under the title bar, the unified search
  over the catalog, persisted window layout.
- The card owner lookup note and this one meet only in the *Cards* category (D14) and the `card` icon.
- The README status line of track V changes from "V3–V7 planned" to "V5a (settings) built, V3–V7 planned".

## 9. Units

Each unit: 0 warnings, Presentation tests green on Linux, `tools/release/release.sh check`, Windows CI green; every
user-visible unit adds its `docs/releases/NEXT.md` paragraph. Sizes are rough (code + tests).

**Unit 1 – Presentation: catalog, draft and sections (M, about 1,300 + 900 lines; nothing visible).**
- `Settings/Catalog/` (`SettingsCatalog`, `SettingCategory`, `SettingDescriptor`, `SettingKind`, `ExportGroup`);
  `Settings/SettingsDraft.cs` (clone, collect, diff, dirty-only save); `Settings/SettingsSearch.cs`; `Load(AppSettings)`
  and source-taking constructors for the three sections; `SettingsViewModel`: `Categories`, `SelectedCategoryId`,
  `MessagesCategory`, `Next/PreviousCategoryCommand`, `SearchText`, `Results`, `UnsavedCount`, the reset commands,
  `CanCloseCoreAsync`, `Error` with its category; the new `AppSettings` properties of N1–N10 with `Normalize` clamps
  (`TolerantEnumJsonConverter`); `L.Settings` classes; resx en/pl.
- Tests (`tests/AdMng.Presentation.Tests/Settings/`): `EveryPersistedLeaf_IsCatalogued_WithKindAndGroup`,
  `EveryDescriptor_RoundTripsItsDefault`, `EveryCategoryAndCard_HasTextsInBothLanguages`,
  `Search_FindsEveryCard_ByItsTitle`, `Search_DescriptionsMatchWordsNotSubsequences`, `Search_PolishFindsEnglishTerms`,
  `Search_IgnoresDiacritics`, `Save_WritesOnlyWhatChanged_AndKeepsAValueAnotherWindowWrote`,
  `FreshSettings_ShowNoPill_NoUnsavedChange_AndSaveWritesNothing` (byte-identical file),
  `UnsavedCount_ReturnsToZero_WhenAnEditIsUndone`, `ResetCategory_TouchesPreferencesOnly`,
  `ResetAll_KeepsConfiguration_UnlessTicked`, `Reset_NeverTouchesLibrariesStateTrustOrWatchdogAddress`,
  `Reset_DuringSmtpTest_KeepsPasswordInputAndStatusFront`, `Cancel_WithUnsavedChanges_Asks_AndEscDeclines`,
  `SelectedCategory_ById_PutsMessagesStatusInFront`, `PolishCounts_ReadRight_For1_2_5_22`,
  `NewSettings_NormalizeHandEditedValues`. `UserMessageSettingsStatusTests` (:60-70, `MessagesTab + 1`) moves to ids;
  the other settings tests stay green unchanged.
- *As built (unit 1):* `Settings/Catalog/` holds 11 categories, 86 cards (85 descriptors and the action card
  `data.reset`) and 35 internal-state paths; the library cards of D13 are in it already (their counts are filled in by
  `SettingsViewModel.CardDescription`), the link, export, import and folder cards come with unit 4. Card texts are a key
  family checked by the catalog test (`Settings.Card.<id>.Title`, `.Description`, `.Keywords` only where a card declares
  keywords), the choices of N1, N2 and N7–N10 are `DisplayNames` families, and `L.Settings` grew nested classes per
  concern (`Marks`, `Unsaved`, `Reset`, `Search`) instead of per category; `EveryKeyOfL_ExistsInBothLanguages` now walks
  nested classes. Unsaved changes compare the draft with the window's own read-back of the stored settings (the draft
  right after opening), so a section that writes a value in its own form (rule order, a normalized list) is no change
  without an edit; a reset makes the draft the new base and reloads every field and section in place. Choices where the
  note is silent: `cardAssignment.includePeopleWithCard` is remembered state of the walk (D14 has no card for it);
  `cards.format` is one read-only configuration value (format, typed entry, scan gap), put back only by *Restore all
  defaults* with the box ticked, which resets every configuration value except the Watchdog address (so its check box
  and its confirmation name the configuration with *among others* / *m.in.* before D9's list); `messages.outlookAccount`
  is in the *E-mail: sender and server* export group (an own address); *Open after connecting* is one descriptor of
  `startLocation` and `startPinnedDn`, and `Normalize` turns "pinned" without a valid DN into "the domain"; a search
  matches a title as a subsequence, and the title, description, keywords and section header together when every word of
  the query is in them; D8's *VLV* has no card to carry it (section 5 leaves the VLV threshold out, and the LDAP page
  size does not steer the virtual list), so the Polish keywords carry the other eight words; opening a result clears the
  search and sets `HighlightedCardId`, and `ShownPageId` is `search` while the box has text. `userMessages.salutations`
  (2.2: "C (lists L)") is two descriptors: `messages.salutations` (C: the attributes, the gender values, the neutral
  texts, the unknown gender) and `messages.salutationLists` (L: the given names and the title table, edited in the
  Salutations expander, never reset or exported). A reset reloads every section from the draft, which carries only what
  a section's fields can hand to it (a port that cannot be read becomes no port, a number out of range is clamped), so
  while *E-mail messages*, *Computers* or the certificates show an error every reset waits (its commands are disabled);
  the allowed link domains have no error and come back from any reset in their normalized form, one per line (the stored
  value is the same as Save's); the window's own numbers travel through the draft as typed, so their errors stop nothing
  and a card's restore mends them. The confirmation of an insecure TLS mode (T) lives only with that mode: a reset of
  the mode drops it, as choosing another mode does. The descriptions of `lists.inactiveDays` and `lists.expiringDays`
  name the built-in views as the program calls them (*the built-in views of inactive users and computers*, *the built-in
  view of expiring accounts*). The time-zone card names a zone by its display name, its tool tips too; a stored id the
  list lacks is its own entry, *display name (id)*. A recount serializes each value of the draft once (the saved values'
  JSON is kept). The Cards fields of D14 (picker, *Also look in*, *Show photos*, *Sounds*) wait for
  `CardSettingsSummaryViewModel` in unit 4, and with them one point left open: a reset of `cards.attribute` (its card's
  restore, or *Restore all defaults* with the box ticked) can already put `serialNumber` back without marking the format
  as not confirmed (`NeedsCheck` compares the format only; D14 asks it for a change of the attribute); unit 4 makes both
  paths do it and tests them, not only the picker. Until unit 2 the three tabs of today's window carry the ids
  `general`, `messages` and `computers`; every UI test that leaves unsaved settings answers the close question with the
  scripted dialog (`Settings_CancelLeavesTheSettingsUnchanged` both ways), and the smoke test puts back the transport it
  shows.

**Unit 2 – App: the window (L, about 1,500 XAML + 400 code + 600 UI tests).**
- `SettingsWindow.xaml` rewritten in place (D1–D6, D11, D18); `Controls/SettingsCard.cs`, `Controls/SettingsPages.cs`;
  styles `Ad.SettingsCard`, `Ad.SettingsExpander`, `Ad.SettingsNav`, `Ad.SettingsPages`, `Ad.Switch`; the
  `Motion.Highlight` behaviour; Enter and Esc handlers of the search; `SmokeTest` shows every category (SmokeTest.cs:523,
  :693 move to `SelectedCategoryId`).
- Tests: `SettingsStatusUiTests` adapted; new `SettingsPageUiTests` – every category reachable from the list and by
  Ctrl+Tab **with focus in the list**; `CategoryList_NeedsNoScrolling_AtMinHeight`;
  `EnterInSearch_OpensCategory_DoesNotSave`; Esc clears, then asks when unsaved; every card has a named control; a click
  on a switch card toggles it; no `TabItem` in the automation tree of `SettingsTabs`; zero binding errors in light, dark
  and High Contrast; `XamlSourceTests` lists. The UI tests that use today's names – `UserMessagesWindowTests.cs:96-103`,
  `CorrespondenceWindowTests.cs:486-510`, `UserMessagesSalutationWindowTests`, `ComputerWindowsTests`,
  `PkiOverviewUiTests`, `ToolWindowTests` – keep the control names and select categories by id.
- `NEXT.md`: the new settings window.

- *As built (unit 2):* `SettingsWindow.xaml` is rewritten in place: 960 × 680 DIP (capped to the work area), `MinWidth`
  760, `MinHeight` 560, resizable; the status line above both columns, the search box `SettingsSearchBox` and
  `CategoryList` (style `Ad.SettingsNav`, items `Ad.SettingsNavItem`: 32 DIP, the group line 1 + 4 + 4, the accent bar
  and semi-bold text of the selected one, the dot and the error glyph named by `AutomationName`, text search by title) on
  the left, the page host `SettingsTabs` (`Controls/SettingsPages.cs`, style `Ad.SettingsPages`: no tab strip, a pane for
  UI Automation, no keys of a tab control, the page entrance of catalogue row 4) and the error note with *Show* on the
  right, the footer with `UnsavedChangesText`. The host is bound one way to `ShownPageId`, the list two ways to
  `SelectedCategoryId`; the tab items take a stretching style from the host's resources (they are no containers of a
  panel). A third control, `Controls/SettingsExpander.cs` (style `Ad.SettingsExpander`), was needed beside
  `SettingsCard` (`Ad.SettingsCard`, and `Ad.SettingsRow` for the rows of an expander): the expander's header carries a
  glyph, a description, a value or control (`HeaderValue`: *Direct SMTP* shows the server) and the marks of a card, over a
  toggle button `HeaderSite`; both controls share `SettingsCards` (texts, the named control, the click, the focus) and the
  highlight. A card names its catalog card (`CardId`): its title and description are the catalog's texts until the window
  gives it its `SettingsCardItem` (`State`), whose `Description` has the counts filled in; for that the Presentation items
  grew `Title`, `Description`, `ValueText` (the draft's value as a short text, read again only when it changed) and
  `IconKey`. Its control is named by the title, described by the description and carries *Custom* as item status unless
  the markup named it or it has words of its own (a button, a check box with text). `Ad.Switch` is the switch;
  `Ad.SettingsResult` the row of a result (a button, so Enter or a click opens it); `Glyphs.ForArea` and the converter
  `Ad.AreaGlyph` give the area icons their glyphs; new glyphs `Undo`, `Dot`, `Language`, `Color`, `Clock`, `Power`,
  `List`. `Motion.Highlight` fades the card's tint from 0.3 over the token; without motion the card shows its 2 px
  outline for the same time (`IsHighlighted`, `ShowsHighlightOutline`). Focus never activates the window (the lesson of
  0.17.0): in a window that is not active only its logical focus moves. Choices where the note is silent: *Icons*,
  *Background* and *Motion* are expanders whose bodies keep `IconStyleHint`, `WindowBackgroundHint` and `MotionHint`
  (section 4.1 says so for *Motion*), with the restart note under *Background* while it is changed; the sections of *E-mail
  messages* and *Computers* open expanded, except *Salutations* (the expander of the card `messages.salutations`), and
  *Advanced* of *Connections* opens collapsed; *Default language of messages* is under *Limits and safety*, as its
  catalog section says; the SMTP password is a card without an id (rule 2: not a setting); a search result of a card
  that has no element of its own opens the card that holds it (`messages.salutationLists` the Salutations,
  `messages.smtpInsecureConfirmed` the TLS choice), and a held card's expander is expanded itself (the given names and
  titles open *Salutations*); picking a category while the search box has text ends the search (the view model on a
  change of the selection, the window on a press on the category already selected), so its page is shown and not the
  results; the first row of each group of results carries the category's name as a heading (`GroupTitle`, heading level
  2; none where that row is the category itself); the Outlook account box comes before *Load accounts from Outlook* and
  is named in the markup (the card names the first control that takes the keyboard, in an editable combo box possibly
  its inner text box). *Show* (D11)
  selects the category of the value and opens its card as a result does: `InvalidValues` gives the card with the
  category and the message (the sections of *E-mail messages*, *Computers* and the certificates name theirs through
  `Invalid`), the view model exposes `ErrorCardId`, and *Show* sets `HighlightedCardId` (null first, so a second *Show*
  opens it again); the focus goes to the card's control (`PrimaryControlOf`) - the box of a one-box card, the first box
  of the placement rules, the header of *Salutations* for a title attribute that is not valid. *Not set* (D6):
  `SettingsCardItem.IsNotSet` is true for a C card whose draft value is empty (null, blank text, an empty list); the card
  and expander templates show it in secondary text in the column of the *Custom* pill (`NotSetText`) and the control
  carries it as item status, the read-only Watchdog address included. The header of a page stays above its cards (D4):
  each page is a `DockPanel` with the header on top and the `ScrollViewer` of the cards under it. Deviation from D5: a
  unit follows a box only where the title has none (*s*, *objects*); a title that says its unit (*(days)*) is not
  repeated after the box. D18: the glyph of a card is `Ad.FontSize.Subtitle`, the chevron and the error glyph of a
  category `Ad.FontSize.Caption`, the switch `Ad.Size.PointerTarget` high; sizes no token covers stay literal - the
  8 px unsaved dot, the card heights 56 and 48 (rows), the switch track 44 wide with its 14 px knob, the 32 DIP category
  item with its 3 × 16 accent bar (radius 1.5), the bottom corners 0,0,8,8 of an expander's body, the area icon sizes
  20 and 28 - and margins as elsewhere in Controls.xaml. The UI test of Ctrl+Tab runs the commands of the two
  `KeyBinding`s (a `KeyBinding` reads the real modifier keys, which a test cannot hold; the source test checks the
  bindings). Left for unit 4, as unit 1 says: the *Cards* page shows only the card attribute and where the reader's
  format is changed, both read only and without a restore (the picker, *Also look in*, *Show photos*, *Sounds* and the
  page's *Restore defaults* come with its section), and the link cards - until then a search result for one of the
  missing cards opens the *Cards* page with nothing to highlight; for unit 5 the *Guide* link of D4. Not done here: the
  check with Accessibility Insights (D11) needs a Windows desktop; the UI tests check the names, item statuses and
  heading levels by code. Only the Windows CI confirms: that the 11 categories fit at `MinHeight` (the review estimates
  about 372 DIP for the 370 needed, thinner than the ≈ 393 of D1; `CategoryList_NeedsNoScrolling_AtMinHeight` reports
  both figures), the order of the dispatcher that lets *Show* and a result focus the field (the card is opened at
  `Loaded` priority, the list takes the focus back at `Input` only when it left the window), and the glyph code points
  (the screenshots). New strings: `Settings.Search.Title`, `.AdvancedSection`, `.CategoriesName`, `.Unit.Seconds`,
  `.Unit.Objects`. The UI tests (`SettingsPageUiTests`, the highlight test of `MotionUiTests`, a source test of
  `XamlSourceTests`) and the smoke test, which shows every category with its expanders open and the search, run in the
  Windows CI only.

**Unit 3 – The new settings at work (M, about 700 + 700 lines).** N1 (`App.Start` + Shift, `OpenNewConnection(bool)`,
navigator, `ConnectAtStartAsync`), N2, N3–N4 (`ConnectViewModel` and *Change domain controller*), N5, N6, N7 if the owner
says yes, N8–N10 (`CsvFiles.Delimiter`, the 27 call sites, the two own writers), N11–N13. Tests: one per consumer –
`CsvExport_UsesTheChosenSeparator`, `CsvExport_WatchdogEventsUseTheChosenEncoding`, `CopyAsMail_UsesTheChosenSeparator`,
`ExpiringChip_ShowsTheChosenDays`, `Connect_PassesTheTimeLimits`, `TimeZone_DefaultRoundTripsWithoutChange` (Windows UI
test: Windows ids); source tests: no `CsvFiles.ListSeparator(` outside the helper, no CSV `StreamWriter` outside
`CsvFiles`; one `Changed` test per setting (D20); Windows: `NotificationService` durations, the filter row in every
window; App start (Windows): `FirstWindow_ConnectsAtOnce_WithAWindowsAccountProfile`, `NewWindow_ShowsConnectWindow`,
`AfterDisconnect_ShowsConnectWindow`, `FailedAutoConnect_LeavesWindowOpen`, `ShiftHeld_ShowsConnectWindow`,
`SmokeTest_NeverAutoConnects`. `NEXT.md` bullets.

- *As built (unit 3):* N1 – `App.Start` reads Shift first, before the host is built (`Keyboard.Modifiers` together with
  `GetAsyncKeyState`, since `Keyboard.Modifiers` asks the key state of a thread that has no window yet), and passes
  `App.ConnectsAtOnce(...)` (false while Shift is held) to `ConnectionWindowManager.OpenNewConnection(bool)`;
  `IConnectionWindows.OpenNewConnection()` (Ctrl+Shift+N) stays parameterless and never connects at once;
  `ConnectionNavigator.ShowConnect(bool)` sets `ConnectWindow.ConnectsAtOnce` only while the connection has no main
  window (Disconnect passes nothing). The Connect window is shown and runs `ConnectAtStartAsync` at the end of its
  `Loaded`, after its focus, so its status line, Stop and a failure are those of a pressed Connect, and a success that
  closes the window at once leaves nothing to run in it; `ConnectAtStartAsync` also wants the preselected profile to be
  `lastProfileName` and Connect to be possible. N2 – `NotificationDurations.Of` (Presentation: 12, 8 and 5 s by kind,
  twice that, or none) replaces `NotificationService.DurationOf`; the service reads the choice at each toast, so a saved
  choice counts from the next toast and the toasts on screen keep their timers. N3, N4 – `ConnectViewModel` puts both
  limits into `ConnectionOptions`; *Change domain controller* keeps the session's options (section 5), so a running
  connection keeps its limits until the next connection
  (`ChangeDomainController_KeepsTheLimitsOfTheConnection_WhenTheSettingsChangedSince`). N5 – the inactive and expiring
  days travel together as `QuickFilterDays`; an open list retitles the chip and reloads it only when it is active; the
  card owner lookup's *Account expires* pill follows the days too. N6 – `ShellViewModel.ShowFilterChips` (settable:
  setting the value it already has saves nothing) and `ToggleFilterChipsCommand`, as the details pane: the toolbar
  toggle binds `IsChecked` two ways without a command (a UI Automation Toggle - Narrator, Voice Access - flips
  `IsChecked` without a click, so a command would never run), *View → Show filters* runs the command, the window's
  `ViewState.ShowFilterChips` is bound to the property, the row is named `QuickFilterChipsRow`; the Find window's
  results follow the same setting (`FindViewModel.ShowFilterChips`). N7 – the newest `recentContainers` entry under the
  naming context, or `startPinnedDn`; one base read of the start DN by the shell before the first tab exists and before
  its own read (an extra read; section 7 rule 6 assumed none), so a slow DC shows no empty tab; a DN outside the naming
  context or gone opens the domain with the Attention line `Shell.StartLocationNotOpened` (section 5 says an info line;
  Attention, because the operator's choice was not followed); any other read error (a timeout, a busy DC, a lost
  connection) opens the start container all the same and its tab's own read reports the problem; a window that starts
  closing, a Disconnect or a change of DC during the read ends the start without a tab or a dialog (the pool fails a
  read whose session was closed with `ObjectDisposedException`; after a change of DC the new DC's reload opens the
  domain, as for any window without tabs); a place the operator opens from the tree during the read keeps its tab and
  the selection, and the start adds no list tab. Only list tabs count (review 3): the other tabs (Watchdog, Group
  Policy, event logs) stay open over a reconnect and the new session still needs its list tab, so a non-list tab opened
  during the read gets the start's list tab next to it, which takes the selection as the domain start always did. Left
  as they are after review 2: while the start read runs the window has no tab and no working indicator, and after a
  timeout the tab reads the container again (a second wait). N8–N10 – the helper is `CsvFiles.Delimiter` with
  `CsvFiles.Format` (separator and encoding together) and `DialogServices.CsvExport` for the callers; HTML reports keep
  UTF-8 with BOM; the mail separator is `ObjectCopyFormats.MailSeparator`; the user docs that gave the old fixed CSV
  values now name the setting (KOMPUTERY / COMPUTERS, the POWERSHELL pair, and after review 3 the account review's CSV
  export in the README pair). N11 –
  where an open window cached a value it now follows the settings: the message window raises `RenderedPreviewEnabled` on
  `Changed`, and *Load CSV from Downloads* reads the pattern when it is pressed (the Recipients page no longer keeps
  it); the time zone, the Correspondence threshold and the journal retention were already read when used (the journal at
  its next load). N12 – the trees already followed `Changed`; the backup window reads both values when it opens. N13 –
  both clear on Save; the address lists follow `Changed`, and an open list whose columns came from (or were saved to)
  the stored layout shows the default columns once that layout is gone, reading again only when a default column needs
  an attribute the last read did not ask for, and dropping a layout save that still waits for its delay. Choices where
  the note is silent: N1's test list is the App-start list plus `ConnectAtOnce_NeedsTheWindowsAccount`;
  `TimeZone_DefaultIsTheListedEntry_AndNoChange` (the list's `TimeZone_DefaultRoundTripsWithoutChange`, renamed: it
  asserts that opening the window is no change) is a Presentation test (the Windows job runs every test project, so it
  sees Windows zone ids) that also asserts the default is the listed entry, not an entry of its own; the D20 tests of
  values read at use sit next to their consumer
  (`SettingsReachEveryWindowTests` lists where). From the first implementer's unfinished files:
  `NotificationDurationsTests` as written (moved to `Settings/`), and `SettingsReachEveryWindowTests` with its column
  test rewritten (it expected a second list to take over columns another list chose, which no unit asks for). The D20
  test of the Correspondence threshold is `SendPageTests.Send_TakesTheThresholdSavedWhileTheWindowIsOpen`. Only the
  Windows CI confirms: the UI tests of the start (including the source test of how `App.Start` reads Shift), the toast
  durations, the filter row in two windows through a click and through the UI Automation Toggle pattern, the Find
  window's row and the main window's toggle, and that the bindings of `FiltersMenuItem` resolve inside the unopened
  *View* submenu. Only a start by hand with Shift held proves that the key is seen.

**Unit 4 – Export, import, *Saved data*, links, palette, *Cards* (M, about 700 + 700 lines).** `Settings/SettingsTransfer.cs`
(D15), the counts of D13, link cards and the command id returned by `ShowSettingsAsync`, the `settings.<id>` palette
entries, `CardSettingsSummaryViewModel` (D14; coordinated with the card owner lookup units 3–5). Tests:
`Export_HasNoLibraryStateTrustPasswordOrWatchdogAddress`, `Export_MailSenderOnlyWhenTicked_ConnectionsOnlyWhenTicked`,
`Import_RefusesOtherFilesAndLargeFiles`, `Import_NeverSetsTrustOrWatchdogAddress`,
`Import_PinnedSmtpCheckWithoutPin_FallsBackToSystemTrust`, `Import_InsecureTlsWithoutConfirmation_StaysRequired`,
`ImportTwice_ChangesNothingTheSecondTime`, `Import_ThenCancel_ChangesNothing`, `LinkCard_AsksAboutUnsaved_ClosesAndRunsItsCommand`,
`CardAttributeReset_ByItsCardOrRestoreAll_MarksTheFormatNotConfirmed`,
`Palette_HasOneEntryPerCategory_AndOpensIt`, `CardsSummary_ShowsSyntaxAndSchemaDomain`,
`CardsSummary_PillFollowsNeedsCheck`; UI: export and import buttons. New App services, if any, in `ConnectionLifetimes`.
`NEXT.md` bullets.

- *As built (unit 4):* `Settings/SettingsTransfer.cs` writes D15's file; each exported descriptor's paths are copied from
  the saved settings, a null written out (the store's options leave nulls out), so an import empties the value too. An
  import reads at most 5 MB, wants the format marker and a `settings` object, takes the groups the file names
  (*Preferences and configuration* always; a group by its name only, any case - a number or a list of flags is none)
  and of them only the descriptors whose every path the file holds (a file of an older version resets nothing it never
  had); the values are read into a fresh `AppSettings` with this computer's SMTP pin
  and TLS confirmation and `Normalize`d, so trust falls back as D15 says (`SettingsImportResult.TrustFallback`).
  `SettingsViewModel` has `ExportCommand` (disabled while `UnsavedCount > 0`, `ExportBlockedText` beside it and as its
  tool tip), `ExportMailSender` (ticked), `ExportConnections`, `ImportCommand` (into the draft through `Load`; it waits,
  like a reset, while a section shows a value that is not valid - `Recount` tells it as it tells the resets, so the
  button turns off and on with them), `SettingsFolder` and `OpenSettingsFolderCommand`
  (`IFolderLauncher`, App `FolderLauncher`, application-wide; it creates a missing folder and logs only the kind of a
  failure), and `OpenLinkCommand(commandId)`: the close question of Cancel, then `LinkCommandId` and the close;
  `IDialogService.ShowSettingsAsync(categoryId)` returns the id, `ShellViewModel.ShowSettingsAsync` runs it when the palette
  knows it and it can execute. The palette has `settings.<id>` after `tools.settings`, titled `Settings.PaletteEntry` with
  the category name as a `LocalizedText` argument (read in the current language); *E-mail messages* only with a message
  launcher; a category the window does not show opens *General*. `CardSettingsSummaryViewModel` (a section with `Load` and
  `Apply`) holds the walk's `CardSettingsDraftViewModel` over `CardAttributeChoices.Build` of the window's schema (without a
  session the builder lists nothing: the pickers are empty and disabled, the remembered names stay); `Load` builds a new
  draft (its lists are fixed when it is made) and the pickers take the draft as their data context, so list and selection
  change together. The setter of `cards.attribute` drops `cardAssignment.confirmed` when the attribute changes (case
  ignored), so the picker, its card's restore, *Restore all defaults* with the box and an import all mark the format not
  confirmed. Choices where the note is silent: the saved connections (the one library that travels, group *Connections*)
  are added by name and never replaced or deleted - a replace would drop this computer's connections and could leave
  `lastProfileName` naming none; an import that changes nothing says so (`Settings.Transfer.ImportedNothing`), and the
  trust sentence follows the import's line as Attention whenever the file asked for a pin or an insecure TLS mode this
  computer has not confirmed, also when nothing changed; a refused file is an Error of the status line (*The settings were
  not imported: This is not a settings file of {0}.*). Two links are catalog cards of their own, so the search finds them -
  `correspondence.window` (*Message options and templates*) and `computers.review` (*Reports of the computer review*); the
  other links are buttons on the cards D12 and D13 name them for: `connections.saved` (*New connection in a new window…*),
  `data.views` (*Import views...*, *Export views...* - the menu's words, so the page's imports differ), `data.filters`
  (*Manage…*), `data.checkSets` and `data.privileges` (*Open account review*), `data.eventQueries` (*Open event logs*),
  `watchdog.address` (*Open Watchdog*), `cards.format` (*Find card owner…*); the naming profiles, Watchdog filters and
  templates have none. `data.export`, `data.import` and `data.folder` are action cards; the folder's description has no
  `{0}` (the path is shown in the card). The *Cards* summary of D14 is spread over its cards: the attribute card shows
  `AttributeSummary` (*uLLegPracCSN · Unicode String · schema of contoso.test*, *… · not in the schema of …*, the name only
  without a session) and one note for D14's two texts, *Connect to choose the card attribute and see its type.*; *Also
  look in* without a session lists its names (*Also searched: …*), and its two pickers are named *Also look in – first
  attribute* and *– second attribute* (also in `CardSettingsView`); the format card shows *The reader sends*, *Stored
  as*, the pill and *Find card owner…*. Choosing a digits-only attribute here does not change the saved output as the
  walk's pane does - the format stays as saved - but *Stored as* shows it as the walk reads it (`CardFormatRules.Fit` of
  the attribute's kind when the schema knows the attribute, the saved output without one), and the walk then starts
  with a check scan anyway. The pill compares with the saved settings, not with the draft: confirmed when the saved
  confirmation matches the draft's format and the draft's attribute is the saved one - what Save keeps, as the window
  never writes the confirmation - so the saved attribute picked back after a restore or an import shows confirmed again.
  New glyphs `Volume`, `Download`, `Photo`; new strings under `Settings.Transfer.*`, `Settings.Link.*`, `Settings.Cards.*`,
  `Settings.PaletteEntry`. Tests: the list's tests (`SettingsTransferTests`, `SettingsLinksTests`,
  `CardSettingsSummaryTests`) plus `ExportThenImport_CarriesEveryExportedValue_AndAddsConnectionsByName`,
  `Export_WaitsForUnsavedChanges_AndWritesTheSavedSettings`, `SettingsFolder_IsShown_AndOpened`,
  `PolishImportLine_ReadsRight_For1_2_5_22`, `CardsPicker_SavesTheAttributeAndAlsoLookIn_AndTheFormatIsNotConfirmedAfterwards`,
  and after review 1 `Import_WaitsWhileASectionHasAValueThatIsNotValid`, `Parse_TakesGroupNamesOnly`,
  `CardsSummary_Pill_ComparesWithTheSavedSettings`, `CardsSummary_StoredAs_IsWhatTheWalkStoresForTheAttribute`;
  UI `SettingsDataUiTests` (export, import, a link, the *Cards* page with and without a session). Only the Windows CI
  confirms: those UI tests, `HostTests` with `FolderLauncher`, that the pickers keep their selection after a reset or an
  import (the UI test's attribute is in the old and the new list; an imported attribute that only the new list has is
  not tested), that every new button, box and picker is named (`EveryCard_NamesItsControl_ByItsTitle`) and the two
  *Also look in* pickers by their own names, and the glyph code points. Unit 5 still owes the *Guide* link of D4 and the user guides.

**Unit 5 – Docs (S–M).** A new guide pair **`docs/USTAWIENIA.md` / `docs/en/SETTINGS.md`**: one numbered chapter per
category in the same order (the *Guide* links of D4 point at them), a table "what is kept where" (rule 1), export and
import, restoring defaults; `USTAWIENIA.md` = `SETTINGS.md` in `tools/docs/check_docs.py` and in the CLAUDE.md list;
`Settings.Doc.*` keys for the links. Paths updated in both languages: CERTYFIKATY.md:560 / CERTIFICATES.md:557
(*Settings → Group Policy and certificates*); KORESPONDENCJA.md:660 / CORRESPONDENCE.md:675 keep the rule-1 table and
add "changed in *Settings → Correspondence*"; KARTY.md / CARDS.md chapter 5 (the summary in *Settings → Cards*);
ZASADY-GRUPY.md / GROUP-POLICY.md (the tree toggle and *Back up before deleting* also in *Settings → Group Policy and
certificates*); KOMPUTERY.md:55, :209, :214 and COMPUTERS.md:55, :211, :216 (still *Settings → Computers*, checked);
WATCHDOG.md:661, WATCHDOG-LINUX.md:3388 and the English pair (now true, checked); README.md:151 / README.pl.md:151 and
:1070 / :1056 (still true, checked); PILOTAZ.md / PILOT.md row I1 and a new row for the window (categories, search,
marks, resets, export/import, light/dark/High Contrast, 1366 × 768 at 125 %); `docs/dev/README.md`; a *V5a as built*
block in v-interface-renewal.md section 8 and its V5 scope narrowed. One README picture of the window (question 7)
through `ScreenshotTests` and the `readme-screenshots` list.

- *As built (unit 5):* the guide pair is [USTAWIENIA.md](../USTAWIENIA.md) / [SETTINGS.md](../en/SETTINGS.md) (in
  `tools/docs/check_docs.py` and the CLAUDE.md list): chapters 1–11 are the categories in their order, each with a table
  of its cards (with the default and range where a setting has them) and what the window does with them; then 12
  *Search, marks and saving* (with the keys), 13 *Restoring defaults* (a table of the five kinds P/C/L/S/T and which
  reset touches which), 14 *Exporting and importing settings*, 15 *What is kept where* (rule 1) and 16 *Limitations and
  pilot*. D4's *Guide* is a line of text, not a link (see D4): `Settings.GuideHeading` and `Settings.Doc.<id>` =
  `SettingCategory.GuideKey`, under the page's sentence (style `PageGuide`), held to the catalog's chapter numbers and
  names and to the headings of both guides by
  `SettingsCatalogTests.EveryCategory_NamesItsChapterOfTheSettingsGuide_AndBothGuidesHaveIt` (it reads the guides from
  the repository) and on the window by `SettingsPageUiTests.EveryPage_NamesItsChapterOfTheSettingsGuide_InItsHeader`.
  Paths in the guide pairs: CERTYFIKATY / CERTIFICATES 2, 9 (*General* became *Group Policy and certificates*, the PKI
  node added), ZASADY-GRUPY / GROUP-POLICY 1, 3, 5, 14, KORESPONDENCJA / CORRESPONDENCE 3, 7, 10, 11 (the *Outlook*
  section of the old window is gone: its two fields are cards under *How messages are sent*; the README pair said the
  same and follows), KARTY / CARDS 5 and 11, KOMPUTERY / COMPUTERS 4 and 6 (its chapter is named after the category, no
  longer a tab; no link pointed at the old anchor); WATCHDOG.md:661, WATCHDOG-LINUX.md:3388, the English pair and
  README.md:156 / README.pl.md:156 were checked and are true as they are. Pilot: scenario I9 in section 3.8 of PILOTAZ /
  PILOT, now *V1, V2, V5a* (the README pair's two links follow the anchor), and I1 leaves the settings window to I9. The
  README pair shows the window as next release (warning, a feature bullet, the track V row and stages, the export in the
  privacy paragraph, a known limitation, the documentation table); CELE / GOALS and the ROADMAP pair say the same, the
  renewal note has a *V5a as built* block in section 8 with V5's scope narrowed, and [README.md](README.md) lists this
  note as built. The README picture is `ScreenshotTestsSettings` (`45-settings.png`: *Lists and export* with two
  *Custom* marks, nothing unsaved) and its entry in the `readme-screenshots` list of ci.yml; the README cell follows
  once CI has rendered and committed the picture, as for pictures 36 and 44. Choices where the note is silent: the
  guide's chapters after the eleven categories and their order; the guide is titled with the product's current name, as
  every guide is (the rename changes them all). Not done: the README cell of the picture (it needed the picture; added
  with RN-U9 of the rename, after CI run 47971802952 committed it as 8d792596); the check with Accessibility Insights
  (unit 2). Only the Windows CI confirms: the UI test of the guide line and, when the
  screenshots are asked for, `Screenshot45_SettingsWindow`. *Review:* the guide pair, the README pair and the release
  notes draft say what the code does - a configuration value is restored by its own card too (D9), the search matches
  descriptions and keywords when every typed word is in them (`TextFolding.Contains`, D8), the numbers of *Saved data*
  are counted from the window's settings while it is open (`CardDescription` on every recount), a restored TLS mode or
  card attribute drops its consent or confirmation, the default time zone is `Europe/Warsaw`, the view buttons are
  *Import views...* / *Export views...*; pilot I9 searches *appearance* in the English UI (only the interface language
  is searched); the unit's lines are rewrapped to 120 columns.

## 10. Open questions for the owner

Each with the recommended answer (this note assumes it) and the alternative.

1. **Do changes wait for *Save*, or apply at once?** Recommended: wait for *Save*; *Cancel* drops them, and closing with
   unsaved changes asks first. Alternative: apply at once like Windows Settings – then every click on *Advanced
   Features* reloads the tree in every window and half-typed numbers are saved.
2. **While the settings are open, may other windows of the program be used?** Recommended: no, as today – the settings
   window stays in front until *Save* or *Cancel*; in a later stage (V4) the settings become a page inside the main
   window and this goes away by itself. Alternative: a separate window that lets you keep working elsewhere – it would
   be built now and replaced again in V4.
3. **Should the program open a chosen place after connecting (N7)?** Recommended: yes – the domain (as today), the last
   container you opened in that domain, or one pinned container. Alternative: leave it out; the program keeps opening
   the domain.
4. **Connect at once when the program starts (N1)?** Recommended: yes, as an option that is off by default; only for
   the first window, only with a saved connection that uses your Windows account, and Shift skips it. Alternative: not
   offered.
5. **What goes into an exported settings file?** Recommended: preferences and configuration; *E-mail sender and server*
   ticked; *Connections* unticked; saved views, filters and templates not (they have their own export). Alternative:
   also saved items now – about one more unit, with checks for duplicates.
6. **Cards on the settings page: a summary or the full editor?** Recommended: a summary (attribute and its type,
   reader → stored format, confirmed or not) plus *Show photos* and *Sounds*; the attribute and format are changed where
   a reader is used, where the example and the check scan are. Alternative: the full editor on the page, without a
   reader to try it on.
7. **A picture of the settings window on the main page (README)?** Recommended: yes, one, in English like the others.
   Alternative: none.
8. **One "inactive after N days" for the lists and both reviews?** Recommended: no – three numbers, each explained where
   it is set. Alternative: one number for all three.
9. **CSV files in the old Windows-1250 encoding?** Recommended: no – it silently loses characters. Alternative: offer it
   for old tools.
10. **Remember the size of the settings window?** Recommended: no, until the later stage that remembers every window's
    layout. Alternative: remember it now.
11. **The unused *port* of saved connections?** Recommended: a separate small task – add a *Port* field to the Connect
    window or remove the property (old files keep loading). Alternative: leave it.

## 11. How the review of the draft was applied

Every finding was checked against `00d79a1d`; all hold. Blocking: B1 → D16; B2 → D9, D14, 2.3 item 7. Should: S1 → D10;
S2 → D8, D10; S3 → D2; S4 → D1, D3; S5 → D8 (the draft's question on searching both languages is dropped); S6 → D17;
S7 → D9, D12, D15; S8 → D6; S9 → D14; S10 → N3, VLV threshold left out (section 5); S11 → 2.2, 2.3 item 1, D12, N9;
S12 → D20 and units 1–4. Nits: paths, today's test names, the docs pairs, N2, N5, N6, the Connections card (count and
link only), the backup folder card (cut), the English names, the button label, `{0}` for the product name (D19, with
*the program* in most texts), the *Guide* link (D4), screen readers (D2, D11), the start location (N7, question 3). The
Polish and English texts of the review's table are used as proposed; the group names are gone with the header rows (D3).
The draft's *Backup and reset* is *Saved data* (D3).
