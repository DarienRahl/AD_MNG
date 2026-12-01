using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch;

/// <summary>The value planner of the card walk (design note docs/dev/phase3-card-assignment.md D10, D13).</summary>
public class ValueAssignmentPlannerTests
{
    private const string Title = "Assign cards (serialNumber)";

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public ValueAssignmentPlannerTests()
        : this(FakeSchema.Create(cards: true))
    {
    }

    private ValueAssignmentPlannerTests(ISchemaCatalog schema)
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time, schema: schema);
        _company = _builder.AddSampleCompany();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private Guid GuidOf(string dn) => Guid.Parse(Assert.Single(Session.GetValues(dn, Attr.ObjectGuid)));

    private ValueAssignment Assign(string dn, string value, int row = 1, ValueAssignmentKind kind = ValueAssignmentKind.Replace) =>
        new(GuidOf(dn), dn, value, row) { Kind = kind };

    private static ValueAssignmentRequest Cards(params ValueAssignment[] assignments) =>
        new(Attr.SerialNumber, assignments) { Title = Title, Uniqueness = CardUidKeyer.Instance };

    private Task<ChangePlan> PlanAsync(ValueAssignmentRequest request, PlanningOptions? options = null, IProgress<int>? progress = null) =>
        new ValueAssignmentPlanner(_time).PlanAsync(Session, request, options, progress, Ct);

    private Task<ChangePlan> PlanAsync(params ValueAssignment[] assignments) => PlanAsync(Cards(assignments));

    private static AttributeChange Change(ObjectPlan plan, string attribute = Attr.SerialNumber) =>
        Assert.Single(Assert.Single(plan.Changes).Attributes, a => a.Attribute == attribute);

    private static List<ValidationIssue> Issues(ObjectPlan plan) => [.. plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues))];

    private static ValidationIssue Issue(ObjectPlan plan, string code) => Assert.Single(Issues(plan), i => i.Code == code);

    [Fact]
    public async Task AFirstCard_IsOneReplaceWithNoOldValues()
    {
        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        var change = Change(Assert.Single(plan.Objects));
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Empty(change.OldValues);
        Assert.Equal(["04A1B2C3"], change.NewValues);
        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task Replace_OfAMultiValuedAttribute_ReplacesEveryOtherValue_ByDefault()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D", "0E0F1011");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        var change = Change(Assert.Single(plan.Objects));
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Equal(["0A0B0C0D", "0E0F1011"], change.OldValues);
        Assert.Equal(["04A1B2C3"], change.NewValues);
        Assert.DoesNotContain(Issues(plan.Objects[0]), i => i.Severity != IssueSeverity.Info);
    }

    [Fact]
    public async Task Replace_OfASingleValuedAttribute_ReplacesItsValue()
    {
        Session.SetValues(_company.JanKowalski, Attr.EmployeeNumber, "E-1");

        var plan = await PlanAsync(new ValueAssignmentRequest(Attr.EmployeeNumber, [Assign(_company.JanKowalski, "04A1B2C3")])
        {
            Uniqueness = CardUidKeyer.Instance,
        });

        var change = Change(Assert.Single(plan.Objects), Attr.EmployeeNumber);
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Equal(["E-1"], change.OldValues);
        Assert.Equal(["04A1B2C3"], change.NewValues);
    }

    [Fact]
    public async Task Add_KeepsTheOtherValues_AsOneReplaceOfTheWholeSet_AndWarnsSecondValue()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Add));

        var jan = Assert.Single(plan.Objects);
        var change = Change(jan);
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Equal(["0A0B0C0D"], change.OldValues);
        Assert.Equal(["0A0B0C0D", "04A1B2C3"], change.NewValues);
        var warning = Issue(jan, IssueCodes.SecondValue);
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Equal(Attr.SerialNumber, warning.Attribute);
        Assert.False(jan.HasErrors);
    }

    [Fact]
    public async Task Add_OfAFirstCard_GivesNoSecondValueWarning()
    {
        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Add));

        Assert.Equal(["04A1B2C3"], Change(plan.Objects[0]).NewValues);
        Assert.DoesNotContain(Issues(plan.Objects[0]), i => i.Code == IssueCodes.SecondValue);
    }

    [Theory]
    [InlineData(ValueAssignmentKind.Add)]
    [InlineData(ValueAssignmentKind.Replace)]
    public async Task TheSameCard_StoredAsReversedDecimal_IsANoOp_AlreadyHolds(ValueAssignmentKind kind)
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D", "3283263748");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: kind));

        var jan = Assert.Single(plan.Objects);
        Assert.True(jan.IsNoOp);
        Assert.False(jan.HasErrors);
        var info = Issue(jan, IssueCodes.AlreadyHolds);
        Assert.Equal(IssueSeverity.Info, info.Severity);
        Assert.Equal(["3283263748"], info.Arguments);
        Assert.DoesNotContain(Issues(jan), i => i.Code == IssueCodes.NoChange);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Rewrite_SwapsOnlyThatValue()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D", "3283263748");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Rewrite) with { RewriteOf = "3283263748" });

        var change = Change(Assert.Single(plan.Objects));
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Equal(["0A0B0C0D", "3283263748"], change.OldValues);
        Assert.Equal(["0A0B0C0D", "04A1B2C3"], change.NewValues);
        Assert.DoesNotContain(Issues(plan.Objects[0]), i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public async Task Rewrite_ToTheSameText_IsANoOp()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "04A1B2C3");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Rewrite) with { RewriteOf = "04A1B2C3" });

        Assert.True(plan.Objects[0].IsNoOp);
        Assert.Equal(["04A1B2C3"], Issue(plan.Objects[0], IssueCodes.AlreadyHolds).Arguments);
    }

    [Fact]
    public async Task Rewrite_WhoseStoredValueIsGone_IsChanged()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Rewrite) with { RewriteOf = "3283263748" });

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(IssueSeverity.Error, Issue(jan, IssueCodes.Changed).Severity);
        Assert.Empty(jan.Changes);
        Assert.True(jan.HasErrors);
    }

    [Fact]
    public async Task Rewrite_WhoseStoredValueIsGone_ButTheCardIsStoredAnotherWay_AlreadyHolds()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "04-a1-b2-c3");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Rewrite) with { RewriteOf = "3283263748" });

        Assert.True(plan.Objects[0].IsNoOp);
        Assert.Equal(["04-a1-b2-c3"], Issue(plan.Objects[0], IssueCodes.AlreadyHolds).Arguments);
    }

    [Theory]
    [InlineData("04a1b2c3")]
    [InlineData("04-A1-B2-C3")]
    [InlineData("4A1B2C3")]
    public async Task ACardStoredOnAnotherObject_InTheSameFormatUpToCaseSeparatorsAndZeros_IsInUse(string stored)
    {
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, stored);

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        var issue = Issue(plan.Objects[0], IssueCodes.InUse);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(Attr.SerialNumber, issue.Attribute);
        Assert.Equal(["Małgorzata Wójcik", _company.MalgorzataWojcik, stored, "hex"], issue.Arguments);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task InUse_DoesNotRelyOnTheDirectorysEqualityMatching()
    {
        var caseExact = new ValueAssignmentPlannerTests(FakeSchema.Create(cards: true, caseExactSerialNumber: true));
        caseExact.Session.SetValues(caseExact._company.MalgorzataWojcik, Attr.SerialNumber, "04a1b2c3");

        var plan = await caseExact.PlanAsync(caseExact.Assign(caseExact._company.JanKowalski, "04A1B2C3"));

        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[0], IssueCodes.InUse).Severity);
        Assert.DoesNotContain(caseExact.Session.Operations, o => o.Kind == FakeOperationKind.Search
            && o.Search!.Filter.Contains("serialNumber=0", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheAmbiguityExample_IsInUseOtherFormat_WithItsStoredValueAndReading()
    {
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, "77705923");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        var issue = Issue(plan.Objects[0], IssueCodes.InUseOtherFormat);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(["Małgorzata Wójcik", _company.MalgorzataWojcik, "77705923", "decimal"], issue.Arguments);
    }

    [Fact]
    public async Task AReversedDecimalOnAnotherObject_IsInUseOtherFormat_DecimalReversed()
    {
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, "3283263748");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        Assert.Equal("decimal-reversed", Issue(plan.Objects[0], IssueCodes.InUseOtherFormat).Arguments[3]);
    }

    [Fact]
    public async Task TheUniquenessCheck_IsOnePagedSearchOfPersonsWithTheAttribute_AndReadsNoComputer()
    {
        Session.SetValues(_company.Computer1, Attr.SerialNumber, "04A1B2C3");
        Session.ClearOperations();

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"), Assign(_company.LukaszWisniewski, "0BB2C3D4", 2));

        Assert.Equal(0, plan.ErrorCount);
        var search = Assert.Single(Session.Operations, o => o.Kind == FakeOperationKind.Search && o.Search!.Filter.Contains("serialNumber=*", StringComparison.Ordinal));
        Assert.Equal("(&(objectCategory=person)(serialNumber=*))", search.Search!.Filter);
        Assert.Equal(Session.Info.DefaultNamingContext, search.Search.BaseDn);
        Assert.Equal(SearchScope.Subtree, search.Search.Scope);
    }

    [Fact]
    public async Task ASelfHit_IsDecidedByGuid_AfterARename()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "3283263748");
        var assignment = Assign(_company.JanKowalski, "04A1B2C3", kind: ValueAssignmentKind.Rewrite) with { RewriteOf = "3283263748" };
        var renamed = await Session.MoveAsync(_company.JanKowalski, null, "CN=Jan Kowalski-Nowak", Ct);

        var plan = await PlanAsync(assignment);

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(renamed, jan.DistinguishedName);
        Assert.False(jan.HasErrors);
        Assert.Equal(["04A1B2C3"], Change(jan).NewValues);
    }

    [Fact]
    public async Task TwoAssignmentsOfTheSameCard_InAnyFormat_AreDuplicateInBatch()
    {
        var plan = await PlanAsync(
            Assign(_company.JanKowalski, "04A1B2C3", 1),
            Assign(_company.LukaszWisniewski, "3283263748", 2),
            Assign(_company.ZanetaSzymanska, "0CC0FFEE", 3));

        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[0], IssueCodes.DuplicateInBatch).Severity);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[1], IssueCodes.DuplicateInBatch).Severity);
        Assert.False(plan.Objects[2].HasErrors);
    }

    [Fact]
    public async Task ANoOp_IsNotCounted_ItsCardAssignedToAnotherRowIsInUseOnly()
    {
        Session.SetValues(_company.PawelLewandowski, Attr.SerialNumber, "0BB2C3D4");

        var plan = await PlanAsync(
            Assign(_company.PawelLewandowski, "0bb2c3d4", 1),
            Assign(_company.ZanetaSzymanska, "0BB2C3D4", 2));

        var pawel = plan.Objects[0];
        Assert.True(pawel.IsNoOp);
        Assert.Equal(["0BB2C3D4"], Issue(pawel, IssueCodes.AlreadyHolds).Arguments);
        Assert.DoesNotContain(Issues(pawel), i => i.Code is IssueCodes.DuplicateInBatch or IssueCodes.InUse or IssueCodes.InUseOtherFormat);
        var zaneta = plan.Objects[1];
        Assert.Equal(["Paweł Lewandowski", _company.PawelLewandowski, "0BB2C3D4", "hex"], Issue(zaneta, IssueCodes.InUse).Arguments);
        Assert.DoesNotContain(Issues(zaneta), i => i.Code == IssueCodes.DuplicateInBatch);
    }

    [Fact]
    public async Task RowsThatAreNotPlanned_AreNotCounted_ARowThatFailsValidation_Is()
    {
        // Not counted: the second row of one object (DuplicateInBatch of its own), an unknown GUID, a Rewrite whose value
        // is gone (Changed). Counted: an assignment that fails validation (it has a change, only not a valid one).
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, "0A0B0C0D");
        Session.SetPermissions(_company.PawelLewandowski, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([Attr.Department], StringComparer.OrdinalIgnoreCase),
        });
        var missing = new ValueAssignment(Guid.NewGuid(), $"CN=Nikt,{_company.ItOu}", "0CC0FFEE", 3);
        var changed = Assign(_company.MalgorzataWojcik, "0DD0FFEE", 5, ValueAssignmentKind.Rewrite) with { RewriteOf = "0E0F1011" };

        var plan = await PlanAsync(
            Assign(_company.JanKowalski, "04A1B2C3", 1),
            Assign(_company.JanKowalski, "0BB2C3D4", 2),
            missing,
            Assign(_company.LukaszWisniewski, "0BB2C3D4", 4),
            changed,
            Assign(_company.ZanetaSzymanska, "0CC0FFEE", 6),
            Assign(_company.GrazynaDabrowska, "0DD0FFEE", 7),
            Assign(_company.PawelLewandowski, "04A1B2C3", 8));

        Assert.Equal("Row 1 already refers to this object.", Issue(plan.Objects[1], IssueCodes.DuplicateInBatch).Message);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[2], IssueCodes.NotFound).Severity);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[4], IssueCodes.Changed).Severity);
        foreach (var row in new[] { 3, 5, 6 })
        {
            Assert.False(plan.Objects[row].HasErrors);
        }

        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[7], IssueCodes.NotWritable).Severity);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[7], IssueCodes.DuplicateInBatch).Severity);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[0], IssueCodes.DuplicateInBatch).Severity);
    }

    [Fact]
    public async Task AUidOfAnotherLength_IsInUse_OrAlreadyHeld_ExactlyWhereTheIndexFindsIt()
    {
        // "Accept other lengths" (D7): the walk's lookup (CardHolderIndex.Find of the scanned bytes) and the planner agree.
        var uid = new CardUid(Convert.FromHexString("0A0B0C0D0E"));
        Assert.True(CardUidFormatter.TryFormat(uid, CardOutputFormat.Default, out var written));
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, written);
        Session.SetValues(_company.PawelLewandowski, Attr.SerialNumber, written.TrimStart('0'));
        var index = await CardHolderIndex.ReadAsync(Session, Attr.SerialNumber, null, Ct);

        var plan = await PlanAsync(Assign(_company.JanKowalski, written, 1), Assign(_company.MalgorzataWojcik, written, 2));

        Assert.Equal(
            [_company.MalgorzataWojcik, _company.PawelLewandowski],
            index.Find(uid).Select(m => m.Holder.DistinguishedName).Order(StringComparer.Ordinal));
        Assert.Equal(
            [_company.MalgorzataWojcik, _company.PawelLewandowski],
            Issues(plan.Objects[0]).Where(i => i.Code == IssueCodes.InUse).Select(i => i.Arguments[1]).Order(StringComparer.Ordinal));
        Assert.True(plan.Objects[1].IsNoOp);
        Assert.Equal([written], Issue(plan.Objects[1], IssueCodes.AlreadyHolds).Arguments);
    }

    [Fact]
    public async Task ACardMovedWithinTheBatch_IsInUseOnTheNewHolder()
    {
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0A0B0C0D");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3", 1), Assign(_company.LukaszWisniewski, "0A0B0C0D", 2));

        Assert.False(plan.Objects[0].HasErrors);
        var issue = Issue(plan.Objects[1], IssueCodes.InUse);
        Assert.Equal(["Jan Kowalski", _company.JanKowalski, "0A0B0C0D", "hex"], issue.Arguments);
    }

    [Fact]
    public async Task WithoutAKeyer_ThereIsNoUniquenessSearch_AndTheSelfCheckFollowsTheMatchingRule()
    {
        Session.SetValues(_company.MalgorzataWojcik, Attr.SerialNumber, "04A1B2C3");
        Session.SetValues(_company.JanKowalski, Attr.SerialNumber, "0a0b0c0d");
        Session.ClearOperations();

        var plan = await PlanAsync(new ValueAssignmentRequest(Attr.SerialNumber,
            [Assign(_company.JanKowalski, "0A0B0C0D", 1), Assign(_company.LukaszWisniewski, "04A1B2C3", 2)]));

        Assert.True(plan.Objects[0].IsNoOp);
        Assert.Equal(["0a0b0c0d"], Issue(plan.Objects[0], IssueCodes.AlreadyHolds).Arguments);
        Assert.False(plan.Objects[1].HasErrors);
        Assert.DoesNotContain(Session.Operations, o => o.Kind == FakeOperationKind.Search && o.Search!.Filter.Contains("serialNumber=*", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATooLongValue_IsOneTooLongError()
    {
        // employeeID takes at most 16 characters; a 7-byte UID in decimal at full width has 17.
        var plan = await PlanAsync(new ValueAssignmentRequest(Attr.EmployeeId, [Assign(_company.JanKowalski, "01216537040731264")])
        {
            Uniqueness = CardUidKeyer.Instance,
        });

        var issue = Issue(plan.Objects[0], IssueCodes.TooLong);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(Attr.EmployeeId, issue.Attribute);
    }

    [Fact]
    public async Task AValueOutsideTheStrictPrintableSet_IsInvalid()
    {
        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1_B2C3"));

        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[0], IssueCodes.InvalidValue).Severity);
    }

    [Fact]
    public async Task AnAttributeTheOperatorMayNotWrite_IsNotWritable()
    {
        Session.SetPermissions(_company.JanKowalski, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([Attr.Department, Attr.TelephoneNumber], StringComparer.OrdinalIgnoreCase),
        });

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        Assert.Equal(Attr.SerialNumber, Issue(plan.Objects[0], IssueCodes.NotWritable).Attribute);
        Assert.True(plan.Objects[0].HasErrors);
    }

    [Fact]
    public async Task AContact_IsNotAUser_AndAnUnknownGuidIsNotFound_AndAGuidTwiceIsDuplicate()
    {
        var contact = _builder.AddContact("Żaneta", "Gość", _company.SalesOu);
        var missing = new ValueAssignment(Guid.NewGuid(), $"CN=Nikt,{_company.ItOu}", "0BB2C3D4", 2);

        var plan = await PlanAsync(
            Assign(contact, "04A1B2C3", 1),
            missing,
            Assign(_company.JanKowalski, "0CC0FFEE", 3),
            Assign(_company.JanKowalski, "0DD0FFEE", 4));

        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[0], IssueCodes.InvalidValue).Severity);
        Assert.Empty(plan.Objects[0].Changes);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[1], IssueCodes.NotFound).Severity);
        Assert.Equal($"CN=Nikt,{_company.ItOu}", plan.Objects[1].DistinguishedName);
        Assert.False(plan.Objects[2].HasErrors);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[3], IssueCodes.DuplicateInBatch).Severity);
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task AnInetOrgPerson_IsAccepted()
    {
        var person = _builder.AddUser("Halina", "Żółkiewska", _company.ItOu, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "inetOrgPerson" },
        });

        var plan = await PlanAsync(Assign(person, "04A1B2C3"));

        Assert.Equal(ObjectKind.InetOrgPerson, plan.Objects[0].Kind);
        Assert.False(plan.Objects[0].HasErrors);
    }

    [Fact]
    public async Task SourceRows_TheTitle_AndVerbatimValues_AreKept()
    {
        var progress = new SynchronousProgress<int>();

        var plan = await PlanAsync(
            Cards(Assign(_company.JanKowalski, "'=04A1B2C3", 5), Assign(_company.LukaszWisniewski, " 0BB2C3D4 ", 9)),
            progress: progress);

        Assert.Equal(Title, plan.Title);
        Assert.Equal(_time.GetUtcNow(), plan.CreatedAt);
        Assert.Equal(Session.Info.Server, plan.Server);
        Assert.Equal([5, 9], plan.Objects.Select(o => o.SourceRow!.Value));
        Assert.Equal(["'=04A1B2C3"], Change(plan.Objects[0]).NewValues);
        Assert.Equal([" 0BB2C3D4 "], Change(plan.Objects[1]).NewValues);
        Assert.Equal(2, progress.Values[^1]);
    }

    [Fact]
    public async Task APipeIsNotASeparator()
    {
        var plan = await PlanAsync(new ValueAssignmentRequest(Attr.EmployeeNumber, [Assign(_company.JanKowalski, "04A1|B2C3")]));

        Assert.Equal(["04A1|B2C3"], Change(plan.Objects[0], Attr.EmployeeNumber).NewValues);
    }

    [Fact]
    public async Task WarningCodes_BecomeWarningsWithoutArguments()
    {
        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3") with
        {
            WarningCodes = [CardIssueCodes.TypedByHand, CardIssueCodes.Moved],
        });

        var jan = Assert.Single(plan.Objects);
        foreach (var code in new[] { CardIssueCodes.TypedByHand, CardIssueCodes.Moved })
        {
            var warning = Issue(jan, code);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Empty(warning.Arguments);
            Assert.DoesNotContain("04A1B2C3", warning.Message, StringComparison.Ordinal);
        }

        Assert.True(jan.HasWarnings);
        Assert.False(jan.HasErrors);
    }

    [Fact]
    public async Task AnAdminSdHolderObject_GetsTheWarning()
    {
        Session.SetValues(_company.JanKowalski, Attr.AdminCount, "1");

        var plan = await PlanAsync(Assign(_company.JanKowalski, "04A1B2C3"));

        Assert.Equal(IssueSeverity.Warning, Issue(plan.Objects[0], IssueCodes.AdminSdHolder).Severity);
    }

    [Fact]
    public async Task ASecretAttribute_InGenericUse_NeverPutsTheValueIntoAnIssue()
    {
        var secret = new ValueAssignmentPlannerTests(SchemaWithPin());
        var session = secret.Session;
        session.SetValues(secret._company.JanKowalski, "contosoPin", "4711");
        session.SetValues(secret._company.MalgorzataWojcik, "contosoPin", "1234");

        var plan = await secret.PlanAsync(new ValueAssignmentRequest("contosoPin",
            [secret.Assign(secret._company.JanKowalski, "4711", 1), secret.Assign(secret._company.LukaszWisniewski, "1234", 2)])
        {
            Uniqueness = new ExactValueKeyer(caseSensitive: false),
        });

        var holds = Issue(plan.Objects[0], IssueCodes.AlreadyHolds);
        var inUse = Issue(plan.Objects[1], IssueCodes.InUse);
        Assert.Equal([SecretAttributes.Mask], holds.Arguments);
        Assert.Equal(["Małgorzata Wójcik", secret._company.MalgorzataWojcik, SecretAttributes.Mask, ExactValueKeyer.Reading], inUse.Arguments);
        foreach (var issue in plan.Objects.SelectMany(Issues))
        {
            Assert.DoesNotContain("4711", issue.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("1234", issue.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(issue.Arguments, a => a.Contains("4711", StringComparison.Ordinal) || a.Contains("1234", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task TheRequestAndTheAssignment_PrintNoValue()
    {
        var assignment = Assign(_company.JanKowalski, "04A1B2C3") with { RewriteOf = "3283263748" };
        var request = Cards(assignment);

        Assert.DoesNotContain("04A1B2C3", assignment.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("3283263748", assignment.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("04A1B2C3", request.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("04A1B2C3", new ValueKey("04A1B2C3", "hex").ToString(), StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Cancellation_IsHonoured()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ValueAssignmentPlanner(_time).PlanAsync(Session, Cards(Assign(_company.JanKowalski, "04A1B2C3")), null, null, cts.Token));
    }

    [Fact]
    public void CardIssueCodes_All_ListsEveryCode()
    {
        var constants = typeof(CardIssueCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        Assert.Equal(constants.Order(StringComparer.Ordinal), CardIssueCodes.All.Order(StringComparer.Ordinal));
    }

    private static SchemaCatalog SchemaWithPin()
    {
        var cards = FakeSchema.Create(cards: true);
        var pin = new AttributeDefinition
        {
            LdapName = "contosoPin",
            Cn = "contosoPin",
            Syntax = AttributeSyntax.UnicodeString,
            IsSingleValued = false,
            RangeLower = 1,
            RangeUpper = 32,
            IsConfidential = true,
        };
        var classes = cards.Classes.Select(c => c.LdapName == "user" ? c with { MayContain = [.. c.MayContain, "contosoPin"] } : c);
        return new SchemaCatalog(cards.Attributes.Append(pin), classes);
    }
}
