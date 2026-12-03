#!/usr/bin/env python3
"""Does the campus shell's authored detail survive the four audiences that are allowed to see it?

The room has a gate for this (`detail_legibility_check.py`) and the shell did not. That gap was not
cosmetic: the shell is everything outside the classroom -- the fins, the ground grid, the lifted slab, the
window bands, the porch -- and the room's gate cannot cover it because the room's gate reads
`ClassroomBuilder.cs` while this geometry is built by `CampusShellBuilder.cs` from `campus_shell.json`.
The only offline evidence for the shell was a drawing, and a drawing cannot answer "how many pixels is this"
because it has no idea who is looking at it.

Four audiences, all of them finite
----------------------------------
* **Play.** `FollowCamera` at its serialized default eye, through the scene's field of view, at the render
  target -- the only audience the player controls. A mark is credited only if a ray from the eye reaches it
  without passing through a wall, a floor or a storey of the campus: the follow camera can be pointed wherever
  the player aims it, so what this gate tests is the part that cannot move, which is what blocks the view.
  Marks hidden behind the massing they belong to are named as *hidden*, not scored down to zero -- from the
  authored eye outside the classroom, most of the south facade genuinely is, and that is a finding about the
  camera, not about the geometry.
* **The sheet.** `tools/campus_shell_proof.py` draws four perspectives and one plan, on a figure of a
  declared size at a declared dpi. That is a real pixel budget, so "only the drawing shows it" is a
  checkable claim instead of an excuse. A mark may be excused by a viewpoint only if the viewpoint is in
  `legibility.sheet.views.drawn`: a viewpoint that is declared in the layout but never drawn cannot pay for
  anything, and `north_gate` and `plan` are the two live examples of that discipline.
* **The authored fixed shots.** `classroom_layout.json > shots[]`, through the room's own `shot_cameras`, at
  the same render height. These are the only cameras in the game that point at the shell on purpose -- the
  fall shot stands on the podium and looks along the kerbs -- and a mark that no follow-camera frame can
  reach may still be paid for by a shot the player triggers. A shot is a *rectangle*, so a mark has to fall
  inside it: without that test the curtain shot, authored just outside the back wall, happily vouched for the
  pavement at its own feet.

The rule
--------
Every *family* of marks -- one size formula in the C#, repeated by a loop -- must reach **3 px** in at least
one audience. A family that only the sheet resolves is tolerated while `legibility.exemptions` carries it with
the millimetres the model computes, the drawing that pays for it, and a `why` of at least 40 characters. A
family that nothing resolves -- the pavement grid is the one today -- may only be filed in
`legibility.notForResolution`, and only by citing one of the shell's five declared **impossibilities** whose
`evidence` is the same layout collection that authors the family: the grid may disappear behind
`grid_without_ground`, whose evidence is `ground`, and may not borrow `corridor_to_nowhere` to get out of
being measured. Being unresolvable is a decision the owner made in the data; a gate may not make it twice,
and a mark may not make it for itself.

Where the numbers come from
---------------------------
Nothing is estimated. The geometry comes from `tools/shell_model.py` -- the same reader the drawing uses, so
the gate cannot credit a mark the sheet does not paint and the sheet cannot quietly drop a mark the gate
counts. The room's camera, field of view and projection come from `detail_legibility_check.py`, which reads
them from `FollowCamera.cs`, the scene and `classroom_layout.json`. The sheet's pixel budget comes from
`campus_shell.json > legibility.sheet`, which the drawing itself now reads, so the figure size is not
restated here. The only mirrored arithmetic is the crop the drawing applies to each view, and it is pinned
by `CROP_PINS`: if the tool starts cropping differently, this gate says so instead of measuring a different
picture.

Run: python3 tools/shell_legibility_check.py [--height 1080] [--json] [--markdown] [--no-occlusion]
Exit code 1 lists the families that no audience resolves.
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(Path(__file__).resolve().parent))

import shell_model as massing  # noqa: E402  the shell's geometry, shared with the drawing
import detail_legibility_check as room  # noqa: E402  the room's camera arithmetic, shared

LAYOUT_FILE = massing.LAYOUT_FILE
ROOM_LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
PROOF_FILE = ROOT / "tools" / "campus_shell_proof.py"
BUILDER_FILE = massing.BUILDER_FILE
MASSING_FILE = massing.MASSING_FILE

# Below one pixel a mark is absent rather than subtle. `exemptions` refuses to file one, so an unseen family
# has to argue for itself as an *impossibility* in `notForResolution` -- the channel where "nobody is meant to
# resolve this" is a decision already on record in the layout, and not a second opinion from the tool.
ONE_PIXEL_FLOOR = 1.0

# Three pixels is where a drawn mark starts to read as a deliberate line rather than as noise. It is the
# number the room's gate already uses (`detail_legibility_check.LEGIBLE_PIXELS`), on purpose: two gates that
# disagree about what "legible" means are two gates, and this project can only be argued with once.
LEGIBLE_PIXELS = 3.0

MM_TOLERANCE = 0.6  # how far a ledger `mm` may sit from the model's own number before it is a lie
SHORT_WHY = 40  # and no ledger entry may be shorter than a sentence

# A mark sitting *on* a surface is not occluded by that surface: the sample point and the wall it is bolted
# to are within millimetres of each other, and counting that as "behind a wall" would hide every reveal and
# every fin. Slacker than any proud face in this shell (a reveal stands 20 mm out, a band's glass 100 mm).
SURFACE_SLACK_METRES = 0.06

# The drawing crops each view to the content it kept. This gate has to crop the same way or its pixels per
# metre are invented, so the two lines that decide the crop are pinned here and checked live.
CROP_PINS = (
    "half = max(allx.max() - allx.min(), ally.max() - ally.min()) * 0.5 * 1.10",
    "half = max(half, 1.0)",
)
CROP_MARGIN = 1.10
CROP_MIN_HALF = 1.0

# The families the sheet shades as solids. Anything else is drawn by a pen (the grid) or a flat quad (the
# mat, the objects), where "the mark's own width" is not what the reader sees, so occlusion is not credited
# against them: a hairline is a hairline at any scale.
OPAQUE_FAMILIES = ("storey", "roof", "parapet", "kerb", "canopy", "fascia", "slab", "pier", "lintel")

# What the C# calls each part, used for coverage: every `Box("x"` or `ShellPiece.Of($"x"` in the shell's two
# files has to be produced by the model. This is the check that makes the shared model safe to share --
# a part added in C# and forgotten in Python would otherwise vanish from the sheet and the gate together.
AUTHORED_NAME = re.compile(r'\b(?:Box|ShellPiece\.Of)\(\s*(?:\$?"(?P<interp>[^"]*)"|"(?P<literal>[^"]*)"|(?P<expr>[A-Za-z_][\w.]*))')


@dataclass(frozen=True)
class Box3:
    """An axis-aligned volume, in metres, in the classroom's own frame."""

    name: str
    x0: float
    x1: float
    z0: float
    z1: float
    y0: float
    y1: float

    @classmethod
    def of(cls, name: str, mark: massing.Mark) -> "Box3":
        return cls(name, mark.x0, mark.x1, mark.z0, mark.z1, mark.y0, mark.y1)

    def holds(self, point: tuple[float, float, float], slack: float = 0.0) -> bool:
        return (self.x0 - slack <= point[0] <= self.x1 + slack
                and self.y0 - slack <= point[1] <= self.y1 + slack
                and self.z0 - slack <= point[2] <= self.z1 + slack)


