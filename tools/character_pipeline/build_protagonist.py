#!/usr/bin/env python3
"""Build the protagonist's authored figure: sculpted mesh + rig -> .blend + FBX.

    LD_LIBRARY_PATH=... python3 tools/character_pipeline/build_protagonist.py

The result is what ``AuthoredFigureMesh`` loads in the editor: one mesh with
Skin / Hair / Coat / Shirt / Bag submeshes in ``CharacterSurface`` order, UVs
inside their atlas regions, analytic weights over the 26-bone Unity skeleton,
and the face *ink* left for the loader to place against the real triangles
(the drawn-face house style — see AuthoredFigureMesh.cs).

Identity follows the concept dossier in
Assets/Art/Characters/Protagonist/Concept/design_dossier.md: gaunt adult,
irregular spike hair that needs a cut, worn brown jacket with a flared skirt,
navy canvas bag across the right shoulder.
"""
from __future__ import annotations

import math
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy  # noqa: E402

import rig_source  # noqa: E402
from build_lib import (PartBuilder, blend, build_armature,  # noqa: E402
                       export_fbx, save_blend, single, validate_bone_names)
from common import (BodyStyle, HeadStyle, build_arm_tube, build_feet,  # noqa: E402
                    build_head, build_hands, build_legs_skin, build_trousers,
                    build_torso_skin, build_arms_skin, skull_center, torso_rings)

ROOT = Path(__file__).resolve().parents[2]
ROLE = "Protagonist"
OUT_DIR = ROOT / "Assets" / "Art" / "Characters" / ROLE


# --------------------------------------------------------------------------- styles

HEAD = HeadStyle(
    eye_dy=0.06,
    brow_dy=0.145,
    nose_base_dy=-0.185,
    mouth_dy=-0.24,
    nose_reach=0.017,
    nose_width=0.0105,
    brow_ridge=0.005,
    socket_depth=0.008,      # tired hollows
    cheekbone=0.005,         # gaunt, prominent
    temple_hollow=0.006,
    chin_bump=0.007,
    jaw_taper=0.76,
    jaw_forward=0.006,
    occiput=0.004,
)

BODY = BodyStyle(
    neck_radius=0.044,
    torso_depth_scale=1.0,
    arm_upper=0.046,
    arm_elbow=0.037,
    arm_wrist=0.029,
    thigh=0.072,
    knee=0.050,
    ankle=0.035,
)


# --------------------------------------------------------------------------- garments

