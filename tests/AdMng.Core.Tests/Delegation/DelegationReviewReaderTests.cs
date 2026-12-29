using AdMng.Core.ActiveDirectory;
using AdMng.Core.Delegation;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Testing;

namespace AdMng.Core.Tests.Delegation;

/// <summary>The delegation review on the sample company (docs/dev/p6-delegation.md 4).</summary>
public class DelegationReviewReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly DelegationSample _sample;

    public DelegationReviewReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddDelegationSample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string DomainAdmins => $"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}";

    [Fact]
    public async Task Default_ListsTheDelegationsOfTheSubtree()
    {
        var review = await ReadAsync(_company.CompanyOu);

        Assert.Equal(
            Sorted(
            [
                "Firma | GG_Helpdesk | Delegation | allow 0x100 0A removable",
                "Firma | GG_Helpdesk | Delegation | allow 0x30 0A removable",
                "Firma | S-1-5-18 | Delegation | deny 0x20 00 removable",
                "IT | Jan Kowalski | Delegation | owner",
                "Grupy | S-1-1-0 | Delegation | allow 0x30 02 removable",
                "Sprzedaż | GG_Helpdesk | Delegation | allow 0x10 00 fixed",
                "Sprzedaż | GG_Helpdesk | Delegation | allow 0x4 40 fixed",
            ]),
            Render(review));
        Assert.Equal(7, review.ObjectsRead); // Firma, Pracownicy, IT, Księgowość, Sprzedaż, Komputery, Grupy
        Assert.Equal(0, review.ObjectsUnreadable);
        Assert.False(review.LimitReached);
        Assert.All(review.Entries, e => Assert.False(e.IsTier0));
        Assert.False(review.Entries.Single(e => e.TrusteeSid == "S-1-1-0").IsDomainTrustee);
    }

    [Fact]
    public async Task IncludeDefaults_KeepsEveryExplicitEntryWithItsClass()
    {
        var review = await ReadAsync(_company.CompanyOu, includeDefaults: true);

        var it = review.Entries.Where(e => e.ObjectDn == _company.ItOu).ToList();
        var protection = Assert.Single(it, e => e.Class == DelegationEntryClass.ManagedSetting);
        Assert.Equal([ManagedSetting.ProtectFromDeletion], protection.Settings);
        Assert.False(protection.Removable);
        Assert.Contains(it, e => e.Class == DelegationEntryClass.SchemaDefault && e.TrusteeSid == "S-1-5-32-548");
        Assert.Contains(it, e => e.Class == DelegationEntryClass.SchemaDefault && e.TrusteeSid == "S-1-5-11");
        Assert.All(it.Where(e => e.Class != DelegationEntryClass.Delegation), e => Assert.False(e.Removable));
        var parent = Assert.Single(review.Entries, e => e.ObjectDn == _company.EmployeesOu && e.Class == DelegationEntryClass.ManagedSetting);
        Assert.Equal([ManagedSetting.ProtectChildren], parent.Settings);

        // Inherited entries below the root are not listed (the copies on OU=Pracownicy).
        Assert.DoesNotContain(review.Entries, e => e.Class == DelegationEntryClass.InheritedFromAbove);
        Assert.DoesNotContain(review.Entries, e => e.Ace?.IsInherited == true);
    }

    [Fact]
    public async Task Root_ListsItsInheritedEntriesWithTheirSource()
    {
        var review = await ReadAsync(_company.EmployeesOu);

        var inherited = review.Entries.Where(e => e.ObjectDn == _company.EmployeesOu).ToList();
        Assert.Equal(2, inherited.Count);
        Assert.All(inherited, e =>
        {
            Assert.Equal(DelegationEntryClass.InheritedFromAbove, e.Class);
            Assert.Equal(_sample.HelpdeskSid, e.TrusteeSid);
            Assert.False(e.Removable);
            Assert.Equal(_company.CompanyOu, e.Source?.DistinguishedName);
        });

        // The inherited full control of Domain Admins (a default trustee) is left out.
        Assert.DoesNotContain(review.Entries, e => e.TrusteeSid == DomainAdmins);
    }

    [Fact]
    public async Task DomainRoot_HasProvisioningEntriesAndTier0Objects()
    {
        var review = await ReadAsync(_builder.DomainDn, includeDefaults: true);

        var users = review.Entries.Single(e => e.ObjectDn == _builder.UsersDn && e.Class == DelegationEntryClass.Provisioning);
        Assert.Equal("S-1-5-32-548", users.TrusteeSid);
        var controllers = Assert.Single(review.Entries, e => e.ObjectDn == _builder.DomainControllersDn && e.TrusteeSid == _sample.HelpdeskSid);
        Assert.True(controllers.IsTier0);
        Assert.True(controllers.Removable);
        Assert.All(review.Entries.Where(e => e.ObjectDn == _builder.DomainDn), e => Assert.True(e.IsTier0));

        // CN=System and what is in it have no descriptor in the fake.
        Assert.True(review.ObjectsUnreadable > 0);
    }

    [Fact]
    public async Task AllObjects_ReadsTheLeavesAndTheManagedMembershipEntry()
    {
        var review = await ReadAsync(_company.CompanyOu, allObjects: true, includeDefaults: true);

        var jan = Assert.Single(review.Entries, e => e.ObjectDn == _company.JanKowalski && e.TrusteeSid == _sample.HelpdeskSid);
        Assert.Equal(DelegationEntryClass.Delegation, jan.Class);
        Assert.True(jan.Removable);
        var manager = Assert.Single(review.Entries, e => e.ObjectDn == _company.GroupIt && e.TrusteeSid == _sample.JanSid);
        Assert.Equal(DelegationEntryClass.ManagedSetting, manager.Class);
        Assert.Equal([ManagedSetting.ManagerCanUpdateMembership], manager.Settings);

        // The users' own entries (SELF, the change password of Everyone) are the schema defaults.
        Assert.DoesNotContain(review.Entries, e => e.ObjectDn == _company.LukaszWisniewski && e.Class == DelegationEntryClass.Delegation);
        Assert.Equal(0, review.ObjectsUnreadable);
    }

    [Fact]
    public async Task GroupPolicyObject_ListsItsDelegation_ButDoesNotOfferToRemoveIt()
    {
        var gpo = _builder.AddGroupPolicy("Pulpit – ustawienia");
        _builder.SetSecurityDescriptor(
            gpo, DomainAdmins,
            new FakeAce(FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag, DirectoryAccessMask.WriteProperty, _sample.HelpdeskSid));

        var review = await ReadAsync(_builder.DomainDn);

        var row = Assert.Single(review.Entries, e => e.ObjectDn == gpo);
        Assert.Equal(DelegationEntryClass.Delegation, row.Class);
        Assert.Equal(ObjectKind.GroupPolicyContainer, row.ObjectKind);
        Assert.False(row.Removable); // the folder in SYSVOL would keep the right
    }

    [Fact]
    public async Task Names_AreResolvedForTheTrustees()
    {
        var review = await ReadAsync(_company.CompanyOu);

        Assert.Equal("GG_Helpdesk", review.Names[_sample.HelpdeskSid].Name);
        Assert.Equal("Jan Kowalski", review.Names[_sample.JanSid].Name);
        Assert.False(review.Names.ContainsKey("S-1-1-0"));
    }

    [Fact]
    public async Task Parts_ArriveAsTheObjectsAreRead_AndAddUpToTheWhole()
    {
        var whole = await ReadAsync(_company.CompanyOu, includeDefaults: true);

        var parts = await PartsAsync(Reader(pageSize: 2), Request(_company.CompanyOu, includeDefaults: true), Ct);

        Assert.True(parts.Count > 2);
        Assert.Equal([2, 4, 6, 7], parts.Select(p => p.ObjectsRead));
        Assert.Equal(Render(whole), Render(Combine(parts)));
    }

    [Fact]
    public async Task Stop_KeepsThePartsReadBefore()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var rows = new List<DelegationEntry>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var part in Reader(pageSize: 1).ReadAsync(Request(_company.CompanyOu), stop.Token))
            {
                rows.AddRange(part.Entries);
                await stop.CancelAsync();
            }
        });

        Assert.NotEmpty(rows);
        Assert.All(rows, e => Assert.Equal(_company.CompanyOu, e.ObjectDn));
    }

    [Fact]
    public async Task RowLimit_EndsTheReviewAndSaysSo()
    {
        var parts = await PartsAsync(Reader(pageSize: 2, rowLimit: 4), Request(_company.CompanyOu), Ct);

        var last = parts[^1];
        Assert.True(last.LimitReached);
        Assert.Equal(4, parts.Sum(p => p.Entries.Count));

        // Exactly as many rows as the limit: nothing is left out.
        var exact = await PartsAsync(Reader(pageSize: 2, rowLimit: 7), Request(_company.CompanyOu), Ct);
        Assert.False(exact[^1].LimitReached);
        Assert.Equal(7, exact.Sum(p => p.Entries.Count));
    }

    [Fact]
    public async Task UnreadableDescriptor_IsCounted()
    {
        Session.SetValues(_company.GroupsOu, Attr.NtSecurityDescriptor, new byte[] { 1, 2, 3 });

        var review = await ReadAsync(_company.CompanyOu);

        Assert.Equal(1, review.ObjectsUnreadable);
        Assert.DoesNotContain(review.Entries, e => e.ObjectDn == _company.GroupsOu);
    }

    [Fact]
    public async Task Review_ReadsOwnerAndDaclOnly_AndWritesNothing()
    {
        Session.ClearOperations();

        await ReadAsync(_company.CompanyOu, allObjects: true);

        Assert.Empty(Session.Writes);
        var search = Session.Operations.Select(o => o.Search).First(s => s?.Scope == SearchScope.Subtree && s.BaseDn == _company.CompanyOu)!;
        Assert.Equal(SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, search.SecurityDescriptorParts);
        Assert.Equal("(objectClass=*)", search.Filter);
    }

    [Fact]
    public void RootOutsideTheDomain_IsRefused()
    {
        var reader = Reader();

        Assert.Throws<ArgumentException>(() => reader.ReadAsync(Request($"CN=Configuration,{_builder.DomainDn}"), Ct));
        Assert.Throws<ArgumentException>(() => reader.ReadAsync(Request("OU=Obca,DC=fabrikam,DC=test"), Ct));
    }

    [Fact]
    public async Task MissingRoot_IsAnError()
    {
        var ex = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync($"OU=Brak,{_company.CompanyOu}"));

        Assert.Equal(DirectoryErrorKind.NoSuchObject, ex.Kind);
    }

    [Fact]
    public void Types_DoNotShowValues()
    {
        var entry = new DelegationEntry { ObjectDn = _company.ItOu, ObjectName = "IT", TrusteeSid = _sample.JanSid, Class = DelegationEntryClass.Delegation };

        Assert.DoesNotContain("IT", entry.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_company.ItOu, Request(_company.ItOu).ToString(), StringComparison.Ordinal);
    }

    private DelegationReviewReader Reader(int pageSize = DelegationReviewReader.DefaultPageSize, int rowLimit = DelegationReviewReader.DefaultRowLimit) =>
        new(Session, pageSize: pageSize, rowLimit: rowLimit);

    [Fact]
    public async Task ReadObjects_ReadsTheChangedObjectsAgain_ClassifiedAsInTheReview()
    {
        var all = await PartsAsync(Reader(), Request(_company.EmployeesOu), Ct);
        var types = all[0].ObjectTypes;

        // The root by its DN in another case and twice, an object below it, and one that is gone.
        var batch = await Reader().ReadObjectsAsync(
            Request(_company.EmployeesOu),
            [_company.ItOu, _company.EmployeesOu.ToUpperInvariant(), _company.EmployeesOu, "OU=Nie ma," + _company.EmployeesOu],
            types,
            Ct);

        Assert.Equal(2, batch.ObjectsRead);
        var expected = all.SelectMany(p => p.Entries)
            .Where(e => e.ObjectDn == _company.ItOu || e.ObjectDn == _company.EmployeesOu)
            .ToList();
        Assert.Equal(
            expected.Select(e => (e.ObjectDn, e.TrusteeSid, e.Class, e.Source?.DistinguishedName)).Order(),
            batch.Entries.Select(e => (e.ObjectDn, e.TrusteeSid, e.Class, e.Source?.DistinguishedName)).Order());

        // The root's inherited entries are listed with their source; an object below the root has none.
        Assert.Contains(batch.Entries, e => e.ObjectDn == _company.EmployeesOu && e.Class == DelegationEntryClass.InheritedFromAbove
            && e.Source?.DistinguishedName == _company.CompanyOu);
        Assert.Contains(batch.Entries, e => e.ObjectDn == _company.ItOu && e.IsOwner);
        Assert.Equal("GG_Helpdesk", batch.Names[_sample.HelpdeskSid].Name);
    }

    private static DelegationReviewRequest Request(string root, bool allObjects = false, bool includeDefaults = false) =>
        new() { RootDn = root, AllObjects = allObjects, IncludeDefaults = includeDefaults };

    private async Task<Review> ReadAsync(string root, bool allObjects = false, bool includeDefaults = false) =>
        Combine(await PartsAsync(Reader(), Request(root, allObjects, includeDefaults), Ct));

    private static async Task<List<DelegationReviewBatch>> PartsAsync(
        DelegationReviewReader reader, DelegationReviewRequest request, CancellationToken cancellationToken)
    {
        var parts = new List<DelegationReviewBatch>();
        await foreach (var part in reader.ReadAsync(request, cancellationToken))
        {
            parts.Add(part);
        }

        return parts;
    }

    private static Review Combine(IReadOnlyList<DelegationReviewBatch> parts)
    {
        var names = new Dictionary<string, ResolvedPrincipal>(StringComparer.OrdinalIgnoreCase);
        foreach (var (sid, principal) in parts.SelectMany(p => p.Names))
        {
            names[sid] = principal;
        }

        var last = parts[^1];
        return new Review([.. parts.SelectMany(p => p.Entries)], names, last.ObjectsRead, last.ObjectsUnreadable, last.LimitReached);
    }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> lines) => [.. lines.Order(StringComparer.Ordinal)];

    private static IReadOnlyList<string> Render(Review review) => Sorted(review.Entries.Select(e =>
    {
        var trustee = review.Names.TryGetValue(e.TrusteeSid, out var principal) ? principal.Name : e.TrusteeSid;
        var what = e.Ace is null
            ? "owner"
            : $"{(e.Qualifier == AceQualifier.Allow ? "allow" : "deny")} 0x{e.Ace.Mask:X} {e.Ace.Flags:X2} {(e.Removable ? "removable" : "fixed")}";
        return $"{e.ObjectName} | {trustee} | {e.Class} | {what}";
    }));

    private sealed record Review(
        IReadOnlyList<DelegationEntry> Entries,
        IReadOnlyDictionary<string, ResolvedPrincipal> Names,
        int ObjectsRead,
        int ObjectsUnreadable,
        bool LimitReached);
}
