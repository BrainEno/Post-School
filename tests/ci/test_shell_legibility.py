"""The shell's pixel gate: what it refuses, and the four ways a "pass" could be faked.

`tools/shell_legibility_check.py` is the first thing in this repo that asks how big the campus shell's
detail *is* to a reader -- the room's gate (`tests/ci/test_detail_legibility.py`,
`tests/ci/test_legibility_ledger.py`) has always done that for what is inside the classroom. So these tests
are not "does it run". They are:

  * the verdicts it prints today are the verdicts it means to print, and the counts add up;
  * every number it credits a mark with is bounded by something real -- the drawing's own cell, the shot's
    own frame, the model's own millimetres;
  * and a filing in `campus_shell.json > legibility` cannot be stale, cannot name a drawing that is never
    drawn, cannot excuse a mark a player can already read, and cannot hide a mark whose size the C# has since
    changed.

The last group is the one that matters. A gate with no tests is a print statement, and a ledger nobody
re-checks is where authored detail goes to be quietly invisible -- which is the failure the whole shell has
been walking into: nine of its fifteen families are things the player cannot currently see at all, and that
is only honest because the layout says so, per family, with a number the tool re-measures.

Run: python3 -m unittest tests.ci.test_shell_legibility -v
"""

from __future__ import annotations

import copy
import json
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

import shell_legibility_check as gate  # noqa: E402
import shell_model as model  # noqa: E402

HEIGHT = 1080
LAYOUT = model.load()


_CACHE: dict = {}


def measured(data: dict = None, use_occlusion: bool = True):
    """(families, audiences, problems) for a layout, with the gate's own ledger applied.

    The committed layout is scored once per process and reused: twenty-odd cases asking "what does the gate say
    today" should not each cost a full 213-mark x 10-audience sweep. A *mutated* layout is never cached,
    because the mutations are the point of half these tests and a stale verdict would hide them -- which is
    also why the cache key is the object's identity and not its contents.
    """
    data = LAYOUT if data is None else data
    key = (id(data), use_occlusion)
    if data is not LAYOUT:
        key = None
    if key is not None and key in _CACHE:
        return _CACHE[key]
    families, audiences = gate.measure(data, HEIGHT, use_occlusion=use_occlusion)
    result = (families, audiences, gate.ledger(data, families, audiences, audit=use_occlusion))
    if key is not None:
        _CACHE[key] = result
    return result


def by_name(families) -> dict:
    return {family.name: family for family in families}


def mutate(mutation):
    """A copy of the real layout with one thing changed, and the gate's answer to it."""
    data = copy.deepcopy(LAYOUT)
    mutation(data)
    return data


