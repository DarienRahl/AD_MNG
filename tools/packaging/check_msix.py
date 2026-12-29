#!/usr/bin/env python3
"""Checks of the sources of the Microsoft Store package (python3 standard library only; docs/dev/microsoft-store.md).

  assets  the pictures of packaging/msix: every picture of ASSETS below lies there as a well-formed 8-bit RGBA PNG of
          its pixel size – in Assets/ the logos the package's manifest names, each smaller than 204,800 bytes (the
          certification kit's limit), in listing/ the art of the Store listing that is uploaded in Partner Center –,
          no other file lies in Assets/ (the package takes the whole folder) and no other picture in listing/
  template  packaging/msix/AppxManifest.xml: well-formed XML with exactly the five placeholders that
          tools/packaging/build-msix.ps1 fills (the identity's three of them in Identity, the names in Properties and
          VisualElements), the x64 architecture only (Q12), the one application AdMng.exe started as a full-trust
          program with its pictures and the alias AdMng.exe as its only extension and only alias (D5), the device family
          Windows.Desktop from 10.0.19041.0 with a MaxVersionTested from there on (D4) as the only dependency, the
          languages en-us and pl-pl (D26), every picture it names has its files in ASSETS and every picture of Assets/
          is named, runFullTrust is its only capability (D3, D5), and nothing else: no package-level extension, no
          package dependency, nothing in Properties beside the names and the logo (D5, D14)
  identity  packaging/msix/identity.json: the six keys, all null (the package is built with the CI test identity)
          or all set from Partner Center - an identity name the schema allows, a CN=... publisher, the package family
          name the two of them give (computed, D3) and a Store ID
  version  VersionPrefix of Directory.Build.props gives a package version X.Y.Z.0 (each part at most 65535) and is not
          one of the validation candidates' versions (D30); it says whether the Store takes it (not with a first part
          0)

Usage: check_msix.py [--root DIR] [assets|template|identity|version ...]   (no check named = all of them)
       check_msix.py --self-test              the checks' own tests (the repository has no Python test runner)
       check_msix.py --list-assets            the pictures as tab-separated lines (path under packaging/msix, width,
                                              height, SVG under tools/icon, icon size) for
                                              tools/icon/build-msix-assets.sh, which renders exactly this list
Exit code 0 when everything is consistent, 1 otherwise. Run by `tools/release/release.sh check` and the CI job "checks".
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
import re
import struct
import subprocess
import sys
import tempfile
import zlib
from dataclasses import dataclass
from pathlib import Path
from xml.etree import ElementTree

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
        # The app list icon of Windows 10 by scale factor (100, 200 and 400 % - the guidance's "at minimum" for it and
        # the medium tile): the icon fills the picture.
        Asset("Assets/Square44x44Logo.scale-100.png", 44, 44, FULL, 44),
        Asset("Assets/Square44x44Logo.scale-200.png", 88, 88, FULL, 88),
        Asset("Assets/Square44x44Logo.scale-400.png", 176, 176, FULL, 176),
        # The medium tile of Windows 10 Start (the Store requires the 100 % one; 200 and 400 % as the guidance's "at
        # minimum"): the icon at two thirds of the tile on a transparent background, so the tile colour of Start shows
        # around it.
        Asset("Assets/Square150x150Logo.scale-100.png", 150, 150, FULL, 100),
        Asset("Assets/Square150x150Logo.scale-200.png", 300, 300, FULL, 200),
        Asset("Assets/Square150x150Logo.scale-400.png", 600, 600, FULL, 400),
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
        self.summaries: list[str] = []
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
        self.summaries.append(text)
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
        size = file.stat().st_size
        if asset.path.startswith("Assets/") and size >= PICTURE_LIMIT:
            report.error(name, f"{size:,} bytes - a picture of the package must be smaller than {PICTURE_LIMIT:,} "
                               f"bytes (the certification kit's App resources test)")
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


TEMPLATE = f"{MSIX_DIR}/AppxManifest.xml"
IDENTITY = f"{MSIX_DIR}/identity.json"
# Partner Center, Product management -> Product identity: Package/Identity/Name, Package/Identity/Publisher,
# Package/Properties/PublisherDisplayName, the package family name and the Store ID; displayName is the reserved name.
IDENTITY_KEYS = ("displayName", "identityName", "publisher", "publisherDisplayName", "packageFamilyName", "storeId")
# What tools/packaging/build-msix.ps1 fills in the template, from identity.json (or the CI test identity) and VersionPrefix.
PLACEHOLDERS = ("@IDENTITY_NAME@", "@PUBLISHER@", "@PUBLISHER_DISPLAY_NAME@", "@DISPLAY_NAME@", "@VERSION@")
FOUNDATION = "http://schemas.microsoft.com/appx/manifest/foundation/windows10"
RESCAP = "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
UAP = "http://schemas.microsoft.com/appx/manifest/uap/windows10"
UAP3 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/3"
DESKTOP = "http://schemas.microsoft.com/appx/manifest/desktop/windows10"
# What the template fixes beside its placeholders: the one program and how it starts (D5; the install test starts
# <family>!AdMng), its one extension, the app execution alias AdMng.exe (D5), the Windows it installs on (D4: the
# desktop from Windows 10 2004; MaxVersionTested follows the runner's build, from MinVersion on) and the languages of
# the package, the first the default (D26: Partner Center asks for a listing in each).
APPLICATION = {"Id": "AdMng", "Executable": "AdMng.exe", "EntryPoint": "Windows.FullTrustApplication"}
ALIAS_EXTENSION = {"Category": "windows.appExecutionAlias", "Executable": "AdMng.exe",
                   "EntryPoint": "Windows.FullTrustApplication"}
ALIAS = "AdMng.exe"
DEVICE_FAMILY = {"Name": "Windows.Desktop", "MinVersion": "10.0.19041.0"}
LANGUAGES = ("en-us", "pl-pl")
# The elements the template holds and nothing else (D5): no package-level Extensions (firewall rules, a COM server),
# nothing in Properties beside the names and the logo (no virtualization element, D14), and in the application its
# pictures and the alias's Extensions. Dependencies holds the one TargetDeviceFamily (no package dependencies, D5).
PACKAGE_CHILDREN = tuple(f"{{{FOUNDATION}}}{name}" for name in
                         ("Identity", "Properties", "Dependencies", "Resources", "Applications", "Capabilities"))
PROPERTIES_CHILDREN = tuple(f"{{{FOUNDATION}}}{name}" for name in ("DisplayName", "PublisherDisplayName", "Logo"))
APPLICATION_CHILDREN = (f"{{{UAP}}}VisualElements", f"{{{FOUNDATION}}}Extensions")
# The Identity Name of the manifest schema (the remarks of the Windows 8 page of Identity, which the Windows 10 page
# leaves out): 3 to 50 letters, digits, periods and dashes; not a device name; not beginning with a device name and a
# period or with "xn--", not ending with a period, not containing ".xn--" - in any case of the letters.
RESERVED_NAMES = {"CON", "PRN", "AUX", "NUL"} | {f"{device}{n}" for device in ("COM", "LPT") for n in range(1, 10)}
RESERVED_PREFIXES = tuple(f"{name.lower()}." for name in sorted(RESERVED_NAMES)) + ("xn--",)
FAMILY_ALPHABET = "0123456789abcdefghjkmnpqrstvwxyz"  # Crockford's base 32 in lower case
# D30: the versions of the validation candidates (build-msix.ps1 -ValidationCandidate 1 to 10), 1.0.65535 down to
# 1.0.65526 - never a release's version: the Store refuses a package whose full name it already has with other content,
# and a deleted draft may keep its package's full name. AdMng.Packaging.psm1 reserves the same ten.
VALIDATION_VERSIONS = tuple(f"1.0.{65536 - attempt}" for attempt in range(1, 11))
# The certification kit's "App resources" test: every picture of the package is smaller than 204,800 bytes.
PICTURE_LIMIT = 204_800


@dataclass(frozen=True)
class PackageVersion:
    """The manifest's Version for a release version (D3): `package` is X.Y.Z.0, or None for a version with a suffix,
    which gets no package (its X.Y.Z.0 would be the final release's); `store` says whether the Store takes it - the
    fourth part is the Store's and stays 0, and the first part cannot be 0 ("App package requirements for MSIX app",
    Package version numbering)."""

    package: str | None
    store: bool


def package_version(version: str) -> PackageVersion:
    """X.Y.Z[-suffix] -> its package version; ValueError for anything else or a part above 65535."""
    match = re.fullmatch(r"(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z.-]+)?", version)
    if not match:
        raise ValueError(f"version {version!r} is not X.Y.Z (with an optional -suffix)")
    parts = [int(part) for part in match.groups()[:3]]
    if any(part > 65535 for part in parts):
        raise ValueError(f"version {version!r}: a package version part is at most 65535")
    if match.group(4):
        return PackageVersion(None, False)
    return PackageVersion(".".join(map(str, parts)) + ".0", parts[0] != 0)


def publisher_id(publisher: str) -> str:
    """The 13 characters after the underscore of a package family name: the first 8 bytes of SHA-256 over the UTF-16LE
    publisher, read as 65 bits (a zero bit appended) in 13 groups of 5 over FAMILY_ALPHABET (D3)."""
    bits = int.from_bytes(hashlib.sha256(publisher.encode("utf-16-le")).digest()[:8], "big") << 1
    return "".join(FAMILY_ALPHABET[(bits >> (60 - 5 * group)) & 31] for group in range(13))


def family_name(identity_name: str, publisher: str) -> str:
    return f"{identity_name}_{publisher_id(publisher)}"


def identity_name_problem(name: str) -> str | None:
    """Why `name` cannot be the Identity Name of a package (None when it can)."""
    if "_" in name:
        return "has an underscore, which separates the fields of a package name (D3)"
    if not re.fullmatch(r"[A-Za-z0-9.-]*", name):
        return "may hold only letters, digits, periods and dashes"
    if not 3 <= len(name) <= 50:
        return f"has {len(name)} characters, the schema allows 3 to 50"
    if name.upper() in RESERVED_NAMES:
        return "is a reserved device name"
    if prefix := next((prefix for prefix in RESERVED_PREFIXES if name.lower().startswith(prefix)), None):
        return f"begins with {prefix!r}, which the schema of Identity refuses"
    if name.endswith("."):
        return "ends with a period, which the schema of Identity refuses"
    if ".xn--" in name.lower():
        return "contains '.xn--', which the schema of Identity refuses"
    return None


def check_template(root: Path, report: Report) -> None:
    file = root / TEMPLATE
    if not file.is_file():
        report.error(TEMPLATE, "missing - the manifest template of the Store package (D3)")
        return
    text = file.read_text(encoding="utf-8")
    found = set(re.findall(r"@[A-Z_]+@", text))
    for placeholder in PLACEHOLDERS:
        if placeholder not in found:
            report.error(TEMPLATE, f"{placeholder} is missing - tools/packaging/build-msix.ps1 fills exactly "
                                   f"{', '.join(PLACEHOLDERS)}")
    for placeholder in sorted(found - set(PLACEHOLDERS)):
        report.error(TEMPLATE, f"unknown placeholder {placeholder} - tools/packaging/build-msix.ps1 fills only "
                               f"{', '.join(PLACEHOLDERS)}")
    try:
        manifest = ElementTree.fromstring(text.encode("utf-8"))
    except ElementTree.ParseError as error:
        report.error(TEMPLATE, f"not well-formed XML ({error})")
        return
    identity = manifest.find(f"{{{FOUNDATION}}}Identity")
    for attribute, placeholder in (("Name", "@IDENTITY_NAME@"), ("Publisher", "@PUBLISHER@"), ("Version", "@VERSION@")):
        if identity is None or identity.get(attribute) != placeholder:
            report.error(TEMPLATE, f"Identity {attribute} must be {placeholder} (the identity comes from "
                                   f"{IDENTITY} or the CI test identity, the version from VersionPrefix)")
    if identity is None or identity.get("ProcessorArchitecture") != "x64":
        report.error(TEMPLATE, f"Identity ProcessorArchitecture must be x64, not "
                               f"{None if identity is None else identity.get('ProcessorArchitecture')} - the package "
                               f"holds the win-x64 program (Q12: x64 only)")
    # The names stand where Partner Center's identity puts them (D3): the reserved name in both display names, the
    # publisher display name in Properties.
    properties = manifest.find(f"{{{FOUNDATION}}}Properties")
    visual = manifest.find(f".//{{{UAP}}}VisualElements")
    for where, value, placeholder in (
            ("Properties DisplayName", None if properties is None else properties.findtext(f"{{{FOUNDATION}}}DisplayName"),
             "@DISPLAY_NAME@"),
            ("Properties PublisherDisplayName",
             None if properties is None else properties.findtext(f"{{{FOUNDATION}}}PublisherDisplayName"),
             "@PUBLISHER_DISPLAY_NAME@"),
            ("uap:VisualElements DisplayName", None if visual is None else visual.get("DisplayName"), "@DISPLAY_NAME@")):
        if value != placeholder:
            report.error(TEMPLATE, f"{where} must be {placeholder}, not {value!r} (the names come from {IDENTITY} or "
                                   f"the CI test identity)")
    # The pictures: every file name the template gives has its pictures in ASSETS, and every picture of Assets/ is
    # named - makepri indexes Assets\Name.png as its qualified files (Name.scale-100.png, Name.targetsize-16.png ...).
    named = set()
    for element in manifest.iter():
        values = list(element.attrib.values()) + [element.text or ""]
        named |= {value.strip() for value in values if value.strip().lower().endswith(".png")}
    pictures = {asset.path for asset in ASSETS if asset.path.startswith("Assets/")}
    used: set[str] = set()
    for picture in sorted(named):
        base = picture.replace("\\", "/")[:-len(".png")]
        qualified = re.compile(rf"{re.escape(base)}(\.[a-z]+-[0-9a-z-]+(_[a-z]+-[0-9a-z-]+)*)?\.png", re.IGNORECASE)
        files = {path for path in pictures if qualified.fullmatch(path)}
        if not files:
            report.error(TEMPLATE, f"names {picture}, which has no picture in ASSETS of tools/packaging/check_msix.py "
                                   f"({base}.<qualifier>.png) - add it there and render it with {GENERATOR}")
        used |= files
    for path in sorted(pictures - used):
        report.error(f"{MSIX_DIR}/{path}", "no element of the template names it - the package would carry an unused "
                                          "picture: delete it from ASSETS or name it in the template")
    check_fixed_values(manifest, report)
    # D5: runFullTrust and nothing else - a capability is shown on the Store page and checked in certification.
    capabilities = manifest.find(f"{{{FOUNDATION}}}Capabilities")
    elements = [] if capabilities is None else list(capabilities)
    declared = [element.get("Name") for element in elements]
    if [(element.tag, element.get("Name")) for element in elements] != [(f"{{{RESCAP}}}Capability", "runFullTrust")]:
        report.error(TEMPLATE, f"declares the capabilities {', '.join(map(str, declared)) or 'none'} - D5 allows "
                               f"rescap:Capability runFullTrust and nothing else")
    report.summary(f"template: {TEMPLATE} ({len(PLACEHOLDERS)} placeholders, {len(named)} pictures named)")


def local_name(tag: str) -> str:
    """An element's name without its namespace: {http://...}Extensions -> Extensions."""
    return tag.rsplit("}", 1)[-1]


