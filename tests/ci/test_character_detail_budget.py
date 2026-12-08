"""Pins tools/character_detail_budget.py -- the character half of the detail budget.

Stage 3's atlas is only finished once somebody has asked what a block of it is worth on screen: a 512²
page cut into 64 cells can hand a sleeve a treatment that measures 0.4 px, and every geometry check in
this repository passes on that mesh. These tests hold the four rules that catch it, and they hold the
gate's own ability to fail -- a budget table nobody has seen refuse anything is decoration.

The rules are exercised in-process (so a mutated row can be handed to the checker directly) and the tool
is also run end to end, because its real input is four files in the repo and that pairing rots on its own.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import copy
import subprocess
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

import character_detail_budget as budget  # noqa: E402
import texture_forge as forge  # noqa: E402

TOOL = ROOT / "tools" / "character_detail_budget.py"


def run(*extra: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run([sys.executable, str(TOOL), *extra], capture_output=True, text=True, encoding="utf-8",
                          check=False)


def real_rows() -> tuple[list[dict], list[dict], dict]:
    """The shipped table, measured -- the fixture every mutation below starts from."""
    import json

    layout = json.loads(budget.LAYOUT_FILE.read_text(encoding="utf-8"))
    atlas = forge.atlas_regions(budget.ATLAS_FILE)
    regions = forge.character_regions()
    figures = budget.proportions()
    bones = budget.region_bones(budget.FACTORY_FILE.read_text(encoding="utf-8"))
    frames = budget.framings(layout, 1080.0, figures)
    return budget.measure(atlas, regions, figures, bones, frames), frames, regions


def row_of(rows: list[dict], name: str) -> dict:
    return next(row for row in rows if row["region"] == name)


class TheShippedTable(unittest.TestCase):
    """The gate's verdict on the atlas as it stands, and what that verdict is made of."""

    def test_the_repository_passes_its_own_budget(self):
        result = run("--height", "1080")
        if result.returncode != 0 and "No module named 'numpy'" in result.stderr:
            self.skipTest("numpy is not installed; texture_forge.py needs it to read the sheets")
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("PASS", result.stdout)

    def test_every_region_of_the_atlas_is_in_the_table(self):
        rows, _frames, _regions = real_rows()
        atlas = forge.atlas_regions(budget.ATLAS_FILE)
        self.assertEqual(sorted(row["region"] for row in rows),
                         sorted(region["name"] for region in atlas["regions"]),
                         "the budget table and the atlas are supposed to be the same nineteen blocks")

    def test_no_span_or_bone_set_is_claimed_that_the_source_cannot_show(self):
        """The report counts what it could not measure, and that count is a promise about the source.

        Ten authored-only spans and two unlocatable bone sets is what the factory and the rig currently
        support. Silence here would mean the parsing got weaker and nobody looked: a gate that quietly
        stops measuring things still prints PASS.
        """
        rows, _frames, _regions = real_rows()
        unmeasured = sorted(row["region"] for row in rows if not row["spanMeasured"])
        unlocated = sorted(row["region"] for row in rows if not row["bones"])
        self.assertEqual(len(unmeasured), 10, f"spans the rig can no longer measure: {unmeasured}")
        self.assertEqual(len(unlocated), 2, f"blocks the factory no longer locates: {unlocated}")

    def test_the_markdown_table_is_in_the_art_doc(self):
        """docs/CLASSROOM_ART.md 十二 has to carry every row, because that is the deliverable."""
        rows, _frames, _regions = real_rows()
        self.assertEqual(budget.check_doc(rows), [])
        printed = run("--markdown")
        self.assertEqual(printed.returncode, 0, printed.stdout + printed.stderr)
        self.assertEqual(printed.stdout.count("\n| `"), len(rows), "one markdown row per region")

    def test_the_portrait_is_the_closest_framing_and_the_head_blocks_know_it(self):
        rows, frames, _regions = real_rows()
        portrait = next(frame for frame in frames if frame["id"] == "dialoguePortrait")
        follow = next(frame for frame in frames if frame["id"] == "follow")
        self.assertLess(portrait["mmPerPixel"], follow["mmPerPixel"])
        head = row_of(rows, "Head")
        legs = row_of(rows, "Trousers")
        self.assertIn("dialoguePortrait", head["framings"])
        self.assertNotIn("dialoguePortrait", legs["framings"],
                        "a chin-up portrait does not frame trousers; if it starts to, the band table lied")

    def test_every_region_reaches_at_least_one_camera(self):
        rows, _frames, _regions = real_rows()
        for row in rows:
            self.assertTrue(row["perFrame"], f"{row['region']} is not framed by any camera in the layout")


