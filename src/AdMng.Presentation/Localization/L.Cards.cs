namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Assigning RFID cards to users (phase 3, design note docs/dev/phase3-card-assignment.md section 4): the command, the
    /// window, the walk, its notes, questions and actions, the check scan, the settings pane, the status line and the close
    /// question. The dynamic families (states, markers, readings, parse and value-rule rejections, line checks, format names)
    /// are built by <see cref="global::AdMng.Presentation.BatchEditing.Cards.CardWalkText"/>; the issue texts of the plan are
    /// <c>Issue.&lt;Code&gt;</c> (<see cref="DisplayNames.IssueText"/>).
    /// </summary>
    public static class Cards
    {
        // ---- Command and window (D1, D2) ----

        /// <summary><em>Assign cards…</em> (palette <c>object.assignCards</c>, Action menu and list context menu).</summary>
        public const string Command = "Cards.Command";

        /// <summary><em>Select one or more user accounts</em> – the command's disabled reason (D1).</summary>
        public const string CommandDisabled = "Cards.CommandDisabled";

        /// <summary>The window title, plural forms: {0} = the number of people (<c>CardWalkText.WindowTitle</c>).</summary>
        public const string WindowTitleOne = "Cards.WindowTitleOne";

        /// <summary><em>Assign cards – {0} people</em></summary>
        public const string WindowTitleFew = "Cards.WindowTitleFew";

        /// <summary><em>Assign cards – {0} people</em></summary>
        public const string WindowTitleMany = "Cards.WindowTitleMany";

        /// <summary><em>Assign cards ({0})</em> – the change title (activity, audit, rollback): {0} = the attribute's LDAP name.</summary>
        public const string ChangeTitle = "Cards.ChangeTitle";

        /// <summary>Selected objects of other kinds, left out (D1, D15), plural forms (<c>CardWalkText.LeftOut</c>).</summary>
        public const string LeftOutOne = "Cards.LeftOutOne";

        /// <summary><em>{0} selected objects are not users</em></summary>
        public const string LeftOutFew = "Cards.LeftOutFew";

        /// <summary><em>{0} selected objects are not users</em></summary>
        public const string LeftOutMany = "Cards.LeftOutMany";

        /// <summary><em>Scan the cards</em> – the name of the first step in Cards mode.</summary>
        public const string StepWalk = "Cards.StepWalk";


        // ---- The current person, the scan box and the Last line (D3) ----

        /// <summary><em>Current person</em></summary>
        public const string CurrentPerson = "Cards.CurrentPerson";

        /// <summary><em>Nobody is current</em></summary>
        public const string NobodyCurrent = "Cards.NobodyCurrent";

        /// <summary><em>Person {0} of {1}</em> – {0} = the row number, {1} = the number of people.</summary>
        public const string Position = "Cards.Position";

        /// <summary><em>Photo of {0}</em> – the automation name of the photo: {0} = the person's name.</summary>
        public const string Photo = "Cards.Photo";

        /// <summary><em>Card number</em> – the label and automation name of the scan box.</summary>
        public const string ScanBox = "Cards.ScanBox";

        /// <summary><em>Last: {0} → {1} ({2} of {3})</em> – {0} = the card value, {1} = the name, {2} = the row number, {3} = the number of people.</summary>
        public const string LastLine = "Cards.LastLine";

        /// <summary>
        /// <em>Last: the card of {0} ({1} of {2}) was removed</em> – the Last line when the person of the newest step holds no card
        /// any more (<em>Remove card</em>, <em>It sends decimal</em>, <em>Undo last scan</em>): {0} = the name, {1} = the row number,
        /// {2} = the number of people. It never names the removed card.
        /// </summary>
        public const string LastLineRemoved = "Cards.LastLineRemoved";

        /// <summary><em>Undo</em> in the Last line.</summary>
        public const string Undo = "Cards.Undo";

        /// <summary><em>Undo last scan</em> (Ctrl+Z)</summary>
        public const string UndoLastScan = "Cards.UndoLastScan";


        // ---- The people list and a row's details (D3, D10, D12) ----

        /// <summary><em>People</em></summary>
        public const string People = "Cards.People";

        /// <summary><em>No.</em></summary>
        public const string ColumnNumber = "Cards.ColumnNumber";

        /// <summary><em>Person</em></summary>
        public const string ColumnName = "Cards.ColumnName";

        /// <summary><em>Logon name</em></summary>
        public const string ColumnLogin = "Cards.ColumnLogin";

        /// <summary><em>Department</em></summary>
        public const string ColumnDepartment = "Cards.ColumnDepartment";

        /// <summary><em>Job title</em></summary>
        public const string ColumnTitle = "Cards.ColumnTitle";

        /// <summary><em>State</em></summary>
        public const string ColumnState = "Cards.ColumnState";

        /// <summary><em>Card</em></summary>
        public const string ColumnCard = "Cards.ColumnCard";

        /// <summary><em>Notes</em></summary>
        public const string ColumnMarkers = "Cards.ColumnMarkers";

        /// <summary><em>Not found</em> – the pill of a person that could not be read (state Skipped).</summary>
        public const string StateNotFound = "Cards.StateNotFound";

        /// <summary><em>2 cards</em> (Keep the old card too), plural forms: {0} = the number of cards.</summary>
        public const string MarkerCardsOne = "Cards.MarkerCardsOne";

        /// <summary><em>{0} cards</em></summary>
        public const string MarkerCardsFew = "Cards.MarkerCardsFew";

        /// <summary><em>{0} cards</em></summary>
        public const string MarkerCardsMany = "Cards.MarkerCardsMany";

        /// <summary><em>current → new</em>: {0} = the stored value, {1} = the value to store.</summary>
        public const string ValueChange = "Cards.ValueChange";

        /// <summary><em>Current values</em></summary>
        public const string DetailsCurrentValues = "Cards.DetailsCurrentValues";

        /// <summary><em>None</em></summary>
        public const string DetailsNoValues = "Cards.DetailsNoValues";

        /// <summary><em>Assigned to</em></summary>
        public const string DetailsHolder = "Cards.DetailsHolder";

        /// <summary><em>Distinguished name</em></summary>
        public const string DetailsHolderDn = "Cards.DetailsHolderDn";

        /// <summary><em>Stored as</em></summary>
        public const string DetailsStoredValue = "Cards.DetailsStoredValue";

        /// <summary><em>Matched as</em></summary>
        public const string DetailsReading = "Cards.DetailsReading";

        /// <summary><em>{0} already holds this card, stored as {1}</em> – {0} = the name, {1} = the stored value.</summary>
        public const string AlreadyHoldsDetail = "Cards.AlreadyHoldsDetail";

        /// <summary><em>This person could not be read and is left out</em></summary>
        public const string NotFoundDetail = "Cards.NotFoundDetail";

        /// <summary><em>The cards already assigned are still being read</em></summary>
        public const string CheckingDetail = "Cards.CheckingDetail";

        /// <summary><em>The cards already assigned could not be read – the preview checks again</em></summary>
        public const string NotCheckedDetail = "Cards.NotCheckedDetail";

        /// <summary><em>This card is assigned to {0} ({1}, stored as {2} – {3})</em> – {0} = the holder, {1} = the attribute, {2} = the stored value, {3} = the reading (<c>CardWalkText.InUse</c>).</summary>
        public const string InUseNote = "Cards.InUseNote";

        /// <summary><em>{0} is a person of this walk whose card is being replaced – write this batch, then assign the card again</em> – D12: the holder is a row of this walk whose card is being replaced.</summary>
        public const string InUseInWalk = "Cards.InUseInWalk";


        // ---- Notes under the scan box (D3, D6, D7, D11) ----

        /// <summary><em>Wait – the people are still being read</em></summary>
        public const string RejectReading = "Cards.RejectReading";

        /// <summary><em>Nobody is waiting – press Preview, or make a person current</em></summary>
        public const string RejectNobodyWaiting = "Cards.RejectNobodyWaiting";

        /// <summary><em>Answer the question first</em></summary>
        public const string RejectQuestionPending = "Cards.RejectQuestionPending";

        /// <summary><em>Same card again – ignored</em></summary>
        public const string RepeatedRead = "Cards.RepeatedRead";

        /// <summary><em>Already scanned for {0}</em> – {0} = the person of this walk who has the card.</summary>
        public const string AlreadyScannedFor = "Cards.AlreadyScannedFor";

        /// <summary><em>Move it here</em> (Alt+M)</summary>
        public const string MoveItHere = "Cards.MoveItHere";

        /// <summary><em>{0} already has {1} from this walk – replace it with {2}?</em> – {0} = the name, {1} = the earlier card, {2} = the new card.</summary>
        public const string ReplaceQuestion = "Cards.ReplaceQuestion";

        /// <summary><em>Replace</em> (Alt+R)</summary>
        public const string Replace = "Cards.Replace";

        /// <summary><em>Keep</em> (Alt+K)</summary>
        public const string Keep = "Cards.Keep";

        /// <summary><em>The card of {0} (row {1}) is already assigned to {2}</em> – {0} = the name, {1} = the row number, {2} = the holder.</summary>
        public const string LateConflict = "Cards.LateConflict";

        /// <summary><em>Go to row</em></summary>
        public const string GoToRow = "Cards.GoToRow";

        /// <summary><em>Dismiss</em></summary>
        public const string Dismiss = "Cards.Dismiss";

        /// <summary><em>It sends decimal</em></summary>
        public const string SendsDecimal = "Cards.SendsDecimal";

        /// <summary><em>It sends hex</em></summary>
        public const string SendsHex = "Cards.SendsHex";

        /// <summary><em>Read input as decimal</em></summary>
        public const string ReadAsDecimal = "Cards.ReadAsDecimal";

        /// <summary><em>Read input as hex</em></summary>
        public const string ReadAsHex = "Cards.ReadAsHex";

        /// <summary><em>{0} digits – the fixed width is {1}</em> – {0} = the digits of the value, {1} = the fixed width (a value is never cut).</summary>
        public const string FixedWidthExceeded = "Cards.FixedWidthExceeded";

        /// <summary>
        /// <em>The card of {1} (row {2}), read as decimal, was removed. {3}</em> – the cards <em>It sends decimal</em> removed
        /// because they no longer fit, plural forms (<c>CardWalkText.DecimalRemoved</c>): {0} = the count, {1} = the name and
        /// {2} = the row number of the first, {3} = why it does not fit.
        /// </summary>
        public const string DecimalRemovedOne = "Cards.DecimalRemovedOne";

        /// <summary><em>{0} cards, read as decimal, were removed – the first is the card of {1} (row {2}). {3}</em></summary>
        public const string DecimalRemovedFew = "Cards.DecimalRemovedFew";

        /// <summary><em>{0} cards, read as decimal, were removed – the first is the card of {1} (row {2}). {3}</em></summary>
        public const string DecimalRemovedMany = "Cards.DecimalRemovedMany";

        /// <summary>
        /// <em>The card of {1} (row {2}), brought back by Undo, was removed. {3}</em> – the cards <em>Undo last scan</em> brought
        /// back that no longer fit the current format, plural forms (<c>CardWalkText.UndoRemoved</c>): {0} = the count, {1} = the
        /// name and {2} = the row number of the first, {3} = why it does not fit.
        /// </summary>
        public const string UndoRemovedOne = "Cards.UndoRemovedOne";

        /// <summary><em>{0} cards brought back by Undo were removed – the first is the card of {1} (row {2}). {3}</em></summary>
        public const string UndoRemovedFew = "Cards.UndoRemovedFew";

        /// <summary><em>{0} cards brought back by Undo were removed – the first is the card of {1} (row {2}). {3}</em></summary>
        public const string UndoRemovedMany = "Cards.UndoRemovedMany";


        // ---- Ready, paused and stray reads (D4, D5) ----

        /// <summary><em>Ready – scan the card of {0}</em> – {0} = the current person's name.</summary>
        public const string Ready = "Cards.Ready";

        /// <summary><em>Paused – this window does not have the keyboard</em></summary>
        public const string PausedNoKeyboard = "Cards.PausedNoKeyboard";

        /// <summary><em>Paused – close the settings to scan</em></summary>
        public const string PausedSettings = "Cards.PausedSettings";

        /// <summary><em>Paused – answer the question to scan</em></summary>
        public const string PausedQuestion = "Cards.PausedQuestion";

        /// <summary><em>Paused – close the entry to scan</em></summary>
        public const string PausedTypedEntry = "Cards.PausedTypedEntry";

        /// <summary><em>Paused – the people are being read</em></summary>
        public const string PausedReading = "Cards.PausedReading";

        /// <summary><em>Paused – go Back to assign more cards</em></summary>
        public const string PausedNotEdit = "Cards.PausedNotEdit";

        /// <summary><em>Paused – the session of this window ended</em></summary>
        public const string PausedSessionEnded = "Cards.PausedSessionEnded";

        /// <summary><em>A card was read while the window was not ready – it was not used</em></summary>
        public const string StrayNotReady = "Cards.StrayNotReady";

        /// <summary><em>A card was read while the window was not ready – it was not used. Go Back to assign more cards</em></summary>
        public const string StrayOnPreview = "Cards.StrayOnPreview";

        /// <summary><em>A card was read into “{0}” and was not used</em> – {0} = the title of the other window (shown, never logged).</summary>
        public const string StrayOtherWindow = "Cards.StrayOtherWindow";

        /// <summary><em>The field was restored</em></summary>
        public const string StrayRestored = "Cards.StrayRestored";

        /// <summary><em>Check that window</em></summary>
        public const string StrayCheckWindow = "Cards.StrayCheckWindow";

        /// <summary><em>Check that window – a password field is never read, so it was not restored</em></summary>
        public const string StrayPasswordField = "Cards.StrayPasswordField";

        /// <summary><em>Check that window – the selection of a list is not restored</em></summary>
        public const string StrayListSelection = "Cards.StrayListSelection";

        /// <summary><em>The reader sends no line end</em></summary>
        public const string NoLineEnd = "Cards.NoLineEnd";


        // ---- Actions (D3, D4, D6, D8, D10) ----

        /// <summary><em>Make current</em> (Alt+C)</summary>
        public const string MakeCurrent = "Cards.MakeCurrent";

        /// <summary><em>Previous person</em> (Alt+P)</summary>
        public const string Previous = "Cards.Previous";

        /// <summary><em>Skip</em> (Alt+S)</summary>
        public const string Skip = "Cards.Skip";

        /// <summary><em>Remove card</em></summary>
        public const string RemoveCard = "Cards.RemoveCard";

        /// <summary><em>Keep the old card too</em></summary>
        public const string KeepOldCard = "Cards.KeepOldCard";

        /// <summary><em>Store in the chosen format</em></summary>
        public const string StoreInChosenFormat = "Cards.StoreInChosenFormat";

        /// <summary><em>Open holder</em></summary>
        public const string OpenHolder = "Cards.OpenHolder";

        /// <summary><em>Type a number…</em> (Alt+T)</summary>
        public const string TypeNumber = "Cards.TypeNumber";

        /// <summary><em>Settings…</em> (Alt+O)</summary>
        public const string SettingsCommand = "Cards.SettingsCommand";

        /// <summary><em>Check the reader…</em></summary>
        public const string CheckReader = "Cards.CheckReader";

        /// <summary><em>{0} ({1})</em> – A tool tip with the shortcut: {0} = the action, {1} = the keys ("Alt+C").</summary>
        public const string ShortcutHint = "Cards.ShortcutHint";


        // ---- Type a number… (D4) ----

        /// <summary><em>Type the number printed on the card</em></summary>
        public const string TypedTitle = "Cards.TypedTitle";

        /// <summary><em>Format of the typed number</em></summary>
        public const string TypedFormat = "Cards.TypedFormat";

        /// <summary><em>Assign</em></summary>
        public const string TypedAssign = "Cards.TypedAssign";

        /// <summary><em>This came from the reader – close the entry to scan</em></summary>
        public const string TypedFromReader = "Cards.TypedFromReader";


        // ---- The check scan (D6) ----

        /// <summary><em>Check the reader</em></summary>
        public const string CheckTitle = "Cards.CheckTitle";

        /// <summary><em>Scan any card twice. Nothing is assigned.</em></summary>
        public const string CheckIntro = "Cards.CheckIntro";

        /// <summary><em>Scan any card</em></summary>
        public const string CheckFirst = "Cards.CheckFirst";

        /// <summary><em>Scan the same card again</em></summary>
        public const string CheckSecond = "Cards.CheckSecond";

        /// <summary><em>Raw text</em></summary>
        public const string CheckRawText = "Cards.CheckRawText";

        /// <summary><em>Bytes: {0}</em></summary>
        public const string CheckByteCount = "Cards.CheckByteCount";

        /// <summary><em>Largest gap: {0} ms</em> – the largest gap between two characters of the line (D4).</summary>
        public const string LargestGap = "Cards.LargestGap";

        /// <summary><em>· = space</em> – the legend of the raw text of the check scan (a keyboard line has no line end or Tab).</summary>
        public const string CheckLegend = "Cards.CheckLegend";

        /// <summary><em>Possible readings</em></summary>
        public const string CheckReadings = "Cards.CheckReadings";

        /// <summary><em>with leading zeros</em></summary>
        public const string CheckLeadingZeros = "Cards.CheckLeadingZeros";

        /// <summary><em>without leading zeros</em></summary>
        public const string CheckNoLeadingZeros = "Cards.CheckNoLeadingZeros";

        /// <summary><em>This card gives a different number on every read (a random ID – phones, some DESFire cards) – it cannot be used</em></summary>
        public const string CheckRandomId = "Cards.CheckRandomId";

        /// <summary><em>The two reads differ – the reader may be unstable; scan again</em></summary>
        public const string CheckUnstable = "Cards.CheckUnstable";

        /// <summary><em>Use this format</em></summary>
        public const string UseThisFormat = "Cards.UseThisFormat";

        /// <summary><em>Keep my settings</em></summary>
        public const string KeepMySettings = "Cards.KeepMySettings";

        /// <summary><em>Compare with a stored card</em></summary>
        public const string CompareStored = "Cards.CompareStored";

        /// <summary><em>Pick a person whose row is “Has a card”, then scan their card</em></summary>
        public const string CompareHint = "Cards.CompareHint";

        /// <summary><em>These settings reproduce a stored value of {0}:</em> – {0} = the person compared with.</summary>
        public const string CompareFound = "Cards.CompareFound";

        /// <summary><em>No setting reproduces a stored value of {0} – check that it is their card, or use As sent</em></summary>
        public const string CompareNone = "Cards.CompareNone";

        /// <summary><em>Remove prefix “{0}”</em></summary>
        public const string RemovePrefix = "Cards.RemovePrefix";

        /// <summary><em>Remove suffix “{0}”</em></summary>
        public const string RemoveSuffix = "Cards.RemoveSuffix";

        /// <summary><em>Confirm and start</em></summary>
        public const string CheckConfirm = "Cards.CheckConfirm";


        // ---- The settings pane (D8, D9, D16) ----

        /// <summary><em>Card settings</em></summary>
        public const string SettingsTitle = "Cards.SettingsTitle";

        /// <summary><em>Attribute</em></summary>
        public const string SettingsAttribute = "Cards.SettingsAttribute";

        /// <summary><em>Also people who already have a card</em></summary>
        public const string IncludeWithCard = "Cards.IncludeWithCard";

        /// <summary><em>Input – what the reader sends</em></summary>
        public const string SettingsInput = "Cards.SettingsInput";

        /// <summary><em>The reader sends</em></summary>
        public const string SettingsInputEncoding = "Cards.SettingsInputEncoding";

        /// <summary><em>Prefix to remove</em></summary>
        public const string SettingsPrefix = "Cards.SettingsPrefix";

        /// <summary><em>Suffix to remove</em></summary>
        public const string SettingsSuffix = "Cards.SettingsSuffix";

        /// <summary><em>Accept other lengths</em></summary>
        public const string AcceptOtherLengths = "Cards.AcceptOtherLengths";

        /// <summary><em>End lines after a pause</em></summary>
        public const string EndLinesAfterPause = "Cards.EndLinesAfterPause";

        /// <summary><em>Output – what is stored</em></summary>
        public const string SettingsOutput = "Cards.SettingsOutput";

        /// <summary><em>Encoding</em></summary>
        public const string SettingsOutputEncoding = "Cards.SettingsOutputEncoding";

        /// <summary><em>Byte order</em></summary>
        public const string SettingsByteOrder = "Cards.SettingsByteOrder";

        /// <summary><em>Hex separator</em></summary>
        public const string SettingsSeparator = "Cards.SettingsSeparator";

        /// <summary><em>Decimal leading zeros</em></summary>
        public const string SettingsPadding = "Cards.SettingsPadding";

        /// <summary><em>Width</em></summary>
        public const string SettingsFixedWidth = "Cards.SettingsFixedWidth";

        /// <summary><em>Typed numbers</em></summary>
        public const string SettingsTyped = "Cards.SettingsTyped";

        /// <summary><em>Sounds</em></summary>
        public const string Sounds = "Cards.Sounds";

        /// <summary><em>The reader beeps on every read – a beep without the program's tone means the scan went somewhere else</em></summary>
        public const string SoundsHint = "Cards.SoundsHint";

        /// <summary><em>Example: {0}</em></summary>
        public const string FormatExample = "Cards.FormatExample";

        /// <summary>Apply with scanned cards, plural forms (<c>CardWalkText.ApplyText</c>).</summary>
        public const string ApplyFormatOne = "Cards.ApplyFormatOne";

        /// <summary><em>Apply – {0} scanned cards will be shown in the new format</em></summary>
        public const string ApplyFormatFew = "Cards.ApplyFormatFew";

        /// <summary><em>Apply – {0} scanned cards will be shown in the new format</em></summary>
        public const string ApplyFormatMany = "Cards.ApplyFormatMany";

        /// <summary><em>Apply – the current values are read again and {0} scanned card is checked again</em> – apply with another attribute, plural forms.</summary>
        public const string ApplyReadAgainOne = "Cards.ApplyReadAgainOne";

        /// <summary><em>Apply – the current values are read again and {0} scanned cards are checked again</em></summary>
        public const string ApplyReadAgainFew = "Cards.ApplyReadAgainFew";

        /// <summary><em>Apply – the current values are read again and {0} scanned cards are checked again</em></summary>
        public const string ApplyReadAgainMany = "Cards.ApplyReadAgainMany";

        /// <summary><em>Last scan</em></summary>
        public const string LivePreview = "Cards.LivePreview";

        /// <summary><em>Value to store</em></summary>
        public const string LiveValue = "Cards.LiveValue";

        /// <summary><em>Other formats</em></summary>
        public const string LiveOtherFormats = "Cards.LiveOtherFormats";


        // ---- The attribute picker (D9) ----

        /// <summary><em>Suggested</em></summary>
        public const string GroupSuggested = "Cards.GroupSuggested";

        /// <summary><em>Other attributes</em> (docs/dev/phase3-card-lookup.md T5; was <em>Other text attributes</em>).</summary>
        public const string GroupOther = "Cards.GroupOther";

        /// <summary><em>Name suggests a card</em> – the group of attributes whose LDAP name has a card word (T5).</summary>
        public const string GroupNameSuggestsCard = "Cards.GroupNameSuggestsCard";

        /// <summary><em>only on accounts whose classes allow it</em> – an entry outside the static class chains (T5).</summary>
        public const string OnlySomeAccounts = "Cards.OnlySomeAccounts";

        /// <summary><em>{0} ({1})</em> – {0} = the display name, {1} = the LDAP name.</summary>
        public const string AttributeEntry = "Cards.AttributeEntry";

        /// <summary><em>single-valued</em></summary>
        public const string SingleValued = "Cards.SingleValued";

        /// <summary><em>multi-valued</em></summary>
        public const string MultiValued = "Cards.MultiValued";

        /// <summary><em>up to {0} characters</em></summary>
        public const string MaxLength = "Cards.MaxLength";

        /// <summary><em>Also used as an HR number: CSV import key, match attribute of the bulk creation wizard; the Watchdog reports its changes</em></summary>
        public const string HrNumberNote = "Cards.HrNumberNote";

        /// <summary><em>Your account may not write it on {0} – the preview checks everyone</em> – {0} = the first person's name.</summary>
        public const string MayNotWrite = "Cards.MayNotWrite";

        /// <summary>
        /// <em>{0} cannot be used here: {1}. {2} is used instead – choose another attribute in Settings</em> – {0} = the remembered
        /// attribute, {1} = one of the <c>Fallback…</c> reasons, {2} = the attribute used (docs/dev/phase3-card-lookup.md T6).
        /// </summary>
        public const string AttributeFallback = "Cards.AttributeFallback";

        /// <summary><em>it is not in the schema of {0}</em> – {0} = the DNS name of the domain.</summary>
        public const string FallbackNotInSchema = "Cards.FallbackNotInSchema";

        /// <summary><em>it holds binary data</em></summary>
        public const string FallbackBinary = "Cards.FallbackBinary";

        /// <summary><em>it is secret or confidential</em></summary>
        public const string FallbackSecret = "Cards.FallbackSecret";

        /// <summary><em>a card number cannot be written to it</em></summary>
        public const string FallbackNotWritable = "Cards.FallbackNotWritable";

        /// <summary><em>The classes of this account do not allow {0}</em> – a person left out of the walk (T5), {0} = the attribute.</summary>
        public const string ClassesDoNotAllow = "Cards.ClassesDoNotAllow";

        /// <summary><em>{0} takes digits only – choose the decimal format</em> – the pane's error (T4), {0} = the attribute.</summary>
        public const string OutputDigitsOnly = "Cards.OutputDigitsOnly";


        // ---- The status line (D15) ----

        /// <summary><em>Reading the people: {0}</em> – {0} = PageStatusText.Progress ("12 of 300").</summary>
        public const string ReadingPeople = "Cards.ReadingPeople";

        /// <summary><em>Reading the cards already assigned ({0}) – {1:N0} read</em> – {0} = the attribute's LDAP name, {1} = the holders read.</summary>
        public const string ReadingCards = "Cards.ReadingCards";

        /// <summary><em>Could not read the people</em></summary>
        public const string ReadPeopleFailed = "Cards.ReadPeopleFailed";

        /// <summary><em>Could not read the cards already assigned</em></summary>
        public const string ReadCardsFailed = "Cards.ReadCardsFailed";

        /// <summary><em>Reading the people was stopped</em></summary>
        public const string ReadPeopleStopped = "Cards.ReadPeopleStopped";

        /// <summary><em>Reading the cards already assigned was stopped – the scans are not checked</em></summary>
        public const string ReadCardsStopped = "Cards.ReadCardsStopped";

        /// <summary>The summary at rest: {0} = the people, {1} = the parts (<c>CardWalkText.Summary</c>).</summary>
        public const string Summary = "Cards.Summary";

        /// <summary><em>{0} person</em></summary>
        public const string SummaryPeopleOne = "Cards.SummaryPeopleOne";

        /// <summary><em>{0} people</em></summary>
        public const string SummaryPeopleFew = "Cards.SummaryPeopleFew";

        /// <summary><em>{0} people</em></summary>
        public const string SummaryPeopleMany = "Cards.SummaryPeopleMany";

        /// <summary><em>{0} card scanned</em></summary>
        public const string SummaryScannedOne = "Cards.SummaryScannedOne";

        /// <summary><em>{0} cards scanned</em></summary>
        public const string SummaryScannedFew = "Cards.SummaryScannedFew";

        /// <summary><em>{0} cards scanned</em></summary>
        public const string SummaryScannedMany = "Cards.SummaryScannedMany";

        /// <summary><em>{0} needs attention</em></summary>
        public const string SummaryAttentionOne = "Cards.SummaryAttentionOne";

        /// <summary><em>{0} need attention</em></summary>
        public const string SummaryAttentionFew = "Cards.SummaryAttentionFew";

        /// <summary><em>{0} need attention</em></summary>
        public const string SummaryAttentionMany = "Cards.SummaryAttentionMany";

        /// <summary><em>{0} replaced</em></summary>
        public const string SummaryReplacedOne = "Cards.SummaryReplacedOne";

        /// <summary><em>{0} replaced</em></summary>
        public const string SummaryReplacedFew = "Cards.SummaryReplacedFew";

        /// <summary><em>{0} replaced</em></summary>
        public const string SummaryReplacedMany = "Cards.SummaryReplacedMany";

        /// <summary><em>{0} skipped</em></summary>
        public const string SummarySkippedOne = "Cards.SummarySkippedOne";

        /// <summary><em>{0} skipped</em></summary>
        public const string SummarySkippedFew = "Cards.SummarySkippedFew";

        /// <summary><em>{0} skipped</em></summary>
        public const string SummarySkippedMany = "Cards.SummarySkippedMany";

        /// <summary><em>{0} left</em></summary>
        public const string SummaryLeftOne = "Cards.SummaryLeftOne";

        /// <summary><em>{0} left</em></summary>
        public const string SummaryLeftFew = "Cards.SummaryLeftFew";

        /// <summary><em>{0} left</em></summary>
        public const string SummaryLeftMany = "Cards.SummaryLeftMany";


        // ---- Close, session end and export (D14) ----

        /// <summary>The close question with scans not written, plural forms (<c>CardWalkText.DiscardQuestion</c>).</summary>
        public const string DiscardOne = "Cards.DiscardOne";

        /// <summary><em>Discard {0} scanned cards that were not written?</em></summary>
        public const string DiscardFew = "Cards.DiscardFew";

        /// <summary><em>Discard {0} scanned cards that were not written?</em></summary>
        public const string DiscardMany = "Cards.DiscardMany";

        /// <summary><em>Export the list first</em></summary>
        public const string ExportFirst = "Cards.ExportFirst";

        /// <summary><em>Export the list…</em></summary>
        public const string ExportList = "Cards.ExportList";

        /// <summary><em>Export the card list</em></summary>
        public const string ExportTitle = "Cards.ExportTitle";

        /// <summary><em>The file holds card values. Keep it as safe as the data of the badge system.</em></summary>
        public const string ExportHoldsValues = "Cards.ExportHoldsValues";

        /// <summary><em>The session of this window ended – scanning stopped. Export the list to keep the scanned cards.</em></summary>
        public const string SessionEndedNote = "Cards.SessionEndedNote";

        /// <summary>
        /// The card column of the exported list (its other columns are <see cref="ColumnName"/> and <see cref="ColumnLogin"/>):
        /// <em>Card ({0})</em>, {0} = the LDAP name of the attribute the cards are for.
        /// </summary>
        public const string ExportColumnCard = "Cards.ExportColumnCard";
    }
}
