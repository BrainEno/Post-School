#!/usr/bin/env python3
"""The character half of the detail budget: what each atlas block is worth, in pixels, on screen.

docs/VISUAL_FIDELITY_PLAN.md 阶段 3 left two boxes, and the second says so in as many words -- the budget
table ("哪里 3 px、哪里 40 px") was written for the room only, because a figure's art had nothing to be
measured against while every part tiled the same square of one sheet. ``CharacterUvAtlas`` closed that, so
the arithmetic the room's marks are held to now applies to a sleeve.

One row per region, and every number in it comes from somewhere else:

  block texels     the cell rect in ``CharacterUvAtlas.cs``, at the sheet size that file declares
  where it sits     that file's ``CharacterUvBand``, turned into a height on the body by summing the rig's
                    own bone offsets -- which is also what decides which framings can see the block at all
  span on the body  the ``span`` in ``tools/texture_forge.py``'s region table; for the parts the rig can
                    measure it is recomputed from ``HumanoidRig.cs`` and the two have to agree
  feature size      the treatment's own pitch, converted: ``pitch x span / blockTexels``
  pixels           the room's camera arithmetic, through ``portrait_framing_check.framing`` for the
                    dialogue portrait and ``detail_legibility_check``'s projection for every room camera

The rules, all of which can fail:

  * a feature thinner than three pixels in **every** framing that can see the part is detail nobody sees,
    and needs a registered entry in ``classroom_layout.json > legibility.characterRegions`` -- the same
    ledger the room's thin marks are excused through, with the same conditions: a framing that can actually
    see the part, declared millimetres that match the treatment, the block size it was measured on, a
    ``why`` of at least 40 characters, and deletion once the art stops being thin;
  * the sheet has to be sampled and not stretched: at least half a texel per screen pixel through the
    closest framing that sees the part, or a texel arrives as a square;
  * a treatment may not be coarser than the part it sits on -- one stripe is not a weave;
  * the forge's span and the rig's span must agree within 50 mm, and a region's band must be a band its
    own bone weights can be found in.

Run:  python3 tools/character_detail_budget.py [--height 1080] [--json] [--markdown]
"""

from __future__ import annotations

import argparse
import functools
import json
import math
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import detail_legibility_check as room  # noqa: E402
import portrait_framing_check as portrait  # noqa: E402
import texture_forge as forge  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
RIG_FILE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"
FACTORY_FILE = ROOT / "Assets" / "Scripts" / "Character" / "SkinnedFigureFactory.cs"
ATLAS_FILE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterUvAtlas.cs"
ART_DOC = ROOT / "docs" / "CLASSROOM_ART.md"

LEGIBLE_PIXELS = room.LEGIBLE_PIXELS        # 3.0 -- the line the room's ledger is drawn at
SAMPLING_FLOOR = 0.5                        # sheet texels per screen pixel; below it a texel is a square
SPAN_TOLERANCE = 0.050                      # metres between the table's claim and the rig's own numbers
MIN_WHY = 40                                # as the room's ledger requires
HEAD_CHAIN = 1.06                           # the shell factor the portrait camera composes against

# Regions the rig can measure, and how: each one is a sum of the bones its block is weighted to, so an
# authored span becomes a claim that can be refuted instead of a number that agrees with itself.
RIG_SPANS = {
    "Head": lambda p: p["headLength"] * HEAD_CHAIN,
    "FaceMarks": lambda p: p["headLength"] * HEAD_CHAIN,
    # HairMass is the cap, so the head bone is its measure. HairStrands deliberately is not in this table:
    # it is laid over the cap and falls to the nape, and no bone records a nape, so its span stays authored
    # and the report says so rather than inventing a formula to confirm the art.
    "HairMass": lambda p: p["headLength"],
    "CoatTorso": lambda p: p["spine"][1] + p["chest"][1] + p["neck"][1],
    "Hands": lambda p: p["upperArm"][0] + abs(p["forearm"][1]) + abs(p["hand"][1]),
    "Sleeves": lambda p: p["upperArm"][0] + abs(p["forearm"][1]) + abs(p["hand"][1]),
    "Trousers": lambda p: abs(p["shin"][1]) + abs(p["foot"][1]),
    "Boots": lambda p: abs(p["shin"][1]) + abs(p["foot"][1]),
    "Buttons": lambda p: p["spine"][1] + p["chest"][1],
}

