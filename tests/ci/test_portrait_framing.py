"""Pins tools/portrait_framing_check.py, the gate on the dialogue portrait's framing promise.

Stage 1 of docs/VISUAL_FIDELITY_PLAN.md is the cheapest big win in the fidelity plan, and it is also the
easiest to get silently wrong: the shot is a set of numbers in ``classroom_layout.json``, a camera that
reads them at runtime, and a head built from a rig neither of them mentions. Any of the three can drift
and leave a "close-up" that is the same blurry head it was before, or a camera standing in the corridor.

What is pinned:

  * the projection arithmetic, against a hand-computed case;
  * that the head being framed is the head the rig builds, not the head the JSON claims -- a check that
    measured the claimed size would only re-derive a typed number;
  * that every JSON key exists as a C# field, because JsonUtility drops an unknown key without a word;
  * the promise at the slice's render height, and its collapse at a quarter-HD editor target;
  * the room-fit rule, which is the same one ClassroomLayout.Validate applies at load.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import json
import math
import re
import subprocess
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "portrait_framing_check.py"
LAYOUT = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
LAYOUT_CODE = ROOT / "Assets" / "Scripts" / "World" / "ClassroomLayout.cs"
RIG = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"
FACTORY = ROOT / "Assets" / "Scripts" / "Character" / "SkinnedFigureFactory.cs"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import portrait_framing_check as check
except Exception as error:  # pragma: no cover - the tool is stdlib-only, so this is a real breakage
    check = None
    _import_error = error
else:
    _import_error = None

SHOT = {"fov": 34.0, "headMetres": 0.25, "headPixels": 340.0, "frameHeight": 1080.0,
        "lateral": 0.42, "raise": 0.06}


def run(*args: str) -> subprocess.CompletedProcess:
    return subprocess.run([sys.executable, str(SCRIPT), *args], capture_output=True, text=True, encoding="utf-8")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class FramingArithmetic(unittest.TestCase):
    def test_the_promise_fixes_the_distance(self) -> None:
        """Hand-computed: a 0.25 m head at 340 px in a 1080 px frame shows 0.7941 m of world, which at
        a 34 deg vertical field of view is 0.7941 / (2 tan 17 deg) = 1.2987 m back."""
        framed = check.framing(SHOT, head_length=0.235)
        self.assertAlmostEqual(framed["frame_metres"], 0.7941, places=4)
        self.assertAlmostEqual(framed["distance"], 1.2987, places=3)
        self.assertAlmostEqual(framed["pixel_metres"], 0.7941 / 1080.0, places=6)
        # The same arithmetic in the C# property, so the two copies cannot drift apart unnoticed.
        code = LAYOUT_CODE.read_text(encoding="utf-8")
        self.assertIn("headMetres * frameHeight / Mathf.Max(headPixels, 1f)", code)
        self.assertIn("FrameMetres / (2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad))", code)

    def test_a_smaller_head_than_the_shot_assumes_loses_the_pixels(self) -> None:
        """The gate measures the head the rig builds. Halve it and the frame has to come closer for the
        same number of pixels; holding the camera still, the head shrinks by the same factor."""
        wide = check.framing(SHOT, head_length=0.25 / check.HEAD_SHELL_FACTOR)
        narrow = check.framing(SHOT, head_length=0.125 / check.HEAD_SHELL_FACTOR)
        self.assertAlmostEqual(wide["head_pixels"], SHOT["headPixels"], places=0)
        self.assertAlmostEqual(narrow["head_pixels"], SHOT["headPixels"] * 0.5, places=0)
        self.assertEqual(wide["distance"], narrow["distance"], "the camera does not chase the head")

    def test_judging_a_different_height_keeps_the_shot_and_moves_the_pixels(self) -> None:
        """The render target is not a cinematographic choice, so --height must not change where the
        camera stands; it changes only how much of the head lands on the frame buffer."""
        at_1080 = check.framing(SHOT, 0.235, height=1080.0)
        at_540 = check.framing(SHOT, 0.235, height=540.0)
        self.assertEqual(at_1080["distance"], at_540["distance"])
        self.assertAlmostEqual(at_540["head_pixels"], at_1080["head_pixels"] * 0.5, places=0)
        self.assertAlmostEqual(at_540["pixel_metres"], at_1080["pixel_metres"] * 2.0, places=6)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class ReadsTheRepo(unittest.TestCase):
    def test_the_head_length_comes_from_the_rig(self) -> None:
        self.assertAlmostEqual(check.classmate_head_length(RIG), 0.235, places=6)

    def test_the_shell_factor_is_the_formula_the_factory_uses(self) -> None:
        """HEAD_SHELL_FACTOR is derived, in a comment, from HeadShells. If that formula is edited, this
        test fails and the derivation gets re-read instead of silently becoming wrong."""
        text = FACTORY.read_text(encoding="utf-8")
        body = text[text.index("private static void HeadShells") :]
        body = body[: body.index("\n        }")]
        numbers = {}
        for label, pattern in (
            ("skullCentre", r"skullCenter = headBone \+ new Vector3\(0f, p\.headLength \* ([0-9.]+)f"),
            ("skullRadius", r"skullRadius = new Vector3\(p\.headRadius, p\.headLength \* ([0-9.]+)f"),
            ("jawCentre", r"jawCenter = headBone \+ new Vector3\(0f, p\.headLength \* ([0-9.]+)f"),
            ("jawRadius", r"jawRadius = new Vector3\(p\.headRadius \* [0-9.]+f, p\.headLength \* ([0-9.]+)f"),
        ):
            found = re.search(pattern, body)
            self.assertIsNotNone(found, f"HeadShells no longer writes {label}; re-derive the factor")
            numbers[label] = float(found.group(1))
        derived = (numbers["skullCentre"] + numbers["skullRadius"]) - (numbers["jawCentre"] - numbers["jawRadius"])
        self.assertAlmostEqual(check.HEAD_SHELL_FACTOR, derived, places=4)

    def test_every_layout_key_names_a_csharp_field(self) -> None:
        """JsonUtility ignores an unknown key. A typo would leave the shot at its default while the JSON
        said something else, and the only place anyone would notice is a gate that compares the two."""
        block = json.loads(LAYOUT.read_text(encoding="utf-8")).get("dialogueShot")
        self.assertIsNotNone(block, "classroom_layout.json lost its dialogueShot block")
        defaults = check.shot_defaults(LAYOUT_CODE)
        for key in block:
            self.assertIn(key, defaults, f"dialogueShot.{key} is not a field of DialogueShot")
        for key, value in block.items():
            self.assertAlmostEqual(float(value), defaults[key], places=5,
                                   msg=f"dialogueShot.{key} disagrees with the C# default; pick one")

    def test_the_camera_reads_the_same_head_bone_the_animator_moves(self) -> None:
        shot_code = (ROOT / "Assets" / "Scripts" / "Core" / "DialogueShotCamera.cs").read_text(encoding="utf-8")
        self.assertIn("speaker.Bone(HumanoidBones.Head)", shot_code)
        self.assertIn("FollowCamera", shot_code, "the shot must take the follow camera out of LateUpdate")
        # Time is frozen during a panel, so damping stops but LookAt does not: that is the whole reason
        # this component disables the follow camera instead of merely out-ranking it for a frame.
        follow = (ROOT / "Assets" / "Scripts" / "Core" / "FollowCamera.cs").read_text(encoding="utf-8")
        self.assertIn("private void LateUpdate", follow)
        self.assertIn("transform.LookAt", follow)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class TheRepoShot(unittest.TestCase):
    def test_the_authored_shot_keeps_its_promise_at_1080(self) -> None:
        result = run("--height", "1080")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("PASS", result.stdout)

    def test_a_quarter_hd_target_is_reported_as_a_broken_promise(self) -> None:
        """The same shot at the editor target the fidelity complaint was photographed at cannot resolve
        a face. Pinned so nobody 'fixes' the clarity complaint by lowering the render scale."""
        result = run("--height", "360")
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn("113 px", result.stdout)

    def test_the_json_shape_survives_a_parse(self) -> None:
        result = run("--json")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["issues"], [])
        self.assertGreaterEqual(payload["result"]["head_pixels"], 300.0)
        self.assertLess(payload["result"]["pixel_metres"], check.PIXEL_METRES_LIMIT)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class FailuresAreCaught(unittest.TestCase):
    """Each of these is a way the shot could be edited into a lie, run through the real tool."""

    def layout_with(self, **overrides) -> Path:
        data = json.loads(LAYOUT.read_text(encoding="utf-8"))
        shot = dict(data.get("dialogueShot") or {})
        shot.update(overrides)
        data["dialogueShot"] = shot
        tmp = Path(tempfile.mkdtemp(prefix="portrait-")) / "classroom_layout.json"
        tmp.write_text(json.dumps(data), encoding="utf-8")
        return tmp

    def check(self, layout: Path, *args: str) -> subprocess.CompletedProcess:
        return run("--layout", str(layout), "--layout-code", str(LAYOUT_CODE), "--rig", str(RIG), *args)

    def test_a_shot_that_ends_up_in_the_corridor_fails(self) -> None:
        # Wide lens, coarse promise: the frame has to show metres of room to deliver it, and the
        # camera ends up on the far side of the wall the classroom is built inside.
        layout = self.layout_with(fov=60.0, headPixels=20.0)
        result = self.check(layout)
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn("wall", result.stdout)

    def test_a_shot_closer_than_the_near_plane_fails(self) -> None:
        layout = self.layout_with(fov=60.0, headPixels=900.0)
        result = self.check(layout)
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn("near plane", result.stdout)

    def test_a_head_the_rig_does_not_build_fails(self) -> None:
        layout = self.layout_with(headMetres=0.60)
        result = self.check(layout)
        self.assertEqual(result.returncode, 1, result.stdout)
        self.assertIn("does not match the head the rig builds", result.stdout)

    def test_a_missing_block_still_gets_checked_against_the_defaults(self) -> None:
        data = json.loads(LAYOUT.read_text(encoding="utf-8"))
        data.pop("dialogueShot")
        tmp = Path(tempfile.mkdtemp(prefix="portrait-")) / "classroom_layout.json"
        tmp.write_text(json.dumps(data), encoding="utf-8")
        result = self.check(tmp)
        self.assertIn("no `dialogueShot` block", result.stdout)
        # The defaults are a usable shot, so the missing block is the only complaint; that is what makes
        # the message actionable instead of a wall of derived numbers.
        self.assertEqual(result.stdout.count("FAIL"), 1, result.stdout)


if __name__ == "__main__":
    unittest.main()
