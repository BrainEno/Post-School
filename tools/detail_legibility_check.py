#!/usr/bin/env python3
"""Does the classroom's authored detail survive the camera it is played through?

The room carries real craft in code -- some ninety hand-placed Box(...)/Part(...) calls in ClassroomBuilder.cs: chalk lines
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
the narrow axis that lies in the surface, which is the middle one. The rule has a cost, and it is worth
naming: for a box that is not a flat mark -- a curtain fold is the case -- the middle axis is the fold's
width along the span, so what this measures is the *period* of the corrugation (0.5 m, ~65 px at the play
camera) and not its 60 mm of depth. Whether that depth is dark enough to read as shading is a contrast
question, which no offline arithmetic owns; it belongs to the owner's eyes in the Editor, not to this gate.
A fold whose width or height is thinned does fail here, and one whose depth alone is thinned does not.
Where the tool can resolve a
box's world position it uses the true distance; where the box sits under a group whose transform it
cannot resolve it uses the room-wide minimum distance, which is the most generous assumption
available -- so every box this reports is sub-pixel from everywhere in the room, not just from the
back row. Nothing is skipped silently: unresolved sizes are counted and printed, and so is every box
that is *excluded* -- a `Box(name, collision, position, size, null)` renders nothing and is filed under
`collision_only` rather than dropped, because an uncounted exclusion is a hole a mark could fall into.

Reading the calls, not just the literals: a size written as `door.width * 0.5f` or `2 * Mathf.Sin(...)` is
resolved through what the file itself says -- Mathf constants and Min/Max, `Vector3.Distance`, C# casts,
`const`/`int` locals inside the calling method (scoped by brace balance, not by "until the next method"),
the smallest branch of `cond ? a : b`, and `foreach (var door in layout.doors)` bindings, where the room's
records are folded to their *minimum*. A folded value is a floor, printed with `bounded=True`: it is the
smallest the real size can be, never a claim about which door or curtain the player is looking at. Hence the
second rule: a floor may size a mark and never place one, so any position touching a bound falls back to the
room's nearest corner. A ring's chord is derived from the radius and segment count the call site passes, and
that derivation is pinned to the builder's own lines (`RING_CHORD_LINES`) -- if `Ring()` changes shape, the
tool says so instead of quietly measuring something else.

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
# The room's envelope is four derived properties on RoomDimensions, and this tool mirrors them (see
# environment). The mirror is checked against this file, so the properties cannot be redefined in C# while
# the Python keeps measuring against the old formula -- which is how a bound would start looking like a
# measurement.
LAYOUT_CODE_FILE = ROOT / "Assets/Scripts/World/ClassroomLayout.cs"

# Which group transforms a mark can be measured through.
#
# A box under `Transform group = new GameObject("Podium").transform;` sits at its own localPosition *in the
# world* -- but only if that group is never moved or rotated, and only if its parent is itself one of those.
# Decided from the source, per method, because the hand-maintained list this replaces named six groups and
# had forgotten the podium's `group`: every mark on the podium was then measured from the nearest corner of
# the room, and a bound wearing a measurement's clothes is what this file exists to avoid. The rule is
# exactly the one the old comment described, applied instead of remembered.

def method_body(source: str, index: int) -> str:
    """The brace-balanced body of the C# method containing `index`, or "" if it is not inside one.

    Scope matters here: `group` is a world-space holder in BuildPodium and a moved one in BuildCeiling's
    light loop, and a file-wide answer to "is `group.localPosition` ever assigned" is wrong for both.
    """
    heads = [m.start() for m in re.finditer(r"private static [\w<>\[\]?]+ \w+\(", source)]
    start = max((head for head in heads if head < index), default=None)
    if start is None:
        return ""
    open_brace = source.find("{", start)
    if open_brace < 0:
        return ""
    depth = 0
    for position in range(open_brace, len(source)):
        if source[position] == "{":
            depth += 1
        elif source[position] == "}":
            depth -= 1
            if depth == 0:
                return source[open_brace:position]
    return source[open_brace:]


def unoffset_groups(source: str) -> set[str]:
    """Group transform variables whose children's local coordinates are world coordinates."""
    world: set[str] = set()
    candidates: dict[str, str | None] = {}  # variable -> its parent variable, None if it cannot be read
    for match in re.finditer(r"Transform (\w+) = new GameObject", source):
        name = match.group(1)
        method = method_body(source, match.start())
        moved = re.search(rf"{name}\s*\.\s*(localPosition|localRotation|rotation|position)\s*=", method)
        if moved is not None:
            continue
        parent = re.search(rf"{name}\.SetParent\((\w+),", method)
        candidates[name] = parent.group(1) if parent else None

    # A chain of unmoved groups is still world-space, so this needs a fixed point rather than one pass.
    for _pass in range(len(candidates) + 1):
        added = False
        for name, parent in candidates.items():
            if name in world:
                continue
            if parent == "root" or (parent is not None and parent in world):
                world.add(name)
                added = True
        if not added:
            break

    if not world:
        raise SystemExit(
            "ClassroomBuilder.cs has no group transform this tool can treat as world-space, so every mark "
            "under a group is being measured from the room's nearest corner; fix the group scan before "
            "trusting a single position here"
        )
    return world


