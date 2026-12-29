using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineReaderTests
{
    private readonly QuarantineBed _bed = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Company => _bed.Company;

    private static string[] Names(IEnumerable<QuarantineAccount> accounts) => [.. accounts.Select(a => a.Name).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task ListsInactiveAndNeverLoggedOnAccounts_ButNoOthers()
    {
        _bed.AddInactiveUser("Stary", "Łoś", logonDaysAgo: 90);
        _bed.AddInactiveUser("Nigdy", "Żaden", logonDaysAgo: null);
        _bed.AddInactiveUser("Aktywny", "Ćwik", logonDaysAgo: 89);
        _bed.AddInactiveUser("Świeży", "Nowak", logonDaysAgo: null, attributes: new Dictionary<string, object?>
        {
            [Attr.WhenCreated] = QuarantineBed.Now.AddDays(-30),
        });
        _bed.AddInactiveUser("Wyłączony", "Źle", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable),
        });
        _bed.AddInactiveComputer("WAW-STARY");

        var users = await _bed.ReadAsync();

        Assert.Equal(["Nigdy Żaden", "Stary Łoś"], Names(users));
        Assert.All(users, a => Assert.Equal(ObjectKind.User, a.Kind));

        var all = await _bed.ReadAsync(_bed.Criteria with { Computers = true, IncludeDisabled = true });
        Assert.Equal(["Nigdy Żaden", "Stary Łoś", "WAW-STARY", "Wyłączony Źle"], Names(all));

        var computers = await _bed.ReadAsync(_bed.Criteria with { Users = false, Computers = true });
        Assert.Equal(["WAW-STARY"], Names(computers));
    }

    [Fact]
    public async Task AShorterPeriodThanTheMinimumIsRaised()
    {
        _bed.AddInactiveUser("Krótko", "Tu", logonDaysAgo: 20);

        Assert.Empty(await _bed.ReadAsync(_bed.Criteria with { InactiveDays = 1 }));
        Assert.Equal(30, (_bed.Criteria with { InactiveDays = 1 }).Normalized().InactiveDays);
    }

    [Fact]
    public async Task TheScope_AContainerWithOrWithoutTheOnesBelow_AndNeverTheQuarantineOu()
    {
        _bed.AddInactiveUser("W", "Kadrach", parentDn: Company.EmployeesOu);
        _bed.AddInactiveUser("W", "Dziale", parentDn: Company.ItOu);
        _bed.AddInactiveUser("Już", "Przeniesiony", parentDn: _bed.Quarantine);

        var subtree = await _bed.ReadAsync(_bed.Criteria with { BaseDn = Company.CompanyOu });
        var oneLevel = await _bed.ReadAsync(_bed.Criteria with { BaseDn = Company.EmployeesOu, Scope = SearchScope.OneLevel });
        var everything = await _bed.ReadAsync(_bed.Criteria with { QuarantineContainerDn = null });

        Assert.Equal(["W Dziale", "W Kadrach"], Names(subtree));
        Assert.Equal(["W Kadrach"], Names(oneLevel));
        Assert.Contains("Już Przeniesiony", Names(everything));
    }

    [Fact]
    public async Task NeverOfferedAccountsAreNotListed()
    {
        var old = new Dictionary<string, object?>
        {
            [Attr.WhenCreated] = QuarantineBed.Now.AddDays(-800),
            [Attr.PwdLastSet] = QuarantineBed.Now.AddDays(-500),
        };
        var session = _bed.Session;
        foreach (var dn in new[] { _bed.Builder.AdministratorDn, _bed.Builder.GuestDn, _bed.Builder.KrbtgtDn, _bed.Builder.DomainControllerDn })
        {
            foreach (var (attribute, value) in old)
            {
                session.SetValues(dn, attribute, value!);
            }
        }

        _bed.AddInactiveUser("Krb", "Rodc", attributes: new Dictionary<string, object?> { [Attr.SamAccountName] = "krbtgt_12345" });
        _bed.AddInactiveUser("Krytyczny", "Obiekt", attributes: new Dictionary<string, object?> { [Attr.IsCriticalSystemObject] = true });
        var own = _bed.AddInactiveUser("Operator", "Własny");
        session.Info = session.Info with { BoundUserDn = own };
        _bed.AddInactiveComputer("WAW-RODC", new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.PartialSecretsAccount),
        });
        _bed.AddInactiveComputer("AZUREADSSOACC", new Dictionary<string, object?>
        {
            [Attr.ServicePrincipalName] = new[] { "HOST/aadg.windows.net.nsatc.net", "HOST/autologon.microsoftazuread-sso.com" },
        });
        _bed.AddInactiveComputer("WAW-GMSA", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "computer", ObjectClasses.GroupManagedServiceAccount },
        });

        var listed = await _bed.ReadAsync(_bed.Criteria with { Computers = true, IncludeDisabled = true });

        Assert.Empty(listed);
    }

    [Fact]
    public async Task PrivilegedAccounts_NestedMember_PrimaryGroup_AndAdminCount()
    {
        var member = _bed.AddInactiveUser("Zagnieżdżony", "Admin");
        var group = _bed.Builder.AddGroup("GG_Admini", Company.GroupsOu, members: [member]);
        _bed.Builder.AddMembers(_bed.Builder.DomainAdminsDn, group);
        var byPrimary = _bed.AddInactiveUser("Grupa", "Podstawowa", attributes: new Dictionary<string, object?>
        {
            [Attr.PrimaryGroupId] = WellKnownRids.DomainAdmins,
        });
        var nestedPrimary = _bed.Builder.AddGroup("GG_Operatorzy", Company.GroupsOu);
        _bed.Builder.AddMembers(_bed.Builder.DomainAdminsDn, nestedPrimary);
        var rid = AdConvert.GetRid(_bed.Session.Snapshot(nestedPrimary)!.ObjectSid)!.Value;
        var byNestedPrimary = _bed.AddInactiveUser("Druga", "Podstawowa", attributes: new Dictionary<string, object?>
        {
            [Attr.PrimaryGroupId] = rid,
        });
        var counted = _bed.AddInactiveUser("Dawny", "Admin", attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        var ordinary = _bed.AddInactiveUser("Zwykły", "Pracownik");

        var listed = await _bed.ReadAsync();

        QuarantineAccount Of(string dn) => Assert.Single(listed, a => a.DistinguishedName == dn);
        Assert.All(new[] { member, byPrimary, byNestedPrimary, counted }, dn => Assert.True(Of(dn).IsPrivileged, Of(dn).Name));
        Assert.False(Of(ordinary).IsPrivileged);
    }

    [Fact]
    public async Task ProtectionFromDeletion_IsReadPerAccount()
    {
        var plain = _bed.AddInactiveUser("Zwykły", "Obiekt");
        var protectedUser = _bed.AddInactiveUser("Chroniony", "Obiekt");
        _bed.Protect(protectedUser);
        var unreadable = _bed.AddInactiveUser("Nieczytelny", "Obiekt");
        _bed.Session.SetValues(unreadable, Attr.NtSecurityDescriptor);

        var listed = await _bed.ReadAsync();

        QuarantineAccount Of(string dn) => Assert.Single(listed, a => a.DistinguishedName == dn);
        Assert.Equal(QuarantineProtection.NotProtected, Of(plain).Protection);
        Assert.Equal(QuarantineProtection.Protected, Of(protectedUser).Protection);
        Assert.Equal(QuarantineProtection.Unreadable, Of(unreadable).Protection);
    }

    [Fact]
    public async Task MoreAccountsThanOneBatch_AreAllReturned_AndCounted()
    {
        for (var i = 0; i < QuarantineReader.ProtectionBatchSize + 5; i++)
        {
            _bed.AddInactiveUser("Konto", $"Nr{i:000}");
        }

        var reports = new List<int>();
        var count = 0;
        await foreach (var _ in new QuarantineReader(_bed.Time)
            .ReadAsync(_bed.Session, _bed.Criteria, new Recorder(reports), Ct))
        {
            count++;
        }

        Assert.Equal(105, count);
        Assert.Equal([100, 105], reports);
    }

    [Fact]
    public async Task Stop_EndsTheReadWithCancellation()
    {
        _bed.AddInactiveUser("Pierwszy", "Użytkownik");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new QuarantineReader(_bed.Time).ReadAsync(_bed.Session, _bed.Criteria, null, stop.Token))
            {
            }
        });
    }

    [Fact]
    public void WrongCriteria_AreRefusedBeforeAnySearch()
    {
        var reader = new QuarantineReader(_bed.Time);
        _bed.Session.ClearOperations();

        Assert.Throws<ArgumentException>(() => reader.ReadAsync(_bed.Session, _bed.Criteria with { Users = false }, null, Ct));
        Assert.Throws<ArgumentException>(() => reader.ReadAsync(_bed.Session, _bed.Criteria with { Scope = SearchScope.Base }, null, Ct));
        Assert.Throws<ArgumentException>(() => reader.ReadAsync(_bed.Session, _bed.Criteria with { BaseDn = "DC=other,DC=test" }, null, Ct));
        Assert.Empty(_bed.Session.Operations);
    }

    [Fact]
    public async Task Filter_AsksForTheTypesTheRuleAndEnabledAccounts()
    {
        _bed.Session.ClearOperations();

        await _bed.ReadAsync(_bed.Criteria with { Computers = true, InactiveDays = 90 });

        var filter = Assert.Single(_bed.Session.Operations,
            o => o.Search?.Filter.Contains("lastLogonTimestamp<=", StringComparison.Ordinal) == true).Search!.Filter;
        Assert.Contains("(sAMAccountType=805306368)", filter, StringComparison.Ordinal);
        Assert.Contains("(sAMAccountType=805306369)", filter, StringComparison.Ordinal);
        Assert.Contains("(!(lastLogonTimestamp=*))", filter, StringComparison.Ordinal);
        Assert.Contains("(whenCreated<=20260929120000.0Z)", filter, StringComparison.Ordinal);
        Assert.Contains("(!(userAccountControl:1.2.840.113556.1.4.803:=2))", filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadByDn_ReadsAgainOrReturnsNull()
    {
        var active = _bed.AddInactiveUser("Wrócił", "Z Urlopu");
        var privileged = _bed.AddInactiveUser("Nowy", "Admin");
        var moved = _bed.AddInactiveUser("Prze", "Niesiony");
        var gone = _bed.AddInactiveUser("Usu", "Nięty");
        var listed = await _bed.ReadAsync();
        var byDn = listed.ToDictionary(a => a.DistinguishedName);

        _bed.Session.SetValues(active, Attr.LastLogonTimestamp, AdConvert.ToFileTime(QuarantineBed.Now).ToString(System.Globalization.CultureInfo.InvariantCulture));
        _bed.Builder.AddMembers(_bed.Builder.DomainAdminsDn, privileged);
        await _bed.Session.MoveAsync(moved, Company.SalesOu, null, Ct);
        await _bed.Session.DeleteAsync(gone, false, Ct);

        var fresh = await new QuarantineReader(_bed.Time).ReadByDnAsync(
            _bed.Session, [active, privileged, moved, gone, Company.GroupIt], _bed.Criteria, Ct);

        var options = new QuarantineRuleOptions();
        Assert.Equal(QuarantineChange.NewerLogon, QuarantineRules.Compare(byDn[active], fresh[0], options));
        Assert.Equal(QuarantineChange.NewReason, QuarantineRules.Compare(byDn[privileged], fresh[1], options));
        Assert.True(fresh[1]!.IsPrivileged);
        Assert.Null(fresh[2]);
        Assert.Null(fresh[3]);
        Assert.Null(fresh[4]);
    }

    [Fact]
    public async Task ReadByDn_AnObjectInTheQuarantineOuOrNeverOfferedIsGone()
    {
        var dn = _bed.AddInactiveUser("Już", "Tam", parentDn: _bed.Quarantine);

        var fresh = await new QuarantineReader(_bed.Time).ReadByDnAsync(
            _bed.Session, [dn, _bed.Builder.AdministratorDn], _bed.Criteria, Ct);

        Assert.Equal([null, null], fresh);
    }

    private sealed class Recorder(List<int> reports) : IProgress<int>
    {
        public void Report(int value) => reports.Add(value);
    }
}
