**English** · [Polski](../POWERSHELL.md)

# The PowerShell window in Sternik AD (stages R1, R2a and R2b)

This document describes the **PowerShell** window: a command line next to the connection window, with Sternik AD's own
**read commands** (`Get-AdmUser`, `Search-AdmObject` and the others), results that are ordinary PowerShell objects, a grid
for them, the **commands that collect changes in a plan** (`Set-AdmObject`, `Disable-AdmAccount` and others, also `New-AdmUser`
and `Set-AdmAccountPassword`, chapter 9) and the rules that keep it safe. No command changes the directory by itself: changes go into the plan, and you execute them in
its preview.
Technical design: [docs/dev/r1-powershell-window.md](../dev/r1-powershell-window.md),
[docs/dev/r2-powershell-writes.md](../dev/r2-powershell-writes.md) and [docs/dev/r2b-powershell-create.md](../dev/r2b-powershell-create.md); the owner's decisions and their
reasons: [ADR-0010](adr/0010-powershell-window-embedded-engine.md).

Rules that apply everywhere:

- **Nothing from the directory goes to disk.** The text in the window, the results and the command history exist only in
  the memory of the window and disappear with it. A file is created only when the operator names it or chooses it in
  *Save As* (chapter 5). Group Policy can change this from outside the program – chapter 8.
- **No command writes to the directory.** Writes go through the change plan (preview, audit, rollback): the commands that
  change objects only add operations to it, and you execute them in its preview (chapter 9).
- **One domain controller per window.** The commands read through the window's own session: the same domain controller and
  the same account as the window they belong to. They have no `-Server` and no `-Credential` parameter, and a script in the
  default mode cannot reach the window's session or its password (chapter 7).
- **Escaped values.** Whatever you type in a parameter is a value, never a piece of a filter (chapter 3).

## 1. What the window is and how to open it

*Tools → PowerShell…* in a connection window, **Ctrl+Shift+P**, or the command palette (`tools.powershell`). Each connection
window has one PowerShell window; it belongs to that connection, shows its domain, domain controller and account in the
title (*contoso.test – dc01.contoso.test – CONTOSO\admin – PowerShell*), and closes with it. Windows of two connections do
not share anything: each has its own PowerShell session (a *runspace*) and its own variables.

The window runs **PowerShell 7.6 built into Sternik AD**. You do not need `pwsh.exe`, Windows PowerShell or the RSAT modules,
and you do not sign in again. The first window of a program run takes under a second to start (the status line says
*Starting PowerShell…*); the next ones are quick.

From top to bottom the window has:

- the **status line**: what the window is doing (*Running the command…*, *The command finished: 12 lines of output in the
  window, 0.8 s*, *The command was stopped after 3 s*) with **Stop**; errors and warnings have an icon, not only a colour,
  and a screen reader hears *Error:*, *Warning:* or *Note:* before such a line of the output;
- **notes that last** – what Group Policy or your own `powershell.config.json` records (chapter 8), *Trusted mode is on* (chapter 7), and *The oldest N lines
  were removed from this window* (the window keeps the last 20,000 lines);
- the **output area**: the commands you ran and what they wrote, with errors and warnings in the window's colours;
- the **command line** with *Run* (while a command runs it is *Stop*), *Clear* and the *Trusted mode (FullLanguage)* switch.

When the window opens it writes three lines: which language mode it is in, how to find the commands
(`Get-Command *-Adm*`, `Get-Help <command>`, with the name of this guide) and that the commands which change objects only add
to the plan. The panel of the **pending plan** appears under the output when the plan holds something (chapter 9).

Closing the window while a command runs asks *Stop the running operation and close the window?* – whatever you typed can do
anything in the trusted mode, so the window treats a running command like any operation that may write.

## 2. Commands

The names are the same in the English and the Polish interface. `Get-Command *-Adm*` lists them, `Get-Help <command>
-Examples` shows the help with examples (in English, like the help of PowerShell itself). The errors and warnings of
Sternik AD's commands are in the language of the interface; the messages of the PowerShell engine (such as *The term '…' is not
recognized*) and the refusals of the window's session itself (chapter 7) are English, as in any PowerShell console. The commands
have no `-Server` and no `-Credential` parameter: they always use the window's session.

| Command | What it does | Example |
|---|---|---|
| `Get-AdmVersion` | The versions of Sternik AD and of the engine, the language mode and the domain, controller and account of the window | `Get-AdmVersion` |
| `Get-AdmObject` | One object by identity, or the objects a ready LDAP filter finds | `Get-AdmObject 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test' -Properties description` |
| `Get-AdmUser` | User accounts, by identity or by filters | `Get-AdmUser -Department 'Księgowość' -Enabled $true -Properties mail,title` |
| `Get-AdmGroup` | Groups, by identity or by filters | `Get-AdmGroup -Name 'GG_*' -GroupScope Global -GroupCategory Security` |
| `Get-AdmComputer` | Computer accounts, by identity or by filters | `Get-AdmComputer -OperatingSystem 'Windows 11*' -Enabled $true` |
| `Get-AdmGroupMember` | The members of a group; with `-Recursive` also those of nested groups | `Get-AdmGroupMember GG_IT -Recursive` |
| `Search-AdmObject` | Objects by the value of an attribute, or by a ready LDAP filter | `Search-AdmObject -Attribute description -Value 'Łukasz (Kraków)*' -Match StartsWith` |
| `Out-AdmGrid` | The objects of the pipeline in a grid window (chapter 4) | `Get-AdmUser -Department IT \| Out-AdmGrid -Title 'IT staff'` |
| `Open-AdmObject` | Opens the properties of an object in the program | `Open-AdmObject jan.kowalski` |
| `Export-AdmList` | The objects of the pipeline to a CSV file (chapter 5) | `Get-AdmUser -Department IT \| Export-AdmList C:\Temp\it.csv` |

**Identity** (`-Identity`, the first parameter of `Get-AdmObject`, `Get-AdmUser`, `Get-AdmGroup`, `Get-AdmComputer`,
`Get-AdmGroupMember` and `Open-AdmObject`) is recognised by its shape, not guessed: a distinguished name (read where it is),
an `objectGUID` (also `<GUID=…>`), a SID (`S-1-5-…`, also `<SID=…>`), otherwise a `sAMAccountName` (a user or object also
by user principal name; a computer with or without the `$`). The type of the command is part of the search:
`Get-AdmUser` returns only user accounts, so a computer with the same name is never returned by it. An identity that finds
nothing is an error that says so (*Cannot find a user with identity 'nobody' …: it does not exist, or this account cannot
see it*); the error has the same id (`AdmObjectNotFound`) in every language, and a read the domain controller did not do (a
timeout, a refusal) is one error with the id of that cause, not also "not found". A distinguished name with a comma in a value must be quoted: `'CN=Kowalski\, Jan,OU=IT,DC=contoso,DC=test'`.

**Filters** of `Get-AdmUser`, `Get-AdmGroup` and `Get-AdmComputer`: each parameter narrows the result (they are combined
with *and*) and takes `*` as a wildcard.

- Users: `-Name`, `-SamAccountName`, `-UserPrincipalName`, `-GivenName`, `-Surname`, `-DisplayName`, `-Mail`, `-Department`,
  `-Title`, `-Company`, `-Description`, `-Enabled`.
- Groups: `-Name`, `-SamAccountName`, `-Description`, `-GroupScope` (`DomainLocal`, `Global`, `Universal`), `-GroupCategory`
  (`Security`, `Distribution`).
