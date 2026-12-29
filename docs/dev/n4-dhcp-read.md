# Track N, stage N4 first part – read-only DHCP

Design note. Roadmap: [README – Track N](../../README.md#track-n--dns-and-dhcp-). The DNS stages are in
[n-dns-dhcp.md](n-dns-dhcp.md). This stage reads DHCP. It changes nothing, in AD or on a server.

**No Windows DHCP server has been tried.** The class, method and property names below come from Microsoft's
documentation:

- the authorisation objects and the `dhcpServers` value: [MS-DHCPE, path for dhcpClass objects][dhcpe-path] and
  [validation filter][dhcpe-filter];
- the CIM classes: [DhcpServerPSProvider][provider] (`PS_DhcpServerv4*`, `DhcpServerv4*`).

[dhcpe-path]: https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-dhcpe/52a47b66-fe0a-47e3-b4e0-92016f69c71f
[dhcpe-filter]: https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-dhcpe/dae08d00-5e83-4139-98f3-a6f319fa4488
[provider]: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/dhcpserverpsprov/ps-dhcpserverv4scope

## 1. Scope

### 1.1 What the stage does

- Lists the DHCP servers authorised in AD, over LDAP from the window's domain controller.
- Matches each server with its computer object.
- For a server the operator chooses, over CIM through WinRM: IPv4 scopes with utilisation, server and scope options,
  leases and reservations.
- Looks up leases and reservations by name, IP address or MAC address across the scopes of that server.
- Findings: scope full or nearly full, scope disabled, authorised server that does not answer, authorised server
  without a computer object.
- *Tools → DHCP servers…*, the command palette, three kinds of tabs, CSV export with formula protection.

### 1.2 What it leaves for later

- Every write (stage N5), including authorising a server.
- IPv6 scopes, multicast scopes, superscope grouping (the superscope name is a column), exclusions, policies, MAC
  filters, failover, DNS update and audit settings, DNS credentials, option definitions.
- DHCP on domain controllers as a finding. The list only says that the computer is a domain controller.
- A difference between `CN=DhcpRoot` and the server objects as a finding. The server's own check matches any
  `dHCPClass` object, so which difference is abnormal needs a real domain.
- Lease and reservation on a computer object, the reverse zones and K1 subnets, the DHCP channels in Track E.
- Search across all servers at once. A server the operator types. MS-DHCPM (RPC) as a second transport. A "DHCP" tree
  node.

## 2. What is read and written

Nothing is written. There is no change plan operation in this stage.

### 2.1 Authorised servers (LDAP, rule 4)

One-level, paged search of `CN=NetServices,CN=Services,<configuration NC>`, filter `(objectClass=dHCPClass)`,
attributes `name` and `dhcpServers`. The DN is built with `DistinguishedName.Child`, the filter with `LdapFilter`.

- The object `CN=DhcpRoot` is no server. Every other object is a server object. Its `name` is the server's name.
- A `dhcpServers` value is `i<IPv4>$rcn=<object>$f<flags>$s<server name>$` (MS-DHCPE). The parser splits at `$` and
  reads the fields by their first letter. Unknown fields are ignored. It never throws. A value with neither an address
  nor a name is counted and shown as a note.
- `255.0.0.1` is the documented placeholder of an IPv6-only server. It is not shown as an address.
- Entries are merged by server name (case ignored, no trailing dot), else by address. An entry keeps the DNs of the
  objects it was found in ("listed in").
- No `CN=NetServices` container: an empty list with a note. Access denied: the error is shown.
- A server object is listed even without a value. A name that is an IPv4 address counts as the address. A placeholder
  alone is not counted as unreadable.

### 2.2 Computer objects (LDAP)

Names are looked up in batches: `(&(objectCategory=computer)(|(dNSHostName=a)(dNSHostName=b)…))`, subtree of the
default naming context, attributes `dNSHostName`, `userAccountControl`.

A name not found there is looked up in the global catalog of the **same DC** (`ConnectGlobalCatalogAsync`, read only,
only when `IsGlobalCatalogReady`). Without it, a name of another domain is "not checked", never "missing".

States: found, domain controller, disabled, missing, not checked, no name.

"Missing" is only said when the search that would have found the computer was made: the global catalog was asked about
the name, or the name is directly in the window's domain (`host.<domain>`). A single-label name, or one that is no DNS
host name, is "not checked". A computer search that fails does not lose the list: every name is "not checked" and the
list says so.

### 2.3 The server (CIM over WinRM, `AdMng.Remote`)

The same path as the K1 remote actions: a CIM session to the server's FQDN, Kerberos only, the window's Windows account
or a copy of its in-memory password that is disposed with the session. Time-out, HTTPS and port are the K1 settings.
Namespace `root/Microsoft/Windows/DHCP`. Static methods; the result is the out parameter `cmdletOutput`.

| Class | Method | Input | Properties used |
|---|---|---|---|
| `PS_DhcpServerv4Scope` | `Get` | none | `ScopeId`, `Name`, `Description`, `SubnetMask`, `StartRange`, `EndRange`, `SuperscopeName`, `LeaseDuration`, `State` (`Active`/`Inactive`), `Type` |
| `PS_DhcpServerv4ScopeStatistics` | `Get` | none | `ScopeId`, `AddressesFree`, `AddressesInUse`, `ReservedAddress`, `PendingOffers`, `PercentageInUse` |
| `PS_DhcpServerv4OptionValue` | `Get` | `All` (server); `ScopeId`, `All` (scope) | `OptionId`, `Name`, `Type`, `Value[]`, `VendorClass`, `UserClass`, `PolicyName` |
| `PS_DhcpServerv4Lease` | `GetByScopeId` | `ScopeId`, `AllLeases` | `IPAddress`, `ScopeId`, `ClientId`, `HostName`, `AddressState`, `LeaseExpiryTime`, `ClientType`, `Description` |
| `PS_DhcpServerv4Reservation` | `GetByScopeId` | `ScopeId` | `IPAddress`, `ScopeId`, `ClientId`, `Name`, `Description`, `Type` |

`ComputerName` is never passed: the provider works on the server the session is to (like `-CimSession` of the
PowerShell module). Only `Get…` methods exist in the code, and a test says so.

Only active leases are read unless the operator asks for all states. Leases and reservations are read scope by scope,
so a search over all scopes fills the list as it goes. Inside one scope the answer comes in one response.

`All` is always passed to the option method: without it the provider returns only the standard values, not those of vendor
classes, user classes and policies. A vendor class numbers its options itself, so its values are neither main options nor a
lease time, and are listed last. `AllLeases` is passed only when all states are asked for, like a PowerShell switch. A return value other than 0 is
classified like a WinRM error code (5 is access denied, 1722 unreachable, an unknown one "failed").

### 2.4 Memory only

Servers, scopes, options, leases, host names and MAC addresses live in the view models. F5, a new search, a session
change or closing the tab drops them. No setting is added: no server name is saved. The only file is a CSV the operator
asks for (rule 1). The diagnostic log gets resource keys, counts and error kinds: never a server, scope, address, MAC
or host name.

## 3. Findings

| Finding | Rule | Severity |
|---|---|---|
| Scope full | active scope, no free address (or 100 % in use) | error |
| Scope nearly full | active scope, at least 80 % in use | warning |
| Scope disabled | state `Inactive` | information |
| Server does not answer | the operator asked for it, and the result is unreachable, time-out or WinRM not available | error |
| Server without a computer object | state "missing" (section 2.2) | warning |

Utilisation is the server's `PercentageInUse`, else in use / (in use + free). An inactive scope gets only "disabled".

Access denied, failed Kerberos and "not supported" (no DHCP provider) are shown as the server's status, not as "does
not answer". A server that was not contacted is "not checked".

## 4. Core – `AdMng.Core.Dhcp`

Types that hold directory or lease values override `ToString()` with the type and counts only. Texts chosen by others
(host names, descriptions, scope names) are made printable (`DnsText.Printable`, same assembly) by the records
themselves, when they are set, so no client can forget it.

| Type | Role |
|---|---|
| `DhcpServerValue`, `DhcpServerValues.Parse` | one `dhcpServers` value: address, object name, server name, raw text |
| `AuthorizedDhcpServer`, `DhcpComputerState`, `DhcpServerList` | the merged entry (`HostName` is null when it cannot be opened) and the list with its notes: container missing, unreadable values, computer lookup failed, global catalog unavailable |
| `DhcpServerDirectoryReader` | `ReadAsync(IDirectoryReader, Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog, pageSize, CancellationToken)` |
| `IDhcpClient` | `ConnectAsync(string hostName, IDirectorySession, RemoteOptions, CancellationToken)` |
| `IDhcpServerSession : IAsyncDisposable` | `GetScopesAsync`, `GetScopeStatisticsAsync`, `GetOptionsAsync(string? scopeId)`, `GetLeasesAsync(scopeId, allStates)`, `GetReservationsAsync(scopeId)` |
| `DhcpScope`, `DhcpScopeState`, `DhcpScopeStatistics`, `DhcpOptionValue`, `DhcpLease`, `DhcpReservation` | what the server answered |
| `DhcpOptions` | the main options 3, 6, 15, 51 first, vendor class values (their own numbering) last; effective options of a scope (server values, replaced by scope values, each with its origin) |
| `DhcpClientEntry`, `DhcpLeaseReader` | one address: lease, reservation or both, merged by IP; `IAsyncEnumerable` of one batch per scope, over one scope or all of them |
| `DhcpLeaseQuery`, `DhcpClientIds` | the search text and MAC normalisation |
| `DhcpFindings`, `DhcpFinding`, `DhcpFindingKind` | the rules of section 3; the threshold is a constant |
| `DhcpAddresses` | strict dotted quads and the numeric order of addresses |

Errors are `RemoteActionException` with the K1 kinds. The host must pass `HostNames.IsValid`, so never an IP address.

**Search text.** One box. It matches the host name or reservation name (contains, case ignored). A full IPv4 address
matches that address; other digits and dots match the start of an address (`192.0.2.1` is a full address and does not
match `192.0.2.10`). A text of hex digits and `:`, `-`, space or `.` with at least four hex digits also matches the MAC
address, separators ignored. Digits and dots alone do so only when they cannot begin an address (a group of more than three
digits, or more than four groups), for example `001122334455`.

**A scope that fails** during a lease read (for example deleted meanwhile) is counted and skipped. A failure of the
connection or of the rights ends the read with an error.

### 4.1 `AdMng.Remote`

| Type | Role |
|---|---|
| `CimDhcpClient : IDhcpClient` | Windows only (`NotSupported` elsewhere); `SessionLogons.Of`, `CimCalls.Open` |
| `DhcpCimSession : IDhcpServerSession` (internal) | which class, method and input; runs off the UI thread |
| `ICimStaticMethods` (internal) | the fake CIM layer: invoke a static method, get property bags. The real one holds the CIM session, reads `cmdletOutput` and translates errors with `CimCalls.Translate` |
| `DhcpCimMapping` (internal) | property bags to records; a missing or unknown value is null or kept as text |

## 5. Presentation – `AdMng.Presentation.Dhcp` (built)

It follows the DNS documents.

| Type | Role |
|---|---|
| `DhcpServices` | scoped: `DialogServices`, `ICsvCodec`, `IDirectoryConnector?`, `IDhcpClient?`; `DocumentRequested`; the connect that Stop can leave |
| `DhcpServerRequest`, `DhcpLeasesRequest` (`ForScope`, `ForSearch`) | the tab a view asks for; an empty search is refused; `ToString` gives the kind only |
| `DhcpDocumentBase` | like `DnsDocumentBase`: load, `StopCommand`, F5, language change, status line, session change |
| `DhcpServersDocumentViewModel`, `DhcpServerRowViewModel` | the authorised servers, filter, **Open**, **Check servers** (`MaxParallelChecks` = 4, can be stopped), findings, notes, CSV |
| `DhcpServerDocumentViewModel`, `DhcpScopeRowViewModel`, `DhcpOptionRowViewModel` | scopes with utilisation, server options, effective options of the selected scope, findings, **Show leases**, the lease search, CSV |
| `DhcpServerLink` (internal) | the open session of a server tab: one read at a time, closed only after the running read ended |
| `DhcpLeasesDocumentViewModel`, `DhcpLeaseRowViewModel` | one scope, or a search over all scopes; `AllStates`; one batch per scope; filter; addresses by number; CSV |
| `DhcpFindingRowViewModel` | one finding in words; on the server list it names the server |
| `DhcpViewModelFactory` | one server list per window, one tab per server, one leases tab per scope, one search tab per server (`ApplyAsync`) |
| `AddAdMngDhcp()`, `ShellViewModel.Dhcp.cs`, `L.Dhcp.cs` | registration, command `tools.dhcp`, keys (block `Track N – DHCP` of both resx files) |

- **Check servers** reads the scopes and their statistics, not only whether the server answers, so the scope findings of
  every server that answered appear on the list. A server that was stopped, or never asked, is "not checked".
- **Stop** gives control back at once, also while a connection that cannot be interrupted is still being opened. A session
  that then arrives is closed.
- A **server tab** keeps its session while it holds data, to read the options of a selected scope (once per scope). It is
  closed by the next read, a session change and closing the tab. A **leases tab** opens a session for one read and closes it.
- A **session change** drops everything. The server list reads AD again. A server or leases tab says that the connection
  changed and waits for Refresh; a tick or a filter does not connect, and the lease search of the server tab is off until
  then. Opening that server or scope again from the list reads it (the operator asked for it).
- A server or leases tab is **tied to the forest** of its first read (the configuration naming context). Connected to another
  forest it contacts nothing and says so (Refresh too); opening the server again from that forest's list ties it anew.
- A row without a server name cannot be opened, and the program says why. Without an `IDhcpClient` the AD list works and
  the server reads say "not supported".
- A scope tab whose scope cannot be read shows the error; a search counts such a scope and goes on.
- The log gets the key of a message, counts and the error kind (`ResultCode.Remote`); no server, scope, address or name.

## 6. Views and entry points (`src/AdMng.App/Dhcp`, built - see section 11)

- *Narzędzia → Serwery DHCP…* (`tools.dhcp`, after `tools.dnsReview`; also in the command palette; needs a connection).
- `DhcpServersView`: header (Open, Check servers, Refresh, CSV), status line, notes, filter, server list, findings.
- `DhcpServerView`: header, scope list, options of the server and of the selected scope, findings, search box,
  **Show leases**.
- `DhcpLeasesView`: header, "all lease states", filter, list with scope, IP, MAC, name, state, expiry, reservation.
- Tabs and data templates in `MainWindow.xaml`; `IDhcpClient` registered in the App; `SmokeTest.Dhcp.cs`; UI tests in
  `tests/AdMng.App.UiTests/Dhcp/`. No new window, no new setting.
- `tools.dhcp` is the command of the palette and of the menu; each of the three documents has its view.

## 7. Privacy and safety – what must never happen

- A write to AD or to a DHCP server.
- A connection the operator did not ask for. Opening the list contacts no server. A server is contacted when the
  operator opens it or presses **Check servers**.
- A connection to a name that is not authorised in the forest the window is connected to, or to an IP address.
- NTLM or any stored password (rule 2).
- Leases read in the background. MAC addresses and host names point to the devices of specific people.
- A server, scope, address, MAC or host name in settings or logs (rule 1).
- A CSV without formula protection. Host names are chosen by the clients.

## 8. Tests

- **Core** (fake directory and a fake `IDhcpServerSession`): value parser (MS-DHCPE form, placeholder, garbage); server
  list (both kinds of object, merge, no container); computer states, with and without a global catalog; findings and the
  threshold; effective options; search text; lease merge, batches, cancellation, a failing scope. Sample data in
  `FakeDirectoryBuilder.Dhcp.cs` and `FakeSchema.Dhcp.cs`: `contoso.test`, documentation ranges, Polish names.
- **Remote** (fake `ICimStaticMethods`, runs on Linux): classes, methods and inputs; only `Get…`; mapping of MI value
  types; non-Windows and bad host names.
- **Lab** (optional, skipped without `ADMNG_TEST_LDAP_*`): write the two kinds of object into the Samba lab, read them
  with the reader, remove them (`DhcpServersLabTests`; passed against Samba 4.19 with and without an existing
  `DhcpRoot`, the global catalog included). LDAP only; the lab has no DHCP server.
- **Fakes for part 2**: `FakeDhcpClient` / `FakeDhcpServer` (with `Sample()`) and `AddSampleDhcp()` in
  `tests/AdMng.Testing`.
- **Presentation** (`tests/AdMng.Presentation.Tests/Dhcp/`): rows, Check servers (answers, failures, four at a time, Stop),
  no connection before the operator asks, sessions closed, session change, batches and Stop, CSV (a host name starting with
  `=`), shell command and tabs, language change, the key families, `ConnectionLifetimes`.
- **UI** (Windows CI): `tests/AdMng.App.UiTests/Dhcp/DhcpUiTests.cs` – the menu item, the three views over the fake
  directory and client, no binding errors; `UiTestContext` registers a fake `IDhcpClient` for every UI test. The smoke test
  opens the four tabs of a disconnected window (`SmokeTest.Dhcp.cs`). **Written and compiled, not run** (they need
  Windows).

Only a real Windows domain with a DHCP server can confirm:

- which objects carry `dhcpServers` and what Windows really writes there;
- that the classes answer over WinRM with the window's Kerberos credential, and the rights needed (*DHCP Users* plus
  WinRM and WMI access);
