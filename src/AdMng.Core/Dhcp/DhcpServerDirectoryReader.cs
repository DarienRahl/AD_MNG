using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Dhcp;

/// <summary>
/// Reads the DHCP servers authorised in AD (docs/dev/n4-dhcp-read.md 2.1, 2.2): the <c>dHCPClass</c> objects of
/// <c>CN=NetServices</c> in the configuration partition of the session's DC, merged by server name, then the computer
/// object of each name. Nothing is written and no server is contacted.
/// </summary>
public static class DhcpServerDirectoryReader
{
    /// <summary>The object that lists the servers and is no server itself.</summary>
    private const string RootName = "DhcpRoot";

    private const string ServerClass = "dHCPClass";
    private const string ServersAttribute = "dhcpServers";

    /// <summary>Host names per computer search.</summary>
    internal const int LookupBatchSize = 50;

    private static readonly string[] ServerAttributes = [Attr.Name, ServersAttribute];

    private static readonly string[] ComputerAttributes = [Attr.DnsHostName, Attr.UserAccountControl];

    /// <summary>
    /// Reads the list. A missing container gives an empty list with a note; other errors of that read (access denied among
    /// them) propagate. The computer lookup never loses the list: what it cannot tell is "not checked".
    /// </summary>
    /// <param name="reader">The window's session (its DC).</param>
    /// <param name="openCatalog">
    /// Opens the global catalog of the same DC, read only, or returns null. Called only when the DC is a ready global
    /// catalog and a name is not found in the domain; the caller owns the reader it returns.
    /// </param>
    /// <param name="pageSize">The page size of the searches.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<DhcpServerList> ReadAsync(
        IDirectoryReader reader,
        Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        cancellationToken.ThrowIfCancellationRequested();

        var container = DistinguishedName.Parse(reader.Info.ConfigurationNamingContext)
            .Child("CN", "Services")
            .Child("CN", "NetServices")
            .ToString();
        var search = new DirectorySearch
        {
            BaseDn = container,
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.Equal(Attr.ObjectClass, ServerClass),
            Attributes = ServerAttributes,
            PageSize = pageSize,
        };

        var listed = new List<Listing>();
        var unreadable = 0;
        try
        {
            await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                var objectName = (obj.GetString(Attr.Name) ?? obj.Dn.Name).TrimEnd('.');
                var serverName = objectName.Equals(RootName, StringComparison.OrdinalIgnoreCase) ? null : DhcpText.Clean(objectName);

                // A server object is a server even with no value at all; an address as its name is an address.
                if (serverName is not null)
                {
                    listed.Add(Listing.Of(serverName, null, obj.DistinguishedName));
                }

                foreach (var value in await ValuesAsync(reader, obj, cancellationToken).ConfigureAwait(false))
                {
                    var parsed = DhcpServerValues.Parse(value);
                    if (parsed.IsUnreadable)
                    {
                        unreadable++;
                        continue;
                    }

                    var name = parsed.ServerName ?? serverName;
                    if (name is not null || parsed.Address is not null)
                    {
                        listed.Add(Listing.Of(name, parsed.Address, obj.DistinguishedName));
                    }
                }
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new DhcpServerList { IsContainerMissing = true };
        }

