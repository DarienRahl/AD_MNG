using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.MailAddresses;

public sealed class MailAddressReaderTests
{
    private const ExtractionObjectTypes All = ExtractionObjectTypes.Users | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    private readonly MailTestBed _bed = new();

    private SampleCompany Company => _bed.Company;

    private async Task<List<MailRecipient>> ReadAsync(ExtractionSource source, ExtractionObjectTypes types = All) =>
        await MailAddressReader.ReadAsync(_bed.Session, source, types, MailTestBed.Ct).ToListAsync(MailTestBed.Ct);

    [Fact]
    public async Task AnOu_GivesItsRecipientsWithSubOusAndDisabledAccounts()
    {
        var contact = _bed.Builder.AddContact("Ewa", "Zielińska", Company.SalesOu);

        var recipients = await ReadAsync(new ExtractionSource.Query(Company.CompanyOu, SearchScope.Subtree));

        Assert.Equal(8 + 4 + 1, recipients.Count);
        Assert.Contains(recipients, r => r.DistinguishedName == Company.ZbigniewKazmierczak);
        Assert.Contains(recipients, r => r.DistinguishedName == contact && r.Kind == ObjectKind.Contact);
        Assert.Contains(recipients, r => r.DistinguishedName == Company.GroupIt && r.Kind == ObjectKind.Group);
        Assert.DoesNotContain(recipients, r => r.Kind == ObjectKind.Computer);
    }

    [Fact]
    public async Task OneLevel_AndTypesNarrowTheRead()
    {
        var oneLevel = await ReadAsync(new ExtractionSource.Query(Company.CompanyOu, SearchScope.OneLevel));
        var groups = await ReadAsync(new ExtractionSource.Query(Company.CompanyOu, SearchScope.Subtree), ExtractionObjectTypes.Groups);

        Assert.Empty(oneLevel);
        Assert.Equal(4, groups.Count);
        Assert.All(groups, g => Assert.Equal(ObjectKind.Group, g.Kind));
    }

    [Fact]
    public async Task AGroup_GivesItsMembers()
    {
        var recipients = await ReadAsync(new ExtractionSource.GroupMembers(Company.GroupAll), ExtractionObjectTypes.Users);

        Assert.Equal(8, recipients.Count);
    }

    [Fact]
    public async Task ASelection_KeepsItsOrderAndLeavesOutOtherKinds()
    {
        var recipients = await ReadAsync(new ExtractionSource.Objects([Company.ZanetaSzymanska, Company.Computer1, Company.JanKowalski]));

        Assert.Equal([Company.ZanetaSzymanska, Company.JanKowalski], recipients.Select(r => r.DistinguishedName));
    }

    [Fact]
    public async Task Recipients_HoldTheirMailAttributesAndFindings()
    {
        _bed.SetProxy(Company.JanKowalski, "SMTP:jan.kowalski@contoso.test", "smtp:jk@contoso.test");
        _bed.Session.SetValues(Company.JanKowalski, Attr.MailNickname, "jkowalski");
        _bed.Session.SetValues(Company.JanKowalski, Attr.HideFromAddressLists, "TRUE");
        _bed.Session.SetValues(Company.JanKowalski, Attr.TargetAddress, "SMTP:jan@partner.test");
        _bed.Session.SetValues(Company.JanKowalski, MailAddressRules.RecipientDisplayTypeAttribute, "1");
        _bed.SetProxy(Company.LukaszWisniewski, "smtp:lw@contoso.test");
        _bed.SetProxy(Company.MalgorzataWojcik, "SMTP:a@contoso.test", "SMTP:b@contoso.test");
        _bed.SetProxy(Company.GrazynaDabrowska, "SMTP:grazyna@firma.test");
        _bed.Session.SetValues(Company.PawelLewandowski, Attr.Mail);

        var recipients = await ReadAsync(new ExtractionSource.Objects(
        [
            Company.JanKowalski, Company.LukaszWisniewski, Company.MalgorzataWojcik, Company.GrazynaDabrowska, Company.PawelLewandowski,
        ]));

        var jan = recipients[0];
        Assert.Equal("Jan Kowalski", jan.Name);
        Assert.Equal("jan.kowalski@contoso.test", jan.Mail);
        Assert.Equal("jan.kowalski@contoso.test", jan.Addresses.PrimarySmtp);
        Assert.Equal("jkowalski", jan.MailNickname);
        Assert.Equal("SMTP:jan@partner.test", jan.TargetAddress);
        Assert.True(jan.HiddenFromAddressLists);
        Assert.True(jan.PolicyApplies);
        Assert.Equal(MailFindings.None, jan.Findings);
        Assert.Equal(MailFindings.NoPrimary, recipients[1].Findings);
        Assert.Equal(MailFindings.SeveralPrimaries, recipients[2].Findings);
        Assert.Equal(MailFindings.MailDiffers, recipients[3].Findings);
        Assert.Equal(MailFindings.NoAddress, recipients[4].Findings);
        Assert.False(recipients[1].PolicyApplies);
    }

    [Fact]
    public async Task ManyProxyAddresses_AreReadCompletely()
    {
        _bed.SetProxy(Company.JanKowalski, "SMTP:jan.kowalski@contoso.test", "smtp:a@contoso.test", "smtp:b@contoso.test", "smtp:c@contoso.test");
        _bed.Session.MaxValueRange = 2;

        var recipient = Assert.Single(await ReadAsync(new ExtractionSource.Objects([Company.JanKowalski])));
        var plan = await _bed.PlanOneAsync(Company.JanKowalski, MailTestBed.Alias("firma.test"));

        Assert.Equal(4, recipient.Addresses.Count);
        Assert.Equal(5, MailTestBed.Change(plan, Attr.ProxyAddresses)!.NewValues.Count);
    }

    [Theory]
    [InlineData(ExtractionObjectTypes.None)]
    [InlineData(ExtractionObjectTypes.Computers)]
    [InlineData(ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers)]
    public void OtherTypes_AreRefusedBeforeAnySearch(ExtractionObjectTypes types)
    {
        _bed.Session.ClearOperations();

        Assert.Throws<ArgumentException>(() =>
            MailAddressReader.ReadAsync(_bed.Session, new ExtractionSource.Objects([Company.JanKowalski]), types, MailTestBed.Ct));

        Assert.Empty(_bed.Session.Operations);
    }

    [Fact]
    public async Task AStoppedRead_Throws()
    {
        using var stop = new CancellationTokenSource();
        var recipients = MailAddressReader.ReadAsync(
            _bed.Session, new ExtractionSource.Query(Company.CompanyOu, SearchScope.Subtree), All, stop.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in recipients)
            {
                await stop.CancelAsync();
            }
        });
    }
}
