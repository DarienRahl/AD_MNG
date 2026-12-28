using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Ldap;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantinePlannerTests
{
    private const string Note = "Wyłączone: konto nieaktywne";

    private readonly QuarantineBed _bed = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Company => _bed.Company;

    private static int Disabled(int uac = 0x200) => uac | (int)UserAccountControl.AccountDisable;

    private async Task<QuarantineAccount> ReadAsync(string dn) =>
        Assert.Single(await _bed.ReadAsync(_bed.Criteria with { Computers = true, IncludeDisabled = true }), a => a.DistinguishedName == dn);

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    private static string[] Codes(ObjectPlan plan, IssueSeverity severity) =>
        [.. Issues(plan).Where(i => i.Severity == severity).Select(i => i.Code)];

    private string Moved(string dn) => DistinguishedName.Parse(dn).WithParent(DistinguishedName.Parse(_bed.Quarantine)).ToString();

    [Fact]
    public async Task Plan_DisablesAndNotesInOneModify_ThenMoves_AndTheUndoRestoresEverything()
    {
        var dn = _bed.AddInactiveUser("Łukasz", "Żółty", attributes: new Dictionary<string, object?> { [Attr.Description] = "Pokój 12" });
        var empty = _bed.AddInactiveUser("Bez", "Opisu");
        var accounts = new[] { await ReadAsync(dn), await ReadAsync(empty) };

        var plan = await _bed.PlanAsync(_bed.Request(accounts));

        Assert.Equal([dn, empty], plan.Objects.Select(o => o.DistinguishedName));
        Assert.Equal(0, plan.ErrorCount);
        var first = plan.Objects[0];
        Assert.Equal([ChangeAction.Modify, ChangeAction.Move], first.Changes.Select(c => c.Action));
        var description = Assert.Single(first.Changes[0].Attributes, a => a.Attribute == Attr.Description);
        Assert.Equal(["Pokój 12"], description.OldValues);
        Assert.Equal(
            ["Pokój 12 | Wyłączone: konto nieaktywne [Sternik AD quarantine 2026-12-28; from OU=IT,OU=Pracownicy,OU=Firma]"],
            description.NewValues);
        Assert.Contains(first.Changes[0].Attributes, a => a.Attribute == Attr.UserAccountControl);
        Assert.Equal(_bed.Quarantine, first.Changes[1].TargetDn);
        Assert.True(ChangePlanRisk.NeedsTypedConfirmation(plan, 100));
        var script = new PowerShellExporter().Export(plan, plan.Server, _bed.Session.Schema);
        Assert.Contains("Move-ADObject", script, StringComparison.Ordinal);
        Assert.Contains("[Sternik AD quarantine 2026-12-28", script, StringComparison.Ordinal);

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(2, result.SucceededCount);
        var moved = Moved(dn);
        Assert.Equal(description.NewValues[0], _bed.Value(moved, Attr.Description));
        Assert.Equal($"{Disabled()}", _bed.Value(moved, Attr.UserAccountControl));
        Assert.Empty(await _bed.ReadAsync());

        var undo = await _bed.ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

        Assert.Equal(2, undo.SucceededCount);
        Assert.Equal("Pokój 12", _bed.Value(dn, Attr.Description));
        Assert.Equal("512", _bed.Value(dn, Attr.UserAccountControl));
        Assert.True(_bed.Session.Exists(empty));
        Assert.Empty(_bed.Session.GetValues(empty, Attr.Description));
    }

    [Fact]
    public async Task WithoutOrigin_AndAlreadyDisabled_OnlyTheNoteIsWritten()
    {
        var dn = _bed.AddInactiveUser("Wyłączony", "Wcześniej", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = Disabled(),
        });
        var account = await ReadAsync(dn);

        var plan = await _bed.PlanAsync(_bed.Request([account]) with { RecordOrigin = false });

        var step = Assert.Single(plan.Objects).Changes[0];
        var change = Assert.Single(step.Attributes);
        Assert.Equal(["Wyłączone: konto nieaktywne [Sternik AD quarantine 2026-12-28]"], change.NewValues);
    }

    [Fact]
    public async Task ANoteOfTheSameDate_IsNotWrittenAgain()
    {
        var dn = _bed.AddInactiveUser("Już", "Opisany", attributes: new Dictionary<string, object?>
        {
            [Attr.Description] = "x [Sternik AD quarantine 2026-12-28]",
        });

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)]));

        var item = Assert.Single(plan.Objects);
        Assert.Contains(QuarantineIssueCodes.QuarantineAlreadyNoted, Codes(item, IssueSeverity.Info));
        Assert.DoesNotContain(item.Changes.SelectMany(c => c.Attributes), a => a.Attribute == Attr.Description);
        Assert.Contains(item.Changes, c => c.Action == ChangeAction.Move);
    }

    [Fact]
    public async Task AProtectedAccount_IsDisabledAndNotedButNotMoved()
    {
        var dn = _bed.AddInactiveUser("Chroniony", "Obiekt");
        _bed.Protect(dn);
        var other = _bed.AddInactiveUser("Zwykły", "Obiekt");
        var reports = new List<int>();

        var plan = await _bed.Planner.PlanAsync(
            _bed.Session, _bed.Request([await ReadAsync(dn), await ReadAsync(other)]), null, new Recorder(reports), Ct);

        Assert.Equal([dn, other], plan.Objects.Select(o => o.DistinguishedName));
        var kept = plan.Objects[0];
        Assert.Equal([QuarantineIssueCodes.QuarantineStaysInPlace], Codes(kept, IssueSeverity.Warning));
        Assert.Equal([ChangeAction.Modify], kept.Changes.Select(c => c.Action));
        Assert.Equal([ChangeAction.Modify, ChangeAction.Move], plan.Objects[1].Changes.Select(c => c.Action));
        Assert.Equal(2, reports.Max());

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(2, result.SucceededCount);
        Assert.True(_bed.Session.Exists(dn));
        Assert.Equal($"{Disabled()}", _bed.Value(dn, Attr.UserAccountControl));
        Assert.Contains("[Sternik AD quarantine 2026-12-28", _bed.Value(dn, Attr.Description), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APrivilegedAccountGetsAWarning()
    {
        var dn = _bed.AddInactiveUser("Dawny", "Admin", attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)]));

        Assert.Contains(QuarantineIssueCodes.QuarantinePrivileged, Codes(Assert.Single(plan.Objects), IssueSeverity.Warning));
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task ATooLongResult_LeavesTheWholeObjectUnchanged()
    {
        var existing = new string('a', 950);
        var dn = _bed.AddInactiveUser("Długi", "Opis", attributes: new Dictionary<string, object?> { [Attr.Description] = existing });

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)]));

        var item = Assert.Single(plan.Objects);
        var issue = Assert.Single(Issues(item), i => i.Code == QuarantineIssueCodes.QuarantineNoteTooLong);
        Assert.Equal("1024", issue.Arguments[1]);
        Assert.Equal(0, plan.ExecutableCount);

        await _bed.ExecuteAsync(plan);

        Assert.Equal("512", _bed.Value(dn, Attr.UserAccountControl));
        Assert.Equal(existing, _bed.Value(dn, Attr.Description));
    }

    [Fact]
    public async Task MoreThanOneDescriptionValue_IsAnError()
    {
        var dn = _bed.AddInactiveUser("Dwa", "Opisy", attributes: new Dictionary<string, object?>
        {
            [Attr.Description] = new[] { "pierwszy", "drugi" },
        });

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)]));

        Assert.Contains(QuarantineIssueCodes.QuarantineDescriptionMultiValued, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Theory]
    [InlineData("dwa\nwiersze")]
    [InlineData("[Sternik AD quarantine 2020-01-01]")]
    public async Task AnInvalidNoteText_IsAnError(string text)
    {
        var dn = _bed.AddInactiveUser("Zły", "Tekst");

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)], text));

        Assert.Contains(QuarantineIssueCodes.QuarantineNoteTextInvalid, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task ADescriptionChangedAfterThePreview_IsAConflict_AndNothingIsMoved()
    {
        var dn = _bed.AddInactiveUser("Zmieniony", "Opis", attributes: new Dictionary<string, object?> { [Attr.Description] = "stary" });
        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)]));
        _bed.Session.SetValues(dn, Attr.Description, "nowy, wpisany przez kogoś innego");

        var result = await _bed.ExecuteAsync(plan);

        var item = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.Failed, item.Status);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, Assert.Single(item.Changes).ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("nowy, wpisany przez kogoś innego", _bed.Value(dn, Attr.Description));
        Assert.Equal("512", _bed.Value(dn, Attr.UserAccountControl));
        Assert.True(_bed.Session.Exists(dn));
        Assert.DoesNotContain(_bed.Session.Writes, o => o.Kind == FakeOperationKind.Move);
    }

    [Fact]
    public async Task AComputerIsQuarantinedTheSameWay()
    {
        var dn = _bed.AddInactiveComputer("WAW-STARY");

        var result = await _bed.ExecuteAsync(await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)])));

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal($"{(int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.AccountDisable)}",
            _bed.Value(Moved(dn), Attr.UserAccountControl));
    }

    [Theory]
    [InlineData("domain")]
    [InlineData("domainControllers")]
    [InlineData("user")]
    [InlineData("missing")]
    [InlineData("configuration")]
    public async Task AnInvalidTarget_BlocksEveryObject(string which)
    {
        var dn = _bed.AddInactiveUser("Zły", "Cel");
        var target = which switch
        {
            "domain" => _bed.Builder.DomainDn,
            "domainControllers" => _bed.Builder.DomainControllersDn,
            "user" => Company.JanKowalski,
            "missing" => $"OU=Nie ma,{_bed.Builder.DomainDn}",
            _ => $"CN=Configuration,{_bed.Builder.DomainDn}",
        };

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(dn)], target: target));

        Assert.Contains(QuarantineIssueCodes.QuarantineTargetInvalid, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task ANeverOfferedAccount_IsBlocked()
    {
        var dn = _bed.AddInactiveUser("Operator", "Własny");
        var account = await ReadAsync(dn);
        _bed.Session.Info = _bed.Session.Info with { BoundUserDn = dn };

        var plan = await _bed.PlanAsync(_bed.Request([account]));

        Assert.Contains(QuarantineIssueCodes.QuarantineNeverOffered, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task ADuplicateAccount_IsPlannedOnce_AndNoAccountsGiveAnEmptyPlan()
    {
        var dn = _bed.AddInactiveUser("Raz", "Tylko");
        var account = await ReadAsync(dn);

        Assert.Single((await _bed.PlanAsync(_bed.Request([account, account]))).Objects);
        Assert.Empty((await _bed.PlanAsync(_bed.Request([]))).Objects);
    }

    [Fact]
    public async Task TwoAccountsOfTheSameName_CollideInTheQuarantineOu()
    {
        var first = _bed.AddInactiveUser("Jan", "Sobowtór", parentDn: Company.ItOu);
        var second = _bed.AddInactiveUser("Jan", "Sobowtór", parentDn: Company.SalesOu, attributes: new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "jan.sobowtor2",
            [Attr.UserPrincipalName] = "jan.sobowtor2@contoso.test",
        });

        var plan = await _bed.PlanAsync(_bed.Request([await ReadAsync(first), await ReadAsync(second)]));

        Assert.Equal(0, plan.ExecutableCount);
        Assert.All(plan.Objects, o => Assert.Contains(IssueCodes.DuplicateInBatch, Codes(o, IssueSeverity.Error)));
    }

    [Fact]
    public void TheRequestAndTheOperation_PrintNoTextAndNoNames()
    {
        var request = _bed.Request([], "tajna notatka");
        var operation = new MarkQuarantineOperation("tajna notatka", new DateOnly(2026, 12, 28));

        Assert.DoesNotContain("tajna", request.ToString() + operation, StringComparison.Ordinal);
        Assert.DoesNotContain("Kwarantanna,", request.ToString(), StringComparison.Ordinal);
    }

    private sealed class Recorder(List<int> reports) : IProgress<int>
    {
        public void Report(int value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
