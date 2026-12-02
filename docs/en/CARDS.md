**English** · [Polski](../KARTY.md)

# Assigning RFID cards in AD Manager

AD Manager assigns proximity cards – **MIFARE Classic 1K** – to user accounts: you select the people in the object list,
open **Assign cards…** and scan one card after another with a reader that works as a keyboard (an **Elatec TWN4
MultiTech** in keyboard emulation). Each scan puts the card's serial number – its **UID** – into the attribute you choose,
by default `serialNumber`. Nothing is written while you scan: the cards are written together, through the same change
plan as every bulk edit – a preview of before → after, validation, a report and undo.

Developer design note (in English): [dev/phase3-card-assignment.md](../dev/phase3-card-assignment.md).

> **State:** built and tested automatically – on a fake directory, in the Samba lab and in UI tests on Windows that
> simulate the keys of a reader. Nobody has used it with a real reader, real cards or a Windows Server domain yet; the
> pilot confirms that (chapter 10).

---

## 1. Where it is in the program

| Place | What it gives |
|---|---|
| The *Action* menu and the object list's context menu → *Assign cards…*, palette `object.assignCards` | the window **Assign cards – 12 people** for the selected user accounts (also `inetOrgPerson`) |

- One selected user is enough – a single card goes through the same window. Other selected objects (groups, computers,
  contacts) are left out, and the window says how many: *3 selected objects are not users*. With no user selected the
  command is disabled: *Select one or more user accounts*.
- The people are walked **in the order the list shows them**. Sort the list (by name, department…) to match the order of
  your card stack before you open the window.
- The window belongs to its connection window: it reads and writes through that window's domain controller and
  credentials.
- It is the batch editor with its own first step, **Scan the cards**, followed by the usual *Preview*, *Execution* and
  *Results*.

## 2. The reader

AD Manager reads the reader as a keyboard: the TWN4 "types" the card's number and a line end into the window that has the
keyboard. Nothing needs to be installed. Readers that talk PC/SC (CCID) or a virtual COM port are not read in this version.

### Setting up the TWN4

