# Phase 3 – finding the owner of a card, and card attributes of any kind (design)

State: **built for text and digits attributes – units 1–4 and 6** (the Core lookup for text attributes and the lab; the
card settings of the lookup and the one attribute picker, with the walk's note instead of a silent fallback; the lookup's
view model, its settings pane, the shell's command and `IObjectLocator`; the window, its menu entry, *Show in the tree*
and the *Find card owner* section of the card settings; the guide's chapters 11–12, the pilot scenarios A18–A21, the main
page and the release notes draft). Unit 5 (number and binary kinds) waits for question 1's description of `uLLegPracCSN`;
units 7 and 8 stay optional. Nothing has been tried with a real reader or on the owner's AD.
Written on 2026-12-02 against 0.17.0 (`00d79a1d`) and revised the same day after a review (section 12 says what changed
and what was not taken); what a unit settled where the note was silent is in an *As built (unit n)* line. It extends
[phase3-card-assignment.md](phase3-card-assignment.md) (below: *the assignment note*; its decisions are D1–D17). This
note's decisions are **L1–L14** (the lookup) and **T1–T8** (attribute kinds, formats and settings), so they never clash
with D-numbers. Every new window follows the interface renewal ([v-interface-renewal.md](v-interface-renewal.md): status
line, action button, notes, status pills, empty state; 6.6 for settings) and the recipe of
[v2-status-controls.md](v2-status-controls.md); per-connection services follow [multi-window.md](multi-window.md). The
settings page is designed in [v5-settings.md](v5-settings.md) (V5a): its *Cards* category (its D14) shows a summary of
the card settings with *Show photos* and *Sounds*, and sends changes of the attribute and the format to where the reader
is – the walk's *Settings…* and this window's ⚙ (section 5). File:line references are to `00d79a1d`.

**First step, before any code: question 1 (section 13) goes to the owner now.** Its answer decides which attribute kinds
are built at all (unit 5).
*As built:* the owner accepted every recommended answer of section 13 (question 2 with the answer recorded there); the
description of `uLLegPracCSN` that question 1 asks for has not come yet, so the text path is built and unit 5 is not.

## 1. Goal and the owner's words

Owner (Polish, verbatim): *„jeszcze jedna kwestia że po zeskanowniu karty da się odnaleźć konkretną osobę do której jest
zprowana ta karta i akurat w ad w którym to testuję serial number karty jest pod parametrem: uLLegPracCSN”*.

In English: after scanning a card it must be possible to find the person the card is assigned to; in the AD the owner
tests with, the card serial number (CSN) is stored in the custom attribute `uLLegPracCSN`.

Not known yet about `uLLegPracCSN`: its syntax, single- or multi-valued, whether it is confidential, which classes allow
it, and the shape of its values (hex or decimal, byte order, case, separators, leading zeros, signed). Another system
probably writes it. The owner can find all of it out today in the Attribute Editor (question 1), so the design builds
the lookup for text attributes first and the other kinds only as the answer requires.

## 2. What the code does today

**There is no lookup.** *Who has this card?* is listed as not built (assignment note section 6). The only scan-to-holder
path is the walk's *In use* check, which needs a selection of people and reads every holder first
(`CardHolderIndex.ReadAsync`, CardHolderIndex.cs:65–104).

**A custom card attribute in the walk, by syntax:**

| Syntax | In the picker? (`CardAttributeChoices.Fits`, CardAttributeChoice.cs:88–103) | Read by index, planner, walk (`GetStrings`: CardHolderIndex.cs:82, ValueAssignmentPlanner.cs:330, CardAssignmentViewModel.cs:687) | Written by the planner (PlanValidation.cs:483–496) | Result today |
|---|---|---|---|---|
| Unicode, CaseIgnore, CaseExact | yes, if allowed on users **and** inetOrgPersons through their class chains | text | yes | works |
| PrintableString, IA5 | yes | text | yes (strict PrintableString through `ValueRules`) | works |
| NumericString | only while the output is decimal (CardAttributeChoice.cs:94) | text | digits and spaces | works with decimal output; not listed with hex output |
| Integer (2.5.5.9) | **no** | decimal text | Int32 only (PlanValidation.cs:483–489) | cannot be chosen; a stored **negative** value is read wrongly: `-` is a separator (CardValueReadings.cs:49, 72), so `-1011703548` (the signed 32-bit form of `C3 B2 A1 04`) reads as the card `1011703548` – a silent miss |
| Large Integer (2.5.5.16) | **no** | decimal text | Int64 (PlanValidation.cs:490–496) | cannot be chosen; reading works |
| OctetString (2.5.5.10) | **no** (`IsBinary`) | the DC's bytes are kept as `byte[]` (EntryReader.cs:41–55) and `GetStrings` decodes them as UTF-8 (DirectoryObject.cs:41–42) | binary values are written only for `logonHours` (PipelineValues.cs:15–18; BatchExecutor.cs:720–733) | cannot be chosen, never found, cannot be written |

**Other findings:**
- **Silent fallback.** A remembered attribute that is not in the list gives way to `serialNumber`, then
  `employeeNumber`, without a word (`DefaultAttribute`, CardAssignmentViewModel.cs:1187–1198); only the change title
  *Assign cards (serialNumber)* shows it.
- **Classes.** The picker takes the attributes allowed on **both** `user` and `inetOrgPerson` through their static class
  chains (CardAttributeChoice.cs:61–65). An attribute that a dynamic auxiliary class brings (an `objectClass` value of
  the object, not an `auxiliaryClass` of `user`) is not listed.
- **The walk picks before it reads.** It builds its choices and the attribute in its constructor
  (CardAssignmentViewModel.cs:112–113), then reads that one attribute with the people (`ApplyPeople`, :677–688); it
  works from a snapshot of the settings taken at opening (:109).
- **Confidential attributes are out.** `SecretAttributes.IsSecret` is true for searchFlags 0x80
  (SecretAttributes.cs:48–60), and `Fits` excludes them (CardAttributeChoice.cs:102).
- **Naming.** Without a display specifier the name falls back to the LDAP name (DisplayNames.cs:143–144), so the entry
  reads `uLLegPracCSN (uLLegPracCSN) · single-valued · up to 32 characters` (`Cards.AttributeEntry`,
  CardAttributeChoice.cs:110). For a number attribute `RangeUpper` would be shown as a length (:113–116), although it is
  a numeric bound.
- **Number ranges are checked late.** `ValueRules.Validate` checks nothing for Integer and Large Integer
  (ValueRules.cs:58–68); their rangeLower/rangeUpper are checked only at Preview (PlanValidation.cs:527–536).
- **What already fits.** `LdapFilter.Equal(attribute, long)`, `EqualBinary`, `Or` (LdapFilter.cs:70, 78, 166);
  `DirectorySearch.SizeLimit` (Search.cs:33), honoured in the paged search (LdapDirectorySession.cs:657–692);
  `AccountStatus.Evaluate` (AccountStatus.cs:127, attributes :42–45); `ISettingsStore.Changed`
  (JsonSettingsStore.cs:32); the fake compares Integer syntaxes as numbers, binary values as bytes and every string
  syntax except CaseExact case-insensitively (FakeDirectorySession.cs:1043–1063); *Compare with a stored card* finds the
  output settings that reproduce a stored value (`CardCheckScanViewModel.Reproducing`,
  CardCheckScanViewModel.cs:340–373).

## 3. Decisions – the card owner lookup

**L1. Entry point.** A command *Find card owner…* / *Znajdź właściciela karty…*, palette id `tools.cardOwner`, category
Tools, shortcut **Ctrl+Shift+K** (free: ShellViewModel.Palette.cs:35–125 uses Ctrl+Shift with A, B, C, E, G, L, M, N, O,
P, R, S, U). Enabled when connected; `DisabledReason` is the existing `Errors.NotConnected`. In the Tools menu after
*PowerShell…*. The palette matches by subsequence (CommandPaletteViewModel.cs:166–169): "card" and "kart" find it,
"karta" does not – the guide says "kart".
- *Not taken:* a row in the quick search (Ctrl+E) for card-like text – it would never be pre-selected
  (ShellViewModel.Search.cs:63–69), so a scan and Enter there still run ANR; while the lookup is open the guard stops
  scans in the main window anyway (L3); and it needs a new suggestion kind and template for little gain. A document tab
  (a tab is no window, so the guard of D5 cannot make it a scan target). A field of the Find dialog (Find builds LDAP
  filters; its Enter runs a search with no scan handling).

**L2. The window.** A modeless window *Find card owner* / *Wyszukiwanie właściciela karty*, one per connection window
(`ToolWindows.ShowSingleton`, like PowerShell, ToolWindows.cs:69, and the Recycle Bin, :85–87). Its view model
`CardOwnerLookupViewModel` comes from a new `IDialogViewModelFactory.CreateCardOwnerLookup()` that passes `CardServices`
(as `CreatePowerShell`, DialogViewModelFactory.cs:67, :171); `AddWindow` only maps the view model to its window
(WindowService.cs:28–35). Opening it again activates it. Layout (status line first, V2 skeleton):

```
┌ Find card owner ─────────────────────────────────────────────────────────┐
│ [status line]  Looking up cards in uLLegPracCSN (contoso.test)           │
│ ┌ card ───────────────────────────────────────────────────────────────┐  │
│ │ Card number  [ 04A1B2C3                               ] [Find ▸Stop] │  │
│ │ ⓘ Ready – scan a card               Attributes searched: … ⚙        │  │
│ └─────────────────────────────────────────────────────────────────────┘  │
│ ┌ result card (selected) ─────────────────────────────────────────────┐  │
│ │ [photo 96]  Łucja Żółkiewska                (Enabled) (Locked out)  │  │
│ │             lzolkiewska · lzolkiewska@contoso.test                  │  │
│ │             Kadry · Specjalistka · Budynek A, pok. 12               │  │
│ │             contoso.test/Firma/Pracownicy/Kadry                     │  │
│ │             uLLegPracCSN = 3283263748 (decimal, reversed)           │  │
│ │ [Open properties] [Show in the tree] [Copy ▾] [Assign a new card…]  │  │
│ └─────────────────────────────────────────────────────────────────────┘  │
│ Recent lookups (this window only)                              [Clear]   │
│  12:04:51  04A1B2C3   Łucja Żółkiewska                                    │
│  12:03:10  0A0B0C0D   No owner                                            │
└──────────────────────────────────────────────────────────────────────────┘
```

*Find* is a `c:ActionButton` (start, *Cancel*, *Stopping…*). The ready note is an `Ad.Note.Info` polite live region as
in D4; its tool tip carries the guard note of L3. ⚙ opens the card settings pane in this window – the walk's own
`CardSettingsView`, not a pane of the lookup's own design (section 5).
*As built (unit 4):* `Cards/CardOwnerWindow.xaml` as sketched, opened through `ToolWindows.ShowCardOwner` (key
`tools:card-owner`) and `DialogService.ShowCardOwnerAsync`, owned by the connection's main window like every tool window. No
footer: the window closes from its title bar. *Find* is the accent action button beside the scan box and after it in the tab
order; it takes the box's text (a typed line) and the box is emptied after the command, as the end of a line empties it. ⚙ is an icon button with Alt+O (the
walk's shortcut of *Settings…*). The result cards are a list box without a scroll viewer of its own inside the scroll viewer of
the answer; the history is a list without a header row under it.

**L3. Keyboard: the lookup is a card window of the guard.** `CardScanInput` (App) is tied to the walk today
(`WalkProperty`, CardScanInput.cs:44–45; `TakesLines`, :94). It is generalized to a Presentation interface
`ICardScanTarget` (classifier, `TakesLines`, `HasKeyboard`, `EndLinesAfterPause`, `SubmitLine`, `ReportStrayScan`,
`ReportNoLineEnd`, an optional undo command) and a small App view contract `ICardScanView` (the scan box, the optional
typed box); the attached property becomes `CardScanInput.Target`. The walk implements it unchanged.
- The lookup's `TakesLines` = the window is shown, not disposed, and its settings pane is closed – the walk's rule
  (CardScanInput.cs:94). Not the session: like the walk, which keeps taking lines and rejects them itself while it
  cannot use them (:91–93), the lookup answers a line after its session ended with `Cards.PausedSessionEnded` (L13). Its
  classifier and `EndLinesAfterPause` come from the current settings (L4).
- Rules (b), (c), (d), (f) of D4 hold: text typed anywhere in the window goes to the scan box, Enter or Tab ends the
  line wherever the focus is, a reader's second line end within 150 ms is dropped, an isolated Space still presses a
  focused button. No Ctrl+Z, no separate typed entry.
