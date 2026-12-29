using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.RareTabs;
using AdMng.Testing;

namespace AdMng.Core.Tests.RareTabs;

public class UnixAttributesTests : RareTabTestBase
{
    private static ValidationIssue Warning(ChangePlan plan, string code) =>
        Assert.Single(AllIssues(plan), i => i.Code == code && i.Severity == IssueSeverity.Warning);

    [Fact]
    public async Task FindByGid_ReturnsTheGroupsWithThatNumber()
    {
        var groups = await UnixGroupReader.FindByGidAsync(Session, 10000, Ct);

        var group = Assert.Single(groups);
        Assert.Equal("linux-użytkownicy", group.Name);
        Assert.Equal(Sample.UnixUsersGroup, group.DistinguishedName);
        Assert.Equal(10000, group.GidNumber);
        Assert.Empty(await UnixGroupReader.FindByGidAsync(Session, 4242, Ct));
        var search = Session.Operations.Last(o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Equal(10, search.SizeLimit);
        Assert.Equal("(&(objectCategory=group)(gidNumber=4242))", search.Filter);
    }

    [Fact]
    public async Task FindByGid_StopsAtTheSizeLimit()
    {
        for (var i = 0; i < 12; i++)
        {
            Builder.AddGroup($"GG_Sam_{i}", Sample.Ou, attributes: new Dictionary<string, object?> { [Attr.GidNumber] = 555 });
        }

        Assert.Equal(UnixGroupReader.MaxGroupsByGid, (await UnixGroupReader.FindByGidAsync(Session, 555, Ct)).Count);
    }

    [Fact]
    public async Task PickedGroup_HasItsGidOrNone()
    {
        Assert.Equal(10001, (await UnixGroupReader.ReadAsync(Session, Sample.UnixAdminsGroup, Ct))!.GidNumber);
        Assert.Null((await UnixGroupReader.ReadAsync(Session, Sample.GroupWithoutGid, Ct))!.GidNumber);
        Assert.Null(await UnixGroupReader.ReadAsync(Session, "CN=Brak," + Sample.Ou, Ct));
    }

    [Fact]
    public async Task MemberOf_ListsTheGroupsWithAGidByName()
    {
        var memberOf = (await ReadAsync(Sample.UnixUser, [Attr.MemberOf])).GetStrings(Attr.MemberOf);

        var groups = await UnixGroupReader.ReadWithGidAsync(Session, memberOf, Ct);

        Assert.Equal(3, memberOf.Count);
        Assert.Equal(["linux-administratorzy", "linux-użytkownicy"], groups.Select(g => g.Name));
        Assert.Equal([10001, 10000], groups.Select(g => g.GidNumber!.Value));
        Assert.Empty(await UnixGroupReader.ReadWithGidAsync(Session, [], Ct));
    }

    [Fact]
    public async Task MemberOf_IsReadInBatches()
    {
        var dns = new List<string>();
        for (var i = 0; i < DistinguishedNameBatch.Size + 5; i++)
        {
            dns.Add(Builder.AddGroup($"GG_Wiele_{i:000}", Sample.Ou, attributes: new Dictionary<string, object?> { [Attr.GidNumber] = 30000 + i }));
        }

        var before = Session.Operations.Count(o => o.Kind == FakeOperationKind.Search);

        var groups = await UnixGroupReader.ReadWithGidAsync(Session, dns, Ct);

        Assert.Equal(dns.Count, groups.Count);
        Assert.Equal(2, Session.Operations.Count(o => o.Kind == FakeOperationKind.Search) - before);
    }

    [Fact]
    public async Task Edit_IsWrittenAndRolledBack()
    {
        var result = await ApplyAsync(Sample.UnixUser,
            new SetValuesOperation(Attr.UidNumber, ["20100"]),
            new SetValuesOperation(Attr.GidNumber, ["10001"]),
            new SetValuesOperation(Attr.UnixHomeDirectory, []),
            new SetValuesOperation(Attr.LoginShell, ["/bin/zsh"]));

        Assert.Equal(["20100"], Values(Sample.UnixUser, Attr.UidNumber));
        Assert.Empty(Values(Sample.UnixUser, Attr.UnixHomeDirectory));
        Assert.Equal(["/bin/zsh"], Values(Sample.UnixUser, Attr.LoginShell));
        await RollbackAsync(result);
        Assert.Equal(["20001"], Values(Sample.UnixUser, Attr.UidNumber));
        Assert.Equal(["10000"], Values(Sample.UnixUser, Attr.GidNumber));
        Assert.Equal(["/home/jozef.zolkiewski"], Values(Sample.UnixUser, Attr.UnixHomeDirectory));
        Assert.Equal(["/bin/bash"], Values(Sample.UnixUser, Attr.LoginShell));
    }

    [Fact]
    public async Task NonAsciiHomeDirectory_IsAnError()
    {
        var plan = await PlanAsync(Sample.UnixUser, new SetValuesOperation(Attr.UnixHomeDirectory, ["/home/józef"]));

        Assert.Equal(IssueCodes.InvalidValue, Assert.Single(AllIssues(plan)).Code);
    }

    [Fact]
    public async Task UidUsedByAnotherAccount_IsAWarning()
    {
        var plan = await PlanAsync(Sample.UnixUser, new SetValuesOperation(Attr.UidNumber, ["20002"]));

        var warning = Warning(plan, IssueCodes.Duplicate);
        Assert.Equal(Attr.UidNumber, warning.Attribute);
        Assert.Contains(Sample.OtherUnixUser, warning.Message, StringComparison.Ordinal);
        Assert.False(plan.Objects[0].HasErrors);
        await ExecuteAsync(plan);
        Assert.Equal(["20002"], Values(Sample.UnixUser, Attr.UidNumber));
    }

    [Fact]
    public async Task UidOfAComputerCounts_AndTheOwnValueIsNoDuplicate()
    {
        Session.SetValues(Sample.CachedComputer, Attr.UidNumber, "7000");

        var plan = await PlanAsync(Sample.UnixUser, new SetValuesOperation(Attr.UidNumber, ["7000"]));

        Warning(plan, IssueCodes.Duplicate);

        // Unchanged values are not written, so nothing is checked.
        var unchanged = await PlanAsync(Sample.UnixUser, new SetValuesOperation(Attr.UidNumber, ["20001"]));
        Assert.DoesNotContain(AllIssues(unchanged), i => i.Code == IssueCodes.Duplicate);
    }

    [Fact]
    public async Task GidOfAGroup_IsCheckedAmongGroups_AUsersGidRepeats()
    {
        var group = await PlanAsync(Sample.GroupWithoutGid, new SetValuesOperation(Attr.GidNumber, ["10001"]));
        var user = await PlanAsync(Sample.OtherUnixUser, new SetValuesOperation(Attr.GidNumber, ["10001"]));

        Assert.Equal(Attr.GidNumber, Warning(group, IssueCodes.Duplicate).Attribute);
        Assert.Empty(AllIssues(user));
    }

    [Fact]
    public async Task SameNumberWrittenToSeveralObjects_IsAWarningInTheBatch()
    {
        var plan = await PlanAsync([Sample.UnixUser, Sample.OtherUnixUser, Sample.DialInUser], null, new SetAttributeOperation(Attr.UidNumber, "9000"));

        Assert.Equal(3, AllIssues(plan).Count(i => i.Code == IssueCodes.DuplicateInBatch && i.Severity == IssueSeverity.Warning));
        Assert.All(plan.Objects, o => Assert.False(o.HasErrors));

        // A user's primary gidNumber repeats by design.
        var gids = await PlanAsync([Sample.UnixUser, Sample.OtherUnixUser, Sample.DialInUser], null, new SetAttributeOperation(Attr.GidNumber, "10001"));
        Assert.Empty(AllIssues(gids));
    }

    [Fact]
    public async Task UniquenessCheckOff_SaysNothing()
    {
        var plan = await PlanAsync(
            [Sample.UnixUser], new PlanningOptions { CheckUniqueness = false }, new SetValuesOperation(Attr.UidNumber, ["20002"]));

        Assert.Empty(AllIssues(plan));
    }

    [Fact]
    public async Task CsvImport_WarnsAboutADuplicateUid()
    {
        var table = new CsvCodec().Read(new StringReader("login;uid\njozef.zolkiewski;20002\n"));
        var mapping = new CsvImportMapping
        {
            KeyColumn = "login",
            KeyAttribute = Attr.SamAccountName,
            Columns = new Dictionary<string, string> { ["uid"] = Attr.UidNumber },
        };

        var plan = await new CsvImportPlanner(Time).PlanAsync(Session, table, mapping, null, null, Ct);

        Warning(plan, IssueCodes.Duplicate);
        Assert.False(Assert.Single(plan.Objects).HasErrors);
    }
}
