**English** · [Polski](../DNS.md)

# DNS zones and records (read-only)

Sternik AD shows the DNS zones and records stored in Active Directory, read live over LDAP from the window's domain
controller. **It changes nothing** – make changes as before in the *DNS* console (`dnsmgmt.msc`) or with `dnscmd` and
`Add-DnsServerResourceRecord…`. The program does not connect to a DNS server: it reads only what the directory holds.

## 1. Where it is and what it needs

- *Tools → DNS zones…* or the command palette (Ctrl+K). The command is enabled in a connected window and opens one
  *DNS zones* tab per connection window (using it again selects the tab).
- The account needs to be able to read the DNS partitions and zones. What it may not read, the program says above the
  list or in the status line.

## 2. The zone list

The partitions `DomainDnsZones`, `ForestDnsZones`, custom application partitions with a `CN=MicrosoftDNS` container and
the older `CN=System` container of the window's domain are read.

- Columns: name, kind (forward lookup, reverse lookup, conditional forwarder, stub zone, root hints, trust anchors, being
  deleted), partition, dynamic updates, aging with its intervals, *Can be scavenged after*, scavenging servers, master
  servers and the owner of the zone object.
- A partition the window's domain controller does not hold is named above the list with the domain controllers that hold
  it – to see its zones, change the window's domain controller.
- The *Filter zones* box (Ctrl+F, Esc) narrows the list by name, kind, partition, master server and owner.

## 3. The records of a zone

Open a zone's records with a double click, Enter, the *Show records* button or the context menu – each zone has its own
tab. A conditional forwarder has no records, so it does not open.

- Columns: name (`@` is the zone itself), type, data, TTL, time stamp (or *static*), *Can be scavenged from*, state and
  the owner of the name. Names are ordered as in a zone file: the zone first, then by their labels.
- The filters narrow what was already read and read nothing: text (name, data, type, owner – Ctrl+F), IP address (a
  whole address shows the records that point at it, also PTR; a part of an address, the A and AAAA records that contain
  it), type, *Stale only* and *Deleted only*.

## 4. Searching records in all zones

On the *DNS zones* tab enter part of a name, a whole IP address or a record type (all that you enter must match) and
press Enter or *Search records*. The results open in a tab of their own with a *Zone* column; the next search uses the
same tab and clears its filters. Conditional forwarders and zones being deleted are not searched. When a zone cannot be
read or the domain controller lacks a DNS partition, the status line says that the results may be incomplete.

## 5. Stale and deleted records

- **Stale**: aging is on for the zone, the record has a time stamp, the no-refresh and refresh intervals have passed (7
  days each by default) and so has the zone's *Can be scavenged after* date. With aging off nothing is marked.
- **Deleted**: the DNS server removed the name and the directory keeps only the time of the deletion – the record's data
  is gone.
- Names without readable records are counted in the status line but not listed. A name with more than 1,500 records is
  marked *Not all records read*.

## 6. Export, refresh, stop

- *Export CSV…* writes the rows shown to a file you choose (with formula protection for spreadsheets). Nothing else from
  DNS reaches the disk.
- F5 and *Refresh* read the tab again. While it reads, the *Refresh* button is *Cancel* and the status line shows the
  stage. After a stop what was read stays, and the status line says so.
- A language switch rewrites the texts without reading again.

## 7. What this stage does not cover

Changes to zones and records, DNS server settings, DHCP, the DNS security review and a *DNS* node in the tree. What the
program reads and how it decodes the records is in the [design note](../dev/n-dns-dhcp.md).
