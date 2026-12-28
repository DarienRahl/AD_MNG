using System.Globalization;
using System.Resources;
using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Connections;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>Registrations, the tab matching, the value-free <c>ToString</c> and the dynamic resource families of the DNS views.</summary>
public sealed class DnsContractTests
{
    [Fact]
    public async Task AddAdMngPresentation_RegistersTheDnsServicesPerWindow()
    {
        await using var host = new ConnectionScopeHost(domains: [new FakeDirectoryBuilder().Build()]);
        await using var a = host.CreateConnection();
        await using var b = host.CreateConnection();

        Assert.Same(a.Get<DnsZonesServices>(), a.Get<DnsViewModelFactory>().Services);
        Assert.NotSame(a.Get<DnsZonesServices>(), b.Get<DnsZonesServices>());
    }

    [Fact]
    public async Task RequestDocument_IsFalseWithoutAShell()
    {
        var harness = await DnsHarness.CreateAsync();
        var services = new DnsZonesServices(
            harness.B2.Services, new Core.Csv.CsvCodec(), harness.B2.Engines, harness.Dialogs, new Core.DnsZones.Changes.DnsRecordPlanner(harness.B2.Time));

        Assert.False(services.RequestDocument(DnsRecordsRequest.ForZone(harness.Sample.ForwardZone, "contoso.test")));
        Assert.Equal(CancellationToken.None, services.Lifetime);
    }

    [Fact]
    public async Task Matches_OneTabPerZone_AndOneSearchTab()
    {
        var harness = await DnsHarness.CreateAsync();
        using var zone = harness.Factory.CreateRecords(DnsRecordsRequest.ForZone(harness.Sample.ForwardZone, "contoso.test"));
        using var search = harness.Factory.CreateRecords(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "www" }));
        using var zones = harness.Factory.CreateZones();
        var other = DnsRecordsRequest.ForZone(harness.Sample.ReverseZone, "2.0.192.in-addr.arpa");
        var anotherSearch = DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "poczta" });

        Assert.True(DnsViewModelFactory.Matches(zone, DnsRecordsRequest.ForZone(harness.Sample.ForwardZone.ToUpperInvariant(), "x")));
        Assert.False(DnsViewModelFactory.Matches(zone, other));
        Assert.False(DnsViewModelFactory.Matches(zone, anotherSearch));
        Assert.True(DnsViewModelFactory.Matches(search, anotherSearch));
        Assert.False(DnsViewModelFactory.Matches(search, other));
        Assert.False(DnsViewModelFactory.Matches(zones, other));
    }

    [Fact]
    public void ASearchRequest_NeedsSomethingToLookFor()
    {
        Assert.Throws<ArgumentException>(() => DnsRecordsRequest.ForSearch(new DnsSearchQuery()));
        Assert.Throws<ArgumentException>(() => DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = " . " }));
    }

    [Fact]
    public async Task ToString_ShowsNoDirectoryData()
    {
        var harness = await DnsHarness.CreateAsync();
        using var zones = await harness.OpenZonesAsync();
        using var records = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        var texts = new List<string>
        {
            DnsRecordsRequest.ForZone(harness.Sample.ForwardZone, "contoso.test").ToString(),
            DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "waw-pc001" }).ToString(),
        };
        texts.AddRange(zones.Rows.Select(r => r.ToString()!));
        texts.AddRange(zones.PartitionNotes.Select(n => n.ToString()));
        texts.AddRange(records.Rows.Select(r => r.ToString()!));
        texts.AddRange(records.TypeOptions.Select(o => o.ToString()));
        texts.AddRange([zones.ToString()!, records.ToString()!, harness.Services.ToString()!, harness.Factory.ToString()!]);

        foreach (var text in texts)
        {
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("192.0.2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("waw-", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("partner", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task StatusLogs_AreKeysAndCounts()
    {
        var harness = await DnsHarness.CreateAsync();
        using var records = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "waw" }));

        var log = records.Status.Current.Log;
        Assert.StartsWith("DnsZones.", log.Key, StringComparison.Ordinal);
        Assert.NotEmpty(log.Counts);
    }

    [Fact]
    public void DynamicResourceFamilies_ExistInBothLanguages()
    {
        var keys = new List<string>();
        keys.AddRange(Enum.GetValues<DnsZoneKind>().Select(L.DnsZones.ZoneKindKey));
        keys.AddRange(Enum.GetValues<DnsPartitionKind>().Select(L.DnsZones.PartitionKindKey));
        keys.AddRange(Enum.GetValues<DnsDynamicUpdate>().Select(L.DnsZones.UpdateKey));
        keys.Add(L.DnsZones.UpdateKey((DnsDynamicUpdate)99));
        var resources = new ResourceManager(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") })
        {
            var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
            Assert.All(keys, key => Assert.False(string.IsNullOrEmpty(set.GetString(key)), $"{key} ({culture.Name})"));
        }

        Assert.Equal(Enum.GetValues<DnsZoneKind>().Length, Enum.GetValues<DnsZoneKind>().Select(L.DnsZones.ZoneKindKey).Distinct().Count());
        Assert.Equal(Enum.GetValues<DnsPartitionKind>().Length, Enum.GetValues<DnsPartitionKind>().Select(L.DnsZones.PartitionKindKey).Distinct().Count());
    }
}
