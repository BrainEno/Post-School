#!/usr/bin/env python3
"""Check the authored exploration shots: placement, trigger floors, and whether each shot earns its keep.

Stage 1's second half (docs/VISUAL_FIDELITY_PLAN.md). The first half put a portrait on the person the
player talks to; this is the room's own framing, which the technical direction (docs/VISUAL_TECHNICAL_
DIRECTION.md §2.5) asks for as authored shots rather than one free-follow distance. The follow camera is
what made "the classroom has no detail" true even where the commitment exists: the blackboard wall is
18.99 m from its eye position, so an 18 mm chalk line is 1.0 px there, and no amount of painting changes
that. A shot exists to change the distance.

So each shot in classroom_layout.json's `shots` is checked on three counts, all of them arithmetic on
data this repo already holds:

  * **placement** -- inside the room with margin, not inside furniture at body height, not inside its own
    trigger volume unless it is raised over the player (a camera at eye height in the volume the player
    is standing in is inside the player's capsule), and far enough from every other shot's camera;
  * **the trigger floor** -- a rect the player can actually reach: inside the room, non-overlapping with
    furniture and with every other shot's floor, big enough to hit while walking and small enough to mean
    something;
  * **earning its keep** -- the mark budget at the plane the shot frames. Each shot declares the
    smallest meaningful authored feature for its subject in markMillimetres; that feature must reach
    at least 3 px there, and the shot must show it with *more* pixels than the follow camera would from
    where the player starts. A shot that only re-composes without gaining pixels is a
    cinematography claim, not a fidelity one, and this project cannot verify cinematography offline -- so
    it is asked to show pixels instead.

Subject anchors are never typed: a shot names its subject (`blackboard`, `podium`, `window_west_south`,
`curtain`, `wakeDesk`) and the anchor is read back out of the same layout block, the way the builder reads
it. That is the whole point of the `subject` field: a shot that says "z: 11.2" is a shot nobody maintains.

Usage:
  python3 tools/fixed_shot_check.py [--height 1080] [--json] [--map]
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

import detail_legibility_check as legibility  # noqa: E402  (the shared framing maths, not a copy)

LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
LAYOUT_CODE = ROOT / "Assets" / "Scripts" / "World" / "ClassroomLayout.cs"

WALL_MARGIN = 0.40          # a camera in a wall corner is a bug, not a shot
CAMERA_MIN_Y = 0.90
CAMERA_MAX_Y = 2.90
RAISED_Y = 1.90             # above this, a camera may stand over its own volume (the player is under it)
CAMERA_SEPARATION = 0.30    # two cameras closer than this flip-flop on the same floor point
MIN_SUBJECT_DISTANCE = 0.60
MAX_SUBJECT_DISTANCE = 12.0
MARK_METRES = 0.010         # default mark size for the projection arithmetic unit test
MIN_MARK_PIXELS = 3.0       # each shot's declared detail must reach this at the framed plane
MIN_MARK_MILLIMETRES = 1.0
MAX_MARK_MILLIMETRES = 100.0
MIN_VOLUME_AREA = 1.0
MAX_VOLUME_AREA = 14.0
VOLUME_FURNITURE_CLEARANCE = 0.15
MIN_NOTE = 40               # a shot without a reason in the data is a shot nobody defends later


def room_box(layout: dict) -> tuple[float, float, float, float, float]:
    room = layout["room"]
    half_w = room["width"] / 2.0
    z_min = room["centerZ"] - room["depth"] / 2.0
    z_max = room["centerZ"] + room["depth"] / 2.0
    return half_w, z_min, z_max, room["height"], room["wallThickness"]


def furniture_rects(layout: dict) -> list[tuple[str, float, float, float, float]]:
    """(name, minX, maxX, minZ, maxZ) for everything solid on the floor, from the layout's own numbers.

    These are the rects a camera must not stand in at body height and a trigger floor must not sit in:
    the 24 desks and their chairs from the seating grid, the protagonist's desk, and the podium.
    """
    out: list[tuple[str, float, float, float, float]] = []
    seating = layout["seating"]
    half_desk_x = seating["deskWidth"] / 2.0
    half_desk_z = seating["deskDepth"] / 2.0
    half_chair = seating["chairSize"] / 2.0
    for column in seating["columns"]:
        for row in seating["rows"]:
            out.append((f"desk {column:g}/{row:g}", column - half_desk_x, column + half_desk_x,
                        row - half_desk_z, row + half_desk_z))
            chair_z = row + seating["chairOffsetZ"]
            out.append((f"chair {column:g}/{row:g}", column - half_chair, column + half_chair,
                        chair_z - half_chair, chair_z + half_chair))
    wake = layout["wakeDesk"]
    out.append(("wake desk", wake["positionX"] - wake["width"] / 2.0, wake["positionX"] + wake["width"] / 2.0,
                wake["positionZ"] - wake["depth"] / 2.0, wake["positionZ"] + wake["depth"] / 2.0))
    podium = layout["podium"]
    out.append(("podium", podium["positionX"] - podium["width"] / 2.0, podium["positionX"] + podium["width"] / 2.0,
                podium["positionZ"] - podium["depth"] / 2.0, podium["positionZ"] + podium["depth"] / 2.0))
    return out


def subject_anchor(layout: dict, subject: str) -> tuple[float, float, float] | None:
    """Where the thing a shot frames is, read out of the layout rather than typed into the shot.

    The mirrors of ClassroomLayout.TryGetSubjectAnchor and ClassroomBuilder.WallPlane, and the only reason
    either can be trusted before Unity runs: a shot aimed at a window has to aim at the plane the window is
    built on, which sits half a wall thickness outside the room's inner face.
    """
    half_w, z_min, z_max, height, wall = room_box(layout)
    if subject == "blackboard":
        board = layout["blackboard"]
        return (0.0, board["sillHeight"] + board["height"] / 2.0, z_max)
    if subject == "podium":
        podium = layout["podium"]
        return (podium["positionX"], podium["height"], podium["positionZ"])
    if subject == "wakeDesk":
        wake = layout["wakeDesk"]
        return (wake["positionX"], wake["height"], wake["positionZ"])
    if subject == "curtain":
        return (0.0, layout["frontWall"]["curtainTop"] * 0.5, z_min)
    if subject.startswith("window:"):
        opening_id = subject.split(":", 1)[1]
        for opening in layout.get("windows", []):
            if opening.get("id") != opening_id:
                continue
            y = opening["sillHeight"] + opening["height"] / 2.0
            along = opening["centerAlong"]
            half = wall * 0.5
            if opening["wall"] == "west":
                return (-half_w - half, y, z_min + along)
            if opening["wall"] == "east":
                return (half_w + half, y, z_min + along)
            if opening["wall"] == "back":
                return (-half_w + along, y, z_max + half)
            if opening["wall"] == "front":
                return (-half_w + along, y, z_min - half)
            return None
        return None
    return None


def overlap(a, b) -> float:
    """Area of intersection of two (minX, maxX, minZ, maxZ) rects."""
    dx = min(a[1], b[1]) - max(a[0], b[0])
    dz = min(a[3], b[3]) - max(a[2], b[2])
    return dx * dz if dx > 0.0 and dz > 0.0 else 0.0


def point_in_rect(point, rect, pad: float = 0.0) -> bool:
    return (rect[0] - pad <= point[0] <= rect[1] + pad
            and rect[2] - pad <= point[1] <= rect[3] + pad)


def distance_between_cameras(a: dict, b: dict) -> float:
    return math.dist((a["camera"]["x"], a["camera"]["y"], a["camera"]["z"]),
                     (b["camera"]["x"], b["camera"]["y"], b["camera"]["z"]))


def class_fields(name: str) -> set[str]:
    """Public serialized field names of one class in ClassroomLayout.cs, read by brace matching.

    JsonUtility drops an unknown key without a word. A shot whose `fov` was misspelled would then shoot at
    the class default, and a volume written as `{"minX": ..., "maxX": ...}` under some other name would
    hand the director an empty rect -- both look like a camera bug in play, not a data bug in review.
    """
    text = LAYOUT_CODE.read_text(encoding="utf-8")
    header = f"public sealed class {name}"
    start = text.index(header)
    open_brace = text.index("{", start)
    depth = 0
    for index in range(open_brace, len(text)):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                body = text[open_brace:index]
                break
    else:
        raise SystemExit(f"{LAYOUT_CODE.name}: {name} has no balanced body; the check would pass on nothing")

    # `\s*(?:=[^;]*)?;` because a serialized field with a default -- `public float fov = 45f;` -- is the
    # common case here, and a check that only saw the fields without one would report them as missing.
    # `(?:=(?![>])[^;]*)?` because a serialized field with a default -- `public float fov = 45f;` -- is the
    # common case here, and a check that only saw the fields without one would report them as missing. The
    # `(?![>])` is what keeps an expression-bodied property (`public float Area => ...`) out of the set:
    # without it, `=` matches the first character of `=>` and the gate's own field list starts lying.
    fields = set(re.findall(r"public\s+(?:float|string|Vector3|ShotRect)\s+(\w+)\s*(?:=(?!>)[^;]*)?;", body))
    if not fields:
        raise SystemExit(f"{LAYOUT_CODE.name}: no {name} fields found; the check would pass on nothing")
    return fields


def incomplete(shot: dict) -> bool:
    """True when a shot cannot be measured at all, so the geometry checks have to be skipped.

    The reason this exists is the failure the field checks above name: a nested block with a key the C#
    type does not have. Measuring that anyway would either crash the gate -- turning a clear FAIL into a
    traceback nobody reads -- or quietly substitute a zero and report the shot as badly placed for a reason
    that is not the actual one.
    """
    camera, volume = shot.get("camera"), shot.get("volume")  # noqa: F841 (shape is what matters here)
    mark_mm = shot.get("markMillimetres")
    return (not isinstance(camera, dict) or set(camera) != {"x", "y", "z"}
            or not isinstance(volume, dict) or set(volume) != {"minX", "maxX", "minZ", "maxZ"}
            or not isinstance(shot.get("fov"), (int, float))
            or not isinstance(mark_mm, (int, float))
            or not MIN_MARK_MILLIMETRES <= mark_mm <= MAX_MARK_MILLIMETRES)


def check_shot(layout: dict, shot: dict, follow_eye, follow_fov: float, height_px: float,
               furniture, others: list[dict]) -> tuple[dict, list[str]]:
    issues: list[str] = []
    half_w, z_min, z_max, room_h, wall = room_box(layout)
    cam = shot["camera"]
    eye = (cam["x"], cam["y"], cam["z"])

    anchor = subject_anchor(layout, shot.get("subject", ""))
    if anchor is None:
        issues.append(f"subject {shot.get('subject')!r} is not one this room can resolve "
                      "(blackboard, podium, wakeDesk, curtain, window:<id>)")
        return {"id": shot.get("id")}, issues

    distance = math.dist(eye, anchor)
    fov = float(shot["fov"])
    mark_mm = float(shot["markMillimetres"])
    mark_metres = mark_mm / 1000.0
    mark_px = legibility.projected_pixels(mark_metres, distance, fov, height_px)
    follow_px = legibility.projected_pixels(mark_metres, math.dist(follow_eye, anchor), follow_fov, height_px)

    # ---- placement
    if not (-half_w + WALL_MARGIN <= eye[0] <= half_w - WALL_MARGIN
            and z_min + WALL_MARGIN <= eye[2] <= z_max - WALL_MARGIN):
        issues.append(f"camera {eye[0]:.2f}/{eye[2]:.2f} is not inside the room with {WALL_MARGIN} m of wall margin")
    if not CAMERA_MIN_Y <= eye[1] <= CAMERA_MAX_Y:
        issues.append(f"camera height {eye[1]:.2f} m is outside the {CAMERA_MIN_Y}-{CAMERA_MAX_Y} m band "
                      "a shot is handheld at")
    if eye[1] < layout["seating"]["deskHeight"] + 0.2:
        for name, *rect in furniture:
            if point_in_rect((eye[0], eye[2]), rect, -VOLUME_FURNITURE_CLEARANCE):
                issues.append(f"camera is inside the {name} footprint at {eye[1]:.2f} m, which is body height")
                break
    if not MIN_SUBJECT_DISTANCE <= distance <= MAX_SUBJECT_DISTANCE:
        issues.append(f"{distance:.2f} m from its subject is outside the {MIN_SUBJECT_DISTANCE}-{MAX_SUBJECT_DISTANCE} m a shot is framed at")

    volume = (shot["volume"]["minX"], shot["volume"]["maxX"], shot["volume"]["minZ"], shot["volume"]["maxZ"])
    inside_own = point_in_rect((eye[0], eye[2]), volume)
    if inside_own and eye[1] < RAISED_Y:
        issues.append("camera stands inside its own trigger volume at eye height, so it is inside the "
                      f"player; raise it above {RAISED_Y} m or move it clear of the volume")

    for other in others:
        if other is shot:  # by identity: two shots that share an id must still be compared with each other
            continue
        if other.get("id") == shot.get("id"):
            issues.append("another shot has the same id; the log would not say which one cut")
        if distance_between_cameras(shot, other) < CAMERA_SEPARATION:
            issues.append(f"camera sits within {CAMERA_SEPARATION} m of shot {other['id']}'s camera")
        other_volume = (other["volume"]["minX"], other["volume"]["maxX"],
                        other["volume"]["minZ"], other["volume"]["maxZ"])
        if overlap(volume, other_volume) > 1e-6:
            issues.append(f"trigger floor overlaps {other['id']}'s; one floor point would claim two shots")
        if other.get("subject") == shot.get("subject"):
            issues.append(f"shot {other['id']} frames the same subject; two shots of one subject need "
                          "a reason, and the reason belongs in the note")

    # ---- trigger floor
    # Where the slice starts the player: no shot may already be standing on them at the first frame, or
    # the opening cutscene plays out of a corner nobody chose.
    wake = (layout["wakeDesk"]["positionX"], layout["wakeDesk"]["positionZ"])
    if point_in_rect(wake, volume):
        issues.append("trigger floor covers the protagonist's desk, where the player starts: the room would "
                      "cut to this shot before anyone has control")

    area = (volume[1] - volume[0]) * (volume[3] - volume[2])
    if volume[1] <= volume[0] or volume[3] <= volume[2]:
        issues.append("trigger floor is empty or inverted")
    if not MIN_VOLUME_AREA <= area <= MAX_VOLUME_AREA:
        issues.append(f"trigger floor covers {area:.1f} m², outside {MIN_VOLUME_AREA}-{MAX_VOLUME_AREA} m²")
    if not (-half_w <= volume[0] and volume[1] <= half_w and z_min <= volume[2] and volume[3] <= z_max):
        issues.append("trigger floor reaches past the room")
    for name, *rect in furniture:
        if overlap(volume, rect) > 1e-6:
            issues.append(f"trigger floor overlaps the {name}, where the player cannot stand")
            break

    # ---- earning its keep
    if mark_px < MIN_MARK_PIXELS:
        issues.append(
            f"a {mark_mm:.0f} mm mark reaches {mark_px:.1f} px at {distance:.2f} m with a "
            f"{fov:g} deg lens; the floor is {MIN_MARK_PIXELS:g} px, and this shot is why the detail exists"
        )
    if mark_px <= follow_px:
        issues.append(
            f"a {mark_mm:.0f} mm mark gets {mark_px:.1f} px here against {follow_px:.1f} px from "
            "the follow camera -- a shot that shows fewer pixels than the free camera is a re-composition, "
            "and the fidelity claim has to be paid for in pixels"
        )

    note = shot.get("note") or ""
    if len(note) < MIN_NOTE:
        issues.append(f"note is {len(note)} characters; a shot needs its reason in the data (>= {MIN_NOTE})")

    return {"id": shot["id"], "subject": shot["subject"], "distance": round(distance, 3),
            "fov": fov, "camera": [round(v, 3) for v in eye],
            "volume": [round(v, 3) for v in volume], "volume_area": round(area, 2),
            "mark_mm": mark_mm, "mark_px": round(mark_px, 2), "follow_mark_px": round(follow_px, 2),
            "gain": round(mark_px / follow_px, 2) if follow_px else None,
            "pixel_mm": round(1000.0 * (2.0 * distance * math.tan(math.radians(fov) * 0.5) / height_px), 2)}, issues


def ascii_map(layout: dict, shots: list[dict], furniture) -> str:
    """A plan view in the terminal: furniture, each shot's floor, and where its camera stands.

    A rendered thumbnail would need Unity; the layout is 2D at floor level, and the one thing worth
    looking at is whether a trigger floor is somewhere the player can walk and a camera is somewhere they
    are not. That is answerable in characters.
    """
    half_w, z_min, z_max, height, wall = room_box(layout)
    cols, rows = 60, 24
    grid = [[" "] * cols for _ in range(rows)]

    def put(x: float, z: float, mark: str, rect=None, force: bool = False) -> None:
        x0, x1, z0, z1 = rect if rect else (x, x + 0.001, z, z + 0.001)
        for c in range(int((x0 + half_w) / (2 * half_w) * cols), int((x1 + half_w) / (2 * half_w) * cols) + 1):
            for r in range(int((z0 - z_min) / (z_max - z_min) * rows), int((z1 - z_min) / (z_max - z_min) * rows) + 1):
                if 0 <= c < cols and 0 <= r < rows and (force or grid[r][c] == " "):
                    grid[r][c] = mark

    for name, *rect in furniture:
        if name.startswith(("desk", "chair")):
            put(0, 0, "#", rect)
        else:
            put(0, 0, "P" if name == "podium" else "W", rect)
    floors, cameras = "abcd", "ABCD"
    for index, shot in enumerate(shots):
        volume = (shot["volume"]["minX"], shot["volume"]["maxX"], shot["volume"]["minZ"], shot["volume"]["maxZ"])
        put(0, 0, floors[index % 4], volume)
    for index, shot in enumerate(shots):
        # forced: a camera that stands on a floor another shot owns must be visible in the drawing, because
        # "the camera is inside someone else's trigger floor" is exactly the layout mistake this map is for.
        put(shot["camera"]["x"], shot["camera"]["z"], cameras[index % 4], force=True)
    header = f"plan view, z from {z_min:g} (bottom, the curtain) to {z_max:g} (top, the board), x from {-half_w:g} to {half_w:g}"
    lines = [header, "        # desk/chair   W wake desk   P podium   letter = a shot's floor, capital = its camera"]
    lines += ["".join(row).rstrip() for row in reversed(grid)]
    return "\n".join(lines)


def allowed_fields(shot: dict) -> set[str]:
    """Which of the two nested blocks a shot never got at all."""
    return {group for group in ("camera", "volume") if not isinstance(shot.get(group), dict)}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--height", type=float, default=1080.0)
    parser.add_argument("--layout", type=Path, default=LAYOUT_FILE)
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--map", action="store_true", help="draw the plan view")
    args = parser.parse_args(argv)

    layout = json.loads(args.layout.read_text(encoding="utf-8"))
    shots = layout.get("shots")
    issues: list[str] = []
    if not shots:
        print(f"FAIL {args.layout.name}: no `shots` block; the room is still one free-follow distance")
        return 1

    shot_fields = class_fields("CameraShot")
    rect_fields = class_fields("ShotRect")
    for shot in shots:
        label = shot.get("id", "?")
        for key in shot:
            if key not in shot_fields:
                issues.append(f"{label}: key {key!r} is not a field of CameraShot, so JsonUtility will "
                              "drop it and the runtime will not see it")
        for group, allowed in (("camera", {"x", "y", "z"}), ("volume", rect_fields)):
            for key in shot.get(group, {}):
                if key not in allowed:
                    issues.append(f"{label}: {group}.{key!r} is not a field of the C# type, so it is "
                                  "silently dropped and the value the runtime uses is the default")
        missing = allowed_fields(shot)
        if missing:
            issues.append(f"{label}: no {', '.join(sorted(missing))} in the data; a shot must state its own "
                          "camera and floor rather than lean on a class default")

    eye = legibility.camera(layout)
    follow_fov = legibility.field_of_view()
    furniture = furniture_rects(layout)
    rows = []
    measurable: list[dict] = []
    for shot in shots:
        label = shot.get("id", "?")
        if incomplete(shot):
            issues.append(f"{label}: the camera/volume/fov/detail-mark fields are not complete or valid, "
                          "so this shot's placement, floor and framing could not be measured at all")
            rows.append({"id": label})
            continue
        # Only shots that can be measured are compared against each other, and only shots already accepted
        # are in the list -- a broken shot compared as though it had a rect would report a collision with a
        # floor that does not exist.
        measurable.append(shot)
        row, problems = check_shot(layout, shot, eye, follow_fov, args.height, furniture, measurable)
        rows.append(row)
        issues += [f"{row['id']}: {problem}" for problem in problems]

    if args.json:
        print(json.dumps({"followEye": [round(v, 3) for v in eye], "followFov": follow_fov,
                          "shots": rows, "issues": issues}, indent=2, sort_keys=True))
        return 1 if issues else 0

    print(f"authored exploration shots: {len(shots)} at a {args.height:0} px frame")
    print(f"baseline: the follow camera at ({eye[0]:.2f}, {eye[1]:.2f}, {eye[2]:.2f}), fov {follow_fov:g} deg")
    for row in rows:
        if "distance" not in row:  # an unmeasurable shot, already named in the failures below
            continue
        print(f"  {row['id']:<16} {row['subject']:<18} {row['distance']:>5.2f} m  fov {row['fov']:>4.1f}  "
              f"1 px = {row['pixel_mm']:>5.2f} mm  {row['mark_mm']:.0f} mm -> {row['mark_px']:>5.1f} px "
              f"(follow {row['follow_mark_px']:>4.1f} px, x{row['gain']})")
    if args.map:
        print(ascii_map(layout, measurable, furniture))
    for issue in issues:
        print(f"  FAIL {issue}")
    if issues:
        print(f"\n{len(issues)} problem(s) with the authored shots.")
        return 1
    print("\nPASS: every shot is placed in the room, triggers on floor the player can reach, and resolves "
          f"its declared subject detail at >= {MIN_MARK_PIXELS:g} px.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
