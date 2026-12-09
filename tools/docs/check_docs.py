#!/usr/bin/env python3
"""Consistency checks of the documentation (python3 standard library only).

  structure  every Polish document and its English twin have the same headings: same levels and the same
             numbering, in the same order (text in code blocks is ignored); a document without its twin is an error
  links      every relative link and #anchor in README*.md and docs/**/*.md resolves (GitHub anchor rules)
  resx       every *.pl.resx under src/ has the same keys as its neutral (English) file
  names      no file that git ls-files lists names the program or the service by a name they had up to 0.17.0, nor
             uses a Polish form the rename rejects – "Sterniku AD", a declined "Sternik Watchdog"
             (docs/dev/rename-sternik-ad.md, RN-D3, RN-U10) –, except where an entry of tools/docs/old-names.allow
             allows it (a rejected form only a text entry); an entry that allows nothing is an error too. In a
             Debian changelog (packaging/*/debian/changelog) a path entry allows the history only: the entries of
             1.0.0 and later name no earlier name (admng-watchdog: every entry of a version from 1.0.0 on, "@VERSION@"
             standing for VersionPrefix; another package, whose versions are not the program's: its "@VERSION@" entry)

Usage: check_docs.py [--root DIR] [structure] [links] [resx] [names]      (no check named = all of them)
Exit code 0 when everything is consistent, 1 otherwise. Run by `tools/release/release.sh check` and the CI job "checks".
"""
from __future__ import annotations

import argparse
import difflib
import fnmatch
import os
import re
import subprocess
import sys
import unicodedata
import xml.etree.ElementTree as ET
from pathlib import Path
from urllib.parse import unquote

# Polish file in docs/ -> English file in docs/en/. Names that are the same in both languages need no entry.
# Keep in step with the list at the top of CLAUDE.md.
DOC_NAMES = {
    "KOMPUTERY.md": "COMPUTERS.md",
    "DZIENNIKI-ZDARZEN.md": "EVENT-LOGS.md",
    "ZASADY-GRUPY.md": "GROUP-POLICY.md",
    "KORESPONDENCJA.md": "CORRESPONDENCE.md",
    "PILOTAZ.md": "PILOT.md",
    "CERTYFIKATY.md": "CERTIFICATES.md",
    "ZAKLADANIE-KONT.md": "CREATING-ACCOUNTS.md",
    "CELE.md": "GOALS.md",
    "KARTY.md": "CARDS.md",
    "USTAWIENIA.md": "SETTINGS.md",
}  # POWERSHELL.md is POWERSHELL.md in both folders, so it needs no entry
# Directories whose README.md must have a README.pl.md (a README.pl.md always needs its README.md).
BILINGUAL_README_DIRS = ["", "tools/testlab", "tools/testlab/watchdog"]
# Not checked for links: release notes (they link to tags that do not exist yet) and prototypes.
LINK_EXCLUDED = ("docs/releases/", "docs/dev/prototypes/")
PRUNED_DIRS = {".git", "bin", "obj", "node_modules", "artifacts", "TestResults", ".vs", ".idea"}

FENCE = re.compile(r"^\s*(```|~~~)")
ATX_HEADING = re.compile(r"^ {0,3}(#{1,6})[ \t]+(.*?)(?:[ \t]+#+)?[ \t]*$")
HTML_HEADING = re.compile(r"<h([1-6])\b[^>]*>(.*?)</h\1>", re.I)
# "7.", "2.14", "K7", "A8.", "U1c", "B)" – what a heading is numbered with; a lone letter counts only with "." or ")".
NUMBERING = re.compile(r"^(\d+(?:\.\d+)*|[A-Z]\d+[a-z]?(?:\.\d+)*|[A-Z](?=[.)]))[.):]?(?=\s|$)")
INLINE_CODE = re.compile(r"`[^`]*`")
MD_LINK = re.compile(r"\]\(\s*<?([^)\s>]+)>?(?:\s+[\"'][^)]*)?\)")
REF_DEFINITION = re.compile(r"^ {0,3}\[[^\]]+\]:\s*<?([^\s>]+)")
HTML_ATTRIBUTE = re.compile(r"\b(href|src|srcset)\s*=\s*\"([^\"]*)\"", re.I)
EXPLICIT_ANCHOR = re.compile(r"<[a-z][a-z0-9]*\b[^>]*?\b(?:id|name)\s*=\s*\"([^\"]+)\"", re.I)
URL_SCHEME = re.compile(r"^(?:[a-z][a-z0-9+.-]*:|//)", re.I)


