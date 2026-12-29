# Track N – DNS and DHCP

Design note. Roadmap: [README – Track N](../../README.md#track-n--dns-and-dhcp-). This note covers the first stage,
**N1a: read-only DNS zones and records**. It changes nothing in the directory.

## 1. Scope

### 1.1 What N1a does

All reads go over LDAP to the window's domain controller.

- Finds the DNS partitions of the forest: `DomainDnsZones`, `ForestDnsZones`, custom application partitions and the
  older `CN=MicrosoftDNS,CN=System` container of the window's domain.
- Lists the AD-integrated zones with their properties: type, dynamic updates, aging and its intervals, scavenging
  servers, target servers of conditional forwarders, owner of the zone object.
- Reads the records of one zone, streamed: name, type, data, TTL, timestamp or *static*, owner of the node.
- Marks stale records (section 3.3) and lists records deleted by the DNS server (tombstones).
- Searches all zones by name, IP address and record type.
- Core code, Presentation view models and services, tests. Nothing visible (section 5.3).

### 1.2 What N1a leaves for later

- **N1b**: DNS security review from LDAP (ACLs of zones and nodes through the U4 engine, `*` and `wpad` records,
  nonsecure updates, DnsAdmins, DnsUpdateProxy), U4b delegations in DNS zones, the DC locator check, records of a
  computer and the jump from a record to its computer, reverse zones against the K1 subnets, showing the zone ACL.
  The security review is designed in [n1b-dns-security.md](n1b-dns-security.md).
- **Views**: built after the Certificates window (section 10), except the "DNS" tree node, an icon of its own and a
  saved column layout.
- **N2 and later**: every write, DNS server calls (RPC, CIM), DHCP. Record changes are designed in
  [n2-dns-writes.md](n2-dns-writes.md).
- Deleted zones and nodes (AD Recycle Bin, phase 4). Zone scopes.

## 2. What is read

One session, one DC (rule 4). No referrals are followed. Every DN is built with `DistinguishedName`, every filter with
`LdapFilter` (rule 3). Paged searches use the page size of the settings.

### 2.1 Partitions

One-level search of `CN=Partitions,<configuration NC>` for `crossRef` objects with the `systemFlags` bit 0x1 (a naming
context), attributes `nCName`, `systemFlags`, `msDS-NC-Replica-Locations`. Domain partitions (bit 0x2), configuration and
schema are skipped. Every remaining `nCName` is an application partition. `DC=DomainDnsZones,…` and
`DC=ForestDnsZones,…` are recognized by their first RDN. Each domain of a forest has its own `DomainDnsZones`.

For each partition: a base read of the partition head, then of `CN=MicrosoftDNS,<partition>`.

| Result | Meaning |
|---|---|
| head: referral or not found | not held by this DC; show the DCs from `msDS-NC-Replica-Locations` |
| head: access denied | shown as not readable |
| container absent | custom partition: not a DNS partition, silently skipped |
| container present | a DNS partition |

A custom partition that is not held, or may not be read, is not known to be a DNS partition (telephony and applications
have partitions too). Its note says so, and it is not counted among the DNS partitions that are missing.
`DomainDnsZones`, `ForestDnsZones` and the `CN=System` container are DNS partitions by their names.

The older container `CN=MicrosoftDNS,CN=System,<domain>` is read the same way. When absent it is skipped. The program
never changes the DC by itself.

### 2.2 Zones

One-level search below each container, `(objectClass=dnsZone)`. Attributes: `name`, `dNSProperty`,
`nTSecurityDescriptor` with the SD flags control **owner only**.

`DirectorySearch.ReadSecurityDescriptor` asks for owner, group and DACL. `DirectorySearch.SecurityDescriptorParts`
(shared with the permission options, [p5-acl.md](p5-acl.md)) sends the control with exactly the parts set, and
`LdapDirectorySession` passes it on. Owner only costs about 50 bytes per entry.

The kind of a zone comes from its name and type: forward, reverse (`in-addr.arpa`, `ip6.arpa`), conditional forwarder
(type 4), stub (3), root hints (`RootDNSServers`), trust anchors (`..TrustAnchors`), being deleted (`..Deleted-…`).

### 2.3 Records

One-level search below a zone, `(objectClass=dnsNode)`. Attributes: `name`, `dnsRecord`, `dNSTombstoned`,
`nTSecurityDescriptor` (owner only). `@` is the zone itself. A name such as `_ldap._tcp.dc` is one node. In
`RootDNSServers` the node names are full names.

- A name search adds `name` *contains* the first label of the text to the filter; none when the zone part of the name
  alone contains the text. The full name is checked in memory.
- Address and type are inside the binary value, so they are checked in memory while the stream runs.
- An address search matches `A` / `AAAA` data and `PTR` nodes whose reverse name is the address. A search for the `PTR`
  records of an address reads only the reverse zones that cover it, and there only that one node.
- A zone that cannot be read during a search (access denied, deleted meanwhile) is counted and skipped.
- A node with no value and no tombstone is counted, not listed. The count is shown as a note: the node has no records,
  or the account may not read them.
- A node with more than 1 500 values comes back ranged (`dnsRecord;range=…`). Ranged retrieval in this program returns
  text only, so such a node is marked *truncated*. N1a does not read the rest. A search counts every truncated node it
  reads, also one with no matching record, and says so.
- `dnsRecord` and `dNSProperty` are always read as bytes, also when the schema could not be read at connect.

Owner SIDs become names with `TrusteeNames.ResolveAsync` (domain partition only; other SIDs stay SIDs).

### 2.4 Memory only

Zones, records, addresses, owners and search results live in the view models. A session change, F5, closing the tab or
another search drops them. Nothing is cached between tabs. The only file is a CSV the operator asks for (rule 1).

## 3. Decoding (`MS-DNSP`)

Pure code in Core. It never throws on bad input. What it cannot decode it keeps byte for byte.

### 3.1 `dnsRecord`

24-byte header: data length (2), type (2), version (1), rank (1), flags (2), serial (4), TTL (4, **big-endian**),
reserved (4), timestamp (4, hours since 1601-01-01 UTC, 0 = static). Other header fields are little-endian. Domain names
in the data are `DNS_COUNT_NAME` (length, label count, labels, zero byte), also where the RPC structures of `MS-DNSP`
2.2.2.2.4 use `DNS_RPC_NAME` (its section "dnsRecord in the Directory Server"). Numbers in the data are big-endian,
except a tombstone (type 0), which holds a little-endian FILETIME.

Types with a text form: A, AAAA, NS, CNAME, PTR, DNAME, MD, MF, MB, MG, MR, SOA, MX, AFSDB, RT, SRV, TXT, HINFO, X25,
ISDN, MINFO, RP, NAPTR, DS, DNSKEY, RRSIG, NSEC, NSEC3 (SHA-1 only; another algorithm stays bytes), NSEC3PARAM, TLSA,
DHCID. Other known types show their name and
the bytes. An unknown type is `TYPE<n>` with `\# <length> <hex>` (RFC 3597). Control characters in names and texts are
escaped as `\DDD`, because anyone who may register a record chooses them.

### 3.2 `dNSProperty`

Data length (4), name length (4), flag (4), version (4), id (4), data, then a name field that is ignored (Samba writes
4 bytes). Ids read: zone type 0x01, dynamic updates 0x02, no-refresh 0x10 and refresh 0x20 (hours), aging state 0x40,
aging enabled time 0x12 (hours since 1601), scavenging servers 0x11 and 0x90, master servers 0x81 and 0x91. Addresses are
`IP4_ARRAY` or `DNS_ADDR_ARRAY`. An empty or short property is ignored. Unknown ids are kept.

### 3.3 Stale records

A record is stale when all of these hold: aging is on for the zone; the record has a timestamp; now is past
*timestamp + no-refresh + refresh*; now is past the zone's "can be scavenged after" time. The date shown is the later of
the two. Missing intervals count as 168 hours. With aging off nothing is marked stale.

## 4. Test lab – the lab has no DNS zones today

`setup-samba-dc.sh` provisions with `--dns-backend=NONE`: no DNS partitions, no zones, no `DnsAdmins`. Tried on
2026-12-25 on the lab DC:

- `samba_upgradedns --dns-backend=SAMBA_INTERNAL` adds both partitions, the zones `<domain>`, `_msdcs.<forest>`, root
  hints and the DC's records. It needs `DnsAdmins` first (`samba.provision.sambadns.add_dns_accounts`; without it the
  tool fails while reading the provision) and an interface other than loopback (`--option="interfaces=<IPv4> lo"`).
