using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.MailAddresses;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.ExchangeAttributes;

/// <summary>
/// The Exchange attributes of the E-mail Addresses tab in the views (design note docs/dev/p3-exchange-attributes.md 3, 7)
/// over the fake directory with the Exchange schema and a forest of one domain: the tab of a user, a contact and a group in
/// both languages, the policy note, the locked target address, the field errors and the findings of the plan. Every test
/// ends without a binding error. The logic itself is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ExchangeTabUiTests
{
    private const string JanTarget = "SMTP:jan@firma.example";

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task AUsersTab_ShowsTheSections_TheNote_AndTheLockedTargetAddress_AndApplies(string language) => WpfTestHost.RunAsync(async () =>
    {
        var context = await CreateAsync(language);
        await using var disposal = context;
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var session = context.Directory.Session;
        var jan = context.Company.JanKowalski;
        session.SetValues(jan, Attr.MailNickname, "jan");
        session.SetValues(jan, Attr.TargetAddress, JanTarget);
        session.SetValues(jan, "extensionAttribute1", "Dział X");
        session.SetValues(jan, MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB01,DC=contoso,DC=test");
        session.SetValues(jan, MailAddressRules.RecipientDisplayTypeAttribute, "0");

        var window = await OpenSheetAsync(context, jan);
        await ShowEmailAsync(window);

        // The sections of the tab and the note about the email address policy, with its name for screen readers.
        Assert.Equal(
            [localizer[L.ExchangeAttributes.SectionExchange], localizer[L.ExchangeAttributes.SectionCustom]], HeadersShown(window));
        var note = await ElementAsync<TextBlock>(window, "NoteText");
        Assert.True(note.IsVisible);
        Assert.Equal(localizer[L.ExchangeAttributes.PolicyNote], note.Text);
        Assert.Contains(
            UiWait.Descendants<TextBlock>(await ElementAsync<DockPanel>(window, "NoteLine")),
            t => AutomationProperties.GetName(t) == localizer[L.MailAddresses.MarkPolicy]);

        // A mailbox account: the target address is read only, with the reason beside its lock.
        var target = await BoxAsync(window, Attr.TargetAddress);
        Assert.True(target.IsReadOnly);
        Assert.Equal(JanTarget, target.Text);
        var locked = localizer[L.ExchangeAttributes.TargetAddressLocked];
        Assert.Contains(UiWait.Descendants<TextBlock>(window), t => t.IsVisible && Equals(t.ToolTip, locked));

        // An alias Exchange would not take is said under the field, and Apply is not offered.
        var alias = await BoxAsync(window, Attr.MailNickname);
        var refused = localizer[L.ExchangeAttributes.NicknameRefused];
        alias.Text = "jan kowalski";
        await UiWait.UntilAsync(() => IsShown(window, refused), "why the alias is refused");
        Assert.False(window.ViewModel.ApplyCommand.CanExecute(null));
        alias.Text = "jan.kowalski";
        await UiWait.UntilAsync(() => !IsShown(window, refused), "the error goes");

        // The alias, a custom attribute and hiding are written; the target address is not.
        Assert.Equal("Dział X", (await BoxAsync(window, "extensionAttribute1")).Text);
        (await BoxAsync(window, "extensionAttribute15")).Text = "Zażółć gęślą jaźń";
        var hide = Assert.Single(
            UiWait.Descendants<CheckBox>(window), c => c.DataContext is CheckFieldViewModel { Attribute: Attr.HideFromAddressLists });
        Assert.False(hide.IsChecked);
        hide.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        session.ClearOperations();
        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(["jan.kowalski"], session.GetValues(jan, Attr.MailNickname));
        Assert.Equal(["Zażółć gęślą jaźń"], session.GetValues(jan, "extensionAttribute15"));
        Assert.Equal(["TRUE"], session.GetValues(jan, Attr.HideFromAddressLists));
        Assert.Equal([JanTarget], session.GetValues(jan, Attr.TargetAddress));
        Assert.DoesNotContain(session.Writes.SelectMany(w => w.Modifications), m => m.Attribute == Attr.TargetAddress);
        Assert.False(window.ViewModel.HasChanges);
        Assert.Equal(0, context.Connector.GlobalCatalogConnectCount);
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task AContactsTab_WritesTheTargetAddressAsSmtp_AndShowsATakenAliasOnItsField(string language) => WpfTestHost.RunAsync(async () =>
    {
        var context = await CreateAsync(language);
        await using var disposal = context;
        var session = context.Directory.Session;
        var anna = context.Directory.AddContact("Anna", "Zewnętrzna", context.Company.ItOu);
        session.SetValues(context.Company.LukaszWisniewski, Attr.MailNickname, "lukasz");

        var window = await OpenSheetAsync(context, anna);
        await ShowEmailAsync(window);

        // No policy covers the contact: no note; the target address may be changed.
        Assert.DoesNotContain(UiWait.Descendants<TextBlock>(window), t => t.Name == "NoteText" && t.IsVisible);
        var target = await BoxAsync(window, Attr.TargetAddress);
        Assert.False(target.IsReadOnly);
        target.Text = "anna@firma.example";
        var alias = await BoxAsync(window, Attr.MailNickname);
        alias.Text = "Lukasz";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        session.ClearOperations();

        // Another object has the alias: nothing is written, the field says who.
        Assert.False(await window.ViewModel.ApplyChangesAsync());
        var field = (FieldViewModel)alias.DataContext;
        await UiWait.UntilAsync(() => field.Issue is { } issue && IsShown(window, issue), "the finding on the alias");
        Assert.True(field.IsIssueError);
        Assert.Contains("Łukasz Wiśniewski", field.Issue, StringComparison.Ordinal);
        Assert.Empty(session.Writes);

        alias.Text = "anna.z";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(["SMTP:anna@firma.example"], session.GetValues(anna, Attr.TargetAddress));
        Assert.Equal(["anna.z"], session.GetValues(anna, Attr.MailNickname));
        Assert.Equal("SMTP:anna@firma.example", (await BoxAsync(window, Attr.TargetAddress)).Text);
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task AGroupsTab_HasNoTargetAddress_AndApplies(string language) => WpfTestHost.RunAsync(async () =>
    {
        var context = await CreateAsync(language);
        await using var disposal = context;
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var session = context.Directory.Session;
        var group = context.Company.GroupIt;

        var window = await OpenSheetAsync(context, group);
        await ShowEmailAsync(window);

        Assert.Equal(
            [localizer[L.ExchangeAttributes.SectionExchange], localizer[L.ExchangeAttributes.SectionCustom]], HeadersShown(window));
        Assert.DoesNotContain(
            UiWait.Descendants<TextBox>(window), b => b.DataContext is FieldViewModel { Attribute: Attr.TargetAddress });
        Assert.Equal(string.Empty, (await BoxAsync(window, "extensionAttribute1")).Text);
        (await BoxAsync(window, Attr.MailNickname)).Text = "gg.it";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(["gg.it"], session.GetValues(group, Attr.MailNickname));
        Assert.False(window.ViewModel.HasChanges);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The sample company over the schema with the recipient attributes, the Exchange schema mark of the session and a forest
    /// of one domain (its crossRef). Connects the default window.
    /// </summary>
    private static async Task<UiTestContext> CreateAsync(string language)
    {
        var context = await UiTestContext.CreateAsync(language, schema: FakeSchema.CreateForExchangeRecipients());
        var builder = context.Directory;
        var session = builder.Session;
        session.Info = session.Info with { HasExchangeSchema = true };
        var configuration = session.Info.ConfigurationNamingContext;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", configuration);
        session.Seed($"CN=CONTOSO,CN=Partitions,{configuration}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = "contoso.test",
            ["nCName"] = builder.DomainDn,
        });
        await context.ConnectAsync();
        return context;
    }

    private static async Task<PropertiesWindow> OpenSheetAsync(UiTestContext context, string distinguishedName)
    {
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var window = (PropertiesWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(factory.CreatePropertySheet(distinguishedName));
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(window.ViewModel.LoadError);
        return window;
    }

    /// <summary>Selects the E-mail Addresses tab and waits for its view.</summary>
    private static async Task ShowEmailAsync(PropertiesWindow window)
    {
        var page = Assert.IsType<FieldsPageViewModel>(Assert.Single(window.ViewModel.Pages, p => p.Key == L.Pages.EmailAddresses));
        window.ViewModel.SelectedPage = page;
        await UiTestSupport.WaitForIdleAsync();
        await ElementAsync<ListView>(window, "ProxyAddressList");
    }

    /// <summary>The headers of the sections that are shown (the address section has none).</summary>
    private static List<string> HeadersShown(PropertiesWindow window) =>
        [.. UiWait.Descendants<TextBlock>(window).Where(t => t.DataContext is FieldSectionViewModel && t.IsVisible).Select(t => t.Text)];

    private static bool IsShown(PropertiesWindow window, string text) =>
        UiWait.Descendants<TextBlock>(window).Any(t => t.IsVisible && t.Text == text);

    /// <summary>The value box of the field of an attribute, once the layout pass built the view of the page.</summary>
    private static async Task<TextBox> BoxAsync(PropertiesWindow window, string attribute)
    {
        bool Is(TextBox box) => box.Name == "ValueBox" && box.DataContext is FieldViewModel field && field.Attribute == attribute;
        await UiWait.UntilAsync(() => UiWait.Descendants<TextBox>(window).Any(Is), attribute);
        return Assert.Single(UiWait.Descendants<TextBox>(window), Is);
    }

    /// <summary>The one element of that name, once the layout pass built the view of the selected page.</summary>
    private static async Task<T> ElementAsync<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        await UiWait.UntilAsync(() => UiWait.Descendants<T>(root).Any(e => e.Name == name), name);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return Assert.Single(UiWait.Descendants<T>(root), e => e.Name == name);
    }
}
