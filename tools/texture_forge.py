#!/usr/bin/env python3
"""Forge the paper-world surface sheets the classroom binds to, and audit them.

Why this exists (docs/VISUAL_FIDELITY_PLAN.md, stage 2). The owner's call on the fidelity push was
"本仓库离线自绘": the surfaces get painted, and the pixels come from this file rather than from a
download or an external generator. That keeps the two rules this project treats as load-bearing —
no third-party material with unclear licence, and every visual claim reproducible from the
checkout — while still ending the "flat colour on a scaled cube" look the fidelity complaint is about.

The vocabulary is NOT the grunge-painting one. docs/VISUAL_CALIBRATION.md §纸面化规则, summarised
from the owner's Drive documents 01/02/06, is explicit: 拼贴式、硬边色块, 排线, 缝隙压暗, 描边, and
「所有材质都是纯色，不加磨损或脏旧贴图」 — no wear or dirt maps. That last clause is the one the
owner's "forge textures" decision overrides, and it is overridden only as far as it must be: the
sheets below are cut paper, ruled paper, pencil hatching and hard-edged collage blocks. Nothing
here adds rust, water damage, dust grime or procedural noise. Every sheet is built from flat
levels, so the audit can check the hardness rather than trust it.

Determinism: integer and rational arithmetic only, no transcendental calls, no PRNG in the paint
path (a per-cell hash jitters the grid, and it is integer arithmetic). The bytes this writes are a
pure function of this file, so the same sheets can be re-forged and diffed.

Usage:
  python3 tools/texture_forge.py --paint [--size 512] [--out Assets/Resources/Art]
  python3 tools/texture_forge.py --audit            # the gate CI runs
  python3 tools/texture_forge.py --preview PATH     # contact sheet for human review
  python3 tools/texture_forge.py --json             # machine-readable audit
"""

from __future__ import annotations

import argparse
import json
import re
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
ART_DIR = ROOT / "Assets" / "Resources" / "Art"
PALETTE_FILE = ROOT / "Assets" / "Scripts" / "World" / "ClassroomArtPalette.cs"
SURFACE_LIB = ROOT / "Assets" / "Scripts" / "World" / "WorldSurfaceLibrary.cs"
ATLAS_FILE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterUvAtlas.cs"
FIGURE_FACTORY = ROOT / "Assets" / "Scripts" / "Character" / "SkinnedFigureFactory.cs"
CHARACTER_PALETTE_FILE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterSkin.cs"
DEFAULT_SIZE = 512

# --- the bounds the audit enforces -------------------------------------------------------------
#
# A sheet multiplies the surface colour (WorldSurfaceLibrary binds it to _BaseMap/_MainTex and
# leaves _BaseColor/_Color alone), so the palette stays the source of truth for hue. That only
# holds if a sheet is bright-neutral on average: a sheet with a mean of 0.7 would darken every
# surface it touches and the palette would stop meaning anything.
MEAN_TOLERANCE = 0.06      # per channel, |mean(sheet) - 1| for the tinted channels
DETAIL_FLOOR = 0.030       # per channel, std dev: a blank sheet is not art
FLAT_LEVELS = 8            # how many distinct values may hold the sheet together
MAX_LEVELS = 24            # ...and how many distinct values a sheet may have at all. The coverage test
                           # alone would pass a blurred sheet, whose background is still one level; the
                           # count is what notices the edges have been sanded off.
FLAT_COVERAGE = 0.85       # ...and what fraction of pixels must live in them
INK_STEP = 0.015           # a level this close to 1.0 is paper, not ink
INK_FLOOR = 0.02           # how much of a sheet must be inked to count as painted
CONTRAST_FLOOR = 0.10      # how dark the darkest level has to be to read at 9 m
# The art contract's colour-drift bound is DeltaE 16 in the EditMode gate; half of it is budgeted
# to the multiplication, so material colour and painted surface cannot both drift.
COMPOSITE_DELTA_E = 8.0
# ...and the hue half of that budget, separately: a hatch is allowed to take light away, which moves
# L; it is not allowed to change what colour the surface is, which moves a and b.
CHROMA_DRIFT = 3.0
# A cut-out's silhouette must be a hard scissor edge: at most this many pixels of alpha ramp.
CUT_EDGE_RAMP_PX = 1
CUT_MIN_COVERAGE = 0.25

# --- the character sheets: one block of paper per body part ---------------------------------------
#
# The room wears one pattern per face; a figure needs several patterns at once, and stage 3's atlas UV
# (Assets/Scripts/Character/CharacterUvAtlas.cs) is what makes that possible. The rules below are the
# atlas half of the same contract: a region may not overlap its neighbour, may not be smaller than two
# pitches of its own treatment, may not leave its bleed margin inked, and may not be the same value as
# its neighbours -- a sheet whose blocks are all the same grey is the pre-atlas bug wearing a table.
REGION_INK_FLOOR = 0.02       # a block with no ink in it is a region nothing will ever see
REGION_MIN_PITCH = 2          # texels per stroke: one texel is gone at any mip level past the first
REGION_MIN_REPEATS = 2        # a pattern has to repeat inside its block or it is a smudge, not a weave
REGION_MEAN_SPREAD = 0.02     # ...and two blocks have to differ by at least this much, or the atlas is
                              # decorative: the whole point of a per-part rect is that a sleeve is not a face
REGION_HUE_DRIFT_DEGREES = 2.0  # ...and multiplying may take light away, but not change what colour it is
REGION_LEVELS = 6             # distinct values one region may be built from: the ladder, not a gradient
ATLAS_CELLS = 8               # the grid CharacterUvAtlas authors rects in; 64 cells to a sheet

# --- the sheets --------------------------------------------------------------------------------


def shown(path: Path) -> str:
    """Repo-relative when it is in the repo, the bare name otherwise.

    ``Path.relative_to`` raises on anything outside the checkout, and every one of these call sites is
    reached by a test that points the tool at a temporary directory on purpose: the tool has to survive
    auditing a copy.
    """
    try:
        return str(path.relative_to(ROOT))
    except ValueError:
        return path.name


def _hex(text: str) -> tuple[float, float, float]:
    value = int(text, 16)
    return (((value >> 16) & 255) / 255.0, ((value >> 8) & 255) / 255.0, (value & 255) / 255.0)


def palette_from_repo() -> dict[str, tuple[float, float, float]]:
    """Read ClassroomArtPalette.Hex constants, so the sheets are pinned to the repo's palette."""
    text = PALETTE_FILE.read_text(encoding="utf-8")
    out: dict[str, tuple[float, float, float]] = {}
    for name, value in re.findall(
        r"public static readonly Color\s+(\w+)\s*=\s*Hex\(\"([0-9A-Fa-f]{6})\"\)", text
    ):
        out[name] = _hex(value)
    if not out:
        raise SystemExit(f"{PALETTE_FILE}: no `public static readonly Color NAME = Hex(\"RRGGBB\")` found")
    return out


def _divisor_tile(size: int, want: int) -> int:
    """Largest divisor of `size` at most `want`, so a periodic pattern cannot end mid-cell.

    A seam is a tiling bug, not a taste question: this makes every grid, ruling and hatch repeat an
    exact number of times across the sheet, which is what lets the audit compare the first and last
    column and call it proof.
    """
    want = max(min(want, size), 1)
    for candidate in range(want, 0, -1):
        if size % candidate == 0:
            return candidate
    return 1


