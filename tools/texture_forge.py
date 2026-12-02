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
        if not row["issues"]:
            print(f"  {row['sheet']:<16} tile {row.get('tile_cm', 0):>5} cm   "
                  f"DeltaE {row.get('delta_e', 0):>4}   flat {row.get('flat_coverage', 0):.0%}")
    for row in bad:
        for issue in row["issues"]:
            print(f"  FAIL {row['sheet']}: {issue}")
    if bad:
        print(f"\n{len(bad)} sheet(s) fail the paper-world contract.")
        return 1
    print("\nPASS: every sheet is hard-edged, tint-neutral, in its palette family, and bound to a surface.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
