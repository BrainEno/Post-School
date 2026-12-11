#!/usr/bin/env python3
"""Build N's authored figure: narrow shoulders, sage cardigan, cropped bob -> .blend + FBX.

    LD_LIBRARY_PATH=... python3 tools/character_pipeline/build_n.py

Identity follows Assets/Art/Characters/N/Concept/design_dossier.md: the young
substitute who is trying to appear in control — small head on narrow shoulders,
a cardigan whose hem hangs well below her hips (the EditMode hem test reads
exactly that), a cropped bob with a clean cut line, a resting face carried by
asymmetric brows and a mouth corner that turns down, and thin grey trousers
over flat shoes. Four submeshes: she carries nothing, and the script says so.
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
ROLE = "N"
OUT_DIR = ROOT / "Assets" / "Art" / "Characters" / ROLE

HEAD = HeadStyle(
    eye_dy=0.02,           # the eye line at 0.52 of face height (the band's number)
    brow_dy=0.145,
    nose_base_dy=-0.185,
    mouth_dy=-0.26,
    nose_reach=0.015,
    nose_width=0.011,
    brow_ridge=0.004,
    socket_depth=0.005,    # tired, not sunken
    cheekbone=0.003,
    temple_hollow=0.003,
    chin_bump=0.005,
    jaw_taper=0.80,
    jaw_forward=0.005,
    occiput=0.004,
)

BODY = BodyStyle(
    neck_radius=0.040,
    torso_depth_scale=0.98,
    torso_width_scale=0.97,
    arm_upper=0.040,
    arm_elbow=0.033,
    arm_wrist=0.026,
    thigh=0.066,
    knee=0.047,
    ankle=0.033,
)


def build_cardigan(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Sage cardigan: narrow at the shoulder, flared to a hem well below the hips."""
    depth = preset.scalars["chestDepth"] * body.torso_depth_scale
    shoulder_w = (preset.vectors["shoulder"][0] + preset.vectors["upperArm"][0] * 0.55) \
        * body.torso_width_scale
    hips_y = rig.rest("Hips", preset)[1]
    chest_y = rig.rest("Chest", preset)[1]
    spine_y = rig.rest("Spine", preset)[1]
    neck_y = rig.rest("Neck", preset)[1]

    # Body: the shoulder is narrow, the hip end already starts to swing out.
    torso_rings(
        b, rig, preset, body,
        rings=[
            (hips_y - 0.02, shoulder_w * 1.00, depth * 1.14, 0.0,
             blend("Hips", "Spine", 0.66)),
            (hips_y + 0.10, shoulder_w * 0.96, depth * 1.10, 0.0,
             blend("Hips", "Spine", 0.52)),
            (spine_y, shoulder_w * 0.94, depth * 1.10, 0.0,
             blend("Spine", "Chest", 0.55)),
            (chest_y, shoulder_w * 1.02, depth * 1.14, 0.0,
             blend("Chest", "Spine", 0.62)),
            (chest_y + 0.09, shoulder_w * 1.04, depth * 1.10, 0.0,
             blend("Chest", "Neck", 0.72)),
            (neck_y + 0.05, shoulder_w * 0.60, depth * 0.92, -0.004,
             blend("Chest", "Neck", 0.78)),
        ],
        region="CoatTorso", sides=18, cap_start=True, cap_end=True)

    # The hem: hips/spine-skinned rings reaching 15 cm below the hips — the
    # EditMode test reads the lowest torso-skinned Coat vertex, so the flare
    # has to hang there and stop well above the knee.
    torso_rings(
        b, rig, preset, body,
        rings=[
            (hips_y - 0.02, shoulder_w * 1.00, depth * 1.14, 0.0,
             blend("Hips", "Spine", 0.68)),
            (hips_y - 0.09, shoulder_w * 1.10, depth * 1.18, 0.0,
             blend("Hips", "Spine", 0.80)),
            (hips_y - 0.155, shoulder_w * 1.18, depth * 1.22, 0.0,
             blend("Hips", "Spine", 0.86)),
        ],
        region="Skirt", sides=18, cap_start=False, cap_end=False)

    # Sleeves with the cardigan's ribbed cuffs at the wrists.
    build_arm_tube(b, rig, preset, body, region="Sleeves", radius_scale=1.05, end="wrist")
    for suffix in ("Left", "Right"):
        wrist = rig.rest("Hand" + suffix, preset)
        b.add_tube(
            [(wrist[0], wrist[1] + 0.040, wrist[2]),
             (wrist[0], wrist[1] + 0.004, wrist[2])],
            [body.arm_wrist * 1.70, body.arm_wrist * 1.60],
            [blend("Forearm" + suffix, "Hand" + suffix, 0.6),
             blend("Forearm" + suffix, "Hand" + suffix, 0.55)],
            14, "Cuffs", cap_start=False, cap_end=False)

    # White shirt: collar tabs and the open V above the cardigan's zip.
    b.begin_surface("Shirt")
    for sign in (-1, 1):
        b.add_quad((sign * 0.034, neck_y + 0.016, depth * 0.56 + 0.020),
                   (sign * 0.9, 0.30, 0.0), (0.0, -0.35, 1.0),
                   0.030, 0.036, single("Chest"), "CollarTabs", lift=0.004)
    b.add_quad((0.0, chest_y + 0.10, depth * 0.58 + 0.020),
               (1.0, 0.0, 0.0), (0.0, 1.0, 0.30),
               0.045, 0.105, blend("Chest", "Spine", 0.7), "ShirtFront", lift=0.002)


