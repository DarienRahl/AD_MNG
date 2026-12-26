namespace AdMng.Presentation.Settings.Catalog;

/// <summary>
/// A category of the settings window (design note docs/dev/v5-settings.md D3): one item of the list on the left and its
/// page. The texts are <c>Settings.Category.{Id}</c> (the name) and <c>Settings.Category.{Id}.Description</c>.
/// </summary>
/// <param name="Id">The id the window selects by (<c>lists</c>), never an index (D2).</param>
/// <param name="Group">1–3: the groups the list separates with a line (D3).</param>
/// <param name="IconName">The area icon, <c>Icon.{IconName}</c> of the App (<c>Directory</c>).</param>
/// <param name="Chapter">The chapter of the settings guide that describes the category (D4), 1–11.</param>
public sealed record SettingCategory(string Id, int Group, string IconName, int Chapter)
{
    /// <summary>The name: <em>Lists and export</em>.</summary>
    public string TitleKey => $"Settings.Category.{Id}";

    /// <summary>The one sentence under the name of the page.</summary>
    public string DescriptionKey => $"Settings.Category.{Id}.Description";

    /// <summary>
    /// The category's chapter of the settings guide (D4, unit 5), named as the readiness check names its chapters
    /// (<c>Readiness.Doc.*</c>): <em>docs/en/SETTINGS.md, chapter 3 “Lists and export”</em>,
    /// <em>USTAWIENIA.md, rozdział 3 „Listy i eksport”</em>. The page header shows it after
    /// <see cref="Localization.L.Settings.GuideHeading"/>.
    /// </summary>
    public string GuideKey => $"Settings.Doc.{Id}";
}

/// <summary>
/// A card of a category page (D5): a title, one sentence of description and, where the words of the title are not the
/// words people search with, keywords (the Polish keywords carry the English technical words, D8). Texts are
/// <c>Settings.Card.{Id}.Title</c>, <c>.Description</c> and <c>.Keywords</c>. A card that holds a value is a
/// <see cref="SettingDescriptor"/>; one that only acts (<em>Restore all defaults</em>) is a plain card.
/// </summary>
public class SettingCard
{
    internal SettingCard(string id, string categoryId, bool hasKeywords, string? sectionKey)
    {
        Id = id;
        CategoryId = categoryId;
        KeywordsKey = hasKeywords ? $"Settings.Card.{id}.Keywords" : null;
        SectionKey = sectionKey;
    }

    /// <summary>The id (<c>lists.inactiveDays</c>): the card's resource keys, the search result, the restore command's parameter.</summary>
    public string Id { get; }

    /// <summary>The <see cref="SettingCategory.Id"/> of the page the card is on.</summary>
    public string CategoryId { get; }

    public string TitleKey => $"Settings.Card.{Id}.Title";

    public string DescriptionKey => $"Settings.Card.{Id}.Description";

    /// <summary>The words the search also finds the card by, or null.</summary>
    public string? KeywordsKey { get; }

    /// <summary>The resource key of the section header the card is under (<em>Appearance</em>), or null.</summary>
    public string? SectionKey { get; }

    /// <summary>
    /// The card is of the <c>.sig</c> files: the catalog offers it only while the program does
    /// (<see cref="AdMng.Presentation.Pki.Certificates.CertificateFeatures.SigFiles"/>). Its value stays in the settings file.
    /// </summary>
    public bool NeedsSigFiles { get; internal init; }

    public override string ToString() => Id;
}

/// <summary>
/// A path of the settings file that no card shows: remembered state, a library edited where it is used, a trust decision
/// (D7, D20). Listed so that no setting is ever file-only by accident: the reflection test fails for a persisted value that
/// is neither a card's nor here.
/// </summary>
/// <param name="Path">The JSON path (<c>groupPolicy.lastBackupFolder</c>); it covers everything under it.</param>
/// <param name="Kind">State, library or trust - never exported, never reset.</param>
/// <param name="Where">Where it is changed (for the reader of the code).</param>
public sealed record InternalSetting(string Path, SettingKind Kind, string Where);
