**English** · [Polski](../USTAWIENIA.md)

# Sternik AD settings

Nearly everything Sternik AD remembers between runs – the language and the look, how it connects to a domain, lists and
export, confirmation thresholds, sending messages, cards, computers, Group Policy, Watchdog – is in one window:
**Tools → Settings** (Ctrl+,). Every category is also in the command palette (Ctrl+K) as *Settings: …*, for example
*Settings: Lists and export*, and opens the window on it.

The settings are **shared by all windows of the program** (the window's title: *Settings (shared by all windows)*) and
by all connections; once saved they apply at once in every open window. The program keeps them in the file
`%APPDATA%\AdMng\settings.json`: your choices and what you saved – names, distinguished names of containers, LDAP
filters, templates – never data read from the directory and never a password (chapter 15).

The window has the box **Search settings** and the list of eleven categories in three groups on the left, and the page
of the chosen category on the right: a header with the name, one sentence of description and the chapter of this guide,
and under it the cards – every setting on a card of its own with one sentence on what it does; the longer parts (for
example *Direct SMTP*, *Remote actions*) are expandable cards. Nothing changes until you click **Save**; **Cancel**
drops the changes (chapter 12).

Design note for developers: [dev/v5-settings.md](../dev/v5-settings.md).

> **Status:** the settings window in this form came in version 1.0.0. It is checked by automated tests – of the model
> on Linux and of the interface on Windows – but nobody has looked at it on a screen yet; the pilot will (chapter 16).

---

## 1. General

*What the program does when it starts, how it tells you things and how it looks.*

| Setting | What it does | Default |
|---|---|---|
| **Language** | the language of the interface: *System default*, *Polski*, *English*; messages to users have their own default language (chapter 5) | *System default* |
| **When the program starts** | *Show the Connect window* or *Connect at once (last connection)* | *Show the Connect window* |
| **Notifications** | how long the notices in the corner of the window stay: *Normal (5–12 s)*, *Longer (10–24 s)*, *Until I close them* | *Normal (5–12 s)* |

**Connect at once (last connection)** connects at once only the **first window** after the program starts, and only
with the last saved connection that uses **your Windows account** – a password is never needed. Holding **Shift** while
the program starts shows the Connect window; a new window (Ctrl+Shift+N) and *Disconnect* always show it. A connection
that fails leaves the Connect window with its message, as after a click on *Connect*.

**Notifications:** with *Normal* an error stays 12 s, a warning 8 s, the others 5 s; *Longer* – twice as long; *Until I
close them* – no time limit. The corner of the window shows four notices at most; a fifth replaces the oldest, also with
*Until I close them*. A change applies from the next notice.

### Appearance

| Setting | What it does | Default |
|---|---|---|
| **Theme** | *Light*, *Dark* or *Use system setting* | *Use system setting* |
| **Icons** | *Colour* pictures or *Monochrome* symbols; Windows high contrast always uses the monochrome ones | *Colour* |
| **Background** | *Follow the theme* (on Windows 11 the Mica material) or *Solid* – for remote desktop sessions and slower computers; takes effect after the program is restarted | *Follow the theme* |
| **Motion** | *Follow Windows* (the Windows setting "Animation effects"; without hardware acceleration there is no motion), *On*, *Off*; progress indicators always stay | *Follow Windows* |

The language and the theme change as soon as you click *Save*.

## 2. Connections

*Saved connections, what opens after connecting and how long the program waits for a domain controller.*

| Setting | What it does | Default |
|---|---|---|
| **Saved connections** | the number of saved connections; you add, change and delete them in the Connect window, a password is never saved; the button *New connection in a new window…* | – |
| **Open after connecting** | the container the first tab shows: *The domain*, *The last container of that domain* or *Pinned container: …* (the list of pinned containers) | *The domain* |

**The last container of that domain** is the newest of the recent locations (chapter 3) that belongs to the connection's
domain. When the chosen container is not in that domain or no longer exists, the first tab shows the domain and says
why. When the domain controller does not answer in time or is busy, the tab opens the chosen container and shows the
read error itself, like any list. *Disconnect* or *Change domain controller* during that read does not end with an error
message, and a container clicked in the tree meanwhile stays selected. Only the container's distinguished name is saved.

### Advanced

The expandable card *Advanced* (collapsed by default):

| Setting | What it does | Range, default |
|---|---|---|
| **Time limit of one request** | seconds a domain controller may take to answer one request; the domain controller's own limit (usually 120 s) still applies | 15–120 s, 60 s |
| **Time limit of connecting** | seconds before a domain controller that does not answer is reported | 3–60 s, 10 s |

Both limits apply from the next connection; *Change domain controller* keeps the limits of the current connection.

## 3. Lists and export

*How object lists read and show the directory, and how they are exported and copied.*

| Setting | What it does | Range, default |
|---|---|---|
| **LDAP page size** | objects a domain controller sends in one page (AD sends 1000 at most) | 50–5000, 500 |
| **Inactive after (days)** | the quick filter *Inactive* and the built-in views of inactive users and computers | 1–3650, 90 |
| **Expiring within (days)** | the quick filter *Expiring*, the built-in view of expiring accounts and the *Account expires* mark of the card owner lookup | 2–365, 30 |
| **Refresh lists automatically** | the open container refreshes itself when someone else changes its objects | on |
| **Quick filter row** | the filters above object lists, in every window at once (also in the results of the *Find* window); the toolbar button and *View → Show filters* change the same setting | on |
| **Details pane** | the summary of the selected object on the right (Ctrl+D) | on |
| **Advanced Features** | system containers such as *System* and *LostAndFound*, as in ADUC; after Save the tree of every window is read again | off |
| **Your own columns** | the number of lists whose columns you chose; *Restore default columns* | – |
| **Recent locations** | the number of containers opened recently (30 at most); *Clear* | – |

The account review and the computer review keep **their own** numbers of days (set in their windows) – the numbers of
this category do not change them.

*Restore default columns* and *Clear* act when you click *Save* and are counted as unsaved changes: the open lists then
go back to their default columns, and the list of recent locations – empty – in every window. This cannot be undone.

### Export and copy

| Setting | What it does | Default |
|---|---|---|
| **CSV separator** | the character between columns in exported CSV files: *As in the Windows regional settings* (in Polish settings a semicolon), *Semicolon (;)*, *Comma (,)*, *Tab* | as in the regional settings |
| **CSV encoding** | *UTF-8 with BOM (Excel)* or *UTF-8 without BOM* – without the byte order mark Excel guesses the encoding | *UTF-8 with BOM (Excel)* |
| **E-mail address separator** | between the addresses of *Copy as → E-mail address* and when copying the addresses of group members: *Semicolon (Outlook)*, *Comma*, *One per line* | *Semicolon (Outlook)* |

The separator and the encoding apply to **every CSV export** of the program (lists, reviews, computers, event logs,
Watchdog, `Export-AdmList` of the PowerShell window – where a `-Delimiter` given in the command wins). HTML reports stay
UTF-8 with a BOM. When a CSV file is read, the program still finds the separator by itself. The old Windows-1250
encoding is not offered: it silently loses characters outside its code page.

## 4. Changes

*When the program asks before it writes, and how much it writes at once.*

| Setting | What it does | Range, default |
|---|---|---|
| **Ask for confirmation above (objects)** | above this number a change opens its preview and asks you to type the number of objects | 1–100,000, 25 |
| **Parallel batch operations** | how many objects a batch changes at the same time on the domain controller | 1–16, 4 |

Deleting, moving and resetting passwords **always** ask, whatever the threshold. The program has three confirmation
thresholds, each for its own tool: changes in the directory (here, 25), messages to users (chapter 5, 10) and
Correspondence (chapter 6, 20).

## 5. E-mail messages

*Who sends messages to users, how, and with which limits.* Messages to users (*Send message…*) are messages from
templates with account data – for example "your password expires on …". The page is made of expandable cards:

| Card | What it holds |
|---|---|
| **Sender** | *Sender address*, *Sender name*, *Reply-to address*, *CC of every message* (for example the helpdesk), *My address for test messages* |
| **Limits and safety** | *Default language of messages* (for recipients without a preferred language; Polish), *Messages per minute* (30), *Recipients per 24 hours* (10,000), *Typed confirmation above (messages)* (10), *Allowed link domains* (one per line – links in messages may point only to them) |
| **How messages are sent** | *Automatic* (Watchdog or SMTP, never Outlook), *Through Sternik Watchdog*, *Through Outlook*, *Directly via SMTP*; with *Through Outlook* also *Outlook account* (with *Get the accounts from Outlook*; empty – the profile's default account) and *On behalf of the sender* |
| **Direct SMTP** | the header shows the server; *SMTP server*, *SMTP port* (587), *Encryption (TLS)* (*STARTTLS required (recommended)*), *Server certificate* (*Trusted by Windows* or one pinned certificate), *SMTP authentication* (*None (relay)*, *Current Windows account (Kerberos/NTLM)*, *User name and password*), *SMTP user name*, *EHLO domain*; the buttons *Test connection*, *Send a test message to me* and *Pin the certificate from the test* |
| **Salutations** | the title and gender attributes, the gender values, the neutral greetings, what an unknown gender does; the lists of given names with a gender and the title table (collapsed by default) |
| **Preview and dates** | *Formatted preview* (on: HTML messages as they will look; off: the HTML source only) and *Time zone of dates* (`Europe/Warsaw`) |

- The **SMTP password** is typed in the window and the program keeps it **in memory only** – it never goes to the
  settings file or to an export. The connection tests and the test message say in the status line how they ended.
- A TLS mode that may send without encryption (*STARTTLS when offered*, *No encryption*) has to be confirmed on this
  computer (*I understand the risk*); choosing another mode or restoring the default removes that confirmation.
- **Time zone of dates** – dates in messages and in Correspondence ("your password expires on …") are written in this
  time zone. The list shows the Windows names of the zones (the default, `Europe/Warsaw`, is the UTC+01:00 zone with
  Warsaw in its name), while the file stores the IANA id, so opening and saving the window changes nothing, also on a
  computer with another list of zones.
- An open message window applies a saved *Formatted preview* at once; the time zone applies from the next plan or read
  from the directory.

## 6. Correspondence (Outlook)

*Policies of Correspondence. The message options are set in its window.*

| Setting | What it does | Range, default |
|---|---|---|
| **Ask for confirmation above (messages)** | above this number sending asks you to type the number of messages | 1–100,000, 20 |
| **Keep the "already sent" journal (days)** | how long the journal remembers who got a message; a shorter time forgets sooner | 1–3650, 365 |
| **File from Downloads** | *Load CSV from Downloads* reads the newest file matching this pattern (a file name only, without a folder) | `*kontakty*.csv` |

The threshold applies from the next send, the pattern from the next click on *Load CSV from Downloads* (also in an open
window), the retention from the next load of the journal. The subject, the signature, the templates, the fields and the
mailboxes are set in the Correspondence window, with the message: the card *Message options and templates* has the
button *Open Correspondence (Outlook)*. Guide: [CORRESPONDENCE.md](CORRESPONDENCE.md).

## 7. Cards

*The card reader and card numbers – used to assign cards and to find their owners.*

| Setting | What it does | Default |
|---|---|---|
| **Card attribute** | the attribute *Assign cards…* writes and *Find card owner…* always searches; the list comes from the schema of the window's domain | `serialNumber` |
| **Also look in** | up to two more attributes the card owner lookup searches | none |
| **Reader format** | what the reader sends (*The reader sends*), how the number is stored in the chosen attribute (*Stored as*) and whether a check scan confirmed the format; read-only, with the button *Find card owner…* | hex |
| **Show photos** | the card owner lookup shows the person's photo from the directory; it is never saved | on |
| **Sounds** | the program's tones when a card is read; a reader's beep without the program's tone means the scan went somewhere else | on |

- **The card attribute and *Also look in*** are chosen from the same lists as in the card windows (the groups
  *Suggested*, *Name suggests a card*, *Other attributes* – [CARDS.md, chapter 5](CARDS.md#5-the-settings)). The lists
  come from the schema of the domain of the window the settings were opened from; **without a connection** they are
  disabled and the page says *Connect to choose the card attribute and see its type.* (the chosen names stay).
- Under the attribute the page shows its syntax and the domain whose schema it read, for example *uLLegPracCSN · Unicode
  String · schema of contoso.test* – the syntax decides how the domain controller compares values.
- It is **one** card attribute: *Assign cards…* writes the same attribute *Find card owner…* searches; *Also look in*
  only adds attributes to the search. The setting is shared by all domains.
- **Another card attribute** – chosen here, restored to the default or imported – makes the next card walk start with a
  check scan (the pill: *Not confirmed – the next card walk starts with a check scan*).
- **The reader format** is changed where the reader is: ⚙ in the card owner lookup or *Settings…* in *Assign cards…* –
  that is where the example and the check scan are. *Stored as* shows how the number is stored in the chosen attribute
  as the card walk will read it (an attribute that takes digits only gets the decimal form).

The program saves the choices only – attribute names and the format – never a card number, a scan, a name or a photo.

## 8. Computers

*Remote actions, restarts and the computer reports.* Expandable cards:

| Card | What it holds |
|---|---|
| **Remote actions (WinRM, Kerberos)** | *Time limit of remote actions (seconds)* (5–300, 30), *WinRM port* (empty: 5985 for HTTP or 5986 for HTTPS), *Use HTTPS for remote actions* (off), *Also refresh the users' policy* (off) |
| **Restart** | *Default restart delay (minutes)* (0–1440, 10), *Default restart message* (empty: the built-in text of the interface language) |
| **End of support set by you** | *Warn about the end of support (days ahead)* (90; also set in the computer review) and the table of your own dates (build, release class, date), which win over the built-in catalogue – for example after buying ESU |
| **Expected containers (report "Computers in unexpected OUs")** | where workstations and servers belong: one container per line, `{domain}` stands for the connection's domain |

Which reports of the computer review run, their numbers and the scope are set in the review: the card *Reports of the
computer review* has the button *Open computer review*. Details: [COMPUTERS.md, chapter
6](COMPUTERS.md#6-settings-the-computers-category).

## 9. Group Policy and certificates

*Group Policy and public key services in the tree, backups and expiry warnings.*

| Setting | What it does | Default |
|---|---|---|
| **Group Policy in the tree** | the Group Policy nodes under the domain; the same as *View → Group Policy in the tree* | on |
| **Back up before deleting** | deleting a GPO first makes a backup of it; the same box is in the window that deletes a GPO | on |
| **Backup comment** | the comment proposed for each new backup, 500 characters at most; `{0}` is the date | empty |

### Certificates

| Setting | What it does | Range, default |
|---|---|---|
| **Public Key Services in the tree** | the public key services node under the domain; the same as *View → Public Key Services in the tree* | on |
| **Certificate expiry warning (days)** | DC LDAPS, key recovery agent and published certificates expiring within this many days are marked | 1–3650, 30 |
| **CA certificate expiry warning (days)** | the same for the certificates of certification authorities – renewing a CA has to be planned | 1–3650, 180 |
| **Key file root folder** | the folder where the *Certificates* window writes the people's `.pfx` and `.sig` files (a sub-folder per person) and which the *In the folder* page scans; a local path or a network share | none – the *Issue for many people…* wizard asks on the first run |
| **Signing certificate template** | the name (`cn`) of the template used last; the wizard offers it next time | none |
| **Enrollment agent certificate** | the thumbprint of the enrollment agent certificate chosen last; the wizard chooses it if it still fits | none |
| **Generated password length** | the length of the random passwords of the `.pfx` and `.sig` files | 12–64, 12 |
| **Force a password change at first use** | the default of the run's switch: the flag `00` instead of `01` in the `.sig` file – the signing application asks for a new password | off |

The certificate expiry warning also applies to the *In the directory*, *In the folder*, *In the CA database* and
*Checks* pages of the *Certificates* window. The last five settings are the defaults of the *Issue for many people…*
wizard – every run can change them; the `.pfx` encryption (AES-256 or 3DES) is chosen for every run, not in the
settings. The root folder and the agent certificate depend on the computer and the operator, so an export of the
settings leaves them out (chapter 14).

A saved tree setting applies at once to the tree of every window. Guides: [GROUP-POLICY.md](GROUP-POLICY.md) and
[CERTIFICATES.md](CERTIFICATES.md) (the issuance settings: chapters 9 and 17).

## 10. Watchdog

*The Sternik Watchdog service this computer talks to.*

| Setting | What it does |
|---|---|
| **Service address** | read-only (*Not set* when there is none); it is changed in the Watchdog tab, which checks the service's certificate – the button *Open Watchdog* |
| **Pinned certificate** | the fingerprint of the service's certificate this computer trusts (used only while the certificate is not issued by a trusted certification authority); *Remove pin* removes it when you click *Save*, and the next connection asks for a confirmation again |

The address and the pin are **not** restored to defaults or exported – they are confirmed on each computer. Guide:
[WATCHDOG.md](WATCHDOG.md).

## 11. Saved data

*What you saved on this computer, where to manage it, and how to move or reset your settings. Nothing read from the
directory is kept.*

The cards of saved items give their number and the place where they are managed (the numbers come from the settings
file):

| Card | Where they are managed |
|---|---|
| **Saved views and pinned containers** | the *View* menu; the buttons *Import views...* and *Export views...* |
| **Saved filters** | the *Saved filters* window – the button *Manage…* |
| **Account review check sets**, **Privileged marks and rules** | the account review (the marks and rules – tab *Privileges*) – the button *Open account review* |
| **Naming profiles** | the *Create multiple accounts* window |
| **Saved event log queries** | the event logs – the button *Open event logs* |
| **Watchdog filters** | the Watchdog tab |
| **Message templates** | messages to users |
| **Correspondence templates** | Correspondence (Outlook) |

Then the cards **Export settings** and **Import settings** (chapter 14), **Restore all defaults** (chapter 13) and
**Settings folder** – the path of the folder that holds `settings.json`, with the button *Open folder*.

A button that leads to another window (*Manage…*, *Open account review*, *Open Correspondence (Outlook)* and the others
in this guide) closes the settings window – with unsaved changes it asks first – and opens that window.

## 12. Search, marks and saving

### Search

**Search settings** (Ctrl+F or F3) searches the names, descriptions and keywords of the settings in the interface
language. Names match also without Polish letters and with letters left out (*wyglad* finds *Wygląd*), descriptions and
keywords only when every typed word appears in them (also without Polish letters). In the Polish interface the keywords
also hold the English technical words: *SMTP*, *TLS*, *CSV*, *LDAP*, *WinRM*, *BOM*, *Mica*, *theme*.

- The results are grouped by category, with its name above the group; above the results it says *Results for "…": N*.
  Without results: *No setting matches "…".* with the button *Clear search*.
- **Enter** in the box opens the first result, Enter or a click on a row opens that row: the category, the card expanded
  (also a collapsed one such as *Salutations*) and its field, highlighted for two seconds (without motion – by an
  outline).
- **Esc** clears the search box; a click on a category in the list ends the search and shows its page.

### Marks: Custom, Not set, unsaved changes

- **Custom** – a preference that differs from its default; the tool tip says what the default is (*Default: 90*).
- **Not set** – an empty value of the configuration, for example the sender, the SMTP server, the expected containers,
  the Watchdog service address. The configuration has no *Custom* mark: once configured it is meant to differ from the
  default.
- **The restore button** (↶) on a card whose value differs from the default restores the default of that card only
  (chapter 13); read-only cards do not have it.
- **Unsaved changes: N** at the bottom of the window counts the changed settings; a category with changes has a dot in
  the list, and a category with a value that is not valid – an error sign. A screen reader says it in words (*Lists and
  export, unsaved changes: 2*).

### Save, Cancel and values that are not valid

- **Save** writes only the values changed in the window – values another window of the program wrote meanwhile (for
  example the last GPO backup folder) stay. Without any change it writes nothing: the settings file stays unchanged.
- **Cancel**, Esc or closing the window with unsaved changes asks *Discard unsaved changes (N)?*; Enter and Esc answer
  "no" and the window stays.
- **A value that is not valid** (for example a number out of range) disables *Save*; the error message at the bottom of
  the page has the button *Show*, which goes to the category, opens the card of that value and puts the cursor in it.
  While a value in *E-mail messages*, *Computers* or the certificate thresholds is not valid, restoring defaults and
  importing wait.
- The settings window is modal: while it is open, the other windows of the program wait (work in the background goes
  on).

### Keyboard and screen reader

| Key | What it does |
|---|---|
| Ctrl+, | opens the settings window |
| Ctrl+F, F3 | the search box |
| Ctrl+Tab, Ctrl+Shift+Tab | the next and the previous category (also with the cursor in the list of categories) |
| Tab | search → categories → the cards of the page (one stop per card, an expandable card by its header) → *Save*, *Cancel* |
| Enter | *Save* (except in the search box, the list of results and multi-line boxes) |
| Esc | clears the search; without a search – *Cancel* |

The field of every card carries the card's name and its description; a preference that differs from its default has the
state *Custom*. The page header is a heading of level 1, the sections and expandable cards of level 2.

## 13. Restoring defaults

Every restore changes only what the window shows – *Save* writes it, *Cancel* drops it. The settings are of five kinds:

| Kind | Examples | Restored |
|---|---|---|
| **Preferences** | language, theme, thresholds, numbers of days, separators, switches | by the card's button, *Restore defaults in this category* and *Restore all defaults…* |
| **Configuration** | sender and SMTP server, WinRM, expected containers, your own end-of-support dates, card attribute and format, salutations | by the card's button or *Restore all defaults…* with the box ticked |
| **Saved items** | connections, views, filters, templates, check sets, naming profiles, the lists of given names and titles | never |
| **Remembered state** | recent locations, your own columns, the parameters of the reviews, the last GPO backup folder | never (columns and locations have their own buttons, chapter 3) |
| **Trust decisions** | the pinned Watchdog certificate, the pinned SMTP certificate, the consent to send without encryption, the confirmation of the check scan | never (the consent and the confirmation go when their TLS mode or card attribute is restored, chapters 5 and 7; *Remove pin* removes the Watchdog pin, chapter 10) |

- **The card's button** (↶) restores one preference or value of the configuration.
- **Restore defaults in this category** (at the bottom of the page) restores the preferences of that category – never
  the configuration.
- **Restore all defaults…** (*Saved data*) restores every preference. With the box *Also the configuration, among others
  sender and SMTP server, card attribute and formats, WinRM, placement rules* ticked it also restores the whole
  configuration except the Watchdog service address. It asks first (*Restore all defaults?*); Enter and Esc answer "no".

A card attribute restored to its default (`serialNumber`) makes the next card walk start with a check scan (chapter 7).
Before you restore the configuration you can export the settings (chapter 14) – the export waits, though, until you save
or cancel your changes.

## 14. Exporting and importing settings

Settings move to another computer or to a colleague as a JSON file – in *Saved data*.

### Export

**Export…** writes the **saved** settings (not what was changed in the window) to the file
`AdMng-settings-YYYY-MM-DD.json`. With unsaved changes the button is disabled, and the reason is beside it: *Save or
cancel your changes first.* Two boxes decide what else goes into the file:

| Part of the file | What it holds | Default |
|---|---|---|
| **Preferences and configuration** | every preference and the configuration except the two parts below and the Watchdog service address | always |
| **E-mail: sender and server – your own addresses and the SMTP server** | the sender address and name, the reply-to address, the CC, the address for test messages, the Outlook account, the SMTP server with its port, TLS, certificate check, authentication, user name and EHLO domain | ticked |
| **Connections (domain, server, account name – never a password)** | the saved connections | not ticked |

### Import

**Import…** reads a settings file into the window:

- A file of another kind or larger than 5 MB is refused (*This is not a settings file of Sternik AD.*).
- An import changes only the settings of the parts the file holds, and only those in it – a file of an older version
  does not change settings it did not know. A setting from the file equal to the one in the window is no change, so
  importing the same file a second time changes nothing (*Every setting in the file is already as shown here – nothing
  changed.*).
- **Nothing is saved** before you click *Save*: the status line says *Imported settings: N (categories: M) – not saved
  yet. Check them and click Save.*, and *Cancel* drops the import.
- **Saved connections** from the file are added; a connection with the same name stays as it is.
- **Trust does not travel with the file.** The pinned SMTP certificate and the consent to send without encryption are
  confirmed on each computer: without them the import takes *Trusted by Windows* and *STARTTLS required* and says so
  (*The SMTP certificate pin and the TLS warning are confirmed on each computer – check E-mail messages → Direct
  SMTP.*). The import never sets the Watchdog service address, its certificate pin or the confirmation of the check
  scan.
- Another card attribute from the file makes the next card walk start with a check scan.
- While the window holds a value of *E-mail messages*, *Computers* or the certificate thresholds that is not valid, the
  import waits.

### What the file holds and what it does not

The file holds your choices only – including distinguished names of containers (for example the pinned container of
chapter 2 or the expected containers of computers) and the names of attributes you chose in the settings. **Never:**
passwords (the SMTP password included), trusted certificates and confirmations, the Watchdog service address, the key
file root folder and the enrollment agent certificate, views and filters (they have their own export), templates, naming
profiles, the lists of given names and titles, remembered state or directory data, card numbers or photos. The file's
name holds no computer or user name.

## 15. What is kept where

| What | Where | Content |
|---|---|---|
| settings | `%APPDATA%\AdMng\settings.json` | the choices of this window, saved items (connections without passwords, views = names + DNs + LDAP filters, filters, templates, profiles), remembered state (recent locations as DNs, columns, the parameters of the reviews) and trust decisions (certificate fingerprints, confirmations) |
| images of message templates | `%APPDATA%\AdMng\message-images` | images the operator put into templates |
| the "already sent" journal of Correspondence | `%APPDATA%\AdMng\correspondence\` | address hashes, send times and subjects – [CORRESPONDENCE.md, chapter 11](CORRESPONDENCE.md#11-what-is-saved-to-disk-and-what-is-not) |
| settings export | the place you choose | preferences and configuration (chapter 14) |
| certificate key files | the root folder you choose in the *Certificates* window | the people's encrypted `.pfx` and `.sig` files and their `.bak_<time>` copies – your export, not settings ([CERTIFICATES.md, chapter 18](CERTIFICATES.md#18-key-files)) |

**Not saved:** values from the directory, search results, card numbers, scans, photos, the numbers of *Saved data* (they
are counted from the settings while the window is open), connection passwords and the SMTP password (in the window's
memory only), the key file passwords, private keys and QR codes of the *Certificates* window (in the connection window's
memory only). The file `settings.json` is shared by all windows of the program; the writes of several windows do not
overwrite one another.

## 16. Limitations and pilot

- **Nobody has looked at the window on a screen yet.** The UI tests on Windows check names, layout, keyboard and the
  pages; the look in the light, dark and High Contrast themes, how it reads at 1366 × 768 with 125 % scaling and work
  with a screen reader are for the pilot (scenario I9 in [PILOT.md](PILOT.md)).
- **The guide chapter in the page header** is text, not a link: the guides are not shipped with the program.
- **The window is modal**, and its size is not remembered.
- **The card settings are shared by all domains**, while the attribute lists come from the schema of one window's
  domain.
- **Going back to an earlier version:** an older version does not know the new settings (among others *When the program
  starts*, *Notifications*, *Open after connecting*, the time limits, *Expiring within (days)*, the CSV separators and
  encoding, and the five certificate issuance settings of chapter 9) – when it saves its settings, they return to their
  defaults.
