using AdMng.Core.PowerShell;

namespace AdMng.PowerShell.Tests;

/// <summary>
/// Where the window's session starts (docs/dev/microsoft-store.md D28): in <see cref="PowerShellSessionOptions.InitialLocation"/> – the
/// program gives the user's Documents folder, in the zip and in the Store edition –, so a relative path such as
/// <c>Export-AdmList list.csv</c> means a file there, not beside the program or in the folder Windows started it in (System32 for a
/// packaged program started from Start). Every runspace of the session starts there, the new one after the trusted mode too; without a
/// location, or when the folder is gone, the session keeps the process's current directory, as before.
/// </summary>
public sealed class InitialLocationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Brackets and a space: a folder name the engine would read as a wildcard pattern if it were not set literally.
    private readonly DirectoryInfo _folder = System.IO.Directory.CreateTempSubdirectory("admng-initial [1] ");

    public void Dispose() => _folder.Delete(recursive: true);

    private static Task<PowerShellSession> CreateAsync(string? initialLocation, RecordingWindowServices? services = null) =>
        PowerShellSession.CreateAsync(
            new PowerShellSessionOptions
            {
                Context = new FakeWindowContext(services: services),
                LockdownProbe = new FakeLockdownProbe(),
                InitialLocation = initialLocation,
            },
            Ct);

    [Fact]
    public async Task The_session_starts_in_its_initial_location_and_a_relative_export_path_means_a_file_there()
    {
        var services = new RecordingWindowServices();
        var processDirectory = Environment.CurrentDirectory;
        await using var session = await CreateAsync(_folder.FullName, services);

        Assert.Equal(_folder.FullName + "\n", TestSessions.Text(await TestSessions.RunAsync(session, "(Get-Location).ProviderPath")));

        // The engine's location is its own: the process's current directory (the whole program's) stays where it was.
        Assert.Equal(processDirectory, Environment.CurrentDirectory);
        var export = await TestSessions.RunAsync(session, "1 | Export-AdmList list.csv");

        Assert.False(TestSessions.End(export).HadErrors, TestSessions.Dump(export));
        Assert.Equal(Path.Combine(_folder.FullName, "list.csv"), Assert.Single(services.Exports).Path);
    }

    [Fact]
    public async Task The_new_runspace_after_the_trusted_mode_starts_in_the_initial_location_again()
    {
        await using var session = await CreateAsync(_folder.FullName);
        var elsewhere = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
        await TestSessions.RunAsync(session, $"Set-Location -LiteralPath '{elsewhere}'");
        Assert.Equal(elsewhere + "\n", TestSessions.Text(await TestSessions.RunAsync(session, "(Get-Location).ProviderPath")));

        await session.SetLanguageModeAsync(PowerShellLanguageMode.Full, Ct);
        await session.SetLanguageModeAsync(PowerShellLanguageMode.Constrained, Ct);

        Assert.Equal(_folder.FullName + "\n", TestSessions.Text(await TestSessions.RunAsync(session, "(Get-Location).ProviderPath")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Without_an_initial_location_the_session_keeps_the_current_directory(string? initialLocation)
    {
        await using var session = await CreateAsync(initialLocation);

        Assert.Equal(Environment.CurrentDirectory.TrimEnd(Path.DirectorySeparatorChar) + "\n",
            TestSessions.Text(await TestSessions.RunAsync(session, "(Get-Location).ProviderPath")).Replace(Path.DirectorySeparatorChar + "\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_folder_that_is_gone_does_not_stop_the_session_which_keeps_the_current_directory()
    {
        var gone = Path.Combine(_folder.FullName, "gone");
        await using var session = await CreateAsync(gone);

        var location = await TestSessions.RunAsync(session, "(Get-Location).ProviderPath");

        Assert.False(TestSessions.End(location).HadErrors, TestSessions.Dump(location));
        Assert.DoesNotContain("gone", TestSessions.Text(location), StringComparison.Ordinal);
    }
}
