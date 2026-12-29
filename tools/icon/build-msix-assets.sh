#!/usr/bin/env bash
# Renders the pictures of the Microsoft Store edition from the application icon's SVG sources
# (docs/dev/microsoft-store.md, D6): packaging/msix/Assets/*.png, the logos the package's manifest names, and
# packaging/msix/listing/*.png, the art of the Store listing that is uploaded in Partner Center. Which pictures, their
# pixel sizes, the SVG and the size of the icon in each come from tools/packaging/check_msix.py --list-assets – the
# list the check holds the committed pictures to. The renderer is build-icon.sh's: render-svg.js draws the SVG at the
# icon's exact size (Node with Playwright, Chromium), Pillow puts it in the middle of a transparent picture.
# admng-icon-small.svg up to 24 px, admng-icon.svg above, as in AdMng.ico. Everything in Assets/ that the list does
# not name is deleted – files of any kind and folders, because the package takes the whole folder –, in listing/ only
# the pictures that are not in the list; the listing texts stay. Needs Node with Playwright (Chromium) and Python 3
# with Pillow.
#
#   tools/icon/build-msix-assets.sh
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

python3 "$root/tools/packaging/check_msix.py" --list-assets > "$work/assets.tsv"
for svg in admng-icon-small.svg admng-icon.svg; do
    mapfile -t sizes < <(awk -F '\t' -v svg="$svg" '$4 == svg { print $5 }' "$work/assets.tsv" | sort -nu)
    if [ "${#sizes[@]}" -gt 0 ]; then
        node "$here/render-svg.js" "$here/$svg" "$work/${svg%.svg}-" "${sizes[@]}"
    fi
done

python3 - "$work" "$root/packaging/msix" <<'PY'
import shutil
import sys
from pathlib import Path
from PIL import Image

work, target = Path(sys.argv[1]), Path(sys.argv[2])
rows = [line.split("\t") for line in (work / "assets.tsv").read_text(encoding="utf-8").splitlines()]
out = work / "out"
for path, width, height, svg, icon in rows:
    width, height, icon = int(width), int(height), int(icon)
    drawing = Image.open(work / f"{svg.removesuffix('.svg')}-{icon}.png").convert("RGBA")
    if drawing.size != (icon, icon):
        sys.exit(f"build-msix-assets.sh: {svg} rendered at {drawing.size}, expected {icon} x {icon}")
    picture = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    picture.paste(drawing, ((width - icon) // 2, (height - icon) // 2))
    (out / path).parent.mkdir(parents=True, exist_ok=True)
    picture.save(out / path, optimize=True)
folders = sorted({Path(row[0]).parent for row in rows})
for folder in folders:
    (target / folder).mkdir(parents=True, exist_ok=True)
    # Assets/ holds only the listed pictures (the package takes every file of it); listing/ keeps its texts.
    for old in (target / folder).iterdir() if folder == Path("Assets") else (target / folder).glob("*.png"):
        if old.is_dir() and not old.is_symlink():
            shutil.rmtree(old)
        else:
            old.unlink()
    for new in sorted((out / folder).glob("*.png")):
        (target / folder / new.name).write_bytes(new.read_bytes())
print(f"Written {len(rows)} pictures to packaging/msix ({', '.join(f'{folder}/' for folder in folders)})")
PY
python3 "$root/tools/packaging/check_msix.py" assets
