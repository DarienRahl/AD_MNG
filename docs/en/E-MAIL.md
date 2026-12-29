**English** · [Polski](../E-MAIL.md)

# E-mail addresses of many recipients in Sternik AD (Phase 3)

The **E-mail addresses** window changes the addresses of many users, groups and contacts at once: it adds an alias, sets
the primary address, removes a domain's aliases, aligns the `mail` attribute and hides recipients from the address
lists. It writes AD attributes only (`proxyAddresses`, `mail`, `msExchHideFromAddressLists`), with no connection to an
Exchange server and no remote PowerShell. Technical design: [p3-mail-addresses.md](../dev/p3-mail-addresses.md). To
correct one person, the *E-mail Addresses* page of the properties is handier (chapter 7).

## 1. How to open the window

| Where | Command | Which recipients |
| --- | --- | --- |
| List context menu, *Action*, command palette (Ctrl+K) | **E-mail addresses…** (`object.mailAddresses`) | the selected users, groups and contacts; one selected container or organizational unit – with its sub-OUs; with nothing selected – the container the list shows |
| Context menu of a container in the tree | **E-mail addresses…** | that container with its sub-OUs |
| List context menu, *Action*, command palette | **E-mail addresses of members…** (`object.memberMailAddresses`) | the members of one selected group, also through nested groups |

Computers and service accounts have no addresses here; in a selection they are left out and counted. Disabled accounts
are included (shared mailboxes look like that).

In a very large list, rows that are still loading are not part of the selection – the program says so. When only such
rows are selected, the command is not available; for a whole container use **E-mail addresses…** in its menu in the
tree.

## 2. Recipients and findings

On the right is the list of recipients with the primary address (`SMTP:`), the findings, the `mail` attribute, the number
of aliases, the type and what matters to Exchange (*Hidden from address lists*, *Email address policy*). The findings say
when a recipient has no address, has no primary address, has several, or has a `mail` that differs from the primary one.
The counts of the whole list are in the status line at the top. The box in a row leaves the recipient out of the plan.

Reading a large scope can be stopped with *Stop*. A stopped or failed read leaves no list – nothing is planned from half a
list – and the status line offers *Read again* (F5).

## 3. Actions

- **Add an alias** – adds `smtp:` in the chosen domain. When the recipient has a `mail` value but no primary address, the
  program also adds `SMTP:` of the `mail` value and says so in the plan.
- **Set the primary address** – the new address becomes `SMTP:` and the `mail` attribute. The old one stays as an alias
  unless you clear *Keep the old address as an alias*.
- **Remove the aliases of a domain** – removes `smtp:` values of the chosen domain. A primary address and a `mail` value in
  it stay, with a warning.
- **Set mail to the primary address** – `mail` takes the value of the `SMTP:` address.
- **Hide from address lists** / **Show in address lists** – only when the schema has the Exchange attribute
  `msExchHideFromAddressLists`.

**Domain** – typed, or picked from the domains used in the recipients' addresses, the AD domain and the UPN suffixes of the
forest, each with the number of recipients with an address in it. **Part before @** – an empty field keeps the current one
(of the primary address, or of `mail` without it); the pattern works as in the bulk editor, for example
`{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}`. In the result of a pattern the program turns Polish letters
into Latin ones (ą → a, ł → l) and removes spaces and characters that an address does not accept.

Other values of `proxyAddresses` (`x500:`, `SIP:` and unknown ones) stay byte for byte, in their place. After the change
there is exactly one `SMTP:` address.

## 4. Check, change plan and execution

*Next* reads the recipients again and checks the new addresses: their form, and that no other object has them already in the
domain or – when the forest has several domains and the domain controller is a global catalog – in the whole forest. The
note under the action says how far the check reaches. A recipient with an error stays unchanged; the rest of the plan runs.
When there is nothing to change, the program stays on the first step and says so.