class Report:
    def __init__(self, root: Path) -> None:
        self.root = root
        self.errors = 0
        self._annotate = os.environ.get("GITHUB_ACTIONS") == "true"

    def error(self, path: str, line: int, message: str) -> None:
        self.errors += 1
        where = f"{path}:{line}" if line else path
        print(f"  {where}: {message}")
        if self._annotate:
            position = f"file={path},line={line}" if line else f"file={path}"
            print(f"::error {position}::{message}")


def read_lines(path: Path) -> list[str]:
    return path.read_text(encoding="utf-8-sig").splitlines()


def prose_lines(path: Path):
    """Yields (line number, line) of everything outside fenced code blocks."""
    fence = None
    for number, line in enumerate(read_lines(path), 1):
        match = FENCE.match(line)
        if match:
            if fence is None:
                fence = match.group(1)
            elif fence == match.group(1):
                fence = None
            continue
        if fence is None:
            yield number, line


def headings(path: Path) -> list[tuple[int, int, str]]:
    """(line number, level, text as written) of every heading outside code blocks."""
    found = []
    for number, line in prose_lines(path):
        match = ATX_HEADING.match(line)
        if match:
            found.append((number, len(match.group(1)), match.group(2)))
            continue
        for html in HTML_HEADING.finditer(line):
            found.append((number, int(html.group(1)), html.group(2)))
    return found


def numbering(text: str) -> str:
    match = NUMBERING.match(plain_text(text))
    return match.group(1) if match else ""


def plain_text(heading: str) -> str:
    """The heading as GitHub renders it: no images, link targets, code ticks, emphasis marks or HTML tags."""
    text = re.sub(r"!\[[^\]]*\]\([^)]*\)", "", heading)
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", text)
    text = re.sub(r"<[^>]+>", "", text)
    text = text.replace("`", "")
    text = re.sub(r"(?<![\w*])(\*{1,3}|_{1,3})(?=\S)(.+?)(?<=\S)\1(?![\w*])", r"\2", text)
    return text.strip()


def slug(heading: str) -> str:
    """GitHub's anchor of a heading: lower case, punctuation and symbols (emoji) dropped, spaces to hyphens."""
    kept = []
    for char in plain_text(heading).lower():
        category = unicodedata.category(char)
        if char in "-_ " or category[0] in "LM" or category in ("Nd", "Nl", "Pc"):
            kept.append("-" if char == " " else char)
    return "".join(kept)


_anchor_cache: dict[Path, set[str]] = {}


def anchors(path: Path) -> set[str]:
    if path not in _anchor_cache:
        found: set[str] = set()
        for _, _, text in headings(path):
            base = candidate = slug(text)
            count = 0
            while candidate in found:  # duplicates are numbered: "name", "name-1", "name-2"
                count += 1
                candidate = f"{base}-{count}"
            found.add(candidate)
        for _, line in prose_lines(path):
            found.update(EXPLICIT_ANCHOR.findall(line))
        found.add("top")  # GitHub scrolls to the top of the page for #top
        _anchor_cache[path] = found
    return _anchor_cache[path]


def markdown_files(root: Path) -> list[Path]:
    found = []
    for directory, subdirectories, names in os.walk(root):
        subdirectories[:] = sorted(d for d in subdirectories if d not in PRUNED_DIRS)
        found.extend(Path(directory, name) for name in sorted(names) if name.endswith(".md"))
    return found


def relative(root: Path, path: Path) -> str:
    return path.relative_to(root).as_posix()


# ----------------------------------------------------------------------------------------------- structure


