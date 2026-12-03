#!/usr/bin/env python3
"""The campus shell's marks, derived from campus_shell.json -- one implementation, two readers.

Why this file exists
--------------------
`tools/campus_shell_proof.py` draws the shell and `Assets/Scripts/World/CampusShell{Builder,Massing}.cs`
builds it. The drawing had to compute the same massing (storeys cut by voids, roof types, window bands, fin
runs, the grid, the mat, the objects), so that arithmetic existed twice: once in C#, once in the tool. Two
copies is how a drawing starts lying -- and the sheet is the only offline evidence anybody has about this
shell, so a lying sheet is worse than no sheet.

The second reader is `tools/shell_legibility_check.py`, which asks how many pixels each of these marks gets
where it can actually be seen. Both readers need exactly the boxes the builder would create, so the
inventory lives here and neither of them recomputes it. This module is stdlib-only on purpose: the gate runs
in CI without matplotlib, so anything the drawing shares with it must not depend on it.

What is mirrored, and how that is kept honest
--------------------------------------------
Every number here comes out of the layout, and the *formulas* are copied from the C#. A copied formula can
rot, so each one cites the live source line it imitates (`PINNED`) and `check_pinned_lines` fails the gate
the moment that line stops existing -- comments do not count, because a formula moved into a doc comment is
a formula nobody implements. The same trick holds the room's ring mirror together
(`detail_legibility_check.RING_CHORD_LINES`): a mirror that drifts is worse than no mirror.

Two numbers are the C#'s own and not the layout's -- the mat's 30 mm lift and the objects' 120 mm of steel
-- and the window bands' 2.6 / 2.15 m spacings. They are mirrored here with their lines cited, so the day
somebody moves them into the JSON this file says "the C# no longer contains that", rather than quietly
measuring an old building.

Run: python3 tools/shell_model.py            (prints the inventory and checks its own pins)
"""

from __future__ import annotations

import json
import math
from dataclasses import dataclass, replace
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "campus_shell.json"
BUILDER_FILE = ROOT / "Assets" / "Scripts" / "World" / "CampusShellBuilder.cs"
MASSING_FILE = ROOT / "Assets" / "Scripts" / "World" / "CampusShellMassing.cs"

