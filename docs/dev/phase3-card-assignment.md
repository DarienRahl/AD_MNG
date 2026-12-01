# Phase 3 – assigning RFID cards to users (design)

State: **built** on 2026-12-01 in the units of section 8 – unit 1 (Core), unit 2a (the parts the walk view model stands
on), unit 2b (the walk view model, `CardAssignmentViewModel`), unit 3 (the walk inside the batch editor), a carry-over unit
(the nits the verifiers of units 2b and 3 left), unit 4a (the window and its entry points), unit 4b (the keyboard
behaviour, the guard, the tones) and unit 5 (the guide pair, the README, pilot and release-note entries, this note's
as-built part). Section 10 is the as-built part in one text, with what the pilot must confirm. Written on 2026-11-30
against 0.16.1 (`55290cdf`) and revised the same day after two reviews (section 9 says what was changed and what was not).
Nothing in this note has been seen on a screen by a person or tried with a reader yet. Where a unit had to choose something
the note leaves open, the decision ends with an *As built (unit 1)*, *As built (unit 2a)*, *As built (unit 2b)*, *As built
(unit 3)*, *As built (carry-over)*, *As built (unit 4a)*, *As built (unit 4b)* or *As built (unit 5)* line. It belongs to
phase 3 (*Bulk editing v2*: wizards over many objects, README roadmap). Phase 3 already has
[phase3-bulk-create.md](phase3-bulk-create.md), so this note is named the same way. The letter
K is taken by computers and GPOs, so the note does not use it.

## 1. Goal and the owner's words

Owner request (Polish, verbatim): *„dodać możliwość dodawania atrybutu np. przez skanowanie kart RFID Mifare 1K – mam
czytnik, skanuję kartę po karcie i dodaje mi atrybut, który tam wybiorę”*, followed by *„i ma dodawać serial number”*.

In English: let me add an attribute by scanning MIFARE Classic 1K cards. I have a reader, I scan one card after another,
and each scan adds the attribute I choose. It should add the serial number.

The reader is an **Elatec TWN4 MultiTech**. Its firmware can work in three ways: USB keyboard emulation (the default),
a USB virtual COM port (CDC), or CCID/PC/SC. The output (hex or decimal, byte order, leading zeros, number of bits, a
prefix or suffix, the final Enter) is set in Elatec's own tool. These TWN4 details come from general knowledge. They were
not checked against Elatec's documentation (it cannot be reached from the development session); the pilot confirms them
(unit 5).

"Serial number" can mean two things, and the design covers both:
- **The value** is the card's serial number: its UID. A MIFARE Classic 1K has a 4-byte NUID, and some have a 7-byte UID.
- **The attribute** is chosen by the operator. The AD attribute `serialNumber` is the default whenever the schema allows
  it on users. It does in AD and in the Samba lab, through `person`.

The owner did not answer the follow-up questions; section 7 lists them with the recommended answers this note assumes.

## 2. Decisions

**D1. Entry point.** A new command, *Assign cards…* (*Przypisz karty…*), palette id `object.assignCards`, category
Object, no shortcut.
- It appears in the Action menu and in the object list's context menu, directly after `object.batchEdit`. That position
  keeps the pinned `sendMessage`+1 = `correspondence` order intact.
- It is enabled when connected and when the selection has at least one `User` or `InetOrgPerson`. One selected user is
  enough: a single card goes through the same window.
- Its `DisabledReason` reads: *Select one or more user accounts*.
- Other selected kinds are left out. The window says how many were left out (a note).
- It lives in its own partial, `ShellViewModel.Cards.cs`, built on the pattern of `ShellViewModel.Correspondence.cs`:
  `CardsStateCommands` spliced into `StateCommands`, and `CardsCommandDescriptors()` spliced into the palette.
- *Not taken:* a Tools-menu entry with no selection – the walk needs its people up front, and Ctrl+A in an OU already
  selects a whole team. *Not advised either:* scanning into a field of the property sheet. That path has no format
  conversion and no duplicate check, and OK writes at once without a preview (`PropertySheetViewModel.OkAsync` →
  `ApplyChangesAsync` → `Coordinator.ExecutePlanAsync`, PropertySheetViewModel.cs:347). While a card window is open,
  the guard (D5) keeps scans from saving there.
- *As built (unit 2a):* `CardAssignmentRequest.From` takes the selection in list order, keeps each user and inetOrgPerson
  once (by DN key) and counts the rest as `LeftOut`; `ToString` names the two counts. The left-out note and the summary
  share one text, *3 selected objects are not users*.
- *As built (unit 4a):* `ShellViewModel.Cards.cs`: `AssignCardsCommand` (enabled when connected and the selection has a user
  or inetOrgPerson), `CardsStateCommands` and `CardsCommandDescriptors()`, spliced into the palette directly after
  `object.batchEdit`; the `DisabledReason` is said only while the command cannot run. The list order is the shell's
  `OrderedSelection()` – the helper of the copy commands: the row's index in `Items`, in a virtual list
  `VirtualRowList.PositionOf`. The menu entries are `b:CommandMenu.Id="object.assignCards"` after `object.batchEdit` in the
  Action menu (`MainWindow.xaml`) and in the list's context menu (`ObjectListView.xaml`).

**D2. Host: a fourth source mode of the batch editor.** The new mode is `BatchSourceMode.Cards`, opened by
`BatchEditorRequest.Cards` (`CardAssignmentRequest`). Its first step, Edit, is the card walk. The walk is a hosted source
view model, `CardAssignmentViewModel`, held in the same way as `CsvImportViewModel` and `BulkCreateViewModel`. The mode
then gets everything that already exists, unchanged: the preview diff with include boxes and filters (the *Warnings*
filter shows the walk's markers, D13), export and *Copy PowerShell*, typed confirmation above `ConfirmationThreshold`,
`ExecutionStatus` with the three D-A answers, results, *Retry failed* (by `SourceRow`), *Undo*, session-ended handling,
and `Dispose` dropping the values.

The window title is *Assign cards – 12 people*, and `ChangeTitle` is *Assign cards (serialNumber)*. The mode branches
are `WindowTitle`, `ChangeTitle`, `CanPreview`, `PreviewAsync`, `RetryFailedAsync`, `SourceStatus`, `Dispose` and
`CanCloseCoreAsync`. The keyboard guard (D4, D5) is active on **every step** of a Cards-mode window, not only on Edit.

**Dependency path.** `CardServices` (Presentation) holds `IScanFeedback` (D4) now and `ICardSourceFactory` (D17) later.
The App registers it as a singleton: both parts are application-wide and stateless. A PC/SC context belongs to the
source a window opens, and the window disposes it with the walk; the factory holds none. `DialogViewModelFactory`
(scoped, one per connection window) gets an optional constructor argument `CardServices? cards = null`, like its
`connector`. `CreateBatchEditor` (DialogViewModelFactory.cs:146) passes it to a new optional argument of
`BatchEditorViewModel`, which hands it to `CardAssignmentViewModel`. Nothing is resolved from the root provider.
`HostTests` checks the registration. `CardServices` is not scoped, so `ConnectionLifetimes` gets no entry. If a later
source needs state per window, the window creates it from the factory and disposes it.

*Not taken:*
- (a) A separate collector window that hands off to the batch editor. That means two windows, two registrations and a
  hand-off type for no gain.
- (b) A self-contained window in the style of Reset Password. It would duplicate preview, results and undo.
- (c) `ChangePlanPreviewViewModel`. It is built for GPOs: modal, no include boxes, no export, no retry, and only two
  close answers.

*As built (unit 2a):* `CardServices` holds `Feedback` only; `SilentScanFeedback` plays nothing (tests, hosts without
sound). Its App registration (unit 4) is not built yet; the factory argument came with unit 3 (below).

*As built (unit 3):* `BatchEditorRequest.Cards` (a `CardAssignmentRequest`) opens `BatchSourceMode.Cards`; it wins over
`TargetDns` and `Operations` (both ignored, as in create mode), and `Create` wins over it. `DialogViewModelFactory` takes
`CardServices? cards = null` after its other optional arguments and hands it to `BatchEditorViewModel` (a new last optional
argument), which creates the walk with it and with the window's pinned session (`() => Session`, null once it ended, rule 4).
Until unit 4 registers `CardServices`, DI fills the argument with null and the walk is silent. The mode branches: `WindowTitle`
and `ChangeTitle` are the walk's, `SourceStatus` is its `Status`, `CanPreview` its `CanPreview`, `InitializeAsync` reads its
people, Preview plans `BuildAssignmentRequest()` with `BatchEngines.ValueAssignment` (`PlanningOptions` with the window's
`BatchMaxParallelism`, uniqueness on) as `PlanSource.Cards`, *Retry failed* plans the walk's assignments whose `SourceRow`
failed, *Undo* is the rollback plan of every mode, the walk's `IsShown` follows the Edit step, `OnSessionEnded` calls its
`EndSession()`, and `Dispose` disposes it. The App gets one method more on its dialog service for D14
(`ConfirmWithAlternativeAsync`), and no XAML.

*As built (unit 4a):* `AppHost` registers one `CardServices` with `SilentScanFeedback` as an application-wide singleton (the
tones of D4 replace it in unit 4b); `HostTests` checks that every connection gets the same instance and that the factory
hands it to the walk. The Edit step of a Cards-mode window is `Cards/CardWalkView.xaml`, a view hosted in
`BatchEditorWindow.xaml` as the bulk creation wizard is (`CardsEditPanel`), with the step name *Scan the cards*; *Export the
list…* (D14) is a button on the left of the window's footer in Cards mode, on every step.

*As built (unit 4b):* `AppHost` registers `ScanFeedback` (App, `Services/ScanFeedback.cs`) as an application-wide singleton and
`CardServices` over it, in the place of `SilentScanFeedback`; it is muted in a UI test run (`ADMNG_UI_TESTS=1`) and in the
smoke test, as motion is, and the UI tests register a muted one whatever the variable says. `HostTests` checks the type, the
one instance and that a UI test plays nothing. The keyboard of a Cards-mode window is the window's: `b:CardScanInput.Walk="{Binding
Cards}"` on `BatchEditorWindow` (null in the other modes) attaches `Behaviors/CardScanInput.cs`, which the step registers
with when it is loaded.

**D3. The walk.**
- **Order.** People are walked in the order the list shows them. The Shell sorts the selected rows by their index in
  `ObjectListViewModel.Items` (a virtual list uses the row index). `Selection` alone would give click order.
- **Reading.** The batch editor's `LoadTargetsAsync` pattern reads, in parallel, each person's `displayName`/`cn`,
  `sAMAccountName`, `department`, `title`, `objectGUID`, kind and the current values of the chosen attribute. Until that
  is done, a scan is rejected: *Wait – the people are still being read*. The cards already assigned in the domain (D12)
  are read next, in the background. Scanning does not wait for them.
- **Layout.** The page shows the **current person** large: name, login, department, title, and the `thumbnailPhoto`
  when there is one. Printed badges usually carry a photo. The photo is read for the current and the next person only
  and kept in memory. The name scales with the system text size. Under it are the scan box and the **Last** line:
  *Last: 04A1B2C3 → Jan Kowalski (3 of 50) · Undo (Ctrl+Z)*. The Last line stays until the next scan, and the row it
  names is highlighted briefly. Beside them is a virtualized list of every person; each row has a state pill (text, not
  only colour) and the card value. The options are not on the page; *Settings…* opens a pane (D8).
