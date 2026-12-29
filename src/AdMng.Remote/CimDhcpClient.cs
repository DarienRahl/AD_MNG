using System.Runtime.Versioning;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Directory;
using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;

namespace AdMng.Remote;

/// <summary>
/// <see cref="IDhcpClient"/> over CIM / WS-Management, the path of the K1 computer actions (docs/dev/n4-dhcp-read.md 2.3):
/// one CIM session to the server's FQDN, Kerberos only, the window's Windows account or a read-only copy of its in-memory
/// password that is disposed with the session. Only <c>Get…</c> methods of the DHCP provider are called, and never with a
/// <c>ComputerName</c>: the provider works on the server the session is to. Nothing is logged or kept (CLAUDE.md rules 1
/// and 2). Windows only: elsewhere every call fails with <see cref="RemoteErrorKind.NotSupported"/>.
/// </summary>
public sealed class CimDhcpClient : IDhcpClient
{
    public Task<IDhcpServerSession> ConnectAsync(string hostName, IDirectorySession session, RemoteOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);

        // An address (Kerberos needs the name) or anything that is no host name is refused before any packet.
        if (!HostNames.IsValid(hostName) || !OperatingSystem.IsWindows())
        {
            throw new RemoteActionException(RemoteErrorKind.NotSupported);
        }

        var logon = SessionLogons.Of(session);
        return ConnectOnWindowsAsync(HostNames.Normalize(hostName), logon, options, cancellationToken);
    }

    [SupportedOSPlatform("windows")]
    private static async Task<IDhcpServerSession> ConnectOnWindowsAsync(string host, SessionLogon logon, RemoteOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var cim = await Task.Run(() => CimCalls.Open(host, logon, options), cancellationToken).ConfigureAwait(false);
            return new DhcpCimSession(new CimStaticMethods(cim, logon, options.Timeout));
        }
        catch
        {
            logon.Dispose();
            throw;
        }
    }
}

/// <summary>Which class, method and input answer each question; the calls run off the caller's thread.</summary>
internal sealed class DhcpCimSession(ICimStaticMethods methods) : IDhcpServerSession
{
    public const string Namespace = "root/Microsoft/Windows/DHCP";
    public const string ScopeClass = "PS_DhcpServerv4Scope";
    public const string StatisticsClass = "PS_DhcpServerv4ScopeStatistics";
    public const string OptionClass = "PS_DhcpServerv4OptionValue";
    public const string LeaseClass = "PS_DhcpServerv4Lease";
    public const string ReservationClass = "PS_DhcpServerv4Reservation";

    private const string Get = "Get";
    private const string GetByScopeId = "GetByScopeId";

    private int _disposed;

    public Task<IReadOnlyList<DhcpScope>> GetScopesAsync(CancellationToken cancellationToken) =>
        RunAsync(ScopeClass, Get, [], DhcpCimMapping.Scope, cancellationToken);

    public Task<IReadOnlyList<DhcpScopeStatistics>> GetScopeStatisticsAsync(CancellationToken cancellationToken) =>
        RunAsync(StatisticsClass, Get, [], DhcpCimMapping.Statistics, cancellationToken);

    public Task<IReadOnlyList<DhcpOptionValue>> GetOptionsAsync(string? scopeId, CancellationToken cancellationToken)
    {
        // All: without it the provider returns only the standard values, not those of vendor classes, user classes and policies.
        var all = new CimInput("All", true);
        CimInput[] input = scopeId is null ? [all] : [new CimInput("ScopeId", scopeId), all];
        return RunAsync(OptionClass, Get, input, DhcpCimMapping.Option, cancellationToken);
    }

    public Task<IReadOnlyList<DhcpLease>> GetLeasesAsync(string scopeId, bool allStates, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(scopeId);

        // A switch: given only when it is on, like the cmdlet of the module does.
        CimInput[] input = allStates
            ? [new CimInput("ScopeId", scopeId), new CimInput("AllLeases", true)]
            : [new CimInput("ScopeId", scopeId)];
        return RunAsync(LeaseClass, GetByScopeId, input, DhcpCimMapping.Lease, cancellationToken);
    }

    public Task<IReadOnlyList<DhcpReservation>> GetReservationsAsync(string scopeId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(scopeId);
        return RunAsync(ReservationClass, GetByScopeId, [new CimInput("ScopeId", scopeId)], DhcpCimMapping.Reservation, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            methods.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private Task<IReadOnlyList<T>> RunAsync<T>(
        string className,
        string methodName,
        IReadOnlyList<CimInput> input,
        Func<IReadOnlyDictionary<string, object?>, T?> map,
        CancellationToken cancellationToken)
        where T : class
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return Task.Run<IReadOnlyList<T>>(
            () => [.. methods.Invoke(Namespace, className, methodName, input, cancellationToken).Select(map).OfType<T>()],
            cancellationToken);
    }
}

/// <summary>An input parameter of a static method: a string or a boolean.</summary>
internal sealed record CimInput(string Name, object Value);

/// <summary>
/// The static methods of a CIM namespace as <see cref="DhcpCimSession"/> calls them: one call, the instances of its
/// <c>cmdletOutput</c> as property bags. The calls block; failures are <see cref="RemoteActionException"/>s, a cancelled
/// call an <see cref="OperationCanceledException"/>.
/// </summary>
internal interface ICimStaticMethods : IDisposable
{
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Invoke(
        string namespaceName,
        string className,
        string methodName,
        IReadOnlyList<CimInput> input,
        CancellationToken cancellationToken);
}

/// <summary><see cref="ICimStaticMethods"/> of one WS-Management session, which it owns with the window's logon.</summary>
[SupportedOSPlatform("windows")]
internal sealed class CimStaticMethods(CimSession cim, SessionLogon logon, TimeSpan timeout) : ICimStaticMethods
{
    private const string Output = "cmdletOutput";

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Invoke(
        string namespaceName,
        string className,
        string methodName,
        IReadOnlyList<CimInput> input,
        CancellationToken cancellationToken)
    {
        using var operation = new CimOperationOptions { Timeout = timeout, CancellationToken = cancellationToken };
        using var parameters = new CimMethodParametersCollection();
        foreach (var each in input)
        {
            parameters.Add(CimMethodParameter.Create(each.Name, each.Value, each.Value is bool ? CimType.Boolean : CimType.String, CimFlags.In));
        }

        try
        {
            using var result = cim.InvokeMethod(namespaceName, className, methodName, parameters, operation);
            EnsureSucceeded(result);
            return Instances(result.OutParameters[Output]?.Value);
        }
        catch (CimException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw CimCalls.Translate(ex);
        }
        catch (CimException)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    public void Dispose()
    {
        cim.Dispose();
        logon.Dispose();
    }

    /// <summary>The DHCP methods return a Windows or DHCP error code: 0 is success.</summary>
    private static void EnsureSucceeded(CimMethodResult result)
    {
        var code = result.ReturnValue?.Value switch
        {
            uint u => u,
            int i => unchecked((uint)i),
            _ => 0u,
        };
        if (code != 0)
        {
            throw new RemoteActionException(RemoteErrors.Classify(null, code)) { ErrorCode = unchecked((int)code) };
        }
    }

    private static List<IReadOnlyDictionary<string, object?>> Instances(object? value)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var instance in value as IEnumerable<CimInstance> ?? (value is CimInstance single ? [single] : []))
        {
            using (instance)
            {
                rows.Add(CimCalls.Properties(instance));
            }
        }

        return rows;
    }
}