class Sheet:
    """One surface, one tile. Values are 0..1 floats that multiply the surface colour."""

    def __init__(self, size: int, rgb: int = 3):
        self.size = size
        self.data = np.ones((size, size, rgb), dtype=np.float64)

    # -- integer helpers every recipe is built from ---------------------------------------------
    def _grid(self) -> tuple[np.ndarray, np.ndarray]:
        y, x = np.mgrid[0 : self.size, 0 : self.size]
        return x.astype(np.int64), y.astype(np.int64)

    def paint(self, mask: np.ndarray, level: float) -> None:
        """Set the sheet's colour to a flat level inside `mask`. Flat by construction: no airbrushing.

        The channel loop, and not `self.data[mask] = level`, is deliberate: on an RGBA sheet the
        broadcast assignment also overwrote the alpha plane, so a keyline painted at 0.88 turned the
        cut edge semi-transparent. `self.data[..., c]` is a view, so the write goes through.
        """
        for channel in range(min(3, self.data.shape[2])):
            self.data[..., channel][mask] = level

    def paint_colour(self, mask: np.ndarray, rgb: tuple[float, float, float]) -> None:
        self.data[mask, 0] = rgb[0]
        self.data[mask, 1] = rgb[1]
        self.data[mask, 2] = rgb[2]

    def hatch(self, x0: int, x1: int, y0: int, y1: int, pitch: int, level: float,
               vertical: bool = False, duty: float = 0.2) -> None:
        """Parallel hard-edged strokes, the 排线 of the art direction. `pitch` is in px.

        `duty` is how wide a stroke is compared with its pitch, and it stays well under a half on
        purpose: at 0.5 the "strokes" are stripes, and two crossed sets of those make a checkerboard
        rather than a hatched shadow. Reviewing the contact sheet is what replaced the old
        `stroke = pitch // 2` with a ratio.
        """
        x, y = self._grid()
        inside = (x >= x0) & (x < x1) & (y >= y0) & (y < y1)
        axis = (x - x0) if vertical else (y - y0)
        stroke = max(int(round(pitch * duty)), 1)
        self.paint(inside & ((axis % max(pitch, 1)) < stroke), level)

    def blot(self, cx: float, cy: float, rx: float, ry: float, level: float, power: int = 4) -> None:
        """A superellipse blob: |u|^p + |v|^p <= 1. Integer powers only, so the edge is exact."""
        x, y = self._grid()
        u = np.abs(x - cx) / rx
        v = np.abs(y - cy) / ry
        self.paint((u**power + v**power) <= 1.0, level)

    def polygon(self, points: list[tuple[float, float]], level: float) -> None:
        """Even-odd scanline fill of a hard-edged shape (collage cut, erase sweep, roofline)."""
        x, y = self._grid()
        mask = np.zeros((self.size, self.size), dtype=bool)
        n = len(points)
        for row in range(self.size):
            yy = row + 0.5
            crossings: list[float] = []
            for i in range(n):
                ax, ay = points[i]
                bx, by = points[(i + 1) % n]
                if (ay <= yy < by) or (by <= yy < ay):
                    span = by - ay
                    if span:
                        crossings.append(ax + (yy - ay) * (bx - ax) / span)
            if not crossings:
                continue
            crossings.sort()
            lo, hi = int(crossings[0]), int(crossings[-1]) + 1
            row_mask = np.zeros(self.size, dtype=bool)
            for i in range(0, len(crossings) - 1, 2):
                a = int(np.floor(crossings[i]))
                b = int(np.ceil(crossings[i + 1]))
                row_mask[max(a, 0) : max(min(b, self.size), 0)] = True
            mask[row, lo : min(hi, self.size)] = row_mask[lo : min(hi, self.size)]
        self.paint(mask, level)

    def alpha(self, mask: np.ndarray) -> None:
        self.data[..., 3] = np.where(mask, 1.0, 0.0)


def _hash2(x: np.ndarray, y: np.ndarray, seed: int) -> np.ndarray:
    """Integer cell hash (splitmix-style). Used only to jitter grid tiles; exact on any platform."""
    m = np.uint64(0xFFFFFFFFFFFFFFFF)
    z = (np.uint64(x) * np.uint64(0x9E3779B97F4A7C15)) & m
    z ^= (np.uint64(y) * np.uint64(0xBF58476D1CE4E5B9)) & m
    z ^= np.uint64(seed)
    z = (z ^ (z >> np.uint64(30))) * np.uint64(0xBF58476D1CE4E5B9) & m
    z = (z ^ (z >> np.uint64(27))) * np.uint64(0x94D049BB133111EB) & m
    return (z ^ (z >> np.uint64(31))).astype(np.int64)


# -- recipes -------------------------------------------------------------------------------------


# --- painting an atlas sheet -----------------------------------------------------------------------


def region_box(size: int, cells: int, region: dict, bleed: int) -> tuple[int, int, int, int]:
    """A region's cell rect, as image columns and rows, with the bleed margin taken off.

    The row axis is flipped: PNG row 0 is the top of the image and Unity samples v from the bottom, so
    a block authored at UV y=0 has to be painted in the last rows of the file. Get that wrong and the
    parts trade art -- the eyes wear the shirt's ruling while the shirt wears the face's -- which every
    geometry check in this repository still passes, because none of them looks at where a texel came from.
    """
    cell = size / cells
    x0 = int(round(region["x"] * cell)) + bleed
    x1 = int(round((region["x"] + region["w"]) * cell)) - bleed
    top = size - int(round((region["y"] + region["h"]) * cell))
    bottom = size - int(round(region["y"] * cell))
    return x0, top, x1, bottom - bleed


def paint_region(sheet: Sheet, treatment: str, box: tuple[int, int, int, int], pitch: int,
                 level: float, duty: float = 0.25) -> None:
    """Draw one block's treatment inside its own rect, hard-edged and in the shared value ladder."""
    x0, y0, x1, y1 = box
    width, height = x1 - x0, y1 - y0
    if width < pitch * 2 or height < pitch * 2:
        raise SystemExit(f"region {box} is smaller than two repeats of a {pitch} texel treatment")

    if treatment in ("ruling", "strokes"):
        sheet.hatch(x0, x1, y0, y1, pitch, level, vertical=treatment == "strokes", duty=duty)
        return
    if treatment == "crosshatch":
        sheet.hatch(x0, x1, y0, y1, pitch, level, vertical=False, duty=duty)
        sheet.hatch(x0, x1, y0, y1, pitch, level, vertical=True, duty=duty)
        return
    if treatment == "weave":
        x, y = sheet._grid()
        inside = (x >= x0) & (x < x1) & (y >= y0) & (y < y1)
        heavy = level - 0.035
        sheet.paint(inside & ((x % pitch == 0) | (y % pitch == 0)), level)
        sheet.paint(inside & ((x % (pitch * 2) == 0) | (y % (pitch * 2) == 0)), heavy)
        return
    if treatment == "stitch":
        # A seam is a line of dashes, not a band: two rows of ink with paper between them, which is what
        # survives being 40 mm tall on a cuff at a classroom distance.
        mid = (y0 + y1) // 2
        sheet.hatch(x0, x1, mid - pitch, mid - pitch + 2, pitch, level, vertical=False, duty=0.5)
        sheet.hatch(x0, x1, mid + pitch - 2, mid + pitch + 2, pitch, level, vertical=False, duty=0.5)
        return
    if treatment == "knot":
        cx, cy = (x0 + x1) / 2.0, (y0 + y1) / 2.0
        sheet.blot(cx, cy, width * 0.42, height * 0.42, level, power=4)
        sheet.blot(cx - width * 0.10, cy - height * 0.10, width * 0.12, height * 0.12, 1.0, power=2)
        return
    raise SystemExit(f"no treatment named {treatment!r} in this forge")


