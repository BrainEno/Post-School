#!/usr/bin/env python3
"""Parse the Unity rig contract out of ``HumanoidRig.cs`` — the single source of truth.

The Blender build scripts must author bones at exactly the rest positions the C#
skeleton uses, and there is one copy of those numbers: the preset tables in
``Assets/Scripts/Character/HumanoidRig.cs``. Copying them into Python would let
the two drift silently, which on this project means a mesh that binds to a
skeleton it was not built around and deforms wrong only at runtime. So the build
reads them here instead.

Parses, straight from the C# source:
  * the four proportion presets (``Protagonist`` / ``Classmate`` / ``TeacherN`` /
    ``TeacherB``) — scalars and ``Vector3`` fields;
  * the frozen bone list ``HumanoidBones.All``;
  * the parent switch ``HumanoidBones.ParentOf`` (case groups and the one
    ternary are both handled);
  * the derived facial/finger offsets from ``LocalPosition``'s derived cases,
    ported as formulas and asserted against the file's literal constants.

    python3 -m tools.character_pipeline.rig_source      # sanity dump
"""
from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RIG_FILE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"

# Which preset each FigureRole builds from (SkinnedFigureFactory / bootstrap).
ROLE_PRESETS = {
    "Protagonist": "Protagonist",
    "ClassmateQ": "Classmate",
    "TeacherN": "TeacherN",
    "TeacherB": "TeacherB",
    # Folder names under Assets/Art/Characters double as build-script keys.
    "Q": "Classmate",
    "N": "TeacherN",
}


@dataclass
class Preset:
    name: str
    scalars: dict[str, float] = field(default_factory=dict)
    vectors: dict[str, tuple[float, float, float]] = field(default_factory=dict)

    def __getitem__(self, key: str) -> float:
        """Scalar access with vector components spelled ``hips.y`` etc."""
        if "." in key:
            name, axis = key.split(".")
            return self.vectors[name][{"x": 0, "y": 1, "z": 2}[axis]]
        return self.scalars[key]


def _strip_comments(text: str) -> str:
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    text = re.sub(r"//.*?$", "", text, flags=re.M)
    return text


def parse_presets(source: str) -> dict[str, Preset]:
    text = _strip_comments(source)
    presets: dict[str, Preset] = {}
    for match in re.finditer(
        r"public static HumanoidProportions (\w+)\(\)\s*\{(.*?)\n        \}",
        text,
        flags=re.S,
    ):
        name, body = match.group(1), match.group(2)
        preset = Preset(name=name)
        for scalar in re.finditer(r"(\w+)\s*=\s*(-?[\d.]+)f\b", body):
            preset.scalars[scalar.group(1)] = float(scalar.group(2))
        for vector in re.finditer(
            r"(\w+)\s*=\s*new Vector3\(\s*(-?[\d.]+)f\s*,\s*(-?[\d.]+)f\s*,\s*(-?[\d.]+)f\s*\)",
            body,
        ):
            preset.vectors[vector.group(1)] = (
                float(vector.group(2)),
                float(vector.group(3)),
                float(vector.group(4)),
            )
        presets[name] = preset
    return presets


def parse_bone_names(source: str) -> list[str]:
    text = _strip_comments(source)
    match = re.search(r"public static readonly string\[\] All\s*=\s*\{(.*?)\};", text, flags=re.S)
    if match is None:
        raise ValueError("HumanoidBones.All not found")
    # The array holds the const-string identifiers themselves (Hips, Spine, ...).
    names = re.findall(r"[A-Za-z_]\w*", match.group(1))
    if not names:
        raise ValueError("HumanoidBones.All parsed empty")
    return names


def parse_runtime_names(source: str) -> dict[str, str]:
    """const identifier -> the string the C# skeleton is actually built under.

    ``HumanoidBones.All`` lists identifiers (``UpperArmLeft``) but each bone is
    instantiated from its const VALUE (``"UpperArm_L"``). Anything that crosses
    into the FBX — armature bones, vertex groups — must use the values, or
    Unity's loader cannot map a single side-suffixed weight onto the skeleton.
    """
    text = _strip_comments(source)
    pairs = dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)";', text))
    if not pairs:
        raise ValueError("HumanoidBones const strings not found")
    return pairs


