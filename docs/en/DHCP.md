**English** · [Polski](../DHCP.md)

# DHCP servers

Sternik AD shows the DHCP servers authorised in Active Directory and reads the IPv4 scopes, options, leases and
reservations of the server you choose. **It changes nothing**, neither in AD nor on a server. Authorising servers, scopes,
reservations and options stay in the *DHCP* console (`dhcpmgmt.msc`) or the `*-DhcpServer*` commands.

**This feature has not been tried against a Windows DHCP server.** It is tested only against a test directory and a
pretend server; the class and property names come from Microsoft's documentation.

## 1. Where it is and what it needs

- *Tools → DHCP servers…* or the command palette (Ctrl+K). The command is active in a connected window and opens one
  *DHCP servers* tab per connection window (using it again selects that tab).
- For the server list alone, reading the configuration partition and the computer objects is enough, so an ordinary domain
  account will do.
- To read a server you need:
  - a Windows computer running the program, and the DNS name of the server (not an IP address – Kerberos needs the name);
  - WinRM enabled on the server, as for the remote actions on computers (see [COMPUTERS.md](COMPUTERS.md)); the time-out,
    port and HTTPS are the same settings (*Settings → Computers*);
  - a window account that is in *DHCP Users* on the server (to read) and may use WinRM and WMI there. The program uses
    Kerberos and never NTLM; it stores no password.
- A simple LDAP bind has no account for WinRM – use a Windows account or a typed domain account.

## 2. The server list

The list comes from the `dHCPClass` objects of the `CN=NetServices` container in the configuration partition (the
`DhcpRoot` object and the server objects). **Opening the list contacts no server.**

- Columns: server, IP addresses, computer, *Listed in* (the objects the server is named in), status, the number of scopes
  and the number of full or nearly full scopes (the last two after the server was checked).
- The *Computer* column: computer found, domain controller, account disabled, no computer object or not checked. The
  program says *No computer object* only when the search could have found it: in the window's domain, or through the global
  catalog of the same domain controller. Otherwise it says *Not checked*.
- An entry that has only an address cannot be opened – the program says why.
- Notes above the list say what could not be told: no `CN=NetServices` container, entries that could not be read,
  computer objects not read, global catalog not available.
- The *Filter* box (Ctrl+F, Esc) narrows the list by name, address, computer and status.
- A double click, Enter, the *Open* button or the context menu opens a server.

*Check servers* connects to every server that can be opened, at most four at a time, and reads the scopes with their
utilisation. The button turns into *Cancel* meanwhile; after a stop, the servers not asked are *Not checked*.

## 3. A server: scopes and options

The server tab shows the IPv4 scopes: address, name, state, utilisation, addresses in use and free, finding, address
range, mask, superscope, lease duration, reserved addresses, pending offers and description. The *Filter* box works on the
address, name, description and superscope.

- Beside the list are the **server options**, and under them the **options of the selected scope** – what a client of that
  scope gets: the server's values replaced by the scope's, with where each one is set. Options 3, 6, 15 and 51 (router,
  DNS servers, DNS domain, lease time) come first.
- Both lists also show the values of vendor classes, user classes and policies; the *Class or policy* column names them,
  and a client gets such a value only when it belongs to the class or matches the policy. A vendor class numbers its
  options itself, so its values come last.
- *Show leases* (or a double click, Enter, the context menu) opens the leases of a scope.
- The *Host name, IP address or MAC address* box with *Search leases* searches every scope (chapter 4).

## 4. Leases and reservations

The scope tab and the search tab show one row per address: a lease, a reservation or both. Columns: scope (search only),
IP address, MAC address or client ID, host name, reservation, state, expiry, *Reserved* and description.

- By default the **active leases and every reservation** are read; *All lease states* reads again with offered, expired and
  declined ones too.
- Rows arrive one scope at a time, in address order; the status line counts the scopes read, and *Cancel* stops the read.
- A search matches: part of a host or reservation name; a full IPv4 address (exactly) or its beginning; a MAC address with
  any separators (at least four hex digits). Digits and dots alone are the beginning of an IP address; when they cannot be
  one (a group longer than three digits or more than four groups, for example `001122334455`), they are a MAC address. An
  empty search is refused, so that nothing reads every lease by accident.
- A scope that cannot be read during a search (for example deleted meanwhile) is counted on the status line; losing the
  connection or the rights ends the read with an error.

## 5. Findings

| Finding | When | Severity |
|---|---|---|
| Scope full | an active scope with no free address (or 100% in use) | problem |
| Scope nearly full | an active scope at least 80% in use | warning |
| Scope disabled | an inactive scope | information |
| Server does not answer | after asking for the server: no answer, time-out or WinRM not available | problem |
| Server without a computer object | authorised, but without a computer object | warning |

Access denied, failed Kerberos and a server without the DHCP provider are the server's status (with a hint what to check),
not *does not answer*.

## 6. Export, refresh, stop, connection change

- *Export CSV…* writes the shown rows to a file you choose, with protection against spreadsheet formulas (host names are
  chosen by the devices themselves).
- F5 and *Refresh* read the tab again; during a read the button is *Cancel*.
- After a change of domain controller or of the window's connection, the server list reads AD again, and the server and
  leases tabs wait for *Refresh* – the program does not contact a server by itself after such a change. Connected to another
  forest, such a tab contacts nothing: open the server again from that forest's server list.
- An open server tab keeps its connection to the server while it shows its data; closing the tab closes it.

## 7. Data and safety

- The program only reads. There is no change plan here because there is no write.
- Servers, scopes, leases, host names and MAC addresses are kept in memory only while a tab shows them; they go to no
  setting and no diagnostic log. The only file is the CSV you save.
- MAC addresses and host names point to the devices of specific people. The program reads them only on demand.

## 8. What this stage does not cover

IPv6 and multicast scopes, superscope grouping, exclusions, policies, MAC filters, failover, DNS dynamic update and audit
settings, DNS credentials, option definitions, lease and reservation on a computer object, a search across all servers at
once, a server typed by hand, MS-DHCPM as a second transport, DHCP on domain controllers as a finding, and any change
(authorising servers included). See [ROADMAP.md](ROADMAP.md).

To be checked on a real domain with a DHCP server: what Windows writes into `dhcpServers`, whether the provider answers
over WinRM with the window's account and which rights it needs, the error codes, the value formats and the speed with
large scopes.