# What each derivation below imitates, as (what, the exact C# line). Checked before the gate reports.
PINNED: tuple[tuple[str, str], ...] = (
    ("storey height", "float y1 = y0 + layout.frame.floorHeight - layout.frame.slabThickness;"),
    ("sliver floor", "public const float MinimumPiece = 0.01f;"),
    ("sliver skip", "if (x1 - x0 < MinimumPiece || z1 - z0 < MinimumPiece) continue;"),
    ("band start", "float y0 = layout.FloorBase(floor) + layout.windows.sill;"),
    ("band end", "float y1 = y0 + layout.windows.height;"),
    ("band on face", 'bool onFace = block.windowFace == "east" ? Mathf.Abs(part.maxX - block.maxX) < 0.0001f'),
    ("band span", "float span = part.maxX - part.minX - 2f * layout.windows.margin;"),
    ("band count", "int count = Mathf.FloorToInt(span / step);"),
    ("band glass end", "float z1 = z0 + step * layout.windows.glassFraction;"),
    ("reveal half", 'outer - r * 0.5f, outer + r * 0.5f, z0, z1, y0, y1, "void"));'),
    ("glass depth", "Mathf.Min(outer, outer + outward * depth), Mathf.Max(outer, outer + outward * depth),"),
    ("south spacing", 'face == "south" ? 2.6f'),
    ("side spacing", ': face == "west" || face == "east" ? 2.15f'),
    ("fin step", "float step = (run.along.max - run.along.min) / (run.count - 1);"),
    ("fin centre", "float along = run.along.min + i * step;"),
    ("fin anchor", "float anchor = south ? host.minZ : host.maxZ;"),
    ("fin size", "new Vector3(run.thickness, height, run.projection), steel);"),
    ("grid lift", "float y = layout.frame.streetY + layout.ground.gridLift;"),
    ("grid count", "int across = Mathf.FloorToInt(layout.ground.gridExtentX / layout.ground.gridSpacing);"),
    ("grid size", 'new Vector3(t, t, layout.ground.gridExtentZ), palette["grid"]);'),
    ("mat lift", "new Vector3(mat.CentreX, layout.frame.streetY + 0.03f, mat.CentreZ),"),
    ("mat size", 'new Vector3(mat.Width, layout.ground.matThickness, mat.Depth), palette["red"]);'),
    ("slab tilt", "lifted.transform.localRotation = Quaternion.Euler(0f, 0f, slab.tiltDegrees);"),
    ("pier width", "float pierWidth = Mathf.Min(gate.Width * layout.porch.pierFraction,"),
    ("pier top", "float pierTop = layout.FloorBase(1);"),
    ("lintel size", 'new Vector3(gate.Width, layout.porch.lintel, gate.Depth), palette["concretePale"]);'),
    ("kerb thickness", "float k = type.kerbThickness;"),
    ("kerb height", "float h = type.kerbHeight;"),
    ("crown", "float crown = layout.FloorBase(top) + layout.frame.floorHeight;"),
    ("kerb extent", "block.minZ + k, block.maxZ - k, crown, crown + h, \"concreteDeep\"));"),
    ("parapet top", 'crown + slab, crown + slab + type.parapet, "concreteDeep"));'),
    ("canopy overhang", "block.minZ - overhang, block.maxZ + overhang,"),
    ("fascia depth", 'crown - type.fascia, crown, "concreteDeep"));'),
    ("object size", 'new Vector3(length, item.height, 0.12f), palette["steelDark"]);'),
    ("object length", "float length = item.length > 0f ? item.length : 0.5f;"),
    ("object yaw", "body.transform.localRotation = Quaternion.Euler(0f, item.yaw, 0f);"),
    ("open ground skip", "if (block.openGround && floor == 0) continue;"),
)

# The C#'s own literals, cited by the pin above rather than hidden in an expression.
MAT_LIFT_METRES = 0.03
OBJECT_THICKNESS_METRES = 0.12
OBJECT_DEFAULT_LENGTH_METRES = 0.5
BAND_SPACING_METRES = {"south": 2.6, "west": 2.15, "east": 2.15}

# A band belongs to the block's own face only, and the C# compares those coordinates with a tolerance
# instead of `==`. Kept as a named constant because mirroring `==` would make the model *stricter* than the
# builder and drop bands the drawing has to draw.
FACE_TOLERANCE = 0.0001

# Which collection in campus_shell.json authorises each family. `shell_legibility_check.py` refuses an
# "invisible on purpose" filing unless the impossibility it cites has the same `evidence` value as the
# family's source here: the grid may hide behind `grid_without_ground`, whose evidence is `ground`, and may
# not hide behind `corridor_to_nowhere`. A family missing from this table is a KeyError, so a new family has
# to say where it comes from before it can be judged.
SOURCE_OF_FAMILY = {
    "storey": "blocks",
    "roof": "blocks",
    "parapet": "blocks",
    "kerb": "blocks",
    "canopy": "blocks",
    "fascia": "blocks",
    "reveal": "windows",
    "glass": "windows",
    "fin": "louvres",
    "grid line": "ground",
    "mat": "ground",
    "slab": "liftedSlabs",
    "pier": "porch",
    "lintel": "porch",
    "object": "objects",
}

# The shell's groups, in the order Build() creates them. The drawing paints in this order, and the gate
# reports in it, so a missing family is visible in both places at once.
GROUPS = ("Blocks", "Roofs", "Fins", "Ground Grid", "Lifted Slab", "Objects")


def load(path: Path = LAYOUT_FILE) -> dict:
    return json.loads(Path(path).read_text(encoding="utf-8"))