def prefixed(tag: str) -> str:
    """An element's name with the prefix the template gives its namespace (uap5 and others by their number):
    {http://.../desktop/windows10}ExecutionAlias -> desktop:ExecutionAlias."""
    namespace, _, name = tag[1:].partition("}") if tag.startswith("{") else ("", "", tag)
    prefix = {FOUNDATION: "", UAP: "uap", UAP3: "uap3", DESKTOP: "desktop", RESCAP: "rescap"}.get(namespace)
    if prefix is None:
        match = re.fullmatch(r"http://schemas\.microsoft\.com/appx/manifest/(uap|desktop)/windows10/(\d+)", namespace)
        prefix = f"{match.group(1)}{match.group(2)}" if match else namespace
    return f"{prefix}:{name}" if prefix else name


def check_fixed_values(manifest: ElementTree.Element, report: Report) -> None:
    """The values of APPLICATION, ALIAS_EXTENSION, ALIAS, DEVICE_FAMILY and LANGUAGES in the template, and what D5 rules
    out beside them: the elements PACKAGE_CHILDREN, PROPERTIES_CHILDREN and APPLICATION_CHILDREN do not name (a
    package-level Extensions element among them) and any dependency but the device family."""
    def fixed(where: str, element: ElementTree.Element, expected: dict[str, str], why: str) -> None:
        for attribute, value in expected.items():
            if element.get(attribute) != value:
                report.error(TEMPLATE, f"{where} {attribute} must be {value}, not {element.get(attribute)!r} ({why})")

    # The package declares nothing beside its identity, names, device family, languages, the application and
    # runFullTrust: a package-level Extensions element would hold firewall rules or a COM server registration (D5).
    for element in manifest:
        if element.tag == f"{{{FOUNDATION}}}Extensions":
            described = ", ".join(f"{local_name(extension.tag)} {extension.get('Category')}" for extension in element)
            report.error(TEMPLATE, f"declares package-level extensions ({described or 'none'}) - D5 allows the app "
                                   f"execution alias of the application and nothing else (no firewall rules: the "
                                   f"loopback preview listens on 127.0.0.1 only; no COM server registration: the "
                                   f"program is only a COM client)")
        elif element.tag not in PACKAGE_CHILDREN:
            report.error(TEMPLATE, f"Package holds {local_name(element.tag)} - the template declares "
                                   f"{', '.join(local_name(tag) for tag in PACKAGE_CHILDREN)} "
                                   f"and nothing else (D3-D5)")
    properties = manifest.find(f"{{{FOUNDATION}}}Properties")
    extra = [local_name(element.tag) for element in ([] if properties is None else properties)
             if element.tag not in PROPERTIES_CHILDREN]
    if extra:
        report.error(TEMPLATE, f"Properties holds {', '.join(extra)} - D5 and D14 allow DisplayName, "
                               f"PublisherDisplayName and Logo and nothing else (no virtualization element: each needs "
                               f"the restricted capability unvirtualizedResources, which D14 keeps as the last resort)")
    dependencies = manifest.find(f"{{{FOUNDATION}}}Dependencies")
    extra = [f"{local_name(element.tag)} {element.get('Name')}"
             for element in ([] if dependencies is None else dependencies)
             if element.tag != f"{{{FOUNDATION}}}TargetDeviceFamily"]
    if extra:
        report.error(TEMPLATE, f"Dependencies declares {', '.join(extra)} - D5: no package dependencies (.NET is "
                               f"self-contained, WPF carries its own runtime copies, WebView2 is the system's)")
    applications = manifest.findall(f"{{{FOUNDATION}}}Applications/{{{FOUNDATION}}}Application")
    if len(applications) != 1:
        report.error(TEMPLATE, f"has {len(applications)} Application elements - the package holds one program, "
                               f"AdMng.exe (D5)")
    else:
        application = applications[0]
        fixed("Application", application, APPLICATION, "D5: the full-trust AdMng.exe, started as <family>!AdMng")
        extra = [local_name(element.tag) for element in application if element.tag not in APPLICATION_CHILDREN]
        if extra:
            report.error(TEMPLATE, f"Application holds {', '.join(extra)} - D5: the full-trust AdMng.exe has its "
                                   f"uap:VisualElements and the Extensions of its alias and nothing else")
        holder = application.find(f"{{{FOUNDATION}}}Extensions")
        extensions = [] if holder is None else list(holder)
        if [element.tag for element in extensions] != [f"{{{UAP3}}}Extension"] or \
                extensions[0].get("Category") != ALIAS_EXTENSION["Category"]:
            described = ", ".join(f"{local_name(element.tag)} {element.get('Category')}" for element in extensions)
            report.error(TEMPLATE, f"has the extensions {described or 'none'} - D5 allows the app execution alias "
                                   f"{ALIAS} (uap3:Extension windows.appExecutionAlias) and nothing else")
        else:
            fixed("the alias's uap3:Extension", extensions[0], ALIAS_EXTENSION, f"D5: the alias starts {ALIAS}")
            # One alias (D5): one uap3:AppExecutionAlias holding one desktop:ExecutionAlias - an alias of any other
            # namespace (uap5:ExecutionAlias) beside it would be a second one.
            holders = list(extensions[0])
            if [element.tag for element in holders] != [f"{{{UAP3}}}AppExecutionAlias"]:
                report.error(TEMPLATE, f"the alias's uap3:Extension must hold one uap3:AppExecutionAlias and nothing "
                                       f"else, not {', '.join(prefixed(element.tag) for element in holders) or 'none'} "
                                       f"(D5: one alias)")
            elif (aliases := [f"{prefixed(element.tag)} {element.get('Alias')}" for element in holders[0]]) != \
                    [f"desktop:ExecutionAlias {ALIAS}"]:
                report.error(TEMPLATE, f"uap3:AppExecutionAlias must hold desktop:ExecutionAlias {ALIAS} alone, not "
                                       f"{', '.join(aliases) or 'none'} (D5: one alias - operators start the packaged "
                                       f"program by the name of the zip's)")
    families = manifest.findall(f"{{{FOUNDATION}}}Dependencies/{{{FOUNDATION}}}TargetDeviceFamily")
    if len(families) != 1:
        report.error(TEMPLATE, f"has {len(families)} TargetDeviceFamily elements - D4 names one, "
                               f"{DEVICE_FAMILY['Name']}")
    else:
        fixed("TargetDeviceFamily", families[0], DEVICE_FAMILY, "D4: the desktop from Windows 10 2004 on")
        tested = families[0].get("MaxVersionTested") or ""
        minimum = tuple(int(part) for part in DEVICE_FAMILY["MinVersion"].split("."))
        parts = tuple(int(part) for part in tested.split(".")) \
            if re.fullmatch(r"[0-9]{1,5}(\.[0-9]{1,5}){3}", tested) else None
        if parts is None or any(part > 65535 for part in parts) or parts < minimum:
            report.error(TEMPLATE, f"TargetDeviceFamily MaxVersionTested must be a version from "
                                   f"{DEVICE_FAMILY['MinVersion']} on, each part at most 65535, not {tested!r} (D4: "
                                   f"the Windows build the install test ran on)")
    languages = [element.get("Language") for element in
                 manifest.findall(f"{{{FOUNDATION}}}Resources/{{{FOUNDATION}}}Resource")]
    if languages != list(LANGUAGES):
        report.error(TEMPLATE, f"Resources must declare {', '.join(LANGUAGES)} in this order, not "
                               f"{', '.join(map(str, languages)) or 'none'} (D26: the program's languages, the first "
                               f"the default; Partner Center asks for a listing in each)")


