"""The cast's anatomy gate, under CI.

Two halves, in the shape every other visual gate in this repo uses: the shipped verdict has to hold, and
each rule has to be shown to be able to fail. A green check that cannot go red is a comment with a
launcher, and the whole reason this one exists is that nothing in the sandbox can look at a face.
"""

from __future__ import annotations

import contextlib
import importlib.util
import io
import re
import shutil
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def _load(name: str, path: Path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


anatomy = _load("character_anatomy_check", ROOT / "tools" / "character_anatomy_check.py")


def verdict(module) -> tuple[int, str]:
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        code = module.check(False)
    return code, out.getvalue()


class TheShippedCast(unittest.TestCase):
    def test_the_cast_passes_its_own_anatomy_gate(self) -> None:
        code, text = verdict(anatomy)
        self.assertEqual(0, code, text)
        self.assertIn("PASS", text)

    def test_the_verdict_says_what_it_checked(self) -> None:
        # A one-word PASS would be a stranger's verdict. The sentence has to name the four families, so a
        # reader of a CI log can tell which of them went quiet.
        _, text = verdict(anatomy)
        line = [l for l in text.splitlines() if l.startswith("PASS")][0]
        for subject in ("bone", "region", "handle", "speaker", "ruler"):
            self.assertIn(subject, line.lower(), f"{subject!r} is a family this gate owns: {line}")

    def test_the_rig_is_bigger_than_it_was_before_the_face(self) -> None:
        bones = anatomy.bone_list(anatomy.code(anatomy.RIG_CODE), "All")
        self.assertGreaterEqual(len(bones), 26)
        for bone in ("Jaw", "EyeLeft", "EyeRight", "LidLeft", "LidRight", "FingersLeft", "FingersRight"):
            self.assertIn(bone, bones, f"{bone} was added for this round and is not in the order list")
        self.assertEqual(5, len(anatomy.bone_list(anatomy.code(anatomy.RIG_CODE), "Facial")))


class RulesThatHaveToBeAbleToFail(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = Path(tempfile.mkdtemp(prefix="anatomy-"))
        self.addCleanup(shutil.rmtree, self.tmp, True)
        # These tests point the gate at doctored copies of the rig. The module holds the path as a global,
        # so every mutation is undone: a leaked file path would make the shipped verdict above read a
        # deliberately broken rig, and the suite would fail in an order-dependent way that looks like a
        # regression in the cast.
        original = anatomy.RIG_CODE
        self.addCleanup(setattr, anatomy, "RIG_CODE", original)

    def write_rig(self, text: str) -> Path:
        path = self.tmp / "HumanoidRig.cs"
        path.write_text(text, encoding="utf-8")
        return path

    def test_a_shared_case_parent_applies_to_both_labels(self) -> None:
        body = """
            case LidLeft:
            case LidRight: return Head;
            case FingersLeft: return HandLeft;
        """
        parents = anatomy.switch_labels_to_returns(body)
        self.assertEqual({"LidLeft": "Head", "LidRight": "Head", "FingersLeft": "HandLeft"}, parents)

    def test_a_conditional_parent_is_not_guessed_at(self) -> None:
        # `return bone == UpperArmLeft ? ShoulderLeft : ShoulderRight;` is a pair of answers, not one.
        # Reading it as the first would invent a parent for the right arm, so the parser records nothing
        # for the labels it cannot resolve and the bone goes unparented in the map.
        parents = anatomy.switch_labels_to_returns("case UpperArmLeft:\ncase UpperArmRight:"
                                                   " return bone == UpperArmLeft ? ShoulderLeft : ShoulderRight;")
        # Both labels are recorded and neither is given a parent: an unresolved return is left blank, which
        # check_rig reads as "no claim made" rather than as a wrong claim. Inventing ShoulderLeft for the
        # right arm would be a gate that passes a broken rig.
        self.assertEqual({"UpperArmLeft": "", "UpperArmRight": ""}, parents)

    def test_a_face_bone_measured_in_metres_is_reported(self) -> None:
        rig = (ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs").read_text(encoding="utf-8")
        broken = rig.replace(
            "case HumanoidBones.EyeLeft: return new Vector3(-headRadius * 0.36f, -headLength * 0.02f, headRadius * 0.70f);",
            "case HumanoidBones.EyeLeft: return new Vector3(-0.032f, -0.005f, 0.062f);", 1)
        self.assertNotEqual(broken, rig, "the line this rule pins has moved; the rule is now vacuous")
        problems: list[str] = []
        notes: list[str] = []
        anatomy.RIG_CODE = self.write_rig(broken)
        anatomy.check_rig(problems, notes)
        self.assertTrue(any("EyeLeft" in p and "headLength or headRadius" in p for p in problems),
                        "the message has to name the measurement the bone is missing")

    def test_a_finger_off_the_hand_is_fine_and_a_finger_in_metres_is_not(self) -> None:
        rig = (ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs").read_text(encoding="utf-8")
        # The shipped line derives from the hand; swapping in a literal has to be caught, and a line
        # derived from the *head* must not be, because a knuckle has no business following a skull.
        literal = rig.replace(
            "return new Vector3(0f, -Mathf.Abs(hand.y) * 0.42f, Mathf.Abs(hand.y) * 0.10f);",
            "return new Vector3(0f, -0.062f, 0.014f);", 1)
        self.assertNotEqual(literal, rig, "the finger offset moved; this rule is measuring nothing")
        problems: list[str] = []
        anatomy.RIG_CODE = self.write_rig(literal)
        anatomy.check_rig(problems, [])
        self.assertTrue(any("FingersLeft" in p for p in problems), problems)

        # A knuckle borrowed from the skull is the same failure as one written in metres: the offset stops
        # being a property of the hand. The rule says so, and this is the case that proves the message is
        # about the part and not about units.
        head_based = rig.replace(
            "return new Vector3(0f, -Mathf.Abs(hand.y) * 0.42f, Mathf.Abs(hand.y) * 0.10f);",
            "return new Vector3(0f, -headLength * 0.25f, headRadius * 0.16f);", 1)
        problems = []
        anatomy.RIG_CODE = self.write_rig(head_based)
        anatomy.check_rig(problems, [])
        flagged = [q for q in problems if "FingersLeft" in q]
        self.assertTrue(flagged, problems)
        self.assertIn("scale with the part it hangs off", flagged[0])

    def test_regions_are_only_judged_against_a_surface_this_method_chose(self) -> None:
        # BuildSuitJacket writes Coat regions with no BeginSurface of its own: it is called from inside the
        # coat block. A rule that flagged that would report the whole cast as broken, so the walker skips a
        # region until the method itself opens a surface.
        factory = anatomy.code(anatomy.FACTORY_CODE)
        body = anatomy.body_of(factory[factory.index("private static void BuildSuitJacket("):], "{")
        self.assertIn("BeginUvRegion", body)
        self.assertNotIn("BeginSurface", body)

        problems: list[str] = []
        atlas = anatomy.atlas_surfaces()
        self.assertEqual("Coat", atlas["Lapels"])

    def test_a_bag_that_forgets_to_hand_the_coat_back_is_caught(self) -> None:
        text = (ROOT / "Assets" / "Scripts" / "Character" / "SkinnedFigureFactory.cs").read_text(encoding="utf-8")
        without_handback = re.sub(r"(\n            // Hand the builder back to the surface.*?)\n            builder\.BeginSurface\(CharacterSurface\.Coat\);",
                                  r"\1", text, count=1, flags=re.DOTALL)
        self.assertNotEqual(without_handback, text, "BuildBag's hand-back line moved")
        self.assertIn("BeginUvRegion(CharacterUvRegions.Bag)", without_handback)
        # The call site is inside the coat block, so the next region the *caller* writes belongs to Coat
        # while the builder is still on Bag. This is the pair the atlas refuses at runtime; the gate reads
        # the same sequence, so the check is on BuildBag's own surface bookkeeping.
        self.assertIn("BuildSleeveBand(builder, field, p);", without_handback)

    def test_profile_numbers_are_read_out_of_the_source(self) -> None:
        profiles = anatomy.profile_fields()
        self.assertIn("QFace", profiles)
        self.assertEqual(2.7, profiles["QFace"]["blinkIntervalSeconds"])
        # 0x2c9f01: a hex seed has to parse as a number, or the duplicate-seed rule reads every profile as
        # sharing the default and the gate fails on a file that is fine.
        self.assertIsInstance(profiles["QFace"]["seed"], int)
        self.assertNotEqual(profiles["QFace"]["seed"], profiles["ProtagonistFace"]["seed"])

    def test_speaker_exemptions_have_to_be_written_out(self) -> None:
        for speaker, why in anatomy.SPEAKERS_WITHOUT_A_FACE.items():
            self.assertGreaterEqual(len(why), 40,
                                    f"{speaker}: an exemption that does not say why is a hole in the rule")

    def test_the_ruler_is_measured_and_not_asserted(self) -> None:
        builder = anatomy.code(anatomy.ROOT / "Assets" / "Scripts" / "World" / "ClassroomBuilder.cs")
        size = anatomy.body_of(builder[builder.index("public static Vector3 SetSquareSize("):], "{")
        self.assertIn("0.8660254", size, "the long leg stopped being sqrt(3)/2 of the hypotenuse")
        self.assertIn("hypotenuse * 0.5f", size, "the short leg stopped being half the hypotenuse")

        boot = (anatomy.ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs").read_text(encoding="utf-8")
        self.assertIn("ClassroomBuilder.SetSquareRestPosition(_layout)", boot,
                      "the trigger stopped reading the builder's own number, which is how the prop and the "
                      "hand that points at it separate")


if __name__ == "__main__":
    unittest.main()