- Computers: `-Name`, `-SamAccountName`, `-DnsHostName`, `-OperatingSystem`, `-Location`, `-Description`, `-Enabled`.
- Each of the three also takes `-LdapFilter`, a ready LDAP filter that is added to the others. Its syntax is checked first
  (the same check as in the *Find* window), so a mistake is an error before anything is read.

**Common parameters** of the read commands:

- `-Properties name1,name2` – attributes to return besides the usual ones (names from the schema, completed with Tab; an
  unknown name is an error before anything is read; `*` asks for everything the account may read);
- `-SearchBase 'OU=…'` and `-SearchScope Base|OneLevel|Subtree` (alias `-Scope`) – where to search; Tab completes the
  domain's naming contexts and the containers the window has already returned. An identity given as a distinguished name is
  read where it is, but a `-SearchBase` that is not a distinguished name is an error beside such identities too;
- `-ResultPageSize` (1–10000, 500 by default) and `-ResultSetSize` (0 = all) – the size of a page and the limit of the result.
  The limit is the whole command's, not each read's: `'jan.kowalski', 'anna.nowak', 'piotr.zielinski' | Get-AdmUser
  -ResultSetSize 2` returns two objects and does not read the third identity at all (nor report it as not found or invalid); the
  same for the groups of `Get-AdmGroupMember`.

**`Get-AdmGroupMember`.** Without `-Recursive`: the direct members (a group of any size, also beyond 1,500 members).
With `-Recursive`: the same list as *All (nested)* on the *Members* page of the program – the domain controller evaluates
the nesting, a cycle of groups ends it, and **the nested groups themselves are in the result**; `-ExcludeGroups` leaves them
out and gives only the accounts and computers. Members whose *primary group* is this group are not members here (as on the
*Members* tab).

**`Search-AdmObject`.** `Search-AdmObject <name>` looks for objects whose `name` is exactly that; `-Attribute a,b -Value x,y`
looks for objects where any of the attributes has any of the values; `-Match Exact|StartsWith|Contains|EndsWith` says how
the value is compared; `-ObjectClass` narrows the type; `-Filter '(…)'` is a ready LDAP filter. It refuses to compare
secret attributes (for example the LAPS password): a search could be used to guess them.

**The usual cmdlets for objects work as in any PowerShell.** `Where-Object`, `Select-Object`, `Sort-Object`, `Group-Object`,
`Measure-Object`, `Format-Table`, `Format-List`, `ForEach-Object`, variables, `if`, `foreach` and the like – the window has
a fixed list of commands, given in chapter 7. A script block is typed directly, e.g.
`Get-AdmUser -Enabled $true | Where-Object { $_.LockedOut } | Select-Object Name, sAMAccountName`.

A real session (the sample company of the test directory):

```text
PS> Get-AdmVersion

ApplicationVersion : 1.2.3-test
EngineVersion      : 7.6.11
LanguageMode       : Constrained
Domain             : contoso.test
DomainController   : dc01.contoso.test
Account            : CONTOSO\Administrator

PS> Get-AdmUser -Department 'Księgowość' -Enabled $true

Name                   sAMAccountName       Enabled DistinguishedName
----                   --------------       ------- -----------------
Małgorzata Wójcik      malgorzata.wojcik    True    CN=Małgorzata Wójcik,OU=Księgowość,OU=Pracownicy,OU=Firma,DC=conto…
Grażyna Dąbrowska      grazyna.dabrowska    True    CN=Grażyna Dąbrowska,OU=Księgowość,OU=Pracownicy,OU=Firma,DC=conto…

PS> Get-AdmUser -Identity nobody
Get-AdmUser: Cannot find a user with identity 'nobody' under 'DC=contoso,DC=test': it does not exist, or this account cannot see it.
```

## 3. Escaping and wildcards

The commands never paste your text into a filter. Every value is escaped by the same code the program's search box uses
(RFC 4515), so a parenthesis, an asterisk, a backslash, a quote or a Polish letter in a value is just a character.

- In `Get-AdmUser`, `Get-AdmGroup` and `Get-AdmComputer` the **asterisk is a wildcard** (`-Name 'Jan*'` is what an
  administrator means); everything else in the value is literal.
