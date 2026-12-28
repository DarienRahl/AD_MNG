using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using H = AdMng.Presentation.Tests.RareTabs.RareTabsHarness;

namespace AdMng.Presentation.Tests.RareTabs;

/// <summary>The UNIX Attributes tab: values, lazy group reads, "Choose group…", duplicates, permissions.</summary>
public class UnixAttributesPageTests
{
    private static async Task<(H Harness, PropertySheetViewModel Sheet)> OpenAsync(Func<H, string>? target = null)
    {
        var harness = await H.CreateAsync();
        var sheet = await harness.OpenAsync(target?.Invoke(harness) ?? harness.Sample.UnixUser);
        return (harness, sheet);
    }

    private static UnixIdFieldViewModel Uid(PropertySheetViewModel sheet) => H.Field<UnixIdFieldViewModel>(sheet, L.Pages.UnixAttributes);

    private static UnixGroupFieldViewModel Gid(PropertySheetViewModel sheet) => H.Field<UnixGroupFieldViewModel>(sheet, L.Pages.UnixAttributes);

    private static UnixGroupListFieldViewModel Groups(PropertySheetViewModel sheet) => H.Field<UnixGroupListFieldViewModel>(sheet, L.Pages.UnixAttributes);

    private static FieldViewModel Text(PropertySheetViewModel sheet, string attribute) =>
        Assert.Single(H.Page<FieldsPageViewModel>(sheet, L.Pages.UnixAttributes).Fields.OfType<FieldViewModel>(), f => f.Attribute == attribute);

    /// <summary>The operator selects the tab; the reads of its groups run then.</summary>
    private static async Task ShowAsync(PropertySheetViewModel sheet)
    {
        sheet.SelectedPage = H.Page<FieldsPageViewModel>(sheet, L.Pages.UnixAttributes);
        await B2Harness.WaitUntilAsync(() => !Gid(sheet).IsResolving && !Groups(sheet).IsReading
            && Gid(sheet).GroupText.Length > 0 && (Groups(sheet).Items.Count > 0 || Groups(sheet).StatusText.Length > 0));
    }

    [Fact]
    public async Task Load_ShowsTheStoredValues_AndReadsNoGroupUntilTheTabIsShown()
    {
        var (harness, sheet) = await OpenAsync();

        Assert.Equal("20001", Uid(sheet).Value);
        Assert.Equal("10000", Gid(sheet).Value);
        Assert.Equal("/home/jozef.zolkiewski", Text(sheet, Attr.UnixHomeDirectory).Value);
        Assert.Equal("/bin/bash", Text(sheet, Attr.LoginShell).Value);
        Assert.Equal(string.Empty, Gid(sheet).GroupText);
        Assert.Empty(Groups(sheet).Items);
        Assert.False(harness.SearchedByGid());
        Assert.False(sheet.HasChanges);

        await ShowAsync(sheet);

        Assert.True(harness.SearchedByGid());
        Assert.Equal("linux-użytkownicy", Gid(sheet).GroupText);
        Assert.Equal(["linux-administratorzy", "linux-użytkownicy"], Groups(sheet).Items.Select(g => g.Name));
        Assert.Equal([10001, 10000], Groups(sheet).Items.Select(g => g.GidNumber));
        Assert.All(Groups(sheet).Items, g => Assert.False(g.IsPrimary));
        Assert.DoesNotContain("linux", Groups(sheet).Items[0].ToString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePrimaryGroup_IsListedAndMarked()
    {
        var harness = await H.CreateAsync();
        harness.Session.SetValues(harness.B2.Builder.DomainUsersDn, Attr.GidNumber, 513);
        var sheet = await harness.OpenAsync(harness.Sample.UnixUser);

        await ShowAsync(sheet);

        var primary = Assert.Single(Groups(sheet).Items, g => g.IsPrimary);
        Assert.Equal(harness.B2.Builder.DomainUsersDn, primary.Dn);
        Assert.Equal(513, primary.GidNumber);
        Assert.Equal("Primary group", primary.Note);
        Assert.Equal(3, Groups(sheet).Items.Count);
    }

    [Fact]
    public async Task ATypedGid_ShowsTheGroupOrThatThereIsNone()
    {
        var (_, sheet) = await OpenAsync();
        await ShowAsync(sheet);
        var gid = Gid(sheet);

        gid.Value = "10001";

        await B2Harness.WaitUntilAsync(() => gid.GroupText == "linux-administratorzy");

        gid.Value = "4242";

        await B2Harness.WaitUntilAsync(() => gid.GroupText == "No group has this GID.");

        gid.Value = "abc";

        Assert.Equal("Enter a whole number from 0 to 2147483647.", gid.Error);
        Assert.Equal(string.Empty, gid.GroupText);
        Assert.False(sheet.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChooseGroup_TakesItsGid_AndRefusesAGroupWithoutOne()
    {
        var (harness, sheet) = await OpenAsync();
        await ShowAsync(sheet);
        var gid = Gid(sheet);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Sample.GroupWithoutGid]);
        await gid.ChooseGroupCommand.ExecuteAsync(null);

        Assert.Equal("10000", gid.Value);
        Assert.Contains("GG_Bez_GID", gid.ChooseError, StringComparison.Ordinal);
        Assert.False(sheet.HasChanges);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Sample.UnixAdminsGroup]);
        await gid.ChooseGroupCommand.ExecuteAsync(null);

        Assert.Equal("10001", gid.Value);
        Assert.Null(gid.ChooseError);
        Assert.Equal("linux-administratorzy", gid.GroupText);
        Assert.True(gid.IsDirty);

        await gid.ChooseGroupCommand.ExecuteAsync(null); // cancelled picker

        Assert.Equal("10001", gid.Value);
    }