# Which bones each band's geometry is weighted to. Used only to check that a block's declared band is a
# band the factory's own weight calls agree with; the heights below are what the framing rules use.
BAND_BONES = {
    "Head": {"Head", "Neck"},
    "Chest": {"Chest", "Neck", "Spine", "Shoulder_L", "Shoulder_R"},
    "Arms": {"Shoulder_L", "Shoulder_R", "UpperArm_L", "UpperArm_R", "Forearm_L", "Forearm_R",
             "Hand_L", "Hand_R"},
    "Hips": {"Hips", "Thigh_L", "Thigh_R"},
    "Legs": {"Shin_L", "Shin_R", "Foot_L", "Foot_R"},
}


def shown(path: Path) -> str:
    try:
        return str(path.relative_to(ROOT))
    except ValueError:
        return path.name


def parse_members(text: str) -> dict:
    """``name = value`` pairs where a value is a float or one Vector3 literal.

    Two alternatives rather than one greedy pattern, because a Vector3 contains commas and a splitter that
    does not know that turns every bone into a float-parse failure.
    """
    members: dict = {}
    for name, x, y, z in re.findall(r"(\w+) = new Vector3\(\s*([\d.\-f]+)\s*,\s*([\d.\-f]+)\s*,"
                                    r"\s*([\d.\-f]+)\s*\)", text):
        members[name] = (float(x.rstrip("f")), float(y.rstrip("f")), float(z.rstrip("f")))
    for name, value in re.findall(r"(\w+) = ([\d.]+)f", text):
        members[name] = float(value)
    return members


def proportions() -> dict[str, dict]:
    """The cast's proportion tables, read off ``HumanoidRig.cs``.

    Parsed rather than duplicated because that table is the only authority on a body: a budget written
    against numbers the rig no longer uses is a budget for a person nobody builds.
    """
    text = RIG_FILE.read_text(encoding="utf-8")
    defaults = parse_members(text)
    out: dict[str, dict] = {}
    for match in re.finditer(r"public static HumanoidProportions (\w+)\(\)\s*\{(.*?)\n        \}", text, re.S):
        figure = dict(defaults)
        figure.update(parse_members(match.group(2)))
        out[match.group(1)] = figure
    if not out:
        raise SystemExit(f"{shown(RIG_FILE)}: no `public static HumanoidProportions X()` tables to read")
    missing = {name for name in ("headLength", "spine", "shin")
               for figure in out.values() if name not in figure}
    if missing:
        raise SystemExit(f"{shown(RIG_FILE)}: the parsed figures are missing {sorted(missing)}, so the "
                         "band heights below would be reading a default nobody uses")
    return out


def band_heights(figure: dict) -> dict[str, tuple[float, float]]:
    """How high each band sits on one figure, by walking the rig's own bone offsets upward.

    The chain is restated here in four lines because the C# version is a switch on strings inside a class
    that Unity compiles and Python cannot import; the offsets themselves are parsed above, so a proportion
    change moves this table with it. The band is a *range*, not a point, because whether a framing can see
    a block is answered by overlap and not by a centre: a portrait cut at the sternum still catches a
    shoulder, and that is exactly the case worth being right about.
    """
    hips = figure["hips"][1]
    spine = hips + figure["spine"][1]
    chest = spine + figure["chest"][1]
    neck = chest + figure["neck"][1]
    head = neck + figure["head"][1]
    crown = head + figure["headLength"] * HEAD_CHAIN
    shoulder = chest + figure["shoulder"][1]
    wrist = shoulder + figure["forearm"][1]
    fingertip = wrist + figure["hand"][1]
    thigh = hips + figure["thigh"][1]
    ankle = thigh + figure["shin"][1]
    toe = ankle + figure["foot"][1]
    return {
        "Head": (head, crown),
        "Chest": (spine, neck + figure["head"][1]),
        "Arms": (min(fingertip, wrist), shoulder),
        "Hips": (min(thigh, hips - figure["ankleHeight"]), hips),
        "Legs": (min(toe, ankle), thigh),
    }