def build_lenses(b: PartBuilder, rig, preset) -> None:
    """The half-lens volumes at each eye: shirt slot, head weight, a hair proud of the skin."""
    b.begin_surface("Shirt")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    eye_y = cy + HEAD.eye_dy * length
    eye_x = radius * 0.365
    face_z = cz + radius * 0.93
    for sign in (-1, 1):
        b.add_ellipsoid((cx + sign * eye_x, eye_y, face_z - 0.004),
                        (radius * 0.20, length * 0.019, 0.006), 14, 8,
                        single("Head"), "FaceMarks")


def build_hair(b: PartBuilder, rig, preset) -> None:
    """A cropped bob: shell hugging the skull, cut line above the jaw, uneven fringe."""
    b.begin_surface("Hair")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    head_weight = single("Head")

    segs, rings = 34, 16
    # The bob reaches lower than a cap: down past the ears at the back and sides.
    v_top, v_cut = 1.0, 0.30
    rx, ry, rz = radius * 1.05, 0.5 * length * 1.03, radius * 1.10
    grid: list[list[int]] = []
    for r in range(rings + 1):
        v = v_cut + (v_top - v_cut) * r / rings
        row = []
        for s in range(segs):
            u = s / segs
            theta = u * 2 * math.pi
            phi = (1.0 - v) * math.pi
            # The cut line: at the front the shell stops at the brow (higher v),
            # at the back it drops to the nape — one surface, one silhouette.
            front = math.sin(theta)  # +1 at the face
            cut = v_cut + 0.22 * max(0.0, front) ** 1.5
            if v < cut:
                v_eff = cut
            else:
                v_eff = v
            pos = (cx + math.sin(phi) * math.cos(theta) * rx,
                   cy + math.cos(phi) * ry,
                   cz + math.sin(phi) * math.sin(theta) * rz)
            row.append(b._vert(pos, (u, v_eff), "HairMass", head_weight))
        grid.append(row)
    for r in range(len(grid) - 1):
        for s in range(segs):
            nxt = (s + 1) % segs
            a, b1 = grid[r][s], grid[r][nxt]
            c, d = grid[r + 1][s], grid[r + 1][nxt]
            b._face([a, c, d, b1], [b.uvs[a], b.uvs[c], b.uvs[d], b.uvs[b1]], "HairMass")
    crown = b._vert((cx, cy + ry, cz), (0.5, 1.0), "HairMass", head_weight)
    for s in range(segs):
        nxt = (s + 1) % segs
        b._face([crown, grid[-1][s], grid[-1][nxt]],
                [(0.5, 1.0), b.uvs[grid[-1][s]], b.uvs[grid[-1][nxt]]], "HairMass")

    # Uneven fringe: two slabs of different lengths over the brow.
    eye_y = cy + HEAD.eye_dy * length
    b.add_quad((cx - 0.024, eye_y + 0.055, cz + radius * 0.90),
               (1.0, 0.12, 0.30), (0.05, -0.85, 0.5),
               0.044, 0.024, head_weight, "HairStrands", lift=0.004)
    b.add_quad((cx + 0.030, eye_y + 0.062, cz + radius * 0.87),
               (1.0, -0.25, 0.25), (-0.05, -0.8, 0.6),
               0.030, 0.020, head_weight, "HairStrands", lift=0.004)
    # The loose strands in front of the ears.
    for sign in (-1, 1):
        b.add_quad((cx + sign * radius * 0.94, eye_y - 0.020, cz + radius * 0.34),
                   (0.0, 0.0, 1.0), (sign * 0.25, -1.0, 0.0),
                   0.014, 0.045, head_weight, "HairStrands", lift=0.003)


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
    build_cardigan(b, rig, preset, BODY)
    build_lenses(b, rig, preset)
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
