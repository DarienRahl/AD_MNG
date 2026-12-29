using AdMng.Core.Model;

namespace AdMng.Core.ActiveDirectory;

/// <summary>Whether one domain controller gave the wrong password counter of an account.</summary>
public enum BadPasswordReadState
{
    /// <summary>The DC returned the account.</summary>
    Read,

    /// <summary>The DC answered, but does not have the account (not replicated to it yet).</summary>
    NotFound,

    /// <summary>The DC could not be read.</summary>
    NotRead,
}

/// <summary>
/// The wrong passwords of one account on one domain controller (<c>badPwdCount</c> and <c>badPasswordTime</c>, neither of
/// which is replicated). <see cref="ToString"/> prints no host name and no value.
/// </summary>
/// <param name="Server">DNS host name of the DC.</param>
/// <param name="State">Whether the DC gave the values; unless <see cref="BadPasswordReadState.Read"/>, the other two say nothing.</param>
/// <param name="Count"><c>badPwdCount</c> of this DC, 0 when it has none.</param>
/// <param name="LastAttempt"><c>badPasswordTime</c> of this DC, null when it has none.</param>
public sealed record BadPasswordOnServer(string Server, BadPasswordReadState State, int Count, DateTimeOffset? LastAttempt)
{
    /// <summary>The state only.</summary>
    public override string ToString() => $"{nameof(BadPasswordOnServer)} {{ State = {State} }}";
}

/// <summary>
/// The wrong passwords of one account on every domain controller asked (docs/dev/p3-daily-small.md 3). The counts are per DC
/// and are never added up: the PDC emulator also counts failures that other DCs forward to it. A missing attribute or 0
/// means no attempt; each of the two attributes is taken on its own, because a successful logon resets the count and keeps
/// the time. A DC that was not read is named in <see cref="NotRead"/> and nothing here says anything about it. Pure and in
/// memory.
/// </summary>
public sealed class BadPasswordReport
{
    private BadPasswordReport(IReadOnlyList<BadPasswordOnServer> servers)
    {
        Servers = servers;
    }

    /// <summary>The attributes to read on every DC.</summary>
    public static IReadOnlyList<string> Attributes { get; } = [Attr.BadPwdCount, Attr.BadPasswordTime];

    /// <summary>One entry per DC asked, in the order of the reads.</summary>
    public IReadOnlyList<BadPasswordOnServer> Servers { get; }

    /// <summary>The newest wrong password on the DCs that gave the account; null when none of them has one.</summary>
    public DateTimeOffset? LastAttempt => Servers.Max(s => s.LastAttempt);

    /// <summary>The highest count of a single DC (never a sum); 0 when no DC that gave the account counted one.</summary>
    public int HighestCount => Servers.Select(s => s.Count).DefaultIfEmpty().Max();

    /// <summary>The DCs that could not be read, in the order of the reads.</summary>
    public IReadOnlyList<string> NotRead => [.. Servers.Where(s => s.State == BadPasswordReadState.NotRead).Select(s => s.Server)];

    /// <summary>
    /// The report of the reads of the DCs. <c>Account</c> is what the DC returned for the account (null: it does not have it);
    /// <c>Succeeded</c> is false when the DC could not be read, and then <c>Account</c> is ignored.
    /// </summary>
    public static BadPasswordReport From(IEnumerable<(string Server, DirectoryObject? Account, bool Succeeded)> reads)
    {
        ArgumentNullException.ThrowIfNull(reads);
        return new BadPasswordReport([.. reads.Select(r => On(r.Server, r.Account, r.Succeeded))]);
    }

    private static BadPasswordOnServer On(string server, DirectoryObject? account, bool succeeded)
    {
        if (!succeeded)
        {
            return new BadPasswordOnServer(server, BadPasswordReadState.NotRead, 0, null);
        }

        return account is null
            ? new BadPasswordOnServer(server, BadPasswordReadState.NotFound, 0, null)
            : new BadPasswordOnServer(
                server,
                BadPasswordReadState.Read,
                Math.Max(0, account.GetInt32(Attr.BadPwdCount) ?? 0),
                account.GetFileTime(Attr.BadPasswordTime));
    }
}