- whether a server without the DHCP management tools (RSAT) has the classes at all;
- the error codes (service stopped, role missing, access denied);
- the form of the values: lease states, `ClientId`, durations and dates, percentages, failover scopes;
- large scopes in one WinRM response (envelope size), and speed. If it fails, method result streaming is the next step.

## 9. Work split

**Part 1 – Core.** `src/AdMng.Core/Dhcp/`, the CIM client in `src/AdMng.Remote/`, `FakeSchema.Dhcp.cs`,
`FakeDirectoryBuilder.Dhcp.cs`, tests in `AdMng.Core.Tests` and `AdMng.Remote.Tests`, the optional lab test.

**Part 2 – Presentation.** `src/AdMng.Presentation/Dhcp/`, `L.Dhcp.cs`, `ShellViewModel.Dhcp.cs`, the strings (one
marked block in each `Strings*.resx`), registration, `ConnectionLifetimes`, Presentation tests with a fake
`IDhcpClient`. Built; it also wrote the draft of the section in `docs/releases/NEXT.md`, which part 3 completes.

**Part 3 – App and documents.** Views, entry points, registration, smoke test, UI tests; the guide `docs/DHCP.md` and
`docs/en/DHCP.md`; the README rows in both languages (and `docs/ROADMAP.md`, `docs/en/ROADMAP.md`); the section in
`docs/releases/NEXT.md`; the "as built" chapter here. The documents say that no Windows DHCP server was tried. Built.