- The zone RPC works on `127.0.0.1` without a DNS server: `samba-tool dns zonecreate|add|delete`.
- LDAP accepts a tombstoned node and a zone of type 4 written by hand.
- No `CN=MicrosoftDNS,CN=System` container appears.

So N1a adds **`tools/testlab/add-dns-zones.sh`** (test lab only, idempotent, like `add-card-schema.sh`). The main lab
stays as it is, because `DnsAdmins` would change other tests. CI runs the DNS lab tests in the existing extra-lab job
(`card-lookup-lab`) after that script, with `ADMNG_TEST_DNS_ZONES=required`. Without the zones the tests skip.

## 5. Contracts

The namespace is `DnsZones`, **not `Dns`**: a namespace `AdMng.….Dns` hides `System.Net.Dns`, which the code uses.
Types with directory values override `ToString()` with the type and counts only.

### 5.1 Core – `AdMng.Core.DnsZones`

| Type | Role |
|---|---|
| `DnsRecordType`, `DnsRecordTypes` | record type numbers; their names and `TryParse` (also `TYPE<n>`) |
| `DnsRecord`, `DnsRecordData` | header fields, raw bytes, decoded data (address, name, SRV, SOA, tombstone, other text, raw) with its text form |
| `DnsRecordParser` | `dnsRecord` bytes to `DnsRecord` |
| `DnsZoneProperties`, `DnsZoneType`, `DnsDynamicUpdate` | parsed `dNSProperty` |
| `DnsAging` | stale state and the scavenging date for a record, zone properties and a clock |
| `DnsPartition`, `DnsPartitionKind`, `DnsPartitionStatus` | a partition or container and what happened reading it |
| `DnsZone`, `DnsZoneKind`, `DnsZoneCatalog` | zones of all partitions |
| `DnsZoneCatalogReader` | `ReadAsync(IDirectoryReader, pageSize, CancellationToken)`; `ReadZoneAsync(reader, zone DN, …)` for one zone |
| `DnsNode` | node name and DN, records, tombstoned, truncated, owner SID |
| `DnsNodeReader`, `DnsNodeCounters` | `ReadAsync(reader, zone, name text, pageSize, counters, …)` as `IAsyncEnumerable<DnsNode>`; listed, empty and truncated nodes counted |
| `DnsSearchQuery` | text, address and type, all of which must match; `Matches(node, record)`, `ReverseName(address)`, `TryParseAddress` (four-part IPv4 or IPv6 only) |
| `DnsSearchHit`, `DnsZoneSearch`, `DnsSearchProgress` | search over zones as `IAsyncEnumerable<DnsSearchHit>`; progress per zone and page; failed zones, empty nodes and truncated nodes counted |

