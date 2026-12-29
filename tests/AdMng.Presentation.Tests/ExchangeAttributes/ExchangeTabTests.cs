using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.ExchangeAttributes;

/// <summary>
/// The E-mail Addresses tab of a property sheet with the Exchange attributes (docs/dev/p3-exchange-attributes.md 3, 4):
/// its sections, the rules of the alias and the target address, the policy note and the checks of Apply.
/// </summary>
public sealed class ExchangeTabTests
{
    private static FieldsPageViewModel Page(PropertySheetViewModel sheet, string key = L.Pages.EmailAddresses) =>
        Assert.IsType<FieldsPageViewModel>(Assert.Single(sheet.Pages, p => p.Key == key));

    private static T Field<T>(PropertySheetViewModel sheet, string attribute)
        where T : PropertyFieldViewModel =>
        Assert.Single(Page(sheet).Fields.OfType<T>(), f => f.Attribute == attribute);

    private static FieldViewModel Text(PropertySheetViewModel sheet, string attribute) => Field<FieldViewModel>(sheet, attribute);

    private static NoteFieldViewModel Note(PropertySheetViewModel sheet) => Assert.Single(Page(sheet).Fields.OfType<NoteFieldViewModel>());

    private static string[][] Sections(PropertySheetViewModel sheet) =>
        [.. Page(sheet).Sections.Select(s => s.Fields.Select(f => f is NoteFieldViewModel ? "note" : f.Attribute).ToArray())];

    private static string[] Custom => [.. MailAddressRules.CustomAttributes];

    [Fact]
    public async Task User_HasTheAddresses_TheExchangeAndTheCustomSections()
    {
        var bed = await ExchangeTestBed.CreateAsync();

        var sheet = await bed.OpenSheetAsync(bed.Jan);

        Assert.Equal([null, "Exchange", "Custom attributes"], Page(sheet).Sections.Select(s => s.Header));
        Assert.Equal(
            [
                [Attr.Mail, Attr.ProxyAddresses],
                ["note", Attr.MailNickname, Attr.TargetAddress, Attr.HideFromAddressLists],
                Custom,
            ],
            Sections(sheet));
        Assert.False(Note(sheet).IsVisible);
        Assert.Equal(1024, Text(sheet, "extensionAttribute1").MaxLength);
        Assert.False(Text(sheet, Attr.TargetAddress).IsReadOnly);
        Assert.False(sheet.HasChanges);
        Assert.Empty(bed.Session.Writes);
        sheet.Dispose();
    }

    [Fact]
    public async Task Contact_HasTheSameSections()
    {
        var bed = await ExchangeTestBed.CreateAsync();

        var sheet = await bed.OpenSheetAsync(bed.Anna);

        Assert.Equal([null, "Exchange", "Custom attributes"], Page(sheet).Sections.Select(s => s.Header));
        Assert.Contains(Attr.TargetAddress, Sections(sheet)[1]);
        sheet.Dispose();
    }

    [Fact]
    public async Task Group_HasTheTabBeforeObject_WithoutTargetAddress_AndOneMailFieldForBothTabs()
    {
        var bed = await ExchangeTestBed.CreateAsync();

        var sheet = await bed.OpenSheetAsync(bed.Group);

        var keys = sheet.Pages.Select(p => p.Key).ToList();
        Assert.Equal(keys.IndexOf(L.Pages.Object) - 1, keys.IndexOf(L.Pages.EmailAddresses));
        Assert.Equal(
            [
                [Attr.Mail, Attr.ProxyAddresses],
                ["note", Attr.MailNickname, Attr.HideFromAddressLists],
                Custom,
            ],
            Sections(sheet));
        Assert.Same(Text(sheet, Attr.Mail), Assert.Single(Page(sheet, L.Pages.General).Fields.OfType<FieldViewModel>(), f => f.Attribute == Attr.Mail));

        var proxies = Field<ProxyAddressesFieldViewModel>(sheet, Attr.ProxyAddresses);
        proxies.NewAddress = "it@firma.example";
        proxies.AddCommand.Execute(null);
        Assert.Equal("it@firma.example", Text(sheet, Attr.Mail).Value);
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal("it@firma.example", bed.Value(bed.Group, Attr.Mail));
        Assert.Equal("SMTP:it@firma.example", bed.Value(bed.Group, Attr.ProxyAddresses));
        sheet.Dispose();
    }