class TheVerdictToday(unittest.TestCase):
    """The pass line has to be worth reading, so the shape of the pass is pinned."""

    def test_the_shell_passes(self):
        _families, _audiences, problems = measured()
        self.assertEqual(problems, [], "; ".join(problems))

    def test_the_numbers_in_the_pass_line_add_up(self):
        """`PASS: 4 of 15 … 10 … 1` is arithmetic a reader should be able to trust. If the three buckets did
        not partition the families, the sentence would be decoration."""
        families, audiences, _ = measured()
        text = gate.report(families, audiences, [], LAYOUT, HEIGHT, [])
        tally = {status: 0 for status in ("clear", "sheetOnly", "unresolved")}
        for family in families:
            tally[family.status] += 1
        self.assertEqual(tally["clear"] + tally["sheetOnly"] + tally["unresolved"], len(families))
        self.assertEqual(len(families), 15)
        for status, count in tally.items():
            if count:
                self.assertIn(str(count), text, f"the report hides the {status} count")

    def test_the_exact_verdicts_are_known(self):
        """Read off the tool. Four families are big enough for a player's own camera; ten are paper only; the
        pavement ruling is neither, and is filed against the impossibility that says it is meant to vanish."""
        families, _audiences, _ = measured()
        by = by_name(families)
        self.assertEqual(sorted(name for name, f in by.items() if f.status == "clear"),
                         ["kerb", "parapet", "roof", "storey"])
        self.assertEqual([name for name, f in by.items() if f.status == "unresolved"], ["grid line"])
        self.assertEqual(sorted(set(by) - set(["kerb", "parapet", "roof", "storey", "grid line"])),
                         sorted(name for name, f in by.items() if f.status == "sheetOnly"))

    def test_the_grid_is_the_only_filing_and_cites_the_right_impossibility(self):
        filed = LAYOUT["legibility"]["notForResolution"]
        self.assertEqual([entry["family"] for entry in filed], ["grid line"])
        self.assertEqual(filed[0]["evidence"], "grid_without_ground")
        self.assertEqual(filed[0]["mm"], 60)

    def test_a_family_the_player_can_read_is_never_registered(self):
        """The direction that keeps the ledger honest over time: when someone thickens a mark, its entry has to
        go, or the next thin mark inherits an excuse it did not earn."""
        for entry in LAYOUT["legibility"]["exemptions"]:
            self.assertNotEqual(entry["family"], "storey")
            self.assertNotEqual(entry["family"], "kerb")

    def test_every_registered_family_is_registered_against_a_drawing_that_resolves_it(self):
        families, _audiences, _ = measured()
        by = by_name(families)
        for entry in LAYOUT["legibility"]["exemptions"]:
            family = by[entry["family"]]
            self.assertEqual(family.status, "sheetOnly", entry["family"])
            self.assertEqual(entry["audience"], "plan", f"{entry['family']} is only ever resolved by the plan")
            self.assertGreater(family.paper[1], gate.LEGIBLE_PIXELS)
            self.assertEqual(family.game[1], 0.0, f"{entry['family']} is claimed as paper-only but a player "
                                                  "camera resolves it: the exemption should not be needed")