Recommended: the **keyboard firmware** (USB keyboard emulation – the reader's default), **a line end** (Enter) after every
number, **hex**, **the card's byte order** (not reversed), **no prefix or suffix**, and **the whole UID** rather than a
fixed number of bits – a fixed 32-bit output cuts 7-byte UIDs.

These are set in Elatec's own configuration tool. The names of the settings there depend on its version and were not
checked against Elatec's documentation; the pilot confirms them (chapter 10). What each reader setting means for the
program (*Settings…*, chapter 5):

| What the TWN4 sends | Setting in the program | Note |
|---|---|---|
| USB keyboard emulation | – | the only kind of reader this version reads |
| Hex (recommended) | *Input – what the reader sends* → *The reader sends*: *Hex* (default) | letter case does not matter; the separators space, `:` and `-` are ignored |
| Decimal | *The reader sends*: *Decimal* | the program takes the smallest of 4, 7 or 10 bytes that holds the number |
| The card's byte order (recommended) | *Output – what is stored* → *Byte order*: *As read* (default) | the program takes the bytes in the order the reader sends them |
| Reversed byte order | *Byte order*: *Reversed* stores the card's order again; *As read* stores the reversed number | the duplicate check finds a card in either order (chapter 8) |
| The whole UID (recommended) | – | 4, 7 and 10 bytes are accepted; other lengths are rejected (*5 bytes – not a MIFARE UID length; check the reader's output settings*) unless *Accept other lengths* is on |
| A fixed 32-bit output | – | cuts 7-byte UIDs; the window warns when cards of 4 and 7 bytes are mixed in one walk |
| Hex without leading zeros | – | one missing zero digit is put back (`4A1B2C3` is read as `04A1B2C3`), but a UID that starts with the byte `00` comes up short (a 4-byte UID as 3 bytes) and is rejected – unless *Accept other lengths* is on, which stores it short and marks the row *Unusual length*; keep the leading zeros |
| A prefix or suffix (e.g. `ID:`) | *Prefix to remove*, *Suffix to remove* | exact text, at most 16 characters; a line without it is rejected. Better: no prefix in the reader |
| Enter (recommended) or Tab after the number | – | an Enter or Tab that follows within 150 ms (a suffix such as Enter+Tab) is dropped |
| No line end | *End lines after a pause* | 300 ms of silence ends the line; without it the window says *The reader sends no line end* |
| A beep on every read | *Sounds* (on by default) | the program has tones of its own (chapter 7) |

### The keyboard layout

The reader sends keys, which Windows turns into characters through the keyboard layout. Hex is read in either letter
case, so Caps Lock does no harm, and the Polish layouts type the digits and A–F unchanged. **AZERTY** layouts (French,
Belgian) turn the digits into other characters – use another layout while you scan.

## 3. The walk

### The check scan

The first time, and whenever the input or output settings changed since they were last confirmed, the window starts with
**Check the reader**: *Scan any card twice. Nothing is assigned.* *Check the reader…* in the step's toolbar starts it
whenever no question, settings pane or typed entry is open.

1. **The first read** shows the raw text (spaces as `·`), the number of bytes, the largest gap between two characters and
   the *Possible readings*: hex and decimal input, each in the order read and reversed, decimal with and without leading
   zeros.
2. **The second read** must give the same text. If it does not, the window says *This card gives a different number on
   every read (a random ID – phones, some DESFire cards) – it cannot be used*, or *The two reads differ – the reader may
   be unstable; scan again*, and the check starts over.
3. A constant prefix or suffix the check finds is named (*Remove prefix "ID:"*); choosing a reading takes it into the
   input settings.
4. **Choose:** *Use this format* on the reading that matches the number printed on the card (chapter 4), a setting found
   by *Compare with a stored card* (chapter 4), or *Keep my settings*.
5. **Confirm and start** saves the format, a copy of the confirmed choices and the scan gap the check learned (chapter
   7) – never the card's number – and the walk starts. The next window does not ask again until the input or output
   settings change.

### Scanning

On the left the window shows the **current person** large – name, logon name, department, job title and the photo
(`thumbnailPhoto`, when there is one) – then the scan box (*Card number*), the note *Ready – scan the card of Jan
Kowalski* and the line **Last: 04A1B2C3 → Jan Kowalski (3 of 12)** with *Undo*. On the right is the list of *People*
(*No.*, *State*, *Person*, *Logon name*, *Department*, *Card*, *Notes*) and, under it, the details of the selected row. The
status line says *12 people: 7 cards scanned, 1 needs attention, 4 left*.

- **At the start** the people are read (*Reading the people: …*, with *Stop* and *Retry*); a scan meanwhile is rejected:
  *Wait – the people are still being read*. Then the cards already assigned in the domain are read in the background
  (*Reading the cards already assigned (serialNumber) – 3,200 read*); scanning does not wait for them.
- **A good scan** assigns the card to the current person, plays the accepted tone with a flash, and moves on to the next
  person who waits – after the current one in list order, or else the first from the top. The row the *Last* line names
  is highlighted for a moment.
- **A rejected scan** does not move on: the note under the scan box says why (*5 bytes – not a MIFARE UID length…*,
  *10 digits – this looks like a decimal number* with *Read input as decimal*, *17 characters – employeeID takes at most
  16; choose hex or another attribute*), with the low tone and a flash in the error colour.
- **When nobody waits, nobody is current**, and a scan is rejected: *Nobody is waiting – press Preview, or make a person
  current*.
- **States of a row:** *Waiting*, *Has a card* (the attribute already has a value), *Scanned*, *Checking…* (the assigned
  cards are still being read), *In use* (the card is on another object), *Already holds* (the scanned card is this
  person's own, in any format), *Not checked* (the assigned cards could not be read), *Skipped*; *Not found* for a person
  who could not be read.
- **Notes of a row:** *Typed by hand*, *Replaced* (a scan of this walk was replaced), *Replaces 0A0B0C0D*, *2 cards*,
  *Moved from Anna Nowak*, *Digits only*, *Unusual length*. They come back in the preview (chapter 3, *Preview, execution
  and undo*).
- **A click only inspects.** It selects a row and shows its details (current values; for *In use* the holder). A person is
  made current deliberately: a double-click, Enter on the row or *Make current* (Alt+C). *Previous person* (Alt+P) makes
  the row before the current one current, *Skip* (Alt+S) marks the current row *Skipped* and moves on, and *Remove card*
  in the details drops the row's card of this walk.
- No button of the window is the default button, and every shortcut that can act while scanning has Ctrl or Alt: a reader
  in keyboard mode sends no modifier, so a scan cannot press anything.

### Corrections

- **Undo last scan** (Ctrl+Z, or *Undo* in the *Last* line) removes the last assigned card and puts the row back as it was,
  with a card that scan replaced; that person is current again. It can be repeated: the window keeps its scans as a stack.
- **A repeated read** – the same card as the last one accepted, before any other card – is dropped with the quiet note
  *Same card again – ignored*, without a tone: readers send the card again while it stays at the reader. After *Undo last
  scan* the same card can be scanned for the right person.
- **The same card for a second person** is rejected: *Already scanned for Anna Nowak*. The note has *Move it here*
  (Alt+M): the card leaves Anna (her row waits again) and goes to the current person, marked *Moved from Anna Nowak*.
- **A new card for a person who has a card from this walk** is held with the question *Jan Kowalski already has 04A1B2C3
  from this walk – replace it with 0BB2C3D4?* – *Replace* (Alt+R) or *Keep* (Alt+K). Other scans are rejected until you
  answer (*Answer the question first*).
- **Digits only.** In hex mode a line of digits only and of a UID length is accepted and marked *Digits only*. A second
  such line in a row stops the walk with the question *Every scan so far is digits only – is the reader sending decimal?* –
  *It sends decimal* (the digits-only cards are read again as decimal; a card that no longer fits is removed and named) or
  *It sends hex*. The question is not asked after the check scan of this window confirmed hex.
- **Other findings across scans:** cards of 4 and 7 bytes in one walk (*Cards of 4 and 7 bytes in one walk – check the
  reader's output (a fixed 32-bit output cuts 7-byte UIDs)*), the same foreign prefix on two rejected lines (*Every scan
  starts with "x" – remove it in the reader's settings, or set Remove prefix*, with *Remove prefix "x"*), and a line of 8
  or 14 bytes (*This looks like two cards joined – does the reader send a line end?*).

### Cards already assigned in the domain

The window reads once, into memory, the values of the chosen attribute of every person in the domain, and checks each
scan against them at once – in any format (chapter 8):

- **In use:** the card is on another object. The note names the holder, the stored value and how it matched: *This card
  is assigned to Anna Nowak (serialNumber, stored as 3283263748 – decimal, reversed)*. The row's details give the holder's
  name and distinguished name, *Stored as*, *Matched as*, and **Open holder**, which opens the holder's properties (the
  walk then shows *Paused*, and a scan into that window is stopped – chapter 7). An *In use* row goes to the preview,
  which checks again: while the card is still on its holder, the row is an error there and is not written. To move a
  card, take it off its holder first (in the holder's properties, or with the batch editor's *Remove values*).
- **A late conflict:** a card scanned while the assigned cards were still being read can turn out to be in use when they
  arrive. The window plays the attention tone and keeps the note *The card of Jan Kowalski (row 5) is already assigned to
  Anna Nowak* with *Go to row* and *Dismiss*.
- **Not checked:** when the read of the assigned cards fails or is stopped, the scanned rows are *Not checked* and the
  status line offers *Retry*. The preview checks again in any case.

### People who already have a card

They are **skipped** by default: their rows are *Has a card* and the walk never moves to them by itself. *Make current*, a
double-click, Enter on the row or *Previous person* can still make one current, and a scan then replaces their card as
in the table below, as with the option on. With *Also people who already have a card* (*Settings…*) they wait like the
others. A scan gives, by what the person holds:

| The person holds | Single-valued attribute | Multi-valued attribute (`serialNumber`) |
|---|---|---|
| nothing | the card | the card |
| other values | the card replaces them (*current → new*) | the card **replaces** them (*Replaces 0A0B0C0D*) – or, with *Keep the old card too* in the row's details, is added next to them (*2 cards*) |
| the same card, in any format | nothing changes (*Already holds*); *Store in the chosen format* rewrites that one value | the same |

Replacing is the default because a re-issued card usually replaces a lost one, and a lost card must stop working – a badge
system that takes its cards from AD would otherwise still let it in.

### Preview, execution and undo

- **Preview** is enabled while at least one row is *Scanned*, *Checking…*, *Not checked* or *In use*. It builds one change
  plan and checks everything again: every person is found by `objectGUID` (a rename or a move since does not matter), the
  attribute's value rules, your right to write it, and the assigned cards, read again. *Already holds* rows are no change,
  *In use* rows are errors with the holder and the stored value. The notes of the rows are in the *Warnings* filter
  (*Typed by hand – check the number.*, *Digits only – check that the reader sends hex.* and the others; *2 cards* is the
  warning that the attribute keeps its other values; *Replaces* shows as before → after).
- **Execute.** Above the confirmation threshold of the settings (*Ask for confirmation above (objects)*, 25 by default)
  you confirm by typing. Each person's write is a compare-and-swap of the values the plan read: if one of them was
  changed or removed meanwhile, or the card itself was added meanwhile in the same form, the write fails as a conflict
  instead of overwriting anything, and **Retry failed** plans it again. A different value someone added meanwhile to a
  multi-valued attribute (`serialNumber`) is not removed – it stays next to the card, and the write succeeds; in a
  single-valued attribute such a value makes the write fail as a conflict.
- **Undo** in the results takes the cards back, under the same condition: it fails rather than remove a value someone else
  wrote since; values others added stay.
- **Back** from the results returns to the walk, which reads the current values and the assigned cards again: the written
  cards are now *Has a card*.

### Closing, the export and the end of the session

- **Closing** with cards that were not written asks *Discard 7 scanned cards that were not written?* with the third answer
  **Export the list first**. During an execution the batch editor's question with three answers comes first (*Stop and
  close*, *Close and continue in the background*, *Don't close*).
- **Export the list…** (left in the window's footer, on every step while some cards are not written) saves a CSV file
  `cards-yyyyMMdd-HHmm.csv` with *Person*, *Logon name* and *Card (serialNumber)* – the value as it would be written. The
  file holds card numbers; the notification after the save says *The file holds card values. Keep it as safe as the data
  of the badge system.*
- **When the session of the window ends** the rows stay visible, scanning stops (*The session of this window ended –
  scanning stopped. Export the list to keep the scanned cards.*) and the guard of chapter 7 stays on.

## 4. Matching the number printed on a card

Many cards carry a printed number, and badge systems show their own. It seldom equals what the reader sends: often it is
the decimal value of the bytes in reversed order. The same card in the formats of the program (the reader sends hex in the
card's order):

| Setting | UID `04 A1 B2 C3` (4-byte NUID) | UID `04 52 6F 1A 2B 3C 80` (7-byte) |
|---|---|---|
| Hex, upper case, as read (default) | `04A1B2C3` | `04526F1A2B3C80` |
| Hex, lower case | `04a1b2c3` | `04526f1a2b3c80` |
| Hex, upper case, separator `:` | `04:A1:B2:C3` | `04:52:6F:1A:2B:3C:80` |
| Hex, upper case, reversed | `C3B2A104` | `803C2B1A6F5204` |
| Decimal, as read | `77705923` | `1216537040731264` |
| Decimal, as read, full width | `0077705923` | `01216537040731264` |
| Decimal, reversed (the number many access systems print on the card) | `3283263748` | `36094952843727364` |

**With the check scan:** scan the card twice and look for its printed number among the *Possible readings*; press *Use
this format* on the reading that equals it, then *Confirm and start*. If no reading equals it, the printed number is not
the UID (for example a number of the badge system) – use *Compare with a stored card*, or ask the badge system's
supplier what it stores.

### Compare with a stored card

This is the quickest way to store cards exactly as the badge system already stores them. It needs a person of this walk
whose row is *Has a card* – include one such person in the selection when you open the window.

1. In the check scan, under *Compare with a stored card*, choose that person in the list (*Pick a person whose row is
   "Has a card", then scan their card*) and press **Compare with a stored card**.
2. Scan that person's card.
3. The window lists every setting that reproduces one of their stored values exactly: hex in both letter cases, both
   byte orders and every separator, decimal in both orders with and without leading zeros and at the stored value's own
   width – each for hex and for decimal input – and *As sent* (*These settings reproduce a stored value of Jan
   Kowalski:*). Press *Use this format* on one of them, then *Confirm and start*.
4. *No setting reproduces a stored value of Jan Kowalski – check that it is their card, or use As sent* means the stored
   value is not this card in any format of the program.

### Type a number…

For a card the reader cannot read, or a number from a list: **Type a number…** (Alt+T) opens *Type the number printed on
the card* in place of the scan box, with its own *Format of the typed number* – *Decimal* by default, and the byte order
(*Reversed* when the printed number is the reversed one). *Assign* assigns it to the current person, *Close* (or Esc)
closes the entry. The card is marked *Typed by hand*, and the preview warns *Typed by hand – check the number.* A line
that comes into the entry at reader speed is rejected: *This came from the reader – close the entry to scan*.

## 5. The settings

**Settings…** (Alt+O) opens the pane *Card settings* over the step; the walk is paused meanwhile (*Paused – close the
settings to scan*). The choices are a draft: **Apply** says what it will do – *Apply – 30 scanned cards will be shown in
the new format* or, for another attribute, *Apply – the current values are read again and 30 scanned cards are checked
again* – and **Cancel** (or Esc) drops them. When a scanned card does not fit the draft (a fixed width too small, a value
too long for the attribute, a prefix missing for *As sent*), the pane says why and *Apply* stays disabled: an Apply never
drops a card.

- **Attribute.** Each entry shows the attribute's display name and its LDAP name (the LDAP name alone where the schema
  has no display name), its kind (*text* or *digits*), single- or multi-valued and the length limit. *Suggested* first:
  `serialNumber`, `employeeNumber`, `employeeID`, `extensionAttribute1`–`15` and `msDS-cloudExtensionAttribute1`–`20`
  where the schema has them; then *Name suggests a card* – attributes from the whole schema whose LDAP name contains
  `csn`, `card`, `kart`, `rfid`, `badge`, `mifare` or `legit` (a custom `uLLegPracCSN`, for example); then *Other
  attributes* (text and digits attributes allowed on both users and `inetOrgPerson`, and the attribute you used last
  when only some accounts' classes allow it). An attribute that only an auxiliary class of some accounts brings says
  *only on accounts whose classes allow it*: the walk reads it with the people, and a person whose classes do not allow
  it is *Skipped* with *The classes of this account do not allow …* – a card already scanned for such a person stays and
  waits until an attribute their classes allow is applied. An attribute of digits only (Numeric String) is always
  listed; choosing it sets *Decimal*, and the pane does not take a hex output for it. Not offered: identities
  (`sAMAccountName`, `userPrincipalName`, `mail`, `proxyAddresses`, `displayName`), `description` (one value on users),
  secret and confidential attributes, and read-only, binary, linked and DN attributes. Under the list: for `employeeID`
  and `employeeNumber` *Also used as an HR number: CSV import key, match attribute of the bulk creation wizard; the
  Watchdog reports its changes*, and *Your account may not write it on Jan Kowalski – the preview checks everyone* when
  the first person's effective rights lack it (for an attribute that only some accounts' classes allow, only when that
  person's classes allow it). The default is the attribute you used last. When it cannot be used (not in the domain's
  schema, binary data, secret or confidential, or no card number can be written to it), the walk says so in a note at
  the top of the step and uses `serialNumber` (else `employeeNumber`) – the setting changes only with *Apply*. Where the
  forest has no display name for `serialNumber`, the program calls it *Serial number* – also in the list's columns.
- **Also people who already have a card** (off by default – chapter 3).
- **Input – what the reader sends:** *The reader sends* (*Hex* or *Decimal*), *Prefix to remove*, *Suffix to remove*,
  *Accept other lengths* (rows of other lengths are marked *Unusual length*), *End lines after a pause*.
- **Output – what is stored:** *Encoding* (*Hex, upper case* – the default, *Hex, lower case*, *Decimal*, *As sent*),
  *Byte order* (*As read*, *Reversed*), *Hex separator* (*None*, *Colon (:)*, *Space*, *Dash (-)*), *Decimal leading
  zeros* (*No leading zeros*, *Full width* – 10 digits for 4 bytes, 17 for 7, 25 for 10 – or *Fixed width* with its
  *Width*, 1–64: a longer value is rejected, never cut) and an *Example*. **As sent** stores the line exactly as the reader
  sent it, after the prefix and suffix are removed, without reading it as a number – for a reader already set up exactly
  as the door system expects, or for formats the program does not read (Wiegand).
- **Typed numbers:** the format of *Type a number…*.
- **Sounds** (on by default): *The reader beeps on every read – a beep without the program's tone means the scan went
  somewhere else*.
- **Last scan:** the raw text of the last line, its bytes, the largest gap, the *Value to store* in the draft's format and
  the *Other formats* – to match a printed number while you change the settings. In memory only.

The program remembers the choices only – the attribute, *Also people who already have a card*, the input, the output, the
typed numbers' format, *Sounds*, the scan gap and the confirmed choices – never a card number, a scan, a name or a photo.
Each card window works with the settings it opened with and changes them only by its own *Apply*, check scan and offers;
a second card window's *Apply* does not change the cards of the first.

## 6. Keep the card stack away from the reader

The TWN4 reads a card through several centimetres. Keep the stack of cards away from the reader, hold one card at a time
to it and take it away before you take the next. If the next card of a stack is read with it, that card is assigned to
the wrong person – and the window finds out only when that card is scanned again (*Already scanned for Anna Nowak*: then
*Undo last scan*, or *Move it here*). After every scan glance at the **Last** line: it names the card and the person.

## 7. The keyboard and the guard

- **The card window must have the keyboard.** The note under the scan box says *Ready – scan the card of Jan Kowalski*
  only while it can take a scan; otherwise *Paused – this window does not have the keyboard* (or *Paused – close the
  settings to scan*, *Paused – answer the question to scan*, *Paused – close the entry to scan*, *Paused – the people are
  being read*, *Paused – go Back to assign more cards*). Click the window: the scan box gets the keyboard.
- **In the card window a scan always reaches the scan box.** Wherever the focus is – on a button, in the list of people,
  on *Close* or *Preview* of the footer, in an open context menu – the characters go into the scan box, so a Space or an
  Enter of a scan presses nothing. An Enter or Tab the reader sends within 150 ms after the line end is dropped. A Space or
  a Tab you press yourself still works as usual. Ctrl+Z is *Undo last scan* wherever the focus is.
- **Scan or typed.** A line of at least 4 characters whose largest gap between two characters is at most the **scan gap**
  is a scan; any other line was typed and is marked *Typed by hand*. The scan gap is 50 ms; the check scan sets it to
  1.5 times the largest gap it measured, between 30 and 100 ms.
- **Not on the other steps.** On *Preview*, *Execution* and *Results*, with the settings pane or the typed entry open, a
  read is not used: nothing is pressed – not even *Execute* – the field it fell into gets back what it held, and the window
  says *A card was read while the window was not ready – it was not used* (on the other steps: *… Go Back to assign more
  cards*). A read that lands in the typed entry itself is rejected there: *This came from the reader – close the entry to
  scan*.
- **Other windows of the program – the guard.** While a card window is open, a read into any other window of AD Manager
  – the main window and its list, another connection window, a property sheet, a dialog – is stopped: when an Enter or a
  Tab follows a run of at least 6 characters at reader speed, the Enter or Tab is not delivered, so a property sheet's *OK*
  is not pressed and the list opens nothing. A text box gets its text back and a drop-down list its selection; a password
  field is never read, and the selection of a list is not restored – the note says so. The card window comes to the front
  with the attention tone and the note *A card was read into "<window title>" and was not used. The field was restored*
  (or *Check that window*). It stays behind an open modal dialog.
- **Other programs cannot be protected.** A read while another program has the keyboard – Notepad, a browser, a chat –
  goes into that program, and AD Manager cannot see or stop it. The sign: **the reader beeps on every read; a beep
  without the program's tone means the read went somewhere else**.
- **The tones.** A card assigned – a short high tone; a read rejected – a low tone; something to check – two tones. Each
  comes with a short flash of the scan box and the current person (also with *Sounds* off, and over a remote desktop
  without sound). The tones are made by the program and do not depend on the Windows sound scheme.
- **Remote Desktop.** Over a remote desktop the timing of the keys is unreliable: the characters of a scan can arrive with
  larger gaps and the line is then marked *Typed by hand*. Run *Check the reader…* in the remote session (it learns a gap
  up to 100 ms); if scans are still marked typed, scan on a local workstation. A reader that talks PC/SC – Remote Desktop
  redirects smart-card readers – is planned for a later version.

## 8. What the duplicate check covers

The window and the preview compare the card with the values of **the chosen attribute** of **every person** (users,
`inetOrgPerson` and contacts) of **the window's domain**, in any format: hex in either letter case, with any separator
(space, `:`, `-`, `.`) or without leading zeros, decimal, and both byte orders. It does **not** cover:

- **other attributes** – a card stored in `employeeID` is not found while you assign `serialNumber`;
- **computers and other objects** – a computer's `serialNumber` often holds the hardware's serial number;
- **other domains of the forest** – the check reads one domain through the window's domain controller (in the Samba lab
  `serialNumber` is not in the global catalog);
- **values your account may not read** – their holder looks free;
- **replication** – a card written on another domain controller moments ago may not be there yet;
- **two card windows at once** – they do not see each other's scans, and two plans made before either is written both
  pass;
- **a card moved within one batch** – when A gets a new card and A's old card is scanned for B, the check sees the
  directory before the batch, so B's row is *In use*. The window says so (*Anna Nowak is a person of this walk whose card
  is being replaced – write this batch, then assign the card again*): write this batch, then assign the card to B in a
  new walk.

**Digits-only values can match in two readings.** A stored value of digits only has a hex and a decimal reading, and every
UID reversed is also a valid UID, so a different card can match. Example: UID `77 70 59 23` stored as hex `77705923`
equals the decimal reading of `04 A1 B2 C3`. With random UIDs this is rare – well under one scan in 100,000 with 10,000
stored 4-byte cards. The note shows the stored value and the reading that matched, so you can tell. There is no override in
this version: such a card is refused by the window and by the preview.

## 9. Security

- **The UID is not a secret.** A MIFARE Classic UID can be copied onto "magic" cards whose UID can be written, so a door
  system should not trust the UID alone.
- **Who can read it:** in a default domain, every authenticated user can read `serialNumber`, through the inherited read
  permissions (for example of Pre-Windows 2000 Compatible Access). In the Samba lab `serialNumber` belongs to no property
  set (it has no `attributeSecurityGUID`), is not indexed and is not in the global catalog; on Windows Server AD this is
  not confirmed yet – the pilot checks it.
- **The Watchdog** reports changes of `employeeID` and `employeeNumber`, not of `serialNumber`.
- **Nothing on disk.** Card numbers, the people, their photos and the assigned cards exist only in the window's memory
  and go with it; the settings keep choices only (chapter 5). The one exception is the list you export yourself – it holds
  card numbers, so keep it as safe as the badge system's data.
- Every write goes through the change plan: preview, validation, the session log and undo.

## 10. Limitations and pilot

Limitations of this version:

- **Keyboard emulation only.** PC/SC (CCID) and COM-port readers are not read.
- **The card window must be in front**, and reads into other programs cannot be stopped (chapter 7).
- **The duplicate check** covers one attribute, persons and one domain, and does not see replication in progress or
  another card window (chapter 8).
- **Digits-only values can match in two readings**, with no override (chapter 8).
- **No Wiegand or facility-code formats** – *As sent* stores such a line unchanged.
- **Random IDs** (phones, some DESFire cards) are found only by the check scan, not during the walk.
- **AZERTY layouts** break the digits.
- **Not in this version:** cards for computers or contacts, choosing people inside the window, removing a lost card by
  scanning it (use the batch editor's *Remove values*), finding the holder of a card by scanning it, loading an exported
  list back.

**Nothing has been tried with a real reader.** The UI tests on Windows simulate a reader's keys. The pilot confirms –
scenarios A12–A17 in [PILOT.md, chapter 3.1](PILOT.md#31-everyday-work-phases-13):

- the TWN4's output and key timing in keyboard mode, also over a remote desktop, and the names of its settings
  (chapter 2);
- the numbers printed on real cards against the table of chapter 4;
- the check scan and *Compare with a stored card* on real cards and real stored values;
- `serialNumber` on Windows Server AD: who can read it, its property set and whether its equality matching is
  case-sensitive (the Samba lab matches it case-exactly; nothing in the program depends on it);
- how long the read of the assigned cards takes in a large domain.