- **Row states:** *Waiting*, *Has a card* (the attribute already has a value), *Scanned*, *Checking…* (the assigned
  cards are still being read), *In use* (the card is on another object), *Already holds* (the scanned card is this
  person's own, in any format), *Not checked* (reading the assigned cards failed), *Skipped*.
- **Markers** shown next to the state: *Typed by hand*, *Replaced* (a scan of this walk was replaced), *Replaces
  0A0B0C0D* or *2 cards* (D10), *Moved from Anna Nowak*, *Digits only* (D6), *Unusual length* (D7). Every marker also
  goes to the plan as a warning (D13).
- **The current person.** At the start it is the first *Waiting* row. After a good scan it is the next *Waiting* row
  after it in list order, or else the first *Waiting* row from the top. When nobody is *Waiting*, **nobody is current**.
  A scan is then rejected: *Nobody is waiting – press Preview, or make a person current*.
- **A good scan** parses (D7), fits the attribute (D11) and is not used in this window. It assigns the card to the
  current person and moves on, with the accepted tone and flash (D4). The directory check is a memory lookup (D12): it is
  instant once the assigned cards are read.
- **A rejected scan** does not move on. A note under the scan box says why, and the rejection tone and an error-colour
  flash follow (D4).
- **A repeated read** is the same UID as the last accepted card, read before any other card. It is dropped with a quiet
  note, *Same card again – ignored*: no sound and no change. Readers resend while a card stays in the field.
  *Undo last scan* clears this memory, so the card can then be scanned for the right person.
- **The same card for a second person** in this window is rejected: *Already scanned for Anna Nowak*. The note has a
  button, *Move it here* (Alt+M), which is never focused or default. It takes the card off Anna (her row goes back to
  *Waiting*) and assigns it here, marked *Moved from Anna Nowak*.
- **Undo last scan** (Ctrl+Z, or *Undo* in the Last line) removes the last assigned card and restores that row's earlier
  state, including a scan it replaced. That person becomes current again. Undo can be repeated: the walk keeps its
  assignments as a stack.
- **Inspecting is not choosing.** A click selects a row and shows its details (current values; for *In use*, the
  holder's name, DN, stored value and how it matched). Making a row current needs a deliberate action: a double-click,
  Enter on the row, or *Make current* (Alt+C). *Previous person* (Alt+P) makes the previous row of the walk current.
  *Skip* (Alt+S) marks the current row *Skipped* and moves on. *Remove card* on a row drops its scan (back to *Waiting*).
- **Replacing a scan of this walk needs a confirmation.** A scan while the current person already has a card from this
  walk is held. The note reads *Jan Kowalski already has 04A1B2C3 from this walk – replace it with 0BB2C3D4?* and has
  *Replace* (Alt+R) and *Keep* (Alt+K). Other scans are rejected until it is answered. *Replace* marks the row
  *Replaced*, and the summary counts replacements.
- **People who already have a card** are skipped by default. The option *Also people who already have a card* (settings
  pane) includes them. What a scan does to their values is set out in D10.
- **Late conflicts.** A row scanned while the assigned cards were still being read can turn out to be *In use* when they
  arrive. The window then plays the attention tone and shows a note that stays until dismissed: *The card of Jan
  Kowalski (row 5) is already assigned to Anna Nowak – Go to row · Dismiss*. The summary counts it.
- **Open holder.** The *In use* details offer *Open holder*, which opens the holder's property sheet. That window takes
  the keyboard, so the walk shows *Paused* (D4), and the guard (D5) keeps scans out of the sheet.
- **The end.** Preview stays enabled while at least one row is *Scanned*, *Checking…*, *Not checked* or *In use*. It
  does not wait for running reads: the plan checks again (D12).
- No button is `IsDefault`. The shortcuts are key bindings with Alt or Ctrl (a reader in keyboard mode sends no
  modifiers), and no button has a plain-letter access key.
- *As built (unit 2a):* `CardPersonRowViewModel` decides *Already holds* from the person's own current values with
  `CardUidKeyer` (the planner's rule, D13), before the duplicate check; the walk passes only other holders (by
  `objectGUID`) to the row's `Check`. With *Store in the chosen format* the row is a change again while the stored text
  differs from the new value: its state follows the check and the card column shows *stored → new*. After an *Apply*
  that renders the card as the stored text, or values read again that hold it, `StoreInChosenFormat` reads false and the
  row is *Already holds* with no rewrite of a value into itself (the choice is kept for a later format; set where it does
  not apply, it is ignored). `KeepOldCard` follows the same rule with `CanKeepOldCard` (a multi-valued attribute with
  other values), so no Add is sent where no toggle shows it. `StoredAs` prefers a stored copy that already is the value,
  so a person who holds the card twice, once in the chosen format, is *Already holds* with no rewrite that would store the
  value twice. The card column of an *Already holds* row shows the stored value. A person who cannot be
  read is `Skipped` with the pill word *Not found* (no ninth state). `Assign` resets the two row actions and an earlier
  *Skip*; *Skip* keeps the card for `Unskip`. The row raises a change of every choice (`KeepOldCard`,
  `StoreInChosenFormat`, `Skipped`, `Replaced`, `MovedFrom`, `IsMissing`) with its derived texts. *Replaces 0A0B0C0D*
  sends no warning code (the preview's before → after shows it, and `CardIssueCodes` has none), like *2 cards*, which
  counts the cards ("5 cards"). *Already holds* rows still go to the planner, which makes them a no-op with its own
  note. `AwaitsCard(includePeopleWithCard)` is what the current-person rule counts as
  *Waiting*. `CardScan` keeps the raw line, the bytes (none for *As sent*) and the value; `Rerender` changes the value
  only, and `Capture`/`Restore` are the snapshots of *Undo last scan*. `Restore` puts the `Check` back as captured, so a
  snapshot taken while the index was still read says *Checking…*: unit 2b's *Undo last scan* checks the restored card
  against the index again. `Restore` also puts the value back as captured, so unit 2b re-renders the restored scan from
  its bytes (or raw text) in the current output format: an *Apply* between the scan and the Undo re-rendered every other
  row (U2b test: scan, *Replace*, *Apply* a new format, Undo – the value is in the new format).
- *As built (unit 2b):* `CardAssignmentViewModel` (the walk) holds the rows in list order. A scan of a card that is *In use*
  in the domain is a good scan by the definition above: it is assigned (row *In use*), the note under the scan box is the
  error note of D12 and the tone is *Attention*, and the walk moves on. The repeated-read memory also covers the card the
  Replace question holds and the card the current person already has from this walk (both dropped quietly); any other
  line the walk takes, a rejected one or a check scan's read of another card included, clears it (a stray line, D5, does
  not). A repeated read is dropped quietly also while the people are read or a question is pending (fix round 2: the
  memory was not cleared by a line rejected while the people were read, nor by a check scan). *Keep* leaves the person current;
  *Make current*, *Skip* and *Undo* drop a pending Replace question. *Move it here* takes the card to the person it was
  scanned for, marked *Replaced* too when that person had a card of this walk. The offer lives with its note: another
  note (the quiet note of a repeated read too: `OnNoteChanged` drops the offer with any note but its own), another
  current person, *Remove card* on the holder, an *Apply*, a check scan or a format offer drops it. While a
  question is pending, the settings pane, the check scan and the typed entry do not open, so the Replace question never
  holds a card across a change of format; *Replace* and *Move it here* still render the held card again in the current
  format before they assign it. *Remove card* is not a step of *Undo last scan*. *Undo* re-renders every restored
  scan in the current format and checks it against the index again; a scan that no longer renders is removed, and the note
  names it and the reason with the rejection tone, as *It sends decimal* does (D6; *As built (carry-over):* *The card of
  Jan Kowalski (row 1), brought back by Undo, was removed. 10 digits – the fixed width is 9*, `Cards.UndoRemoved*` with the
  plural forms; before, it was dropped silently. This holds for a card of a step that *It sends decimal* could not read
  again as decimal too: the step keeps it as a digits-only line without its hex bytes, and Undo reads its raw text in the
  input of that moment and keeps the bytes and the markers of that reading, as a scan does – so it comes back read in the
  input of that moment (as decimal, or as hex with *Digits only* when the input was set back to hex) and keeps those bytes
  through a later input change (D8), or is removed and named – carry-over fix rounds 1 and 2; a restored card of an *As
  sent* line, which has no bytes, is only rendered again, as on a row). The Last line
  is the newest step of the undo stack (after Undo, the one before; none when the stack is empty), and its row stays
  `IsHighlighted` until the next scan – the view makes the highlight brief. *As built (carry-over):* when the person of that
  step holds no card any more (*Remove card*, *It sends decimal*, an Undo that removed it), the line names the person and
  that the card was removed (*Last: the card of Jan Kowalski (1 of 4) was removed*), never the removed card; the step keeps
  no card of its own. Late conflicts are announced only for rows
  scanned while the index was being read (`LateConflicts`, one note per row, *Go to row* selects it); rows checked again
  after an *Apply* are not announced. *Previous person* takes the row before the current one, or the last row when nobody
  is current. While the people (or, after another attribute, their values) are read again, `ArePeopleRead` is false and a
  scan is rejected, so a failed re-read is retried with the people; the scanned rows are *Checking…* meanwhile and *Not
  checked* when that read fails or is stopped (D12). When the values are read again, or an *Apply* turns
  *Also people who already have a card* off, a current person who has no card of this walk and no longer waits gives way
  to the next person waiting (none when nobody waits); a person made current deliberately stays current through any other
  *Apply*. When nobody is current, values read again (another attribute, or *Read again* after the results) that make a
  person wait make the first one waiting current: nobody is current only while nobody waits (also when *It sends decimal*
  removes cards after the end of the walk, D6 – fix round 5).
- *As built (unit 4a):* the step (`CardWalkView`): a row of actions (*Undo last scan*, *Previous person*, *Skip*, *Type
  a number…*, *Check the reader…*, *Settings…*, each with its shortcut in the tool tip), then on the left the check scan
  while it runs or else the current person (photo 96 px from `CurrentPhoto`, decoded small in memory; *Nobody is
  current* when nobody waits), the scan box, the ready note, the typed entry (it takes the scan box's place while open),
  the Last line with *Undo*, the question, the note and the late conflicts; on the right the people list (No., state
  pill, person with a mark and bold text for the current one, logon name, department, card, notes) and under it the
  details of the selected row with *Make current*, *Remove card*, *Open holder* and the two row actions of D10 as check
  boxes shown while they apply. Double-click and Enter on a row make it current; the current row and the row of *Go to
  row* are scrolled into view. The shortcuts are key bindings of the step (Ctrl+Z also on the scan box itself, before
  the box's own undo). The person's name uses the type ramp's title size (28): the program follows the display scale,
  and no view follows Windows' separate text-size setting yet. The row the Last line names keeps a background while
  `IsHighlighted` holds; making it brief, and the flash of D4, come with the tones (unit 4b).
- *As built (unit 4b):* the step makes the highlight brief: a new Last line (or a row highlighted again while none is
  timed) starts a 2 s timer, and its end clears the row's `IsHighlighted` (the walk keeps it until the next scan). After
  every action - a click on a `Button` or a `CheckBox` of the window, not on the parts of other controls that are buttons
  too (the toggle of a combo box, a column header) - the scan box gets the focus back while the window takes lines (D4) and
  still has the keyboard: a click that opened another window (*Open holder*, a dialog) leaves the keyboard there, so the walk
  shows *Paused* until the operator comes back (fix round 1: the deferred focus checks `Window.IsActive` and that no modal
  dialog is open, since focusing the box would activate the card window again). A `MenuItem` of a context menu and a
  `RadioButton` do not move the focus back; a scan that follows still lands in the scan box through (b).

**D4. Reader input now: keyboard emulation.** The TWN4 types the UID and a line end into whatever has the keyboard focus.
- **One input hook.** `CardScanGuard` (App, D5) sees all keyboard input of the process through
  `InputManager.Current.PreProcessInput` while at least one card window is open. `CardScanInput` (App behaviour,
  attached to the card **Window**, not to the step) manages the focus and the scan box. Both use the same classifier.
- **Scanning state:** the Edit step is shown, the people are read, no question is pending, the settings pane and the
  typed entry are closed, and the window is active. In this state:
  - (a) The scan box gets the focus on `Loaded`, on `Window.Activated` and after every action.
    In a window that is not active (shown without activation, or an input that appears while the operator works in
    another window or program) only the window's logical focus moves, without the keyboard, and the keyboard focus waits
    for `Window.Activated`: focusing there would activate the window (Win32 `SetFocus`) - found by the Windows CI on the
    first push of unit 4b.
  - (b) **Any text input not aimed at the scan box is moved there.** This covers a button, the people list, the footer's
    Back/Preview/Close (outside the step's root), the status line's buttons and an open context menu. The hook cancels
    the input, appends it to the scan box and moves the focus there. Every later key of the line, Space included, then
    lands in the scan box. So no Space or Enter of a scan reaches a button, check box, radio button or list.
  - (c) Enter or Tab ends the line when the scan box holds text, and the key is handled.
  - (d) An Enter or Tab with an empty box that comes within 150 ms of the previous line end is dropped. This covers
    reader suffixes such as Enter+Tab or Tab+Enter, and repeats. Any other Enter, Tab or Space with an empty box goes
    to the focused control, so a keyboard user can still press *Skip* with Space or move on with Tab.
  - (e) The scan box has `InputMethod.IsInputMethodEnabled=False` and `IsUndoEnabled=False`, and it is cleared after
    each line. The hook takes Ctrl+Z (*Undo last scan*) before the box sees it.
  - (f) The characters come from text input, so they follow the keyboard layout, each with its
    `TextCompositionEventArgs.Timestamp`. The behaviour then calls the view model's `SubmitLine(text, KeyTiming)`.
- **Outside the scanning state** – on Preview or Results, with a question pending, with the settings pane or typed
  entry open, or while the people are still being read – the card window is guarded as in D5. A scan-speed line and
  its Enter or Tab are dropped, and nothing is pressed. A note says *A card was read while the window was not ready – it
  was not used* (on the Preview step: *… go Back to assign more cards*). So a stray read can never press *Execute*,
  which asks for no typed confirmation at or below `ConfirmationThreshold` (25) objects (BatchEditorViewModel.cs:559).
- **No line end.** Some readers are set to send none. A scan-speed run of 8 or more characters followed by 1 s of
  silence shows *The reader sends no line end*. A button on that note, *End lines after a pause*, turns on that option
  (300 ms; off by default).
- **Scan or typed?** A line of 4 or more characters whose largest gap between characters is at most the scan gap is a
  *scan*; any other line is *typed*.
  - The scan gap is 50 ms by default. The check scan (D6) sets it to 1.5 × the largest gap it measured, between 30 and
    100 ms, and the settings keep it (a timing, not a card value). The live preview shows the largest gap of the last
    line.
  - Typed lines are accepted and marked *Typed by hand*.
  - For the number printed on a card, *Type a number…* (Alt+T) opens a small entry with its own input format: Decimal
    by default, in either byte order. The printed number seldom matches the reader's format. A line that reaches this
    entry at scan speed is rejected: *This came from the reader – close the entry to scan*.
- **Ready note.** It is a polite live region (D15): *Ready – scan the card of Jan Kowalski*. When scanning is not
  possible it reads *Paused – this window does not have the keyboard*, *Paused – close the settings to scan* and so on.
  Activating the window focuses the scan box, and typing anywhere in the window lands there (b), so the note needs no
  button.
- **Feedback.** `IScanFeedback` is a Presentation interface with an App implementation, inside `CardServices`.
  - It plays *Accepted* (a short high tone), *Rejected* (a low tone) and *Attention* (two tones). The tones are WAV PCM
    generated in memory at start, so no sound file is copied in. They play through `System.Media.SoundPlayer`, which is
    part of the Windows desktop framework; unit 4 checks that no package is needed, and falls back to winmm `PlaySound`
    otherwise.
  - Not `SystemSounds`: they follow the Windows sound scheme, which is often "No sounds" on admin servers.
  - Every tone has a visual twin: the scan box and the current-person panel flash in the accent or error colour, using
    system colours in High Contrast. Over RDP without audio redirection the flash remains.
  - Setting *Sounds*, on by default. The reader beeps on every read, so a beep without the program's tone means the
    scan went somewhere else.
- **Layout.** Hex parsing ignores case, so Caps Lock does no harm. The Polish layouts type digits and A–F unchanged.
  AZERTY layouts break the digits (a documented limitation).
- *As built (unit 2a):* `KeyTiming` holds one `TextCompositionEventArgs.Timestamp` per character (milliseconds;
  differences unchecked, so the tick-count wrap does not matter, and a step back is no gap). A line with a timestamp
  count other than its character count (pasted, composed, corrected) is *typed* and has no largest gap. The learned gap
  rounds 1.5 × up. `KeyboardLineClassifier` also holds the other thresholds of D4 and D5 (a 6-character guard run, the
  150 ms echo, 8 characters and 1 s of silence, the 300 ms pause), so the behaviour, the guard and the walk share them.
  The live preview and the check scan need each read's largest gap, which `CardRead` (D17) did not carry, so Core's
  `CardRead` got `LargestKeyGap` (`TimeSpan?`, null for a source without keys and for a line that did not come key by
  key; `ToString` unchanged). `KeyboardCardSource.Submit` classifies with its `Classifier` (replaced after a check scan)
  and queues the read; `DisposeAsync` drops what is still queued.
- *As built (unit 2b):* `SubmitLine(text, timing)` hands the line to the window's `KeyboardCardSource`, whose channel runs
  its reader's continuation synchronously (one reader); the walk reads the source in a loop and hands each read to the UI
  thread through the dispatcher, so a line typed on the UI thread is handled before `SubmitLine` returns, and a later
  source on another thread is marshalled the same way. A read that fails unexpectedly gives an error note and the loop
  goes on. `IsScanning` and `ReadyText` follow `IsShown` (set by the batch editor for the Edit step, unit 3) and
  `HasKeyboard` (set by the view, unit 4). `ReportNoLineEnd()` is the behaviour's entry point for the unended line (D4,
  with the *End lines after a pause* offer, which saves the option). The check scan does not show the line end: the
  behaviour ends the line on it and `SubmitLine` carries no terminator. The typed entry (`SubmitTypedLine`, *Assign* =
  no timing) closes after a card is assigned, held for the Replace question or dropped as a repeated read; a rejection
  keeps it open; a changed entry format is saved. A typed line goes through the same pipeline as a scan but not into the
  checks across scans. A number of the entry keeps its own input format (`CardScan.EntryInput`) and its bytes – it is
  parsed with the entry's format also under *As sent*, where its value is the text as typed – so an *Apply*, *Undo*,
  *Replace* or *Move it here* never reads it again with the reader's input, and it is never *Digits only* (D6: that
  question is about the reader, so *It sends decimal* leaves typed numbers as they are). *As built (fix round 2):* under
  *As sent* a typed line that does not parse in the entry's format is rejected, because without its bytes it could not be
  shown in another output later.
- *As built (unit 4a):* the line end only: `Cards/CardLineInput.cs` takes every text input of the scan box (and of the
  typed entry) itself – inserted at the caret, one `Timestamp` per character, marked handled – and ends the line with
  Enter (the scan box also with Tab) when the box holds text, calling `SubmitLine` (`SubmitTypedLine` for the entry,
  which the walk empties when it takes the line). A change that did not come key by key (paste, drop, Backspace, Delete,
  cut) makes the line typed: it goes on without timing (`KeyTiming.None`) until the box is empty again – also when a
  paste over a selection of its own length leaves as many timestamps as characters (verification round 1). The view
  focuses the box shown on `Loaded` and whenever the scan box, the typed entry or the settings pane appears or goes; in
  the pane, its first field. Still unit 4b: `CardScanInput` (focus on `Window.Activated` and after every action, text
  aimed elsewhere moved to the scan box, the 150 ms echo, the reader that sends no line end, `HasKeyboard`), the guard
  of D5 and the tones. *Assign* of the entry stays a line without timing (unit 2b); the entry's two lists are the walk's
  `TypedEncodingOptions` and `TypedByteOrderOptions`, worded as in the settings pane and built again in a new language.
- *As built (unit 4b):* **one hook.** `CardScanGuard` (App, static) holds the program's one `PreProcessInput` subscription
  while a card window is shown (D5) and hands each `PreviewKeyDown` and `PreviewTextInput` aimed at a card window - also at
  one of its popups, found through the popup's placement target - to that window's `CardScanInput` before any element sees
  it. **One clock:** every key and text input is timed by the tick count when the hook sees it (`CardScanGuard.Now`, which the
  UI tests replace): a text input's `Timestamp` is that time already, a key's is the time of its window message, which can lie
  before the text input of an earlier key, so the two are never mixed. **Taking lines** is the Edit step shown with the
  settings pane and the typed entry closed; while the people are read, with a question pending or after the session ended
  the lines still go to the scan box and the walk gives its own rejection (D5 as built, unit 2b), and the check scan takes its
  reads there. Then (b) every printable text input is handled and put into the scan box - at the caret when it was aimed at
  the box, else at the end of the line - and the focus is moved there (deferred); a Space key aimed elsewhere while the box
  holds a line is cancelled (not raised: no button, check box or list sees it; its character still comes as text); (c) Enter
  or Tab without a modifier ends a line the box holds wherever it was aimed (handled, so no character follows); (d) an Enter or
  Tab with an empty box within 150 ms of the last line end - or of the last one dropped - is dropped, any other goes to the
  focused control; (e) Ctrl+Z is *Undo last scan* (handled) wherever the focus is; the scan box keeps
  `InputMethod.IsInputMethodEnabled=False`. Outside that state the window is guarded as D5 says, with 4 characters for a
  run (`StrayScanRuns`, shared with the guard): the run's field gets back what it held and the walk's `ReportStrayScan()`
  gives the note; the typed entry's own box is left to its line end and the walk's rejection of a line at reader speed.
  **No line end:** each character restarts a timer; after 1 s of silence a run of 8 or more characters at reader speed gives
  `ReportNoLineEnd()` and the line is dropped (the next scan would be joined to it); with *End lines after a pause* 300 ms
  of silence end the line (`CardScanInput.CheckSilence`, which the UI tests call with their clock). **`HasKeyboard`** is the
  window's activation; activating the window focuses the scan box while it takes lines. **The note on the other steps:** the
  card step is hidden after Edit, so the batch editor shows the walk's note there (`CardsStepNoteHost`, an assertive live
  region its code-behind announces), and the walk drops its note when the step changes, so a rejection of Edit does not
  follow to the Preview and the Preview's stray note does not come Back (Presentation, `OnIsShownChanged`). The walk tells its
  classifier (`Classifier`) to the behaviour and the guard. **Feedback:** `ScanFeedback` generates the three tones as WAV PCM
  in memory (22 050 Hz, mono, 16 bits; *Accepted* 1 568 Hz for 90 ms, *Rejected* 311 Hz for 260 ms, *Attention* 880 and 660 Hz
  for 110 ms each with 60 ms between) and plays them through `SoundPlayer` - `System.Windows.Extensions` is part of the Windows
  desktop framework, so no package is needed and the winmm fallback is not built - with `PlaySync` on a thread-pool thread,
  because `Play` hands `PlaySound` a managed array for an asynchronous play that the collector may move. The visual twin is
  the step's: on the walk's `FeedbackGiven` (also with *Sounds* off) the scan box, the current person and the check scan take
  the border of `AccentFillColorDefaultBrush`, `SystemFillColorCriticalBrush` or `SystemFillColorCautionBrush` and the
  matching background brush for 400 ms - theme brushes, which High Contrast maps to system colours; information, not motion,
  so not behind the motion switch.

**D5. Scans that land elsewhere: the process-wide guard.** All AD_MNG windows share one UI thread, and some of them act on
Enter. The property sheet's OK is `IsDefault` and writes without a preview (D1). Enter in the object list opens the
selected row (ObjectListView.xaml.cs:237), and type-ahead moves the selection first. While a card window is open,
`CardScanGuard` (App, static) does the following:
- **Hook.** It subscribes to `InputManager.Current.PreProcessInput` when the first card window opens and unsubscribes
  when the last one closes. *Not taken:* `EventManager.RegisterClassHandler` on `Window`, which TaskbarProgress.cs:56
  uses. A class handler cannot be removed, and popups (menus, drop-downs) do not tunnel through a `Window`.
- **Detection.** This applies to every window other than a card window in its scanning state: other AD_MNG windows,
  other connection windows, and the card window's own settings pane, typed entry and steps after Edit. The guard follows
  each run of characters per target. When an Enter or Tab arrives within the scan gap after a run of at least 6
  characters at scan speed, it **cancels the Enter or Tab** and the rest of the run. (In the card window itself, 4
  characters are enough.) A fast typist does not keep up 6 keys under 50 ms. A Space inside such a run is cancelled only
  when the focus is not a text field; in a text field it is harmless.
- **Restore.** It undoes what the run changed where it can. A `TextBox` gets back its text and caret from a snapshot
  taken at the run's first character, and a `ComboBox` gets back its selection. A `PasswordBox` is never read (rule 2),
  and a list selection is left as it is; the note names both cases.
- **Report.** The card window shows *A card was read into "<window title>" and was not used*, followed by *The field
  was restored* or *Check that window*. It plays the attention tone and comes to the front.
- **Memory.** The snapshot lives only for the run (under a second) and in memory only. Neither it nor a window title is
  ever logged (rule 1).
- **Other applications.** With keyboard emulation, scans into other applications cannot be stopped. The missing
  accepted tone and the guide say so. Detecting them is section 6.
- *As built (unit 2b):* the report entry point is `ReportStrayScan(otherWindowTitle, CardStrayOutcome)`: no title is this
  window outside the scanning state (*… go Back to assign more cards* while the Edit step is not shown); with a title the
  two sentences are joined with a full stop. A line that reaches the walk while the settings pane or the typed entry is
  open, or while another step is shown, is reported the same way, before the repeated-read and question checks (a reader
  that resends the last card on the Preview step gets this note and the attention tone); it changes no row and clears only
  the *Move it here* offer, whose note it replaces. While the people are read on the Edit step, and with a question
  pending there, a line keeps its own rejection (*Wait – the people are still being read*, *Answer the question first*);
  a repeated read stays quiet there (D3).
- *As built (unit 4b):* `Services/CardScanGuard.cs` and `Services/StrayScanRuns.cs`. The hook is subscribed when the first card
  window is loaded and unsubscribed when the last one closes, and the guard keeps no window after it closed. A run is the
  characters that arrive in one field with no gap larger than the window's scan gap (the classifier of the card window
  activated last); its snapshot is taken at its first character and dropped with it. A run ends at its line end, at a slower
  key, or - when no key comes - once it can no longer end a scan: the scan gap and the 150 ms echo window after its last
  character (`StrayScanRuns.Lifetime`, at most 250 ms). Every key and text input of the process and a timer of the guard
  (restarted by each input, at background priority, stopped while no run is held) then drop it with its snapshot - the run
  of the other windows and the runs of each card window outside its scanning state (`CardScanGuard.ExpireRuns`, which the UI
  tests call with their clock) - so no field, window or text is held after the run, also of a window that closed meanwhile
  (fix round 1). The field of a list's item is the list,
  and of a combo box's text box, item or drop-down the combo box, so type-ahead that moves the focus keeps one run. A stopped
  line end is handled (not cancelled: a handled key makes no character, so no Enter reaches a text box either), and what
  follows within 150 ms - the reader's Tab after its Enter, a repeat, a character - is dropped as the rest of the run. Restore: a
  `TextBox` gets its text and selection back, a `ComboBox` its selection (and, editable, its text) - as current values
  (`SetCurrentValue`) and only what changed, a read-only text box never (typing cannot change it), because a local value
  would replace a OneWay binding and leave the field showing a stale value; a TwoWay source gets the old value back as typing
  would give it (fix round 1); a `PasswordBox` is never
  read (*Check that window – a password field is never read*), a list's selection is not restored (*… the selection of a list
  is not restored*), anything else is *Check that window*. A Space is cancelled inside a run of 2 or more characters at reader
  speed when the field takes no text; so a reader set to group its output by single characters (`0 4 A 1`) or to start it with
  one character and a space would still let that first Space press a focused control - grouping by bytes, the realistic case,
  is covered. The report goes to the card window activated last; it comes to the front, unless a
  modal dialog is open (it is in front for a reason). The note names the window's title - for a popup whose window is not
  found, the active window's.