def read_identity(root: Path) -> tuple[dict | None, list[str]]:
    """identity.json and what is wrong with it: (the values or None, problems)."""
    try:
        values = json.loads((root / IDENTITY).read_text(encoding="utf-8"))
    except FileNotFoundError:
        return None, ["missing - six keys, all null until the owner copies the Store identity from Partner Center"]
    except ValueError as error:
        return None, [f"not valid JSON ({error})"]
    if not isinstance(values, dict):
        return None, ["not a JSON object with the six keys " + ", ".join(IDENTITY_KEYS)]
    problems = [f"the key {key} is missing" for key in IDENTITY_KEYS if key not in values]
    problems += [f"unknown key {key} (the keys are {', '.join(IDENTITY_KEYS)})" for key in values
                 if key not in IDENTITY_KEYS]
    for key in IDENTITY_KEYS:
        value = values.get(key)
        if value is not None and not isinstance(value, str):
            problems.append(f"{key} must be a string or null, not {json.dumps(value)}")
        elif isinstance(value, str) and (not value.strip() or value != value.strip()):
            problems.append(f"{key} is empty or has spaces around it")
    return values, problems


def check_identity(root: Path, report: Report) -> None:
    """identity.json by the rules that Get-MsixIdentity of tools/packaging/AdMng.Packaging.psm1 applies again when
    build-msix.ps1 reads it - keep the two alike."""
    values, problems = read_identity(root)
    for problem in problems:
        report.error(IDENTITY, problem)
    if values is None or problems:
        return
    unset = [key for key in IDENTITY_KEYS if values[key] is None]
    if len(unset) == len(IDENTITY_KEYS):
        report.summary("identity: not set yet - the package is built with the CI test identity (D3)")
        return
    if unset:
        report.error(IDENTITY, f"set in part: {', '.join(unset)} still null - copy all six from Partner Center "
                               f"(Product management -> Product identity) or leave all six null")
        return
    name, publisher = values["identityName"], values["publisher"]
    valid = True
    if problem := identity_name_problem(name):
        report.error(IDENTITY, f"identityName {name!r} {problem}")
        valid = False
    if not publisher.startswith("CN=") or len(publisher) > 8192:
        report.error(IDENTITY, f"publisher {publisher!r} is not the CN=... of Partner Center (Package/Identity/"
                               f"Publisher, at most 8192 characters)")
        valid = False
    for key in ("displayName", "publisherDisplayName"):
        if len(values[key]) > 256:
            report.error(IDENTITY, f"{key} has {len(values[key])} characters, at most 256")
    if valid and values["packageFamilyName"] != family_name(name, publisher):
        report.error(IDENTITY, f"packageFamilyName is {values['packageFamilyName']}, the identity gives "
                               f"{family_name(name, publisher)} (<identityName>_<publisher id>, D3) - one of the "
                               f"three is mistyped")
    if not re.fullmatch(r"[0-9A-Z]{12}", values["storeId"]):
        report.error(IDENTITY, f"storeId {values['storeId']!r} is not a Store ID (12 upper-case letters and digits)")
    report.summary(f"identity: {values['packageFamilyName']} ({values['displayName']}, Store ID {values['storeId']})")


