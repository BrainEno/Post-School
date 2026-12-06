#!/usr/bin/env python3
"""Check the authored gaits: the walk carries its own speed, the cast is distinguishable, and a foot is planted.

Stage 3's first cut (docs/VISUAL_FIDELITY_PLAN.md). The characters in this slice were already skinned to a
19-bone skeleton — that part of "3D 人物 + 骨骼绑定" is `SkinnedMeshBuilder` and `ProceduralSkeleton`, and it
is not what this file is for. What was missing is that **one walk served everyone** (`HumanoidClips.ClassmateWalk`
was played on Q *and* on N *and*, in the end, on nobody for the player, who had no walk at all: the body
moved and the figure stayed on StandingIdle). A walk is the cheapest acting a 3D character has, and at the
follow camera's distance a whole body is 166 px, so it is also the only acting that survives the size.

A gait is a profile of amplitudes; the poses, the pelvis dip and the ground speed are all derived from it.
Four things are therefore checkable offline, and all four are arithmetic on numbers this repo already has:

  * **the walk carries its own speed.** ``2 · L · (sin stride + sin trailing) / cycle`` must equal the
    gait's claimed ``speedMetresPerSecond``. When they disagree, the difference is the distance the feet
    slide, which is the single most visible thing a walk gets wrong. The bootstrap takes the player's
    ``_moveSpeed`` from the same number, and that wiring is checked too.
  * **a foot is on the floor at every key.** The dip is derived from the lead leg's angle and *that
    figure's* leg length, so the sole lands on the floor instead of floating; measured in the sagittal
    plane against the rig, to 12 mm (the Unity-side test measures it on the real bones).
  * **the cast differs.** Two figures worn in the same scene must differ in hand travel by at least 8 px
    at the closest point in the room, and in at least four amplitudes by more than a tenth of the band.
    "Different walks" has to mean something measurable, or it means a renamed copy.
  * **the protagonist is constrained by number, not by prose.** His arm swing is capped, and must be under
    40 % of the loosest walker in the room; his toe lift likewise. 手臂摆动幅度很小 is the brief, so the
    brief is a bound.

Pairings are not typed here either: which gait belongs to which figure is read out of the
``HumanoidClips.Walk(...)`` call sites in the bootstrap, which is where the runtime actually decides it.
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

import detail_legibility_check as legibility  # noqa: E402  (the projection maths and the camera, not a copy)

GAITS_CODE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidGait.cs"
RIG_CODE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"
POSE_CODE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidPose.cs"
BOOTSTRAP = ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs"
MOVEMENT_CODE = ROOT / "Assets" / "Scripts" / "Core" / "PlayerMovement.cs"
LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"

SPEED_TOLERANCE = 0.15        # m/s of foot slide a shipped walk is allowed
SOLE_TOLERANCE = 0.012        # metres between the planted sole and the floor
HAND_TRAVEL_FLOOR_PX = 8.0    # at the follow camera, at the closest point in the room
MIN_DISTINCT_FIELDS = 4       # amplitudes that must differ, to call two walks different
MIN_NOTE = 40

# The bands HumanoidGait.Validate refuses outside of. Kept here as the gate's own rules *and* checked
# against the C# text, because two validators that drift are worse than one: a data edit that passes CI
# and then fails at load in the editor teaches the owner not to trust either.
BANDS = {
    "cycleSeconds": (0.55, 1.40),
    "strideDegrees": (0.0, 32.0),
    "trailingLegDegrees": (0.0, 26.0),
    "kneeBendAtPassDegrees": (6.0, 70.0),
    "footLiftDegrees": (2.0, 34.0),
    "armSwingDegrees": (0.0, 30.0),
    "elbowBendDegrees": (0.0, 60.0),
    "armOutDegrees": (0.0, 14.0),
    "armForwardHoldDegrees": (0.0, 25.0),
    "hunchDegrees": (0.0, 16.0),
    "headDuckDegrees": (0.0, 12.0),
    "hipTwistDegrees": (0.0, 10.0),
    "asymmetry": (0.0, 0.8),
    "speedMetresPerSecond": (0.4, 2.6),
}

# The protagonist's 拘束, stated as a bound rather than as a note.
PROTAGONIST_ARM_SWING_CAP = 8.0
PROTAGONIST_ARM_SWING_SHARE = 0.40
PROTAGONIST_FOOT_LIFT_SHARE = 0.45

GAIT_FIELDS = [
    "cycleSeconds", "speedMetresPerSecond", "strideDegrees", "trailingLegDegrees", "kneeBendAtPassDegrees",
    "footLiftDegrees", "armSwingDegrees", "elbowBendDegrees", "armOutDegrees", "armForwardHoldDegrees",
    "hunchDegrees", "headDuckDegrees", "hipTwistDegrees", "asymmetry",
]


def block_body(text: str, header: str) -> str:
    """The brace-balanced body that follows `header`, so a parser can be pointed at one class or method."""
    start = text.index(header)
    open_brace = text.index("{", start)
    depth = 0
    for index in range(open_brace, len(text)):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                return text[open_brace:index]
    raise SystemExit(f"unbalanced braces after {header!r}")


def gait_field_names() -> set[str]:
    body = block_body(GAITS_CODE.read_text(encoding="utf-8"), "public sealed class HumanoidGait")
    return set(re.findall(r"public\s+float\s+(\w+)\s*(?:=(?!>)[^;]*)?;", body))


def gait_profiles() -> tuple[dict[str, dict], list[str]]:
    """Every gait in ``HumanoidGaits``, keyed by its factory method, plus whatever could not be resolved.

    Parsed from the source rather than executed because nothing here can run C#: the profiles are the
    shipped truth, and an initializer of ``name = 24f,`` lines is simple enough to read directly. A value
    that is not a bare number is reported, never guessed at -- the same policy detail_legibility_check
    uses for sizes only Unity can resolve.

    Keyed by method name because that is the handle the call sites use: ``Walk(HumanoidGaits.Teacher(),
    ...)`` pairs a gait with a figure, and pairing has to come from where the runtime pairs them.
    """
    text = GAITS_CODE.read_text(encoding="utf-8")
    profiles: dict[str, dict] = {}
    unresolved: list[str] = []

    for match in re.finditer(r"public static HumanoidGait (\w+)\(\)[^{]*\{(.*?)\n        \}", text, re.DOTALL):
        method, body = match.group(1), match.group(2)
        created = re.search(r"new HumanoidGait\s*\{(.*?)\};", body, re.DOTALL)
        if created is None:
            unresolved.append(f"HumanoidGaits.{method}(): no `new HumanoidGait {{ ... }}` to read")
            continue

        # `"\s*\+\s*"` first: C# wraps a long note as "..." + "..." across lines, and reading the
        # initializer a line at a time cut every note off at its first continuation.
        body = re.sub(r'"\s*\+\s*"', "", created.group(1), flags=re.DOTALL)
        values: dict = {"method": method}
        for pair in re.finditer(r'(\w+)\s*=\s*("(?:[^"\\]|\\.)*"|[^,\n]+)', body):
            field, raw = pair.group(1), pair.group(2).strip()
            if re.fullmatch(r"-?\d+(?:\.\d+)?f?", raw):
                values[field] = float(raw.rstrip("f"))
            elif field == "note":
                values["note"] = raw.strip('"')
            elif field == "id":
                literal = re.search(rf'const string {re.escape(raw)} = "([^"]+)"', text)
                if literal:
                    values["id"] = literal.group(1)
                elif raw.startswith('"'):
                    values["id"] = raw.strip('"')
                else:
                    unresolved.append(f"HumanoidGaits.{method}(): id = {raw} does not resolve to a literal")
            else:
                unresolved.append(f"HumanoidGaits.{method}(): {field} = {raw} is not a number this gate can measure")

        if "id" not in values:
            unresolved.append(f"HumanoidGaits.{method}(): no id, so the table cannot key it")
            continue
        values.setdefault("note", "")
        profiles[method] = values

    if not profiles:
        raise SystemExit(f"{GAITS_CODE.name}: no gait profiles parsed; the check would pass on nothing")
    return profiles, unresolved


def proportions_blocks() -> dict[str, dict[str, tuple[float, float, float]]]:
    """Each `new HumanoidProportions { ... }` block, with the three vectors a walk needs: hips, shin, foot.

    Also reads arm segments and ankle height. The values live in HumanoidRig.cs, which is where the rig
    builds the bones from, so this gate and the rig cannot drift without one of them failing.
    """
    text = RIG_CODE.read_text(encoding="utf-8")
    out: dict[str, dict[str, tuple[float, float, float]]] = {}
    for match in re.finditer(r"public static HumanoidProportions (\w+)\(\)[^{]*\{.*?new HumanoidProportions\s*\{(.*?)\};", text, re.DOTALL):
        name = match.group(1)
        fields: dict[str, tuple[float, float, float]] = {}
        for field in ("hips", "thigh", "shin", "foot", "forearm", "hand"):
            vector = re.search(rf"{field} = new Vector3\(([^)]*)\)", match.group(2))
            if vector is None:
                continue
            parts = [float(value.strip().rstrip("f")) for value in vector.group(1).split(",")]
            if len(parts) == 3:
                fields[field] = (parts[0], parts[1], parts[2])
        ankle = re.search(r"ankleHeight = (\d*\.?\d+)f", match.group(2))
        if ankle:
            fields["ankleHeight"] = (float(ankle.group(1)), 0.0, 0.0)
        if {"hips", "shin", "foot"} <= set(fields):
            out[name] = fields
    if not out:
        raise SystemExit(f"{RIG_CODE.name}: no HumanoidProportions blocks found; the check would pass on nothing")
    return out


def leg_length(block: dict[str, tuple[float, float, float]]) -> float:
    """What HumanoidProportions.LegLength says. Checked against the C# below, not assumed."""
    return abs(block["shin"][1]) + abs(block["foot"][1])


