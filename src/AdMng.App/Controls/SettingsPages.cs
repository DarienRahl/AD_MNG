using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace AdMng.App.Controls;

/// <summary>
/// The page host of the settings window (docs/dev/v5-settings.md D2; style <c>Ad.SettingsPages</c>): a <see cref="TabControl"/>
/// whose template has no tab strip - it shows the content of the selected <see cref="TabItem"/>, one per category, chosen by
/// id (<c>SelectedValuePath="Tag"</c>) by the category list on the left. The tab items are declared inline, so every
/// <c>x:Name</c> in a page stays a field of the window.
/// </summary>
/// <remarks>
/// <para>For a screen reader the host is a plain pane (<see cref="FrameworkElementAutomationPeer"/>): it sees the page that is
/// shown and no list of hidden tab items - the category list is the list.</para>
/// <para>The keys of a tab control (Ctrl+Tab, Ctrl+Page Up/Down) are not handled here: the window binds Ctrl+Tab and
/// Ctrl+Shift+Tab itself, so they go round the shown categories wherever the focus is (D2).</para>
/// </remarks>
public class SettingsPages : TabControl
{
    /// <summary>The resource key of the style in Themes/Controls.xaml.</summary>
    public const string StyleKey = "Ad.SettingsPages";

    static SettingsPages()
    {
        FocusableProperty.OverrideMetadata(typeof(SettingsPages), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(SettingsPages), new FrameworkPropertyMetadata(false));
    }

    public SettingsPages() => SetResourceReference(StyleProperty, StyleKey);

    protected override AutomationPeer OnCreateAutomationPeer() => new SettingsPagesAutomationPeer(this);

    /// <summary>The keys of a tab control are the window's (Ctrl+Tab goes round the categories): nothing is handled here.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
    }

    /// <summary>The host as a pane whose children are the elements of the page shown; no tab item is an element of it.</summary>
    private sealed class SettingsPagesAutomationPeer(SettingsPages owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(SettingsPages);
    }
}
