using AdMng.Core.PowerShell;
using AdMng.PowerShell.Tests.Planning;

namespace AdMng.PowerShell.Tests;

/// <summary>
/// An error quotes the line it happened in (the engine's concise view from the second line of a script, the position of a
/// terminating error). A line or a script with a plain-text secret is echoed masked (audit PS-13), so its errors show none.
/// </summary>
public sealed class ErrorQuotingTests
{
    private const string Secret = "Zx9!TajneHaslo";
    private const string Line = "$password='" + Secret + "'";

    private static string Everything(IEnumerable<PowerShellOutputItem> items) => string.Concat(items.OfType<PowerShellTextItem>().Select(t => t.Text));

    [Theory]
    [InlineData("$ErrorActionPreference='Stop'\nSet-AdmObject jan.kowalski -Rep @{userPassword='" + Secret + "'}", "holds secrets")]
    [InlineData("'a'\nSet-AdmObject jan.kowalski -Replace @{userPassword='" + Secret + "'}", "Set-AdmObject: 'userPassword' holds secrets")]
    [InlineData("'a'\n$ErrorActionPreference='Stop'; Get-AdmUser -Bogus 1 -Password '" + Secret + "'", "parameter name 'Bogus'")]
    [InlineData("'a'\nGet-AdmUser -Bogus 1 -Password '" + Secret + "'", "Get-AdmUser: A parameter cannot be found")]
    [InlineData(Line + "; throw 'boom'", "boom")]
    [InlineData("'x'\n" + Line + "; 1/0\n'y'", "divide by zero")]
    [InlineData("'a'\n" + Line + "; Get-Item -LiteralPath nothing-here; $Error[0]", "Get-Item: Cannot find path")]
    [InlineData("$ErrorView='NormalView'; " + Line + "; Get-Item -LiteralPath nothing-here", "Get-Item: Cannot find path")]
    [InlineData(Line + " )", "Unexpected token")]
    [InlineData("function f { " + Line + "; throw 'x' }\n$ErrorActionPreference='Stop'; f", "x")]
    public async Task An_error_of_a_script_with_a_secret_does_not_quote_it(string script, string message)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session, script);

        var text = Everything(items);
        Assert.DoesNotContain("Zx9!", text, StringComparison.Ordinal);
        Assert.Contains(message, text, StringComparison.Ordinal);
        Assert.True(TestSessions.End(items).HadErrors);
    }

    [Theory]
    [InlineData("$ErrorActionPreference='Stop'; g")]
    [InlineData("'a'\ng")]
    [InlineData("g; $Error[0]")]
    public async Task An_error_in_a_function_of_an_earlier_run_does_not_quote_its_secret_line(string script)
    {
        await using var harness = await PlanHarness.CreateAsync();
        await TestSessions.RunAsync(harness.Session, "function g {\n" + Line + "; Get-Item -LiteralPath nothing-here -ErrorAction Stop }");

        var items = await TestSessions.RunAsync(harness.Session, script);

        var text = Everything(items);
        Assert.DoesNotContain("Zx9!", text, StringComparison.Ordinal);
        Assert.Contains("Cannot find path", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("'a'\nGet-Item -LiteralPath nothing-here", "Line |")]
    [InlineData("$ErrorActionPreference='Stop'; Get-Item -LiteralPath nothing-here", "At line:1 char:")]
    [InlineData("throw 'boom'", "+ throw 'boom'")]
    public async Task An_error_of_a_script_without_a_secret_still_says_where_it_happened(string script, string place)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session, script);

        Assert.Contains(place, Everything(items), StringComparison.Ordinal);
    }
}
