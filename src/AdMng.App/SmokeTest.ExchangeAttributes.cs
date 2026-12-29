using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.PropertySheets;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The Exchange attributes of the E-mail Addresses tab (docs/dev/p3-exchange-attributes.md 7) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The tab needs a directory with the Exchange schema, so the disconnected property sheet cannot show it: the note about
    /// the email address policy, the one field type of the stage without a template before it, must have a template of its
    /// own where a page of a sheet looks for one, and that template must load (a missing resource or a wrong name throws).
    /// The other fields use the templates every sheet has. The UI tests render the tab over the fake directory.
    /// </summary>
    private static void RenderExchangeAttributes(IServiceProvider services, IWindowService windows)
    {
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var sheet = (PropertiesWindow)windows.CreateWindow(factory.CreatePropertySheet("CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test"));
        UiTestSupport.ShowOffScreen(sheet);
        var type = typeof(NoteFieldViewModel);
        if (sheet.PageTabs.TryFindResource(new DataTemplateKey(type)) is not DataTemplate template || !Equals(template.DataType, type))
        {
            throw new InvalidOperationException($"The property sheet has no template of its own for {type.Name}.");
        }

        _ = template.LoadContent() ?? throw new InvalidOperationException($"The template of {type.Name} is empty.");
        sheet.Close();
    }
}