def region_bones(factory_text: str) -> dict[str, set[str]]:
    """Which bones each region's geometry is weighted to, as far as the factory says.

    The lines between one ``BeginUvRegion`` and the next are the block's own claim, which is the
    difference between a shirt button and the sleeve three centimetres away. A block built through a
    weight local declared above the anchor carries no bone name in its window, so an empty window falls
    back to the enclosing method's bones -- a widening, and the only imprecision allowed here, because the
    alternative is a block that cannot be located on the body at all.
    """
    bodies = forge.method_bodies(factory_text)
    lines = factory_text.splitlines()
    methods: list[tuple[int, int, str]] = []
    for name, body in bodies.items():
        start = factory_text[:factory_text.index(body)].count("\n")
        methods.append((start, start + body.count("\n"), name))
    def owner(index: int) -> str | None:
        for first, last, name in methods:
            if first <= index < last:
                return name
        return None

    marks = [(index, found.group(1))
             for index, line in enumerate(lines)
             if (found := re.search(r"BeginUvRegion\(CharacterUvRegions\.(\w+)\)", line))]
    if not marks:
        raise SystemExit(f"{shown(FACTORY_FILE)}: no BeginUvRegion calls, so there is no atlas to budget")

    claims: dict[str, set[str]] = {}
    for position, (index, region) in enumerate(marks):
        stop = marks[position + 1][0] if position + 1 < len(marks) else len(lines)
        method = owner(index)
        if method:
            stop = min(stop, next(last for first, last, name in methods if name == method))
        window = "\n".join(lines[index:stop])
        bones = _resolve_bones(window)
        if not bones and method:
            bones = _resolve_bones(bodies[method])
        claims.setdefault(region, set()).update(bones)
    return claims


_BONE_FIELD = re.compile(r"HumanoidBones\.(\w+)")
_CONST_VALUE = re.compile(r"public const string (\w+) = \"([^\"]+)\"")


@functools.lru_cache(maxsize=1)
def _bone_constants() -> dict[str, str]:
    """``HumanoidBones.Head`` -> ``"Head"``, from the C# that defines them.

    Worth the indirection: the factory writes ``HumanoidBones.ForearmLeft`` and the rig's own string is
    ``"Forearm_L"``, and comparing a band against the C# identifier would make every check here a
    comparison between two spellings of nothing.
    """
    found: dict[str, str] = {}
    for path in (RIG_FILE, FACTORY_FILE):
        found.update({name: value for name, value in _CONST_VALUE.findall(path.read_text(encoding="utf-8"))
                      if name.endswith(("Left", "Right", "Hips", "Spine", "Chest", "Neck", "Head"))})
    return found


def _resolve_bones(text: str) -> set[str]:
    """Bone names as the rig spells them, following ``HumanoidBones.X`` through the constants table.

    Worth the indirection: the factory writes ``HumanoidBones.ForearmLeft`` and the rig's own string is
    ``"Forearm_L"``, and comparing a band against the C# identifier would make every check here a
    comparison between two spellings of nothing.
    """
    constants = _bone_constants()
    return {constants.get(name, name) for name in _BONE_FIELD.findall(text)}


