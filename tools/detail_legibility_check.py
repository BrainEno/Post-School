#!/usr/bin/env python3
"""Does the classroom's authored detail survive the camera it is played through?

The room carries real craft in code -- 32 hand-placed boxes in ClassroomBuilder.cs: chalk lines
drawn over the blackboard, a notice pinned to the wall, a clock hand, wainscots, a dado rail, an
aisle band inlay, tally marks under the board. None of it is texture, so every one of those marks
is a box whose thin axis is 5 mm to 30 mm. A box thinner than one pixel of the render target is not
detail: with URP's MSAA at 1x (Assets/Settings/PC_RPAsset.asset, m_MSAA: 1) it does not even alias
nicely, it samples in and out of existence as the camera drifts, which is what "the room has no
detail" looks like from the inside even though the detail is committed.

So this measures the one thing that decides whether an authored mark is worth drawing: its projected
size at the framing the game actually uses. The numbers come from the repo, never restated here --

  * the room and the seating from Assets/Resources/World/classroom_layout.json,
  * the field of view from Assets/Scenes/PostSchool_Prototype.unity (Camera.field of view),
  * the eye position from Assets/Scripts/Core/FollowCamera.cs's serialized default offset,
  * every Box("name", parent, position, size, ...) in Assets/Scripts/World/ClassroomBuilder.cs.

The rule: feature_px = feature_metres / (2 * distance * tan(fov / 2)) * render_height_px, and a mark
must reach 1.0 px at the CLOSEST point the camera can ever be from it. "feature" is the MIDDLE of a
box's three dimensions, not the smallest: a chalk line is 18 mm wide and 5 mm thick, and the 5 mm is
its normal into the wall -- no camera ever resolves it and no player misses it. What has to survive is
the narrow axis that lies in the surface, which is the middle one. Where the tool can resolve a
box's world position it uses the true distance; where the box sits under a group whose transform it
cannot resolve it uses the room-wide minimum distance, which is the most generous assumption
available -- so every box this reports is sub-pixel from everywhere in the room, not just from the
back row. Nothing is skipped silently: unresolved sizes are counted and printed.

Run: python3 tools/detail_legibility_check.py [--height 1080] [--json]
Exit code 1 lists the boxes that no player can see.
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
LAYOUT_FILE = ROOT / "Assets/Resources/World/classroom_layout.json"
SCENE_FILE = ROOT / "Assets/Scenes/PostSchool_Prototype.unity"
FOLLOW_CAMERA_FILE = ROOT / "Assets/Scripts/Core/FollowCamera.cs"
CLASSROOM_BUILDER_FILE = ROOT / "Assets/Scripts/World/ClassroomBuilder.cs"

# Group transforms that ClassroomBuilder creates without touching their localPosition: their children's
# local coordinates are world coordinates, so those boxes can be measured from where they really are.
UNOFFSET_GROUPS = {"root", "shell", "wall", "marks", "grid", "ceiling"}

# A mark one pixel tall is the physical floor. 1.0 px is not "readable" -- it is "not invisible".
MIN_PIXELS = 1.0

# Three pixels is where a drawn mark starts to read as a deliberate line rather than as noise, and it
# is the number a 2 px chalk stroke needs to survive with MSAA at 1x (see PC_RPAsset m_MSAA).
LEGIBLE_PIXELS = 3.0

# ClassroomBuilder adds geometry through two helpers with different argument orders. A third helper
# would not be silently missed: read_boxes counts what it did not look at and main() prints it.
HELPERS = {
    "Box": {"name": 0, "parent": 1, "position": 2, "size": 3},
    "Part": {"name": 1, "parent": 0, "position": 3, "size": 4},
}


@dataclass(frozen=True)
class Box:
    name: str
    parent: str
    feature: float
    position: tuple[float, float, float] | None
    # True when one of the three size expressions is a value only Unity holds (a `door.height`, a
    # loop-derived span). The middle axis is then bounded rather than known: with two of three
    # dimensions resolved it can never be smaller than the smaller known one, which is the only
    # property the 1 px test needs. Never an estimate of the truth, always a floor.
    bounded: bool = False

    @property
    def measured(self) -> bool:
        return self.position is not None


@dataclass(frozen=True)
class Verdict:
    box: Box
    metres: float
    px_at_closest: float
    px_at_playback: float

    @property
    def note(self) -> str:
        tags = []
        if not self.box.measured:
            tags.append("nearest-corner bound")
        if self.box.bounded:
            tags.append("size floor")
        return "  ".join(tags) if tags else "measured"


def environment(layout: dict, source: str) -> dict[str, float]:
    """Every identifier ClassroomBuilder is allowed to write inside a Vector3 literal.

    Only the layout's scalar fields: the builder's `float halfH = ...` locals are method-scoped and are
    resolved by method_local_env, because `t`, `z` and `depth` are reused across methods with different
    values. Dotted names are not Python names, so `evaluate` substitutes them textually first.
    """
    env: dict[str, float] = {}

    def harvest(prefix: str, node: dict) -> None:
        for key, value in node.items():
            if isinstance(value, bool):
                continue
            if isinstance(value, (int, float)):
                env[f"{prefix}.{key}"] = float(value)
            elif isinstance(value, dict):
                harvest(f"{prefix}.{key}", value)

    for key, value in layout.items():
        if isinstance(value, dict):
            harvest(key, value)
    for short_form, value in list(env.items()):
        env.setdefault(f"layout.{short_form}", value)  # the builder writes both `room.width` and `layout.room.width`

    # `BlackboardDimensions board = layout.blackboard;` -- the builder's own alias, resolved the same way.
    for _type, alias, target in re.findall(r"(\w+) (\w+) = layout\.(\w+);", source):
        prefix, alias_prefix = f"layout.{target}.", f"{alias}."
        for key, value in list(env.items()):
            if key.startswith(prefix):
                env.setdefault(alias_prefix + key[len(prefix):], value)
    return env


def method_local_env(source: str, index: int, env: dict[str, float]) -> dict[str, float]:
    """The `float halfH = board.height * 0.5f;` locals that are in scope at `index`.

    Scoping is per method on purpose: `t`, `z` and `face` are reused across methods with different
    values, and a name that appears twice inside one method is ambiguous there too and stays unknown.
    """
    heads = [(m.start(), m.end()) for m in re.finditer(r"private static [\w<>\[\]?]+ \w+\(", source)]
    start = 0
    end = len(source)
    for position, open_end in heads:
        if position < index:
            start = position
        else:
            end = position
            break
    scoped = dict(env)
    definitions: dict[str, list[str]] = {}
    for match in re.finditer(r"^\s*(?:const )?float (\w+) = ([^;]+);", source[start:end], re.MULTILINE):
        definitions.setdefault(match.group(1), []).append(match.group(2))
    pending = {name: exprs[0] for name, exprs in definitions.items() if len(exprs) == 1}
    for _ in range(6):  # a local may lean on another local; resolve until it stops moving
        progress = False
        for name, expression in list(pending.items()):
            value = evaluate(expression, scoped)
            if value is not None:
                scoped[name] = value
                del pending[name]
                progress = True
        if not progress:
            break
    return scoped


def evaluate(expression: str, env: dict[str, float]) -> float | None:
    """Evaluates one C# float expression out of a Vector3 literal. None when it needs a runtime value."""
    text = re.sub(r"(\d)f\b", r"\1", expression)
    text = text.replace("Mathf.Min", "min").replace("Mathf.Max", "max")
    names: dict[str, float] = {}
    for index, key in enumerate(sorted(env, key=len, reverse=True)):  # longest first: layout.room.width wins over room.width
        if key in text:
            alias = f"v{index}"
            text = text.replace(key, alias)
            names[alias] = env[key]
    leftover = [
        token
        for token in re.findall(r"[A-Za-z_][A-Za-z_0-9]*", text)
        if token not in names and token not in {"min", "max"}
    ]
    if leftover:
        return None  # still depends on something only Unity knows at runtime (`door.width`, a loop index)
    try:
        return float(eval(text, {"__builtins__": {}}, names))  # noqa: S307 - the grammar is three arithmetic functions and numbers
    except Exception:  # noqa: BLE001 - reported as unresolved by the caller, never swallowed into a pass
        return None


