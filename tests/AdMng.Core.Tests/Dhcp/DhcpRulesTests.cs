using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Testing;

namespace AdMng.Core.Tests.Dhcp;

public class DhcpRulesTests
{
    private static DhcpScope Scope(DhcpScopeState state = DhcpScopeState.Active, string id = "192.0.2.0") =>
        new() { ScopeId = id, Name = "Biuro", State = state };

    private static DhcpScopeStatistics Statistics(long? free, long? used, double? percent = null, string id = "192.0.2.0") =>
        new() { ScopeId = id, AddressesFree = free, AddressesInUse = used, PercentageInUse = percent };

    [Theory]
    [InlineData(100L, 0L, null, null)]
    [InlineData(21L, 79L, null, null)]
    [InlineData(20L, 80L, null, DhcpFindingKind.ScopeNearlyFull)]
    [InlineData(1L, 99L, null, DhcpFindingKind.ScopeNearlyFull)]
    [InlineData(0L, 100L, null, DhcpFindingKind.ScopeFull)]
    [InlineData(0L, 0L, null, DhcpFindingKind.ScopeFull)] // no free address
    [InlineData(5L, 5L, 100d, DhcpFindingKind.ScopeFull)] // the server's percentage wins
    [InlineData(5L, 5L, 79.9d, null)]
    [InlineData(null, null, 81d, DhcpFindingKind.ScopeNearlyFull)]
    [InlineData(null, null, null, null)]
    [InlineData(null, 5L, null, null)]
    public void AnActiveScope_IsFullOrNearlyFull(long? free, long? used, double? percent, DhcpFindingKind? expected) =>
        Assert.Equal(expected, DhcpFindings.ForScope(Scope(), Statistics(free, used, percent))?.Kind);

    [Fact]
    public void ADisabledScope_GetsOnlyThat_AnUnknownStateNothing()
    {
        var disabled = DhcpFindings.ForScope(Scope(DhcpScopeState.Inactive), Statistics(0, 100))!;

        Assert.Equal((DhcpFindingKind.ScopeDisabled, DhcpFindingSeverity.Information), (disabled.Kind, disabled.Severity));
        Assert.Null(disabled.Utilisation);
        Assert.Null(DhcpFindings.ForScope(Scope(DhcpScopeState.Unknown), Statistics(0, 100)));
        Assert.Null(DhcpFindings.ForScope(Scope(), null));
    }

    [Fact]
    public void TheFindingsOfAServer_AreTheWorstFirst()
    {
        var server = FakeDhcpServer.Sample();

        var findings = DhcpFindings.ForScopes(server.Scopes, server.Statistics);

        Assert.Equal(
            [(DhcpFindingKind.ScopeFull, "198.51.100.0"), (DhcpFindingKind.ScopeNearlyFull, "192.0.2.0"), (DhcpFindingKind.ScopeDisabled, "203.0.113.0")],
            findings.Select(f => (f.Kind, f.ScopeId!)));
        Assert.Equal(90d, findings[1].Utilisation);
        Assert.Equal(10, findings[1].AddressesFree);
        Assert.Equal("Biuro Kraków", findings[1].ScopeName);
    }

    [Theory]
    [InlineData(RemoteErrorKind.Unreachable, true)]
    [InlineData(RemoteErrorKind.Timeout, true)]
    [InlineData(RemoteErrorKind.WinRmNotAvailable, true)]
    [InlineData(RemoteErrorKind.AccessDenied, false)]
    [InlineData(RemoteErrorKind.AuthenticationFailed, false)]
    [InlineData(RemoteErrorKind.NotSupported, false)]
    [InlineData(RemoteErrorKind.Failed, false)]
    [InlineData(RemoteErrorKind.Cancelled, false)]
    public void ServerNotAnswering_IsOnlyAFailureToAnswer(RemoteErrorKind kind, bool expected)
    {
        var finding = DhcpFindings.ForFailure("dhcp01.contoso.test", kind);

        Assert.Equal(expected, finding is not null);
        Assert.Equal(expected, DhcpFindings.IsNoAnswer(kind));
        if (finding is not null)
        {
            Assert.Equal((DhcpFindingKind.ServerNotAnswering, DhcpFindingSeverity.Error, "dhcp01.contoso.test"), (finding.Kind, finding.Severity, finding.ServerName));
        }
    }

    [Theory]
    [InlineData(DhcpComputerState.Missing, true)]
    [InlineData(DhcpComputerState.NotChecked, false)]
    [InlineData(DhcpComputerState.NoName, false)]
    [InlineData(DhcpComputerState.Found, false)]
    [InlineData(DhcpComputerState.Disabled, false)]
    public void AServerWithoutAComputer_IsAWarning(DhcpComputerState state, bool expected)
    {
        var finding = DhcpFindings.ForServer(new AuthorizedDhcpServer { Name = "dhcp01.contoso.test", ComputerState = state });

        Assert.Equal(expected, finding is not null);
        if (finding is not null)
        {
            Assert.Equal((DhcpFindingKind.ServerWithoutComputer, DhcpFindingSeverity.Warning), (finding.Kind, finding.Severity));
        }
    }

