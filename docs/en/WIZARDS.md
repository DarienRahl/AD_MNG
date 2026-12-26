**English** · [Polski](../WIZARDS.md)

# Guided operations in Sternik AD (phase 3)

Three guided operations: the **surname change** of one user, the **UPN suffix change** of many accounts and **copying
memberships** from one account to others. Each works in two steps – the data and the choices, then the change plan with a
preview – and writes nothing before *Execute*. Technical design: [docs/dev/p3-wizards.md](../dev/p3-wizards.md).

## 1. Surname change

### 1.1 How to open the window

Select **one** user account (`user` or `inetOrgPerson`) and choose:

- the context menu of the object list: **Change surname...**;
- *Action → Change surname...*;
- the command palette (Ctrl+K): **Change surname...** (command `object.changeSurname`).

The command is not available with several objects selected, or for computers, contacts, groups and service accounts.

### 1.2 The new name

On the left of the window:

- **New surname** and **New given name** – an empty box keeps the current one.
- **How values are proposed**:
  - *Keep the account's format* (default) – the old given name and surname are replaced in the current values:
    `Kowalska Anna` becomes `Nowak Anna`, `a.kowalska` becomes `a.nowak`. In logon names and addresses Polish and other
    letters with marks are turned into Latin ones. A value that holds neither the old given name nor the old surname stays as it is.
  - *Naming rules* – the values of the naming profile of the account's container, else the one used last, else *Standard*
    ([chapter 5.1 of the account creation guide](CREATING-ACCOUNTS.md#51-naming-profile)); the window names it. Rules with
    a counter or a sheet column are not used; a field without a usable rule is proposed as in the first mode.
- **Keep the old address as an alias** (checked) – the former primary address stays as `smtp:`. The box is shown when the
  account has an e-mail address.

Below, the window says how far the uniqueness of new logon names and addresses will be checked: in the whole forest (with
several domains through the global catalog of the window's domain controller) or in this domain only.

### 1.3 The values of the account

On the right there is one row for: the last name, the first name, the display name, the common name (the object's name in
the directory – the account is renamed), the user logon name (UPN – the suffix stays), the e-mail (`mail` and the primary
address – the domain stays) and the pre-Windows 2000 logon name.

Each row has a **Write** box, the current value, the **New** value (proposed, and you can change it) and a note. A value
you type stays when the surname changes again; an emptied box gets a proposal again at the next change. *Write* cannot be
checked when the value would change nothing.

**The pre-Windows 2000 logon name is unchecked by default** – once you check it, the window warns: the person signs in
with the new name, and whatever uses the old one (folders, scripts, applications, cached sign-in) is affected.

A user logon name (UPN) must be `name@suffix`; without a suffix *Next* says so.

### 1.4 Preview, execution, undo

*Next* reads the account once more. If it changed since the window was opened, the proposals are renewed and you have to
check them and press *Next* again – nothing is planned from old values.

The change plan in the same window shows the rows of the changes, the notes, the PowerShell equivalent and *Execute* (Enter
does not press it). Checked are: the uniqueness of the UPN and the `SMTP:` addresses, of the object name in the container
and of the pre-Windows 2000 name in the domain. Warnings speak of a changed pre-Windows 2000 name, of a required smart card
and of service principal names when the UPN changes, and of a home folder, profile or script path that still holds the old
name (folders and scripts are not renamed). After the execution there are the results and *Undo*. *Back* returns to the
fields as long as the plan is not running and nothing written by it is left undone.

## 2. UPN suffix change

### 2.1 How to open the window

The window changes the part of the logon name (UPN) after the last `@` for many accounts at once. Where the accounts come
from depends on where you open it:

- the context menu of the object list, *Action* or the command palette (Ctrl+K), **Change UPN suffix...** (command
  `object.changeUpnSuffix`): a selection with at least one user takes the selected objects (other kinds are left out and
  counted); one selected container takes its accounts with all sub-OUs; with nothing selected, the container shown in the tab;
- the context menu of a container in the tree, **Change UPN suffix...**: that container with all sub-OUs;
- with one group selected, **Change UPN suffix of members...** (in the palette *Change UPN suffix of group members...*,
  command `object.changeMemberUpnSuffix`): the members of the group, also through nested groups; members of other domains
  are not found.

A saved view and search results are not sources of their own (the filter of a view would be lost): select their rows. In a
very large container, selected rows that are still loading are left out, with a warning.

### 2.2 Accounts and the new suffix

Only users and `inetOrgPerson` accounts are read; disabled ones are included and marked. On the left, under the source:

- **New UPN suffix** – typed, or picked from the list: the DNS names of all domains of the forest and its additional UPN
  suffixes, each with the number of accounts of the list that have it. A leading `@` is fine.
- **Change only the suffix** – *Any suffix* (default) or one of the current suffixes of the accounts; accounts with another
  suffix are skipped.

Below, the window says how far the uniqueness of the new logon names will be checked, and what may depend on the old name
(sign-in to Microsoft 365, certificates that carry the logon name, keytabs).

Each row on the right has a box, the current and the new logon name, what happens and notes (disabled, a required smart
card, service principal names):

| What happens | Box |
|---|---|
| Will change | checked |
| Protected account (the built-in Administrator or `adminCount = 1`) | unchecked – check it to change it |
| Conflict: two accounts of the list would get the same logon name, or one of them already has it | unchecked |
| Skipped: no logon name with a suffix; another suffix than the filter; the new suffix already; a service principal as logon name (`/` before `@`); `krbtgt` | none |

A box you set stays while the state of the account stays. The status line gives the totals. **F5** reads the accounts
again; a read that was stopped or failed leaves no list, so nothing is planned from a part of it.

### 2.3 Preview, execution, undo

*Next* builds a plan for the checked accounts. The planner reads the current logon name of each account again and checks
that the new one is free: in the whole forest, in a forest with several domains through the global catalog of the
window's domain controller. An account whose new name is taken gets an error and stays as it is; the others go on. A
required smart card and service principal names get a warning; without a global catalog the plan says that the name was
checked in this domain only. The plan changes `userPrincipalName` only – neither `mail` nor addresses (for those there is
the [*E-mail addresses* window](E-MAIL.md)). *Execute* (not by Enter), the results and *Undo* work as in every plan;
*Back* returns to the fields as long as the plan is not running and nothing written by it is left undone. From then on the
accounts sign in with the new logon name.

## 3. Copying memberships

### 3.1 How to open the window

Select **one** source account – a user (`user` or `inetOrgPerson`) or a computer – and choose:

- the context menu of the object list: **Copy memberships...**;
- *Action → Copy memberships...*;
- the command palette (Ctrl+K): **Copy memberships...** (command `object.copyMemberships`).

### 3.2 Groups and accounts

On the left: the source account and the **Accounts to add**. *Add accounts...* opens the object picker (users,
`inetOrgPerson`, computers; several can be selected). The source account cannot be a target. *Remove* or the Delete key
takes an account off the list. An account that cannot get memberships (for example one that no longer exists) shows why and
is not counted.

On the right: the **Groups of the source account**, each with a box, the number of target accounts already in it (*Already a
member: 1 of 3*) and a note. Privileged groups are unchecked by default. Below the list: **Not copied** – the primary group
and *Domain Users*. Groups of other domains cannot be read; a warning gives their number.

### 3.3 The change plan

*Next* shows a plan that **only adds** the accounts to the chosen groups: existing memberships stay and nothing is removed
from any group. A privileged group you checked gets a warning in the plan. *Execute* (not by Enter), the results and *Undo*
work as in every plan; undo removes only what was added.

## 4. Data, permissions and limitations

- The data of accounts and groups lives only in the window's memory; nothing goes to disk (not even the naming profile
  used). It is gone when the window closes.
- Writes use the permissions of the account the window is connected with; without them the object gets an error in the
  results.
- The UPN suffix change is for users and `inetOrgPerson`: UPN suffixes set on single OUs are not offered, clashes with
  implicit logon names (`sAMAccountName@domain`) and with objects in the Recycle Bin are not checked, `mail` and addresses
  are not changed, an account without a logon name is not given one, and a saved view is not a source.
- The surname change works for one person at a time and does not cover: contacts, `mailNickname`, SIP and X.500 addresses,
  `targetAddress`, or the names of home and profile folders.
- Copying memberships removes no memberships, does not change the primary group and does not see groups of other domains.
- To be confirmed in the pilot on Windows Server AD (verified on a fake directory; the Windows interface tests are
  written but have not run yet): the
  rename together with the attribute changes on a delegated helpdesk account, the domain controller refusing a duplicate
  UPN or SPN, the global catalog search in a forest with several domains, the suffix change of a large OU, and what
  Exchange, Microsoft Entra Connect and smart card logon do with the new values.
