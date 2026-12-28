# Track P, stage P3 – repairing AD CS findings through the change plan (first stage)

Design note. Product text: README, *Ścieżka P*, "Bezpieczeństwo ESC z naprawą przez plan zmian". Review rules:
[p-certificate-services.md](p-certificate-services.md) 2.3 and 2.4. Section 10 says what was built and wins over the design.

## 1. What the first stage does

The AD CS security review gets **Napraw…** for findings about **one certificate template**. The operator picks repairs,
sees the plan with warnings, types the template name and executes. Undo is the normal rollback of the preview.

| Repair (`PkiRepairKind`) | What it writes on the template |
|---|---|
| `RequireManagerApproval` | sets `CT_FLAG_PEND_ALL_REQUESTS` (`0x2`) in `msPKI-Enrollment-Flag` |
| `ClearSubjectFromRequest` | clears `0x1` and `0x10000` in `msPKI-Certificate-Name-Flag`, sets a subject source (3.2) |
| `ClearNoSecurityExtension` | clears `0x80000` in `msPKI-Enrollment-Flag` |
| `RequireAuthorizedSignature` | `msPKI-RA-Signature` = 1, `msPKI-RA-Application-Policies` = Certificate Request Agent |
| `RemoveEnrollmentRights` | takes Enroll and Autoenroll from the chosen principals in the DACL |
| `RemoveWriteRights` | takes write rights from the chosen principals in the DACL |

Offers per finding code. The dialog preselects no repair.

| Finding | Offered repairs |
|---|---|
| ESC1, ESC17 (`EnrolleeSuppliesSubject…`) | approval, clear subject, signature, remove enrollment |
| ESC2 (`AnyPurposeOrNoEku`) | approval, signature, remove enrollment |
| ESC3 (both codes) | approval, remove enrollment |
| ESC4 (`TemplateWriteable`) | remove write |
| ESC9 (`NoSecurityExtensionClientAuth`) | clear flag, remove enrollment, approval (with "lowers only") |
| ESC13 (`IssuancePolicyLinkedToGroup`) | remove enrollment, approval (with "lowers only") |
| ESC15 (`SchemaV1EnrolleeSuppliesSubject`) | remove enrollment, approval and clear subject only on schema 2+ (never on version 1) |

A repair that is not available is shown disabled with its reason (`PkiRepairBlocker`): already set, template version,
a signature policy already there, nothing to remove, rights only inherited or inheriting, write right by ownership only,
permissions not readable (then nothing is offered).

* **Version 1 templates** (every ESC15 finding): only the two DACL repairs. `certtmpl.msc` does not edit their settings.
  The program does not either.
* **Signature**: only schema 2, with no signature and no RA policy yet. On schema 3 and 4 the RA attribute can hold a
  packed list with key settings. The program does not rewrite it until a real domain has confirmed the format.
* **Never touched**: Tier 0 principals, deny entries, the owner, inherited entries, entries with inheritance flags,
  `CREATOR GROUP` and `OWNER RIGHTS` placeholders.

## 2. Not repairable in this stage

| Finding or cause | Why | Where it goes |
|---|---|---|
| ESC5 (PKI containers, NTAuth, OID objects, enrollment services, CA computer) | other object types; a wrong entry can stop the CA; needs its own impact analysis | later P3 stage |
| ESC14 (weak mappings, write rights on Tier 0 accounts) | account objects, not templates; strong mappings need certificates | later P3 stage (*Mapowania nazw*); rights: ACL editor |
| ESC4 by ownership only | changing the owner writes another part of the descriptor | by hand |
| Rights inherited from a container | cannot be removed on the template | ESC5 repair, later |
| ESC15 root cause | the CA host needs the November 2024 update | Windows updates |
| ESC13 link itself (`msDS-OIDToGroupLink`) | change of the OID object | later P3 stage |
| ESC6, ESC7, ESC11, ESC16 and ESC8, ESC10, ESC12 | CA, IIS, DC or HSM settings (registry); the program writes AD objects only | P4b detects and describes |

Also deferred: copy of a template, removing a template from a CA, NTAuth, repairs of many templates at once, a free ACL
editor, **Napraw…** in the templates document.

## 3. Data

### 3.1 Read and written

* **Read** (window's DC): one base search of the template (`PkiAttributes.TemplateAttributes` and `objectClass`; SD flags
  owner + DACL), then the session's effective-permissions read (`GetEffectivePermissionsAsync`). The DN comes from the
  review snapshot. The planner refuses an object that is not a `pKICertificateTemplate` under
  `CN=Certificate Templates,CN=Public Key Services,CN=Services,<configuration>` (`DistinguishedName`). The permissions are
  a read of their own because an absent `allowedAttributesEffective` cannot be told from "nothing writable"; the session's
  `IsKnown` tells. When they cannot be read, the plan runs and the DC decides at the write.