- In `Search-AdmObject` **no character is a wildcard**: the value is taken literally and `-Match` says how it is compared.
  `Search-AdmObject 'Łukasz (Kraków)*\'` finds exactly an object whose name is `Łukasz (Kraków)*\`, nothing else.
  For a "starts with" search, use `-Match StartsWith`.
- A ready filter (`-LdapFilter`, `-Filter`) is **yours**: it is checked for syntax and sent as written. Escape its values
  yourself (`\28` for `(`, `\29` for `)`, `\2a` for `*`, `\5c` for `\`).

PowerShell has its own rules for what you type:

- Prefer **single quotes**. In double quotes `$` starts a variable: `"CN=$name"` inserts the variable `$name`, while `'CN=$name'`
  is the text as written. A single quote inside single quotes is doubled: `'O''Brien'`.
- A value with a space, a comma or a parenthesis needs quotes: `-Name 'Jan Kowalski'`.
- A path with brackets, such as `C:\Temp\[2026]\it.csv`, is taken literally by `Export-AdmList -Path`; other cmdlets read
  brackets in `-Path` as a wildcard (use `-LiteralPath`).

## 4. Results and the grid

**The results are objects.** What the window shows is the engine's own formatting of them (a table or a list), but
underneath they are real objects: `Where-Object`, `Select-Object`, `Sort-Object` and the rest work on them. Every object has
`DistinguishedName`, `Name` and `ObjectKind`; accounts have `Enabled`, users `LockedOut` and `UserAccountControlFlags`
(the flag names, e.g. `NORMAL_ACCOUNT`); groups have `GroupScope`, `GroupCategory` and `GroupTypeFlags`. Then come the
attributes under their LDAP names (`sAMAccountName`, `mail`, `memberOf`). `Get-Member` lists them.

**Values are decoded as in the program's windows**, and a test compares them for 1,000 objects:

- a *yes/no* attribute is `$true` / `$false`; numbers are numbers (`userAccountControl` as a number: you can compare its bits);
- dates are `DateTime` in local time; "never" (zero, the largest value) is `$null`;
- `objectGUID` is a `Guid`, a SID is text (`S-1-5-21-…`); binary values are bytes;
- an attribute with many values is an array (an empty array when it has none); an attribute without a value is `$null`;
- **secrets are masked** as in the *Attribute Editor*: key material, managed and encrypted passwords and the like show the
  program's mask text. The secrets the Attribute Editor shows to the operator (the clear-text LAPS password, a BitLocker
  recovery password) are shown here too – **do not read them in a window while Group Policy records commands and results**
  (chapter 8).

**The table and the distinguished name.** Every command shows its results as one table: `Get-AdmUser`, `Get-AdmGroup` and
`Get-AdmComputer` the table of their kind (`Get-AdmComputer` also for a managed service account, whose `ObjectKind` says what it
is), and the commands that return objects of different kinds (`Get-AdmObject`, `Get-AdmGroupMember`, `Search-AdmObject`) the
table `ObjectKind`, `Name`, `DistinguishedName` for all of them. The default tables end with the `DistinguishedName` column, which gets the rest
of the line. A name longer than the line is cut by the engine with `…`. A wider window or `Select-Object -ExpandProperty
DistinguishedName` show it whole in one line; *Format-List* shows it whole too, but breaks it at the width of the window at any
character. A name that is whole in the output is a **link**: click it to open the object in the program (*Open in the
program*), right-click for *Copy the distinguished name*; **Enter** on a selected line opens the first name of that line. A cut
name is not a link, and neither is a name the formatting may have broken: one that ends a line of the full width or with a comma
at the end of the line, and one that starts an indented continuation line – each would open another object or none.

**Many results.** The results arrive as they are read: 100,000 objects do not block the window, and **Stop** (or **Ctrl+C**)
ends the read at the domain controller. The window takes the output in steps, at most one every 40 ms, and only after the
keyboard, the mouse and the drawing of the window, so even a command that writes without a pause (`while ($true) { 'x' }`)
leaves Stop and Ctrl+C working (an automated test on Windows floods the window and presses Ctrl+C; nobody has tried it on a
screen yet). `Select-Object -First 50` stops the read after 50 objects. The output area keeps the
last 20,000 lines, and a line holds at most 8,000 characters – a longer text goes on in the next line (also progress written dot
by dot with `Write-Host -NoNewline`, which does not slow the window down).

**`Out-AdmGrid`** opens the objects of the pipeline in a **window of its own** (each call is a new window, like
`Out-GridView`; it belongs to the connection window and closes with it). At most **10 grid windows** are open at a time, as
`Open-AdmObject` opens at most 10 windows: a call while 10 are open opens none and is an error that says so – close one of
them and run the command again. In the grid:

- the columns are the properties of the objects, the distinguished name first; dates are shown as `2026-11-16 08:30:00`, lists
  joined with `; `, binary values as `(binary, 12 bytes)`;
- a click on a column header sorts (numbers as numbers, empty cells last); the filter box above the list finds text in any
  column (case and Polish letters do not matter);
- **Enter** or a double click opens the object in the program (at most 10 windows for one press); the right-click menu has *Open in
  the program*, *Copy rows*, *Copy rows with the column names*, *Copy distinguished name* and *Export list…*;
  **Ctrl+C** copies the selected rows (tab-separated, formulas protected as in the program's lists);
- *Export list…* writes CSV to a file you choose – chapter 5.

**`Open-AdmObject`** takes an identity or a distinguished name from the pipeline:
`Get-AdmGroup GG_IT | Open-AdmObject`. One command opens at most 10 property windows; a name that does not exist is an error
and no window opens for it.

## 5. Exporting

A file is written in exactly three cases, and only when you ask:

- **`Export-AdmList`** writes the objects of the pipeline as CSV the way the program exports a list: **formulas are
  protected** (a value that starts with `=`, `+`, `-` or `@` cannot run in Excel), the separator and the encoding from
  *Settings → Lists and export → Export and copy* (by default the separator of the regional settings and UTF-8 with a byte
  order mark; `-Delimiter ';'` overrides the separator). It writes **only to the file you name** with
  `-Path` (the first parameter) **or choose in *Save As***, when you give no path. It never writes to a default place; an
  existing file is replaced only with `-Force`; without a path and with the dialog cancelled it writes nothing and says so.
  It checks the path, `-Force` and the delimiter before the command in front of it reads anything, so
  `Get-AdmUser | Export-AdmList existing.csv` ends with an error at once, not after reading the whole domain. It prints the
  path and the number of rows and columns, never the values.
- ***Export list…*** in the grid window of `Out-AdmGrid`: the same CSV, to the file you choose. *Stop* on the status line ends the
  write between two rows and deletes the part of the file already written (the status line says so).
- **Columns with secrets** – the clear-text LAPS password (`ms-Mcs-AdmPwd`, `msLAPS-Password`), a BitLocker recovery password
  (`msFVE-RecoveryPassword`) and attributes the schema marks confidential – are written by `Export-AdmList` and the grid's export
  only after the same question the program's list export asks (*Include passwords?*); *No* leaves these columns out. Copying rows
  of the grid (Ctrl+C) always leaves them out and says which, as copying the program's list does. `-Properties *` returns these
  attributes when the account may read them.
- **`Start-Transcript -Path <file>`** (or `-LiteralPath`) records the session – the commands and everything they show, so
  directory data too – to the file you name, until `Stop-Transcript` or until the window closes. Without a path it is refused:
  the engine would write to a file it names itself in your *Documents* folder. There is no formula protection; treat the file like an
  export.

No other command writes a file. `Export-Csv`, `Export-Clixml`, `Out-File`, `Set-Content` and `Add-Content` answer with a message
that says so, and redirection to a file (`>`, `>>`, `2>`) is refused before the command runs (`> $null` still discards output,
`2>&1` still merges the streams). For a CSV use `Export-AdmList`.

**A relative path is relative to *Documents*.** The window starts in your *Documents* folder, wherever the program was started
from, so `Export-AdmList list.csv` writes `Documents\list.csv` and `Start-Transcript -Path log.txt` writes `Documents\log.txt`.
`Set-Location` (`cd`) changes the folder for the session; a new window, and the session after the trusted mode is turned off
(chapter 7), start in *Documents* again. `Get-Location` shows where you are. When the profile has no *Documents* folder, the
window starts in the folder the program was started in.

## 6. History and what stays in memory

- **The history of commands is only in the memory of the window** – the last 500 lines, no duplicates in a row. **Up** and
  **Down** walk through it (first the lines of a multi-line command), **Ctrl+R** searches it (*History search: …*; Enter takes
  the match, Esc cancels). It is not saved and is gone when the window closes. *Clear* (Ctrl+L) clears the output, not the
  history.
- **A line with a plain-text password is not remembered:** one with `-AsPlainText` (for `ConvertTo-SecureString` also
  abbreviated to `-As` or `-A`), a `ConvertTo-SecureString 'literal'`, a literal turned into a `[securestring]`
  (`[securestring]$x = 'literal'`), or a literal value for a secret's name – of a parameter (`-Password 'literal'`), a key of a
  hashtable (`@{ Password = 'literal' }`, also one passed as `@h` and a key put together with a variable, such as `"Pass$x"`) or a
  variable or property (`$password = 'literal'`, `$cred.Password = 'literal'`). A secret's name
  is one that contains `Password`, `Passwd`, `Passphrase`, `Pwd`, `Secret`, `Token`, `ApiKey` or `PrivateKey`, the whole name
  `Pw`, `Pin` or `Key`, the abbreviations `-Pa`, `-Pas`, `-Pass`, `-AccountP`, `-NewP`, `-OldP` and longer, and for `New-AdmUser`
  and `Set-AdmAccountPassword` every abbreviation of the password parameter, also `-A` and `-N`. A value in parentheses or put together from literals
  alone (`-Password ('literal')`, `$password = 'lit' + 'eral'`, `$password = $x = 'literal'`) counts the same as one typed
  directly. A line with a value written without a parameter name to a command whose
  name speaks of a password (`Set-AdmAccountPassword jan 'literal'`) or to `New-AdmUser` after the name (`New-AdmUser jan
  'literal'`) is not remembered either (the name of that command, the one identity of `Set-AdmAccountPassword` next to
  `-NewPassword` or `-GeneratePassword` without `-Identity`, and the number after `-PasswordLength`, are no secrets, so such a
  line is remembered), nor one with a literal that reaches a
  secret's name through a variable set in the same line (`$p = 'literal'; Set-Thing -Password $p`), a credential built from a
  literal (`New-Object PSCredential 'jan', 'literal'`, `[pscredential]::new('jan', 'literal')`) or a password of a console
  program: after `net user jan` (`net user jan literal`) and after `net use \\server\share`, in a switch with a secret's name or a
  short name of a password (`/pass:literal`, `/password:literal`, `/pd:literal`, `/p:literal`, `/rp literal`) and after `-p` or
  `-P` of `psexec`, `sqlcmd` and the like. A variable or `Read-Host -AsSecureString` as the value is fine. The filter does not
  recognise every password: a value without a parameter name for another command, a password inside a longer text, a switch of a
  console program outside these names or a name outside the list (a Polish one, for example: `$haslo = 'literal'` is
  remembered). The line you typed also stays in the output area until you clear it or close the window – with a password the
  filter recognised replaced by `***` (the command runs with the password as typed) – and Group Policy or PowerShell itself may record it (chapter 8),
  so do not type a password into a command at all. An error of
  a command with a recognised password is shown without its place in the script (the engine would quote the whole line
  there, password included); a message that itself repeats a value (a failed conversion, for example) is not masked. A
  password asked for by `Read-Host -AsSecureString` or a mandatory parameter is typed into a password box and never shown.
- **The program writes nothing else.** PSReadLine is not loaded (no history file), no profile is run (`$PROFILE` is never
  loaded), the engine's telemetry and diagnostics channel are off, module auto-loading and the module analysis cache are
  off, and a test checks that working in the window leaves no file behind in any folder where the engine keeps files – the
  temporary folder is watched during the whole run, and on Windows your own PowerShell folders (*AppData*, *Documents*) are
  also compared before and after. The only files the
  engine writes of its own accord are on Windows: to learn whether AppLocker is in force it writes two small test files,
  `__PSScriptPolicyTest_<random>.ps1` and `.psm1` (a comment line, no directory data), into your temporary folder and deletes
  them at once – once per run of Sternik AD, when the first PowerShell window opens. The program's own diagnostic log never
  holds a command or a value.

## 7. Language modes and the trusted mode

**The window starts in *ConstrainedLanguage*.** Sternik AD's commands, the usual cmdlets, variables, loops, conditions and
script blocks work; what is restricted is arbitrary .NET:

- `[pscustomobject]@{ a = 1 }` is refused (*Only core types are supported in this language mode*); use `New-Object PSObject
  -Property @{ a = 1 }` or `Select-Object` with calculated properties (`@{ Name = 'x'; Expression = { … } }`);
- a method call on a type that is not a core type, such as `[System.IO.File]::ReadAllText(…)` or `$PSCmdlet.ShouldProcess()`,
  is refused (*Method invocation is supported only on core types in this language mode*); defining a new type
  (`Add-Type -TypeDefinition`) is refused;
- `Format-*`, `Out-String`, `Select-Object`, `Sort-Object`, `Group-Object` and `Measure-Object` work;
- objects that could change the directory around the plan are not core types in this mode: `[adsi]`, `[adsisearcher]`,
  `[wmi]`, `[wmiclass]`, `[wmisearcher]` and `[cimsession]`. The object can still be made, but none of its methods can be
  called (`SetInfo()`, `CommitChanges()`, `Create()`…) and none of its properties set (*… is supported only on core types in
  this language mode*). Console programs (such as `dsmod`, `ldifde`) and the trusted mode still work around the plan (below).

**The window has a fixed list of commands** – the same in both modes, on every workstation:

- Sternik AD's commands (chapter 2) and the commands of the pending plan (chapter 9);
- objects and the pipeline: `Where-Object`, `Select-Object`, `Sort-Object`, `Group-Object`, `Measure-Object`, `Compare-Object`,
  `ForEach-Object` (without `-Parallel`, `-AsJob` and the other parallel parameters), `Tee-Object` (into a variable,
  `-Variable`), `Get-Unique`, `Join-String`, `Get-Member`, `Add-Member`, `New-Object` (without `-ComObject`);
- showing: `Format-Table`, `Format-List`, `Format-Wide`, `Format-Custom`, `Format-Hex`, `Out-String`, `Out-Host`, `Out-Null`,
  `Out-Default`;
- data in memory: `ConvertTo-Csv`, `ConvertFrom-Csv`, `ConvertTo-Json`, `ConvertFrom-Json`, `ConvertTo-SecureString`;
- files and locations, reading only: `Get-Content`, `Import-Csv`, `Select-String`, `Test-Path`, `Get-ChildItem`, `Get-Item`,
  `Resolve-Path`, `Join-Path`, `Split-Path`, `Get-Location`, `Set-Location`, `Push-Location`, `Pop-Location`, `Get-PSDrive`;
- variables and aliases: `Get-Variable`, `Set-Variable`, `New-Variable`, `Remove-Variable`, `Clear-Variable`, `Get-Alias`,
  `Set-Alias`, `New-Alias`;
- help and values: `Get-Command`, `Get-Help` (also `help`, without a pager), `Get-Date`, `New-TimeSpan`, `Get-Random`, `New-Guid`,
  `Get-Culture`, `Get-UICulture`, `Get-ExecutionPolicy`;
- messages and questions: `Write-Host`, `Write-Output`, `Write-Error`, `Write-Warning`, `Write-Verbose`, `Write-Debug`,
  `Write-Information`, `Write-Progress`, `Read-Host`;
- scripts typed in the window: `Start-Sleep`, `Measure-Command`, `Set-StrictMode`, `Clear-Host` (`cls` – clears the window like
  Ctrl+L, at the place in the command where it stands; the history stays); the record of the
  session: `Start-Transcript -Path` and `Stop-Transcript` (chapter 5). `exit` ends the command where it stands – also in a
  function – and the window says so with the exit code and stays open.

Nothing else is there. There are no background jobs, threads or runspaces (`Start-Job`, `ForEach-Object -Parallel`, the `&` at
the end of a pipeline), no remote sessions (`Invoke-Command`, `Enter-PSSession`), no `Invoke-Expression`, no `Start-Process`,
no loading of modules or assemblies (`Import-Module`, `using module`, `using assembly`, `Add-Type`), no events, no debugger, no
`Update-Help`, no `Set-ExecutionPolicy` and no command that writes a file (chapter 5). A few names that are easy to type out of
habit answer with a message that says why and what to use instead: `Start-Job`, `Import-Module`, `Invoke-Command`,
`Invoke-Expression`, `Get-Credential` (the window works with the credentials of its connection), `Start-Process`, `Out-GridView`
(use `Out-AdmGrid`), `Export-Csv`, `Export-Clixml`, `Out-File`, `Set-Content` and `Add-Content`; the others are *not recognized*.
`using module`, `using assembly`, the `&` at the end of a pipeline, redirection to a file and a typed `ForEach-Object -Parallel`
are refused before anything of the command runs. So is, as a whole, a command longer than 262,144 characters or nested too
deeply – hundreds of parentheses or script blocks within one another, or a chain of hundreds of operators (`1+1+1+…`): the
PowerShell engine could end the whole program on it; such a command does not enter the history either. Script files (`.ps1`) do not run – on Windows the window refuses them whatever
the execution policy says. There is no profile and no PSReadLine. No job outlives the command that started it: a job left
behind is stopped when the command ends, on *Stop* and when the window closes. Console programs (`whoami`, `nltest`,
`repadmin`) run as in any console, as a separate process with your own Windows identity – never with the window's
credentials. What they write – also to their error output, as plain text, the way the PowerShell 7 console shows it – appears in
the window, in its place among the results (`whoami /groups` at the end of a command lists the groups in the window).

The commands that ask for something – `Read-Host`, a mandatory parameter, `-Confirm` – ask in the window, and *Stop* cancels the
question. A mandatory parameter that takes a list (such as `-Identity`) is asked for element by element, as the PowerShell console
asks (`Identity[0]`, `Identity[1]`, …), until you answer with an empty line. An answer is not split at commas, so a distinguished
name is one identity. A question that comes while you are already typing the next command does not wipe it: what you typed comes
back to the command line after the answer. The first empty **Enter** after such a question with choices (`-Confirm`, for example)
does not take the default answer – the window asks once more, since that Enter was most likely meant for the command. A password
from the password box goes to the command at once as a `SecureString`; the box is empty after the answer. **Ctrl+C** in the
password box stops the command, as anywhere in the command line, and what you typed in the box is thrown away.

**The trusted mode (FullLanguage)** is a switch under the command line:

- turning it **on** asks first. The question names the domain and says what the mode allows: any .NET code in the Sternik AD
  process, which can reach the window's directory session and its credentials, and changes to the directory made directly,
  **around the change plan** – without Sternik AD's preview, session log and Undo – and that turning the mode off starts a new
  session. While the mode is on, the status line says the same. Nothing stops a script from writing in this mode (Sternik AD's commands do
  not write by themselves, but .NET can do more): .NET code reaches anything in the Sternik AD process, the window's directory
  session and its credentials included. Turning it on keeps the session and its variables (the functions defined before in ConstrainedLanguage the
  PowerShell engine itself drops);
- it adds no command: the list above is the same. A job that .NET code puts into the session (the engine's own
  `ForEach-Object -Parallel -AsJob`, reached through .NET) is stopped with its command like any other (if the engine is just
  opening a runspace for one of its child jobs, once it has opened it), and its child jobs that were still waiting for their turn
  no longer start (except one whose turn comes at that very moment – it is stopped with the rest). Stopping a child job is the
  PowerShell engine's own stop: when it comes while the engine is still loading the module of the child's first command (for
  example `Start-Sleep`), that command ends with an error and the child still runs its next statement before it stops – a file
  written through .NET, for example. The window does not change that; a job script that must do nothing more once it is stopped
  starts with `$ErrorActionPreference = 'Stop'` (such an error then ends the whole script). A thread or a runspace that
  .NET code makes for itself is beyond the window's reach, like the rest of the process – it keeps running after *Stop* and after
  the window closes; a script block that such a timer or thread calls after the window closed no longer runs (there is no
  runspace), and its error does not close the program;
- while it is on, the title says *– trusted mode* and a note that lasts says the same;
- turning it **off** asks nothing, but starts a **new PowerShell session** in the window, in ConstrainedLanguage. For the fraction
  of a second it takes, the status line says *Turning the trusted mode off: starting a new PowerShell session…*, and commands, Tab
  and the switch wait. The variables, functions, aliases and script blocks of the trusted mode go with the old session, so none
  of them goes on running in FullLanguage in a window that says ConstrainedLanguage; the window says so in the output, and the
  history of commands and the output stay. When the new session cannot be started, the window is not left in the trusted mode:
  it says *PowerShell could not be started* and runs no more commands (chapter 12);
- what the trusted mode's .NET code changed **outside the session** stays until the program closes – also in other PowerShell
  windows and in a new one: a thread or a timer it started, and a member that `Add-Member` added to a .NET type or object of the
  whole process (for example `[string] | Add-Member -MemberType ScriptMethod …`, or the same on the culture of `Get-Culture`) – a
  window in ConstrainedLanguage can still call such a member, and it runs in FullLanguage. No session can take that back; if you
  did it, close the program;
- it applies to this window only and **is never remembered**: a new window starts in ConstrainedLanguage again;
- it cannot be changed while a command runs, nor before PowerShell has started;
- when the system enforces ConstrainedLanguage (WDAC or AppLocker), the window stays in it and the switch is **disabled** –
  its tool tip gives the reason, as in every other state in which the switch is disabled.

In ConstrainedLanguage no command of the window runs code in another language mode, and nothing in the session – no variable, no
parameter, nothing of `$Host` – hands a script the window's directory session or its credentials: Sternik AD's commands find
their window in a table of the engine that a script cannot read. Each way around this found so far – by the audit of R1 and by
three later attempts to get around the window – is an automated test that must stay refused.

The language mode and the list of commands are **a protection against mistakes, not a security boundary.** The boundary is the
rights of the window's account in AD: the window never gives more than the account has, and a change made around the plan is not
in the program's session log and cannot be undone with Undo (Sternik Watchdog sees it like any other change in AD).

## 8. What Group Policy logging does to the window

Group Policy, a computer or user policy, can turn on PowerShell **transcription**, **script block logging** and **module
logging**. They apply to every program that hosts the PowerShell engine, **Sternik AD included**: transcription writes the
commands you run here **and their results** – that is, directory data – to the directory the policy names, script block logging
writes the text of the commands to the Windows event log (*PowerShellCore/Operational*), and module logging writes details of
commands to the same log (event 4103), which can include **the results**. Sternik AD does not change these policies and does not
get around them.

**Script block logging is not the program's to set.** Sternik AD neither turns it on nor off: Group Policy decides, and where
no Group Policy sets it, your own `powershell.config.json` (the window's note then says so). With it on, the text of every command
you run here is written to the event log (event 4104), as in `pwsh.exe`; a policy set to *Disabled* turns it off.

**Without a policy, PowerShell still logs some commands.** PowerShell 7 has a built-in check for suspicious content – a list of
words, such as `Add-Type`, and certain constructs – and writes a command it marks to the same log anyway, as a warning (event
4104). Which commands it marks is the engine's decision, not Sternik AD's, and they can be ordinary ones: an account name, for
example, can contain a word of the list. So treat every line you type in the window as one that may be logged, and never type a
secret in plain text. The window's note says what the policies and the files record; it does not mention this default of the
engine.

**Where the events go.** They reach the log only where the PowerShell 7 event provider is registered: the MSI installer of
PowerShell 7 does it by default (its option *Register Windows Event Logging Manifest*), or the script `RegisterManifest.ps1` from
PowerShell 7's folder run as an administrator; PowerShell 7's zip and MSIX (Microsoft Store) packages do not, and
Sternik AD registers nothing. Where the provider is not registered, nothing is written.

**Known differences from a plain `pwsh.exe`:**

- a `powershell.config.json` in the folder of the installed PowerShell 7 itself (e.g. `C:\Program Files\PowerShell\7`) applies to
  `pwsh.exe` only – the window reads the file beside `AdMng.exe` instead;
- your own `powershell.config.json` that turns on transcription or module logging works in `pwsh.exe` but not in the window,
  because the file beside `AdMng.exe` turns both off (below; a Group Policy turns them on in both);
- module logging (event 4103) goes by module: Sternik AD's commands and the window's own versions of `ForEach-Object`,
  `New-Object`, `Tee-Object` and `Start-Transcript` belong to no module, so it does not log them as it logs the commands of a
  module (in `pwsh.exe` these four are commands of PowerShell's modules);
- an event that names its host (4103, for example) gives *Sternik AD PowerShell* as its *Host Name* and `AdMng.exe` as its
  *Host Application*, and the events `pwsh.exe` writes about its own console (40961, 40962) and about its pipe for
  `Enter-PSHostProcess` (53504) never come from the window, which has no console and switches that pipe off.

**What the window does about it:**

- when it opens, it reads the policies by the rules of the engine's own code, each of transcription, script block logging,
  module logging and the execution policy on its own: first the computer policy (`HKLM`), then the user policy (`HKCU`) of
  PowerShell 7 (`Software\Policies\Microsoft\PowerShellCore` and its keys `Transcription`, `ScriptBlockLogging`,
  `ModuleLogging`). A policy whose *Use Windows PowerShell Policy setting* is ticked is read from the Windows PowerShell key of the
  same hive instead (`Software\Policies\Microsoft\Windows\PowerShell`); the tick is a setting of each policy, not of all of them.
  The first hive that sets anything of a policy decides the whole policy. Only a policy that no Group Policy sets comes from the
  two `powershell.config.json` files (the engine's, beside `AdMng.exe`, then yours, in *Documents\PowerShell*). The window also
  reads the system lockdown state;
- before you run the first command it says plainly what the policies record where, for example *Transcription is on (computer
  policy): the commands you run here and their results, which can include directory data, are written to D:\PSLogs.*
  The note is in the status line (while no command's result covers it), in the layout under it, and in the first lines of the
  output; it stays until the window closes;
- when the policies cannot be read, it says so and names the key or the file: *Whether commands and results are recorded is
  unknown.* Not knowing is a note too.

PowerShell itself reads each of these policies once per run of Sternik AD, the first time it needs it: a policy that changes
while the program runs applies to the engine after Sternik AD is restarted, while the note of a window opened meanwhile already
says the new state.

**What to do about it:** if transcription, script block logging or module logging is on, do not look at sensitive attributes in
the window (LAPS passwords, BitLocker recovery passwords). Do not type a password into a command at all – even without a policy
PowerShell may log the command (above). Ask the security team where the transcripts go and who can read them – they hold the same
data the window shows. A `powershell.config.json` that Sternik AD ships beside `AdMng.exe` turns off the transcription and the
module logging that **your own** `powershell.config.json` turned on; it cannot turn off a computer policy, and the note then says
that the policy is on. Security systems (EDR) may report *a PowerShell engine in a process other than `powershell.exe`* – the
process is `AdMng.exe` – and the two `__PSScriptPolicyTest_` files it writes into `%TEMP%` and deletes at once (chapter 6), as
every PowerShell does; tell the security team (SOC) in advance.

## 9. Changing objects: the pending plan (stages R2a and R2b)

The commands that change objects **write nothing to the directory**. Each adds operations to the window's **pending change
plan**: one per window, in memory only. You execute the plan in its preview, like the changes of the bulk editor.

| Command | What it adds to the plan | Example |
|---|---|---|
| `Set-AdmObject` | Changes of attributes: `-DisplayName`, `-Description`, the `-Add`, `-Remove`, `-Replace` hashtables and the `-Clear` list | `Set-AdmObject jan.kowalski -Description 'Kraków' -Replace @{ department = 'IT' }` |
| `Enable-AdmAccount`, `Disable-AdmAccount` | Enabling or disabling an account | `Get-AdmUser -Department 'Księgowość' \| Disable-AdmAccount` |
| `Unlock-AdmAccount` | Unlocking an account | `Unlock-AdmAccount zaneta.szymanska` |
| `Add-AdmGroupMember`, `Remove-AdmGroupMember` | Adding to a group or removing from it | `Add-AdmGroupMember GG_IT -Members anna.nowak,jan.kowalski` |
| `Move-AdmObject` | A move into a container | `Move-AdmObject jan.kowalski -TargetPath 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test'` |
| `Rename-AdmObject` | A new name for one object | `Rename-AdmObject jan.kowalski -NewName 'Jan Kowalski-Nowak'` |
| `Remove-AdmObject` | Deleting an object (with `-Recursive` with what it holds) | `Remove-AdmObject 'OU=Stare,OU=Firma,DC=contoso,DC=test' -Recursive` |
| `New-AdmUser` | A new user (also with a password) | `New-AdmUser 'Anna Testowa' -SamAccountName anna.testowa -GeneratePassword -Enabled $true` |
| `New-AdmGroup` | A new group | `New-AdmGroup GG_Nowa -GroupScope Global` |
| `New-AdmOrganizationalUnit` | A new organizational unit | `New-AdmOrganizationalUnit Projekty -Path 'OU=Firma,DC=contoso,DC=test'` |
| `New-AdmContact` | A new contact | `New-AdmContact 'Anna Kontrahent' -EmailAddress anna@example.com` |
| `Set-AdmAccountPassword` | A password reset of users | `Get-AdmUser -Department IT \| Set-AdmAccountPassword -GeneratePassword` |
| `Show-AdmPlan` | Nothing: writes the whole plan with values read now | `Show-AdmPlan` |
| `Clear-AdmPlan` | Empties the plan | `Clear-AdmPlan` |
| `Invoke-AdmPlan` | Executes nothing: opens the preview of the plan | `Invoke-AdmPlan` |

