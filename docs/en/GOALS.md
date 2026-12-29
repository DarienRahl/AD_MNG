**English** · [Polski](../CELE.md)

# Sternik AD – goals

What the project is for, how we will know that it works, and where it goes next. Whatever is marked **proposal** waits
for the owner's decision; the rest repeats what the [README](../../README.md), the release notes and the
[pilot checklist](PILOT.md) already say.

## What it is for and for whom

Sternik AD is a Windows desktop console for Active Directory: a fast, modern successor to the `dsa.msc` snap-in with
bulk editing, the AD Recycle Bin and a directory change monitor. It is for the people who look after a domain every
day from a domain-joined workstation – administrators, the helpdesk, and whoever has to answer "who has which rights"
and "who changed this". It reads everything live from a domain controller and needs neither an installer, nor .NET,
nor RSAT.

## Product goals

| # | Goal | The sign by which we will know |
|---|---|---|
| 1 | Everyday work without `dsa.msc` | the everyday scenarios of the pilot (PILOT.md, 3.1) give the same result as the Microsoft tool, and the pilot's administrators get through their week without opening the snap-in |
| 2 | Many objects at once, without fear | every change is previewed, validated, recorded and can be rolled back; no write path exists outside the change plan |
| 3 | Fast with a large directory, never blocked | lists of tens of thousands of objects stay fluid and every long read can be cancelled; the budgets are measured in CI ([interface renewal, section 7](../dev/v-interface-renewal.md#7-accessibility-keyboard-and-performance-budgets)) |
| 4 | Show what the snap-in does not | account state, privileges, computers, Group Policy, AD CS and event logs answer their questions from live data; the pilot sections 3.2–3.5 agree with Microsoft's tools |
| 5 | Know who changed what | in the pilot on Windows Server domain controllers Sternik Watchdog names who made a change and from where, and the notification arrives |
| 6 | Easy to use and to learn (track V) | every function is found by name, every page explains itself, the result of an action is always shown in the same place – measures G1–G7 of the [interface renewal](../dev/v-interface-renewal.md#1-goals-and-measures) |
| 7 | Safe to deploy | nothing of the directory stays on the workstation, no password is stored, the code is open (Apache-2.0), releases are signed and come with checksums |

## The rules that never bend

1. **Nothing of the directory is kept on the workstation.** What you see was read from the domain controller a moment
   ago and lives in memory only. On disk are settings, diagnostics without directory values and the files you export
   yourself. (The Watchdog service keeps what it monitors – on its own server, under its own rules.)
2. **Passwords are never saved and never logged.**
3. **Whatever is typed is escaped** before it becomes part of an LDAP filter or a distinguished name.
4. **One window talks to one domain controller** – for reading and for writing.
5. **Every change goes through the change plan** – preview, validation, audit, rollback – a single edit as well.
6. **The window never freezes.** Every directory call runs in the background and can be cancelled.

The exact wording, with the few exceptions, is in the [developer notes](../../CLAUDE.md).

## What it is not

- Not a copy, cache or archive of the directory, and not an offline tool.
- Not a service or a scheduler: the program does nothing while it is closed. Continuous monitoring is the separate
  Sternik Watchdog service.
- Not a web application and not a server component in the domain.
- Not a tool that changes AD quietly: there is no write without a preview.
- Not a log collector: the event log analyses read on demand and store nothing.
- Not a Microsoft product, and **not yet piloted on a production Windows AD**.

## Where we are

Version **1.4.0**, the twenty-fourth release. In order: the console (0.1.0), Sternik Watchdog (0.2.0) and its Linux service
with Debian packages (0.3.0), account review and e-mail messages to users (0.4.0), account privileges and several
domains in separate windows (0.5.0), computers and Group Policy in the tree (0.6.0), Correspondence through Outlook
(0.7.0, 0.9.1), the Administrative Templates editor (0.8.0), "what will the computer get" (0.9.0), GPO security settings
(0.10.0), GPO readability and diagnostics (0.11.0), event logs (0.12.0), stabilization and pilot readiness (0.13.0), GPO
search, copying and cleanup (0.14.0), creating multiple accounts from Excel and the read-only AD CS overview (0.15.0),
the interface renewal (stages V1 and V2) and the PowerShell window with read commands (0.16.0), a fix release with no
new features (0.16.1), assigning RFID cards to users (0.17.0), and in 1.0.0 window titles that name the program instead
of Microsoft's snap-in, finding the owner of a scanned card (phase 3) and the new settings window (stage V5a of the
interface renewal, [SETTINGS.md](SETTINGS.md)). Version 1.0.0 comes before the pilot and before code signing – the owner
decided so on 8 December 2026; both are goals after 1.0 (below). The Microsoft Store edition comes after 1.0.0, in
a release of its own. Then 1.1.0 with the *Certificates* window (signing certificates for many people and work with the
certification authority), and 1.2.0 with DNS zones and records, more wizards and tools for many objects, reports, the
history from DC logs, repairs of certificate templates and the rarer property tabs, and 1.3.0 with Exchange attributes,
deleting accounts after quarantine, the hardening readiness analysis, DHCP servers, comparing objects and organizational
units, delegating control, certificates from a request file and for servers, and creating objects and resetting
passwords from the PowerShell window, and 1.4.0 with the list of logons on a computer, the bad password counts of every
domain controller, handing accounts from the account review to the inactive accounts wizard, the owner column of the
computer review and protection of new organizational units from accidental deletion.

On the [roadmap](../../README.md#-roadmap) phase 0 is done. Marked 🟡 – implemented, waiting for a pilot on Windows
Server AD – are phases 1 and 2, creating multiple accounts, assigning RFID cards and finding the owner of a card from
phase 3, the AD Recycle Bin from phase 4, delegating control from phase 6, the tracks W, U, K and E, the stages P1,
P2a + P4a and R1 and the first parts of P2b, P3 and R2, the first parts of track N (DNS and DHCP), stages V1, V2 and V5a
of the interface renewal and stage S (stabilization and pilot readiness). The releases are not signed yet.

## Goals of the next releases (proposal)

The agreed feature order is **R1** (PowerShell window, reads – released in 0.16.0) → **P2a + P4a** (the Certificates
window: signing certificates for many people and working with the certification authority) → **N** (DNS and DHCP). The
proposal is to weave the stages of the interface renewal ([track V](../dev/v-interface-renewal.md#8-stages)) between
them, so that every new window is built in the new style and nothing is restyled twice; the exception is the
Certificates window, which the owner decided to build before V3 (below):

| Order | Feature | Interface renewal |
|---|---|---|
| 1 (released in 0.16.0) | – | V1 – look: tokens, new icons, first motion |
| 2 (released in 0.16.0) | R1 – PowerShell window | V2 – status line, cancellable action button |
| 3 (released in 1.1.0) | P2a + P4a – the Certificates window, signing certificates for many people (.pfx files; .sig later) and working with the CA | – |
| 4 | – | V3 – page skeleton: header, toolbar card, list toolbar |
| 5 | – | V4 – shell: title bar with search, areas, home page |
| 6 | N – DNS and DHCP, first stage | V5 – settings as cards, one dialog style |
| 7 | – | V6 – the large windows (the Certificates window too); V7 – accessibility and performance audit |

The owner decided on 10 November 2026: the WPF app is evolved in place (no WinUI 3 shell – see the
[technology decision](../dev/v-interface-renewal.md#3-technology-decision-the-owners-decision)), the tree stays the
main navigation with a narrow area strip next to it, and stage V1 comes before R1. Stages V1, V2 and R1 shipped in
0.16.0, with fixes in 0.16.1. Nobody has looked at them on a screen yet; pilot scenarios I1–I8 and PW1–PW12 cover that.
On 15 December 2026 the owner decided that a separate *Certificates* window with signing certificates for many people
(.pfx and .sig files) and full support for the certification authority comes first – stage P2a + P4a, in the next bigger
release, before V3. On 25 December 2026 the owner decided that the first release of this window issues `.pfx` files only
and that `.sig` files follow later, when the owner provides the application that reads them and describes how it works
([design](../dev/p-certificate-services.md#3-p2a--p4a--the-certificates-window-signing-certificates-for-many-people-and-work-with-the-ca-design));
the window is built in today's style and gets the new look in stage V6 with the other large windows. Stage P2a + P4a was
released in 1.1.0; the rest of the order in the table stays a proposal. Outside this order, assigning RFID cards to
users (phase 3, [CARDS.md](CARDS.md)) came in 0.17.0, and finding the owner of a scanned card ([CARDS.md, chapter
11](CARDS.md#11-finding-the-owner-of-a-card)) came in 1.0.0. The settings part of V5 was pulled ahead of V3 and V4 –
V5a, the settings window as cards with new settings ([dev/v5-settings.md](../dev/v5-settings.md)); it came in 1.0.0, and
pilot scenario I9 will look at it on a screen. Also outside this order, the Microsoft Store edition – the same program
as an MSIX package, next to the zip archive ([dev/microsoft-store.md](../dev/microsoft-store.md)) – comes after 1.0.0,
in a release of its own.

## Goals after 1.0 (proposal)

Until 8 December 2026 these five points were the proposed road to version 1.0. The owner decided on that day that
version 1.0.0 does not wait for them, code signing included; they are the proposed goals of the releases after it:

1. **The pilot is done** on a Windows Server AD according to [PILOT.md](PILOT.md): its result table is filled in, no
   blocking difference from the Microsoft tools is open, and phases 1 and 2 change from 🟡 to ✅.
2. **The packages are signed.** Code signing through SignPath Foundation is being set up
   ([code signing policy](../../README.md#-code-signing-policy)); the releases published so far, 1.0.0 included, are not
   signed.
3. **There is an installer** next to the zip archive – the signed MSI of
   [phase 7](../../README.md#phase-7--deployment-and-extras-).
4. **Sternik Watchdog has passed its pilot** on Windows Server domain controllers
   ([WATCHDOG-LINUX.md](WATCHDOG-LINUX.md)).
5. **The interface renewal has reached the shell** (V4): the title bar with search, the areas of the program and the
   home page ([track V](../dev/v-interface-renewal.md#8-stages)).