def parse_parents(source: str) -> dict[str, str | None]:
    """ParentOf's switch: case groups map to a return, including the one ternary."""
    text = _strip_comments(source)
    match = re.search(
        r"public static string ParentOf\(string bone\)\s*\{(.*?)\n        \}",
        text,
        flags=re.S,
    )
    if match is None:
        raise ValueError("HumanoidBones.ParentOf not found")
    body = match.group(1)

    parents: dict[str, str | None] = {}
    # A case GROUP spans several `case HumanoidBones.X:` labels before the one
    # `return`, so labels accumulate across chunks until a return is seen.
    pending: list[str] = []
    for chunk in re.split(r"\bcase\s+", body)[1:]:
        pending.extend(re.findall(r"(\w+)\s*:", chunk.split("return", 1)[0]))
        ret = re.search(r"return\s+(.*?);", chunk, flags=re.S)
        if ret is None:
            continue
        expr = ret.group(1).strip()
        if expr == "null":
            for label in pending:
                parents[label] = None
        elif expr.startswith("bone =="):
            # `bone == HumanoidBones.A ? HumanoidBones.B : HumanoidBones.C`
            cond = re.match(
                r"bone\s*==\s*(\w+)\s*\?\s*(\w+)\s*:\s*(\w+)",
                expr,
            )
            if cond is None:
                raise ValueError(f"unparsed ternary in ParentOf: {expr}")
            a, b, c = cond.groups()
            for label in pending:
                parents[label] = b if label == a else c
        else:
            plain = re.fullmatch(r"(\w+)", expr)
            if plain is None:
                raise ValueError(f"unparsed return in ParentOf: {expr}")
            for label in pending:
                parents[label] = plain.group(1)
        pending = []
    if pending:
        raise ValueError(f"case labels with no return: {pending}")
    return parents


def rest_position(bone: str, parents: dict[str, str | None], preset: Preset) -> tuple[float, float, float]:
    """Walk LocalPosition up the chain, exactly as HumanoidProportions.RestPosition does."""
    x = y = z = 0.0
    current: str | None = bone
    guard = 0
    while current is not None:
        lx, ly, lz = local_position(current, preset)
        x, y, z = x + lx, y + ly, z + lz
        current = parents[current]
        guard += 1
        if guard > 32:
            raise ValueError("bone hierarchy has a cycle")
    return (x, y, z)


def local_position(bone: str, preset: Preset) -> tuple[float, float, float]:
    """HumanoidProportions.LocalPosition, derived cases included."""
    table = {
        "Hips": "hips", "Spine": "spine", "Chest": "chest", "Neck": "neck", "Head": "head",
        "Shoulder": "shoulder", "UpperArm": "upperArm", "Forearm": "forearm", "Hand": "hand",
        "Thigh": "thigh", "Shin": "shin", "Foot": "foot",
    }
    if bone in table:
        return preset.vectors[table[bone]]

    # Mirrored left-side offsets.
    if bone in ("ShoulderLeft", "UpperArmLeft", "ThighLeft"):
        base = preset.vectors[table[bone[:-4]]]
        return (-base[0], base[1], base[2])
    if bone in ("ShoulderRight", "UpperArmRight", "ThighRight"):
        return preset.vectors[table[bone[:-5]]]
    if bone in ("ForearmLeft", "ForearmRight", "HandLeft", "HandRight",
                "ShinLeft", "ShinRight", "FootLeft", "FootRight"):
        base = bone[:-4] if bone.endswith("Left") else bone[:-5]
        return preset.vectors[table[base]]

    head_length = preset.scalars["headLength"]
    head_radius = preset.scalars["headRadius"]
    hand_y = abs(preset.vectors["hand"][1])
    if bone == "Jaw":
        return (0.0, -head_length * 0.30, head_radius * 0.16)
    if bone == "EyeLeft":
        return (-head_radius * 0.36, -head_length * 0.02, head_radius * 0.70)
    if bone == "EyeRight":
        return (head_radius * 0.36, -head_length * 0.02, head_radius * 0.70)
    if bone == "LidLeft":
        return (-head_radius * 0.36, head_length * 0.055, head_radius * 0.74)
    if bone == "LidRight":
        return (head_radius * 0.36, head_length * 0.055, head_radius * 0.74)
    if bone in ("FingersLeft", "FingersRight"):
        return (0.0, -hand_y * 0.42, hand_y * 0.10)
    raise KeyError(f"unknown bone {bone}")