* **Impact**: one paged account pass, `TemplateRightsEvaluator.ExpandAsync`, with two records of the template (before and
  after; the second has a synthetic `Cn`). It gives enabled accounts that can enroll, before and after. It is streamed,
  cancellable and reports progress. Groups and classifier come from the window's expansion.
* **Written**: at most two steps on one object. `ChangeAction.Modify` (the flag attributes, plus
  `msPKI-Template-Minor-Revision` + 1) and `ChangeAction.ModifySecurity`. No new change action, no executor change.
* Flag values are **signed** 32-bit decimals (`0x80000000` is negative). Old values go exactly as read, so the executor's
  compare-and-swap stops on a concurrent edit.
* In memory only: template, DACL, trustees, counts, plan. Nothing on disk. Logs hold counts and codes.

### 3.2 Subject source after `ClearSubjectFromRequest`

A template with no subject source would issue empty names. When no `SUBJECT_REQUIRE_*` or `SUBJECT_ALT_REQUIRE_*` bit is
set, the repair adds:

* user template: `0x80000000` (directory path) + `0x02000000` (UPN in SAN);
* computer template (`flags` has `CT_FLAG_MACHINE_TYPE`): `0x10000000` (DNS name as CN) + `0x08000000` (DNS in SAN).

No e-mail requirement: it would fail accounts without `mail`.

### 3.3 The DACL delta

The repair reuses the permission options' editor. The planner turns the chosen principals' explicit allow entries into
`AceRequirement(Allow, sid, objectType, rights, Present: false)`. `PermissionOptionRules.Delta` computes the `AclChange`
and the step carries both, so the executor computes the delta again from the DACL it reads (`KeepsOrder`). A plain
`AclChange` must not be used: it could give back a reduced entry that someone removed meanwhile.

* Enrollment: control access from plain entries and from `Certificate-Enrollment` / `-AutoEnrollment` object entries (and
  an object entry for the template class). The requirements name all four object types for each chosen principal, so an
  entry added after the preview is taken too.
* Write: write property, validated write, create and delete child, delete, delete tree, write DACL, write owner, from the
  object types the principal's entries have (the plain one always). Read rights and control access stay. A principal that
  had full control can still enroll; the plan says so.

`DaclEditor.Apply` on the same delta gives the "after" DACL for the impact and the warnings. It returns the DACL only, so
the planner puts the owner of the read back before it evaluates the rights. Rollback restores the same entries. Their order
among the explicit allow entries can differ from the original; access is the same.

### 3.4 Trustees