class AudiencesAreBounded(unittest.TestCase):
    """A pixel budget that is not the reader's real budget is the loophole this gate exists to close."""

    def setUp(self):
        self.marks = model.marks(LAYOUT)
        self.audiences = gate.sheet_audiences(LAYOUT, self.marks)

    def test_the_plan_measures_at_the_scale_the_drawing_declares(self):
        plan = LAYOUT["legibility"]["sheet"]["plan"]
        left, bottom, width, height = plan["axes"]
        per_x = width * plan["figureWidthIn"] * plan["dpi"] / (plan["limitX"][1] - plan["limitX"][0])
        per_y = height * plan["figureHeightIn"] * plan["dpi"] / (plan["limitY"][1] - plan["limitY"][0])
        audience = next(a for a in self.audiences if a.name == "plan")
        self.assertAlmostEqual(audience.px_across, min(per_x, per_y), places=6)
        # And the smaller ratio is the vertical one, which is what `set_aspect('equal')` really means here.
        self.assertLess(per_y, per_x)

    def test_an_undrawn_viewpoint_may_not_vouch_for_anything(self):
        """`north_gate` is authored in `viewpoints`, and the sheet does not render it. A viewpoint nobody draws
        is not an audience, so it cannot appear in the list -- and cannot be named by a filing either."""
        names = {a.name for a in self.audiences}
        self.assertNotIn("view:north_gate", names)
        # `north_gate` is a perspective viewpoint that the sheet never renders, and `plan` is not a viewpoint
        # at all -- it is the sheet's other figure, which is why it arrives as its own audience below.
        self.assertEqual(names - {"plan"}, {f"view:{i}" for i in LAYOUT["legibility"]["sheet"]["views"]["drawn"]})

    def test_the_orthographic_plan_viewpoint_is_not_double_counted(self):
        """`viewpoints` carries a `plan` entry with kind `orthographic`; the plan audience comes from the
        sheet block, so the same drawing must not arrive twice under two names."""
        self.assertEqual(sum(1 for a in self.audiences if a.kind == "plan"), 1)
        self.assertNotIn("view:plan", {a.name for a in self.audiences})

    def test_a_drawn_viewpoint_that_does_not_exist_is_a_hard_error(self):
        data = mutate(lambda d: d["legibility"]["sheet"]["views"]["drawn"].append("aerial_shot"))
        with self.assertRaises(SystemExit) as raised:
            gate.sheet_audiences(data, model.marks(data))
        self.assertIn("does", str(raised.exception))

    def test_the_crop_the_gate_applies_is_the_crop_the_drawing_applies(self):
        """The drawing crops each view to its content; the gate mirrors the two lines that decide it, and the
        pin is checked before anything is measured. This is the one place a number is copied rather than
        shared, so it is the one place a silent change is possible."""
        self.assertEqual(gate.check_crop_pins(), [])
        text = gate.PROOF_FILE.read_text(encoding="utf-8")
        self.assertIn(gate.CROP_PINS[0], text)
        self.assertIn(gate.CROP_PINS[1], text)
        # A view whose content needs more room than NDC +-1 is cropped wider than 1.0, which is the whole
        # reason the crop matters: without it, a metre on paper is a metre the reader never gets.
        self.assertTrue(any(a.half > 1.0 for a in self.audiences),
                        "no drawn view is cropped, so the crop code is measuring nothing")

    def test_crop_credit_is_a_discount_and_not_a_multiplier(self):
        views = LAYOUT["legibility"]["sheet"]["views"]
        self.assertLessEqual(views["cropCredit"], 1.0)
        self.assertGreater(views["cropCredit"], 0.0)
        cell_w, cell_h = gate.cell_pixels(views)
        for audience in self.audiences:
            if audience.kind == "view":
                self.assertAlmostEqual(audience.px_across, min(cell_w, cell_h) * views["cropCredit"], places=6)

    def test_a_fixed_shot_only_pays_for_what_it_frames(self):
        """The hole this closes: `curtain_drop` is authored just outside the classroom's back wall, so the
        pavement at its feet is 3 m away and enormous -- and the shot is looking the other way. A shot has to
        contain the mark, which is why `grid line` scores nothing in the player's cameras."""
        families, _audiences, _ = measured()
        by = by_name(families)
        self.assertEqual(by["grid line"].game[1], 0.0,
                         "a mark beside a camera was credited by that camera")
        classroom = json.loads(gate.ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
        eye, fov, anchor = gate.room.shot_cameras(classroom)["curtain_drop"]
        audience = gate._perspective("shot:curtain_drop", "shot", eye, anchor, fov, float(HEIGHT))
        # 6 m down the aim and 12 m to the side: in front of the camera, nowhere near its picture.
        side = audience.right
        point = tuple(eye[i] + audience.forward[i] * 6.0 + side[i] * 12.0 for i in range(3))
        depth = sum((point[i] - eye[i]) * audience.forward[i] for i in range(3))
        self.assertGreater(depth, audience.near, "the test point ended up behind the camera instead")
        shown, _distance, why = gate.clear_line(audience, point, [])
        self.assertFalse(shown)
        self.assertIn("frame", why)

    def test_the_play_camera_is_not_frustum_tested(self):
        """`FollowCamera` turns with the player, so the room's gate measures marks in every direction and so
        does this one. The walls are what gets tested, because the walls do not turn."""
        play = gate.play_audience(HEIGHT)
        self.assertEqual(play.kind, "play")
        self.assertTrue(play.crops is False)
        self.assertEqual(play.far, float("inf"))
        behind = (play.eye[0], play.eye[1], play.eye[2] - 30.0)
        shown, _distance, _why = gate.clear_line(play, behind, [])
        self.assertTrue(shown, "the play camera rejected a point behind it, which is a camera the player can "
                               "turn around")


class OcclusionIsHonest(unittest.TestCase):
    """Being hidden and being small are different problems; a gate that confuses them gets ignored."""

    def setUp(self):
        self.marks = model.marks(LAYOUT)
        self.blockers = gate.occluders(self.marks, gate.room_openings())

    def test_the_classroom_itself_blocks_the_view(self):
        """The follow camera hovers outside the room, so the room is a mass like any other. Without it, half
        of the shell's "clear" verdicts would be marks the player walks behind."""
        names = [occ.name for occ in self.blockers]
        self.assertIn("classroom", names)
        self.assertEqual(names[-1], "classroom", "the room has to be the last occluder: `measure` relies on it")

    def test_a_storeys_own_windows_are_holes_in_it(self):
        with_holes = [occ for occ in self.blockers if occ.punches]
        self.assertTrue(with_holes, "no mass has a window band through it, so the fins could never be seen")
        punched = {occ.name for occ in with_holes}
        storeys = {m.name for m in self.marks if m.family == "storey"}
        self.assertTrue(punched <= storeys,
                        f"a non-storey has window holes punched in it: {sorted(punched - storeys)}")
        # And the count: bands are authored on two faces of two arms, so plenty of storeys have holes, but a
        # storey with no band on its face must have none punched -- otherwise the wall is swiss cheese.
        bare = [occ.name for occ in self.blockers if occ.name in storeys and not occ.punches]
        self.assertTrue(bare, "every storey gained holes, which the layout does not author")
        # A band may only hole the mass it is fixed to. The porch piers share the gate block's footprint with
        # the spine's bands, so a punch matched on geometry alone put a window through a pier -- the kind of
        # hole that would flatter every mark behind it.
        for occ in self.blockers:
            for punch in occ.punches:
                self.assertEqual(punch.name.split(" ", 1)[0], occ.name.split(" ", 1)[0],
                                 f"{occ.name} is holed by {punch.name}, a band on another block")

    def test_the_rooms_openings_are_read_from_the_rooms_file(self):
        classroom = json.loads(gate.ROOM_LAYOUT_FILE.read_text(encoding="utf-8"))
        openings = gate.room_openings()
        self.assertEqual(len(openings), len(classroom.get("windows", [])) + len(classroom.get("doors", [])))
        names = {o.name for o in openings}
        self.assertIn("door_front_exit", names)
        self.assertIn("door_back_staff", names)
        for opening in openings:
            self.assertGreater(opening.to_along, opening.from_along, f"{opening.name} has no width")
            self.assertGreater(opening.top, opening.bottom, f"{opening.name} has no height")

    def test_a_mark_on_a_wall_is_not_behind_it(self):
        """The reveals are bolted to the storey faces. Counting the wall they hang on as an occluder would
        report every reveal as hidden and turn the whole gate into a list of walls."""
        families, _audiences, _ = measured()
        reveal = by_name(families)["reveal"]
        self.assertTrue(reveal.seen_anywhere)
        self.assertEqual(reveal.status, "sheetOnly", "the window reveals sit behind the mullions from the play camera")

    def test_the_slack_is_wider_than_anything_that_stands_proud(self):
        windows = LAYOUT["windows"]
        self.assertGreater(gate.SURFACE_SLACK_METRES, windows["reveal"] * 0.5)
        # The glass sits *inside* the reveal, so it is the reveal that decides how far out a mark stands.
        self.assertGreaterEqual(windows["glassDepth"], windows["reveal"])

    def test_a_point_inside_a_mass_is_not_its_own_occluder(self):
        """The follow camera hovers at y 6 m, which puts it *inside* the storey above the classroom. Saying
        "the play camera sits inside this volume" is the honest message; saying the mark is hidden behind the
        volume it is standing in would send someone to the wrong file."""
        play = gate.play_audience(HEIGHT)
        storey = next(occ for occ in self.blockers if occ.box.holds(play.eye, 0.0))
        shown, _distance, why = gate.clear_line(play, (storey.box.x0 + 0.5, storey.box.y0 + 0.5,
                                                        storey.box.z0 + 0.5), [storey])
        self.assertFalse(shown)
        self.assertIn("sits inside", why)
        # and a mark embedded in a mass is *not* hidden by it, or every floor slab would hide its own top
        above = (storey.box.x0 + 0.5, storey.box.y1 + 0.01, storey.box.z0 + 0.5)
        shown, _distance, _why = gate.clear_line(play, above, [storey])
        self.assertTrue(shown or "sits inside" not in _why)


class FilingsAreRechecked(unittest.TestCase):
    """Every failure mode the ledger could grow, as a test. These are the tests that make `exemptions` mean
    something: without them a filing is a comment, and a comment is how a stale excuse survives a rewrite."""

    def problems_for(self, mutation):
        data = mutate(mutation)
        _families, _audiences, problems = measured(data)
        return problems

    def test_an_unregistered_paper_only_family_fails(self):
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].pop(0))
        self.assertTrue(any("canopy" in p and "nothing registered" in p for p in problems), problems)

    def test_a_filing_for_a_family_the_shell_does_not_build_fails(self):
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].append(
            {"family": "banquettes", "mm": 900, "audience": "plan", "why": "x" * 60}))
        self.assertTrue(any("banquettes" in p and "does not build" in p for p in problems), problems)

    def test_a_stale_millimetre_count_fails(self):
        """The exact drift the room's ledger had: the mark's size changed in the C#, the entry stayed. A
        filing that no longer matches the model is a receipt for something nobody bought."""
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].__setitem__(
            0, dict(d["legibility"]["exemptions"][0], mm=4900)))
        self.assertTrue(any("canopy" in p and "the model measures" in p for p in problems), problems)
        # And a *tolerable* difference still passes, or this would be a pin on a float rather than a check.
        close = self.problems_for(lambda d: d["legibility"]["exemptions"].__setitem__(
            0, dict(d["legibility"]["exemptions"][0], mm=5300.4)))
        self.assertFalse(any("canopy" in p and "model measures" in p for p in close), close)

    def test_a_filing_must_name_a_drawing_that_is_on_the_sheet(self):
        for audience in ("view:north_gate", "play", "shot:window_bay", "plan:detail"):
            problems = self.problems_for(lambda d, a=audience: d["legibility"]["exemptions"].__setitem__(
                0, dict(d["legibility"]["exemptions"][0], audience=a)))
            self.assertTrue(any("canopy" in p and "drawn audience" in p for p in problems),
                            f"{audience} was accepted as a paper audience")

    def test_a_filing_must_name_a_drawing_where_the_mark_actually_reads(self):
        """`view:oblique` is on the sheet, but the canopy is out of its frame. An audience that does not
        resolve the mark is not an audience that pays for it."""
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].__setitem__(
            0, dict(d["legibility"]["exemptions"][0], audience="view:oblique")))
        self.assertTrue(any("canopy" in p and "gives it" in p for p in problems), problems)

    def test_a_one_word_reason_fails(self):
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].__setitem__(
            0, dict(d["legibility"]["exemptions"][0], why="thin")))
        self.assertTrue(any("canopy" in p and "characters" in p for p in problems), problems)
        self.assertEqual(gate.SHORT_WHY, 40, "the reason floor is quoted in docs and in the layout's note")

    def test_a_family_may_not_be_registered_twice_or_in_both_channels(self):
        twice = self.problems_for(lambda d: d["legibility"]["exemptions"].append(
            dict(d["legibility"]["exemptions"][0])))
        self.assertTrue(any("registered twice" in p for p in twice), twice)
        both = self.problems_for(lambda d: d["legibility"]["notForResolution"].append(
            {"family": "canopy", "mm": 5300, "evidence": "lifted_slab", "why": "y" * 60}))
        self.assertTrue(any("both the exemption ledger" in p for p in both), both)

    def test_a_clear_family_may_not_be_filed_as_thin(self):
        """Thickening a mark has to delete its entry. Here `storey` -- already 305 px at a shot -- claims to be
        paper-only, and the gate refuses the excuse."""
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].append(
            {"family": "storey", "mm": 3880, "audience": "plan", "why": "z" * 60}))
        self.assertTrue(any("storey" in p and "delete the entry" in p for p in problems), problems)

    def test_thickening_a_registered_mark_invalidates_its_filing(self):
        """The forward-going case: give the fins 4.2 m of depth and `fins_along` resolves them in play, so the
        entry that says "the player never sees the fins" has to fail."""
        def deepen(d):
            for louvre in d["louvres"]:
                louvre["thickness"] = 4.2

        data = mutate(deepen)
        families, audiences = gate.measure(data, HEIGHT)
        fin = by_name(families)["fin"]
        self.assertEqual(round(fin.feature * 1000), 4200,
                         "the model did not notice the fins changed size, so nothing here is measuring the layout")
        problems = gate.ledger(data, families, audiences)
        self.assertTrue(any("fin" in p and "the model measures" in p for p in problems),
                        f"the filing kept its 1600 mm after the model grew the fins to 4200 mm: {problems}")

    def test_a_filing_may_not_cite_an_impossibility_about_something_else(self):
        wrong = self.problems_for(lambda d: d["legibility"]["notForResolution"].__setitem__(
            0, dict(d["legibility"]["notForResolution"][0], evidence="corridor_to_nowhere")))
        self.assertTrue(any("only disappear behind" in p for p in wrong), wrong)
        invented = self.problems_for(lambda d: d["legibility"]["notForResolution"].__setitem__(
            0, dict(d["legibility"]["notForResolution"][0], evidence="fog")))
        self.assertTrue(any("not one of the impossibilities" in p for p in invented), invented)

    def test_a_not_for_resolution_entry_may_not_name_an_audience(self):
        """Naming an audience is the *other* channel's business, and the difference is the whole argument: one
        says "a drawing pays for it", the other says "nothing is meant to". A filing that hedges fails."""
        problems = self.problems_for(lambda d: d["legibility"]["notForResolution"].__setitem__(
            0, dict(d["legibility"]["notForResolution"][0], audience="plan")))
        self.assertTrue(any("may not name one" in p for p in problems), problems)

    def test_a_thick_mark_may_not_hide_behind_the_unresolvable_channel(self):
        problems = self.problems_for(lambda d: d["legibility"]["notForResolution"].append(
            {"family": "storey", "mm": 3880, "evidence": "fenestration_misaligned", "why": "w" * 60}))
        self.assertTrue(any("storey" in p and "filed as drawn to be unresolvable" in p for p in problems),
                        problems)

    def test_thickening_the_grid_would_have_to_delete_its_filing(self):
        """The direction that matters most for the one family with no pixels: make the ruling half a metre
        wide and it *is* a mark, so "nobody is meant to resolve this" stops being true and the gate says so."""
        def thicken(d):
            d["ground"]["gridThickness"] = 0.5

        data = mutate(thicken)
        families, audiences, _ = measured(data)
        grid = by_name(families)["grid line"]
        self.assertNotEqual(grid.status, "unresolved", grid.paper)
        problems = gate.ledger(data, families, audiences)
        self.assertTrue(any("grid line" in p and "delete this entry" in p for p in problems), problems)

    def test_a_filing_cannot_survive_a_family_going_missing(self):
        """If the model stops emitting a family, its entry becomes an orphan -- and the drawing loses the mark
        with it, which is why this is checked against the model rather than against the file."""
        problems = self.problems_for(lambda d: d["legibility"]["exemptions"].append(
            {"family": "roof caps", "mm": 3000, "audience": "plan", "why": "v" * 60}))
        self.assertTrue(any("roof caps" in p and "does not build" in p for p in problems), problems)