- `CardScanGuard` registers the lookup like a walk: the hook is on while **any** card window is open
  (CardScanGuard.cs:79–98), also when the lookup is the only one – it opens property sheets whose OK writes without a
  preview (D1, D5). A reader's line into another window of the program is stopped there and the card window activated
  last says so (:240–266). With a walk and a lookup both open each takes its own lines; a stray goes to the one
  activated last.
- **Side effect, said openly.** A lookup left open all day keeps the guard on for every window of the process. A
  password manager's auto-type into *Connect* or *Reset password* (6 or more characters at reader speed, then Enter)
  gets its Enter stopped, and a `PasswordBox` is never restored (StrayScanRuns.cs:270–271, rule 2). The window's ready
  note tool tip and the desk chapter of the guide say: *While this window is open, very fast typing ending with Enter in
  other windows of the program is stopped*. A UI test proves it (section 8); question 10 asks whether a switch to turn
  this off is wanted.
- **Latest wins.** A new line while a lookup runs cancels it and starts the new one. The same line again while its
  lookup runs, or within 1.5 s of its line end, is dropped quietly (a reader resends while the card stays in the field).
- *Not taken:* looking up a stray scan from another window instead of stopping it – the guard deliberately keeps no text
  of a run (StrayScanRuns.cs, D5), and that stays (question 11).
- *As built (unit 4):* `ICardScanView` (App, `Cards/`) has `ScanBox`, `ScanLine`, `OpenTypedBox` (the walk's typed entry
  while it is open, the lookup none) and `FocusInput`; the card step and the lookup window implement it and attach to
  `CardScanInput` when loaded. `CardScanInput.Target` (an `ICardScanTarget`) replaces `Walk`; a window takes lines while its
  view is attached and its target takes them, and Ctrl+Z is handled only for a target with an `UndoCommand`. `CardScanGuard`
  needed no change of code: it already holds every `CardScanInput`, and a stray goes to the one activated last. One rule was
  added: a click on a button that opened its own context menu (*Copy* ▾) leaves the keyboard in that menu instead of moving it
  to the scan box – a reader's line typed into the open menu still goes to the box (a UI test opens the menu and types a line
  into it).
- *As built (unit 3):* `ICardScanTarget` (Presentation, `BatchEditing/Cards`) has `Classifier`, `TakesLines`, `HasKeyboard`,
  `EndLinesAfterPause`, `UndoCommand`, `SubmitLine`, `ReportStrayScan`, `ReportNoLineEnd`; its `TakesLines` is the view
  model's part (walk: Edit step shown, pane and typed entry closed; lookup: open, pane closed) – the App adds "the scan box is
  loaded" in unit 4, and `CardScanInput` binds the walk until then. The walk implements it unchanged (`UndoCommand` = *Undo
  last scan*); the lookup's is null. The 1.5 s of a repeated line slide: each dropped resend renews them, so a card left in
  the field is not looked up again every 1.5 s. *Find* with the box's text follows the same rule (Enter and *Find* of one
  text within 1.5 s give one lookup); *Look up again* and Retry are always fresh. A line of separators only is not the latest
  line: it neither starts nor renews the 1.5 s, and it is not the line the settings pane's live preview shows (section 5).

**L4. Reading the line** (`CardLookupQuery.Parse(line, input)`, Core, pure). The settings are read **at the start of
every lookup** from `ISettingsStore.Current.CardAssignment` – never a snapshot taken at opening (unlike the walk,
CardAssignmentViewModel.cs:109): a desk window open for hours follows another window's *Apply* or check scan. The
reader's prefix and suffix are removed when present (not required: a typed number has none). The line gives up to **two
numbers**: its hex reading (hex digits and the separators of D12, 1–10 bytes, padded as D12 pads) and its decimal
reading (digits only, below 2^80) – both, whatever the input setting; each keeps which encoding it came from (L8, T7).
Byte order does not matter here: every number is searched in both orders (L5). The 4/7/10-byte rule of D7 does not apply
– a lookup writes nothing. A line with any other character is rejected (*This is not a card number…*, rejection tone). A
slow (typed) line is looked up the same way and marked with the existing `Cards.Marker.TypedByHand` (*Typed by hand* /
*Wpisano ręcznie*).
*As built (unit 1):* `CardLookupQuery.Parse` reads what is left after the prefix and suffix exactly as D12 reads a
stored value (`CardValueReadings.Of`): the separators space, `:`, `-` and `.` are removed before **both** readings, so
"digits only" means digits once the separators are gone (`12:34:56:78` also gives the decimal `12345678`), and the hex
reading is padded to 4, 7 or 10 bytes. `Numbers` holds the hex reading, then the decimal one, each a `CardLookupNumber`
with its `CardInputEncoding`; both are kept even when they give the same bytes (`0`–`9`). `Error`: `Empty` (nothing but
separators), `NotANumber` (any other character) or `TooLong` (digits and separators only, but over 10 bytes in hex and
2^80 or more in decimal). `Text` is the line without the prefix and suffix (what the history shows); `ToString` names
the error and the number count only.
*As built (unit 3):* an `Empty` line is dropped quietly, also without a session (no note, no tone); `TooLong` gets its own
text (`CardOwner.TooLong`, *This is not a card number – it is longer than any card number (10 bytes)*). A rejected line is
the latest line too: it stops a running lookup and clears the answer shown – the result cards and what the status line said
about them (a result, or a failure with its Retry; `PageStatusHolder.Clear` brings the idle summary back) – so the window
never answers for another card than the last one read. Every lookup clears the answer shown when it starts.

**L5. One server-side search per lookup.** On the connection's **current** session taken at the start of the lookup;
that session serves the whole lookup – search, photos, thorough read (rule 4). Base the default naming context, subtree,
`SizeLimit` 20, filter `(&(objectCategory=person)(|<terms>))` built only with `LdapFilter.And`, `Or`, `Equal`,
`Equal(long)` and `EqualBinary` (rule 3). Attributes searched: the walk's `Attribute` and the up to two
`LookupAttributes` (T8). It reads `objectGUID`, `objectClass`, `displayName`, `cn`, `name`, `sAMAccountName`,
`userPrincipalName`, `department`, `title`, `company`, `physicalDeliveryOfficeName`, `employeeID`, the searched
attributes and `AccountStatus.Attributes`; **not** `thumbnailPhoto` (L8).
- **Why a filter of candidate encodings, and not D12's index of every stored value:** *fresh* (a card assigned a minute
  ago is found; a desk window stays open for hours); *nothing held* (the window keeps the result it shows, not every
  card number of the domain all day, rule 1); *no warm-up*; *less traffic* (under the `objectCategory` index the DC
  walks the persons as D12's presence read does, but returns 0–2 entries; with an indexed card attribute it is an index
  lookup). D12 chose the index for the walk because the walk checks hundreds of scans against one set.
- **The candidates** (`CardLookupCandidates`, Core, pure), per number and per byte order:

  | Family | Forms | Per number (both orders) |
  |---|---|---|
  | hex | upper and lower case × no separator, `:`, space, `-`, `.` | 20 |
  | hex without leading zeros | upper and lower, no separator (a writer that dropped them) | 4 |
  | decimal | no padding; full width (10/17/25 digits) | 4 |
  | decimal at the card settings' fixed width | when it differs from the two above | 2 |
  | signed 32-bit decimal (unit 5) | 4-byte numbers with the top bit set: `C3 B2 A1 04` → `-1011703548` | 2 |

  At most 32 forms per number, two numbers: at most 64 equality terms per attribute (duplicates dropped), three
  attributes at most (T8). Each attribute gets only the forms its kind takes (T3). Both cases are always sent because
  the stored case is unknown: AD and Samba both match PrintableString and IA5 case-exactly (assignment note D12 as
  built), and CaseExact by definition.
- **Speed:** an answer within 1 s on 20 000 persons with an unindexed attribute is a **pilot measurement** (A20), not a
  CI gate – Samba's matching and timing are not AD's. The lab records its own time (unit 1). The guide suggests that a
  schema administrator index the card attribute (searchFlags bit 0) for large domains; AD Manager never changes the
  schema.
- *As built (unit 1):* `CardLookupCandidates.For(query, storedFormat)` makes the forms in the table's order (per number:
  hex as read and reversed, each upper then lower case with the five separators; without leading zeros; decimal plain
  and full width in both orders; the fixed width last), the fixed-width forms only when the card settings' output is
  *Decimal* with *Fixed* padding, a number never cut to the width. `ValuesFor(definition)` keeps for a *Text* attribute
  every form `ValueRules.Validate` accepts (characters and length range), for a *Digits* attribute the forms of digits
  only (a Numeric String ignores spaces when it matches, so the spaced forms add nothing) and nothing for an unsupported
  kind. `CardOwnerSearch.FindAsync(reader, request, token)` takes an `IDirectoryReader` – the lookup cannot write – and
  its `CardOwnerSearchRequest` carries the query, the attributes (1–3, a repeated name dropped), the card settings'
  output format (for the fixed width), the size limit (20) and an optional name comparer for the order of the owners
  (default: the invariant culture, case ignored; the window passes its own). `CardOwnerSearch.ResultAttributes` is the
  list above without the searched attributes, which the search adds. The search stops at the size limit and
  `LimitReached` says so when it returned that many. The session to use is the caller's: the view model of unit 3 takes
  `Sessions.Current` at the start of each lookup (L13).

**L6. Checking what the DC returned.** The entries go into a `CardHolderIndex` of their own (`Add`,
CardHolderIndex.cs:107) and each query number is looked up with `Find` (:129): every hit gets its stored value, the
attribute it was found in and the reading that matched (`CardHolderMatch`, :22) – the same readings as D12, so the
lookup, the walk and the planner agree. This works unchanged for text values; binary values need `CardStoredValue` (T2).
An entry no reading confirms (a matching rule the readings do not model) is still shown, with the reading *exact*.
*As built (unit 1):* one `CardHolderIndex` per searched attribute; each match (`CardOwnerMatch`) carries the attribute,
the stored value, the reading and the `CardLookupNumber` it matched, so L8's tones and T7's rules know whether the hit
came from the reader's encoding. An entry nothing confirms keeps the first value of the first searched attribute it
holds, reading `exact` (`CardOwnerSearch.ExactReading`), with no number; `CardOwnerHit.IsConfirmed` is false then. The
name is displayName, else cn, else the RDN value (`CardHolderIndex.NameOf`, shared with D12's read).

**L7. No owner, and the thorough search.**
- A `c:EmptyState` (48 px card icon): *No one in contoso.test has this card in uLLegPracCSN*, with one action, *Search
  every stored value*. Under it an expander *What was searched*: the numbers (for the line `77705923`: *77 70 59 23 read
  as hex, 04 A1 B2 C3 read as decimal*), the attributes and *{n} forms: hex with and without separators, …*.
- When nothing could be searched – every searched attribute is a 32-bit number and the scan has 7 bytes (unit 5) – the
  empty state says why instead: *uLLegPracCSN holds 32-bit numbers – a 7-byte card cannot be stored there*.
- The action runs D12's one read per searched attribute (`CardHolderIndex.ReadAsync`, presence filter, status line
  *Reading the stored cards (uLLegPracCSN) – 3 200 read* with Stop) and looks the numbers up in memory. The index is
  dropped right after.
- When the thorough search finds the card: *Found in a format the quick search does not try – stored as {value}*, with
  T7's offer.
