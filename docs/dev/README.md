# Developer notes – index

Design notes and working documents for people (and agents) who change Sternik AD (the Windows program) and Sternik
Watchdog (the Linux service). They are in English; the product documentation is in [`docs/`](../) (Polish) and
[`docs/en/`](../en/) (English). The rules every change follows are in [`CLAUDE.md`](../../CLAUDE.md); the project goals
are in [GOALS.md](../en/GOALS.md).

A design note is written before a stage is built and gets an "as built" part when it is done – where the two disagree,
"as built" wins. Notes written before 1.0.0 call the program AD Manager and the service AdMng Watchdog. The names, and
the identifiers that keep the old form (`AdMng.exe`, `admng-watchdog`, …), are recorded in
[ADR-0011](../en/adr/0011-product-name-sternik-ad.md).

## Working on the project

| Document | What it is for |
|---|---|
| [releasing.md](releasing.md) | How a release is made: `tools/release/release.sh`, the draft `docs/releases/NEXT.md`, the checks, retrying |
| [multi-window.md](multi-window.md) | One connection window = one DI scope; what must be scoped, how windows are created |
| [v2-status-controls.md](v2-status-controls.md) | Writing or converting a view: the status line, action button, ring, notes and the status holder - the recipe, the tests to copy, what is still open |
| [s-pilot-readiness.md](s-pilot-readiness.md) | Stage S: test reliability, the readiness check, the problem report, the pilot checklist |

## Planned