def check_version(root: Path, report: Report) -> None:
    name = "Directory.Build.props"
    try:
        props = ElementTree.parse(root / name).getroot()
    except (OSError, ElementTree.ParseError) as error:
        report.error(name, f"cannot be read as XML ({error})")
        return
    prefix = props.find("./PropertyGroup/VersionPrefix")
    if prefix is None or not (prefix.text or "").strip():
        report.error(name, "has no VersionPrefix - the package version is VersionPrefix with a fourth part 0 (D3)")
        return
    try:
        version = package_version(prefix.text.strip())
    except ValueError as error:
        report.error(name, f"VersionPrefix: {error} (the package version is X.Y.Z.0, D3)")
        return
    if version.package is None:
        report.summary(f"version: {prefix.text.strip()} -> no package (a version with a suffix gets no Store package, "
                       f"D3)")
        return
    if prefix.text.strip() in VALIDATION_VERSIONS:
        report.error(name, f"VersionPrefix {prefix.text.strip()} is a validation candidate's version (D30: "
                           f"{VALIDATION_VERSIONS[-1]} to {VALIDATION_VERSIONS[0]} are never a release's - a deleted "
                           f"draft may keep a candidate's full name, and the Store refuses it with other content)")
        return
    store = ("the Store takes it" if version.store else
             "sideloading only: the Store takes no package whose first part is 0, so no Store package before 1.0.0")
    report.summary(f"version: {prefix.text.strip()} -> {version.package} ({store})")


