using System.Text;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Changes;

/// <summary>Execution, conflicts, undo, audit, report and PowerShell of the DNS record step (docs/dev/n2-dns-writes.md 4).</summary>
public class DnsRecordExecutionTests : DnsRecordTestBase
{
    private string Forward => Sample.ForwardZone;

    private async Task<BatchResult> RunAsync(DnsRecordPlan plan)
    {
        Session.ClearOperations();
        var result = await ExecuteAsync(plan.Plan);
        Assert.Equal(ObjectResultStatus.Succeeded, Assert.Single(result.Objects).Status);
        return result;
    }

    private async Task<BatchResult> UndoAsync(BatchResult result)
    {
        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await ExecuteAsync(rollback);
        Assert.Equal(ObjectResultStatus.Succeeded, Assert.Single(undone.Objects).Status);
        return undone;
    }

    private void AssertRecords(string nodeDn, IReadOnlyList<byte[]> expected) =>
        Assert.Equal(
            expected.Select(Convert.ToHexString).Order(StringComparer.Ordinal),
            Records(nodeDn).Select(Convert.ToHexString).Order(StringComparer.Ordinal));

    [Fact]
    public async Task ANewName_IsAdded_AndUndoneWithATombstone()
    {
        var node = NodeDn(Forward, "sklep");

        var result = await RunAsync(await AddAsync(Forward, "sklep", Address("192.0.2.60")));

        var write = Assert.Single(Session.Writes);
        Assert.Equal(FakeOperationKind.Add, write.Kind);
        Assert.Equal(["top", "dnsNode"], Session.GetValues(node, "objectClass"));
        Assert.Equal(["A 192.0.2.60"], Texts(Records(node)));
        Assert.Equal("FALSE", Tombstoned(node));

        Time.Advance(TimeSpan.FromMinutes(5));
        var undone = await UndoAsync(result);

        // The object stays: a tombstone of the time the change finished.
        Assert.True(Session.Exists(node));
        Assert.Equal("TRUE", Tombstoned(node));
        var tombstone = DnsRecordParser.Parse(Assert.Single(Records(node)));
        Assert.Equal(result.FinishedAt, Assert.IsType<DnsTombstoneData>(tombstone.Data).DeletedAt);

        // And the undo of the undo gives the record back.
        await UndoAsync(undone);
        Assert.Equal(["A 192.0.2.60"], Texts(Records(node)));
        Assert.Equal("FALSE", Tombstoned(node));
    }

    [Fact]
    public async Task ARecord_IsAddedToAName_AndUndone()
    {
        var node = NodeDn(Forward, "poczta");
        var before = Records(node);

        var result = await RunAsync(await AddAsync(Forward, "poczta", new DnsMxSpec(20, "zapasowa.contoso.test.")));

        var modification = Assert.Single(Assert.Single(Session.Writes).Modifications);
        Assert.Equal(("dnsRecord", ModificationOperation.Add), (modification.Attribute, modification.Operation));
        Assert.Equal(before.Count + 1, Records(node).Count);
        Assert.Null(Tombstoned(node));

        await UndoAsync(result);
        AssertRecords(node, before);
        Assert.Null(Tombstoned(node));
    }

    [Fact]
    public async Task ADeletedName_IsRevived_AndTheUndoRestoresItsTombstone()
    {
        var node = NodeDn(Forward, "stary-serwer");
        var before = Records(node);

        var result = await RunAsync(await AddAsync(Forward, "stary-serwer", Address("192.0.2.70")));

        Assert.Equal(["A 192.0.2.70"], Texts(Records(node)));
        Assert.Equal("FALSE", Tombstoned(node));

        await UndoAsync(result);
        AssertRecords(node, before);
        Assert.Equal("TRUE", Tombstoned(node));
    }

    [Fact]
    public async Task AChange_IsOneModify_AndUndoneByteForByte()
    {
        var node = NodeDn(Forward, "waw-pc001");
        var before = Records(node);

        var result = await RunAsync(await ChangeAsync(Forward, "waw-pc001", before[0], Address("192.0.2.99")));

        var write = Assert.Single(Session.Writes);
        Assert.Equal(
            [("dnsRecord", ModificationOperation.Delete), ("dnsRecord", ModificationOperation.Add)],
            write.Modifications.Select(m => (m.Attribute, m.Operation)));
        Assert.Equal(["A 192.0.2.99"], Texts(Records(node)));

        await UndoAsync(result);
        AssertRecords(node, before);
    }

