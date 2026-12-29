using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Changes;

/// <summary>Each row of docs/dev/n2-dns-writes.md 2.2, the rules of section 3 and the issue codes of 4.1.</summary>
public class DnsRecordPlannerTests : DnsRecordTestBase
{
    private string Forward => Sample.ForwardZone;

    [Fact]
    public async Task ANewName_IsANewNode()
    {
        var plan = await AddAsync(Forward, "sklep", Address("192.0.2.60"));

        var change = Step(plan);
        Assert.True(change.CreatesNode);
        Assert.Empty(change.Expected);
        Assert.Empty(change.Removed);
        var record = DnsRecordParser.Parse(Assert.Single(change.Added).Span);
        Assert.Equal(("A", "192.0.2.60"), (record.TypeName, record.Data.Text));
        Assert.Equal((42u, 3600u, 0u, (byte)0xF0, (ushort)0), (record.Serial, record.TtlSeconds, record.TimestampHours, record.Rank, record.Flags));
        Assert.Equal((null, false), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.False(change.IsProtected);
        Assert.False(change.IsDeletion);
        Assert.Null(plan.TypedConfirmation);
        var obj = Object(plan);
        Assert.Equal((NodeDn(Forward, "sklep"), "sklep.contoso.test"), (obj.DistinguishedName, obj.DisplayName));
        Assert.Equal([DnsIssueCodes.NameOwnedByOperator], Codes(plan));
        Assert.Equal("dc01.contoso.test", plan.Plan.Server);
        var command = Assert.Single(obj.PowerShell!.Commands);
        Assert.Equal("Add-DnsServerResourceRecordA", command.Cmdlet);
    }

    [Fact]
    public async Task AnExistingName_GetsOneValueMore()
    {
        var node = NodeDn(Forward, "poczta");

        var plan = await AddAsync(Forward, "POCZTA", new DnsMxSpec(20, "zapasowa.contoso.test."), 600);

        var change = Step(plan);
        Assert.False(change.CreatesNode);
        Assert.Equal(Records(node).Count, change.Expected.Count);
        Assert.Empty(change.Removed);
        var record = DnsRecordParser.Parse(Assert.Single(change.Added).Span);
        Assert.Equal(("MX 20 zapasowa.contoso.test.", 600u), ($"{record.TypeName} {record.Data.Text}", record.TtlSeconds));
        Assert.Equal((null, null), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.Empty(Codes(plan));
        Assert.Equal(("poczta", "poczta.contoso.test"), (change.NodeName, Object(plan).DisplayName));
    }

    [Fact]
    public async Task ADeletedName_LivesAgain()
    {
        var plan = await AddAsync(Forward, "stary-serwer", Address("192.0.2.70"));

        var change = Step(plan);
        Assert.False(change.CreatesNode);
        Assert.Equal(DnsRecordType.Tombstone, DnsRecordParser.Parse(Assert.Single(change.Removed).Span).Type);
        Assert.Single(change.Added);
        Assert.Equal((true, false), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.False(change.IsDeletion);
        Assert.Empty(Codes(plan));
    }

    [Fact]
    public async Task AChange_ReplacesTheValue_AndMakesTheRecordStatic()
    {
        var old = ValueOf(NodeDn(Forward, "waw-pc001"), DnsRecordType.A);

        var plan = await ChangeAsync(Forward, "waw-pc001", old, Address("192.0.2.99"));

        var change = Step(plan);
        Assert.Equal(old, Assert.Single(change.Removed).ToArray());
        var record = DnsRecordParser.Parse(Assert.Single(change.Added).Span);
        Assert.Equal(("192.0.2.99", 1200u, 0u, 42u), (record.Data.Text, record.TtlSeconds, record.TimestampHours, record.Serial));
        Assert.Equal([DnsIssueCodes.BecomesStatic, DnsIssueCodes.ClientRecord], Codes(plan).Order(StringComparer.Ordinal));
        Assert.Null(plan.TypedConfirmation);
        Assert.Equal(["Remove-DnsServerResourceRecord", "Add-DnsServerResourceRecordA"], Object(plan).PowerShell!.Commands.Select(c => c.Cmdlet));
    }

    [Fact]
    public async Task AChangeThatChangesNothing_IsNoOp()
    {
        var old = ValueOf(NodeDn(Forward, "dc01"), DnsRecordType.A);

        var plan = await ChangeAsync(Forward, "dc01", old, Address("192.0.2.10"));

        Assert.Empty(Object(plan).Changes);
        Assert.True(Object(plan).IsNoOp);
        Assert.Contains(IssueCodes.NoChange, Codes(plan));
        Assert.Equal(0, plan.Plan.ExecutableCount);

        // A new TTL is a change.
        var longer = await ChangeAsync(Forward, "dc01", old, Address("192.0.2.10"), 7200);

        Assert.Equal(7200u, DnsRecordParser.Parse(Assert.Single(Step(longer).Added).Span).TtlSeconds);
    }

    [Fact]
    public async Task ADeletion_TakesTheValueOnly_WhenOthersStay()
    {
        var node = NodeDn(Forward, "poczta");
        var old = ValueOf(node, DnsRecordType.A);

        var plan = await DeleteAsync(Forward, "poczta", old);

        var change = Step(plan);
        Assert.Equal(old, Assert.Single(change.Removed).ToArray());
        Assert.Empty(change.Added);
        Assert.Equal((null, null), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.True(change.IsDeletion);
        Assert.Equal("poczta.contoso.test", plan.TypedConfirmation);
        Assert.Equal(plan.TypedConfirmation, change.ConfirmationText);
        Assert.Equal("Remove-DnsServerResourceRecord", Assert.Single(Object(plan).PowerShell!.Commands).Cmdlet);
    }

    [Fact]
    public async Task TheLastRecord_BecomesATombstone()
    {
        var old = ValueOf(NodeDn(Forward, "drukarka-łódź"), DnsRecordType.CNAME);

        var plan = await DeleteAsync(Forward, "drukarka-łódź", old);

        var change = Step(plan);
        Assert.Equal(old, Assert.Single(change.Removed).ToArray());
        var tombstone = DnsRecordParser.Parse(Assert.Single(change.Added).Span);
        Assert.Equal(FakeDirectoryBuilder.DnsSampleNow, Assert.IsType<DnsTombstoneData>(tombstone.Data).DeletedAt);
        Assert.Equal((null, true), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.True(change.IsDeletion);
        Assert.Equal("drukarka-łódź.contoso.test", plan.TypedConfirmation);
    }

    [Fact]
    public async Task TheZoneItself_IsNeverMarkedDeleted()
    {
        var apex = NodeDn(Sample.LegacyZone, "@");
        Builder.AddDnsNode(Sample.LegacyZone, "@", [FakeDnsData.A("192.0.2.51")]);

        var plan = await DeleteAsync(Sample.LegacyZone, "@", ValueOf(apex, DnsRecordType.A));

        var change = Step(plan);
        Assert.Empty(change.Added);
        Assert.Equal((null, null), (change.TombstonedBefore, change.TombstonedAfter));
        Assert.True(change.IsProtected);
        Assert.Equal("stara-firma.test", plan.TypedConfirmation);
        Assert.Contains(DnsIssueCodes.ApexRecord, Codes(plan));
    }

    [Fact]
    public async Task ProtectedNames_NeedATypedConfirmation()
    {
        var locator = await AddAsync(Forward, "_ldap._tcp", new DnsSrvSpec(0, 100, 389, "dc02.contoso.test."));
        var dc = await AddAsync(Forward, "dc01", Address("192.0.2.11"));
        var msdcs = await AddAsync(Sample.MsdcsZone, "test", Address("192.0.2.12"));
        var apex = await AddAsync(Forward, "@", new DnsTextSpec(["v=spf1 -all"]));

        Assert.Equal((DnsIssueCodes.LocatorRecord, "_ldap._tcp.contoso.test"), (locator.Plan.Objects[0].Issues[0].Code, locator.TypedConfirmation));
        Assert.Equal((DnsIssueCodes.DomainControllerName, "dc01.contoso.test"), (dc.Plan.Objects[0].Issues[0].Code, dc.TypedConfirmation));
        Assert.Equal("test._msdcs.contoso.test", msdcs.TypedConfirmation);
        Assert.Contains(DnsIssueCodes.ApexRecord, Codes(apex));
        Assert.Equal("contoso.test", apex.TypedConfirmation);
        Assert.Equal(["_ldap._tcp.contoso.test"], locator.Plan.Objects[0].Issues[0].Arguments);
    }

    [Theory]
    [InlineData("dc01", "CNAME", DnsIssueCodes.CnameConflict)]
    [InlineData("drukarka-łódź", "A", DnsIssueCodes.CnameConflict)]
    [InlineData("drukarka-łódź", "CNAME", DnsIssueCodes.CnameConflict)]
    [InlineData("@", "CNAME", DnsIssueCodes.CnameAtApex)]
    public async Task ACname_StandsAlone(string name, string type, string code)
    {
        DnsRecordSpec spec = type == "CNAME" ? new DnsHostSpec(DnsRecordType.CNAME, "serwer.contoso.test.") : Address("192.0.2.61");

        var plan = await AddAsync(Forward, name, spec);

        Assert.Contains(code, Errors(plan));
        Assert.Empty(Object(plan).Changes);
        Assert.Equal(0, plan.Plan.ExecutableCount);
    }

    [Fact]
    public async Task ACname_CanBeChanged()
    {
        var old = ValueOf(NodeDn(Forward, "drukarka-łódź"), DnsRecordType.CNAME);

        var plan = await ChangeAsync(Forward, "drukarka-łódź", old, new DnsHostSpec(DnsRecordType.CNAME, "waw-pc002.contoso.test."));

        Assert.Empty(Errors(plan));
        Assert.Equal(["CNAME waw-pc002.contoso.test."], Texts(Step(plan).Added));
    }

    [Fact]
    public async Task TheSameData_IsNotAddedTwice()
    {
        var address = await AddAsync(Forward, "dc01", Address("192.0.2.10"));
        var srv = await AddAsync(Forward, "_ldap._tcp", new DnsSrvSpec(0, 100, 389, "DC01.contoso.test."));
        var other = await AddAsync(Forward, "_ldap._tcp", new DnsSrvSpec(0, 100, 636, "dc01.contoso.test."));

        Assert.Contains(DnsIssueCodes.DuplicateRecord, Errors(address));
        Assert.Contains(DnsIssueCodes.DuplicateRecord, Errors(srv));
        Assert.Empty(Errors(other));
    }

    [Fact]
    public async Task Rights_AreChecked()
    {
        Session.SetPermissions(Forward, new EffectivePermissions { IsKnown = true });
        var poczta = NodeDn(Forward, "poczta");
        Session.SetPermissions(poczta, new EffectivePermissions { IsKnown = true });
        var printer = NodeDn(Forward, "drukarka-łódź");
        Session.SetPermissions(printer, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dnsRecord" },
        });

        var create = await AddAsync(Forward, "sklep", Address("192.0.2.60"));
        var add = await AddAsync(Forward, "poczta", Address("192.0.2.61"));
        var tombstone = await DeleteAsync(Forward, "drukarka-łódź", ValueOf(printer, DnsRecordType.CNAME));

        Assert.Equal([IssueCodes.CannotCreateChild], Errors(create));
        Assert.Equal([(IssueCodes.NotWritable, (string?)"dnsRecord")], Object(add).Issues.Select(i => (i.Code, i.Attribute)));
        Assert.Contains(Object(tombstone).Issues, i => i.Code == IssueCodes.NotWritable && i.Attribute == "dNSTombstoned");
        Assert.All(new[] { create, add, tombstone }, plan => Assert.Equal(0, plan.Plan.ExecutableCount));
    }

    [Fact]
    public async Task ATruncatedName_IsNotChanged()
    {
        Builder.AddDnsNode(Forward, "wiele", [FakeDnsData.A("192.0.2.1"), FakeDnsData.A("192.0.2.2"), FakeDnsData.A("192.0.2.3")]);
        Session.MaxValueRange = 2;

        var plan = await AddAsync(Forward, "wiele", Address("192.0.2.4"));

        Assert.Equal([DnsIssueCodes.NodeTruncated], Errors(plan));
    }

    [Fact]
    public async Task WithoutTheSoaRecord_NothingIsAddedOrChanged()
    {
        var add = await AddAsync(Sample.CustomZone, "sklep", Address("192.0.2.60"));
        var change = await ChangeAsync(Sample.CustomZone, "crm", ValueOf(NodeDn(Sample.CustomZone, "crm"), DnsRecordType.A), Address("192.0.2.41"));
        var delete = await DeleteAsync(Sample.CustomZone, "crm", ValueOf(NodeDn(Sample.CustomZone, "crm"), DnsRecordType.A));

        Assert.Equal([DnsIssueCodes.SoaNotReadable], Errors(add));
        Assert.Equal([DnsIssueCodes.SoaNotReadable], Errors(change));
        Assert.Empty(Errors(delete));
        Assert.True(Step(delete).IsDeletion);
    }

    [Fact]
    public async Task ARecordThatIsGone_CannotBeChangedOrDeleted()
    {
        var missing = await DeleteAsync(Forward, "poczta", FakeDnsData.A("192.0.2.200"));
        var noNode = await DeleteAsync(Forward, "nie-ma", FakeDnsData.A("192.0.2.200"));
        var deleted = await DeleteAsync(Forward, "stary-serwer", ValueOf(NodeDn(Forward, "stary-serwer"), DnsRecordType.Tombstone));

        Assert.Equal([DnsIssueCodes.RecordGone], Errors(missing));
        Assert.Equal([DnsIssueCodes.RecordGone], Errors(noNode));
        Assert.Equal([DnsIssueCodes.RecordGone], Errors(deleted));
    }

    [Fact]
    public async Task OnlyPrimaryZonesAndTheSevenTypes_AreWritten()
    {
        var forwarder = await AddAsync(Sample.ForwarderZone, "www", Address("192.0.2.60"));
        var rootHints = await AddAsync(Sample.RootHintsZone, "b.root-servers.net", Address("192.0.2.60"));
        var missing = await AddAsync(NodeDn(Sample.ForwardZone, "nie-zona"), "www", Address("192.0.2.60"));
        var ns = await DeleteAsync(Forward, "_msdcs", ValueOf(NodeDn(Forward, "_msdcs"), DnsRecordType.NS));
        var soa = await DeleteAsync(Forward, "@", ValueOf(NodeDn(Forward, "@"), DnsRecordType.SOA));

        Assert.Equal([DnsIssueCodes.ZoneNotEditable], Errors(forwarder));
        Assert.Equal([DnsIssueCodes.ZoneNotEditable], Errors(rootHints));
        Assert.Equal([DnsIssueCodes.ZoneNotEditable], Errors(missing));
        Assert.Equal([DnsIssueCodes.TypeNotEditable], Errors(ns));
        Assert.Equal([DnsIssueCodes.TypeNotEditable], Errors(soa));
        Assert.Equal(["NS"], ns.Plan.Objects[0].Issues[0].Arguments);
    }

    [Fact]
    public async Task BadInput_IsRefused()
    {
        var name = await AddAsync(Forward, "a b", Address("192.0.2.60"));
        var data = await AddAsync(Forward, "sklep", new DnsMxSpec(1, "."));
        var ttl = await AddAsync(Forward, "sklep", Address("192.0.2.60"), uint.MaxValue);

        Assert.Equal([DnsIssueCodes.NameInvalid], Errors(name));
        Assert.Equal([DnsIssueCodes.DataInvalid], Errors(data));
        Assert.Equal([DnsIssueCodes.TtlInvalid], Errors(ttl));
    }

    [Fact]
    public async Task ARecordThatCannotBeWrittenBack_CanBeDeletedOnly()
    {
        // A label with a dot inside it.
        var label = FakeDnsData.CharacterString("a.b");
        var raw = FakeDnsData.Record((ushort)DnsRecordType.CNAME, [(byte)(label.Length + 1), 1, .. label, 0]);
        var node = Builder.AddDnsNode(Forward, "dziwny", [raw]);

        var change = await ChangeAsync(Forward, "dziwny", raw, new DnsHostSpec(DnsRecordType.CNAME, "serwer.contoso.test."));
        var delete = await DeleteAsync(Forward, "dziwny", raw);

        Assert.Equal([DnsIssueCodes.DataInvalid], Errors(change));
        Assert.Empty(Errors(delete));
        Assert.Equal(raw, Assert.Single(Step(delete).Removed).ToArray());
        Assert.Equal("Write-Warning", Assert.Single(delete.Plan.Objects[0].PowerShell!.Commands).Cmdlet);
        Assert.Equal(node, delete.Plan.Objects[0].DistinguishedName);
    }

    [Fact]
    public async Task SensitiveRecords_AreWarnedAbout()
    {
        var wildcard = await AddAsync(Forward, "*", Address("192.0.2.66"));
        var wpad = await AddAsync(Forward, "wpad", Address("192.0.2.66"));
        var ptr = await AddAsync(Forward, "sklep", new DnsHostSpec(DnsRecordType.PTR, "sklep.contoso.test."));
        var reverseA = await AddAsync(Sample.ReverseZone, "40", Address("192.0.2.40"));
        var single = await AddAsync(Forward, "sklep", new DnsHostSpec(DnsRecordType.CNAME, "serwer."));
        var owned = await AddAsync(Forward, "waw-pc001", new DnsTextSpec(["opis"]));
        var dynamic = await DeleteAsync(Sample.ReverseZone, "21", ValueOf(NodeDn(Sample.ReverseZone, "21"), DnsRecordType.PTR));

        Assert.Contains(DnsIssueCodes.WildcardOrWpad, Codes(wildcard));
        Assert.Contains(DnsIssueCodes.WildcardOrWpad, Codes(wpad));
        Assert.Contains(DnsIssueCodes.UnusualForZone, Codes(ptr));
        Assert.Contains(DnsIssueCodes.UnusualForZone, Codes(reverseA));
        Assert.Equal(["serwer."], single.Plan.Objects[0].Issues.Single(i => i.Code == DnsIssueCodes.TargetSingleLabel).Arguments);
        Assert.Contains(DnsIssueCodes.ClientRecord, Codes(owned));
        Assert.Contains(DnsIssueCodes.ClientRecord, Codes(dynamic));
        Assert.All(new[] { wildcard, wpad, ptr, reverseA, single, owned, dynamic }, plan => Assert.Empty(Errors(plan)));
    }

    [Fact]
    public async Task AReverseZone_GetsAPtrAtTheReverseName()
    {
        Assert.True(DnsRecordRules.TryNormalizeName(
            (await DnsZoneCatalogReader.ReadZoneAsync(Session, Sample.ReverseZone, Ct))!, "192.0.2.60", out var name));

        var plan = await AddAsync(Sample.ReverseZone, name, new DnsHostSpec(DnsRecordType.PTR, "sklep.contoso.test."));

        Assert.Empty(Errors(plan));
        Assert.Equal("60.2.0.192.in-addr.arpa", plan.Plan.Objects[0].DisplayName);
        // Nonsecure updates are allowed there: the name is not only the operator's.
        Assert.DoesNotContain(DnsIssueCodes.NameOwnedByOperator, Codes(plan));
    }

    [Fact]
    public async Task ThePlan_ReadsFreshAndWritesNothing()
    {
        Session.ClearOperations();

        await AddAsync(Forward, "sklep", Address("192.0.2.60"));

        Assert.Empty(Session.Writes);
        Assert.Contains(Session.Operations, o => o.DistinguishedName == NodeDn(Forward, "sklep"));
        Assert.Contains(Session.Operations, o => o.DistinguishedName == NodeDn(Forward, "@"));
    }

    [Fact]
    public void TheRequestAndThePayload_PrintNoNameAndNoData()
    {
        var request = DnsRecordRequest.Add(Forward, "tajny", Address("192.0.2.60"));
        var change = new DnsRecordChange { ZoneName = "contoso.test", NodeName = "tajny", CreatesNode = true, Added = [FakeDnsData.A("192.0.2.60")] };
        var step = new PlannedChange { Action = ChangeAction.WriteDnsRecords, Dns = change };

        Assert.Equal("DnsRecordRequest(Add, A)", request.ToString());
        Assert.Equal("DnsRecordChange(removed 0, added 1, new name)", change.ToString());
        Assert.DoesNotContain("tajny", step.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("192.0.2", step.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRequest_NamesTheNodeOfTheZone()
    {
        Assert.Throws<ArgumentException>(() => DnsRecordRequest.Delete(Forward, NodeDn(Sample.ReverseZone, "10"), FakeDnsData.A("192.0.2.10")));
        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync(new DnsRecordRequest { Operation = DnsRecordOperation.Add, ZoneDn = Forward, NodeName = "x" }));
        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync(new DnsRecordRequest { Operation = DnsRecordOperation.Delete, ZoneDn = Forward, NodeName = "x" }));
    }

    [Fact]
    public void TheCodes_AreListed()
    {
        var codes = typeof(DnsIssueCodes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.Equal(codes.Order(StringComparer.Ordinal), DnsIssueCodes.All.Order(StringComparer.Ordinal));
        Assert.All(codes, code => Assert.StartsWith("Dns", code, StringComparison.Ordinal));
    }
}
