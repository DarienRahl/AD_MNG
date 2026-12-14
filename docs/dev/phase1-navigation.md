# Phase 1 – navigation track: well-known containers (WKGUID) and VLV lists

Design note for two roadmap items of phase 1 ("rozpoznawanie kontenerów po WKGUID", "VLV na listach bardzo dużych OU").
Binding for the implementation; user documentation is in `README.md`.

## 1. Well-known containers (wellKnownObjects / otherWellKnownObjects)

### Behaviour

- The domain head carries `wellKnownObjects` and `otherWellKnownObjects`, DN-with-binary values
  `B:32:<GUID hex>:<DN>` ([MS-ADTS] 6.1.1.4). `redirusr` / `redircmp` rewrite the Users/Computers entries, so the
  values – never the container names – say which container is the default one.
- `AdMng.Core.Directory.WellKnownObjects` is the pure parser: `TryParseValue` (format, length, hex, DN, also the
  Extended DN form of the DN part), the GUID constants of the standard containers and `WellKnownObjectMap`
  (`Find(container)`, `Identify(dn)`). Recognized: Users, Computers, Domain Controllers, System, LostAndFound,
  Deleted Objects, Infrastructure, ForeignSecurityPrincipals, Program Data, Microsoft (in Program Data),
  NTDS Quotas, Managed Service Accounts and Keys (the last two from `otherWellKnownObjects`). Unknown GUIDs and
  malformed values are ignored; a duplicate GUID keeps the first value.
- `ISessionManager.GetWellKnownObjectsAsync` reads both attributes of the domain head once per session (base read,
  in memory with the session like the domain policy, never persisted). A failed read yields an empty map – the
  application then behaves exactly as before (no badges, no default containers); nothing is guessed from names.
