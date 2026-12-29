using AdMng.Core.Batch.Quarantine;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The inactive accounts wizard (docs/dev/p3-inactive-wizard.md 8) and the delete after its quarantine
/// (docs/dev/p3-inactive-delete.md 7): the quarantine OU (a portable DN), the operator's note and the numbers of days -
/// choices of the operator, never results or account names.
/// </summary>
public sealed class InactiveAccountsSettings
{
    /// <summary>The longest "created in the last M days" the window keeps.</summary>
    public const int MaxRecentlyCreatedDays = 3650;

    /// <summary>The quarantine OU as a portable DN (<c>OU=Kwarantanna,{domain}</c>); null = not chosen.</summary>
    public string? QuarantineContainer { get; set; }

    /// <summary>The operator's note text; null = the built-in text of the UI language, empty = the marker only.</summary>
    public string? NoteText { get; set; }

    /// <summary>Inactive for (days); null = the program's setting (<see cref="AppSettings.InactiveDays"/>).</summary>
    public int? InactiveDays { get; set; }

    /// <summary>"Created in the last M days"; null = <see cref="QuarantineRuleOptions.DefaultRecentlyCreatedDays"/>.</summary>
    public int? RecentlyCreatedDays { get; set; }

    /// <summary>"In quarantine for more than (days)"; null = <see cref="QuarantineDeleteRules.DefaultDays"/>.</summary>
    public int? DeleteAfterDays { get; set; }

    /// <summary>Repairs values of a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        QuarantineContainer = string.IsNullOrWhiteSpace(QuarantineContainer) ? null : QuarantineContainer.Trim();
        NoteText = NoteText is not null && QuarantineNote.IsValidText(NoteText) ? NoteText.Trim() : null;
        InactiveDays = InactiveDays is { } days
            ? Math.Clamp(days, QuarantineCriteria.MinInactiveDays, QuarantineCriteria.MaxInactiveDays)
            : null;
        RecentlyCreatedDays = RecentlyCreatedDays is { } created ? Math.Clamp(created, 0, MaxRecentlyCreatedDays) : null;
        DeleteAfterDays = DeleteAfterDays is { } old
            ? Math.Clamp(old, QuarantineDeleteRules.MinDays, QuarantineDeleteRules.MaxDays)
            : null;
    }
}