def framings(layout: dict, height: float, figures: dict) -> list[dict]:
    """The cameras a figure's cloth can be seen through, with the millimetres one pixel covers.

    The room's own projection is reused rather than re-derived -- ``detail_legibility_check`` already owns
    "how wide is one pixel at this distance in this shot", and a second copy of that arithmetic is how a
    budget table starts agreeing with itself instead of with the game.
    """
    out: list[dict] = []
    shot = layout.get("dialogueShot")
    if shot:
        framed = portrait.framing(shot, portrait.classmate_head_length(RIG_FILE), height)
        crown = max(band_heights(p)["Head"][1] for p in figures.values())
        centre = crown - framed["head_shell"] / 2.0
        out.append({
            "id": "dialoguePortrait",
            "kind": "portrait",
            "mmPerPixel": framed["pixel_metres"] * 1000.0,
            "lowY": centre - framed["frame_metres"] / 2.0,
            "highY": centre + framed["frame_metres"] / 2.0,
            "distance": framed["distance"],
        })

    eye = room.camera(layout)
    fov = room.field_of_view()
    anchors = figure_anchors(layout)
    # The play camera is wherever the player walked it, so the honest number is the closest a figure can be
    # while the camera is still in the room: the front row.
    distance = min(math.dist(eye[:3], (x, 0.0, z)) for x, z in anchors)
    out.append({
        "id": "follow",
        "kind": "follow",
        "mmPerPixel": 2.0 * distance * math.tan(math.radians(fov) * 0.5) / height * 1000.0,
        "lowY": -1000.0,
        "highY": 1000.0,
        "distance": distance,
    })

    for spec in layout.get("shots", []):
        camera = spec.get("camera") or {}
        if not camera:
            continue
        eye_s = (float(camera["x"]), float(camera.get("y", 1.6)), float(camera["z"]))
        distance = min(math.dist(eye_s, (x, eye_s[1], z)) for x, z in anchors)
        frame = 2.0 * distance * math.tan(math.radians(float(spec["fov"])) * 0.5)
        out.append({
            "id": spec["id"],
            "kind": "shot",
            "mmPerPixel": frame / height * 1000.0,
            "lowY": eye_s[1] - frame / 2.0,
            "highY": eye_s[1] + frame / 2.0,
            "distance": distance,
            "subject": spec.get("subject"),
        })
    return out


def figure_anchors(layout: dict) -> list[tuple[float, float]]:
    """Where a figure can stand: every seat in the grid, plus the teacher's spot behind the podium."""
    seating = layout.get("seating") or {}
    columns = [float(v) for v in seating.get("columns", [])]
    rows = [float(v) for v in seating.get("rows", [])]
    anchors = [(x, z) for x in columns for z in rows]
    teacher = (layout.get("teacher") or {}).get("stand")
    if teacher:
        anchors.append((float(teacher["x"]), float(teacher["y"])))
    if not anchors:
        raise SystemExit(f"{shown(LAYOUT_FILE)}: no seat grid and no teacher stand, so no figure has a "
                         "position to be measured from")
    return anchors


def ledger(layout: dict) -> list[dict]:
    return ((layout.get("legibility") or {}).get("characterRegions")) or []