**What a changing command does.** It finds the objects by identity (like the read commands, but it **never picks one of
several matches**), also from the pipeline by the property `DistinguishedName`. It plans only those objects with fresh values
from the domain controller: an object with an error (missing rights, a protected object, a group that does not exist) is
refused with the reason, warnings are written, and an object with nothing to change does not go into the plan. The result is
the rows *object, change, before, after*. `-WhatIf` adds nothing, `-Confirm` asks for each object. One command takes at most
5,000 objects, and the plan holds as many. A stopped command (**Stop**, Ctrl+C) adds nothing. A later command replaces an
earlier one that lost its sense (a second move, rename or enabling of an account); a delete is not combined with other changes
of the same object. An object that the plan deletes, moves or renames must not be needed by another object of the plan (as
manager, group or target container): then make two plans. `Set-AdmObject` refuses secret attributes; passwords are set only by
`New-AdmUser` and `Set-AdmAccountPassword` (below).

**The panel of the plan** under the output appears when the plan holds something:

- the number of changes and objects (*Pending plan: 3 changes, 2 objects.*) and the reminder that nothing is written before
  *Execute* in the preview;
- **notes**: how many objects the plan deletes and moves, how many passwords it sets (and that the preview shows the generated
  ones) and how many objects' changes will not run. A password in the description of an object's changes is only *Generated
  password* or *Typed password*;
