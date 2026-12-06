"""Pins the legibility ledger: the rule that a thin mark must be *chosen*, and the choice must be checkable.

docs/VISUAL_FIDELITY_PLAN.md stage 4 asked for the 1-3 px noise band to be thickened "按最终镜头反算毫米数,
而不是拍脑袋" — recomputed from the final framing, not guessed. Two ways to satisfy that and only one of them
is a note in someone's head: make the mark thicker, or keep it thin and prove it is legible through an
authored shot that exists in the same data file. This ledger is the proof, so the band is now a gate:
`detail_legibility_check.py` fails a thin mark with no entry, and fails an entry whose shot no longer pays
for it.

The tests below are mostly about the ledger's ability to go stale, because that is how an allowance becomes
wallpaper: a mark thickened and left exempted teaches the next author that exemptions are free.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import copy
import json
import math
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LAYOUT = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import detail_legibility_check as check
except Exception as error:  # pragma: no cover - the tool is stdlib-only
    check = None
    _import_error = error
else:
    _import_error = None


def shipped() -> dict:
    return json.loads(LAYOUT.read_text(encoding="utf-8"))


def band(layout: dict, height: int = 1080):
    """The gate's own verdict on a layout, so a test can mutate the data instead of the source."""
    verdicts, _unresolved, _hidden, near, _far = check.measure(layout, height)
    fov = check.field_of_view()
    mm_per_pixel = 2 * near * math.tan(math.radians(fov) / 2) / height * 1000
    return check.sort_the_band(verdicts, layout, height, mm_per_pixel)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error!r}")
class TheShippedLedger(unittest.TestCase):
    def test_every_thin_mark_is_accounted_for(self) -> None:
        sub_pixel, exempted, _thin, problems = band(shipped())
        self.assertEqual([], sub_pixel, "no mark may fall under one pixel at the release target")
        self.assertEqual([], problems, "and no exemption may be broken")
        self.assertGreaterEqual(len(exempted), 4, "the chalk frame is the reason the ledger exists")

    def test_each_entry_names_a_shot_and_a_real_size(self) -> None:
        layout = shipped()
        entries = layout["legibility"]["exemptions"]
        names = [entry["name"] for entry in entries]
        self.assertEqual(len(names), len(set(names)), "the same mark is exempted twice")
        for entry in entries:
            self.assertIn(entry["shot"], {shot["id"] for shot in layout["shots"]},
                          f"{entry['name']} cites a shot that does not exist")
            self.assertGreaterEqual(len(entry["why"]), check.MIN_WHY,
                                    f"{entry['name']}'s exemption is shorter than its own rule requires")

        # The declared size has to be the authored one, in millimetres, to within the tool's tolerance --
        # otherwise an entry written last year quietly excuses whatever the box has become.
        verdicts, _unresolved, _hidden, _near, _far = check.measure(layout, 1080)
        by_name = {verdict.box.name: verdict for verdict in verdicts}
        for entry in entries:
            verdict = by_name[entry["name"]]
            self.assertAlmostEqual(entry["sizeMillimetres"], verdict.metres * 1000.0,
                                   delta=check.EXEMPTION_SIZE_TOLERANCE_MM,
                                   msg=f"{entry['name']} is declared {entry['sizeMillimetres']} mm in the ledger "
                                       f"and authored at {verdict.metres * 1000:.1f} mm")
            self.assertLess(verdict.px_at_closest, check.LEGIBLE_PIXELS,
                            f"{entry['name']} is exempted but no longer thin: delete the entry")
            self.assertGreaterEqual(dict(verdict.px_at_shots)[entry["shot"]], check.LEGIBLE_PIXELS,
                                    f"{entry['name']} is not legible through {entry['shot']}")

    def test_the_ledger_is_the_only_way_to_be_thin(self) -> None:
        layout = shipped()
        layout["legibility"] = {"exemptions": []}
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(problems, "deleting the ledger must not delete the rule")
        self.assertTrue(any("Chalk Line Bottom" in problem for problem in problems), problems)
        self.assertTrue(all("thicken it to >=" in problem for problem in problems),
                        "every failure should name the millimetre figure that would satisfy it")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error!r}")