MIN_PIXELS = 1.0

# Three pixels is where a drawn mark starts to read as a deliberate line rather than as noise, and it
# is the number a 2 px chalk stroke needs to survive with MSAA at 1x (see PC_RPAsset m_MSAA).
LEGIBLE_PIXELS = 3.0

# ClassroomBuilder adds geometry through two helpers with different argument orders. A third helper
# would not be silently missed: read_boxes counts what it did not look at and main() prints it.
HELPERS = {
    "Box": {"name": 0, "parent": 1, "position": 2, "size": 3, "material": 4},
    "Part": {"name": 1, "parent": 0, "position": 3, "size": 4, "material": 5},
}

# `Ring(...)` draws a flat circle as `segments` cubes and is the reason the floor marks used to be
# unmeasurable: every one of their sizes is a chord computed inside the loop. The mirror below re-derives
# that chord from the call's own radius and segment count, and it is checked against these five lines of
# the builder so the formula cannot change in C# while the Python keeps measuring the old one.
RING_SIGNATURE = ["name", "parent", "center", "radius", "thickness", "material", "segments", "rotation"]
RING_CHORD_LINES = (
    "float angle = (i / (float)segments) * Mathf.PI * 2f;",
    "Vector3 a = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);",
    "Vector3 b = new Vector3(Mathf.Cos(next) * radius, 0f, Mathf.Sin(next) * radius);",
    "float length = Vector3.Distance(a, b) * 1.08f;",
    'Part(ring, "Segment " + i, PrimitiveType.Cube, mid, new Vector3(length, 0.006f, thickness), material, new Vector3(0f, yaw, 0f));',
)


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
    # px through each authored fixed shot, by shot id. Empty when the room has no shots. A thin mark earns
    # its keep by being big in one of these, and that has to be measured, not asserted.
    px_at_shots: tuple = ()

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

    # Per-record fields, but only where the array agrees. `CeilingLightPlacement light =
    # layout.ceilingLights[i];` inside a for loop means every `light.length` in that loop is the length of
    # whichever record is on screen, so it is resolvable offline exactly when all records carry the same
    # number -- which is a fact about the data, checked here rather than assumed. Where they differ
    # (`light.height`, `light.tiltDegrees`), nothing is invented and the box keeps its old "only Unity can
    # resolve it" note. That is how a size stops being unmeasurable without the tool lying about it.
    # `room.MaxZ` and its three siblings are C# properties on RoomDimensions, not JSON keys -- and until
    # they were mirrored here every mark placed as `layout.room.MaxZ - 0.09f` had an unresolvable position,
    # so the tool measured it from the closest corner in the room instead of from where it is. The four
    # expressions are read out of the source below and refused if they no longer match, because a mirrored
    # formula that drifts is worse than no formula: it makes a bound look like a measurement.
    envelope_source = LAYOUT_CODE_FILE.read_text(encoding="utf-8")
    found = dict(re.findall(r"public float (MinX|MaxX|MinZ|MaxZ) => ([^;]+);", envelope_source))
    if set(found) != {"MinX", "MaxX", "MinZ", "MaxZ"}:
        raise SystemExit(
            f"{LAYOUT_CODE_FILE.name}: this tool expects RoomDimensions to define exactly MinX/MaxX/MinZ/MaxZ "
            f"as expression-bodied properties and found {sorted(found) or 'none'}; either update the mirror or "
            "the four marks that depend on it are being measured against a formula nobody wrote"
        )
    for property_name, expression in found.items():
        if expression.replace(" ", "") not in ("-width*0.5f", "width*0.5f", "centerZ-depth*0.5f", "centerZ+depth*0.5f"):
            raise SystemExit(
                f"ClassroomLayout.cs: RoomDimensions.{property_name} is now `{expression.strip()}`. This tool "
                "mirrors the four envelope properties by hand, so update the mirror before trusting a measurement."
            )
    room = layout["room"]
    for prefix in ("room", "layout.room"):
        env.setdefault(f"{prefix}.MinX", -room["width"] * 0.5)
        env.setdefault(f"{prefix}.MaxX", room["width"] * 0.5)
        env.setdefault(f"{prefix}.MinZ", room["centerZ"] - room["depth"] * 0.5)
        env.setdefault(f"{prefix}.MaxZ", room["centerZ"] + room["depth"] * 0.5)

    for _type, alias, target, _index in re.findall(
        r"(\w+) (\w+) = layout\.(\w+)\[(\w+)\];", source
    ):
        records = layout.get(target)
        if not isinstance(records, list) or not records:
            continue
        fields = set()
        for record in records:
            if not isinstance(record, dict):
                fields = set()
                break
            fields.update(key for key, value in record.items() if isinstance(value, (int, float)) and not isinstance(value, bool))
        for field in fields:
            values = {float(record[field]) for record in records}
            if len(values) == 1:
                env.setdefault(f"{alias}.{field}", values.pop())
    return env


