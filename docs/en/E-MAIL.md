**English** · [Polski](../E-MAIL.md)

# E-mail addresses of many recipients in Sternik AD (Phase 3)

The **E-mail addresses** window changes the addresses of many users, groups and contacts at once: it adds an alias, sets
the primary address, removes a domain's aliases, aligns the `mail` attribute and hides recipients from the address
lists. It writes AD attributes only (`proxyAddresses`, `mail`, `msExchHideFromAddressLists`), with no connection to an
Exchange server and no remote PowerShell. Technical design: [p3-mail-addresses.md](../dev/p3-mail-addresses.md). To
correct one person, the *E-mail Addresses* page of the properties is handier.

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

The window does not change the UPN, `targetAddress` or `mailNickname` (the bulk editor does), does not check the accepted
domains of the Exchange organisation or deleted objects, and creates no mailboxes. To be confirmed in a pilot on Windows
Server AD with Exchange: the forest-wide search through the global catalog, the mark of the address policy, hiding in a
hybrid (Entra Connect may need `mailNickname`) and delegated rights to these attributes.