    [Theory]
    [InlineData(10L, 30L, null, 75d)]
    [InlineData(10L, 30L, 12.5d, 12.5d)]
    [InlineData(10L, 30L, double.NaN, 75d)]
    [InlineData(10L, 30L, -1d, 75d)]
    [InlineData(0L, 0L, null, null)]
    [InlineData(null, 30L, null, null)]
    public void Utilisation_IsTheServersPercentage_ElseComputed(long? free, long? used, double? percent, double? expected) =>
        Assert.Equal(expected, Statistics(free, used, percent).Utilisation);

    [Fact]
    public void Options_ComeInTheMainOrder_ThenByNumber()
    {
        var values = new[] { 42, 51, 3, 150, 6, 15, 1 }.Select(id => new DhcpOptionValue { OptionId = id });

        Assert.Equal([3, 6, 15, 51, 1, 42, 150], DhcpOptions.Order(values).Select(v => v.OptionId));
        Assert.True(DhcpOptions.IsMain(DhcpOptions.DnsDomain));
        Assert.False(DhcpOptions.IsMain(42));
    }

    [Fact]
    public void EffectiveOptions_AreTheServersReplacedByTheScopes_PerClass()
    {
        var server = FakeDhcpServer.Sample();
        var vendor = new DhcpOptionValue { OptionId = 15, VendorClass = "MSFT 5.0", Values = ["msft.contoso.test"] };

        var effective = DhcpOptions.Effective([.. server.ServerOptions, vendor], server.ScopeOptions["192.0.2.0"]);

        // The vendor class's value comes after every standard one.
        Assert.Equal(
            [(3, DhcpOptionOrigin.Scope), (6, DhcpOptionOrigin.Server), (15, DhcpOptionOrigin.Scope), (42, DhcpOptionOrigin.Server), (15, DhcpOptionOrigin.Server)],
            effective.Select(e => (e.Option.OptionId, e.Origin)));
        Assert.Equal("krakow.contoso.test", Assert.Single(effective[2].Option.Values));
        Assert.Equal("msft.contoso.test", Assert.Single(effective[4].Option.Values));
    }

    [Fact]
    public void ANumberOfAVendorClass_IsNotAStandardOption()
    {
        var values = new[]
        {
            new DhcpOptionValue { OptionId = 3, VendorClass = "MSFT 5.0" }, // not the router
            new DhcpOptionValue { OptionId = 42 },
            new DhcpOptionValue { OptionId = 6, PolicyName = "Telefony" },
            new DhcpOptionValue { OptionId = 6, UserClass = "Laboratorium" },
            new DhcpOptionValue { OptionId = 6 },
            new DhcpOptionValue { OptionId = 1, VendorClass = "Alfa" },
        };

        Assert.Equal(
            [(6, (string?)null, (string?)null, (string?)null), (6, null, null, "Telefony"), (6, null, "Laboratorium", null), (42, null, null, null),
                (1, "Alfa", null, null), (3, "MSFT 5.0", null, null)],
            DhcpOptions.Order(values).Select(v => (v.OptionId, v.VendorClass, v.UserClass, v.PolicyName)));
        Assert.False(DhcpOptions.IsStandard(values[0]));
        Assert.True(DhcpOptions.IsStandard(values[2]));
    }

    [Fact]
    public void TextsChosenByOthers_ArePrintable_AndToStringCarriesNoValue()
    {
        var lease = new DhcpLease { IPAddress = "192.0.2.1", HostName = "pc\u202egpj.exe", Description = "a\r\nb" };
        var reservation = new DhcpReservation { IPAddress = "192.0.2.1", Name = "tajne", ClientId = "00-15-5d-01-02-03" };
        var scope = new DhcpScope { ScopeId = "192.0.2.0", Name = "a\tb" };
        var option = new DhcpOptionValue { OptionId = 3, Values = ["a\0"] };
        var statistics = new DhcpScopeStatistics { ScopeId = "192.0.2.0", AddressesFree = 1 };
        var effective = new DhcpEffectiveOption(option, DhcpOptionOrigin.Server);
        var entry = new DhcpClientEntry { IPAddress = "192.0.2.1", ScopeId = "192.0.2.0", Lease = lease, Reservation = reservation };
        var batch = new DhcpLeaseBatch { ScopeId = "192.0.2.0", Entries = [entry] };
        var finding = new DhcpFinding { Kind = DhcpFindingKind.ScopeFull, ScopeName = "tajne" };

        Assert.DoesNotContain('\u202e', lease.HostName!);
        Assert.Equal(@"a\013\010b", lease.Description);
        Assert.Equal(@"a\009b", scope.Name);
        Assert.Equal(@"a\000", Assert.Single(option.Values));
        Assert.Null(new DhcpLease { IPAddress = "192.0.2.1", HostName = string.Empty }.HostName);

        foreach (var value in new object[] { lease, reservation, scope, option, statistics, effective, entry, batch, finding, DhcpLeaseQuery.Parse("tajne") })
        {
            var text = value.ToString()!;
            Assert.DoesNotContain("192.0.2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("tajne", text, StringComparison.Ordinal);
            Assert.DoesNotContain("00-15-5d", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