def method_local_env(source: str, index: int, env: dict[str, float],
                     floors: set[str] | None = None) -> tuple[dict[str, float], set[str]]:
    """The `float halfH = board.height * 0.5f;` locals in scope at `index`, and which of them are floors.

    Scoping is per method on purpose: `t`, `z` and `face` are reused across methods with different values,
    and a name that appears twice inside one method is ambiguous there too and stays unknown. The window is
    the brace-balanced body rather than "everything from this header to the next one", because the next
    header is only the next *private static* one -- `BuildCorners` and its neighbour both declare `float t`,
    and a window that spans both called that ambiguity and dropped a resolvable size.
    """
    scoped = dict(env)
    floored_here: set[str] = set()
    definitions: dict[str, list[str]] = {}
    # `int` is in the list because `int folds = 26;` is what a curtain's fold width divides by: a resolver
    # that read only `float` handed `span / folds` back as "only Unity knows", which is how a shading
    # decision stayed unmeasurable for two rounds.
    for match in re.finditer(r"^\s*(?:const\s+)?(?:float|int) (\w+) = ([^;]+);", method_body(source, index),
                             re.MULTILINE):
        definitions.setdefault(match.group(1), []).append(match.group(2))
    pending = {name: exprs[0] for name, exprs in definitions.items() if len(exprs) == 1}
    inherited = floors or set()
    for _ in range(6):  # a local may lean on another local; resolve until it stops moving
        progress = False
        for name, expression in list(pending.items()):
            value, floor = resolve_component(expression, scoped)
            if value is None:
                continue
            scoped[name] = value
            # A local defined from a bound -- `float w = window.width;` inside a loop over every window --
            # carries the bound with it, or the box would read as an exact measurement of a number that was
            # chosen as the smallest of seven.
            if floor or any(key in expression for key in inherited) or any(n in expression for n in floored_here):
                floored_here.add(name)
            del pending[name]
            progress = True
        if not progress:
            break
    return scoped, floored_here


def foreach_bindings(layout: dict, source: str) -> tuple[dict[str, float], set[str]]:
    """What `foreach (WallOpening door in layout.doors)` can bind, as a floor per field.

    A mark written inside that loop is authored once and built once per record, so there is no single
    number to measure: `door.width` is whatever the widest or narrowest doorway happens to be. The
    smallest value any record carries IS a legitimate answer to this tool's question -- "can any of these
    fall below a pixel?" -- as long as it is labelled a floor and not a measurement, so that is what it
    returns, in the second half of the pair. A field every record agrees on (the windows are all the same
    width in this room) is not a bound at all and is returned as an exact value, because calling that a
    floor would be its own kind of lie. Where the array is missing or has one record, nothing is bound and
    the mark keeps its "only Unity can resolve it" note.
    """
    bindings: dict[str, float] = {}
    floored: set[str] = set()
    for _type, alias, target in re.findall(r"foreach \((\w+) (\w+) in layout\.(\w+)", source):
        records = layout.get(target)
        if not isinstance(records, list) or len(records) < 2:
            continue
        numbers: dict[str, list[float]] = {}
        for record in records:
            if not isinstance(record, dict):
                continue
            for key, value in record.items():
                if isinstance(value, (int, float)) and not isinstance(value, bool):
                    numbers.setdefault(key, []).append(float(value))
        for key, values in numbers.items():
            if len(set(values)) > 1:
                name = f"{alias}.{key}"
                bindings[name] = min(values)
                floored.add(name)
            else:
                bindings[f"{alias}.{key}"] = values[0]
    return bindings, floored