def measure(atlas: dict, regions: dict, figures: dict, bones: dict, frames: list[dict]) -> list[dict]:
    rows: list[dict] = []
    cellpx = atlas["sheetTexels"] / atlas["cells"]
    # The tallest figure is the worst case for every rule below: art that is adequate on a small sleeve is
    # not adequate on the biggest cast member's.
    heights: dict[str, list[tuple[float, float]]] = {band: [] for band in atlas["bands"]}
    for figure in figures.values():
        for band, range_ in band_heights(figure).items():
            if band in heights:
                heights[band].append(range_)
    for band, listed in heights.items():
        if not listed:
            raise SystemExit(f"{shown(ATLAS_FILE)}: the {band} band is used by a region but is not one "
                             "this file knows a height for, so nothing could say which camera sees it")
    bands = {band: (min(lo for lo, _ in listed), max(hi for _, hi in listed))
             for band, listed in heights.items()}
    for region in atlas["regions"]:
        name = region["name"]
        spec = regions[name]
        block_texels = min(region["w"], region["h"]) * cellpx - 2 * atlas["bleed"]
        block_long = region["h"] * cellpx - 2 * atlas["bleed"]
        measured = RIG_SPANS.get(name)
        spans = [measured(p) for p in figures.values()] if measured else [spec["span"]]
        span = max(spans)
        mm_per_texel = span * 1000.0 / block_long
        feature_mm = spec["pitch"] * mm_per_texel

        low, high = bands[region["band"]]
        # A block is one rectangle and a wrist is not a shoulder, so a band is judged by its middle: a
        # cuff whose arm reaches from hip to shoulder is not "in" a chin-up portrait, and giving it that
        # framing would let it be excused by a camera it is never in front of.
        middle = (low + high) / 2.0
        reachable = [f for f in frames if f["lowY"] <= middle <= f["highY"]]
        # The sheet only has to resolve where the game actually reads cloth close up: the atlas was cut for
        # the dialogue portrait, and every other part of a body is seen through the play camera. Holding a
        # torso to a 1.30 m portrait would demand a bigger sheet than stage 3 shipped on purpose -- the
        # plan defers 1024 to a screenshot, and this table is where that softness gets written down.
        sampling_id = "dialoguePortrait" if region["band"] == "Head" else "follow"
        sampling = next((f for f in frames if f["id"] == sampling_id), None)
        if sampling is not None and not sampling["lowY"] <= middle <= sampling["highY"]:
            sampling = None
        per_frame = []
        for frame in reachable:
            part_px = span * 1000.0 / frame["mmPerPixel"]
            per_frame.append({
                "framing": frame["id"],
                "partPx": round(part_px, 1),
                "featurePx": round(feature_mm / frame["mmPerPixel"], 2),
            })
        best = max(per_frame, key=lambda row: row["featurePx"]) if per_frame else None
        sampling_px = None
        if sampling is not None:
            sampling_px = round(block_long / (span * 1000.0 / sampling["mmPerPixel"]), 2)
        rows.append({
            "region": name,
            "surface": region["surface"],
            "band": region["band"],
            "bandY": [round(low, 3), round(high, 3)],
            # One axis, deliberately: the span the table names is the block's long side, so the millimetres
            # per texel, the feature size and the ledger's block size are all measured along it. The short
            # side is the forge's business, and texture_forge.py already refuses a treatment that cannot
            # repeat twice inside it.
            "block": f"{block_long:.0f}x{block_texels:.0f}",
            "blockTexels": round(block_long),
            "spanMetres": round(span, 3),
            "spanAuthored": spec["span"],
            "spanMeasured": measured is not None,
            "treatment": spec["treatment"],
            "pitchTexels": spec["pitch"],
            "duty": spec.get("duty", 0.25),
            "featureMm": round(feature_mm, 2),
            "bones": sorted(bones.get(name, set())),
            "framings": [frame["framing"] for frame in per_frame],
            "bestFraming": best["framing"] if best else None,
            "featurePx": best["featurePx"] if best else None,
            "partPx": best["partPx"] if best else None,
            "samplingFraming": sampling["id"] if sampling else None,
            "samplingTexelsPerPixel": sampling_px,
            "perFrame": per_frame,
        })
    return rows


def check_spans(rows: list[dict], regions: dict) -> list[str]:
    """The forge's authored span against the rig's, for the parts the rig can measure."""
    problems = []
    for row in rows:
        if not row["spanMeasured"]:
            continue
        authored = regions[row["region"]]["span"]
        if abs(authored - row["spanMetres"]) > SPAN_TOLERANCE:
            problems.append(
                f"{row['region']}: {shown(ROOT / 'tools' / 'texture_forge.py')} says {authored:.3f} m of "
                f"body, the rig builds {row['spanMetres']:.3f} m on the tallest figure (tolerance "
                f"{SPAN_TOLERANCE:.3f}). Every millimetre and pixel figure in this table is derived from "
                "that span, so a drift here turns the whole row into a guess")
    return problems