def check_pinned_lines(builder: str | None = None, massing: str | None = None) -> list[str]:
    """The C# lines this file imitates, minus the ones that are still live source. Empty means "hold".

    A line inside a `//` or `///` does not count: deleting an implementation and leaving its comment behind
    is exactly the drift this check exists for, and a substring search over the whole file would miss it.
    """
    texts = [
        builder if builder is not None else BUILDER_FILE.read_text(encoding="utf-8"),
        massing if massing is not None else MASSING_FILE.read_text(encoding="utf-8"),
    ]
    missing: list[str] = []
    for what, line in PINNED:
        if not any(_live_line(line, text) for text in texts):
            missing.append(f"{what}: {line}")
    return missing


def _live_line(needle: str, text: str) -> bool:
    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith("//"):
            continue
        if needle in line:
            return True
    return False


@dataclass(frozen=True)
class Mark:
    """One box the shell builder creates: what it is called, which formula made it, and how big it is."""

    name: str
    group: str
    family: str
    x0: float
    x1: float
    z0: float
    z1: float
    y0: float
    y1: float
    role: str  # the palette role; all the drawing needs from a material
    variant: str = ""  # which record made it: a louvre run, a block, a face
    yaw_degrees: float = 0.0  # rotation about y, as the builder applies it
    tilt_degrees: float = 0.0  # rotation about z, as the builder applies it

    @property
    def source(self) -> str:
        """The layout collection that authorises this mark, for the gate's impossibility check."""
        try:
            return SOURCE_OF_FAMILY[self.family]
        except KeyError:  # pragma: no cover - a new family has to declare its source above
            raise KeyError(f"shell_model.SOURCE_OF_FAMILY has no entry for the '{self.family}' family") from None

    @property
    def size(self) -> tuple[float, float, float]:
        return (self.x1 - self.x0, self.y1 - self.y0, self.z1 - self.z0)

    @property
    def centre(self) -> tuple[float, float, float]:
        return ((self.x0 + self.x1) * 0.5, (self.y0 + self.y1) * 0.5, (self.z0 + self.z1) * 0.5)

    @property
    def feature(self) -> float:
        """The middle axis, measured for the reason the room gives (see `detail_legibility_check`): one of
        a box's three axes is its normal into whatever it sits on, which no camera resolves and no player
        misses, so the number that has to survive is the middle one. Rotations are not applied -- a 1.5 deg
        tilt does not change which axis is in the middle, and pretending otherwise would be arithmetic for
        its own sake."""
        return sorted(self.size)[1]

    @property
    def corners(self) -> list[tuple[float, float, float]]:
        return [(x, y, z) for x in (self.x0, self.x1) for y in (self.y0, self.y1) for z in (self.z0, self.z1)]

    def face_corners(self) -> list[tuple[tuple[tuple[float, float, float], ...], tuple[float, float, float]]]:
        """The six faces as (four corners, outward normal), wound the way the drawing's shading expects."""
        x0, x1, z0, z1, y0, y1 = self.x0, self.x1, self.z0, self.z1, self.y0, self.y1
        return [
            (((x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)), (0.0, 0.0, 1.0)),
            (((x1, y0, z0), (x0, y0, z0), (x0, y1, z0), (x1, y1, z0)), (0.0, 0.0, -1.0)),
            (((x1, y0, z1), (x1, y0, z0), (x1, y1, z0), (x1, y1, z1)), (1.0, 0.0, 0.0)),
            (((x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)), (-1.0, 0.0, 0.0)),
            (((x0, y1, z1), (x1, y1, z1), (x1, y1, z0), (x0, y1, z0)), (0.0, 1.0, 0.0)),
            (((x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)), (0.0, -1.0, 0.0)),
        ]

    def centre_line(self) -> tuple[tuple[float, float, float], tuple[float, float, float]]:
        """The two ends of the longest axis at the mark's centre height: what a line drawing of a bar is.

        The ground grid is drawn as lines and built as bars. Deriving the line from the box is the whole
        point -- the drawing cannot then disagree about where the line runs or how high it floats.
        """
        sx, _, sz = self.size
        cx, cy, cz = self.centre
        if sx >= sz:
            return ((cx - sx * 0.5, cy, cz), (cx + sx * 0.5, cy, cz))
        return ((cx, cy, cz - sz * 0.5), (cx, cy, cz + sz * 0.5))