def evaluate(expression: str, env: dict[str, float]) -> float | None:
    """Evaluates one C# float expression out of a Vector3 literal. None when it needs a runtime value."""
    text = re.sub(r"(\d)f\b", r"\1", expression)
    for csharp, python in (("Mathf.Min", "min"), ("Mathf.Max", "max"), ("Mathf.PI", "pi"),
                           ("Mathf.Deg2Rad", "(pi / 180.0)"), ("Mathf.Rad2Deg", "(180.0 / pi)"),
                           ("Mathf.Sin", "sin"), ("Mathf.Cos", "cos"), ("Mathf.Abs", "abs"),
                           ("Mathf.Sqrt", "sqrt")):
        text = text.replace(csharp, python)
    text = re.sub(r"\(\s*(\d+)\s*\)\s*(?=[\w(])", r"", text)  # a C# cast: (float)segments -> segments
    text = text.replace("Vector3.Distance", "distance")
    names: dict[str, float] = {}
    for index, key in enumerate(sorted(env, key=len, reverse=True)):  # longest first: layout.room.width wins over room.width
        if key in text:
            alias = f"v{index}"
            text = text.replace(key, alias)
            names[alias] = env[key]
    leftover = [
        token
        for token in re.findall(r"[A-Za-z_][A-Za-z_0-9]*", text)
        if token not in names and token not in {"min", "max", "pi", "sin", "cos", "abs", "sqrt", "distance"}
    ]
    if leftover:
        return None  # still depends on something only Unity knows at runtime (`door.width`, a loop index)
    try:
        return float(eval(text, {"__builtins__": {}},
                          {**names, "min": min, "max": max, "pi": math.pi, "sin": math.sin,
                           "cos": math.cos, "abs": abs, "sqrt": math.sqrt,
                           "distance": lambda a, b: math.dist(a, b)}))  # noqa: S307 - the grammar is
    except Exception:  # noqa: BLE001 - reported as unresolved by the caller, never swallowed into a pass
        # arithmetic, three named constants and two trig calls, none of which is a way to reach the machine
        return None


def resolve_component(expression: str, scoped: dict[str, float]) -> tuple[float | None, bool]:
    """One size component, as (value, is_a_floor).

    A C# ternary over a loop index -- the curtain's `(i % 2 == 0) ? 0.16f : 0.06f` fold depth, the shell's
    `item.length > 0f ? item.length : 0.5f` -- has no single value, but it has a *smallest* one, and a
    legibility floor only ever needs the smallest. So both branches are evaluated and the smaller wins, and
    the row is tagged `size floor`: the tool is then reporting what the geometry cannot be smaller than,
    never what it happens to be. When a branch needs runtime data there is no floor to take, and the box
    stays on the "only Unity can resolve it" list instead of being quietly guessed.
    """
    text = expression.strip()
    if "?" not in text or ":" not in text:
        return evaluate(text, scoped), False
    condition, _, rest = text.partition("?")
    # `a ? b : c` where b itself contains a ternary is not written in this builder; refusing it beats
    # splitting on the wrong colon and measuring a number that exists in neither branch.
    then_part, _, else_part = rest.rpartition(":")
    if condition.count("?") or then_part.count(":") or "?" in then_part or "?" in else_part:
        return None, False
    left = evaluate(then_part, scoped)
    right = evaluate(else_part, scoped)
    if left is None or right is None or left <= 0.0 or right <= 0.0:
        return None, False
    return min(left, right), True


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


