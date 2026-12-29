using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Services;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>
/// The entry a protection needs in the parent container, in the batch editor: it follows the check boxes of the objects it
/// protects, a retry plans them again, and an undo keeps it while one of them stays protected (docs/dev/p5-acl.md).
/// </summary>
public sealed class PermissionOptionContainerTests
{
    private const string Everyone = "S-1-1-0";
    private const int DeleteChild = 0x2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<BatchEditorViewModel> OpenAsync(PermissionHarness harness, IReadOnlyList<string> targets, params BatchOperation[] more)
    {
        var editor = harness.B2.Factory.CreateBatchEditor(new BatchEditorRequest(targets)
        {
            Operations = [.. more, new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true)],
            OpenPreview = true,
            Title = "Opcje",
        });
        await editor.InitializeAsync();
        return editor;
    }

    private static async Task<PermissionOptionState> ProtectionAsync(PermissionHarness harness, string dn) =>
        (await harness.StateAsync(dn, PermissionOption.ProtectFromDeletion)).State;

    private static PreviewObjectViewModel Block(BatchEditorViewModel editor, string dn, bool entry = false) =>
        Assert.Single(editor.PreviewObjects, o => o.Dn == dn && o.IsEntry == entry);

    [Fact]
    public async Task Retry_AfterAContainerWriteFailed_PlansItsObjectsAgain_AndWritesOnlyTheEntry()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [jan, harness.Company.LukaszWisniewski], new SetValuesOperation(Attr.Description, ["notatka"]));
        harness.Session.FailNext(FakeOperationKind.Modify, ou, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        harness.Session.ClearOperations();

        await editor.RetryFailedCommand.ExecuteAsync(null);

        Assert.True(Block(editor, ou, entry: true).IsIncluded);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(ou, Assert.Single(harness.Session.Writes).DistinguishedName);
        Assert.Empty(harness.Session.GetValues(ou, Attr.Description)); // never selected, so never changed
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(harness, ou));
        Assert.False(harness.HasEntry(harness.Company.EmployeesOu, Everyone, DeleteChild));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
    }

    [Fact]
    public async Task Retry_AfterAContainerThatIsATargetFailed_KeepsTheEntryOfItsObjects()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [ou, jan]);
        harness.Session.FailNext(FakeOperationKind.Modify, ou, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);

        await editor.RetryFailedCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, ou));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
    }

    /// <summary>A change of the container that keeps failing does not keep the entry of its objects from being written.</summary>
    [Fact]
    public async Task Retry_AfterAnotherChangeOfAContainerFailed_TheEntryIsThere_AndItsOwnProtectionIsStillPlanned()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [ou, jan], new SetValuesOperation(Attr.Description, ["notatka"]));
        var refused = 2;
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName == ou && operation.Modifications.Any(m => m.Attribute == Attr.Description) && refused-- > 0)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "The description of the container is refused.");
            }
        };

        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.True(harness.HasEntry(ou, Everyone, DeleteChild));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));

        // The second attempt is refused too: the container's own protection is still to do, and still planned.
        await editor.RetryFailedCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(harness, ou));
        await editor.RetryFailedCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(["notatka"], harness.Session.GetValues(ou, Attr.Description));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, ou));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
    }

    [Fact]
    public async Task Retry_AsksOnlyForTheObjectsThatWereIncluded()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [jan, harness.Company.LukaszWisniewski]);
        Block(editor, harness.Company.LukaszWisniewski).IsIncluded = false;
        harness.Session.FailNext(FakeOperationKind.Modify, ou, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);

        await editor.RetryFailedCommand.ExecuteAsync(null);

        Assert.DoesNotContain(editor.PreviewObjects, o => o.Dn == harness.Company.LukaszWisniewski);
        Assert.Contains(editor.PreviewObjects, o => o.Dn == jan);
    }

    [Fact]
    public async Task Preview_TheEntryFollowsTheBoxesOfItsObjects()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, lukasz, ou) = (harness.Company.JanKowalski, harness.Company.LukaszWisniewski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [jan, lukasz]);
        var entry = Block(editor, ou, entry: true);
        Assert.False(entry.CanToggle);
        Assert.True(entry.IsIncluded);
        Assert.Equal((3, 3, 0), (editor.ObjectCount, editor.ChangeCount, editor.ExcludedCount));

        entry.IsIncluded = false; // not by itself
        Assert.True(entry.IsIncluded);
        Block(editor, jan).IsIncluded = false;
        Assert.True(entry.IsIncluded);
        Block(editor, lukasz).IsIncluded = false;

        Assert.False(entry.IsIncluded);
        Assert.Equal((3, 0, 3), (editor.ObjectCount, editor.ChangeCount, editor.ExcludedCount));
        harness.Session.ClearOperations();
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(harness.Session.Writes);

        // One object back: its entry is written again.
        Block(editor, jan).IsIncluded = true;
        Assert.True(entry.IsIncluded);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(harness, lukasz));
    }

    [Fact]
    public async Task Preview_AContainerThatIsATargetCanBeExcluded_AndKeepsTheEntryOfItsObjects()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [ou, jan]);
        Assert.Equal((3, 3), (editor.ObjectCount, editor.ChangeCount));
        var own = Block(editor, ou);
        var entry = Block(editor, ou, entry: true);
        Assert.True(own.CanToggle);
        Assert.False(entry.CanToggle);

        own.IsIncluded = false;

        Assert.True(entry.IsIncluded);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(harness, ou));
        Assert.True(harness.HasEntry(ou, Everyone, DeleteChild));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
    }

    [Fact]
    public async Task Preview_ExcludingAllLeavesNothingToWrite()
    {
        var harness = await PermissionHarness.CreateAsync();
        var editor = await OpenAsync(harness, [harness.Company.ItOu, harness.Company.JanKowalski]);

        editor.SetAllIncludedCommand.Execute(false);

        Assert.All(editor.PreviewObjects, o => Assert.False(o.IsIncluded));
        Assert.Equal(0, editor.ChangeCount);
        harness.Session.ClearOperations();
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task Preview_AnObjectThatOnlyNeedsTheContainersEntry_CanBeExcluded()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, ou) = (harness.Company.JanKowalski, harness.Company.ItOu);
        harness.B2.Builder.SetSecurityDescriptor(jan, $"{harness.B2.Builder.DomainSid}-512",
            [new FakeAce(FakeAce.AccessDenied, 0, 0x10040, Everyone), .. harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User)]);

        var editor = await OpenAsync(harness, [jan]);

        var janBlock = Block(editor, jan);
        Assert.True(janBlock.CanToggle);
        janBlock.IsIncluded = false;
        Assert.False(Block(editor, ou, entry: true).IsIncluded);
        harness.Session.ClearOperations();
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task UndoPreview_KeepsTheContainersEntry_WhileAnObjectBelowStaysProtected()
    {
        var harness = await PermissionHarness.CreateAsync();
        var (jan, lukasz, ou) = (harness.Company.JanKowalski, harness.Company.LukaszWisniewski, harness.Company.ItOu);
        var editor = await OpenAsync(harness, [jan, lukasz]);
        await editor.ExecuteCommand.ExecuteAsync(null);
        editor.UndoCommand.Execute(null);
        var entry = Block(editor, ou, entry: true);
        Assert.True(entry.IsIncluded);

        Block(editor, jan).IsIncluded = false;

        Assert.False(entry.IsIncluded);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.True(harness.HasEntry(ou, Everyone, DeleteChild));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(harness, jan));
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(harness, lukasz));
    }

    [Fact]
    public async Task Undo_ThatCannotUnprotectAnObject_SaysTheEntryStays()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var editor = await OpenAsync(harness, [jan]);
        await editor.ExecuteCommand.ExecuteAsync(null);
        editor.UndoCommand.Execute(null);
        harness.Session.FailNext(FakeOperationKind.Modify, jan, DirectoryErrorKind.AccessDenied);

        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Contains(editor.ResultRows,
            r => r.Message == "The entry that denies deleting child objects stays: the protection of an object below was not removed.");
        Assert.True(harness.HasEntry(harness.Company.ItOu, Everyone, DeleteChild));
    }
}