### 5.2 Presentation – `AdMng.Presentation.DnsZones`

| Type | Role |
|---|---|
| `DnsDocumentBase` | like `PkiDocumentBase`, smaller: load, Stop, F5, session and language change, status line |
| `DnsZonesDocumentViewModel`, `DnsZoneRowViewModel` | zone list, partition notes, text filter, CSV export, request to open a zone |
| `DnsRecordsDocumentViewModel`, `DnsRecordRowViewModel` | records of one zone or search results: streamed batches, filters (text, address, type, stale only, deleted only), owner names, CSV export |
| `DnsRecordsRequest` | which zone (DN) or which search |
| `DnsZonesServices`, `DnsViewModelFactory` | per-window services and factory |
| `DnsZonesServiceCollectionExtensions` | `AddAdMngDnsZones()`, called from `AddAdMngPresentation` |

For the views that come next:

- The record search across all zones is asked for on the zone list (name, address, type). The window keeps one tab
  per zone and one search tab (`DnsViewModelFactory.Matches`); another search reuses the search tab (`ApplyAsync`),
  which clears its filters.
- The filters of a records tab narrow the rows already read; they read nothing. A stopped read keeps what arrived and
  says so. Owner names are resolved after the last batch.
- A forwarder has no records, so it cannot be opened. A search also skips zones that are being deleted.
- A records tab says, as its lasting state, which zones and DNS partitions a search missed and how many names have
  no readable records or were read in part. "Zones searched" does not count the zones that could not be read.