CHECKS = {"assets": check_assets, "template": check_template, "identity": check_identity, "version": check_version}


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

    # The certification kit's "App resources" test refuses a picture of the package of 204,800 bytes or more; the
    # listing's art is uploaded in Partner Center, not packed, and is not held to it.
    def padded(width: int, height: int, size: int) -> bytes:
        """A well-formed PNG of exactly `size` bytes: a text chunk fills it up."""
        plain = make_png(width, height)
        return plain[:-12] + _chunk(b"tEXt", b"x\0" + b"a" * (size - len(plain) - 14)) + plain[-12:]

    expect("the padded test picture is well-formed and of its size",
           len(padded(4, 3, 204_800)) == 204_800 and refusal(padded(4, 3, 204_800)).startswith("accepted"),
           refusal(padded(4, 3, 204_800)))
    one_problem("a picture of Assets of 204,800 bytes fails (the certification kit's limit)",
                lambda msix: (msix / "Assets/StoreLogo.scale-400.png").write_bytes(padded(200, 200, 204_800)),
                "StoreLogo.scale-400.png", "204,800 bytes", "204,800")
    expect("a picture of Assets of 204,799 bytes passes",
           problems(lambda msix: (msix / "Assets/StoreLogo.scale-400.png").write_bytes(padded(200, 200, 204_799)))
           == [])
    expect("a picture of the listing of 204,800 bytes passes (Partner Center takes it, the package does not hold it)",
           problems(lambda msix: (msix / "listing/app-tile-icon-300x300.png").write_bytes(padded(300, 300, 204_800)))
           == [])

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
    # Its "Scale factors" section (2026-07-27, review MV): "At minimum, provide assets at 100%, 200%, and 400% scale
    # for the Square44x44Logo and Square150x150Logo entries".
    store_minimum += [f"{name}.scale-{scale}" for name in ("Square44x44Logo", "Square150x150Logo")
                      for scale in (100, 200, 400)]
    for stem in store_minimum:
        expect(f"the minimum of Microsoft's guidance is listed: {stem}", f"Assets/{stem}.png" in paths)
    for stem, pixels, icon in (("Square44x44Logo.scale-400", 176, 176), ("Square150x150Logo.scale-400", 600, 400)):
        picture = next((asset for asset in ASSETS if asset.path == f"Assets/{stem}.png"), None)
        expect(f"{stem} is {pixels} x {pixels} px with the icon at {icon} px, as its 100 % picture scaled by four",
               picture is not None and (picture.width, picture.height, picture.icon) == (pixels, pixels, icon), picture)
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

    # The package version (D3): X.Y.Z -> X.Y.Z.0, each part at most 65535; the Store takes none whose first part is 0
    # ("App package requirements for MSIX app", Package version numbering); a version with a suffix gets no package.
    for version, wanted in (("1.2.3", PackageVersion("1.2.3.0", True)), ("0.17.0", PackageVersion("0.17.0.0", False)),
                            ("65535.65535.65535", PackageVersion("65535.65535.65535.0", True)),
                            ("1.0.0-rc.1", PackageVersion(None, False)), ("0.18.0-beta", PackageVersion(None, False))):
        try:
            got = package_version(version)
        except ValueError as error:
            got = error
        expect(f"the package version of {version} is {wanted}", got == wanted, got)
    for version, fragment in (("1.65536.0", "65535"), ("70000.0.0", "65535"), ("1.2", "X.Y.Z"), ("1.2.3.4", "X.Y.Z"),
                              ("01.2.3", "X.Y.Z"), ("a.b.c", "X.Y.Z"), ("", "X.Y.Z")):
        try:
            got = f"accepted as {package_version(version)}"
        except ValueError as error:
            got = str(error)
        expect(f"the package version of {version!r} is refused ({fragment!r})", fragment in got and version in got, got)

    # The package family name (D3): computed from the identity, never trusted - checked against two families that
    # Windows itself gives.
    microsoft = "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"
    windows = "CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"
    expect("the publisher id of Microsoft Corporation is 8wekyb3d8bbwe", publisher_id(microsoft) == "8wekyb3d8bbwe",
           publisher_id(microsoft))
    expect("the publisher id of Microsoft Windows is cw5n1h2txyewy", publisher_id(windows) == "cw5n1h2txyewy",
           publisher_id(windows))
    expect("the family name of Windows Calculator", family_name("Microsoft.WindowsCalculator", microsoft)
           == "Microsoft.WindowsCalculator_8wekyb3d8bbwe", family_name("Microsoft.WindowsCalculator", microsoft))
    expect("the family name of the CI test identity, as Windows gave it on the CI runner (M2)",
           family_name("AdMng.CiTest", "CN=AdMng CI Test") == "AdMng.CiTest_k1agkkzm36n6t",
           family_name("AdMng.CiTest", "CN=AdMng CI Test"))
    # The Identity Name rules of the schema (the Windows 8 page of Identity lists them all): 3 to 50 letters, digits,
    # periods and dashes; not a device name, not ".", ".."; not beginning with a device name and a period or with
    # "xn--", not ending with a period, not containing ".xn--" - in any case of the letters.
    for name, fragment in (("12345Example.SternikAD", None), ("AdMng.CiTest", None), ("a-b", None),
                           ("ab", "3 to 50"), ("a" * 51, "3 to 50"), ("Example_SternikAD", "underscore"),
                           ("Sternik AD", "letters, digits"), ("CON", "reserved"), ("lpt1", "reserved"),
                           ("con.Tools", "begins with 'con.'"), ("COM9.Tools", "begins with 'com9.'"),
                           ("Lpt1.x", "begins with 'lpt1.'"), ("xn--sternik", "begins with 'xn--'"),
                           ("XN--Sternik", "begins with 'xn--'"), ("Example.SternikAD.", "ends with a period"),
                           ("...", "ends with a period"), ("Example.xn--SternikAD", "contains '.xn--'"),
                           ("Example.XN--SternikAD", "contains '.xn--'"), ("Console.Tools", None),
                           ("com10.Tools", None), ("Example.xnSternik", None), ("Examplexn--Sternik", None)):
        got = identity_name_problem(name)
        expect(f"the identity name {name!r} is {'valid' if fragment is None else 'refused'}",
               got is None if fragment is None else (got is not None and fragment in got), got)

    # The template, the identity and the version over a complete tree, and each fault alone.
    calculator = {"displayName": "Calculator", "identityName": "Microsoft.WindowsCalculator", "publisher": microsoft,
                  "publisherDisplayName": "Microsoft Corporation",
                  "packageFamilyName": "Microsoft.WindowsCalculator_8wekyb3d8bbwe", "storeId": "9WZDNCRFHVN5"}
    template_text = (Path(__file__).resolve().parents[2] / TEMPLATE).read_text(encoding="utf-8")

    def run(check, template=None, identity=None, props=None) -> Report:
        """The report of one check over a complete temporary tree, after the given changes: `template` maps the
        repository's template text, `identity` is the text of identity.json (default: all null) and `props` the
        VersionPrefix of Directory.Build.props (or, starting with '<', its whole text)."""
        with tempfile.TemporaryDirectory(prefix="admng-msix-") as work:
            root = Path(work)
            for asset in ASSETS:
                file = root / MSIX_DIR / asset.path
                file.parent.mkdir(parents=True, exist_ok=True)
                file.write_bytes(make_png(asset.width, asset.height))
            text = template(template_text) if template else template_text
            if text is not None:
                (root / TEMPLATE).write_text(text, encoding="utf-8")
            if identity is None:
                identity = json.dumps(dict.fromkeys(IDENTITY_KEYS))
            (root / IDENTITY).write_text(identity, encoding="utf-8")
            props = props or "0.17.0"
            (root / "Directory.Build.props").write_text(
                props if props.startswith("<") else
                f"<Project><PropertyGroup><VersionPrefix>{props}</VersionPrefix></PropertyGroup></Project>",
                encoding="utf-8")
            report = Report(quiet=True)
            CHECKS[check](root, report)
            return report

    def tree(check, **change) -> list[str]:
        """The problems one check finds (see run)."""
        return run(check, **change).problems

    def faults(case: str, check: str, count: int, *fragments: str, **change) -> None:
        found = tree(check, **change)
        expect(case, len(found) == count and all(any(fragment in line for line in found) for fragment in fragments),
               found)

    for check in CHECKS:
        expect(f"the check {check} passes a complete tree", tree(check) == [], tree(check))
    expect("the repository's template names exactly the five placeholders",
           sorted(set(re.findall(r"@[A-Z_]+@", template_text))) == sorted(PLACEHOLDERS))
    faults("a missing template fails", "template", 1, TEMPLATE, "missing", template=lambda text: None)
    faults("a placeholder the template lost fails, missing and not in its place", "template", 2,
           "@PUBLISHER_DISPLAY_NAME@ is missing", "build-msix.ps1", "Properties PublisherDisplayName",
           template=lambda text: text.replace("@PUBLISHER_DISPLAY_NAME@", "Someone"))
    faults("an unknown placeholder fails", "template", 1, "@DESCRIPTION@",
           template=lambda text: text.replace("Console for on-premises Active Directory", "@DESCRIPTION@"))
    faults("a template that is not well-formed XML fails", "template", 1, "well-formed",
           template=lambda text: text.replace("</Package>", ""))
    faults("Identity attributes without their placeholders fail", "template", 2, "Identity Name", "Identity Publisher",
           template=lambda text: text.replace('Name="@IDENTITY_NAME@" Publisher="@PUBLISHER@"',
                                              'Name="@PUBLISHER@" Publisher="@IDENTITY_NAME@"'))
    faults("a display name fixed in Properties fails (the placeholder still stands in VisualElements)", "template", 1,
           "Properties DisplayName", "@DISPLAY_NAME@",
           template=lambda text: text.replace("<DisplayName>@DISPLAY_NAME@</DisplayName>",
                                              "<DisplayName>Sternik AD</DisplayName>"))
    faults("a display name fixed in VisualElements fails", "template", 1, "uap:VisualElements DisplayName",
           template=lambda text: text.replace('VisualElements DisplayName="@DISPLAY_NAME@"',
                                              'VisualElements DisplayName="Sternik AD"'))
    faults("the two names of Properties swapped fail", "template", 2, "Properties DisplayName",
           "Properties PublisherDisplayName",
           template=lambda text: text.replace("<DisplayName>@DISPLAY_NAME@</DisplayName>", "<DisplayName>@X@</DisplayName>")
           .replace("<PublisherDisplayName>@PUBLISHER_DISPLAY_NAME@</PublisherDisplayName>",
                    "<PublisherDisplayName>@DISPLAY_NAME@</PublisherDisplayName>")
           .replace("<DisplayName>@X@</DisplayName>", "<DisplayName>@PUBLISHER_DISPLAY_NAME@</DisplayName>"))
    faults("an architecture other than x64 fails (Q12)", "template", 1, "ProcessorArchitecture", "Q12",
           template=lambda text: text.replace('ProcessorArchitecture="x64"', 'ProcessorArchitecture="arm64"'))
    faults("a template without an architecture fails (Q12)", "template", 1, "ProcessorArchitecture",
           template=lambda text: text.replace(' ProcessorArchitecture="x64"', ""))
    faults("a picture the template names without its files in ASSETS fails", "template", 1, "Wide310x150Logo",
           "ASSETS", template=lambda text: text.replace('BackgroundColor="transparent"',
                                                        'BackgroundColor="transparent" '
                                                        'Wide310x150Logo="Assets\\Wide310x150Logo.png"'))
    faults("pictures of ASSETS that the template does not name fail", "template", 3,
           "Square150x150Logo.scale-100.png", "Square150x150Logo.scale-200.png", "Square150x150Logo.scale-400.png",
           template=lambda text: text.replace('Square150x150Logo="Assets\\Square150x150Logo.png" ', ""))
    faults("a capability beside runFullTrust fails", "template", 1, "internetClient", "D5",
           template=lambda text: text.replace("<Capabilities>",
                                              '<Capabilities>\n    <Capability Name="internetClient" />'))
    faults("a template without capabilities fails", "template", 1, "none", "runFullTrust",
           template=lambda text: re.sub(r"\s*<Capabilities>.*</Capabilities>", "", text, flags=re.DOTALL))
    # What D4, D5 and D26 fix beside the placeholders: the program and how it starts, the alias, the Windows the
    # package installs on and its languages.
    faults("an application id other than AdMng fails (the install test starts <family>!AdMng)", "template", 1,
           "Application Id", "AdMng", template=lambda text: text.replace('Application Id="AdMng"',
                                                                        'Application Id="SternikAD"'))
    faults("another entry point of the application fails", "template", 1, "Application EntryPoint",
           "Windows.FullTrustApplication",
           template=lambda text: text.replace('Executable="AdMng.exe" EntryPoint="Windows.FullTrustApplication">\n'
                                              '      <uap:VisualElements',
                                              'Executable="AdMng.exe" EntryPoint="App.Main">\n'
                                              '      <uap:VisualElements', 1))
    faults("another executable of the application fails", "template", 1, "Application Executable", "AdMng.exe",
           template=lambda text: text.replace('<Application Id="AdMng" Executable="AdMng.exe"',
                                              '<Application Id="AdMng" Executable="Other.exe"'))
    faults("a second application fails", "template", 1, "2 Application elements",
           template=lambda text: text.replace("</Applications>",
                                              '  <Application Id="Two" Executable="AdMng.exe" '
                                              'EntryPoint="Windows.FullTrustApplication" />\n  </Applications>'))
    faults("another alias fails", "template", 1, "ExecutionAlias", "AdMng.exe", "D5",
           template=lambda text: text.replace('Alias="AdMng.exe"', 'Alias="Sternik.exe"'))
    faults("a second alias fails", "template", 1, "ExecutionAlias", "Sternik.exe",
           template=lambda text: text.replace('<desktop:ExecutionAlias Alias="AdMng.exe" />',
                                              '<desktop:ExecutionAlias Alias="AdMng.exe" />'
                                              '<desktop:ExecutionAlias Alias="Sternik.exe" />'))
    faults("an alias that starts another executable fails", "template", 1, "Extension Executable", "AdMng.exe",
           template=lambda text: text.replace('Category="windows.appExecutionAlias" Executable="AdMng.exe"',
                                              'Category="windows.appExecutionAlias" Executable="Other.exe"'))
    faults("an extension beside the alias fails", "template", 1, "windows.protocol", "D5",
           template=lambda text: text.replace("</Extensions>",
                                              '  <uap:Extension Category="windows.protocol">'
                                              '<uap:Protocol Name="sternik-ad" /></uap:Extension>\n      </Extensions>'))
    faults("an application without the alias fails", "template", 1, "none", "D5",
           template=lambda text: re.sub(r"\s*<Extensions>.*</Extensions>", "", text, flags=re.DOTALL))
    faults("another device family fails (D4)", "template", 1, "TargetDeviceFamily Name", "Windows.Desktop", "D4",
           template=lambda text: text.replace('Name="Windows.Desktop"', 'Name="Windows.Universal"'))
    faults("another minimum version fails (D4)", "template", 1, "MinVersion", "10.0.19041.0",
           template=lambda text: text.replace('MinVersion="10.0.19041.0"', 'MinVersion="10.0.22000.0"'))
    expect("a newer MaxVersionTested passes (D4: it follows the runner's build)",
           tree("template", template=lambda text: text.replace('MaxVersionTested="10.0.26100.0"',
                                                               'MaxVersionTested="10.0.26200.0"')) == [])
    faults("a MaxVersionTested below MinVersion fails", "template", 1, "MaxVersionTested", "10.0.17763.0",
           template=lambda text: text.replace('MaxVersionTested="10.0.26100.0"', 'MaxVersionTested="10.0.17763.0"'))
    faults("a MaxVersionTested that is no version fails", "template", 1, "MaxVersionTested", "latest",
           template=lambda text: text.replace('MaxVersionTested="10.0.26100.0"', 'MaxVersionTested="latest"'))
    faults("a second device family fails", "template", 1, "2 TargetDeviceFamily",
           template=lambda text: text.replace("</Dependencies>",
                                              '  <TargetDeviceFamily Name="Windows.Universal" MinVersion="10.0.19041.0"'
                                              ' MaxVersionTested="10.0.26100.0" />\n  </Dependencies>'))
    faults("a template without the Polish language fails (D26)", "template", 1, "Resources", "en-us, pl-pl", "D26",
           template=lambda text: text.replace('    <Resource Language="pl-pl" />\n', ""))
    faults("the languages in another order fail (the first is the default)", "template", 1, "pl-pl, en-us",
           template=lambda text: text.replace('<Resource Language="en-us" />', "@EN@")
           .replace('<Resource Language="pl-pl" />', '<Resource Language="en-us" />')
           .replace("@EN@", '<Resource Language="pl-pl" />'))
    faults("a third language fails", "template", 1, "de-de",
           template=lambda text: text.replace('<Resource Language="pl-pl" />',
                                              '<Resource Language="pl-pl" />\n    <Resource Language="de-de" />'))
    faults("a MaxVersionTested with a part above 65535 fails", "template", 1, "MaxVersionTested", "10.0.65536.0",
           template=lambda text: text.replace('MaxVersionTested="10.0.26100.0"', 'MaxVersionTested="10.0.65536.0"'))
    expect("a MaxVersionTested with the largest part, 65535, passes",
           tree("template", template=lambda text: text.replace('MaxVersionTested="10.0.26100.0"',
                                                               'MaxVersionTested="10.0.65535.0"')) == [])
    # What D5 rules out outside the application: package-level extensions (firewall rules, a COM server), package
    # dependencies and - in Properties - a virtualization element (D14); and in the application anything beside its
    # pictures and the alias.
    faults("a package-level firewall-rules extension fails (D5)", "template", 1, "package-level", "windows.firewallRules",
           "D5", template=lambda text: text.replace(
               "</Applications>",
               '</Applications>\n  <Extensions>\n    <desktop2:Extension xmlns:desktop2="http://schemas.microsoft.com/'
               'appx/manifest/desktop/windows10/2" Category="windows.firewallRules">\n      <desktop2:FirewallRules '
               'Executable="AdMng.exe"><desktop2:Rule Direction="in" IPProtocol="TCP" Profile="all" LocalPortMin="1" '
               'LocalPortMax="65535" /></desktop2:FirewallRules>\n    </desktop2:Extension>\n  </Extensions>'))
    faults("a package-level COM server registration fails (D5)", "template", 1, "package-level", "windows.comServer",
           template=lambda text: text.replace(
               "</Capabilities>",
               '</Capabilities>\n  <Extensions>\n    <com:Extension xmlns:com="http://schemas.microsoft.com/appx/'
               'manifest/com/windows10" Category="windows.comServer"><com:ComServer><com:ExeServer '
               'Executable="AdMng.exe" DisplayName="Sternik AD"><com:Class Id="9b4e3b4c-0d3c-4a43-9f3a-6b1d3c2e1a00" '
               '/></com:ExeServer></com:ComServer></com:Extension>\n  </Extensions>'))
    faults("a package dependency fails (D5)", "template", 1, "PackageDependency", "Microsoft.WindowsAppRuntime.1.5",
           "D5", template=lambda text: text.replace(
               "</Dependencies>",
               '  <PackageDependency Name="Microsoft.WindowsAppRuntime.1.5" MinVersion="5001.178.1908.0" '
               'Publisher="CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US" />\n'
               '  </Dependencies>'))
    faults("a write-virtualization element in Properties fails (D5, D14)", "template", 1, "Properties",
           "FileSystemWriteVirtualization", "D14", template=lambda text: text.replace(
               "</Properties>",
               '  <desktop6:FileSystemWriteVirtualization xmlns:desktop6="http://schemas.microsoft.com/appx/manifest/'
               'desktop/windows10/6">disabled</desktop6:FileSystemWriteVirtualization>\n  </Properties>'))
    faults("flexible virtualization in Properties fails (D14)", "template", 1, "Properties",
           "FileSystemWriteVirtualization", template=lambda text: text.replace(
               "</Properties>",
               '  <virtualization:FileSystemWriteVirtualization xmlns:virtualization="http://schemas.microsoft.com/'
               'appx/manifest/virtualization/windows10"><virtualization:ExcludedDirectories><virtualization:'
               'ExcludedDirectory>$(KnownFolder:RoamingAppData)\\AdMng</virtualization:ExcludedDirectory>'
               '</virtualization:ExcludedDirectories></virtualization:FileSystemWriteVirtualization>\n  </Properties>'))
    faults("an element of the application beside its pictures and the alias fails (D5)", "template", 1, "Application",
           "ApplicationContentUriRules", template=lambda text: text.replace(
               "    </Application>",
               '      <uap:ApplicationContentUriRules><uap:Rule Match="https://sternik-ad.example" Type="include" />'
               '</uap:ApplicationContentUriRules>\n    </Application>'))
    faults("an element of Package beside its six fails (D3-D5)", "template", 1, "Package holds PhoneIdentity",
           template=lambda text: text.replace(
               "  <Properties>",
               '  <mp:PhoneIdentity xmlns:mp="http://schemas.microsoft.com/appx/2014/phone/manifest" '
               'PhoneProductId="9b4e3b4c-0d3c-4a43-9f3a-6b1d3c2e1a00" '
               'PhonePublisherId="00000000-0000-0000-0000-000000000000" />\n  <Properties>', 1))
    # D5 allows one alias: the alias's extension holds one uap3:AppExecutionAlias with the one desktop:ExecutionAlias
    # AdMng.exe - an alias of another namespace beside it is a second alias as well.
    faults("a uap5:ExecutionAlias beside the alias fails (D5: one alias)", "template", 1,
           "uap5:ExecutionAlias Sternik.exe", "desktop:ExecutionAlias AdMng.exe", "D5", template=lambda text: text.replace(
               '<desktop:ExecutionAlias Alias="AdMng.exe" />',
               '<desktop:ExecutionAlias Alias="AdMng.exe" />\n            <uap5:ExecutionAlias '
               'xmlns:uap5="http://schemas.microsoft.com/appx/manifest/uap/windows10/5" Alias="Sternik.exe" />'))
    faults("the alias AdMng.exe in another namespace fails (D5: desktop:ExecutionAlias)", "template", 1,
           "uap5:ExecutionAlias AdMng.exe", template=lambda text: text.replace(
               '<desktop:ExecutionAlias Alias="AdMng.exe" />',
               '<uap5:ExecutionAlias xmlns:uap5="http://schemas.microsoft.com/appx/manifest/uap/windows10/5" '
               'Alias="AdMng.exe" />'))
    faults("a second uap3:AppExecutionAlias in the alias's extension fails", "template", 1,
           "not uap3:AppExecutionAlias, uap3:AppExecutionAlias", template=lambda text: text.replace(
               "          </uap3:AppExecutionAlias>",
               '          </uap3:AppExecutionAlias>\n          <uap3:AppExecutionAlias><desktop:ExecutionAlias '
               'Alias="Sternik.exe" /></uap3:AppExecutionAlias>'))
    expect("a Store identity passes", tree("identity", identity=json.dumps(calculator)) == [],
           tree("identity", identity=json.dumps(calculator)))
    faults("identity.json that is not JSON fails", "identity", 1, IDENTITY, "JSON", identity="{displayName: null}")
    faults("identity.json that is not an object fails", "identity", 1, "object", identity="[]")
    faults("a missing key fails", "identity", 1, "storeId",
           identity=json.dumps({key: None for key in IDENTITY_KEYS if key != "storeId"}))
    faults("an unknown key fails", "identity", 1, "storeID",
           identity=json.dumps(dict(dict.fromkeys(IDENTITY_KEYS), storeID=None)))
    faults("an identity set in part fails", "identity", 1, "packageFamilyName", "storeId", "all six",
           identity=json.dumps(dict(calculator, packageFamilyName=None, storeId=None)))
    faults("a value that is no string fails", "identity", 1, "storeId", "string",
           identity=json.dumps(dict(calculator, storeId=12)))
    faults("an empty value fails", "identity", 1, "displayName", "empty",
           identity=json.dumps(dict(calculator, displayName=" ")))
    faults("an identity name with an underscore fails", "identity", 1, "identityName", "underscore",
           identity=json.dumps(dict(calculator, identityName="Microsoft_WindowsCalculator")))
    faults("a publisher that is not CN=... fails", "identity", 1, "publisher", "CN=",
           identity=json.dumps(dict(calculator, publisher="Microsoft Corporation")))
    faults("a mistyped family name fails, with the computed one", "identity", 1, "8wekyb3d8bbew", "8wekyb3d8bbwe",
           identity=json.dumps(dict(calculator, packageFamilyName="Microsoft.WindowsCalculator_8wekyb3d8bbew")))
    faults("a Store ID of another form fails", "identity", 1, "storeId", identity=json.dumps(dict(calculator,
                                                                                                storeId="9wzdncrfhvn5")))
    expect("VersionPrefix 1.2.3 passes", tree("version", props="1.2.3") == [], tree("version", props="1.2.3"))
    for prefix, says in (("1.2.3", "1.2.3 -> 1.2.3.0 (the Store takes it)"),
                         ("0.17.0", "0.17.0 -> 0.17.0.0 (sideloading only: the Store takes no package whose first part "
                                    "is 0"),
                         ("1.0.0-rc.1", "1.0.0-rc.1 -> no package (a version with a suffix gets no Store package, D3)")):
        version_report = run("version", props=prefix)
        expect(f"VersionPrefix {prefix} passes and its summary says {says!r}", version_report.problems == []
               and any(says in text for text in version_report.summaries)
               and not any("None" in text for text in version_report.summaries),
               (version_report.problems, version_report.summaries))
    faults("a VersionPrefix part above 65535 fails", "version", 1, "65536", props="1.65536.0")
    # D30: the validation candidates' versions 1.0.65535 down to 1.0.65526 are never a release's - a deleted draft may
    # keep a candidate's full name, and the Store refuses the same full name with other content.
    expect("the validation candidates are 1.0.65535 down to 1.0.65526",
           VALIDATION_VERSIONS == tuple(f"1.0.{65536 - attempt}" for attempt in range(1, 11)), VALIDATION_VERSIONS)
    for prefix in ("1.0.65535", "1.0.65530", "1.0.65526"):
        faults(f"VersionPrefix {prefix} fails: a validation candidate's version (D30)", "version", 1, prefix,
               "validation candidate", "D30", props=prefix)
    for prefix in ("1.0.65525", "1.1.65535", "2.0.65535"):
        expect(f"VersionPrefix {prefix} passes (not a validation candidate's version)",
               tree("version", props=prefix) == [], tree("version", props=prefix))
    module = (Path(__file__).resolve().parent / "AdMng.Packaging.psm1").read_text(encoding="utf-8")
    pinned = re.search(r'^\$script:ValidationVersions = @\(1\.\.(\d+) \| ForEach-Object '
                       r'\{ "1\.0\.\$\(65536 - \$_\)" \}\)', module, re.MULTILINE)
    expect("AdMng.Packaging.psm1 reserves the same validation versions",
           pinned is not None and int(pinned.group(1)) == len(VALIDATION_VERSIONS), pinned and pinned.group(0))
    faults("a Directory.Build.props without VersionPrefix fails", "version", 1, "VersionPrefix",
           props="<Project><PropertyGroup /></Project>")
    faults("a Directory.Build.props that is not XML fails", "version", 1, "Directory.Build.props", props="<Project>")

    # The command line.
    unknown = subprocess.run([sys.executable, __file__, "assets", "pictures"], capture_output=True, text=True,
                             check=False)
    expect("an unknown check is refused by name, with the known ones", unknown.returncode == 2
           and "unknown check 'pictures' (known: assets, template, identity, version)" in unknown.stderr
           and "[]" not in unknown.stderr, (unknown.returncode, unknown.stderr))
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
