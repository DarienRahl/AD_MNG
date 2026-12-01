using System.Reflection;
using System.Windows;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;

namespace AdMng.App.UiTests;

/// <summary>
/// The styles of the controls of our own and the banners of before, asserted at run time over the application's resources (0.16.1,
/// in place of two text rules of <c>XamlSourceTests</c> that read comments - audit ACV-6): every control that declares a
/// <c>StyleKey</c> takes that style by itself, a style of its own type; and the two banner styles of before stage V2
/// (<c>Ad.ErrorBar</c>, <c>Ad.WarningBar</c>, removed in V2b-5a) are no resource of the application - a view that named one fails
/// <c>XamlSourceTests.EveryAdResourceKeyUsedInXaml_IsDefined</c>, and a style that came back fails here.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ControlStyleUiTests
{
    [Fact]
    public Task EveryControlOfOurs_ThatDeclaresAStyleKey_TakesThatStyleByItself() => WpfTestHost.RunAsync(async () =>
    {
        // Found by reflection, so a new control is checked without a list to edit.
        var types = typeof(StatusLine).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(StatusLine).Namespace
                && typeof(FrameworkElement).IsAssignableFrom(type)
                && type.GetField("StyleKey", BindingFlags.Public | BindingFlags.Static) is { IsLiteral: true })
            .OrderBy(type => type.Name, StringComparer.Ordinal)
            .ToList();
        Assert.Contains(typeof(StatusLine), types);
        Assert.Contains(typeof(EmptyState), types);

        var controls = types.Select(type => Assert.IsAssignableFrom<FrameworkElement>(Activator.CreateInstance(type))).ToArray();
        var window = ControlHost.Show(controls);
        try
        {
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            foreach (var control in controls)
            {
                var type = control.GetType();
                var key = Assert.IsType<string>(type.GetField("StyleKey", BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue());
                Assert.StartsWith("Ad.", key, StringComparison.Ordinal);
                var style = Assert.IsType<Style>(Application.Current.TryFindResource(key));
                Assert.True(style.TargetType.IsAssignableFrom(type), $"{key} is not a style of {type.Name}");
                Assert.Same(style, control.Style);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Theory]
    [InlineData("Ad.ErrorBar")]
    [InlineData("Ad.WarningBar")]
    public Task TheBannersOfBefore_AreNoResourcesOfTheApplication(string key) => WpfTestHost.RunAsync(() =>
    {
        // The application's dictionaries are loaded (a key of the same dictionary is there), and the banner is not.
        Assert.IsType<Style>(Application.Current.TryFindResource(StatusLine.StyleKey));
        Assert.Null(Application.Current.TryFindResource(key));
        return Task.CompletedTask;
    });
}