- Tree: `NavigationTreeViewModel.WellKnown` holds the map of the current session; every `ContainerNodeViewModel`
  (domain tree and pinned shortcuts) gets `WellKnown` (the role or null), `IsWellKnown` and `ToolTipText` (role
  description, e.g. "Domyślny kontener nowych użytkowników", plus the object's description). Nodes created before the
  map arrives are updated when it does. The tree item template shows a small badge glyph with the role as tooltip;
  the tree item carries the same text as its UI Automation help text (keyboard and screen reader users).
- New objects: the New commands with an explicit parent (tree context menu) keep it. Without one, the target is
  the current container tab, except when the tab shows the domain root or is not a container (search results, a view,
  Find results): then users, inetOrgPersons, groups and contacts go to the well-known Users container and computers to
  the well-known Computers container (`ShellViewModel.DefaultCreateContainer`). OUs have no well-known default and
  keep the old rule (container tab, selected tree container, domain root). Without a well-known entry (map empty or
  value missing) the old rule applies too. The create-permission check (`allowedChildClassesEffective`) and
  `CreateBlockedReason` use the same per-kind target, and its permissions are read like the current container's.
- `AdMng.Watchdog.Core.Detection.WellKnownContainers` reuses the Core parser (same result, one implementation).
  There is no other hard-coded `CN=Users` / `CN=Computers` in the application.

### Edge cases

Redirected Users to an OU (the OU gets the Users badge, `CN=Users` gets none); a DN in Extended DN form; lower-case
hex; a value with a wrong length prefix; no access to the attributes (empty map); a new session (map re-read,
old badges dropped); pinned shortcuts of a well-known container (badge too).

### Tests

Core: parser (all standard GUIDs, lab values, redirect, malformed values, Extended DN, reverse lookup). Presentation:
tree badges and tooltips (en/pl, redirect, late map), shell default container (domain root tab, search tab, view tab,
OU tab, explicit parent, computer vs user, no map), Watchdog parser regression (Watchdog.Core.Tests). Lab: the
lab's `wellKnownObjects` and `otherWellKnownObjects` parse into all 13 roles with the expected DNs.

## 2. VLV on very large containers

### Behaviour

- Only container listings (one level) switch; search results, views and Find results keep streaming.
- Detection without an extra request for normal containers: the load streams as before; when the streamed rows
  reach `VirtualThreshold` (5000) and the DC announces the VLV control, the list asks the DC for the first VLV window
  (the stream is paused meanwhile). `msDS-Approx-Immed-Subordinates` is deliberately not read: it would cost one more
  request on every navigation, and the streamed first pages are shown anyway. If the DC serves it, the stream is cancelled, the streamed rows are dropped and the list switches to the
  virtual mode; the location is remembered as large, so F5, sorting, chips and live updates of the same location use
  VLV right away. If the DC refuses (unsupported control, unwilling to perform, sort refused) the stream simply
  continues – today's behaviour. The locked-accounts post filter (it drops rows client side) never uses VLV.
- `VirtualRowList` (Presentation, no WPF types): a read-only `IList` + `INotifyCollectionChanged` whose `Count` is
  the server's content count. The indexer returns a cached row or a per-index placeholder ("Loading…") and asks for
  the page (200 rows). Fetches run one at a time, newest wanted page first, at most 4 pending (an enumeration of the
  whole list – UI Automation, a text search – cannot queue the whole directory). Loaded rows replace their
  placeholders with Replace notifications; a changed count raises Reset. A list control unselects an item a Replace
  swaps out, so a selected placeholder (End, PageDown onto rows not read yet) hands its selection to its row once
  the page arrived. The cache holds at most 12 pages (LRU);
  evicted pages are fetched again when shown; rows of an evicted page that something still holds (the view's
  selection) are given back by DN when the page is read again (weak references – the bound stays), so a selected row
  keeps its identity and the list control shows it selected, and every row remembers its last index (selection order
  of copies, `PositionOf`). Placeholders are bounded as well: beyond 12 × 200 handed out
  (a fast drag of the scroll thumb over a slow DC), those of pages that are neither recently shown nor pending are
  forgotten (the view no longer shows them; asked again, the index gets a new placeholder). The server context id of the last response is sent with the next
  request (AD keeps the sorted result set); a request that fails while it carries the context (Samba keeps a few
  contexts per connection and refuses an older one with unavailableCriticalExtension; AD ignores an unknown one) is
  sent once more without it, through the list's own session (one DC). The content count estimate is not sent, so the
  server does not rescale the offsets asked.
- **The DC's numbers are estimates.** MS-ADTS 3.1.1.3.4.1.17 and ADSI ("All of the numeric values in a VLV search are
  approximations") make the reported position (targetPosition) and the content count (contentCount) the server's
  estimates. Samba answers exactly; Active Directory need not (1.0.0 took them as exact: on the owner's Windows Server
  domain the rows flipped between names and "Ładowanie…" and the person picked from the quick search was never
  selected). A list starts out taking the numbers as exact, as on Samba: a read whose count differs means the container
  changed, every cached page is dropped and the view gets a Reset. Once the DC shows that it estimates
  (`VirtualRowList.ServerEstimates`), the list stops taking them as evidence. The evidence, strongest first: a window
  itself (`WindowsShowEstimates`) - it reports another position than the offset asked, or holds another number of
  entries than an exact DC returns there (min(page, count - offset)); an exact DC does neither while the offset lies
  within its count. Weaker, for that list only: a count that goes back to one the list held since its last read, more
  than three count changes between two refreshes, a refresh whose windows disagree on the count, or - when only the
  count differs from the list's while the re-read objects are the same - whose last window, asked once more, answers
  another count (an exact DC answers the same count twice). Objects added and removed meanwhile explain the weaker
  evidence too (an object added and deleted while no live update reported it, both found by page reads), so an exact
  DC may - rarely - be taken for one that estimates; only window evidence makes the next virtual list of the same
  session start estimating, so F5 trusts an exact DC again. Estimating, a window is the answer to the offset asked and
  is stored there, and the count stays (no Reset) unless a read shows where the list ends: a window with fewer entries
  than asked ends it after its entries; one that starts on a row the list holds before the offset asked (AD answers
  its last entry for an offset past the end) is placed by that row's DN, and a lone last row that a page read
  afterwards holds too is dropped (it would be shown twice). A full window past the count extends it to the server's
  estimate when that is larger; one that reaches or passes the count while even the server's estimate ends before it
  (the estimate is too low) extends it one row past the window, so the next page shows where the list ends - an
  estimate lower than the real count hides nothing. Such a Reset keeps every cached row at its index
  (`ResetKeptPositions`): a selection restored after it is not scrolled into view. Content changes are then found by
  the refresh, which compares the re-read objects by DN. A DC that positions windows approximately may show a row
  twice, or skip one, where two full windows meet; stitching full windows by DN was left out (the positions themselves
  are unknown, and the locate, type-to-find and the quick filter find objects by value or DN): the locate of an object
  in such a gap says that it was not found and points to *Filter this list*.
- Sorting is always on the server: the current server sort, or the clicked column; without one, `name` ascending.
  Columns the server cannot sort on (Type, Location) are ignored in the virtual mode. A sort the DC refuses falls back
  to the streaming load (which itself falls back to unsorted + local sort).
- Type-to-find: in the virtual mode the view sends typed characters (1 s window) to `FindByPrefixAsync`, which seeks
  with the VLV assertion value (the sort column, like a phone book) and selects the first row whose sort value
  starts with the text (`VirtualRowList.FindPrefixAsync`). The rows just before the seek target are checked too
  (bounded walk back): in descending order the matching block lies before the target ("mark" sorts above "m"), and
  Samba compares a value that continues with a non-ASCII letter as smaller than the text ("Kontakt 2222 Żółw" <
  "Kontakt 2222"), so its seek lands one block late (verified in the lab). Only the newest typed prefix selects: the
  answer for an older, shorter prefix that arrives later is ignored. WPF's own text search stays on for loaded
  lists (now by `Name`) and is switched off in the virtual mode (it would walk every item).
- Locate / select after load (new object, "show in container", the quick search's suggestion): the object's sort
  value (its RDN for `name`) is sought; the seek finds the entry the server positioned on by its DN on the page of the
  reported position, else on the page after or before it (the position is an estimate), and the object is that entry
  or - for equal sort values - one of the rows after it, up to the next page: at most the seek and a few page reads,
  never one request per row. One attempt per request: an object that is not found (deleted, moved out) is not sought
  again on every later refresh; when the operator asked for it, the status line says that it was not found and points
  to *Filter this list* and Refresh. A seek or page read that fails ends the locate with the read error in the status
  line (as a page that cannot be read), not with "not found". A refresh (live update) that starts while the locate's
  reads are on their way drops them (a newer generation): the object stays pending and the refresh selects it when it
  ends, also when it failed.
- Live updates and the application's own changes in a virtual list re-read the most recently shown pages and the
  count (one request per page). When the count and the objects at those positions are unchanged (an attribute
  changed - the common live update), the rows are updated in place and the view gets no Reset (a Reset regenerates
  every row container and takes the keyboard focus out of the list); the other cached pages are forgotten (a rename
  elsewhere may have moved rows there) and read again when shown. Otherwise rows keep their identity by DN
  (updated in place), the view gets one Reset and the selected DNs are re-selected after it. Rows still waiting for a
  page read the refresh dropped are asked for again (also when the refresh fails).
- The quick filter cannot filter rows that are not loaded: on a large location it becomes a server-side filter
  (`name`, `displayName`, `sAMAccountName`, `description` contain the text; debounced reload in the virtual mode).
- Status bar: "Wirtualna lista (VLV): 125 000 obiektów, sortowanie po stronie serwera: Nazwa" (the list's status
  text) and a badge in the main window status bar with a tooltip. Ctrl+A is not offered in the virtual mode (it would
  select placeholders); placeholders are never part of `Selection` and are never opened (double click / Enter). Export of a virtual list is disabled (the
  operator exports with a Find query or a saved view).
- Memory: at most 12 × 200 rows and 12 × 200 placeholders plus the selected rows; nothing is written to disk (rule 1).

### Edge cases

DC without VLV (Samba without the module, a GC), sort refused for the column, count changes (objects added/removed
while scrolling), page response with a different offset (list shrank), a new load while a fetch runs (generation
check), disposal, language switch (rows reformatted, placeholders relocalized), switching back to a small container
(normal mode), chips toggled on a large location (VLV with the combined filter), a DC whose positions and counts are
estimates or that drops its server context (see "The DC's numbers are estimates"), the end of the list when the count
estimate is higher or lower than the real number (a short or empty last window ends the list, AD's last entry for an
offset past the end is placed by DN, a full window past a count that is too low extends it a row), a refresh that
supersedes a locate, a locate whose reads fail, a Reset while a row is selected (WPF's selector reads the items from 0
until it finds the selected row - through the whole list when its page was dropped, queuing the last pages).

### Files

`src/AdMng.Core/Directory/WellKnownObjects.cs`; `src/AdMng.Presentation/Session/SessionManager.cs`;
`src/AdMng.Presentation/Navigation/{NavigationTreeViewModel,TreeNodes,WellKnownRoles}.cs`;
`src/AdMng.Presentation/Shell/ShellViewModel.WellKnown.cs` (+ small edits in `ShellViewModel.Commands.cs`);
`src/AdMng.Presentation/Lists/{VirtualRowList,ObjectListViewModel.Virtual}.cs` (+ hooks in `ObjectListViewModel.cs`,
`ObjectRowViewModel.cs`); resx en/pl; `src/AdMng.App/Views/{MainWindow.xaml,ObjectListView.xaml(.cs)}`;
`src/AdMng.Watchdog.Core/Detection/WellKnownContainers.cs`; test doubles (`FakeDirectoryBuilder`, `FakeSchema`,
`InMemoryDirectorySession`, `TestDirectory`).

### Tests

Presentation (InMemoryDirectorySession with VLV, seek - optionally with Samba's comparison -, refusal, holds and a
request log): switch at the threshold, no
switch below it or for views, fallback when VLV/sort is refused, pages on demand, bounded cache and pending queue,
placeholders and Replace notifications, server sort on header click, type-to-find (ascending and descending), locate,
live update (count change → Reset, selection by DN), quick filter on the server, status text. `EstimatingDcVirtualListTests`
run the locate (the quick search's suggestion with the container shown, and from another container), type-to-find, the
quick filter, live updates and the end of the list against modelled DCs (`VirtualListDcModel` in `AdMng.Testing`: reported
positions that differ, approximate positioning, count estimates, dropped contexts, and combinations) with a WPF-like view
(`ListViewEmulator`: after every Reset item 0 and the shown rows are read again, and the selection is looked up by reading
the items from 0 as `Selector.LocateSelectedItems` does), and on an exact DC; a UI test does the locate on the real
ListView over the estimating fake, with and without a row selected before. UI tests: the tree
badge and the virtual list binding without binding errors. Lab (`AdMng.Directory.IntegrationTests`): an OU with
3000 contacts created once per run in the run OU (removed with it by `LabCleanup`), VLV windows across the whole
list, descending order, seek in both directions, and `VirtualRowList` (pages, seek, type-to-find in both directions,
refresh after a new object, a seek after other lists evicted its server context - Samba's LDAP 12, sent again without
it) over the real session - the integration test project references Presentation for that.
