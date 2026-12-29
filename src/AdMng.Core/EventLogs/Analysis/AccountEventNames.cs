namespace AdMng.Core.EventLogs.Analysis;

/// <summary>
/// The names of one account as the DC logs write them: the forms a query asks for (the event log compares data
/// case-sensitively) and the match of records in memory. Shared by the lockout plan and the account history.
/// </summary>
internal static class AccountEventNames
{
    /// <summary>
    /// The sAMAccountName as stored, in lower case, upper case and capitalized (NTLM logs the name as typed; capitalized:
    /// the first letter of every part between dots, hyphens and the like upper case, as in <c>Jan.Kowalski</c>) and the UPN
    /// as stored, in lower case and with the part before <c>@</c> capitalized; values a query literal cannot hold are left
    /// out (CLAUDE.md rule 3).
    /// </summary>
    public static List<string> Query(string samAccountName, string? userPrincipalName)
    {
        ArgumentNullException.ThrowIfNull(samAccountName);
        var names = new List<string>();
        void Add(string? value)
        {
            var text = value?.Trim();
            if (!string.IsNullOrEmpty(text) && AnalysisValues.IsQueryable(text) && !names.Contains(text, StringComparer.Ordinal))
            {
                names.Add(text);
            }
        }

        var sam = samAccountName.Trim();
        Add(sam);
        Add(sam.ToLowerInvariant());
        Add(sam.ToUpperInvariant());
        Add(Capitalized(sam));
        Add(userPrincipalName);
        Add(userPrincipalName?.Trim().ToLowerInvariant());
        if (userPrincipalName?.Trim() is { } upn && upn.IndexOf('@', StringComparison.Ordinal) is > 0 and var at)
        {
            Add(Capitalized(upn[..at]) + upn[at..]);
        }

        return names;
    }

    /// <summary>Lower case with the first letter of every part between non-alphanumeric characters upper case ("Jan.Kowalski").</summary>
    private static string Capitalized(string name)
    {
        var chars = name.ToLowerInvariant().ToCharArray();
        var start = true;
        for (var i = 0; i < chars.Length; i++)
        {
            if (start && char.IsLetter(chars[i]))
            {
                chars[i] = char.ToUpperInvariant(chars[i]);
            }

            start = !char.IsLetterOrDigit(chars[i]);
        }

        return new string(chars);
    }

    /// <summary>
    /// The account in records: by SID when both sides have one (4625's NULL SID does not count), else by
    /// <c>TargetUserName</c> case-insensitively – the sAMAccountName, also after a <c>DOMAIN\</c> prefix, the UPN, or
    /// <c>sam@realm</c>.
    /// </summary>
    public sealed class Matcher(string samAccountName, string? sid, string? userPrincipalName)
    {
        private readonly string _sam = samAccountName.Trim();
        private readonly string? _sid = string.IsNullOrWhiteSpace(sid) ? null : sid.Trim();
        private readonly string? _upn = string.IsNullOrWhiteSpace(userPrincipalName) ? null : userPrincipalName.Trim();

        public bool Matches(EventLogRecord record)
        {
            var recordSid = record.Get("TargetSid") ?? record.Get("TargetUserSid");
            if (_sid is not null && recordSid is not null && !string.Equals(recordSid, AnalysisCodes.NullSid, StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(recordSid.Trim(), _sid, StringComparison.OrdinalIgnoreCase);
            }

            if (AnalysisValues.AccountDisplay(record.Get("TargetUserName")) is not { } name)
            {
                return false;
            }

            if (string.Equals(name, _sam, StringComparison.OrdinalIgnoreCase) || string.Equals(name, _upn, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var at = name.IndexOf('@', StringComparison.Ordinal);
            return at > 0 && string.Equals(name[..at], _sam, StringComparison.OrdinalIgnoreCase);
        }

        public override string ToString() => "account matcher";
    }
}
