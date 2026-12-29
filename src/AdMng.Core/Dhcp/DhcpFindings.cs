using AdMng.Core.Computers.Remote;

namespace AdMng.Core.Dhcp;

/// <summary>What the findings of docs/dev/n4-dhcp-read.md 3 say.</summary>
public enum DhcpFindingKind
{
    /// <summary>An active scope with no free address.</summary>
    ScopeFull,

    /// <summary>An active scope at or above <see cref="DhcpFindings.NearlyFullPercent"/>.</summary>
    ScopeNearlyFull,

    /// <summary>A scope that is not active.</summary>
    ScopeDisabled,

    /// <summary>A server the operator asked for that could not be reached.</summary>
    ServerNotAnswering,

    /// <summary>An authorised server without a computer object.</summary>
    ServerWithoutComputer,
}

public enum DhcpFindingSeverity
{
    Information,
    Warning,
    Error,
}

/// <summary>One finding; the UI puts it into words. <see cref="ToString"/> carries only the kind.</summary>
public sealed record DhcpFinding
{
    public required DhcpFindingKind Kind { get; init; }

    public DhcpFindingSeverity Severity => DhcpFindings.SeverityOf(Kind);

    /// <summary>The server, when the finding is about one.</summary>
    public string? ServerName { get; init; }

    public string? ScopeId { get; init; }

    public string? ScopeName { get; init; }

    public double? Utilisation { get; init; }

    public long? AddressesFree { get; init; }

    public override string ToString() => Kind.ToString();
}

/// <summary>The rules of the findings. Nothing here reads anything.</summary>
public static class DhcpFindings
{
    /// <summary>From this much in use an active scope is nearly full.</summary>
    public const double NearlyFullPercent = 80;

    public static DhcpFindingSeverity SeverityOf(DhcpFindingKind kind) => kind switch
    {
        DhcpFindingKind.ScopeFull or DhcpFindingKind.ServerNotAnswering => DhcpFindingSeverity.Error,
        DhcpFindingKind.ScopeNearlyFull or DhcpFindingKind.ServerWithoutComputer => DhcpFindingSeverity.Warning,
        _ => DhcpFindingSeverity.Information,
    };

    /// <summary>
    /// Whether a failed server read means the server does not answer. Access denied, failed authentication and a server
    /// without the DHCP provider did answer: they are the server's status, not this finding.
    /// </summary>
    public static bool IsNoAnswer(RemoteErrorKind kind) =>
        kind is RemoteErrorKind.Unreachable or RemoteErrorKind.Timeout or RemoteErrorKind.WinRmNotAvailable;

    /// <summary>
    /// The finding of one scope, if any. A disabled scope gets only that; full means no free address (or 100 % in use).
    /// </summary>
    public static DhcpFinding? ForScope(DhcpScope scope, DhcpScopeStatistics? statistics)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope.State == DhcpScopeState.Inactive)
        {
            return Of(DhcpFindingKind.ScopeDisabled, scope, null);
        }

        if (scope.State != DhcpScopeState.Active || statistics is null)
        {
            return null;
        }

        var utilisation = statistics.Utilisation;
        if (statistics.AddressesFree == 0 || utilisation >= 100)
        {
            return Of(DhcpFindingKind.ScopeFull, scope, statistics);
        }

        return utilisation >= NearlyFullPercent ? Of(DhcpFindingKind.ScopeNearlyFull, scope, statistics) : null;
    }

    /// <summary>The findings of the scopes of one server: the worst first, then by scope address.</summary>
    public static IReadOnlyList<DhcpFinding> ForScopes(IEnumerable<DhcpScope> scopes, IEnumerable<DhcpScopeStatistics> statistics)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(statistics);
        var byScope = new Dictionary<string, DhcpScopeStatistics>(StringComparer.OrdinalIgnoreCase);
        foreach (var each in statistics)
        {
            byScope.TryAdd(each.ScopeId, each);
        }

        return [.. scopes
            .Select(scope => ForScope(scope, byScope.GetValueOrDefault(scope.ScopeId)))
            .OfType<DhcpFinding>()
            .OrderByDescending(finding => finding.Severity)
            .ThenBy(finding => finding.ScopeId, DhcpAddresses.Comparer)];
    }

    /// <summary>The finding of an authorised server without a computer object.</summary>
    public static DhcpFinding? ForServer(AuthorizedDhcpServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.ComputerState == DhcpComputerState.Missing
            ? new DhcpFinding { Kind = DhcpFindingKind.ServerWithoutComputer, ServerName = server.Name }
            : null;
    }

    /// <summary>The finding of a failed server read, when it means the server does not answer.</summary>
    public static DhcpFinding? ForFailure(string serverName, RemoteErrorKind kind)
    {
        ArgumentNullException.ThrowIfNull(serverName);
        return IsNoAnswer(kind) ? new DhcpFinding { Kind = DhcpFindingKind.ServerNotAnswering, ServerName = serverName } : null;
    }

    private static DhcpFinding Of(DhcpFindingKind kind, DhcpScope scope, DhcpScopeStatistics? statistics) => new()
    {
        Kind = kind,
        ScopeId = scope.ScopeId,
        ScopeName = scope.Name,
        Utilisation = statistics?.Utilisation,
        AddressesFree = statistics?.AddressesFree,
    };
}
