#!/usr/bin/env python3
"""Build Q's authored figure: round silhouette, buzz cut, olive jacket -> .blend + FBX.

    LD_LIBRARY_PATH=... python3 tools/character_pipeline/build_q.py

Identity follows Assets/Art/Characters/Q/Concept/design_dossier.md: almost
correct proportions with a slightly small head, a soft face with a double chin,
a flat buzz cut, a loose half-zipped olive jacket over a round belly, and
nothing carried — the classmate who leans in too close and talks too much.
Four submeshes: no bag, by the script ("Q carries nothing").
"""
from __future__ import annotations

import math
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
ROLE = "Q"
OUT_DIR = ROOT / "Assets" / "Art" / "Characters" / ROLE

HEAD = HeadStyle(
    eye_dy=0.06,
    brow_dy=0.140,
    nose_base_dy=-0.185,
    mouth_dy=-0.235,
    nose_reach=0.012,      # short, soft nose
    nose_width=0.013,
    brow_ridge=0.004,
    socket_depth=0.004,    # squint, not hollows
    cheekbone=0.001,       # round: no hollow under it
    temple_hollow=0.002,
    cheek_full=0.007,      # full cheeks
    chin_bump=0.004,
    jaw_taper=0.90,        # wide jaw
    jaw_forward=0.004,
    double_chin=0.011,     # the double chin reads from every angle
    occiput=0.003,
)

BODY = BodyStyle(
    neck_radius=0.053,
    torso_depth_scale=1.12,
    torso_width_scale=1.14,
    arm_upper=0.053,
    arm_elbow=0.044,
    arm_wrist=0.034,
    thigh=0.088,
    knee=0.062,
    ankle=0.041,
    belly=0.035,
)


