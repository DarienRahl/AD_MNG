**English** · [Polski](../ROADMAP.md)

# Sternik AD Roadmap

The roadmap is on the project's main page – in the section [Roadmap in the README](../../README.md#-roadmap): a diagram
and overview of the phases, details of each phase and of each parallel track, known limitations, coverage by object type
and decisions to be made with the team. This file remains only so that old links keep leading to the right place.
What the project is for and the proposed goals of the next releases: [GOALS.md](GOALS.md).

| | Section |
|---|---|
| ✅ | [Phase 0 – Foundations](../../README.md#phase-0--foundations-) |
| 🟡 | [Phase 1 – MVP: everyday work instead of ADUC](../../README.md#phase-1--mvp-everyday-work-instead-of-aduc-) |
| 🟡 | [Phase 2 – Bulk editing v1 (key)](../../README.md#phase-2--bulk-editing-v1-key-) |
| ⬜ (creating multiple accounts – a wizard with pasting from Excel, CSV and `.xlsx`, naming rules, counters and profiles for OUs: 🟡 implemented, awaiting a pilot on Windows Server AD; assigning RFID cards with a reader in keyboard mode: 🟡 in 0.17.0, not yet tried with a real reader; finding the owner of a card: 🟡 in 1.0.0, not yet tried with a real reader (guide: [CARDS.md](CARDS.md)); copying an account (*Copy…*): 🟡, not yet tried on a Windows Server domain controller; surname change, UPN suffix change and copying memberships: 🟡, not yet tried on a Windows Server domain controller (guide: [WIZARDS.md](WIZARDS.md)); inactive accounts and computers – disable, note, move to quarantine (*Inactive accounts…*) and delete later (*Delete quarantined accounts…*): 🟡, not yet tried on a Windows Server domain controller (guide: [WIZARDS.md, chapter 5](WIZARDS.md#5-inactive-accounts-and-computers)); pasting a list and the basket of objects: 🟡, not yet tried on a Windows Server domain controller (guide: [PASTE-LIST.md](PASTE-LIST.md)); changing the addresses of many recipients (*E-mail addresses…*): 🟡, not yet tried on a Windows Server domain with Exchange (guide: [E-MAIL.md](E-MAIL.md)); group membership synchronization: 🟡, not yet tried on a Windows Server domain controller (guide: [GROUP-SYNC.md](GROUP-SYNC.md)); spreadsheet editor (*Edit in sheet…*): 🟡, not yet tried on a Windows Server domain controller (guide: [SHEET.md](SHEET.md)); E-mail Addresses tab: ✅; its alias, target address and custom attributes with the uniqueness checks: 🟡, not yet tried on a Windows Server domain with Exchange (guide: [E-MAIL.md, chapter 7](E-MAIL.md#7-the-e-mail-addresses-page-alias-target-address-and-custom-attributes))) | [Phase 3 – Bulk editing v2 and account creation](../../README.md#phase-3--bulk-editing-v2-and-account-creation--creating-multiple-accounts-) |
| ⬜ (AD Recycle Bin: 🟡; extracting values from many objects: 🟡, not yet tried on a Windows Server domain controller; saved queries in the tree with XML files: 🟡, not checked with `dsa.msc` yet (guide: [SAVED-QUERIES.md](SAVED-QUERIES.md)); nested membership, view export, multiple domains in separate windows and comparing objects between them: ✅; comparing two objects and two OUs of one domain: 🟡, not yet tried on a Windows Server domain controller) | [Phase 4 – AD Recycle Bin, views and reports](../../README.md#phase-4--ad-recycle-bin-views-and-reports--ad-recycle-bin-) |
| ⬜ (live list refresh: ✅; last logon and lockout status on all DCs: 🟡 – U2, E2; change history, LAPS, BitLocker, password policy views, the permission options and the read-only Security tab: 🟡) | [Phase 5 – Helpdesk+ and security](../../README.md#phase-5--helpdesk-and-security-) |
| ⬜ (the *Delegate Control* wizard and the delegation review: 🟡, not yet tried on a Windows Server domain controller (guide: [DELEGATION.md](DELEGATION.md)); rare tabs Dial-in, UNIX Attributes and RODC password replication: 🟡) | [Phase 6 – Delegation and governance](../../README.md#phase-6--delegation-and-governance-) |
| ⬜ | [Phase 7 – Deployment and extras](../../README.md#phase-7--deployment-and-extras-) |
| 🟡 | [Sternik Watchdog – AD change monitor](../../README.md#sternik-watchdog--ad-change-monitor-) |
| 🟡 (U1 – U1a, U1b, U1c, U1d –, U2 and U4 – U4a, U4b, U4c: 🟡 implemented, awaiting a pilot on Windows Server AD; U5: 🟡; U3: ⬜) | [Track U – Account review and messages to users](../../README.md#track-u--account-review-and-messages-to-users--u1a-u1b-u1c-u1d-u2-u4-and-u5-) |
| 🟡 (implemented, awaiting a pilot with classic Outlook and Exchange; guide: [CORRESPONDENCE.md](CORRESPONDENCE.md)) | [U5 – Correspondence (Outlook) and queries to mailbox owners](../../README.md#u5--correspondence-outlook-and-queries-to-mailbox-owners-) |
| ⬜ | [Track C – Microsoft 365: Entra ID, Exchange Online, Teams and SharePoint](../../README.md#track-c--microsoft-365-entra-id-exchange-online-teams-and-sharepoint-) |
| ⬜ | [Track T – Team collaboration](../../README.md#track-t--team-collaboration-) |
| 🟡 (K1–K7: 🟡 implemented, awaiting a pilot on Windows Server AD; guide: [GROUP-POLICY.md](GROUP-POLICY.md)) | [Track K – Computers and Group Policy (GPO)](../../README.md#track-k--computers-and-group-policy-gpo--k1k7-) |
| 🟡 (E1, E2 and a first stage of E3 – hardening readiness: 🟡 implemented, awaiting a pilot on Windows Server AD) | [Track E – Event logs: reader and analysis](../../README.md#track-e--event-logs-reader-and-analysis--e1-e2-and-part-of-e3-) |
| 🟡 (P1 – read-only AD CS overview: 🟡 implemented, awaiting a pilot on Windows Server AD with AD CS; guide: [CERTIFICATES.md](CERTIFICATES.md); P2a + P4a – the Certificates window, signing certificates for many people (.pfx files; .sig later) and working with the CA: 🟡 released in 1.1.0, not yet run against an enterprise CA; P3 – first part (repairing certificate template findings through the change plan): 🟡 implemented, awaiting a pilot; P2b – first part (one certificate from a request file or for a server): 🟡 implemented, awaiting a pilot; rest of P2b and P3, P4b, P5: ⬜) | [Track P – Certification authority (AD CS) and certificates](../../README.md#track-p--certification-authority-ad-cs-and-certificates--p1-) |
| 🟡 (the first part of N1 – DNS zones and records and the DNS security review – and the first part of N2 – record changes in AD zones through the change plan: built, nothing seen on a screen yet, no Windows DNS server tried; guide: [DNS.md](DNS.md); the first part of N4 – read-only DHCP (*Tools → DHCP servers…*): built, nothing seen on a screen yet, no Windows DHCP server tried; guide: [DHCP.md](DHCP.md); rest of N1, N2 and N4, N3 and N5: ⬜) | [Track N – DNS and DHCP](../../README.md#track-n--dns-and-dhcp-) |
| 🟡 (R1 – the window and the read commands, and most of R2 – changes of existing objects, new users, groups, OUs and contacts and password resets through a pending plan: built, nothing seen on a screen yet; guide: [POWERSHELL.md](POWERSHELL.md); rest of R2, R3: ⬜) | [Track R – PowerShell window](../../README.md#track-r--powershell-window--r1-part-of-r2-) |
| 🟡 V1, V2 and stage V5a – the settings window, in 1.0.0 (design notes: [v-interface-renewal.md](../dev/v-interface-renewal.md), [v5-settings.md](../dev/v5-settings.md); guide: [SETTINGS.md](SETTINGS.md)) | [Track V – Interface renewal (look, motion, icons)](../../README.md#track-v--interface-renewal-look-motion-icons--v1-v2-) |
| 🟡 (checklist: [PILOT.md](PILOT.md)) | [Stage S – stabilization and pilot readiness](../../README.md#stage-s--stabilization-and-pilot-readiness-) |

## Known limitations

See [Known limitations in the README](../../README.md#known-limitations).

## Coverage by object type

See [Coverage by object type in the README](../../README.md#coverage-by-object-type).

## Decisions to be made with the team

See [Decisions to be made with the team in the README](../../README.md#decisions-to-make-with-the-team).