| Document | Track | State |
|---|---|---|
| [r2-powershell-writes.md](r2-powershell-writes.md) | R – the PowerShell window, stage R2 | first stage (R2a) built: write commands that fill a pending change plan, with the plan panel and preview in the program (section 12); nothing of it seen on a screen yet |
| [v-interface-renewal.md](v-interface-renewal.md) | V – interface renewal (look, motion, icons) | V1 and V2 built (as-built notes V1a–V1c, V2a–V2b-5b and the D-A repair in section 8, each under headings of its own; nothing of V2 seen on a screen yet), the settings part of V5 built ahead as V5a ([v5-settings.md](v5-settings.md)), V3–V7 planned; decisions for the owner in section 9; clickable prototype: [prototypes/interface-renewal.html](prototypes/interface-renewal.html) |
| [ideas-logontracer.md](ideas-logontracer.md) | E – event logs | ideas for later review |
| [e2-dc-history.md](e2-dc-history.md) | E – event logs, the rest of E2: logon history of an account, account and group changes from DC logs | first stage built (section 12, *As built*), awaiting Windows CI and a pilot; three questions for the owner in section 10 |
| [p4-reports.md](p4-reports.md) | Phase 4 – read-only reports: large groups, object counts per OU, effective membership of several users | stage 1 built with its three windows (section 11), tested against the fake directory only, nothing seen on a screen yet; two questions for the owner in section 10 |
| [p5-helpdesk.md](p5-helpdesk.md) | Phase 5 – helpdesk reads: attribute history, LAPS, BitLocker recovery keys, password policy | first stage built, with its App views (section 9), tested against the fake directory only; a real domain still has to confirm what section 6 lists |
| [n-dns-dhcp.md](n-dns-dhcp.md) | N – DNS and DHCP | first stage N1a (read-only DNS zones and records over LDAP) built, with its views (section 10; nothing seen on a screen yet) |
| [n1b-dns-security.md](n1b-dns-security.md) | N – DNS and DHCP, stage N1b: DNS security review from LDAP (read-only) | built: Core rules, view models and the App view (section 9), tested against the fake directory; not yet run against a Windows domain, the view not seen on a screen |
| [n2-dns-writes.md](n2-dns-writes.md) | N – DNS and DHCP, stage N2: add, change and delete A, AAAA, CNAME, PTR, TXT, MX and SRV records of AD-integrated zones through the change plan (`AdMng.Core/DnsZones/Changes/`) | built with its views (section 12; nothing seen on a screen yet, no Windows DNS server tried); four decisions for the owner in section 10, each with a safe default |
| [p3-copy-user.md](p3-copy-user.md) | Phase 3 – copy a user (ADUC's *Copy…*) | built, with its App view (section 12); not yet tried on a Windows Server domain controller; two questions for the owner in section 10 |
| [p3-group-sync.md](p3-group-sync.md) | Phase 3 – synchronise a group's members with a pasted list, a file or a query (differential, `member` never replaced) | stage 1 built in Core and Presentation (`AdMng.Core/GroupSync/`, `AdMng.Presentation/GroupSync/`; section 11 says what differs as built), with its App window (*As built (App)* there); tested against the fake directory only, the Windows UI tests written but not run yet; three questions for the owner in section 15 |
| [p3-inactive-wizard.md](p3-inactive-wizard.md) | Phase 3 – inactive accounts and computers: disable, note in the description, move to a quarantine OU | stage 1 built (`AdMng.Core/Batch/Quarantine/`, `AdMng.Presentation/Wizards/`, `Views/InactiveAccountsWindow`; [guide](../WIZARDS.md#5-nieaktywne-konta-i-komputery), as built in chapter 14); tested against the fake directory only, the Windows UI tests written but not run yet; delete after N days is a later stage; four questions for the owner in section 12 |
| [p3-mail-addresses.md](p3-mail-addresses.md) | Phase 3 – mail addresses and Exchange mail attributes: the rules of `proxyAddresses`, address checks across the forest, bulk work on addresses (`AdMng.Core/MailAddresses/`) | stage 1 built in Core, Presentation and App (chapter 2 says what it defers, chapter 14 the views); tested against the fake directory only, the window not seen on a screen; three questions for the owner in section 12 |
| [p3-paste-list.md](p3-paste-list.md) | Phase 3 – paste a list of identifiers and collect a basket of objects for bulk work | built, with its App windows and *Add to basket* (section 13); tested against the fake directory only, the Windows UI tests written but not run yet; three questions for the owner in section 12 |
| [p3-sheet-editor.md](p3-sheet-editor.md) | Phase 3 – spreadsheet editor over selected objects: chosen attributes as columns, paste from Excel, fill down, changes through the change plan with conflict checks | stage 1 built in Core, Presentation and App with its window (section 15, `AdMng.Core/Sheets/`, `AdMng.Presentation/Sheets/`); tested against the fake directory only, the Windows UI tests written but not run yet; five questions for the owner in section 14 |
| [p3-wizards.md](p3-wizards.md) | Phase 3 – guided operations: surname change, UPN suffix change for many accounts, copying memberships from one account to others (`AdMng.Core/Batch/Renaming/`, `Batch/UpnSuffixes/`, `Batch/Copying/`, `AdMng.Presentation/Wizards/`) | stage 1 built in Core and Presentation (chapter 2 says what it defers), with the App windows of the three operations ([guide](../WIZARDS.md), as built in chapter 14); tested against the fake directory only, the Windows UI tests written but not run yet; two questions for the owner in section 12 |
| [p3-pki-remediation.md](p3-pki-remediation.md) | P – AD CS, stage P3: repairs of security findings on certificate templates through the change plan | first stage built (Core, Presentation, App; section 10): **Napraw…** for one template (approval, subject, security extension, signature, removal of enrollment and write rights); tested against the fake directory only, the Windows UI tests written but not run yet; four decisions for the owner in section 8, each with a safe default |
| [p4-extract-values.md](p4-extract-values.md) | Phase 4 – extract values from many objects (a container, a saved view, group members or a selection) | stage 1 built, with its App view; not yet tried on a Windows Server domain controller |
| [p4-saved-queries.md](p4-saved-queries.md) | Phase 4 – saved queries as folders in the tree (saved views in folders), import and export of ADUC saved query XML | first stage built in Core, Presentation and App (chapter 11; [guide](../en/SAVED-QUERIES.md)); tested against the fake directory only, the Windows UI tests written but not run yet; the XML format is not checked against a real `dsa.msc` export; three decisions for the owner in section 10 |
| [p5-acl.md](p5-acl.md) | Phase 5 – permission-based account options: protect from accidental deletion, user cannot change password, manager can update the membership list | first stage built, with its App views (section 11) except the two boxes of the *New object* dialog |
| [p5-security-view.md](p5-security-view.md) | Phase 5 – read-only Security view of an object (the ADUC *Security* tab, readable): owner, every access entry with names, rights in words, scope and source, risk and setting marks, CSV export | first stage built in Core, Presentation and App (sections 6a–6c: the *Security* tab of the property sheets), tested against the fake directory and the Samba lab, the Windows UI tests written but not run yet; a real domain still has to confirm what section 6 lists; two questions for the owner in section 7 |
| [p6-aduc-tabs.md](p6-aduc-tabs.md) | Phase 6 – rarer ADUC property tabs: *Dial-in*, *UNIX Attributes* and the *Password Replication Policy* of a read-only domain controller | first stage built (Core, Presentation and App views, section 10), tested against the fake directory only, the Windows UI tests written but not run yet; a real domain still has to confirm what section 7 lists; four questions for the owner in section 8 |
| [microsoft-store.md](microsoft-store.md) | Distribution – the Microsoft Store edition (an MSIX package of the same `AdMng.exe`, built and install-tested in CI) | accepted by the owner (every recommended answer of Q1–Q16; Q8 after M3's measurement; after the review against Microsoft's pages Q1 (the Store name: "Sternik AD" was reported unavailable; section 9 step 2 first rules out the owner's own failed attempt) and Q6 are open again and Q17–Q22 wait for the owner), being built in units M1–M8 and MV (section 7, the *As built* paragraphs say what each unit did); built: M1 (the package's pictures and their check), M2 (the manifest template, `identity.json`, `build-msix.ps1` and `test-msix-install.ps1`, the CI job `msix`: the package of every push whose Windows job uploads the program installed and smoke-tested on the Windows runner) MV (the note checked against Microsoft's pages, section 12; the full `Identity` name rule, the 400 % pictures, the validation candidate of D30) and M3 (the edition in the About box and the problem report, the PowerShell window in Documents, the packaged probes and the AppData matrix of the install test: F1 measured – outcome O1, writes into an existing `%APPDATA%` folder are real, a new one is the package's private copy –, F2 – `%TEMP%` is not redirected, M4 not needed; Q8 waits for the owner; reviewed in M3R: the edition is the package's only when the program runs from the package's folder); 1.0.0 is released first without the Store package, and the Store edition comes in a later release of its own with the review of M3's Store-only parts, Q8, M5, M6 and the identity (the owner's decision of 2026-12-08 in the evening, which overrides the morning's plan of a first Store submission with 1.0.0; the Store takes no package before 1.0.0, Q10); the owner's Partner Center checklist in section 9, written for an owner who starts today |
| [rename-sternik-ad.md](rename-sternik-ad.md) | Product name – the program is renamed **Sternik AD** and the service **Sternik Watchdog**; visible names change, identifiers (`AdMng.exe`, `%APPDATA%\AdMng`, `admng-*` packages and conffiles, API) stay ([ADR-0011](../en/adr/0011-product-name-sternik-ad.md)) | accepted by the owner (every recommended answer of section 5; RN-Q11, the Debian maintainer address, left as it is for now), being built in units RN-U1–U11 (section 3.1, all in one release, guarded by a names check; the *As built* lines say what each unit did); built: RN-U1–U11 (the README pictures of RN-U9 committed by CI; to be released with 1.0.0); the owner's decision of 2026-12-08 (under RN-D9): 1.0.0 names no earlier name, so its transition lines went before it (unit V1); inventory in section 1, decisions RN-D1–D17 |

## Design notes of what is built

| Document | Track or phase |
|---|---|
| [phase1-navigation.md](phase1-navigation.md) | Phase 1 – well-known containers (WKGUID) and VLV lists |
| [phase1-copy.md](phase1-copy.md) | Phase 1 – copying values |
| [phase1-changedc.md](phase1-changedc.md) | Phase 1 – change the domain controller during a session |
| [phase1-logonhours.md](phase1-logonhours.md) | Phase 1 – logon hours |
| [phase3-bulk-create.md](phase3-bulk-create.md) | Phase 3 – creating multiple accounts (F3) |
| [phase3-card-assignment.md](phase3-card-assignment.md) | Phase 3 – assigning RFID cards to users (MIFARE Classic 1K, Elatec TWN4 in keyboard emulation): built in five units, nothing tried with a real reader yet; section 10 is the whole as built and says what the pilot must confirm ([guide](../en/CARDS.md)) |
| [phase3-card-lookup.md](phase3-card-lookup.md) | Phase 3 – finding the owner of a scanned card (*Find card owner…*) and card attributes of any kind: built for text and digits attributes in units 1–4 and 6, nothing tried with a real reader yet; number and binary attributes (unit 5) wait for the description of the test AD's `uLLegPracCSN` (question 1 of section 13, whose other recommended answers the owner accepted); the as-built lines of each decision and section 9 say what was built ([guide](../en/CARDS.md#11-finding-the-owner-of-a-card)) |
| [u1-user-messages.md](u1-user-messages.md) | U1 – e-mail messages to users |
| [u1c-u1d-rich-html-and-salutations.md](u1c-u1d-rich-html-and-salutations.md) | U1c, U1d – formatted messages and salutations |
| [u2-account-review.md](u2-account-review.md) | U2 – account review |
| [u4-privileged-access.md](u4-privileged-access.md) | U4 – privileged access and saved filters |
| [u5-outlook-correspondence.md](u5-outlook-correspondence.md) | U5 – correspondence through Outlook |
| [k-computers-and-gpo.md](k-computers-and-gpo.md) | K – computers and Group Policy (K1–K7) |
| [e-event-logs.md](e-event-logs.md) | E – event log reader and analyses |
| [p-certificate-services.md](p-certificate-services.md) | P – AD Certificate Services (P1 built; P2a + P4a – the Certificates window, signing certificates for many people (.pfx and .sig files) and working with the CA – designed in section 3, next, before V3 (the owner's decision of 2026-12-15); P2b, P3, P4b, P5 planned) |
| [r1-powershell-window.md](r1-powershell-window.md) | R – the PowerShell window, stage R1 (built, nothing seen on a screen yet; 12.0 is the whole as built and says what is open for R2 and R3; [ADR-0010](../en/adr/0010-powershell-window-embedded-engine.md), [guide](../en/POWERSHELL.md)) |
| [v5-settings.md](v5-settings.md) | V – interface renewal, stage V5a: settings as cards, more settings – one modal window with eleven categories, search, marks, resets, export and import, the new settings N1–N13 (the owner accepted every recommended answer of section 10): built in five units, nothing seen on a screen yet; section 9 says what each unit built and what only the Windows CI confirms ([guide](../en/SETTINGS.md)) |
| [watchdog-spec.md](watchdog-spec.md) | W – Sternik Watchdog, specification v1 |
| [watchdog-linux-design.md](watchdog-linux-design.md) | W – the service on Debian (stage B; wins over the specification where they disagree) |

## Related

- Icon set: [`docs/assets/icons`](../assets/icons/README.md) – sources, palette, gallery, how to add an icon.
- Test lab (Samba AD DC, Mailpit): [`tools/testlab`](../../tools/testlab/README.md).
- Architecture decisions: [`docs/en/adr`](../en/adr/).
