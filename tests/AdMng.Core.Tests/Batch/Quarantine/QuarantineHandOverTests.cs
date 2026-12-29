using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

/// <summary>The accounts handed over from the account review (<see cref="QuarantineCriteria.OnlyDistinguishedNames"/>).</summary>
public class QuarantineHandOverTests
{
    private readonly QuarantineBed _bed = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Company => _bed.Company;

    private static string[] Names(IEnumerable<QuarantineAccount> accounts) => [.. accounts.Select(a => a.Name).Order(StringComparer.Ordinal)];

    private QuarantineCriteria Only(params string[] names) => _bed.Criteria with { OnlyDistinguishedNames = names };

    private IReadOnlyList<string> CandidateFilters() =>
    [
        .. _bed.Session.Operations
            .Select(o => o.Search?.Filter)
            .Where(f => f?.Contains("lastLogonTimestamp<=", StringComparison.Ordinal) == true)
            .Select(f => f!),
    ];

    private static int Occurrences(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Fact]
    public async Task ListsOnlyTheHandedAccounts_AlsoWithACommaAndFilterCharacters()
    {
        var comma = _bed.AddInactiveUser("Kowalski,", "Jan");
        var brackets = _bed.AddInactiveUser("Żaneta", @"Ćwik (*) \ test");
        var plain = _bed.AddInactiveUser("Łukasz", "Źródło");
        _bed.AddInactiveUser("Nie", "Przekazany");
        Assert.Contains(@"CN=Kowalski\, Jan,", comma, StringComparison.Ordinal);
        _bed.Session.ClearOperations();

        var listed = await _bed.ReadAsync(Only(comma, brackets, plain));

        Assert.Equal([comma, plain, brackets], listed.Select(a => a.DistinguishedName).Order(StringComparer.Ordinal));
        var filter = Assert.Single(CandidateFilters());
        Assert.Contains(@"(distinguishedName=CN=Kowalski\5c, Jan,", filter, StringComparison.Ordinal);
        Assert.Contains(@"\28\2a\29", filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheUsualRulesStillApplyToTheHandedAccounts()
    {
        var old = _bed.AddInactiveUser("Stary", "Łoś");
        var active = _bed.AddInactiveUser("Aktywny", "Ćwik", logonDaysAgo: 89);
        var disabled = _bed.AddInactiveUser("Wyłączony", "Źle", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable),
        });
        var computer = _bed.AddInactiveComputer("WAW-STARY");
        var quarantined = _bed.AddInactiveUser("Już", "Przeniesiony", parentDn: _bed.Quarantine);
        _bed.Session.SetValues(_bed.Builder.AdministratorDn, Attr.WhenCreated, QuarantineBed.Now.AddDays(-800));
        string[] handed = [old, active, disabled, computer, quarantined, _bed.Builder.AdministratorDn, "CN=Nikt,CN=Users,DC=contoso,DC=test"];

        Assert.Equal(["Stary Łoś"], Names(await _bed.ReadAsync(Only(handed))));
        Assert.Equal(["Stary Łoś", "Wyłączony Źle"], Names(await _bed.ReadAsync(Only(handed) with { IncludeDisabled = true })));
        Assert.Equal(["Aktywny Ćwik", "Stary Łoś"], Names(await _bed.ReadAsync(Only(handed) with { InactiveDays = 89 })));
        Assert.Equal(["Stary Łoś", "WAW-STARY"], Names(await _bed.ReadAsync(Only(handed) with { Computers = true })));
    }

    [Fact]
    public async Task TheScopeAndTheBaseStillApply()
    {
        var outside = _bed.AddInactiveUser("Poza", "Zakresem", parentDn: Company.GroupsOu);
        var employee = _bed.AddInactiveUser("W", "Kadrach", parentDn: Company.EmployeesOu);
        var subOu = _bed.Builder.AddOu("Zespół", Company.EmployeesOu);
        var nested = _bed.AddInactiveUser("Po", "Niżej", parentDn: subOu);
        var names = Only(outside, employee, nested);

        Assert.Equal(["Po Niżej", "W Kadrach"], Names(await _bed.ReadAsync(names with { BaseDn = Company.EmployeesOu })));
        Assert.Equal(["W Kadrach"], Names(await _bed.ReadAsync(names with { BaseDn = Company.EmployeesOu, Scope = SearchScope.OneLevel })));
    }