    [Fact]
    public async Task Apply_WritesTheAttributes_AndEmptyValuesClearThem()
    {
        var (harness, sheet) = await OpenAsync();
        var dn = harness.Sample.UnixUser;

        Uid(sheet).Value = "0030000";
        Gid(sheet).Value = "10001";
        Text(sheet, Attr.UnixHomeDirectory).Value = "/srv/home/jozef";
        Text(sheet, Attr.LoginShell).Value = "/bin/zsh";
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(["30000"], harness.Values(dn, Attr.UidNumber));
        Assert.Equal(["10001"], harness.Values(dn, Attr.GidNumber));
        Assert.Equal(["/srv/home/jozef"], harness.Values(dn, Attr.UnixHomeDirectory));
        Assert.Equal(["/bin/zsh"], harness.Values(dn, Attr.LoginShell));
        Assert.Empty(sheet.Issues);
        Assert.Contains(harness.B2.AuditLog.Entries, e => e.Attribute == Attr.UidNumber && e.Succeeded);

        Uid(sheet).Value = " ";
        Text(sheet, Attr.LoginShell).Value = string.Empty;
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Empty(harness.Values(dn, Attr.UidNumber));
        Assert.Empty(harness.Values(dn, Attr.LoginShell));
    }

    [Fact]
    public async Task ADuplicateUid_IsAWarningOfTheSheet_AndDoesNotBlock()
    {
        var (harness, sheet) = await OpenAsync();

        Uid(sheet).Value = "20002";
        Assert.True(await sheet.ApplyChangesAsync());

        var issue = Assert.Single(sheet.Issues);
        Assert.False(issue.IsError);
        Assert.Equal(["20002"], harness.Values(harness.Sample.UnixUser, Attr.UidNumber));
    }

    [Fact]
    public async Task ANonAsciiHomeDirectory_IsAnError()
    {
        var (_, sheet) = await OpenAsync();

        Text(sheet, Attr.UnixHomeDirectory).Value = "/home/józef";

        Assert.NotNull(Text(sheet, Attr.UnixHomeDirectory).Error);
        Assert.False(sheet.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task AGroup_HasOnlyTheGid()
    {
        var (harness, sheet) = await OpenAsync(h => h.Sample.UnixUsersGroup);
        var page = H.Page<FieldsPageViewModel>(sheet, L.Pages.UnixAttributes);
        var gid = Assert.IsType<UnixIdFieldViewModel>(Assert.Single(page.Fields));

        Assert.Equal(Attr.GidNumber, gid.Attribute);
        Assert.Equal("10000", gid.Value);
        Assert.Equal("Group ID (GID)", gid.Label);

        gid.Value = "10500";
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(["10500"], harness.Values(harness.Sample.UnixUsersGroup, Attr.GidNumber));
    }

    [Fact]
    public async Task Revert_RestoresTheValues()
    {
        var (harness, sheet) = await OpenAsync();
        await ShowAsync(sheet);

        Uid(sheet).Value = "1";
        Gid(sheet).Value = "10001";
        H.Page<FieldsPageViewModel>(sheet, L.Pages.UnixAttributes).Revert();

        Assert.Equal("20001", Uid(sheet).Value);
        Assert.Equal("10000", Gid(sheet).Value);
        Assert.False(sheet.HasChanges);
        await B2Harness.WaitUntilAsync(() => Gid(sheet).GroupText == "linux-użytkownicy");
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task WithoutPermission_TheFieldsAreReadOnly_AndNoGroupCanBeChosen()
    {
        var harness = await H.CreateAsync();
        harness.Session.SetPermissions(harness.Sample.UnixUser, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([Attr.LoginShell], StringComparer.OrdinalIgnoreCase),
        });
        var sheet = await harness.OpenAsync(harness.Sample.UnixUser);

        Assert.True(Uid(sheet).IsReadOnly);
        Assert.True(Gid(sheet).IsReadOnly);
        Assert.False(Gid(sheet).ChooseGroupCommand.CanExecute(null));
        Assert.False(Text(sheet, Attr.LoginShell).IsReadOnly);
        Assert.True(Groups(sheet).IsReadOnly);
    }

    [Fact]
    public async Task ReadingAgain_WhileTheTabIsShown_ReadsTheGroupsAgain()
    {
        var (harness, sheet) = await OpenAsync();
        await ShowAsync(sheet);
        harness.Session.SetValues(harness.Sample.UnixUser, Attr.GidNumber, 10001);

        await sheet.LoadAsync();

        Assert.Equal("10001", Gid(sheet).Value);
        Assert.Equal("linux-administratorzy", Gid(sheet).GroupText);
        Assert.Equal(2, Groups(sheet).Items.Count);
    }

    [Fact]
    public async Task AGroupReadThatFails_SaysSoOnTheField()
    {
        var (harness, sheet) = await OpenAsync();
        harness.Session.FailNext(AdMng.Testing.FakeOperationKind.Search, null, DirectoryErrorKind.ServerUnavailable, times: 5);

        await ShowAsync(sheet);

        Assert.StartsWith("The group could not be read", Gid(sheet).GroupText, StringComparison.Ordinal);
        Assert.StartsWith("The group could not be read", Groups(sheet).StatusText, StringComparison.Ordinal);
    }
}
