#!/usr/bin/env python3
"""Gate the one licensed font the UI ships, offline and with no third-party packages.

docs/VISUAL_FIDELITY_PLAN.md stage 5 offers two cures for soft text. The first (align the reference
resolution with the device so glyphs are never resampled) is a property of every canvas in the build
and cannot be promised from here. The second -- ship an OFL Chinese face -- is, and the owner allowed
it ("**允许** OFL 中文字体随包发布"), with the size cost written down honestly ("字体是 ~10 MB 二进制入库").
This file is where that cost gets paid back: the bytes are pinned, the licence travels with them, and
the face the code asks for is the face that exists.

Seven checks, all of them arithmetic on files:

1. **Paths.** The ``.ttf``, its ``.meta`` and ``OFL.txt`` (plus that meta) are in
   ``Assets/Resources/Fonts`` -- the folder ``UiTypeface`` loads from, because ``Resources/`` is this
   project's only runtime entry point for a file that is not JSON.
2. **Bytes.** SHA-256 equals ``SOURCE_SHA256`` below. A downloaded binary whose identity is not pinned
   is a supply chain with a friendly name; if upstream is deliberately re-fetched, the pin and the
   provenance ledger move together and the diff says so.
3. **Identity.** The font's own ``name`` table says ``Noto Sans SC`` / ``Regular`` and its ``OS/2``
   weight class says 400 -- so the committed file is the file the importer block, the file name and
   the ledger all claim, and a swap that keeps the old name fails here.
4. **Licence.** The name table points at the SIL OFL 1.1, ``OFL.txt`` is the licence text with the
   copyright and RESERVED FONT NAME clauses intact, and the font is shipped *unmodified*, which is
   what keeps the OFL's reserved-name clause satisfied without renaming the family.
5. **Coverage.** Every codepoint that any ``Assets/Resources`` JSON string or any C# string literal
   outside comments can put on screen is in the font's cmap. This is why the file is the full 10 MB
   face and not a subset: a subset would make that list a load-bearing claim about copy that has not
   been written yet.
6. **Faces the UI asks for.** Rich-text ``<b>``/``<i>`` in a shipped UI string needs a bold or italic
   face; the project ships one weight, and legacy ``Text`` on a font file silently renders the regular
   weight instead. Emphasis therefore has to be size or colour, and a ``<b>`` in a UI string literal
   fails here rather than arriving as an unbolded heading.
7. **The code uses it.** ``UiTypeface``'s own ``ShippedFontResource`` constant is matched against the
   ``.ttf`` files in the folder and must be the argument of the ``Resources.Load`` call, and ``Sans``
   must prefer it -- read out of the code, since a gate that looked at prose would pass on a comment.

Run:  python3 tools/font_provenance_check.py [--json]
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from csharp_text import code_without_comments, string_literals  # noqa: E402
from ttf_read import Font as TtfFont, TtfError  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
FONT_DIR = ROOT / "Assets" / "Resources" / "Fonts"
FONT_FILE = FONT_DIR / "NotoSansSC_400Regular.ttf"
LICENSE_FILE = FONT_DIR / "OFL.txt"
TYPEFACE_FILE = ROOT / "Assets" / "Scripts" / "UI" / "UiTypeface.cs"
SCRIPTS_DIR = ROOT / "Assets" / "Scripts"
RESOURCES_DIR = ROOT / "Assets" / "Resources"

# Where the bytes came from, recorded so the pin can be re-checked by a person and not by faith.
# npm pack @expo-google-fonts/noto-sans-sc@0.4.4 -> package/400Regular/NotoSansSC_400Regular.ttf,
# which is Google Fonts' Noto Sans SC v41 regular face. Unmodified.
SOURCE_URL = "https://www.npmjs.com/package/@expo-google-fonts/noto-sans-sc/v/0.4.4"
SOURCE_SHA256 = "d45f67f0a7c0ca3f256950777ce6a61cc7ce5f9696d02900cbbaac25f8aa7d16"
EXPECTED_FAMILY = "Noto Sans SC"
EXPECTED_SUBFAMILY = "Regular"
EXPECTED_WEIGHT = 400
# 30 898 glyphs, 30 890 mapped codepoints: measured from this file, and a floor rather than an
# equality so an upstream that adds a block is not a failure while a stripped face would be.
MIN_GLYPHS = 30000
MIN_COVERAGE = 30000

# Four clauses the project actually leans on, spelled the way the OFL spells them (the all-caps
# "RESERVED FONT NAME" heading that other SIL licences use is not in this text, and a marker invented
# instead of read fails on the licence rather than on the missing licence).
OFL_MARKERS = (
    "SIL OPEN FONT LICENSE Version 1.1",   # the version the owner approved, not "an OFL"
    "Reserved Font Name",                  # the clause that makes shipping the face unmodified legal
    "PERMISSION & CONDITIONS",             # the grant that allows bundling and redistribution
    "THE FONT SOFTWARE IS PROVIDED",       # the "AS IS" terms a commercial build inherits
)

# Weights the UI may ask a single face to stand in for. Only the regular face ships, so the regular
# weight is allowed; anything else has to arrive as its own file in FONT_DIR.
SHIPPED_WEIGHTS = {"regular", "normal", "book"}
STYLE_TAGS = ("b", "i")


def shown(path: Path) -> str:
    """Repo-relative when it is in the repo, the bare name when a test pointed it somewhere else."""
    try:
        return str(path.relative_to(ROOT))
    except ValueError:
        return path.name


class Report:
    def __init__(self) -> None:
        self.rows: list[dict] = []

    def add(self, name: str, problems: list[str], detail: dict | None = None) -> None:
        row = {"check": name, "ok": not problems, "problems": problems}
        if detail:
            row["detail"] = detail
        self.rows.append(row)

    @property
    def failures(self) -> int:
        return sum(1 for row in self.rows if not row["ok"])


# --- what counts as copy ---------------------------------------------------------------------------

# code_without_comments / string_literals come from tools/csharp_text.py, which the panel gate imports
# too: one definition of "this is code, this is prose", so neither gate can read a doc comment as an
# instruction while the other ignores it.


def cs_files(root: Path) -> list[Path]:
    return sorted(p for p in root.rglob("*.cs") if not p.name.endswith(".meta"))


def ui_strings(files: list[Path]) -> list[tuple[Path, int, str]]:
    """Every string literal in these files, with the line it sits on."""
    found: list[tuple[Path, int, str]] = []
    for path in files:
        for line, value in string_literals(path.read_text(encoding="utf-8")):
            found.append((path, line, value))
    return found


def json_strings(root: Path) -> list[tuple[Path, str]]:
    out: list[tuple[Path, str]] = []
    for path in sorted(root.rglob("*.json")):
        try:
            data = json.loads(path.read_text(encoding="utf-8"))
        except (json.JSONDecodeError, UnicodeDecodeError):
            continue  # check_unity_project.py owns "is the JSON valid"; this gate does not duplicate it.
        for value in walk_strings(data):
            out.append((path, value))
    return out


def walk_strings(node) -> list[str]:
    if isinstance(node, dict):
        out: list[str] = []
        for key, value in node.items():
            out.extend(walk_strings(key))
            out.extend(walk_strings(value))
        return out
    if isinstance(node, list):
        return [part for item in node for part in walk_strings(item)]
    return [node] if isinstance(node, str) else []


# --- the checks ----------------------------------------------------------------------------------


def check_paths(font_dir: Path, report: Report) -> TtfFont | None:
    font = font_dir / "NotoSansSC_400Regular.ttf"
    licence = font_dir / "OFL.txt"
    problems = []
    for path in (font, licence):
        if not path.exists():
            problems.append(f"{shown(path)} is missing; the UI's Chinese face has to be in the repo, "
                            "not on the machine that built it")
        elif not path.with_suffix(path.suffix + ".meta").exists():
            problems.append(f"{shown(path)}.meta is not tracked; the GUID will churn")
    if problems:
        report.add("font paths", problems)
        return None
    try:
        handle = TtfFont.load(font)
    except (TtfError, OSError) as error:
        report.add("font paths", [f"{shown(font)} cannot be read as a font: {error}"])
        return None
    report.add("font paths", [])
    return handle


def check_bytes(handle: TtfFont | None, font_dir: Path, report: Report) -> None:
    if handle is None:
        report.add("font bytes", ["no font file to hash"], None)
        return
    digest = hashlib.sha256(handle.data).hexdigest()
    problems = []
    if digest != SOURCE_SHA256:
        problems.append(
            f"{shown(font_dir / 'NotoSansSC_400Regular.ttf')} is sha256 {digest[:16]}…, the ledger pins "
            f"{SOURCE_SHA256[:16]}… ({SOURCE_URL}). A downloaded binary that is not pinned is a supply "
            "chain with a friendly name: re-verify upstream, then move the pin and "
            "docs/ASSET_PROVENANCE.md together."
        )
    report.add("font bytes", problems, {"sha256": digest, "bytes": len(handle.data)})


def check_identity(handle: TtfFont | None, report: Report) -> None:
    if handle is None:
        report.add("font identity", ["no font file to read"], None)
        return
    names = handle.names()
    problems = []
    family = names.get(1, "")
    subfamily = names.get(2, "")
    if family != EXPECTED_FAMILY:
        problems.append(f"the file's name table says family {family!r}, not {EXPECTED_FAMILY!r}")
    if subfamily != EXPECTED_SUBFAMILY:
        problems.append(f"the file's name table says {subfamily!r}, not {EXPECTED_SUBFAMILY!r}")
    weight = handle.weight_class()
    if weight != EXPECTED_WEIGHT:
        problems.append(f"OS/2 weight class is {weight}, not {EXPECTED_WEIGHT}: the file name and the "
                        "face disagree about which weight ships")
    glyphs = handle.glyph_count() or 0
    if glyphs < MIN_GLYPHS:
        problems.append(f"the face carries {glyphs} glyphs, under the {MIN_GLYPHS} floor for a full "
                        "Chinese text face")
    if (handle.units_per_em() or 0) < 1000:
        problems.append(f"unitsPerEm is {handle.units_per_em()}; a hinted face this project rasterizes "
                        "at 20-34 px needs a real design space")
    report.add("font identity", problems, {
        "family": family, "subfamily": subfamily, "weight": weight, "glyphs": glyphs,
        "unitsPerEm": handle.units_per_em(), "version": names.get(5, ""),
    })


def check_licence(handle: TtfFont | None, licence_path: Path, report: Report) -> None:
    problems: list[str] = []
    text = ""
    if licence_path.exists():
        text = licence_path.read_text(encoding="utf-8")
        for marker in OFL_MARKERS:
            if marker not in text:
                problems.append(f"OFL.txt does not contain {marker!r}: the licence has to travel with "
                                "the font, not be recalled from the internet")
        head = "\n".join(text.splitlines()[:3])
        if "with Reserved Font Name" not in head:
            problems.append("the copyright line above the licence does not name the reserved font name; "
                            "that phrase is what the OFL's first clause protects, and it is why the bytes "
                            "have to stay unmodified")
        if not text.startswith("Copyright"):
            problems.append("OFL.txt does not open with the copyright line that claims the font")
    else:
        problems.append(f"{shown(licence_path)} is missing")
    if handle is not None:
        names = handle.names()
        licence_note = names.get(13, "")
        if "SIL Open Font License" not in licence_note:
            problems.append(f"the font's own name record 13 says {licence_note!r}, which does not "
                            "mention the SIL Open Font License")
        url = names.get(14, "")
        if "OFL" not in url.upper():
            problems.append(f"the font's licence URL is {url!r}, not an OFL link")
    # Unmodified is what keeps the reserved name legal to use, so it is checked rather than trusted:
    # the bytes gate above pins the upstream hash, and nothing here may rewrite a committed font.
    report.add("licence", problems, {"licence_bytes": len(text.encode('utf-8'))})


def check_coverage(scripts_dir: Path, resources_dir: Path, handle: TtfFont | None,
                   report: Report) -> None:
    if handle is None:
        report.add("coverage", ["no font file to look up"], None)
        return
    covered = handle.cmap()
    if len(covered) < MIN_COVERAGE:
        report.add("coverage", [f"only {len(covered)} codepoints could be read out of this font's cmap; "
                                "the reader understands formats 4 and 12, so an unexpected table means "
                                "the gate cannot vouch for the face"], None)
        return

    wanted: dict[str, list[str]] = {}

    def note(character: str, where: str) -> None:
        wanted.setdefault(character, []).append(where)

    for path, value in json_strings(resources_dir):
        for character in value:
            if ord(character) > 0x7E:
                note(character, shown(path))
    for path, _line, value in ui_strings(cs_files(scripts_dir)):
        for character in value:
            if ord(character) > 0x7E:
                note(character, shown(path))

    missing = sorted((code, where) for code, where in
                     ((c, wanted[c]) for c in wanted) if ord(code) not in covered)
    problems = []
    for code, where in missing[:12]:
        problems.append(f"U+{ord(code):04X} {code!r}, used by {', '.join(sorted(set(where))[:3])}, is "
                        "not in the shipped face; it would render as a tofu box")
    if len(missing) > 12:
        problems.append(f"...and {len(missing) - 12} more uncovered codepoints")
    report.add("coverage", problems, {"codepoints_requested": len(wanted), "covered": len(covered)})


def check_faces_the_ui_asks_for(scripts_dir: Path, font_dir: Path, report: Report) -> None:
    """``<b>`` on a one-weight face is not bold text, it is regular text that thinks it is bold.

    Unity synthesizes nothing for a legacy ``Text`` whose font asset is a single static weight, and the
    failure is invisible in a screenshot review of anything but the file's own name table. So either
    the weight ships as its own ``.ttf`` or the emphasis has to be size or colour, and this says which.
    """
    weights = {p.stem.lower() for p in font_dir.glob("*.ttf")}
    extra_faces = sorted(w for w in weights if not any(tag in w for tag in SHIPPED_WEIGHTS))
    offenders: list[str] = []
    for path, line, value in ui_strings(cs_files(scripts_dir)):
        for tag in STYLE_TAGS:
            if re.search(rf"<{tag}>", value):
                offenders.append(f"{shown(path)}:{line} asks for <{tag}> in {value[:48]!r}")
    problems = []
    for offender in offenders[:8]:
        problems.append(f"{offender}: the Fonts folder ships "
                        f"{', '.join(sorted(weights)) or 'nothing'}; emphasize with <size>/<color> or "
                        "add the face and record it in docs/ASSET_PROVENANCE.md")
    if len(offenders) > 8:
        problems.append(f"...and {len(offenders) - 8} more")
    report.add("faces the UI asks for", problems, {"extra_faces": extra_faces})


def check_code_uses_it(typeface_file: Path, font_dir: Path, report: Report) -> None:
    """The committed face must be the one the code asks for -- in code, not in a comment.

    The resource path is read out of the constant the class declares and matched against the files that
    actually sit in the Fonts folder, and the load call plus the role that prefers it are read the same
    way. A gate that searched the file's prose for the path would pass on a doc comment while the
    runtime kept loading Arial, and "make the checker happy by writing a sentence" is not a rule.
    """
    text = code_without_comments(typeface_file.read_text(encoding="utf-8"))
    problems: list[str] = []

    declared = re.search(r"public\s+const\s+string\s+ShippedFontResource\s*=\s*\"([^\"]+)\"\s*;", text)
    if declared is None:
        problems.append("UiTypeface declares no `public const string ShippedFontResource`, so the gate "
                        "cannot tie a runtime path to a file in the tree")
    else:
        resource = declared.group(1)
        faces = sorted(p.stem for p in font_dir.glob("*.ttf"))
        if not faces:
            problems.append("no .ttf in the Fonts folder to compare with the declared resource path")
        elif resource.rsplit("/", 1)[-1] not in faces:
            problems.append(f"UiTypeface asks for Resources/{resource}, but the Fonts folder holds "
                            f"{', '.join(faces)}; a face nothing loads is the same defect as no face")
        if "Resources.Load<Font>(ShippedFontResource)" not in text:
            problems.append("UiTypeface must load the declared constant by name -- "
                            "Resources.Load<Font>(ShippedFontResource) -- so the path cannot drift from "
                            "the file the bytes check pins")

    sans_body = re.search(r"public\s+static\s+Font\s+Sans\s*\{(.*?)\n\s{8}\}", text, re.S)
    if sans_body is None or "Shipped" not in sans_body.group(1):
        problems.append("UiTypeface.Sans does not prefer the shipped face; body text would still be an "
                        "OS question, which is the defect stage 5 was opened for")
    report.add("the code uses the font", problems)


def audit(font_dir: Path = FONT_DIR, scripts_dir: Path = SCRIPTS_DIR,
          resources_dir: Path = RESOURCES_DIR, typeface_file: Path = TYPEFACE_FILE) -> Report:
    report = Report()
    handle = check_paths(font_dir, report)
    check_bytes(handle, font_dir, report)
    check_identity(handle, report)
    check_licence(handle, font_dir / "OFL.txt", report)
    check_coverage(scripts_dir, resources_dir, handle, report)
    check_faces_the_ui_asks_for(scripts_dir, font_dir, report)
    check_code_uses_it(typeface_file, font_dir, report)
    return report


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--json", action="store_true", help="machine-readable rows")
    args = parser.parse_args(argv)

    report = audit()
    if args.json:
        print(json.dumps(report.rows, ensure_ascii=False, indent=1))
    else:
        for row in report.rows:
            detail = row.get("detail") or {}
            tail = ""
            if "covered" in detail:
                tail = f"  ({detail['codepoints_requested']} codepoints asked for, {detail['covered']} in the face)"
            elif "glyphs" in detail:
                tail = f"  ({detail['family']} {detail['subfamily']}, weight {detail['weight']}, " \
                       f"{detail['glyphs']} glyphs)"
            elif "bytes" in detail:
                tail = f"  ({detail['bytes'] / 1024 / 1024:.2f} MB, sha256 {detail['sha256'][:16]}…)"
            elif "licence_bytes" in detail:
                tail = f"  ({detail['licence_bytes']} bytes of licence beside the font)"
            print(f"[{'ok  ' if row['ok'] else 'FAIL'}] {row['check']}{tail}")
            for problem in row["problems"]:
                print(f"        - {problem}")
        print(f"font gate: {len(report.rows)} checks, {report.failures} failing")

    if report.failures:
        print("Unity-side facts this gate cannot settle: whether the Editor rewrites the hand-written "
              "TrueTypeFontImporter block, and how the face rasterizes at 20-34 px on the target "
              "display. Those are Play Mode reviews, not claims.", file=sys.stderr)
    return 1 if report.failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