def document_pairs(root: Path, report: Report) -> list[tuple[Path, Path]]:
    """(Polish, English) pairs; reports every document whose twin is missing."""
    pairs = []

    def pair(polish: Path, english: Path) -> None:
        if polish.is_file() and english.is_file():
            pairs.append((polish, english))
        elif polish.is_file():
            report.error(relative(root, polish), 0, f"has no English twin {relative(root, english)}")
        elif english.is_file():
            report.error(relative(root, english), 0, f"has no Polish twin {relative(root, polish)}")

    readme_dirs = {root / d for d in BILINGUAL_README_DIRS}
    readme_dirs.update(p.parent for p in markdown_files(root) if p.name == "README.pl.md")
    for directory in sorted(readme_dirs):
        pair(directory / "README.pl.md", directory / "README.md")

    docs, english_docs = root / "docs", root / "docs" / "en"
    english_names = {v: k for k, v in DOC_NAMES.items()}
    for polish in sorted(docs.glob("*.md")):
        pair(polish, english_docs / DOC_NAMES.get(polish.name, polish.name))
    for english in sorted(english_docs.glob("*.md")):
        polish = docs / english_names.get(english.name, english.name)
        if not polish.is_file():
            pair(polish, english)

    def by_number(directory: Path) -> dict[str, Path]:
        return {p.name[:4]: p for p in sorted(directory.glob("[0-9][0-9][0-9][0-9]-*.md"))}

    polish_adrs, english_adrs = by_number(docs / "adr"), by_number(english_docs / "adr")
    for number in sorted(set(polish_adrs) | set(english_adrs)):
        pair(polish_adrs.get(number, docs / "adr" / f"{number}-*.md"),
             english_adrs.get(number, english_docs / "adr" / f"{number}-*.md"))
    return pairs


def check_structure(root: Path, report: Report) -> None:
    pairs = document_pairs(root, report)
    for polish, english in pairs:
        left, right = headings(polish), headings(english)
        left_keys = [(level, numbering(text)) for _, level, text in left]
        right_keys = [(level, numbering(text)) for _, level, text in right]
        if left_keys == right_keys:
            continue
        polish_name, english_name = relative(root, polish), relative(root, english)

        def show(items: list[tuple[int, int, str]]) -> str:
            return "; ".join(f"line {n} '{'#' * level} {text[:60]}'" for n, level, text in items[:3]) \
                + (f" (+{len(items) - 3} more)" if len(items) > 3 else "")

        matcher = difflib.SequenceMatcher(a=left_keys, b=right_keys, autojunk=False)
        for tag, i1, i2, j1, j2 in matcher.get_opcodes():
            if tag == "equal":
                continue
            line = left[i1][0] if i1 < len(left) else (left[-1][0] if left else 0)
            if tag == "delete":
                report.error(polish_name, line, f"headings without a counterpart in {english_name}: {show(left[i1:i2])}")
            elif tag == "insert":
                report.error(polish_name, line, f"headings only in {english_name}: {show(right[j1:j2])}")
            else:
                report.error(polish_name, line, f"headings differ in level or numbering: {show(left[i1:i2])} "
                                                f"<> {english_name}: {show(right[j1:j2])}")
    print(f"structure: {len(pairs)} document pairs compared")


# --------------------------------------------------------------------------------------------------- links


def link_targets(line: str):
    line = INLINE_CODE.sub("", line)
    yield from MD_LINK.findall(line)
    definition = REF_DEFINITION.match(line)
    if definition:
        yield definition.group(1)
    for attribute, value in HTML_ATTRIBUTE.findall(line):
        if attribute.lower() == "srcset":
            yield from (part.split()[0] for part in value.split(",") if part.split())
        else:
            yield value


def check_links(root: Path, report: Report) -> None:
    files = []
    for path in markdown_files(root):
        name = relative(root, path)
        in_scope = path.name.startswith("README") or name.startswith("docs/")
        if in_scope and not name.startswith(LINK_EXCLUDED):
            files.append(path)
    checked = 0
    for path in files:
        name = relative(root, path)
        for number, line in prose_lines(path):
            for target in link_targets(line):
                if not target or URL_SCHEME.match(target) or "{{" in target:
                    continue
                checked += 1
                file_part, _, fragment = target.partition("#")
                file_part = unquote(file_part.split("?", 1)[0])
                if not file_part:
                    destination = path
                elif file_part.startswith("/"):
                    destination = root / file_part.lstrip("/")
                else:
                    destination = Path(os.path.normpath(path.parent / file_part))
                if root != destination and root not in destination.parents:
                    report.error(name, number, f"link '{target}' points outside the repository")
                elif not destination.exists():
                    report.error(name, number, f"link '{target}': {relative(root, destination)} does not exist")
                elif fragment and destination.suffix == ".md" and unquote(fragment) not in anchors(destination):
                    report.error(name, number, f"link '{target}': no heading with the anchor "
                                               f"#{unquote(fragment)} in {relative(root, destination)}")
    print(f"links: {checked} relative links and anchors in {len(files)} files")