# ================================================================================== the builder, read back
# Each function mirrors one private method of CampusShellBuilder or CampusShellMassing; the comment names it,
# so a reviewer can put the two files side by side instead of trusting this one.


def floor_base(data: dict, floor: int) -> float:
    """`CampusShellLayout.FloorBase`: the underside of a storey's slab, measured up from the street."""
    return data["frame"]["streetY"] + floor * data["frame"]["floorHeight"]


def voids_on(data: dict, block: dict, floor: int) -> list[dict]:
    """Every declared void that cuts into this block on this floor."""
    out = []
    for gap in data.get("voids", []):
        if floor not in gap["floors"]:
            continue
        if gap["minX"] >= block["maxX"] or gap["maxX"] <= block["minX"]:
            continue
        if gap["minZ"] >= block["maxZ"] or gap["maxZ"] <= block["minZ"]:
            continue
        out.append(gap)
    return out


def is_voided(data: dict, block: dict, floor: int) -> bool:
    return bool(voids_on(data, block, floor))


def carve(data: dict, block: dict, floor: int) -> list[tuple[float, float, float, float]]:
    """`CampusShellMassing.Carve` + `Merge`: the rectangles a storey has left once the voids are out.

    Cut on the lines of the block and of every void, drop the cells whose centre falls inside a void, then
    merge neighbours row by row and column by column. tests/ci/test_campus_shell.py holds this and the C# to
    the same answers on the shipped layout, which is the only reason the drawing may trust it.
    """
    gaps = voids_on(data, block, floor)
    xs = {block["minX"], block["maxX"]}
    zs = {block["minZ"], block["maxZ"]}
    for gap in gaps:
        xs.add(min(max(gap["minX"], block["minX"]), block["maxX"]))
        xs.add(min(max(gap["maxX"], block["minX"]), block["maxX"]))
        zs.add(min(max(gap["minZ"], block["minZ"]), block["maxZ"]))
        zs.add(min(max(gap["maxZ"], block["minZ"]), block["maxZ"]))

    ordered_x, ordered_z = sorted(xs), sorted(zs)
    cells = []
    for xi in range(len(ordered_x) - 1):
        for zi in range(len(ordered_z) - 1):
            x0, x1 = ordered_x[xi], ordered_x[xi + 1]
            z0, z1 = ordered_z[zi], ordered_z[zi + 1]
            if x1 - x0 < 0.01 or z1 - z0 < 0.01:  # MinimumPiece, in the C#
                continue
            cx, cz = (x0 + x1) * 0.5, (z0 + z1) * 0.5
            if any(gap["minX"] < cx < gap["maxX"] and gap["minZ"] < cz < gap["maxZ"] for gap in gaps):
                continue
            cells.append([x0, x1, z0, z1])

    return [_as_tuple(cell) for cell in _merge(_merge(cells, True), False)]


def _as_tuple(cell: list[float]) -> tuple[float, float, float, float]:
    return tuple(round(v, 4) for v in cell)  # type: ignore[return-value]


def _touches(a: list[float], b: list[float], along_x: bool) -> bool:
    if along_x:
        return abs(a[2] - b[2]) < 1e-4 and abs(a[3] - b[3]) < 1e-4 and abs(a[1] - b[0]) < 1e-4
    return abs(a[0] - b[0]) < 1e-4 and abs(a[1] - b[1]) < 1e-4 and abs(a[3] - b[2]) < 1e-4