def build_jacket(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Worn brown jacket: body + flared coat-skirt + collar, lapels, cuffs, sleeve band."""
    depth = preset.scalars["chestDepth"]
    shoulder_w = preset.vectors["shoulder"][0] + preset.vectors["upperArm"][0] * 0.55
    hips_y = rig.rest("Hips", preset)[1]
    chest_y = rig.rest("Chest", preset)[1]
    neck_y = rig.rest("Neck", preset)[1]

    # Body of the jacket, hem just below the hips, collar at the neck.
    torso_rings(
        b, rig, preset, body,
        rings=[
            (hips_y - 0.02, shoulder_w * 0.92, depth * 1.16, 0.0,
             blend("Hips", "Spine", 0.62)),
            (hips_y + 0.10, shoulder_w * 0.88, depth * 1.12, 0.0,
             blend("Hips", "Spine", 0.50)),
            (rig.rest("Spine", preset)[1], shoulder_w * 0.84, depth * 1.14, 0.0,
             blend("Spine", "Chest", 0.50)),
            (chest_y, shoulder_w * 0.94, depth * 1.20, 0.0,
             blend("Chest", "Spine", 0.62)),
            (chest_y + 0.10, shoulder_w * 0.96, depth * 1.16, 0.0,
             blend("Chest", "Neck", 0.70)),
            (neck_y + 0.05, shoulder_w * 0.62, depth * 0.95, -0.005,
             blend("Chest", "Neck", 0.75)),
        ],
        region="CoatTorso", sides=18, cap_start=True, cap_end=True)

    # Coat-skirt: the flared hem below the hips (Skirt region, torso weights).
    torso_rings(
        b, rig, preset, body,
        rings=[
            (hips_y - 0.02, shoulder_w * 0.92, depth * 1.14, 0.0,
             blend("Hips", "Spine", 0.66)),
            (hips_y - 0.14, shoulder_w * 0.98, depth * 1.16, 0.0,
             blend("Hips", "Spine", 0.78)),
            (hips_y - 0.34, shoulder_w * 1.06, depth * 1.18, 0.0,
             blend("Hips", "Spine", 0.85)),
        ],
        region="Skirt", sides=18, cap_start=False, cap_end=False)

    # Sleeves down to the wrists, plus a cuff ring at each wrist.
    build_arm_tube(b, rig, preset, body, region="Sleeves", radius_scale=1.0, end="wrist")
    for suffix in ("Left", "Right"):
        wrist = rig.rest("Hand" + suffix, preset)
        b.add_tube(
            [(wrist[0], wrist[1] + 0.030, wrist[2]),
             (wrist[0], wrist[1] + 0.008, wrist[2])],
            [body.arm_wrist * 1.55, body.arm_wrist * 1.50],
            [blend("Forearm" + suffix, "Hand" + suffix, 0.6),
             blend("Forearm" + suffix, "Hand" + suffix, 0.55)],
            14, "Cuffs", cap_start=False, cap_end=False)

    # The muted brick band on the right upper arm only (38% shoulder -> elbow).
    upper_r = rig.rest("UpperArmRight", preset)
    elbow_r = rig.rest("ForearmRight", preset)
    t = 0.38
    band_c = tuple([upper_r[i] + (elbow_r[i] - upper_r[i]) * t for i in range(3)])
    band_dir = tuple([elbow_r[i] - upper_r[i] for i in range(3)])
    b.add_tube(
        [(band_c[0] - band_dir[0] * 0.02, band_c[1] - band_dir[1] * 0.02,
          band_c[2] - band_dir[2] * 0.02),
         (band_c[0] + band_dir[0] * 0.02, band_c[1] + band_dir[1] * 0.02,
          band_c[2] + band_dir[2] * 0.02)],
        [body.arm_upper * 1.46, body.arm_upper * 1.46],
        [single("UpperArmRight"), single("UpperArmRight")],
        14, "Cuffs", cap_start=False, cap_end=False)

    # Jacket lapels framing the open shirt (Coat surface).
    b.begin_surface("Coat")
    chest_z = depth * 0.58
    for sign in (-1, 1):
        b.add_quad(
            (sign * shoulder_w * 0.30, chest_y + 0.075, chest_z + 0.028),
            (-sign * 0.62, -0.78, 0.06), (0.10, -0.08, 1.0),
            0.052, 0.135, blend("Chest", "Spine", 0.7), "Lapels", lift=0.0)

    # Shirt collar tabs and the open V of the shirt front (Shirt surface).
    b.begin_surface("Shirt")
    neck_z = depth * 0.50
    for sign in (-1, 1):
        b.add_quad(
            (sign * 0.036, neck_y + 0.012, neck_z + 0.020),
            (sign * 0.9, 0.30, 0.0), (0.0, -0.35, 1.0),
            0.030, 0.036, single("Chest"), "CollarTabs", lift=0.004)
    # Shirt front wedge between the lapels.
    b.add_quad(
        (0.0, chest_y + 0.10, depth * 0.56 + 0.020),
        (1.0, 0.0, 0.0), (0.0, 1.0, 0.35),
        0.055, 0.115, blend("Chest", "Spine", 0.7), "ShirtFront", lift=0.002)
    # Two buttons down the placket.
    for dy in (0.155, 0.055):
        b.add_box((0.0, chest_y + dy, depth * 0.56 + 0.030),
                  (0.006, 0.006, 0.003), (0, 0, 0),
                  single("Chest"), "Buttons")


def build_bag(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Navy canvas messenger bag: strap over the right shoulder to the left hip."""
    del body
    depth = preset.scalars["chestDepth"]
    chest_y = rig.rest("Chest", preset)[1]
    shoulder_y = rig.rest("Neck", preset)[1]
    shoulder_w = preset.vectors["shoulder"][0]

    b.begin_surface("Bag")
    # Strap: from the top of the right shoulder, across the chest, to the left hip.
    # The strap rides ON the coat: its z follows the coat's front ellipse
    # (a path inside the jacket renders as a strap nobody can see).
    hips_y = rig.rest("Hips", preset)[1]
    strap_pts = [
        (shoulder_w * 0.72, shoulder_y + 0.035, 0.015),
        (shoulder_w * 0.52, chest_y + 0.13, depth * 1.05),
        (shoulder_w * 0.09, chest_y + 0.02, depth * 1.24),
        (-shoulder_w * 0.48, chest_y - 0.11, depth * 1.14),
        (-shoulder_w * 0.85, hips_y + 0.06, depth * 0.62),
        (-shoulder_w * 0.99, hips_y + 0.075, -0.030),
    ]
    strap_w = [
        blend("Chest", "ShoulderRight", 0.62),
        blend("Chest", "Spine", 0.62),
        blend("Chest", "Spine", 0.62),
        blend("Spine", "Chest", 0.58),
        blend("Spine", "Hips", 0.55),
        blend("Spine", "Hips", 0.55),
    ]
    b.add_tube(strap_pts, [0.015, 0.017, 0.017, 0.017, 0.017, 0.016], strap_w,
               8, "Bag", cap_start=True, cap_end=True, squash=(1.0, 0.45))

    # Bag body resting against the left hip, angled with the strap.
    b.add_box((-shoulder_w * 1.02, rig.rest("Hips", preset)[1] - 0.03, -0.048),
              (0.048, 0.105, 0.062),
              (math.radians(4), math.radians(-8), math.radians(6)),
              blend("Spine", "Hips", 0.55), "Bag")

    # Buckle on the strap at the chest (Shirt surface, Buttons region).
    b.begin_surface("Shirt")
    b.add_box((shoulder_w * 0.28, chest_y + 0.05, depth * 0.55 + 0.010),
              (0.011, 0.014, 0.005), (0, math.radians(-32), 0),
              blend("Chest", "Spine", 0.7), "Buttons")


def build_hair(b: PartBuilder, rig, preset) -> None:
    """Irregular spikes that need a cut: a scalp cap plus a seeded field of locks."""
    b.begin_surface("Hair")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    head_weight = single("Head")
    rng = random.Random(20261208)  # deterministic: re-runs rebuild the same head

    # Scalp cap: upper shell of the skull, cut at the hairline (above the brow).
    segs, rings = 32, 12
    v_top, v_cut = 1.0, 0.56
    rx, ry, rz = radius * 1.05, 0.5 * length * 1.03, radius * 1.10
    grid: list[list[int]] = []
    for r in range(rings + 1):
        v = v_cut + (v_top - v_cut) * r / rings
        row = []
        for s in range(segs):
            u = s / segs
            theta = u * 2 * math.pi
            phi = (1.0 - v) * math.pi
            pos = (cx + math.sin(phi) * math.cos(theta) * rx,
                   cy + math.cos(phi) * ry,
                   cz + math.sin(phi) * math.sin(theta) * rz)
            row.append(b._vert(pos, (u, v), "HairMass", head_weight))
        grid.append(row)
    for r in range(len(grid) - 1):
        for s in range(segs):
            nxt = (s + 1) % segs
            a, b1 = grid[r][s], grid[r][nxt]
            c, d = grid[r + 1][s], grid[r + 1][nxt]
            b._face([a, c, d, b1], [b.uvs[a], b.uvs[c], b.uvs[d], b.uvs[b1]], "HairMass")
    # Close the crown.
    crown = b._vert((cx, cy + ry, cz), (0.5, 1.0), "HairMass", head_weight)
    for s in range(segs):
        nxt = (s + 1) % segs
        b._face([crown, grid[-1][s], grid[-1][nxt]],
                [(0.5, 1.0), b.uvs[grid[-1][s]], b.uvs[grid[-1][nxt]]], "HairMass")

    # Spike field: uneven lengths, angles and starts — the "needs a cut" silhouette.
    spikes = 44
    for i in range(spikes):
        u = rng.random()
        v = 0.58 + rng.random() * 0.40
        theta = u * 2 * math.pi
        phi = (1.0 - v) * math.pi
        dir_out = (math.sin(phi) * math.cos(theta),
                   math.cos(phi),
                   math.sin(phi) * math.sin(theta))
        base = (cx + dir_out[0] * rx * 0.98,
                cy + dir_out[1] * ry * 0.98,
                cz + dir_out[2] * rz * 0.98)
        # Bias the direction upward and slightly outward: standing-up spikes.
        tip_dir = (dir_out[0] * 0.55 + rng.uniform(-0.35, 0.35),
                   abs(dir_out[1]) * 0.7 + 0.55 + rng.uniform(-0.15, 0.35),
                   dir_out[2] * 0.55 + rng.uniform(-0.35, 0.35))
        norm = math.sqrt(sum(c * c for c in tip_dir))
        tip_dir = tuple(c / norm for c in tip_dir)
        length_i = 0.030 + rng.random() * 0.042
        half_w = 0.0075 + rng.random() * 0.006
        from mathutils import Vector
        quat = Vector(tip_dir).to_track_quat("Z", "Y")
        euler = quat.to_euler()
        centre = (base[0] + tip_dir[0] * length_i * 0.5,
                  base[1] + tip_dir[1] * length_i * 0.5,
                  base[2] + tip_dir[2] * length_i * 0.5)
        b.add_box(centre, (half_w, half_w * 0.8, length_i * 0.5),
                  (euler.x, euler.y, euler.z), head_weight, "HairMass")

    # Asymmetric fringe: two unequal slabs over the forehead (HairStrands).
    eye_y = cy + HEAD.eye_dy * length
    b.add_quad((cx - 0.026, eye_y + 0.035, cz + radius * 0.86),
               (1.0, 0.15, 0.35), (0.1, -0.9, 0.3),
               0.048, 0.030, head_weight, "HairStrands", lift=0.004)
    b.add_quad((cx + 0.034, eye_y + 0.042, cz + radius * 0.84),
               (1.0, -0.35, 0.30), (-0.1, -0.88, 0.35),
               0.030, 0.024, head_weight, "HairStrands", lift=0.004)


def build_eye_hollow(b: PartBuilder, rig, preset) -> None:
    """The sunk hollow under the right eye — Shirt-surface volume, Head-weighted.

    Same volume the procedural builder adds; it lives in the mesh (not in the
    ink) so the face keeps its tired depth from every angle.
    """
    b.begin_surface("Shirt")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    eye_y = cy + HEAD.eye_dy * length
    face_z = cz + radius * 0.90
    b.add_ellipsoid((cx + 0.034, eye_y - 0.012, face_z - 0.010),
                    (0.016, 0.010, 0.010), 14, 10, single("Head"), "FaceMarks")
    # The lower-lid crescent under the left eye keeps a shallower dent too.
    b.add_ellipsoid((cx - 0.034, eye_y - 0.014, face_z - 0.012),
                    (0.013, 0.007, 0.008), 14, 10, single("Head"), "FaceMarks")


# --------------------------------------------------------------------------- driver

def construct() -> PartBuilder:
    rig = rig_source.Rig()
    preset = rig.preset_for_role(ROLE)
    b = PartBuilder()

    build_head(b, rig, preset, HEAD, BODY)
    build_torso_skin(b, rig, preset, BODY)
    build_arms_skin(b, rig, preset, BODY)
    build_hands(b, rig, preset, BODY)
    build_legs_skin(b, rig, preset, BODY)
    build_feet(b, rig, preset, BODY)

    build_trousers(b, rig, preset, BODY)
    build_jacket(b, rig, preset, BODY)
    build_bag(b, rig, preset, BODY)
    build_hair(b, rig, preset)
    build_eye_hollow(b, rig, preset)
    return b, rig, preset


def main() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)

    builder, rig, preset = construct()
    validate_bone_names(builder, rig)
    armature = build_armature(ROLE, rig, preset)
    mesh_obj = builder.to_blender_mesh(ROLE, armature)

    # Builder-level assertions: the contracts the loader and tests rely on.
    surfaces = builder.surfaces_used()
    assert surfaces == ["Skin", "Hair", "Coat", "Shirt", "Bag"], surfaces
    tris = sum(max(0, len(f.verts) - 2) for f in builder.faces)
    assert tris > 800, f"too few triangles: {tris}"
    for weights in builder.weights:
        assert abs(sum(weights.values()) - 1.0) < 1e-4
        assert len(weights) <= 4
    print(f"{ROLE}: {len(builder.verts)} verts, {len(builder.faces)} faces, {tris} tris")
    print(f"  surfaces: {surfaces}")
    print(f"  regions: {[c[0] for c in builder.claims]}")

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    fbx_path = OUT_DIR / "Models" / f"{ROLE}.fbx"
    blend_path = OUT_DIR / "Blender" / f"{ROLE}.blend"
    fbx_path.parent.mkdir(parents=True, exist_ok=True)
    blend_path.parent.mkdir(parents=True, exist_ok=True)
    export_fbx(str(fbx_path), [mesh_obj, armature])
    save_blend(str(blend_path))
    print(f"  wrote {fbx_path.relative_to(ROOT)} ({fbx_path.stat().st_size} bytes)")
    print(f"  wrote {blend_path.relative_to(ROOT)} ({blend_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