### 5.3 Nothing visible

Stage N1a shipped without views: no menu item, shell command, palette entry, tree node, window registration, settings card
or change in `src/AdMng.App`; the registration only made the factory resolvable and its scoped services joined
`ConnectionLifetimes.PerConnection`. The views came after it (section 10).

## 6. Secrets and privacy

The stage reads no passwords or keys and takes no credentials. Record names, addresses, texts and owners are directory
data: never logged, never stored. The diagnostic log gets message keys, counts and result codes. CSV export uses
`ICsvCodec` with formula protection. Test data uses `contoso.test`, documentation address ranges and Polish names.

## 7. Tests

- **Core**: parser vectors (hand-built from `MS-DNSP`, and bytes produced by Samba's own `dnsp` packer), truncated and
  random input, zone properties, stale dates, partition states, streaming and cancellation on `FakeDirectorySession`.
  Sample zones in `FakeDirectoryBuilder.Dns.cs` and `FakeSchema.Dns.cs` (`dnsNode` already exists in the Watchdog fake
  schema).
- **Lab** (`DnsZoneLabTests`, after `tools/testlab/add-dns-zones.sh`): zones and records made with `samba-tool dns` and
  read by the program's readers; a tombstone and a forwarder written over LDAP; every record of the provisioned zones
  decodes; the owner-only read returns no access entries. The tests remove what they made.
- **Presentation**: rows, filters, batches, Stop, session change, CSV, resource parity.

Only a real Windows domain can confirm:

- how Windows stores a conditional forwarder (which address property);
- the tombstone and the timestamps written by the Windows DNS server, and the "can be scavenged after" value;
- the referral of a DC without a DNS partition;
- the older `CN=System` zones, custom partitions, signed zones (Samba cannot sign), including the byte order of the
  numbers in DNSSEC records;
- the owner of records written by secure dynamic update and by DHCP;
- speed on large zones.

## 8. Decisions for the owner

None is needed to build N1a. One is open for the next step: N1b starts with the security review (default) or with
computer records and the DC locator.

## 9. Work split

**Part 1 – Core.** `src/AdMng.Core/DnsZones/`, `DirectorySearch.SecurityDescriptorParts` and its use in
`src/AdMng.Directory/LdapDirectorySession.cs`, `FakeSchema.Dns.cs` and `FakeDirectoryBuilder.Dns.cs`, Core tests,
`tests/AdMng.Directory.IntegrationTests` lab tests, `tools/testlab/add-dns-zones.sh`, both test lab READMEs, the CI
steps.

**Part 2 – Presentation.** `src/AdMng.Presentation/DnsZones/`, `L.DnsZones.cs`, the strings (one marked block in each
`Strings*.resx`), registration, `ConnectionLifetimes`, Presentation tests. It uses the Core types of part 1 and changes
them only where a test shows a fault.

## 10. As built – the views

**Entry points.** *Narzędzia → Strefy DNS…* (`tools.dns`, also in the command palette; needs a connection):
`ShellViewModel.DnsZones.cs` keeps one zone list per window, one records tab per zone and one search tab
(`DnsViewModelFactory.Matches`, `ApplyAsync`) and listens to `DnsZonesServices.DocumentRequested`.
**No tree node**: a *DNS* node would need a node type, keyboard activation rules and a show/hide setting of its own as the
PKI and Group Policy nodes have; it is left for a later step.

**Views** (`src/AdMng.App/DnsZones`): `DnsZonesView` (header with *Pokaż rekordy*, *Odśwież* as an action button, CSV; status
line; partition notes; the search form; the zone filter; the list, with Enter, double click and a context menu) and
`DnsRecordsView` (the same header; filters; the list; the zone column only for search results, hidden in code-behind). Tabs
and view templates are in `MainWindow.xaml`; `SmokeTest.DnsZones.cs` renders them disconnected; `DnsUiTests` drives them
over `AddSampleDns`, `DnsShellTests` the shell. Guide: [DNS.md](../DNS.md), English [en/DNS.md](../en/DNS.md).
