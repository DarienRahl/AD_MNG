# Phase 5, first stage: helpdesk reads (history, LAPS, BitLocker, password policy)

Design note. Written before the build. An "as built" part is added when the stage is done.
It covers part of roadmap phase 5 (`README.md`, "Phase 5 – Helpdesk+ and security").
The rules of [`CLAUDE.md`](../../CLAUDE.md) apply.

## 1. Scope

The stage builds Core readers and Presentation view models. Nothing is visible in the program yet.
The App views come later, after the Certificates window is merged.

It does:

- **History** of one object: when and on which DC each attribute and linked value (group member, manager) changed.
- **LAPS**: status and expiry of a computer's password (Windows LAPS and legacy Microsoft LAPS), the password on demand, *Expire now*.
- **BitLocker**: recovery keys of a computer, and a search by key ID over the domain.
- **Password policy**: the resultant policy of a user, and the list of fine-grained policies.

It only reads. The one write is *Expire now*, through the change plan (rule 5).

It defers:

- App views, menus, commands, palette entries, tree nodes, window registrations.
- Decryption of encrypted Windows LAPS passwords. The stage defines the seam `ILapsPasswordDecryptor`, and the App fills it later.
- LAPS password history, DSRM passwords of DCs, TPM owner information.
- Group history of a user (it lives on the groups). The History tab shows the object's own metadata only.
- Replication metadata on a DC without the XML attributes (Samba). The Watchdog has a binary decoder
  (`ReplicationMetadataDecoder`, `AttrTypResolver`). Moving it to Core is a later step.
- The rest of phase 5: credentials, ACL fields, Security tab, lockouts on all DCs.

## 2. Data read

All reads use the window's session, so one DC (rule 4). Everything stays in memory while it is shown. Nothing goes to disk.
Every filter comes from `LdapFilter` and every DN from `DistinguishedName` (rule 3).

### History

| Read | How |
|---|---|
| `msDS-ReplAttributeMetaData` | base read of the object, attribute named explicitly (it is not part of `*`) |
| `msDS-ReplValueMetaData` | `GetAllValuesAsync` (ranged retrieval, streamed), one XML document per linked value |
| Originating DC | the DSA DN in the metadata gives server name and site, no read |
| A DC without a DSA DN | one search below `CN=Sites` of the configuration: `(objectClass=nTDSDSA)` and the `invocationId` values |

A removed linked value has a deletion time (1601-01-01 means it still exists). `pbData` is never decoded or kept.
A linked value of a deleted object, and the server name of a removed DC, are shown with the name they had (without
the `DEL:` mangling); the linked object is said to be deleted.
Windows writes the XML without escaping `&`, and a DN writes `<` as `\<`: both are repaired before parsing.
Active Directory keeps **no old values and no author** in this metadata, only time, version and DC. The view says so.
Reading stops at 10 000 linked values and says so.
A DC that returns no metadata gives a clear "not available" state, not an empty history. Metadata that comes back
but cannot be read is not that state: the values are counted and said to be unreadable.

### LAPS

| When | Attributes (base read of the computer) |
|---|---|
| The tab opens | `msLAPS-PasswordExpirationTime`, `ms-Mcs-AdmPwdExpirationTime`; which LAPS attributes the schema has (`session.Schema`) |
| *Show* or *Copy* only | `msLAPS-EncryptedPassword`, `msLAPS-Password`, `ms-Mcs-AdmPwd` |

- `msLAPS-Password` is JSON: `n` (account), `t` (update time, hex FILETIME), `p` (password).
- `msLAPS-EncryptedPassword` is binary: time high (4 bytes), time low (4), length (4), flags (4), then a DPAPI-NG blob.
  The decrypted text is the same JSON in UTF-16LE. The pilot must confirm this layout.
- With both Windows LAPS values present, the newer update time wins. A legacy password is shown as a separate entry.
- Outcomes: *password*, *encrypted* (said clearly, with the update time and no password), *not readable* (an expiry
  exists but no password comes back), *not stored*, *unknown format* (a value came back that the program cannot
  parse, so a wrong assumption about the layout is not shown as a missing right). A DC does not say "access denied"
  for a confidential attribute, so the text for *not stored* also names missing permission.
- With a decryptor, an account that cannot decrypt gives *encrypted* with "decryption failed"; the decryptor returns
  null (or throws a `CryptographicException`).

*Expire now* writes the current time (FILETIME) to each expiry attribute the computer has and the effective
permissions say this account may write, as a `SetValuesOperation` through `IChangeCoordinator.ApplyAsync`, after a
confirmation. The plan writes it as delete-old and add-new, so a computer that changed the expiry in between makes the
step fail instead of being overwritten. A LAPS whose expiry may not be written (a stale legacy value after a
migration, say) is left out, and the page and the confirmation name it. It is off when none may be written. The
computer changes the password at its next policy processing (about an hour). The view says so.