def build_jacket(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Loose half-zipped jacket: round through the middle, hem at the hips."""
    depth = preset.scalars["chestDepth"] * body.torso_depth_scale
    shoulder_w = (preset.vectors["shoulder"][0] + preset.vectors["upperArm"][0] * 0.55) \
        * body.torso_width_scale
    hips_y = rig.rest("Hips", preset)[1]
    chest_y = rig.rest("Chest", preset)[1]
    spine_y = rig.rest("Spine", preset)[1]
    neck_y = rig.rest("Neck", preset)[1]

    torso_rings(
        b, rig, preset, body,
        rings=[
            (hips_y - 0.03, shoulder_w * 0.99, depth * 1.14, 0.004,
             blend("Hips", "Spine", 0.66)),
            (hips_y + 0.09, shoulder_w * 1.02, depth * 1.16, 0.010,
             blend("Hips", "Spine", 0.52)),
            (spine_y, shoulder_w * 1.04, depth * 1.22, 0.014,
             blend("Spine", "Hips", 0.55)),
            (chest_y, shoulder_w * 1.06, depth * 1.24, 0.008,
             blend("Chest", "Spine", 0.62)),
            (chest_y + 0.09, shoulder_w * 1.02, depth * 1.16, 0.0,
             blend("Chest", "Neck", 0.70)),
            (neck_y + 0.045, shoulder_w * 0.66, depth * 0.96, -0.004,
             blend("Chest", "Neck", 0.75)),
        ],
        region="CoatTorso", sides=18, cap_start=True, cap_end=True)

    # The soft belly that pushes the zip out — low and forward, Spine-dominant.
    b.begin_surface("Coat")
    b.add_ellipsoid((0.0, spine_y + 0.01, depth * 0.60),
                    (shoulder_w * 0.62, 0.13, depth * 0.66), 18, 12,
                    blend("Spine", "Hips", 0.72), "CoatTorso")

    # Sleeves to the wrist with ribbed cuffs.
    build_arm_tube(b, rig, preset, body, region="Sleeves", radius_scale=1.06, end="wrist")
    for suffix in ("Left", "Right"):
        wrist = rig.rest("Hand" + suffix, preset)
        b.add_tube(
            [(wrist[0], wrist[1] + 0.034, wrist[2]),
             (wrist[0], wrist[1] + 0.004, wrist[2])],
            [body.arm_wrist * 1.60, body.arm_wrist * 1.52],
            [blend("Forearm" + suffix, "Hand" + suffix, 0.6),
             blend("Forearm" + suffix, "Hand" + suffix, 0.55)],
            14, "Cuffs", cap_start=False, cap_end=False)

    # Half-zip: the placket strip and its pull, shirt surface between the lapels.
    b.begin_surface("Shirt")
    b.add_quad((0.0, chest_y + 0.045, depth * 0.64 + 0.024),
               (1.0, 0.0, 0.0), (0.0, 1.0, 0.10),
               0.016, 0.135, blend("Chest", "Spine", 0.7), "ShirtFront", lift=0.002)
    b.add_box((0.0, chest_y + 0.155, depth * 0.64 + 0.030),
              (0.007, 0.011, 0.004), (0, 0, 0), single("Chest"), "Buttons")
    # Collar tabs at the neck.
    for sign in (-1, 1):
        b.add_quad((sign * 0.040, neck_y + 0.014, depth * 0.54 + 0.018),
                   (sign * 0.9, 0.28, 0.0), (0.0, -0.35, 1.0),
                   0.032, 0.034, single("Chest"), "CollarTabs", lift=0.004)


def build_hair(b: PartBuilder, rig, preset) -> None:
    """A tight buzz cut: skull-hugging shell with a clean hairline, square at the top."""
    b.begin_surface("Hair")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    head_weight = single("Head")

    segs, rings = 32, 12
    v_top, v_cut = 1.0, 0.60
    rx, ry, rz = radius * 1.03, 0.5 * length * 1.02, radius * 1.07
    grid: list[list[int]] = []
    for r in range(rings + 1):
        v = v_cut + (v_top - v_cut) * r / rings
        row = []
        for s in range(segs):
            u = s / segs
            theta = u * 2 * math.pi
            phi = (1.0 - v) * math.pi
            # A buzz cut is not a smooth cap: flatten the crown a little.
            crown_flat = 1.0 - 0.10 * max(0.0, (v - 0.80) / 0.20)
            pos = (cx + math.sin(phi) * math.cos(theta) * rx,
                   cy + math.cos(phi) * ry * crown_flat,
                   cz + math.sin(phi) * math.sin(theta) * rz)
            row.append(b._vert(pos, (u, v), "HairMass", head_weight))
        grid.append(row)
    for r in range(len(grid) - 1):
        for s in range(segs):
            nxt = (s + 1) % segs
            a, b1 = grid[r][s], grid[r][nxt]
            c, d = grid[r + 1][s], grid[r + 1][nxt]
            b._face([a, c, d, b1], [b.uvs[a], b.uvs[c], b.uvs[d], b.uvs[b1]], "HairMass")
    crown = b._vert((cx, cy + ry * 0.90, cz), (0.5, 1.0), "HairMass", head_weight)
    for s in range(segs):
        nxt = (s + 1) % segs
        b._face([crown, grid[-1][s], grid[-1][nxt]],
                [(0.5, 1.0), b.uvs[grid[-1][s]], b.uvs[grid[-1][nxt]]], "HairMass")

    # Two flat slabs keep the silhouette honest from the front and the three-quarter.
    eye_y = cy + HEAD.eye_dy * length
    b.add_quad((cx - 0.012, eye_y + 0.048, cz + radius * 0.92),
               (1.0, 0.0, 0.18), (0.0, -0.5, 1.0),
               0.055, 0.016, head_weight, "HairStrands", lift=0.003)
    b.add_quad((cx + 0.030, eye_y + 0.052, cz + radius * 0.88),
               (0.95, -0.2, 0.2), (0.1, -0.6, 0.9),
               0.030, 0.013, head_weight, "HairStrands", lift=0.003)


def construct() -> tuple[PartBuilder, rig_source.Rig, object]:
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
    build_hair(b, rig, preset)
    return b, rig, preset


def main() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)

    builder, rig, preset = construct()
    validate_bone_names(builder, rig)
    armature = build_armature(ROLE, rig, preset)
    mesh_obj = builder.to_blender_mesh(ROLE, armature)

    surfaces = builder.surfaces_used()
    assert surfaces == ["Skin", "Hair", "Coat", "Shirt"], surfaces
    tris = sum(max(0, len(f.verts) - 2) for f in builder.faces)
    assert tris > 800, f"too few triangles: {tris}"
    for weights in builder.weights:
        assert abs(sum(weights.values()) - 1.0) < 1e-4
        assert len(weights) <= 4
    print(f"{ROLE}: {len(builder.verts)} verts, {len(builder.faces)} faces, {tris} tris")
    print(f"  surfaces: {surfaces}")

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
