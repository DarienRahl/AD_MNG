namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Finding the owner of a card (phase 3, design note docs/dev/phase3-card-lookup.md section 7). Unit 2 adds the
    /// <em>Find card owner</em> section of the card settings pane, unit 3 the window's texts. The words of the
    /// attribute picker and the walk's notes are in <see cref="Cards"/>.
    /// </summary>
    public static class CardOwner
    {
        // ---- The section of the card settings pane (section 5, T8) ----

        /// <summary><em>Find card owner</em> – the heading of the section.</summary>
        public const string SettingsSection = "CardOwner.SettingsSection";

        /// <summary><em>The card attribute above is always searched; add up to two more</em></summary>
        public const string SettingsSectionHint = "CardOwner.SettingsSectionHint";

        /// <summary><em>Also look in</em> – the two pickers of <c>LookupAttributes</c>.</summary>
        public const string AlsoLookIn = "CardOwner.AlsoLookIn";

        /// <summary><em>Also look in – first attribute</em> – what a screen reader says for the first picker.</summary>
        public const string AlsoLookInFirst = "CardOwner.AlsoLookInFirst";

        /// <summary><em>Also look in – second attribute</em> – what a screen reader says for the second picker.</summary>
        public const string AlsoLookInSecond = "CardOwner.AlsoLookInSecond";

        /// <summary><em>None</em> – the first entry of each <em>Also look in</em> picker.</summary>
        public const string None = "CardOwner.None";

        /// <summary><em>Show photos</em> – <c>ShowPhotos</c>.</summary>
        public const string ShowPhotos = "CardOwner.ShowPhotos";

        // ---- The window (unit 3, sections 3 and 7) ----

        /// <summary><em>Find card owner…</em> – the command (Tools, palette <c>tools.cardOwner</c>, Ctrl+Shift+K).</summary>
        public const string Command = "CardOwner.Command";

        /// <summary>The window's title.</summary>
        public const string WindowTitle = "CardOwner.WindowTitle";

        /// <summary>The label of the scan box.</summary>
        public const string ScanBoxLabel = "CardOwner.ScanBoxLabel";

        /// <summary>The hint of the scan box.</summary>
        public const string ScanBoxHint = "CardOwner.ScanBoxHint";

        /// <summary>The action button.</summary>
        public const string Find = "CardOwner.Find";

        /// <summary>The ready note.</summary>
        public const string Ready = "CardOwner.Ready";

        /// <summary>The tool tip of the ready note (L3: the guard's side effect).</summary>
        public const string GuardNote = "CardOwner.GuardNote";

        /// <summary><em>Attributes searched: {0}</em> (the names, comma-separated).</summary>
        public const string SearchedIn = "CardOwner.SearchedIn";

        /// <summary>The idle status with one attribute: {0} the attribute, {1} the domain.</summary>
        public const string IdleOne = "CardOwner.IdleOne";

        /// <summary>The idle status with several attributes: {0} the attributes, {1} the domain.</summary>
        public const string IdleMany = "CardOwner.IdleMany";

        /// <summary>The status while a lookup runs.</summary>
        public const string Working = "CardOwner.Working";

        /// <summary>The status after one owner was found.</summary>
        public const string OwnerFound = "CardOwner.OwnerFound";

        /// <summary>The automation name of the list of result cards (unit 4).</summary>
        public const string Owners = "CardOwner.Owners";

        /// <summary>The status after several owners were found ({0}).</summary>
        public const string OwnersFound = "CardOwner.OwnersFound";

        /// <summary>The status and the history outcome without an owner.</summary>
        public const string NoOwner = "CardOwner.NoOwner";

        /// <summary>What was tried when a lookup failed.</summary>
        public const string Failed = "CardOwner.Failed";

        /// <summary>A line with characters other than digits, A–F and separators.</summary>
        public const string NotANumber = "CardOwner.NotANumber";

        /// <summary>A line of digits and separators longer than any card number.</summary>
        public const string TooLong = "CardOwner.TooLong";

        /// <summary>The empty state with one attribute: {0} the domain, {1} the attribute.</summary>
        public const string EmptyOne = "CardOwner.EmptyOne";

        /// <summary>The empty state with several attributes: {0} the domain, {1} the attributes.</summary>
        public const string EmptyMany = "CardOwner.EmptyMany";

        /// <summary>The action of the empty state (the thorough read, L7).</summary>
        public const string SearchEveryValue = "CardOwner.SearchEveryValue";

        /// <summary>The status of the thorough read: {0} the attribute, {1} the values read.</summary>
        public const string ReadingStored = "CardOwner.ReadingStored";

        /// <summary>A hit of the thorough read: {0} the stored value.</summary>
        public const string FoundByThoroughRead = "CardOwner.FoundByThoroughRead";

        /// <summary>The expander of the empty state.</summary>
        public const string WhatWasSearched = "CardOwner.WhatWasSearched";

        /// <summary>The forms searched ({0} their count).</summary>
        public const string SearchedForms = "CardOwner.SearchedForms";

        /// <summary>One number of the line: {0} its bytes, {1} <see cref="EncodingHex"/> or <see cref="EncodingDecimal"/>.</summary>
        public const string NumberReadAs = "CardOwner.NumberReadAs";

        /// <summary>The hex reading of a line.</summary>
        public const string EncodingHex = "CardOwner.EncodingHex";

        /// <summary>The decimal reading of a line.</summary>
        public const string EncodingDecimal = "CardOwner.EncodingDecimal";

        /// <summary>The size limit was reached: {0} the limit, {1} the attributes.</summary>
        public const string TooMany = "CardOwner.TooMany";

        /// <summary>The attention note of several owners ({0}).</summary>
        public const string SeveralOwners = "CardOwner.SeveralOwners";

        /// <summary>The format of a hit (T7): {0} the format's name.</summary>
        public const string StoredAs = "CardOwner.StoredAs";

        /// <summary>A hit only through the other reading (L8): {0} <see cref="EncodingHex"/> or <see cref="EncodingDecimal"/>.</summary>
        public const string OtherReading = "CardOwner.OtherReading";

        /// <summary><em>Use this format for assigning cards</em> (T7).</summary>
        public const string UseFormat = "CardOwner.UseFormat";

        /// <summary>After <em>Use this format</em> from a typed line (T7).</summary>
        public const string TypedNotConfirmed = "CardOwner.TypedNotConfirmed";

        /// <summary>After <em>Use this format</em> from a scan when another window changed the reader's input encoding since (T7).</summary>
        public const string ReaderChangedNotConfirmed = "CardOwner.ReaderChangedNotConfirmed";

        /// <summary>Why <em>Assign a new card…</em> is off: {0} the attribute of the hit, {1} the walk's attribute.</summary>
        public const string ReissueDisabled = "CardOwner.ReissueDisabled";

        /// <summary>Why <em>Assign a new card…</em> is off for a contact.</summary>
        public const string ContactNoCard = "CardOwner.ContactNoCard";

        /// <summary>The pill of a contact.</summary>
        public const string PillContact = "CardOwner.PillContact";

        /// <summary>The pill of an account that expires within 30 days ({0} its last day).</summary>
        public const string PillExpires = "CardOwner.PillExpires";

        /// <summary>The pill of an account whose state could not be read.</summary>
        public const string PillUnknown = "CardOwner.PillUnknown";

        /// <summary><em>Open properties</em> (Alt+Enter).</summary>
        public const string OpenProperties = "CardOwner.OpenProperties";

        /// <summary><em>Show in the tree</em>.</summary>
        public const string ShowInTree = "CardOwner.ShowInTree";

        /// <summary>The <em>Copy</em> menu.</summary>
        public const string Copy = "CardOwner.Copy";

        /// <summary><em>Copy the card value</em> (the stored value).</summary>
        public const string CopyCardValue = "CardOwner.CopyCardValue";

        /// <summary><em>Assign a new card…</em> (L9).</summary>
        public const string AssignNewCard = "CardOwner.AssignNewCard";

        /// <summary><em>Look up again</em>.</summary>
        public const string LookUpAgain = "CardOwner.LookUpAgain";

        /// <summary>The heading of the history (L11).</summary>
        public const string History = "CardOwner.History";

        /// <summary>The history outcome of several owners ({0}).</summary>
        public const string HistoryOwners = "CardOwner.HistoryOwners";

        /// <summary>The history outcome of a line that is no card number.</summary>
        public const string HistoryNotANumber = "CardOwner.HistoryNotANumber";

        /// <summary>The history outcome of a failed lookup.</summary>
        public const string HistoryFailed = "CardOwner.HistoryFailed";

        /// <summary>A searched attribute the schema lacks (T6): {0} the attribute, {1} the domain.</summary>
        public const string AttributeMissing = "CardOwner.AttributeMissing";

        /// <summary>A searched attribute of a kind no card number is searched in ({0}).</summary>
        public const string AttributeUnsupported = "CardOwner.AttributeUnsupported";

        /// <summary>The card line of a hit: {0} the attribute, {1} the stored value, {2} the reading.</summary>
        public const string CardLine = "CardOwner.CardLine";

        /// <summary>The sentence of the assertive live region: {0} the name, {1} the pills.</summary>
        public const string Summary = "CardOwner.Summary";
    }
}
