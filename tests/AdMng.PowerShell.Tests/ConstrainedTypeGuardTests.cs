using AdMng.Core.PowerShell;
using AdMng.PowerShell.Guards;

namespace AdMng.PowerShell.Tests;

/// <summary>
/// No way to Active Directory past the change plan in the default mode (CLAUDE.md rule 5): the types of the Windows engine that write
/// to AD with the operator's own identity (ADSI, WMI, a CIM session) are not core types in the window, so ConstrainedLanguage lets no
/// method of theirs run and no property be set (<see cref="ConstrainedTypeGuard"/>). The behaviour is checked on Windows, where the
/// engine counts them as core types; a CIM session, a core type on every system, on every system. The trusted mode (which asks
/// first and says that it changes the directory around the plan) keeps them.
/// </summary>
public sealed class ConstrainedTypeGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task No_type_that_writes_to_the_directory_is_a_core_type_of_a_window_session()
    {
        await using var session = await TestSessions.CreateAsync();

        var core = ConstrainedTypeGuard.CoreTypes().Keys.Cast<Type>().Select(type => type.FullName).ToList();

        Assert.Contains("System.String", core);
        Assert.Empty(core.Intersect(ConstrainedTypeGuard.TypeNames));
    }

    /// <summary>The restriction keeps the type's accelerator: the name still works, and in the trusted mode the type does.</summary>
    [Fact]
    public async Task The_names_of_the_types_are_still_known()
    {
        await using var session = await TestSessions.CreateAsync();

        var items = await TestSessions.RunAsync(session, "$t = [cimsession]; $t.FullName");

        Assert.Equal("Microsoft.Management.Infrastructure.CimSession\n", TestSessions.Text(items));
    }

    [Theory]
    [InlineData("[cimsession]::Create('localhost')")]
    [InlineData("$c = [cimsession]; $c::Create('localhost')")]
    public async Task No_CIM_session_is_made_in_constrained_language(string script)
    {
        await using var session = await TestSessions.CreateAsync();

        var items = await TestSessions.RunAsync(session, script);

        Assert.Contains("language mode", TestSessions.Text(items, PowerShellStream.Error), StringComparison.OrdinalIgnoreCase);
    }

    public static TheoryData<string> WaysToWriteWithAdsiOrWmi =>
    [
        "$e = [adsi]\"WinNT://$env:COMPUTERNAME,computer\"; $e.SetInfo()",
        "$e = [adsi]\"WinNT://$env:COMPUTERNAME,computer\"; $e.PSBase.CommitChanges()",
        "$e = [adsi]\"WinNT://$env:COMPUTERNAME,computer\"; $e.Description = 'x'",
        "$e = \"WinNT://$env:COMPUTERNAME,computer\" -as [adsi]; $e.Put('Description', 'x')",
        "[adsi]$e = \"WinNT://$env:COMPUTERNAME,computer\"; $e | ForEach-Object -MemberName SetInfo",
        "New-Object -TypeName System.DirectoryServices.DirectoryEntry -ArgumentList 'WinNT://.'",
        "New-Object adsisearcher '(objectClass=user)'",
        "$s = [adsisearcher]'(objectClass=user)'; $s.FindOne()",
        "$c = [wmiclass]'Win32_Process'; $c.Create('cmd.exe')",
        "$w = [wmi]'Win32_LogicalDisk.DeviceID=\"C:\"'; $w.Put()",
        "$s = [wmisearcher]'select * from Win32_ComputerSystem'; $s.Get()",
    ];

    [Theory]
    [MemberData(nameof(WaysToWriteWithAdsiOrWmi))]
    public async Task No_ADSI_or_WMI_write_works_in_constrained_language(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ADSI and WMI exist on Windows only.");
        await using var session = await TestSessions.CreateAsync();

        var items = await TestSessions.RunAsync(session, script);

        Assert.Contains("language mode", TestSessions.Text(items, PowerShellStream.Error), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_trusted_mode_is_not_restricted()
    {
        await using var session = await TestSessions.CreateAsync();
        await session.SetLanguageModeAsync(PowerShellLanguageMode.Full, Ct);

        var items = await TestSessions.RunAsync(session, "[cimsession]::Create($null).ComputerName; 'done'");

        Assert.DoesNotContain("language mode", TestSessions.Text(items, PowerShellStream.Error), StringComparison.OrdinalIgnoreCase);
    }
}