    [Fact]
    public async Task ADeletion_KeepsTheOtherValues_AndIsUndone()
    {
        var node = NodeDn(Forward, "poczta");
        var before = Records(node);

        var result = await RunAsync(await DeleteAsync(Forward, "poczta", ValueOf(node, DnsRecordType.A)));

        Assert.Equal(["AAAA 2001:db8::25"], Texts(Records(node)));
        Assert.Null(Tombstoned(node));

        await UndoAsync(result);
        AssertRecords(node, before);
    }

    [Fact]
    public async Task TheLastRecord_IsTombstoned_AndTheUndoRestoresTheNode()
    {
        var node = NodeDn(Forward, "drukarka-łódź");
        var before = Records(node);

        var result = await RunAsync(await DeleteAsync(Forward, "drukarka-łódź", before[0]));

        Assert.Equal(DnsRecordType.Tombstone, DnsRecordParser.Parse(Assert.Single(Records(node))).Type);
        Assert.Equal("TRUE", Tombstoned(node));

        await UndoAsync(result);
        AssertRecords(node, before);
        Assert.Null(Tombstoned(node));
    }

    [Fact]
    public async Task ACasedDeletedFlag_IsSwappedWithItsOldValue()
    {
        var node = Builder.AddDnsNode(Forward, "zywy", [FakeDnsData.A("192.0.2.80")]);
        Session.SetValues(node, "dNSTombstoned", "FALSE");

        await RunAsync(await DeleteAsync(Forward, "zywy", Records(node)[0]));

        Assert.Equal(
            [
                ("dnsRecord", ModificationOperation.Delete), ("dnsRecord", ModificationOperation.Add),
                ("dNSTombstoned", ModificationOperation.Delete), ("dNSTombstoned", ModificationOperation.Add),
            ],
            Assert.Single(Session.Writes).Modifications.Select(m => (m.Attribute, m.Operation)));
        Assert.Equal("TRUE", Tombstoned(node));
    }

    [Fact]
    public async Task AValueChangedAfterThePreview_IsAConflict()
    {
        var node = NodeDn(Forward, "poczta");
        var plan = await AddAsync(Forward, "poczta", new DnsTextSpec(["nowy"]));
        Session.SetValues(node, "dnsRecord", FakeDnsData.A("192.0.2.200"));
        Session.ClearOperations();

        var result = await ExecuteAsync(plan.Plan);

        var failed = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.False(failed.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Session.Writes);
        Assert.Equal(["A 192.0.2.200"], Texts(Records(node)));
    }

    [Fact]
    public async Task ADeletedFlagSetAfterThePreview_IsAConflict()
    {
        var node = NodeDn(Forward, "poczta");
        var plan = await AddAsync(Forward, "poczta", new DnsTextSpec(["nowy"]));
        Session.SetValues(node, "dNSTombstoned", "TRUE");
        Session.ClearOperations();

        var result = await ExecuteAsync(plan.Plan);

        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, result.Objects[0].Changes[0].ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task AValueRemovedBetweenTheReadAndTheWrite_IsAConflictOfTheDc()
    {
        var node = NodeDn(Forward, "waw-pc001");
        var plan = await ChangeAsync(Forward, "waw-pc001", Records(node)[0], Address("192.0.2.99"));
        Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Modify)
            {
                Session.BeforeOperation = null;
                Session.SetValues(node, "dnsRecord", FakeDnsData.A("192.0.2.200"));
            }
        };

        var result = await ExecuteAsync(plan.Plan);

        var failed = result.Objects[0].Changes[0];
        Assert.False(failed.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(["A 192.0.2.200"], Texts(Records(node)));
    }