    [Fact]
    public async Task WithoutTheExchangeSchema_TheTabHoldsTheAddressesAlone_AndAGroupWithoutThemHasNone()
    {
        var full = FakeSchema.Create();
        var withoutExchange = new SchemaCatalog(
            full.Attributes.Where(a => a.LdapName != Attr.HideFromAddressLists), full.Classes);
        var harness = await B2Harness.CreateAsync(schema: withoutExchange);
        harness.Session.SetValues(harness.Company.JanKowalski, Attr.ProxyAddresses, "SMTP:jan.kowalski@contoso.test");

        var user = harness.Factory.CreatePropertySheet(harness.Company.JanKowalski);
        await user.InitializeAsync();
        var group = harness.Factory.CreatePropertySheet(harness.Company.GroupIt);
        await group.InitializeAsync();

        var section = Assert.Single(Page(user).Sections);
        Assert.Null(section.Header);
        Assert.Equal([Attr.Mail, Attr.ProxyAddresses], section.Fields.Select(f => f.Attribute));
        Assert.DoesNotContain(group.Pages, p => p.Key == L.Pages.EmailAddresses);
        user.Dispose();
        group.Dispose();
    }

    [Fact]
    public async Task PolicyNote_IsShownWhenAnEmailAddressPolicyCoversTheRecipient()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Jan, MailAddressRules.RecipientDisplayTypeAttribute, "1073741824");
        bed.Set(bed.Lukasz, MailAddressRules.PoliciesIncludedAttribute, "{B9D4C2B0-0000-0000-0000-000000000000}");
        bed.Set(bed.Lukasz, MailAddressRules.PoliciesExcludedAttribute, MailAddressRules.PolicyOffMark);

        var covered = await bed.OpenSheetAsync(bed.Jan);
        var switchedOff = await bed.OpenSheetAsync(bed.Lukasz);

        Assert.True(Note(covered).IsVisible);
        Assert.Equal(bed.Harness.Localizer[L.ExchangeAttributes.PolicyNote], Note(covered).Text);
        Assert.False(Note(switchedOff).IsVisible);
        Assert.False(covered.HasChanges);
        covered.Dispose();
        switchedOff.Dispose();
    }

    [Theory]
    [InlineData(MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB01,CN=Databases,DC=contoso,DC=test")]
    [InlineData(MailAddressRules.RemoteRecipientTypeAttribute, "4")]
    public async Task TargetAddressOfAMailboxAccount_IsReadOnlyWithTheReason(string mark, string value)
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Jan, mark, value);
        bed.Set(bed.Jan, Attr.TargetAddress, "SMTP:jan@firma.example");

        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var target = Text(sheet, Attr.TargetAddress);

        Assert.True(target.IsReadOnly);
        Assert.Equal(bed.Harness.Localizer[L.ExchangeAttributes.TargetAddressLocked], target.ReadOnlyReason);
        Assert.Equal("SMTP:jan@firma.example", target.Value);
        Assert.False(Text(sheet, Attr.MailNickname).IsReadOnly);
        sheet.Dispose();
    }

    [Fact]
    public async Task Alias_AChangedValueMustBeAccepted_AnOldOddOneBlocksNothing()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Jan, Attr.MailNickname, "jan kowalski");
        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var alias = Text(sheet, Attr.MailNickname);
        var refused = bed.Harness.Localizer[L.ExchangeAttributes.NicknameRefused];
        Assert.Null(alias.Error);

        Field<FieldViewModel>(sheet, "extensionAttribute1").Value = "Dział X";
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal("jan kowalski", bed.Value(bed.Jan, Attr.MailNickname));

        foreach (var odd in new[] { "jan kowalski2", "jan..k", ".jan", "jan@k", "łukasz", new string('a', 65) })
        {
            alias.Value = odd;
            Assert.NotNull(alias.Error);
            Assert.True(sheet.HasErrors);
            Assert.False(sheet.ApplyCommand.CanExecute(null));
        }

        alias.Value = "jan kowalski2";
        Assert.Equal(refused, alias.Error);
        alias.Value = " jan.kowalski ";
        Assert.Null(alias.Error);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal("jan.kowalski", bed.Value(bed.Jan, Attr.MailNickname));

        alias.Value = string.Empty;
        Assert.Null(alias.Error);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Null(bed.Value(bed.Jan, Attr.MailNickname));
        sheet.Dispose();
    }

    [Fact]
    public async Task TargetAddress_IsStoredAsSmtpAddress_AndAnythingElseIsRefused()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var sheet = await bed.OpenSheetAsync(bed.Anna);
        var target = Text(sheet, Attr.TargetAddress);
        var refused = bed.Harness.Localizer[L.ExchangeAttributes.TargetAddressRefused];

        foreach (var odd in new[] { "X400:c=PL", "anna zewnetrzna", "SMTP:", "sip:anna@firma.example" })
        {
            target.Value = odd;
            Assert.Equal(refused, target.Error);
            Assert.False(sheet.ApplyCommand.CanExecute(null));
        }

        target.Value = " anna@firma.example ";
        Assert.Null(target.Error);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal("SMTP:anna@firma.example", bed.Value(bed.Anna, Attr.TargetAddress));

        target.Value = "smtp:inna@firma.example";
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal("SMTP:inna@firma.example", bed.Value(bed.Anna, Attr.TargetAddress));

        target.Value = "  ";
        Assert.Null(target.Error);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Null(bed.Value(bed.Anna, Attr.TargetAddress));
        sheet.Dispose();
    }

    [Fact]
    public async Task Apply_WritesExactlyTheChangedAttributes()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Jan, Attr.MailNickname, "jan");
        bed.Set(bed.Jan, "extensionAttribute1", "stara wartość");
        bed.Set(bed.Jan, "extensionAttribute2", "bez zmian");
        var sheet = await bed.OpenSheetAsync(bed.Jan);

        Text(sheet, Attr.MailNickname).Value = "jan.kowalski";
        Text(sheet, "extensionAttribute1").Value = string.Empty;
        Text(sheet, "extensionAttribute15").Value = "Zażółć gęślą jaźń";
        Field<CheckFieldViewModel>(sheet, Attr.HideFromAddressLists).IsChecked = true;
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(
            ["extensionAttribute1", "extensionAttribute15", Attr.MailNickname, Attr.HideFromAddressLists],
            bed.WrittenAttributes());
        Assert.Null(bed.Value(bed.Jan, "extensionAttribute1"));
        Assert.Equal("bez zmian", bed.Value(bed.Jan, "extensionAttribute2"));
        Assert.Equal("Zażółć gęślą jaźń", bed.Value(bed.Jan, "extensionAttribute15"));
        Assert.Equal("TRUE", bed.Value(bed.Jan, Attr.HideFromAddressLists));
        Assert.False(sheet.HasChanges);
        Assert.Empty(sheet.Issues);
        sheet.Dispose();
    }

    [Fact]
    public async Task TakenAlias_BlocksApply_WithTheFindingOnTheField()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Lukasz, Attr.MailNickname, "lukasz");
        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var alias = Text(sheet, Attr.MailNickname);

        alias.Value = "Lukasz";
        Assert.False(await sheet.ApplyChangesAsync());

        Assert.True(alias.IsIssueError);
        Assert.Contains("Łukasz Wiśniewski", alias.Issue, StringComparison.Ordinal);
        Assert.Equal(bed.Harness.Localizer[L.PropertySheet.ApplyBlocked], sheet.ApplyError);
        Assert.Empty(bed.Session.Writes);
        sheet.Dispose();
    }

    [Fact]
    public async Task TakenTargetAddress_BlocksApply_WithTheFindingOnTheField()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Lukasz, Attr.ProxyAddresses, "SMTP:lukasz@firma.example");
        var sheet = await bed.OpenSheetAsync(bed.Anna);
        var target = Text(sheet, Attr.TargetAddress);

        target.Value = "lukasz@firma.example";
        Assert.False(await sheet.ApplyChangesAsync());

        Assert.True(target.IsIssueError);
        Assert.Contains("Łukasz Wiśniewski", target.Issue, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
        sheet.Dispose();
    }

    [Fact]
    public async Task GlobalCatalog_IsOpenedOnlyForACheckedAttribute_Once_AndClosedWithTheSheet()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var connector = bed.Harness.Connector;

        Field<CheckFieldViewModel>(sheet, Attr.HideFromAddressLists).IsChecked = true;
        Text(sheet, "extensionAttribute5").Value = "5";
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal(0, connector.GlobalCatalogConnectCount);
        Assert.Null(sheet.AddressChecks.Catalog);

        Text(sheet, Attr.MailNickname).Value = "jan";
        Assert.True(await sheet.ApplyChangesAsync());
        Text(sheet, Attr.MailNickname).Value = "jan.k";
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal(1, connector.GlobalCatalogConnectCount);
        Assert.False(catalog.IsDisposed);
        Assert.Empty(sheet.Issues);

        sheet.Dispose();
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }

    [Fact]
    public async Task GlobalCatalog_IsClosedWhenTheSessionEnds()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        var sheet = await bed.OpenSheetAsync(bed.Jan);
        Text(sheet, Attr.MailNickname).Value = "jan";
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.False(catalog.IsDisposed);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(sheet.IsSessionEnded);
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        sheet.Dispose();
    }

    [Fact]
    public async Task AliasTakenInAnotherDomain_IsFoundThroughTheGlobalCatalog()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (child, _) = bed.AddChildDomain();
        child.AddUser("Obcy", "Pracownik", attributes: new Dictionary<string, object?> { [Attr.MailNickname] = "obcy" });
        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var alias = Text(sheet, Attr.MailNickname);

        alias.Value = "obcy";
        Assert.False(await sheet.ApplyChangesAsync());

        Assert.True(alias.IsIssueError);
        Assert.Contains("Obcy Pracownik", alias.Issue, StringComparison.Ordinal);
        sheet.Dispose();
    }

    [Fact]
    public async Task WithoutAGlobalCatalog_TheSheetSaysThatThisDomainOnlyWasSearched()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.AddChildDomain(globalCatalogReady: false);
        var sheet = await bed.OpenSheetAsync(bed.Jan);

        Text(sheet, Attr.MailNickname).Value = "jan";
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        var issue = Assert.Single(sheet.Issues);
        Assert.False(issue.IsError);
        Assert.Equal(bed.Harness.Localizer["Issue." + MailIssueCodes.CheckedInDomainOnly], issue.Text);
        Assert.Equal("jan", bed.Value(bed.Jan, Attr.MailNickname));
        sheet.Dispose();
    }

    [Fact]
    public async Task Polish_HasItsOwnTexts()
    {
        var bed = await ExchangeTestBed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        bed.Set(bed.Jan, MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB01,DC=contoso,DC=test");
        bed.Set(bed.Jan, MailAddressRules.RecipientDisplayTypeAttribute, "0");

        var sheet = await bed.OpenSheetAsync(bed.Jan);
        var alias = Text(sheet, Attr.MailNickname);
        alias.Value = "łukasz";

        Assert.Equal([null, "Exchange", "Atrybuty niestandardowe"], Page(sheet).Sections.Select(s => s.Header));
        Assert.Equal(
            "Tylko do odczytu: to konto ma skrzynkę pocztową, a adres docelowy przekierowałby jego pocztę.",
            Text(sheet, Attr.TargetAddress).ReadOnlyReason);
        Assert.StartsWith("Odbiorcę obejmuje zasada adresów e-mail", Note(sheet).Text, StringComparison.Ordinal);
        Assert.StartsWith("Exchange nie przyjmie takiego aliasu", alias.Error, StringComparison.Ordinal);
        sheet.Dispose();
    }
}