Offered: trustees of the current template whose class is not `Tier0` and that hold a strippable entry.
`PrincipalClass.Broad` is preselected. `Other` is listed, not preselected. The planner decides again on the live DACL: a
chosen Tier 0 principal is an error (also an account that the planner's own account pass finds to reach Tier 0), a chosen
principal without a strippable entry is skipped, and when none of the chosen has one the choice is out of date (error).

### 3.5 Warnings (`PkiRepairWarningCode`, shown as notes of the preview)

* who loses Enroll (principals with account counts) and the number of accounts before and after;
* nobody outside Tier 0, or nobody at all, can enroll afterwards;
* who can still enroll after an enrollment repair (inherited or flagged entries, other principals), so the finding stays.
  "The finding stays" is left out when a setting chosen in the same plan takes the finding away
  (`StillCanEnrollFindingRemoved`);
* after a write repair without an enrollment repair: the chosen principals that still enroll (`KeepsEnrollment`);
* who can still write. After an enrollment repair only those of the chosen principals that keep write rights are named
  (they can give themselves Enroll back);
* approval: requests wait for a CA certificate manager, also autoenrollment; "lowers only" for ESC9, ESC13, ESC15, unless
  another chosen repair takes the finding away (its setting, or nobody outside Tier 0 enrolling);
* signature: only an enrollment agent can request; autoenrollment stops; an open agent template (ESC3) defeats it;
* clear subject: requests that name their own subject or SAN (web servers, devices, non-Windows) get the account's name;
* no CA publishes the template;
* the CA uses the new settings only after it has reloaded its templates.

## 4. Types

**Core** (`src/AdMng.Core/Pki/Repair/`), as implemented:

* `PkiRepairCatalog.KindsFor(code)`, `IsRepairable(finding)`, `ApprovalOnlyLowers(code)` and
  `Offers(finding, template, types, classifier)` → `PkiRepairOffer(Kind, Blocker)` with `IsAvailable`, `LowersOnly` and,
  for the DACL repairs, `Trustees` (`PkiRepairTrustee(Sid, Name, Class, AccountCount)`, `IsPreselected`).
* `PkiRepairRequest(TemplateDn, Kinds)` with `EnrollmentTrustees`, `WriteTrustees`, `FindingCodes` (for "lowers only") and
  `Title` (the localized plan title); `ToString` gives counts only.
* `PkiRepairContext(Types, Classifier, Groups, EnterpriseCas)` with `Time`. `Types` is `AclObjectTypes.ReadAsync`,
  `Classifier` and `Groups` come from the expansion (`Classifier` with the Tier 0 accounts), `EnterpriseCas` from the
  snapshot.
* `PkiRepairPlanner.PlanAsync(session, request, context, progress, ct)` → `PkiRepairPlan(Plan, Impact)` with `Warnings`
  (`PkiRepairWarning(Code)` with `Principals`, `AccountsBefore`, `AccountsAfter`) and `Before` / `After`, the template as
  read and as the plan leaves it (for the before and after of the preview). `Impact` (`PkiRepairImpact`) holds the account
  counts and the principals that lose Enroll, still enroll and still write; `IsEvaluated` is false when nothing changes.
  `progress` is the expansion's `PkiExpansionProgress`.
* `PkiRepairIssueCodes.All`: each needs an `Issue.<code>` text (none takes an argument). The general `NotFound`,
  `NotWritable` (on the settings step, with the attribute), `SecurityNotReadable` and `SecurityNotWritable` (on the
  permission step) are used too. The `ObjectPlan` has errors when the object is missing or no template, the DACL is not
  readable, a chosen repair does not apply or the effective permissions forbid the write; a repair already done is
  information and writes nothing.

**Presentation** (`src/AdMng.Presentation/Pki/Repair/`), as implemented:

* `PkiRepairViewModel(PkiServices, PkiSnapshot, PkiEnrollmentExpansion, PkiFinding)`, the dialog (a window view model). It
  gets the snapshot and the expansion of the shown check, not a new read. `InitializeAsync` reads `AclObjectTypes` (status
  line, Stop, `RetryCommand` after a failure) and builds `Choices`. `PrepareCommand` runs the planner off the UI thread with
  progress; `StopCommand` is the Stop of the status line. `PrepareHint` says what is missing, `NoRepairText` that nothing is
  available. A plan with a step sets `Plan` and closes the dialog; `PreviewRequest()` is its preview request. A plan without
  any step (already done, not readable, a choice out of date) keeps the dialog open with the reasons (`Problems`).
* `PkiRepairChoiceViewModel` (`IsSelected`, never true for an unavailable repair; `BlockerText`, `LowersOnlyText`,
  `Trustees`) and `PkiRepairTrusteeViewModel` (`IsSelected`, preset for broad principals; name, class, accounts). The account
  counts come from the expansion for every trustee, not only for the principals the finding names. A language change
  refreshes these objects in place; no list is rebuilt.
* `PkiRepairText`: the keys (`PkiRepair.Kind.*`, `Description.*`, `Blocker.*`, `Warning.*`), the warning sentences and the
  settings summary.
* `IPkiRepairDialogs`: `ShowRepairAsync(PkiRepairViewModel)` (true when a plan was prepared) and
  `ShowPlanPreviewAsync(ChangePlanPreviewViewModel)`; found as `Ui.Dialogs is IPkiRepairDialogs`, like `IComputerDialogs`.
* `PkiSecurityReviewDocumentViewModel.Repair.cs`: `RepairCommand`, `RepairHint`, `HasRepairHint`. The command is enabled
  for a repairable row of a check made in the current session, when no check runs and `PkiServices.CanRepairTemplates`.
  Rows carry `CanRepair` and `RepairHint` (the reason for ESC5 and ESC14).
* `PkiServices` also carries `BatchEngines` (optional; null: no repair). The *Certyfikaty* window passes its engines to
  the copy of `PkiServices` that hosts the P1 documents.

The plan goes to the existing `ChangePlanPreviewViewModel`: `Notes` = warnings, `SettingChanges` = before and after in words
("Nazwa podmiotu: Dostarcz w żądaniu → Kompiluj na podstawie …"; who loses Enroll or the right to change, and the accounts
that can enroll), `ConfirmationText` = the template's `cn`, `ConfirmationMessage` names the domain, `ExecuteByEnter` =
false. After a write (also one that was undone in the preview) the review calls `Snapshot.Invalidate()` and checks again.
No new per-connection service is registered.

## 5. Views and entry points

* *Przegląd bezpieczeństwa AD CS* (a page of the *Certyfikaty* window): **Napraw…** in the details and as the first item
  of the context menu of the list (`RepairCommand`). Disabled with a reason for findings of section 2: `NoFixNoteText`
  under the buttons shows the document's `RepairHint` and only that (the general note `PkiEsc.NoFixNote` is gone, with its
  resource).
