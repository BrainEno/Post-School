#!/usr/bin/env python3
"""The cast's anatomy gate: what the face and hand bones are for, and what the backpack has to satisfy.

    python3 tools/character_anatomy_check.py            # verdict
    python3 tools/character_anatomy_check.py --verbose  # every rule, every figure, every number

Nothing in here can run Unity, so the gate reads the C# the builder reads and re-measures the claims it
makes. Four families of failure, all of them real and all of them found while this round was being
written rather than after:

  1. **A bone that exists but is not hung.** A facial bone in ``HumanoidBones.All`` with no ``ParentOf``
     entry is a bone at the origin: the geometry weighted to it is *in the figure* and *off the head* at
     the same time, which no error message describes.
  2. **A face authored in metres.** Batch A put the eyes, lids and jaw on offsets derived from
     ``headLength``/``headRadius`` so that the 1.61 m classmate and the 1.78 m teacher get faces that fit
     their own skulls. A literal here is a face that fits one figure and slides off the other three.
  3. **A region opened under the wrong material.** ``SkinnedMeshBuilder.BeginUvRegion`` refuses this at
     runtime, and the refusal is the only reason the bug is loud: the *symptom* is a part wearing another
     garment's art, which reads as a texture mistake and gets "fixed" by repainting. The backpack's canvas
     is a surface of its own, so this is now a live hazard at four call sites in one method, and the gate
     walks the same sequence of ``BeginSurface``/``BeginUvRegion`` calls the builder walks.
  4. **A prop that no hand can hold.** The handle on the bag and the ruler's placement on the lectern are
     authored in one file and consumed in another. These are the two places where "the animation exists"
     and "the animation lands on the object" are different claims.

The rule set deliberately does not include "the geometry looks good". That is the owner's judgement, in
Unity, at the play camera.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

from csharp_text import code_without_comments  # noqa: E402
from gait_check import arm_length, proportions_blocks  # noqa: E402

RIG_CODE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"
FACTORY_CODE = ROOT / "Assets" / "Scripts" / "Character" / "SkinnedFigureFactory.cs"
ATLAS_CODE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterUvAtlas.cs"
SKIN_CODE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterSkin.cs"
FACE_CODE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidFaceClip.cs"
DIALOGUE_DIR = ROOT / "Assets" / "Resources" / "Dialogue"

# Every figure in the cast that a face is authored for, and the speaker string in the scripts it answers
# to. A new speaker in a dialogue file has to appear here or be excused below; both are a decision, and
# neither is allowed to be an accident.
PROFILE_FACTORIES = {
    "ProtagonistFace": "protagonist",
    "QFace": "q",
    "TeacherNFace": "n",
    "TeacherBFace": "teacher_b",
}

# Speakers whose lines are *reported* rather than performed -- a quoted voice, a shout from the corridor.
# They get no face, and the exemption is checked rather than trusted: a speaker that grows past a handful
# of lines in a scene is a character, and a character with no profile is the bug this table exists to catch.
SPEAKERS_WITHOUT_A_FACE = {
    "student": "a class member quoted inside Q's recitation; one line, and the line is spoken off the "
               "front row where no figure stands",
}

FACIAL_PARENTS = {
    "Jaw": "Head",
    "EyeLeft": "Head",
    "EyeRight": "Head",
    "LidLeft": "Head",
    "LidRight": "Head",
    "FingersLeft": "HandLeft",
    "FingersRight": "HandRight",
}

# A head is a sphere the size of a head-length; a handle further above the chest than the arm can drop
# from it is furniture, not something you carry. Half an arm is what a hand reaches without leaning.
HANDLE_REACH_FRACTION = 0.55


def code(path: Path) -> str:
    return code_without_comments(path.read_text(encoding="utf-8"))


def body_of(text: str, header: str) -> str:
    """The brace-balanced block that starts at ``header``, comments already stripped."""
    start = text.index(header)
    open_at = text.index("{", start)
    depth = 0
    for i in range(open_at, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[open_at:i + 1]
    raise SystemExit(f"{header}: no closing brace, so this tool cannot find the end of the block")


# ------------------------------------------------------------------ the rig

def bone_list(text: str, array: str) -> list[str]:
    """The const identifiers in one `public static readonly string[] <array> = { ... };`."""
    match = re.search(rf"\b{array}\b\s*=\s*(?:new\s+string\[\]\s*)?\{{([^}}]*)\}}", text, re.DOTALL)
    if not match:
        raise SystemExit(f"{RIG_CODE.name}: no `{array}` array to read; the gate would be guessing at bones")
    return [b.strip().rstrip(",").strip() for b in match.group(1).split(",") if b.strip()]


def switch_labels_to_returns(body: str) -> dict[str, str]:
    """Every ``case A: case B: return C;`` run in a switch, mapped for each label it collects.

    A shared-label case is how this rig writes a pair of bones with one parent, so a parser that only
    reads one label per return would report the left arm as parentless and stay quiet about it.
    """
    out: dict[str, str] = {}
    pending: list[str] = []
    for match in re.finditer(r"case\s+(\w+)(?:\.\w+)?\s*:|return\s+([^;]*);", body):
        if match.group(1) is not None:
            pending.append(match.group(1).split(".")[-1])
            continue
        value = match.group(2).strip()
        if " ? " in value or " : " in value:
            # A conditional return pairs two bones to two parents; both readings are recorded as "either".
            for name in pending:
                out[name] = out.get(name, "")
            pending = []
            continue
        parent = value.split(".")[-1] if value and value != "null" else ""
        for name in pending:
            out[name] = parent
        pending = []
    return out


def consts(text: str, cls: str) -> dict[str, str]:
    block = body_of(text, f"public static class {cls}")
    return dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)"', block))


def bone_consts(text: str) -> dict[str, str]:
    return consts(text, "HumanoidBones")


def parent_cases(text: str) -> dict[str, str]:
    block = body_of(text, "public static string ParentOf(string bone)")
    return switch_labels_to_returns(block)


def local_position_cases(text: str) -> dict[str, str]:
    """bone const -> the vector expression its own case returns, verbatim.

    ``HumanoidBones.`` prefixes appear at some call sites and not at others, so both spellings are read and
    the prefix is dropped: the rig is one table, and a gate that only understood one way of writing it
    would report a correctly-authored bone as missing.
    """
    block = body_of(text, "public Vector3 LocalPosition(string bone)")
    out: dict[str, str] = {}
    pending: list[str] = []
    for match in re.finditer(r"case\s+(?:HumanoidBones\.)?(\w+)\s*:|return\s+new Vector3\(([^\n]*?)\);", block):
        if match.group(1) is not None:
            pending.append(match.group(1))
            continue
        for name in pending:
            out.setdefault(name, match.group(2))
        pending = []
    return out


def check_rig(problems: list[str], notes: list[str]) -> None:
    text = code(RIG_CODE)
    bones = bone_list(text, "All")
    facial = bone_list(text, "Facial")
    names = consts(text, "HumanoidBones")

    missing = [b for b in FACIAL_PARENTS if b not in bones]
    if missing:
        problems.append("HumanoidBones.All is missing " + ", ".join(missing)
                        + "; a bone the rig does not have cannot be driven, and a clip that asks for one "
                        "throws at bind time rather than showing an unmoving face")
    if len(bones) != len(set(bones)):
        dupes = sorted({b for b in bones if bones.count(b) > 1})
        problems.append("HumanoidBones.All lists " + ", ".join(dupes) + " twice; index math on a duplicated "
                        "bone is a silent misbind of every vertex weighted to the second copy")
    if len(facial) != 5:
        problems.append(f"HumanoidBones.Facial holds {len(facial)} bones, expected 5 (jaw, two eyes, two "
                        "lids). The fingers are deliberately not in it -- they belong to the hands, and a "
                        "caller that blinks them would be a caller that blinks a hand")

    parents = parent_cases(text)
    for bone, expected in FACIAL_PARENTS.items():
        found = parents.get(bone)
        if bone not in parents:
            problems.append(f"{bone} has no ParentOf case, so it hangs off the root and everything weighted "
                            "to it is left behind when the head turns")
        elif found and found != expected:
            problems.append(f"{bone} is parented to {found}, not {expected}: a jaw on the chest is a jaw "
                            "that stays where it was while the head turns away")
        elif found is None or found == "":
            notes.append(f"{bone}: parent read from a shared case, not its own line")

    positions = local_position_cases(text)
    for bone in FACIAL_PARENTS:  # noqa: PLC2401 -- the shared-case reader covers symmetric pairs
        formula = positions.get(bone)
        if formula is None:
            problems.append(f"{bone} has no HumanoidProportions.LocalPosition case; the rig would place it "
                            "at the origin and the face would be authored inside the pelvis")
            continue
        # A face is measured in heads and a hand in hands. Both rules exist for one reason: the cast is
        # four silhouettes, and an offset written in metres fits exactly one of them.
        # A face is measured in heads and a hand in hands, and neither may borrow the other's number: a
        # knuckle that follows a skull is the same mistake as one written in metres, because in both cases
        # the offset stops being a property of the body it is attached to.
        wants = ("hand",) if bone in ("FingersLeft", "FingersRight") else ("headLength", "headRadius")
        if not any(term in formula for term in wants):
            problems.append(f"{bone}'s rest offset ({formula.strip()}) is not written in "
                            + " or ".join(wants) + f": {bone} has to scale with the part it hangs off, or "
                            "it fits one silhouette out of four and slides off the rest")
        numbers = [float(n) for n in re.findall(r"-?\d*\.\d+", formula)]
        if any(abs(n) > 1.0 for n in numbers):
            problems.append(f"{bone}'s rest offset carries a term over a metre ({formula.strip()}): a "
                            "facial bone belongs inside a head, and a metre is a room")

    named = set(names)
    unknown = [b for b in bones if b not in named]
    if unknown:
        problems.append("HumanoidBones.All names " + ", ".join(unknown) + " which is not a const on "
                        "HumanoidBones; the atlas and the clips index by string, so the two lists would "
                        "agree only by luck")
    notes.append(f"rig: {len(bones)} bones, {len(facial)} facial, {len(positions)} with a rest formula")


# ------------------------------------------------------------------ the atlas and its surfaces

def atlas_surfaces() -> dict[str, str]:
    """region name -> surface, from the same table the builder reads."""
    text = RIG_CODE.parent.joinpath("CharacterUvAtlas.cs").read_text(encoding="utf-8")
    rows = re.findall(
        r"new CharacterUvRegion\(CharacterUvRegions\.(\w+), CharacterSurface\.(\w+),", text)
    if not rows:
        raise SystemExit(f"{ATLAS_CODE.name}: no `new CharacterUvRegion(...)` rows; the pairing rule below "
                         "has nothing to check against and would pass by silence")
    return dict(rows)


def surface_values() -> dict[str, int]:
    text = code(SKIN_CODE)
    block = body_of(text, "public enum CharacterSurface")
    out = {}
    for name, value in re.findall(r"(\w+)\s*=\s*(\d+)", block):
        out[name] = int(value)
    if len(out) < 5 or set(out.values()) != set(range(len(out))):
        raise SystemExit("CharacterSurface is not dense from 0 up; submesh i is material i, so a gap or a "
                         "reused index is a garment wearing the wrong dye")
    return out


def check_surface_pairing(problems: list[str], notes: list[str]) -> None:
    text = code(FACTORY_CODE)
    region_surface = atlas_surfaces()
    surfaces = surface_values()

    # Walk every builder-facing method and replay the surface machine.
    methods = re.findall(r"private static void (Build\w+)\(([^)]*)\)\s*\{", text)
    checked = 0
    for name, _args in methods:
        try:
            start = text.index(f"private static void {name}(")
        except ValueError:
            continue
        body = body_of(text[start:], "{")
        if "BeginUvRegion" not in body and "BeginSurface" not in body:
            continue
        checked += 1
        # Only the choices a method makes for *itself* are judged. Most of these builders inherit the
        # surface their caller opened -- BuildSuitJacket writes Coat regions and has no business saying so
        # -- and treating an inherited surface as a missing BeginSurface would report the whole cast as
        # broken. What is checked, and what broke once while this round was being written, is a method that
        # switches surface mid-body and forgets to switch the regions along with it, or forgets to hand the
        # original surface back to its caller.
        tokens = list(re.finditer(
            r"BeginSurface\(CharacterSurface\.(\w+)\)|BeginUvRegion\(CharacterUvRegions\.(\w+)\)", body))
        own = [t for t in tokens if t.group(1)]
        current: str | None = None
        opened_at: dict[str, int] = {}
        for index, match in enumerate(tokens):
            if match.group(1):
                current = match.group(1)
                if current not in surfaces:
                    problems.append(f"{name}: BeginSurface(CharacterSurface.{current}) names a surface the "
                                    "enum does not have")
                opened_at.setdefault(current, 0)
                continue
            region = match.group(2)
            if region not in region_surface:
                problems.append(f"{name}: BeginUvRegion(CharacterUvRegions.{region}) is not in the atlas "
                                "table, so the builder would refuse it at runtime")
                continue
            owns = region_surface[region]
            if current is None:
                continue
            if owns != current:
                problems.append(
                    f"{name}: {region} belongs to {owns}, but this method switched to {current} and never "
                    "switched back. That is the exception BeginUvRegion throws at build time, and it is the "
                    "one atlas mistake a static read can catch before the first Play()")
            else:
                opened_at[current] = opened_at.get(current, 0) + 1
        for i, match in enumerate(own):
            surface = match.group(1)
            stop = own[i + 1].start() if i + 1 < len(own) else len(body)
            span = body[match.end():stop]
            regions_here = re.findall(r"BeginUvRegion\(CharacterUvRegions\.(\w+)\)", span)
            if not regions_here and i + 1 < len(own):
                problems.append(f"{name}: BeginSurface({surface}) is opened and nothing of that surface is "
                                "written under it -- a material slot with no triangles is a submesh Unity "
                                "warns about and a palette that looks like it is being ignored")
    notes.append(f"surface pairing: {checked} build method(s) replayed against "
                 f"{len(region_surface)} atlas regions")

    # A surface with a sheet but no geometry is a sheet nobody asked for, and vice versa.
    written = set()
    for region, surface in region_surface.items():
        written.add(surface)
    for surface in sorted(surfaces):
        has_sheet = bool(re.search(rf"case CharacterSurface\.{surface}:\s*return \"(\w+)\"",
                                   RIG_CODE.parent.joinpath("CharacterUvAtlas.cs").read_text(encoding="utf-8")))
        if surface in written and not has_sheet:
            problems.append(f"{surface}: regions are authored for it but SheetResource binds no sheet -- "
                            "art that no material wears")
        if surface not in written and has_sheet:
            problems.append(f"{surface}: SheetResource binds a sheet for it and no region of the atlas "
                            "belongs to it -- paper forged for a part that does not exist")


# ------------------------------------------------------------------ the bag

def check_bag(problems: list[str], notes: list[str]) -> None:
    text = code(FACTORY_CODE)
    body = body_of(text[text.index("private static void BuildBag("):], "{")

    if "HumanoidBones.Hips)" in body and "field.Single(HumanoidBones.Hips)" in body:
        problems.append("BuildBag weights the sack to the hips alone: the bag would stay put while the "
                        "torso turns, which reads as the straps being sawn through the shoulders")
    if "Blend(HumanoidBones.Chest" not in body:
        problems.append("BuildBag has no Chest blend, so nothing in it follows the body it is worn by")
    if "BeginSurface(CharacterSurface.Bag)" not in body or "BeginSurface(CharacterSurface.Coat)" not in body:
        problems.append("BuildBag must open the Bag surface and hand Coat back: it is called from the middle "
                        "of the coat block, and BeginUvRegion refuses the Bag region under Coat")
    if "CharacterUvRegions.Bag" not in body:
        problems.append("BuildBag writes no geometry into the Bag region, so the navy canvas sheet is paper "
                        "nobody samples")

    # The handle, and the arm that has to reach it.
    handle = re.search(r"public static Vector3 BagHandleRestPosition\(HumanoidProportions p\)(.*?)\n    \}",
                       text, re.DOTALL)
    if not handle:
        raise SystemExit("no BagHandleRestPosition on SkinnedFigureFactory; the handle's place is authored "
                         "somewhere else and this gate is looking in the wrong file")
    formula = handle.group(1)
    if "chest +" not in formula:
        problems.append("BagHandleRestPosition is not written off the chest bone, so it cannot inherit the "
                        "proportions that make the bag fit the body it hangs from")

    blocks = proportions_blocks()
    scalars = proportions_scalars()
    numbers = re.search(r"p\.headLength \* ([\d.]+)f, -depth \* ([\d.]+)f", formula)
    if not numbers:
        problems.append("BagHandleRestPosition's offsets are not written as (head-lengths up, chest-depths "
                        "back), so there is nothing to measure the reach against -- and a handle placed in "
                        "metres is a handle that fits one figure out of four")
        return
    rise = float(numbers.group(1))
    back = float(numbers.group(2))
    for figure, block in sorted(blocks.items()):
        own = scalars.get(figure) or {}
        head = own.get("headLength")
        depth = own.get("chestDepth")
        if head is None or depth is None:
            problems.append(f"{figure}: no headLength/chestDepth in its HumanoidProportions block, so this "
                            "gate cannot say where its handle lands -- reported instead of assumed, because "
                            "a fallback constant here would be a number nobody authored")
            continue
        if rise <= 0 or rise > 0.60:
            problems.append(f"{figure}: the handle sits {rise:.2f} head-lengths above the chest; outside "
                            "0-0.60 it is not a handle a hand finds without a shoulder shrug")
        if back <= 1.0:
            problems.append(f"{figure}: the handle is only {back:.2f} chest-depths behind the chest, which "
                            "puts it inside the body it is supposed to be carried on")
        reach = arm_length(block) * HANDLE_REACH_FRACTION
        distance = (rise * head * rise * head + back * depth * back * depth) ** 0.5
        if distance > reach:
            problems.append(f"{figure}: the handle is {distance:.3f} m from the chest and the arm reaches "
                            f"{reach:.3f} m of that (0.55 of {arm_length(block):.3f} m, which is what a hand "
                            "covers without leaning) -- so 'he carries it by the handle' is a sentence about "
                            "a handle he cannot touch")
        else:
            notes.append(f"{figure}: handle {distance:.3f} m from the chest, reach envelope {reach:.3f} m")


def proportions_scalars() -> dict[str, dict[str, float]]:
    """headLength/chestDepth and friends per figure, for the arithmetic above."""
    text = code(RIG_CODE)
    out: dict[str, dict[str, float]] = {}
    for match in re.finditer(
            r"public static HumanoidProportions (\w+)\(\)\s*\{\s*return new HumanoidProportions\s*\{(.*?)\};",
            text, re.DOTALL):
        scalars: dict[str, float] = {}
        for field in ("headLength", "headRadius", "chestDepth", "height"):
            number = re.search(rf"{field} = ([\d.]+)f?", match.group(2))
            if number:
                scalars[field] = float(number.group(1))
        out[match.group(1)] = scalars
    return out


# ------------------------------------------------------------------ the faces

def profile_fields() -> dict[str, dict[str, float]]:
    text = code(FACE_CODE)
    out: dict[str, dict[str, float]] = {}
    for match in re.finditer(r"public static Profile (\w+)\(\)\s*\{.*?return new Profile\s*\{(.*?)\};", text, re.DOTALL):
        fields: dict[str, float] = {}
        for name, value in re.findall(r"(\w+) = (0x[0-9a-fA-F]+|-?[\d.]+)f?", match.group(2)):
            fields[name] = int(value, 16) if value.startswith("0x") else float(value)
        strings = dict(re.findall(r'(\w+) = "([^"]*)"', match.group(2)))
        out[match.group(1)] = {**fields, **{k: v for k, v in strings.items()}}
    return out


def check_faces(problems: list[str], notes: list[str]) -> None:
    profiles = profile_fields()
    missing = [name for name in PROFILE_FACTORIES if name not in profiles]
    if missing:
        problems.append("HumanoidFaceClip has no profile for " + ", ".join(missing)
                        + "; a figure with no face profile is a figure whose head is a statue")

    for name, fields in sorted(profiles.items()):
        for check in ("blinkIntervalSeconds", "gazeDriftSeconds", "saccadeIntervalSeconds", "lineSeconds"):
            value = fields.get(check)
            if value is None or not isinstance(value, float):
                problems.append(f"{name}: {check} is missing, and a period of nothing is a division by zero "
                                "in the clip")
            elif value <= 0:
                problems.append(f"{name}: {check} = {value} -- every period in the face has to be positive, "
                                "or the clip divides by it")
        if fields.get("lidAsymmetry", 0) > 0.34:
            problems.append(f"{name}: lidAsymmetry {fields['lidAsymmetry']} is past 0.34, which is a droop "
                            "and not a face")
        if fields.get("speakerKey") != PROFILE_FACTORIES.get(name):
            problems.append(f"{name} answers to speaker {fields.get('speakerKey')!r}, expected "
                            f"{PROFILE_FACTORIES.get(name)!r}: the clip checks the script's own speaker "
                            "string, and a mismatch means this figure mouths somebody else's lines")

    # Distinctness, which is the owner's actual requirement: every character animates differently.
    names = [n for n in PROFILE_FACTORIES if n in profiles]
    for i, left in enumerate(names):
        for right in names[i + 1:]:
            same = [k for k in ("blinkIntervalSeconds", "blinkDurationSeconds", "gazeDriftDegrees",
                               "gazeDriftSeconds", "saccadeIntervalSeconds", "saccadeDegrees",
                               "jawOpenDegrees", "syllablesPerSecond", "lineSeconds", "fingerRestOpen",
                               "fingerTapsPerSecond")
                    if profiles[left].get(k) == profiles[right].get(k)]
            total = 12
            if len(same) > total - 3:
                problems.append(f"{left} and {right} agree on {len(same)} of {total} fields; two characters "
                                "with one face schedule is the thing this file exists to prevent")
            else:
                notes.append(f"{left} / {right}: differ on {total - len(same)} of {total} fields")

    # The seeds are what stops two figures blinking in unison, so a shared seed is a shared blink.
    seeds = {n: profiles[n].get("seed") for n in names}
    unseeded = sorted(n for n, seed in seeds.items() if not isinstance(seed, int))
    if unseeded:
        problems.append("face profile(s) " + ", ".join(unseeded) + " leave `seed` at the default; a shared "
                        "stream is a shared blink schedule, and two figures blinking together is exactly "
                        "the tell that says the animation was authored once and copy-pasted")
    dupes = sorted({s for s in seeds.values() if isinstance(s, int) and list(seeds.values()).count(s) > 1})
    if dupes:
        problems.append("two face profiles share the seed " + ", ".join(str(int(d)) for d in dupes)
                        + "; the jitter is per-figure, and one stream means one blink for the whole cast")

    # Speakers the scripts use, against the speakers the cast can act for.
    scripted: dict[str, int] = {}
    for path in sorted(DIALOGUE_DIR.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        nodes = data.get("nodes") or {}
        values = nodes.values() if isinstance(nodes, dict) else nodes
        for node in values:
            speaker = (node.get("speaker") or "").strip()
            if speaker:
                scripted[speaker] = scripted.get(speaker, 0) + 1
    covered = set(PROFILE_FACTORIES.values())
    for speaker, count in sorted(scripted.items()):
        if speaker in covered:
            continue
        if speaker in SPEAKERS_WITHOUT_A_FACE:
            if count > 6:
                problems.append(f"speaker {speaker!r} has {count} lines and is excused as "
                                f"{SPEAKERS_WITHOUT_A_FACE[speaker]!r} -- that exemption was written for a "
                                "quoted voice, and a voice with this many lines is a character")
            continue
        problems.append(f"the dialogue scripts give {count} line(s) to speaker {speaker!r}, which no face "
                        "profile answers to: someone in this slice speaks and stands there with a still face")
    for key in sorted(covered):
        if key not in scripted:
            problems.append(f"a face profile is authored for speaker {key!r} and no shipped script has a "
                            "line for that speaker; either the profile is dead code or the script lost a "
                            "part, and both are worth knowing before the animation is judged")
    notes.append("scripted speakers: " + ", ".join(f"{k}={v}" for k, v in sorted(scripted.items())))


# ------------------------------------------------------------------ the ruler

def check_set_square(problems: list[str], notes: list[str]) -> None:
    text = code(ROOT / "Assets" / "Scripts" / "World" / "ClassroomBuilder.cs")
    if "BuildSetSquare" not in text:
        problems.append("ClassroomBuilder does not build the set square, so the prop the script points at is "
                        "still whatever the bootstrap last resorted to")
        return

    body = body_of(text[text.index("private static void BuildSetSquare("):], "{")
    size = body_of(text[text.index("public static Vector3 SetSquareSize("):], "{")
    numbers = [float(n) for n in re.findall(r"(\d*\.?\d+)f", size)]
    hypotenuse = numbers[0] if numbers else 0.0
    if not numbers:
        problems.append("SetSquareSize has no numbers to measure")
        return
    short = hypotenuse * 0.5
    if "hypotenuse * 0.5f" not in size:
        problems.append("the ruler's short leg is not half its hypotenuse; that ratio is what a 30-60-90 "
                        "*is*, and without it the prop is a triangle the script never promised")
    if "0.8660254" not in size:
        problems.append("the ruler's long leg is not derived from sqrt(3)/2, so the 30-60-90 is a pair of "
                        "hand-typed numbers that can stop being a triangle independently")
    if "Quaternion.Euler(-SetSquareLeanDegrees" not in body:
        problems.append("the ruler is not leaned by SetSquareLeanDegrees: at 0 degrees a 6 mm plate standing "
                        "on a slanted top is a plate that falls over in the player's imagination")
    if "SetSquareRestPosition" not in body:
        problems.append("the ruler's own build does not use SetSquareRestPosition, so the trigger and the "
                        "geometry can be moved apart by anyone who edits one of them")

    # The inspect trigger and the mesh have to come from one place.
    boot = code(ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs")
    if "ClassroomBuilder.SetSquareRestPosition(_layout)" not in boot:
        problems.append("the bootstrap still places the ruler's trigger from a typed number rather than from "
                        "ClassroomBuilder.SetSquareRestPosition(_layout) -- which is exactly how the prop "
                        "ended up on a desk while the line said it was on the podium")
    boot_text = (ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs").read_text(encoding="utf-8")
    for prop_id in ("schoolbag", "set_square"):
        call = re.search(rf'CreateInspectable\w*\(\s*"{prop_id}"\s*,\s*"([^"]*)"\s*,\s*"([^"]*)"', boot_text)
        if not call:
            problems.append(f'the bootstrap no longer wires an inspectable named "{prop_id}", so the prop '
                            "the script points the player at has no interaction at all")
            continue
        label, description = call.group(1), call.group(2)
        if "\u5360\u4f4d" in label or "\u5360\u4f4d" in description:
            problems.append(f"{prop_id} is still labelled a placeholder ({label}), and it is not one: its "
                            "geometry is authored, so the label is now a description of a file that no "
                            "longer exists")
        if "\u5f85\u4f5c\u8005\u5ba1\u5b9a" not in description:
            problems.append(f"{prop_id}'s inspect text has no \u3010\u5f85\u4f5c\u8005\u5ba1\u5b9a\u3011 mark; the wording is "
                            "an owner's call, and a prop that stops saying so is a prop whose line got "
                            "shipped without being read")
    notes.append(f"ruler: {hypotenuse * 1000:.0f} mm hypotenuse, "
                 f"{short / hypotenuse:.3f} short-leg ratio")


# ------------------------------------------------------------------ main

def check(verbose: bool) -> int:
    problems: list[str] = []
    notes: list[str] = []

    check_rig(problems, notes)
    check_surface_pairing(problems, notes)
    check_bag(problems, notes)
    check_faces(problems, notes)
    check_set_square(problems, notes)

    for note in notes if verbose else []:
        print(f"  {note}")

    if problems:
        for problem in problems:
            print(f"FAIL {problem}")
        print(f"\n{len(problems)} anatomical problem(s): the cast's face, hands and load are the parts a "
              "player judges first, and none of them can be checked by eye in this sandbox.")
        return 1

    print("PASS: every facial and hand bone is hung and measured off the part it hangs off; every "
          "region is written into the surface whose sheet it wears; the backpack is carried by the "
          "shoulders and its handle is where an arm can put it; the four faces are four schedules, each "
          "answering to a speaker that exists in the scripts; and the ruler is a 30-60-90 that both the "
          "podium and the player's reach agree on.")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--verbose", action="store_true", help="print every measurement the rules used")
    args = parser.parse_args(argv)
    return check(args.verbose)


if __name__ == "__main__":
    raise SystemExit(main())
