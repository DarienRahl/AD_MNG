#!/usr/bin/env python3
"""Checks of the sources of the Microsoft Store package (python3 standard library only; docs/dev/microsoft-store.md).

  assets  the pictures of packaging/msix: every picture of ASSETS below lies there as a well-formed 8-bit RGBA PNG of
          its pixel size – in Assets/ the logos the package's manifest names, in listing/ the art of the Store listing
          that is uploaded in Partner Center –, no other file lies in Assets/ (the package takes the whole folder) and
          no other picture in listing/

Usage: check_msix.py [--root DIR] [assets]   (no check named = all of them)
       check_msix.py --self-test              the checks' own tests (the repository has no Python test runner)
       check_msix.py --list-assets            the pictures as tab-separated lines (path under packaging/msix, width,
                                              height, SVG under tools/icon, icon size) for
                                              tools/icon/build-msix-assets.sh, which renders exactly this list
Exit code 0 when everything is consistent, 1 otherwise. Run by `tools/release/release.sh check` and the CI job "checks".
"""
from __future__ import annotations

import argparse
import base64
import os
import re
import struct
import subprocess
import sys
import tempfile
import zlib
from dataclasses import dataclass
from pathlib import Path

MSIX_DIR = "packaging/msix"
ICON_DIR = "tools/icon"
GENERATOR = "tools/icon/build-msix-assets.sh"
FULL, SMALL = "admng-icon.svg", "admng-icon-small.svg"


@dataclass(frozen=True)
class Asset:
    """One picture: its path under packaging/msix, its pixel size, and how the generator draws it – the app icon's SVG
    rendered at `icon` pixels in the middle of the picture, the rest transparent."""

    path: str
    width: int
    height: int
    source: str
    icon: int


def app_icon(size: int) -> str:
    """The SVG of an icon of this size: the simplified drawing up to 24 px, as in AdMng.ico (build-icon.sh)."""
    return SMALL if size <= 24 else FULL


# Microsoft's "Construct your Windows app's icon": the app list icon (taskbar, Start, search, title bar) in 14 target
# sizes, each in three variants that Windows requires even when they are the same picture – plated, unplated (dark
# theme) and light unplated (light theme); without the unplated ones the icon is shown smaller, on a system plate.
TARGET_SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)
TARGET_VARIANTS = ("", "_altform-unplated", "_altform-lightunplated")


def _assets() -> tuple[Asset, ...]:
    pictures = [Asset(f"Assets/Square44x44Logo.targetsize-{size}{variant}.png", size, size, app_icon(size), size)
                for size in TARGET_SIZES for variant in TARGET_VARIANTS]
    pictures += [
        # The app list icon of Windows 10 by scale factor (100 %, 200 %): the icon fills the picture.
        Asset("Assets/Square44x44Logo.scale-100.png", 44, 44, FULL, 44),
        Asset("Assets/Square44x44Logo.scale-200.png", 88, 88, FULL, 88),
        # The medium tile of Windows 10 Start (the Store requires the 100 % one): the icon at two thirds of the tile on
        # a transparent background, so the tile colour of Start shows around it.
        Asset("Assets/Square150x150Logo.scale-100.png", 150, 150, FULL, 100),
        Asset("Assets/Square150x150Logo.scale-200.png", 300, 300, FULL, 200),
        # The package logo (the Store, App Installer, Settings) in the five scales the guidance requires to publish
        # (100, 125, 150, 200 and 400 % of 50 px): the icon fills the picture.
        Asset("Assets/StoreLogo.scale-100.png", 50, 50, FULL, 50),
        Asset("Assets/StoreLogo.scale-125.png", 63, 63, FULL, 63),
        Asset("Assets/StoreLogo.scale-150.png", 75, 75, FULL, 75),
        Asset("Assets/StoreLogo.scale-200.png", 100, 100, FULL, 100),
        Asset("Assets/StoreLogo.scale-400.png", 200, 200, FULL, 200),
        # Partner Center, Store listing, Store logos: the 1:1 app tile icon, which the Store shows instead of the
        # package logo. Not in the package.
        Asset("listing/app-tile-icon-300x300.png", 300, 300, FULL, 300),
    ]
    return tuple(pictures)


ASSETS = _assets()
ASSET_FOLDERS = ("Assets", "listing")  # listing/ also holds the listing texts; only its pictures are listed