* `PkiRepairWindow` (`Views/Pki/`, registered in `PkiAppRegistration`), modal, owned by the window the operator works in
  (`DialogService.PkiRepair.cs`): the finding, a box per repair with what it writes, its blocker and "lowers only", the
  principals of a permission repair, *Przygotuj plan* (its Cancel while the plan is prepared), one status line. Then the
  change plan preview window (the one of the Group Policy dialogs: `ShowPlanPreviewAsync` has the same signature).
* No new menu item, palette command or tree node: a repair needs a finding.

## 6. Safety

* Only template objects in the configuration partition. Never the CA, its registry or its database.
* Never without preview and typed confirmation. Never automatic. Never in bulk in this stage.
* Every value and DN escaped or parsed (`LdapFilter`, `DistinguishedName`). One DC: the plan's `Server`.
* Nothing added for Tier 0 and nothing granted: a delta only removes rights or keeps the rest of an entry.

## 7. Tests

* **Core**: offers per finding code and template version; each repair planned and executed on the fake directory
  (`AddPublicKeySample`), then the analyzer run again shows the finding gone or the warned rest; rollback restores the
  attributes and the same entries; signed flag values; concurrent change (conflict, and a DACL changed meanwhile);
  inherited and flagged entries stay; no write when `allowedAttributesEffective` forbids.
* **Presentation**: choices and blockers, preselection, plan → preview request (confirmation, notes), recheck after a
  write, Stop.
* **App** (Windows CI only): the smoke test opens `PkiRepairWindow` on a hand-made finding in a disconnected window (no
  session, so no choices); the UI tests of `PkiSecurityUiTests` cover the button, the menu item, the hint of an account
  finding, the dialog's bindings (version 1 blockers, boxes, language switch), the preview, the typed name, the write and
  the new check.
* **Only a real Windows domain can confirm**: the DC accepts the writes with delegated rights; when the CA picks up the
  change; `certtmpl.msc` opens the changed template cleanly; issuance and autoenrollment behave as warned; the form of
  `msPKI-RA-Application-Policies`; Certipy and Locksmith no longer report the finding.

## 8. Decisions for the owner

Each has a safe default that the stage uses until the owner says otherwise.

1. Subject source after *clear subject*: **default** 3.2, without e-mail.
2. Principals outside the broad groups: **default** listed, not preselected.
3. Template version on a settings repair: **default** minor revision + 1 as `certtmpl.msc` does, rollback restores the
   old number; the major revision is not raised (no re-enrollment of everyone).
4. Authorized signature: **default** offered, never preselected, only as in section 1.

## 9. Split into three parts

1. **Core with tests**: `Pki/Repair/`, fake directory additions, tests of section 7 (Core).
2. **Presentation**: view models, `IPkiRepairDialogs`, review command, row hints, `L` keys and resx (the block
   *Track P – remediation* in both files), tests.
3. **App and documents**: `PkiRepairWindow`, `DialogService.PkiRepair.cs`, registration, the button and menu item, smoke
   test, UI tests, `docs/CERTYFIKATY.md` and `docs/en/CERTIFICATES.md` (matching headings), README rows in both
   languages, `docs/releases/NEXT.md` ("## Nowe: …" before "## Sternik Watchdog" and an English summary paragraph), and
   the "as built" chapter of this note.

## 10. As built

Built in three parts: Core (`Pki/Repair/`), Presentation (`Pki/Repair/`, `PkiSecurityReviewDocumentViewModel.Repair.cs`)
and App with documents (section 5; guides [CERTYFIKATY.md](../CERTYFIKATY.md) 5.6, [CERTIFICATES.md](../en/CERTIFICATES.md)
5.6; README, `docs/releases/NEXT.md`). Sections 1 to 7 describe what is there, with these limits:

* Tested against the fake directory only. The Windows UI tests and the smoke test are written and compile; they have not
  run yet. Section 7 lists what only a Windows domain with AD CS can confirm.
* The smoke test renders the repair window without a session, so the templates of its choices are loaded by the UI tests
  only.
* No warning when a repair takes away rights that the operator relies on (the planner does not know the operator's token);
  the rollback could then be refused by the domain controller.
* Every plan that changes something runs a full account pass, also for a settings-only repair (3.1); on a large domain
  this takes a while (progress and Stop).
* ESC15 findings are about version 1 templates, so its *approval* and *clear subject* offers are always shown as not
  available: only the enrollment rights can be removed.