def check_bands(rows: list[dict]) -> list[str]:
    """A declared band has to be a band the block's own weight calls can be found in.

    Only for the regions whose bones the factory actually names: the rest are weighted through a variable
    handed down from a caller, and this file is not a C# evaluator. What it does catch is the mistake that
    matters -- a block that moves to another part of the body while keeping its art.
    """
    problems = []
    for row in rows:
        if not row["bones"]:
            continue
        allowed = BAND_BONES.get(row["band"])
        if allowed is None:
            problems.append(f"{row['region']}: band {row['band']!r} is not one of "
                            f"{sorted(BAND_BONES)}; the atlas and this file have to agree on the names")
            continue
        if not (set(row["bones"]) & allowed):
            problems.append(
                f"{row['region']}: the atlas files it under the {row['band']} band, but the factory weights "
                f"its geometry to {', '.join(row['bones'])}. Which camera can see this block -- and so "
                "whether its ink is a hair strand or a smudge -- is decided by the band, so one of the two "
                "is wrong")
    return problems


def check_budget(rows: list[dict], entries: list[dict], frames: list[dict]) -> tuple[list[str], list[dict]]:
    problems: list[str] = []
    reported: list[dict] = []
    by_region = {entry.get("region"): entry for entry in entries}
    frame_ids = {frame["id"] for frame in frames}

    for row in rows:
        feature = row["featurePx"]
        entry = by_region.get(row["region"])
        if not row["perFrame"]:
            problems.append(
                f"{row['region']}: no camera in {shown(LAYOUT_FILE)} frames the {row['band']} band "
                f"(it spans {row['bandY'][0]:.2f}-{row['bandY'][1]:.2f} m of height), so this block's art "
                "is being authored blind -- either the shots or the budget table has to change")
            continue
        thin = feature is None or feature < LEGIBLE_PIXELS
        if thin and entry is None:
            problems.append(
                f"{row['region']}: its {row['treatment']} is {feature} px through {row['bestFraming']}, "
                "the widest of the framings that can see it -- detail that thin is not drawn, it is "
                f"filed. Coarsen the treatment in {shown(ROOT / 'tools' / 'texture_forge.py')}'s region "
                f"table, or register it under legibility.characterRegions with a why of at least "
                f"{MIN_WHY} characters")
        elif thin:
            problems.extend(check_entry(row, entry, frame_ids))
        elif entry is not None:
            problems.append(
                f"{row['region']}: registered as thin, but it now measures {feature} px through "
                f"{row['bestFraming']}. A ledger that keeps excuses the art no longer needs is how this "
                "file ends up lying about itself -- delete the entry")
        sampling = row["samplingTexelsPerPixel"]
        if sampling is not None and sampling < SAMPLING_FLOOR:
            problems.append(
                f"{row['region']}: only {sampling} sheet texels per screen pixel through "
                f"{row['samplingFraming']}, under the {SAMPLING_FLOOR} floor -- the block is being "
                "stretched, so the ink arrives as a square. Give it more cells or coarsen the pitch")
        if row["featureMm"] > row["spanMetres"] * 1000.0:
            problems.append(
                f"{row['region']}: a {row['featureMm']} mm treatment on a "
                f"{row['spanMetres'] * 1000:.0f} mm part is one stripe, not a pattern")
        if feature is not None:
            reported.append({"region": row["region"], "framing": row["bestFraming"], "featurePx": feature,
                             "partPx": row["partPx"], "registered": entry is not None})

    for name in sorted(set(by_region) - {row["region"] for row in rows}):
        problems.append(f"legibility.characterRegions names {name!r}, which is not a region in "
                        f"{shown(ATLAS_FILE)}; a ledger is a list of debts, not a list of guesses")
    return problems, reported