def arm_length(block: dict[str, tuple[float, float, float]]) -> float:
    return abs(block["forearm"][1]) + abs(block["hand"][1])


def hip_height(block: dict[str, tuple[float, float, float]]) -> float:
    """Y of the hip joint: the pelvis bone's height plus the thigh bone's drop off it."""
    return block["hips"][1] + block["thigh"][1] if "thigh" in block else block["hips"][1]


def worn_pairs() -> list[tuple[str, str]]:
    """(gait factory method, proportions factory method) from the bootstrap's own Walk(...) calls."""
    text = BOOTSTRAP.read_text(encoding="utf-8")
    pairs = []
    for match in re.finditer(
        r"HumanoidClips\.Walk\(\s*HumanoidGaits\.(\w+)\(\)\s*,\s*HumanoidProportions\.(\w+)\(\)\s*\)", text
    ):
        pairs.append((match.group(1), match.group(2)))
    return pairs


def gait_speed(gait: dict, leg: float) -> float:
    cycle = max(0.01, gait["cycleSeconds"])
    stride = math.radians(gait["strideDegrees"])
    trail = math.radians(gait["trailingLegDegrees"])
    return 2.0 * leg * (math.sin(stride) + math.sin(trail)) / cycle


def sole_gap_at_contact(gait: dict, block: dict[str, tuple[float, float, float]]) -> float:
    """How far the planted sole sits from the floor at the contact key, in metres. 0 is perfect.

    Sagittal-plane forward kinematics, the same chain the rig builds: hip joint, straight lead leg at
    strideDegrees, minus the dip the pose derives, minus the ankle height the sole hangs below.
    """
    leg = leg_length(block)
    ankle_y = hip_height(block) - leg * math.cos(math.radians(gait["strideDegrees"]))
    dip = leg * (1.0 - math.cos(math.radians(gait["strideDegrees"])))
    ankle_height = block.get("ankleHeight", (0.0,))[0]
    return (ankle_y - dip) - ankle_height


