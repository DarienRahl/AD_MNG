using System.Globalization;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Presentation.DnsZones;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>The record editor (docs/dev/n2-dns-writes.md 6): defaults, live validation and the request it builds.</summary>
public sealed class DnsRecordEditorTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<DnsZone> ZoneAsync(DnsHarness harness, string dn) =>
        await DnsZoneCatalogReader.ReadZoneAsync(harness.Session, dn, Ct) ?? throw new InvalidOperationException("No zone.");

    private static async Task<(DnsZone Zone, DnsNode Node)> NodeAsync(DnsHarness harness, string zoneDn, string name)
    {
        var zone = await ZoneAsync(harness, zoneDn);
        var nodes = new List<DnsNode>();
        await foreach (var node in DnsNodeReader.ReadAsync(harness.Session, zone, null, 100, new DnsNodeCounters(), Ct))
        {
            nodes.Add(node);
        }

        return (zone, nodes.Single(node => node.Name == name));
    }

    private static DnsRecordEditorViewModel Change(DnsHarness harness, DnsZone zone, DnsNode node, DnsRecordType type)
    {
        var record = node.Records.Single(r => r.Type == type);
        return new DnsRecordEditorViewModel(harness.B2.Services, zone, node, record, DnsRecordSpec.TryDecode(record)!);
    }

    [Fact]
    public async Task ANewRecord_StartsWithTheDefaultsOfTheZone_AndNeedsItsData()
    {
        var harness = await DnsHarness.CreateAsync();
        var zone = await ZoneAsync(harness, harness.Sample.ForwardZone);
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, zone, 3600);

        Assert.Equal("Add DNS record – contoso.test", editor.WindowTitle);
        Assert.Equal(DnsRecordType.A, editor.SelectedType);
        Assert.Equal(DnsRecordRules.EditableTypes, editor.Types);
        Assert.True(editor.IsAdd);
        Assert.True(editor.IsAddress);
        Assert.False(editor.HasTarget);
        Assert.Equal("3600", editor.TtlText);
        Assert.Equal("contoso.test", editor.FullName);
        Assert.NotNull(editor.AddressError);
        Assert.Null(editor.TargetError);
        Assert.Null(editor.NameError);
        Assert.False(editor.OkCommand.CanExecute(null));
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.Name = " Sklep.contoso.test. ";
        editor.AddressText = "192.0.2.60";

        Assert.Equal("Sklep.contoso.test", editor.FullName);
        Assert.Null(editor.AddressError);
        Assert.Contains(nameof(editor.FullName), changed);
        Assert.Contains(nameof(editor.AddressError), changed);
        Assert.True(editor.OkCommand.CanExecute(null));
        bool? closed = null;
        editor.CloseRequested += (_, result) => closed = result;
        editor.OkCommand.Execute(null);

        Assert.True(closed);
        var request = editor.Result!;
        Assert.Equal(DnsRecordOperation.Add, request.Operation);
        Assert.Equal((harness.Sample.ForwardZone, "Sklep"), (request.ZoneDn, request.NodeName));
        Assert.Equal("192.0.2.60", Assert.IsType<DnsAddressSpec>(request.Spec).Address.ToString());
        Assert.Equal(3600u, request.TtlSeconds);
        Assert.Equal("Add DNS record Sklep.contoso.test (A)", request.Title);
    }

    [Fact]
    public async Task AReverseZone_StartsAsAPtrRecord_AndTakesAnAddressForTheName()
    {
        var harness = await DnsHarness.CreateAsync();
        var zone = await ZoneAsync(harness, harness.Sample.ReverseZone);
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, zone, null);

        Assert.Equal(DnsRecordType.PTR, editor.SelectedType);
        Assert.Equal(string.Empty, editor.TtlText);
        editor.Name = "192.0.2.77";
        editor.TargetText = "nowy.contoso.test";

        Assert.Equal("77.2.0.192.in-addr.arpa", editor.FullName);
        editor.OkCommand.Execute(null);

        var request = editor.Result!;
        Assert.Equal("77", request.NodeName);
        var spec = Assert.IsType<DnsHostSpec>(request.Spec);
        Assert.Equal((DnsRecordType.PTR, "nowy.contoso.test."), (spec.Type, spec.Target));
        Assert.Null(request.TtlSeconds);
    }

    [Fact]
    public async Task EachType_ShowsItsFields_AndChecksThemWhileTyped()
    {
        var harness = await DnsHarness.CreateAsync();
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, await ZoneAsync(harness, harness.Sample.ForwardZone), 3600);
        editor.Name = "host";

        editor.SelectedType = DnsRecordType.AAAA;
        Assert.Equal("IPv6 address", editor.AddressLabel);
        foreach (var bad in new[] { string.Empty, "192.0.2.1", "2001:db8::1%3" })
        {
            editor.AddressText = bad;
            Assert.NotNull(editor.AddressError);
            Assert.False(editor.OkCommand.CanExecute(null));
        }

        editor.AddressText = "2001:db8::1";
        Assert.True(editor.OkCommand.CanExecute(null));

        editor.SelectedType = DnsRecordType.CNAME;
        Assert.True(editor.HasTarget);
        Assert.False(editor.IsAddress);
        foreach (var bad in new[] { string.Empty, ".", "192.0.2.1", "zła nazwa.contoso.test" })
        {
            editor.TargetText = bad;
            Assert.NotNull(editor.TargetError);
        }

        editor.TargetText = "serwer.contoso.test";
        Assert.Null(editor.TargetError);
        Assert.True(editor.OkCommand.CanExecute(null));

        editor.SelectedType = DnsRecordType.MX;
        Assert.True(editor.IsMx);
        Assert.Equal("10", editor.PreferenceText);
        foreach (var bad in new[] { string.Empty, "x", "-1", "65536" })
        {
            editor.PreferenceText = bad;
            Assert.NotNull(editor.PreferenceError);
        }

        editor.PreferenceText = " 65535 ";
        Assert.True(editor.OkCommand.CanExecute(null));

        editor.SelectedType = DnsRecordType.SRV;
        Assert.True(editor.IsSrv);
        Assert.NotNull(editor.PortError);
        editor.TargetText = ".";
        Assert.Null(editor.TargetError);
        editor.PortText = "389";
        Assert.Null(editor.PortError);
        Assert.True(editor.OkCommand.CanExecute(null));
        editor.WeightText = string.Empty;
        Assert.NotNull(editor.WeightError);
        editor.WeightText = "100";

        editor.SelectedType = DnsRecordType.TXT;
        Assert.True(editor.IsText);
        Assert.False(editor.HasTarget);
        Assert.NotNull(editor.StringsError);
        editor.StringsText = new string('a', 256);
        Assert.NotNull(editor.StringsError);
        editor.StringsText = "v=spf1 -all\r\ndruga linia\r\n";
        Assert.Null(editor.StringsError);
        Assert.True(editor.OkCommand.CanExecute(null));
        editor.OkCommand.Execute(null);
        Assert.Equal(["v=spf1 -all", "druga linia"], Assert.IsType<DnsTextSpec>(editor.Result!.Spec).Strings);
    }

    [Fact]
    public async Task TheTtl_IsAWholeNumberOfSeconds_OrEmpty()
    {
        var harness = await DnsHarness.CreateAsync();
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, await ZoneAsync(harness, harness.Sample.ForwardZone), 3600);
        editor.AddressText = "192.0.2.60";

        foreach (var bad in new[] { "-1", "x", "1.5", "2147483648" })
        {
            editor.TtlText = bad;
            Assert.NotNull(editor.TtlError);
            Assert.False(editor.OkCommand.CanExecute(null));
        }

        editor.TtlText = "2147483647";
        Assert.Null(editor.TtlError);
        editor.TtlText = string.Empty;
        editor.OkCommand.Execute(null);
        Assert.Null(editor.Result!.TtlSeconds);
    }

    [Theory]
    [InlineData("*.sklep", true)]
    [InlineData("_http._tcp", true)]
    [InlineData("łódź", true)]
    [InlineData("@", true)]
    [InlineData("sklep.*", false)]
    [InlineData("zła nazwa", false)]
    [InlineData("-x", false)]
    [InlineData("inna.example.", false)]
    public async Task Names_AreCheckedAsTheZoneReadsThem(string name, bool valid)
    {
        var harness = await DnsHarness.CreateAsync();
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, await ZoneAsync(harness, harness.Sample.ForwardZone), 3600);
        editor.AddressText = "192.0.2.60";

        editor.Name = name;

        Assert.Equal(valid, editor.NameError is null);
        Assert.Equal(valid, editor.OkCommand.CanExecute(null));
        Assert.Equal(valid, editor.FullName.Length > 0);
    }

    [Fact]
    public async Task AChange_KeepsTheNameAndType_AndStartsWithTheData()
    {
        var harness = await DnsHarness.CreateAsync();
        var (zone, node) = await NodeAsync(harness, harness.Sample.ForwardZone, "waw-pc001");
        using var editor = Change(harness, zone, node, DnsRecordType.A);

        Assert.Equal("Change DNS record – contoso.test", editor.WindowTitle);
        Assert.True(editor.IsChange);
        Assert.False(editor.IsAdd);
        Assert.Equal(("waw-pc001", "waw-pc001.contoso.test"), (editor.Name, editor.FullName));
        Assert.Equal((DnsRecordType.A, "192.0.2.21", "1200"), (editor.SelectedType, editor.AddressText, editor.TtlText));
        editor.AddressText = "192.0.2.99";
        editor.OkCommand.Execute(null);

        var request = editor.Result!;
        Assert.Equal(DnsRecordOperation.Change, request.Operation);
        Assert.Equal("waw-pc001", request.NodeName);
        Assert.Equal(node.Records[0].Raw.ToArray(), request.OldValue.ToArray());
        Assert.Equal("Change DNS record waw-pc001.contoso.test (A)", request.Title);
    }

    [Fact]
    public async Task AChange_ReadsEveryTypeBackIntoItsFields()
    {
        var harness = await DnsHarness.CreateAsync();
        var forward = harness.Sample.ForwardZone;

        var (zone, mail) = await NodeAsync(harness, forward, "@");
        using (var mx = Change(harness, zone, mail, DnsRecordType.MX))
        {
            Assert.Equal(("10", "poczta.contoso.test."), (mx.PreferenceText, mx.TargetText));
        }

        var (_, service) = await NodeAsync(harness, forward, "_ldap._tcp");
        using (var srv = Change(harness, zone, service, DnsRecordType.SRV))
        {
            Assert.Equal(("0", "100", "389", "dc01.contoso.test."), (srv.PriorityText, srv.WeightText, srv.PortText, srv.TargetText));
        }

        var (_, alias) = await NodeAsync(harness, forward, "drukarka-łódź");
        using (var cname = Change(harness, zone, alias, DnsRecordType.CNAME))
        {
            Assert.Equal("waw-pc001.contoso.test.", cname.TargetText);
            Assert.True(cname.OkCommand.CanExecute(null));
        }

        var (_, notes) = await NodeAsync(harness, forward, "notatki");
        using var txt = Change(harness, zone, notes, DnsRecordType.TXT);
        Assert.Equal("Zażółć gęślą jaźń\nv=spf1 -all", txt.StringsText);
        txt.OkCommand.Execute(null);
        Assert.Equal(["Zażółć gęślą jaźń", "v=spf1 -all"], Assert.IsType<DnsTextSpec>(txt.Result!.Spec).Strings);
    }

    [Theory]
    [InlineData("a|")]
    [InlineData("a||b")]
    [InlineData("a||")]
    public async Task EmptyTxtStrings_SurviveAChangeOfTheTtl(string joined)
    {
        var harness = await DnsHarness.CreateAsync();
        var strings = joined.Split('|');
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "puste", [FakeDnsData.Txt(strings)]);
        var (zone, node) = await NodeAsync(harness, harness.Sample.ForwardZone, "puste");
        using var editor = Change(harness, zone, node, DnsRecordType.TXT);

        editor.TtlText = "60";
        editor.OkCommand.Execute(null);

        Assert.Equal(strings, Assert.IsType<DnsTextSpec>(editor.Result!.Spec).Strings);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheLabelsAndMessages()
    {
        var harness = await DnsHarness.CreateAsync();
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, await ZoneAsync(harness, harness.Sample.ForwardZone), 3600);
        Assert.Equal("IPv4 address", editor.AddressLabel);

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal("Dodaj rekord DNS – contoso.test", editor.WindowTitle);
        Assert.Equal("Adres IPv4", editor.AddressLabel);
        Assert.StartsWith("Podaj adres IPv4", editor.AddressError, StringComparison.Ordinal);
        Assert.Equal(DnsRecordType.A, editor.SelectedType);
    }

    [Fact]
    public async Task AnEndedSession_TurnsOkOff()
    {
        var harness = await DnsHarness.CreateAsync();
        using var editor = new DnsRecordEditorViewModel(harness.B2.Services, await ZoneAsync(harness, harness.Sample.ForwardZone), 3600);
        editor.AddressText = "192.0.2.60";
        Assert.True(editor.OkCommand.CanExecute(null));

        await harness.B2.Sessions.DisconnectAsync();

        Assert.True(editor.IsSessionEnded);
        Assert.False(editor.OkCommand.CanExecute(null));
        Assert.NotNull(editor.SessionEndedMessage);
    }

    [Fact]
    public async Task ToString_ShowsNoDirectoryData()
    {
        var harness = await DnsHarness.CreateAsync();
        var (zone, node) = await NodeAsync(harness, harness.Sample.ForwardZone, "waw-pc001");
        using var editor = Change(harness, zone, node, DnsRecordType.A);
        editor.OkCommand.Execute(null);

        foreach (var text in new[] { editor.ToString(), editor.Result!.ToString() })
        {
            Assert.DoesNotContain("waw", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("192.0.2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