# ---------------------------------------------------------------------------------------------------- resx


def resx_keys(path: Path) -> set[str]:
    return {data.get("name", "") for data in ET.parse(path).getroot().iter("data")}


def check_resx(root: Path, report: Report) -> None:
    pairs = 0
    for directory, subdirectories, names in os.walk(root / "src"):
        subdirectories[:] = sorted(d for d in subdirectories if d not in PRUNED_DIRS)
        for name in sorted(names):
            if not name.endswith(".pl.resx"):
                continue
            polish = Path(directory, name)
            neutral = polish.with_name(name[: -len(".pl.resx")] + ".resx")
            if not neutral.is_file():
                report.error(relative(root, polish), 0, f"has no neutral file {neutral.name}")
                continue
            pairs += 1
            polish_keys, neutral_keys = resx_keys(polish), resx_keys(neutral)
            for missing, source in ((neutral_keys - polish_keys, polish), (polish_keys - neutral_keys, neutral)):
                if missing:
                    sample = ", ".join(sorted(missing)[:8]) + (" ..." if len(missing) > 8 else "")
                    report.error(relative(root, source), 0, f"{len(missing)} keys of the other language are missing: {sample}")
    print(f"resx: {pairs} resource pairs compared")


# --------------------------------------------------------------------------------------------------- names

# The names of the program and the service up to 0.17.0 as G1 of docs/dev/rename-sternik-ad.md (1.16) finds them, and
# the first one written in CamelCase inside an identifier (a test method's name, which CI reports show; RN-U11).
# Between the words: spaces, or a line break with an optional comment or quote marker (///, //, #, >, *, --), so a name
# split over two lines is found too.
NAME_GAP = r"(?:[ \t]|\n[ \t]*(?:///?|#|>|\*|--)?[ \t]*)+"
OLD_NAMES = re.compile(
    rf"AD{NAME_GAP}Manager\w*|AdMng{NAME_GAP}Watchdog|AD{NAME_GAP}Watchdog|ADManager\b|AdManager|\bAD_MNG\b")
# The Polish forms of the new names that RN-D3 rejects: the locative "Sterniku AD" ("w programie Sternik AD") and a
# declined "Sternik Watchdog" (the head noun carries the case). History may quote the old names, but no text should use
# these, so a path entry never allows them – only a text entry does (the places that state the rule).
REJECTED_FORMS = re.compile(rf"\bSterniku{NAME_GAP}AD\b|\bSternik(?:a|u|owi|iem){NAME_GAP}Watchdog\b")
ALLOW_FILE = "tools/docs/old-names.allow"
# Debian changelogs: a path entry allows the old names of their history only, since the entries of 1.0.0 and later name
# no earlier name (the owner's decision of 2026-12-08, under RN-D9 of the rename note) – release.sh writes the entry of
# admng-watchdog from --watchdog-note and runs this check before it commits. In admng-watchdog, whose versions are the
# program's, those are the entries of a version from 1.0.0 on, the entry "@VERSION@" standing for VersionPrefix (while
# that is 0.x, it is the entry of the last 0.x release); in another package, whose versions are not the program's
# (admng-openwec carries OpenWEC's), the entry "@VERSION@" – the package this tree builds – and not its older entries.
CHANGELOGS = "packaging/*/debian/changelog"
PROGRAM_CHANGELOG = "packaging/admng-watchdog/debian/changelog"
CHANGELOG_ENTRY = re.compile(r"^\S+ \(([^()\s]+)\)", re.M)
FIRST_VERSION_WITHOUT_OLD_NAMES = (1, 0, 0)


class AllowEntry:
    """A line of the allow file: a path glob ("!" in front takes files back out of the path entries before it), or a
    path glob with a text – an old name or a rejected form that lies inside an occurrence of the text is allowed. A path
    entry allows the old names only."""

    def __init__(self, line: int, source: str, glob: str, negated: bool, text: str | None) -> None:
        self.line, self.source, self.glob, self.negated, self.text = line, source, glob, negated, text
        # Every occurrence of the text, overlapping ones too; between its words the same gaps as in a name.
        self.pattern = None if text is None else re.compile(
            "(?=(" + NAME_GAP.join(re.escape(word) for word in text.split()) + "))")
        self.used = False

    def matches(self, path: str) -> bool:
        return fnmatch.fnmatchcase(path, self.glob)