class TheRulesBind(unittest.TestCase):
    """Each rule, on a mutation of the real table. A rule nobody has seen fire is not a rule."""

    def setUp(self) -> None:
        self.rows, self.frames, self.regions = real_rows()

    def test_ink_thinner_than_a_pixel_needs_a_debt_registered(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "HairStrands")
        row["featurePx"] = 2.4          # what a 2-texel stroke on a 200 mm block measures
        problems, _ = budget.check_budget(rows, [], self.frames)
        self.assertTrue(any("HairStrands" in problem and "legibility.characterRegions" in problem
                            for problem in problems), problems)

    def test_a_registered_thin_region_is_allowed_and_the_framing_is_verified(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "HairStrands")
        row["featurePx"] = 2.4
        entry = {"region": "HairStrands", "framing": "dialoguePortrait", "featureMm": row["featureMm"],
                 "blockTexels": row["blockTexels"],
                 "why": "the strand pass is a portrait treatment; the play camera reads the mass, not this"}
        self.assertEqual(budget.check_budget(rows, [entry], self.frames)[0], [])

    def test_an_entry_citing_a_camera_that_cannot_see_the_block_fails(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "Trousers")
        row["featurePx"] = 2.0
        entry = {"region": "Trousers", "framing": "dialoguePortrait", "featureMm": row["featureMm"],
                 "blockTexels": row["blockTexels"],
                 "why": "a portrait of a face is offered as the reason a trouser seam is worth drawing"}
        problems, _ = budget.check_budget(rows, [entry], self.frames)
        self.assertTrue(any("never contains the Legs band" in problem for problem in problems), problems)

    def test_an_entry_that_stops_being_needed_fails(self):
        rows = copy.deepcopy(self.rows)
        entry = {"region": "Head", "framing": "dialoguePortrait", "featureMm": 6.1,
                 "blockTexels": 508, "why": "kept after the ruling was coarsened, which is how a ledger "
                                            "starts lying about the art"}
        problems, _ = budget.check_budget(rows, [entry], self.frames)
        self.assertTrue(any("delete the entry" in problem for problem in problems), problems)

    def test_a_short_why_and_a_wrong_block_size_are_both_refused(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "Bun")
        row["featurePx"] = 1.5
        entry = {"region": "Bun", "framing": "dialoguePortrait", "featureMm": row["featureMm"],
                 "blockTexels": 12, "why": "too short"}
        problems, _ = budget.check_budget(rows, [entry], self.frames)
        self.assertEqual(len(problems), 2, problems)
        self.assertTrue(any("why is 9 characters" in problem for problem in problems), problems)
        self.assertTrue(any("-texel block" in problem for problem in problems), problems)

    def test_a_stretched_block_fails(self):
        rows = copy.deepcopy(self.rows)
        row_of(rows, "Head")["samplingTexelsPerPixel"] = 0.31
        problems, _ = budget.check_budget(rows, [], self.frames)
        self.assertTrue(any("Head" in problem and "stretched" in problem for problem in problems), problems)

    def test_a_treatment_coarser_than_the_part_it_wraps_fails(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "CollarTabs")
        row["featureMm"] = 90.0        # one stripe down a 70 mm tab
        problems, _ = budget.check_budget(rows, [], self.frames)
        self.assertTrue(any("one stripe, not a pattern" in problem for problem in problems), problems)

    def test_a_debt_for_a_block_that_does_not_exist_fails(self):
        problems, _ = budget.check_budget(self.rows, [{"region": "Pauldrons", "framing": "follow",
                                                       "featureMm": 1.0, "blockTexels": 60,
                                                       "why": "a region the atlas never declared, listed "
                                                              "anyway, which is what ledgers drift into"}],
                                         self.frames)
        self.assertTrue(any("not a region" in problem for problem in problems), problems)

    def test_a_span_that_drifted_away_from_the_rig_fails(self):
        rows = copy.deepcopy(self.rows)
        regions = copy.deepcopy(self.regions)
        regions["Sleeves"]["span"] = 0.19       # someone re-labelled the sleeve as a wrist
        problems = budget.check_spans(rows, regions)
        self.assertTrue(any("Sleeves" in problem and "the rig builds" in problem for problem in problems),
                        problems)

    def test_a_band_that_disagrees_with_the_weights_it_claims_fails(self):
        rows = copy.deepcopy(self.rows)
        row_of(rows, "Boots")["band"] = "Head"
        problems = budget.check_bands(rows)
        self.assertTrue(any("Boots" in problem and "files it under the Head band" in problem
                            for problem in problems), problems)

    def test_a_block_no_camera_frames_is_reported(self):
        rows = copy.deepcopy(self.rows)
        row = row_of(rows, "Skirt")
        row["perFrame"] = []
        problems, _ = budget.check_budget(rows, [], self.frames)
        self.assertTrue(any("authored blind" in problem for problem in problems), problems)