class Report:
    def __init__(self, quiet: bool = False) -> None:
        self.problems: list[str] = []
        self._quiet = quiet
        self._annotate = not quiet and os.environ.get("GITHUB_ACTIONS") == "true"

    @property
    def errors(self) -> int:
        return len(self.problems)

    def error(self, path: str, message: str) -> None:
        self.problems.append(f"{path}: {message}")
        if not self._quiet:
            print(f"  {path}: {message}")
        if self._annotate:
            print(f"::error file={path}::{message}")

    def summary(self, text: str) -> None:
        if not self._quiet:
            print(text)


# ----------------------------------------------------------------------------------------------------------------------
# PNG
# ----------------------------------------------------------------------------------------------------------------------

PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
SAMPLES = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}  # samples per pixel by colour type


@dataclass(frozen=True)
class PngInfo:
    width: int
    height: int
    depth: int
    colour: int  # 0 grey, 2 RGB, 3 palette, 4 grey + alpha, 6 RGBA


def read_png(data: bytes) -> PngInfo:
    """The header of a well-formed PNG: the signature, IHDR first, every chunk whole with its CRC, the pixel data, IEND
    last and nothing after it, and – unless interlaced – exactly as many bytes of pixel data as the header promises.
    ValueError says what is wrong."""
    if not data.startswith(PNG_SIGNATURE):
        raise ValueError("not a PNG file (its first eight bytes are not the PNG signature; a line-ending conversion "
                         "breaks it, which is why .gitattributes marks pictures binary)")
    position, header, pixels, ended = len(PNG_SIGNATURE), None, bytearray(), False
    while position < len(data):
        if ended:
            raise ValueError("damaged PNG (data after the IEND chunk)")
        if position + 12 > len(data):
            raise ValueError("truncated PNG (a chunk is cut off)")
        length, kind = struct.unpack(">I4s", data[position:position + 8])
        end = position + 12 + length
        if end > len(data):
            raise ValueError(f"truncated PNG (the {kind.decode('latin-1')} chunk is cut off)")
        body = data[position + 8:end - 4]
        if zlib.crc32(kind + body) != struct.unpack(">I", data[end - 4:end])[0]:
            raise ValueError(f"damaged PNG (wrong CRC of the {kind.decode('latin-1')} chunk)")
        if header is None:
            if kind != b"IHDR" or length != 13:
                raise ValueError("damaged PNG (the first chunk is not IHDR)")
            header = struct.unpack(">IIBBBBB", body)
        elif kind == b"IDAT":
            pixels += body
        elif kind == b"IEND":
            ended = True
        position = end
    if header is None or not ended:
        raise ValueError("truncated PNG (no IEND chunk at the end)")
    width, height, depth, colour, _, _, interlace = header
    if not pixels:
        raise ValueError("damaged PNG (no IDAT chunk: no pixel data)")
    try:
        unpacked = len(zlib.decompress(bytes(pixels)))
    except zlib.error as error:
        raise ValueError(f"damaged PNG (the pixel data does not decompress: {error})") from None
    if colour not in SAMPLES:
        raise ValueError(f"damaged PNG (unknown colour type {colour})")
    expected = height * (1 + (width * SAMPLES[colour] * depth + 7) // 8)  # a filter byte and the samples of each row
    if interlace == 0 and unpacked != expected:
        raise ValueError(f"damaged PNG (pixel data of {unpacked} bytes, the header's {width} x {height} pixels need "
                         f"{expected})")
    return PngInfo(width, height, depth, colour)


# ----------------------------------------------------------------------------------------------------------------------
# Checks
# ----------------------------------------------------------------------------------------------------------------------

def check_assets(root: Path, report: Report) -> None:
    listed = {asset.path for asset in ASSETS}
    for asset in ASSETS:
        name = f"{MSIX_DIR}/{asset.path}"
        file = root / name
        if not file.is_file():
            report.error(name, f"missing – render the pictures with {GENERATOR}")
            continue
        try:
            png = read_png(file.read_bytes())
        except ValueError as error:
            report.error(name, f"{error} – render the pictures again with {GENERATOR}")
            continue
        if (png.width, png.height) != (asset.width, asset.height):
            report.error(name, f"{png.width} x {png.height} pixels, the list says {asset.width} x {asset.height} – "
                               f"render the pictures again with {GENERATOR}")
        if (png.depth, png.colour) != (8, 6):
            report.error(name, f"not an 8-bit RGBA PNG (bit depth {png.depth}, colour type {png.colour}): the pictures "
                               f"keep their transparent background – render them again with {GENERATOR}")
    for folder in ASSET_FOLDERS:
        directory = root / MSIX_DIR / folder
        if not directory.is_dir():
            continue
        for entry in sorted(directory.iterdir()):
            if f"{folder}/{entry.name}" in listed:
                continue
            if folder == "Assets":
                why = "the package takes every file of Assets/"
            elif entry.is_file() and entry.suffix.lower() == ".png":
                why = "a picture of the Store listing"
            else:
                continue  # the listing texts
            report.error(f"{MSIX_DIR}/{folder}/{entry.name}",
                         f"not in the list of pictures ({why}): delete it, or add it to ASSETS in "
                         f"tools/packaging/check_msix.py and render the pictures with {GENERATOR}")
    report.summary(f"assets: {len(ASSETS)} pictures of {MSIX_DIR} (Assets/, listing/)")


CHECKS = {"assets": check_assets}


# ----------------------------------------------------------------------------------------------------------------------
# Self-test
# ----------------------------------------------------------------------------------------------------------------------

# Written by other programs than the test writer below, so that the reader is not only tested against itself.
FIXTURES = {
    # 3 x 2 pixels, 8-bit RGBA, written by Pillow
    "Pillow RGBA 3 x 2": ("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAHElEQVR4nGNkYGBgsK7+38DAwMDABGMwMDAwAABBMQRu"
                          "qOI6JwAAAABJRU5ErkJggg==", PngInfo(3, 2, 8, 6)),
    # 2 x 5 pixels, 8-bit RGB, written by ImageMagick (with cHRM and bKGD chunks before the pixel data)
    "ImageMagick RGB 2 x 5": ("iVBORw0KGgoAAAANSUhEUgAAAAIAAAAFCAIAAADg0arLAAAAIGNIUk0AAHomAACAhAAA+gAAAIDoAAB1MAAA"
                              "6mAAADqYAAAXcJy6UTwAAAAGYktHRAD/AP8A/6C9p5MAAAAVSURBVAjXY9R7toOBgYGJgYEBFwUAO5QB1r/F"
                              "KW4AAAAASUVORK5CYII=", PngInfo(2, 5, 8, 2)),
}


def _chunk(kind: bytes, body: bytes) -> bytes:
    return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))