## 10. Decisions for the owner

None blocks the stage. Each has a safe default.

1. **Check all authorised servers when the DHCP tab opens?** Default: no. Only **Check servers** or opening a server.
2. **The threshold of "nearly full".** Default: 80 % in use, fixed. A setting can come later.
3. **Should a lease search need a reason or another restriction** (the roadmap's open question)? Default: no. Leases are
   read only on demand, nothing is kept, and the rights on the server decide who can read them.

## 11. As built

**Views** (`src/AdMng.App/Dhcp`): `DhcpServersView`, `DhcpServerView`, `DhcpLeasesView`, each with one status line
(`PageStatus`) and Ctrl+F on its filter; `DhcpPillKindConverter` for the pills of findings and scope findings.
Registration: `AddAdMngDhcpApp()` (`CimDhcpClient` as `IDhcpClient`, a singleton, stateless). `MainWindow.xaml`: the menu
item after *Tools → DNS security review…*, the tab header template of `DhcpDocumentBase` and the three data templates.

- The server list has *Open*, *Check servers* (its button turns into *Cancel* while it runs), *Refresh* and the CSV
  export; its context menu has the first two. The scope column of the leases list is not shown in a one-scope tab (code
  behind, as the zone column of the DNS records).
- Utilisation is a number, not a bar: the only progress bar of the application is the one of the activity list
  (`XamlSourceTests`).
- Scope options sit beside the scope list behind a splitter: server options above, the selected scope's below, with a ring
  while they are read.
- Two read-only properties were added to `DhcpServerRowViewModel` for tool tips that are never empty (`NameToolTip`,
  `StatusToolTip`).

**Not done or not tried.** Nothing was seen on a screen: the views compile on Linux, and the UI tests and the smoke test
run only on Windows. No Windows DHCP server was tried, so the CIM calls have never run. `CLAUDE.md` still lists the
network paths outside the directory session (rule 4) without the read-only DHCP calls of `AdMng.Remote`, and its layout
table lacks `AdMng.Core/Dhcp`.