def vector3_after(text: str, index: int) -> tuple[str, int] | None:
    """Grabs the contents of the next `new Vector3( ... )`, balancing parens so Quaternion.Euler survives."""
    found = re.compile(r"new Vector3\s*\(").search(text, index)
    if found is None:
        return None
    depth = 0
    start = found.end()
    for i in range(found.end() - 1, len(text)):
        if text[i] == "(":
            depth += 1
        elif text[i] == ")":
            depth -= 1
            if depth == 0:
                return text[start:i], i + 1
    return None


def call_arguments(text: str, open_paren: int) -> tuple[list[str], int] | None:
    """Splits one call's argument list at depth zero, so nested Vector3(...) and Quaternion.Euler(...) survive."""
    depth = 0
    for i in range(open_paren, len(text)):
        if text[i] == "(":
            depth += 1
        elif text[i] == ")":
            depth -= 1
            if depth == 0:
                return split_args(text[open_paren + 1:i]), i + 1
    return None


def enclosing_method(source: str, index: int) -> str:
    """The name of the C# method a character offset sits in, used to label boxes built in a loop."""
    heads = [(m.start(), m.group(1)) for m in re.finditer(r"private static [\w<>\[\]?]+ (\w+)\(", source)]
    label = "?"
    for position, name in heads:
        if position < index:
            label = name
        else:
            break
    return label


