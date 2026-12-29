using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineDeleteReaderTests
{
    private readonly QuarantineBed _bed = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Company => _bed.Company;

    private static string[] Names(IEnumerable<QuarantineDeleteCandidate> candidates) =>
        [.. candidates.Select(c => c.Account.Name).Order(StringComparer.Ordinal)];

    private static QuarantineDeleteCandidate Of(IEnumerable<QuarantineDeleteCandidate> candidates, string dn) =>
        Assert.Single(candidates, c => c.DistinguishedName == dn);

    [Fact]
    public async Task ListsDisabledNotedAccountsOfTheOu_WhateverTheAgeOfTheNote()
    {
        _bed.AddQuarantinedUser("Stary", "Łoś");
        _bed.AddQuarantinedUser("Świeży", "Żuk", noteDaysAgo: 1);
        var sub = _bed.Builder.AddOu("2026", _bed.Quarantine);
        _bed.AddQuarantinedUser("Pod", "Ou", parentDn: sub);
        _bed.AddQuarantinedComputer("WAW-STARY");
        _bed.AddQuarantinedUser("Włączony", "Ćwik", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)UserAccountControl.NormalAccount,
        });
        _bed.AddQuarantinedUser("Bez", "Notatki", attributes: new Dictionary<string, object?> { [Attr.Description] = "Pokój 12" });
        _bed.AddQuarantinedUser("Zła", "Notatka", attributes: new Dictionary<string, object?>
        {
            [Attr.Description] = "[Sternik AD quarantine wkrótce]",
        });
        _bed.AddQuarantinedUser("Poza", "Kwarantanną", parentDn: Company.ItOu);
        _bed.Builder.AddGroup("GG_Stare", _bed.Quarantine, attributes: new Dictionary<string, object?>
        {
            [Attr.Description] = QuarantineBed.NoteOf(120),
        });

        var listed = await _bed.ReadQuarantinedAsync();

        Assert.Equal(["Pod Ou", "Stary Łoś", "WAW-STARY", "Świeży Żuk"], Names(listed));
        Assert.All(listed, c => Assert.NotEqual(Guid.Empty, c.ObjectGuid));
        Assert.Equal(new DateOnly(2026, 12, 27), Of(listed, $"CN=Świeży Żuk,{_bed.Quarantine}").NoteDate);
        Assert.All(listed, c => Assert.Empty(c.Children));
    }

    [Fact]
    public async Task TheNewestNoteCounts()
    {
        _bed.AddQuarantinedUser("Dwie", "Notatki", attributes: new Dictionary<string, object?>
        {
            [Attr.Description] = $"Pokój 1 | {QuarantineBed.NoteOf(400)} | {QuarantineBed.NoteOf(10)}",
        });

        var candidate = Assert.Single(await _bed.ReadQuarantinedAsync());

        Assert.Equal(new DateOnly(2026, 12, 18), candidate.NoteDate);
    }

    [Fact]
    public async Task NeverOfferedAccountsAreNotListed()
    {
        _bed.AddQuarantinedUser("Krb", "Rodc", attributes: new Dictionary<string, object?> { [Attr.SamAccountName] = "krbtgt_12345" });
        _bed.AddQuarantinedUser("Krytyczny", "Obiekt", attributes: new Dictionary<string, object?> { [Attr.IsCriticalSystemObject] = true });
        _bed.AddQuarantinedUser("Wbudowany", "Gość", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = $"{_bed.Builder.DomainSid}-{WellKnownRids.Guest}",
        });
        _bed.AddQuarantinedUser("Zaufanie", "Domen", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.InterdomainTrustAccount | UserAccountControl.AccountDisable),
        });
        var own = _bed.AddQuarantinedUser("Operator", "Własny");
        _bed.Session.Info = _bed.Session.Info with { BoundUserDn = own };
        _bed.AddQuarantinedComputer("WAW-RODC", attributes: new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.WorkstationTrustAccount
                | UserAccountControl.PartialSecretsAccount | UserAccountControl.AccountDisable),
        });
        _bed.AddQuarantinedComputer("AZUREADSSOACC");
        _bed.AddQuarantinedComputer("WAW-GMSA", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "computer", ObjectClasses.GroupManagedServiceAccount },
        });
        _bed.AddQuarantinedComputer("WAW-DC", attributes: new Dictionary<string, object?>
        {
            [Attr.PrimaryGroupId] = WellKnownRids.DomainControllers,
        });

        Assert.Empty(await _bed.ReadQuarantinedAsync());
    }

    [Fact]
    public async Task PrivilegeAndProtectionAreReadPerAccount()
    {
        var plain = _bed.AddQuarantinedUser("Zwykły", "Obiekt");
        var counted = _bed.AddQuarantinedUser("Dawny", "Admin", attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        var member = _bed.AddQuarantinedUser("Członek", "Adminów");
        _bed.Builder.AddMembers(_bed.Builder.DomainAdminsDn, member);
        var protectedUser = _bed.AddQuarantinedUser("Chroniony", "Obiekt");
        _bed.Protect(protectedUser);
        var unreadable = _bed.AddQuarantinedUser("Nieczytelny", "Obiekt");
        _bed.Session.SetValues(unreadable, Attr.NtSecurityDescriptor);

        var listed = await _bed.ReadQuarantinedAsync();

        Assert.False(Of(listed, plain).Account.IsPrivileged);
        Assert.Equal(QuarantineProtection.NotProtected, Of(listed, plain).Account.Protection);
        Assert.True(Of(listed, counted).Account.IsPrivileged);
        Assert.True(Of(listed, member).Account.IsPrivileged);
        Assert.Equal(QuarantineProtection.Protected, Of(listed, protectedUser).Account.Protection);
        Assert.Equal(QuarantineProtection.Unreadable, Of(listed, unreadable).Account.Protection);
    }

    [Fact]
    public async Task ChildObjects_OnEveryLevel_WithKindAndProtection()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-BITLOCKER");
        var key = _bed.AddRecoveryKey(computer);
        var container = _bed.Builder.AddContainer("Dodatki", computer);
        _bed.Builder.SetDefaultDacls(container);
        var deeper = _bed.AddRecoveryKey(container);
        var protectedKey = _bed.AddRecoveryKey(computer);
        _bed.Protect(protectedKey);
        var other = _bed.AddQuarantinedComputer("WAW-KONTO");
        var account = _bed.Builder.AddUser("Konto", "Podrzędne", other);
        _bed.Builder.SetDefaultDacls(account);
        var third = _bed.AddQuarantinedComputer("WAW-NIECZYTELNE");
        var hidden = _bed.AddRecoveryKey(third);
        _bed.Session.SetValues(hidden, Attr.NtSecurityDescriptor);

        var listed = await _bed.ReadQuarantinedAsync();

        var first = Of(listed, computer);
        Assert.Equal(
            new[] { key, container, deeper, protectedKey }.Order(StringComparer.Ordinal),
            first.Children.Select(c => c.DistinguishedName).Order(StringComparer.Ordinal));
        Assert.Equal(QuarantineProtection.Protected, first.Children.Single(c => c.DistinguishedName == protectedKey).Protection);
        Assert.Equal(ObjectKind.BitLockerRecovery, first.Children.Single(c => c.DistinguishedName == key).Kind);
        Assert.Equal(ObjectKind.Container, first.Children.Single(c => c.DistinguishedName == container).Kind);
        Assert.Equal(ObjectKind.User, Assert.Single(Of(listed, other).Children).Kind);
        Assert.Equal(QuarantineProtection.Unreadable, Assert.Single(Of(listed, third).Children).Protection);
    }

    [Fact]
    public async Task NoSearchEverAsksForAnAttributeOfARecoveryKey()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-BITLOCKER");
        _bed.AddRecoveryKey(computer);
        _bed.Session.ClearOperations();

        var listed = await _bed.ReadQuarantinedAsync();
        await new QuarantineReader(_bed.Time).ReadQuarantinedByDnAsync(_bed.Session, [computer], _bed.DeleteCriteria, Ct);

        Assert.Single(listed);
        var asked = _bed.Session.Operations.SelectMany(o => o.Attributes ?? []).ToList();
        Assert.DoesNotContain(asked, a => a.StartsWith("msFVE", StringComparison.OrdinalIgnoreCase) || a == "*");
        var children = _bed.Session.Operations.Where(o => o.Search?.Filter == "(objectClass=*)" && o.Search.Scope == SearchScope.Subtree).ToList();
        Assert.NotEmpty(children);
        Assert.All(children, o => Assert.Equal([Attr.ObjectClass], o.Search!.Attributes));
    }

    [Fact]
    public async Task TheSearchAsksForDisabledUsersAndComputersWithTheMarker()
    {
        _bed.Session.ClearOperations();

        await _bed.ReadQuarantinedAsync();

        var search = Assert.Single(_bed.Session.Operations,
            o => o.Search?.Filter.Contains("description=", StringComparison.Ordinal) == true).Search!;
        Assert.Equal(_bed.Quarantine, search.BaseDn);
        Assert.Equal(SearchScope.Subtree, search.Scope);
        Assert.Contains("(sAMAccountType=805306368)", search.Filter, StringComparison.Ordinal);
        Assert.Contains("(sAMAccountType=805306369)", search.Filter, StringComparison.Ordinal);
        Assert.Contains("(userAccountControl:1.2.840.113556.1.4.803:=2)", search.Filter, StringComparison.Ordinal);
        Assert.Contains("(description=*[Sternik AD quarantine *)", search.Filter, StringComparison.Ordinal);
        Assert.DoesNotContain(_bed.Session.Operations, o => o.Search?.Filter == "(objectClass=*)" && o.Search.Scope == SearchScope.Subtree);
    }

    [Fact]
    public async Task MoreAccountsThanOneBatch_AreAllReturned_AndCounted()
    {
        for (var i = 0; i < QuarantineReader.ProtectionBatchSize + 5; i++)
        {
            _bed.AddQuarantinedUser("Konto", $"Nr{i.ToString("000", CultureInfo.InvariantCulture)}");
        }

        var reports = new List<int>();
        var count = 0;
        await foreach (var _ in new QuarantineReader(_bed.Time)
            .ReadQuarantinedAsync(_bed.Session, _bed.DeleteCriteria with { PageSize = 7 }, new Recorder(reports), Ct))
        {
            count++;
        }

        Assert.Equal(105, count);
        Assert.Equal([100, 105], reports);
    }

    [Fact]
    public async Task Stop_EndsTheReadWithCancellation()
    {
        _bed.AddQuarantinedUser("Pierwszy", "Użytkownik");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new QuarantineReader(_bed.Time)
                .ReadQuarantinedAsync(_bed.Session, _bed.DeleteCriteria, null, stop.Token))
            {
            }
        });
    }

    [Theory]
    [InlineData("domain")]
    [InlineData("domainControllers")]
    [InlineData("otherDomain")]
    [InlineData("nonsense")]
    public async Task AnOuThatCannotBeAQuarantine_IsRefusedBeforeAnySearch(string which)
    {
        var dn = which switch
        {
            "domain" => _bed.Builder.DomainDn,
            "domainControllers" => _bed.Builder.DomainControllersDn,
            "otherDomain" => "OU=Kwarantanna,DC=other,DC=test",
            _ => "nonsense",
        };
        var reader = new QuarantineReader(_bed.Time);
        var criteria = new QuarantineDeleteCriteria { QuarantineContainerDn = dn };
        _bed.Session.ClearOperations();

        Assert.Throws<ArgumentException>(() => reader.ReadQuarantinedAsync(_bed.Session, criteria, null, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadQuarantinedByDnAsync(_bed.Session, ["CN=x"], criteria, Ct));
        Assert.Empty(_bed.Session.Operations);
    }

    [Fact]
    public async Task ReadByDn_ReadsTheSameAccountsAgain_AlignedWithTheNames()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-BITLOCKER");
        var key = _bed.AddRecoveryKey(computer);
        var same = _bed.AddQuarantinedUser("Ta", "Sama");
        var enabled = _bed.AddQuarantinedUser("Włączony", "Znowu");
        var cleared = _bed.AddQuarantinedUser("Bez", "Notatki");
        var moved = _bed.AddQuarantinedUser("Prze", "Niesiony");
        var gone = _bed.AddQuarantinedUser("Usu", "Nięty");
        _bed.Session.SetValues(enabled, Attr.UserAccountControl, "512");
        _bed.Session.SetValues(cleared, Attr.Description);
        await _bed.Session.MoveAsync(moved, Company.SalesOu, null, Ct);
        await _bed.Session.DeleteAsync(gone, false, Ct);

        var fresh = await new QuarantineReader(_bed.Time).ReadQuarantinedByDnAsync(
            _bed.Session, [computer, same, enabled, cleared, moved, gone], _bed.DeleteCriteria, Ct);

        Assert.Equal(6, fresh.Count);
        Assert.Equal(computer, fresh[0]!.DistinguishedName);
        Assert.Equal(key, Assert.Single(fresh[0]!.Children).DistinguishedName);
        Assert.Equal(QuarantineProtection.NotProtected, fresh[0]!.Children[0].Protection);
        Assert.Equal(same, fresh[1]!.DistinguishedName);
        Assert.All(fresh.Skip(2), Assert.Null);
    }

    [Fact]
    public async Task ReadByDn_AnotherObjectAtTheSameName_HasAnotherGuid()
    {
        var dn = _bed.AddQuarantinedUser("Raz", "Dwa");
        var listed = Assert.Single(await _bed.ReadQuarantinedAsync());
        await _bed.Session.DeleteAsync(dn, false, Ct);
        _bed.AddQuarantinedUser("Raz", "Dwa");

        var fresh = Assert.Single(await new QuarantineReader(_bed.Time)
            .ReadQuarantinedByDnAsync(_bed.Session, [dn], _bed.DeleteCriteria, Ct));

        Assert.NotEqual(listed.ObjectGuid, fresh!.ObjectGuid);
        Assert.True(QuarantineDeleteRules.HasChanged(listed, fresh));
    }

    [Fact]
    public async Task NothingOfTheCandidatesIsPrinted()
    {
        var computer = _bed.AddQuarantinedComputer("WAW-TAJNY");
        _bed.AddRecoveryKey(computer);
        var candidate = Assert.Single(await _bed.ReadQuarantinedAsync());

        var text = string.Join(" ", candidate, candidate.Children[0], _bed.DeleteCriteria, _bed.DeleteRequest([candidate]), candidate.Account);

        Assert.DoesNotContain("TAJNY", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Kwarantanna", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("111111", text, StringComparison.Ordinal);
        Assert.Contains("BitLockerRecovery: 1", text, StringComparison.Ordinal);
    }

    private sealed class Recorder(List<int> reports) : IProgress<int>
    {
        public void Report(int value) => reports.Add(value);
    }
}
