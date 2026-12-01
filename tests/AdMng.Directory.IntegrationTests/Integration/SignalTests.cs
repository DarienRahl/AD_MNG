using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// Signals that reach a thread while it waits in libldap for the server's answer – in this process the SIGCHLD of every
/// child process that exits (ldapsearch, samba-tool, smbclient and the probe processes of other tests; in the Watchdog
/// service smbclient). The interrupted <c>poll()</c> must not end the request as "server down" (LDAP 81): the connection
/// is fine and the server still carries the request out. CI's lab job failed so now and then with "Add failed:
/// ServerUnavailable (LDAP 81)" during the bulk creation of contacts. libldap waits again only with
/// <c>LDAP_OPT_RESTART</c>, which <c>LdapConnectionFactory</c> switches on for the process
/// (<c>OpenLdapTls.EnableRestartOnSignals</c>; <c>tools/testlab/README.md</c>).
/// </summary>
/// <remarks>
/// The option is process-wide and stays on: in a full run the lab fixture's first connection switches it on before any
/// test. Only <c>LdapConnectionFactory</c> switches it on - no test does it by itself - so with the factory's call
/// commented out these tests fail, alone or in a full run (and, in a full run, so may other lab tests: the signals reach
/// their threads too). In the lab the paged search then failed in every run with "Search failed: ServerUnavailable
/// (LDAP 81)", and some of the 200 adds with "Add failed: ServerUnavailable (LDAP 81, Win32 0x0)" - all 200 contacts
/// existed afterwards. The adds depend on when the signals come and could pass by chance without the option.
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class SignalTests(LabFixture lab)
{
    private const string LinuxOnly = "Signals to the threads of this process and libldap's poll() are the Linux path; Windows has neither.";

    [Fact]
    public async Task SignalWhileAPageIsAwaited_NeitherFailsTheSearchNorDropsTheConnection()
    {
        LabSettings.RequireLab();
        Assert.SkipUnless(OperatingSystem.IsLinux(), LinuxOnly);
        var ct = TestContext.Current.CancellationToken;
        ThreadSignals.EnsureChildProcessHandling();
        await using var proxy = new TcpProxy(LabSettings.Server!, 389);
        var logs = new CapturingLoggerFactory();
        var options = LabSettings.Plain(LabSettings.AdminUser) with { Server = "127.0.0.1", Port = proxy.Port, MaxConnections = 1 };
        await using var session = await LabFixture.ConnectAsync(options, LabSettings.AdminPassword, logs, cancellationToken: ct);
        try
        {
            // Nothing else may run on the connection while it is stalled (e.g. abandons of the connect searches).
            await PoolTests.WaitUntilIdleAsync(((LdapDirectorySession)session).Pool, ct);
            var search = new DirectorySearch { BaseDn = LabSettings.EmployeesOu, Attributes = [Attr.Name], PageSize = 10, SizeLimit = 30 };
            await using var entries = session.SearchAsync(search, ct).GetAsyncEnumerator(ct);
            for (var i = 0; i < 10; i++)
            {
                Assert.True(await entries.MoveNextAsync());
            }

            // The second page is requested once the first one is consumed. Its answer is held back, so the request waits in
            // libldap's poll() - and a page cannot move to another connection (the paging cookie belongs to this one).
            proxy.StallExisting();
            var next = entries.MoveNextAsync().AsTask();
            try
            {
                await Task.Delay(300, ct);
                Assert.False(next.IsCompleted, "The second page arrived although the proxy held the answers back.");
                Assert.True(ThreadSignals.SendToEveryThread(ThreadSignals.ChildExited) > 0);
                await Task.Delay(200, ct);
            }
            finally
            {
                proxy.ResumeAll();
            }

            Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(30), ct));
            var count = 11;
            while (await entries.MoveNextAsync())
            {
                count++;
            }

            Assert.Equal(30, count);
            Assert.Empty(logs.WithEventId(1101).Select(r => r.Message)); // no connection dropped
        }
        finally
        {
            proxy.ResumeAll();
        }
    }

    [Fact]
    public async Task ParallelAdds_WhileChildProcessesOfThisProcessExit_AllSucceed()
    {
        LabSettings.RequireLab();
        Assert.SkipUnless(OperatingSystem.IsLinux(), LinuxOnly);
        const int Count = 200;
        var ct = TestContext.Current.CancellationToken;
        var logs = new CapturingLoggerFactory();
        await using var session = await LabFixture.ConnectAsync(LabSettings.Plain(LabSettings.AdminUser), LabSettings.AdminPassword, logs, cancellationToken: ct);
        var ou = await lab.CreateOuAsync(TestNames.Unique("Sygnały"));

        // As in a full run, where other tests of this process start ldapsearch or the probe processes while bulk adds are in
        // flight. Every exit sends SIGCHLD to this process, by preference to the thread that started the child - a thread
        // pool thread, which may by then wait in libldap for the answer to an add.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var exited = 0;
        var children = Task.Run(
            async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    using var child = Process.Start(new ProcessStartInfo("/bin/true") { UseShellExecute = false })!;
                    await child.WaitForExitAsync(CancellationToken.None);
                    Interlocked.Increment(ref exited);
                }
            },
            CancellationToken.None);

        var failures = new ConcurrentQueue<string>();
        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, Count),
                new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
                async (i, token) =>
                {
                    var dn = DistinguishedName.Parse(ou).Child("CN", $"Kontakt {i:D3} Źdźbło").ToString();
                    try
                    {
                        await session.AddAsync(
                            dn,
                            new Dictionary<string, IReadOnlyList<object>> { [Attr.ObjectClass] = ["top", "person", "organizationalPerson", ObjectClasses.Contact] },
                            token);
                    }
                    catch (DirectoryException ex)
                    {
                        failures.Enqueue($"{i}: {ex.Message}");
                    }
                });
        }
        finally
        {
            await stop.CancelAsync();
            await children;
        }

        var created = 0;
        await foreach (var _ in session.SearchAsync(new DirectorySearch { BaseDn = ou, Scope = SearchScope.OneLevel, Attributes = [Attr.Name] }, ct))
        {
            created++;
        }

        Assert.True(exited > 0, "No child process exited during the adds.");
        Assert.True(
            failures.IsEmpty,
            $"{failures.Count} of {Count} adds failed while child processes exited ({created} objects exist afterwards): "
            + string.Join("; ", failures.Take(3)));
        Assert.Empty(logs.WithEventId(1101).Select(r => r.Message)); // no connection dropped
        Assert.Equal(Count, created);
    }
}
