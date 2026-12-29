# Releasing Sternik AD

A release is one command and one push. `tools/release/release.sh` writes the commit, the workflow
`.github/workflows/release.yml` builds, tests and packages it, and only then creates the tag and the GitHub release.
The script needs git, sed, awk and python3, runs from any directory and refuses a working tree that is not clean.

## The short path

```bash
tools/release/release.sh status            # version, state of the draft, what the next push would release
tools/release/release.sh 0.16.0 --dry-run  # the diff and the result of the checks; changes nothing
tools/release/release.sh 0.16.0            # one commit "Release 0.16.0"
git push
```

The commit contains everything the manual release had in two commits:

- the version in its four places – `VersionPrefix` in `Directory.Build.props`, the version badge and the sentence
  "(X.Y.Z is a preview release)" / "(X.Y.Z jest wersją zapoznawczą)" in `README.md` and `README.pl.md`, and
  `packaging/admng-watchdog/debian/changelog` (the entry `@VERSION@` becomes `<previous>-1`, a new `@VERSION@` entry
  dated now goes on top). The Watchdog entry says "No change in how the service works…" unless you pass
  `--watchdog-note "<text>"` (repeat it for more lines);
- `docs/releases/vX.Y.Z.md` made from the draft `docs/releases/NEXT.md`, and a fresh `NEXT.md`.

The notes have no marker: the workflow releases the pushed commit itself. Commit trailers come from the environment
variable `ADMNG_COMMIT_TRAILERS` (one per line); without it there are none.

When views changed, refresh the README pictures in the two-step path; refreshed before `release.sh`, they show the
previous version number.

## The two-step path

Use it when a green CI run (integration tests against the Samba lab, the Debian packages) is wanted before anything is
released – the release workflow itself runs the Windows build with unit and UI tests and builds the packages, but not
the lab jobs.

```bash
tools/release/release.sh prepare 0.16.0    # commit "Prepare 0.16.0"; the notes stay in NEXT.md
git push                                   # wait for CI
tools/release/release.sh publish           # commit "Release notes 0.16.0" with the marker of the Prepare commit
git push
```

`publish` finds the commit "Prepare X.Y.Z" in the history and writes it into the first line of the notes
(`<!-- release-commit: <sha> -->`). If CI needed a fix after the Prepare commit, release the fixed commit with
`release.sh publish --commit <rev>`.

If views changed since the README pictures were last rendered (compare
`git log -1 --format=%cs -- docs/assets/screenshots` with
`git log --oneline --since=<that date> -- 'src/AdMng.App/*.xaml'`), wait after the Prepare push until its CI run has
finished – a manual run on the same branch cancels a running push run – then run *Actions → CI → Run workflow* on the
branch with *Also commit the README pictures* ticked, and wait for its commit (and pull it) before `publish`.
`VersionPrefix` is the new version by then, so the status bar in the pictures shows the number the badge names. That
run commits the pictures whenever the build succeeded, even after a red UI test, so check its Windows job before you
keep them. The picture commit comes after the Prepare commit, so a plain `publish` releases the Prepare commit, says
that one commit after it will not be in the release, and the tag's README keeps the old pictures (the branch has the
new ones). To put them into the tag, release the picture commit, which changes only the pictures:
`release.sh publish --commit <picture commit>`. For a release mostly about the look, put `<!-- screenshots -->` into
`NEXT.md` so the release carries the full set.

## The draft: docs/releases/NEXT.md

`NEXT.md` is always there and is the draft of the next release notes (Polish, with an English summary; its name does
not match the workflow trigger `v*.md`). **Every user-visible change adds its paragraph to it in the same commit** –
under `## Nowe: <feature>`, `## Inne zmiany`, `## Sternik Watchdog`, `## Znane ograniczenia` – and removes the
`<!-- TODO: ... -->` comment it replaces. At release time `release.sh` fills `{{VERSION}}`, `{{PREVIOUS}}` and
`{{DOWNLOADS}}` (the download table and the checksum paragraph, with the OpenWEC version from
`tools/packaging/build-openwec-deb.sh`) and refuses to release while a TODO comment or an empty section is left.
The template is `tools/release/NEXT.template.md`; `python3 tools/release/notes.py reset` restores the draft from it.
A required section renamed in the draft is renamed in the template in the same commit: `release.sh` starts the next
draft from the template in the release commit, and `release.sh check` holds both to the sections of
`tools/release/notes.py` (`REQUIRED_SECTIONS`). The first line under `## Sternik Watchdog` tells the download table
whether the package changed (`- Bez zmian w działaniu…` or a description of the changes).

## What the workflow does

