using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.PropertySheets;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>
/// The boxes in a real property sheet: a change of protection is a plan of two objects (the object and its parent
/// container), which the sheet's Apply, findings and result have to cover.
/// </summary>
public sealed class PermissionOptionSheetTests
{
    /// <summary>A sheet and its box of <paramref name="option"/>, on whichever tab the property sheet puts it.</summary>
    private static async Task<(PropertySheetViewModel Sheet, PermissionOptionFieldViewModel Box)> OpenAsync(
        PermissionHarness harness, string dn, PermissionOption option)
    {
        var sheet = harness.B2.Factory.CreatePropertySheet(dn);
        await sheet.InitializeAsync();
        var box = Assert.Single(
            sheet.Pages.OfType<FieldsPageViewModel>().SelectMany(p => p.Fields).OfType<PermissionOptionFieldViewModel>(),
            f => f.Option == option);
        harness.Session.ClearOperations();
        return (sheet, box);
    }

    private static int Writes(PermissionHarness harness, string dn) =>
        harness.Session.Writes.Count(o => o.DistinguishedName == dn);

    [Fact]
    public async Task Protect_WritesTheObjectAndItsParent_AndReadsTheBoxAgain()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var (sheet, box) = await OpenAsync(harness, jan, PermissionOption.ProtectFromDeletion);
        var changed = new List<string>();
        sheet.ObjectChanged += (_, dn) => changed.Add(dn);

        box.IsChecked = true;
        var applied = await sheet.ApplyChangesAsync();

        Assert.True(applied);
        Assert.Null(sheet.ApplyError);
        Assert.Empty(sheet.Issues);
        Assert.Equal((1, 1), (Writes(harness, jan), Writes(harness, harness.Company.ItOu)));
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(jan, PermissionOption.ProtectFromDeletion));
        Assert.True(box.IsChecked);
        Assert.False(box.IsDirty);
        Assert.False(sheet.HasChanges);
        Assert.Equal(L.PropertySheetStatus.Saved, sheet.Status.Current.Log.Key);
        Assert.Equal([jan], changed);
    }

    [Fact]
    public async Task APlanErrorOfTheParent_IsShownOnTheBox_AndNothingIsWritten()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var (sheet, box) = await OpenAsync(harness, jan, PermissionOption.ProtectFromDeletion);
        // The right is gone meanwhile: the box was read with it.
        harness.Session.SetPermissions(harness.Company.ItOu, new EffectivePermissions { IsKnown = true });

        box.IsChecked = true;
        var applied = await sheet.ApplyChangesAsync();

        Assert.False(applied);
        Assert.Equal(harness.B2.Localizer[L.PropertySheet.ApplyBlocked], sheet.ApplyError);
        Assert.Contains("parent container \"IT\"", box.Issue, StringComparison.Ordinal);
        Assert.Empty(harness.Session.Writes);
        Assert.Equal(L.PropertySheet.ApplyBlocked, sheet.Status.Current.Log.Key);
    }

    [Fact]
    public async Task OnlyTheParentEntryMissing_IsNotNothingToSave()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        harness.B2.Builder.SetSecurityDescriptor(jan, $"{harness.B2.Builder.DomainSid}-512",
            [new FakeAce(FakeAce.AccessDenied, 0, PermissionOptionRules.ProtectionRights, PermissionOptionRules.EveryoneSid),
                .. harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User)]);
        var (sheet, box) = await OpenAsync(harness, jan, PermissionOption.ProtectFromDeletion);
        Assert.Null(box.IsChecked);

        box.IsChecked = true;
        var applied = await sheet.ApplyChangesAsync();

        Assert.True(applied);
        Assert.Equal((0, 1), (Writes(harness, jan), Writes(harness, harness.Company.ItOu)));
        Assert.Equal(L.PropertySheetStatus.Saved, sheet.Status.Current.Log.Key);
        Assert.True(box.IsChecked);
    }

    [Fact]
    public async Task AFailedWriteOfTheParent_NamesIt()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var (sheet, box) = await OpenAsync(harness, jan, PermissionOption.ProtectFromDeletion);
        harness.Session.FailNext(FakeOperationKind.Modify, harness.Company.ItOu, DirectoryErrorKind.AccessDenied);

        box.IsChecked = true;
        var applied = await sheet.ApplyChangesAsync();

        Assert.False(applied);
        Assert.Contains("• IT: ", sheet.ApplyError, StringComparison.Ordinal);
        Assert.Contains("IT: ", sheet.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.ParentEntryMissing),
            await harness.StateAsync(jan, PermissionOption.ProtectFromDeletion));
    }

    [Fact]
    public async Task MustChangeAtNextLogon_WithAnAccountThatCannotChangeItsPassword_IsRefused()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        await harness.ApplyAsync(jan, new Core.Batch.SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true));
        var (sheet, box) = await OpenAsync(harness, jan, PermissionOption.CannotChangePassword);
        Assert.True(box.IsChecked);
        var mustChange = sheet.Pages.OfType<FieldsPageViewModel>().SelectMany(p => p.Fields).OfType<CheckFieldViewModel>()
            .Single(f => f.Attribute == Attr.PwdLastSet);

        mustChange.IsChecked = true;
        var applied = await sheet.ApplyChangesAsync();

        Assert.False(applied);
        Assert.Empty(harness.Session.Writes);
        var issue = Assert.Single(sheet.Issues);
        Assert.Equal(
            "\"User cannot change password\" cannot be combined with \"User must change password at next logon\".", issue.Text);
        // The finding does not hold Apply down: unticking the other box is enough.
        mustChange.IsChecked = false;
        Assert.False(sheet.HasErrors);
    }
}
