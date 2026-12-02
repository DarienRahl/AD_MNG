namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Finding the owner of a card (phase 3, design note docs/dev/phase3-card-lookup.md section 7). Unit 2 adds the
    /// <em>Find card owner</em> section of the card settings pane; the window's texts come with unit 3. The words of the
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

        /// <summary><em>None</em> – the first entry of each <em>Also look in</em> picker.</summary>
        public const string None = "CardOwner.None";

        /// <summary><em>Show photos</em> – <c>ShowPhotos</c>.</summary>
        public const string ShowPhotos = "CardOwner.ShowPhotos";
    }
}
