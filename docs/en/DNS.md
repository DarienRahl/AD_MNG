**English** · [Polski](../DNS.md)

# DNS zones and records

Sternik AD shows the DNS zones and records stored in Active Directory, read live over LDAP from the window's domain
controller, and can add, change and delete records of primary zones – always through a change plan with preview and undo
(section 8). It **does not change** zones or server settings – do that as before in the *DNS* console (`dnsmgmt.msc`) or
with `dnscmd` and `*-DnsServer*`. The program does not connect to a DNS server: it reads and writes only what the directory
holds.

## 1. Where it is and what it needs

- *Tools → DNS zones…* or the command palette (Ctrl+K). The command is enabled in a connected window and opens one
  *DNS zones* tab per connection window (using it again selects the tab).
- *Tools → DNS security review…* opens the review tab in the same way (section 7).
- The account needs to be able to read the DNS partitions and zones. What it may not read, the program says above the
  list or in the status line.
- To change records (section 8) the account needs the right in the directory to create `dnsNode` objects in the zone and to
  write `dnsRecord` – who has it depends on the permissions of the zone. The preview says what is missing.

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
- *Add record…*, *Change…* and *Delete…* change records (section 8).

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

## 7. DNS security review

*Tools → DNS security review…* (also in the command palette) opens one tab per connection window and at once checks the
zones stored in Active Directory, reading over LDAP from the window's domain controller. **It changes nothing** – every
finding says what to do in the DNS console or in the directory.

It checks:

- who may create and change records: the permissions and owner of the zones and the permissions of the records,
- `*` and `wpad` protection records that are missing or answer with an address,
- zones with nonsecure dynamic updates,
- zones with aging off that hold dynamic records which look stale (no enabled, active computer account has the name; the
  activity threshold is *Settings → Lists and export → Inactive after (days)*),
- the members of `DnsAdmins` and `DnsUpdateProxy`.

The view:

- Findings are ordered most severe first. The buttons above the list (*Critical*, *High* …) narrow it to one severity
  (pressing again shows all), the *Zone* list and the *Filter findings* box (Ctrl+F, Esc) narrow it further, and *Clear
  filters* shows everything.
- Beside the list are the details of the selected finding: what was found, why it matters, what to do, the accounts and
  groups with their rights, the members of a group, example records and notes. *Open* next to an account of the domain
  shows its properties.
- *Show records* opens the records tab of the zone, *Open account* or *Open group* shows the properties, *Copy* (Ctrl+C)
  copies the details as text and *Export CSV…* writes the findings shown to a file you choose.
- *Check again* (F5) checks everything anew. While it checks, that button is *Cancel*: a stopped check shows no results.

What the review could not check it says in a note above the list, and it never counts that as safe. It does not read
settings held only on the DNS server (global query block list, zone transfers, scavenging, plug-ins). The rules are in the
[design note](../dev/n1b-dns-security.md). The review is tested against the fake
directory; nobody has run it against a Windows domain yet.

## 8. Changing records

On a records tab you can add, change and delete **one record** of type A, AAAA, CNAME, PTR, TXT, MX or SRV in a forward or
reverse primary zone stored in Active Directory. Nothing reaches the directory without a change plan: first the preview,
then *Execute*.

- *Add record…*, *Change…* and *Delete…* are above the list and in its context menu; Enter and a double click also open
  *Change*, and the Delete key *Delete*. A record is added on a zone's tab; change and delete also work on search results.
  A button that is off says in its tool tip why.
- The record window: the name relative to the zone (empty or `@` is the zone itself; in a reverse zone also an IP address),
  the type, the data and the TTL (proposed: the minimum TTL of the SOA record). The fields are checked while you type. A
  change keeps the name and the type; a record that cannot be written back exactly can only be deleted.
- The preview shows the data before and after, the warnings and the PowerShell commands (`Add-DnsServerResourceRecord…`,
  `Remove-DnsServerResourceRecord`, `dnscmd` for a TXT record of several strings). Treat them as a reference: they talk to
  the DNS service, while the program writes over LDAP. After the execution there are the results, *Undo* and an entry in the
  session log (the log can be exported to CSV).
- **The full name has to be typed** for every deletion and for names the domain depends on: the zone itself (`@`), the
  domain controller locator records (`_msdcs`, `_sites`, `_ldap`, `_kerberos`, `_kpasswd`, `_gc`, `gc`, `DomainDnsZones`,
  `ForestDnsZones`) and the host names of domain controllers. NS and SOA records and other types cannot be changed or
  deleted here.
- Warnings: a record with a time stamp or a name that belongs to a computer or a managed service account (the client may
  register it again), `*` and `wpad`, A or AAAA in a reverse zone and PTR in a forward zone, a target of one label. Notes:
  a dynamic record becomes static; a new name in a zone with secure updates only belongs to your account, so a computer of
  that name cannot update it.
- Only the `dnsRecord` and `dNSTombstoned` attributes of a `dnsNode` are written – never a zone, a permission or an owner.
  An added or changed record is static (scavenging does not remove it). Deleting the last record of a name leaves a
  tombstone, as the DNS server does. When the name changed after the preview was made, nothing is written. *Undo* puts the
  old bytes back; undoing the addition of a new name leaves a tombstone.
- The zone serial (the SOA record) **is not raised**: secondary servers receive the change only after it grows. DNS servers
  see the change after replication and at their next directory poll (3 minutes by default).
- The writes are covered by tests against the fake directory and the Samba lab. **Nobody has run them against a Windows DNS
  server**: only a pilot will confirm that the server takes the changes without a zone reload, what happens with serial
  numbers, tombstones, aging, secure updates and permissions, and that the PowerShell commands work. Details are in the
  [design note](../dev/n2-dns-writes.md).

## 9. What this stage does not cover

Changes to zones (create, delete, properties, permissions), NS, SOA and other record types, a PTR record made together with
an A record, raising the serial number, many records at once, DNS server settings, DHCP and a *DNS* node in the tree. What
the program reads and how it decodes the records is in the [design note](../dev/n-dns-dhcp.md).