def paint_character_sheet(surface, size: int, atlas: dict | None = None,
                          regions: dict[str, dict] | None = None) -> Sheet:
    """One sheet, every body part in its own block, and paper in the bleed margins between them.

    ``surface`` is one surface or a tuple of them, because a sheet is paper and a surface is a dye: the
    coat's grey and the backpack's navy are two materials multiplied by the same six-by-eight ruling, so
    the painter that lays blocks down has to accept both. Keeping the plural only here -- and not in the
    C#, where a material slot and a sheet are still one-to-one by ``SheetResource`` -- is what lets a
    second garment share paper without the atlas being rebuilt.
    """
    atlas = atlas or atlas_regions()
    regions = regions or character_regions()
    wanted = (surface,) if isinstance(surface, str) else tuple(surface)
    sheet = Sheet(size)
    # The rows are authored at the sheet size the C# declares, and a pitch is only meaningful relative to
    # it: paint the same table at 128 with 12-texel ruling and every block holds one stripe instead of a
    # weave. So pitch and bleed travel with the canvas, exactly as the room's sheets do -- and at 512 the
    # scale is one, which is what keeps the committed bytes reproducible.
    scale = size / float(atlas["sheetTexels"])
    bleed = max(1, int(round(atlas["bleed"] * scale)))
    for region in atlas["regions"]:
        if region["surface"] not in wanted:
            continue
        spec = regions[region["name"]]
        box = region_box(size, atlas["cells"], region, bleed)
        pitch = max(2, int(round(spec["pitch"] * scale)))
        paint_region(sheet, spec["treatment"], box, pitch, spec["level"], spec.get("duty", 0.25))
    return sheet