def read_allow_file(root: Path, report: Report) -> list[AllowEntry]:
    path = root / ALLOW_FILE
    if not path.is_file():
        report.error(ALLOW_FILE, 0, "missing – the names check reads its entries "
                                    "(docs/dev/rename-sternik-ad.md, RN-U10)")
        return []
    entries = []
    for number, raw in enumerate(read_lines(path), 1):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        glob, bar, text = (part.strip() for part in line.partition("|"))
        negated = glob.startswith("!")
        if negated:
            glob = glob[1:].strip()
        if not glob or (bar and not text) or (negated and bar):
            report.error(ALLOW_FILE, number,
                         f"not an entry ('<path glob>', '!<path glob>' or '<path glob> | <text>'): {line}")
        elif bar and not any(names.search(" ".join(text.split())) for names in (OLD_NAMES, REJECTED_FORMS)):
            report.error(ALLOW_FILE, number, f"the text holds no old name, so it allows none: {line}")
        else:
            entries.append(AllowEntry(number, line, glob, negated, text if bar else None))
    return entries


def listed_files(root: Path, report: Report) -> list[str] | None:
    """The files `git ls-files` lists under the root, relative to it."""
    try:
        result = subprocess.run(["git", "-C", str(root), "ls-files", "-z"], capture_output=True, check=True)
    except (OSError, subprocess.CalledProcessError) as error:
        detail = error.stderr.decode("utf-8", "replace").strip() \
            if isinstance(error, subprocess.CalledProcessError) else error
        report.error(ALLOW_FILE, 0, f"the names check needs git ls-files in {root}: {detail}")
        return None
    return sorted({name for name in result.stdout.decode("utf-8").split("\0") if name})


def version_prefix(root: Path) -> tuple[int, ...] | None:
    """VersionPrefix of Directory.Build.props as numbers, or None when it cannot be read (check_release says why)."""
    try:
        props = (root / "Directory.Build.props").read_text(encoding="utf-8-sig")
    except OSError:
        return None
    found = re.findall(r"<VersionPrefix>(\d+)\.(\d+)\.(\d+)</VersionPrefix>", props)
    return tuple(int(part) for part in found[0]) if len(found) == 1 else None


def current_changelog_entries(name: str, content: str, prefix: tuple[int, ...] | None) -> list[tuple[int, int, str]]:
    """The entries of a Debian changelog that name no earlier name, as (start, end, version) – see CHANGELOGS. An
    unreadable VersionPrefix counts the entry "@VERSION@" of admng-watchdog as current, so the check stays strict."""
    if not fnmatch.fnmatchcase(name, CHANGELOGS):
        return []
    heads = list(CHANGELOG_ENTRY.finditer(content))
    entries = []
    for index, head in enumerate(heads):
        version = head.group(1)
        if name != PROGRAM_CHANGELOG:
            current = version == "@VERSION@"
        elif version == "@VERSION@":
            current = prefix is None or prefix >= FIRST_VERSION_WITHOUT_OLD_NAMES
        else:
            released = re.match(r"(\d+)\.(\d+)\.(\d+)-", version)
            current = released is not None \
                and tuple(int(part) for part in released.groups()) >= FIRST_VERSION_WITHOUT_OLD_NAMES
        if current:
            end = heads[index + 1].start() if index + 1 < len(heads) else len(content)
            entries.append((head.start(), end, version))
    return entries


def old_name_problem(found: str) -> str:
    name = re.sub(NAME_GAP, " ", found)
    split = " (split over a line break)" if "\n" in found else ""
    if name.startswith("Sterniku"):
        return f'"{name}"{split}: write "w programie Sternik AD" (RN-D3 of docs/dev/rename-sternik-ad.md)'
    if name.startswith("Sternik"):
        return (f'"{name}"{split}: "Sternik Watchdog" is not declined, the head noun carries the case – usługa, '
                f"usługi, w usłudze Sternik Watchdog (RN-D3 of docs/dev/rename-sternik-ad.md)")
    if name == "AdManager":
        return ('old name "AdManager" in an identifier: name what is meant (e.g. TheDesktop) or write SternikAD '
                "(ADR-0011)")
    return (f'old name "{name}"{split}: write Sternik AD or Sternik Watchdog (ADR-0011), or allow the place in '
            f"{ALLOW_FILE}")