`plan` decides what to release – from pushed notes `docs/releases/v*.md` (the commit named by the marker, or the pushed
commit), from a pushed tag, or from a manual start – and fails early without the secret `RELEASE_TOKEN`. `build`
(Windows: build, unit and PowerShell engine tests, single-file publish, smoke test, the layout of the PowerShell engine,
the zip and the smoke test of the unpacked zip), `ui-tests` (the WPF UI tests in two shards on two runners,
`tools/ci/run-ui-tests.ps1`), `openwec-package` and `linux-package` (the three `.deb` files, no PowerShell engine in
`admng-watchdog`, install tests on Debian 12 and 13, lintian) all work on that one commit. `release` runs last: it uploads
the files with `SHA256SUMS.txt` to a draft and publishes it, which creates the tag. A failed build therefore leaves
no tag and no release behind. The release is titled "Sternik AD X.Y.Z" when it is created, and only then: a retried
run, notes corrected later and a run for an older version change the description and the files, never the title, so
the releases published under the earlier name keep it ([ADR-0011](../en/adr/0011-product-name-sternik-ad.md)).

## Retrying and starting by hand

*Actions → Release → Run workflow*, choose the branch and type the version, or:

```bash
gh workflow run release.yml --ref <branch> -f version=0.16.0
```

This releases `docs/releases/v<version>.md` as it is on that branch – the commit of its marker or, without a marker,
the head of the branch – without touching the notes. Use it after a failed run (push the fix first when one was
needed; notes without a marker then release the fixed head). For a version whose release is already published it only
updates the description, not the title. The *Run workflow* button appears once this version of the workflow is on the
default branch; `gh workflow run` works before that.

## Afterwards

- the release page: titled "Sternik AD X.Y.Z", the tag on the intended commit, six files (`AdMng-X.Y.Z-win-x64.zip`,
  three `.deb`, the OpenWEC source tarball, `SHA256SUMS.txt`) – plus, in a major release X.0.0 (1.0.0 is the first) or
  when the notes contain `<!-- screenshots -->`, one `AdMng-X.Y.Z-<NN-name>.png` for each picture the `ScreenshotTests*`
  classes render (45 today; the README pair shows 15 of them), also listed in `SHA256SUMS.txt` –, marked as pre-release
  for `0.x`;
- `sha256sum --ignore-missing -c SHA256SUMS.txt` on the downloaded files;
- `git fetch --tags`, then `tools/release/release.sh status` shows the new tag;
- after 1.0.0 only: delete the entry `docs/releases/NEXT.md` of `tools/docs/old-names.allow` in the next commit (the
  notes of the release that carries the rename quote the subject prefix and the account name an installation stored;
  the check cannot tell that the entry is stale, because the repository address in the new draft keeps it in use –
  `docs/dev/rename-sternik-ad.md`, RN-U10).

## Checks

`tools/release/release.sh check` runs `tools/release/check_release.py`, `tools/docs/check_docs.py` and
`tools/packaging/check_msix.py` (python3 standard library only); `release.sh` runs them before every commit it makes
and the CI job `checks` on every push:

- the version agrees in all its places and the changelog starts with `@VERSION@`;
- release notes have valid names, a well-formed marker on the first line, no `{{PLACEHOLDER}}` or TODO left, and none
  is newer than `VersionPrefix`; `NEXT.md` and its template `tools/release/NEXT.template.md` exist with their
  sections;
- every Polish document and its English twin (both READMEs, `docs/` and `docs/en/`, the ADRs, the test lab READMEs)
  have the same headings – levels and numbering, in order; a document without its twin is an error. The file name map
  is `DOC_NAMES` in `check_docs.py` (keep it in step with the list at the top of `CLAUDE.md`);
- every relative link and `#anchor` in `README*.md` and `docs/**/*.md` resolves (GitHub anchor rules;
  `docs/releases` and `docs/dev/prototypes` are skipped);
- every `*.pl.resx` has the keys of its neutral file (the unit tests check this too; here it fails in seconds);
- no file that `git ls-files` lists names the program or the service by a name they had up to 0.17.0, or uses a
  Polish form the rename rejects (the locative of *Sternik AD* – write *w programie Sternik AD* –, a declined *Sternik
  Watchdog*), except where an entry of `tools/docs/old-names.allow` allows it – a rejected form only a text entry,
  never a whole file; an entry that allows nothing fails too, so the list shrinks with the text it allowed
  (`docs/dev/rename-sternik-ad.md`, RN-D3, RN-U10); in the Debian changelogs the allow file's entry covers the history
  only – the entries of 1.0.0 and later name no earlier name (in `admng-watchdog` every entry of a version from 1.0.0
  on, `@VERSION@` standing for `VersionPrefix`; in `admng-openwec`, whose versions are OpenWEC's, its `@VERSION@`
  entry), so `release.sh` refuses a `--watchdog-note` that names one;
