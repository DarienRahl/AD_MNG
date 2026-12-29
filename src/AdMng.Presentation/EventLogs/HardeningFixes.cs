using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.EventLogs;

/// <summary>
/// The proposed fixes of "Gotowość na utwardzenie" (design note e3-hardening-readiness.md 3): text only, the program
/// changes nothing. A line each, joined with new lines.
/// </summary>
internal static class HardeningFixes
{
    /// <summary>
    /// The fix of a ticket row. <paramref name="involved"/> are the accounts that can cause its type (design note 3: the
    /// service for a ticket, the signing-in account for pre-authentication, both for a session key and a refusal), each as
    /// looked up, or null when it was not: the program does not say that the settings of an account look fine then, nor when
    /// the age of passwords was not judged (<paramref name="passwordAgeJudged"/> false: the date of the AES keys is unknown).
    /// </summary>
    public static string Ticket(ILocalizer localizer, KerberosUse use, IReadOnlyList<AccountKeyInfo?> involved, bool passwordAgeJudged)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(involved);
        var lines = new List<string>();
        if (use.Usage == KerberosUsage.Refused)
        {
            lines.Add(localizer[L.EventLogsHardening.FixRefused]);
        }

        var withReason = involved.OfType<AccountKeyInfo>().Where(a => a.Risk != AccountKeyRisk.None)
            .DistinctBy(a => a.DistinguishedName, StringComparer.OrdinalIgnoreCase).ToList();
        if (withReason.Count > 0)
        {
            lines.AddRange(withReason.Select(a => localizer.Format(L.EventLogsHardening.FixForAccount, a.SamAccountName, string.Join(" ", Reasons(localizer, a)))));
        }
        else
        {
            lines.Add(localizer[passwordAgeJudged && involved.Count > 0 && involved.All(a => a is not null)
                ? L.EventLogsHardening.FixClient
                : L.EventLogsHardening.FixClientUnknown]);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The fix of an account row: its reasons; without one, the client of the weak tickets (when it is seen in them).</summary>
    public static string Account(ILocalizer localizer, AccountKeyInfo account, HardeningAccountSeen seen, bool passwordAgeJudged)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(account);
        if (account.Risk != AccountKeyRisk.None)
        {
            return string.Join(Environment.NewLine, Reasons(localizer, account));
        }

        return seen is HardeningAccountSeen.AsClient or HardeningAccountSeen.AsService or HardeningAccountSeen.AsClientAndService
            ? localizer[passwordAgeJudged ? L.EventLogsHardening.FixClient : L.EventLogsHardening.FixClientUnknown]
            : string.Empty;
    }

    public static string Ntlm(ILocalizer localizer, NtlmUse use)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(use);
        return localizer[use.IsOldVersion ? L.EventLogsHardening.FixNtlmV1 : L.EventLogsHardening.FixNtlm];
    }

    private static IEnumerable<string> Reasons(ILocalizer localizer, AccountKeyInfo account) =>
        HardeningAccountRow.Reasons(account.Risk).Select(reason => localizer[reason switch
        {
            AccountKeyRisk.DesOnly => L.EventLogsHardening.FixDesOnly,
            AccountKeyRisk.NoAes => L.EventLogsHardening.FixNoAes,
            _ => account.Kind == AccountKeyKind.Krbtgt ? L.EventLogsHardening.FixKrbtgt : L.EventLogsHardening.FixOldPassword,
        }]);
}