class Rig:
    """Everything a build script needs, parsed once from the C# contract."""

    def __init__(self, source: str | None = None):
        text = source if source is not None else RIG_FILE.read_text(encoding="utf-8")
        self.presets = parse_presets(text)
        self.bones = parse_bone_names(text)
        self.parents = parse_parents(text)
        self.runtime_names = parse_runtime_names(text)
        missing = [b for b in self.bones if b not in self.parents]
        if missing:
            raise ValueError(f"ParentOf has no entry for {missing}")
        unknown = [b for b in self.parents if b not in self.bones]
        if unknown:
            raise ValueError(f"ParentOf names bones outside All: {unknown}")
        no_value = [b for b in self.bones if b not in self.runtime_names]
        if no_value:
            raise ValueError(f"HumanoidBones const without a string value: {no_value}")
        for bone in self.bones:
            value = self.runtime_names[bone]
            sided = value != bone
            if sided and not value.endswith(("_L", "_R")):
                raise ValueError(f"renamed bone {bone} -> {value} is not side-suffixed")
            if not sided and bone.endswith(("Left", "Right")):
                raise ValueError(f"sided bone {bone} kept its identifier as its value")

    def runtime_name(self, bone: str) -> str:
        """The name Unity's skeleton builds this bone under (value, not identifier)."""
        return self.runtime_names.get(bone, bone)

    def preset_for_role(self, role: str) -> Preset:
        return self.presets[ROLE_PRESETS[role]]

    def rest(self, bone: str, preset: Preset) -> tuple[float, float, float]:
        return rest_position(bone, self.parents, preset)


_DEFAULT_RIG: Rig | None = None


def runtime_name(bone: str) -> str:
    """Module-level identifier -> runtime value, parsed from HumanoidRig.cs once.

    For call sites that hold weights but not the parsed rig (the mesh writer's
    vertex groups, which are created from weight keys).
    """
    global _DEFAULT_RIG
    if _DEFAULT_RIG is None:
        _DEFAULT_RIG = Rig()
    return _DEFAULT_RIG.runtime_names.get(bone, bone)


def _sanity() -> None:
    rig = Rig()
    print(f"bones ({len(rig.bones)}): {', '.join(rig.bones)}")
    print(f"presets: {', '.join(rig.presets)}")
    p = rig.presets["Protagonist"]
    crown = rig.rest("Head", p)[1] + p.scalars["headLength"]
    ankle = rig.rest("FootLeft", p)[1]
    shoulder_width = p.vectors["shoulder"][0] * 2 + p.vectors["upperArm"][0] * 2
    print(f"Protagonist: crown={crown:.3f} (height {p.scalars['height']}) "
          f"ankle={ankle:.3f} (ankleHeight {p.scalars['ankleHeight']}) "
          f"shoulderSpan={shoulder_width:.3f}")
    assert abs(crown - p.scalars["height"]) <= 0.05, "crown must match declared height"
    assert abs(ankle - p.scalars["ankleHeight"]) <= 0.02, "ankle must match ankleHeight"
    for role, preset_name in ROLE_PRESETS.items():
        preset = rig.presets[preset_name]
        for bone in rig.bones:
            rig.rest(bone, preset)  # must not raise
    print("rig_source sanity: ok")


if __name__ == "__main__":
    _sanity()