- Too many: 20 entries is *At least 20 people have this value – check that uLLegPracCSN holds card numbers*.
- *As built (unit 4):* `c:EmptyState` takes an `ObjectIcon`, so the card picture is the new `ObjectIcon.Card` (`card.svg` in
  the areas of the icon set, the font's payment card glyph in the monochrome style); *What was searched* names the attributes
  of the answer shown (`SearchedAttributesText`), not those of the settings of this moment.
- *As built (unit 1):* `CardOwnerSearch.SearchEveryValueAsync(reader, request, progress, token)` runs
  `CardHolderIndex.ReadAsync` (now on an `IDirectoryReader`) for each searched attribute of a supported kind – also one
  whose length range let no form through (`CardSearchState.NoForm`, reported as searched in the thorough result) – with
  progress per attribute (`CardStoredValuesProgress`), looks every number up, drops each index at once, and reads the
  entry of each owner (keyed by objectGUID, at most the size limit, `LimitReached` from that many) with `GetAsync` and
  `ResultAttributes`. `CardOwnerResult` says per attribute how it was searched (`CardSearchedAttribute`: name, kind,
  state, number of terms – the *What was searched* expander), `FormCount`, `LimitReached`, `Thorough` and
  `NothingSearched` (no attribute was searched: then no request reached the DC).
- *As built (unit 3):* the thorough read runs on the session (a `ReadOnlyDirectoryReader`) of the lookup it extends and only
  while that session is still the connection's; its answer replaces the empty state and the outcome of the line's history
  entry (no second entry). A failed thorough read leaves that outcome as the quick search gave it (*No owner*) and its Retry
  runs the thorough read again. The empty state's *No one in {0} has this card in {1}* names only the attributes that were
  searched or that no form of the number fits (`NoForm`, e.g. a 4-byte card and `initials`, 1–6 characters: there is no
  reason to give, and the thorough read, which is offered, reads that attribute too) – never one that is missing from the
  schema (one setting for every domain, question 3: an *Also look in* attribute of another domain) or of a kind no card
  number is searched in; each of those has its attribute note (*{0} is not in the schema of {1} – choose the card attribute
  in Settings*, or the new `CardOwner.AttributeUnsupported`). When no attribute is left to name, the empty state says the
  first of those notes instead. *What was
  searched* says each number as *77 70 59 23 read as hex* (`NumberReadAs` with the words `EncodingHex` / `EncodingDecimal`,
  new keys; Polish *77 70 59 23 odczytany szesnastkowo*, the words being adverbs).

**L8. What a result shows** (one result card per owner, sorted by name):
- the photo: `thumbnailPhoto` read per hit with `GetAsync` **after** the search (as the walk does,
  CardAssignmentViewModel.cs:969–970), at most 5 hits, decoded small in memory; only with *Show photos* (T8); without
  one, the kind icon at 48 px;
- the name (displayName, else cn) at the title size; *Contact* for a contact;
- login and UPN; department · title; company; office; employee ID (unless it is a searched attribute); the canonical
  path;
- **account state** as `c:StatusPill`s from `AccountStatus.Evaluate`: *Enabled* (Ok), *Disabled*, *Locked out*,
  *Expired* (Error) – reusing `Chip.Enabled`, `Chip.Disabled`, `Chip.Locked`, `Chip.Expired`; *Account expires {date}*
  (Attention) within 30 days – the period of the *Expiring in 30 days* chip, and `lists.expiringDays` once the settings
  note builds it (v5-settings.md N5); not `Chip.Expiring`, which is a filter's name, and not *Expires*, which reads like
  password expiry; a contact gets *Contact – no account* (Info); unreadable state *State unknown* (Unknown);
- the card line `uLLegPracCSN = 3283263748 (decimal, reversed)` with the reading words of `Cards.Reading.*`;
- **tones** (`IScanFeedback`, the *Sounds* setting): *Accepted* only for one owner with a usable account whose hit came
  from the number of the reader's input encoding (or from a typed line); *Attention* for several owners, a disabled,
  locked-out or expired owner, or a hit found **only** through the other reading – that result carries the note *Matches
  only if the number is read as {decimal} – check the reader settings* (a desk must not get a confident answer from a
  reinterpretation); *Rejected* for no owner, not a number, or a failure. Each with its flash, as D4;
- the one-sentence summary goes to an assertive live region (*Łucja Żółkiewska – enabled, locked out*).
*As built (unit 4):* without a photo the card shows `CardOwnerResultViewModel.Icon` (the kind with its state, as the tree draws
it); the lines are `IdentityLine` (login · UPN) and `WorkLine` (department · title · company · office), the employee ID with the
attribute's display name. The name is in the program's title style `Ad.Title` (20 px semibold, as the title of the settings
pane), not the 28 px of the walk's person card: a result card shares the name's line with its pills. The summary's live region
is a text block of one pixel without opacity – what it says is shown by the result card, the empty state or the note –
announced by the window, as the walk announces its notes.
*As built (unit 3):* `CardOwnerResultViewModel` – *Enabled* whenever the account is not disabled (also next to *Locked out*,
as the sketch), *Account expires {date}* within `lists.expiringDays` days (30 by default, v5-settings.md N5), *State unknown*
when userAccountControl could not be read. A contact has no usable account, so one contact found plays *Attention* (L8 read
literally). *Accepted* also needs a hit a reading of the line confirms (`CardOwnerResultViewModel.IsCertain`): an entry the DC
returned through a matching rule no reading models (`CardOwnerSearch.ExactReading`, no number) plays *Attention*, like a hit
only through the other reading. Photos are read through the lookup's read-only reader for the first 5 owners, contacts
included. The summary is `CardOwner.Summary` (*{name} – {pills}*, the pill words as they are) in `Announcement`; with no owner
it is the empty state's sentence (*No one in contoso.test has this card in serialNumber*, or why nothing was searched); with
several owners, a rejected line or a failure it is the text of the status or the note. `Announcement` is cleared with the
answer shown when a lookup starts, so the same answer again (the same card a minute later) changes it and is announced
again. The card line is `CardOwner.CardLine` (*{0} = {1} ({2})*) of the match *Stored as* names (T7), else of the first
match; *Copy the card value* copies that match's value.

**L9. Actions** (buttons of each result card act on that card; keyboard shortcuts act on the **selected** result card –
the first one is selected after every lookup, arrow keys move the selection):
- *Open properties* (Alt+Enter) – `Dialogs.ShowPropertiesAsync(dn)`;
- *Show in the tree* – a new scoped `IObjectLocator` (Presentation) with `Request(dn)` and an event: the shell of the
  same connection calls `LocateAsync` (ShellViewModel.cs:324), and the App's main window, subscribed in its code-behind,
  restores and activates itself (`IWindowService` has no such member, WindowService.cs:46–81). Both unsubscribe when
  they close;
- *Copy* ▾ – name, login, DN, the stored card value;
- *Assign a new card…* – opens *Assign cards* for that person (`BatchEditorRequest { Cards = … }`) with a new
  `CardAssignmentRequest.Reissue` that turns *Also people who already have a card* on for that window only (without it
  the walk skips the person, D3); the new card then replaces the old one (D10). **Enabled only when the attribute the
  card was found in is the walk's `Attribute`** – the walk writes only there, so a hit in another attribute would leave
  the lost card valid. Otherwise disabled with *The card was found in {0}; Assign cards writes {1} – the old card would
  stay in {0}*. For a contact: *Cards are assigned to user accounts only*;
- *Use this format for assigning cards* – T7;
- *Look up again*.
After an action that opens another window the ready note says *Paused – this window does not have the keyboard*.
*As built (unit 4):* Alt+Enter is a key binding of the window; Up and Down in the scan box move the selected result card, and
in the list the arrow keys do too (Down on a card selects the next one). The list of result cards is not a list box of one Tab
stop (`KeyboardNavigation.TabNavigation="Continue"`, the default being `Once`): Tab goes through the buttons of every card.
While the settings pane is open the actions of a result card are off in the view model – the pane disables the lookup under
it, but not the key bindings of the window. *Copy* ▾ is a button that opens its menu (*Name*, *Logon name*, *Distinguished
name* of `L.Copy`, *Copy the card value*); its items act on the card of the button. *Assign a new card…* says why it is off in
its tool tip. The main window takes the connection's `IObjectLocator` and, on a request, activates itself (a minimized one
would be restored first – not a case the lookup can cause: it is owned by that main window and hidden while it is minimized);
its shell selects the object. The lookup is an owned window of that main window, so it stays above it: the main window gets
the keyboard, the lookup stays in view.
*As built (unit 3):* the actions are commands of `CardOwnerLookupViewModel` that take a result card (null: the selected one) –
`OpenProperties`, `ShowInTree`, `CopyName`, `CopyLogin`, `CopyDn` (the *Copy* menu reuses `L.Copy`'s words), `CopyCardValue`,
`AssignNewCard`, `UseThisFormat`, `LookUpAgain` (a history entry, or the last line; also the Retry of a failed lookup, bound to
the entry of the line that failed). An action that reads the result (properties, tree, a new card, the thorough read) is on
only while the session the result was found on is still the connection's; Copy and *Use this format* stay. *Look up again*
needs a session and always reads on the current one – it is a new lookup (L13). *Assign a new card…* is off when **any**
match of the person lies in another attribute than the walk's (the old card would stay there; the first such attribute is
named) and for every kind but users and inetOrgPersons (*Cards are assigned to user accounts only*).
`CardAssignmentRequest.Reissue` turns *Also people who already have a card* on in the walk's own copy of the settings; the
walk's *Apply* saves the option only when the operator changed it in that window.

**L10. Several owners.** One result card each, under an attention note: *This card is assigned to 2 people – a card
should have one owner. Check which of them holds it.* No automatic fix: removing a card is a write (question 8).

**L11. History, in memory only.** Newest first, at most 20 entries: time, the number as read (prefix and suffix
removed), *Typed by hand* when typed, the outcome (the name / *2 owners* / *No owner* / *Not a card number* / *Failed*).
A double-click or *Look up again* looks it up again – fresh, never a cached answer. *Clear* empties it; `Dispose` drops
it. Never in the settings, a log, the status log or an export (rule 1).
*As built (unit 4):* a double-click or Enter on a line of the history looks it up again (code-behind of the window: an Enter that
reaches the list is no reader's line end – that one is taken by the window's keyboard behaviour before it).
*As built (unit 3):* `CardOwnerHistoryEntryViewModel` keeps the line as it came (with the prefix and suffix) for *Look up
again*, which reads it with the settings of that moment. The outcome words are new keys: `HistoryOwners` (*Owners: 2* –
no Polish plural noun), `HistoryNotANumber`, `HistoryFailed`; *No owner* is the status text. A lookup that is stopped or
replaced by a newer line adds no entry.

**L12. Status line** (`PageStatusHolder`, V2). Idle: *Looking up cards in uLLegPracCSN (contoso.test)* – rebuilt when
`ISettingsStore.Changed` fires (subscribed by the scoped view model, unsubscribed in `Dispose`). Working: *Looking up
the card…* with Stop. Results: *Owner found* (Ok), *Number of owners found: 2* (Attention), *No owner* (Info), a failure
through `PageStatusText.Failure` with Retry. `PageStatusLog` carries keys and counts only – never a card value, a name
or a DN.
*As built (unit 3):* the page status has no *Info* kind (`PageStatusKind`: Done, Attention, Error), so *No owner* is *Done*,
like *Owner found*; *Number of owners found: n* is *Attention*. A stopped lookup ends without a message. The Retry of a failed
lookup looks up the line that failed (its history entry), never a later one; a rejected line closes a result or failure shown
(L4). Without a session the idle status is `Errors.NotConnected`.

**L13. Session and lifetime.** The window follows its connection's current session (unlike the walk, which pins one
because it builds a plan): each lookup takes `Sessions.Current` at its start. Without a session the results stay
readable, actions that read are disabled, and a new line gives `Cards.PausedSessionEnded`. `Dispose` cancels and drops
results, photos and history.
*As built (unit 3):* `CardOwnerLookupViewModel` is a `WindowViewModelBase` with `UsesSession` false (it does not end with a
session); a change of the session stops a lookup that runs and closes the settings pane when no session is left. The lookups of
one session read through one `ReadOnlyDirectoryReader` of it; when another session takes its place (or none is left) and when
the window closes it is detached, so a desk window open all day keeps no reader – and through it no session – of an earlier
connection (the answer shown keeps its own session only to compare it with the current one, L9).

**L14. Which objects.** `objectCategory=person`: users, inetOrgPersons and contacts; not computers (`serialNumber` there
holds hardware serials, D12). One domain, one DC, no global catalog (rule 4; a custom attribute is seldom in the GC), no
deleted objects. Only values the operator may read can match – the DC treats an unreadable attribute as absent.

## 4. Decisions – card attributes of any kind, formats and settings