def _merge(cells: list[list[float]], along_x: bool) -> list[list[float]]:
    used = [False] * len(cells)
    out: list[list[float]] = []
    for i, cell in enumerate(cells):
        if used[i]:
            continue
        run = list(cell)
        used[i] = True
        extended = True
        while extended:
            extended = False
            for j, other in enumerate(cells):
                if used[j] or not _touches(run, other, along_x):
                    continue
                if along_x:
                    run = [run[0], max(run[1], other[1]), min(run[2], other[2]), max(run[3], other[3])]
                else:
                    run = [min(run[0], other[0]), max(run[1], other[1]), run[2], max(run[3], other[3])]
                used[j] = True
                extended = True
        out.append(run)
    return out


def block_pieces(data: dict) -> list[Mark]:
    """`CampusShellMassing.BlockPieces`, emitted through `CampusShellBuilder.BuildPieces`."""
    out: list[Mark] = []
    thickness = data["frame"]["slabThickness"]
    height = data["frame"]["floorHeight"]
    for block in data["blocks"]:
        for floor in block["floors"]:
            if block.get("openGround") and floor == 0:
                continue
            y0 = floor_base(data, floor)
            y1 = y0 + height - thickness
            for index, (x0, x1, z0, z1) in enumerate(carve(data, block, floor)):
                out.append(Mark(f'{block["id"]} floor {floor} part {index}', "Blocks", "storey",
                                x0, x1, z0, z1, y0, y1, "concrete", variant=block["id"]))
    return out


def roof_pieces(data: dict, block: dict) -> list[Mark]:
    """`CampusShellMassing.RoofPieces`: a slab with a parapet, a canopy with a fascia, or four kerbs."""
    kind = block.get("roof", "flat")
    spec = data["roofs"][kind]
    top = max(block["floors"])
    crown = floor_base(data, top) + data["frame"]["floorHeight"]
    x0, x1, z0, z1 = block["minX"], block["maxX"], block["minZ"], block["maxZ"]
    out: list[Mark] = []

    if kind == "open":
        kerb, height = spec["kerbThickness"], spec["kerbHeight"]
        out.append(Mark(f'{block["id"]} kerb south', "Roofs", "kerb", x0, x1, z0, z0 + kerb, crown, crown + height, "concreteDeep",variant=block["id"]))
        out.append(Mark(f'{block["id"]} kerb north', "Roofs", "kerb", x0, x1, z1 - kerb, z1, crown, crown + height, "concreteDeep",variant=block["id"]))
        out.append(Mark(f'{block["id"]} kerb west', "Roofs", "kerb", x0, x0 + kerb, z0 + kerb, z1 - kerb, crown, crown + height, "concreteDeep",variant=block["id"]))
        out.append(Mark(f'{block["id"]} kerb east', "Roofs", "kerb", x1 - kerb, x1, z0 + kerb, z1 - kerb, crown, crown + height, "concreteDeep",variant=block["id"]))
        return out

    slab = spec["slabThickness"]
    if kind == "canopy":
        overhang, fascia = spec["overhang"], spec["fascia"]
        out.append(Mark(f'{block["id"]} canopy', "Roofs", "canopy", x0 - overhang, x1 + overhang, z0 - overhang, z1 + overhang,
                        crown, crown + slab, "concretePale", variant=block["id"]))
        out.append(Mark(f'{block["id"]} canopy fascia', "Roofs", "fascia", x0 - overhang, x1 + overhang,
                        z0 - overhang, z1 + overhang, crown - fascia, crown,
                        "concreteDeep", variant=block["id"]))
        return out

    out.append(Mark(f'{block["id"]} roof', "Roofs", "roof", x0, x1, z0, z1, crown, crown + slab,
                    "concretePale", variant=block["id"]))
    out.append(Mark(f'{block["id"]} parapet', "Roofs", "parapet", x0, x1, z0, z1, crown + slab, crown + slab + spec["parapet"],
                    "concreteDeep", variant=block["id"]))
    return out