- the pictures of the Microsoft Store package are all there – each picture of the list `ASSETS` in
  `check_msix.py` lies in `packaging/msix/Assets` or `packaging/msix/listing` as a well-formed 8-bit RGBA PNG of its
  pixel size, each one in `Assets` smaller than 204,800 bytes (the certification kit's limit), and no other file lies
  in `Assets` and no other picture in `listing` (`docs/dev/microsoft-store.md`, D6);
- the rest of the Store package's sources hold together: the manifest template `packaging/msix/AppxManifest.xml` has
  exactly its five placeholders, each in its place (the identity in `Identity`, the names in `Properties` and
  `VisualElements`), the architecture x64 alone, the one application `AdMng.exe` started as a full-trust program with
  its pictures and the alias `AdMng.exe` as its only extension and only alias (one `desktop:ExecutionAlias`, no alias
  of another namespace beside it), the device family `Windows.Desktop` from `10.0.19041.0` (with a `MaxVersionTested`
  from there on, each part at most 65535) as its only dependency, the languages `en-us` and `pl-pl`, names only
  pictures of the list and every one of them, declares `runFullTrust` alone, and nothing else – no package-level
  extension (firewall rules, a COM server), no other element of `Package`, no package dependency, nothing in
  `Properties` beside the names and the logo (no virtualization element); `packaging/msix/identity.json` is all `null`
  or all set, with an identity name the schema allows (3 to 50 letters, digits, periods and dashes, not a device name,
  not beginning with one and a period or with `xn--`, not ending with a period, without `.xn--`) and the package
  family name its identity gives; `VersionPrefix` gives a package version X.Y.Z.0 (the check says whether the Store
  takes it – not with a first part 0) and is none of the validation candidates' versions, 1.0.65526 to 1.0.65535,
  which no release takes (`build-msix.ps1 -ValidationCandidate`, D30). `check_msix.py --self-test` runs first: the
  repository has no Python test runner, so the check tests itself.

## Troubleshooting

- **"The repository secret RELEASE_TOKEN is not available"** – the plan job stops before the Windows build. Add a
  fine-grained token for this repository (Contents and Workflows: read and write) under *Settings → Secrets and
  variables → Actions → Repository secrets*, then start the release by hand.
- **"Tag vX.Y.Z already exists on …, not on …"** – the version is released. Notes of a one-step release have no marker,
  so a later change of them points at a new commit: add `<!-- release-commit: <sha of the tag> -->` as their first line
  and push; the workflow then only updates the description. A release that is really wrong gets a new patch version.
- **The draft release exists but the tag was not created** – the summary of the run says so: publish the draft on
  GitHub (*Releases → vX.Y.Z → Edit → Publish release*) or start the workflow by hand.
- **The `checks` job is red** – run `tools/release/release.sh check` locally; every line names the file and line. A
  pair of documents drifted apart, a link or anchor broke, or a version was changed in one place only. A Store
  picture that is missing or has another size, or a file in `packaging/msix/Assets` that is not in the list: render
  them again with `tools/icon/build-msix-assets.sh` (Node with Playwright, Python with Pillow; it also deletes what the
  list does not name) and commit the result. A problem of `identity.json`: copy the six values again from Partner
  Center (*Product management → Product identity*); the check names the one that does not fit.
- **`release.sh` stopped half-way** – it restores the files it touched; fix what it reported and run it again.

## What stays manual on purpose

- writing the notes: what is new, the known limitations, the English summary;
- `git push` – the script never pushes;
- the wording of the Watchdog changelog entry when the service changed (`--watchdog-note`), and the sections
  "Sternik Watchdog" and "Aktualizacja z" of the notes in that case;
- pre-releases with a suffix (`1.0.0-rc.1`) and the first stable release (the preview-release sentence leaves the
  READMEs): edit the files by hand, the workflow accepts such tags as before. For 1.0.0: delete " (0.17.0 is a preview
  release)" from the heading of the README's paragraph *Before the service leaves preview* and " (0.17.0 jest wersją
  zapoznawczą)" from README.pl.md's *Zanim usługa przestanie być wersją zapoznawczą*, commit that, and run
  `release.sh prepare 1.0.0` (or `release.sh 1.0.0`) on top of it – that commit alone fails `release.sh check`, which
  wants the sentence while `VersionPrefix` is 0.x, so push it only together with the release's commit;
- starting the README pictures job (`readme-screenshots`, see [The two-step path](#the-two-step-path)) and publishing
  a draft the workflow could not publish.