@dataclass(frozen=True)
class Opening:
    """A hole in a wall: a window rect or a door, placed the way `ClassroomBuilder` places its walls."""

    name: str
    wall: str
    from_along: float  # measured along the wall from its own base point, as `centerAlong` is
    to_along: float
    bottom: float
    top: float


@dataclass
class Occluder:
    """A volume that blocks the view, plus the holes it genuinely has."""

    name: str
    box: Box3
    punches: tuple[Box3, ...] = ()
    openings: tuple[Opening, ...] = ()


@dataclass
class Score:
    """One mark's standing with one audience: the pixels it gets, or why it gets none."""

    pixels: float = 0.0
    distance: float = float("inf")
    shown: bool = False
    reason: str = ""


@dataclass
class Audience:
    """A camera with a finite number of pixels: the play camera, a fixed shot, a drawn view, or the plan."""

    name: str
    kind: str  # "play" | "shot" | "view" | "plan"
    eye: tuple[float, float, float]
    px_across: float  # play/shot: the render height; view: the axes' smaller side after cropCredit; plan: px per metre
    fov_degrees: float = 60.0
    forward: tuple[float, float, float] = (0.0, 0.0, 1.0)
    right: tuple[float, float, float] = (1.0, 0.0, 0.0)
    up: tuple[float, float, float] = (0.0, 1.0, 0.0)
    focal: float = 1.0
    near: float = 0.0
    far: float = float("inf")
    half: float = 1.0  # a drawn view's NDC crop; everything else frames the picture itself, so 1.0

    @property
    def crops(self) -> bool:
        return self.kind == "view"

    def project(self, point: tuple[float, float, float]) -> tuple[float, float, float]:
        """(ndc_x, ndc_y, depth), the same algebra the sheet's `Camera.project` uses."""
        rel = [point[i] - self.eye[i] for i in range(3)]
        depth = sum(rel[i] * self.forward[i] for i in range(3))
        side = sum(rel[i] * self.right[i] for i in range(3))
        rise = sum(rel[i] * self.up[i] for i in range(3))
        safe = depth if abs(depth) > 1e-9 else 1e-9
        return (side / safe * self.focal, rise / safe * self.focal, depth)

    def pixels(self, metres: float, distance: float) -> float:
        """How many pixels a `metres`-wide mark gets at `distance`.

        The play camera and the fixed shots defer to the room's own `projected_pixels`: two gates that
        measure the same camera two different ways is two gates that can disagree. A drawn view additionally
        folds in its crop, because the axes show `2 * half` NDC units across `px_across` pixels and a metre at
        depth d is `focal / d` NDC units.
        """
        if self.kind in ("play", "shot"):
            return room.projected_pixels(metres, distance, self.fov_degrees, int(self.px_across))
        if self.kind == "plan":
            return metres * self.px_across
        return metres * self.px_across * 0.5 * self.focal / (self.half * max(distance, 1e-6))


# ================================================================================== the audiences, built


def _orthonormal(eye, target) -> tuple[tuple[float, float, float], tuple[float, float, float], tuple[float, float, float]]:
    """forward/right/up for a camera, the way the drawing's `Camera` builds them (same cross products)."""
    forward = [target[i] - eye[i] for i in range(3)]
    length = math.sqrt(sum(v * v for v in forward))
    if length < 1e-9:
        raise SystemExit("a viewpoint's target coincides with its eye")
    forward = [v / length for v in forward]
    up_world = (0.0, 1.0, 0.0)
    right = [forward[1] * up_world[2] - forward[2] * up_world[1],
             forward[2] * up_world[0] - forward[0] * up_world[2],
             forward[0] * up_world[1] - forward[1] * up_world[0]]
    norm = math.sqrt(sum(v * v for v in right))
    right = [1.0, 0.0, 0.0] if norm < 1e-6 else [v / norm for v in right]
    up = [right[1] * forward[2] - right[2] * forward[1],
          right[2] * forward[0] - right[0] * forward[2],
          right[0] * forward[1] - right[1] * forward[0]]
    return tuple(forward), tuple(right), tuple(up)  # type: ignore[return-value]