def window_step(data: dict, face: str | None) -> float:
    """`CampusShellMassing.WindowStep`: the two arms are on different spacings, which is the misalignment."""
    declared = data.get("windowSteps")
    table = declared if declared else BAND_SPACING_METRES
    return float(table.get(face or "", 0.0))


def window_pieces(data: dict) -> list[Mark]:
    """`CampusShellMassing.WindowPieces`: one reveal and one pane per band, only on the block's own face."""
    out: list[Mark] = []
    w = data["windows"]
    for block in data["blocks"]:
        face = block.get("windowFace")
        step = window_step(data, face)
        if not face or step <= 0:
            continue
        for floor in block["floors"]:
            if block.get("openGround") and floor == 0:
                continue
            y0 = floor_base(data, floor) + w["sill"]
            y1 = y0 + w["height"]
            for x0, x1, z0, z1 in carve(data, block, floor):
                on_face = (
                    (face == "east" and abs(x1 - block["maxX"]) < FACE_TOLERANCE)
                    or (face == "west" and abs(x0 - block["minX"]) < FACE_TOLERANCE)
                    or (face == "south" and abs(z0 - block["minZ"]) < FACE_TOLERANCE)
                )
                if not on_face:
                    continue
                reveal = w["reveal"] * 0.5
                if face in ("east", "west"):
                    span = (z1 - z0) - 2 * w["margin"]
                    outer = block["maxX"] if face == "east" else block["minX"]
                    outward = 1.0 if face == "east" else -1.0
                    for i in range(int(math.floor(span / step))):
                        a = z0 + w["margin"] + i * step
                        b = a + step * w["glassFraction"]
                        out.append(Mark(f'{block["id"]} reveal', "Blocks", "reveal", outer - reveal, outer + reveal, a, b,
                                        y0, y1, "void", variant=f'{block["id"]} {face} {floor}'))
                        glass0 = min(outer, outer + outward * w["glassDepth"])
                        glass1 = max(outer, outer + outward * w["glassDepth"])
                        out.append(Mark(f'{block["id"]} glass', "Blocks", "glass", glass0, glass1, a, b, y0, y1,
                                        "glass", variant=f'{block["id"]} {face} {floor}'))
                else:
                    span = (x1 - x0) - 2 * w["margin"]
                    for i in range(int(math.floor(span / step))):
                        a = x0 + w["margin"] + i * step
                        b = a + step * w["glassFraction"]
                        out.append(Mark(f'{block["id"]} reveal', "Blocks", "reveal", a, b, block["minZ"] - reveal,
                                        block["minZ"] + reveal, y0, y1, "void",
                                        variant=f'{block["id"]} {face} {floor}'))
                        out.append(Mark(f'{block["id"]} glass', "Blocks", "glass", a, b, block["minZ"] - w["glassDepth"],
                                        block["minZ"], y0, y1, "glass", variant=f'{block["id"]} {face} {floor}'))
    return out


def louvre_pieces(data: dict) -> list[Mark]:
    """`CampusShellBuilder.BuildLouvres`: counted, not fitted, so the run overhangs both ends of the wall."""
    out: list[Mark] = []
    for run in data.get("louvres", []):
        host = next((b for b in data["blocks"] if b["id"] == run["block"]), None)
        if host is None:
            continue
        start, end = run["along"]["min"], run["along"]["max"]
        step = (end - start) / (run["count"] - 1)
        south = run["wall"] == "south"
        anchor = host["minZ"] if south else host["maxZ"]
        y0, y1 = run["height"]["from"], run["height"]["to"]
        for i in range(run["count"]):
            along = start + i * step
            if run["along"]["axis"] == "x":
                x0, x1 = along - run["thickness"] * 0.5, along + run["thickness"] * 0.5
                z0, z1 = (anchor - run["projection"], anchor) if south else (anchor, anchor + run["projection"])
            else:
                z0, z1 = along - run["thickness"] * 0.5, along + run["thickness"] * 0.5
                x0, x1 = (anchor - run["projection"], anchor) if south else (anchor, anchor + run["projection"])
            out.append(Mark("fin", "Fins", "fin", x0, x1, z0, z1, y0, y1, "steel",
                            variant=f'{run["id"]} {i}'))
    return out