class TheGateRefusesAmbiguousInput(unittest.TestCase):
    """Missing or unreadable inputs are an error and never a verdict about the art."""

    def test_the_two_gates_divide_the_atlas_between_them(self):
        """Overlap is the forge's; the band is this gate's. Neither one looks away from the other.

        The pair matters more than either rule. A duplicated block and a mis-filed band are the same class
        of mistake -- a rect that says something the geometry does not -- and a reviewer who finds one of
        the two commands guarding rects has to know which question to ask.
        """
        import tempfile

        atlas = budget.ATLAS_FILE.read_text(encoding="utf-8")

        # (a) Hands given the head's rect: two regions claiming one set of cells. The budget gate is
        # indifferent to that, and should be -- it measures what a block is worth, not who else has it.
        overlap = atlas.replace(
            "new CharacterUvRegion(CharacterUvRegions.Hands, CharacterSurface.Skin, CharacterUvBand.Arms, "
            "6, 4, 2, 4)",
            "new CharacterUvRegion(CharacterUvRegions.Hands, CharacterSurface.Skin, CharacterUvBand.Arms, "
            "0, 0, 6, 8)")
        self.assertNotEqual(overlap, atlas, "the row this test moves has been rewritten; find it again")

        # (b) Head filed under the legs: the budget gate is the one that has to refuse it.
        band = atlas.replace(
            "new CharacterUvRegion(CharacterUvRegions.Head, CharacterSurface.Skin, CharacterUvBand.Head, "
            "0, 0, 6, 8)",
            "new CharacterUvRegion(CharacterUvRegions.Head, CharacterSurface.Skin, CharacterUvBand.Legs, "
            "0, 0, 6, 8)")
        self.assertNotEqual(band, atlas, "the Head row has been rewritten; find it again")

        with tempfile.TemporaryDirectory() as tmp:
            both = Path(tmp) / "atlas.cs"
            both.write_text(overlap, encoding="utf-8")
            audit = subprocess.run([sys.executable, str(ROOT / "tools" / "texture_forge.py"), "--audit"],
                                   capture_output=True, text=True, encoding="utf-8", check=False, cwd=ROOT)
            self.assertEqual(audit.returncode, 0, "the shipped atlas has to stay clean for any of this "
                                                   "to mean anything")
            moved = Path(tmp) / "moved.cs"
            moved.write_text(overlap, encoding="utf-8")
            budget_run = run("--atlas", str(moved))
            self.assertEqual(budget_run.returncode, 0, budget_run.stdout + budget_run.stderr)

            filed = Path(tmp) / "band.cs"
            filed.write_text(band, encoding="utf-8")
            refused = run("--atlas", str(filed))
            self.assertEqual(refused.returncode, 1, refused.stdout + refused.stderr)
            self.assertIn("files it under the Legs band", refused.stdout)

    def test_a_doc_that_dropped_a_row_is_refused(self):
        """The table in docs/CLASSROOM_ART.md 十二 is gated, so it cannot quietly lose a block."""
        import tempfile

        with tempfile.TemporaryDirectory() as tmp:
            doc = Path(tmp) / "CLASSROOM_ART.md"
            doc.write_text("## 十二、预算表\n\n只写了头一块：`Head`\n", encoding="utf-8")
            result = run("--doc", str(doc))
            self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
            self.assertIn("never mentions the `Trousers` block", result.stdout)

    def test_an_atlas_with_nothing_to_read_is_a_refusal_not_a_pass(self):
        import tempfile

        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "CharacterUvAtlas.cs"
            path.write_text("public static class CharacterUvAtlas { }\n", encoding="utf-8")
            result = run("--atlas", str(path))
            self.assertNotEqual(result.returncode, 0)
            text = result.stdout + result.stderr
            self.assertIn("no `private static readonly List<CharacterUvRegion> _regions` table", text)
            self.assertIn("never as a verdict about the art", text,
                          "an unreadable file has to say so in words that cannot be mistaken for a result")

    def test_a_layout_with_no_figure_positions_is_a_refusal(self):
        import json
        import tempfile

        layout = json.loads(budget.LAYOUT_FILE.read_text(encoding="utf-8"))
        layout["seating"] = {"columns": [], "rows": []}
        layout.pop("teacher", None)
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "classroom_layout.json"
            path.write_text(json.dumps(layout), encoding="utf-8")
            result = run("--layout", str(path))
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("no figure has a position", result.stdout + result.stderr)


