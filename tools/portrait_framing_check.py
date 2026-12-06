#!/usr/bin/env python3
"""Check the dialogue portrait's framing promise, offline.

Stage 1 of docs/VISUAL_FIDELITY_PLAN.md replaces "the camera is 9.33 m from the chest" with an authored
shot during dialogue. The shot is defined by a promise -- the speaker's head must reach a stated number
of pixels in a stated frame -- and the camera distance is derived from it, so the promise is arithmetic
and arithmetic can be checked here. What this tool will not do is pretend to review the shot: how the
face *looks* at that distance is the owner's call in the Unity Editor.

Three numbers are cross-checked, none of them restated:

* the shot block in ``classroom_layout.json``, or the C# field initializers when the block is absent --
  whichever the runtime will actually use, in that order;
* the head the figure really has, computed from ``HumanoidProportions.Classmate()``'s headLength through
  the same skull-and-jaw shell formula ``SkinnedFigureFactory.HeadShells`` uses, so a rig change that
  shrinks the head cannot leave the shot promising pixels the head cannot fill;
* the room, so the camera cannot end up inside a wall (the same rule ClassroomLayout.Validate applies
  at load, restated here because a hand edit should fail before someone opens Unity).

Usage:
  python3 tools/portrait_framing_check.py [--height 1080] [--min-head 300] [--json]
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LAYOUT_FILE = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
LAYOUT_CODE = ROOT / "Assets" / "Scripts" / "World" / "ClassroomLayout.cs"
RIG_FILE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"

# HeadShells: skull centre at headLength * 0.52 with a radius of headLength * 0.5, jaw centre at 0.2
# with a radius of 0.24. Crown to chin is therefore (1.02 + 0.04) headLength, and this constant is the
# only place that arithmetic is written down twice -- here and in C# -- so HEAD_TOLERANCE is what keeps
# the duplication honest instead of merely documented.
HEAD_SHELL_FACTOR = 1.06
HEAD_TOLERANCE = 0.02        # metres between the shot's head and the rig's head

# A portrait is for the marks on the face. The eyelid stroke is 5 mm and the pupil slit 4 mm, so a
# frame that resolves 1 mm per pixel is the point of moving the camera at all; anything looser and the
# close-up buys nothing over the wide shot it replaced.
PIXEL_METRES_LIMIT = 0.001


def shown(path: Path) -> str:
    """Repo-relative when it is in the repo, the bare name when a test pointed it somewhere else.

    ``relative_to`` raises on the second case, and a check tool that dies on the very input it is being
    handed is worse than one that does not run.
    """
    try:
        return str(path.relative_to(ROOT))
    except ValueError:
        return path.name


def shot_from_json(layout_file: Path) -> dict | None:
    data = json.loads(layout_file.read_text(encoding="utf-8"))
    return {"shot": data.get("dialogueShot"), "room": data.get("room") or {}}


def shot_defaults(code_file: Path) -> dict[str, float]:
    """Field initializers of the DialogueShot class, which is what JsonUtility leaves in place for any
    key the JSON does not carry."""
    text = code_file.read_text(encoding="utf-8")
    start = text.index("public sealed class DialogueShot")
    body = text[start : text.index("public bool Validate", start)]
    found: dict[str, float] = {}
    for name, value in re.findall(r"public\s+float\s+(\w+)\s*=\s*([0-9.f]+)\s*;", body):
        found[name] = float(value.rstrip("f"))
    if not found:
        raise SystemExit(f"{code_file}: no `public float name = 0f;` defaults found in DialogueShot")
    return found


def classmate_head_length(rig_file: Path) -> float:
    text = rig_file.read_text(encoding="utf-8")
    start = text.index("public static HumanoidProportions Classmate()")
    body = text[start : text.index("public static HumanoidProportions", start + 10)]
    match = re.search(r"headLength\s*=\s*([0-9.]+)f", body)
    if match is None:
        raise SystemExit(f"{rig_file}: no `headLength = ` in Classmate(); the head size is unverifiable")
    return float(match.group(1))


def framing(shot: dict, head_length: float, height: float | None = None) -> dict:
    """The C# DialogueShot.Distance formula, reimplemented so a change on either side is visible.

    Both are three lines of arithmetic on the same four inputs; the value of duplicating them is exactly
    that the numbers must agree, and the test pins a hand-computed case so neither can drift quietly.
    """
    fov = float(shot["fov"])
    head_metres = float(shot["headMetres"])
    head_pixels = float(shot["headPixels"])

    # The promise is stated in the frame the data names (frameHeight), and that is what fixes the camera
    # distance. Judging the same shot at a different render height -- an editor target at a quarter of
    # 1080 -- must keep the physical framing and re-derive the pixels, because the runtime does not know
    # how large someone chose to draw it.
    promise_height = float(shot["frameHeight"])
    judge_height = promise_height if height is None else float(height)
    frame_metres = head_metres * promise_height / max(head_pixels, 1.0)
    distance = frame_metres / (2.0 * math.tan(math.radians(fov) * 0.5))
    pixel = frame_metres / judge_height
    head_shell = head_length * HEAD_SHELL_FACTOR
    return {
        "fov": fov,
        "judge_height": judge_height,
        "promise_height": promise_height,
        "head_metres": head_metres,
        "head_length": head_length,
        "head_shell": head_shell,
        "frame_metres": frame_metres,
        "distance": distance,
        "pixel_metres": pixel,
        # The head the shot was *composed for* and the head the rig *builds* are different inputs, and
        # the second is the one on screen. Gating on the first would only re-derive the number that was
        # typed into the layout, which is how a framing check ends up proving nothing.
        "head_pixels": head_shell / pixel,
        "marks_at_5mm_px": 0.005 / pixel,
        "lateral": float(shot.get("lateral", 0.0)),
        "raise": float(shot.get("raise", 0.0)),
    }


def check(layout_file: Path, code_file: Path, rig_file: Path, height: float, min_head: float) -> dict:
    issues: list[str] = []
    room = {}
    block = None
    if layout_file.exists():
        loaded = shot_from_json(layout_file)
        block, room = loaded["shot"], loaded["room"]
    if block is None:
        issues.append(f"{shown(layout_file)}: no `dialogueShot` block; the C# defaults are all the runtime has")
        block = {}
    shot = {**shot_defaults(code_file), **block}

    try:
        head_length = classmate_head_length(rig_file)
    except (ValueError, OSError) as error:
        raise SystemExit(f"{rig_file}: cannot read Q's head length ({error})") from error

    on_target = framing(shot, head_length, height)
    result = dict(on_target)
    result["issues"] = issues

    if height < 720.0:
        issues.append(f"the check is being run for a {height:0}-pixel-tall frame; below 720 the promise means nothing")

    if abs(on_target["head_metres"] - on_target["head_shell"]) > HEAD_TOLERANCE:
        issues.append(
            f"headMetres {on_target['head_metres']:.3f} m does not match the head the rig builds "
            f"({on_target['head_shell']:.3f} m crown to chin, from headLength {head_length:.3f} m): the "
            "camera is composed for a head that is not there, so the framing below is not the framing "
            "the player gets"
        )

    if on_target["head_pixels"] < min_head - 0.5:
        issues.append(
            f"the head the rig builds reaches {on_target['head_pixels']:.0f} px in a {height:0}-pixel "
            f"frame; the portrait's floor is {min_head:0} px, which is where an eye stops being a mark "
            "and starts being a face"
        )

    if on_target["pixel_metres"] > PIXEL_METRES_LIMIT:
        issues.append(
            f"one pixel is {on_target['pixel_metres'] * 1000:.2f} mm at this shot, over the "
            f"{PIXEL_METRES_LIMIT * 1000:.0f} mm the close-up exists to beat; the 5 mm eyelid stroke "
            f"would land on {0.005 / on_target['pixel_metres']:.1f} px"
        )

    if on_target["distance"] < 0.45:
        issues.append(
            f"the camera sits {on_target['distance']:.2f} m back; the prototype camera's near plane is "
            "0.30 m, so the head would be clipped"
        )

    width = float(room.get("width", 0.0) or 0.0)
    depth = float(room.get("depth", 0.0) or 0.0)
    if width and depth:
        reach = on_target["distance"] + abs(on_target["lateral"])
        across = min(width, depth)
        if reach > across * 0.5:
            issues.append(
                f"the camera lands {reach:.2f} m from the head and the room is {across:.1f} m across: "
                "the shot would be filmed through a wall"
            )
        result["room_across"] = across
        result["reach"] = reach
    else:
        issues.append("no room.width/room.depth in the layout, so the shot's placement is unverifiable")

    return result


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--height", type=float, default=1080.0, help="frame height to judge the promise at")
    parser.add_argument("--min-head", type=float, default=300.0, help="minimum head height in pixels")
    parser.add_argument("--layout", type=Path, default=LAYOUT_FILE)
    parser.add_argument("--layout-code", type=Path, default=LAYOUT_CODE)
    parser.add_argument("--rig", type=Path, default=RIG_FILE)
    parser.add_argument("--json", action="store_true")
    args = parser.parse_args(argv)

    result = check(args.layout, args.layout_code, args.rig, args.height, args.min_head)
    issues = result.pop("issues")

    if args.json:
        print(json.dumps({"result": result, "issues": issues}, indent=2, sort_keys=True))
        return 1 if issues else 0

    print(f"dialogue portrait, judged at a {args.height:0} px frame")
    print(f"  fov {result['fov']:g} deg, shot composed for a {result['head_metres']:.3f} m head, "
          f"rig builds {result['head_shell']:.3f} m (headLength {result['head_length']:.3f} m)")
    print(f"  frame shows {result['frame_metres']:.3f} m of the world -> camera {result['distance']:.2f} m back, "
          f"one pixel = {result['pixel_metres'] * 1000:.2f} mm")
    print(f"  head reaches {result['head_pixels']:.0f} px; a 5 mm face mark reaches {result['marks_at_5mm_px']:.1f} px")
    if "reach" in result:
        print(f"  reach {result['reach']:.2f} m against a room {result['room_across']:.1f} m across")
    if issues:
        for issue in issues:
            print(f"  FAIL {issue}")
        print(f"\n{len(issues)} problem(s) with the authored shot.")
        return 1
    print("\nPASS: the shot keeps its promise, the head is the head the rig builds, and the camera stays inside.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
