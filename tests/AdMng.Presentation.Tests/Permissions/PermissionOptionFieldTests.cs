using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.PropertySheets;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>The check boxes of the permission options (docs/dev/p5-acl.md section 5).</summary>
public sealed class PermissionOptionFieldTests
{
    private const int DeleteRights = 0x10040;
    private const int ControlAccess = 0x100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Box_IsEmptyAndReadOnlyUntilTheDaclIsRead_ThenShowsTheState()
    {
        var harness = await PermissionHarness.CreateAsync();
        var box = new PermissionOptionFieldViewModel(harness.Context(), PermissionOption.ProtectFromDeletion);

        box.Load(await harness.ReadAsync(harness.Company.JanKowalski));

        Assert.Null(box.IsChecked);
        Assert.True(box.IsReadOnly);
        Assert.Null(box.ReadOnlyReason);
        Assert.Null(box.State);

        await box.LoadDetailsAsync(Ct);

        Assert.False(box.IsChecked);
        Assert.False(box.OriginalChecked);
        Assert.True(box.IsEditable);
        Assert.Null(box.Note);
        Assert.Equal(PermissionOptionValue.Off, box.State);
        Assert.False(box.IsDirty);
        Assert.Empty(box.GetOperations());
        Assert.Equal("Protect object from accidental deletion", box.Label);
    }

    [Fact]
    public async Task Box_PartlySet_IsNullWithTheReason_AndOffForWhatDoesNotApply()
    {
        var harness = await PermissionHarness.CreateAsync();
        // One of the two rights only: partly set.
        harness.B2.Builder.SetSecurityDescriptor(harness.Company.JanKowalski, $"{harness.B2.Builder.DomainSid}-512",
            [new FakeAce(FakeAce.AccessDenied, 0, 0x10000, PermissionOptionRules.EveryoneSid), .. harness.B2.Builder.DefaultDacl(ObjectKind.User)]);

        var partial = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion);
        var computer = await harness.LoadBoxAsync(harness.Company.Computer1, PermissionOption.CannotChangePassword);
        var domain = await harness.LoadBoxAsync(harness.B2.Builder.DomainDn, PermissionOption.ProtectFromDeletion);
        var noManager = await harness.LoadBoxAsync(harness.Company.GroupSales, PermissionOption.ManagerCanUpdateMembership);

        Assert.Null(partial.IsChecked);
        Assert.True(partial.IsEditable);
        Assert.Equal("Only one of the rights to delete and to delete the subtree is denied to Everyone.", partial.Note);
        Assert.Empty(partial.GetOperations());