class WhatIsMeasured(unittest.TestCase):
    """Including the one thing that is deliberately not, so the blindness is on the record."""

    def test_the_axis_judged_is_the_middle_axis_for_the_reason_the_room_gives(self):
        families, _audiences, _ = measured()
        roof = by_name(families)["roof"].marks[0]
        self.assertAlmostEqual(roof.feature, sorted(roof.size)[1], places=9)
        self.assertLess(min(roof.size), roof.feature,
                        "a roof cap's thickness is smaller than the number judged -- by design")
        self.assertAlmostEqual(by_name(families)["roof"].feature * 1000, 3000, places=0)

    def test_a_family_is_one_formula_so_it_is_judged_as_a_unit(self):
        """Eight kerbs are one decision in the C# repeated by a loop. Judging them individually would let the
        ledger excuse seven and keep one, which is not how the geometry is built."""
        families, _audiences, _ = measured()
        kerb = by_name(families)["kerb"]
        self.assertEqual(len(kerb.marks), 8)
        self.assertEqual(kerb.feature, min(mark.feature for mark in kerb.marks))
        self.assertEqual(len({round(mark.feature, 6) for mark in kerb.marks}), 1,
                         "eight kerbs of eight different sizes: this is not one formula in a loop, so one "
                         "ledger entry per family would be the wrong granularity")
        # A family whose marks *do* differ is judged by its thinnest, which is the conservative direction:
        # the fins are 2.35 m deep on one wall and 1.6 m on the other, and the gate asks about the 1.6 m.
        fin = by_name(families)["fin"]
        sizes = {round(mark.feature, 6) for mark in fin.marks}
        self.assertGreater(len(sizes), 1, sorted(sizes))
        self.assertAlmostEqual(fin.feature, min(sizes), places=6)

    def test_the_model_and_the_drawing_paint_the_same_marks(self):
        """The gate measures what the sheet draws. If the drawing ever grows its own geometry again, the two
        diverge and this fails -- the shared reader is the only reason the sentence means anything."""
        try:
            import campus_shell_proof as proof
        except ModuleNotFoundError as missing:  # the drawing needs numpy
            self.skipTest(f"the drawing needs {missing.name}")
        painted = proof.scene_boxes(LAYOUT)
        every = model.marks(LAYOUT)
        omitted = {"grid line", "mat", "object"}
        self.assertEqual(len(painted), len([m for m in every if m.family not in omitted]))
        self.assertEqual({m.name for m in painted},
                         {m.name for m in every if m.family not in omitted})
        for mark in painted:
            self.assertIsInstance(mark, model.Mark)

    def test_the_coverage_check_reads_both_directions(self):
        """Every name the C# authors is a mark the model emits, and every family the model emits is authored by
        a name it can find. The second direction is what stops the model inventing geometry to be proud of."""
        authored, orphans = gate.coverage(LAYOUT)
        self.assertEqual(orphans, [])
        self.assertGreaterEqual(authored, 20)
        names = [m.name for m in model.marks(LAYOUT)]
        self.assertTrue(any("kerb south" in name for name in names), names[:5])
        self.assertTrue(any("canopy fascia" in name for name in names), names[:5])

    def test_a_part_the_model_does_not_build_is_reported(self):
        """A new C# part nobody taught the model about disappears from the sheet *and* from the gate, which is
        the one failure this shared file could otherwise hide. Hypothetical source goes in through the
        `sources` argument, so the real files are never rewritten to prove a point."""
        builder = gate.BUILDER_FILE.read_text(encoding="utf-8")
        renamed = builder.replace('Box("gate pier west"', 'Box("gate pier wester"')
        self.assertNotEqual(renamed, builder, "CampusShellBuilder.cs no longer names the west pier")
        _count, orphans = gate.coverage(LAYOUT, sources=(renamed, gate.MASSING_FILE.read_text(encoding="utf-8")))
        self.assertIn("gate pier wester", orphans,
                      "a C# part the model does not build was accepted, so the sheet would silently lose it")
        # The other half of the same check: a family with no authored name at all is reported too, so the
        # model cannot quietly grow a mark nobody asked for.
        _count, clean = gate.coverage(LAYOUT)
        self.assertEqual(clean, [])