The change plan shows the rows of changes, the PowerShell equivalent and *Execute* (which is not the default button).
`proxyAddresses` is written as a whole list on condition that the values read are still there: when somebody removed or
changed one of them in the meantime, the object gets an error instead of being overwritten. A value somebody added in that
time stays. After the run there is *Undo*; *Back* returns to the first step while
nothing was written, or after everything was undone. Running the same action again changes nothing.

## 5. Exchange and Microsoft 365

- An Exchange **email address policy** may later overwrite the primary address, the aliases and `mail`. The plan says which
  recipients it covers; the program neither changes nor switches off policies.
- **Accounts synchronized** to Microsoft 365 change in the cloud only after the next sync; the program cannot see that.

## 6. Data and limitations

Names and addresses of the recipients exist only in the memory of the window and are gone when it closes. No address,
domain or pattern is written to disk; the diagnostic log gets messages and counts only. The only file is an export you ask
for in the preview.

The window does not change the UPN, `targetAddress` or `mailNickname` (the *E-mail Addresses* page of chapter 7 and the
bulk editor do), does not check the accepted
domains of the Exchange organisation or deleted objects, and creates no mailboxes. To be confirmed in a pilot on Windows
Server AD with Exchange: the forest-wide search through the global catalog, the mark of the address policy, hiding in a
hybrid (Entra Connect may need `mailNickname`) and delegated rights to these attributes.

## 7. The *E-mail Addresses* page: alias, target address and custom attributes

The properties of a user, a contact and a group have an *E-mail Addresses* page when the directory has the Exchange
schema or the object already has `proxyAddresses`. Besides `mail` and the list of `proxyAddresses` it shows – where the
schema has the attribute:

- the **Exchange** section: the alias (`mailNickname`), the target address (`targetAddress`; a group has none) and hiding
  from the address lists (`msExchHideFromAddressLists`);
- the **Custom attributes** section: `extensionAttribute1–15` (an empty field clears the value).

The page has these rules:

- **Alias.** A changed value must be one Exchange accepts: no space and no `@`, no period at the start or end and not
  two in a row, no letters such as ą and ł, at most 64 characters. An old value nobody touched blocks nothing.
- **Target address** concerns contacts and mail users. An address without a prefix gets `SMTP:`, and `smtp:` becomes
  `SMTP:`; a changed value must have the form `SMTP:address`. For an account with a mailbox (the attribute `homeMDB` or
  `msExchRemoteRecipientType`) the field is read-only, because a target address would redirect the account's mail.
- **Email address policy.** For a recipient that one covers, the page warns that Exchange may overwrite the addresses and
  `mail`.

Saving goes through the change plan, as on the other pages: validation, findings on the fields, the session log and undo.

### 7.1 A taken alias or address

When a plan writes `proxyAddresses`, `mailNickname` or `targetAddress`, the program checks the new values – on the page,
in the bulk editor, the CSV import, the spreadsheet editor and the change plan of the PowerShell window (a change of `mail`
alone works as before):

- an alias another object already has, and a target address another object has in `targetAddress`, `proxyAddresses` or
  `mail`, stop the change of the object; so does a value two objects of one plan would get;
- the addresses of `proxyAddresses` are checked as in chapter 4;
- in a forest of several domains the program asks the global catalog of the window's domain controller, and without one
  searches this domain only and says so. An alias or target address that the schema does not keep in the global catalog is
  searched in this domain only. The commands of the PowerShell window search this domain only; *Preview* searches as
  described here;
- a value nobody changed (a change of letter case alone included) blocks nothing;
- outside the page, an alias Exchange would not take and a target address in another form than `SMTP:address` give a
  warning, not an error; a target address written to an account with a mailbox gets a warning too.

The check holds at the time of planning, and *Undo* writes the old values back without it.

The program does not connect to an Exchange server and creates no mailboxes, and of the `msExch*` attributes the page
writes `msExchHideFromAddressLists` only (the general editors write what the operator picks). None of this was tried in a
domain with Exchange: still to be confirmed are `mailNickname` and `targetAddress` in the global catalog, the search in
other domains of the forest, the marks of a mailbox and of an address policy, and delegated rights to these attributes.