def check_entry(row: dict, entry: dict, frame_ids: set[str]) -> list[str]:
    """The room's ledger contract, applied to a body part -- same conditions, same reasons.

    The framing has to be one that can see the part, because the alternative is an excuse that cites a
    camera the cloth is never in front of; and the millimetres have to match the treatment that produced
    the thinness, because otherwise the entry records what someone hoped the ink was instead of what the
    sheet says it is.
    """
    problems: list[str] = []
    framing = entry.get("framing")
    reachable = {frame["framing"] for frame in row["perFrame"]}
    if framing not in frame_ids:
        problems.append(f"{row['region']}: its entry cites framing {framing!r}, which is not a camera "
                        "this figure can be measured against")
    elif framing not in reachable:
        problems.append(f"{row['region']}: its entry cites {framing!r}, but that framing never contains "
                        f"the {row['band']} band this block sits on (it is seen through "
                        f"{', '.join(sorted(reachable)) or 'nothing'})")
    why = str(entry.get("why") or "")
    if len(why) < MIN_WHY:
        problems.append(f"{row['region']}: the entry's why is {len(why)} characters; say what the framing "
                        "is for, in enough words that a reader can disagree with it")
    declared = entry.get("featureMm")
    if declared is None:
        problems.append(f"{row['region']}: the entry does not declare featureMm, so nothing ties it to "
                        "the treatment that produced the thinness")
    elif abs(float(declared) - row["featureMm"]) > room.EXEMPTION_SIZE_TOLERANCE_MM:
        problems.append(f"{row['region']}: the entry declares {declared} mm, but "
                        f"{row['pitchTexels']}-texel {row['treatment']} on a {row['spanMetres']} m part is "
                        f"{row['featureMm']} mm. Re-measure the entry against the sheet; do not edit the "
                        "number")
    if float(entry.get("blockTexels", 0) or 0) != row["blockTexels"]:
        problems.append(f"{row['region']}: the entry was written against a "
                        f"{entry.get('blockTexels')}-texel block and the atlas now carves "
                        f"{row['blockTexels']} -- re-measure, or fix the row")
    return problems


MARKDOWN_HEADER = ("| 部位 | band | block (texel) | 身体跨度 | 纹样 | 特征尺寸 | 看得最清的取景 | 特征 px | "
                   "采样 texel/px | 台账登记 |")


def markdown(rows: list[dict], ledger_entries: list[dict]) -> str:
    registered = {entry.get("region") for entry in ledger_entries}
    lines = [MARKDOWN_HEADER, "|" + "|".join(["---"] * 10) + "|"]
    for row in rows:
        lines.append(
            f"| `{row['region']}` | {row['band']} | {row['block']} | {row['spanMetres'] * 1000:.0f} mm | "
            f"`{row['treatment']}` {row['pitchTexels']}t | {row['featureMm']:.1f} mm | "
            f"{row['bestFraming']} | {row['featurePx']} px | {row['samplingTexelsPerPixel']} | "
            f"{'是' if row['region'] in registered else ''} |")
    return "\n".join(lines)


def check_doc(rows: list[dict]) -> list[str]:
    """docs/CLASSROOM_ART.md 十二 has to carry every region, or the table is decoration.

    Same reason the room half of the budget is written down at all: a budget nobody can read is a budget
    nobody follows. Only the region names are demanded, because the prose around them is the part worth
    rewriting when the numbers move.
    """
    section = ART_DOC.read_text(encoding="utf-8").split("## 十二")[-1]
    problems = []
    for row in rows:
        if f"`{row['region']}`" not in section:
            problems.append(f"{shown(ART_DOC)} 十二 never mentions the `{row['region']}` block, so the "
                            "table the plan asked for is not actually written down")
    return problems


