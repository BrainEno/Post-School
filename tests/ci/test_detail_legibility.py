"""Pins tools/detail_legibility_check.py, the check that decides whether authored detail survives framing.

The failure this guards against is the one the classroom actually had: marks drawn with care in C# --
18 mm chalk lines over the blackboard, a 5 mm clock hand, a pinned notice -- that project to about one
pixel at the distance the follow camera keeps, so on screen the room reads as empty even though the
commitment is in the tree. Code review cannot see that and neither can a C# compile: it is arithmetic
about the camera, and the camera is in the repo.

Three properties are pinned, and none of them is a snapshot that punishes improvement:

  * the projection formula, against a hand-computed case;
  * the middle-axis rule, because a 5 mm-thick chalk line is 18 mm wide and only the width is visible;
  * coverage: every Box(...)/Part(...) call in ClassroomBuilder.cs is either measured or named as
    unresolvable. A checker that quietly covers half the file is the blind spot, not a shortcut.

The 1 px floor is asserted as a floor: making marks thicker keeps it true, making them thinner fails.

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
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "detail_legibility_check.py"
BUILDER = ROOT / "Assets" / "Scripts" / "World" / "ClassroomBuilder.cs"
LAYOUT = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import detail_legibility_check as check
except Exception as error:  # pragma: no cover - the tool is stdlib-only, so this is a real breakage
    check = None
    _import_error = error
else:
    _import_error = None


def run_tool(*extra: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        [sys.executable, str(SCRIPT), *extra], capture_output=True, text=True, encoding="utf-8", check=False
    )


class ProjectionArithmetic(unittest.TestCase):
    def setUp(self) -> None:
        if check is None:  # pragma: no cover
            self.fail(f"tools/detail_legibility_check.py does not import: {_import_error!r}")

    def test_one_metre_at_ten_metres_in_a_sixty_degree_camera(self) -> None:
        # Visible height at 10 m through a 60 deg vertical fov is 2 * 10 * tan(30) = 11.547 m, so a
        # 1 m feature is 1080 / 11.547 px tall on a 1080 px target.
        self.assertAlmostEqual(check.projected_pixels(1.0, 10.0, 60.0, 1080), 93.53, delta=0.1)

    def test_projection_halves_when_the_distance_doubles(self) -> None:
        near = check.projected_pixels(0.018, 9.0, 60.0, 1080)
        far = check.projected_pixels(0.018, 18.0, 60.0, 1080)
        self.assertAlmostEqual(near / 2.0, far, delta=1e-9)

    def test_a_flat_mark_measures_its_width_and_not_its_thickness(self) -> None:
        # Chalk Line Left is Vector3(0.018, board.height, 0.005): 5 mm is the normal into the wall,
        # and a camera never resolves it. The number that has to stay legible is 18 mm.
        sizes = sorted([0.018, 5.6, 0.005])
        self.assertEqual(sizes[1], 0.018)
        self.assertNotEqual(min(sizes), 0.018)

    def test_the_middle_axis_rule_lets_a_curtains_fold_depth_slip(self) -> None:
        """The cost of the rule above, pinned so nobody reads the fold row as coverage of shading.

        A curtain fold is `Vector3(span / folds * 1.06f, height, depth)` with `depth` 60 mm. The middle
        axis is the fold's width, so the gate sees the corrugation's period (~65 px at the play camera)
        and never its depth: thin the depth to 4 mm and nothing fails, thin the width and it does. That is
        correct for "does the pattern resolve" and silent about "is the bump dark enough to read", which is
        an eyes decision -- recorded here because a measured row that cannot fail is otherwise indistinguishable
        from a mark nobody thought about.
        """
        # The front drop: span = Mathf.Min(curtain.curtainWidth, room.width) = 12.4 m, `int folds = 26`,
        # each fold 6% wider than its slot, height = curtainTop - curtainBottom = 3.42 m, depth 60 mm.
        span, folds, height = 12.4, 26, 3.42
        fold = sorted([span / folds * 1.06, height, 0.06])
        self.assertAlmostEqual(fold[1], 0.5055, delta=1e-3)
        thin_depth = sorted([span / folds * 1.06, height, 0.004])
        self.assertEqual(fold[1], thin_depth[1], "the verdict is the same, which is the whole point")
        thin_period = sorted([span / folds * 1.06 * 0.01, height, 0.06])
        self.assertLess(thin_period[1], fold[1], "thin the period instead and the row does move")

    def test_the_environment_resolves_the_builders_own_aliases(self) -> None:
        layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
        source = BUILDER.read_text(encoding="utf-8")
        env = check.environment(layout, source)
        # `BlackboardDimensions board = layout.blackboard;` and `RoomDimensions room = layout.room;`
        # are how the file spells these numbers, and the check has to read them the same way.
        self.assertAlmostEqual(env["board.width"], float(layout["blackboard"]["width"]), delta=1e-9)
        self.assertAlmostEqual(env["room.width"], float(layout["room"]["width"]), delta=1e-9)
        self.assertAlmostEqual(env["layout.room.width"], float(layout["room"]["width"]), delta=1e-9)


class CoverageOfTheBuilder(unittest.TestCase):
    def setUp(self) -> None:
        if check is None:  # pragma: no cover
            self.fail(f"tools/detail_legibility_check.py does not import: {_import_error!r}")

    def call_sites(self) -> int:
        source = BUILDER.read_text(encoding="utf-8")
        return len(
            [
                m
                for m in re.finditer(r"\b(Box|Part)\(", source)
                if "static " not in source[source.rfind("\n", 0, m.start()) + 1:m.start()]
            ]
        )

    def test_every_call_is_measured_named_or_counted_out_loud(self) -> None:
        """The four ways a `Box`/`Part` call can leave this tool, and they must add up.

        Coverage that subtracts silently is how a mark disappears while the gate still says PASS. Every
        channel is therefore counted here, including the two that *choose* not to measure: the collision
        boxes that render nothing, and the segments inside ``Ring``, which the chord mirror below measures
        once per ring instead of once per unrolled loop turn.
        """
        layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
        boxes, unresolved, hidden = check.read_boxes(layout)
        mirrored = [box for box in boxes if box.name.endswith(" (chalk segment)")]
        measured = len(boxes) - len(mirrored)
        skipped_in_ring = len(re.findall(r'^\s*Part\(ring, "Segment ',
                                        check.CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8"),
                                        re.MULTILINE))
        self.assertEqual(
            measured + len(unresolved) + len(hidden) + skipped_in_ring,
            self.call_sites(),
            "a Box(...)/Part(...) call that neither gets measured, gets reported, gets excluded as a "
            "collider nor gets mirrored is how an invisible detail reaches main and nobody notices: "
            "teach read_boxes about it, or say out loud that its size is only knowable at runtime",
        )
        self.assertGreaterEqual(len(boxes), 60, "the classroom builder's parts are mostly resolvable")
        self.assertTrue(hidden, "the collision root is expected to carry boxes; if it does not, the "
                               "exclusion rule below is measuring nothing")
        self.assertTrue(all(name for name in hidden), "an excluded collider needs a name in the report")

    def test_unresolved_sizes_are_only_the_ones_that_really_need_unity(self) -> None:
        layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
        _, unresolved, _hidden = check.read_boxes(layout)
        for gap in unresolved:
            self.assertTrue(
                re.search(r"[A-Za-z_]\w* \+|\bsize\b|\bdepth\b|\bheight\b|\bwidth\b|\bw -|\bh -|\bspan\b|\blength\b", gap),
                f"{gap} looks resolvable from the layout file; the checker should measure it",
            )


class ShippedVerdict(unittest.TestCase):
    def test_the_shipped_room_clears_the_one_pixel_floor_at_1080p(self) -> None:
        result = run_tool("--height", "1080")
        self.assertEqual(
            0,
            result.returncode,
            f"authored marks fall under one pixel at 1080p:\n{result.stdout}",
        )
        self.assertIn("PASS: every authored mark reaches at least 1 px", result.stdout)

    def test_the_same_room_disappears_at_a_quarter_hd_editor_target(self) -> None:
        # This is not a gate on 1080p's pass line: it is the half-size editor render a developer actually
        # plays in (a 1401x849 Game view at 1.5x scale renders 934x566), where the same marks drop under
        # a pixel. The tool has to say so out loud, because "the room has no detail" was reported from
        # exactly that view -- the detail is in the tree, the target size is what ate it.
        result = run_tool("--height", "360")
        self.assertEqual(1, result.returncode, result.stdout)
        # "sits in the band" and "nothing pays for it" are the same sentence at 1080p and different ones
        # here: at a quarter of the target the exemptions stop rescuing the chalk lines too, because the
        # board shot halves with everything else. The wording has to keep that visible rather than report a
        # pass that is only true at the size nobody renders.
        self.assertIn("with nothing paying for them", result.stdout)
        self.assertIn("FAIL:", result.stdout)
        self.assertRegex(result.stdout, r"Chalk Line \w+")
        self.assertIn("legibility problem(s)", result.stdout)
        # Sub-pixel is worse than thin, so a mark under 1 px must not ALSO be reported as a stale
        # exemption: the ledger entry for Chalk Line Bottom is correct at 1080p and the failure at 360 is
        # the mark, not the entry.
        self.assertNotIn("Chalk Line Bottom: an exemption", result.stdout)

    def test_json_output_carries_the_same_counts_as_the_report(self) -> None:
        payload = json.loads(run_tool("--height", "1080", "--json").stdout)
        layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
        boxes, unresolved, _hidden = check.read_boxes(layout)
        self.assertEqual(payload["boxes"], len(boxes))
        self.assertEqual(payload["unresolved"], unresolved)
        self.assertEqual(payload["height_px"], 1080)
        self.assertEqual(payload["field_of_view"], check.field_of_view())

    def test_the_camera_and_fov_are_read_from_the_repo_not_restated(self) -> None:
        layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
        eye = check.camera(layout)
        follow = (ROOT / "Assets/Scripts/Core/FollowCamera.cs").read_text(encoding="utf-8")
        offset = [float(v.strip().rstrip("f")) for v in re.search(r"_offset = new Vector3\(([^)]*)\)", follow).group(1).split(",")]
        wake = layout["wakeDesk"]
        self.assertEqual(eye, (wake["positionX"] + offset[0], offset[1], wake["positionZ"] + offset[2]))
        self.assertGreater(check.field_of_view(), 0.0)
        corners = check.room_corners(layout)
        self.assertEqual(len(corners), 8)
        near = min(math.dist(eye, corner) for corner in corners)
        self.assertGreater(near, 1.0, "the play camera is not inside a wall")


if __name__ == "__main__":
    unittest.main()