        Assert.False(computer.IsChecked);
        Assert.True(computer.IsReadOnly);
        Assert.Equal("Applies to user accounts only.", computer.ReadOnlyReason);
        Assert.False(domain.IsChecked);
        Assert.Equal("A domain or a directory partition cannot be protected in this way.", domain.ReadOnlyReason);
        Assert.Equal("The group has no manager.", noManager.ReadOnlyReason);
        Assert.Equal("The group has no manager.", noManager.Note);
    }

    [Fact]
    public async Task Box_IsReadOnlyWhenTheDaclMayNotBeWritten_OrTheParentsForProtecting()
    {
        var harness = await PermissionHarness.CreateAsync();
        var none = new EffectivePermissions { IsKnown = true };
        harness.Session.SetPermissions(harness.Company.JanKowalski, none);
        harness.Session.SetPermissions(harness.Company.ItOu, none);

        var own = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion);
        var parent = await harness.LoadBoxAsync(harness.Company.LukaszWisniewski, PermissionOption.ProtectFromDeletion);
        var password = await harness.LoadBoxAsync(harness.Company.LukaszWisniewski, PermissionOption.CannotChangePassword);

        Assert.True(own.IsReadOnly);
        Assert.Equal("You do not have permission to change the permissions of this object.", own.ReadOnlyReason);
        Assert.True(parent.IsReadOnly);
        Assert.Equal(
            "You do not have permission to change the permissions of the parent container \"IT\", so the object cannot be protected.",
            parent.ReadOnlyReason);
        // The parent's DACL does not concern the password option.
        Assert.True(password.IsEditable);
    }

    [Fact]
    public async Task Box_ChangedIsTheOperation_AndRevertTakesItBack()
    {
        var harness = await PermissionHarness.CreateAsync();
        var box = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.CannotChangePassword);
        var states = 0;
        box.StateChanged += (_, _) => states++;

        box.IsChecked = true;

        Assert.True(box.IsDirty);
        Assert.True(states > 0);
        Assert.Equal([new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true)], box.GetOperations());

        box.Revert();

        Assert.False(box.IsChecked);
        Assert.False(box.IsDirty);
        Assert.Empty(box.GetOperations());
    }

    [Fact]
    public async Task Box_PartlySetCanBeTurnedOnOrOff()
    {
        var harness = await PermissionHarness.CreateAsync();
        harness.B2.Builder.SetSecurityDescriptor(harness.Company.JanKowalski, $"{harness.B2.Builder.DomainSid}-512",
            [new FakeAce(FakeAce.AccessDenied, 0, 0x10000, PermissionOptionRules.EveryoneSid), .. harness.B2.Builder.DefaultDacl(ObjectKind.User)]);
        var box = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion);

        box.IsChecked = false;

        Assert.Equal([new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, false)], box.GetOperations());
    }

    [Fact]
    public async Task Box_WithTheParentUnreadable_CanStillBeTurnedOff()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        await harness.ApplyAsync(jan, new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true));
        harness.Session.SetValues(harness.Company.ItOu, Attr.NtSecurityDescriptor);

        var box = await harness.LoadBoxAsync(jan, PermissionOption.ProtectFromDeletion);

        Assert.Null(box.IsChecked);
        Assert.Equal("The permissions of the parent container cannot be read.", box.Note);
        Assert.True(box.IsEditable);
        box.IsChecked = false;
        Assert.Equal([new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, false)], box.GetOperations());
    }

    [Fact]
    public async Task Sheet_ReadsTheDaclByItself_OnceForTheBoxesOfOneLoad()
    {
        var harness = await PermissionHarness.CreateAsync();
        var context = harness.Context();
        var protect = new PermissionOptionFieldViewModel(context, PermissionOption.ProtectFromDeletion);
        var password = new PermissionOptionFieldViewModel(context, PermissionOption.CannotChangePassword);
        var page = new FieldsPageViewModel(context, "Pages.Object", "Object", [new FieldSectionViewModel(null, [protect, password])]);
        var obj = await harness.ReadAsync(harness.Company.JanKowalski);
        harness.Session.ClearOperations();

        page.Load(obj);
        await page.LoadDetailsAsync(obj, Ct);

        Assert.Empty(page.ReadAttributes);
        var reads = harness.Session.Operations.Where(o => o.Attributes.Contains(Attr.NtSecurityDescriptor)).ToList();
        // The object and its parent, once each, as DACL-only base searches.
        Assert.Equal(2, reads.Count);
        Assert.All(reads, o => Assert.Equal(SecurityDescriptorRights.Dacl, o.Search!.SecurityDescriptorParts));

        // A new load reads again.
        var again = await harness.ReadAsync(harness.Company.JanKowalski);
        page.Load(again);
        await page.LoadDetailsAsync(again, Ct);
        Assert.Equal(4, harness.Session.Operations.Count(o => o.Attributes.Contains(Attr.NtSecurityDescriptor)));
    }

    [Fact]
    public async Task Box_AFailedReadKeepsItReadOnlyWithTheReason()
    {
        var harness = await PermissionHarness.CreateAsync();
        harness.Session.FailNext(FakeOperationKind.Search, harness.Company.JanKowalski, DirectoryErrorKind.ServerUnavailable);

        var box = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion);

        Assert.True(box.IsReadOnly);
        Assert.Null(box.IsChecked);
        Assert.StartsWith("The permissions could not be read. ", box.ReadOnlyReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Manager_AnotherOneWithTheBoxTicked_MovesTheEntry()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Sample.ManagedGroup;
        await harness.ApplyAsync(group, new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true));
        var (manager, box, page) = await harness.LoadManagerPageAsync(group);
        Assert.True(box.IsChecked);
        Assert.False(box.IsDirty);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);

        Assert.True(box.IsChecked);
        Assert.True(box.IsDirty);
        Assert.True(box.IsEditable);
        var operations = page.GetOperations().ToList();
        Assert.Equal(2, operations.Count);
        Assert.Contains(new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true), operations);

        await harness.ApplyAsync(group, [.. operations]);

        Assert.True(harness.HasEntry(group, harness.Sid(harness.Company.PawelLewandowski), 0x20, PermissionOptionRules.MemberAttribute));
        Assert.False(harness.HasEntry(group, harness.Sid(harness.Company.JanKowalski), 0x20, PermissionOptionRules.MemberAttribute));
    }

    [Fact]
    public async Task Manager_Cleared_UnticksTheBox_AndTakesTheEntryFromTheOldManager()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Sample.ManagedGroup;
        await harness.ApplyAsync(group, new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true));
        var (manager, box, page) = await harness.LoadManagerPageAsync(group);

        manager.ClearCommand.Execute(null);

        Assert.False(box.IsChecked);
        Assert.True(box.IsReadOnly);
        Assert.Equal("The group has no manager.", box.ReadOnlyReason);
        Assert.True(box.IsDirty);
        var operations = page.GetOperations().ToList();
        Assert.Contains(new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, false), operations);

        // Taking the change back brings the tick back.
        manager.Revert();
        Assert.True(box.IsChecked);
        Assert.True(box.IsEditable);
        Assert.False(box.IsDirty);
        Assert.Empty(page.GetOperations());

        manager.ClearCommand.Execute(null);
        await harness.ApplyAsync(group, [.. page.GetOperations()]);

        Assert.False(harness.HasEntry(group, harness.Sid(harness.Company.JanKowalski), 0x20, PermissionOptionRules.MemberAttribute));
        Assert.Null(harness.Session.GetValues(group, Attr.ManagedBy).FirstOrDefault());
    }

    [Fact]
    public async Task Manager_PickedForAGroupWithoutOne_EnablesTheBox()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Company.GroupSales;
        harness.B2.Builder.SetDefaultDacls(group);
        var (manager, box, page) = await harness.LoadManagerPageAsync(group);
        Assert.True(box.IsReadOnly);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);

        Assert.True(box.IsEditable);
        Assert.False(box.IsChecked);
        Assert.Null(box.Note);
        Assert.False(box.IsDirty);

        box.IsChecked = true;
        Assert.True(box.IsDirty);
        await harness.ApplyAsync(group, [.. page.GetOperations()]);

        Assert.True(harness.HasEntry(group, harness.Sid(harness.Company.PawelLewandowski), 0x20, PermissionOptionRules.MemberAttribute));
    }

    [Fact]
    public async Task Manager_AnotherOneWithTheBoxUnticked_TouchesNoEntry()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (manager, box, page) = await harness.LoadManagerPageAsync(harness.Sample.ManagedGroup);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);

        Assert.False(box.IsChecked);
        Assert.False(box.IsDirty);
        Assert.IsType<SetValuesOperation>(Assert.Single(page.GetOperations()));
    }

    [Fact]
    public async Task Manager_PickedThenTickedThenCleared_GoesBackToTheOriginalBox()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Company.GroupSales;
        harness.B2.Builder.SetDefaultDacls(group);
        var (manager, box, page) = await harness.LoadManagerPageAsync(group);
        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);
        box.IsChecked = true;

        manager.ClearCommand.Execute(null);

        Assert.False(box.IsChecked);
        Assert.True(box.IsReadOnly);
        Assert.False(box.IsDirty);
        Assert.Empty(page.GetOperations());
    }

    [Fact]
    public async Task Manager_ChangedWithoutTheRightToChangePermissions_SaysTheOldManagerKeepsThePermission()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Sample.ManagedGroup;
        await harness.ApplyAsync(group, new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true));
        harness.Session.SetPermissions(group,
            new EffectivePermissions { IsKnown = true, WritableAttributes = new HashSet<string>([Attr.ManagedBy], StringComparer.OrdinalIgnoreCase) });
        var (manager, box, page) = await harness.LoadManagerPageAsync(group);
        var keeps = "Jan Kowalski keeps the permission: you cannot change the permissions of this group.";

        manager.ClearCommand.Execute(null);

        Assert.True(box.IsChecked);
        Assert.True(box.IsReadOnly);
        Assert.Equal(keeps, box.Note);
        Assert.False(box.IsDirty);
        Assert.IsType<SetValuesOperation>(Assert.Single(page.GetOperations()));

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);

        Assert.True(box.IsChecked);
        Assert.Equal(keeps, box.Note);
        Assert.False(box.IsDirty);
    }

    [Fact]
    public async Task Manager_ReplacingOneThatCannotBeRead_SaysAnEntryMayRemain()
    {
        var harness = await PermissionHarness.CreateAsync();
        var group = harness.Sample.ManagedGroup;
        harness.Session.SetValues(group, Attr.ManagedBy, "CN=Gone,OU=IT,DC=contoso,DC=test");
        var (manager, box, _) = await harness.LoadManagerPageAsync(group);

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.PawelLewandowski]);
        await manager.BrowseCommand.ExecuteAsync(null);

        Assert.True(box.IsEditable);
        Assert.Equal("The previous manager cannot be read, so an entry that lets them update the list may remain.", box.Note);
    }

    [Fact]
    public async Task Manager_TheBoxTickedWithoutAChangeOfTheManager_GivesTheEntry()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (_, box, page) = await harness.LoadManagerPageAsync(harness.Sample.ManagedGroup);

        box.IsChecked = true;

        Assert.Equal([new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true)], page.GetOperations());
    }

    [Fact]
    public async Task Findings_OfThePlannerGoToTheBoxTheyBelongTo()
    {
        var harness = await PermissionHarness.CreateAsync();
        var protect = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion);
        var password = await harness.LoadBoxAsync(harness.Company.JanKowalski, PermissionOption.CannotChangePassword);
        var parent = new ValidationIssue(IssueSeverity.Error, IssueCodes.ParentSecurityNotWritable, "x");
        var mustChange = new ValidationIssue(IssueSeverity.Error, IssueCodes.CannotChangePasswordMustChange, "x");

        Assert.True(protect.Shows(parent));
        Assert.False(password.Shows(parent));
        // Solved on the other box too, so it is not tied to this one.
        Assert.False(password.Shows(mustChange));
        Assert.False(protect.Shows(new ValidationIssue(IssueSeverity.Error, IssueCodes.NotWritable, "x", Attr.Description)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MustChangeTurnedOn_ForAnAccountThatCannotChangeItsPassword_IsRefused(bool bothEntries)
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        if (bothEntries)
        {
            await harness.ApplyAsync(jan, new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true));
        }
        else
        {
            harness.B2.Builder.SetSecurityDescriptor(jan, $"{harness.B2.Builder.DomainSid}-512",
                [new FakeAce(FakeAce.AccessDeniedObject, 0, ControlAccess, PermissionOptionRules.SelfSid, ExtendedRights.ChangePassword),
                    .. harness.B2.Builder.DefaultDacl(ObjectKind.User)]);
        }

        var box = await harness.LoadBoxAsync(jan, PermissionOption.CannotChangePassword);
        Assert.Equal(bothEntries ? true : null, box.IsChecked);

        var issue = box.CheckRequest([new RequirePasswordChangeOperation(true)]);

        Assert.Equal((IssueSeverity.Error, IssueCodes.CannotChangePasswordMustChange), (issue!.Severity, issue.Code));
        Assert.NotNull(box.CheckRequest([new SetValuesOperation(Attr.PwdLastSet, ["0"])]));
        Assert.Null(box.CheckRequest([new RequirePasswordChangeOperation(false), new SetValuesOperation(Attr.Description, ["x"])]));

        // Turned off in the same Apply: fine.
        box.IsChecked = false;
        Assert.Null(box.CheckRequest([new RequirePasswordChangeOperation(true)]));
    }

    [Fact]
    public async Task Labels_AreAducsInPolish()
    {
        var harness = await PermissionHarness.CreateAsync("pl-PL");
        var context = harness.Context();

        Assert.Equal(
            ["Chroń obiekt przed przypadkowym usunięciem", "Użytkownik nie może zmienić hasła", "Menedżer może aktualizować listę członków"],
            Enum.GetValues<PermissionOption>().Select(o => new PermissionOptionFieldViewModel(context, o).Label));
        Assert.Equal("Nie dotyczy", PermissionText.State(context.Localizer, PermissionOptionState.NotApplicable));
        Assert.All(Enum.GetValues<PermissionOptionReason>().Where(r => r != PermissionOptionReason.None),
            r => Assert.False(string.IsNullOrWhiteSpace(PermissionText.Reason(context.Localizer, r))));
        Assert.Null(PermissionText.Reason(context.Localizer, PermissionOptionReason.None));
        Assert.Equal("Bez zmian", PermissionText.Choice(context.Localizer, PermissionChoice.Leave));
    }
}