**T1. `CardAttributeKind`** (Core, from `AttributeDefinition`): `Text` (Unicode, CaseIgnore, CaseExact, Printable, IA5),
`Digits` (NumericString), `Integer32` (Integer; not Enumeration), `Integer64` (Large Integer), `Bytes` (OctetString; not
ReplicaLink), `Unsupported`. One function decides for the picker, the readings, the candidates and the output rules.
Unit 1 builds `Text` and `Digits`; the others come in unit 5, and only those question 1 needs.
*As built (unit 1):* `CardAttributeKind` has `Unsupported` (first, the default), `Text` and `Digits`;
`CardAttributeKinds.Of(definition)` decides by syntax only (Integer, Large Integer, OctetString and the rest are
`Unsupported` until unit 5). Nothing treats an attribute as read-only by kind (question 2's answer).

**T2. Readings by kind** (`CardValueReadings`, D12).
- *Signed reading (unit 5, with `Integer32`).* A value that is a leading `-` followed by digits only, within Int32,
  reads as its 4-byte two's complement in both orders: `-1011703548` → `C3 B2 A1 04` (`decimal-signed`) and `04 A1 B2
  C3` (`decimal-signed-reversed`). Such a value **loses** the readings it has today (`-` dropped as a separator: hex `10
  11 70 35 48` padded, decimal `1011703548`): no format of the program writes a leading `-`, and those readings name
  another card. Because `CardUidKeyer.KeysOf` (CardUidKeyer.cs:40–59) uses these readings, the planner's *Already holds*
  and the *In use* search (ValueAssignmentPlanner.cs:330) change with it: a stored `-1011703548` now is the card
  `04A1B2C3` / `C3B2A104` and no longer the card `3C4D5EFC`. A `-` anywhere else stays a separator.
- *Binary values (unit 5, only if question 1 says OctetString).* `CardHolder.Values` is a list of strings
  (CardHolderIndex.cs:12) and the keys come from strings (CardUidKeyer.cs:40–59), so bytes need a new record
  `CardStoredValue(string Display, IReadOnlyList<CardReading> Readings)`: `CardHolder.Values` becomes a list of them and
  `CardHolderIndex.Add` keys by `Readings` (a value without readings keeps its text key). `CardStoredValues.Of(entry,
  attribute, kind)` builds them: text through `CardValueReadings.Of(string)`, bytes through `OfBytes(bytes)` – the bytes
  in both orders (`binary`, `binary-reversed`), and, when every byte is printable ASCII, the readings of that text. The
  display of bytes is hex with spaces (`04 A1 B2 C3`).

**T3. Candidates by kind** (L5). *Text* – every form that passes `ValueRules.Validate` for the syntax; *Digits* –
digit-only forms; *Integer32* – one Int32 per number and order (plain decimal, or the signed form when the top bit is
set), sent with `Equal(attribute, long)`; *Integer64* – the decimal forms of 4- and 7-byte numbers; *Bytes* –
`EqualBinary` of the bytes in both orders plus the ASCII bytes of the hex-upper and decimal forms. A value that is not
valid for the syntax is never sent.

**T4. Assigning into each kind** (the walk).
- *Text:* as today. *Digits:* always listed (not only with decimal output); choosing it sets decimal output.
- *Integer32 (unit 5):* a new output encoding **`SignedDecimal`** – *Decimal, signed 32-bit number* / *Dziesiętnie,
  liczba 32-bitowa ze znakiem* – in either byte order, no padding; 4-byte numbers only (*{0} bytes – {1} holds 4-byte
  numbers only*). *Integer64 (unit 5):* decimal, no padding; 4- and 7-byte numbers.
- **Number ranges on every scan.** `CardFormatRules.Fits(definition, uid, output)` also checks rangeLower/rangeUpper of
  a number attribute for each scan (rangeLower=0 rules out a `SignedDecimal` card with the top bit set), with *{0} takes
  numbers from {1} to {2} – this card would be {3}*; Preview's check (PlanValidation.cs:527–536) stays the last word.
  The list entry of a number attribute shows *numbers {lower}–{upper}*, never *up to N characters*.
- *Bytes:* **never in the walk's picker** – a choice that could only leave Preview off is a dead end; the lookup offers
  it (T5). Writing bytes is unit 8 (schema-driven `PipelineValues`, the executor's wire conversion, rollback, the
  PowerShell export), built only if question 1 says OctetString and question 2 says *write*.
- `CardFormatRules` (Core): `Allows(kind, output)`, `Fit(kind, output)` (the nearest allowed format), `Fits(...)`.
  *Apply*, *Use this format*, *Compare with a stored card* and a stored format that no longer fits the attribute go
  through it.
- *As built (unit 1, text kinds):* `Allows` – *Text* every output, *Digits* *Decimal* only (not *As sent*: today's
  picker lists a Numeric String only with decimal output), `Unsupported` none; `Fit` – the output itself when allowed,
  for *Digits* the same output as *Decimal* (byte order and padding kept), else null; `Fits(definition, uid, output)`
  and `Fits(definition, uid, sentText, output)` (for *As sent*) answer a `CardFormatFit` (`KindNotAllowed`,
  `NotFormatted` – over the fixed width or no UID –, `InvalidValue` with the `ValueRuleResult`), no value in it. The
  Presentation callers come with units 2 and 3.
- `SignedDecimal` is appended to `CardOutputEncoding`; 0.17.0 reads it as the default `HexUpper`
  (`TolerantEnumJsonConverter`, CardAssignmentSettings.cs:33–34) and does not offer an Integer attribute, so it falls
  back to `serialNumber` (CardAssignmentViewModel.cs:1187–1198). The release notes say so (section 10).
- *As built (unit 2, text kinds):* the walk's formats go through `CardFormatRules`. In the pane, choosing an attribute sets
  `Fit(kind, output)` (a Numeric String: decimal, byte order and padding kept); an output the draft attribute's kind does
  not take is the pane's error *{0} takes digits only – choose the decimal format* (`Cards.OutputDigitsOnly`, a string the
  note did not list), so *Apply* is refused – the list no longer changes with the output. At opening, a stored output the
  attribute's kind does not take (hex for a Numeric String: a hand-edited file, or another walk window whose input offer
  or check scan saves its own format after a third window applied a Numeric String attribute) is read as `Fit` in the
  walk's own copy, which then differs from the confirmed one: the walk starts with a check scan. The check scan takes the
  kind of the walk's attribute: its readings and *Compare with a stored card* (`CardCheckScanViewModel.Reproducing(…,
  kind)`, *As sent* included) offer only the outputs `Allows` – the T7 step left to this unit.

**T5. The attribute picker** (D9 revisited) – **one** builder, `CardAttributeChoices.Build(schema, localizer, purpose)`,
for the card attribute and for *Also look in* (both in the same `CardSettingsView`, section 5):
- *Static chains:* for *Assign* the attributes allowed on `user` **and** `inetOrgPerson` (as today); for *Lookup* those
  allowed on `user`, `inetOrgPerson` **or** `contact`.
- *Groups:* *Suggested* (D9); **Name suggests a card** – taken from the **whole schema**: LDAP names containing `csn`,
  `card`, `karta`, `kart`, `rfid`, `badge`, `mifare`, `legit` (not `uid`) – where `uLLegPracCSN` lands even when only a
  dynamic auxiliary class allows it; then *Other attributes* (the existing `Cards.GroupOther` renamed, today *Other text
  attributes*). An entry outside the static chains says *only on accounts whose classes allow it*.
- *Kinds:* *Assign* – Text, Digits, and Integer32/Integer64 once unit 5 builds them; writable. *Lookup* – every built
  kind (Bytes too once built), writable or not. Secret and confidential attributes stay out of both
  (`SecretAttributes.IsSecret`, as today).
- *Entry text:* the LDAP name **once** when there is no display name (no more `uLLegPracCSN (uLLegPracCSN)`), the kind
  word (*text*, *digits*, *number (32-bit)*, *number (64-bit)*, *binary data*), single/multi, then the length (text) or
  the range (numbers). No schema description: reading `adminDescription` (SchemaLoader,
  src/AdMng.Directory/SchemaLoader.cs:18, :43–47) is not worth a schema-loader change.
- *An attribute outside the walk's static chains* (S2 of the review): the walk does not build its list from the people.
  It keeps a remembered attribute that exists in the schema and fits *Assign* **provisionally**, reads it with the
  people as today (`ApplyPeople`), and then lets each person's `objectClass` decide
  (`ISchemaCatalog.GetAllowedAttributes` of its classes, SchemaModel.cs:170): a person whose classes do not allow it
  becomes *Skipped* with *The classes of this account do not allow {0}*.
- *As built (unit 2):* `CardAttributeChoices.Build(schema, localizer, purpose, keep)` with `CardAttributePurpose` (`Assign`,
  `Lookup`) and `CardAttributeGroup` (`Suggested`, `NameSuggestsCard`, `Other`); the words are `CardAttributeChoices.CardWords`
  (case ignored) and `CardAttributeChoice` carries `Kind`, `Group` and `InClassChains`. Both purposes keep the other
  exclusions of D9 (binary, linked, naming attributes, the identities `sAMAccountName`, `userPrincipalName`, `mail`,
  `proxyAddresses`, `displayName`, `description`); *Lookup* drops only the system-only part of the writable rule – a
  constructed attribute (`canonicalName`) stays out, since a DC matches none in a search filter. *Name suggests a card*
  and *Other attributes* are each sorted by display name. `keep` lists a remembered attribute that exists and fits
  although outside the chains and the words (in *Other attributes*, with the note) – that is how the walk keeps its
  attribute provisionally, so the remembered attribute is always in the picker when it exists and fits (an attribute
  outside the chains with no card word is listed only then). Only an attribute outside the static chains of users and
  inetOrgPersons (`CardAttributeChoices.InClassChains`) is judged per person: in `ApplyPeople` each person's
  `objectClass` values go through `GetAllowedAttributes`, and a person whose classes do not allow it is
  `CardPersonRowViewModel.IsNotAllowed` – *Skipped*, never current, not planned, not counted as scanned; a later read of
  another attribute takes the person back. Such a person keeps a scan made before the *Apply*: while *Skipped* the card
  is neither counted nor written, and it waits for an attribute their classes allow; a person not found by a later read
  is only *Not found*. The *may not write* note of D9 (assignment note) reads `allowedAttributesEffective` of the first
  person found, which a DC computes from that person's own classes: it is said only when those classes allow the walk's
  (or the draft's) attribute, naming that person – for another one the classes decide and the preview checks the
  rights. `CardAttributeChoices.None(localizer)` is the *None* entry of *Also look in*.

**T6. No silent fallback.** When the remembered walk attribute cannot be used, the walk says so in an attention note:
*uLLegPracCSN cannot be used here: {reason}. serialNumber is used instead – choose another attribute in Settings.*
Reasons: *it is not in the schema of {domain}*; *it holds binary data*; *it is secret or confidential*; *a card number
cannot be written to it*. The lookup never falls back: searching `serialNumber` when the operator meant `uLLegPracCSN`
would answer *No owner* wrongly; it shows *{0} is not in the schema of {1} – choose the card attribute in Settings* and
⚙.
*As built (unit 1, the lookup's side):* `CardOwnerSearch` reports such an attribute as `CardSearchState.NotInSchema` (an
unsupported kind as `Unsupported`, no form fitting its length as `NoForm`) and searches only the others; when none is
left it asks the DC nothing (`CardOwnerResult.NothingSearched`).
*As built (unit 2, the walk's side):* `CardAttributeChoices.AssignProblem(schema, name)` gives the reason, checked in the
order not in the schema, secret or confidential, binary, cannot be written (read-only, linked, naming, an identity, a kind
no card number is written in). The walk's `AttributeWarning` carries the note (`Cards.AttributeFallback` with the
`Cards.Fallback…` reason, the domain from the session's `DomainDnsName`), is said again in a new UI language and goes with
the next *Apply*; the setting keeps the remembered name until an *Apply* saves another. Without a session nothing is
judged: the remembered name stays, with no note. `CardWalkView` shows it as an `Ad.Note.Attention` at the top of the walk
column (`AttributeWarningNote`) – the one App change of unit 2, so the note is not invisible until unit 4.

**T7. Learning the format from a hit.** `CardFormatMatcher.Reproducing(uid, stored, kind, widths)` (Core) is the search
part of `CardCheckScanViewModel.Reproducing` (CardCheckScanViewModel.cs:340–373, `AllOutputs` :376–395), moved out of
Presentation and called by the check scan too; the naming (`Name`, :398, built with `ILocalizer`) stays in Presentation.
A hit says *Stored as decimal, reversed, 10 digits*. *Use this format for assigning cards* is offered only when the
hit's attribute is the walk's `Attribute` (the format of another attribute says nothing about it), the result differs
from the card settings and `CardFormatRules` allows it. What it saves depends on how the line came:
- **Scanned, and the matched number is of the reader's configured input encoding** → the output **and** the confirmed
  copy of D6 (the input is unchanged, so this read confirms it).
- **Typed** → the output only, never the confirmed copy, with the note *This number was typed – the next card walk
  starts with a check scan to confirm the reader*. (Example: the owner types `3283263748`, printed on the card. That is
  the decimal of `C3B2A104`; the reader, set to hex, sends `04A1B2C3`. Saving "decimal, as read" with the confirmed copy
  would make the next walk write `77705923` with no check scan – `NeedsCheck`, CardAssignmentSettings.cs:177, would be
  false.)
- **Scanned, matched only through the other encoding** → not offered; the result carries L8's *Matches only if the
  number is read as …* note.
D6's *Compare with a stored card* stays, through `CardFormatMatcher` for every kind.
*As built (unit 1):* `CardFormatMatcher.Reproducing(uid, stored, kind, widths)` returns `CardFormatMatch` (output format
and the value it writes; `ToString` names the format only) for every output `CardFormatRules.Allows` for the kind, in
the order of the old `AllOutputs`; `CardFormatMatcher.WidthsOf(stored)` gives the fixed widths (the stored lengths
1–64). `CardCheckScanViewModel.Reproducing` keeps the input readings, *As sent* and the names and passes
`CardAttributeKind.Text`, so *Compare with a stored card* offers what it offered before; the kind of the walk's
attribute is applied when unit 2 sends the walk's formats through `CardFormatRules`.
*As built (unit 3):* a hit keeps every match whose number some output writes exactly as stored, with **all** those outputs
(in `Reproducing`'s order; the kind of the match's attribute decides which count), the numbers of the encoding the walk
would read the line with first – the reader's input encoding for a scan, `TypedEncoding` for a typed line (a typed
`12345678` stored as such is the decimal `00 BC 61 4E` before it is the hex `12 34 56 78`). *Use this format* learns from
the matches in the walk's attribute whose line was typed or whose number came from the reader's encoding, and is offered
only when **none** of the outputs that write their stored value is the settings' own (the width compared only with the
fixed padding): `3283263748` is written alike without leading zeros, with full width and with a fixed width of 10, so
settings with full width are never moved to *without leading zeros*, which would drop the zeros of every shorter card, and
an all-digit hex value never moves lower case to upper case. It saves the first output of the first such match. *Stored as
{0}* names the output alone (`CardCheckScanViewModel.OutputName`, *Decimal, Reversed, without leading zeros*): the settings'
own when it is among those outputs, else that first output (with no such match, the same over every match). The button
writes the output fields; the confirmed copy only for a scan whose number came from the reader's encoding while the settings still have
the reader input that scan was read with (encoding, prefix, suffix, *Accept other lengths*, *End lines after a pause*);
after a typed line the window says `CardOwner.TypedNotConfirmed`, after a scan whose input another window changed since the new
`CardOwner.ReaderChangedNotConfirmed` (*The reader settings changed after this lookup – the next card walk starts with a check
scan to confirm the reader*). Under *As sent* it is not offered for a scan whose text is the stored value as it stands – *As
sent* already writes it.

**T8. Settings** (`CardAssignmentSettings`, D16), two additions:
- `LookupAttributes` – *Also look in*: at most two more attributes *Find card owner* searches besides the walk's
  `Attribute`, empty by default. Normalized like `Attribute` (name rules, length, duplicates and the walk's attribute
  dropped). The walk's `Attribute` stays the **only** write target, so the owner can look cards up in `uLLegPracCSN`
  without making AD Manager write it (question 2) – and a hit there never offers a write into another attribute (L9).
  This is the settings note's "one attribute" rule (v5-settings.md D14).
- `ShowPhotos` – true.
Both are copied by the walk's `Snapshot` (CardAssignmentViewModel.cs:1205–1215) and listed by
`CardAssignmentSettingsTests`. Still never a scan, a number, a name, a DN or a result. Per-domain card settings are
question 3.
*As built (unit 2):* `LookupAttributes` is a `List<string>` (`lookupAttributes` in the file) and `ShowPhotos` a `bool`;
`Normalize` keeps at most `MaxLookupAttributes` (2) trimmed LDAP names, drops repeats and the card attribute (after the
card attribute itself was repaired), and reads a file of 0.17.0 as the defaults. `ToString` counts the lookup attributes.

## 5. Settings: where the card settings are changed

The settings page shows a summary of the card settings and the *Show photos* and *Sounds* switches; it does not host the
walk's editor (v5-settings.md D14 says why: the editor is driven by a window with a reader, and a format changed without
one only forces the next check scan). The attribute and the format are changed where the reader is. So the lookup's ⚙
opens the **walk's own `CardSettingsView`** as a pane in the lookup window, over a `CardSettingsDraftViewModel` that the
lookup drives (`CardOwnerLookupViewModel.Settings.cs`: the choices of T5 from the window's session, the attribute notes,
the example and the error, *Apply* saves through `ISettingsStore.UpdateAsync`; the live preview shows the last line read
before the pane opened). One view and one picker for both windows – no pane of the lookup's own design, no *Type the
attribute name* box, no list of every schema attribute. While the pane is open the lookup takes no lines (L3). A format
changed here makes the next walk start with a check scan (`NeedsCheck`, CardAssignmentSettings.cs:177), as in the walk.

The view gets one new section, shown in both windows:

| Section (EN / PL) | One line (EN / PL) | Holds |
|---|---|---|
| Find card owner / Wyszukiwanie właściciela karty | The card attribute above is always searched; add up to two more / Atrybut karty powyżej jest przeszukiwany zawsze; można dodać jeszcze dwa | *Also look in* (`LookupAttributes`, two pickers of T5 with purpose *Lookup*, each with *None*); *Show photos* (`ShowPhotos`) |

The icon `card.svg` (`docs/assets/icons/areas/`, generated into `Icon.Card` by `tools/icon/build-icon-set.py`) is drawn
in **this note's unit 4** (the window, its menu entry and *Assign cards…* need it); v5-settings.md D3 lets its own unit
draw it instead if the settings page is built first – one drawing either way.

*As built (unit 2):* `CardSettingsDraftViewModel` takes a builder `(purpose, keep) => choices` instead of the list of the
output; its section has `LookupChoices` (*None* first, then `Build(…, Lookup, remembered)`), `LookupAttribute1`,
`LookupAttribute2`, `ShowPhotos` and `LookupAttributes()` (the names *Apply* saves). A remembered *Also look in* name the
list lacks (one setting for every domain, question 3: another domain's attribute) stays by its name – the picker shows no
entry, and a null selection from the list is not taken as a choice – until the operator picks an entry, so *Apply* never
drops it silently. The walk's *Apply* saves both and its `Snapshot` copies them. The section of the view is unit 4.

*As built (unit 4):* the section of `CardSettingsView` follows *Also people who already have a card*, in both windows: its title
and hint, *Also look in* as two pickers side by side (the same entry template as the card attribute's) and *Show photos*. The
lookup window holds the view over its content in the walk's overlay, with *Apply*, *Cancel*, the pane's error and Escape.
*As built (unit 3):* `CardOwnerLookupViewModel.Settings.cs` – ⚙ is `OpenSettings` (only with a session: the choices come from its
schema); the draft starts from the saved settings and the remembered `Attribute`; *Apply* (`ApplySettings`) saves every
choice of the draft to the shared settings; `CancelSettings` drops it. The pane's error is the walk's
`Cards.OutputDigitsOnly`; its notes are the HR-number note only (the lookup reads no people, so there is no *may not write*
note); *Apply* says just *Apply* (no scanned cards); the live preview shows the last line read that was not dropped (a line of
separators only is not one, L3), and its value is checked against the draft's attribute (`CardFormatRules.Fits`).

*As built (settings, unit 4 of v5-settings.md):* by the owner's decision (v5-settings.md D14) the settings page also
chooses the card attribute and *Also look in*, with this note's pickers (`CardSettingsDraftViewModel` over
`CardAttributeChoices.Build` of the settings window's schema, disabled without a session); only the reader's formats
stay where a reader is. A change of the card attribute there - or by a restore, a reset or an import - drops the
confirmed copy, so the next walk starts with a check scan. The two *Also look in* pickers are named *Also look in – first
attribute* and *Also look in – second attribute* for a screen reader, here and in `CardSettingsView`.

## 6. Rules 1–6

1. **Nothing on disk.** Query numbers, candidates, results, photos, the history and a thorough read's index live in the
   view model only and are dropped with it. The settings get choices only (T8). Logs and the status log get keys and
   counts. Records that carry card values or results override `ToString()` with counts: `CardLookupQuery`,
   `CardOwnerHit`, `CardOwnerResult`, `CardStoredValue`.
2. **No passwords.** Nothing new; the guard never reads a `PasswordBox` (L3).
3. **Escaping.** Every term through `LdapFilter`; a number or byte is never concatenated into a filter (L5, T3).
4. **One DC.** Each lookup on one session; no GC, no second DC.
5. **Writes.** The lookup writes nothing. *Assign a new card…* leads to the walk's plan (D13), *Use this format* to a
   setting. No new write path.
6. **UI never blocks.** The search, the photos and the thorough read are async with a token and Stop; parsing,
   candidates and the in-memory check are pure and take microseconds.

## 7. Strings (EN / PL)

New keys in `L.CardOwner` (`Strings.resx` / `Strings.pl.resx`); state pills reuse `Chip.*`, pauses and strays `Cards.*`,
the typed marker `Cards.Marker.TypedByHand`. Counts avoid Polish plural nouns where the number varies, as `L.Cards`
does.
*As built (unit 2):* the texts of the picker and the walk are in `L.Cards`, beside the picker's other words:
`GroupNameSuggestsCard`, `OnlySomeAccounts`, the kind words `Cards.Kind.Text` / `Cards.Kind.Digits` (a family of
`CardWalkText.KindKey`), `AttributeFallback` with `FallbackNotInSchema`, `FallbackBinary`, `FallbackSecret`,
`FallbackNotWritable`, `ClassesDoNotAllow` and `OutputDigitsOnly` (T4 as built); `Cards.GroupOther` now reads *Other
attributes* / *Inne atrybuty*. `L.CardOwner` starts with the settings section: `SettingsSection`, `SettingsSectionHint`,
`AlsoLookIn`, `None`, `ShowPhotos`; unit 3 adds the window's keys.
*As built (unit 3):* the table's keys, plus `TooLong`, `NumberReadAs`, `EncodingHex`, `EncodingDecimal`, `AttributeUnsupported`,
`CardLine`, `Summary`, `HistoryOwners`, `HistoryNotANumber`, `HistoryFailed` and `ReaderChangedNotConfirmed` (*The reader settings
changed after this lookup – the next card walk starts with a check scan to confirm the reader* / *Ustawienia czytnika zmieniły
się po tym wyszukiwaniu – następne przypisywanie kart zacznie się od skanu kontrolnego, który potwierdzi czytnik*); the Polish
`EncodingHex` / `EncodingDecimal` are the adverbs *szesnastkowo* / *dziesiętnie*, so *Other reading* reads *…jest odczytany
dziesiętnie…*. The pauses, stray scans and the missing line end reuse `L.Cards`, *Clear* `L.Common.Clear`, the *Copy* items
`L.Copy`.

| Purpose | English | Polish |
|---|---|---|
| Command | Find card owner… | Znajdź właściciela karty… |
| Window title | Find card owner | Wyszukiwanie właściciela karty |
| Scan box label | Card number | Numer karty |
| Scan box hint | Scan a card, or type the number printed on it and press Enter | Zeskanuj kartę albo wpisz wydrukowany na niej numer i naciśnij Enter |
| Action button | Find | Szukaj |
| Ready note | Ready – scan a card | Gotowy – zeskanuj kartę |
| Guard note (tool tip, guide) | While this window is open, very fast typing ending with Enter in other windows of the program is stopped | Gdy to okno jest otwarte, bardzo szybkie wpisywanie zakończone klawiszem Enter w innych oknach programu jest zatrzymywane |
| Searched in | Attributes searched: {0} | Przeszukiwane atrybuty: {0} |
| Idle status, one attribute | Looking up cards in {0} ({1}) | Karty są wyszukiwane w atrybucie {0} (domena {1}) |
| Idle status, several | Looking up cards in {0} ({1}) | Karty są wyszukiwane w atrybutach: {0} (domena {1}) |
| Working | Looking up the card… | Wyszukiwanie karty… |
| One owner | Owner found | Znaleziono właściciela |
| Several | Number of owners found: {0} | Liczba znalezionych właścicieli: {0} |
| None | No owner | Brak właściciela |
| Failure | The card could not be looked up | Nie udało się wyszukać karty |
| Not a number | This is not a card number – it has characters other than digits, A–F and separators | To nie jest numer karty – zawiera znaki inne niż cyfry, A–F i separatory |
| Empty state, one attribute | No one in {0} has this card in {1} | Nikt w domenie {0} nie ma tej karty w atrybucie {1} |
| Empty state, several | No one in {0} has this card in {1} | Nikt w domenie {0} nie ma tej karty w atrybutach: {1} |
| Nothing searched (unit 5) | {0} holds 32-bit numbers – a 7-byte card cannot be stored there | Atrybut {0} przechowuje liczby 32-bitowe – nie zmieści karty 7-bajtowej |
| Empty state action | Search every stored value | Przeszukaj wszystkie zapisane wartości |
| Thorough read | Reading the stored cards ({0}) – {1:N0} read | Odczytywanie zapisanych kart ({0}) – odczytano {1:N0} |
| Found by thorough read | Found in a format the quick search does not try – stored as {0} | Karta została znaleziona w formacie, którego szybkie wyszukiwanie nie sprawdza – zapisano ją jako {0} |
| Expander | What was searched | Co zostało sprawdzone |
| Searched forms | {0} forms: hex with and without separators, upper and lower case, decimal with and without leading zeros, each in both byte orders | Sprawdzone formy zapisu: {0} – szesnastkowo z separatorami i bez, wielkimi i małymi literami, dziesiętnie z zerami wiodącymi i bez, każda w obu kolejnościach bajtów |
| Too many | At least {0} people have this value – check that {1} holds card numbers | Tę wartość ma co najmniej {0} osób – sprawdź, czy atrybut {1} zawiera numery kart |
| Several owners | This card is assigned to {0} people – a card should have one owner. Check which of them holds it | Ta karta jest przypisana do kilku osób (liczba: {0}) – karta powinna mieć jednego właściciela. Sprawdź, kto ją ma |
| Stored as | Stored as {0} | Zapisano jako {0} |
| Other reading | Matches only if the number is read as {0} – check the reader settings | Pasuje tylko, jeśli numer jest odczytany {0} – sprawdź ustawienia czytnika |
| Use the format | Use this format for assigning cards | Użyj tego formatu przy przypisywaniu kart |
| Typed, not confirmed | This number was typed – the next card walk starts with a check scan to confirm the reader | Ten numer został wpisany ręcznie – następne przypisywanie kart zacznie się od skanu kontrolnego, który potwierdzi czytnik |
| Reissue disabled | The card was found in {0}; Assign cards writes {1} – the old card would stay in {0} | Karta została znaleziona w atrybucie {0}; przypisywanie kart zapisuje atrybut {1} – stara karta zostałaby w {0} |
| Contact cannot get a card | Cards are assigned to user accounts only | Karty przypisuje się tylko kontom użytkowników |
| Contact pill | Contact – no account | Kontakt – bez konta |
| Expiring pill | Account expires {0} | Konto wygasa {0} |
| Unknown pill | State unknown | Stan nieznany |
| Actions | Open properties · Show in the tree · Copy · Copy the card value · Assign a new card… · Look up again | Otwórz właściwości · Pokaż w drzewie · Kopiuj · Kopiuj wartość karty · Przypisz nową kartę… · Wyszukaj ponownie |
| History | Recent lookups (this window only) · Clear | Ostatnie wyszukiwania (tylko w tym oknie) · Wyczyść |
| Attribute missing | {0} is not in the schema of {1} – choose the card attribute in Settings | Atrybutu {0} nie ma w schemacie domeny {1} – wybierz atrybut karty w ustawieniach |
| Settings section | Find card owner – The card attribute above is always searched; add up to two more | Wyszukiwanie właściciela karty – Atrybut karty powyżej jest przeszukiwany zawsze; można dodać jeszcze dwa |
| Settings fields | Also look in · None · Show photos | Szukaj także w · Brak · Pokazuj zdjęcia |
| Picker groups | Name suggests a card · Other attributes (renames `Cards.GroupOther`) | Nazwa wskazuje na kartę · Inne atrybuty |
| Picker note | only on accounts whose classes allow it | tylko na kontach, których klasy go dopuszczają |
| Skipped person | The classes of this account do not allow {0} | Klasy tego konta nie dopuszczają atrybutu {0} |
| Fallback note | {0} cannot be used here: {1}. {2} is used instead – choose another attribute in Settings | Nie można tu użyć atrybutu {0}: {1}. Zamiast niego używany jest atrybut {2} – wybierz inny atrybut w ustawieniach |
| Fallback reasons | it is not in the schema of {0} · it holds binary data · it is secret or confidential · a card number cannot be written to it | nie ma go w schemacie domeny {0} · przechowuje dane binarne · jest tajny lub poufny · nie można w nim zapisać numeru karty |
| Kind words | text · digits · number (32-bit) · number (64-bit) · binary data | tekst · cyfry · liczba (32 bity) · liczba (64 bity) · dane binarne |
| Number range (unit 5) | numbers {0}–{1} · numbers from {0} · numbers up to {0} | liczby {0}–{1} · liczby od {0} · liczby do {0} |
| Range reject (unit 5) | {0} takes numbers from {1} to {2} – this card would be {3} | Atrybut {0} przyjmuje liczby od {1} do {2} – ta karta dałaby {3} |
| New output (unit 5) | Decimal, signed 32-bit number | Dziesiętnie, liczba 32-bitowa ze znakiem |
| Length reject (unit 5) | {0} bytes – {1} holds 4-byte numbers only | Liczba bajtów: {0} – atrybut {1} przyjmuje tylko numery 4-bajtowe |
| Readings (unit 5) | decimal, signed · decimal, signed, reversed · binary · binary, reversed | dziesiętnie ze znakiem · dziesiętnie ze znakiem, odwrócona kolejność bajtów · binarnie · binarnie, odwrócona kolejność bajtów |

## 8. Tests

- **Core (Linux, unit 1).** `CardLookupQueryTests` (prefix present or not, the hex and decimal readings of a digits-only
  line, letters rejected, separators); `CardLookupCandidatesTests` (counts per kind, both cases, no candidate invalid
  for its syntax, every filter through `LdapFilter`); `CardOwnerSearchTests` on `FakeDirectorySession` with Polish names
  (one owner, two owners, none, a contact, `SizeLimit`, a **CaseExact** attribute holding lower-case hex – the fake
  compares Printable and IA5 case-insensitively, FakeDirectorySession.cs:1063 – the thorough read finding a fixed width
  the quick search lacks, Stop); `CardFormatMatcherTests` (the moved tests of `Reproducing`); `CardFormatRulesTests`.
  `FakeSchema` gets custom card attributes on an auxiliary class (text kinds in unit 1, the other kinds in unit 5).
- **Core (unit 5).** `CardAttributeKindTests` (every syntax; Enumeration and ReplicaLink excluded);
  `CardValueReadingsTests` (signed both orders: `-1011703548` → `C3B2A104` / `04A1B2C3`; `-` inside a value still a
  separator; bytes and ASCII-in-bytes); **planner and keyer regressions** – `ValueAssignmentPlanner` *Already holds* for
  a stored `-1011703548` and a scan of `04A1B2C3` written as hex, *In use* across two people, and a stored `-1011703548`
  no longer matching the card `3C4D5EFC`; `CardFormatRulesTests` (numeric range: rangeLower=0 rejects a top-bit card in
  `SignedDecimal`; a 7-byte card in an Integer32 attribute).
- **Presentation (Linux).**
  - `CardOwnerLookupViewModelTests`: one owner with its reading, tone and pills; several owners with the attention note;
    none with the empty state and the thorough read; not a number; latest wins (`HeldDirectoryCall`); a repeated read
    dropped; a typed line; session ended; history (20, Clear, re-lookup is fresh); *Show photos* off reads no photo;
    *Show in the tree* reaches `IObjectLocator`; a contact; nothing in the settings file or the status log
    (`StatusRecorder`); `ToString` of every record.
  - **Assign a new card…** enabled for a hit in the walk's attribute (asks for a `Reissue` request) and **disabled**
    with the reason for a hit in an *Also look in* attribute.
  - **The confirm rule of T7:** a scanned line matched in the reader's encoding saves output and confirmed copy; a typed
    line saves the output only and `NeedsCheck` stays true (the `3283263748` example); a match only through the other
    encoding offers nothing and plays *Attention*.
  - **Settings change while open:** another window's update of `CardAssignment` (attribute, prefix, scan gap) is used by
    the next lookup and rebuilds the idle status line.
  - **The settings pane:** ⚙ opens it with the saved values; *Apply* saves the attribute, the format, `LookupAttributes`
    and `ShowPhotos`; a changed format leaves `NeedsCheck` true; a line while it is open is not looked up.
  - **Alt+Enter with two result cards** opens the selected one (the first after the lookup; the second after a Down).
  - Walk: the picker (purposes, groups, the name once, a number entry shows a range and not a length), the T6 note, an
    attribute outside the static chains read provisionally with a *Skipped* person, `LookupAttributes`/`ShowPhotos` in
    `CardAssignmentSettingsTests` and the snapshot.
  - Shell: the command (enabled when connected, palette by "kart" and "card", Ctrl+Shift+K). `ConnectionLifetimes` gets
    `IObjectLocator` only – the window view model comes from the factory.
- **Windows CI (`ADMNG_UI_TESTS=1`).** `CardOwnerWindowTests`: the command opens the window with the focus in the scan
  box; a reader line (`SimulatedKeyboard`) with the focus on a result button looks up and presses nothing; an isolated
  Space still presses; result card, pills, empty state and history render in light, dark and High Contrast with no
  binding error; the live region is raised; *Show in the tree* brings the main window to the front. **Guard side
  effect:** with only the lookup open, a run of 8 characters at 10 ms and Enter into a `PasswordBox` of another window
  is stopped and the lookup reports it. `CardScanInputTests` against `ICardScanTarget` with a walk and a lookup both
  open (each takes its own lines; a stray goes to the one activated last). `XamlSourceTests` (the window carries
  `b:CardScanInput.Target`, one status line, no plain access keys), `HostTests`, `SmokeTest` (the window with a result
  and an empty state).
- **Lab** – unit 1 and unit 5.

## 9. Units

Each unit ends with 0 warnings, green tests and `tools/release/release.sh check`. Sizes: S < 1 day, M 1–2 days, L 3–4
days of agent work.

1. **Core lookup for text attributes, and the lab (M).** `Cards/CardAttributeKind.cs` (Text, Digits, Unsupported),
   `CardLookupQuery`, `CardLookupCandidates` (text forms), `CardOwnerSearch` (search, verification, thorough read),
   `CardFormatMatcher` (search part moved), `CardFormatRules` (text kinds), `FakeSchema` text card attributes. If
   question 1 is answered by then and names another kind, that kind's T2/T3 part joins this unit. **Lab:**
   `tools/testlab/card-schema.ldf` + `tools/testlab/add-card-schema.sh` (lab only, idempotent) add an auxiliary class
   `admngTestCardHolder` with `admngTestCsnText` (2.5.5.12) and `admngTestCsnPrintable` (2.5.5.5/19), attached to
   `user`, through `samba-tool domain schemaupgrade --ldf-file`. The schema change alters `user` for every later suite,
   so in CI it runs **after** the existing lab suites (a last step of the lab job) or in its own job; the unit records
   whether a running `samba` picks the change up without a restart. *Lab tests* `CardOwnerLookupLabTests`: values
   written raw (lower-case hex with dashes, a padded decimal) are found by the quick search; the thorough read finds a
   width the quick search lacks; Samba's case matching per syntax and `IsIndexed` recorded; the lookup time with
   `LAB_BULK_USERS=20000` recorded (not asserted). Nothing user-visible.
   *As built (unit 1):* Core files as listed plus `CardOwnerSearch.cs` holding the request, result, hit and match
   records (`ToString` with counts, rule 1); `CardHolderIndex.ReadAsync` takes an `IDirectoryReader` and
   `CardHolderIndex.NameOf` is shared. `FakeSchema.Create(cardAttributes: true)` adds the auxiliary class
   `admngTestCardHolder` in `user`'s `auxiliaryClass` list with `admngTestCsnText` (Unicode), `admngTestCsnPrintable`
   (Printable, multi-valued) – as in the lab – and, fake only, `admngTestCsnCaseExact`, `admngTestCsnIa5`,
   `admngTestCsnDigits` and `uLLegPracCSN` (Unicode String, 1..32: the most common syntax of a custom attribute, until
   question 1 says otherwise); opt-in, so no list other tests pin changes. Tests: `CardAttributeKindTests`,
   `CardLookupQueryTests`, `CardLookupCandidatesTests`, `CardOwnerSearchTests` (on the fake through a
   `ReadOnlyDirectoryReader`, plus a scripted reader for the reading *exact*), `CardFormatMatcherTests`,
   `CardFormatRulesTests`, `CardSchemaFakeTests`; the check scan's own tests guard the move. **Lab:** `card-schema.ldf`
   keeps its comments in the first record (samba-tool applies the records between blank lines one by one, and a record
   of comments alone fails to parse) and runs `schemaUpdateNow` after the attributes, the class and the change of
   `user`; `add-card-schema.sh` runs as root on the DC, is idempotent (a lab with only part of the change is refused)
   and checks that the running DC serves the class – every one of 12 fresh connections lists the new attributes in an
   existing user's `allowedAttributes` – before it ends. **A running `samba` (4.19) picks the change up without a
   restart** (served after 0–1 s); the script restarts it only after `LAB_SCHEMA_WAIT` (180 s) without the new schema.
   Samba reindexes its whole database on a schema change: 1–2 s on the default lab, about 25 s on a lab with
   `LAB_BULK_USERS=20000`, and more than 9 minutes (stopped) on a developer lab of 1.6 GB that weeks of test runs had
   filled with deleted objects. **CI:** therefore the schema step is a job of its own (`card-lookup-lab`: a fresh lab,
   `add-card-schema.sh`, then only `CardOwnerLookupLabTests` with `ADMNG_TEST_CARD_SCHEMA=required`, so a missing schema
   fails there; elsewhere the class skips) – the lab of the other suites never gets the schema, and the reindex stays
   short. Recorded by the lab tests: Samba matches Unicode String case-insensitively and Printable String case-exactly
   (the lookup sends both cases); neither attribute is indexed; a read-only account (`odczyt.test`) finds the owner; a
   contact is found through `serialNumber`. Lookup time on the lab with `LAB_BULK_USERS=20000` (20 444 persons, three
   unindexed attributes, 66–69 terms): quick search 680–720 ms, thorough read 820–930 ms (three runs, Samba 4.19 – the 1
   s target stays a pilot measurement against AD, A20).
2. **Presentation: settings and the picker (M).** T5 (one builder, purposes, groups, the name once), T6, the walk's
   provisional attribute (T5, last bullet), T8 (`LookupAttributes`, `ShowPhotos`, snapshot), the *Find card owner*
   section of `CardSettingsDraftViewModel` (and of `CardSettingsView` in unit 4), strings. *Tests:* the walk and
   settings tests of section 8. `NEXT.md`: the picker bullet.
   *As built (unit 2):* Presentation as in T4, T5, T6, T8 and section 5 as built; the App gets only the walk's attention
   note (T6). `FakeSchema.Create(cardAttributes: true)` also adds, fake only, `admngTestCsnReadOnly` (system-only) and
   `admngTestCsnSecret` (confidential) on `admngTestCardHolder`, and the auxiliary class `admngTestBadgeHolder` that no
   class lists – a person gets it as an `objectClass` value of its own – with `admngTestBadgeNumber` (a card word) and
   `admngTestStaffCode` (none); `CardWalkHarness` and `B2Harness` take `cardAttributes`. Tests: `CardAttributeChoicesTests`
   (purposes, groups, the name once and the kind word in both languages, the note outside the chains, contacts for
   *Lookup*, no constructed attribute in *Lookup*, `keep`, `AssignProblem`, *None*), `CardWalkAttributeTests` (the four
   T6 reasons and their Polish text, no note for a usable attribute or without a session, the provisional attribute with
   *Skipped* people and the attribute that takes them back, a kept attribute without a card word, the *may not write*
   note only where the first person's classes allow the attribute – walk and pane –, a scan kept by an *Apply* of an
   attribute the classes do not allow, a Numeric String with every output, a stored hex output for it – also one saved by
   another window –, the check scan's and *Compare*'s outputs by kind, the pane's *Find card owner* section, *Apply* of
   `LookupAttributes` and `ShowPhotos` without a check scan, a remembered name the schema lacks and a null selection of
   the list, the walk's copy), `CardAssignmentSettingsTests`
   (defaults, `Normalize`, round trip, a 0.17.0 file, the list of persisted names), `CardSchemaFakeTests` (the new fake
   parts) and the changed picker texts in `CardAssignmentSettingsPaneTests`; Windows CI: the note in
   `CardAssignmentWindowTests` and its polite live region in `XamlSourceTests`. The guide's attribute paragraph (`docs/KARTY.md`, `docs/en/CARDS.md` chapter 5) says the
   new groups and the note, ahead of unit 6. A number entry's range (section 8) waits for unit 5.
3. **Presentation: the lookup view model (L).** `Cards/CardOwnerLookupViewModel.cs` with result and history view models,
   `ICardScanTarget` (the walk implements it), `Services/IObjectLocator.cs` (the shell subscribes),
   `Shell/ShellViewModel.CardOwner.cs` (command, descriptor), `IDialogViewModelFactory.CreateCardOwnerLookup()`,
   `CardOwnerLookupViewModel.Settings.cs` (the pane of section 5), `CardAssignmentRequest.Reissue`, T7's rules,
   `L.CardOwner` in both languages. *Tests:* the lookup and shell tests of section 8.
   *As built (unit 3):* Presentation as listed – `CardOwnerLookupViewModel.cs`, `.Settings.cs` and `CardOwnerLookupModels.cs`
   (`CardOwnerResultViewModel`, `CardOwnerHistoryEntryViewModel`, `CardOwnerPill`), `ICardScanTarget.cs`,
   `Services/IObjectLocator.cs` (with `ObjectLocator`, registered scoped), `Shell/ShellViewModel.CardOwner.cs`
   (`ShowCardOwnerCommand`, `tools.cardOwner` after `tools.powershell`; the shell takes an optional `IObjectLocator`, answers it
   with `LocateAsync` and unsubscribes in `Dispose`). The command needs `IDialogService.ShowCardOwnerAsync`: the interface
   member and the test doubles come with this unit, the App's `DialogService` opens nothing until unit 4 builds the window
   (the palette and Ctrl+Shift+K already list the command). The factory takes an optional `IObjectLocator`. *Tests:*
   `CardOwnerLookupViewModelTests`, `CardOwnerLookupSettingsTests`, `CardWalkScanTargetTests` (the walk as a target, `Reissue`),
   `CardOwnerCommandTests` (shell); `ConnectionLifetimes` lists `IObjectLocator`. The main window's half of
   `IObjectLocator` (restore and activate) is unit 4's. Left by the review of unit 3 for later units: no release is cut
   before unit 4 (the command is listed but opens nothing), and the desk chapter of the guide (unit 6) says that the pane's
   *Apply* saves every field of the pane, as the walk's does – a format another window confirmed by a check scan while the
   pane was open is replaced by the pane's, and the next walk checks the reader again.
4. **App: the window (L, Windows CI).** `Cards/CardOwnerWindow.xaml`, `CardScanInput.Target` with `ICardScanView`,
   `CardScanGuard` with two kinds of card windows, `ToolWindows.ShowCardOwner`, `DialogService.ShowCardOwnerAsync`,
   `AppHost` registration, the Tools menu entry, the main window's `IObjectLocator` hook, `card.svg` (section 5), the
   *Find card owner* section of `CardSettingsView` and its pane in the window, `SmokeTest`, the UI tests. `NEXT.md`: the
   section of section 10.
   *As built (unit 4):* App as listed – `Cards/CardOwnerWindow.xaml` (+ code-behind), `Cards/ICardScanView.cs`, the generalized
   `Behaviors/CardScanInput.cs`, `ToolWindows.ShowCardOwner`, `DialogService.ShowCardOwnerAsync`, `AddWindow` in `AppHost`, the
   Tools entry after *PowerShell…* (Ctrl+Shift+K comes from the command's descriptor; menu entries have no pictures yet), the main
   window's locator hook, `card.svg` with `ObjectIcon.Card`, the section of `CardSettingsView`. Presentation got the members the
   window binds (`Icon`, `IdentityLine`, `WorkLine`, `SearchedAttributesText`) and one string, `CardOwner.Owners` (*Card owners* /
   *Właściciele karty*, the automation name of the result list). **Smoke test:** the published program has no directory, so –
   as for the walk – it renders the window disconnected with the note a line gets without a session; the result cards, the empty
   state, the history and the settings pane are rendered by the UI tests over the fake directory, and the pane's new section by
   the walk's pane in the smoke test. **Tests** (Windows CI): `CardOwnerWindowTests` (the command, one window per connection and
   the focus; a reader line with the focus on a result button; Down and the Alt+Enter binding – its command is run, as a
   simulated key holds no modifier a key gesture reads; an isolated Space; Tab through the buttons of the result cards, Space on
   *Copy* ▾ and Down in the list; the *Copy* ▾ menu of the second card – it keeps the keyboard, its items act on that card, a
   reader line typed into it is looked up; every part in light, dark and High Contrast; the live regions; *Show in the tree*;
   the guard with only the lookup open and a password box), a walk and a lookup together in `CardScanInputTests`, the window's
   source rules in `XamlSourceTests` (also the result list's Tab and *Find* after the scan box), its registration in
   `HostTests`; in Presentation, the actions of a result card off while the settings pane is open.
   **NEXT.md:** section 10's text says the settings are chosen in *Ustawienia* → *Karty*, a page that does not exist yet (the
   lookup came first, question 13); it names the card settings instead – ⚙ in the lookup window or *Settings…* in *Assign
   cards…* – with *Also look in* for up to two more attributes, and the known limitations of section 10 are in its *Znane
   ograniczenia*.
5. **Only the kinds question 1 needs (S–M).** Integer32 (T2 signed reading, `SignedDecimal`, ranges on every scan, the
   picker's range text, *Nothing searched*), Integer64, Bytes lookup (`CardStoredValue`, `OfBytes`) – each only if the
   answer names it; the lab adds the matching attribute (`admngTestCsnInt` 2.5.5.9, `admngTestCsnLarge` 2.5.5.16,
   `admngTestCsnOctet` 2.5.5.10) with a planner round trip and undo for a number attribute. `NEXT.md`: the kinds bullet
   and the downgrade bullet of section 10 when a number output or kind is added.
6. **Docs and closing (M).** The guide pair `docs/KARTY.md` / `docs/en/CARDS.md` gets two chapters **appended** as 11
   and 12 – *11. Wyszukiwanie właściciela karty* / *11. Finding the owner of a card* (with the desk notes: the guard
   side effect, indexing advice, what is searched, and the warning that a system which owns the card attribute may undo
   a replacement) and *12. Atrybuty kart i ich formaty* / *12. Card attributes and their formats* – so chapters 1–10 and
   the anchors `#10-limitations-and-pilot` / `#10-ograniczenia-i-pilotaż` linked from README.md:3282, README.pl.md:3211,
   docs/en/PILOT.md:88 and docs/PILOTAZ.md:86 keep working (`check_docs.py` checks them). Chapter 10 lists the lookup's
   pilot points. The README pair bullet; pilot scenarios **A18–A21** in `docs/PILOTAZ.md` / `docs/en/PILOT.md` (A18 a
   lookup with the TWN4 on the test AD's `uLLegPracCSN`; A19 *Use this format* from a hit, then a card assigned and
   looked up; A20 the lookup time on the largest domain, indexed or not; A21 a desk session with a property sheet open,
   a scan stopped by the guard, and a password manager's auto-type with the lookup open), and "A12–A17" becomes
   "A12–A21" at PILOTAZ.md:85 and :223 and PILOT.md:87 and :225; `docs/dev/README.md`; this note's as-built part.
   *As built (unit 6):* documentation only – no code, so no test of the program changed; the "test first" of the unit was
   `tools/docs/check_docs.py`, which failed on the pilot pair's links to chapter 12 before the chapters existed and on the
   heading structure while only the English chapters did. **Guide:** chapters 11 (*Where it is*, scanning or typing, what
   is searched with the lab's speed of unit 1 and the indexing advice, the answer, the actions, the history, the settings
   pane – its *Apply* saves every field, as unit 3's review asked – and *At a desk*: read rights, the guard's side effect
   with the password manager, the paused notes, a card attribute another system owns, replication) and 12 (the card
   attribute and *Also look in*, one setting for every domain, which syntaxes hold card numbers – named as the program's
   *Attribute Editor* names them, with the `attributeSyntax` OIDs – the PowerShell query of an attribute's schema entry
   for question 1, and learning the format from a hit with T7's three cases) are appended; chapters 1, 5, 7, 9 and 10 got
   a row, a bullet or a clause each and no heading changed, so every anchor stays. The palette word is "kart" in
   the Polish guide and "card" in the English one (the palette matches the title in the interface's language: "kart"
   finds nothing in English, L1). **Pilot:** A18–A21 as listed, written so that a `uLLegPracCSN` the lists do not
   offer (a number or binary syntax) is reported with its syntax; besides the four places of the range, the guides'
   chapter 10 names "A12–A21", the card reader row of the environment asks for people whose cards another system stored,
   and the to-be-confirmed list gets `uLLegPracCSN`'s syntax, value shape and `searchFlags`. **Main page:** the README
   pair marks the lookup "(next release)" everywhere it lists what phase 3 holds; the card assignment had kept its own
   "(next release)" marks after 0.17.0 shipped it, so they went too – and with them the same stale sentences of
   GOALS.md / CELE.md and the ROADMAP pair (not listed above; the smallest change that keeps those pages true).
   **NEXT.md:** the actions *Use this format* and *Look up again*, users and contacts, read rights, the photo switch, a
   link to chapter 11, a known limitation for number and binary attributes (unit 5 not built) and a concrete downgrade
   line (0.17.0 drops *Also look in* and *Show photos* when it saves its settings, `JsonSettingsStore` keeps no unknown
   member); the TODO comments of the introduction, *Co dalej* and the English summary stay for the release.
   **Review of unit 6:** the English guide and README give the palette word "card"; the guide's tones (an unknown account
   state and an *exact* match play two tones), *Also look in* (inetOrgPerson's attributes too), a third window's scan
   (stopped and reported), *Use this format* (the *Width* too) and the attributes the lists leave out (one only an
   auxiliary class brings, without a card word) now follow the code; the *Syntax* column is named for AD Manager only –
   ADUC's attribute list may not show one – with the PowerShell query for any attribute; the README's limitation heading
   marks the assignment "(in 0.17.0)" and the lookup "(next release)". The downgrade line says *możliwy* instead of
   *bez ograniczeń*, which section 10 kept for a stage without unit 5: 0.17.0 does not list a card attribute outside
   the class chains (a name-suggests-card attribute of an auxiliary class) and its `DefaultAttribute` replaces it with
   `serialNumber` without a word – the silent fallback T6 removed – so the line asks to check the settings first.
7. **Optional, after question 3: per-domain card settings** (attribute, stored format and its confirmed copy,
   `LookupAttributes`, keyed by the domain's DNS name; the reader's input, scan gap and sounds stay global).
8. **Optional, after questions 1 and 2: writing OctetString card attributes** (`PipelineValues` schema-driven, executor,
   rollback, PowerShell export).

Order: 1 → 2 → 3 → 4 → 6 give the owner's lookup for a text attribute; 5 slots in before 6 when question 1 needs it.

## 10. NEXT.md (Polish)

```markdown
## Nowe: Wyszukiwanie właściciela karty

**Gdzie:** Narzędzia → *Znajdź właściciela karty…* (Ctrl+Shift+K) albo paleta poleceń (wpisz „kart”).

- Zeskanuj kartę (czytnik w trybie klawiatury) albo wpisz wydrukowany numer – okno pokazuje osobę, do której karta jest
  przypisana: zdjęcie, imię i nazwisko, login, dział, stanowisko i stan konta (włączone, wyłączone, zablokowane, wygasłe).
- Karta jest szukana w atrybutach wybranych w *Ustawienia* → *Karty* (domyślnie w atrybucie, który zapisuje *Przypisz
  karty…*; można wskazać np. własny atrybut `uLLegPracCSN`), w każdym typowym zapisie: szesnastkowo i dziesiętnie, w obu
  kolejnościach bajtów, z separatorami i zerami wiodącymi lub bez; okno mówi, w jakim formacie znalazło numer.
- Kilku właścicieli, brak właściciela (z listą sprawdzonych form i pełnym przeszukaniem zapisanych wartości), historia
  wyszukiwań tylko w pamięci okna.
- Akcje: właściwości, pokaż w drzewie, kopiuj, *Przypisz nową kartę…* (nowa karta zastępuje starą; tylko gdy karta
  została znaleziona w atrybucie, który zapisuje *Przypisz karty…*).
- Gdy to okno jest otwarte, bardzo szybkie wpisywanie zakończone klawiszem Enter w innych oknach programu jest
  zatrzymywane – także automatyczne wpisywanie hasła przez menedżer haseł.
- Instrukcja: [KARTY.md](https://github.com/DarienRahl/AD_MNG/blob/v{{VERSION}}/docs/KARTY.md).

## Inne zmiany

- Lista atrybutów kart ma grupę *Nazwa wskazuje na kartę*; gdy zapamiętanego atrybutu nie można użyć, okno mówi dlaczego,
  zamiast po cichu przejść na `serialNumber`.
```

Only with unit 5, under *Inne zmiany* and *Aktualizacja z {{PREVIOUS}}* (the latter replaces "bez ograniczeń"):

```markdown
- Atrybut karty może być liczbą: Integer (zapis *Dziesiętnie, liczba 32-bitowa ze znakiem*) albo Large Integer.
- **Powrót do {{PREVIOUS}}:** możliwy, ale {{PREVIOUS}} nie zna atrybutów liczbowych ani zapisu *Dziesiętnie, liczba
  32-bitowa ze znakiem* – po cichu wybierze `serialNumber` i zapis szesnastkowy. Po powrocie otwórz *Przypisz karty…* →
  *Ustawienia* i sprawdź atrybut karty i format zapisu, zanim przypiszesz pierwszą kartę.
```

*Znane ograniczenia:* one domain and one DC, no GC, no deleted objects; only values the operator may read; a card just
written on another DC may not be replicated yet; a stray scan into another window is stopped, not looked up; nothing
tried with a real reader on the owner's AD yet.

## 11. Not in this stage

The quick-search row (L1); a settings pane of the lookup's own design, a *Type the attribute name* box and a list of
every schema attribute (one view and one picker, section 5 and T5); *Look at stored values* (a profile of 20 stored
values – the Attribute Editor answers question 1 for one person, and a hit names the format, T7); reading
`adminDescription`; writing OctetString attributes (unit 8); removing a lost card from its owner in the lookup (question
8); a kiosk mode; looking up stray scans from other windows; deleted objects and other domains of the forest; Wiegand
and facility-code numbers; changing the schema (indexing) from the program.

## 12. Review

The draft was reviewed against `00d79a1d`; every finding was checked in the code.

- **Fixed (blocking).** The lookup's extra attributes are a setting of their own (*Also look in*), the walk's attribute
  stays the only write target, and *Assign a new card…* is enabled only for a hit in the walk's attribute (T8, L9); *Use
  this format* saves the confirmed copy only for a scan matched in the reader's encoding (T7); question 1 goes to the
  owner first with Attribute Editor steps, and the units build text attributes first and other kinds only on its answer
  (sections 9, 13).
- **Fixed (should).** The signed example is `-1011703548` (0xC3B2A104 = 3 283 263 748 = 2^32 − 1 011 703 548;
  `-1011637500` was `C3 B3 A3 04`). The walk keeps an attribute outside its chains provisionally and lets `objectClass`
  decide per person (T5). Number ranges are checked per scan and shown as ranges (T4, T5). The view model comes from the
  factory; the main window is activated by an App hook (L2, L9). The guard's side effect is said, tested and asked (L3,
  question 10). The lookup reads the settings per lookup and follows changes (L4, L12). Tones depend on the reading
  (L8). Bytes need `CardStoredValue`; a leading `-` keeps no unsigned reading (T2). The guide chapters are appended as
  11–12 and the pilot ranges updated (unit 6). The downgrade bullet (section 10). The missing tests (section 8). The
  lab's schema step runs after the other suites; speed is a pilot measurement (unit 1, L5). The quick-search row, the
  attribute-name box and the list of every schema attribute are cut; one picker (L1, T5); the lookup's settings pane
  stays, see below.
- **Nits taken.** Palette words; `SchemaLoader` is in Directory and `adminDescription` is cut; the case statement;
  photos per hit after the search; ToolWindows lines; `TakesLines` without the session; rule numbering in section 6;
  *Account expires* within the chip's 30 days; the existing typed marker; Bytes out of the walk's picker; only the
  search part of `Reproducing` moves; the *Nothing searched* empty state.
- **Not taken, with the reason.** *⚙ opens Settings → Cards, which hosts the walk's view*: the settings note as
  committed (v5-settings.md D14) no longer hosts the walk's editor and sends attribute and format changes to this
  window's ⚙ and the walk's *Settings…*; opening the page from ⚙ would go in a circle. So ⚙ opens the walk's own
  `CardSettingsView` as a pane here (section 5), and `TakesLines` keeps "pane closed" as in the walk. The settings are
  still one setting set and one view; only the place differs. The review's alternative *offer Check the reader…* for a
  typed line: *Check the reader…* lives in the walk and needs a reader at hand; the note and the walk's own check scan
  cover it. The review's test (h) and nit about *Look at stored values* (100 values, "not a random sample", nothing in
  logs): the feature is cut (section 11), so they have nothing to test; the rule that no card value reaches a log stays
  tested through the lookup's results and history (section 8).

## 13. Open questions for the owner (with the recommended answer)

*As built:* the owner accepted every recommended answer below (2 December 2026); question 2 got the answer recorded under
it, and question 1's description of `uLLegPracCSN` is still to come.

1. **What is `uLLegPracCSN`? (please answer first – it decides what is built)** In the test AD: (1) open the properties
   of a person whose card you have at hand; (2) go to *Attribute Editor* and find `uLLegPracCSN`; (3) write down its
   syntax (the column next to the name, e.g. *Unicode String*, *Integer*, *Octet String*), whether it is single- or
   multi-valued, and what the value looks like (how many characters, digits only or also A–F, separators, a minus sign);
   (4) open Notepad, scan the same card with the TWN4 and compare: the same, the same reversed, or different?; (5) open
   *Assign cards…* → *Settings* and check whether `uLLegPracCSN` is in the attribute list. If the Attribute Editor shows
   it but the list does not, it is confidential or not allowed on all user accounts – an administrator can tell in ADSI
   Edit (the attribute's schema entry: `searchFlags` with 128 means confidential). Recommended: send the description,
   not the number. *Alternative:* none – without it, other kinds (numbers, binary) are built blind.
2. **Should AD Manager only read `uLLegPracCSN`, or also write new cards into it?** Recommended: **only read** at first
   – put `uLLegPracCSN` under *Also look in*, so *Find card owner* searches it, while *Assign cards…* keeps writing its
   own attribute (e.g. `serialNumber`). The system that owns `uLLegPracCSN` may overwrite or undo our changes, so a card
   we replaced could become valid again. *Assign a new card…* then stays off for cards found in `uLLegPracCSN`.
   *Alternative:* make `uLLegPracCSN` the card attribute of *Assign cards…*; then *Assign a new card…* works from the
   lookup, and the guide warns that the other system may undo a replacement.
   **Owner's answer (2 December 2026): the attribute cards are written to must be settable** (*„Zapisywanie karty do ma
   być ustawialne”*). Nothing in this design restricts it: the walk's `Attribute` stays the operator's choice in the one
   picker of T5 – every eligible attribute, custom ones such as `uLLegPracCSN` included (provisional attribute, T5 last
   bullet) – and the default stays `serialNumber` until the operator picks another. When the operator makes
   `uLLegPracCSN` the walk's attribute, cards are written there and *Assign a new card…* works from the lookup for hits in
   it; the guide (unit 6) carries the warning that the system owning that attribute may undo a replacement. No code may
   treat a custom or "lookup" attribute as read-only by kind; T6 only refuses attributes that cannot be written (syntax,
   system-only, confidential), with the reason shown.
3. **Is the card attribute the same in every domain?** Recommended: if production uses another attribute than the test
   AD, make the card attribute and the stored format per domain (unit 7); the reader settings stay one per computer.
   *Alternative:* one setting for all domains (today's behaviour) – change it by hand when switching.
4. **How many attributes should the lookup search?** Recommended: the one *Assign cards…* writes, plus up to two under
   *Also look in* (empty by default). *Alternative:* exactly one – then looking up in `uLLegPracCSN` means writing it
   too.
5. **Who uses the lookup – administrators, or a reception or security desk with a read-only account?** Recommended: it
   needs read rights only and works for both; a kiosk mode (only this window) is not in this stage. *Alternative:* plan
   the kiosk mode next.
6. **Photos at the desk?** Recommended: shown by default, with *Show photos* to turn them off. *Alternative:* off by
   default.
7. **History of lookups in the window?** Recommended: yes – memory only, 20 entries, *Clear*, never saved.
   *Alternative:* no history.
8. **A "lost card" action in the lookup (remove the card from its owner)?** Recommended: later, as a change with a
   preview; today *Assign a new card…* (which replaces the card) or *Open properties*. *Alternative:* build it now.
9. **Contacts too?** Recommended: yes, users and contacts; computers no. *Alternative:* users only.
10. **While the lookup is open, the protection against scans in the wrong window covers every window of the program – it
    also stops a password manager that types a password very fast and presses Enter. Do you want a switch to turn the
    protection off?** Recommended: no switch now – the protection keeps a scan from pressing OK in an open property
    sheet; if a password manager is used at the desk, the pilot shows it and a switch is added then. *Alternative:* a
    setting *Protect other windows while Find card owner is open* (on by default).
11. **A scan that lands in another window while the lookup is open: look it up instead of stopping it?** Recommended: no
    – the program keeps no text of such a scan by design; the note asks to scan again. *Alternative:* look it up (the
    guard would have to keep the text for a moment).
12. **Which cards: MIFARE Classic (4-byte number) or newer cards with a 7-byte number?** Recommended: nothing to decide
    for the lookup (it takes 1–10 bytes); it matters only if `uLLegPracCSN` is a 32-bit number, which holds 4-byte
    numbers only. *Alternative:* –
13. **What first: the card owner lookup or the new settings page?** Recommended: the lookup first – it is the concrete
    need, and it does not wait for the page (its settings are changed in its own window, section 5); the page's *Cards*
    summary shows the lookup's options once both exist. *Alternative:* the settings page first, then the lookup.