def make_png(width: int, height: int, colour: int = 6, rows: int | None = None) -> bytes:
    """A blank 8-bit PNG for the tests; `rows` gives it pixel data for another number of rows than its header says."""
    channels = {0: 1, 2: 3, 4: 2, 6: 4}[colour]
    pixels = b"".join(b"\0" + bytes(width * channels) for _ in range(height if rows is None else rows))
    header = struct.pack(">IIBBBBB", width, height, 8, colour, 0, 0, 0)
    return PNG_SIGNATURE + _chunk(b"IHDR", header) + _chunk(b"IDAT", zlib.compress(pixels)) + _chunk(b"IEND", b"")


def self_test() -> int:
    failures: list[str] = []
    cases = 0

    def expect(case: str, condition: bool, detail: object = "") -> None:
        nonlocal cases
        cases += 1
        if not condition:
            failures.append(f"{case}{f' – got {detail}' if detail != '' else ''}")

    def refusal(data: bytes) -> str:
        try:
            return f"accepted as {read_png(data)}"
        except ValueError as error:
            return str(error)

    # The reader: files of other programs, and what is not a whole PNG.
    for name, (encoded, info) in FIXTURES.items():
        try:
            read = read_png(base64.b64decode(encoded))
        except Exception as error:  # noqa: BLE001 – any failure of the reader is a failed case
            read = error
        expect(f"reads the {name} fixture", read == info, read)
    good = make_png(4, 3)
    expect("reads the test writer's 4 x 3 RGBA picture", refusal(good) == f"accepted as {PngInfo(4, 3, 8, 6)}",
           refusal(good))
    idat = good.index(b"IDAT")
    broken = {
        "no signature": (good[8:], "not a PNG"),
        "the signature's CR LF turned into LF (a line-ending conversion)": (good.replace(b"\r\n", b"\n", 1),
                                                                            "not a PNG"),
        "cut off in a chunk": (good[:-6], "truncated"),
        "cut off between chunks": (good[:idat - 4], "IEND"),
        "a damaged byte": (good[:idat + 6] + bytes([good[idat + 6] ^ 0xFF]) + good[idat + 7:], "CRC"),
        "IHDR not first": (PNG_SIGNATURE + _chunk(b"tEXt", b"a\0b") + good[8:], "IHDR"),
        "no IEND": (good[:-12], "IEND"),
        "data after IEND": (good + _chunk(b"tEXt", b"a\0b"), "IEND"),
        "no pixel data": (PNG_SIGNATURE + good[8:33] + _chunk(b"IEND", b""), "IDAT"),
        "pixel data of another size than the header's": (make_png(4, 3, rows=2), "pixel data"),
        "pixel data that does not decompress": (good[:33] + _chunk(b"IDAT", b"\x78\x9cnot zlib") + good[-12:],
                                                "pixel data"),
    }
    for case, (data, fragment) in broken.items():
        got = refusal(data)
        expect(f"refuses a PNG with {case} ({fragment!r})", fragment in got, repr(got))

    # The check over a complete tree, and each fault alone.
    def problems(change=None) -> list[str]:
        with tempfile.TemporaryDirectory(prefix="admng-msix-") as work:
            root = Path(work)
            for asset in ASSETS:
                file = root / MSIX_DIR / asset.path
                file.parent.mkdir(parents=True, exist_ok=True)
                file.write_bytes(make_png(asset.width, asset.height))
            if change:
                change(root / MSIX_DIR)
            report = Report(quiet=True)
            check_assets(root, report)
            return report.problems

    def one_problem(case: str, change, *fragments: str) -> None:
        found = problems(change)
        expect(case, len(found) == 1 and all(fragment in found[0] for fragment in fragments), found)

    expect("a complete set of pictures passes", problems() == [], problems())
    one_problem("a missing picture fails", lambda msix: (msix / "Assets/StoreLogo.scale-200.png").unlink(),
                f"{MSIX_DIR}/Assets/StoreLogo.scale-200.png", "missing", GENERATOR)
    one_problem("a resized picture fails",
                lambda msix: (msix / "Assets/Square150x150Logo.scale-100.png").write_bytes(make_png(151, 150)),
                "Square150x150Logo.scale-100.png", "151 x 150", "150 x 150")
    one_problem("a picture without alpha fails",
                lambda msix: (msix / "Assets/Square44x44Logo.targetsize-24.png").write_bytes(make_png(24, 24, 2)),
                "Square44x44Logo.targetsize-24.png", "RGBA")
    one_problem("a damaged picture fails",
                lambda msix: (msix / "listing/app-tile-icon-300x300.png").write_bytes(b"not a picture"),
                "app-tile-icon-300x300.png", "not a PNG")
    one_problem("a picture of Assets that is not in the list fails",
                lambda msix: (msix / "Assets/Square71x71Logo.scale-100.png").write_bytes(make_png(71, 71)),
                f"{MSIX_DIR}/Assets/Square71x71Logo.scale-100.png", "not in the list")
    one_problem("any other file in Assets fails", lambda msix: (msix / "Assets/notes.txt").write_text("x"),
                "Assets/notes.txt", "not in the list")
    one_problem("a folder in Assets fails", lambda msix: (msix / "Assets/old").mkdir(), "Assets/old", "not in the list")
    one_problem("a picture of listing that is not in the list fails",
                lambda msix: (msix / "listing/poster-720x1080.png").write_bytes(make_png(720, 1080)),
                "listing/poster-720x1080.png", "not in the list")
    expect("the listing texts beside the listing's pictures pass",
           problems(lambda msix: (msix / "listing/en-us.md").write_text("x")) == [])

    def remove_all(msix: Path) -> None:
        for asset in ASSETS:
            (msix / asset.path).unlink()

    missing = problems(remove_all)
    expect("every picture is checked", len(missing) == len(ASSETS) and all("missing" in line for line in missing),
           len(missing))

    # The list itself.
    paths = [asset.path for asset in ASSETS]
    icon_dir = Path(__file__).resolve().parents[2] / ICON_DIR
    expect("no picture is listed twice", len(set(paths)) == len(paths))
    for asset in ASSETS:
        folder, _, name = asset.path.partition("/")
        expect(f"{asset.path} lies in Assets/ or listing/ and is a .png",
               folder in ASSET_FOLDERS and "/" not in name and name.endswith(".png"))
        expect(f"{asset.path}: the icon fits and lies in the middle on whole pixels",
               0 < asset.icon <= min(asset.width, asset.height)
               and (asset.width - asset.icon) % 2 == 0 and (asset.height - asset.icon) % 2 == 0)
        expect(f"{asset.path}: its SVG exists", (icon_dir / asset.source).is_file())
    # The SVG of each size as in AdMng.ico: the sizes build-icon.sh renders from the simplified SVG, read from the
    # script itself (not from app_icon, which drew the list), and the full SVG at every other size.
    small_sizes = ico_small_sizes(icon_dir / "build-icon.sh")
    expect("build-icon.sh renders the simplified SVG at 16, 20 and 24 px", small_sizes == {16, 20, 24}, small_sizes)
    for asset in ASSETS:
        wanted = SMALL if asset.icon in small_sizes else FULL
        expect(f"{asset.path}: drawn from {wanted} at {asset.icon} px, as AdMng.ico is", asset.source == wanted,
               asset.source)
    expect("app_icon: the simplified SVG at 24 px, the full one at 25 px",
           (app_icon(24), app_icon(25)) == (SMALL, FULL), (app_icon(24), app_icon(25)))
    # What "Construct your Windows app's icon" marks required: the app list icon in 14 target sizes, each plated,
    # unplated and light unplated; the medium tile at 100 %; the package logo at 100, 125, 150, 200 and 400 %.
    store_minimum = [f"Square44x44Logo.targetsize-{size}{variant}"
                     for size in (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) for variant in
                     ("", "_altform-unplated", "_altform-lightunplated")]
    store_minimum += ["Square150x150Logo.scale-100"]
    store_minimum += [f"StoreLogo.scale-{scale}" for scale in (100, 125, 150, 200, 400)]
    for stem in store_minimum:
        expect(f"the minimum of Microsoft's guidance is listed: {stem}", f"Assets/{stem}.png" in paths)
    for scale, pixels in ((100, 50), (125, 63), (150, 75), (200, 100), (400, 200)):
        logo = next((asset for asset in ASSETS if asset.path == f"Assets/StoreLogo.scale-{scale}.png"), None)
        expect(f"the package logo at {scale} % is {pixels} x {pixels} px, the icon filling it",
               logo is not None and (logo.width, logo.height, logo.icon) == (pixels, pixels, pixels), logo)
    lines = list_assets().splitlines()
    expect("--list-assets prints one line per picture, five fields each",
           len(lines) == len(ASSETS) and all(len(line.split("\t")) == 5 for line in lines), lines[:2])
    expect("--list-assets prints the list", lines[0].split("\t") == [ASSETS[0].path, str(ASSETS[0].width),
                                                                     str(ASSETS[0].height), ASSETS[0].source,
                                                                     str(ASSETS[0].icon)], lines[:1])

    # The command line.
    unknown = subprocess.run([sys.executable, __file__, "assets", "pictures"], capture_output=True, text=True,
                             check=False)
    expect("an unknown check is refused by name, with the known ones", unknown.returncode == 2
           and "unknown check 'pictures' (known: assets)" in unknown.stderr and "[]" not in unknown.stderr,
           (unknown.returncode, unknown.stderr))
    usage = subprocess.run([sys.executable, __file__, "--help"], capture_output=True, text=True, check=False)
    expect("the usage line names the checks plainly", usage.returncode == 0 and "[]" not in usage.stdout
           and "assets" in usage.stdout, usage.stdout[:300])

    for failure in failures:
        print(f"  FAILED: {failure}")
    print(f"check_msix --self-test: {cases - len(failures)} of {cases} cases passed")
    return 1 if failures else 0