def ground_pieces(data: dict) -> list[Mark]:
    """`CampusShellBuilder.BuildGround`: the site as bars of grid and one mat, both of them thin."""
    ground = data["ground"]
    frame = data["frame"]
    y = frame["streetY"] + ground["gridLift"]  # the C# uses this as the bar's centre, not its base
    t = ground["gridThickness"]
    out: list[Mark] = []

    across = int(math.floor(ground["gridExtentX"] / ground["gridSpacing"]))
    for i in range(across + 1):
        x = ground["gridOriginX"] + i * ground["gridSpacing"]
        z0, z1 = ground["gridOriginZ"], ground["gridOriginZ"] + ground["gridExtentZ"]
        out.append(Mark("grid line", "Ground Grid", "grid line", x - t * 0.5, x + t * 0.5, z0, z1,
                        y - t * 0.5, y + t * 0.5, "grid", variant=f"north-south {i}"))

    down = int(math.floor(ground["gridExtentZ"] / ground["gridSpacing"]))
    for i in range(down + 1):
        z = ground["gridOriginZ"] + i * ground["gridSpacing"]
        x0, x1 = ground["gridOriginX"], ground["gridOriginX"] + ground["gridExtentX"]
        out.append(Mark("grid line", "Ground Grid", "grid line", x0, x1, z - t * 0.5, z + t * 0.5,
                        y - t * 0.5, y + t * 0.5, "grid", variant=f"east-west {i}"))

    mat = ground.get("mat")
    if mat and mat["maxX"] > mat["minX"]:
        centre = frame["streetY"] + MAT_LIFT_METRES
        thickness = ground["matThickness"]
        out.append(Mark("red mat", "Ground Grid", "mat", mat["minX"], mat["maxX"], mat["minZ"], mat["maxZ"],
                        centre - thickness * 0.5, centre + thickness * 0.5, "red"))
    return out


def lifted_pieces(data: dict) -> list[Mark]:
    """`CampusShellBuilder.BuildLifted`: a floor of the block with nothing under it, tilted a degree and a half."""
    out: list[Mark] = []
    for slab in data.get("liftedSlabs", []):
        out.append(Mark("slab", "Lifted Slab", "slab", slab["minX"], slab["maxX"], slab["minZ"], slab["maxZ"],
                        slab["y"], slab["y"] + slab["thickness"], "concretePale",
                        variant=slab["id"], tilt_degrees=slab.get("tiltDegrees", 0.0)))
    return out


def gate_pieces(data: dict) -> list[Mark]:
    """`CampusShellBuilder.BuildGate`: two piers and a lintel, measured up from the street and not from zero."""
    porch = data.get("porch")
    gate = next((b for b in data["blocks"] if b["id"] == "north_gate"), None)
    if gate is None or not gate.get("openGround") or porch is None:
        return []
    width = gate["maxX"] - gate["minX"]
    depth = gate["maxZ"] - gate["minZ"]
    pier = min(width * porch["pierFraction"], depth - porch["pierClearance"])
    street = data["frame"]["streetY"]
    pier_top = floor_base(data, 1)
    pier_height = pier_top - street
    return [
        Mark("gate pier west", "Blocks", "pier", gate["minX"], gate["minX"] + pier, gate["minZ"], gate["maxZ"],
             street, street + pier_height, "concrete", variant="north_gate"),
        Mark("gate pier east", "Blocks", "pier", gate["maxX"] - pier, gate["maxX"], gate["minZ"], gate["maxZ"],
             street, street + pier_height, "concrete", variant="north_gate"),
        Mark("gate lintel", "Blocks", "lintel", gate["minX"], gate["maxX"], gate["minZ"], gate["maxZ"],
             pier_top, pier_top + porch["lintel"], "concretePale", variant="north_gate"),
    ]


