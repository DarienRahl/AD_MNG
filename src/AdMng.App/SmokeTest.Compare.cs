using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The comparison of two objects and of two OUs (docs/dev/p4-compare.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the two-object comparison of a pair and the comparison of two OUs - "not connected", nothing to compare.
    /// The finished comparisons need a directory: the UI tests render them over the fake one.
    /// </summary>
    private static async Task RenderComparisonsAsync(IServiceProvider services, IWindowService windows)
    {
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var pairWindow = (CompareObjectsWindow)windows.CreateWindow(factory.CreateObjectComparisonPair(
            "CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test",
            "CN=Łukasz Wiśniewski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test"));
        UiTestSupport.ShowOffScreen(pairWindow);
        var ousWindow = (CompareOusWindow)windows.CreateWindow(factory.CreateOuComparison("OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test"));
        UiTestSupport.ShowOffScreen(ousWindow);
        ousWindow.AttributesExpander.IsExpanded = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);

        if (ousWindow.ViewModel.CompareCommand.CanExecute(null) || ousWindow.ViewModel.ChooseBCommand.CanExecute(null)
            || pairWindow.TargetBox.Visibility == System.Windows.Visibility.Visible)
        {
            throw new InvalidOperationException("A comparison window without a session should only say so.");
        }
    }
}