def _perspective(name: str, kind: str, eye, target, fov_degrees: float, px_across: float,
                 near: float = 0.1, far: float = 400.0, half: float = 1.0) -> Audience:
    forward, right, up = _orthonormal(eye, target)
    return Audience(name=name, kind=kind, eye=tuple(eye), px_across=px_across,  # type: ignore[arg-type]
                    fov_degrees=fov_degrees, forward=forward, right=right, up=up,
                    focal=1.0 / math.tan(math.radians(fov_degrees) * 0.5),
                    near=near, far=far, half=half)


def cell_pixels(sheet: dict) -> tuple[float, float]:
    """The axes box of one grid cell, in pixels. matplotlib gives every cell the same box, and `wspace` /
    `hspace` are fractions of that box, so a cell is `available / (n + gap * (n - 1))`."""
    available_w = sheet["right"] - sheet["left"]
    available_h = sheet["top"] - sheet["bottom"]
    columns, rows = sheet["columns"], sheet["rows"]
    cell_w = available_w / (columns + sheet["wspace"] * (columns - 1))
    cell_h = available_h / (rows + sheet["hspace"] * (rows - 1))
    return (cell_w * sheet["figureWidthIn"] * sheet["dpi"], cell_h * sheet["figureHeightIn"] * sheet["dpi"])


def view_crop(audience: Audience, marks: list[massing.Mark]) -> float:
    """The drawing's crop for this view: the half-span in NDC of everything it keeps in front.

    Mirrored from `draw_scene` and pinned by `CROP_PINS`. The drawing crops to projected *faces* after
    near-clipping; this crops to the marks' corners, which is the wider frame and so the smaller
    pixels-per-metre -- and `cropCredit` is the discount the layout declares for the difference.
    """
    xs: list[float] = []
    ys: list[float] = []
    for mark in marks:
        cx, _, cz = mark.centre
        if math.hypot(cx - audience.eye[0], cz - audience.eye[2]) >= audience.far:
            continue
        for corner in mark.corners:
            ndc_x, ndc_y, depth = audience.project(corner)
            if depth <= 0:
                continue
            xs.append(ndc_x)
            ys.append(ndc_y)
    if not xs:
        return CROP_MIN_HALF
    return max(max(max(xs) - min(xs), max(ys) - min(ys)) * 0.5 * CROP_MARGIN, CROP_MIN_HALF)


