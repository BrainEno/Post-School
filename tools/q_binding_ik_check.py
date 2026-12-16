#!/usr/bin/env python3
"""Offline binding and IK audit for the newly integrated Q figure.

The owner clarified that "I A" means IK (inverse kinematics). This gate therefore
does two different things and keeps their verdicts separate:

1. **Binding** — re-read Q's committed runtime figure bytes and prove that its
   26 canonical bones carry normalised, mirrored, anatomically ordered weights
   over the mesh, and that every bone name used by the authored FK clips exists
   in the same skeleton the mesh was bound to.
2. **IK** — look for an actual IK solver in the runtime assembly. At present Q
   is animated by authored forward-kinematics clips (`HumanoidClip` →
   `HumanoidAnimator`); foot planting is checked by `tools/gait_check.py`, not
   solved at runtime. This tool reports that honestly instead of calling FK
   clips "IK-correct". Pass `--require-ik` to fail until a real solver exists.

A PASS here is a statement about bytes, rig names and source code. It is not a
Unity compile, a Player build, or a visual judgement of skin deformation.
"""
from __future__ import annotations

import argparse
import math
import re
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "tools" / "character_pipeline"))

import rig_source  # noqa: E402
import runtime_figure_check as figure_check  # noqa: E402

Q_ASSET = ROOT / "Assets" / "Resources" / "Character" / "Figures" / "Q.bytes"
RIG_FILE = ROOT / "Assets" / "Scripts" / "Character" / "HumanoidRig.cs"
CLIP_FILES = (
    ROOT / "Assets" / "Scripts" / "Character" / "HumanoidPose.cs",
    ROOT / "Assets" / "Scripts" / "Character" / "HumanoidClip.cs",
    ROOT / "Assets" / "Scripts" / "Character" / "HumanoidAnimator.cs",
)
BOOTSTRAP = ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeSceneBootstrap.cs"
SCRIPT_DIR = ROOT / "Assets" / "Scripts"

# Real Unity / Animation Rigging IK APIs, not the word "constraint" in a comment.
IK_PATTERNS = (
    re.compile(r"\bOnAnimatorIK\s*\("),
    re.compile(r"\.SetIK(?:Position|Rotation|PositionWeight|RotationWeight)\s*\("),
    re.compile(r"\.SetLookAt(?:Position|Weight)\s*\("),
    re.compile(r"UnityEngine\.Animations\.Rigging"),
    re.compile(r"\bTwoBoneIKConstraint\b"),
    re.compile(r"\b(?:CCDIK|FABRIK|AimConstraint)\b"),
)

# Bones that are driven by the face-ink driver, not by skinned mesh weights.
NO_WEIGHT_BONES = {"Eye_L", "Eye_R", "Lid_L", "Lid_R"}

Q_CLIP_METHODS = (
    "ClassmateIdle",
    "ClassmateTurnBeat",
    "ClassmateAwayBeat",
    "ClassmateGlanceBeat",
    "ClassmateWalk",
    "Walk",
)

MIRROR_PAIRS = (
    ("Shoulder_L", "Shoulder_R"),
    ("UpperArm_L", "UpperArm_R"),
    ("Forearm_L", "Forearm_R"),
    ("Hand_L", "Hand_R"),
    ("Fingers_L", "Fingers_R"),
    ("Thigh_L", "Thigh_R"),
    ("Shin_L", "Shin_R"),
    ("Foot_L", "Foot_R"),
)

# Anatomical chains, ordered from high to low in figure space. A bone's weighted
# centroid is the mesh it actually moves; if this order inverts, the skin was
# bound to the wrong part of the rig even when every name and CRC is correct.
VERTICAL_CHAINS = (
    ("Head", "Jaw", "Neck", "Chest", "Spine", "Hips"),
    ("Shoulder_L", "UpperArm_L", "Forearm_L", "Hand_L", "Fingers_L"),
    ("Shoulder_R", "UpperArm_R", "Forearm_R", "Hand_R", "Fingers_R"),
    ("Thigh_L", "Shin_L", "Foot_L"),
    ("Thigh_R", "Shin_R", "Foot_R"),
)


class CheckError(ValueError):
    pass


@dataclass(frozen=True)
class BoneMass:
    name: str
    mass: float
    vertices: int
    centroid: tuple[float, float, float]


def parse_q_asset(path: Path) -> figure_check.ParsedAsset:
    if not path.exists():
        raise CheckError(f"Q runtime figure asset is missing: {path}")
    return figure_check.parse_asset("Q", path.read_bytes())