def hand_travel_metres(gait: dict, arm: float) -> float:
    """Peak-to-peak distance the hand covers, which is what an arm swing looks like at nine metres."""
    return 2.0 * arm * math.sin(math.radians(gait["armSwingDegrees"]))


def hand_reach_metres(gait: dict, arm: float) -> tuple[float, float]:
    """Where each hand sits fore-and-aft at the contact key, in metres.

    The same two terms HumanoidPoses.WalkContact puts on the upper arm -- the swing (with the left side
    under-swung by the gait's asymmetry) and the forward hold -- read off the same sine. Two gaits can
    travel the same distance and still be unmistakably different people, because one walks with its hands in
    front of it. This is that difference, and it is the channel asymmetry shows up in.
    """
    # The two terms HumanoidPoses.WalkContact writes: the right arm leads by the swing and the left is
    # reduced by the asymmetry, and both carry the forward hold.
    quiet = gait["armSwingDegrees"] * (1.0 - min(1.0, max(0.0, gait["asymmetry"])))
    return (arm * math.sin(math.radians(gait["armSwingDegrees"] + gait["armForwardHoldDegrees"])),
            arm * math.sin(math.radians(gait["armForwardHoldDegrees"] - quiet)))


def figure_text(gait: dict, block: dict[str, tuple[float, float, float]], width: int = 46, height: int = 22) -> str:
    """A side view of the contact key, drawn from the rig.

    No Unity, no screenshot, and no taste judgement: this is here so a person can see whether a shuffle is
    a shuffle. The joints come from the same forward kinematics the sole measurement above uses.
    """
    leg = leg_length(block)
    thigh = abs(block["shin"][1])
    hip_y = hip_height(block)
    dip = leg * (1.0 - math.cos(math.radians(gait["strideDegrees"])))
    stride = math.radians(gait["strideDegrees"])
    trail = math.radians(gait["trailingLegDegrees"])
    knee_bend = math.radians(gait["kneeBendAtPassDegrees"] * 0.38)

    def joint(angle: float, bend: float) -> tuple[float, float, float, float]:
        knee = (math.sin(angle) * thigh, hip_y - dip - math.cos(angle) * thigh)
        shin = angle + bend
        ankle = (knee[0] + math.sin(shin) * (leg - thigh), knee[1] - math.cos(shin) * (leg - thigh))
        return knee[0], knee[1], ankle[0], ankle[1]

    lead = joint(-stride, math.radians(4.0))
    back = joint(trail, knee_bend)
    shoulder_y = hip_y - dip + 0.48
    arm = arm_length(block)
    swing = math.radians(gait["armSwingDegrees"] + gait["armForwardHoldDegrees"])
    hand = (math.sin(swing) * arm, shoulder_y - math.cos(swing) * arm)

    grid = [[" "] * width for _ in range(height)]
    scale_x = 9.0
    origin_x = width // 2

    def dot(x: float, y: float, mark: str) -> None:
        col = int(round(origin_x + x * scale_x))
        row = int(round((height - 2) - y * (height - 4) / 2.0))
        if 0 <= col < width and 0 <= row < height:
            grid[row][col] = mark

    def line(x0: float, y0: float, x1: float, y1: float, mark: str) -> None:
        steps = 40
        for step in range(steps + 1):
            t = step / steps
            dot(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, mark)

    for row in range(height):
        grid[row][0] = "|" if row < height - 2 else " "
    for col in range(width):
        grid[height - 2][col] = "." if grid[height - 2][col] == " " else grid[height - 2][col]

    line(0.0, hip_y - dip, 0.06, shoulder_y, "O")
    dot(0.0, hip_y - dip, "H")
    for (kx, ky, ax, ay), mark in ((lead, "L"), (back, "R")):
        dot(0.0, hip_y - dip, mark.lower())
        line(0.0, hip_y - dip, kx, ky, mark)
        line(kx, ky, ax, ay, mark)
        dot(ax, ay, "o")
    line(0.06, shoulder_y, hand[0], hand[1], "A")
    dot(hand[0], hand[1], "*")
    dot(0.0, shoulder_y + 0.14, "^")

    lines = [f"  {gait['id']} at contact, side view (the figure faces left): H hips, L lead leg,",
             "  R trailing leg, o planted sole, A swinging arm with * at the hand, ^ head. The dotted row is the floor.",
             ""]
    lines += ["".join(row).rstrip() for row in grid]
    return "\n".join(lines)


