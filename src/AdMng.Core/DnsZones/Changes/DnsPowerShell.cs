using System.Globalization;
using AdMng.Core.Batch;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>
/// The cmdlets of the <c>DnsServer</c> module that do what a DNS step does, for the PowerShell tab
/// (docs/dev/n2-dns-writes.md 4). A reference only: they talk to the DNS service of the DC, the program writes over LDAP. A
/// change is a remove and an add.
/// </summary>
public static class DnsPowerShell
{
    public const string Module = "DnsServer";

    private const string Remove = "Remove-DnsServerResourceRecord";

    /// <summary>The commands of <paramref name="change"/>; <paramref name="server"/> is the DC of the plan.</summary>
    public static PowerShellEquivalent Of(DnsRecordChange change, string? server)
    {
        ArgumentNullException.ThrowIfNull(change);
        var commands = new List<PowerShellCommand>();
        foreach (var value in change.Removed)
        {
            var record = DnsRecordParser.Parse(value.Span);
            if (record.Type != DnsRecordType.Tombstone)
            {
                commands.Add(RemoveCommand(change, record, server));
            }
        }

        foreach (var value in change.Added)
        {
            var record = DnsRecordParser.Parse(value.Span);
            if (record.Type != DnsRecordType.Tombstone)
            {
                commands.Add(AddCommand(change, record, server));
            }
        }

        return new PowerShellEquivalent(commands);
    }

    private static PowerShellCommand RemoveCommand(DnsRecordChange change, DnsRecord record, string? server)
    {
        var spec = DnsRecordSpec.TryDecode(record);
        if (spec is null)
        {
            return Warning("A record of this name cannot be removed by a DnsServer cmdlet without removing others; use the DNS console.");
        }

        if (spec is DnsTextSpec { Strings.Count: > 1 } strings)
        {
            return DnsCmd("RecordDelete", change, server, [.. strings.Strings, "/f"]);
        }

        var data = spec switch
        {
            DnsAddressSpec address => PowerShellParameter.Literal("RecordData", address.Address.ToString()),
            DnsHostSpec host => PowerShellParameter.Literal("RecordData", host.Target),
            DnsMxSpec mx => PowerShellParameter.Literals("RecordData", [Text(mx.Preference), mx.Exchange]),
            DnsSrvSpec srv => PowerShellParameter.Literals("RecordData", [Text(srv.Priority), Text(srv.Weight), Text(srv.Port), srv.Target]),
            DnsTextSpec text => PowerShellParameter.Literal("RecordData", text.Strings[0]),
            _ => throw new InvalidOperationException("Unsupported record data."),
        };
        return Cmdlet(Remove, change, server, PowerShellParameter.Literal("RRType", record.TypeName), data, PowerShellParameter.Switch("Force"));
    }

    private static PowerShellCommand AddCommand(DnsRecordChange change, DnsRecord record, string? server)
    {
        var spec = DnsRecordSpec.TryDecode(record);
        if (spec is null)
        {
            return Warning("A record of this name cannot be added by a DnsServer cmdlet; use the DNS console.");
        }

        if (spec is DnsTextSpec { Strings.Count: > 1 } strings)
        {
            return DnsCmd("RecordAdd", change, server, strings.Strings);
        }

        var ttl = PowerShellParameter.Literal("TimeToLive", record.Ttl.ToString("c", CultureInfo.InvariantCulture));
        return spec switch
        {
            DnsAddressSpec { Type: DnsRecordType.A } address => Cmdlet("Add-DnsServerResourceRecordA", change, server,
                PowerShellParameter.Literal("IPv4Address", address.Address.ToString()), ttl),
            DnsAddressSpec address => Cmdlet("Add-DnsServerResourceRecordAAAA", change, server,
                PowerShellParameter.Literal("IPv6Address", address.Address.ToString()), ttl),
            DnsHostSpec { Type: DnsRecordType.CNAME } host => Cmdlet("Add-DnsServerResourceRecordCName", change, server,
                PowerShellParameter.Literal("HostNameAlias", host.Target), ttl),
            DnsHostSpec host => Cmdlet("Add-DnsServerResourceRecordPtr", change, server,
                PowerShellParameter.Literal("PtrDomainName", host.Target), ttl),
            DnsMxSpec mx => Cmdlet("Add-DnsServerResourceRecordMX", change, server,
                PowerShellParameter.Literal("MailExchange", mx.Exchange), PowerShellParameter.Number("Preference", mx.Preference), ttl),
            DnsSrvSpec srv => Cmdlet("Add-DnsServerResourceRecord", change, server,
                PowerShellParameter.Switch("Srv"), PowerShellParameter.Literal("DomainName", srv.Target),
                PowerShellParameter.Number("Priority", srv.Priority), PowerShellParameter.Number("Weight", srv.Weight),
                PowerShellParameter.Number("Port", srv.Port), ttl),
            DnsTextSpec text => Cmdlet("Add-DnsServerResourceRecord", change, server,
                PowerShellParameter.Switch("Txt"), PowerShellParameter.Literal("DescriptiveText", text.Strings[0]), ttl),
            _ => throw new InvalidOperationException("Unsupported record data."),
        };
    }

    private static PowerShellCommand Cmdlet(string name, DnsRecordChange change, string? server, params PowerShellParameter[] data)
    {
        var parameters = new List<PowerShellParameter>();
        if (!string.IsNullOrEmpty(server))
        {
            parameters.Add(new PowerShellParameter("ComputerName", null, PowerShellValueKind.Server));
        }

        parameters.Add(PowerShellParameter.Literal("ZoneName", change.ZoneName));
        parameters.Add(PowerShellParameter.Literal("Name", change.NodeName));
        parameters.AddRange(data);
        return new PowerShellCommand(name, parameters) { Module = Module };
    }

    /// <summary>A TXT record of several strings: the cmdlets write one string, <c>dnscmd</c> writes them all.</summary>
    private static PowerShellCommand DnsCmd(string verb, DnsRecordChange change, string? server, IReadOnlyList<string> arguments)
    {
        var parameters = new List<PowerShellParameter>();
        if (!string.IsNullOrEmpty(server))
        {
            parameters.Add(PowerShellParameter.Positional("server", server));
        }

        // Positional, not switches: dnscmd takes its options with a slash.
        parameters.Add(PowerShellParameter.Positional("verb", "/" + verb));
        parameters.Add(PowerShellParameter.Positional("zone", change.ZoneName));
        parameters.Add(PowerShellParameter.Positional("name", change.NodeName));
        parameters.Add(PowerShellParameter.Positional("type", "TXT"));
        parameters.AddRange(arguments.Select(a => PowerShellParameter.Positional("argument", a)));
        return new PowerShellCommand("dnscmd", parameters)
        {
            Module = string.Empty,
            Comment = "A TXT record of several strings: the DnsServer cmdlets write one string only.",
        };
    }

    private static PowerShellCommand Warning(string text) =>
        new("Write-Warning", [PowerShellParameter.Positional("message", text)]) { Module = string.Empty };

    private static string Text(ushort value) => value.ToString(CultureInfo.InvariantCulture);
}
