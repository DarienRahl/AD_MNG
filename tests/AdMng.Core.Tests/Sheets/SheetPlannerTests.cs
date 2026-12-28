using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>The changed cells into a plan (docs/dev/p3-sheet-editor.md 6, 7).</summary>
public class SheetPlannerTests
{
    private const string Title = "Edytuj w arkuszu";

    private readonly ManualTimeProvider _time = new();
    private readonly SheetFixture _f = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Sample => _f.Sample;

    private Task<SheetDocument> OpenAsync(params string[] dns) => _f.OpenAsync(
        dns.Length > 0 ? dns : [Sample.JanKowalski, Sample.LukaszWisniewski, Sample.Computer1, Sample.GroupIt],
        "title", "department", "description", "mail", "sAMAccountName", "userPrincipalName", "msExchHideFromAddressLists");

    private static SheetCellRef At(SheetDocument sheet, int row, string attribute) => SheetFixture.Cell(sheet, row, attribute);

    private Task<ChangePlan> PlanAsync(SheetPlanRequest request, PlanningOptions? options = null, IProgress<int>? progress = null) =>
        new SheetPlanner(_time).PlanAsync(_f.Session, request, options, progress, Ct);

    private Task<ChangePlan> PlanAsync(SheetDocument sheet) => PlanAsync(sheet.ToPlanRequest(Title));