### BitLocker

| Read | Filter and attributes |
|---|---|
| Keys of a computer | one-level search under its DN, `(objectClass=msFVE-RecoveryInformation)`: `msFVE-RecoveryGuid`, `msFVE-VolumeGuid`, `whenCreated` |
| One password, on *Show* or *Copy* | base read of that object: `msFVE-RecoveryPassword` |
| Search, 8 hex characters | subtree from the domain: class and `name` contains `{xxxxxxxx-` |
| Search, full key ID | subtree from the domain: class and `msFVE-RecoveryGuid` equals the GUID |

The search is paged and stops at 100 results. The computer is the parent of each result.
`msFVE-KeyPackage` is never requested. A missing password means this account may not read it.

### Password policy

- Only users and inetOrgPerson. Fine-grained policies do not apply to computers.
- Base read of `msDS-ResultantPSO`. When set, base read of that `msDS-PasswordSettings` object.
  Without a readable PSO the result is **unknown**. The domain policy is never shown as effective then
  (the rule of the lockout source, `LockoutDocumentViewModel`).
- When not set, the domain head: `minPwdLength`, `pwdHistoryLength`, `pwdProperties`, `minPwdAge`, `maxPwdAge`,
  `lockoutThreshold`, `lockOutObservationWindow`, `lockoutDuration`.
- List: one-level search under `CN=Password Settings Container,CN=System,<domain>`, `(objectClass=msDS-PasswordSettings)`,
  with precedence, the settings and `msDS-PSOAppliesTo` (DNs, shown by name). By default only Domain Admins read it.

## 3. Core types (contracts)

Readers take `IDirectoryReader`, so they cannot write.

- `AdMng.Core/ActiveDirectory/AttributeReplicationMetadata` (extend, do not copy): `ParseAll`, and the invocation ID on
  `AttributeReplicationEntry` as an optional property (the lockout source keeps working).