    [Fact]
    public async Task ANameRegisteredMeanwhile_IsAConflict()
    {
        var plan = await AddAsync(Forward, "sklep", Address("192.0.2.60"));
        Builder.AddDnsNode(Forward, "sklep", [FakeDnsData.A("192.0.2.60")]);

        var result = await ExecuteAsync(plan.Plan);

        var failed = result.Objects[0].Changes[0];
        Assert.Equal((false, DirectoryErrorKind.AlreadyExists), (failed.Succeeded, failed.ErrorKind));
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FakeOperationKind.Modify)]
    [InlineData(FakeOperationKind.Add)]
    public async Task ALostAnswer_IsConfirmedByReading(FakeOperationKind kind)
    {
        var name = kind == FakeOperationKind.Add ? "sklep" : "poczta";
        var node = NodeDn(Forward, name);
        var plan = await AddAsync(Forward, name, new DnsTextSpec(["x"]));
        Session.LoseNextResponse(kind, node);

        var result = await ExecuteAsync(plan.Plan);

        var step = Assert.Single(result.Objects[0].Changes);
        Assert.True(step.Succeeded, step.ErrorMessage);
        Assert.Equal(2, step.Attempts);
        Assert.Single(Records(node), value => DnsRecordParser.Parse(value).Type == DnsRecordType.TXT);
    }

    [Fact]
    public async Task ABusyDc_IsAskedAgain()
    {
        var node = NodeDn(Forward, "poczta");
        var plan = await AddAsync(Forward, "poczta", new DnsTextSpec(["x"]));
        Session.FailNext(FakeOperationKind.Modify, node, DirectoryErrorKind.Busy);

        var result = await ExecuteAsync(plan.Plan);

        Assert.True(result.Objects[0].Changes[0].Succeeded);
    }

    [Fact]
    public async Task AnUndo_DoesNotOverwriteWhatWasWrittenSince()
    {
        var node = NodeDn(Forward, "sklep");
        var result = await RunAsync(await AddAsync(Forward, "sklep", Address("192.0.2.60")));
        Session.SetValues(node, "dnsRecord", FakeDnsData.A("192.0.2.61"));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await ExecuteAsync(rollback);

        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, undone.Objects[0].Changes[0].ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(["A 192.0.2.61"], Texts(Records(node)));
    }

    [Fact]
    public async Task TheUndoPlan_KeepsTheWarningsOfAProtectedName_AndAsksForTheName()
    {
        var result = await RunAsync(await AddAsync(Forward, "dc01", Address("192.0.2.11")));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);

        var obj = Assert.Single(rollback.Objects);
        Assert.Equal(DnsIssueCodes.DomainControllerName, Assert.Single(obj.Issues).Code);
        var change = Assert.Single(obj.Changes).Dns!;
        Assert.True(change.IsProtected);
        Assert.Equal("dc01.contoso.test", change.ConfirmationText);
        Assert.Equal("Remove-DnsServerResourceRecord", Assert.Single(obj.PowerShell!.Commands).Cmdlet);
    }

    [Fact]
    public async Task TheAudit_HoldsReadableText()
    {
        await RunAsync(await DeleteAsync(Forward, "drukarka-łódź", Records(NodeDn(Forward, "drukarka-łódź"))[0]));

        Assert.Equal(
            [
                ("WriteDnsRecords", "dnsRecord", "CNAME waw-pc001.contoso.test. TTL=3600 static", "TOMBSTONE 2026-12-20 12:00:00Z"),
                ("WriteDnsRecords", "dNSTombstoned", (string?)null, "TRUE"),
            ],
            Audit.Entries.Select(e => (e.Action, e.Attribute, e.OldValue, e.NewValue)));
        Assert.All(Audit.Entries, e => Assert.True(e.Succeeded));
        Assert.Equal(NodeDn(Forward, "drukarka-łódź"), Audit.Entries[0].DistinguishedName);
    }

    [Fact]
    public void RecordText_ShowsWhetherARecordIsStatic()
    {
        var dynamic = FakeDnsData.A("192.0.2.21", 1200, FakeDnsData.Hours(new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero)));

        Assert.Equal("A 192.0.2.21 TTL=1200 dynamic 2026-12-01 06:00Z", DnsRecordText.Describe(dynamic));
        Assert.Null(DnsRecordText.Describe([]));
        Assert.Equal("TYPE65280 (2 bytes) TTL=3600 static", DnsRecordText.Describe(FakeDnsData.Record(65280, [1, 2])));
    }

    [Fact]
    public async Task TheReport_ShowsTheRecordsBeforeAndAfter()
    {
        var node = NodeDn(Forward, "waw-pc001");
        var plan = await ChangeAsync(Forward, "waw-pc001", Records(node)[0], Address("192.0.2.99"));
        var writer = new StringWriter();

        new BatchReportExporter(new CsvCodec()).Write(writer, await ExecuteAsync(plan.Plan));

        var csv = writer.ToString();
        Assert.Contains("A 192.0.2.21 TTL=1200 dynamic", csv, StringComparison.Ordinal);
        Assert.Contains("A 192.0.2.99 TTL=1200 static", csv, StringComparison.Ordinal);
        Assert.Contains("WriteDnsRecords;dnsRecord", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("c0000215", csv, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ThePowerShell_RemovesAndAddsOnTheDc_WithoutTheDirectoryModule()
    {
        var node = NodeDn(Forward, "_ldap._tcp");
        var plan = await ChangeAsync(Forward, "_ldap._tcp", Records(node)[0], new DnsSrvSpec(0, 100, 636, "dc01.contoso.test."), 900);

        var script = new PowerShellExporter().Export(plan.Plan, null);

        Assert.Contains("#Requires -Modules DnsServer", script, StringComparison.Ordinal);
        Assert.DoesNotContain("ActiveDirectory", script, StringComparison.Ordinal);
        Assert.Contains("$server = 'dc01.contoso.test'", script, StringComparison.Ordinal);
        Assert.Contains(
            "Remove-DnsServerResourceRecord -ComputerName $server -ZoneName 'contoso.test' -Name '_ldap._tcp' -RRType 'SRV' "
                + "-RecordData @('0', '100', '389', 'dc01.contoso.test.') -Force",
            script,
            StringComparison.Ordinal);
        Assert.Contains(
            "Add-DnsServerResourceRecord -ComputerName $server -ZoneName 'contoso.test' -Name '_ldap._tcp' -Srv "
                + "-DomainName 'dc01.contoso.test.' -Priority 0 -Weight 100 -Port 636 -TimeToLive '00:15:00'",
            script,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("192.0.2.60", "Add-DnsServerResourceRecordA", "-IPv4Address '192.0.2.60'")]
    [InlineData("2001:db8::60", "Add-DnsServerResourceRecordAAAA", "-IPv6Address '2001:db8::60'")]
    public async Task ThePowerShell_OfAnAddress(string address, string cmdlet, string data)
    {
        var plan = await AddAsync(Forward, "sklep", Address(address), 86400);

        var script = new PowerShellExporter().Export(plan.Plan, null);

        Assert.Contains($"{cmdlet} -ComputerName $server -ZoneName 'contoso.test' -Name 'sklep' {data} -TimeToLive '1.00:00:00'", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePowerShell_OfTheOtherTypes()
    {
        var cname = await AddAsync(Forward, "alias", new DnsHostSpec(DnsRecordType.CNAME, "serwer.contoso.test."));
        var ptr = await AddAsync(Sample.ReverseZone, "60", new DnsHostSpec(DnsRecordType.PTR, "sklep.contoso.test."));
        var mx = await AddAsync(Forward, "sklep", new DnsMxSpec(10, "poczta.contoso.test."));
        var text = await AddAsync(Forward, "sklep", new DnsTextSpec(["it's"]));
        var strings = await AddAsync(Forward, "sklep", new DnsTextSpec(["a", "b"]));

        static string Script(DnsRecordPlan plan) => new PowerShellExporter().Export(plan.Plan, null);

        Assert.Contains("Add-DnsServerResourceRecordCName", Script(cname), StringComparison.Ordinal);
        Assert.Contains("-HostNameAlias 'serwer.contoso.test.'", Script(cname), StringComparison.Ordinal);
        Assert.Contains("-PtrDomainName 'sklep.contoso.test.'", Script(ptr), StringComparison.Ordinal);
        Assert.Contains("-MailExchange 'poczta.contoso.test.' -Preference 10", Script(mx), StringComparison.Ordinal);
        Assert.Contains("-Txt -DescriptiveText 'it''s'", Script(text), StringComparison.Ordinal);
        Assert.Contains("dnscmd 'dc01.contoso.test' '/RecordAdd' 'contoso.test' 'sklep' 'TXT' 'a' 'b'", Script(strings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlanOfAnotherDc_IsRefused()
    {
        var plan = await AddAsync(Forward, "sklep", Address("192.0.2.60"));
        var other = plan.Plan with { Server = "dc02.contoso.test" };

        await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteAsync(other));
    }

    [Fact]
    public async Task TheStepWithoutRecords_IsNotSent()
    {
        var plan = await AddAsync(Forward, "sklep", Address("192.0.2.60"));
        var obj = plan.Plan.Objects[0];
        var empty = plan.Plan with { Objects = [obj with { Changes = [obj.Changes[0] with { Dns = null }] }] };
        Session.ClearOperations();

        var result = await ExecuteAsync(empty);

        Assert.False(result.Objects[0].Changes[0].Succeeded);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task TheResult_HoldsNoDataInItsText()
    {
        var result = await RunAsync(await AddAsync(Forward, "sklep", Address("192.0.2.60")));

        var text = new StringBuilder().Append(result.Objects[0].Changes[0].Change).ToString();

        Assert.DoesNotContain("192.0.2", text, StringComparison.Ordinal);
    }
}