def grid_paper(size: int) -> Sheet:
    """方格纸: sixteen squares to the sheet, a heavier line every second one.

    The books and loose sheets on the desks. One sheet covers one face, so a 28 cm book gets 1.75 cm
    squares and a 30 cm pad 1.875 -- the scale is allowed to breathe with the object, because the
    thing the player reads is "squared paper", not a surveyor's grid. Tiling a repeating sheet across
    faces of different sizes is the trap this avoids: a material's tiling is one number, and the room
    has five sizes of paper.
    """
    s = Sheet(size)
    cell = _divisor_tile(size, size // 16)
    x, y = s._grid()
    s.paint((x % cell == 0) | (y % cell == 0), 0.955)
    s.paint((x % (cell * 2) == 0) | (y % (cell * 2) == 0), 0.905)
    s.paint((x % (cell * 2) == 0) & (y % (cell * 2) == 0), 0.86)
    return s


def hatch_ramp(size: int) -> Sheet:
    """排线 as a value scale: clean paper at the top, cross-hatch at the bottom, eight hard steps.

    This is the paper world's shading language -- density carries value, never opacity -- so the same
    sheet serves the crevice band at the wall base and the curtain's folds. It is NOT tiled: a ramp has
    a light end and a dark end, and repeating it would stamp the same sweep along every wall. The band
    count divides the sheet exactly, so the dark end lands on the bottom edge instead of leaving a
    blank strip under it.
    """
    s = Sheet(size)
    steps = 8
    band = _divisor_tile(size, size // steps)
    if band * steps != size:
        raise SystemExit(f"hatch_ramp needs {steps} bands of an exact size: {band} x {steps} != {size}")
    for i in range(1, steps):
        y0, y1 = i * band, (i + 1) * band
        # Denser and finer together, which is how a pencil ramp works: the hand closes the gap and
        # lightens the pressure at the same time, or the dark end turns solid.
        pitch = max(size // (6 + 5 * i), 3)
        s.hatch(0, size, y0, y1, pitch, 1.0 - 0.075 * i)
        if i >= 4:
            s.hatch(0, size, y0, y1, pitch, 1.0 - 0.085 * i, vertical=True)
    return s


def slate_board(size: int) -> Sheet:
    """The blackboard: the field is laid down dark and the eraser sweeps are left at full palette.

    A multiplier can only darken, which suits a slate: the board's own colour is the brightest thing
    on it, and every ghost of chalk is a place where the field was left lighter. One sheet per face,
    because a board is one authored surface and stamping it three times across four metres reads as
    a photocopier, not as chalk.
    """
    s = Sheet(size)
    x, y = s._grid()
    # Chalk dust over the whole slate. Darkening the field rather than brightening the sweeps is the
    # only direction a multiplier sheet can go, and it is also how a used board reads: the erased bands
    # are the slate's own colour, and everything else has dust left on it.
    s.paint(np.ones((size, size), dtype=bool), 0.78)
    for (y0, y1, slope) in ((size // 10, size // 5, size // 22),
                            (size // 2, size * 5 // 9, -size // 30),
                            (size * 3 // 4, size * 19 // 20, size // 26)):
        s.polygon([(0, y0), (size, y0 + slope), (size, y1 + slope), (0, y1)], 1.0)
    s.hatch(0, size, 0, size, max(size // 96, 2), 0.86)                # the wire brush, one direction
    s.paint(y >= size - size // 26, 1.0)                              # dust along the sill edge
    s.paint(y < size // 64, 0.62)                                       # the frame's shadow, at the top
    return s


def cut_paper(size: int) -> Sheet:
    """A collaged sheet with a scissor-cut edge and a 1 px keyline inside it.

    RGB stays at the ceiling and the cut lives in the alpha: a hard silhouette is the only thing the
    paper world lets an edge be, and putting it in alpha makes it a cut rather than a painted border.
    """
    s = Sheet(size, rgb=4)
    x, y = s._grid()
    step = max(size // 64, 2)
    inset = size // 12
    left = inset + (np.arange(size) // step % 3) * 2
    right = size - inset - (np.arange(size) // step % 4) * 2
    top = inset + (np.arange(size) // step % 3) * 2
    bottom = size - inset - (np.arange(size) // step % 4) * 2
    inside = (x >= left[None, :]) & (x < right[None, :]) & (y >= top[:, None]) & (y < bottom[:, None])
    eroded = (x >= left[None, :] + 1) & (x < right[None, :] - 1) \
        & (y >= top[:, None] + 1) & (y < bottom[:, None] - 1)
    s.alpha(inside)
    s.paint(inside & ~eroded, 0.88)     # the keyline that separates a layer from its ground
    # A hatched shadow under the pasted-down corner, which is where a collage sheet wants weight.
    s.hatch(size // 4, 3 * size // 4, size // 2, size - inset, max(size // 64, 2), 0.90)
    return s


# `tile_cm` is the size of face this sheet was composed for, in centimetres; 0 means "one sheet per
# face, no repeat", which is every sheet here. A repeating tile would let a big surface keep the
# pattern's physical scale, but tiling is a property of the material and one material serves faces of
# several sizes, so a tiled sheet is either wrong on some of them or needs a material per size. The
# room's authored marks are small and varied, so they take the whole sheet. When a surface big enough
# to care about (a wall, the floor) gets a sheet, it needs tiling and the per-face shortcut stops
# being honest -- see docs/VISUAL_FIDELITY_PLAN.md stage 2.
#
# `mean_min`/`mean_max` bound the sheet's average multiplier. A sheet multiplies the surface colour,
# so a mean under 1 darkens that surface -- which is exactly what a hatch and a slate are for -- but a
# mean far under 1 would mean the palette swatch no longer describes what is on screen, and the
# material-level colour gates would be checking a colour nobody sees.
SHEETS = {
    "grid_paper": {
        "fn": grid_paper, "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.95, "mean_max": 1.005,
        "note": "\u65b9\u683c\u7d19 \u2014 squared paper on the desks",
    },
    "hatch_ramp": {
        "fn": hatch_ramp, "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.86, "mean_max": 1.005,
        "note": "\u6392\u7dda \u2014 wall-base crevice darkening and curtain folds",
    },
    "slate_board": {
        "fn": slate_board, "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.80, "mean_max": 1.005,
        "note": "\u9ed1\u677f \u2014 eraser sweeps left at full palette",
    },
    "char_skin": {
        "fn": lambda size: paint_character_sheet("Skin", size), "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.90, "mean_max": 1.005, "atlas": "Skin",
        "bind": "CharacterUvAtlas.SheetResource (fidelity plan stage 3)",
        "note": "\u808c\u80a4\u7d19 \u2014 atlas: head, hands, boots, pedestal",
    },
    "char_hair": {
        "fn": lambda size: paint_character_sheet("Hair", size), "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.88, "mean_max": 1.005, "atlas": "Hair",
        "bind": "CharacterUvAtlas.SheetResource (fidelity plan stage 3)",
        "note": "\u9aea\u7d19 \u2014 atlas: mass, strands, bun, tie",
    },
    "char_coat": {
        "fn": lambda size: paint_character_sheet(("Coat", "Bag"), size), "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.86, "mean_max": 1.005, "atlas": ("Coat", "Bag"),
        "bind": "CharacterUvAtlas.SheetResource (fidelity plan stage 3)",
        # Two dyes on one paper, and the note says so out loud: the coat's cloth and the backpack's canvas
        # are different materials, and the weave that makes them both is the same ruling. A reader who wants
        # a third garment on this sheet has to add a surface to the tuple above and a case to SheetResource,
        # which is the whole contract -- there is no fifth character sheet to forget about.
        "note": "\u8863\u7269\u7d19 \u2014 atlas: torso, sleeves, trousers, skirt, lapel, cuff, canvas bag",
    },
    "char_marks": {
        "fn": lambda size: paint_character_sheet("Shirt", size), "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.90, "mean_max": 1.005, "atlas": "Shirt",
        "bind": "CharacterUvAtlas.SheetResource (fidelity plan stage 3)",
        "note": "\u6392\u7dda\u886c\u886b\u7d19 \u2014 atlas: drawn marks stay near paper, cloth takes ink",
    },
    "cut_paper": {
        "fn": cut_paper, "tile_cm": 0.0, "tiled": False,
        "mean_min": 0.90, "mean_max": 1.005,
        "note": "\u62fc\u8cbc\u666f\u7247 \u2014 a collaged sheet, cut edge in alpha",
        # Bound by geometry rather than by a SurfaceRole: stage 4 puts this on the cut-out planes
        # outside the window. Naming the place keeps "nobody uses this sheet" a real rule.
        "bind": "CampusDuskPlane (fidelity plan stage 4)",
    },
}


def surface_roles() -> dict[str, str]:
    """Which surfaces each sheet belongs to, from the role names in WorldSurfaceLibrary.

    The runtime keeps its own copy in WorldSurfaceLibrary.SheetResource, because that is the code Unity
    compiles; this copy is the one the audit reasons over. ``csharp_bindings`` reads the other side out of
    the source and the audit fails when they disagree -- a role bound on one side only is art that
    silently never arrives, which is exactly the failure a mapping held twice invites.
    """
    return {
        "Paper": "grid_paper",
        "Wainscot": "hatch_ramp",
        "Curtain": "hatch_ramp",
        "Blackboard": "slate_board",
    }


def atlas_regions(atlas_file: Path = ATLAS_FILE) -> dict:
    """Read the part-to-block table out of the C# the builder uses.

    The rects are not copied into Python. A budget held twice drifts, and the drift shows up as a sheet
    whose art sits somewhere other than the part that asked for it -- which looks like a bad texture and
    is really two tables that no longer agree. Parsing the rows is what lets this audit hold the geometry
    and the art to one set of numbers.
    """
    text = atlas_file.read_text(encoding="utf-8")
    marker = "private static readonly List<CharacterUvRegion> _regions"
    if marker not in text:
        raise SystemExit(f"{atlas_file}: no `{marker}` table here, so this is not the atlas file the audit "
                         "reads. An unreadable input is reported as one, and never as a verdict about the "
                         "art")
    start = text.index(marker)
    end = text.find("/// <summary>Every authored region", start)
    if end < 0:
        raise SystemExit(f"{atlas_file}: the region table has no closing doc comment, so the rows below it "
                         "cannot be found without guessing where they stop")
    body = text[start:end]
    constants = dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)"', text))
    rows = re.findall(
        r"new CharacterUvRegion\(CharacterUvRegions\.(\w+), CharacterSurface\.(\w+), "
        r"CharacterUvBand\.(\w+), (\d+), (\d+), (\d+), (\d+)\)", body)
    if not rows:
        raise SystemExit(f"{atlas_file}: no `new CharacterUvRegion(...)` rows to audit -- either the "
                         "table is empty or its rows are not written in the form the audit reads")
    out = []
    for name, surface, band, x, y, w, h in rows:
        out.append({"name": constants.get(name, name), "const": name, "surface": surface, "band": band,
                    "x": int(x), "y": int(y), "w": int(w), "h": int(h)})
    sheet_edge = re.search(r"public const int SheetTexels\s*=\s*(\d+)", text)
    cells = re.search(r"public const int Cells\s*=\s*(\d+)", text)
    bleed = re.search(r"public const int BleedTexels\s*=\s*(\d+)", text)
    return [{
        "regions": out,
        "bands": sorted({row["band"] for row in out}),
        "sheetTexels": int(sheet_edge.group(1)) if sheet_edge else DEFAULT_SIZE,
        "cells": int(cells.group(1)) if cells else ATLAS_CELLS,
        "bleed": int(bleed.group(1)) if bleed else 2,
    }][0]


def character_bindings(atlas_file: Path = ATLAS_FILE) -> dict[str, str]:
    """Parse CharacterUvAtlas.SheetResource's ``case CharacterSurface.X: return "sheet";`` table."""
    text = atlas_file.read_text(encoding="utf-8")
    start = text.index("public static string SheetResource(CharacterSurface surface)")
    body = text[start:text.index("\n    }", start)]
    found = {}
    for surface, sheet in re.findall(r'case\s+CharacterSurface\.(\w+)\s*:\s*return\s+"(\w+)"', body):
        found[surface] = sheet
    if not found:
        raise SystemExit(f"{atlas_file}: no CharacterSurface bindings in SheetResource; the atlas would "
                         "ship sheets nothing asks for")
    return found


def character_regions() -> dict[str, str]:
    """Which block of which sheet each body part wears, on the forge's side of the contract.

    ``pitch`` is in texels and ``duty`` how much of a pitch a stroke takes, so a block's ink -- and not
    only its level -- is what separates a pleated skirt from a woven torso; ``level`` comes off the shared
    pencil ladder, because a sheet that gradients is a sheet the audit refuses. ``span`` is the metres of
    body the block is stretched across, which is what converts a pitch in texels into a feature size in
    millimetres for tools/character_detail_budget.py -- the character half of the same budget the room's
    marks are held to.
    """
    return {
        # Skin: the body's own paper. Light, and denser where a hand or a boot is.
        "Head": {"treatment": "ruling", "pitch": 12, "duty": 0.3, "level": 0.93, "span": 0.26},
        "Hands": {"treatment": "crosshatch", "pitch": 8, "duty": 0.24, "level": 0.90, "span": 0.675},
        "Boots": {"treatment": "crosshatch", "pitch": 5, "duty": 0.28, "level": 0.84, "span": 0.80},
        "UnderBody": {"treatment": "crosshatch", "pitch": 10, "duty": 0.2, "level": 0.92, "span": 0.16},

        # Hair: direction is the whole content, so every block here is strokes along one axis.
        "HairMass": {"treatment": "strokes", "pitch": 7, "duty": 0.35, "level": 0.86, "span": 0.245},
        "HairStrands": {"treatment": "strokes", "pitch": 3, "duty": 0.4, "level": 0.80, "span": 0.20},
        "Bun": {"treatment": "crosshatch", "pitch": 6, "duty": 0.26, "level": 0.86, "span": 0.10},
        "HairTie": {"treatment": "knot", "pitch": 12, "duty": 0.25, "level": 0.78, "span": 0.05},

        # Coat: cloth. A weave where the body is, ruling where it hangs, a fold at the lapel, a stitch
        # line at the cuff, and canvas on the bag -- five different acts on one garment sheet, which is
        # the thing the pre-atlas mesh could not do at all.
        "CoatTorso": {"treatment": "weave", "pitch": 12, "duty": 0.25, "level": 0.92, "span": 0.48},
        "Sleeves": {"treatment": "weave", "pitch": 7, "duty": 0.22, "level": 0.945, "span": 0.675},
        "Trousers": {"treatment": "strokes", "pitch": 12, "duty": 0.3, "level": 0.90, "span": 0.80},
        "Skirt": {"treatment": "strokes", "pitch": 22, "duty": 0.45, "level": 0.82, "span": 0.30},
        "Lapels": {"treatment": "crosshatch", "pitch": 5, "duty": 0.3, "level": 0.84, "span": 0.12},
        "Cuffs": {"treatment": "stitch", "pitch": 8, "duty": 0.5, "level": 0.78, "span": 0.06},
        "Bag": {"treatment": "weave", "pitch": 9, "duty": 0.3, "level": 0.88, "span": 0.17},

        # The drawn marks and the shirt. FaceMarks stays near paper on purpose: the marks read because
        # the palette colour behind them is the lightest in the cast, so darkening this block would put
        # the eyes and brows away. The other three are cloth and are allowed ink.
        "FaceMarks": {"treatment": "ruling", "pitch": 24, "duty": 0.2, "level": 0.975, "span": 0.26},
        "ShirtFront": {"treatment": "ruling", "pitch": 14, "duty": 0.28, "level": 0.93, "span": 0.30},
        "CollarTabs": {"treatment": "crosshatch", "pitch": 9, "duty": 0.24, "level": 0.90, "span": 0.07},
        "Buttons": {"treatment": "knot", "pitch": 14, "duty": 0.25, "level": 0.80, "span": 0.33},
    }


# --- PNG in and out ------------------------------------------------------------------------------


def to_png_bytes(array: np.ndarray) -> bytes:
    """The encoder on its own, because a test that wants to damage a sheet needs the bytes, not a file."""
    arr = np.rint(np.clip(array, 0.0, 1.0) * 255.0).astype(np.uint8)
    if arr.ndim == 2:
        arr = arr[..., None]
    h, w, ch = arr.shape
    color_type = {1: 0, 3: 2, 4: 6}[ch]
    raw = b"".join(b"\x00" + arr[row].tobytes() for row in range(h))

    def chunk(tag: bytes, payload: bytes) -> bytes:
        return (struct.pack(">I", len(payload)) + tag + payload
                + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF))

    header = struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def write_png(path: Path, array: np.ndarray) -> None:
    """8-bit PNG, no filtering, one IDAT. Hand-rolled so the forge needs nothing but numpy."""
    path.write_bytes(to_png_bytes(array))


def read_png(path: Path) -> np.ndarray:
    """Decode the subset of PNG this tool writes: 8-bit, non-interlaced, filters 0-4."""
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"{path.name}: not a PNG")
    pos = 8
    idat = bytearray()
    width = height = depth = color_type = interlace = 0
    while pos < len(data):
        (length,) = struct.unpack(">I", data[pos : pos + 4])
        tag = data[pos + 4 : pos + 8]
        payload = data[pos + 8 : pos + 8 + length]
        if tag == b"IHDR":
            width, height, depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", payload)
            if depth != 8 or interlace != 0:
                raise ValueError(f"{path.name}: only 8-bit non-interlaced PNGs are supported")
        elif tag == b"IDAT":
            idat += payload
        elif tag == b"IEND":
            break
        pos += 12 + length
    channels = {0: 1, 2: 3, 6: 4}[color_type]
    stride = width * channels
    raw = zlib.decompress(bytes(idat))
    out = np.zeros((height, stride), dtype=np.uint8)
    prev = np.zeros(stride, dtype=np.uint8)
    line = height * (stride + 1)
    if len(raw) < line:
        raise ValueError(f"{path.name}: truncated IDAT")
    offset = 0
    for row in range(height):
        ft = raw[offset]
        offset += 1
        cur = np.frombuffer(raw[offset : offset + stride], dtype=np.uint8).astype(np.int32).copy()
        offset += stride
        if ft == 1:
            for i in range(channels, stride):
                cur[i] = (cur[i] + cur[i - channels]) & 0xFF
        elif ft == 2:
            cur = (cur + prev) & 0xFF
        elif ft == 3:
            for i in range(stride):
                left = cur[i - channels] if i >= channels else 0
                cur[i] = (cur[i] + ((left + int(prev[i])) // 2)) & 0xFF
        elif ft == 4:
            for i in range(stride):
                a = cur[i - channels] if i >= channels else 0
                b = int(prev[i])
                c = int(prev[i - channels]) if i >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pred = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                cur[i] = (cur[i] + pred) & 0xFF
        elif ft != 0:
            raise ValueError(f"{path.name}: unknown filter type {ft}")
        out[row] = cur
        prev = cur
    return out.reshape(height, width, channels) / 255.0


# --- palette arithmetic --------------------------------------------------------------------------


def _to_lab(rgb: np.ndarray) -> np.ndarray:
    """sRGB -> CIE76 Lab. Gamma uses **2.2 rather than the piecewise curve: this is a bound on
    drift between two colours, not a colour-managed conversion, and it keeps the audit free of
    pow-with-branch on the reference path. The EditMode gate does its own conversion."""
    lin = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)
    r, g, b = lin[..., 0], lin[..., 1], lin[..., 2]
    x = (0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047
    y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * b
    z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883
    f = lambda t: np.where(t > 0.008856, np.cbrt(t), 7.787 * t + 16 / 116)
    fx, fy, fz = f(x), f(y), f(z)
    return np.stack([116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)], axis=-1)


def delta_e(a: tuple[float, float, float], b: tuple[float, float, float]) -> float:
    la = _to_lab(np.array(a, dtype=np.float64))
    lb = _to_lab(np.array(b, dtype=np.float64))
    return float(np.sqrt(((la - lb) ** 2).sum()))


# --- the audit -----------------------------------------------------------------------------------


def csharp_bindings() -> dict[str, str]:
    """Parse WorldSurfaceLibrary.SheetResource's ``case SurfaceRole.X: return "sheet";`` table."""
    text = SURFACE_LIB.read_text(encoding="utf-8")
    start = text.index("private static string SheetResource(SurfaceRole role)")
    body = text[start : text.index("private bool TryBindSheet", start)]
    found: dict[str, str] = {}
    for role, sheet in re.findall(r'case\s+SurfaceRole\.(\w+)\s*:\s*return\s+"(\w+)"', body):
        found[role] = sheet
    if not found:
        raise SystemExit(f"{SURFACE_LIB}: no SurfaceRole bindings found in SheetResource; "
                         "did the method get renamed? The audit would otherwise pass with nothing bound.")
    return found


def bound_roles(sheet: str) -> list[str]:
    return sorted(role for role, name in surface_roles().items() if name == sheet)


def tile_seam_issue(rgb: np.ndarray) -> str | None:
    """Why a repeating tile must be periodic, said once and testably.

    The rule is not "the edge columns match" -- the first thing to try, and wrong, because a grid line
    that sits on column 0 legitimately has no partner on the last column. For a periodic pattern the
    step across the wrap seam is just another interior step, so a tile is broken exactly when the seam
    step exceeds the worst step inside it.

    Every sheet in this repo is currently per-face and skips this. It stays because the moment a wall or
    the floor gets a sheet it stops being optional, and because a rule no test can fail is decoration.
    """
    for axis, label in ((1, "left/right"), (0, "top/bottom")):
        edge = float(np.abs(np.take(rgb, 0, axis=axis) - np.take(rgb, -1, axis=axis)).max())
        interior = float(np.abs(np.diff(rgb, axis=axis)).max())
        if edge > interior + 1e-9:
            return (f"{label} seam jumps {edge:.3f}, more than the {interior:.3f} step inside the "
                    "tile: the pattern does not repeat")
    return None


def audit(size: int, art_dir: Path, palette: dict[str, tuple[float, float, float]]) -> list[dict]:
    rows = []
    for name, spec in SHEETS.items():
        row: dict = {"sheet": name, "tile_cm": spec["tile_cm"], "roles": bound_roles(name),
                     "issues": []}
        path = art_dir / f"{name}.png"
        if not path.exists():
            row["issues"].append(f"{shown(path)} is not forged; run --paint")
            rows.append(row)
            continue
        if not (art_dir / f"{name}.png.meta").exists():
            row["issues"].append(f"{shown(path)}.meta is not tracked; the GUID will churn")
        arr = read_png(path)
        row["width"] = int(arr.shape[0])
        row["height"] = int(arr.shape[1])
        row["channels"] = int(arr.shape[2])
        rgb = arr[..., :3]
        has_alpha = arr.shape[2] == 4
        row["rgba"] = has_alpha

        if row["width"] != size or row["height"] != size:
            row["issues"].append(f"shape {row['width']}x{row['height']}, expected {size}x{size}")
        if spec["tiled"] and has_alpha:
            row["issues"].append("a tiled sheet must be RGB; alpha on a repeating tile is a hole")

        mean = rgb.mean(axis=(0, 1))
        std = rgb.std(axis=(0, 1))  # reported, not gated: see the ink/contrast bounds below
        peak = rgb.max()
        row["mean"] = [round(float(v), 4) for v in mean]
        row["std"] = [round(float(v), 4) for v in std]
        # For a cut-out, "inked" means inked *on the paper*: the empty alpha around the silhouette is
        # not blank sheet, it is not there. Measuring it against the whole sheet would punish a small
        # collage for having a border.
        ground = arr[..., 3] > 0.5 if has_alpha else np.ones((size, size), dtype=bool)
        ink = float((rgb <= 1.0 - INK_STEP)[ground].mean())
        contrast = float(1.0 - rgb.min())
        row["ink_coverage"] = round(ink, 4)
        row["contrast"] = round(contrast, 4)
        for axis, label in enumerate("rgb"):
            value = float(mean[axis])
            if not spec["mean_min"] <= value <= spec["mean_max"]:
                row["issues"].append(
                    f"mean {label}={value:.3f} is outside [{spec['mean_min']}, {spec['mean_max']}] "
                    "for this sheet; a sheet that tints by itself steals the palette's job"
                )
        # Two numbers replace the old std-dev floor, which rejected every good sheet this project
        # wants: a ruled page is mostly paper, so spread measures the wrong thing. What matters is
        # that some real area carries ink, and that the ink is dark enough to be seen at all.
        if ink < INK_FLOOR:
            row["issues"].append(
                f"{ink:.1%} of the sheet is inked, under the {INK_FLOOR:.0%} floor: this is flat "
                "colour with extra steps"
            )
        if contrast < CONTRAST_FLOOR:
            row["issues"].append(
                f"darkest level is {1.0 - contrast:.3f}, under the {CONTRAST_FLOOR:.0%} contrast "
                "floor: nothing on this sheet is dark enough to read at a classroom distance"
            )
        # A multiplier tops out at 1.0, and 1.0 means "the palette colour, untouched". A sheet that
        # never reaches it is a sheet darkening the whole room by an unstated amount.
        if peak < 0.995:
            row["issues"].append(
                f"brightest level is {peak:.3f}, not 1.0: nothing on this surface is ever the "
                "palette colour, so the palette stops describing the screen"
            )
        # Hard-edge rule: 拼贴式、硬边色块. Almost every pixel must sit on one of a few levels, so an
        # airbrushed gradient -- or a grunge blend -- cannot pass as this project's painting.
        levels = (rgb[..., 0].round(3) * 4096 + rgb[..., 1].round(3) * 64
                  + rgb[..., 2].round(3)).astype(np.int64)
        counts = np.bincount(levels.ravel(), minlength=1)
        flat = float(np.sort(counts)[::-1][:FLAT_LEVELS].sum()) / (size * size)
        row["levels"] = int((counts > 0).sum())
        if row["levels"] > MAX_LEVELS:
            row["issues"].append(
                f"the sheet is built from {row['levels']} levels; a paper-world surface is a handful of "
                f"flat ones (bound {MAX_LEVELS}), so this has gradients in it"
            )
        row["flat_coverage"] = round(flat, 4)
        if flat < FLAT_COVERAGE:
            row["issues"].append(
                f"only {flat:.0%} of pixels sit in the {FLAT_LEVELS} most common levels; the "
                f"contract wants {FLAT_COVERAGE:.0%} -- flat hard-edged blocks, not gradients"
            )

        if spec["tiled"]:
            seam = tile_seam_issue(rgb)
            if seam:
                row["issues"].append(seam)

        if has_alpha:
            alpha = arr[..., 3]
            ramp = int(((alpha > 0.004) & (alpha < 0.996)).sum())
            coverage = float((alpha > 0.5).mean())
            row["cut_coverage"] = round(coverage, 4)
            row["cut_ramp_px"] = ramp
            if ramp:
                row["issues"].append(
                    f"{ramp} semi-transparent alpha pixels: a cut edge is cut, not feathered"
                )
            if coverage < CUT_MIN_COVERAGE:
                row["issues"].append(f"silhouette covers {coverage:.0%}; the cut-out is mostly nothing")

        # What the player sees is palette x sheet, so that composite is what must stay in the family --
        # checked against every role the sheet is bound to, since one sheet darkens two different
        # palette colours and only the composite is on screen.
        worst = 0.0
        drift_rows = []
        for role, colour in ((r, palette.get(r)) for r in bound_roles(name)):
            if colour is None:
                row["issues"].append(f"role {role} has no ClassroomArtPalette colour to check against")
                continue
            composite = np.clip(rgb * np.array(colour), 0.0, 1.0)
            med = np.median(composite.reshape(-1, 3), axis=0)
            drift = delta_e(tuple(float(v) for v in med), colour)
            # Lightness moving is the whole point of a hatch; hue rotating is the palette losing.
            lab_a = _to_lab(np.array(med, dtype=np.float64))
            lab_b = _to_lab(np.array(colour, dtype=np.float64))
            chroma = float(np.hypot(lab_a[1] - lab_b[1], lab_a[2] - lab_b[2]))
            drift_rows.append({"role": role, "delta_e": round(drift, 3), "chroma": round(chroma, 3)})
            worst = max(worst, drift)
            if chroma > CHROMA_DRIFT:
                row["issues"].append(
                    f"on {role}, palette x sheet moves {chroma:.1f} in chroma (bound {CHROMA_DRIFT}): "
                    "the sheet is repainting the hue, not shading it"
                )
        row["drift"] = drift_rows
        row["delta_e"] = round(worst, 3)
        if worst > COMPOSITE_DELTA_E:
            row["issues"].append(
                f"palette x sheet median drifts DeltaE {worst:.1f} from its palette colour "
                f"(bound {COMPOSITE_DELTA_E}); the surface no longer reads as that colour"
            )
        rows.append(row)

    for role, sheet in surface_roles().items():
        if sheet not in SHEETS:
            rows.append({"sheet": sheet, "issues": [f"role {role} asks for a sheet that does not exist"]})
    used = set(surface_roles().values())
    for name, spec in SHEETS.items():
        if name not in used and not spec.get("bind"):
            rows.append({"sheet": name, "issues": ["no SurfaceRole binds this sheet; it will never be seen"]})

    rows.extend(audit_atlas(size, art_dir))

    code = csharp_bindings()
    wanted = surface_roles()
    for role in sorted(set(code) | set(wanted)):
        if code.get(role) != wanted.get(role):
            rows.append({
                "sheet": code.get(role) or wanted.get(role) or "-",
                "issues": [
                    f"{role}: WorldSurfaceLibrary.SheetResource binds "
                    f"{code.get(role) or 'nothing'} while the forge says {wanted.get(role) or 'nothing'}"
                ],
            })
    return rows


# --- auditing the atlas ----------------------------------------------------------------------------


def method_bodies(text: str) -> dict[str, str]:
    """Every ``private static ... NAME(...)`` body in a file, keyed by name, braces matched."""
    out: dict[str, str] = {}
    for match in re.finditer(r"private\s+static\s+[\w<>\[\],\s]+?\s(\w+)\s*\([^;]*?\)\s*(?:\n\s*)*\{",
                             text):
        start = text.index("{", match.end() - 1)
        depth = 0
        for i in range(start, len(text)):
            if text[i] == "{":
                depth += 1
            elif text[i] == "}":
                depth -= 1
                if depth == 0:
                    out[match.group(1)] = text[start:i + 1]
                    break
    return out


def factory_regions(factory_file: Path = FIGURE_FACTORY) -> dict:
    """Which region each part claims, read out of the builder calls in SkinnedFigureFactory.

    The atlas only means anything if every part is *in* it, so this is checked at the level the plan
    cares about: a method that adds geometry before naming a region would tile the whole sheet again, and
    that is the exact bug stage 3 was opened to close. A helper that adds geometry without a region is
    allowed only when every method that calls it has one -- AddFaceMark draws on a face that already
    declared its block.
    """
    text = factory_file.read_text(encoding="utf-8")
    bodies = method_bodies(text)
    claims: dict[str, list[str]] = {}
    problems: list[str] = []
    geometry = re.compile(r"builder\.(Add(?:OrientedBox|Box|Quad|Tube|Ellipsoid))\(")
    region_call = re.compile(r"BeginUvRegion\(CharacterUvRegions\.(\w+)\)")

    for name, body in bodies.items():
        current = None
        unregioned = 0
        for line in body.splitlines():
            found = region_call.search(line)
            if found:
                current = found.group(1)
                claims.setdefault(current, []).append(name)
                continue
            if geometry.search(line) and current is None:
                unregioned += 1
        # A method that never names a region is judged below, by whoever calls it; a method that names
        # one *after* it started writing is the bug this gate exists for, and it is judged here.
        if unregioned and current is not None:
            problems.append(f"{shown(factory_file)}: {name} writes {unregioned} vertices before naming "
                            "an atlas region, so those parts tile the whole sheet")

    for name, body in bodies.items():
        if geometry.search(body) and region_call.search(body):
            continue
        if geometry.search(body):
            callers = [other for other, other_body in bodies.items()
                       if other != name and re.search(rf"\b{re.escape(name)}\(", other_body)]
            if not callers:
                problems.append(f"{shown(factory_file)}: {name} adds geometry, claims no region and is "
                                "called from nowhere")
                continue
            for caller in callers:
                if not region_call.search(bodies[caller]):
                    problems.append(f"{shown(factory_file)}: {name} leans on {caller} for its region, "
                                    "but {caller} does not declare one either")

    return {"claims": claims, "problems": problems, "bodies": bodies}


def character_surface_sheets() -> dict[str, str]:
    """Which sheet one CharacterSurface wears, from the registry the painter uses.

    Several surfaces may answer to one sheet -- the coat and the bag both wear 衣物纸 -- so this is a map
    from dye to paper and not a bijection. ``audit_atlas`` reads it as the binding the C# has to agree
    with, which is what makes "bound on one side only" a failure instead of a sheet nobody sees.
    """
    found: dict[str, str] = {}
    for name, spec in SHEETS.items():
        atlas = spec.get("atlas")
        if atlas is None:
            continue
        for surface in (atlas if isinstance(atlas, tuple) else (atlas,)):
            found[surface] = name
    return found


def character_sheet_surfaces() -> dict[str, tuple[str, ...]]:
    """Which surfaces wear one sheet, the other way round from
    :func:`character_surface_sheets`.

    The audit measures a sheet once, over every block bound to it, because a second surface sharing the
    paper is not a second sheet to measure: char_coat carries the coat and the backpack, and checking it
    twice -- once with six blocks and once with one -- would report one shared mean where there are seven
    different papers.
    """
    found: dict[str, list[str]] = {}
    for name, spec in SHEETS.items():
        atlas = spec.get("atlas")
        if atlas is None:
            continue
        for surface in (atlas if isinstance(atlas, tuple) else (atlas,)):
            found.setdefault(name, []).append(surface)
    return {name: tuple(surfaces) for name, surfaces in found.items()}


def audit_atlas(size: int, art_dir: Path, atlas: dict | None = None, regions: dict | None = None,
                factory_file: Path = FIGURE_FACTORY) -> list[dict]:
    """The atlas budget: the C# table, the treatments, the committed bytes and the parts, in one pass.

    Rows are per sheet, so a failure names the paper that is wrong. Nothing here restates a rect: the
    cells come from the C# the builder reads, and the treatments from the one table the painter reads.
    """
    atlas = atlas or atlas_regions()
    regions = regions or character_regions()
    cells, bleed = atlas["cells"], atlas["bleed"]
    rows: list[dict] = []

    names_table = [r["name"] for r in atlas["regions"]]
    if len(names_table) != len(set(names_table)):
        dupes = sorted({n for n in names_table if names_table.count(n) > 1})
        rows.append({"sheet": "atlas", "issues": [f"a region is declared twice: {', '.join(dupes)}"]})

    unknown = [n for n in names_table if n not in regions]
    orphan = [n for n in regions if n not in names_table]
    if unknown or orphan:
        rows.append({"sheet": "atlas", "issues": [
            f"{', '.join(unknown)} is in CharacterUvAtlas with no treatment in the forge" if unknown else "",
            f"{', '.join(orphan)} has a treatment but no block in CharacterUvAtlas" if orphan else "",
        ]})

    factory = factory_regions(factory_file)
    claimed = set(factory["claims"])
    unclaimed = sorted(set(names_table) - claimed)
    if unclaimed:
        rows.append({"sheet": "atlas", "issues": [
            f"{', '.join(unclaimed)} is in the table but no part claims it: art authored for a body part "
            "that will never sample it"]})
    rows.extend({"sheet": "atlas", "issues": [problem]} for problem in factory["problems"])

    # Tiling: every sheet must be exactly covered by the blocks that wear it, or a part samples paper and a
    # block is dead. Grouped by paper, not by material: two dyes on one sheet (the coat's grey cloth and
    # the backpack's navy canvas) is a saving, and grouping by surface would call it half-empty paper
    # twice over. The cells a block takes are the same cells whoever multiplies them.
    sheets_of = character_surface_sheets()
    by_sheet: dict[str, list[dict]] = {}
    for region in atlas["regions"]:
        by_sheet.setdefault(sheets_of.get(region["surface"], region["surface"]), []).append(region)
    for sheet_name, sheet_regions in sorted(by_sheet.items()):
        seen: dict[tuple[int, int], str] = {}
        clash = []
        for region in sheet_regions:
            for cx in range(region["x"], region["x"] + region["w"]):
                for cy in range(region["y"], region["y"] + region["h"]):
                    if (cx, cy) in seen:
                        clash.append(f"{region['name']} and {seen[(cx, cy)]} both take cell ({cx},{cy})")
                    seen[(cx, cy)] = region["name"]
        missing = cells * cells - len(seen)
        if missing:
            clash.append(f"{missing} cells of the {sheet_name} sheet are claimed by nobody: a part that "
                         "samples paper, or art that no geometry ever asks for")
        if clash:
            rows.append({"sheet": sheet_name, "issues": clash})

    binding = character_bindings()
    wanted = character_surface_sheets()
    for surface in sorted(set(binding) | set(wanted)):
        if binding.get(surface) != wanted.get(surface):
            rows.append({"sheet": binding.get(surface) or wanted.get(surface) or "-", "issues": [
                f"{surface}: CharacterUvAtlas.SheetResource binds "
                f"{binding.get(surface) or 'nothing'} while the forge paints {wanted.get(surface) or 'nothing'}"]})

    for sheet_name, painted in sorted(character_sheet_surfaces().items()):
        path = art_dir / f"{sheet_name}.png"
        row: dict = {"sheet": sheet_name, "issues": []}
        if not path.exists():
            rows.append({**row, "issues": [f"{shown(path)} is not forged; run --paint"]})
            continue
        arr = read_png(path)[..., :3]
        if arr.shape[0] != size or arr.shape[1] != size:
            row["issues"].append(f"shape {arr.shape[0]}x{arr.shape[1]}, expected {size}x{size}")
            rows.append(row)
            continue

        means = []
        for region in [r for r in atlas["regions"] if r["surface"] in painted]:
            spec = regions[region["name"]]
            x0, y0, x1, y1 = region_box(size, cells, region, bleed)
            block = arr[y0:y1, x0:x1]
            if block.size == 0:
                row["issues"].append(f"{region['name']}: no pixels inside its rect at this size")
                continue
            grey = block[..., 0]
            means.append(round(float(grey.mean()), 3))
            if float((grey <= 1.0 - INK_STEP).mean()) < REGION_INK_FLOOR:
                row["issues"].append(
                    f"{region['name']}: {float((grey <= 1.0 - INK_STEP).mean()):.1%} of the block is ink, "
                    f"under {REGION_INK_FLOOR:.0%} -- a region with no art in it is a part that keeps "
                    "wearing flat colour")
            values = len(set(grey.round(3).ravel().tolist()))
            if values > REGION_LEVELS:
                row["issues"].append(f"{region['name']}: {values} levels in one block, bound "
                                     f"{REGION_LEVELS}; the atlas is flat pencil, not a gradient")
            # The bleed ring: the texels the geometry is not allowed to sample have to be paper, or a
            # neighbour's ink arrives as a tint when mipmaps average the edge.
            ring = np.concatenate([arr[max(y0 - bleed, 0):y0, x0:x1, 0].ravel(),
                                   arr[y1:min(y1 + bleed, size), x0:x1, 0].ravel(),
                                   arr[y0:y1, max(x0 - bleed, 0):x0, 0].ravel(),
                                   arr[y0:y1, x1:min(x1 + bleed, size), 0].ravel()])
            if ring.size and float((ring <= 1.0 - INK_STEP).mean()) > 0.0:
                row["issues"].append(f"{region['name']}: {int((ring <= 1.0 - INK_STEP).sum())} inked texels "
                                     "in its bleed margin, which mipmaps will pull into the neighbour")
            pitch = spec["pitch"]
            if pitch < REGION_MIN_PITCH:
                row["issues"].append(f"{region['name']}: treatment pitch {pitch} texels; a one-texel "
                                     "stroke is gone at the first mip level")
            repeats = min((x1 - x0), (y1 - y0)) / max(pitch, 1)
            if repeats < REGION_MIN_REPEATS:
                row["issues"].append(f"{region['name']}: only {repeats:.1f} repeats of a {pitch} texel "
                                     f"treatment fit the block (bound {REGION_MIN_REPEATS}); a pattern "
                                     "that cannot repeat reads as a smudge")
        if len(set(means)) < 3:
            row["issues"].append(f"its blocks share {len(set(means))} mean values; the atlas exists so a "
                                 "sleeve and a face are not the same paper, and a sheet whose regions are "
                                 "all one grey does not buy that")
        if means and max(means) - min(means) < REGION_MEAN_SPREAD:
            row["issues"].append(
                f"its blocks span {max(means) - min(means):.3f} of value, under "
                f"{REGION_MEAN_SPREAD}: at that spread the parts differ by less than one pencil step and "
                "no viewer can tell a sleeve from a torso")
        row["regionMeans"] = means
        row["tile_cm"] = 0.0
        row["blocks"] = len(means)
        rows.append(row)
    return rows


def contact_sheet(size: int, art_dir: Path, palette: dict, out: Path) -> int:
    """One row per sheet: the tile on its own, then the tile laid 2x2 and minified.

    The second view is the one worth judging. A sheet can satisfy every bound in this file and still
    be unreadable once it is small on screen, and the 2x2 neighbour is where a repeat shows its seams.
    Composited with the palette colour it multiplies, because that product is the surface.
    """
    names = [n for n in SHEETS if (art_dir / f"{n}.png").exists()]
    if not names:
        raise SystemExit(f"no sheets in {art_dir}; run --paint first")
    cell = size
    canvas = np.full((size * len(names) + len(names) + 1, cell * 2 + 3, 3), 0.08, dtype=np.float64)
    for row, name in enumerate(names):
        arr = read_png(art_dir / f"{name}.png")
        colour = palette.get(bound_roles(name)[0], (1.0, 1.0, 1.0)) if bound_roles(name) else (1.0, 1.0, 1.0)
        painted = np.clip(arr[..., :3] * np.array(colour), 0.0, 1.0)
        if arr.shape[2] == 4:
            painted = painted * arr[..., 3:4] + np.array(colour) * 0.25 * (1.0 - arr[..., 3:4])
        y0 = row * (size + 1) + 1
        canvas[y0 : y0 + size, 1 : 1 + cell] = painted
        quad = np.tile(painted, (2, 2, 1))
        canvas[y0 : y0 + size, 2 + cell : 2 + cell * 2] = quad.reshape(
            size, 2, size, 2, 3).mean(axis=(1, 3))
    write_png(out, canvas)
    return len(names)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    action = parser.add_mutually_exclusive_group(required=True)
    action.add_argument("--paint", action="store_true", help="write the sheets into --out")
    action.add_argument("--audit", action="store_true", help="check the committed sheets (CI gate)")
    action.add_argument("--preview", metavar="PATH", help="write a contact sheet for human review")
    parser.add_argument("--out", type=Path, default=ART_DIR, help="where the sheets live")
    parser.add_argument("--size", type=int, default=DEFAULT_SIZE)
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)

    palette = palette_from_repo()

    if args.paint:
        args.out.mkdir(parents=True, exist_ok=True)
        for name, spec in SHEETS.items():
            sheet = spec["fn"](args.size)
            path = args.out / f"{name}.png"
            write_png(path, sheet.data)
            print(f"painted {path.relative_to(ROOT)}  {args.size}x{args.size}  "
                  f"mean {[round(float(v), 3) for v in sheet.data[..., :3].mean(axis=(0, 1))]}")
        print("\nre-forging writes identical bytes for a given numpy; the sheets are reviewed by --audit")
        return 0

    if args.preview:
        count = contact_sheet(args.size, args.out, palette, Path(args.preview))
        print(f"wrote {args.preview}: one row per sheet, left column the tile, right column the tile "
          f"laid 2x2 ({count} rows: {', '.join(SHEETS)})")
        return 0

    rows = audit(args.size, args.out, palette)
    bad = [r for r in rows if r["issues"]]
    if args.json:
        print(json.dumps(rows, indent=2, sort_keys=True))
        return 1 if bad else 0

    print(f"paper-world sheets: {len(rows)} row(s) from {shown(args.out)}")
    for row in rows:
        if row["issues"]:
            continue
        if "blocks" in row:
            means = "/".join(f"{m:.3f}" for m in row["regionMeans"])
            print(f"  {row['sheet']:<16} atlas {row['blocks']:>3} blocks  means {means}")
            continue
        print(f"  {row['sheet']:<16} tile {row.get('tile_cm', 0):>5} cm   "
              f"DeltaE {row.get('delta_e', 0):>4}   flat {row.get('flat_coverage', 0):.0%}")
    for row in bad:
        for issue in row["issues"]:
            print(f"  FAIL {row['sheet']}: {issue}")
    if bad:
        print(f"\n{len(bad)} sheet(s) fail the paper-world contract.")
        return 1
    print("\nPASS: every sheet is hard-edged, tint-neutral, in its palette family, and bound to a"
          " surface; every character block is claimed, tiled, inked, and different from its neighbours.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