**D6. The check scan and checks across scans.**
- **When.** The walk starts with a check that assigns nothing when the input and output settings were never confirmed,
  or have changed since the last confirmation. (The settings keep a copy of the confirmed choices, which are choices
  only.) *Check the reader…* starts it at any time.
- **The check.** The operator scans any card twice.
  - The first read shows the raw text with invisible characters made visible (⏎ Enter, ⇥ Tab, · space, other control
    characters by name), the byte count, the largest gap and every reading: hex or decimal input, either byte order,
    with and without leading zeros.
  - The second read must give the same text. Otherwise the note says *This card gives a different number on every read
    (a random ID – phones, some DESFire cards) – it cannot be used*, or that the reader is unstable.
  - The operator then picks one of three answers. *Use this format* on the reading that matches the number printed on
    the card. *Keep my settings*. Or *Compare with a stored card*: pick a person whose row is *Has a card* and scan
    their card. The window then lists which input and output settings reproduce one of their stored values exactly, and
    offers them. This is the quickest way to match what the badge system already stores.
  - A constant prefix or suffix the check finds, such as `x` before every UID, is offered as *Remove prefix "x"*.
  - Confirming sets the format and the scan gap (D4), and the walk starts.
- **Checks across scans** (`CardLineChecks`, Core, pure, over the walk's accepted and rejected lines):
  - A digits-only line of a UID length in Hex mode is accepted and marked *Digits only*. A second such line in a row
    stops the walk with a question: *Every scan so far is digits only – is the reader sending decimal? · It sends
    decimal · It sends hex*. Scans are rejected until it is answered. Two random hex UIDs are both digits only about
    once in 2 000. The question is not asked after a check scan has confirmed hex.
  - 4- and 7-byte UIDs mixed in one walk give an attention note. The guide adds that a TWN4 output fixed at 32 bits cuts
    7-byte UIDs.
  - The same rejected non-hex prefix or suffix on 2 lines gives *Every scan starts with "x" – remove it in the reader's
    settings, or set Remove prefix*.
  - A line of 8 or 14 bytes gives *This looks like two cards joined – does the reader send a line end?*

- *As built (unit 1):* `CardLineChecks.Check(lines, encoding, hexConfirmed)` checks the last line against the earlier
  ones. "In a row" counts accepted lines only (a rejected line between them does not break the row). The repeated prefix
  or suffix compares the last two lines rejected for an invalid character (lines rejected for another reason between
  them do not matter); `ForeignAffixes` takes the leading and trailing runs of characters that are no digit of the
  encoding (and, in hex, no separator). That is only the foreign part of a reader's prefix: `ID:` gives `I`, because `D`
  and `:` belong to hex input, so unit 2 does not offer it alone for *Remove prefix*. Mixed lengths are reported once,
  when the accepted lengths first differ (any two lengths, not only 4 and 7). The joined-cards finding comes for a line
  of 8 or 14 bytes, accepted or not.
- *As built (unit 2b):* `CardCheckScanViewModel`. A second read of the same length as the first but another text is the
  random ID; another length is the unstable reader; either starts the check over and drops an earlier *Keep my settings*. The readings are hex and decimal input,
  each with hex as read and reversed and decimal as read and reversed, with and without leading zeros, one entry per value
  and input. The prefix and suffix are the settings' ones when the line has them; else the shortest foreign run (D6
  unit 1) – or a cut that ends with a separator up to four characters further, over no decimal digit and at most one
  hex letter (never a whole byte), so `ID:04A1B2C3` gives `ID:` – whose removal leaves a line the parser accepts as hex
  or decimal; else none (no offer for `ID04A1B2C3`). A cut that leaves 4, 7 or 10 bytes wins; another length counts only
  with *Accept other lengths* and only when no cut leaves a standard one, so the option on still gives `ID:` (not `I`,
  whose removal leaves 5 bytes), and `:4E` or `:EF` of `x0A:1B:2C:3D:4E` / `x0A:1B:2C:3D:EF` and `AB:` of
  `xAB:1B:2C:3D:4E` (bytes of a 5-byte badge) are never a suffix or a prefix (fix rounds 3 and 4). *Use this format*,
  *Keep my settings* (also before any read: the escape from a check at the start) and a setting found by *Compare with a
  stored card* only choose; *Confirm and start* saves the format, the copy of the confirmed choices and the learned gap
  (when a read was timed) and re-renders the scanned cards; it closes only the check it confirmed, so a check started with
  *Check the reader…* while its save is awaited stays open (fix round 5). It takes what the check does not set (*Accept
  other lengths*, *End lines after a pause*, and the whole format for *Keep my settings*) from the walk's format when it
  is pressed, so an offer taken while the check is open is kept (fix round 2). The check's *Remove prefix* / *Remove
  suffix* offer is a text only: the prefix is taken by choosing a reading, whose input carries it, and *Keep my settings*
  keeps the settings' own prefix and suffix. *Compare* lists every output (both hex cases, orders and
  separators; decimal in both orders without zeros, at full width and at a fixed width of each stored value's length) and
  *As sent*, for hex and decimal input, that gives a stored value exactly. Once the two reads agree, a resend of the last
  read is ignored. "A check scan has confirmed hex" means in this window: a check with reads confirmed with hex input, or
  *It sends hex* was answered; a walk that starts without a check (confirmed in an earlier window) asks the digits-only
  question, after a card is assigned only (a digits-only line rejected for the value rule names no question it cannot
  answer – fix round 4). *It sends decimal* saves decimal input and reads the digits-only scans of the walk again from their raw text:
  those on the rows, those in the steps *Undo last scan* keeps (so Undo never brings back the hex reading of a card read
  as decimal; one that no longer fits is kept without bytes and read by Undo in the input of that moment, or named and
  removed, D3) and the last
  card of the repeated-read memory; a typed number is never digits-only (D4) and stays as typed. *As built (fix round 5):*
  the rows change before the save is awaited, as with every format change. A card on a row that, read as decimal, no
  longer fits (a fixed width; D8: rejected, never cut) is removed and its row holds no card of the walk (*Waiting*,
  *Has a card* or *Skipped*): the note names the first such
  card, the count when there are more and the reason (*2 cards, read as decimal, were removed – the first is the card of
  Jan Kowalski (row 1). 10 digits – the fixed width is 9*), the rejection tone plays, and when nobody was current the first
  person waiting is current (D3). The walk's *Remove prefix* / *Remove suffix* offer is the reader's whole affix the
  check scan would find on the rejected line (`FindAffixes`), named so in the note, and only when it starts (or ends) with
  the repeated foreign run: two `ID:04A1B2C3`-style lines offer *Remove prefix "ID:"* (with *Accept other lengths* on
  too); two `ID04A1B2C3`-style lines get the note with no button.
- *As built (unit 4a):* the check scan is shown in the step in the place of the current person: the raw text (spaces
  shown as `·`; a keyboard line carries no line end or Tab, so the legend names the space only), its bytes and gap,
  every reading with *Use this format* (the chosen one checked), the prefix and suffix offers, *Compare with a stored
  card* (a list of `CompareCandidates` and a button), its results, *Keep my settings* and *Confirm and start*. The walk
  tells the check when its rows change (`CandidatesChanged`), so the list of people to compare with follows the read of
  the people – the check opens with the window, before they are read.

**D7. UID parsing** (`CardUidParser`, Core, pure). The operator picks what the reader sends: **Hex** (the default) or
**Decimal**. An optional fixed prefix and suffix can be removed; they are exact text, and a line without them is rejected.
- **Hex.** The parser removes the separators space, `:` and `-`, then requires 1–20 hex digits (case ignored). An odd
  count gets one leading zero.
- **Decimal.** The parser requires 1–25 digits and a value below 2^80. It returns the **smallest of 4, 7 or 10 bytes**
  that holds the value. 4294967295 gives 4 bytes, and 4294967296 gives 7.
- **Only 4, 7 or 10 bytes are accepted** by default. Any other count is rejected: *5 bytes – not a MIFARE UID length;
  check the reader's output settings*. The option *Accept other lengths* is off by default; when it is on, such a row is
  marked *Unusual length* and gets a plan warning.
  - In Hex mode a digits-only line of 9 or 10 characters is rejected with its own note: *10 digits – this looks like a
    decimal number · Read input as decimal*. Of random 4-byte UIDs sent in decimal, about 77 % have 10 digits and 21 %
    have 9, so a decimal reader in Hex mode is caught at its first scan almost every time. The 2 % with 8 digits are
    caught by the digits-only check (D6).
  - A 125 kHz EM4102 badge (5 bytes; the MultiTech also reads that band) is rejected in the same way. So is a hex reader
    that drops leading zeros and sends 3 bytes.
- In Decimal mode a line with A–F is rejected, and the note offers *Read input as hex*.
- **Not parsed in v1:** Wiegand facility code + card number formats. For those the operator uses the output *As sent*
  (D8).