- the **list of objects** with their changes; a warning or error mark (the reason in the tool tip) shows what the last planning
  of these changes said. **Enter** or a double-click opens the properties of the object, and the right-click menu also has
  *Copy the distinguished name*. **A new object cannot be opened from the list** (it is not in the directory yet);
- **Preview…** and **Clear plan** (without a question; it writes nothing).

**Preview and execution.** *Preview…* (or `Invoke-AdmPlan`) plans the **whole plan again** with fresh values; for a large plan
the panel shows how far it is, and the button is then *Cancel*. The same change preview opens as elsewhere: rows *before →
after*, errors and warnings, a tab with the equivalent PowerShell script. When the plan deletes or moves objects, or changes
more of them than the threshold of *Settings → Changes → Ask for confirmation above (objects)* (25 by default), or sets a password
(also of a new user), *Execute* asks you to type the number of objects. In this preview **Enter does not execute the plan**
(*Execute* is not the default button):
`Invoke-AdmPlan` can open it while you are typing. Objects run one by one, and an error on one does not stop the others. Then
come the results and *Undo*, the session log and the PowerShell history – as with every change. After the preview closes, the
**objects that succeeded leave the plan**; failed, cancelled and refused ones stay (*Undo* does not put them back). A created
object leaves the plan even when a later step failed (for example its password could not be set): it exists, so set its
password with `Set-AdmAccountPassword`. *Undo* deletes created objects (you type the number of objects), but **a password reset
cannot be undone**.