def ico_small_sizes(build_icon: Path) -> set[int]:
    """The pixel sizes tools/icon/build-icon.sh renders from the simplified SVG into AdMng.ico – the numbers that end
    its `render-svg.js … admng-icon-small.svg <prefix> <size>...` line (empty when there is no such line)."""
    try:
        text = build_icon.read_text(encoding="utf-8")
    except OSError:
        return set()
    line = rf'render-svg\.js"?\s+"?[^"\s]*/{re.escape(SMALL)}"?\s+"?[^"\s]+"?((?:[ \t]+\d+)+)[ \t]*$'
    match = re.search(line, text, re.MULTILINE)
    return {int(size) for size in match.group(1).split()} if match else set()


def list_assets() -> str:
    return "".join(f"{a.path}\t{a.width}\t{a.height}\t{a.source}\t{a.icon}\n" for a in ASSETS)


def main() -> int:
    parser = argparse.ArgumentParser(description="Checks of the sources of the Microsoft Store package of Sternik AD.")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2], help="repository root")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--self-test", action="store_true", help="run the checks' own tests")
    mode.add_argument("--list-assets", action="store_true", help="print the pictures for build-msix-assets.sh")
    parser.add_argument("checks", nargs="*", metavar="check", help=f"checks to run: {', '.join(CHECKS)} (default: all)")
    arguments = parser.parse_args()
    for name in arguments.checks:
        if name not in CHECKS:
            parser.error(f"unknown check {name!r} (known: {', '.join(CHECKS)})")
    if arguments.self_test:
        return self_test()
    if arguments.list_assets:
        sys.stdout.write(list_assets())
        return 0
    root = arguments.root.resolve()
    report = Report()
    for name in arguments.checks or CHECKS:
        CHECKS[name](root, report)
    if report.errors:
        print(f"check_msix: {report.errors} problem(s)")
        return 1
    print("check_msix: OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