def read_boxes(layout: dict) -> tuple[list[Box], list[str], list[str]]:
    """Every Box("name", parent, position, size, material[, rotation]) in the classroom builder.

    Returns (measured boxes, boxes whose size only Unity can resolve, boxes excluded because they render
    nothing). A box whose size depends on something only Unity holds at runtime (a loop variable, a
    per-desk parameter) is not dropped quietly: it comes back in the second list, named and counted, because
    a verdict that silently covers two thirds of the room is worse than no verdict. The third list is
    printed too, for the same reason -- an exclusion that is not counted is a hole a mark could fall into.
    """
    source = CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8")
    env = environment(layout, source)
    bindings, floors = foreach_bindings(layout, source)
    env = {**env, **bindings}
    boxes: list[Box] = []
    unresolved: list[str] = []
    collision_only: list[str] = []
    for match in re.finditer(r"\b(%s)\(" % "|".join(HELPERS), source):
        helper = match.group(1)
        slots = HELPERS[helper]
        if enclosing_method(source, match.start()) == "Ring":
            continue  # measured by the chord mirror below, which knows the segment count and the radius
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
        material = arguments[slots["material"]].strip() if len(arguments) > slots["material"] else ""
        if material == "null":
            # `Box(name, collision, position, size, null)` -- the renderer is switched off in Box itself,
            # so this is a collider and not a mark. Excluded by reading the call, and counted below, rather
            # than by a name list someone has to remember to maintain: nothing here should be able to hide
            # art by borrowing the collision root.
            collision_only.append(label)
            continue
        parent = arguments[slots["parent"]].strip()
        scoped, floored = method_local_env(source, match.start(), env, floors)
        size_chunk = vector3_after(arguments[slots["size"]], 0)
        if size_chunk is None:
            unresolved.append(f"{label} <- no Vector3 size ({arguments[slots['size']].strip()})")
            continue
        sizes = [resolve_component(part, scoped)[0] for part in split_args(size_chunk[0])]
        size_is_floor = any(resolve_component(part, scoped)[1] for part in split_args(size_chunk[0]))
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
        # A floor is allowed to size a mark and never to place one: the narrowest doorway is a real bound
        # on how thin its gap can be, while "the door closest to the camera" would be a guess about which
        # record the player is standing at. So any position that leans on a bound falls back to the room's
        # nearest corner, which is the conservative answer this tool already gives for unplaced marks.
        touches_floor = any(key in (position_chunk[0] if position_chunk else "") for key in floors)
        exact = (parent in unoffset_groups(source) and len(position) == 3
                 and all(value is not None for value in position) and not touches_floor)
        boxes.append(
            Box(
                name=label,
                parent=parent,
                feature=dimensions[1],  # the middle axis: what a flat mark actually presents to a camera
                bounded=len(known) == 2 or size_is_floor or bool(floored),
                position=tuple(float(value) for value in position) if exact else None,  # type: ignore[misc]
            )
        )
    for match in re.finditer(r"\bRing\(", source):
        line_start = source.rfind("\n", 0, match.start()) + 1
        if "static " in source[line_start:match.start()]:
            continue  # the helper's own declaration
        if not ring_mirror_holds(source):
            unresolved.append("Ring(...) segments <- the chord construction this tool mirrors has changed;"
                              " re-read Ring() and update RING_CHORD_LINES, or keep measuring the ring by hand")
            break
        parsed = call_arguments(source, match.end() - 1)
        if parsed is None:
            unresolved.append("Ring(...) unreadable call")
            continue
        arguments = parsed[0]
        if len(arguments) < 7:
            unresolved.append("Ring(...) with fewer arguments than the signature expects")
            continue
        slots_ring = dict(zip(RING_SIGNATURE, arguments))
        scoped, floored = method_local_env(source, match.start(), env, floors)
        radius = resolve_component(slots_ring["radius"], scoped)[0]
        thickness = resolve_component(slots_ring["thickness"], scoped)[0]
        segments = resolve_component(slots_ring["segments"], scoped)[0]
        centre = vector3_after(slots_ring["center"], 0)
        position = ([evaluate(part, scoped) for part in split_args(centre[0])] if centre else [])
        if radius is None or thickness is None or not segments or segments < 3:
            unresolved.append(f"Ring {slots_ring['name'].strip()} <- radius {radius}, thickness {thickness},"
                              f" segments {segments}")
            continue
        # Every segment of one ring is the same chord by construction (that is what the assertion above
        # checks), so the mirror measures one and files it as a floor: the ring's own width around the
        # circle is not what a camera has to resolve, its 6 mm of ink and its thickness are.
        chord = 2.0 * radius * math.sin(math.pi / segments) * 1.08
        dimensions = sorted([chord, 0.006, thickness])
        label = slots_ring["name"].strip().strip('"')
        exact_ring = (slots_ring["parent"].strip() in unoffset_groups(source) and len(position) == 3
                      and all(value is not None for value in position)
                      and not any(key in centre[0] for key in floors))
        boxes.append(
            Box(
                name=f"{label} (chalk segment)",
                parent=slots_ring["parent"].strip(),
                feature=dimensions[1],
                bounded=True,
                position=tuple(float(value) for value in position) if exact_ring else None,  # type: ignore[misc]
            )
        )
    return boxes, unresolved, collision_only


def ring_mirror_holds(source: str) -> bool:
    """Is the builder still building a ring the way this file computes one? A mirror that drifts is worse
    than no mirror, so the five lines are compared literally instead of being paraphrased."""
    return all(line in source for line in RING_CHORD_LINES)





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


# --------------------------------------------------------------------------- exemptions