class TheNumbersAreNotInvented(unittest.TestCase):
    """The table's inputs come from the files it reads, in the units those files use."""

    def test_band_heights_walk_the_rig_and_not_a_hard_coded_person(self):
        figures = budget.proportions()
        protagonist = budget.band_heights(figures["Protagonist"])
        classmate = budget.band_heights(figures["Classmate"])
        self.assertGreater(protagonist["Head"][1], classmate["Head"][1],
                           "the two figures have different heights and the bands have to show it")
        self.assertLess(protagonist["Legs"][1], protagonist["Hips"][1],
                        "legs have to sit under the hips or the framing test is meaningless")

    def test_feature_size_is_the_pitch_over_the_block_times_the_span(self):
        rows, _frames, regions = real_rows()
        atlas = forge.atlas_regions(budget.ATLAS_FILE)
        cell = atlas["sheetTexels"] / atlas["cells"]
        for row in rows:
            region = next(r for r in atlas["regions"] if r["name"] == row["region"])
            block = region["h"] * cell - 2 * atlas["bleed"]
            expected = regions[row["region"]]["pitch"] * (row["spanMetres"] * 1000.0 / block)
            self.assertAlmostEqual(row["featureMm"], expected, delta=0.02,
                                   msg=f"{row['region']}: the millimetres have to be derived, not typed")

    def test_the_ledger_lives_where_the_room_keeps_its_own(self):
        import json

        layout = json.loads(budget.LAYOUT_FILE.read_text(encoding="utf-8"))
        self.assertIn("exemptions", layout["legibility"], "the room's ledger and the character's have to "
                                                          "be one ledger, in one place")
        self.assertIn("characterRegions", layout["legibility"])
        self.assertEqual(budget.ledger(layout), [], "no block currently needs a debt registered; if this "
                                                   "list grows, the doc table and the rules changed")


if __name__ == "__main__":
    unittest.main()
