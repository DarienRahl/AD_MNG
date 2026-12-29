using AdMng.Core.Batch;
using AdMng.Core.Formatting;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>The preview of the permission options: the rights and Everyone and SELF by name, and the batch editor.</summary>
public sealed class PermissionOptionPreviewTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyList<PreviewRowViewModel>> RowsAsync(
        string culture, Func<PermissionHarness, string> target, params BatchOperation[] operations)
    {
        var harness = await PermissionHarness.CreateAsync(culture);
        var session = harness.B2.Sessions.Current!;
        var plan = await harness.B2.Planner.PlanAsync(session, new BatchRequest([target(harness)], operations), null, null, Ct);
        var localizer = harness.B2.Localizer;
        var builder = new PreviewBuilder(localizer, new ErrorTranslator(localizer), new AttributeFormatter(session.Schema), session.Schema);
        return [.. builder.Build(plan).SelectMany(o => o.Rows)];
    }

    private static string Describe(PreviewRowViewModel row) => $"{row.Attribute} | {row.Before}{row.After}";

    [Theory]
    [InlineData(
        "en-US",
        "SELF | removed: Allow – change password", "Everyone | removed: Allow – change password",
        "SELF | added: Deny – change password", "Everyone | added: Deny – change password")]
    [InlineData(
        "pl-PL",
        "SELF | usunięte: Zezwalaj – zmiana hasła", "Wszyscy | usunięte: Zezwalaj – zmiana hasła",
        "SELF | dodane: Odmawiaj – zmiana hasła", "Wszyscy | dodane: Odmawiaj – zmiana hasła")]
    public async Task CannotChangePassword_NamesTheRightAndTheTrustees(string culture, params string[] expected)
    {
        var rows = await RowsAsync(culture, h => h.Company.JanKowalski,
            new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true));

        Assert.Equal(expected.Order(StringComparer.Ordinal), rows.Select(Describe).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Protect_ShowsTheObjectAndItsParent()
    {
        var rows = await RowsAsync("pl-PL", h => h.Company.JanKowalski,
            new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true));

        Assert.Equal(["IT", "Jan Kowalski"], rows.Select(r => r.Name));
        Assert.All(rows, r => Assert.Equal("Wszyscy", r.Attribute));
        Assert.Equal("dodane: Odmawiaj – usuwanie obiektów podrzędnych", rows[0].After);
        Assert.Contains("kontener nadrzędny „IT”", rows[1].IssueText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManagerOption_NamesTheRightAndTheManager()
    {
        var rows = await RowsAsync("en-US", h => h.Sample.ManagedGroup,
            new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true));

        var row = Assert.Single(rows);
        Assert.Equal("Jan Kowalski | added: Allow – write members", Describe(row));
    }

    [Fact]
    public async Task BatchEditor_OpenedWithAPermissionOption_PreviewsAndRunsIt()
    {
        var harness = await PermissionHarness.CreateAsync();
        var editor = harness.B2.Factory.CreateBatchEditor(new BatchEditorRequest([harness.Company.JanKowalski, harness.Company.Computer1])
        {
            Operations = [new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true)],
            OpenPreview = true,
            Title = "Opcje",
        });

        await editor.InitializeAsync();

        // The operation of the request is an editor of the list, with the option and the choice it was opened with.
        var operation = Assert.IsType<PermissionOptionEditorViewModel>(Assert.Single(editor.Operations));
        Assert.Equal(PermissionOption.ProtectFromDeletion, operation.SelectedOption!.Value);
        Assert.Equal("Protect object from accidental deletion", operation.SelectedOption.Text);
        Assert.True(operation.Enable);
        Assert.Equal(BatchEditorStep.Preview, editor.Step);
        Assert.Contains(editor.PreviewRows, r => r.Name == "Jan Kowalski");
        Assert.Contains(editor.PreviewRows, r => r.Name == "IT");

        // Back to the first step and forward again: the operation is still part of the preview.
        editor.BackToEditCommand.Execute(null);
        Assert.True(editor.PreviewCommand.CanExecute(null));
        await editor.PreviewCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion));
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Company.Computer1, PermissionOption.ProtectFromDeletion));
    }
}
