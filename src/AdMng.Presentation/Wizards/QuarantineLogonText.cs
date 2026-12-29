using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Wizards;

/// <summary>The "Exact last logon" cell of the inactive accounts and delete after quarantine lists.</summary>
internal static class QuarantineLogonText
{
    /// <summary>
    /// The moment, or "never"; with <paramref name="onlyServer"/> (the domain's DC list was not read) it also says that the
    /// other domain controllers were not asked.
    /// </summary>
    public static string Exact(ILocalizer localizer, DateTime? local, string? onlyServer)
    {
        var moment = local?.ToString("g", localizer.Culture);
        if (onlyServer is null)
        {
            return moment ?? localizer[L.Quarantine.LogonNever];
        }

        return moment is null
            ? localizer.Format(L.Quarantine.LogonNeverOnAskedOnly, onlyServer)
            : localizer.Format(L.Quarantine.ExactOnAskedOnly, moment);
    }
}