def main(argv: list[str] | None = None) -> int:
    # The inputs are module globals rather than arguments threaded through eight functions, so swapping
    # them here is how a test gets to see this gate fail; see the --atlas/--rig/... flags below.
    global ATLAS_FILE, RIG_FILE, FACTORY_FILE, LAYOUT_FILE, ART_DOC

    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--height", type=float, default=1080.0)
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--markdown", action="store_true", help="print the docs/CLASSROOM_ART.md table")
    # Overrides, so a test can point the gate at a mutated copy of any input it reads. A gate whose inputs
    # cannot be swapped is a gate whose failure nobody has ever seen, and this one exists to refuse things.
    parser.add_argument("--atlas", type=Path, default=ATLAS_FILE)
    parser.add_argument("--rig", type=Path, default=RIG_FILE)
    parser.add_argument("--factory", type=Path, default=FACTORY_FILE)
    parser.add_argument("--layout", type=Path, default=LAYOUT_FILE)
    parser.add_argument("--doc", type=Path, default=ART_DOC)
    args = parser.parse_args(argv)

    ATLAS_FILE, RIG_FILE, FACTORY_FILE, LAYOUT_FILE, ART_DOC = (args.atlas, args.rig, args.factory,
                                                                args.layout, args.doc)
    _bone_constants.cache_clear()

    for path in (ATLAS_FILE, RIG_FILE, FACTORY_FILE, LAYOUT_FILE, ART_DOC):
        if not path.exists():
            raise SystemExit(f"{path} does not exist; the budget reads five files (atlas, rig, factory, "
                             "layout, and the doc it pins its table into) and one of them is missing, "
                             "which is a wrong invocation and not a verdict about the art")
    layout = json.loads(LAYOUT_FILE.read_text(encoding="utf-8"))
    atlas = forge.atlas_regions(ATLAS_FILE)
    regions = forge.character_regions()
    figures = proportions()
    bones = region_bones(FACTORY_FILE.read_text(encoding="utf-8"))
    frames = framings(layout, args.height, figures)
    rows = measure(atlas, regions, figures, bones, frames)
    entries = ledger(layout)

    if args.markdown:
        print(markdown(rows, entries))
        return 0

    problems = check_spans(rows, regions)
    problems.extend(check_bands(rows))
    ledger_problems, _reported = check_budget(rows, entries, frames)
    problems.extend(ledger_problems)
    problems.extend(check_doc(rows))

    if args.json:
        print(json.dumps({"frames": frames, "rows": rows, "problems": problems}, ensure_ascii=False,
                         indent=1))
    else:
        header = (f"{'region':<12} {'band':<6} {'block':>9} {'span':>7} {'pitch':>6} {'feature':>8} "
                  f"{'widest framing':>17} {'part px':>8} {'px':>6} {'texel/px':>9}")
        print(header)
        print("-" * len(header))
        for row in rows:
            print(f"{row['region']:<12} {row['band']:<6} {row['block']:>9} "
                  f"{row['spanMetres'] * 1000:>5.0f} mm {row['pitchTexels']:>4}t "
                  f"{row['featureMm']:>6.1f}mm {str(row['bestFraming']):>17} {str(row['partPx']):>8} "
                  f"{str(row['featurePx']):>6} {str(row['samplingTexelsPerPixel']):>9}")
        print("-" * len(header))
        for frame in frames:
            print(f"  {frame['id']:<18} 1 px = {frame['mmPerPixel']:5.2f} mm at {frame['distance']:.2f} m,"
                  f" y {frame['lowY']:6.2f}..{frame['highY']:.2f} m"
                  f"  ({shown(LAYOUT_FILE)}'s own camera arithmetic)")
        print(f"  {len(entries)} thin region(s) registered in the ledger; "
              f"{sum(1 for r in rows if not r['spanMeasured'])} span(s) and "
              f"{sum(1 for r in rows if not r['bones'])} bone set(s) authored only "
              "(no rig formula for those, so they are named and not measured)")
        for problem in problems:
            print(f"  FAIL {problem}")
        if problems:
            print(f"\n{len(problems)} problem(s) in the character detail budget.")
        else:
            print("\nPASS: every atlas block is worth the pixels the framings that can see it resolve, is "
                  "sampled rather than stretched, and every thin one is registered against a camera that "
                  "pays for it.")
    return 1 if problems else 0


if __name__ == "__main__":
    raise SystemExit(main())