# A mark between 1 px and 3 px at the play camera is noise, and the honest fix is either to thicken it or
# to author a closer shot that pays for it. This project has both, so the band is a gate rather than a list:
# a mark may stay thin only if it is *exempted*, and an exemption is checked, not trusted --
#
#   * it must name a shot that exists in classroom_layout.json's `shots`;
#   * the mark must actually read >= LEGIBLE_PIXELS through that shot's camera, at the same render height
#     (so at --height 360 the exemption stops rescuing anything, which is the point: the shot is only worth
#     what the target can show);
#   * its declared size must still match the authored box, so an exemption cannot outlive the mark it
#     excuses;
#   * and it must say why, at >= MIN_WHY characters, in the data file next to the geometry.
#
# An exemption for a mark that has since been thickened is a failure too. The ledger is only worth keeping
# if it stays short.
MIN_WHY = 40
EXEMPTION_SIZE_TOLERANCE_MM = 0.6

# The release target's shape, used only to work out how wide a shot's frame is. Vertical fov is what the
# shots carry (and what the pixel maths uses), so the horizontal half-angle is derived from it here rather
# than restated: 16:9 is the aspect ProjectSettings ships at, and it is the difference between "the board
# shot shows the chalk frame" and "the board shot shows the middle of the board".
FRAME_ASPECT = 16.0 / 9.0


def exemptions(layout: dict) -> list[dict]:
    """The `legibility.exemptions` table, or [] when the room needs none. Malformed entries are errors."""
    block = layout.get("legibility")
    if block is None:
        return []
    if not isinstance(block, dict) or not isinstance(block.get("exemptions", []), list):
        raise SystemExit('classroom_layout.json: "legibility" must be an object with an "exemptions" list')
    rows = []
    for entry in block.get("exemptions", []):
        if not isinstance(entry, dict):
            raise SystemExit(f"classroom_layout.json: an exemption is {entry!r}, not an object")
        rows.append(entry)
    return rows


def shot_cameras(layout: dict) -> dict[str, tuple[tuple[float, float, float], float, tuple]]:
    """id -> (eye, vertical fov, aim anchor) for every authored shot, read from the file the runtime reads.

    The anchor is not typed into the shot: it is where the shot's `subject` actually is, which is
    fixed_shot_check's job to know. The import is lazy because fixed_shot_check imports this module for the
    projection maths, and two tools that read each other's source need that edge kept in one direction at
    module scope or one of them stops being importable on its own.
    """
    from fixed_shot_check import subject_anchor  # lazy: see the docstring

    out: dict[str, tuple[tuple[float, float, float], float, tuple]] = {}
    for shot in layout.get("shots", []):
        if not isinstance(shot, dict):
            continue
        camera_data = shot.get("camera")
        if not isinstance(camera_data, dict) or "fov" not in shot:
            raise SystemExit(f'classroom_layout.json: shot {shot.get("id")!r} has no camera/fov to measure against')
        eye = (float(camera_data["x"]), float(camera_data["y"]), float(camera_data["z"]))
        anchor = subject_anchor(layout, shot.get("subject", ""))
        if anchor is None:
            raise SystemExit(f'classroom_layout.json: shot {shot.get("id")!r} has a subject this tool cannot '
                             "place, so nothing framed by it can be verified")
        out[str(shot["id"])] = (eye, float(shot["fov"]), anchor)
    return out


def inside_frame(eye, anchor, position, fov_degrees: float) -> bool:
    """Is a mark actually in this shot's picture? Being near the camera is not the same as being shown.

    The exemption rule needs this: podium_register is 1.6 m from the podium, and from there the blackboard's
    chalk frame is *behind* the camera, which a distance test happily scores as 14 px of glorious detail.
    A shot pays for a mark only if a player looking through it can see the mark.
    """
    forward = [anchor[i] - eye[i] for i in range(3)]
    length = math.sqrt(sum(value * value for value in forward))
    if length < 1e-6:
        return False
    forward = [value / length for value in forward]
    # World up, then the camera's own right/up, so the check is in the frame's axes and not the room's.
    right = [forward[2], 0.0, -forward[0]]
    right_length = math.sqrt(right[0] ** 2 + right[2] ** 2)
    if right_length < 1e-6:
        return False
    right = [value / right_length for value in right]
    up = [
        forward[1] * right[2] - forward[2] * right[1],
        forward[2] * right[0] - forward[0] * right[2],
        forward[0] * right[1] - forward[1] * right[0],
    ]
    to_mark = [position[i] - eye[i] for i in range(3)]
    depth = sum(to_mark[i] * forward[i] for i in range(3))
    if depth <= 0.05:
        return False  # behind the camera, or on top of it
    lateral = abs(sum(to_mark[i] * right[i] for i in range(3)))
    vertical = abs(sum(to_mark[i] * up[i] for i in range(3)))
    half_vertical = math.radians(fov_degrees) * 0.5
    half_horizontal = math.atan(math.tan(half_vertical) * FRAME_ASPECT)
    return math.atan(vertical / depth) <= half_vertical and math.atan(lateral / depth) <= half_horizontal