def check(layout: dict, height_px: float) -> tuple[list[dict], list[str], list[str], dict]:
    issues: list[str] = []
    rows: list[dict] = []
    profiles, unresolved = gait_profiles()
    by_id = {profile["id"]: profile for profile in profiles.values()}
    blocks = proportions_blocks()
    pairs = worn_pairs()
    if not pairs:
        issues.append(f"{BOOTSTRAP.name}: no HumanoidClips.Walk(gait, proportions) call site, so nothing wears a gait")

    field_names = gait_field_names()
    for method, gait in profiles.items():
        for field in gait:
            if field not in field_names and field not in ("note", "method", "id"):
                issues.append(f"HumanoidGaits.{method}: {field!r} is not a field of HumanoidGait, so nothing reads it")
        missing = [f for f in GAIT_FIELDS if f not in gait]
        if missing:
            issues.append(f"{gait['id']} leaves {len(missing)} amplitude field(s) unset ({', '.join(missing[:4])}); "
                          "a profile that leans on a class default is not an authored walk")
        note = gait.get("note") or ""
        if len(note) < MIN_NOTE:
            issues.append(f"{gait['id']}: the note is {len(note)} characters; a walk needs its reason in the data "
                          f"(>= {MIN_NOTE}) or the next retune deletes it")
        for field, (low, high) in BANDS.items():
            if field in gait and not (low <= gait[field] <= high):
                issues.append(f"{gait['id']}: {field} = {gait[field]} is outside the {low}-{high} band both this "
                              "gate and HumanoidGait.Validate refuse outside of")

    # every profile must be worn, and every worn pairing must resolve
    worn_methods = []
    for gait_method, proportions_method in pairs:
        if gait_method not in profiles:
            issues.append(f"Walk(HumanoidGaits.{gait_method}(), ...) names a gait HumanoidGaits does not build")
            continue
        if proportions_method not in blocks:
            issues.append(f"Walk(..., HumanoidProportions.{proportions_method}()) names proportions the rig does not build")
            continue
        worn_methods.append(gait_method)
        gait = profiles[gait_method]
        block = blocks[proportions_method]

        leg = leg_length(block)
        speed = gait_speed(gait, leg)
        slide = abs(speed - gait["speedMetresPerSecond"])
        if slide > SPEED_TOLERANCE:
            issues.append(
                f"{gait['id']} on {proportions_method}: {gait['strideDegrees']:g}/{gait['trailingLegDegrees']:g} deg "
                f"at {gait['cycleSeconds']:g} s carries {speed:.2f} m/s but the profile claims "
                f"{gait['speedMetresPerSecond']:.2f} m/s. The {slide * 1000:.0f} mm per second of difference is "
                "the feet sliding; retune the cycle or the claim."
            )

        gap = sole_gap_at_contact(gait, block)
        if abs(gap) > SOLE_TOLERANCE:
            issues.append(
                f"{gait['id']} on {proportions_method}: the planted sole is {gap * 1000:+.1f} mm off the floor at "
                f"contact. The dip is derived from the lead leg ({leg:.3f} m), so this says the stride is too "
                "wide for the figure wearing it, not that a number is a millimetre short."
            )

        travel = hand_travel_metres(gait, arm_length(block))
        rows.append({
            "id": gait["id"], "method": gait_method, "figure": proportions_method,
            "legMetres": round(leg, 4), "armMetres": round(arm_length(block), 4),
            "cycleSeconds": gait["cycleSeconds"],
            "stepMetres": round(leg * (math.sin(math.radians(gait["strideDegrees"]))
                                       + math.sin(math.radians(gait["trailingLegDegrees"]))), 4),
            "speed": round(speed, 3), "claimedSpeed": gait["speedMetresPerSecond"],
            "slideMetresPerSecond": round(slide, 3), "soleGapMillimetres": round(gap * 1000, 1),
            "handTravelMillimetres": round(travel * 1000, 1),
            "armSwingDegrees": gait["armSwingDegrees"], "footLiftDegrees": gait["footLiftDegrees"],
            "asymmetry": gait["asymmetry"],
        })

    for method in profiles:
        if method not in worn_methods:
            issues.append(f"{profiles[method]['id']}: authored, validated, and worn by nobody -- either put it on "
                          "a Walk(...) call site or delete it, because a gait nobody wears is a description of a "
                          "character who is not in the scene")

    # distinctness, in pixels and in fields
    eye = legibility.camera(layout)
    corners = legibility.room_corners(layout)
    near = min(math.dist(eye, corner) for corner in corners)
    fov = legibility.field_of_view()
    for a in range(len(rows)):
        for b in range(a + 1, len(rows)):
            left, right = rows[a], rows[b]
            left_gait, right_gait = profiles[left["method"]], profiles[right["method"]]
            travel = abs(left["handTravelMillimetres"] - right["handTravelMillimetres"]) / 1000.0

            # Two channels: how far each cast member's hands travel, and where they are held. A walk that
            # differs in only the second -- hands tucked in front instead of brushing the hips -- is still a
            # different walk at this distance, so the rule is "readably different somehow".
            ax, ay = hand_reach_metres(left_gait, arm_length(blocks[left["figure"]]))
            bx, by = hand_reach_metres(right_gait, arm_length(blocks[right["figure"]]))
            placement = abs(ax - bx) + abs(ay - by)

            pixels = legibility.projected_pixels(max(travel, placement), near, fov, height_px)
            if pixels < HAND_TRAVEL_FLOOR_PX:
                issues.append(
                    f"{left['id']} and {right['id']} differ by {travel * 1000:.0f} mm of hand travel and "
                    f"{placement * 1000:.0f} mm of hand placement: {pixels:.1f} px at the closest point in the "
                    "room. Two walks further apart than that are one walk with two names."
                )
            if any(field not in left_gait or field not in right_gait for field in GAIT_FIELDS):
                # An unset amplitude is already reported above as "leans on a class default", which is the
                # louder failure. Comparing against the class's default here would invent a number the data
                # file does not contain -- the one mistake this gate exists to prevent.
                continue
            differing = sum(
                1 for field in GAIT_FIELDS
                if abs(left_gait[field] - right_gait[field]) > 0.1 * (BANDS[field][1] - BANDS[field][0])
            )
            if differing < MIN_DISTINCT_FIELDS:
                issues.append(
                    f"{left['id']} and {right['id']} agree on {len(GAIT_FIELDS) - differing} of "
                    f"{len(GAIT_FIELDS)} amplitudes; at most {len(GAIT_FIELDS) - MIN_DISTINCT_FIELDS} may match, "
                    "or one of these two profiles is a copy with a new id"
                )

    # the brief, as a bound
    if "protagonist" in by_id:
        hero = by_id["protagonist"]
        others = [g for name, g in by_id.items() if name != "protagonist"]
        loosest = max((g["armSwingDegrees"] for g in others), default=0.0)
        if hero["armSwingDegrees"] > PROTAGONIST_ARM_SWING_CAP:
            issues.append(
                f"the protagonist swings his arms {hero['armSwingDegrees']:g} deg; the brief says 手臂摆动幅度很小 "
                f"and the cap this gate holds him to is {PROTAGONIST_ARM_SWING_CAP:g} deg"
            )
        if loosest and hero["armSwingDegrees"] > loosest * PROTAGONIST_ARM_SWING_SHARE:
            issues.append(
                f"the protagonist's {hero['armSwingDegrees']:g} deg is not under {PROTAGONIST_ARM_SWING_SHARE:.0%} "
                f"of the loosest walk in the room ({loosest:g} deg), so he is not constrained next to that figure"
            )
        highest_lift = max((g["footLiftDegrees"] for g in others), default=0.0)
        if highest_lift and hero["footLiftDegrees"] > highest_lift * PROTAGONIST_FOOT_LIFT_SHARE:
            issues.append(
                f"the protagonist picks his feet up {hero['footLiftDegrees']:g} deg against the cast's "
                f"{highest_lift:g}: a constrained walk drags, and this one does not"
            )

    # the two implementations of the derived numbers must agree
    gaits_text = GAITS_CODE.read_text(encoding="utf-8")
    rig_text = RIG_CODE.read_text(encoding="utf-8")
    pose_text = POSE_CODE.read_text(encoding="utf-8")
    for needle, why in (
        ("legLengthMetres * (1f - Mathf.Cos(strideDegrees * Mathf.Deg2Rad))", "the pelvis dip"),
        ("Mathf.Abs(shin.y) + Mathf.Abs(foot.y)", "LegLength"),
        ("2f * StepMetres(legLengthMetres)", "the cycle's ground distance"),
    ):
        if needle not in gaits_text and needle not in rig_text and needle not in pose_text:
            issues.append(f"this gate and the runtime no longer compute the same {why}: {needle!r} is in neither file")

    if "WalkContact" not in pose_text:
        issues.append(f"{POSE_CODE.name}: WalkContact is gone, so the sole-on-floor rule has nothing to measure")

    # The sign of the forward hold, checked as a sign. On an upper arm forward is a NEGATIVE pitch, so the
    # pose subtracts the hold; flip it and 拘束 becomes a chest-out swagger while every number in the table
    # still reads the same. Nothing else here would notice, which is the point of looking.
    # Case-insensitively, because the field is armForwardHoldDegrees and a search for lowercase "hold"
    # alone matches only the comments -- which is how this check spent an afternoon failing on green code.
    hold_lines = [line for line in pose_text.splitlines()
                  if "hold" in line.lower() and not line.strip().startswith("//")]
    written = " ".join(" ".join(hold_lines).split())
    held_forward = written.count("- gait.armForwardHoldDegrees")
    held_back = written.count("+ gait.armForwardHoldDegrees")
    # Both arms, not one: a pose that pushes the right arm forward and the left arm back is a limp, and it
    # would still leave the word "subtract" somewhere in the file for a lazier check to find.
    if held_back or held_forward < 2:
        issues.append(f"{POSE_CODE.name}: the upper arms subtract the forward hold in {held_forward} place(s) "
                      f"and add it in {held_back}; forward is negative pitch on these bones, so a hold added "
                      "instead of subtracted pushes the arms behind the body and the protagonist's 拘束 goes away")
    if "Quiet * 0.14f - hold".lower() not in written.lower():
        issues.append(f"{POSE_CODE.name}: the pass key no longer subtracts the hold, so the hands snap back "
                      "between steps while the profile says they are held in front")

    # the speed wiring: the player's move speed comes from the gait, and the tempo from the body
    bootstrap_text = BOOTSTRAP.read_text(encoding="utf-8")
    if "ConfigureSpeed(protagonistGait.speedMetresPerSecond)" not in bootstrap_text:
        issues.append(f"{BOOTSTRAP.name}: the player's move speed is no longer taken from the protagonist's "
                      "gait, which is what keeps the walk's tempo and the body's ground speed one number")
    if "GroundSpeed" not in MOVEMENT_CODE.read_text(encoding="utf-8"):
        issues.append(f"{MOVEMENT_CODE.name}: no GroundSpeed to measure, so GaitPlayer cannot scale the tempo")

    for field in BANDS:
        if field in field_names and f"{field} <" not in gaits_text and f"{field} <=" not in gaits_text \
                and f"{field} >" not in gaits_text:
            issues.append(f"HumanoidGait.Validate no longer mentions {field}, so the C# bound and this gate's "
                          "bound can drift apart without either failing")

    return rows, issues, unresolved, {row["method"]: row for row in rows}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--height", type=float, default=1080.0)
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--figure", action="store_true", help="draw each worn gait's contact key in side view")
    args = parser.parse_args(argv)

    layout = json.loads(LAYOUT_FILE.read_text(encoding="utf-8"))
    rows, issues, unresolved, _ = check(layout, args.height)

    if args.json:
        print(json.dumps({"rows": rows, "issues": issues, "unresolved": unresolved}, indent=2, sort_keys=True))
        return 1 if issues else 0

    print(f"authored gaits: {len(rows)} worn at a {args.height:0} px frame")
    for row in rows:
        print(f"  {row['id']:<14} on {row['figure']:<12} leg {row['legMetres']:.3f} m  step {row['stepMetres']:.3f} m  "
              f"cycle {row['cycleSeconds']:.3f} s  carries {row['speed']:.2f} m/s (claims {row['claimedSpeed']:.2f}, "
              f"slides {row['slideMetresPerSecond'] * 1000:.0f} mm/s)  sole {row['soleGapMillimetres']:+.1f} mm  "
              f"hand travel {row['handTravelMillimetres']:.0f} mm  arms {row['armSwingDegrees']:g} deg")

    if args.figure:
        profiles, _ = gait_profiles()
        blocks = proportions_blocks()
        for row in rows:
            print()
            print(figure_text(profiles[row["method"]], blocks[row["figure"]]))

    for problem in unresolved:
        print(f"  NOTE (not resolvable offline, named rather than skipped): {problem}")
    for issue in issues:
        print(f"  FAIL {issue}")
    if issues:
        print(f"\n{len(issues)} problem(s) with the authored gaits.")
        return 1
    print("\nPASS: every walk carries the speed it claims, plants a foot on the floor, and is a different "
          "walk from everyone else's at the distance this room is played at.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