def canonical_names() -> tuple[str, ...]:
    rig = rig_source.Rig(RIG_FILE.read_text(encoding="utf-8"))
    return tuple(rig.runtime_name(bone) for bone in rig.bones)


def check_weights(asset: figure_check.ParsedAsset, expected: tuple[str, ...]) -> dict[str, BoneMass]:
    if tuple(asset.bone_names) != expected:
        raise CheckError("Q's runtime bone table does not match HumanoidRig.cs / HumanoidBones.All.")
    if len(asset.vertices) != len(asset.weights):
        raise CheckError("Q has a different number of vertices and weight records.")

    masses: dict[str, list[float]] = defaultdict(float)
    centroids: dict[str, list[float]] = defaultdict(lambda: [0.0, 0.0, 0.0])
    counts: dict[str, int] = defaultdict(int)

    for vertex_index, (vertex, influences) in enumerate(zip(asset.vertices, asset.weights)):
        total = 0.0
        for bone_index, weight in influences:
            if bone_index >= len(asset.bone_names):
                raise CheckError(f"vertex {vertex_index} names bone index {bone_index}, outside the 26-bone table.")
            if not math.isfinite(weight) or weight < -1e-6:
                raise CheckError(f"vertex {vertex_index} has an invalid bone weight {weight}.")
            if weight <= 1e-6:
                continue
            name = asset.bone_names[bone_index]
            total += weight
            masses[name] += weight
            counts[name] += 1
            for axis in range(3):
                centroids[name][axis] += vertex[axis] * weight
        if abs(total - 1.0) > 0.002:
            raise CheckError(f"vertex {vertex_index} has weights summing to {total:.6f}, not 1.")

    result: dict[str, BoneMass] = {}
    for name in asset.bone_names:
        mass = masses[name]
        if name in NO_WEIGHT_BONES:
            continue
        if mass < 5.0 or counts[name] < 10:
            raise CheckError(
                f"bone {name} has too little weighted geometry (mass {mass:.1f}, {counts[name]} vertices); "
                "an empty bone in a skinned mesh is a binding failure."
            )
        centroid = tuple(value / mass for value in centroids[name])
        result[name] = BoneMass(name, mass, counts[name], centroid)
    return result


def check_mirrors(masses: dict[str, BoneMass]) -> int:
    for left, right in MIRROR_PAIRS:
        if left not in masses or right not in masses:
            raise CheckError(f"mirrored pair {left}/{right} is missing a weighted bone.")
        a, b = masses[left], masses[right]
        if abs(a.mass - b.mass) > max(0.5, 0.01 * max(a.mass, b.mass)):
            raise CheckError(f"mirrored pair {left}/{right} has unequal weight mass: {a.mass:.2f} vs {b.mass:.2f}.")
        if abs(a.centroid[0] + b.centroid[0]) > 0.012:
            raise CheckError(f"mirrored pair {left}/{right} is not centred on opposite sides of the body.")
        if abs(a.centroid[1] - b.centroid[1]) > 0.012 or abs(a.centroid[2] - b.centroid[2]) > 0.012:
            raise CheckError(f"mirrored pair {left}/{right} has different heights or depths.")
    return len(MIRROR_PAIRS)


def check_chains(masses: dict[str, BoneMass]) -> int:
    checked = 0
    for chain in VERTICAL_CHAINS:
        for higher, lower in zip(chain, chain[1:]):
            if higher not in masses or lower not in masses:
                raise CheckError(f"anatomical chain {chain} is missing a weighted bone.")
            if masses[higher].centroid[1] <= masses[lower].centroid[1]:
                raise CheckError(
                    f"anatomical chain {chain}: {higher} ({masses[higher].centroid[1]:.3f} m) "
                    f"must sit above {lower} ({masses[lower].centroid[1]:.3f} m)."
                )
            checked += 1
    return checked


def check_rest_alignment(masses: dict[str, BoneMass]) -> float:
    """Compare limb weight centroids with the FK chain's own rest-position midpoints."""
    rig = rig_source.Rig(RIG_FILE.read_text(encoding="utf-8"))
    preset = rig.presets["Classmate"]
    worst = 0.0
    segments = (
        ("UpperArmLeft", "ForearmLeft", "UpperArm_L"),
        ("ForearmLeft", "HandLeft", "Forearm_L"),
        ("UpperArmRight", "ForearmRight", "UpperArm_R"),
        ("ForearmRight", "HandRight", "Forearm_R"),
        ("ThighLeft", "ShinLeft", "Thigh_L"),
        ("ShinLeft", "FootLeft", "Shin_L"),
        ("ThighRight", "ShinRight", "Thigh_R"),
        ("ShinRight", "FootRight", "Shin_R"),
    )
    for start, end, runtime_name in segments:
        a = rig.rest(start, preset)
        b = rig.rest(end, preset)
        expected_y = (a[1] + b[1]) / 2.0
        delta = abs(masses[runtime_name].centroid[1] - expected_y)
        worst = max(worst, delta)
        if delta > 0.08:
            raise CheckError(
                f"{runtime_name} weights are centred {delta:.3f} m away from the {start}→{end} rest segment; "
                "the mesh and the FK skeleton disagree about where the joint is."
            )
    return worst