def nearest_shot_distance(eye: tuple[float, float, float], position, corners) -> float:
    """Distance from a shot camera to a mark, falling back to the most generous bound the room allows.

    Same policy as the play camera above: where the box's world position cannot be resolved, the tool uses
    the closest any point in the room could be, which flatters the exemption rather than condemning it.
    """
    if position is not None:
        return math.dist(eye, position)
    return min(math.dist(eye, corner) for corner in corners)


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


def measure(layout: dict, height_px: int) -> tuple[list[Verdict], list[str], list[str], float, float]:
    eye = camera(layout)
    corners = room_corners(layout)
    near = min(math.dist(eye, corner) for corner in corners)
    far = max(math.dist(eye, corner) for corner in corners)
    fov = field_of_view()
    shots = shot_cameras(layout)
    verdicts: list[Verdict] = []
    boxes, unresolved, collision_only = read_boxes(layout)
    for box in boxes:
        if box.position is None:
            distance = near
        else:
            distance = max(min(math.dist(eye, box.position), far), near)
        metres = box.feature
        through_shots = tuple(
            (shot_id, projected_pixels(metres, nearest_shot_distance(shot_eye, box.position, corners), shot_fov, height_px))
            for shot_id, (shot_eye, shot_fov, _anchor) in shots.items()
        )
        verdicts.append(
            Verdict(
                box=box,
                metres=metres,
                px_at_closest=projected_pixels(metres, near, fov, height_px),
                px_at_playback=projected_pixels(metres, distance, fov, height_px),
                px_at_shots=through_shots,
            )
        )
    return verdicts, unresolved, collision_only, near, far


