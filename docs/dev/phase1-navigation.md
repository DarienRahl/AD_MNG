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
  whole list – UI Automation, a text search – cannot queue the whole directory). A page that a seek, a locate or
  type-to-find reads while the view's read of it is on its way (or the other way round) is read once: the second
  reader joins the first; and a read past the end of the list that comes while another one's search for the end is on
  its way waits for that search instead of searching too. An answer to a page that was stored while the read was on its
  way (by that search, or by an anchored window) is not applied: AD's one entry for an offset past the end would cut the
  tail the search read by value. Loaded rows replace their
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
  evidence too (an object added and deleted while no live update reported it, both found by page reads), so an exact DC
  may - rarely - be taken for one that estimates; only window evidence makes the next virtual list of the same session
  start estimating, so F5 trusts an exact DC again. A seek shows it too, for that list: an exact DC answers the entry at
  the position it reports, within the count of the same answer, and the window asked there holds it - an entry reported
  at or past the count (window evidence), or on none of the pages around its reported position (this list only: a
  content change between the two reads explains it too), comes from a DC that estimates. That catches a DC whose windows
  look exact (full, reporting the offset asked) while it positions them approximately, which no window shows.
  Estimating, a window is the answer to the offset asked and is stored there, and the count stays (no Reset) unless a
  read shows where the list ends: a window with fewer entries than asked ends it after its entries; one that starts on a
  row the list holds before the offset asked (AD answers its last entry for an offset past the end) is placed by that
  row's DN, and a lone last row that a page read afterwards holds too is dropped (it would be shown twice). A full
  window past the count extends it to the server's estimate when that is larger; one that reaches or passes the count
  while even the server's estimate ends before it (the estimate is too low) extends it one row past the window, so the
  next page shows where the list ends - an estimate lower than the real count hides nothing. A window with one entry the
  list does not hold before it may lie past the end: AD answers its last entry for an offset past the end, and its
  numbers need not show it (the review's models report the offset asked, or a position scaled like a count twice too
  high). Taken as it was, it ended the list one row after the offset asked, the view - clamped to that end - asked the
  page before it, and the end moved down a page per Reset (fifty Resets for a count twice too high on 9,973 objects,
  round 2 of the review). The list first finds where its offset windows end (`FindEndAsync`): windows of two entries
  halve the pages between the last full page it holds and the page asked (first the page where the server reports the
  entry, and the one after it), the last page within is read in full, and the view gets one Reset - eight reads in all
  for the 9,973 objects (six of them two-entry windows), about fifteen for a million. When the full window before the
  end does not end with that entry - a DC whose windows start earlier the further down the list ends its full windows
  before its last objects, which no window asked by offset holds -, the entries after its last one up to the last entry
  are read by value (a seek on the last entry's sort value with a page before it; the list gets the sort value from its
  owner) and end the list, as a page anchored on the last entry: a refresh reads it the same way, and read again by
  offset after it left the cache, the same search finds it again (no Reset). Only when entries lie between the two: when
  the last entry directly follows the full window (a last page of one row), it is taken at the offset asked, without an
  anchor - anchored, its refresh kept the page at one row, and an object added after it was on no row until the page
  left the cache or F5 (the final review; one seek more than a page read). Not when those entries do not fit on a page,
  when the sort value is not known, or when the list never reads past a full window that ends exactly at the count (a
  count estimate that is a multiple of the page size): then the objects between the last full window and the last entry
  are on no page - the locate's anchored window, type-to-find and the quick filter find them. A window read for a page
  at or past a known end (the view or its selection walk asked for it while the count was higher) is not taken: its
  answer - AD's last entry, Samba's none - shows nothing new, and an empty one would move the end back out (a Reset each
  way, two "Loading…" rows at the end; the first Windows CI run of the UI test showed it, the fakes now answer a window
  past the end alike). A Reset that only moves the end keeps every cached row at its index (`ResetKeptPositions`): a
  selection restored after it is not scrolled into view. Content changes are then found by the refresh, which compares
  the re-read objects by DN; when they moved, a short window is placed by the refresh's own windows, not by the rows
  cached before it: it starts at its first entry's index when an earlier window of the same refresh holds that entry
  (AD's last entry for an offset past an end that removed objects moved back), else it is taken as answered. Placed by
  the rows cached before the refresh, an object added before the end moved the last row of the page before into the last
  window, and placed at its old index that row was on no page and the count did not grow (the final review); taken as
  answered, the last object left after the last ones were removed - also by the operator's own delete - was shown twice
  with the count one too high (its follow-up). A DC that positions windows approximately may show a row twice, or skip
  one, where two full windows meet; stitching full windows by DN was left out (the positions themselves are unknown, and
  the locate, type-to-find and the quick filter find objects by value or DN). An object shown twice has a row on each
  page, and `IndexOf` finds each where it was stored. An object in such a gap is found by the anchored window (below).
- **Anchored window.** When the seek's entry or the located object is not on the page of the estimate or its neighbours
  and the list estimates, one window anchored on it is read: a seek with `BeforeCount` = page size - 1
  (`VirtualListRequest.BeforeCount`, VLV beforeCount; the page's `Offset` stays the target's position) and page size
  entries from the target on, so the target is in the answer whatever the positions (`VirtualRowList.AnchorAsync`,
  `PlaceAnchored`). The page that holds the object's reported position - the server's position of the sought entry,
  moved by the entries between it and the object (equal sort values), never before the entries the answer holds before
  it (fewer than asked: the answer starts at the start of the list, the position is exact) and not past the count (or
  the server's own estimate while the end is not known) - takes a full page of the answer's entries around the object in
  place of its rows: the changed rows of a cached page get one Replace each (no Reset, rows that stay keep their
  identity, the rows that left are released), a page that was not read replaces its placeholders. An answer that ends
  the list (fewer entries after the sought one than asked) is placed so that its last entry is the list's last row - at
  the count when the list knows where it ends or the server's end is less than a page away from it (both are estimates),
  else where the server puts it; an answer smaller than a page is the whole list. Only these two change the count (one
  Reset that keeps the other rows at their indexes), or a page past the count while the list does not know where it ends
  (like a full window). When it knows, the page ends there, without the answer's entries past it: moving the end out
  would be moved back by the next page read by offset - a Reset each way, without end while the pages the selection walk
  queues evict the anchored page (seen with three cached pages). The rows next to the page keep their positions, so the
  seam moves: an entry may now be shown twice or not at all where the anchored page meets its neighbours - another
  locate finds that one the same way. The list remembers which cached pages an anchored window placed (the sort value
  and the object; forgotten when the page leaves the cache or is read otherwise): a refresh reads such a page around its
  object again, the object kept at its index and the page its number of rows - read by offset, the DC would answer the
  rows after the gap there, which would look like a change (a Reset and a new locate after every edit of the located
  object), and a full page where the page ends the list would move the end out and the next page read by offset back
  (two Resets per live update). Objects added past the end of such a list are shown once the page left the cache, or
  after F5. An exact DC never needs the anchored window (its pages hold every object); an object the anchored window
  does not hold either is not in the list (on its value's run: see the locate). Type-to-find seeks the same way and
  takes its match by DN after the walk back (a page read on the way may have ended the list before an index); it places
  the window anchored on the seek's entry only when the walk back will find a match there (the entry or the one before
  it starts with the text), so a text that matches nothing leaves the rows as they are. The anchored window trusts the
  position the server reports for the seek. A DC whose offset windows are right while it reports the seek's position
  more than a page off (A with a large error; the windows of AD's fractional positioning are likely consistent with its
  reported positions) gets the page placed at the reported position: the cached rows there are replaced by entries from
  elsewhere, which are then shown twice while the page's own objects are not shown, until the page leaves the cache or
  F5. Telling that from a DC whose windows are off by more than a page while it reports the right position (A'15,
  covered) needs pages nobody asked for, so it was left out.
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
- Locate / select after load (new object, "show in container", the quick search's suggestion): the object's sort value
  (its RDN for `name`) is sought; the seek finds the entry the server positioned on by its DN on the page of the
  reported position, else on the page after or before it (the position is an estimate), and the object is that entry or
  - for equal sort values - one of the rows after it, up to the next page, and while the last row read still has the
  value (a department, a description shared by many) up to five pages more; on a DC whose numbers are estimates, an
  object on none of these pages (between two windows of a DC that positions them approximately) is placed by the
  anchored window (above) and selected: at most the seek, a few page reads and two anchored windows (the seek's entry,
  the object), never one request per row. One attempt per request: an object that is not found (deleted, moved out) is
  not sought again on every later refresh; when the operator asked for it, the status line says that it was not found
  and points to *Filter this list* and Refresh - but only when the search covered every row that shares the object's
  value: no entry follows the value, or the rows read go on past the value's run or reach the end of the list (on an
  estimating DC the anchored window decides, as the pages read by offset may skip rows: its run ends within it). An
  object without a value in the sort column (nothing to seek) or deeper in a run than the search reads gets
  `List.Status.NotLocatedInList` instead: it could not be shown, the list is sorted by that column, and the operator may
  filter or sort by name (1.0.0 said nothing). A seek or page read that fails ends the locate with the read error in the
  status line (as a page that cannot be read), not with "not found". A refresh (live update) that starts while the
  locate's reads are on their way drops them (a newer generation): the object stays pending and the refresh selects it
  when it ends, also when it failed.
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
until it finds the selected row - through the whole list when its page was dropped, queuing the last pages), an object
between two windows of a DC that positions them approximately (the anchored window: at a page boundary, the first and
the last row, a gap longer than a page), type-to-find of the last object while the list finds where it ends, a DC
whose windows look exact while it positions them approximately, an anchored page at a known end, a window read past
a known end, a run of equal sort values longer than the locate reads, an object without the sort value, a count
estimate far too high while the DC reports a window past the end at the offset asked (End, a drag of the thumb: the
end search), the last objects of a DC whose windows start earlier the further down the list (the tail read by value).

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
request log): switch at the threshold, no switch below it or for views, fallback when VLV/sort is refused, pages on
demand, bounded cache and pending queue, a page the view and a locate ask for at once (read once, whichever asks
first) and two reads past the end at once (one search for the end; a second read of the tail page leaves the rows the
search read, whether it is answered during or after the search), placeholders and Replace notifications, server
sort on header click, type-to-find (ascending and descending), locate, live update (count change → Reset, selection by
DN), quick filter on the server, status text. `EstimatingDcVirtualListTests` run the locate (the quick search's
suggestion with the container shown, and from another container), type-to-find, the quick filter, live updates and the
end of the list against
modelled DCs (`VirtualListDcModel` in `AdMng.Testing`: reported positions that differ, approximate positioning, count
estimates, dropped contexts, and combinations) with a WPF-like view (`ListViewEmulator`: after every Reset item 0 and
the shown rows are read again, and the selection is looked up by reading the items from 0 as
`Selector.LocateSelectedItems` does), and on an exact DC; the anchored window (where it puts the object: the start, the
middle, the end, equal sort values, a count that is too low, a list smaller than a page; Replace notifications on the
shown page, no Reset; the locate and type-to-find of objects between two windows under A', A'-, A'0, a gap of 15, A'+B+C
and DCs whose windows look exact - A'r, A'r-, drift-; type-to-find of a text that matches nothing; live updates of a
located object in place); the quick filter's server list of a hundred matches scrolled to the end; the Windows UI test's
scenario (a row selected, the locate near the end; the fakes' answer to a window past the end like AD's and like
Samba's) - the count never moves back out of a known end; a run of equal sort values and an object without the sort
value (the status line never claims that an object the list holds is missing); the end of a list behind a count twice or
a quarter too high (End and a drag of the thumb, also with a row selected whose page left the cache: one Reset, a
bounded number of reads) and the tail of a DC whose windows start earlier the further down the list (every object shown,
the tail kept when its page is read again, a live update at the end in place); a live update that adds an object while
the end is shown - after the last object or before the shown rows, with a last page of one or two rows, under A and a
count twice too high (right after the refresh the list is one longer and its end shows the last objects; every object
near the end is on a row), and one that removes the last object, the last two or the first, also the operator's own
delete of the last objects at the program's page size (right after the refresh the list is that much shorter and every
row at the end shows the object of its index). Its nested classes `Stress` (randomized operator sessions against six
modelled DCs: every step settles, reads a bounded number of pages and selects what was sought) and `EndOfTheList`
(reported positions and count estimates that are off, with type-to-find of the last object; locates at the end with a
row selected, each followed by a live update, under four DCs whose offset reads end the list elsewhere than the seek's
positions) are a bounded subset of the review's adversarial suite (about 45 s together, next to the other scenarios).
The review's model that answers every request differently stays out of it: with the tests' three cached pages and
answers that come back before the view's next layout pass, the pages the selection walk queues evict the shown last
page, and each read of it ends the list elsewhere (a few more Resets in a row; WPF lays out before the network answers,
and the app caches twelve pages). For the same reason the scenarios that bound what one locate reads, or how many shown
rows turn back into "Loading…" (the suggestion in the shown container, an object deleted meanwhile), keep the app's
twelve pages: with three, the locate's pages, the view's and those the selection walk queues do not fit, and which of
them leave the cache - to be read again - depends on whether the emulated layout pass or the fake's answers come first,
which a loaded machine turns around. For the same reason no scenario waits a fixed time for the list: it waits until the
list is idle - no request on its way (`VirtualRowList.RequestsInFlight`), no page waiting for the pump, no layout pass
owed, nothing read or reset for several passes in a row - and only then counts, then leaves it alone a second to show
that nothing more comes. The fakes refuse the windows the real session refuses (a negative offset, count before the
target or count estimate, no entry from the target on) and record the window asked. A UI test does the locate on the
real ListView over the estimating fake, with and without a row selected before (exactly two Resets; a failure prints the
counts at the Resets and the requests). UI tests: the tree badge and the virtual list binding without binding errors.
Lab (`AdMng.Directory.IntegrationTests`): an OU with 3000 contacts created once per run in the run OU (removed with it
by `LabCleanup`), VLV windows across the whole list, descending order, seek in both directions, and `VirtualRowList`
(pages, seek, type-to-find in both directions, refresh after a new object, a seek after other lists evicted its server
context - Samba's LDAP 12, sent again without it) over the real session - the integration test project references
Presentation for that -, and a seek with entries before its target (the target and the entries before it, fewer at the
start, the target's position; both directions, by offset too).