**Generated passwords.** After the execution the preview has a **Passwords** tab (the *Results* tab says they are there): for
each account whose password was generated and set – the name, the password masked, **show** (the eye), **copy** (the protected
clipboard, kept out of clipboard history and cleared after a while) and a message when a later step failed; **Export results…**
writes the report with the passwords only after a warning (*No* writes the report without any). Closing the window before you
showed, copied or exported a password asks first; after that the password cannot be recovered – reset it again. Passwords you
typed are never shown or exported.

The plan is not saved and does not move between windows. Closing the window with a plan asks before discarding it; closing
the connection window discards it without asking. After the session of the connection ended, *Preview…* is disabled.

### New objects

`New-AdmUser`, `New-AdmGroup`, `New-AdmOrganizationalUnit` and `New-AdmContact` add **one object per call or per pipeline
record** to the plan, and their parameters take values from the pipeline by property name, so a list of people from a CSV file
(columns named like the parameters: `Name`, `SamAccountName`, `GivenName`, `Surname`, …) goes into the plan in one line:

```powershell
Import-Csv C:\Temp\nowi.csv | New-AdmUser -Path 'OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test' -GeneratePassword -Enabled $true
```

The parameter names are the ones of the ActiveDirectory module:

- `New-AdmUser`: `-Name` (first), `-SamAccountName`, `-UserPrincipalName`, `-GivenName`, `-Surname`, `-Initials`,
  `-DisplayName`, `-Description`, `-EmailAddress`, `-Title`, `-Department`, `-Company`, `-Office`, `-OfficePhone`,
  `-MobilePhone`, `-EmployeeID`, `-EmployeeNumber`, `-Manager`, `-Path`, `-OtherAttributes`, a password (below), `-Enabled`,
  `-ChangePasswordAtLogon`;