- *As built (unit 1):* hex lines of 21–28 digits are read only to name their byte count (14 bytes gets the joined hint,
  D6) and are never accepted; more than 28 digits is *too many digits*. The 9- or 10-digit decimal hint applies while
  *Accept other lengths* is off; with it on, such a line is an ordinary 5-byte value marked *Unusual length* and *Digits
  only*. Decimal input takes digits only (no separators, nothing trimmed); a line of hex digits and the hex separators
  (space, `:`, `-`) with at least one A–F is *hex in decimal* (the *Read input as hex* offer), anything else an invalid
  character. `CardInputFormat` also carries a byte order, used by the typed entry of D4 ("Decimal … in either byte
  order"); the reader's own input stays *As read*.
- *As built (unit 2b):* *Read input as decimal*, *Read input as hex* and the *Remove prefix* / *Remove suffix* offer of the
  checks across scans change the input at once (saved, the scanned cards keep their bytes); the rejected line is not
  submitted again – the operator scans once more.

**D8. Output formats and the settings pane** (`CardUidFormatter`, Core, pure). The output settings are:
- **Encoding:** hex upper (the default), hex lower, decimal, or *As sent*.
- **Byte order:** *As read* (the default) or *Reversed*. It applies to hex and decimal.
- **Hex separator:** none (the default), `:`, space or `-`.
- **Decimal leading zeros:** none (the default), *full width* (10 digits for 4 bytes, 17 for 7, 25 for 10), or a fixed
  width of 1–64. A value longer than a fixed width is rejected, never cut.
- *As sent* writes the line unchanged after the prefix and suffix are removed: no parsing, only the character rules of
  D11. It is the escape hatch for a reader that is already set up exactly as the door system expects.

The examples below assume the reader sends hex in card order.

| Setting | UID `04 A1 B2 C3` (4-byte NUID) | UID `04 52 6F 1A 2B 3C 80` (7-byte) |
|---|---|---|
| Hex upper, as read | `04A1B2C3` | `04526F1A2B3C80` |
| Hex lower | `04a1b2c3` | `04526f1a2b3c80` |
| Hex upper, separator `:` | `04:A1:B2:C3` | `04:52:6F:1A:2B:3C:80` |
| Hex upper, reversed | `C3B2A104` | `803C2B1A6F5204` |
| Decimal, as read | `77705923` | `1216537040731264` |
| Decimal, as read, full width | `0077705923` | `01216537040731264` |
| Decimal, reversed (the number many access systems print on the card) | `3283263748` | `36094952843727364` |

- **Live preview.** It shows the raw text of the last scan, its bytes, the value in the chosen format and the largest
  gap. It also lists the other formats, so the operator can match the number printed on a card. It lives in memory only.
- **The settings pane.** *Settings…* (Alt+O) opens a pane over the step. It holds the attribute (D9), *Also people who
  already have a card*, the input (Hex/Decimal, prefix and suffix, *Accept other lengths*, *End lines after a pause*),
  the output, the typed entry's format and *Sounds*.
  - While the pane is open the walk is paused (D4). The choices are a draft with **Apply** and **Cancel**.
  - Once cards are scanned, Apply says what it will do: *Apply – 30 scanned cards will be shown in the new format*, or
    *Apply – the current values are read again and 30 scanned cards are checked again*.
  - The pane's lists keep type-to-find. A scan that lands in the pane is undone by the guard (D5), and its Enter never
    reaches Apply.
- **After Apply** every scanned row is re-rendered (rows keep their bytes and raw text) and checked again against the
  in-memory index (D12). There is no directory traffic unless the attribute changed (D9).

- *As built (unit 1):* `CardUidFormatter.TryFormat(uid, format)` writes hex and decimal and returns false when a fixed
  width is exceeded; *As sent* goes through the overload `TryFormat(uid, sentText, format)`, which returns the text after
  the prefix and suffix are removed. The full width of other lengths is the digit count of their largest value (13 for 5
  bytes).
- *As built (unit 2b):* `CardSettingsDraftViewModel` is the draft; its format is normalized as the saved one is (an affix
  cut at 16 characters, control characters dropped – fix round 3). Apply says *Apply* alone while the draft keeps the
  attribute and changes no value of a scanned card, and else counts the cards whose value changes (fix round 3: *End
  lines after a pause* or *Accept other lengths* alone no longer gives a count; while a card does not fit, the disabled
  Apply gives no count – fix round 4, with another attribute too – fix round 5). A draft that a scanned card does not
  fit (D11, a fixed width, a missing prefix for *As sent*) shows the reason of the first such card and Apply is disabled,
  so no card is ever dropped by an Apply; *Confirm and start* of the check refuses such a format when it is pressed (the
  note gives the reason the first card does not fit, with the rejection tone, and the check stays open). Apply checks
  every scanned card again when it is pressed and refuses in the same way, and while the pane is open *Undo last scan*,
  *Remove card*, *Move it here* (fix round 2) and the format offers of a note (fix round 3: Apply would write the draft's
  older input back) are not available (the walk is paused), so no card can come back that the draft was not checked
  against. Apply re-renders the rows and takes the new attribute before it awaits the save, so a line scanned meanwhile
  is taken in the new choices (fix round 3); after another attribute it starts the read of the values and the assigned
  cards before it awaits the save too, so such a line is rejected while the values are read (D3), is *Checking…* while
  the assigned cards are read, and is never checked against the old attribute's cards (fix round 4). The only directory
  reads of an Apply that keeps the attribute are D3's photo reads of a person it makes current. The live preview is
  `LivePreview` of the draft (the last reader line, its bytes in the draft's input, the value in the draft's format, the
  largest gap and every reading) with an *Example* of `04 A1 B2 C3`; both in memory only.
- *As built (unit 4a):* the pane (`Cards/CardSettingsView.xaml`) lies at the right over a shade of the step, which is
  disabled while it is open; *Apply* (its text is `ApplyText`), *Cancel* (also Esc) and the error are the step's. The fixed
  width shows with the fixed padding only. The footer's *Preview* stays enabled while the pane or a question is open: it
  plans the cards as the walk holds them, and the plan has its own preview.

**D9. Attribute choice (schema-driven).** The list is built from `ISchemaCatalog.GetAllowedAttributes` over the class
chains of the selected kinds (`AttributeOption.ClassesOf`).
- **It keeps** attributes with a string syntax (Unicode, CaseIgnore, CaseExact, Printable, IA5, and NumericString while
  the encoding is decimal) that are not read-only, not binary, not linked, not DN-syntax, and not in `Excluded`.
- **It also drops:**
  - `sAMAccountName`, `userPrincipalName`, `mail`, `proxyAddresses` and `displayName`: identities, not card fields;
  - `description`: multi-valued in the schema but single-valued on SAM objects (CreationValues.cs:359), so a second value
    would fail at execution;
  - every secret or confidential attribute (`SecretAttributes.IsSecret` with the session's schema). Their values would
    show in the rows, the live preview and the conflict notes, and holders whose values the operator cannot read would
    look free (D12).
- **Group "Suggested":** `serialNumber`, `employeeNumber`, `employeeID`, then `extensionAttribute1–15` and
  `msDS-cloudExtensionAttribute1–20` where the schema has them. Group "Other text attributes" holds the rest.
- **Default:** the attribute remembered in the settings, if it is still valid; otherwise `serialNumber`, if it is
  allowed; otherwise `employeeNumber`.
- Each entry shows its display name, LDAP name, single/multi, and the length limit.
- **Notes under the picker:**
  - For `employeeID` or `employeeNumber`: *Also used as an HR number: CSV import key, match attribute of the bulk
    creation wizard; the Watchdog reports its changes*.
  - When the first person's `allowedAttributesEffective` lacks the attribute (one read): *Your account may not write it
    on Jan Kowalski – the preview checks everyone*.
- **Applying another attribute** re-reads the current values and the assigned cards (D12). It cancels the earlier read,
  and the latest read wins.
- New: `Attr.SerialNumber`, and a `DisplayNames.CommonAttributes` fallback (*Serial number* / *Numer seryjny*). The lab
  has no display specifier for `serialNumber`.

- *As built (unit 1):* only `Attr.SerialNumber` is Core; the picker, the groups and the `DisplayNames` fallback are
  unit 2. The Samba lab gives `serialNumber` as PrintableString (2.5.5.5, oMSyntax 19), multi-valued, 1..64, allowed
  through `person` (and `device`, `server`), searchFlags 0 (`IsIndexed` false), no `attributeSecurityGUID`
  (`PropertySetGuid` none) and not in the GC (`SchemaTests`).
- *As built (unit 2a):* `Attr.SerialNumber` is in `DisplayNames.CommonAttributes` (*Serial number* / *Numer seryjny*) –
  the two effects seen before unit 4: where the forest has no display specifier for it, the attribute's name reads so,
  and the column chooser, which offers `CommonAttributes` when there is no schema (or it yields no attribute), now
  offers *Serial number* among them (ColumnChooserViewModel.cs:49–51).
  `DisplayNames.IssueText` names the reading token of `InUseOtherFormat` in the UI language
  (`CardWalkText.ReadingName`; a token this version does not know is shown as it is). The picker is unit 2b.
- *As built (unit 2b):* `CardAttributeChoices.Build` takes the attributes allowed on both kinds the walk takes (user and
  inetOrgPerson – an intersection, so the list does not wait for the read and every person may hold the attribute). The
  `allowedAttributesEffective` read is one `GetAsync` of the first person found, after the people; an empty answer counts
  as unknown (no note). The remembered attribute, else `serialNumber`, else `employeeNumber`, else the first entry is the
  default; without a schema the remembered one stays.
- *As built (unit 4a):* the picker shows each entry's group (*Suggested*, *Other text attributes*) as a caption beside it
  rather than as group headers (a grouped view of a list that is replaced when the output changes needs code for little
  gain); the suggested entries come first, as `Build` orders them, and type-to-find reads the entry's text.

**D10. What a card does to the person's values.** There is no window-wide Add/Replace switch; each row decides. "The same
card" means the same UID in any format (D12).

| The person holds | Single-valued attribute | Multi-valued attribute (`serialNumber`) |
|---|---|---|
| nothing | the card | the card |
| other values | the card replaces them; the row shows *current → new* | the card **replaces** them (default; the row shows *Replaces 0A0B0C0D*), or is added by the row action *Keep the old card too* (marker *2 cards*) |
| the same card | no change (*Already holds*, stored as …); the row action *Store in the chosen format* rewrites it | the same; the rewrite swaps only that value |

- **Replace by default** because including people who already have a card is mostly a re-issue. A lost card must stop
  working, and a badge system that syncs from AD would otherwise still accept it.
- *Not taken:* Add by default for multi-valued attributes (the first draft) – it keeps lost cards valid. Also not taken:
  replace only, with no *Keep the old card too* (what the CSV planner does) – it rules out a deliberate second card.

**D11. Value checks per scan.** Before a value is assigned it must meet `rangeLower`/`rangeUpper` and the syntax's
characters. The check is done by one public Core function, `ValueRules.Validate(AttributeDefinition, string)`:
- PrintableString: the strict X.680 set (letters, digits, space, `' ( ) + , - . / : = ?`). The set is the one the
  attribute editor already enforces: `AttributeFormatter.IsPrintableStringCharacter` (now private,
  AttributeFormatter.cs:626) moves into `ValueRules`, and both call it, so there is no third copy.
- NumericString: digits and space. IA5: ASCII. Unicode: no control characters.

The walk and the card planner (D13) both call it, so they cannot disagree. `PlanValidation.ValidateValue` keeps its
present ASCII check for PrintableString. Tightening it would change CSV import, batch edit and `ChangePlanner` on the
unverified claim that AD rejects such values (section 6). Card values in hex or decimal, with the separators space, `:`
and `-`, are always in the strict set, so the rule matters only for *As sent*. Example: with `employeeID` (upper bound
16) the 7-byte UID in decimal at full width (17 digits) or reversed is rejected, with the note *17 characters –
employeeID takes at most 16; choose hex or another attribute*.

- *As built (unit 1):* `ValueRules.Validate` returns a `ValueRuleResult` (error, length, bound, position of the first
  character not allowed) and never the value. CaseIgnore and CaseExact strings follow the Unicode rule (no control
  characters); other syntaxes have no rules there. `AttributeFormatter` calls `ValueRules.IsPrintableStringCharacter`.

**D12. Duplicate check: an in-memory index of the cards already assigned.** The plan is the final word (rule 5).
- **One read.** A paged subtree search from `DefaultNamingContext` on the window's session (rule 4) with
  `(&(objectCategory=person)(<attribute>=*))`, built with `LdapFilter`. It reads `objectGUID`, the DN,
  `displayName`/`cn` and the attribute. `objectCategory` is indexed, so the DC walks persons only. Computers
  (`objectCategory=computer`) are not read; their `serialNumber` often holds hardware serials. The read runs after the
  people (D3), after an attribute change, on Retry, and after Back from the results. It is a status-line operation with
  Stop (D15).
- **Readings.** `CardValueReadings` (Core, pure) turns each stored value into the UIDs it could mean:
  - separators (space, `:`, `-`, `.`) are removed, and case is ignored;
  - a **hex reading** when every character is a hex digit. An odd count gets a leading zero. Fewer than 4 bytes are
    left-padded to 4, 5–6 to 7, and 8–9 to 10, which covers a writer that dropped leading zeros;
  - a **decimal reading** when every character is a digit: a value below 2^80, in the smallest of 4, 7 or 10 bytes;
  - each reading in both byte orders.

  `CardHolderIndex` keys every reading by its bytes and maps it to the holder's GUID, name and DN, the stored value and
  the reading. It covers any separator, case and padding, whatever the window's own settings are.
- **Per scan** the check is a dictionary lookup of the scanned bytes: instant, with no directory traffic and no queue.
  - A hit on another object makes the row *In use*. The note gives the holder, the stored value and the reading that
    matched: *This card is assigned to Anna Nowak (serialNumber, stored as 3283263748 – decimal, reversed)*.
  - A hit on the person themself, matched by `objectGUID`, makes the row *Already holds* (D10).
  - While the index is still being read, the row is *Checking…*. If the read fails, the row is *Not checked*, and the
    status line shows the failure with Retry.
- **Ambiguity.** A digits-only stored value has both a hex and a decimal reading, and every UID reversed is also a valid
  UID. So a different card can match. Example: UID `77 70 59 23` stored as hex `77705923` equals the decimal reading of
  `04 A1 B2 C3`. With random UIDs this is rare – well under one scan in 100 000 with 10 000 stored 4-byte cards. The note
  shows the stored value and which reading matched, so the operator can tell. There is no override in v1 (section 6);
  the guide documents the case.
- **At plan time** the planner (D13) reads the index again in the same way, and that check is authoritative. *In use*
  rows are passed to the planner, not dropped silently, and the preview shows them as errors (stored value and reading
  in the text).
- **Limits:**
  - replication: a card written on another DC moments ago may not be visible yet;
  - two card windows do not see each other's scans, and two plans made before either is written both pass;
  - one domain (rule 4); `serialNumber` is not in the GC;
  - persons only, and only values the operator may read;
  - a card moved within one batch is *In use*. If A gets a new card and A's old card is scanned for B, the check sees
    the directory before the batch. The operator writes this batch, then runs again for B; the walk says so when the
    holder is a row of this walk whose card is being replaced.
- **Memory.** The index holds one entry per holder. It is dropped on `Dispose` and when the session ends, and never
  logged.
- *Not taken:*
  - Per-scan searches ORing the encodings of the UID (the first draft). Each was an unindexed full-domain search; 300
    cards at plan time meant 84 searches (`LookupBatchSize` 50, PlanValidation.cs:18) for every Preview and Retry; and it
    still missed other separators and dropped leading zeros.
  - Searching the other candidate attributes too.

- *As built (unit 1):* `CardHolderIndex.ReadAsync(session, attribute, progress, token)` is the one read (progress every
  100 holders and at the end, each count once). The index and the planner share one key definition, `CardUidKeyer`: a
  reading's bytes as upper-case hex. A reading always has 4, 7 or 10 bytes, and `KeyOf(uid)` pads a UID of another
  length (*Accept other lengths*) with leading zeros in the same way, so the bytes a reader sent look up every stored
  value that names them in the card's byte order – the program's own value included, with or without leading zeros. A
  stored value with no hex or decimal reading (written *As sent*) gets one key of its text with the separators removed
  and case ignored (reading `text`), so equal *As sent* values are still found. `Find(uid)` looks up the bytes;
  `FindValue(value)` every key of a value, which is the planner's own notion of the same card. The two differ where the
  keys of the written value are not just the scanned bytes: a digits-only value (the ambiguity above), a UID of another
  length written *Reversed* (padded on the other side), a decimal value padded beyond 25 digits (no reading, a text
  key). So that the preview cannot contradict the walk (D13), the per-scan check of unit 2 is `FindValue` of the value
  the walk will write – still dictionary lookups, with no directory traffic. The lab found that Samba matches
  `serialNumber` case-exactly (an upper-case filter does not find a lower-case value), which nothing here relies on.
- *As built (unit 2b):* the index read is the second operation of the status line, started when the people are read; Stop
  and a failure are its state with Retry (rows *Not checked*); Retry reads the index again, or the people when they were
  not read. The per-scan check is `FindValue` of the value to write, holders other than the person by `objectGUID`.
  While the people (their values) are read again, the scanned rows are *Checking…* (their check was made against the
  cards of the values read before, perhaps of another attribute), and a failed or stopped read of the people leaves them
  *Not checked* until its Retry (fix round 2). The index is dropped by `Dispose` and by `EndSession()` (D14), which ends
  a read that runs: its rows are *Not checked* (fix round 3).

**D13. The change plan: a new Core planner, `IValueAssignmentPlanner`.** The planner takes "one value per object".

```csharp
namespace AdMng.Core.Batch;
public enum ValueAssignmentKind { Replace, Add, Rewrite }
public sealed record ValueAssignment(Guid ObjectGuid, string DistinguishedName, string Value, int SourceRow)
{
    public ValueAssignmentKind Kind { get; init; } = ValueAssignmentKind.Replace;
    public string? RewriteOf { get; init; }                         // Rewrite: the stored value of the same card to swap
    public IReadOnlyList<string> WarningCodes { get; init; } = [];  // walk markers (CardIssueCodes); never a value
    public override string ToString() => $"ValueAssignment {{ Row = {SourceRow}, Kind = {Kind} }}";
}
public sealed record ValueKey(string Key, string Reading);         // Reading: e.g. "hex", "decimal-reversed"
public interface IValueKeyer                                        // what counts as "the same value"
{
    IReadOnlyCollection<ValueKey> KeysOf(string value);             // CardUidKeyer: D12 readings; ExactValueKeyer: matching rule
}
public sealed record ValueAssignmentRequest(string Attribute, IReadOnlyList<ValueAssignment> Assignments)
{
    public string Title { get; init; } = string.Empty;
    public ObjectKind[] Kinds { get; init; } = [ObjectKind.User, ObjectKind.InetOrgPerson];
    public IValueKeyer? Uniqueness { get; init; }                   // null = no uniqueness check
    public string UniquenessScope { get; init; } = LdapFilter.Equal("objectCategory", "person");
}
public interface IValueAssignmentPlanner
{
    Task<ChangePlan> PlanAsync(IDirectorySession session, ValueAssignmentRequest request, PlanningOptions? options,
        IProgress<int>? progress, CancellationToken cancellationToken);
}
```

- **Lookup.** Objects are resolved by `objectGUID`, with the batched binary-filter lookup of the CSV planner. That lookup
  is extracted from `CsvImportPlanner.KeyResolver` into `Planning/ObjectKeyResolver.cs`, with no change for CSV. A rename
  or move between reading the people and planning does not matter.
  - A GUID that is not found gives `NotFound`.
  - Another kind gives `InvalidValue`: *not a user*.
  - The same GUID twice gives `DuplicateInBatch`.
- **Per assignment.** The planner reads the current values V and uses the keyer:
  - If V already holds the value, or a value with a shared key, then: a `Rewrite` whose `RewriteOf` is in V swaps that
    one value (a no-op if the two are equal ordinally). Anything else is a no-op with `Info` `AlreadyHolds` (argument:
    the stored value). This rule is the same for single- and multi-valued attributes, and it is the walk's rule (D10),
    so the preview cannot contradict the walk. `AttributeEdit.Add` (AttributeEdit.cs:58), which compares exact strings,
    is not used here.
  - Otherwise `Replace` gives [value]. `Add` gives V + [value], with `Warning` `SecondValue` when V is not empty. A
    `Rewrite` whose `RewriteOf` is gone gives the error `Changed`: *The stored value changed since the walk read it – go
    Back*.
  - Every result is emitted as **one `Replace` change of the whole value set** (old V → new set), including Add.
- **Why `Replace` of the whole set.** The executor sends `Replace` as a compare-and-swap (`OptimisticConcurrency`: a
  strict delete of the old values and an add of the new set). If a value it read was changed or removed meanwhile, or
  the same card was added meanwhile (attributeOrValueExists), the step fails as a conflict, and *Retry failed* re-plans
  it. It never reports success over someone else's change. `AddValues` is not used: it goes with the permissive control
  (BatchExecutor.cs:740). A card that someone else added meanwhile would count as written, and Undo's `RemoveValues`
  (RollbackPlanner.cs:287) would then remove their value.
- **Validation.** The values are taken **verbatim**: no trimming, no formula-protection removal, no `|` splitting. Then
  come `ValueRules` (D11), `PlanValidation.ValidateAttributeChangesAsync` (schema, single-valued, length, `NotWritable`
  from `allowedAttributesEffective`) and the AdminSDHolder warning.
- **Uniqueness** (when `Uniqueness` is set). One paged search, `(&<scope>(<attribute>=*))`, and the keys of every stored
  value.
  - A key shared with an assignment's value on another object gives the error `InUse`, or `InUseOtherFormat` when the
    match came through another reading. The arguments are the holder's name and DN and the stored value; the value is
    left out for a secret attribute.
  - "Another object" is decided by `objectGUID`, not by DN as PlanValidation.cs:267 does.
  - A key shared by two assignments gives `DuplicateInBatch`. No-op assignments are not counted.
- **Warnings.** Each of `WarningCodes` becomes `ValidationIssue(Warning, code)` with no arguments. It is localized
  through `Issue.<Code>` (`DisplayNames.IssueText`). So *Typed by hand*, *Replaced*, *Moved*, *Digits only*, *Unusual
  length* and *2 cards* show in the preview's Warnings filter, the last place where 50 rows are checked.
- **The plan.** `ObjectPlan.SourceRow` is the person's index in the walk. `ChangePlan.Title` is `request.Title`, so the
  rollback plan is titled *Rollback: Assign cards (serialNumber)*. The planner is registered next to `ICsvImportPlanner`
  (`ServiceCollectionExtensions` `TryAddSingleton`, `AppHost`) and added to `BatchEngines`.
- **Why a new planner:** Phase 3's spreadsheet editor needs exactly this ("one value per object, into the preview").
- *Not taken:*
  - An in-memory `CsvTable` through `ICsvImportPlanner`. It is hard-titled *CSV import*, replaces multi-valued
    attributes, trims and strips cells, and checks uniqueness only for `sAMAccountName`/UPN/`mail`.
  - Calling `IChangePlanner` once per person and merging the plans. That loses the batch-wide checks.
  - A list of equivalent strings per assignment (the first draft). It fed only the uniqueness search, and not the
    planner's own check of what the person already holds.

- *As built (unit 1):*
  - Without `Uniqueness` the "already holds" check uses an `ExactValueKeyer`: case-exact for CaseExactString,
    case-insensitive otherwise, like the program's other value comparisons (`ValueComparers.ForMatching`) – also for
    PrintableString and IA5, which Samba (see D12) and the AD syntax table match case-exactly. The card walk always
    passes `CardUidKeyer`. The uniqueness check also needs `PlanningOptions.CheckUniqueness` on.
  - `InUse` when some shared key has the same reading on both sides, otherwise `InUseOtherFormat`. The reading argument
    is the stored value's reading of the best pair: the same reading first, then the most natural reading of the assigned
    value (the keyer's order: hex, hex reversed, decimal, decimal reversed), then of the stored one. Arguments: name, DN,
    stored value (`SecretAttributes.Mask` for a secret attribute), reading token (`hex`, `decimal-reversed`, `exact`,
    `text`). Unit 2 localizes the token in the preview text; until then `Issue.InUseOtherFormat` shows it raw.
  - Not counted for `DuplicateInBatch` or `InUse`: *Already holds*, `Changed`, and rows that are not planned (not found,
    another kind, a GUID twice). An assignment that fails validation (`NotWritable`, `TooLong`, an invalid character) has
    a change and is counted, as D13 exempts no-ops only.
  - `AlreadyHolds` is an object-level `Info` with the stored value as its argument; the object's `NoChange` note is left
    out. A Rewrite whose `RewriteOf` is gone while the card is still stored in another format is `AlreadyHolds` (the
    first rule), not `Changed`.
  - An issue that `ValueRules` and `PlanValidation` both report (same severity, code and attribute, e.g. `TooLong`) is
    kept once, with the first text. The walk's warning codes are object-level warnings without an attribute; *2 cards* is
    the planner's own `SecondValue`, so the walk sends no code for it.
  - A GUID not found keeps the walk's DN on its row. The `Issue.<Code>` texts of the new codes (both languages) are in
    unit 1 already, because `LocalizationTests` requires a text for every `IssueCodes` constant; `CardIssueCodes.All` was
    added to the same test.
  - `FakeSchema.Create(…, caseExactSerialNumber: true)` gives `serialNumber` the CaseExactString syntax, the fake's only
    lever for case-exact matching.
- *As built (unit 2a):* `SourceRow` is the row's `Number` (1-based, like `ObjectPlan.SourceRow` and the bulk planner;
  the preview shows *#N* and hides 0); unit 3's *Retry failed*, the close question and Back match it to the row's `Number`
  (`ValueAssignment.SourceRow` = `ObjectPlan.SourceRow`).
- *As built (unit 5):* a different value another operator added meanwhile is no conflict: the strict delete names only
  the values the plan read, so the step succeeds and that value stays next to the card (in a multi-valued attribute;
  `ValueAssignmentExecutionTests.AWholeSetSwap_KeepsADifferentValueAddedMeanwhile_NextToTheCard`). The guide says so.

**D14. Execution, audit, undo, close, session end.** Through the batch editor unchanged: `Coordinator.ExecutePlanAsync(
plan, ChangeTitle, RequireSession(), …)` under `ExecutionStatus`.
- **Executor:** every step is a compare-and-swap (D13). Stop finishes the object in progress. Each step goes to the
  in-memory `IAuditLog`.
- **Undo:** `IRollbackPlanner` turns each `Replace` back into the old values. When the person had no value before, that
  is a `Clear` of exactly the card. Both are compare-and-swap, so Undo fails rather than remove a value someone else
  wrote since. Values that others added meanwhile stay.
- **Close:** D-A as the batch editor in edit mode – **three** answers (*Stop and close*, *Close and continue in the
  background*, *Don't close*); nothing must stay with the window. While a scanned row was not executed,
  `CanCloseCoreAsync` asks *Discard 7 scanned cards that were not written?* (`ConfirmAsync`, destructive, on the pattern
  of the generated passwords, `BatchEditorViewModel.cs:378`). The question offers *Export the list first*.
- **Session ended:** the rows stay visible and scanning stops. The guard stays on, so stray reads still go nowhere.
  *Export the list…* writes the names, logins and card values as an operator export; the export dialog says that the
  file holds card values. This rescues the work of a long walk. The values are dropped on `Dispose`.
- **After the results** *Back* returns to the walk, which re-reads the current values and the assigned cards. Executed
  cards are then *Has a card*.
- *As built (unit 2b):* the walk has `EndSession()` (rows kept, scanning stopped, reads ended, the session-ended note;
  it drops the assigned-card index of D12, rows still *Checking…* become *Not checked* and checked rows keep their
  check, an *In use* holder included – fix round 3; also when the session ends while a settings save is awaited, and a
  read's failure with its Retry leaves the status line – fix round 4; a read of the people or of the cards that fails or
  is stopped and resumes only after the end, as when the DC dies, writes nothing – fix round 5), `ReadAgainAsync()` for
  Back from the results, `ScannedCount` (the summary's count; unit 3's close question counts `CardsToWrite` instead) and
  `BuildAssignmentRequest()` (title, `CardUidKeyer`).
  The export of the list, the close question and dropping the scans of executed rows after Back are unit 3 (the batch
  editor knows what was executed). For unit 3's export: when the session ends while an *Apply* of another attribute
  awaits the read of its values, `Attribute` is already the new one but `ArePeopleRead` stays false, and the rows keep the
  current values, *Has a card* and *Keep the old card too* judged against the old attribute; the export must not present
  them as values of the new one.
- *As built (unit 3):*
  - **The close question.** `IDialogService.ConfirmAsync` has two answers, so the question is a new
    `ConfirmWithAlternativeAsync(title, message, alternative, destructive)` → `ConfirmAnswer` (*Yes*, the alternative,
    *No*; destructive: Enter and Esc decline, a dialog that cannot be shown answers *No*). The App shows it with the
    message dialog's existing third button. *Export the list first* exports, and the window closes only when the file
    was written; a cancelled save keeps it open.
  - **What counts as not written.** The walk's `CardsToWrite`: a card of this walk on a person found and not skipped, unless
    the person already holds it. The batch editor takes out the rows an execution of this window wrote (`SourceRow` of a
    succeeded or partly succeeded object; a succeeded undo puts them back, an undo of that undo takes them out again –
    fix round 1) and the rows of the plan being executed. So
    during an execution the question asks only about the cards outside its plan: *Close and continue in the background*
    leaves the others to the run, whose failures the connection reports, and *Stop and close* leaves the cards it did not
    reach unwritten without the question – the D-A
    question named the run, and the stop is that answer. An undo has no rows in flight: until it ends its rows count as
    before it, so *Close and continue in the background* during an undo lets it take cards back without asking about them
    (the D-A question named the undo, and continuing it is that answer), and during an undo of an undo the question still
    counts the cards it writes again.
  - **The session ended during *Apply* of another attribute.** The walk keeps the attribute whose values the rows hold
    (set when a read of the people succeeds). While it is not `Attribute`, *Already holds* is not trusted: the question counts
    those cards, and the export lists them. The export has no column that depends on the values (no current values, state,
    *Keep the old card too* or markers), so nothing in it is judged against the old attribute.
  - ***Export the list…*** is a command of the batch editor (`ExportCardListCommand`). It is enabled whenever there are cards
    not written, not only after the session ended, and it is told whenever that changes – also when an execution starts and
    when it ends, after its results (fix round 1). The file has the people list's own headers *Person* and *Logon name* and
    *Card (serialNumber)* (`Cards.ExportColumnCard`, with the walk's attribute). Each row has the name, the login and the
    value as the walk would write it. The file name is `cards-yyyyMMdd-HHmm.csv`, and formulas are protected as in every
    export. The save dialog has room for its title only, so the note that the file holds card values follows in the
    notification of the saved file, as the Readiness export's note does.
  - **Back after an execution.** The walk's `DropWrittenCards` removes the scans of the written rows, the steps of *Undo
    last scan* that touched them, and the Replace question, the *Move it here* offer and the late-conflict notes about
    them. Then `ReadAgainAsync()` runs. Back from a preview with no execution since reads nothing. After the session ended,
    Back changes no row, and the written rows stay out of the question and the export. The repeated-read memory is kept:
    the last card read, written or not, is still dropped quietly when it is read again before another card.
- *As built (carry-over):*
  - **No read after the end.** `ReadAgainAsync()` (and the first read) returns at once when the window closed or its session
    ended: no row turns *Checking…*, nothing is read and no index is held again (D12) – Back's own guard is no longer the only
    one.
  - **A card the plan finds in the directory.** A row whose last card plan (Preview or *Retry failed*) was a no-op – the
    person holds the card already (D13, *Already holds*), though the walk did not know, e.g. another operator wrote it
    meanwhile – is no card not written: the question does not count it and the export leaves it out, as long as the row
    keeps that card for that attribute (the row's choices, *Keep the old card too* and *Store in the chosen format*, are
    not compared). A later plan in which the row is a change, or an error, counts it again. The batch
    editor keeps, per row number, the attribute and the value that plan checked (memory only, dropped by `Dispose` – a plan
    that ends after it notes nothing, carry-over fix round 2 – and by Back after an execution, whose read of the people
    decides again – carry-over fix round 1).
  - **Close and continue, then No.** The window's own question comes before the run leaves the window (D-A): *No* at the
    cards question, or *Export the list first* with the save cancelled, keeps the window and the run with it – its results
    come back to the window.
  - **The dialog.** `DialogService.ConfirmAnswerOf(confirmed, answer)` (App) is the mapping of
    `ConfirmWithAlternativeAsync`: the third button *Alternative*, *Yes* *Yes*, anything else (*No*, Enter, Esc, the title
    bar's close) *No*.

**D15. Status line and announcements (V2).** The window keeps its one line.
- **The hosted source owns `Status`** (a `PageStatusHolder`). It is `SourceStatus`, and it is in front while Edit is
  shown, like `CsvImport.Status`.
- **At rest** it says `SetIdle` *12 people: 7 cards scanned, 1 needs attention, 4 left*, with plural forms through
  `PageStatusText`. It adds *3 selected objects are not users* when that applies.
- **Reading** is `Status.Begin(L.Cards.Reading)` with its token: first *Reading 12 of 300*, then *Reading the cards
  already assigned (serialNumber) – 3 200 read*. Stop gives control back at once, and a failure gives
  `PageStatusText.Failure` with Retry.
- **Planning and execution** use the batch editor's own line, unchanged.
- **Per-scan feedback is not a status operation**; it would flash every two seconds. It is the row pill, the Last line
  and the notes under the scan box:
  - a rejection or conflict: `Ad.Note.Error`, assertive live region;
  - *Digits only*, a late conflict, a stray scan, the question: `Ad.Note.Attention`, assertive;
  - the ready note: `Ad.Note.Info`, polite.
  
  WPF raises no live-region event by itself, so the code-behind announces them as LogonHoursWindow.xaml.cs:65 does.
- `PageStatusLog` carries keys, counts and codes only – **never a card value, a name or a window title** (rule 1).
- Tests use `StatusRecorder`/`Said`, `HeldDirectoryCall` and `TestWindowHost` (`v2-status-controls.md`).
- *As built (unit 2a):* `CardWalkText.Summary` names the needs-attention, replaced and skipped rows only when there are
  any; the people, scanned and left counts always (*12 people: 7 cards scanned, 4 left* when nothing needs attention).
- *As built (unit 2b):* the summary and the reading texts are those of unit 2a; the log copies are `Cards.ReadingPeople
  (done, total)`, `Cards.ReadingCards (count)` and the stopped and failed keys with a result code. A tone also raises
  `FeedbackGiven` (the flash) when *Sounds* is off. The photo is read with `GetAsync(thumbnailPhoto)` for the current and
  the next person waiting, cached for those two only, and handed to the UI thread through the dispatcher.
- *As built (carry-over):* the walk follows `ILocalizer.CultureChanged` as the bulk creation wizard does, and unsubscribes in
  `Dispose` (the localizer is application-wide, the window scoped). In the new language: the rows' texts, the notes and
  questions built from the walk's own texts and arguments (a `CardWalkNote` keeps how to build itself again: the rejections
  of the walk's state, the repeated read, the stray-scan, no-line-end and session-ended notes, *Already scanned for* with
  *Move it here*, the *In use* note, the findings of the checks across scans, the *Digits only* note, and the Replace and
  digits-only questions with their buttons), the late conflicts, the attribute choices (while the window has its session;
  without one the schema is empty and the list stays as it was – carry-over fix round 1), the settings pane's own texts
  (Apply, the error, the notes, the example), a lasting stopped or failed read with its Retry, the summary and the titles. A
  rejection whose reason was built for its line (parse, value rule, fixed width, the removal notes of *It sends decimal* and
  *Undo*, the error of a line the walk could not handle) keeps its language until the next note; the check scan and the
  settings pane's option lists keep the language they opened in.
- *As built (unit 4a):* the notes and the question are a template that takes the style of the note's kind and the live
  setting (polite for *Info*, assertive for the others); the ready note is polite. The view announces the note and the
  question when they appear or change, the ready note when its words change, each late conflict when it is added (its
  `ConflictText`, assertive), the check scan's problem (a random ID, an unstable reader) and the settings pane's error when
  they appear (both assertive) – `CardWalkView.Announce`, as LogonHoursWindow.xaml.cs raises the event, but with the element
  chosen in the deferred callback after the layout has run: a note's host is collapsed and empty until the first note, so
  its text exists only then (verification round 1). An element not shown by then is not announced. `LastAnnounced` and
  `Announced` tell the tests what was announced, also without a screen reader.
- *As built (unit 4b):* the ready note follows the window's activation (`HasKeyboard`) and is announced when its words
  change; on the steps after Edit the walk's note is the window's `CardsStepNoteText` (assertive), announced by
  `BatchEditorWindow` when the note appears (`CardsNoteAnnouncements` for the tests).

**D16. Settings** (`CardAssignmentSettings` on `AppSettings`, with `Normalize()`, on the pattern of `ComparisonSettings`).
- **What it keeps:**
  - the attribute name and *Also people who already have a card*;
  - the input: Hex/Decimal, prefix and suffix, *Accept other lengths*, *End lines after a pause*;
  - the output: encoding, byte order, separator, padding and fixed width;
  - the typed entry's format, *Sounds*, the scan gap and the confirmed choices (D6).
  - Later it will also keep the source kind, the PC/SC reader name and the COM port.
- **Never:** a scan, a UID, the last preview, a DN-to-card pair, a photo or a window title.
- *As built (unit 2a):* `AppSettings.CardAssignment`: `Attribute`, `IncludePeopleWithCard`, `Format`
  (`CardFormatSettings`: the input and output of D8), `Confirmed` (a copy of `Format`, null until the first check scan;
  *End lines after a pause* counts as an input choice, as D8 lists it), `TypedEncoding`/`TypedByteOrder`, `Sounds` and
  `ScanGap`. The enums are read tolerantly (an unknown name, a null or an undefined number gives the default instead of
  a corrupt file: the first member, which is the default, and for `TypedEncoding` decimal through
  `TypedEncodingJsonConverter`).
  `Normalize`: the attribute must be an LDAP descriptor (else `serialNumber`), the prefix and suffix lose control
  characters and are cut at 16 characters, the fixed width and the gap (30–100 ms) are clamped. A test lists every
  property, so nothing that holds scanned text can be added unseen. `NeedsCheck` compares the fixed width only with the
  fixed padding, the one padding that uses it.
- *As built (unit 2b):* the walk keeps its own copy of these settings, taken when the window opens and changed only by
  its own Apply, check scan, format offers and typed entry (each saved to the shared settings too): another card window's
  Apply does not change the format of this walk's cards.

**D17. Card sources later: `ICardSource` (Core, no Windows types).** The view model reads every source in the same way.
Keyboard emulation is a `KeyboardCardSource` (Presentation), fed by `SubmitLine` through a `Channel`.

```csharp
namespace AdMng.Core.Cards;
public interface ICardSource : IAsyncDisposable
{
    CardSourceKind Kind { get; }            // Keyboard, SmartCard, SerialPort
    string Name { get; }                    // "Keyboard", "Elatec TWN4 CCID 0", "COM5" - never a card value
    IAsyncEnumerable<CardRead> ReadAsync(CancellationToken cancellationToken);
}
public sealed record CardRead(string RawText, CardUid? Uid, CardReadOrigin Origin, DateTimeOffset At)
{
    public override string ToString() => $"CardRead {{ Origin = {Origin}, Length = {RawText.Length} }}";
}
public enum CardReadOrigin { KeyboardScan, KeyboardTyped, SmartCard, SerialPort }
```

- A later stage (6) adds `src/AdMng.CardReaders` (net10.0, Windows only at run time, used by the App only, never shipped
  with the Watchdog), on the pattern of `AdMng.EventLogs`.
  - **PC/SC** uses `winscard.dll` through `[LibraryImport]`: `SCardEstablishContext`, `SCardListReaders`,
    `SCardGetStatusChange` (with `\\?PnP?\Notification`), `SCardConnect` and `SCardTransmit` `FF CA 00 00 00` (the UID in
    card order, then `90 00`). Stop is `SCardCancel`. This source gives exact bytes in card order and has no focus,
    layout or timing problems. It needs the TWN4 CCID firmware.
  - **COM** uses `System.IO.Ports`, which is already a transitive dependency at 10.0.15. A direct `PackageVersion`
    entry at 10.0.15 or later is needed. It reads lines ending in CR, and its lines go through the same parser as D7.
  - An `ICardSourceFactory` (in `CardServices`, D2) lists the sources. The settings keep the source kind and the reader
    or port name.
- **RDP.** Remote Desktop redirects smart-card readers (PC/SC) by default, while keyboard timing over RDP is unreliable.
  If the operators work through a jump host, the PC/SC source should come next (section 7, question 4).

## 3. Rules 1–6

1. **Nothing on disk.** The UIDs, rows, assigned-card index, photos and preview live in the view model only. The
   guard's text snapshot (D5) lives for under a second. They are dropped on `Dispose`. When the session ends, the rows
   stay readable in memory until the window closes, as previews and results already do. The settings hold choices and a
   timing only (D16). The diagnostic log gets templates without arguments that hold values. Exports happen only on the
   operator's command (the list, the preview or results export, *Copy PowerShell*). The audit log and the PowerShell
   history stay in memory.
2. **Passwords.** There are none, and the guard never reads a `PasswordBox`. Records that carry card values override
   `ToString()` all the same: `CardRead`, `CardUid`, `ValueAssignment`, `CardAssignmentRequest` (a count only).
3. **Escaping.** Every filter is built with `LdapFilter` (`Equal`, `Present`, `And`), and GUIDs use `EqualGuid` or the
   binary-filter helper. A value never goes into a filter or DN by concatenation. The per-scan check uses no filter at all.
4. **One DC per session.** The people read, the assigned-card read, the photos, the plan and the execution all use the
   window's `RequireSession()`. There is no GC and no second DC. Replication lag is documented.
5. **Every write through the change-plan pipeline.** There is one `ChangePlan` per Preview, from
   `IValueAssignmentPlanner`, then `IBatchExecutor` through the coordinator, with preview, validation, audit and undo.
   The guard (D5) keeps scans from reaching the windows that write without a preview.
6. **UI never blocks.** Reads and planning are async with tokens, and Stop works at once. The people list is
   virtualized. Parsing, formatting, the index lookup and the guard's checks are pure and synchronous (microseconds).

## 4. Strings, docs and NEXT.md

- **Strings.** Every visible string goes into `Strings.resx` and `Strings.pl.resx` through `L.Cards`: the command, the
  window title, the step texts, states, markers, notes, questions, actions, the format names and examples, the settings
  labels, the check scan, the close question, and the new `Issue.<Code>` texts (`InUse`, `InUseOtherFormat`,
  `AlreadyHolds`, `SecondValue`, `Changed`, and the walk's warning codes). Polish: *Przypisz karty…*, *Przypisywanie
  kart – 12 osób*, *Gotowy – zeskanuj kartę: Jan Kowalski*.
  *As built (unit 2a):* `L.Cards` has 183 keys and `CardWalkText` builds 53 more (states, markers, readings, parse and
  value-rule rejections, line checks, format names); counts take the three Polish plural forms, and texts with a
  character count avoid a plural noun (*Liczba znaków: 17 – …*). The issue texts were added with unit 1.
  *As built (unit 4a):* the window adds no string – its texts are the keys of unit 2a; no text it shows has an underscore, so no
  button gets an access key (`XamlSourceTests`). The `NEXT.md` section *Nowe: Przypisywanie kart RFID* is unit 4a's, with a TODO
  comment for the guide's link (unit 5).
  *As built (unit 4b):* no string either - the notes of the keyboard and the guard are the keys of unit 2a. `NEXT.md` got three
  bullets in the card section: the keyboard and the reader, a read into another window of the program, the tones.
- **The guide pair**, `docs/KARTY.md` and `docs/en/CARDS.md`, gets a new `DOC_NAMES` entry in
  `tools/docs/check_docs.py` and a new entry in the list at the top of `CLAUDE.md`. It covers:
  - the flow: the check scan, the walk, Undo last scan, Replace, the preview;
  - setting up the TWN4: keyboard firmware, a line end, hex, card order, no prefix, and the number of bits (a fixed
    32-bit output cuts 7-byte UIDs); a table mapping the TWN4 output settings to the program's settings;
  - matching the number printed on a card, and *Compare with a stored card*;
  - keeping the card stack away from the reader. The TWN4 reads through several centimetres, so the second card of a
    stack can be read and assigned to the wrong person; the window only finds out when that card is scanned again;
  - the keyboard: the card window must be in front. Scans into other AD_MNG windows are stopped (D5); scans into other
    applications are not, and a missing program tone tells. Over RDP keyboard timing is unreliable (D17);
  - what the duplicate check covers: one attribute, persons, one domain, only values the operator may read, the
    ambiguity of digits-only values (D12), replication, two windows at once;
  - security: a MIFARE Classic UID can be copied onto "magic" cards, so a door system should not trust the UID alone.
    Readability is worded as *"in a default domain, every authenticated user can read `serialNumber`, through the
    inherited read permissions (for example of Pre-Windows 2000 Compatible Access)"* – the lab first reads
    `serialNumber`'s `PropertySetGuid` (unit 1) before the guide says anything about property sets. The Watchdog
    reports changes of `employeeID`/`employeeNumber`, not of `serialNumber`.
- **README pair.** One bullet in *Everyday administration* / *Codzienna administracja*, linking to the guide (Polish to
  `README.pl.md` and `docs/KARTY.md`).
- **PILOT pair.** A scenario in 3.1 of `docs/en/PILOT.md` / `docs/PILOTAZ.md`:
  - 10 users with a TWN4 in keyboard mode, starting with the check scan and *Compare with a stored card*;
  - a duplicate check against a card already stored in reversed decimal and in lower case;
  - Undo last scan, a repeated read, a stray read with a property sheet open, a stray read on the Preview step;
  - undo of the batch;
  - the RDP timing (the *Typed by hand* marker and the learned scan gap);
  - whether `serialNumber` equality matching is case-sensitive on Windows AD (informational: nothing depends on it now);
  - the time of the assigned-card read on the largest domain available.
- **`docs/releases/NEXT.md`.**
  - A section *Nowe: Przypisywanie kart RFID*, with **Gdzie:** (Action menu and list context menu → *Przypisz karty…*),
    the abilities, and the *Serial number* name (D9: the attribute's name where the forest has no display specifier, and
    the column chooser's fallback list) (unit 4).
  - *Znane ograniczenia* (unit 5): keyboard emulation only; the card window must be in front; scans into other
    applications cannot be stopped; the check covers one domain, persons and replication; digits-only values can match
    in two readings; no Wiegand formats; nothing seen with a real reader in CI.
- **`docs/dev/README.md`.** A row in *Planned*, moved to *Built* with an as-built block at the end of the build.
- *As built (unit 5):* the guide pair `docs/KARTY.md` / `docs/en/CARDS.md` has ten chapters with the same headings: where
  the command is; the reader (the TWN4 table, the keyboard layout); the walk (the check scan, scanning, corrections, the
  cards already assigned, people who already have a card, preview, execution and undo, closing, the export and the end
  of the session); the printed number (the D8 table, the check scan, *Compare with a stored card*, *Type a number…*);
  the settings pane; the card stack; the keyboard and the guard; what the duplicate check covers; security; limitations
  and pilot. Every button, note and setting is quoted from `Strings.resx` / `Strings.pl.resx`. The TWN4 table names what
  the reader sends (hex or decimal, the byte order, the whole UID or 32 bits, leading zeros, a prefix, the line end, the
  beep), not the names of Elatec's settings, which nobody has checked (section 1); the guide says so and leaves them to
  the pilot. "Persons" is spelled out as users, inetOrgPerson and contacts (`objectCategory=person`, D12). The security
  wording is section 4's, followed by the lab's findings (no property set, not indexed, not in the GC) as not yet
  confirmed on Windows AD. `DOC_NAMES` has the pair; the entry in the list at the top of `CLAUDE.md` was left to the owner
  (this unit did not change `CLAUDE.md`). The README pair has its bullet after *Mail (Exchange)* and a row in its
  *Documentation* table. The PILOT pair got a card reader row in its environment table and the scenarios A12–A17 in 3.1
  – the check scan with *Compare with a stored card* and ten users (A12), the duplicate check (A13), the corrections and
  stray reads (A14), the undo of the batch (A15), the RDP timing (A16), the read time (A17) – followed by a block of what
  only Windows domain controllers and the reader settle: who can read `serialNumber` and its property set, the case of
  its equality matching (the informational item above), and the TWN4 setting names in Elatec's tool. `NEXT.md`: the
  guide link replaced unit 4a's TODO, and four bullets under *Znane ograniczenia* cover the list above; the section's
  general TODO stays for the release, which may bring other features. `docs/dev/README.md` lists this note under the
  notes of what is built.

## 5. Tests

- **Core (Linux).**
  - `CardUidParserTests`: separators, case, odd length; prefix and suffix removed, and a line without them rejected;
    4/7/10 bytes accepted, 3/5/8/14 rejected (8 and 14 with the "two cards joined" hint), *Accept other lengths*; the
    decimal boundaries 4294967295/4294967296, 2^56−1/2^56 and 2^80; **a decimal reader in Hex mode** (8 digits accepted
    as *Digits only*, 9 and 10 rejected with the decimal hint); A–F in Decimal mode; empty line.
  - `CardUidFormatterTests`: the D8 table exactly, fixed width, *As sent*.
  - `CardValueReadingsTests` and `CardHolderIndexTests`: a value stored in lower case, `04-A1-B2-C3` while the setting is
    `:`, `4A1B2C3` (dropped zero), `A1B2C3` for `00 A1 B2 C3`, reversed decimal, padded decimal; the ambiguity example
    (`77705923`) reported with its stored value and reading; a self hit by GUID.
  - `CardLineChecksTests`: two digits-only lines in a row, mixed lengths, a common prefix, a joined line.
  - `ValueRulesTests`: strict PrintableString (the `AttributeFormatter` tests stay green on the shared set),
    NumericString, length. A CSV planner test with a non-strict ASCII PrintableString value stays green, since
    `PlanValidation` is unchanged.
  - `ValueAssignmentPlannerTests` on `FakeDirectorySession` with Polish names. `FakeSchema.Create(…, cards: true)` is
    opt-in (`serialNumber`: PrintableString, multi-valued, 1..64, on `person`), and `caseExactSerialNumber: true` makes
    the fake match it case-exactly, which proves that nothing relies on LDAP equality matching. The cases:
    - replace single-valued, and replace multi-valued (the default);
    - Add keeps the other values and warns `SecondValue`;
    - **Add with the same card stored as reversed decimal → no-op `AlreadyHolds`**, and the same for Replace;
    - Rewrite swaps only that value; Rewrite with `RewriteOf` gone → `Changed`;
    - every result is one `Replace` carrying the old values;
    - `InUse` through a value stored in lower case or with another separator; `InUseOtherFormat` for the ambiguity
      example; a self hit by GUID after a rename; `DuplicateInBatch` by key; a card moved within the batch is `InUse`
      on B;
    - `TooLong` for `employeeID` (17 digits), `NotWritable` (helpdesk), a contact GUID rejected;
    - `SourceRow`, `Title`, verbatim values;
    - warning codes become `Warning` issues with no arguments; for a secret attribute in generic use, no issue
      argument carries the value.
  - Executor and rollback: a compare-and-swap of a whole set fails as a conflict when the same card was added
    meanwhile, and does not succeed silently; Undo after another operator added a value keeps that value; Undo of a
    first card is a `Clear` of exactly the card.
  - The CSV planner tests stay green after the `ObjectKeyResolver` extraction.
- **Lab (Samba, `ADMNG_TEST_LDAP_*`).** `SchemaTests`: `serialNumber` allowed on user, multi-valued, upper bound 64;
  record `IsIndexed` and `PropertySetGuid`. Write a `serialNumber` in lower case; the presence search under
  `(objectCategory=person)` finds it; record the equality-match case behaviour in the as-built part; clean up. A planner
  round trip with undo.
  *As built (unit 1):* `SchemaTests.SerialNumber_IsAMultiValuedPrintableString_AllowedOnUsers` and
  `CardAssignmentLabTests` (random card values per run). Recorded: `IsIndexed` false, `PropertySetGuid` none, not in the
  GC; Samba matches `serialNumber` case-exactly. The planner round trip finds another user's card stored in lower case
  with dashes as `InUse`, writes, sees the reversed decimal of the written card as `AlreadyHolds`, and undoes.
- **Presentation (Linux).** `CardAssignmentViewModelTests` with the fake directory and a fake `IScanFeedback`:
  - list order kept; reading with Stop and Retry; scans rejected while reading;
  - a scan assigns and moves on, with the Last line and the accepted tone;
  - a repeated read is ignored silently – but not after another card, and not after Undo;
  - Undo last scan: a stack, restores a replaced scan, makes the person current;
  - after the end nobody is current and a scan is rejected;
  - a click selects without making current; Make current, Enter and double-click do make current; Previous; Skip;
    Remove card;
  - a scan on a person with a scan from this walk is held until *Replace* or *Keep*, other scans are rejected
    meanwhile, and *Replaced* is counted;
  - *Move it here*;
  - *In use* from the index, with stored value and reading; *Checking…* turning *In use* with the late-conflict note
    and the attention tone; an index failure gives *Not checked* and Retry;
  - people with a card skipped by default; when included: Replace by default, *Keep the old card too*, *Already holds*
    and *Store in the chosen format*;
  - a value too long rejected; scan versus typed by timing, including the learned gap; the typed entry with its own
    format, and a scan-speed line into it rejected;
  - the check scan: two different reads → random ID; *Compare with a stored card* picks the reproducing setting; the
    prefix offer; the confirmed choices saved, and no check when they are unchanged;
  - the digits-only question;
  - the settings pane: draft, Apply with the count text, Cancel; a format change re-renders with no directory call
    (`HeldDirectoryCall` sees none); an attribute change reads again;
  - a stray-scan report gives the note and the tone and changes no row; the markers reach `WarningCodes`;
  - the settings JSON holds no scanned text (unit 2b: the saved JSON after a walk and a check scan; unit 2a's
    `TheSettingsFile_HoldsNoScannedText` checks only the property list); the summary and its `PageStatusLog` hold no
    value, name or title (`StatusRecorder`);
  - the close question with unsaved scans; session ended keeps the rows and offers *Export the list…*.

  *As built (unit 2b):* `CardAssignmentViewModelTests` (the walk), `CardAssignmentIndexTests` (In use, Checking… and the
  late conflict, a failed and a stopped index read, the people read with Stop and Retry, the photo),
  `CardAssignmentSettingsPaneTests` (draft, Apply texts, no directory call, another attribute, the picker and its notes,
  the live preview), `CardAssignmentCheckScanTests` (the check scan, the settings file after a walk and a check, the
  digits-only question, the checks across scans) and `CardAssignmentEntryTests` (the typed entry, the stray report, the
  missing line end, D10 through the walk, the summary and its log, Sounds, the session end, Dispose, `ToString`), over
  `CardWalkHarness` (`B2Harness` with the cards schema). The close question and *Export the list…* are tested with the
  batch editor (unit 3).

  *As built (unit 3):* `CardBatchEditorTests` over `CardEditorHarness`, an editor made by a `DialogViewModelFactory` with
  `CardServices`. It covers the mode, the factory with and without `CardServices`, and preview → execute → results → undo
  (the Warnings filter, a line on the Preview step, the rollback). *Retry failed* plans only the failed row while a
  `HeldDirectoryCall` holds its lookup. Back after the results drops the written cards and reads again; Back with no
  execution does not. The close question has its answers (*No*, the export cancelled, *Yes*, *Export the list first*), and
  *Already holds* and skipped rows are not counted. The session end keeps the rows and the export works; a session that ends
  during *Apply* of another attribute counts and exports under that attribute. D-A has its three answers (*Close and
  continue in the background* with a card outside the plan, *Stop and close*, *Don't close*), and `Dispose` drops the walk.
  Fix round 1 added `UndoOfTheUndo_PutsTheCardBack_AndItCountsAsWrittenAgain` and
  `ExportTheList_AnnouncesItsState_DuringAndAfterAPartlyFailedExecution`. *Windows CI only:*
  `DialogWindowTests.TheConfirmationWithAnAlternative_HasThreeButtons_EnterAndEscDecline` (the dialog of the close question).

  *As built (carry-over):* the walk: `ReadAgain_AfterTheSessionEnded_ReadsNothing_AndLeavesTheRowsAsTheyWere`,
  `ReadAgain_AfterDispose_ReadsNothing`, `TheWalk_FollowsTheLanguage`, `TheWalk_LetsGoOfTheLanguageWhenDisposed` (a localizer
  that counts its handlers), `ALateConflict_AndTheInUseNote_FollowTheLanguage`, `TheLastLine_NamesNoCardThatWasRemoved`,
  `UndoLastScan_ACardThatNoLongerFitsTheFormat_IsRemoved_AndTheNoteSaysWhichAndWhy`, the Last line after *It sends decimal*
  removed a card, and `ItSendsDecimal_ChangesTheRows_BeforeTheSaveIsAwaited` (the in-memory settings store holds the save
  with `HeldSave`). The batch editor: `ACardThePlanFindsInTheDirectory_IsNoCardNotWritten_UntilALaterPlanSaysOtherwise`,
  `ExportTheList_AfterAnExecution_LeavesOutTheWrittenCards`, `BackAfterTheSessionEnded_ChangesNoRow`,
  `RetryFailed_ThenUndo_TakesBackOnlyTheCardOfTheRetry`,
  `ClosingDuringAnExecution_ContinueInTheBackground_ThenNoAtTheCardsQuestion_KeepsTheWindowAndItsRun` (*No*, and *Export the
  list first* with the save cancelled), the undo of a first card asserted as a `Clear` of exactly the card (a value another
  operator added survives), and the factory without `CardServices` asserted to give `SilentScanFeedback`. The tests-only
  ones were seen failing against a broken copy of the code (the export of `CardsToWrite`, Back without its session guard,
  an undo that does not flip the rows, the export alternative not awaited, the decimal rows changed after the save, a
  rollback that is no `Clear`). *Windows CI only:* `DialogWindowTests.TheConfirmationWithAnAlternative_HasThreeButtons_EnterAndEscDecline`
  now presses each button and closes the dialog by its title bar, and checks each answer through
  `DialogService.ConfirmAnswerOf`, the mapping `ConfirmWithAlternativeAsync` uses (the third button → *Alternative*, *Yes* →
  *Yes*, *No* – the default and cancel button, so Enter and Esc – and the title bar → *No*). Carry-over fix round 1:
  `ItSendsDecimal_ThenUndo_ACardOfAStepThatNoLongerFits_IsNamed`,
  `AfterTheSessionEnded_ANewLanguage_KeepsTheAttributeChoices`, and the no-op test ends with Back after another operator
  removed the card (the newer read counts the row again). Carry-over fix round 2:
  `ItSendsDecimal_ThenUndo_ACardOfAStepReadAgainByUndo_KeepsTheBytesItRead` (an input change back to hex after the Undo
  keeps the card), `ItSendsDecimal_ThenUndo_ACardOfAStepReadAgainByUndo_HasTheMarkersOfThatReading`,
  `ItSendsDecimal_ThenTheInputBackToHex_ThenUndo_ReadsTheCardAsHex_WithItsMarkers` and
  `AFailedReadOfThePeople_FollowsTheLanguage_WithItsRetry`.

  The batch editor in Cards mode: preview → execute → results → retry the failed rows (`HeldDirectoryCall`) → undo; D-A
  with three answers (`BatchEditorStatusTests` pattern). Shell (unit 4): the command is enabled only with users, keeps
  the list order and is in the palette.
- **UI (Windows CI, `ADMNG_UI_TESTS=1`).** `CardAssignmentWindowTests`:
  - The command opens the window (Owner, `ConnectionChrome`) with the focus on the scan box. A simulated
    `TextComposition` + Enter assigns.
  - A scan-speed line `04 A1 B2 C3` + Enter with the focus on *Skip*, the people list, the footer's *Close* or
    *Preview*, or an open context menu: the line is assigned, the Space stays in the line, and nothing is pressed,
    toggled or closed.
  - An isolated Space on a focused button still presses it.
  - An Enter+Tab suffix: the Tab is dropped and the focus stays.
  - Ctrl+Z undoes the last scan.
  - On the Preview step a scan-speed line + Enter with `ExecuteButton` focused executes nothing and shows the note.
  - The settings pane is open: a scan's fields are restored and Apply is not pressed.
  - The process guard: a scan-speed line + Enter into an open property sheet field restores the field and does not
    press OK, and the card window comes to the front with the note. Into the main list: no property sheet opens.
  - The IME is off; the ready note follows activation; the live region is raised.

  Also `XamlSourceTests` (the view list, Tr keys in both languages, the one `PageStatus` line) and `HostTests`
  (`CardServices` registered). `SmokeTest.RenderToolWindows` renders the batch editor in Cards mode with 2 users, the
  settings pane and the check scan.

  *As built (unit 4a):* Presentation (Linux): `AssignCardsTests` (enabled only with a user selected and its reason, disabled
  without a session, the people in list order with the others counted, in the palette after `object.batchEdit`, follows the
  selection), `TheCheckScan_IsToldOfThePeopleToCompareWith_OnceThePeopleAreRead` and
  `TheTypedEntry_OffersItsFormats_InTheLanguageOfTheWindow`; each was seen failing (missing members, then with the list
  order and the candidates' notification taken out). Windows CI only: `CardAssignmentWindowTests` – the command opens the
  window over its main window in its chrome, the scan box has the focus, a `TextComposition` per character + Enter assigns,
  the Ctrl+Z key binding of the scan box undoes it; the typed entry rejects a line at reader speed and assigns a slowly
  typed decimal number marked *Typed by hand*; every part of the step (In use with its details, the Replace question, a
  rejection with its offer, the typed entry, the check scan with readings, the settings pane) renders in light, dark and
  High Contrast without a binding error. `XamlSourceTests` lists the two views among the views without a status line and
  checks the card step's own rules (`TheCardStep_AddsNoStatusLine_…`); `HostTests` checks the registration.
  `UiTestContext.CreateAsync` takes a schema (`FakeSchema.Create(cards: true)`). Verification round 1 added (Windows CI
  only): a number pasted over a line at reader speed is typed and the next scan is a scan again; the first note of a window
  (a rejection) and a late conflict announce their own text, assertive – "the live region is raised" above, for the notes
  of the step. The rest of the UI tests above is unit 4b.

  *As built (unit 4b):* Presentation (Linux): `ANote_StaysOnItsStep_TheQuestionStaysWithTheWalk` (seen failing: the Edit
  step's rejection stayed on the Preview) and the walk's `Classifier` asserted in
  `UseThisFormat_AndConfirm_SetTheFormatAndTheLearnedGap_AndStartTheWalk` and `TheScanGapOfTheSettings_DecidesScanOrTyped`
  (seen failing: the member missing). Windows CI only: `CardScanInputTests` - a reader is simulated as Windows sends its keys
  (`SimulatedKeyboard`: key down, character, key up to the element with the keyboard focus, through the input manager, on a
  clock the test moves, so nothing sleeps), with the windows activated and the element focused for real: a line
  `04 A1 B2 C3` + Enter with the focus on the footer's Close, on *Skip*, on a row of the people list, on the footer's
  Preview and in an open context menu is assigned with its spaces and presses, skips, selects, makes current, previews or
  invokes nothing; the flash and the brief highlight; an isolated Space on *Skip* presses it; a rejected line flashes the error
  colour; an Enter+Tab suffix drops the Tab and keeps the focus, a later Tab is not dropped; Ctrl+Z with the focus on Close
  undoes the last scan; the IME is off in the scan box and the typed entry; on the Preview a line with *Execute* focused
  executes and writes nothing and the window shows and announces the note, which Back drops; with the settings pane open the
  prefix box and the input list get back what they held and *Apply* with the focus is not pressed; the guard - a line into a
  property sheet field restores it, OK is not pressed, nothing is written, the card window comes to the front with the note
  and the attention tone, a reader's Tab after it is dropped; a line into the main list opens no property sheet and says the
  selection is not restored; the ready note follows the activation and is announced; a reader that sends no line end is
  reported after 1 s and, with *End lines after a pause*, ended after 300 ms; the hook is on while a card window is open and
  off after the last one closed. `StrayScanRunsTests` (the run tracker without a window: reader speed against a person, 6
  against 4 characters, a late line end, a modifier, the Space, a password box, a list as one field, a combo box restored).
  `ScanFeedbackTests` (the WAV of every tone loads in `SoundPlayer`, the lengths and the pitches, muted, disposed).
  `HostTests` (`ScanFeedback` registered once, muted in a test run), `XamlSourceTests` (the window carries
  `b:CardScanInput.Walk`, the step does not; the window's card note is assertive), the smoke test (the card window has its
  behaviour and the guard is on).

## 6. Not in the first version

- The PC/SC and COM sources (`src/AdMng.CardReaders`, D17). A later stage, with its own plan, once the owner says which
  TWN4 firmware the organization uses (section 7, question 4).
- Detecting reads made while another application is in front (Raw Input, `RIDEV_INPUTSINK`). It needs Win32 HID code
  and identification of the reader, and it does not work over RDP, where the keystrokes arrive synthesized. The
  program's tone (D4) is the v1 signal.
- Random-ID detection during the walk (first byte `08` in card order). Keyboard emulation does not reveal the card
  order reliably; PC/SC does. v1 has the double read of the check scan (D6).
- An override for the ambiguous matches of D12, and *Move the card from its holder*: one plan that removes the card
  from the other object and assigns it here. Today the operator opens the holder and removes it there.
- Loading an exported list back into a new card window (D14).
- Tightening `PlanValidation`'s PrintableString check for every planner (D11), after the lab and the pilot show what AD
  rejects; it would need its own `NEXT.md` line.
- *Who has this card?*: scan to find the holder, for example as a Find dialog field.
- Lost-card removal by scanning (today: the batch editor's *Remove values* operation).
- Cards for computers or contacts. `serialNumber` is allowed on them, but v1 offers users only.
- Picking people inside the window (search) instead of from the list selection.
- Duplicate search over all candidate attributes and forest-wide.
- Wiegand and facility-code formats.
- Adding `serialNumber` to the attributes the Watchdog watches.

## 7. Open questions for the owner (with the answers this note assumes)

The owner did not answer the follow-up questions. Each answer below is the recommended one and is what the note builds;
the owner may change any of them.

1. **Which attribute does the door or badge system read?** Recommended: `serialNumber`, from *„i ma dodawać serial
   number”*. If the badge system reads another attribute (`employeeID`, an `extensionAttribute`), that becomes the
   remembered default.
2. **In which format does the badge system store or expect the number?** Recommended: if any card is already in AD, let
   *Compare with a stored card* (D6) find the format. If none is, use hex upper, card order, no separator.
3. **When a person already has a card, should the new one replace it or be added?** Recommended: replace by default (a
   lost card must stop working), with *Keep the old card too* per row (D10).
4. **Keyboard mode on a local PC, or PC/SC because the operators work over RDP or a jump host?** Recommended: keyboard
   emulation for v1 on a local workstation. If the work is done over RDP, schedule the PC/SC source next (D17), since
   RDP redirects smart-card readers and keyboard timing over RDP is unreliable.
5. **May a number be typed by hand?** Recommended: yes, through *Type a number…*, marked and warned in the preview. The
   alternative is to forbid typed lines.
6. **Users only, or also contacts or computers?** Recommended: users (and inetOrgPerson) only in v1.

## 8. Build plan

Each unit ends with 0 warnings, green tests and `tools/release/release.sh check` passing. Nothing is user-visible before
unit 4, apart from the `serialNumber` name of D9 (as built, unit 2a); unit 4 adds the menus and the palette entry and the
first `NEXT.md` paragraph.

**Unit 1 – Core: card values, the assigned-card index and the per-object value planner.**
- *Files:* `src/AdMng.Core/Cards/*`: `CardUid`, `CardUidParser` (4/7/10 rule, prefix and suffix), `CardInputFormat`,
  `CardOutputFormat`, `CardUidFormatter`, `CardValueReadings`, `CardHolderIndex`, `CardLineChecks`, `CardUidKeyer`,
  `CardIssueCodes`, `CardRead`, `ICardSource`.
- `src/AdMng.Core/Schema/ValueRules.cs`, with the strict PrintableString set moved out of `AttributeFormatter`.
- `src/AdMng.Core/Batch/ValueAssignment.cs` and `ValueAssignmentPlanner.cs` (kinds, keyer, whole-set `Replace`, GUID
  self-match, warning codes); `ExactValueKeyer`; `Batch/Planning/ObjectKeyResolver.cs` (extracted from
  `CsvImportPlanner`).
- The new issue codes; `Attr.SerialNumber`; registration in `ServiceCollectionExtensions` and `AppHost`;
  `BatchEngines`; `tests/AdMng.Testing/FakeSchema.Cards.cs` (with the case-exact option).
- *Tests:* the Core and lab tests of 5. *Windows CI only:* nothing beyond the usual full run.

**Unit 2 – Presentation: the walk.**
- *Files:* `BatchEditing/Cards/*`: `CardAssignmentViewModel` (current person, Last line, undo stack, replace question,
  repeated reads, end state, late conflicts, check scan, checks across scans, index read, settings draft and Apply,
  photo, stray-scan report), `CardPersonRowViewModel`, `KeyboardCardSource`, `KeyboardLineClassifier` (learned gap),
  `KeyTiming`, `CardAssignmentRequest`, `IScanFeedback`, `CardServices`.
- `Settings/CardAssignmentSettings.cs` on `AppSettings`; `Localization/L.Cards.cs` with the en/pl strings and the
  `Issue.<Code>` texts; the `DisplayNames` fallback.
- *Tests:* the Presentation walk tests of 5. *Windows CI only:* nothing – there is no view yet.

**Unit 3 – Presentation: the walk inside the batch editor.**
- *Files:* `BatchSourceMode.Cards`, `BatchEditorRequest.Cards` and the mode branches of `BatchEditorViewModel` (D2);
  the optional `CardServices` argument of `DialogViewModelFactory` and `BatchEditorViewModel`; session end (rows kept,
  *Export the list…*); the close question with *Export the list first*.
- *Tests:* the Cards-mode batch editor tests of 5 (preview → execute → results → retry → undo, D-A). `ConnectionLifetimes`
  gets no entry, because no scoped service is added. *Windows CI only:* nothing.
- *As built (unit 3):* `CardBatchEditorTests` over `CardEditorHarness` (section 5), with the two tests of fix round 1
  (`UndoOfTheUndo_PutsTheCardBack_AndItCountsAsWrittenAgain`, `ExportTheList_AnnouncesItsState_DuringAndAfterAPartlyFailedExecution`).
  The App got one dialog method, so *Windows CI only:*
  `DialogWindowTests.TheConfirmationWithAnAlternative_HasThreeButtons_EnterAndEscDecline`.
- *As built (carry-over):* the nits of the verifiers of units 2b and 3, before the window is built: the tests of section 5,
  `DialogService.ConfirmAnswerOf` (App) and its Windows-only test, nothing user-visible, so no `NEXT.md` paragraph.

**Unit 4 – App: the card step, the keyboard and the guard.**
- *Files:* the card step in `Views/BatchEditorWindow.xaml` (current person with photo, scan box, Last line, notes as
  live regions, people list with pills, buttons), the settings pane, the check scan view and the typed entry.
- `Behaviors/CardScanInput.cs` (D4) and `Services/CardScanGuard.cs` (D5: `InputManager` hook, restore, report).
- `Services/ScanFeedback.cs` (generated tones, `SoundPlayer`, flash hook) and the `CardServices` registration in
  `AppHost`.
- `Shell/ShellViewModel.Cards.cs` (command, state commands, palette descriptor);
  `b:CommandMenu.Id="object.assignCards"` in the Action menu (`MainWindow.xaml`) and the list context menu
  (`ObjectListView.xaml`); `SmokeTest`; `NEXT.md` *Nowe: Przypisywanie kart RFID*.
- *Tests:* the UI tests of 5, `XamlSourceTests`, `HostTests`, and the Shell tests (Presentation).
- *Windows CI only:* all of the WPF part. That covers focus and redirection on the real input stack, the `InputManager`
  hook across windows and popups, Enter never pressing a button, restore in another window, the IME off, the tones, the
  live regions, and rendering in light, dark and High Contrast.
- *As built (unit 4a):* the first half – the window and its entry points: `Cards/CardWalkView.xaml`,
  `Cards/CardSettingsView.xaml`, `Cards/CardLineInput.cs` (the line end of D4 only), the Cards step and *Export the list…*
  in `BatchEditorWindow.xaml`, `ShellViewModel.Cards.cs` and the two menu entries, the `CardServices` registration (silent),
  `SmokeTest.Cards.cs` (from `RenderToolWindowsAsync`), the first `NEXT.md` paragraph. Left for unit 4b:
  `Behaviors/CardScanInput.cs`, `Services/CardScanGuard.cs`, `Services/ScanFeedback.cs` (and its registration instead of
  `SilentScanFeedback`), `HasKeyboard` from the window's activation, the brief highlight and the flash, and their UI tests
  (section 5).
- *As built (unit 4b):* the second half: `Behaviors/CardScanInput.cs`, `Services/CardScanGuard.cs`, `Services/StrayScanRuns.cs`,
  `Services/ScanFeedback.cs` (registered in `AppHost` in the place of `SilentScanFeedback`), `Cards/CardLineInput.cs`
  (`Insert`, `End`, `Timing`), the flash and the brief highlight in `Cards/CardWalkView.xaml.cs`, the card note of the later
  steps in `BatchEditorWindow`, the walk's `Classifier` and its note dropped with a change of step (Presentation), the UI
  tests of section 5, three `NEXT.md` bullets. *Windows CI only:* all of it but the two Presentation changes.

**Unit 5 – Docs and closing.**
- *Files:* the guide pair `docs/KARTY.md` / `docs/en/CARDS.md` (with the `DOC_NAMES` entry and the `CLAUDE.md` list);
  the README pair bullet; the PILOT pair scenario; the `NEXT.md` known limitations; the `docs/dev/README.md` row; the
  as-built part of this note (with the lab's `PropertySetGuid`, `IsIndexed` and case results).
- *Tests:* `tools/release/release.sh check`.
- *Only the pilot confirms* (no CI can): the TWN4 output and timing in keyboard mode, also over RDP; the numbers printed
  on real cards against D8; the check scan and *Compare with a stored card* on real data; `serialNumber` matching on
  Windows AD; the time of the assigned-card read on a large domain.
- *As built (unit 5):* the files above (section 4 has the details); `tools/docs/check_docs.py` was seen failing first
  (*docs/en/CARDS.md: has no Polish twin*) and passes with both guides; `tools/release/release.sh check` passes. The lab
  tests of unit 1 were run again against the Samba DC and pass (`SchemaTests.SerialNumber_IsAMultiValuedPrintableString_AllowedOnUsers`,
  `CardAssignmentLabTests`). No product code changed. Fix round 1 added the Core theory
  `ValueAssignmentExecutionTests.AWholeSetSwap_KeepsADifferentValueAddedMeanwhile_NextToTheCard` (D13, with and without
  an old card); it passes without a code change, because only the guide was wrong. Section 10 is the as-built part.

## 9. Review

Two reviews of the first draft were taken into this revision.

**The blocking points, and where they are resolved:**
- Scans pressing buttons through Space, empty-buffer Enter, other text fields, and the Preview step (`ExecuteButton`
  below the threshold). Resolved by D4: one hook, input moved to the scan box from any element, the guard on every
  step. The settings moved into a pane with Apply (D8), and the Add/Replace radio is gone (D10).
- The same card on the person in another encoding (walk, planner and validation disagreed). Resolved by D10 and D13:
  one keyer rule for walk and planner, `AlreadyHolds` or an explicit Rewrite, and self hits by `objectGUID`.
- Hex mode accepting decimal lines and odd lengths. Resolved by D7 (only 4/7/10 bytes, the decimal hint) and D6 (the
  check scan, the digits-only question).
- Scans saving into other AD_MNG windows, and *Open* taking the keyboard. Resolved by D5 (the process-wide guard with
  restore) and D3 (*Open holder* pauses the walk); the property-sheet advice was removed from D1.
- Silent replacement and no undo of a scan. Resolved by D3: nobody current after the end, a click only inspects,
  Replace needs a confirmation, and *Undo last scan* is a stack.

**Improvements adopted:**
- the in-memory index of assigned cards instead of per-scan filters (D12);
- the stored value and the reading in conflict notes, and the ambiguity documented;
- Replace by default for people with a card;
- secret, confidential and `description` attributes dropped from the picker;
- no global PrintableString tightening; the shared strict set comes from `AttributeFormatter`;
- whole-set compare-and-swap, so Undo never removes another operator's value; the in-batch move documented;
- repeated reads ignored;
- the case-exact fake and the extra tests;
- the dependency path through `DialogViewModelFactory`;
- the security wording;
- the Last line;
- the program's own tones and flash;
- the check scan with *Compare with a stored card*;
- the settings locked behind Apply with a count;
- the checks across scans; the suffix swallowing; the window-level attachment;
- plan warnings from the walk's markers;
- late-conflict alerts;
- *Keep the old card too*;
- the typed entry with its own format and the learned scan gap;
- live regions, pills with text, scalable text, type-to-find kept;
- the RDP note; the photo; the card-stack warning;
- the walk kept after the session ends, with an export.

**Not adopted, and why:**
- *Backspace in an empty scan box as Undo last scan.* An extra Backspace while correcting a typed number would undo a
  scan. Ctrl+Z and the button are enough.
- *Scanning the same new card again to confirm a replacement.* A second read of the same card is exactly the repeated
  read the walk ignores. Only the *Replace* button confirms.
- *A test scan at the start of every session.* It runs only while the settings are unconfirmed, and on demand. The
  checks across scans (D6) and the length rule (D7) catch a reconfigured reader, and a scan per window adds up for
  daily use.
- *Making the "click here before scanning" note a focusable control.* It is a live region. Activating the window
  focuses the scan box, and typing anywhere in the window lands there, so there is nothing for a button to do.
- *Random-ID rejection by the first byte, with a new "card order" input setting.* Keyboard emulation does not reveal
  the card order reliably. The double read of the check scan finds random IDs without it (section 6).
- *Raw Input detection of reads into other applications.* Deferred to section 6: Win32 HID code, and it is blind over
  RDP.
- *An override for ambiguous conflicts.* With random UIDs they are very rare, and the note shows what is needed to
  decide (section 6).
- *`EventManager.RegisterClassHandler` for the guard* (suggested). `InputManager.PreProcessInput` does the same job; it
  can be unsubscribed and it also sees popups.

## 10. As built

**State.** Built on 2026-12-01 in the units of section 8 (1, 2a, 2b, 3, a carry-over unit, 4a, 4b and 5). The design of
sections 1–6 was built as written, with the recommended answers of section 7: `serialNumber` by default; the format found
by *Compare with a stored card*, else hex upper case in the card's order with no separator; a card **replaces** the
values of a person who has one, with *Keep the old card too* per row; keyboard emulation on a local workstation; typed
numbers allowed and marked *Typed by hand*; users and inetOrgPerson only. Where a unit had to choose, the decision carries
its *As built* line; this section is the whole in one text.

**What the program has.** *Assign cards…* (`object.assignCards`) in the Action menu, the object list's context menu and
the palette opens the batch editor in its fourth source mode, `BatchSourceMode.Cards`, whose first step, *Scan the cards*,
is the walk (`CardAssignmentViewModel` with `CardWalkView`): the people in the list's order, the check scan, the current
person with the photo, the *Last* line, *Undo last scan* as a stack, the Replace question, *Move it here*, the repeated
read, the checks across scans, the in-memory index of the cards already assigned (`CardHolderIndex`, one paged read of
`(&(objectCategory=person)(<attribute>=*))` on the window's session), the settings pane as a draft with *Apply*, *Type a
number…*, the tones and their flash. Preview plans the walk with `IValueAssignmentPlanner` (whole-set `Replace` as a
compare-and-swap, objects by `objectGUID`, `CardUidKeyer` for the same card in any format), and the batch editor gives
the rest unchanged: execution, *Retry failed*, *Undo*, the close question with *Export the list first*, *Export the
list…*, the end of the session. The keyboard is handled by `CardScanInput` on the window and by `CardScanGuard`, one
`InputManager.PreProcessInput` hook of the process that stops a reader's line in any other window of the program. The
settings (`CardAssignmentSettings`) keep choices and the scan gap only. `Strings.resx` and `Strings.pl.resx` have 244
`Cards.*` keys each, besides the `Issue.*` texts of the new codes.

**The lab (Samba, the unit 1 tests, run again for unit 5).** `serialNumber` is a PrintableString (2.5.5.5), multi-valued,
1..64, allowed on user and inetOrgPerson through `person`; searchFlags 0 (not indexed), no `attributeSecurityGUID` (in no
property set), not in the global catalog. Samba matches its equality case-exactly; nothing in the program depends on it,
because the index and the planner compare readings in memory. The read of the assigned cards finds a value stored in
lower case, and a planner round trip finds another user's card stored in lower case with dashes as `InUse`, writes a card,
sees its reversed decimal as *Already holds* and undoes.

**Tests** (test methods counted with a grep of `[Fact]` and `[Theory]` on 2026-12-01). Core, on Linux: `CardUidParserTests`
12, `CardUidFormatterTests` 5, `CardValueReadingsTests` 9, `CardHolderIndexTests` 11, `CardLineChecksTests` 9,
`ValueRulesTests` 8, `ValueAssignmentPlannerTests` 35, `ValueAssignmentExecutionTests` 6 – 95. Presentation, on Linux:
`CardAssignmentViewModelTests` 33, `CardAssignmentIndexTests` 20, `CardAssignmentSettingsPaneTests` 27,
`CardAssignmentCheckScanTests` 38, `CardAssignmentEntryTests` 31, `CardPersonRowViewModelTests` 32, `CardWalkTextTests` 20,
`KeyboardCardSourceTests` 8, `KeyboardLineClassifierTests` 16, `CardAssignmentRequestTests` 6,
`CardAssignmentSettingsTests` 15, `CardBatchEditorTests` 24, `AssignCardsTests` 5 – 275. Lab: `CardAssignmentLabTests` 2
and the `serialNumber` case of `SchemaTests`. Windows CI only: `CardAssignmentWindowTests` 5, `CardScanInputTests` 12,
`StrayScanRunsTests` 6, `ScanFeedbackTests` 4, the card cases of `HostTests`, `XamlSourceTests` and `DialogWindowTests`,
and the smoke test (the card window with its behaviour and the guard). Everything of the WPF part – focus and redirection
on the real input stack, the hook across windows and popups, Enter never pressing a button, the restore in another
window, the IME, the tones, the live regions, the themes – is checked by the Windows CI only, with a reader simulated key
by key (`SimulatedKeyboard`).

**The docs.** The guide pair `docs/KARTY.md` / `docs/en/CARDS.md`, the README bullet, the pilot scenarios A12–A17
(`docs/PILOTAZ.md` / `docs/en/PILOT.md`, 3.1) and the `NEXT.md` section *Nowe: Przypisywanie kart RFID* with its known
limitations.

**What the pilot must confirm** – nothing here has been tried with a real reader, real cards or a Windows Server domain:

- the TWN4's output and key timing in keyboard mode, also over Remote Desktop (the *Typed by hand* marker and the learned
  scan gap), and the names of its settings in Elatec's tool (section 1);
- the numbers printed on real cards against the table of D8;
- the check scan and *Compare with a stored card* on real cards and the values a badge system stored;
- `serialNumber` on Windows Server AD: who can read it (the security wording of section 4), whether it belongs to a
  property set, whether it is indexed, and whether its equality matching is case-sensitive (informational);
- the time of the assigned-card read on the largest domain available;
- how the window looks and sounds to a person: nobody has seen it on a screen or heard the tones yet.

**Left for later** – section 6 stands: the PC/SC and COM sources (`src/AdMng.CardReaders`, once the owner says which TWN4
firmware is used and whether the work is done over RDP), detecting reads into other applications, random-ID detection
during the walk, an override for ambiguous matches, loading an exported list back, *Who has this card?*, lost-card
removal by scanning, cards for computers and contacts, picking people inside the window, the forest-wide check, Wiegand
formats, the stricter PrintableString check for every planner (D11) and `serialNumber` among the Watchdog's attributes.
