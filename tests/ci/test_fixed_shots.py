"""Pins tools/fixed_shot_check.py, the gate on the room's authored exploration shots.

Stage 1's second half is four fixed cameras in ``classroom_layout.json`` and a component that cuts to them.
The first half (tools/portrait_framing_check.py) had a face to measure against; here there is no such thing
— the claim a fixed shot makes is "this angle shows something the free camera cannot", and that claim is the
kind a project makes once in a design note and never rechecks. So each shot is asked to pay for itself in
pixels, from numbers this repo already holds, and the geometry around it is checked for the mistakes that
are invisible in an editor: a camera standing in a desk, two shots wanting the same floor, a trigger the
player can walk past without ever touching.

What is pinned:

  * the projection arithmetic, against a hand-computed case;
  * that the shipped four shots pass, and that the pass is not coverage-blind (every mutation below is
    asserted to produce the failure it names);
  * that every JSON key exists as a C# field, because JsonUtility drops an unknown one without a word --
    the same rule the portrait gate has, and the reason a shot's lens cannot be quietly defaulted;
  * that the subject anchors resolve from the layout's own blocks, so a shot follows the object it frames;
  * the quarter-HD editor target, where the same shots stop clearing the legibility floor.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import json
import math
import subprocess
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "fixed_shot_check.py"
LAYOUT = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"
LAYOUT_CODE = ROOT / "Assets" / "Scripts" / "World" / "ClassroomLayout.cs"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import fixed_shot_check as check
except Exception as error:  # pragma: no cover - the tool is stdlib-only, so this is a real breakage
    check = None
    _import_error = error
else:
    _import_error = None


def shipped_layout() -> dict:
    return json.loads(LAYOUT.read_text(encoding="utf-8"))


def run(*args: str) -> subprocess.CompletedProcess:
    return subprocess.run([sys.executable, str(SCRIPT), *args], capture_output=True, text=True, encoding="utf-8")


def run_on(mutate, *args: str) -> subprocess.CompletedProcess:
    """Run the gate on a mutated copy of the shipped layout, so the failure under test is the only one.

    Mutating a copy rather than the file is the point: a test that edited classroom_layout.json would be
    one interrupted run away from shipping a broken room.
    """
    layout = shipped_layout()
    mutate(layout)
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "classroom_layout.json"
        path.write_text(json.dumps(layout, ensure_ascii=False, indent=2), encoding="utf-8")
        return run("--layout", str(path), *args)


def shot_by_id(layout: dict, shot_id: str) -> dict:
    for shot in layout["shots"]:
        if shot["id"] == shot_id:
            return shot
    raise AssertionError(f"{shot_id} is not in the shipped layout")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class ShotArithmetic(unittest.TestCase):
    def test_the_projection_matches_a_hand_computed_case(self) -> None:
        """Hand-computed: 10 mm at 3.30 m through a 45 deg vertical field shows 2 * 3.30 * tan(22.5 deg)
        = 2.7337 m of the wall, so a mark is 0.010 / 2.7337 * 1080 = 3.95 px tall."""
        pixels = check.legibility.projected_pixels(0.010, 3.30, 45.0, 1080)
        self.assertAlmostEqual(3.95, pixels, delta=0.02)

    def test_the_furniture_table_is_the_seats_the_room_actually_has(self) -> None:
        """24 desks and 24 chairs from the seating grid, plus the protagonist's desk and the podium. A
        count that changed would mean the camera-placement test below is measuring a different room than
        the builder makes -- and a rect list that is short is a check that passes for nothing."""
        rects = check.furniture_rects(shipped_layout())
        self.assertEqual(50, len(rects))
        names = {name for name, *_ in rects}
        self.assertIn("wake desk", names)
        self.assertIn("podium", names)

    def test_the_plan_view_draws_every_camera(self) -> None:
        """The drawing is the only part of this gate a person can eyeball. A camera marker that got
        swallowed by an earlier rect would hide exactly the mistake worth seeing, so the letters have to
        survive."""
        layout = shipped_layout()
        drawing = check.ascii_map(layout, layout["shots"], check.furniture_rects(layout))
        for mark in "ABCD":
            self.assertIn(mark, drawing, f"camera {mark} is missing from the plan view:\n{drawing}")

    def test_the_subject_anchor_follows_the_object_it_frames(self) -> None:
        """A shot of the blackboard aims at the board's centre as the board block defines it: sill 1.0 m,
        height 1.45 m, so 1.725 m up, on the back wall's inner face at z 11.5."""
        layout = shipped_layout()
        self.assertEqual((0.0, 1.725, 11.5), check.subject_anchor(layout, "blackboard"))
        # And the window sits on the wall plane the builder uses, half a wall thickness outside the room.
        x, y, z = check.subject_anchor(layout, "window:window_west_south")
        self.assertAlmostEqual(-6.33, x, places=2)
        self.assertAlmostEqual(1.9, y, places=2)
        self.assertAlmostEqual(2.5, z, places=2)

    def test_an_unresolvable_subject_anchors_nothing(self) -> None:
        for subject in ("ceilingLights", "window:door_back_staff", "blackboard_wide", ""):
            self.assertIsNone(check.subject_anchor(shipped_layout(), subject), subject)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class ShippedShots(unittest.TestCase):
    def test_the_shipped_layout_passes(self) -> None:
        result = run()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("PASS", result.stdout)

    def test_each_shot_declares_its_smallest_authored_subject_detail(self) -> None:
        expected = {
            "board_and_podium": 18.0,  # chalk frame
            "podium_register": 26.0,   # registration marks
            "window_bay": 50.0,        # dado rail / hatch band
            "curtain_drop": 10.0,      # fold cord
        }
        actual = {shot["id"]: shot["markMillimetres"] for shot in shipped_layout()["shots"]}
        self.assertEqual(expected, actual)

    def test_all_shots_pass_at_the_three_supported_display_heights(self) -> None:
        for height in (1080, 900, 720):
            with self.subTest(height=height):
                result = run("--height", str(height))
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_a_shot_cannot_hide_a_too_small_declared_detail_at_720p(self) -> None:
        def shrink(layout: dict) -> None:
            shot_by_id(layout, "board_and_podium")["markMillimetres"] = 10.0

        result = run_on(shrink, "--height", "720")
        self.assertEqual(1, result.returncode)
        self.assertIn("a 10 mm mark reaches", result.stdout)
        self.assertIn("the floor is 3 px", result.stdout)

    def test_a_non_positive_subject_detail_budget_is_refused(self) -> None:
        def remove_budget(layout: dict) -> None:
            shot_by_id(layout, "board_and_podium")["markMillimetres"] = 0.0

        result = run_on(remove_budget)
        self.assertEqual(1, result.returncode)
        self.assertIn("detail-mark fields are not complete or valid", result.stdout)

    def test_every_shot_shows_its_subject_bigger_than_the_free_camera_does(self) -> None:
        """The promise, in the numbers a player can be shown: gain over the follow camera, per shot."""
        result = run("--json")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        rows = json.loads(result.stdout)["shots"]
        self.assertEqual(4, len(rows))
        for row in rows:
            self.assertGreater(row["gain"], 1.0, f"{row['id']} is a re-composition, not a closer look")
            self.assertGreaterEqual(row["mark_px"], 3.0, f"{row['id']} cannot resolve its own marks")

    def test_the_gate_fails_honestly_at_a_quarter_hd_editor_target(self) -> None:
        """The same four shots at 360 px tall must not pass: 3 px of mark at 1080 is 1 px at 360, and a
        gate that kept saying PASS at both heights would be measuring the layout, not the framing."""
        result = run("--height", "360")
        self.assertEqual(1, result.returncode)
        self.assertIn("the floor is 3", result.stdout)

    def test_a_missing_shots_block_is_named_not_skipped(self) -> None:
        def remove(layout: dict) -> None:
            layout["shots"] = []

        result = run_on(remove)
        self.assertEqual(1, result.returncode)
        self.assertIn("no `shots` block", result.stdout)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class Placement(unittest.TestCase):
    def test_a_camera_inside_a_desk_is_refused(self) -> None:
        def move(layout: dict) -> None:
            shot = shot_by_id(layout, "board_and_podium")
            shot["camera"] = {"x": 2.1, "y": 0.80, "z": 4.5}

        result = run_on(move)
        self.assertEqual(1, result.returncode)
        self.assertIn("inside the desk", result.stdout)

    def test_a_camera_in_its_own_volume_at_eye_height_is_the_players_own_face(self) -> None:
        def move(layout: dict) -> None:
            shot = shot_by_id(layout, "board_and_podium")
            shot["camera"] = {"x": 0.0, "y": 1.62, "z": 6.0}

        result = run_on(move)
        self.assertEqual(1, result.returncode)
        self.assertIn("inside its own trigger volume", result.stdout)

    def test_a_camera_outside_the_room_is_refused(self) -> None:
        def move(layout: dict) -> None:
            shot_by_id(layout, "window_bay")["camera"] = {"x": 9.0, "y": 1.5, "z": 1.2}

        result = run_on(move)
        self.assertEqual(1, result.returncode)
        self.assertIn("wall margin", result.stdout)

    def test_two_shots_may_not_claim_the_same_floor(self) -> None:
        def widen(layout: dict) -> None:
            shot_by_id(layout, "podium_register")["volume"] = {
                "minX": -1.5, "maxX": 1.5, "minZ": 5.5, "maxZ": 6.5,
            }

        result = run_on(widen)
        self.assertEqual(1, result.returncode)
        self.assertIn("claim two shots", result.stdout)

    def test_a_floor_the_player_cannot_reach_is_not_a_trigger(self) -> None:
        """Shrinking a volume below the floor of the band makes it a thing you can walk past without the
        cut ever happening, which is invisible in a still frame and obvious in play."""
        def shrink(layout: dict) -> None:
            shot_by_id(layout, "window_bay")["volume"] = {
                "minX": 1.6, "maxX": 2.0, "minZ": 0.2, "maxZ": 0.6,
            }

        result = run_on(shrink)
        self.assertEqual(1, result.returncode)
        self.assertIn("m², outside", result.stdout)

    def test_two_shots_may_not_share_an_id(self) -> None:
        """The floor overlap rule catches most of what a collision means, but two shots with one name are a
        second bug the same table has to catch: the runtime log, the gate's table and the docs all name a
        cut by its id, and a duplicated id makes all three of them ambiguous."""
        def rename(layout: dict) -> None:
            moved = shot_by_id(layout, "podium_register")
            moved["id"] = "board_and_podium"
            # Re-pointed at a different subject on a different patch of floor, so the only thing left to
            # complain about is the duplicated name.
            moved["subject"] = "wakeDesk"
            moved["volume"] = {"minX": -1.1, "maxX": 1.1, "minZ": -0.3, "maxZ": 1.3}

        result = run_on(rename)
        self.assertEqual(1, result.returncode)
        self.assertIn("same id", result.stdout)

    def test_no_shot_owns_where_the_player_starts(self) -> None:
        """The slice opens on the protagonist's desk, with the body moved by clips and no input. A trigger
        floor under it would hand the very first frame to a camera nobody chose -- and it would look, in any
        still, like a shot the author picked on purpose."""
        layout = shipped_layout()
        wake = (layout["wakeDesk"]["positionX"], layout["wakeDesk"]["positionZ"])
        for shot in layout["shots"]:
            volume = shot["volume"]
            inside = (volume["minX"] <= wake[0] <= volume["maxX"]
                      and volume["minZ"] <= wake[1] <= volume["maxZ"])
            self.assertFalse(inside, f"{shot['id']} would cut before the player has control")

        def drag(layout: dict) -> None:
            shot_by_id(layout, "window_bay")["volume"] = {
                "minX": -1.6, "maxX": 3.2, "minZ": -0.4, "maxZ": 2.0,
            }

        result = run_on(drag)
        self.assertEqual(1, result.returncode)
        self.assertIn("before anyone has control", result.stdout)

    def test_a_shot_that_only_recomposes_is_refused(self) -> None:
        """Push the curtain shot to the far side of the room: still legal placement, still the right
        subject, but the mark is now smaller on screen than the follow camera shows it, which is the whole
        reason a fixed camera was asked for."""
        def move(layout: dict) -> None:
            shot = shot_by_id(layout, "curtain_drop")
            shot["camera"] = {"x": 0.0, "y": 2.0, "z": 10.0}

        result = run_on(move)
        self.assertEqual(1, result.returncode)
        self.assertIn("fewer pixels than the free camera", result.stdout)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class DataContract(unittest.TestCase):
    def test_the_shipped_keys_are_exactly_the_csharp_fields(self) -> None:
        """Not a subset: a field with no key in any shot is a promise the data stopped keeping, and a key
        with no field is dropped by JsonUtility."""
        fields = check.class_fields("CameraShot")
        self.assertEqual({"id", "subject", "fov", "markMillimetres", "camera", "volume", "note"}, fields)
        for shot in shipped_layout()["shots"]:
            self.assertEqual(fields, set(shot), shot["id"])

    def test_the_trigger_rect_fields_are_the_ones_the_data_writes(self) -> None:
        fields = check.class_fields("ShotRect")
        self.assertEqual({"minX", "maxX", "minZ", "maxZ"}, fields)
        for shot in shipped_layout()["shots"]:
            self.assertEqual(fields, set(shot["volume"]), shot["id"])

    def test_a_misspelled_lens_is_caught_rather_than_defaulted(self) -> None:
        def rename(layout: dict) -> None:
            shot = shot_by_id(layout, "board_and_podium")
            shot["fieldOfView"] = shot.pop("fov")

        result = run_on(rename)
        self.assertEqual(1, result.returncode)
        self.assertIn("is not a field of CameraShot", result.stdout)

    def test_a_misspelled_volume_key_is_caught_rather_than_defaulted(self) -> None:
        """The runtime reads minZ/maxZ to decide whether to cut. A key the C# type does not have would leave
        the rect at its default -- an empty one -- and the shot would never fire, in a scene that looks fine
        in every screenshot."""
        def rename(layout: dict) -> None:
            volume = shot_by_id(layout, "curtain_drop")["volume"]
            volume["minZed"] = volume.pop("minZ")

        result = run_on(rename)
        self.assertEqual(1, result.returncode)
        self.assertIn("silently dropped", result.stdout)

    def test_a_shot_without_a_reason_is_refused(self) -> None:
        def strip_note(layout: dict) -> None:
            shot_by_id(layout, "window_bay")["note"] = "closer"

        result = run_on(strip_note)
        self.assertEqual(1, result.returncode)
        self.assertIn("a shot needs its reason", result.stdout)

    def test_a_subject_this_room_cannot_resolve_is_refused(self) -> None:
        def retitle(layout: dict) -> None:
            shot_by_id(layout, "podium_register")["subject"] = "register_book"

        result = run_on(retitle)
        self.assertEqual(1, result.returncode)
        self.assertIn("not one this room can resolve", result.stdout)

    def test_the_csharp_validator_and_the_gate_agree_on_the_note_floor(self) -> None:
        """Two copies of one rule (ClassroomLayout.cs cannot import Python) -- pinned so they cannot drift
        into a shot that one of them waves through."""
        code = LAYOUT_CODE.read_text(encoding="utf-8")
        self.assertIn("MinNoteCharacters = 40", code)
        self.assertEqual(40, check.MIN_NOTE)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class RoomModel(unittest.TestCase):
    def test_the_room_box_is_the_layouts_own(self) -> None:
        layout = shipped_layout()
        half_w, z_min, z_max, height, thickness = check.room_box(layout)
        room = layout["room"]
        self.assertEqual(room["width"] / 2.0, half_w)
        self.assertEqual(room["centerZ"] - room["depth"] / 2.0, z_min)
        self.assertEqual(room["height"], height)
        self.assertTrue(math.isclose(11.5, z_max))
        self.assertTrue(thickness > 0.0)

    def test_the_follow_camera_baseline_is_read_from_the_component_not_typed(self) -> None:
        """The gain figures are only meaningful against the camera the player actually has, and that camera
        is added at runtime by the bootstrap, so its serialized default in FollowCamera.cs *is* the shipped
        value. A baseline copied into this file would go stale the day the offset is retuned."""
        layout = shipped_layout()
        eye = check.legibility.camera(layout)
        self.assertEqual(3, len(eye))
        self.assertGreaterEqual(eye[1], 0.5, "the follow camera sits at eye level, not off the floor")
        self.assertLessEqual(eye[1], 3.0, "the follow camera sits at eye level, not up at the ceiling")
        self.assertGreater(check.legibility.field_of_view(), 20.0)


if __name__ == "__main__":
    unittest.main()
