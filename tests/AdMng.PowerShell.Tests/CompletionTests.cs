using System.Management.Automation.Language;
using AdMng.Core.PowerShell;

namespace AdMng.PowerShell.Tests;

/// <summary>D5: completion through the engine in the window's runspace; no file system completion in R1.</summary>
public sealed class CompletionTests
{
    [Fact]
    public async Task Get_Ad_completes_to_the_adm_commands()
    {
        await using var session = await TestSessions.CreateAsync();

        var result = await session.CompleteAsync("Get-Ad", 6, TestContext.Current.CancellationToken);

        Assert.Contains(result.Matches, m => m.Text == "Get-AdmVersion" && m.Kind == PowerShellCompletionKind.Command);
        Assert.Equal(0, result.ReplacementIndex);
        Assert.Equal(6, result.ReplacementLength);
    }

    [Fact]
    public async Task A_parameter_is_completed_after_a_dash()
    {
        await using var session = await TestSessions.CreateAsync();

        var result = await session.CompleteAsync("Get-AdmVersion -Verb", 20, TestContext.Current.CancellationToken);

        Assert.Contains(result.Matches, m => m.Text == "-Verbose" && m.Kind == PowerShellCompletionKind.Parameter);
    }

    [Fact]
    public async Task A_variable_is_completed()
    {
        await using var session = await TestSessions.CreateAsync();

        var result = await session.CompleteAsync("$PSVer", 6, TestContext.Current.CancellationToken);

        Assert.Contains(result.Matches, m => m.Text == "$PSVersionTable" && m.Kind == PowerShellCompletionKind.Variable);
    }

    [Fact]
    public async Task Variables_the_operator_defined_are_completed()
    {
        await using var session = await TestSessions.CreateAsync();
        await TestSessions.RunAsync(session, "$myOwnVariable = 1");

        var result = await session.CompleteAsync("$myOwn", 6, TestContext.Current.CancellationToken);

        Assert.Contains(result.Matches, m => m.Text == "$myOwnVariable");
    }

    [Theory]
    [InlineData("Get-ChildItem /", 15)]
    [InlineData("Get-Content ./", 14)]
    [InlineData("Set-Location ~/", 15)]
    public async Task Files_and_folders_are_never_offered(string input, int cursor)
    {
        await using var session = await TestSessions.CreateAsync();

        var result = await session.CompleteAsync(input, cursor, TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
    }

    /// <summary>
    /// A container's DN is directory data, and PowerShell ends a single-quoted string at a typographic quote too: an OU named
    /// <c>a’|calc #</c> must complete to one string, not to a command.
    /// </summary>
    [Theory]
    [InlineData("OU=a\u2019|calc #,DC=contoso,DC=test")]
    [InlineData("OU=\u2018x\u201A;calc\u201B,DC=contoso,DC=test")]
    [InlineData("OU=O'Brien,DC=contoso,DC=test")]
    public async Task A_completed_container_is_one_string_whatever_its_name_holds(string dn)
    {
        var context = new FakeWindowContext();
        context.KnownContainers.Remember(dn);
        await using var session = await TestSessions.CreateAsync(context);
        const string Input = "Get-AdmUser -SearchBase ";

        var result = await session.CompleteAsync(Input, Input.Length, TestContext.Current.CancellationToken);

        var inserted = Assert.Single(result.Matches, m => m.ListText == dn).Text;
        var script = Parser.ParseInput(Input + inserted, out _, out var errors);
        Assert.Empty(errors);
        var command = Assert.IsType<CommandAst>(Assert.Single(script.FindAll(a => a is CommandAst, searchNestedScriptBlocks: true)));
        Assert.Equal(dn, Assert.IsType<StringConstantExpressionAst>(command.CommandElements[^1]).Value);
    }

    [Fact]
    public async Task Nothing_is_completed_while_a_command_runs()
    {
        await using var session = await TestSessions.CreateAsync();
        await using var run = session.RunAsync("Read-Host 'x'", TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
        Assert.True(await run.MoveNextAsync());

        var result = await session.CompleteAsync("Get-Ad", 6, TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
        Assert.Same(PowerShellCompletionResult.Empty, result);
        Assert.IsType<PowerShellPromptItem>(run.Current).Respond("done");
        while (await run.MoveNextAsync())
        {
        }
    }

    [Fact]
    public async Task Completion_leaves_the_runspace_ready_for_the_next_command()
    {
        await using var session = await TestSessions.CreateAsync();

        await session.CompleteAsync("Get-Ad", 6, TestContext.Current.CancellationToken);
        var items = await TestSessions.RunAsync(session, "'ok'");

        Assert.Equal("ok\n", TestSessions.Text(items));
    }

    [Fact]
    public async Task A_cursor_outside_the_input_is_clamped()
    {
        await using var session = await TestSessions.CreateAsync();

        var result = await session.CompleteAsync("Get-Ad", 99, TestContext.Current.CancellationToken);

        Assert.Contains(result.Matches, m => m.Text == "Get-AdmVersion");
    }

    /// <summary>
    /// Audit PS-10: completion runs the session's <c>TabExpansion2</c> - a function the operator can replace - on the window's runspace
    /// with the session's gate held, and nothing could end it: the window ran no command any more until it was closed.
    /// </summary>
    [Fact]
    public async Task A_completion_that_loops_ends_at_its_time_limit_and_the_next_command_runs()
    {
        await using var session = await PowerShellSession.CreateAsync(
            new PowerShellSessionOptions { LockdownProbe = new FakeLockdownProbe(), CompletionTimeLimit = TimeSpan.FromMilliseconds(300) },
            TestContext.Current.CancellationToken);
        await TestSessions.RunAsync(session, "function global:TabExpansion2 { while ($true) { } }");

        var result = await session.CompleteAsync("Get-Ad", 6, TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Empty(result.Matches);
        Assert.Equal("ok\n", TestSessions.Text(await TestSessions.RunAsync(session, "'ok'")));
    }

    [Fact]
    public async Task Stop_ends_a_completion_that_loops()
    {
        await using var session = await TestSessions.CreateAsync();
        await TestSessions.RunAsync(session, "function global:TabExpansion2 { while ($true) { } }");

        var completing = session.CompleteAsync("Get-Ad", 6, TestContext.Current.CancellationToken).AsTask();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(completing.IsCompleted);
        await session.StopAsync().WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        // Well before the time limit of the completion (5 s).
        var result = await completing.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        Assert.Empty(result.Matches);
        Assert.Equal("ok\n", TestSessions.Text(await TestSessions.RunAsync(session, "'ok'")));
    }

    [Fact]
    public async Task Cancelling_its_token_ends_a_completion_that_loops()
    {
        await using var session = await TestSessions.CreateAsync();
        await TestSessions.RunAsync(session, "function global:TabExpansion2 { while ($true) { } }");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var completing = session.CompleteAsync("Get-Ad", 6, cts.Token).AsTask();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(completing.IsCompleted);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => completing.WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));
        Assert.Equal("ok\n", TestSessions.Text(await TestSessions.RunAsync(session, "'ok'")));
    }
}
