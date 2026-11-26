using System.Management.Automation.Runspaces;

namespace AdMng.PowerShell.Tests;

/// <summary>
/// Audit CI-E, the empty output under load: <c>EnvironmentTests</c> got "" (a run that completed without output or error) when it was
/// among the first sessions of the test process, made at the same moment as others. PowerShell 7.6 keeps what it finds in its core
/// assembly in two caches - the cmdlets and the providers - that the first default session state of a process fills one after the
/// other without a lock (<c>PSSnapInHelpers.AnalyzePSSnapInAssembly</c>), so a default state made at that moment came out with the
/// cmdlets and none of the providers: no drive at all, <c>$env:NAME</c> silently empty, <c>Get-Location</c> failing (or, the other way
/// round, the providers without the engine's cmdlets). Measured in fresh processes of four sessions each under load: 10 of 150 had
/// such a session. The session makes its default states one at a time in the process and makes one again that came out incomplete.
/// </summary>
public sealed class DefaultSessionStateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sessions_created_at_the_same_moment_make_their_default_states_one_at_a_time()
    {
        var inside = 0;
        var overlapped = 0;
        using var another = new ManualResetEventSlim();
        InitialSessionState Create()
        {
            if (Interlocked.Increment(ref inside) > 1)
            {
                Volatile.Write(ref overlapped, 1);
                another.Set();
            }
            else
            {
                // Long enough for the other session to come in, unless it waits for this one.
                another.Wait(TimeSpan.FromMilliseconds(500), Ct);
            }

            try
            {
                return InitialSessionState.CreateDefault();
            }
            finally
            {
                Interlocked.Decrement(ref inside);
            }
        }

        var sessions = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => CreateAsync(Create), Ct)));
        try
        {
            Assert.Equal(0, Volatile.Read(ref overlapped));
        }
        finally
        {
            foreach (var session in sessions)
            {
                await session.DisposeAsync();
            }
        }
    }

    /// <summary>What the engine's race gives: a default state with the cmdlets and without the providers, or the other way round.</summary>
    [Theory]
    [InlineData("providers")]
    [InlineData("cmdlets")]
    public async Task A_default_state_that_came_out_without_the_engines_providers_or_cmdlets_is_made_again(string missing)
    {
        var calls = 0;
        InitialSessionState Create()
        {
            var state = InitialSessionState.CreateDefault();
            if (Interlocked.Increment(ref calls) == 1)
            {
                Strip(state, missing);
            }

            return state;
        }

        await using var session = await CreateAsync(Create);
        var items = await TestSessions.RunAsync(session, "$env:POWERSHELL_TELEMETRY_OPTOUT; Test-Path Env:PSModuleAnalysisCachePath; Get-Location | Out-Null; 'done'");

        Assert.Equal("1\nTrue\ndone\n", TestSessions.Text(items));
        Assert.Equal(string.Empty, TestSessions.Text(items, Core.PowerShell.PowerShellStream.Error));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task A_default_state_that_stays_incomplete_is_an_error_of_the_start_not_a_window_without_drives()
    {
        var calls = 0;
        InitialSessionState Create()
        {
            Interlocked.Increment(ref calls);
            var state = InitialSessionState.CreateDefault();
            Strip(state, "providers");
            return state;
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateAsync(Create));

        Assert.Contains("providers", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, calls);
    }

    private static void Strip(InitialSessionState state, string what)
    {
        if (what == "providers")
        {
            state.Providers.Clear();
            return;
        }

        for (var index = state.Commands.Count - 1; index >= 0; index--)
        {
            if (state.Commands[index] is SessionStateCmdletEntry)
            {
                state.Commands.RemoveItem(index);
            }
        }
    }

    private static Task<PowerShellSession> CreateAsync(Func<InitialSessionState> defaultState) =>
        PowerShellSession.CreateAsync(
            new PowerShellSessionOptions { Context = new FakeWindowContext(), LockdownProbe = new FakeLockdownProbe(), DefaultState = defaultState },
            Ct);
}