def object_pieces(data: dict) -> list[Mark]:
    """`CampusShellBuilder.BuildObjects`: the few things on the mat, which are furniture and not props."""
    base = data["frame"]["streetY"]
    out: list[Mark] = []
    for item in data.get("objects", []):
        length = item["length"] if item.get("length", 0) > 0 else OBJECT_DEFAULT_LENGTH_METRES
        thickness = OBJECT_THICKNESS_METRES
        out.append(Mark(item["kind"], "Objects", "object",
                        item["x"] - length * 0.5, item["x"] + length * 0.5,
                        item["z"] - thickness * 0.5, item["z"] + thickness * 0.5,
                        base, base + item["height"], "steelDark",
                        variant=item["id"], yaw_degrees=item.get("yaw", 0.0)))
    return out


def marks(data: dict) -> list[Mark]:
    """Everything the shell builder creates, grouped the way `Build()` groups it.

    A family is one size expression in the C#, which is why the gate can judge a family instead of four
    hundred individual boxes: they are the same number written down once and repeated, and a mark that is
    too thin is too thin because its formula is, not because one index came out unlucky.
    """
    # The order below is load-bearing, not cosmetic. `campus_shell_proof.draw_scene` paints with a *stable*
    # sort on depth, and this shell has faces that are exactly coplanar -- a pane of glass set flush into a
    # wall face, a roof cap whose soffit is the top of the storey under it. For two faces at the same depth
    # the one that wins is the one that comes later here, so "the openings read as openings" is a property of
    # this list. `tests/ci/test_campus_shell.py` asserts the three pairs that can tie, so reordering this for
    # tidiness is caught instead of silently flattening the windows out of the sheet.
    out: list[Mark] = []
    out.extend(block_pieces(data))
    out.extend(window_pieces(data))
    out.extend(gate_pieces(data))
    for block in data["blocks"]:
        out.extend(roof_pieces(data, block))
    out.extend(louvre_pieces(data))
    out.extend(ground_pieces(data))
    out.extend(lifted_pieces(data))
    out.extend(object_pieces(data))
    return out


def groups(data: dict) -> dict[str, list[Mark]]:
    """Marks by the transform they hang under, in the builder's own group order."""
    out: dict[str, list[Mark]] = {name: [] for name in GROUPS}
    for mark in marks(data):
        out.setdefault(mark.group, []).append(mark)
    return {name: group for name, group in out.items() if group}


def families(data: dict) -> dict[str, list[Mark]]:
    """Marks by the formula that made them, thinnest first: the unit the gate reports and the ledger registers."""
    out: dict[str, list[Mark]] = {}
    for mark in marks(data):
        out.setdefault(mark.family, []).append(mark)
    return {name: sorted(group, key=lambda m: m.feature) for name, group in out.items()}


def moved(mark: Mark, **changes) -> Mark:
    """`dataclasses.replace`, exposed so a caller can ask "and if this were thicker" in one expression."""
    return replace(mark, **changes)


def main() -> int:
    data = load()
    every = marks(data)
    grouped = families(data)
    print(f"{len(every)} marks in {len(grouped)} families, from {LAYOUT_FILE.name}")
    for name in sorted(grouped, key=lambda n: -len(grouped[n])):
        sizes = sorted({round(mark.feature, 4) for mark in grouped[name]})
        shown = "/".join(f"{value:g}" for value in sizes[:3])
        print(f"  {name:<12} {len(grouped[name]):>4}  middle axis {shown}"
              f"{' …' if len(sizes) > 3 else ''} m")
    missing = check_pinned_lines()
    if missing:
        print("\nFAIL: the C# this mirrors no longer contains")
        for line in missing:
            print(f"  {line}")
        return 1
    print(f"pinned: {len(PINNED)} derivations still match a live line of the C#")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
