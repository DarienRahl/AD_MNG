using AdMng.App.Infrastructure;
using AdMng.App.PowerShell;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.UiTests.PowerShell;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.PowerShell;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// Release screenshot 44 of the PowerShell window (track R, stage R1; docs/dev/r1-powershell-window.md): two read commands over the
/// sample company, run by the real engine (a runspace of the test process) on the window's session - the enabled accounts of the
/// accounting department and the members of its group, with the distinguished names as links - and a third command typed in the
/// editor, drawn in the colours of its tokens. The window is opened as the PowerShell UI tests open it
/// (<see cref="PowerShellUiSupport.OpenAsync"/>), with no recording policy of the build agent (<see cref="ScriptedPolicySource"/>), and
/// made wide enough that no distinguished name is cut. UI in the language of <see cref="ScreenshotWriter.LanguageVariable"/>, light
/// theme. Like <see cref="ScreenshotTests"/> it runs only when <see cref="ScreenshotWriter.DirectoryVariable"/> is set; the class name
/// starts with "ScreenshotTests" so the CI step "Screenshots" takes it too.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ScreenshotTestsPowerShell
{
    private const double ClientWidth = 1280;
    private const double ClientHeight = 640;

    private static readonly ScreenshotInfo Commands = new(
        "44-powershell.png",
        "Okno PowerShell – polecenia odczytu AD Managera w sesji okna (ten sam kontroler domeny i konto), nazwy wyróżniające w wynikach otwierają obiekty",
        "PowerShell window – AD Manager's read commands over the window's session (the same domain controller and account), distinguished names in the results open the objects");

    [Fact]
    public Task Screenshot44_PowerShellWindow() => ShootAsync(async (context, window) =>
    {
        var company = context.Company;
        await ScreenshotWriter.ShowWithClientSizeAsync(window, ClientWidth, ClientHeight);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // The enabled accounts of the accounting department: Zbigniew Kaźmierczak is disabled, so two of its three people.
        await PowerShellUiSupport.RunAsync(window, "Get-AdmUser -Department 'Księgowość' -Enabled $true");
        await UiWait.UntilAsync(() => Links(window).Count == 2, "the two enabled accounts of the accounting department");
        string[] enabled = [company.GrazynaDabrowska, company.MalgorzataWojcik];
        Assert.Equal(enabled, Links(window).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        // The members of its group, the disabled account too (Enabled: False).
        await PowerShellUiSupport.RunAsync(window, "Get-AdmGroupMember GG_Ksiegowosc");
        await UiWait.UntilAsync(() => Links(window).Count == 5, "the three members of GG_Ksiegowosc");
        Assert.Contains(Links(window), dn => string.Equals(dn, company.ZbigniewKazmierczak, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(PowerShellUiSupport.Lines(window, PowerShellLineKind.Error));
        Assert.Equal(PageStatusKind.Done, window.ViewModel.Status.Current.Kind);

        // A command typed and not run yet: the editor draws its tokens in the theme's colours.
        const string Typed = "Get-AdmUser -Department IT -Properties mail | Out-AdmGrid";
        window.EditorControl.Box.Text = Typed;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(Typed, window.ViewModel.Input.Text);

        await ScreenshotWriter.SaveAsync(window, Commands, dark: false);
    });

    /// <summary>The distinguished names the scrollback shows as links, in order; a name the table cut would not be one of the directory.</summary>
    private static List<string> Links(PowerShellWindow window) =>
        [.. window.ViewModel.Output.Lines.SelectMany(line => line.Runs).Where(run => run.IsLink).Select(run => run.DistinguishedName!)];

    private static Task ShootAsync(Func<UiTestContext, PowerShellWindow, Task> shoot)
    {
        ScreenshotWriter.RequireOutputDirectory();
        return WpfTestHost.RunAsync(async () =>
        {
            var (created, _, _, window) = await PowerShellUiSupport.OpenAsync(
                services => services.Replace(ServiceDescriptor.Singleton<IPowerShellPolicySource>(new ScriptedPolicySource())),
                ScreenshotWriter.Language);
            await using var context = created;
            var themes = context.Services.GetRequiredService<IThemeService>();
            themes.Apply(ThemePreference.Light);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            try
            {
                await shoot(context, window);
                context.AssertHealthy();
            }
            finally
            {
                UiTestSupport.CloseAllWindows();
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
                themes.Apply(ThemePreference.System);
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
            }
        });
    }
}