def changelog_problem(found: str, version: str) -> str:
    split = " (split over a line break)" if "\n" in found else ""
    return (f'old name "{re.sub(NAME_GAP, " ", found)}"{split} in the changelog entry {version}: the entries of 1.0.0 '
            "and later name no earlier name, only the older ones are history (the owner's decision of 2026-12-08, "
            "RN-D9 of docs/dev/rename-sternik-ad.md) – write Sternik AD or Sternik Watchdog")


def names_in(content: str) -> list[tuple[re.Match[str], bool]]:
    """Every old name and every rejected form in the text, in order; True marks a rejected form."""
    found = [(match, False) for match in OLD_NAMES.finditer(content)]
    found += [(match, True) for match in REJECTED_FORMS.finditer(content)]
    return sorted(found, key=lambda item: item[0].start())


def check_names(root: Path, report: Report) -> None:
    entries = read_allow_file(root, report)
    files = listed_files(root, report)
    if files is None:
        return
    path_entries = [entry for entry in entries if entry.text is None]
    text_entries = [entry for entry in entries if entry.text is not None]
    prefix = version_prefix(root)
    read = found = allowed = 0
    for name in files:
        if name == ALLOW_FILE:
            continue
        # The last path entry that matches the file decides; a "!" entry is used when it takes a file back out.
        deciding = None
        for entry in path_entries:
            if entry.matches(name):
                if entry.negated and deciding is not None and not deciding.negated:
                    entry.used = True
                deciding = entry
        try:
            content = (root / name).read_bytes().decode("utf-8")
        except (OSError, UnicodeDecodeError):
            continue  # deleted in the working tree, or not text
        read += 1
        content = content.replace("\r\n", "\n")
        occurrences: dict[AllowEntry, list[tuple[int, int]]] = {}
        current = current_changelog_entries(name, content, prefix)
        for match, rejected in names_in(content):
            found += 1
            entry_version = next((version for start, end, version in current if start <= match.start() < end), None)
            if not rejected and entry_version is None and deciding is not None and not deciding.negated:
                deciding.used = True
                allowed += 1
                continue
            covering = []
            for entry in text_entries:
                if not entry.matches(name):
                    continue
                if entry not in occurrences:
                    occurrences[entry] = [(m.start(), m.end(1)) for m in entry.pattern.finditer(content)]
                if any(start <= match.start() and match.end() <= end for start, end in occurrences[entry]):
                    covering.append(entry)
            for entry in covering:
                entry.used = True
            if covering:
                allowed += 1
            elif entry_version is not None and not rejected:
                report.error(name, content.count("\n", 0, match.start()) + 1,
                             changelog_problem(match.group(0), entry_version))
            else:
                report.error(name, content.count("\n", 0, match.start()) + 1, old_name_problem(match.group(0)))
    for entry in entries:
        if entry.used:
            continue
        if entry.text is not None:
            problem = ("allows nothing (or only old names a path entry allows) – delete it with the text it "
                       "allowed")
        elif entry.negated:
            problem = "takes no listed file out of a path entry before it – delete it"
        else:
            problem = "matches no listed file with an old name – delete it"
        report.error(ALLOW_FILE, entry.line, f"stale entry, {problem}: {entry.source}")
    print(f"names: {read} files read, {found} old names and rejected forms, {allowed} of them allowed by the "
          f"{len(entries)} entries of {ALLOW_FILE}")


CHECKS = {"structure": check_structure, "links": check_links, "resx": check_resx, "names": check_names}


def main() -> int:
    parser = argparse.ArgumentParser(description="Documentation consistency checks of AD_MNG.")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2], help="repository root")
    parser.add_argument("checks", nargs="*", choices=[*CHECKS, []], help="checks to run (default: all)")
    arguments = parser.parse_args()
    root = arguments.root.resolve()
    report = Report(root)
    for name in arguments.checks or CHECKS:
        CHECKS[name](root, report)
    if report.errors:
        print(f"check_docs: {report.errors} problem(s)")
        return 1
    print("check_docs: OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
