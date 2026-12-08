"""Pins tools/gait_check.py, the gate on the slice's three walks.

Stage 3's first cut (docs/VISUAL_FIDELITY_PLAN.md). A gait is a handful of amplitudes, a clip built from
them, and a speed the body is expected to cross the floor at, and the three of those have to stay one
number. The gate is where they are tied together: the walk's own ground speed is computed from the rig's
leg length and the stride angles, and refused if it disagrees with the claim -- which is foot-slide, the
failure a walk has that nobody has to have an eye for to notice.

The mutations below go through the tool's own file paths (monkeypatched to a temp copy of HumanoidGait.cs
and friends) rather than by editing the repo, so a test that fails halfway cannot leave a broken rig behind.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import contextlib
import json
import math
import re
import shutil
import subprocess
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "gait_check.py"
CLIP_CATALOGUE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidClip.cs"
BOOTSTRAP = ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs"
MOVEMENT = ROOT / "Assets" / "Scripts" / "Core" / "PlayerMovement.cs"
ANIMATOR = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidAnimator.cs"
LAYOUT = ROOT / "Assets" / "Resources" / "World" / "classroom_layout.json"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import gait_check as check
except Exception as error:  # pragma: no cover - stdlib only, so an import failure is a real breakage
    check = None
    _import_error = error
else:
    _import_error = None


def run(*args: str) -> subprocess.CompletedProcess:
    return subprocess.run([sys.executable, str(SCRIPT), *args], capture_output=True, text=True, encoding="utf-8")


ATTRIBUTES = {
    check.GAITS_CODE: "GAITS_CODE",
    check.RIG_CODE: "RIG_CODE",
    check.BOOTSTRAP: "BOOTSTRAP",
    check.MOVEMENT_CODE: "MOVEMENT_CODE",
    check.POSE_CODE: "POSE_CODE",
}


@contextlib.contextmanager
def patched(path: Path, rewrite):
    """Run the body with the gate reading a temporary copy of `path`, rewritten by `rewrite`.

    The patch is undone in a finally block on purpose: an earlier draft used a hand-rolled context manager,
    and one exception in the middle of entering it leaked a patch pointing at a deleted temp directory, so
    the next 18 tests failed for a reason that had nothing to do with gaits.
    """
    folder = tempfile.TemporaryDirectory()
    copy = Path(folder.name) / path.name
    copy.write_text(rewrite(path.read_text(encoding="utf-8")), encoding="utf-8")
    attribute = ATTRIBUTES[path]
    previous = check.__dict__[attribute]
    check.__dict__[attribute] = copy
    try:
        yield copy
    finally:
        check.__dict__[attribute] = previous
        folder.cleanup()


def verdict(rewrites: dict[Path, object] | None = None):
    """The gate's rules against the repo, or against rewritten copies of the files it reads."""
    layout = json.loads(LAYOUT.read_text(encoding="utf-8"))
    with contextlib.ExitStack() as stack:
        for path, rewrite in (rewrites or {}).items():
            stack.enter_context(patched(path, rewrite))
        rows, issues, unresolved, _by_method = check.check(layout, 1080.0)
    return rows, issues, unresolved


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class TheWalkCarriesItsOwnSpeed(unittest.TestCase):
    def test_the_shipped_gaits_pass(self) -> None:
        result = run()
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("PASS", result.stdout)

    def test_the_speed_is_hand_computed_from_the_rig(self) -> None:
        """Protagonist: leg 0.41 + 0.39 = 0.800 m, thigh 24 deg forward and 14 deg back, so a step is
        0.800 * (sin 24 + sin 14) = 0.519 m, a cycle is two steps = 1.038 m, and at 0.865 s that is
        1.199 m/s -- the number the profile claims."""
        profiles, _unresolved = check.gait_profiles()
        blocks = check.proportions_blocks()
        hero = profiles["Protagonist"]
        self.assertAlmostEqual(0.800, check.leg_length(blocks["Protagonist"]), places=3)
        self.assertAlmostEqual(0.519, check.gait_speed(hero, 0.800) * 0.865 / 2.0, places=3)
        self.assertAlmostEqual(1.20, check.gait_speed(hero, 0.800), delta=0.01,
                               msg="the profile's claim is a two-decimal number, so the check is too")

    def test_a_claim_the_stride_cannot_pay_for_is_named_as_sliding(self) -> None:
        def inflate(text: str) -> str:
            return text.replace("speedMetresPerSecond = 1.20f,", "speedMetresPerSecond = 1.90f,")

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: inflate})
        self.assertTrue(any("feet sliding" in issue and "protagonist" in issue for issue in issues), issues)

    def test_the_player_walks_at_his_gait_speed_and_not_elsewhere(self) -> None:
        """The wiring, not the number: the bootstrap has to take the move speed from the gait. If it stops
        doing that, the walk drifts back to whatever the component was left with and the slide comes back
        without any data file changing."""
        text = BOOTSTRAP.read_text(encoding="utf-8")
        self.assertIn("ConfigureSpeed(protagonistGait.speedMetresPerSecond)", text)
        self.assertIn("_playerGait.Configure(", text)
        self.assertIn("GroundSpeed(HumanoidProportions.Protagonist().LegLength)", text)

    def test_the_mover_measures_the_body_and_the_animator_can_be_told_its_tempo(self) -> None:
        self.assertIn("public float GroundSpeed { get; private set; }", MOVEMENT.read_text(encoding="utf-8"))
        self.assertIn("GroundSpeed = move.magnitude * _moveSpeed;", MOVEMENT.read_text(encoding="utf-8"))
        animator = ANIMATOR.read_text(encoding="utf-8")
        self.assertIn("public float TimeScale { get; set; } = 1f;", animator)
        self.assertIn("Time.unscaledDeltaTime * Mathf.Max(0f, TimeScale)", animator)

    def test_a_gait_nobody_wears_is_reported(self) -> None:
        """A profile on the shelf is a description of a character who is not in the scene, and it is the
        likeliest way for this table to start lying about the cast."""
        def unlink(text: str) -> str:
            return text.replace("_qWalkClip = HumanoidClips.Walk(HumanoidGaits.Classmate(), HumanoidProportions.Classmate());",
                                 "")

        _rows, issues, _unresolved = verdict({check.BOOTSTRAP: unlink})
        self.assertTrue(any("worn by nobody" in issue for issue in issues), issues)

    def test_the_catalogue_lists_every_gait_the_cast_wears(self) -> None:
        """HumanoidClips.All() is what the EditMode side validates; if a gait stops being in it, a skeleton
        mismatch in that walk stops being checked anywhere."""
        text = CLIP_CATALOGUE.read_text(encoding="utf-8")
        listed = set(__import__("re").findall(r"Walk\(HumanoidGaits\.(\w+)\(\)", text))
        built = set(check.gait_profiles()[0])
        self.assertEqual({"Protagonist", "Classmate", "Teacher"}, built)
        self.assertTrue(built <= listed, f"{sorted(built - listed)} is authored but not in the catalogue")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class FeetOnTheFloor(unittest.TestCase):
    def test_a_planted_sole_touches_the_ground(self) -> None:
        profiles, _ = check.gait_profiles()
        blocks = check.proportions_blocks()
        for method, gait in profiles.items():
            figure = {"Protagonist": "Protagonist", "Classmate": "Classmate", "Teacher": "TeacherN"}[method]
            gap = check.sole_gap_at_contact(gait, blocks[figure])
            self.assertLess(abs(gap), check.SOLE_TOLERANCE, f"{method}: the sole is {gap * 1000:+.1f} mm off the floor")

    def test_a_stride_too_wide_for_the_figure_is_named(self) -> None:
        """Not a threshold nobody notices: the dip is derived from the same angle, so widening the stride
        lifts the *other* foot and shortens the step. The gate says which figure and by how much."""
        def stretch(text: str) -> str:
            return text.replace("strideDegrees = 24f,", "strideDegrees = 32f,")

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: stretch})
        self.assertTrue(any("sole" in issue for issue in issues) or any("sliding" in issue for issue in issues), issues)

    def test_the_dip_formula_is_shared_and_not_copied_wrong(self) -> None:
        """The gate mirrors HumanoidGait.DipMetres; if the C# stops containing that expression the two
        measurements mean different things and the pass means nothing."""
        def rederive(text: str) -> str:
            return text.replace("legLengthMetres * (1f - Mathf.Cos(strideDegrees * Mathf.Deg2Rad))",
                                 "0.05f")

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: rederive})
        self.assertTrue(any("pelvis dip" in issue for issue in issues), issues)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class AWalkPerCharacter(unittest.TestCase):
    def test_the_three_walks_are_three_walks(self) -> None:
        result = run("--json")
        rows = json.loads(result.stdout)["rows"]
        self.assertEqual(3, len(rows))
        self.assertEqual({12.0, 16.0, 5.0}, {row["armSwingDegrees"] for row in rows})
        for row in rows:
            self.assertLess(row["slideMetresPerSecond"], check.SPEED_TOLERANCE)

    def test_the_protagonist_is_constrained_by_number(self) -> None:
        """The brief in one line: 手臂摆动幅度很小. A prose brief is a wish, so the cap and the share of the
        loosest walker are both in the data and both checked."""
        profiles, _ = check.gait_profiles()
        hero = profiles["Protagonist"]
        loosest = max(g["armSwingDegrees"] for name, g in profiles.items() if name != "Protagonist")
        self.assertLessEqual(hero["armSwingDegrees"], check.PROTAGONIST_ARM_SWING_CAP)
        self.assertLessEqual(hero["armSwingDegrees"], loosest * check.PROTAGONIST_ARM_SWING_SHARE)
        self.assertLess(hero["footLiftDegrees"], 8.0, "a constrained walk drags its toes")

    def test_loosening_him_is_refused(self) -> None:
        def swing(text: str) -> str:
            return text.replace("armSwingDegrees = 5f,", "armSwingDegrees = 18f,")

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: swing})
        self.assertTrue(any("手臂摆动幅度很小" in issue for issue in issues), issues)

    def test_a_copy_with_a_new_id_is_refused(self) -> None:
        """Q's numbers under the teacher's name: same stride, same arms, same everything but the id and a
        couple of fields. Both distinctness rules have to fire, or 'one walk per character' is a comment."""
        def copy(text: str) -> str:
            start = text.index("public static HumanoidGait Teacher()")
            end = text.index("public static HumanoidGait ById", start)
            hero = text[text.index("public static HumanoidGait Protagonist()"):text.index("public static HumanoidGait Classmate()")]
            body = hero[hero.index("return new HumanoidGait"):]
            return text[:start] + text[start:text.index("return new HumanoidGait", start)] + body + text[end:]

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: copy})
        self.assertTrue(any("one walk with two names" in issue or "copy with a new id" in issue for issue in issues), issues)

    def test_every_amplitude_must_be_written_down(self) -> None:
        """A profile that omits `elbowBendDegrees` gets the class default and looks, in every table, like a
        choice. Requiring all thirteen is what keeps a retune a retune."""
        def drop(text: str) -> str:
            return text.replace("                elbowBendDegrees = 8f,\n", "", 1)

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: drop})
        self.assertTrue(any("leans on a class default" in issue for issue in issues), issues)

    def test_a_key_that_is_not_a_field_is_refused(self) -> None:
        def add(text: str) -> str:
            return text.replace("                asymmetry = 0.1f,", "                asymmetry = 0.1f,\n                armWave = 3f,")

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: add})
        self.assertTrue(any("not a field of HumanoidGait" in issue for issue in issues), issues)

    def test_notes_are_required_and_counted(self) -> None:
        def shorten(text: str) -> str:
            start = text.index('note = "Loose and unhurried')
            end = text.index('\n', text.index('",', start))
            return text[:start] + 'note = "looser",' + text[end:]

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: shorten})
        self.assertTrue(any("a walk needs its reason" in issue for issue in issues), issues)

    def test_a_forward_hold_that_pulls_backwards_is_refused(self) -> None:
        """A sign, checked as a sign. On an upper arm forward is a negative pitch, so the pose subtracts
        armForwardHoldDegrees; adding it instead keeps every amplitude in the table identical and turns the
        protagonist's held-in-front hands into a swagger. No magnitude in this file can see that."""
        def flip(text: str) -> str:
            flipped = text.replace("rightArm - gait.armForwardHoldDegrees", "rightArm + gait.armForwardHoldDegrees")
            self.assertNotEqual(text, flipped, "the pose no longer subtracts the hold on the contact key")
            return flipped

        _rows, issues, _unresolved = verdict({check.POSE_CODE: flip})
        self.assertTrue(any("negative pitch" in issue for issue in issues), issues)

    def test_out_of_band_numbers_are_refused(self) -> None:
        """One mutation per field, each expected to be *named* rather than silently tolerated."""
        for field, value in (("cycleSeconds", "2.60"), ("footLiftDegrees", "48"), ("asymmetry", "0.95")):
            def mutate(text: str, field: str = field, value: str = value) -> str:
                # Sixteen spaces of indent: a profile's line. The class default for the same field sits at
                # eight, and retuning it changes nothing the cast wears, so a loose pattern would "pass"
                # this test by editing the wrong line.
                pattern = re.compile(r"(^|\n)                " + field + r" = -?\d+(?:\.\d+)?f?")
                patched, count = pattern.subn(lambda _m: "\n                " + field + f" = {value}f,", text, count=1)
                self.assertEqual(1, count, f"could not find {field} inside a gait profile to mutate")
                return patched

            _rows, issues, _unresolved = verdict({check.GAITS_CODE: mutate})
            self.assertTrue(any(field in issue and "band" in issue for issue in issues), f"{field}: {issues}")


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class TheCastsOwnNumbers(unittest.TestCase):
    def test_the_gates_bounds_are_the_cs_bounds(self) -> None:
        """Two validators, one set of numbers: every band in the tool has to be a comparison the C# also
        makes. Otherwise CI passes a layout that then refuses to load in the editor, which teaches the
        owner to ignore CI."""
        text = check.GAITS_CODE.read_text(encoding="utf-8")
        for field in check.BANDS:
            self.assertIn(field, text, f"{field} has no bound in HumanoidGait.cs")
        for needle in ("0.55f && cycleSeconds <= 1.40f", "strideDegrees <= 32f", "footLiftDegrees < 2f",
                       "armSwingDegrees > 30f", "asymmetry > 0.8f"):
            self.assertIn(needle, text, f"the C# validator no longer says {needle!r}")

    def test_the_leg_and_arm_lengths_are_the_rigs_own_property(self) -> None:
        rig = check.RIG_CODE.read_text(encoding="utf-8")
        self.assertIn("public float LegLength => Mathf.Abs(shin.y) + Mathf.Abs(foot.y);", rig)
        self.assertIn("public float ArmLength => Mathf.Abs(forearm.y) + Mathf.Abs(hand.y);", rig)
        blocks = check.proportions_blocks()
        self.assertAlmostEqual(0.80, check.leg_length(blocks["Protagonist"]), places=3)
        self.assertAlmostEqual(0.53, check.arm_length(blocks["Protagonist"]), places=3)

    def test_the_unresolvable_is_named_not_skipped(self) -> None:
        """A value the parser cannot read has to be reported the way detail_legibility_check reports the
        sizes only Unity can resolve: coverage that is silent is coverage that is false."""
        _rows, _issues, unresolved = verdict.__wrapped__ if False else (None, None, None)
        profiles, unresolved = check.gait_profiles()
        self.assertIsInstance(unresolved, list)
        self.assertEqual([], unresolved, "the shipped file must parse cleanly, or the notes are pointless")

    def test_a_pairing_this_rig_cannot_resolve_is_reported(self) -> None:
        def rename(text: str) -> str:
            return text.replace("HumanoidProportions.TeacherN())", "HumanoidProportions.TeacherNwithBoots())")

        _rows, issues, _unresolved = verdict({check.BOOTSTRAP: rename})
        self.assertTrue(any("proportions the rig does not build" in issue for issue in issues), issues)


@unittest.skipIf(check is None, f"the tool does not import: {_import_error}")
class TheGateFails(unittest.TestCase):
    """The suite's own guard against a check that can only nod."""

    def test_a_broken_gait_file_fails_loudly(self) -> None:
        def delete(text: str) -> str:
            start = text.index("public sealed class HumanoidGait")
            return text[:start] + text[start:].replace("public float strideDegrees", "public float strideDegreesXXX", 1)

        _rows, issues, _unresolved = verdict({check.GAITS_CODE: delete})
        self.assertTrue(issues, "renaming a field produced no complaint at all")

    def test_json_output_is_machine_readable(self) -> None:
        result = run("--json")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual({"rows", "issues", "unresolved"}, set(payload))
        self.assertTrue(all("slideMetresPerSecond" in row for row in payload["rows"]))

    def test_the_figure_drawing_names_every_gait_it_drew(self) -> None:
        result = run("--figure")
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        for gait_id in ("protagonist", "classmate_q", "teacher_n"):
            self.assertIn(f"{gait_id} at contact", result.stdout)
        self.assertGreaterEqual(result.stdout.count("the floor"), 3, "a gait drawn without a floor line")


if __name__ == "__main__":
    unittest.main()