def read_boxes(layout: dict) -> tuple[list[Box], list[str]]:
    """Every Box("name", parent, position, size, material[, rotation]) in the classroom builder.

    A box whose size depends on something only Unity holds at runtime (a loop variable, a per-desk
    parameter) is not dropped quietly: it comes back in the second list, named and counted, because a
    verdict that silently covers two thirds of the room is worse than no verdict.
    """
    source = CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8")
    env = environment(layout, source)
    boxes: list[Box] = []
    unresolved: list[str] = []
    for match in re.finditer(r"\b(%s)\(" % "|".join(HELPERS), source):
        helper = match.group(1)
        slots = HELPERS[helper]
        line_start = source.rfind("\n", 0, match.start()) + 1
        if "static " in source[line_start:match.start()]:
            continue  # the helper's own declaration, not a call
        parsed = call_arguments(source, match.end() - 1)
        if parsed is None:
            unresolved.append(f"{helper}(...) unreadable call")
            continue
        arguments = parsed[0]
        if len(arguments) <= slots["size"]:
            unresolved.append(f"{helper}(...) with fewer arguments than the signature expects")
            continue
        label = arguments[slots["name"]].strip()
        if label.startswith('"') or label.startswith('$"'):
            label = re.sub(r'^\$?"|"$', "", label)
        else:
            label = f"{enclosing_method(source, match.start())}: {label}"
        parent = arguments[slots["parent"]].strip()
        scoped = method_local_env(source, match.start(), env)
        size_chunk = vector3_after(arguments[slots["size"]], 0)
        if size_chunk is None:
            unresolved.append(f"{label} <- no Vector3 size ({arguments[slots['size']].strip()})")
            continue
        sizes = [evaluate(part, scoped) for part in split_args(size_chunk[0])]
        known = sorted(float(value) for value in sizes if value is not None)
        if len(sizes) != 3 or len(known) < 2:
            unresolved.append(f"{helper} {label} <- {size_chunk[0]}")
            continue
        # The middle axis is what a camera has to resolve on a flat mark. With one dimension unknown,
        # the middle can never fall below the smaller of the two known ones, so that floor is honest.
        dimensions = known if len(known) == 3 else [known[0], known[0], known[1]]
        position_chunk = vector3_after(arguments[slots["position"]], 0)
        position = (
            [evaluate(part, scoped) for part in split_args(position_chunk[0])]
            if position_chunk is not None
            else []
        )
        exact = parent in UNOFFSET_GROUPS and len(position) == 3 and all(value is not None for value in position)
        boxes.append(
            Box(
                name=label,
                parent=parent,
                feature=dimensions[1],  # the middle axis: what a flat mark actually presents to a camera
                bounded=len(known) == 2,
                position=tuple(float(value) for value in position) if exact else None,  # type: ignore[misc]
            )
        )
    return boxes, unresolved


def split_args(text: str) -> list[str]:
    parts: list[str] = []
    depth = 0
    current = ""
    for char in text:
        if char in "([":
            depth += 1
        elif char in ")]":
            depth -= 1
        if char == "," and depth == 0:
            parts.append(current.strip())
            current = ""
        else:
            current += char
    parts.append(current.strip())
    return [part for part in parts if part]


def camera(layout: dict) -> tuple[float, float, float]:
    offset = re.search(r"_offset = new Vector3\(([^)]*)\)", FOLLOW_CAMERA_FILE.read_text(encoding="utf-8"))
    if offset is None:
        raise SystemExit(f"{FOLLOW_CAMERA_FILE.name}: cannot find FollowCamera's serialized _offset")
    eye = [float(value.strip().rstrip("f")) for value in offset.group(1).split(",")]
    wake = layout["wakeDesk"]
    return (wake["positionX"] + eye[0], eye[1], wake["positionZ"] + eye[2])


def field_of_view() -> float:
    scene = SCENE_FILE.read_text(encoding="utf-8")
    found = re.search(r"^\s*field of view: ([\d.]+)", scene, re.MULTILINE)
    if found is None:
        raise SystemExit(f"{SCENE_FILE.name}: cannot read the camera's field of view")
    return float(found.group(1))


def room_corners(layout: dict) -> list[tuple[float, float, float]]:
    room = layout["room"]
    return [
        (x, y, z)
        for x in (-room["width"] / 2, room["width"] / 2)
        for y in (0.0, room["height"])
        for z in (room["centerZ"] - room["depth"] / 2, room["centerZ"] + room["depth"] / 2)
    ]