- `New-AdmContact`: the same data of a person, without an account and a password;
- `New-AdmGroup`: `-Name`, `-GroupScope` (second, mandatory: `DomainLocal`, `Global`, `Universal`), `-GroupCategory` (`Security`
  by default), `-SamAccountName`, `-DisplayName`, `-Description`, `-ManagedBy`, `-Path`, `-OtherAttributes`;
- `New-AdmOrganizationalUnit`: `-Name`, `-Path`, `-DisplayName`, `-Description`, `-ManagedBy`,
  `-ProtectedFromAccidentalDeletion`, `-OtherAttributes`.

The rules:

- **The values are written exactly as given.** Nothing is cut or numbered. A taken name in the container, `sAMAccountName`,
  UPN or e-mail address (also taken by another object of this plan) is an error; when the employee number, the mobile phone or
  the first and last name match an existing account, or two new objects of the plan look like the same person, you get a warning
  that it may be the same person. In a forest with several
  domains UPNs and addresses are checked only in the window's domain (a warning says so). An empty value or `$null` of a
  parameter (an empty CSV cell) means "not given". From a file the yes/no parameters (`Enabled`, `ChangePasswordAtLogon`,
  `GeneratePassword`, `ProtectedFromAccidentalDeletion`) take `True`/`False` or `1`/`0`, `PasswordLength` a number and
  `GroupCategory` `Security` or `Distribution`; other text is an error of that row, and the other rows go into the plan.
- **The defaults:** `-Path` is the domain's *Users* container (for an organizational unit: the domain), `-SamAccountName` is
  `-Name` (users and groups). `userPrincipalName` and `displayName` are written only when you give them (as in RSAT). A user
  without a password is created **disabled**; `-Enabled` is `$false` by default, and `-Enabled $true` needs a password.
- `-Manager` (a user or contact) and `-ManagedBy` (a user, contact or group) name an object that is already in AD.
  `-OtherAttributes` refuses secret attributes and those that a parameter or the directory sets, or that this kind of object does
  not have (`userAccountControl`, `pwdLastSet`, `groupType`, `member`, `proxyAddresses` and others).
- **A new organizational unit is protected from accidental deletion by default**, as in RSAT;
  `-ProtectedFromAccidentalDeletion $false` turns it off. The protection is entries in the permissions of the unit and of
  its parent container (the plan shows them). When the permissions of the parent cannot be read or changed, the command is
  refused and suggests `$false`. *Undo* takes the protection out first and then deletes the unit. The PowerShell script of
  the preview has `Set-ADObject -ProtectedFromAccidentalDeletion`.
- **A new object cannot be used in the same plan** (as `-Path`, `-Identity`, `-Members`, `-Manager` or `-ManagedBy`): the
  commands see only objects that are in AD. To create a unit and users in it, execute the plan with the unit first.
- `-WhatIf` and `-Confirm` work as in the other commands. The PowerShell script of the preview holds no password (it has
  `Read-Host -AsSecureString`).

### Passwords

- Only `New-AdmUser -AccountPassword` and `Set-AdmAccountPassword -NewPassword` take a password (both also have the alias
  `-Password`), and **only as a `SecureString`**, for example `(Read-Host -AsSecureString 'Password')`. Plain text is refused with
  a message that does not repeat it, and nothing goes into the plan. One limit of the engine: the error of a command that was
  given a password as plain text holds the whole typed line in `$Error[0].InvocationInfo.Line`, like every PowerShell error (the
  window neither shows it nor keeps it in the history).
- `-GeneratePassword` instead makes the plan **generate** a password, another one for each account (`-PasswordLength` from 12 to
  256 characters, 16 by default). A password together with `-GeneratePassword` is an error.
- When the plan sets a password, the user must change it at the next logon by default (`-ChangePasswordAtLogon $true`), and
  `Set-AdmAccountPassword` also unlocks the account by default (`-Unlock`) – as the program's dialogs do; RSAT does neither.
  `Set-AdmAccountPassword` always resets (there is no old password; `-Reset` is accepted and changes nothing) and works on users
  and `inetOrgPerson` only.
- One typed password may go to several accounts in one command, as in the bulk editor.
- **A typed password is kept only in the plan's memory** and goes away when its object leaves the plan (after a successful
  execution, *Clear plan* or a later command that replaces it), when the window is closed and when the session of the
  connection ends. No password is in the console, the history, the result rows, the rows of the preview, the PowerShell
  script, the audit or the log; a generated one exists only after the execution, on the *Passwords* tab of the preview. Group
  Policy logging (chapter 8) does see what you type as plain text yourself (for example in
  `ConvertTo-SecureString -AsPlainText`): use `Read-Host -AsSecureString` or `-GeneratePassword`.

## 10. What the window does not do yet

- **Not everything goes through the plan (the rest of R2).** One object cannot be taken out of the plan (there is *Clear plan*),
  a command of the PowerShell history cannot be copied into the window, and an object that the plan is about to create cannot be
  used in the same plan. There is no `New-AdmComputer`, no parameters `-Instance`, `-Type`, `-PassThru`,
  `-PasswordNeverExpires`, `-CannotChangePassword`, `-AccountExpirationDate` or `-Country`, and no adding of a new object to
  groups. There is no `AD:` drive. Do these in the program's windows.
- **No RSAT modules (stage R3).** `Import-Module ActiveDirectory` and `GroupPolicy` are refused, `Get-ADUser` and the other
  `…-AD…` commands do not exist in the window. Use `Get-AdmUser` and its relatives; R3 will add the modules, pointed at the
  window's domain controller, and translate their write commands into the change plan.
- **No Microsoft 365 modules** (track C), no remote PowerShell sessions to servers, no background jobs, no scripts from files
  (`.ps1`) and no scheduled scripts.
- **No file system completion.** Tab completes commands, parameters, variables, attribute names and the window's containers,
  not file names; the window never reads the directory per keystroke. Completion takes at most 5 seconds: a `TabExpansion2`
  function of your own that loops is stopped then (also by *Stop* or the next Tab), and one that cannot be stopped is left like a
  command – the window goes on in a new session, without the earlier variables and functions.
- **The status line counts lines, not objects.** The window shows the engine's formatted text, so it says *12 lines of
  output*, not *12 objects*.
- `LockedOut` is the domain controller's own flag when it returns one, and otherwise "has a lockout time"; the list of
  accounts in the program also applies the domain's lockout duration.

## 11. Keyboard