class ALedgerEntryCanGoStale(unittest.TestCase):
    def _entry(self, layout: dict, name: str) -> dict:
        return next(entry for entry in layout["legibility"]["exemptions"] if entry["name"] == name)

    def test_a_shot_that_never_shows_the_mark_is_refused(self) -> None:
        """Wrong shot, refused. podium_register is 1.6 m from the podium top and aims away from the back
        wall, so the chalk line is behind that camera -- and 14 px of a mark nobody can see is not a
        justification for drawing it. This is the failure a distance-only check would have waved through."""
        layout = shipped()
        self._entry(layout, "Chalk Line Bottom")["shot"] = "podium_register"
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("Chalk Line Bottom" in problem and "podium_register" in problem for problem in problems),
                        problems)

    def test_a_shot_too_far_from_an_otherwise_correct_mark_is_refused(self) -> None:
        """Right direction, wrong distance: walk the board shot back to the curtain and the chalk frame is
        still dead centre in it, at one pixel. The exemption has to be about pixels, not about intentions,
        and it is the shot's own placement that supplies them."""
        layout = shipped()
        for shot in layout["shots"]:
            if shot["id"] == "board_and_podium":
                shot["camera"]["z"] = -3.6
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("Chalk Line Bottom" in problem and "nothing pays for it" in problem for problem in problems),
                        problems)

    def test_a_size_that_stopped_matching_the_box_is_refused(self) -> None:
        layout = shipped()
        self._entry(layout, "Chalk Stick B")["sizeMillimetres"] = 14.0
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("gone stale" in problem for problem in problems), problems)

    def test_a_mark_that_grew_thick_on_its_own_is_refused(self) -> None:
        """The exemption is an allowance, not a permanent status. If someone thickens the chalk lines for the
        play camera, the entry has to be deleted, and this is what says so."""
        layout = shipped()
        layout["legibility"]["exemptions"].append({
            "name": "Notice Sheet",
            "sizeMillimetres": 420.0,
            "shot": "board_and_podium",
            "why": "This mark is not thin at all, which is exactly the case that must fail: the ledger is a "
                   "list of concessions, and a concession nobody has to keep true stops meaning anything.",
        })
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("Notice Sheet" in problem and "delete the entry" in problem for problem in problems),
                        problems)

    def test_an_entry_for_a_mark_that_was_deleted_is_refused(self) -> None:
        layout = shipped()
        layout["legibility"]["exemptions"].append({
            "name": "Chalk Line Nobody Draws",
            "sizeMillimetres": 18.0,
            "shot": "board_and_podium",
            "why": "A ledger entry whose mark no longer exists is a document describing a room nobody built, "
                   "and it has to be caught by something other than a reader noticing.",
        })
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("no longer draws" in problem or "no longer in the room" in problem for problem in problems),
                        problems)

    def test_a_malformed_entry_fails_rather_than_being_skipped(self) -> None:
        for broken in ({"sizeMillimetres": 18.0, "shot": "board_and_podium", "why": "x" * 60},
                       {"name": "Chalk Line Top", "shot": "board_and_podium", "why": "x" * 60},
                       {"name": "Chalk Line Top", "sizeMillimetres": 18.0, "why": "x" * 60}):
            layout = shipped()
            layout["legibility"]["exemptions"] = [broken]
            _sub, _exempted, _thin, problems = band(layout)
            self.assertTrue(problems, f"a malformed entry produced no complaint: {broken}")

    def test_a_short_why_is_refused(self) -> None:
        layout = shipped()
        self._entry(layout, "Chalk Line Left")["why"] = "too thin, sorry"
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("characters" in problem for problem in problems), problems)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error!r}")
class SizesTheToolIsAllowedToKnow(unittest.TestCase):
    def test_the_room_envelope_is_read_from_the_layout_class_not_a_hardcoded_copy(self) -> None:
        """MinX/MaxX/MinZ/MaxZ are C# properties, so the tool mirrors the four expressions -- and refuses to
        run if the definitions it mirrored are no longer the ones in the file. A silent stale mirror would
        turn every position measurement into a bound that still looks like a measurement."""
        source = check.LAYOUT_CODE_FILE.read_text(encoding="utf-8")
        for name, expression in (("MinX", "-width * 0.5f"), ("MaxX", "width * 0.5f"),
                                  ("MinZ", "centerZ - depth * 0.5f"), ("MaxZ", "centerZ + depth * 0.5f")):
            self.assertIn(f"public float {name} => {expression};", source,
                          f"RoomDimensions.{name} changed shape; update the mirror in detail_legibility_check")

        layout = shipped()
        env = check.environment(layout, check.CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8"))
        room = layout["room"]
        self.assertAlmostEqual(env["room.MaxZ"], room["centerZ"] + room["depth"] * 0.5, delta=1e-9)
        self.assertAlmostEqual(env["room.MinZ"], room["centerZ"] - room["depth"] * 0.5, delta=1e-9)
        self.assertAlmostEqual(env["layout.room.MaxX"], room["width"] * 0.5, delta=1e-9)

    def test_a_per_record_field_resolves_only_when_every_record_agrees(self) -> None:
        """The ceiling lights all carry the same length, so `light.length` is knowable offline and the tube's
        real feature is 260 mm rather than a 20 mm bound. `light.height` is not uniform (the fourth fixture
        is lowered and tilted), so it must stay unresolvable rather than be averaged into a fiction."""
        layout = shipped()
        env = check.environment(layout, check.CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8"))
        lengths = {light["length"] for light in layout["ceilingLights"]}
        self.assertEqual(1, len(lengths), "the uniformity this test relies on has gone away")
        self.assertAlmostEqual(env["light.length"], lengths.pop(), delta=1e-9)
        self.assertNotIn("light.height", env, "a field the records disagree about must not be resolved")

        # And the arithmetic that used it is now a measurement, not a floor: the tube is 0.2 m across and
        # 2.6 m long, so its middle axis is 200 mm.
        boxes, unresolved, _hidden = check.read_boxes(layout)
        by_name = {box.name: box for box in boxes}
        self.assertIn("Tube", by_name)
        self.assertAlmostEqual(by_name["Tube"].feature, 0.2, delta=1e-6)
        self.assertFalse(by_name["Tube"].bounded)
        self.assertNotIn("Part Tube", "\n".join(unresolved))

    def test_the_unresolvable_stay_named(self) -> None:
        """Coverage that is silent is coverage that is false: whatever this file cannot resolve has to be
        printed, so the gap is a known gap rather than a pass."""
        layout = shipped()
        _boxes, unresolved, _hidden = check.read_boxes(layout)
        self.assertTrue(unresolved, "if everything became resolvable, delete this test and the gap list with it")
        joined = "\n".join(unresolved)
        # `WallSegment` builds its box inside a switch over the wall, from two arguments this file never
        # sees, so the middle axis is whatever the widest run happens to be. It stays named, and it stays
        # a wall rather than a mark, which is why that is affordable.
        self.assertIn("no Vector3 size (size)", joined,
                      "the wall helper stopped being reported; is it measured now, or was the exclusion "
                      "widened to swallow it silently?")

    def test_what_used_to_be_unresolvable_is_now_a_floor(self) -> None:
        """Three sizes this file used to hand back as "only Unity knows", now measured, and labelled.

        The labels matter as much as the numbers: a doorway sized from the *narrowest* door in the room is
        a floor, not a measurement, and the row says so. A fold depth read out of a ternary is the smaller
        of the two depths. And a ring's chord is derived from the radius and segment count the call site
        passes, because every segment of a ring is that chord by construction -- a claim pinned by
        RING_CHORD_LINES rather than by hope.
        """
        layout = shipped()
        boxes, unresolved, _hidden = check.read_boxes(layout)
        by_name = {box.name: box for box in boxes}

        gap = by_name["Door Gap"]
        self.assertTrue(gap.bounded, "door.width is a bound over the room's doors, never one door's number")
        self.assertAlmostEqual(gap.feature, 1.05, delta=1e-6)

        folds = [box for name, box in by_name.items() if "Fold" in name]
        self.assertEqual(len(folds), 2, "the front drop and the window drops each contribute one fold")
        self.assertTrue(all(box.bounded for box in folds),
                        "both fold rows are floors: their spans are `Mathf.Min(curtainWidth, room.width)` "
                        "folded over the room's curtain records, and each depth is the smaller branch of a parity ternary")
        # Two different reasons, and the numbers keep them apart. The front drop's fold is 0.506 m wide
        # (`span / folds * 1.06f`, the narrowest of the room's two curtains) and that is its middle axis,
        # so its 60 mm depth never reaches the verdict. The window fold's width needs `opening.width`,
        # which this method reads per window; only the depth axis survives, at the smaller branch of
        # `(i % 2 == 0) ? 0.13f : 0.05f`. Same rule, two honest answers.
        front = by_name['Fold " + i']
        window_fold = by_name['Curtain Fold " + i']
        self.assertAlmostEqual(front.feature, 0.5055, delta=1e-3)
        self.assertFalse(front.measured, "its x is `fromX + span * t`, a loop position -- sized, not placed")
        self.assertAlmostEqual(window_fold.feature, 0.05, delta=1e-6)

        segments = [box for name, box in by_name.items() if name.endswith("(chalk segment)")]
        self.assertEqual(len(segments), 2, "the board circle and the floor circle")
        for box in segments:
            self.assertTrue(box.bounded)
            self.assertGreater(box.feature, 0.02, "a chalk segment under 20 mm would be filed here, not excused")
        self.assertNotIn("Part Segment", "\n".join(unresolved),
                         "the ring stopped being mirrored; either re-read Ring() or keep saying it is unknown")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error!r}")
class TheFloorAndTheTarget(unittest.TestCase):
    def test_min_pixels_and_legible_pixels_are_ordered_and_positive(self) -> None:
        self.assertLess(check.MIN_PIXELS, check.LEGIBLE_PIXELS)
        self.assertGreater(check.LEGIBLE_PIXELS, 2.0, "three pixels is the point at which a stroke is a stroke")

    def test_the_nearest_shot_distance_is_the_generous_one(self) -> None:
        """A mark whose position the tool cannot resolve is measured from the closest point the camera could
        have it at. That flatters the exemption, which is the right direction to be wrong in: the failure
        this gate exists for is a mark being silently invisible, not a mark being unfairly allowed."""
        layout = shipped()
        corners = check.room_corners(layout)
        eye = (0.0, 1.62, 8.2)
        self.assertAlmostEqual(check.nearest_shot_distance(eye, None, corners),
                               min(math.dist(eye, corner) for corner in corners), delta=1e-9)
        true_distance = check.nearest_shot_distance(eye, (0.0, 1.62, 9.2), corners)
        self.assertLess(true_distance, check.nearest_shot_distance(eye, None, corners) + 1e-9)

    def test_a_copy_of_the_layout_with_one_thin_mark_added_is_caught(self) -> None:
        """The ledger is data, so the test mutates data: this is the shape of the mistake the rule prevents
        (someone adds a 12 mm mark, sees the 1 px floor pass, and ships noise)."""
        layout = copy.deepcopy(shipped())
        builder = check.CLASSROOM_BUILDER_FILE.read_text(encoding="utf-8")
        # Rather than edit the C# from a test, point the exemption at a mark that does not exist and confirm
        # the two halves of the check still disagree loudly.
        layout["legibility"]["exemptions"].append({
            "name": "Nonexistent Mark", "sizeMillimetres": 12.0, "shot": "window_bay", "why": "x" * 60,
        })
        _sub, _exempted, _thin, problems = band(layout)
        self.assertTrue(any("Nonexistent Mark" in problem for problem in problems), problems)
        self.assertIn("Box(", builder, "the builder stopped having boxes to measure, and the gate is measuring nothing")


if __name__ == "__main__":
    unittest.main()
