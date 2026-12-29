using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineDeletePlannerTests
{
    private readonly QuarantineBed _bed = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Company => _bed.Company;

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    private static string[] Codes(ObjectPlan plan, IssueSeverity severity) =>
        [.. Issues(plan).Where(i => i.Severity == severity).Select(i => i.Code)];

    private async Task<QuarantineDeleteCandidate> ReadAsync(string dn) =>
        Assert.Single(await _bed.ReadQuarantinedAsync(), c => c.DistinguishedName == dn);

    [Fact]
    public async Task Plan_DeletesAccounts_WithTheSubtreeOnlyWhereThereAreChildren_InTheOrderAsked()
    {
        var user = _bed.AddQuarantinedUser("Łukasz", "Żółty");
        var computer = _bed.AddQuarantinedComputer("WAW-BITLOCKER");
        var key = _bed.AddRecoveryKey(computer);
        var other = _bed.AddRecoveryKey(computer);
        var plain = _bed.AddQuarantinedComputer("WAW-PUSTY");
        var candidates = new[] { await ReadAsync(computer), await ReadAsync(user), await ReadAsync(plain) };
        var reports = new List<int>();

        var plan = await _bed.DeletePlanner.PlanAsync(_bed.Session, _bed.DeleteRequest(candidates), null, new Recorder(reports), Ct);

        Assert.Equal([computer, user, plain], plan.Objects.Select(o => o.DistinguishedName));
        Assert.Equal("Usuwanie", plan.Title);
        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(3, reports.Max());
        Assert.All(plan.Objects, o => Assert.Equal(ChangeAction.Delete, Assert.Single(o.Changes).Action));
        Assert.Equal([true, false, false], plan.Objects.Select(o => o.Changes[0].DeleteSubtree));
        var warning = Assert.Single(Issues(plan.Objects[0]), i => i.Code == QuarantineIssueCodes.QuarantineDeletesChildren);
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Equal(["2"], warning.Arguments);
        Assert.Contains(IssueCodes.DeletesBitLockerRecovery, Codes(plan.Objects[0], IssueSeverity.Warning));
        Assert.DoesNotContain(QuarantineIssueCodes.QuarantineDeletesChildren, Codes(plan.Objects[2], IssueSeverity.Warning));

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(3, result.SucceededCount);
        Assert.All(new[] { user, computer, key, other, plain }, dn => Assert.False(_bed.Session.Exists(dn), dn));
        Assert.True(_bed.Session.Exists(_bed.Quarantine));
    }

    [Fact]
    public async Task AChildAddedAfterThePlan_StopsTheDelete_InsteadOfDeletingTheSubtree()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-PUSTY");
        var plan = await _bed.PlanDeleteAsync(_bed.DeleteRequest([await ReadAsync(computer)]));
        var key = _bed.AddRecoveryKey(computer);

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(0, result.SucceededCount);
        Assert.True(_bed.Session.Exists(computer));
        Assert.True(_bed.Session.Exists(key));
    }

    [Fact]
    public async Task AnAccountThatMayNotBeDeleted_GetsAnError_AndStays()
    {
        var recent = _bed.AddQuarantinedUser("Świeży", "Żuk", noteDaysAgo: 90);
        var privileged = _bed.AddQuarantinedUser("Dawny", "Admin", attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        var protectedUser = _bed.AddQuarantinedUser("Chroniony", "Obiekt");
        _bed.Protect(protectedUser);
        var used = _bed.AddQuarantinedUser("Wrócił", "Z Urlopu", attributes: new Dictionary<string, object?>
        {
            [Attr.LastLogonTimestamp] = QuarantineBed.Now.AddDays(-3),
        });
        var computer = _bed.AddQuarantinedComputer("WAW-KONTO");
        var child = _bed.Builder.AddUser("Konto", "Podrzędne", computer);
        _bed.Builder.SetDefaultDacls(child);
        var listed = await _bed.ReadQuarantinedAsync();
        var candidates = new[] { recent, privileged, protectedUser, used, computer }
            .Select(dn => listed.Single(c => c.DistinguishedName == dn)).ToList();

        var plan = await _bed.PlanDeleteAsync(_bed.DeleteRequest(candidates));

        Assert.All(plan.Objects, o => Assert.Contains(QuarantineIssueCodes.QuarantineNotDeletable, Codes(o, IssueSeverity.Error)));
        Assert.Equal(0, plan.ExecutableCount);
        Assert.DoesNotContain(plan.Objects.SelectMany(Issues), i => i.Code == QuarantineIssueCodes.QuarantineDeletesChildren);

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(0, result.SucceededCount);
        Assert.All(candidates, c => Assert.True(_bed.Session.Exists(c.DistinguishedName)));
        Assert.True(_bed.Session.Exists(child));
    }

    [Theory]
    [InlineData("enabled")]
    [InlineData("outside")]
    [InlineData("ownAccount")]
    [InlineData("noteDate")]
    public async Task APreparedCandidateThatBreaksARule_GetsAnError(string which)
    {
        var dn = _bed.AddQuarantinedUser("Zwykły", "Obiekt");
        var candidate = await ReadAsync(dn);
        switch (which)
        {
            case "enabled":
                candidate = candidate with
                {
                    Account = candidate.Account with { Control = UserAccountControl.NormalAccount },
                };
                break;
            case "outside":
                candidate = candidate with
                {
                    Account = candidate.Account with { DistinguishedName = Company.JanKowalski },
                };
                break;
            case "ownAccount":
                _bed.Session.Info = _bed.Session.Info with { BoundUserDn = dn };
                break;
            default:
                candidate = candidate with { NoteDate = candidate.NoteDate.AddDays(-30) };
                break;
        }

        var plan = await _bed.PlanDeleteAsync(_bed.DeleteRequest([candidate]));

        Assert.Contains(QuarantineIssueCodes.QuarantineNotDeletable, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Theory]
    [InlineData("domain")]
    [InlineData("domainControllers")]
    [InlineData("missing")]
    [InlineData("user")]
    public async Task AnInvalidOu_BlocksEveryAccount(string which)
    {
        var candidate = await ReadAsync(_bed.AddQuarantinedUser("Zły", "Cel"));
        var ou = which switch
        {
            "domain" => _bed.Builder.DomainDn,
            "domainControllers" => _bed.Builder.DomainControllersDn,
            "missing" => $"OU=Nie ma,{_bed.Builder.DomainDn}",
            _ => Company.JanKowalski,
        };

        var plan = await _bed.PlanDeleteAsync(_bed.DeleteRequest([candidate]) with { QuarantineContainerDn = ou });

        Assert.Contains(QuarantineIssueCodes.QuarantineTargetInvalid, Codes(Assert.Single(plan.Objects), IssueSeverity.Error));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task ADuplicateAccount_IsPlannedOnce_AndNoAccountsGiveAnEmptyPlan()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-BITLOCKER");
        _bed.AddRecoveryKey(computer);
        var candidate = await ReadAsync(computer);

        Assert.Single((await _bed.PlanDeleteAsync(_bed.DeleteRequest([candidate, candidate]))).Objects);
        Assert.Empty((await _bed.PlanDeleteAsync(_bed.DeleteRequest([]))).Objects);
    }

    [Fact]
    public async Task AccountsOfStageOne_AreDeletedAfterTheQuarantine()
    {
        var dn = _bed.AddInactiveUser("Nieaktywny", "Pracownik", attributes: new Dictionary<string, object?> { [Attr.Description] = "Pokój 7" });
        var account = Assert.Single(await _bed.ReadAsync());
        var quarantined = await _bed.ExecuteAsync(await _bed.PlanAsync(_bed.Request([account])));
        Assert.Equal(1, quarantined.SucceededCount);
        Assert.False(_bed.Session.Exists(dn));
        _bed.Time.Advance(TimeSpan.FromDays(91));

        var candidate = Assert.Single(await _bed.ReadQuarantinedAsync());

        Assert.Equal(new DateOnly(2026, 12, 28), candidate.NoteDate);
        Assert.Equal(QuarantineDeleteBlocks.None, QuarantineDeleteRules.BlocksOf(candidate));
        var request = _bed.DeleteRequest([candidate]) with { Today = new DateOnly(2027, 3, 29) };
        var result = await _bed.ExecuteAsync(await _bed.PlanDeleteAsync(request));

        Assert.Equal(1, result.SucceededCount);
        Assert.False(_bed.Session.Exists(candidate.DistinguishedName));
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