class OutputIsUsable(unittest.TestCase):
    """What the CI job and the docs print. A table nobody can read is a gate nobody keeps."""

    def setUp(self):
        self.families, self.audiences, self.problems = measured()

    def test_the_report_names_every_family_and_every_audience(self):
        text = gate.report(self.families, self.audiences, self.problems, LAYOUT, HEIGHT, ["note one"])
        for family in self.families:
            self.assertIn(family.name, text)
        for audience in self.audiences:
            self.assertIn(audience.name.replace("view:", "v:").replace("shot:", "s:"), text)
        self.assertIn("PASS", text)
        self.assertIn("note one", text)
        self.assertEqual(len([line for line in text.splitlines() if line.startswith("  ")
                             and "px" in line]), len(self.families))

    def test_the_problems_are_printed_as_problems(self):
        text = gate.report(self.families, self.audiences, ["one broken thing", "another"], LAYOUT, HEIGHT, [])
        self.assertIn("2 problem(s):", text)
        self.assertIn("- one broken thing", text)
        self.assertNotIn("PASS", text)

    def test_the_markdown_table_has_a_row_per_family(self):
        rows = gate.markdown(LAYOUT, self.families, self.audiences).splitlines()
        self.assertEqual(len(rows), len(self.families) + 2)
        self.assertTrue(rows[0].startswith("| 家族"))
        self.assertTrue(all(row.startswith("|") for row in rows))
        for status in ("跟随机位", "只在纸上", "哪儿都不到"):
            self.assertIn(status, "\n".join(rows))

    def test_the_json_payload_carries_the_channels_separately(self):
        """`--json` is what the plan document quotes from, and it has to keep "hidden" and "small" apart: one
        number for each family per audience, plus the reason nothing saw it."""
        payload = {f.name: f for f in self.families}
        for name, family in payload.items():
            self.assertEqual(set(family.scores), {a.name for a in self.audiences})
            self.assertEqual(len(family.scores["play"]), len(family.marks),
                             f"{name}: a mark without a play score is a mark that was never measured")
        hidden = [f for f in self.families if not f.seen_anywhere]
        for family in hidden:
            self.assertTrue(family.hidden_by, f"{family.name} is unseen and says nothing about why")

    def test_no_occlusion_is_a_diagnostic_and_not_a_second_standard(self):
        """Walls off must never make a mark *smaller*, and must not re-audit the ledger: the filings describe
        the built scene, not the hypothetical one."""
        plain_families, _ = gate.measure(LAYOUT, HEIGHT, use_occlusion=False)
        occluded_families, _ = gate.measure(LAYOUT, HEIGHT, use_occlusion=True)
        for family, occluded in zip(sorted(plain_families, key=lambda f: f.name),
                                    sorted(occluded_families, key=lambda f: f.name)):
            self.assertEqual(family.name, occluded.name)
            self.assertGreaterEqual(family.game[1], occluded.game[1] - 1e-9,
                                    f"{family.name}: removing walls made it smaller")
        problems = gate.ledger(LAYOUT, plain_families, _, audit=False)
        self.assertEqual(problems, [], "the diagnostic mode failed the ledger it is not allowed to audit")
        strict = gate.ledger(LAYOUT, plain_families, gate.measure(LAYOUT, HEIGHT)[1])
        self.assertTrue(strict, "auditing the wall-free numbers found nothing to delete: the exemption "
                                "checks are not comparing anything")


class TheGateRunsAsCIRunsIt(unittest.TestCase):
    def test_the_tool_exits_zero_on_the_committed_data(self):
        import subprocess
        done = subprocess.run([sys.executable, str(ROOT / "tools/shell_legibility_check.py"),
                               "--height", "1080"], capture_output=True, text=True, encoding="utf-8", cwd=ROOT)
        self.assertEqual(done.returncode, 0, done.stdout + done.stderr)
        self.assertIn("PASS", done.stdout)

    def test_a_smaller_render_target_is_not_the_same_conversation(self):
        """3 px at 1080 is a different promise from 3 px at 420. The gate takes the height as a flag, and the
        verdicts are allowed to differ -- this pins that they do, so nobody reads the 1080 pass as general."""
        small, _ = gate.measure(LAYOUT, 420)
        large, _ = gate.measure(LAYOUT, HEIGHT)
        self.assertLess(by_name(small)["storey"].game[1], by_name(large)["storey"].game[1])


if __name__ == "__main__":
    unittest.main()