        var servers = Merge(listed);
        var lookup = await LookUpAsync(reader, openCatalog, servers, pageSize, cancellationToken).ConfigureAwait(false);
        return new DhcpServerList
        {
            Servers = [.. servers.Select(server => WithComputer(server, lookup, reader.Info.DomainDnsName))],
            UnreadableValues = unreadable,
            IsComputerLookupFailed = lookup.DomainFailed,
            IsCatalogUnavailable = lookup.CatalogFailed,
        };
    }

    private static async Task<IReadOnlyList<string>> ValuesAsync(IDirectoryReader reader, DirectoryObject obj, CancellationToken cancellationToken)
    {
        if (!obj.TryGet(ServersAttribute, out var values))
        {
            return [];
        }

        // A ranged answer ("dhcpServers;range=0-1499") is not the whole attribute; "…;range=0-*" is.
        if (!values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase) || values.Name.EndsWith("-*", StringComparison.Ordinal))
        {
            return values.Strings;
        }

        var all = new List<string>();
        await foreach (var value in reader.GetAllValuesAsync(obj.DistinguishedName, ServersAttribute, cancellationToken).ConfigureAwait(false))
        {
            all.Add(value);
        }

        return all;
    }

    /// <summary>
    /// Entries with a name merge by it (case ignored); an entry without one joins the server that has its address, else
    /// stands alone.
    /// </summary>
    private static List<AuthorizedDhcpServer> Merge(List<Listing> listed)
    {
        var named = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<Entry>();
        foreach (var listing in listed.Where(l => l.Name is not null))
        {
            if (!named.TryGetValue(listing.Name!, out var entry))
            {
                entry = new Entry(listing.Name);
                named.Add(listing.Name!, entry);
                entries.Add(entry);
            }

            entry.Add(listing);
        }

        foreach (var listing in listed.Where(l => l.Name is null))
        {
            var entry = entries.FirstOrDefault(e => e.Addresses.Contains(listing.Address!));
            if (entry is null)
            {
                entry = new Entry(null);
                entries.Add(entry);
            }

            entry.Add(listing);
        }

        return [.. entries
            .Select(entry => new AuthorizedDhcpServer
            {
                Name = entry.Name,
                Addresses = [.. entry.Addresses.Order(DhcpAddresses.Comparer)],
                ListedIn = entry.ListedIn,
                ComputerState = entry.Name is null ? DhcpComputerState.NoName : DhcpComputerState.NotChecked,
            })
            .OrderBy(server => server.Name is null)
            .ThenBy(server => server.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(server => server.Addresses.Count > 0 ? server.Addresses[0] : null, DhcpAddresses.Comparer)];
    }

    private static async Task<Lookup> LookUpAsync(
        IDirectoryReader reader,
        Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog,
        IReadOnlyList<AuthorizedDhcpServer> servers,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var lookup = new Lookup();
        var names = servers.Select(server => server.HostName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0)
        {
            return lookup;
        }

        try
        {
            foreach (var batch in names.Chunk(LookupBatchSize))
            {
                await SearchComputersAsync(reader, reader.Info.DefaultNamingContext, batch, pageSize, lookup, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DirectoryException)
        {
            cancellationToken.ThrowIfCancellationRequested(); // a failure after Stop is the stop
            lookup.DomainFailed = true;
            return lookup;
        }

        var elsewhere = names.Where(name => !lookup.Computers.ContainsKey(name)).ToList();
        if (elsewhere.Count > 0 && openCatalog is not null && reader.Info.IsGlobalCatalogReady == true)
        {
            await SearchCatalogAsync(openCatalog, elsewhere, pageSize, lookup, cancellationToken).ConfigureAwait(false);
        }

        return lookup;
    }

    private static async Task SearchCatalogAsync(
        Func<CancellationToken, Task<IDirectoryReader?>> openCatalog,
        IReadOnlyList<string> names,
        int pageSize,
        Lookup lookup,
        CancellationToken cancellationToken)
    {
        try
        {
            if (await openCatalog(cancellationToken).ConfigureAwait(false) is not { } catalog)
            {
                return;
            }

            // The empty base is the whole catalog; a server that refuses it gets the forest root.
            var baseDn = string.Empty;
            foreach (var batch in names.Chunk(LookupBatchSize))
            {
                try
                {
                    await SearchComputersAsync(catalog, baseDn, batch, pageSize, lookup, cancellationToken).ConfigureAwait(false);
                }
                catch (DirectoryException ex) when (baseDn.Length == 0 && ex.Kind is DirectoryErrorKind.NoSuchObject
                    or DirectoryErrorKind.UnwillingToPerform or DirectoryErrorKind.InvalidSyntax or DirectoryErrorKind.Referral)
                {
                    baseDn = catalog.Info.RootDomainNamingContext ?? catalog.Info.DefaultNamingContext;
                    await SearchComputersAsync(catalog, baseDn, batch, pageSize, lookup, cancellationToken).ConfigureAwait(false);
                }

                lookup.Searched.UnionWith(batch);
            }
        }
        catch (Exception ex) when (ex is DirectoryException or NotSupportedException or ObjectDisposedException)
        {
            // What opening or searching a global catalog can fail with.
            cancellationToken.ThrowIfCancellationRequested();
            lookup.CatalogFailed = true;
        }
    }

    private static async Task SearchComputersAsync(
        IDirectoryReader reader,
        string baseDn,
        IReadOnlyList<string> names,
        int pageSize,
        Lookup lookup,
        CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectCategory, ObjectClasses.Computer),
                LdapFilter.Or(names.Select(name => LdapFilter.Equal(Attr.DnsHostName, name)))),
            Attributes = ComputerAttributes,
            PageSize = pageSize,
        };
        await foreach (var computer in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (computer.GetString(Attr.DnsHostName) is not { } host)
            {
                continue;
            }

            var key = host.TrimEnd('.');
            if (!lookup.Computers.TryGetValue(key, out var found))
            {
                found = [];
                lookup.Computers.Add(key, found);
            }

            found.Add((computer.DistinguishedName, (UserAccountControl)(computer.GetInt32(Attr.UserAccountControl) ?? 0)));
        }
    }

    private static AuthorizedDhcpServer WithComputer(AuthorizedDhcpServer server, Lookup lookup, string domainDnsName)
    {
        if (server.HostName is not { } host)
        {
            return server;
        }

        if (lookup.Computers.TryGetValue(host, out var computers))
        {
            // An enabled domain controller first, then any enabled object, then a disabled one.
            var enabled = computers.Where(c => !c.Flags.HasFlag(UserAccountControl.AccountDisable)).ToList();
            var controller = enabled.FirstOrDefault(c => (c.Flags & (UserAccountControl.ServerTrustAccount | UserAccountControl.PartialSecretsAccount)) != 0);
            return controller.Dn is not null
                ? server with { ComputerState = DhcpComputerState.DomainController, ComputerDn = controller.Dn }
                : enabled.Count > 0
                    ? server with { ComputerState = DhcpComputerState.Found, ComputerDn = enabled[0].Dn }
                    : server with { ComputerState = DhcpComputerState.Disabled, ComputerDn = computers[0].Dn };
        }

        // "Missing" only when the search that would have found it was made: the catalog for any name, the domain for a name
        // directly in the domain's DNS domain. A single label cannot be matched against a DNS host name at all.
        var dot = host.IndexOf('.', StringComparison.Ordinal);
        var ofThisDomain = dot > 0 && host[(dot + 1)..].Equals(domainDnsName, StringComparison.OrdinalIgnoreCase);
        var missing = !lookup.DomainFailed && dot > 0 && (ofThisDomain || lookup.Searched.Contains(host));
        return missing ? server with { ComputerState = DhcpComputerState.Missing } : server;
    }

    private readonly record struct Listing(string? Name, string? Address, string Dn)
    {
        /// <summary>A name that is an address counts as the address.</summary>
        public static Listing Of(string? name, string? address, string dn)
        {
            if (name is not null && DhcpAddresses.TryParse(name, out _))
            {
                return new Listing(null, address ?? name, dn);
            }

            return new Listing(string.IsNullOrEmpty(name) ? null : name, address, dn);
        }
    }

    private sealed class Entry(string? name)
    {
        public string? Name { get; } = name;

        public List<string> Addresses { get; } = [];

        public List<string> ListedIn { get; } = [];

        public void Add(Listing listing)
        {
            if (listing.Address is { } address && !Addresses.Contains(address))
            {
                Addresses.Add(address);
            }

            if (!ListedIn.Contains(listing.Dn, StringComparer.OrdinalIgnoreCase))
            {
                ListedIn.Add(listing.Dn);
            }
        }
    }

    private sealed class Lookup
    {
        /// <summary>The computer objects by DNS host name (no trailing dot).</summary>
        public Dictionary<string, List<(string Dn, UserAccountControl Flags)>> Computers { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The names the global catalog was asked about successfully.</summary>
        public HashSet<string> Searched { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool DomainFailed { get; set; }

        public bool CatalogFailed { get; set; }
    }
}
