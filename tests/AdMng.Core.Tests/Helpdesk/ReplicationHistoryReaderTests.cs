using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Testing;

namespace AdMng.Core.Tests.Helpdesk;

/// <summary>History of one object: attribute and linked value metadata, names of the originating DCs.</summary>
public class ReplicationHistoryReaderTests
{
    private static readonly Guid SecondInvocation = new("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset Changed = new(2026, 11, 3, 7, 34, 1, TimeSpan.Zero);

    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly string _secondDsa;

    public ReplicationHistoryReaderTests()
    {
        _builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(helpdesk: true));
        _company = _builder.AddSampleCompany();
        _builder.AddWatchdogInfrastructure();
        _secondDsa = _builder.AddDomainController("dc02.contoso.test", SecondInvocation);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private void SetLinkedValues(string dn, params string[] values) =>
        Session.SetValues(dn, LinkValueReplicationMetadata.AttributeName, [.. values]);

    [Fact]
    public async Task Read_GivesAttributeAndLinkedValueMetadata_WithTheDcNames()
    {
        Session.SetValues(_company.JanKowalski, Attr.Title, "Kierownik");
        SetLinkedValues(
            _company.GroupIt,
            FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.JanKowalski, 1, Changed, _secondDsa, SecondInvocation),
            FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.LukaszWisniewski, 2, Changed.AddHours(1), _secondDsa, deleted: Changed.AddHours(1)));

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.True(history.IsAvailable);
        Assert.False(history.LinkedValuesTruncated);
        Assert.Equal(0, history.UnreadableValues);
        Assert.Equal([_company.JanKowalski, _company.LukaszWisniewski], history.LinkedValues.Select(v => v.ObjectDn));
        Assert.Equal(new OriginatingDc("DC02", "Default-First-Site-Name"), history.DcOf(history.LinkedValues[0]));
        Assert.True(history.LinkedValues[1].IsRemoved);

        var title = Assert.Single((await ReplicationHistoryReader.ReadAsync(Session, _company.JanKowalski, Ct)).Attributes, a => a.AttributeName == Attr.Title);
        Assert.Equal(2, title.Version);
        Assert.Equal("DC01", history.DcOf(title)!.Name);
    }

    [Fact]
    public async Task Read_ASeededDcWithoutDsaDn_IsFoundByInvocationId_WithOneSearch()
    {
        SetLinkedValues(
            _company.GroupIt,
            FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.JanKowalski, 1, Changed, null, SecondInvocation),
            FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.LukaszWisniewski, 1, Changed, null, SecondInvocation),
            FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.PawelLewandowski, 1, Changed, null, Guid.NewGuid()));
        Session.ClearOperations();

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.Equal("DC02", history.DcOf(history.LinkedValues[0])!.Name);
        Assert.Equal("DC02", history.DcOf(history.LinkedValues[1])!.Name);
        Assert.Null(history.DcOf(history.LinkedValues[2]));
        var search = Assert.Single(Session.Operations, o => o.Kind == FakeOperationKind.Search);
        Assert.Equal($"CN=Sites,{Session.Info.ConfigurationNamingContext}", search.DistinguishedName);
        Assert.StartsWith("(&(objectClass=nTDSDSA)(|(invocationId=\\", search.Search!.Filter, StringComparison.Ordinal);
        Assert.Equal(["invocationId"], search.Attributes);
    }

    [Fact]
    public async Task Read_WhenTheDcSearchFails_TheHistoryIsShownWithoutNames()
    {
        SetLinkedValues(_company.GroupIt, FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.JanKowalski, 1, Changed, null, SecondInvocation));
        Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.Null(history.DcOf(Assert.Single(history.LinkedValues)));
    }

    [Fact]
    public async Task Read_ADcThatReturnsNoMetadata_IsNotAvailable()
    {
        Session.HideAttributes(_company.JanKowalski, AttributeReplicationMetadata.AttributeName);

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.JanKowalski, Ct);

        Assert.False(history.IsAvailable);
        Assert.Empty(history.Attributes);
        Assert.Empty(history.LinkedValues);
    }

    [Fact]
    public async Task Read_SkipsUnreadableValues_AndCountsThem()
    {
        SetLinkedValues(_company.GroupIt, "not xml", FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.JanKowalski, 1, Changed, _secondDsa));

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.Single(history.LinkedValues);
        Assert.Equal(1, history.UnreadableValues);
    }

    [Fact]
    public async Task Read_MetadataThatCannotBeRead_IsStillMetadata()
    {
        Session.HideAttributes(_company.GroupIt, AttributeReplicationMetadata.AttributeName);
        SetLinkedValues(_company.GroupIt, "not xml");

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.True(history.IsAvailable);
        Assert.Equal(1, history.UnreadableValues);
    }

    [Theory]
    [InlineData(ReplicationHistoryReader.MaxLinkedValues, false)]
    [InlineData(ReplicationHistoryReader.MaxLinkedValues + 1, true)]
    public async Task Read_StopsAtTheCapAndSaysSo(int count, bool truncated)
    {
        var value = FakeDirectoryBuilder.LinkValueMetadataXml("member", _company.JanKowalski, 1, Changed, _secondDsa);
        SetLinkedValues(_company.GroupIt, [.. Enumerable.Repeat(value, count)]);

        var history = await ReplicationHistoryReader.ReadAsync(Session, _company.GroupIt, Ct);

        Assert.Equal(Math.Min(count, ReplicationHistoryReader.MaxLinkedValues), history.LinkedValues.Count);
        Assert.Equal(truncated, history.LinkedValuesTruncated);
    }

    [Fact]
    public async Task Read_AMissingObject_Fails()
    {
        var error = await Assert.ThrowsAsync<DirectoryException>(() => ReplicationHistoryReader.ReadAsync(Session, $"CN=Nie ma,{_builder.UsersDn}", Ct));

        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
    }

    [Fact]
    public void FromDsaDn_NeedsTheSitesStructure()
    {
        Assert.Equal(new OriginatingDc("DC02", "Kraków"), OriginatingDcResolver.FromDsaDn("CN=NTDS Settings,CN=DC02,CN=Servers,CN=Kraków,CN=Sites,CN=Configuration,DC=contoso,DC=test"));
        Assert.Null(OriginatingDcResolver.FromDsaDn("CN=NTDS Settings,CN=DC02,CN=Deleted Objects,CN=Configuration,DC=contoso,DC=test"));
        Assert.Null(OriginatingDcResolver.FromDsaDn("not a dn"));
        Assert.Null(OriginatingDcResolver.FromDsaDn(null));
        // A removed server object has a mangled name; the name it had is shown.
        Assert.Equal(
            new OriginatingDc("DC03", "Kraków"),
            OriginatingDcResolver.FromDsaDn(
                "CN=NTDS Settings,CN=DC03\\0ADEL:5a1b0c2d-1111-2222-3333-444455556666,CN=Servers,CN=Kraków,CN=Sites,CN=Configuration,DC=contoso,DC=test"));
    }
}