def check_clip_bone_names() -> int:
    rig = rig_source.Rig(RIG_FILE.read_text(encoding="utf-8"))
    allowed = set(rig.bones)
    used: set[str] = set()
    for path in CLIP_FILES:
        text = path.read_text(encoding="utf-8")
        used.update(re.findall(r"HumanoidBones\.([A-Za-z_]\w*)", text))
    unknown = sorted(name for name in used if name not in allowed)
    if unknown:
        raise CheckError(f"authored FK clips name bones outside HumanoidRig.cs: {', '.join(unknown)}")

    clip_text = CLIP_FILES[1].read_text(encoding="utf-8")
    missing = [name for name in Q_CLIP_METHODS
               if not re.search(rf"public static HumanoidClip {re.escape(name)}\s*\(", clip_text)]
    if missing:
        raise CheckError("Q's clip library is missing: " + ", ".join(missing))

    bootstrap = BOOTSTRAP.read_text(encoding="utf-8")
    for field in ("_qIdleClip", "_qTurnClip", "_qAwayClip", "_qGlanceClip", "_qWalkClip"):
        if field not in bootstrap or f"{field} = HumanoidClips." not in bootstrap:
            raise CheckError(f"the classroom bootstrap does not build {field} from HumanoidClips.")
    if "HumanoidAnimator.Initialize" not in bootstrap and "_qAnimator.Initialize(_qFigure)" not in bootstrap:
        raise CheckError("Q's HumanoidAnimator is not initialised with the authored figure.")
    return len(used)


def find_ik_solvers() -> list[str]:
    hits: list[str] = []
    for path in sorted(SCRIPT_DIR.rglob("*.cs")):
        text = path.read_text(encoding="utf-8", errors="replace")
        for pattern in IK_PATTERNS:
            if pattern.search(text):
                hits.append(f"{path.relative_to(ROOT).as_posix()}: {pattern.pattern}")
                break
    return hits


def run(asset_path: Path, require_ik: bool) -> str:
    asset = parse_q_asset(asset_path)
    expected = canonical_names()
    masses = check_weights(asset, expected)
    mirrors = check_mirrors(masses)
    chain_links = check_chains(masses)
    worst_rest_delta = check_rest_alignment(masses)
    clip_bones = check_clip_bone_names()
    ik_hits = find_ik_solvers()

    if require_ik and not ik_hits:
        raise CheckError(
            "--require-ik was set, but the runtime assembly contains no IK solver. "
            "Q currently uses authored forward-kinematics clips; an IK correctness claim is not available."
        )

    triangles = len(asset.indices) // 3
    lines = [
        f"PASS Q binding: {len(asset.vertices)} verts / {triangles} tris / {len(asset.bone_names)} bones "
        f"/ {len(masses)} weighted bones",
        f"  weights: normalised, {mirrors} mirrored pairs, {chain_links} ordered chain links, "
        f"worst FK rest-segment delta {worst_rest_delta * 1000:.1f} mm",
        f"  clips: {clip_bones} canonical bone identifiers; Q idle / turn / away / glance / walk are wired to HumanoidAnimator",
        f"  IK solver: {len(ik_hits)} found" + (" (FK clips only; no IK correctness claim)" if not ik_hits else ""),
    ]
    for hit in ik_hits:
        lines.append("    " + hit)
    if not ik_hits:
        lines.append("  'I A' = IK (owner clarification): NOT IMPLEMENTED. Foot planting is authored FK, checked by tools/gait_check.py.")
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset", type=Path, default=Q_ASSET, help="override Q.bytes (tamper tests)")
    parser.add_argument("--require-ik", action="store_true", help="fail when no real IK solver is present")
    args = parser.parse_args()
    try:
        print(run(args.asset.resolve(), args.require_ik))
        return 0
    except (CheckError, figure_check.CheckError, OSError, UnicodeError, ValueError) as error:
        print(f"FAIL Q binding/IK: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
