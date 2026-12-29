using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.PropertySheets;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The rarer ADUC property tabs (docs/dev/p6-aduc-tabs.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The tabs need a directory and its schema, so the disconnected property sheet cannot show them: here every new field
    /// and page type must have a template of its own where the pages of a sheet look for one, and each template must load
    /// (a missing resource or a wrong name throws). The UI tests render the tabs over the fake directory.
    /// </summary>
    private static void RenderRareTabs(IServiceProvider services, IWindowService windows)
    {
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var sheet = (PropertiesWindow)windows.CreateWindow(factory.CreatePropertySheet("CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test"));
        UiTestSupport.ShowOffScreen(sheet);
        foreach (var type in (Type[])
        [
            typeof(DialInAccessFieldViewModel), typeof(CallbackFieldViewModel), typeof(StaticAddressFieldViewModel),
            typeof(StaticRoutesFieldViewModel), typeof(UnixIdFieldViewModel), typeof(UnixGroupFieldViewModel),
            typeof(UnixGroupListFieldViewModel), typeof(PasswordReplicationPageViewModel),
        ])
        {
            // A type without a template of its own would take the one of a base type (or show its class name).
            if (sheet.PageTabs.TryFindResource(new DataTemplateKey(type)) is not DataTemplate template || !Equals(template.DataType, type))
            {
                throw new InvalidOperationException($"The property sheet has no template of its own for {type.Name}.");
            }

            _ = template.LoadContent() ?? throw new InvalidOperationException($"The template of {type.Name} is empty.");
        }

        sheet.Close();
    }
}