| Where | Key | What it does |
|---|---|---|
| Command line | **Enter** | Runs the command when it is complete; adds a line when it is not (open quote, bracket, script block, trailing `\|`). With the completion list open it takes the selected match; while a command waits for an answer it sends the answer. |
| | **Shift+Enter** | Always adds a line |
| | **Tab**, **Shift+Tab**, **Ctrl+Space** | Completes (one match is put in, several open a list), goes back in the list, opens the list |
| | **Esc** | Closes the list or the history search |
| | **Up**, **Down** | The lines of a multi-line command, then the history, then back to what you were typing |
| | **Ctrl+R** | Searches the history; type to narrow, **Backspace** removes a character |
| | **Ctrl+L** | Clears the output (`cls` in a command does the same) |
| | **Ctrl+C** | Copies when text is selected; otherwise **stops the running command** – also in the password box of a question, whose typed text is thrown away |
| | **Ctrl+Z** | Undoes your last edit; a command that ran and an answer that was sent do not come back |
| Output area | **Ctrl+C** | Copies the selected lines (nothing selected: stops the command) |
| | **Enter** | Opens the first distinguished name of the selected line |
| | **Esc** | Back to the command line |
| Plan list | **Enter**, double click | Opens the properties of the selected object (a new one, which does not exist yet, is not opened) |
| | **Esc** | Back to the command line |
| Grid window | **Enter**, double click | Opens the object |
| | **Ctrl+C** | Copies the selected rows |

The editor colours the command as you type it: commands, parameters, variables, strings, numbers, keywords and comments
(the colours follow the light, dark and High Contrast themes; in High Contrast they merge into the text colour).

## 12. When something does not work

| What you see | What to check |
|---|---|
| *This installation has no PowerShell engine.* | This build of Sternik AD was made without the engine. Use the standard package. |
| *PowerShell could not be started* | Close the window and open it again – also when it happened after the trusted mode was turned off (the new session did not start) or after a left command. The reason is in the message. If it repeats, report it ([PILOT.md, chapter 4](PILOT.md#4-reporting-problems)) with the program version. |
| A command does not end | **Stop** (or Ctrl+C). One match of a regular expression (`-match`, `-replace`, `-split`, `switch -regex`, `Select-String`, `[regex]`) takes at most 2 seconds, then ends with the error *The Regex engine has timed out…*. A command stuck in .NET code that Stop cannot interrupt (the trusted mode, or a `[regex]` with a longer time limit of its own) is left by the window after 5 seconds, and the status line and the output say so: the next command runs at once, in a new session, but the variables, functions and modules of earlier commands are no longer in it. The left command may keep a processor core busy until it ends or you close the program; it does not keep the program from closing. |
| *Cannot find a user with identity …* | The identity does not exist, is of another type (`Get-AdmUser` finds no computer) or the account cannot see it. A distinguished name with a comma in a value needs quotes. |
| *Access denied reading …* / *The attribute '…' of '…' was not returned …* | The window's account has no right to read the object or the attribute; a domain controller answers an unreadable attribute as if it were empty. The message names the attribute once. |
| *The LDAP filter is not valid* | The syntax of `-LdapFilter` or `-Filter`: balanced parentheses, `(attribute=value)`. |
| Nothing is returned | Check the filter and `-SearchBase`; with several filter parameters all of them must match. A missing search base is an error that names it. |
| *Only core types are supported in this language mode* | See chapter 7: use `New-Object PSObject -Property`, or turn the trusted mode on. |
| *Method invocation is supported only on core types…* after `[adsi]`, `[wmiclass]` or `[cimsession]` | In the default mode these objects do not change the directory. Use the `…-Adm…` commands (chapter 9), which add changes to the plan. |
| *-AccountPassword takes only a SecureString…* (or *-NewPassword…*) | The password was given as plain text. Use `(Read-Host -AsSecureString 'Password')` or `-GeneratePassword`. |
| There is no *Passwords* tab after the execution | The tab is there only when the plan generated a password and it could be set; typed passwords are not shown. See the *Results* tab. |
| A changing command added nothing to the plan | An error in the output says why (no such object, several matches, planning refused it, a conflict with another object of the plan), or a warning says there is nothing to change. |
| *… is not available in the Sternik AD PowerShell window* / *The term '…' is not recognized* | The window has a fixed list of commands (chapter 7). The message says what to use instead – for a file, `Export-AdmList` or `Start-Transcript -Path` (chapter 5). |
| The distinguished names end with `…` | Use `Format-List`, a wider window, or `Select-Object -ExpandProperty DistinguishedName`. |
| The trusted mode switch is disabled | Its tool tip says why: a command is running, PowerShell is starting, is turning the trusted mode off or could not be started, this installation has no engine, the session of the connection ended, or the system enforces ConstrainedLanguage (WDAC, AppLocker). |
| A note says transcription or logging is on | Chapter 8. It is a Group Policy setting of this computer or account (script block logging: or of your own `powershell.config.json`), not of Sternik AD. |
| *There are no objects to show: no grid was opened* | The pipeline of `Out-AdmGrid` was empty. |
| *10 grid windows of Out-AdmGrid are already open …* | At most 10 grid windows are open at a time (chapter 4). Close one of them and run the command again. |
| *The file … exists. Nothing was written; use -Force* / *No file was chosen: nothing was written.* | `Export-AdmList` replaces a file only with `-Force`, and writes nothing without a path or a file chosen in *Save As*. |
| `Get-Help` shows no examples | The file `AdMng.PowerShell.dll-Help.xml` beside `AdMng.exe` was removed. Restore it from the package. |

## 13. Limitations and pilot

**Nobody has seen the window on a screen yet**, the panel of the plan included. The engine, the commands and the window's model are covered by automated tests
on Linux and Windows, and the real window runs over the real engine and a fake directory in the Windows tests. The tests of what stage R2a added (the write commands, the panel of the plan, the ADSI and WMI block) pass on
Windows, and so do the tests of what stage R2b added (new objects in the panel, the *Passwords* tab). Nobody has checked on a real Windows Server domain the setting of passwords over signed and encrypted LDAP and over LDAPS,
the DC's refusal of a weak password, the creation rights or duplicate UPNs across a forest.
The pilot on Windows has to confirm:

- the look of the coloured text (the box edits transparent text, the colours are drawn in a layer under it), the caret and the
  selection in light, dark and High Contrast themes, at 125 %–200 % scaling, and the completion list near the edge of the screen;
- a screen reader (Narrator, NVDA) with the window: the list of completions is not announced (a line of an error, a warning or
  the note is named with its kind first – the names are tested, not yet heard);
- the policies of the window under a **real Group Policy** (transcription, script block logging, module logging; the keys
  and the rules of which one wins come from the engine's own code and the documented templates), the engine's own warning 4104 for a
  suspicious command without such a policy (shown by a test of the engine, not yet seen in a Windows event log), and the engine under
  **WDAC / AppLocker**;
- the commands against a **real Windows Server AD** (the tests ran over a fake directory and a Samba domain controller),
  including the rights the domain controller reports against what it then refuses (protection from deletion, limits on moving);
- that in the default mode no ADSI or WMI object writes to a real domain (the tests and the smoke test of the published
  program that check it on Windows, on a machine without a domain, pass in CI).

The scenarios for the pilot are in [PILOT.md, chapter 3.7](PILOT.md#37-powershell-window-r1-r2a-r2b).

Other limits: PowerShell 7.6 makes `AdMng.exe` about 38 MB larger, and every PowerShell security update means a new
Sternik AD release. A script in the trusted mode that uses `System.Data.SqlClient` does not find `sni.dll` (the package is not
open source, so it is left out). The engine is not in the Watchdog package.
