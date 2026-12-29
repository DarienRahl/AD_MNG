using AdMng.App.Services;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Pki;

/// <summary>
/// The App's <see cref="IPkiNavigator"/> (docs/dev/p-certificate-services.md 3.4, 3.13 item E; scoped – one per connection
/// window): opens the connection's <i>Certyfikaty</i> window on a page, or activates the open one and navigates it
/// (<see cref="ToolWindows.ShowCertificates"/>, one window per connection window). UI thread only.
/// </summary>
/// <param name="tools">The connection window's tool windows.</param>
public sealed class PkiNavigator(ToolWindows tools) : IPkiNavigator
{
    private readonly ToolWindows _tools = tools ?? throw new ArgumentNullException(nameof(tools));

    /// <summary>Always true: the App has the window.</summary>
    public bool CanOpen => true;

    public void Open(PkiPageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _tools.ShowCertificates(request);
    }
}