    [Fact]
    public async Task ThePrivilegedAndProtectionChecksAreAsForTheWholeScope()
    {
        var admin = _bed.AddInactiveUser("Zagnieżdżony", "Admin");
        _bed.Builder.AddMembers(_bed.Builder.DomainAdminsDn, admin);
        var protectedUser = _bed.AddInactiveUser("Chroniony", "Obiekt");
        _bed.Protect(protectedUser);

        var listed = await _bed.ReadAsync(Only(admin, protectedUser));

        Assert.True(Assert.Single(listed, a => a.DistinguishedName == admin).IsPrivileged);
        Assert.Equal(QuarantineProtection.Protected, Assert.Single(listed, a => a.DistinguishedName == protectedUser).Protection);
    }

    [Fact]
    public async Task MoreNamesThanOneBatch_AreSearchedInBatches_EachNameOnce()
    {
        var handed = new List<string>();
        for (var i = 0; i < DistinguishedNameBatch.Size + 25; i++)
        {
            handed.Add(_bed.AddInactiveUser("Konto", $"Żółć{i:000}"));
        }

        // The same names again (also in another spelling) and names that cannot be searched change nothing.
        var asked = new List<string>([.. handed, handed[0].ToUpperInvariant(), handed[^1], string.Empty, "bez składni"]);
        _bed.Session.ClearOperations();
        var reports = new List<int>();
        var listed = new List<QuarantineAccount>();
        await foreach (var account in new QuarantineReader(_bed.Time).ReadAsync(
            _bed.Session, _bed.Criteria with { OnlyDistinguishedNames = asked }, new Recorder(reports), Ct))
        {
            listed.Add(account);
        }

        Assert.Equal(125, listed.Count);
        Assert.Equal(125, listed.Select(a => a.DistinguishedName).Distinct().Count());
        Assert.Equal([100, 125], reports);
        var filters = CandidateFilters();
        Assert.Equal(2, filters.Count);
        Assert.Equal(DistinguishedNameBatch.Size, Occurrences(filters[0], "(distinguishedName="));
        Assert.Equal(25, Occurrences(filters[1], "(distinguishedName="));
    }

    [Fact]
    public async Task AnEmptyListListsNothing()
    {
        _bed.AddInactiveUser("Stary", "Łoś");

        Assert.Empty(await _bed.ReadAsync(Only()));
    }

    [Fact]
    public async Task ItWritesNothing()
    {
        var dn = _bed.AddInactiveUser("Stary", "Łoś");
        _bed.Session.ClearOperations();

        await _bed.ReadAsync(Only(dn));

        Assert.Empty(_bed.Session.Writes);
    }

    [Fact]
    public async Task StopBetweenBatches_EndsTheReadWithCancellation()
    {
        var handed = new List<string>();
        for (var i = 0; i < DistinguishedNameBatch.Size + 1; i++)
        {
            handed.Add(_bed.AddInactiveUser("Konto", $"Nr{i:000}"));
        }

        using var stop = new CancellationTokenSource();
        var searches = 0;
        _bed.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("(distinguishedName=", StringComparison.Ordinal) == true && ++searches == 2)
            {
                stop.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new QuarantineReader(_bed.Time).ReadAsync(
                _bed.Session, _bed.Criteria with { OnlyDistinguishedNames = handed }, null, stop.Token))
            {
            }
        });

        Assert.Equal(2, searches);
    }

    [Fact]
    public void ToStringShowsTheNumberOfTheNamesOnly()
    {
        var criteria = Only("CN=Łukasz Źródło,OU=IT,DC=contoso,DC=test", "CN=Jan Kowalski,OU=IT,DC=contoso,DC=test");

        var text = criteria.ToString();

        Assert.Contains("OnlyDistinguishedNames = 2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Kowalski", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OnlyDistinguishedNames", _bed.Criteria.ToString(), StringComparison.Ordinal);
        Assert.Equal(criteria.OnlyDistinguishedNames, criteria.Normalized().OnlyDistinguishedNames);
    }

    private sealed class Recorder(List<int> reports) : IProgress<int>
    {
        public void Report(int value) => reports.Add(value);
    }
}