- `AdMng.Core/Helpdesk/`:
  - History: `LinkValueReplicationMetadata`, `LinkValueReplicationEntry`, `ReplicationHistoryReader`
    (`ObjectReplicationHistory` with `IsAvailable`, the truncation flag and `DcOf`), `OriginatingDc`,
    `OriginatingDcResolver`. The XML reading of both metadata parsers is one internal helper.
  - LAPS: `LapsReader`, `LapsStatus`, `LapsReadResult` (one `LapsEntry` with a `LapsOutcome` per LAPS in the schema),
    `LapsSecret`, `LapsPasswordJson`, `LapsEncryptedBlob`, `ILapsPasswordDecryptor` (protected bytes in,
    `SensitiveBuffer` out), `LapsExpiry` (the attributes and operations of *Expire now*).
  - BitLocker: `BitLockerReader`, `BitLockerRecoveryKey` (no password), `BitLockerKeyId` (parses the operator's input).
  - Policy: `PasswordPolicy`, `ResultantPasswordPolicy` (domain, PSO, or unknown), `FineGrainedPasswordPolicy`,
    `PasswordPolicyReader`.

## 4. Presentation view models

In `AdMng.Presentation/Helpdesk/`. Pages are `PropertyPageViewModel`s (loaded in `ActivateAsync`, with `PageStatus`).

| Type | Kind |
|---|---|
| `ObjectHistoryPageViewModel` | page, any object |
| `LapsPageViewModel` | page, computer |
| `BitLockerPageViewModel` | page, computer |
| `PasswordPolicyPageViewModel` | page, user |
| `BitLockerSearchViewModel` | window view model (search by key ID) |
| `PasswordPoliciesViewModel` | window view model (domain policy and fine-grained policies) |
| `SecretValueViewModel` | one secret: masked, *Show*, *Copy*, cleared |

The pages are **not** added to `PropertyPageFactory`: the App has no template for them and would show an empty tab.
The window view models are not registered or opened. The App step does both. The pages' `ReadAttributes` hold no secret
attribute, so the sheet's main read never fetches one.

As built:

- `PropertyPageViewModel` has two hooks. The sheet calls `EndSession` on every page when its session ends, and
  `DropSecrets` when it reads the object again (also when that read fails or is stopped), when the object is deleted and
  when it replaces its pages. The LAPS and BitLocker pages drop their secrets in both and turn their commands off in the
  first.
- The four pages share `HelpdeskPageViewModel`: they read only while their session is the current one, and *Refresh* is
  off once it ended. *Expire now* checks this again after the confirmation, because the change coordinator writes in the
  current session.
- A secret is not read while its page is being read again: the read's operation would replace the page's own.
- *Copy* of a value that is not shown reads it for the copy and does not keep it.

## 5. Secrets and privacy

- LAPS passwords and BitLocker recovery passwords are secrets (`SecretAttributes` already lists the attributes).
- They are read only when the operator asks. They are masked until *Show*.
- *Copy* goes through `ClipboardCopy.Secret` (`IClipboardService.SetSecret`: no clipboard history, cleared after 60 s).
- They are dropped on refresh (of the page or of the whole sheet, also a refresh that fails), when the object is deleted,
  when the sheet or window closes and when the session ends.
- They never reach logs, the status line, toasts, the session log, exports, problem reports or `ToString()`.
- The decryptor's buffer is zeroed after parsing. A managed `string` cannot be zeroed, as for password resets today.
- History rows are directory data: memory only.
- The stage adds no network path. Without a decryptor nothing leaves the window's session.
- The attribute editor is unchanged. It already shows the clear-text LAPS password to those who may read it
  (P1 decision 7).

## 6. Tests

- Core: parsers with made-up XML, JSON and blob fixtures (Polish names, `&` in a DN, removed values, broken input),
  LAPS outcomes, key ID input, filters, unreadable PSO, `FakeDirectorySession`.
- Presentation: no secret attribute is read before *Show*, masking, `SetSecret` only, `ToString` without values,
  *Expire now* through the change plan writes only expiry attributes, permission off.
- Test data uses `contoso.test` and the sample Polish names.

The Samba lab has no `msDS-ReplAttributeMetaData` XML and no LAPS schema. The lab is not used in this stage.
Only a real Windows domain can confirm:

- the XML of both metadata attributes and ranged retrieval of `msDS-ReplValueMetaData`,
- the LAPS JSON and encrypted blob, and what a helpdesk account gets back without the right,
- that *Expire now* makes the computer change its password,
- the BitLocker object names, the search speed and delegation of the recovery password,
- who can read PSOs and `msDS-ResultantPSO`. If a DC gives an account that may not read PSOs no
  `msDS-ResultantPSO` at all, the program cannot tell and shows the domain policy: the pilot must check this.

## 7. Decisions for the owner

1. **Decrypting Windows LAPS later.** DPAPI-NG calls a domain controller itself (maybe not the window's one) and works
   with the Windows logon of the operator, not the window's alternative credentials. Allow it as one more network path
   next to those of rule 4, or keep showing "encrypted"?
2. **Session log for secret reads.** Should *Show* or *Copy* of a LAPS password or recovery key leave an entry (computer,
   no value)? The first stage records nothing, like other reads.

## 8. Work split

1. **Core**, with tests: section 3, the fake schema and fake directory additions the tests need
   (`tests/AdMng.Testing`: LAPS attributes, linked value metadata).
2. **Presentation**, with tests: section 4, the strings (`en` and `pl`, one block marked
   `Roadmap phase 5 – history, LAPS, BitLocker, password policy`), the localization keys, and the paragraph in
   `docs/releases/NEXT.md` only if something becomes visible (nothing does in this stage).

## 9. App views, as built

- `PropertyPageFactory` adds the pages: *History* to every kind (before the Attribute Editor, after *Object*), *LAPS* and
  *BitLocker* to computers, *Password policy* to users and `inetOrgPerson`. A page reads only when its tab is first shown;
  the sheet's main read gets no new attribute from them. A computer of a domain without LAPS still has the tab, which says
  that the schema has none.
- Views: templates for the four pages in `PropertiesWindow.xaml`; `AdMng.App/Helpdesk/` holds `SecretValueView` (masked
  value, *Show*/*Hide* and *Copy password*; a text block, so that it cannot be selected and copied past the protected
  clipboard), `BitLockerKeyView`, `PolicySettingsView`, `BitLockerSearchWindow` and `PasswordPoliciesWindow`.
- Commands: `tools.bitlockerSearch` and `tools.passwordPolicies` (category Tools, no shortcut, enabled when connected) in
  the *Tools* menu, the command palette and the context menu of the domain node; `IDialogService` and `ToolWindows` open
  one window of each per connection window. No command opens a page of the sheet.
- LAPS encrypted values stay "encrypted": no `ILapsPasswordDecryptor` is registered (decision 1 of section 7 is open).
- Tests: `HelpdeskEntryPointTests` (pages per object kind, commands, factory), `HelpdeskUiTests` (Windows; the pages over
  the fake directory, masking until *Show*, the two windows, no binding errors), the smoke test renders both windows
  disconnected. The views have not been seen on a screen yet.
