**English** · [Polski](../PASTE-LIST.md)

# Pasting a list and the basket of objects in Sternik AD (phase 3)

The *Paste a list* window takes a list of people and objects – logon names, UPNs, e-mail addresses, employee IDs, display
names or DNs – looks them up in the domain and collects what it found in a *basket*. The basket also collects objects from
lists and search results, from different organizational units, and hands them on for bulk work. It changes nothing in the
directory itself. Technical design: [docs/dev/p3-paste-list.md](../dev/p3-paste-list.md).

## 1. How to open

- *Tools → Paste a list…* and *Tools → Basket…*; also in the command palette (Ctrl+K);
- **Add to basket**: from a selection of a list or of the results of the *Find* window (section 4).

There is one *Paste a list* window and one basket window per connection window; calling it again shows the open one.

## 2. The list

The list can be typed into **List**, pasted with **Paste** (a range copied from Excel keeps its columns) or loaded with
**Load file…** from a `.txt`, `.csv` or `.xlsx` file of up to 50 MiB (at most 10,000 entries). A semicolon also separates
entries on one line; repeated entries are joined.

For a table (at least two columns and two lines) you choose the **column with the entries** or every cell, and *The first
line is a header* is detected and can be changed. A column with a password header is never read. Below the box the window
says what was left out (limits, hidden rows, further sheets, Excel error values) and which attributes it does not search
because they are confidential in this forest.

## 3. Looking up

**The list holds** says what the entries are (by default *Automatic*, by the form of each entry), and **Look for** chooses
the object types: users, computers, groups, contacts. **Find** reads from the domain controller of the window; *Cancel*
in the button or *Stop* in the status line stops it and the finished rows stay. A change of the list, the column or an
option drops the results.

Every row has a state: **Found**, **Several matches** (the matches are listed with check boxes – none is checked, the
operator chooses), **Not found**, **Not valid**, **Another domain** or **Not checked**. **Add to basket** takes the found
and checked objects (each once); **Copy not found** copies the entries that were not found.

## 4. Add to basket from lists and search results

Select users, computers, groups or contacts in a list of the main window (also a saved view or the search results shown in
it) or in the results of the *Find* window and choose **Add to basket**:

- in the main window: the context menu of the selection, the *Action* menu or the command palette (Ctrl+K);
- in the *Find* window: the context menu of the results.

The command is enabled when the selection holds at least one object of those kinds; in the main window a greyed-out menu
item says what to select. The program reads the selected objects again from the domain controller and adds them in the
order of the list; it changes nothing in the directory. The message (in the *Find* window the status line) gives counts:

| Message | What it counts |
|---|---|
| *Added to the basket* | the objects that went into the basket |
| *Already in the basket* | were in it before; their data is current now |
| *Not added, not a user, computer, group or contact* | such as organizational units in the selection |
| *No longer found* | deleted or not readable any more since the list was loaded |
| *Rows still loading were not added* | the "Loading…" rows of a very large container: scroll to them and add again |
| *The basket holds at most 10,000 objects* | how many did not fit |

Counts of zero are left out.

## 5. The basket

The basket takes users, computers, groups and contacts (at most 10,000), without repetitions, in the order added. Objects
of other kinds (such as organizational units) are left out and counted. Changes made in the window show in the basket: a
deleted object leaves it, a moved or renamed one gets its new DN. The basket is kept across *Change Domain Controller…*
and cleared by a disconnect or another connection.

In the basket window:

| Action | Objects |
|---|---|
| *Batch edit...* – the batch editor with its change plan | all |
| *Extract values...* – the window of the [guide](EXTRACT-VALUES.md) | all |
| *E-mail addresses…* – the window of the [guide](E-MAIL.md) | users, groups and contacts |
| *Send message...* | users |
| *Correspondence (Outlook)…* | users and contacts |
| *Copy as* (name, logon name, UPN, e-mail, DN, or a table with headers) | all |

Before every action the objects are read again: current DNs and data, and the ones that are gone leave the basket. The
status line says how many were passed on, how many were left out and how many were removed. **Remove** (Delete key) takes
the selection out, **Clear** asks before emptying the basket. Only the windows that are opened change the directory,
through their change plan with its preview.

## 6. Privacy

The list, the results and the basket exist only in the memory of the windows. Nothing goes to disk or to a log, and a
loaded file is read, never copied. The program reads no password. The clipboard gets data only on an explicit *Copy*.

## 7. Limits and pilot

- The window's domain only: no global catalog and no other domains of the forest.
- No fuzzy matching (initials, swapped first and last name, missing Polish letters).
- Checked by tests against a fake directory, not yet on a Windows Server domain controller; the interface tests on
  Windows are written but have not run yet. To check in the pilot: the time for thousands of entries (above all for an unindexed attribute), which texts
  AD treats as equal, a delegated account (unreadable attributes give *Not found*), and what Excel and the Outlook *To*
  field really put on the clipboard.