def play_audience(height_px: int) -> Audience:
    """The camera the player actually has, at the render target being measured.

    Not frustum-tested: `FollowCamera` turns with the player, so any direction is available at some point in
    play, and the room's own gate measures its marks on that assumption. What *is* tested is the walls, which
    do not turn.
    """
    classroom = json.loads(ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
    return Audience(name="play", kind="play", eye=room.camera(classroom), px_across=float(height_px),
                    fov_degrees=room.field_of_view(), far=float("inf"))


def shot_audiences(height_px: int) -> list[Audience]:
    """The room's authored fixed shots, as audiences for the outside.

    They belong here because they are the only cameras in the game pointed *at* the shell: `curtain_fall`
    looks down the drop, and a mark that no follow-camera frame can reach may still be paid for by a shot
    the player triggers. Read from `classroom_layout.json` through the room's own loader, so the eye, the
    field of view and the aim are the same three numbers the runtime and `fixed_shot_check.py` use.
    """
    classroom = json.loads(ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
    return [_perspective(f"shot:{key}", "shot", eye, anchor, fov, float(height_px))
            for key, (eye, fov, anchor) in room.shot_cameras(classroom).items()]


def sheet_audiences(data: dict, marks: list[massing.Mark]) -> list[Audience]:
    """One audience per *drawn* viewpoint, plus the plan, each with the pixel budget the sheet really has."""
    sheet = data["legibility"]["sheet"]
    views = sheet["views"]
    axes_px = min(*cell_pixels(views)) * views.get("cropCredit", 1.0)
    by_id = {v["id"]: v for v in data["viewpoints"]}
    out: list[Audience] = []
    for view_id in views["drawn"]:
        view = by_id.get(view_id)
        if view is None:
            raise SystemExit(f"legibility.sheet.views.drawn names '{view_id}', which campus_shell.json does "
                             "not declare as a viewpoint")
        if view.get("kind") != "perspective":
            continue  # an orthographic view is the plan's business, and the plan is its own audience below
        audience = _perspective(f"view:{view_id}", "view", view["eye"], view["target"],
                                float(view["fovDegrees"]), axes_px,
                                near=float(view.get("near", 0.4)), far=float(view.get("far", 400.0)))
        audience.half = view_crop(audience, marks)
        out.append(audience)

    plan = sheet["plan"]
    _, _, axes_w, axes_h = plan["axes"]
    span_x = plan["limitX"][1] - plan["limitX"][0]
    span_y = plan["limitY"][1] - plan["limitY"][0]
    # `set_aspect("equal")` on an explicitly limited axes: the isotropic scale is the smaller of the two
    # ratios, because that is the dimension matplotlib has to give room to.
    out.append(Audience(name="plan", kind="plan", eye=((plan["limitX"][0] + plan["limitX"][1]) * 0.5, 0.0,
                                                       (plan["limitY"][0] + plan["limitY"][1]) * 0.5),
                        px_across=min(axes_w * plan["figureWidthIn"] * plan["dpi"] / span_x,
                                      axes_h * plan["figureHeightIn"] * plan["dpi"] / span_y),
                        far=float("inf")))
    return out


# ===================================================================================== visibility, i.e. walls


def room_openings() -> list[Opening]:
    """Every hole in the classroom's envelope, placed the way the builder places the wall around it.

    An opening in the wrong place is worse than no opening, because it would excuse the marks that really are
    hidden. `centerAlong` runs from the wall's own base point -- west and east count northwards from `MinZ`,
    front and back eastwards from `MinX` -- which is `ClassroomBuilder.WallSegment`'s convention, read off
    the same file rather than remembered here.
    """
    classroom = json.loads(ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
    out: list[Opening] = []
    for window in classroom.get("windows", []):
        out.append(Opening(window.get("id", "window"), window["wall"],
                           window["centerAlong"] - window["width"] * 0.5,
                           window["centerAlong"] + window["width"] * 0.5,
                           window["sillHeight"], window["sillHeight"] + window["height"]))
    for door in classroom.get("doors", []):
        out.append(Opening(door.get("id", "door"), door["wall"],
                           door["centerAlong"] - door["width"] * 0.5,
                           door["centerAlong"] + door["width"] * 0.5, 0.0, door["height"]))
    return out


def occluders(marks: list[massing.Mark], openings: list[Opening]) -> list[Occluder]:
    """What stands between a camera and a mark: the shell's massing, the classroom, and the holes in both.

    Only the families that are solid count as blockers. The fins are a comb and not a wall -- treating 60
    blades as an occluder would hide the facade they are bolted to -- and the mat, the grid and the objects
    are drawn by a pen or a quad, where the mark's own width is not what a reader sees anyway.
    """
    solids = [m for m in marks if m.family in OPAQUE_FAMILIES]
    bands = [m for m in marks if m.family == "reveal"]
    out: list[Occluder] = []
    for mark in solids:
        # A band belongs to *this* mass and no other, which is what the block prefix on every authored name
        # is for: without it the gate pier at the north gate got the spine's window band punched through it,
        # because the band's centre happens to fall inside the pier's box. The C# could not make that
        # mistake -- it builds a band only while walking that block's own faces.
        punches = tuple(Box3.of(band.name, band) for band in bands
                        if _block_of(band) == _block_of(mark) and _overlap(mark, band))
        out.append(Occluder(mark.name, Box3.of(mark.name, mark), punches))

    classroom = json.loads(ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
    corners = room.room_corners(classroom)
    xs, ys, zs = [c[0] for c in corners], [c[1] for c in corners], [c[2] for c in corners]
    box = Box3("classroom", min(xs), max(xs), min(zs), max(zs), min(ys), max(ys))
    out.append(Occluder("classroom", box, (), tuple(openings)))
    return out


def _block_of(mark: massing.Mark) -> str:
    """The block a mark's name is hung off, which is the C#'s own prefix on every authored part."""
    return mark.name.split(" ", 1)[0]


def _overlap(solid: massing.Mark, hole: massing.Mark) -> bool:
    """Does a band's rect sit inside this storey's footprint? That is how a volume knows its own windows."""
    return (solid.x0 - 0.05 <= hole.centre[0] <= solid.x1 + 0.05
            and solid.z0 - 0.05 <= hole.centre[2] <= solid.z1 + 0.05
            and solid.y0 - 0.05 <= hole.centre[1] <= solid.y1 + 0.05)


def _hits_box(p0, p1, box: Box3) -> tuple[float, float] | None:
    """Slab-method segment/AABB interval, or None when the segment misses the box."""
    low, high = 0.0, 1.0
    for axis, (lo, hi) in enumerate(((box.x0, box.x1), (box.y0, box.y1), (box.z0, box.z1))):
        start, stop = p0[axis], p1[axis]
        span = stop - start
        if abs(span) < 1e-12:
            if start < lo or start > hi:
                return None
            continue
        t0, t1 = (lo - start) / span, (hi - start) / span
        if t0 > t1:
            t0, t1 = t1, t0
        low, high = max(low, t0), min(high, t1)
        if low > high:
            return None
    return (low, high)


def _point_at(eye, point, t: float) -> tuple[float, float, float]:
    return (eye[0] + (point[0] - eye[0]) * t, eye[1] + (point[1] - eye[1]) * t,  # type: ignore[return-value]
            eye[2] + (point[2] - eye[2]) * t)


def exit_wall(point: tuple[float, float, float], box: Box3) -> str:
    """Which of the classroom's four named walls a point on its surface belongs to."""
    tolerance = 1e-3
    if abs(point[0] - box.x0) <= tolerance:
        return "west"
    if abs(point[0] - box.x1) <= tolerance:
        return "east"
    if abs(point[2] - box.z0) <= tolerance:
        return "front"
    if abs(point[2] - box.z1) <= tolerance:
        return "back"
    return "inside"


def _opening_covers(wall: str, point: tuple[float, float, float], box: Box3, found: tuple[Opening, ...]) -> bool:
    tolerance = 1e-3
    along = point[2] - box.z0 if wall in ("west", "east") else point[0] - box.x0
    for opening in found:
        if opening.wall != wall:
            continue
        if (opening.from_along - tolerance <= along <= opening.to_along + tolerance
                and opening.bottom - tolerance <= point[1] <= opening.top + tolerance):
            return True
    return False


def _why_blocked(audience: Audience, point, occ: Occluder) -> str:
    """Why this volume blocks the ray from this camera to this point, or "" when it does not."""
    hit = _hits_box(audience.eye, point, occ.box)
    if hit is None:
        return ""
    entered, exited = hit
    distance = math.dist(audience.eye, point)

    if exited >= 1.0 - 1e-6:
        # The ray ends inside or on the volume, so the mark is embedded in it or proud of it rather than
        # behind it -- unless the *camera* is inside as well, which is what "I am standing in a wall" looks
        # like. The follow camera hovers over the classroom and so sits inside the storey above it.
        if entered <= 1e-9 and audience.kind == "play":
            return f"the play camera sits inside {occ.name}"
        return ""
    if exited * distance > distance - SURFACE_SLACK_METRES:
        return ""  # within the slack of the surface the mark stands on, it is still visible from this side

    crossing = _point_at(audience.eye, point, entered if entered > 1e-9 else exited)
    for punch in occ.punches:
        if punch.holds(crossing, SURFACE_SLACK_METRES):
            return ""  # the ray slipped through one of this volume's own window bands
    if occ.openings and _opening_covers(exit_wall(crossing, occ.box), crossing, occ.box, occ.openings):
        return ""
    return f"behind {occ.name}"


def clear_line(audience: Audience, point, blockers: list[Occluder]) -> tuple[bool, float, str]:
    """Can this audience see this point? Returns (shown, distance, why not).

    Two tests, in this order: the audience's own frustum (only the fixed cameras have one -- the follow
    camera turns, and no wall moves), then every volume between the eye and the point.
    """
    distance = math.dist(audience.eye, point)
    if audience.kind in ("view", "shot"):
        ndc_x, ndc_y, depth = audience.project(point)
        if depth <= audience.near or depth > audience.far:
            return False, math.inf, "behind the camera or past its far plane"
        if audience.kind == "view":
            if not (-1.0 <= ndc_x <= 1.0 and -1.0 <= ndc_y <= 1.0):
                return False, math.inf, "outside the drawn frame"
        else:
            # A fixed shot is a rectangle, not a direction. Without this, a mark sitting beside a shot's eye
            # would be "resolved" by a camera that points away from it sideways -- and `curtain_drop` stands
            # just outside the classroom, so the pavement at its feet was the first mark to try.
            if not (-1.0 <= ndc_y <= 1.0 and abs(ndc_x) <= room.FRAME_ASPECT):
                return False, math.inf, "outside the shot's frame"
    elif audience.kind == "plan":
        return True, distance, ""

    for occ in blockers:
        why = _why_blocked(audience, point, occ)
        if why:
            return False, math.inf, why
    return True, distance, ""


def sample_points(mark: massing.Mark) -> list[tuple[float, float, float]]:
    """The mark's eight corners and its centre. A mark counts as seen when any of these is clear, which is
    the generous reading: sampling the near corner can only ever flatter a mark, never condemn it."""
    return [*mark.corners, mark.centre]


def score_mark(audience: Audience, mark: massing.Mark, blockers: list[Occluder], flat: bool = False) -> Score:
    """The best of a mark's sample points under one audience, and why the rest were refused."""
    best = Score()
    blocked = 0
    why = ""
    for point in sample_points(mark):
        if flat:
            return Score(pixels=audience.pixels(mark.feature, max(math.dist(audience.eye, point), 0.1)),
                         distance=math.dist(audience.eye, point), shown=True)
        shown, distance, reason = clear_line(audience, point, blockers)
        if not shown:
            blocked += 1
            why = reason or why
            continue
        pixels = audience.pixels(mark.feature, distance)
        if not best.shown or pixels > best.pixels:
            best = Score(pixels=pixels, distance=distance, shown=True)
    if not best.shown:
        return Score(reason=f"hidden ({why}; {blocked}/{len(sample_points(mark))} samples blocked)")
    return best


# ================================================================================================= the gate


@dataclass
class Family:
    """One size formula in the C#, judged as a unit: its marks are that number repeated by a loop."""

    name: str
    marks: list[massing.Mark]
    scores: dict[str, list[Score]]

    @property
    def feature(self) -> float:
        return min(mark.feature for mark in self.marks)

    @property
    def source(self) -> str:
        """Which layout collection authors this family -- the key to edit when the verdict is "too thin"."""
        return self.marks[0].source

    def best_in(self, *kinds: str) -> tuple[str, float]:
        name, pixels = "", 0.0
        for audience, per_mark in self.scores.items():
            if audience.split(":", 1)[0] not in kinds and audience not in kinds:
                continue
            for score in per_mark:
                if score.shown and score.pixels > pixels:
                    name, pixels = audience, score.pixels
        return (name or "nothing", pixels)

    @property
    def game(self) -> tuple[str, float]:
        """What the player's own cameras give it: the follow camera and the authored fixed shots."""
        return self.best_in("play", "shot")

    @property
    def paper(self) -> tuple[str, float]:
        """What the offline sheet gives it: the four drawn views and the plan."""
        return self.best_in("view", "plan")

    @property
    def best(self) -> tuple[str, float]:
        audiences = [self.game, self.paper]
        return max(audiences, key=lambda pair: pair[1]) if audiences else ("nothing", 0.0)

    @property
    def status(self) -> str:
        """clear: a player's camera resolves it. sheetOnly: only the drawing does, so the ledger has to say so.
        unresolved: nothing resolves it, and there is no ledger entry for that."""
        if self.game[1] >= LEGIBLE_PIXELS:
            return "clear"
        if self.paper[1] >= LEGIBLE_PIXELS:
            return "sheetOnly"
        return "unresolved"

    @property
    def seen_anywhere(self) -> bool:
        return any(score.shown for per_mark in self.scores.values() for score in per_mark)

    @property
    def hidden_by(self) -> str:
        """Why the closest audience cannot see it at all, for the line that names what is hidden."""
        for per_mark in self.scores.values():
            if per_mark and all(not score.shown for score in per_mark):
                return per_mark[0].reason
        return ""


def measure(data: dict, height_px: int, use_occlusion: bool = True) -> tuple[list[Family], list[Audience]]:
    """Every family, scored against every audience that is allowed to vouch for it."""
    marks = massing.marks(data)
    blockers = occluders(marks, room_openings()) if use_occlusion else []
    audiences = [play_audience(height_px)] + shot_audiences(height_px) + sheet_audiences(data, marks)

    grouped: dict[str, list[massing.Mark]] = {}
    for mark in marks:
        grouped.setdefault(mark.family, []).append(mark)

    families: list[Family] = []
    for name in sorted(grouped):
        scores = {a.name: [] for a in audiences}
        for mark in grouped[name]:
            for audience in audiences:
                scores[audience.name].append(score_mark(audience, mark, blockers, flat=not use_occlusion))
        families.append(Family(name=name, marks=grouped[name], scores=scores))
    return families, audiences


def ledger(data: dict, families: list[Family], audiences: list[Audience], audit: bool = True) -> list[str]:
    """What each family owes, and what a filing has to prove.

    Three outcomes per family, in the order the game cares about them:

      * **clear** -- a camera a player owns (the follow camera or one of the four authored shots) resolves it
        at `LEGIBLE_PIXELS`. Nothing owed, and an `exemptions` entry for it is refused: that is where a mark
        goes to be forgotten.
      * **sheetOnly** -- no player camera resolves it, but a drawing on the sheet does. Allowed while
        `legibility.exemptions` names that drawing, repeats the millimetres the model measures, and says why
        in at least `SHORT_WHY` characters. A mark that lives only on paper is a legitimate decision; a mark
        that *claims* to live on paper while nothing draws it is how detail dies quietly, which is why the
        audience has to be one the sheet actually renders and has to resolve the mark there.
      * **unresolved** -- under `LEGIBLE_PIXELS` everywhere, paper included. The one filing allowed is
        `legibility.notForResolution`, and it has to cite an impossibility whose `evidence` is the same layout
        collection that authors the family -- the only way "nobody is meant to resolve this" can be said in
        this repo is to point at the sentence where the owner already said it.

    `audit=False` skips the two comparisons between a filing and today's measurements, and is used only by
    `--no-occlusion`: with the walls switched off, marks that are genuinely hidden become visible, and a
    diagnostic flag must not turn that into "delete your ledger". Everything structural -- the millimetres,
    the `why`, the audience and evidence names -- is still checked, because those do not depend on occlusion.
    """
    legibility = data.get("legibility", {})
    by_family = {family.name: family for family in families}
    paper_names = {a.name for a in audiences if a.kind in ("view", "plan")}
    approved = {str(item.get("id")): str(item.get("evidence", ""))
                for item in data.get("impossibilities", []) if isinstance(item, dict)}
    problems: list[str] = []
    registered: dict[str, str] = {}

    for entry in legibility.get("exemptions", []) or []:
        family = by_family.get(str(entry.get("family")))
        if family is None:
            problems.append(f"exemption names '{entry.get('family')}', which the shell does not build "
                            f"(families: {', '.join(sorted(by_family))})")
            continue
        if family.name in registered:
            problems.append(f"'{family.name}' is registered twice")
            continue
        registered[family.name] = "exemption"
        problems.extend(_check_entry(entry, family, "exemption", paper_names, require_audience=True))
        if audit and family.status == "clear":
            problems.append(f"{family.name}: exempted as thin, but {family.game[0]} already gives it "
                            f"{family.game[1]:.2f} px -- delete the entry, or the ledger becomes where a "
                            "mark goes to be forgotten")
        if audit and family.status == "unresolved":
            problems.append(f"{family.name}: registered against a drawing that does not resolve it either; "
                            "file it under notForResolution, citing the impossibility that says so")

    for entry in legibility.get("notForResolution", []) or []:
        family = by_family.get(str(entry.get("family")))
        if family is None:
            problems.append(f"notForResolution names '{entry.get('family')}', which the shell does not build")
            continue
        if family.name in registered:
            problems.append(f"'{family.name}' is in both the exemption ledger and the not-for-resolution list")
            continue
        registered[family.name] = "notForResolution"
        problems.extend(_check_entry(entry, family, "notForResolution entry", set(), require_audience=False))
        cited = entry.get("evidence")
        if cited not in approved:
            problems.append(f"{family.name}: cites '{cited}', which is not one of the impossibilities "
                            f"campus_shell.json declares ({', '.join(sorted(approved))})")
        elif approved[cited] != family.source:
            problems.append(f"{family.name}: cites '{cited}', whose evidence is '{approved[cited]}', but this "
                            f"family is authored by '{family.source}' -- you may only disappear behind an "
                            "impossibility that is about this part of the shell")
        if audit and family.status in ("clear", "sheetOnly"):
            problems.append(f"{family.name}: filed as drawn to be unresolvable, yet {family.best[0]} gives it "
                            f"{family.best[1]:.2f} px, which is at or over the {LEGIBLE_PIXELS:g} px bar -- "
                            "the mark resolves now, so either delete this entry or thin it back; what may "
                            "not happen is keeping a filing that describes a mark nobody chose to change")

    for family in families:
        if family.name in registered or family.status == "clear":
            continue
        where, pixels = family.best
        if family.status == "sheetOnly":
            problems.append(f"{family.name}: {family.game[1]:.2f} px at {family.game[0] or 'any player camera'}"
                            f", {pixels:.2f} px at {where} -- seen only on paper, and nothing registered")
        else:
            hidden = "" if family.seen_anywhere else f" ({family.hidden_by or 'seen by nobody'})"
            problems.append(f"{family.name}: {pixels:.2f} px at its best audience ({where}){hidden} -- under "
                            f"{LEGIBLE_PIXELS:g} px everywhere. Thicken it in campus_shell.json: the builder "
                            "reads the size straight out of the layout and so does this gate, so the number "
                            "that fixes the pixels is the number that fixes the drawing")
    return problems


def _check_entry(entry: dict, family: "Family", label: str, allowed_audiences: set[str],
                 require_audience: bool) -> list[str]:
    """What both channels owe: a number the model agrees with, an audience that exists, and a reason."""
    problems: list[str] = []
    name = str(family.name)

    if entry.get("mm") is None:
        problems.append(f"{name}: a {label} without mm is a wish, not a number")
    else:
        want = round(family.feature * 1000)
        try:
            claimed = float(entry["mm"])
        except (TypeError, ValueError):
            return [f"{name}: {label} carries mm={entry['mm']!r}, which is not a number"]
        if abs(claimed - want) > MM_TOLERANCE:
            problems.append(f"{name}: {label} says {claimed:g} mm, the model measures {want} mm -- a mark "
                            "that changed size and kept its entry is the stale ledger this gate exists to catch")

    why = str(entry.get("why", ""))
    if len(why) < SHORT_WHY:
        problems.append(f"{name}: a {label} needs at least {SHORT_WHY} characters of reason (this one has "
                        f"{len(why)})")

    audience = entry.get("audience")
    if require_audience:
        if audience is None:
            problems.append(f"{name}: an exemption has to name the drawing that pays for it "
                            f"({', '.join(sorted(allowed_audiences))})")
        elif audience not in allowed_audiences:
            problems.append(f"{name}: exemption names '{audience}', which is not a drawn audience "
                            f"(the paper audiences are {', '.join(sorted(allowed_audiences))})")
        else:
            best = max((score.pixels for score in family.scores.get(audience, []) if score.shown), default=0.0)
            if best < LEGIBLE_PIXELS:
                problems.append(f"{name}: claims {audience} shows it, but that audience gives it "
                                f"{best:.2f} px, under the {LEGIBLE_PIXELS:g} px it would have to earn")
    elif audience is not None:
        problems.append(f"{name}: a {label} is the channel for marks no audience resolves, so it may not "
                        "name one; delete the audience key or register it as an exemption instead")
    return problems


def coverage(data: dict, sources: tuple[str, ...] | None = None) -> tuple[int, list[str]]:
    """Every part name the shell's C# authors has to be a mark the shared model produces, and back again.

    `sources` exists so the check can be pointed at *hypothetical* C#: reading the two files from disk is what
CI wants, and a test that mutates them to prove it can fail is a test that can corrupt the repo.

The C# writes names as interpolation -- `$"{block.id} kerb south"` -- so the comparison is on the literal
    words around the braces: `kerb` and `south` must both appear in some mark's name. That is loose enough to
    survive a block being renamed in the JSON and tight enough that a new part nobody taught the model about
    fails, which is the failure this shared file could otherwise hide: the drawing would omit the part too,
    and the sheet is the only offline evidence anybody has.
    """
    names = [mark.name for mark in massing.marks(data)]
    if sources is None:  # the real files, unless a caller is asking "and if the C# named a part we do not know"
        sources = (massing.BUILDER_FILE.read_text(encoding="utf-8"),
                   massing.MASSING_FILE.read_text(encoding="utf-8"))
    authored: list[str] = []
    for source in sources:
        for match in AUTHORED_NAME.finditer(source):
            literal, interp, expr = match.group("literal"), match.group("interp"), match.group("expr")
            if literal:
                words = _name_words(literal)
            elif interp:
                words = _name_words(re.sub(r"\{[^}]*\}", " ", interp))
            else:
                continue  # `piece.name` and `item.kind`: the name is the data's, and the family check covers it
            if words:
                authored.append(" ".join(words))

    orphans = [name for name in authored
               if not all(word in " ".join(names).lower() for word in name.split())]

    # The other direction: a family the model invents would be drawn and measured with nothing authoring it.
    families = {mark.family for mark in massing.marks(data)}
    authored_families = set(FAMILY_OF_Csharp_NAME) & families
    unauthored = sorted(families - authored_families)
    return len(authored), orphans + [f"family '{name}' is built by the model and authored by nobody" for name in unauthored]


def _name_words(text: str) -> list[str]:
    return [word for word in re.sub(r"[^a-z ]", " ", text.lower()).split() if len(word) > 2]


# Which families the C# names author, by hand: the two directions have to meet somewhere, and this is the
# list that says where. A new family here without a mark in the model is caught by `massing.marks` above.
FAMILY_OF_Csharp_NAME = ("storey", "roof", "parapet", "kerb", "canopy", "fascia", "slab", "pier", "lintel",
                         "fin", "grid line", "mat", "object", "reveal", "glass")


def check_crop_pins() -> list[str]:
    text = PROOF_FILE.read_text(encoding="utf-8")
    return [line for line in CROP_PINS
            if not any(line in raw.strip() and not raw.strip().startswith("//") for raw in text.splitlines())]


# ================================================================================================== output


def report(families: list[Family], audiences: list[Audience], problems: list[str], data: dict,
           height_px: int, notes: list[str]) -> str:
    play = next(a for a in audiences if a.kind == "play")
    marks = sum(len(family.marks) for family in families)
    lines = [f"campus shell: {marks} marks in {len(families)} families, from {LAYOUT_FILE.name}",
             f"play eye {tuple(round(v, 2) for v in play.eye)} at {height_px} px tall, "
             f"{play.fov_degrees:.1f} deg fov; {len(audiences) - 1} other audiences, each with its own "
             "pixel budget", ""]

    legibility = data.get("legibility", {})
    filed = {str(entry.get("family")): entry for entry in (legibility.get("exemptions", []) or [])}
    vanished = {str(entry.get("family")): entry for entry in (legibility.get("notForResolution", []) or [])}

    # `mid axis` is the number `Mark.feature` measures -- the middle of a mark's three sizes, the convention
    # the room's gate established and for the same reason: the axis into the surface a mark is bolted to is
    # nobody's detail. A roof cap's 280 mm of thickness is therefore deliberately not in this table; its
    # 3000 mm parapet is. `tests/ci/test_shell_legibility.py` pins that blindness rather than hiding it.
    head = f"  {'family':<11} {'n':>3} {'mid axis':>9} "
    for audience in audiences:
        head += f"{audience.name.replace('view:', 'v:').replace('shot:', 's:'):>10}"
    lines.append(head + "  verdict")
    for family in sorted(families, key=lambda f: f.game[1]):
        row = f"  {family.name:<11} {len(family.marks):>3} {family.feature * 1000:>7.0f}mm "
        for a in audiences:
            best = max((s.pixels for s in family.scores[a.name] if s.shown), default=0.0)
            row += f"{best:>10.2f}" if best else f"{'--':>10}"
        game, game_px = family.game
        paper, paper_px = family.paper
        stamp = ""
        if family.name in filed:
            stamp = f" [{filed[family.name].get('audience')}]"
        elif family.name in vanished:
            stamp = f" [{vanished[family.name].get('evidence')}]"
        tail = f"{family.status:<11}{stamp:<16} game {game_px:>6.2f} px at {game:<18} paper {paper_px:>6.2f} px"
        if not family.seen_anywhere:
            tail += "   (seen by nobody)"
        lines.append(row + "  " + tail)

    for note in notes:
        lines.append(f"  note: {note}")

    invisible = len(vanished)
    tally = {status: 0 for status in ("clear", "sheetOnly", "unresolved")}
    for family in families:
        tally[family.status] += 1
    if problems:
        lines.append("")
        lines.append(f"{len(problems)} problem(s):")
        lines.extend(f"  - {problem}" for problem in problems)
    else:
        lines.append("")
        lines.append(f"PASS: {tally['clear']} of {len(families)} families resolve in a camera the player "
                     f"owns; {tally['sheetOnly']} resolve only on the sheet and are registered against the "
                     "drawing that pays for them, millimetres re-measured from the same model the builder "
                     f"uses; {tally['unresolved']} filed as drawn to be unresolvable, against the "
                     "impossibility that says so.")
        if invisible != tally["unresolved"]:
            lines.append(f"  note: {invisible} not-for-resolution entries, {tally['unresolved']} unresolved "
                         "families -- these two numbers must be equal, and `ledger` is what keeps them so")
    return "\n".join(lines)


def markdown(data: dict, families: list[Family], audiences: list[Audience]) -> str:
    """A table for docs/CLASSROOM_ART.md, generated so the prose cannot drift from the arithmetic."""
    legibility = data.get("legibility", {})
    filed = {str(entry.get("family")) for entry in legibility.get("exemptions", []) or []}
    vanished = {str(entry.get("family")) for entry in legibility.get("notForResolution", []) or []}
    rows = ["| 家族 | 件数 | 中軸（判定用） | 玩家机位 | 纸面 | 判定 |",
            "|---|---|---|---|---|---|"]
    for family in sorted(families, key=lambda f: (f.game[1], f.name)):
        game, game_px = family.game
        paper, paper_px = family.paper
        note = {"clear": "跟随机位或固定镜头看得见", "sheetOnly": "只在纸上（登记在案）",
                "unresolved": "哪儿都不到 3 px"}[family.status]
        if family.name in filed:
            note += "，`exemptions`"
        if family.name in vanished:
            note += "，`notForResolution`"
        rows.append(f"| `{family.name}` | {len(family.marks)} | {family.feature * 1000:.0f} mm | "
                    f"{game_px:.2f} px（{game}） | {paper_px:.2f} px（{paper}） | {note} |")
    return "\n".join(rows)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--height", type=int, default=1080, help="play-camera render height in pixels")
    parser.add_argument("--json", action="store_true", help="machine-readable verdicts")
    parser.add_argument("--markdown", action="store_true", help="a table for docs/CLASSROOM_ART.md")
    parser.add_argument("--no-occlusion", action="store_true",
                        help="score every mark as if nothing blocked it: the numbers to quote when arguing "
                             "that a mark is hidden rather than small")
    parser.add_argument("--layout", type=Path, default=LAYOUT_FILE, help="the shell layout to read")
    args = parser.parse_args()

    data = json.loads(Path(args.layout).read_text(encoding="utf-8"))
    missing_pins = massing.check_pinned_lines() + check_crop_pins()
    if missing_pins:
        print("FAIL: the shell's C# or the drawing no longer matches what this gate mirrors")
        for line in missing_pins:
            print(f"  {line}")
        print("Re-read the file and update the pin; do not quietly measure an older building.")
        return 1

    families, audiences = measure(data, args.height, use_occlusion=not args.no_occlusion)
    problems = ledger(data, families, audiences, audit=not args.no_occlusion)
    authored, orphans = coverage(data)
    if orphans:
        problems.append(f"{len(orphans)} authored part name(s) in the C# that the shared model does not "
                        f"produce: {', '.join(orphans)} -- the drawing would omit them too")

    if args.markdown:
        print(markdown(data, families, audiences))
        return 0 if not problems else 1
    if args.json:
        payload = {
            "height_px": args.height,
            "audiences": [{"name": a.name, "kind": a.kind, "pxAcross": round(a.px_across, 1),
                           "half": round(a.half, 4), "pixelsPerMetreAt10m": round(a.pixels(1.0, 10.0), 3)}
                          for a in audiences],
            "families": {f.name: {"marks": len(f.marks),
                                  # `feature_mm` is what the gate judges -- the middle axis of the family's
                                  # thinnest mark. `thinnest_axis_mm` is that same mark's smallest axis, which
                                  # is deliberately *not* judged (see `Mark.feature`), and is printed so the
                                  # reader can see the number being skipped.
                                  "feature_mm": round(f.feature * 1000, 3),
                                  "thinnest_axis_mm": round(min(min(mark.size) for mark in f.marks) * 1000, 3),
                                  "bestAudience": f.best[0], "bestPx": round(f.best[1], 3),
                                  "seen": f.seen_anywhere,
                                  "hiddenBy": f.hidden_by,
                                  "perAudience": {a: round(max((s.pixels for s in f.scores[a] if s.shown),
                                                               default=0.0), 3) for a in f.scores}}
                         for f in families},
            "authoredNames": authored,
            "problems": problems,
        }
        print(json.dumps(payload, ensure_ascii=False, indent=1))
        return 0 if not problems else 1

    notes = [] if args.no_occlusion else [
        "the play camera hovers outside the classroom, so the room's own mass is an occluder here",
        f"{authored} authored part names in the C# all map to a mark the shared model builds",
    ]
    if args.no_occlusion:
        notes.append("--no-occlusion: walls are switched off, so these are the numbers to quote when "
                     "arguing that a mark is hidden rather than small")
    print(report(families, audiences, problems, data, args.height, notes))
    return 0 if not problems else 1


if __name__ == "__main__":
    raise SystemExit(main())
