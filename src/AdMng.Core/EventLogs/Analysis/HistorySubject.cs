namespace AdMng.Core.EventLogs.Analysis;

/// <summary>What an account history is about.</summary>
public enum HistorySubjectKind
{
    /// <summary>A user (<c>user</c>, <c>inetOrgPerson</c>): logons and changes.</summary>
    User,

    /// <summary>A group: changes of its members.</summary>
    Group,
}

/// <summary>
/// The user or group whose history is read from the DC logs (design note e2-dc-history.md 5), as read from the window's DC.
/// Directory values in memory only; <see cref="ToString"/> carries none.
/// </summary>
/// <param name="Kind">A user or a group.</param>
/// <param name="Sid">The <c>objectSid</c> (<c>S-1-5-21-…</c>): the change events and the Kerberos and logon events carry it.</param>
/// <param name="SamAccountName">The sAMAccountName as stored (NTLM events name the account, not the SID).</param>
public sealed record HistorySubject(HistorySubjectKind Kind, string Sid, string SamAccountName)
{
    /// <summary>The userPrincipalName, null when not set.</summary>
    public string? UserPrincipalName { get; init; }

    /// <summary>The domain's DNS name (<c>contoso.test</c>): the Kerberos realm in upper case; null when not known.</summary>
    public string? DnsDomain { get; init; }

    /// <summary>The domain's NetBIOS name, null when not known.</summary>
    public string? NetBiosDomain { get; init; }

    public bool IsGroup => Kind == HistorySubjectKind.Group;

    /// <summary>The SID as the log writes it (the log compares case-sensitively).</summary>
    /// <exception cref="ArgumentException">The SID is empty or a query literal cannot hold it.</exception>
    internal string QuerySid() => Sid?.Trim().ToUpperInvariant() is { Length: > 0 } sid && AnalysisValues.IsQueryable(sid)
        ? sid
        : throw new ArgumentException("The subject has no usable SID.");

    public override string ToString() => IsGroup ? "history subject (group)" : "history subject (user)";
}