def sort_the_band(verdicts, layout, height_px: int, mm_per_pixel: float):
    """Split the marks into exempted, noise to fix, and already-sub-pixel, checking every exemption.

    Returns (sub_pixel, exempted, noise, problems). `problems` is what turns the noise band from a printed
    shrug into a build failure: a thin mark with no ledger entry, or an entry that no longer holds.
    """
    ledger = {}
    problems: list[str] = []
    for entry in exemptions(layout):
        name = entry.get("name")
        if not isinstance(name, str) or not name:
            problems.append('an exemption has no "name", so it excuses nothing')
            continue
        if name in ledger:
            problems.append(f"{name}: exempted twice, and only one of them can be true")
        ledger[name] = entry

    by_shot = dict(shot_cameras(layout))
    sub_pixel: list = []
    exempted: list = []
    noise: list = []
    seen: set[str] = set()
    every_name = {verdict.box.name for verdict in verdicts}

    for verdict in verdicts:
        if verdict.px_at_closest < MIN_PIXELS:
            sub_pixel.append(verdict)
            continue
        if verdict.px_at_closest >= LEGIBLE_PIXELS:
            if verdict.box.name in ledger:
                problems.append(
                    f"{verdict.box.name}: exempted as noise, but it now reaches {verdict.px_at_closest:.2f} px "
                    f"on its own -- delete the entry, or the next thin mark inherits an excuse it did not earn"
                )
            continue
        noise.append(verdict)
        entry = ledger.get(verdict.box.name)
        if entry is None:
            problems.append(
                f"{verdict.box.name} is {verdict.metres * 1000:.1f} mm = {verdict.px_at_closest:.2f} px at the "
                f"play camera: noise, not drawing. Either thicken it to >= "
                f"{LEGIBLE_PIXELS * mm_per_pixel:.0f} mm (that is {LEGIBLE_PIXELS:g} px at this target) "
                "or add a legibility.exemptions entry that names the shot it earns its keep in."
            )
            continue
        seen.add(verdict.box.name)

        why = str(entry.get("why") or "")
        if len(why) < MIN_WHY:
            problems.append(f"{verdict.box.name}: its exemption explains itself in {len(why)} characters; "
                            f"a thin mark needs at least {MIN_WHY}, the same rule the shots and the gaits follow")

        declared = entry.get("sizeMillimetres")
        if not isinstance(declared, (int, float)):
            problems.append(f"{verdict.box.name}: its exemption declares no sizeMillimetres, so it cannot be "
                            "checked against the box that was actually authored")
        elif abs(float(declared) - verdict.metres * 1000.0) > EXEMPTION_SIZE_TOLERANCE_MM:
            problems.append(f"{verdict.box.name}: the exemption says {float(declared):.1f} mm and the builder "
                            f"now says {verdict.metres * 1000:.1f} mm; the ledger has gone stale")

        shot_id = str(entry.get("shot") or "")
        if shot_id not in by_shot:
            problems.append(f"{verdict.box.name}: exemption names shot {shot_id!r}, which classroom_layout.json "
                            "has no such shot for")
            continue
        px = dict(verdict.px_at_shots).get(shot_id, 0.0)
        shot_eye, _fov, anchor = by_shot[shot_id]
        if verdict.box.position is not None and not inside_frame(shot_eye, anchor, verdict.box.position, _fov):
            problems.append(
                f"{verdict.box.name}: {shot_id} is the shot that is supposed to pay for it, but the mark is "
                "outside that frame -- a mark behind a camera is not detail, however many pixels it would be"
            )
            continue
        if px < LEGIBLE_PIXELS:
            problems.append(f"{verdict.box.name}: {verdict.px_at_closest:.2f} px at the play camera and only "
                            f"{px:.2f} px through {shot_id} at this {height_px:0} px target -- nothing pays for "
                            "it, so it is still noise")
            continue
        exempted.append((verdict, shot_id, px, why))

    for name in ledger:
        if name in seen:
            continue
        if name not in every_name:
            problems.append(f"{name}: an exemption for a mark the builder no longer draws")
    return sub_pixel, exempted, noise, problems


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--height", type=int, default=1080, help="render target height in pixels (default 1080)")
    parser.add_argument("--json", action="store_true", help="machine-readable output")
    arguments = parser.parse_args()

    layout = json.loads(LAYOUT_FILE.read_text(encoding="utf-8"))
    verdicts, unresolved, collision_only, near, far = measure(layout, arguments.height)
    fov = field_of_view()
    mm_per_pixel = 2 * near * math.tan(math.radians(fov) / 2) / arguments.height * 1000
    offenders, exempted, thin, ledger_problems = sort_the_band(verdicts, layout, arguments.height, mm_per_pixel)
    offenders = sorted(offenders, key=lambda v: v.px_at_closest)
    thin = sorted(thin, key=lambda v: v.px_at_closest)

    if arguments.json:
        print(json.dumps({
            "height_px": arguments.height,
            "field_of_view": fov,
            "distance_envelope_m": [round(near, 2), round(far, 2)],
            "boxes": len(verdicts),
            "unresolved": unresolved,
            "collision_only": collision_only,
            "one_pixel_floor": MIN_PIXELS,
            "legible_target": LEGIBLE_PIXELS,
            "exempted": [
                {"name": verdict.box.name, "metres": round(verdict.metres, 4),
                 "px_at_play_camera": round(verdict.px_at_closest, 3), "shot": shot_id,
                 "px_at_shot": round(px, 3), "why": why}
                for verdict, shot_id, px, why in exempted
            ],
            "ledger_problems": ledger_problems,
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
        return 1 if (offenders or ledger_problems) else 0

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
    if collision_only:
        # Printed, not silent: `Box(..., null)` renders nothing, which is why these are excluded -- and an
        # exclusion nobody counts is a hole a mark could be pushed through.
        print(f"{len(collision_only)} collision-only box(es) excluded (material == null, no renderer):")
        for name in collision_only:
            print(f"    - {name}")
    if exempted:
        print(f"{len(exempted)} mark(s) stay thin on purpose, each paid for by a shot it has to clear:")
        for verdict, shot_id, px, _why in exempted:
            print(f"    {verdict.box.name:<26} {verdict.metres * 1000:5.1f} mm  "
                  f"{verdict.px_at_closest:4.2f} px at play  {px:5.2f} px through {shot_id}")
    excused = {verdict.box.name for verdict, _shot, _px, _why in exempted}
    unexcused = [verdict for verdict in thin if verdict.box.name not in excused]
    if unexcused:
        print(f"{len(unexcused)} mark(s) sit between 1 px and {LEGIBLE_PIXELS:g} px with nothing paying for them:")
        for verdict in unexcused:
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
    for problem in ledger_problems:
        print(f"FAIL {problem}")
    if offenders or ledger_problems:
        total = len(offenders) + len(ledger_problems)
        print(f"\n{total} legibility problem(s): a thin mark is a decision, and a decision has to be written "
              "down next to the geometry that makes it.")
        return 1
    print(f"PASS: every authored mark reaches at least {MIN_PIXELS:g} px at the closest point in the room"
          + (f", with {len(exempted)} deliberately thin and exempted by shot" if exempted else "") + ".")
    return 0


if __name__ == "__main__":
    sys.exit(main())