def projected_pixels(metres: float, distance: float, fov_degrees: float, height_px: int) -> float:
    visible = 2.0 * distance * math.tan(math.radians(fov_degrees) * 0.5)
    return metres / visible * height_px


def measure(layout: dict, height_px: int) -> tuple[list[Verdict], float, float]:
    eye = camera(layout)
    corners = room_corners(layout)
    near = min(math.dist(eye, corner) for corner in corners)
    far = max(math.dist(eye, corner) for corner in corners)
    fov = field_of_view()
    verdicts: list[Verdict] = []
    boxes, unresolved = read_boxes(layout)
    for box in boxes:
        if box.position is None:
            distance = near
        else:
            distance = max(min(math.dist(eye, box.position), far), near)
        metres = box.feature
        verdicts.append(
            Verdict(
                box=box,
                metres=metres,
                px_at_closest=projected_pixels(metres, near, fov, height_px),
                px_at_playback=projected_pixels(metres, distance, fov, height_px),
            )
        )
    return verdicts, unresolved, near, far


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--height", type=int, default=1080, help="render target height in pixels (default 1080)")
    parser.add_argument("--json", action="store_true", help="machine-readable output")
    arguments = parser.parse_args()

    layout = json.loads(LAYOUT_FILE.read_text(encoding="utf-8"))
    verdicts, unresolved, near, far = measure(layout, arguments.height)
    offenders = sorted((v for v in verdicts if v.px_at_closest < MIN_PIXELS), key=lambda v: v.px_at_closest)
    thin = sorted(
        (v for v in verdicts if MIN_PIXELS <= v.px_at_closest < LEGIBLE_PIXELS), key=lambda v: v.px_at_closest
    )
    fov = field_of_view()

    if arguments.json:
        print(json.dumps({
            "height_px": arguments.height,
            "field_of_view": fov,
            "distance_envelope_m": [round(near, 2), round(far, 2)],
            "boxes": len(verdicts),
            "unresolved": unresolved,
            "one_pixel_floor": MIN_PIXELS,
            "legible_target": LEGIBLE_PIXELS,
            "sub_pixel": [
                {"name": v.box.name, "metres": round(v.metres, 4), "px": round(v.px_at_closest, 3),
                 "measured": v.box.measured, "size_floor": v.box.bounded}
                for v in offenders
            ],
            "noise_band": [
                {"name": v.box.name, "metres": round(v.metres, 4), "px": round(v.px_at_closest, 3),
                 "measured": v.box.measured, "size_floor": v.box.bounded}
                for v in thin
            ],
        }, ensure_ascii=False, indent=2))
        return 1 if offenders else 0

    eye = camera(layout)
    mm_per_pixel = 2 * near * math.tan(math.radians(fov) / 2) / arguments.height * 1000
    print(f"camera eye ({eye[0]:.2f}, {eye[1]:.2f}, {eye[2]:.2f}), fov {fov:g} deg, "
          f"room distance envelope {near:.1f} m to {far:.1f} m")
    print(f"target {arguments.height} px tall -> 1 px = {mm_per_pixel:.1f} mm at the closest point in the room")
    print(f"{len(verdicts)} authored boxes measured")
    if unresolved:
        print(f"{len(unresolved)} boxes carry a size only Unity can resolve at runtime, listed so the")
        print("gap is visible rather than silently passed over:")
        for gap in unresolved:
            print(f"    - {gap}")
    if thin:
        print(f"{len(thin)} mark(s) sit between 1 px and {LEGIBLE_PIXELS:g} px: on screen that is noise, not drawing:")
        for verdict in thin:
            print(f"    {verdict.box.name:<26} {verdict.metres * 1000:5.1f} mm  "
                  f"{verdict.px_at_closest:4.2f} px  ({verdict.note})")
    if offenders:
        print(f"FAIL: {len(offenders)} mark(s) never reach one pixel, at any camera position in the room:")
        for verdict in offenders:
            print(f"    {verdict.box.name:<26} {verdict.metres * 1000:5.1f} mm  "
                  f"{verdict.px_at_closest:4.2f} px  ({verdict.note})")
        print()
        print("Levers, in the order that costs the least: raise the render target, author a closer")
        print("fixed shot (docs/VISUAL_TECHNICAL_DIRECTION.md 2.5), turn on MSAA in PC_RPAsset,")
        print("then thicken the marks -- an 18 mm chalk line is legible out to about 4 m at 1080p.")
        return 1
    print(f"PASS: every authored mark reaches at least {MIN_PIXELS:g} px at the closest point in the room.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