    private static List<ValidationIssue> Issues(ObjectPlan plan) => [.. plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues))];

    private static ValidationIssue Issue(ObjectPlan plan, string code) => Assert.Single(Issues(plan), i => i.Code == code);

    [Fact]
    public async Task ChangedCells_AreOneModifyPerObject_WithTheValuesReadAsOld()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Kierownik IT");
        sheet.Set(At(sheet, 0, "department"), string.Empty);
        sheet.Set(At(sheet, 2, "description"), "Laptop księgowej");

        var plan = await PlanAsync(sheet);

        Assert.Equal((Title, _f.Session.Info.Server, 2), (plan.Title, plan.Server, plan.Objects.Count));
        Assert.Equal(_time.GetUtcNow(), plan.CreatedAt);
        var jan = plan.Objects[0];
        Assert.Equal((Sample.JanKowalski, 1), (jan.DistinguishedName, jan.SourceRow));
        var step = Assert.Single(jan.Changes);
        Assert.Equal(ChangeAction.Modify, step.Action);
        Assert.Collection(step.Attributes,
            title =>
            {
                Assert.Equal(("title", AttributeChangeKind.Replace), (title.Attribute, title.Kind));
                Assert.Equal(["Administrator systemów"], title.OldValues);
                Assert.Equal(["Kierownik IT"], title.NewValues);
            },
            department =>
            {
                Assert.Equal(("department", AttributeChangeKind.Clear), (department.Attribute, department.Kind));
                Assert.Equal(["IT"], department.OldValues);
            });
        var computer = plan.Objects[1];
        Assert.Equal((Sample.Computer1, 3), (computer.DistinguishedName, computer.SourceRow));
        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(2, plan.ExecutableCount);
    }

    [Fact]
    public async Task UnchangedObjects_AreNotInThePlan_AndNothingIsChangedByPlanning()
    {
        var sheet = await OpenAsync();
        _f.Session.ClearOperations();

        var plan = await PlanAsync(sheet);

        Assert.Empty(plan.Objects);
        Assert.Empty(_f.Session.Writes);
        Assert.Empty(_f.Session.Operations);
    }

    [Fact]
    public async Task AValueChangedSinceItWasRead_IsAChangedError_AndTheObjectIsSkipped()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        sheet.Set(At(sheet, 0, "department"), "Kadry");
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, "Dyrektor");

        var plan = await PlanAsync(sheet);

        var jan = Assert.Single(plan.Objects);
        var error = Issue(jan, IssueCodes.Changed);
        Assert.Equal((IssueSeverity.Error, "title"), (error.Severity, error.Attribute));
        Assert.True(jan.HasErrors);
        Assert.Equal(0, plan.ExecutableCount);
        Assert.DoesNotContain(jan.Changes.SelectMany(c => c.Attributes), a => a.Attribute == "title");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Szef")]
    public async Task AClearedOrAddedValueChangedMeanwhile_IsAChangedError(string? meanwhile)
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), string.Empty);
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, meanwhile is null ? ["a", "b"] : [meanwhile]);

        var plan = await PlanAsync(sheet);

        Assert.Equal(IssueSeverity.Error, Issue(Assert.Single(plan.Objects), IssueCodes.Changed).Severity);
    }

    [Fact]
    public async Task AValueAlreadyInTheDirectory_WritesNothing()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        sheet.Set(At(sheet, 0, "department"), string.Empty);
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, "Szef");
        _f.Session.SetValues(Sample.JanKowalski, Attr.Department);

        var plan = await PlanAsync(sheet);

        var jan = Assert.Single(plan.Objects);
        Assert.Empty(jan.Changes);
        Assert.True(jan.IsNoOp);
        Assert.Equal(IssueCodes.NoChange, Assert.Single(jan.Issues).Code);
    }

    [Fact]
    public async Task ADeletedObject_IsNotFound()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        await _f.Session.DeleteAsync(Sample.JanKowalski, subtree: false, Ct);

        var plan = await PlanAsync(sheet);

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(("Jan Kowalski", Sample.JanKowalski), (jan.DisplayName, jan.DistinguishedName));
        Assert.Equal(IssueCodes.NotFound, Issue(jan, IssueCodes.NotFound).Code);
        Assert.Empty(jan.Changes);
    }

    [Fact]
    public async Task ARenamedObject_IsFoundByItsGuid()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        var moved = await _f.Session.MoveAsync(Sample.JanKowalski, Sample.SalesOu, "CN=Jan Nowak", Ct);

        var plan = await PlanAsync(sheet);

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(moved, jan.DistinguishedName);
        Assert.False(jan.HasErrors);
        Assert.Single(jan.Changes);
    }

    [Fact]
    public async Task AnObjectOfAnotherKind_OrTwice_IsRefused()
    {
        var ou = _f.GuidOf(Sample.ItOu);
        var jan = _f.GuidOf(Sample.JanKowalski);
        var cell = new SheetCellEdit("description", null, "x");

        var plan = await PlanAsync(new SheetPlanRequest(
        [
            new SheetObjectEdit(ou, Sample.ItOu, 1, [cell]),
            new SheetObjectEdit(jan, Sample.JanKowalski, 2, [cell]),
            new SheetObjectEdit(jan, Sample.JanKowalski, 3, [cell]),
        ]));

        Assert.Equal(IssueCodes.InvalidValue, Issue(plan.Objects[0], IssueCodes.InvalidValue).Code);
        Assert.False(plan.Objects[1].HasErrors);
        Assert.Equal(IssueCodes.DuplicateInBatch, Issue(plan.Objects[2], IssueCodes.DuplicateInBatch).Code);
    }

    [Theory]
    [InlineData("unicodePwd")]
    [InlineData("msLAPS-Password")]
    [InlineData(FakeSchema.CsnSecret)]
    [InlineData("cn")]
    [InlineData("member")]
    public async Task AnAttributeThatIsNoColumn_IsRefused_BeforeAnythingIsRead(string attribute)
    {
        var request = new SheetPlanRequest(
            [new SheetObjectEdit(_f.GuidOf(Sample.JanKowalski), Sample.JanKowalski, 1, [new SheetCellEdit(attribute, null, "x")])]);
        _f.Session.ClearOperations();

        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync(request));

        Assert.Empty(_f.Session.Operations);
    }

    [Fact]
    public async Task OneAttributeTwiceForAnObject_IsRefused()
    {
        var request = new SheetPlanRequest([new SheetObjectEdit(Guid.NewGuid(), Sample.JanKowalski, 1,
            [new SheetCellEdit("title", null, "a"), new SheetCellEdit("TITLE", null, "b")])]);

        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync(request));
    }

    [Fact]
    public async Task TheSamAccountNameOfAComputer_IsReadOnly()
    {
        var request = new SheetPlanRequest([new SheetObjectEdit(_f.GuidOf(Sample.Computer1), Sample.Computer1, 1,
            [new SheetCellEdit("sAMAccountName", "WAW-PC001$", "INNY$")])]);

        var plan = await PlanAsync(request);

        var computer = Assert.Single(plan.Objects);
        var error = Issue(computer, IssueCodes.ReadOnlyAttribute);
        Assert.Equal((IssueSeverity.Error, "sAMAccountName"), (error.Severity, error.Attribute));
        Assert.Empty(computer.Changes);
    }

    [Fact]
    public async Task ValuesThatMustBeUnique_AreChecked_InTheBatchAndTheDomain()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "mail"), "malgorzata.wojcik@contoso.test");
        sheet.Set(At(sheet, 1, "userPrincipalName"), "duplikat@contoso.test");
        sheet.Set(At(sheet, 0, "userPrincipalName"), "duplikat@contoso.test");

        var plan = await PlanAsync(sheet);

        Assert.Equal("mail", Issue(plan.Objects[0], IssueCodes.Duplicate).Attribute);
        Assert.Equal("userPrincipalName", Issue(plan.Objects[0], IssueCodes.DuplicateInBatch).Attribute);
        Assert.Equal("userPrincipalName", Issue(plan.Objects[1], IssueCodes.DuplicateInBatch).Attribute);

        var unchecked_ = await PlanAsync(sheet.ToPlanRequest(Title), new PlanningOptions { CheckUniqueness = false });
        Assert.Equal(0, unchecked_.ErrorCount);
    }

    [Fact]
    public async Task PermissionsAndMandatoryAttributes_AreChecked()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        sheet.Set(At(sheet, 1, "sAMAccountName"), string.Empty);
        _f.Session.SetPermissions(Sample.JanKowalski, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(["department"], StringComparer.OrdinalIgnoreCase),
        });

        var plan = await PlanAsync(sheet);

        Assert.Equal("title", Issue(plan.Objects[0], IssueCodes.NotWritable).Attribute);
        Assert.Equal("sAMAccountName", Issue(plan.Objects[1], IssueCodes.MandatoryAttribute).Attribute);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task InvalidValues_AreErrors_AndBooleansAreWrittenAsTheDirectoryWantsThem()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "msExchHideFromAddressLists"), "może");
        sheet.Set(At(sheet, 1, "msExchHideFromAddressLists"), "prawda");
        var typed = await PlanAsync(sheet);
        var request = new SheetPlanRequest([new SheetObjectEdit(_f.GuidOf(Sample.LukaszWisniewski), Sample.LukaszWisniewski, 2,
            [new SheetCellEdit("msExchHideFromAddressLists", null, "1")])]);

        var plan = await PlanAsync(request);

        Assert.Equal(IssueCodes.InvalidValue, Issue(typed.Objects[0], IssueCodes.InvalidValue).Code);
        Assert.Equal(["TRUE"], Assert.Single(Assert.Single(typed.Objects[1].Changes).Attributes).NewValues);
        Assert.Equal(["TRUE"], Assert.Single(Assert.Single(Assert.Single(plan.Objects).Changes).Attributes).NewValues);
    }

    [Fact]
    public async Task AnAdminSdHolderAccount_IsWarned()
    {
        _f.Session.SetValues(Sample.JanKowalski, Attr.AdminCount, 1);
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");

        var plan = await PlanAsync(sheet);

        Assert.Equal(IssueSeverity.Warning, Issue(plan.Objects[0], IssueCodes.AdminSdHolder).Severity);
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task Progress_CountsTheObjects()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "a");
        sheet.Set(At(sheet, 1, "title"), "b");
        var reports = new List<int>();

        await PlanAsync(sheet.ToPlanRequest(Title), progress: new Reports(reports));

        Assert.Equal([1, 2], reports);
    }

    [Fact]
    public async Task ACancelledPlan_Throws()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "a");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SheetPlanner(_time)
            .PlanAsync(_f.Session, sheet.ToPlanRequest(Title), null, null, new CancellationToken(canceled: true)));
    }

    private sealed class Reports(List<int> values) : IProgress<int>
    {
        public void Report(int value) => values.Add(value);
    }
}
