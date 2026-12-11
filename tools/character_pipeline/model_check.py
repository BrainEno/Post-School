#!/usr/bin/env python3
"""Offline verification of an exported figure FBX — the Unity-side contract, checked headless.

Unity's own EditMode tests are the authority, but they need a PR round-trip;
this runs in seconds right after ``build_*.py`` and fails on the same classes
of mistake before anything is pushed:

  * the FBX round-trips to the same skeleton: 26 bones at the rest positions
    ``HumanoidRig.cs`` prescribes (re-parsed here — no second copy of numbers);
  * submeshes arrive in ``CharacterSurface`` order with the expected faces;
  * every UV sits inside the sample rectangle of one of its surface's regions
    (the atlas table, ported from ``CharacterUvAtlas.cs``);
  * weights exist per vertex, sum to one, and name bones the skeleton has;
  * the figure stands on y = 0, faces -Y in Blender (= +Z in Unity), and the
    silhouette matches the preset's height;
  * role-specific identity: the protagonist's bag hangs on his back, N's
    cardigan hem clears the hips by at least 8 cm on torso weights.

    python3 tools/character_pipeline/model_check.py --role Protagonist
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy  # noqa: E402

import rig_source  # noqa: E402
from build_lib import SURFACE_INDEX, SURFACE_ORDER, UV_REGIONS, region_sample_rect  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]


def load_fbx(path: Path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    arms = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    if len(meshes) != 1 or len(arms) != 1:
        raise AssertionError(f"expected one mesh and one armature, got {len(meshes)}/{len(arms)}")
    return meshes[0], arms[0]


def region_union_for_surface(surface: str) -> list[tuple[float, float, float, float]]:
    return [region_sample_rect(name) for name, (s, *_rest) in UV_REGIONS.items() if s == surface]


def in_any_rect(uv, rects) -> bool:
    for x0, y0, w, h in rects:
        if x0 - 1e-6 <= uv[0] <= x0 + w + 1e-6 and y0 - 1e-6 <= uv[1] <= y0 + h + 1e-6:
            return True
    return False


def check(role: str) -> None:
    fbx = ROOT / "Assets" / "Art" / "Characters" / role / "Models" / f"{role}.fbx"
    if not fbx.exists():
        raise AssertionError(f"{fbx} does not exist — run build_{role.lower()}.py first")
    rig = rig_source.Rig()
    preset = rig.preset_for_role(role)

    mesh_obj, arm = load_fbx(fbx)
    mesh = mesh_obj.data
    print(f"{role}: {len(mesh.vertices)} verts, {len(mesh.polygons)} polys, "
          f"{len(mesh.materials)} materials, {len(arm.data.bones)} bones")

    # --- skeleton: names and rest positions survive the round trip.
    # The FBX ships HumanoidBones VALUES (UpperArm_L), not the identifiers
    # rig.bones lists — an identifier-named export binds nothing at runtime.
    bones = {b.name: b for b in arm.data.bones}
    missing = [b for b in rig.bones if rig.runtime_name(b) not in bones]
    assert not missing, f"bones lost in export: {missing}"
    identifier_names = [b for b in bones if b in rig.runtime_names and b != rig.runtime_names[b]]
    assert not identifier_names, \
        f"export uses identifier bone names instead of runtime values: {identifier_names}"
    import mathutils
    assert (arm.matrix_world - mathutils.Matrix.Identity(4)).to_scale().length < 1e-4 \
        or max(abs(arm.matrix_world[i][j] - (1.0 if i == j else 0.0))
               for i in range(3) for j in range(4)) < 1e-3, \
        f"imported armature carries a transform: {arm.matrix_world}"
    for name in rig.bones:
        expected = rig.rest(name, preset)
        head = bones[rig.runtime_name(name)].head_local
        # Unity (x, y, z) -> Blender (x, -z, y)
        want = (expected[0], -expected[2], expected[1])
        delta = ((head[0] - want[0]) ** 2 + (head[1] - want[1]) ** 2
                 + (head[2] - want[2]) ** 2) ** 0.5
        assert delta < 0.005, f"bone {name} rest drifted {delta * 1000:.1f} mm ({tuple(head)} vs {want})"

    # --- submeshes in CharacterSurface order.
    slot_names = [m.name.split(".")[0] for m in mesh.materials]
    assert slot_names == SURFACE_ORDER[:len(slot_names)], f"slot order {slot_names}"
    faces_per_slot = [0] * len(slot_names)
    for poly in mesh.polygons:
        faces_per_slot[poly.material_index] += 1
    for i, count in enumerate(faces_per_slot):
        if SURFACE_ORDER[i] in ("Skin", "Hair") or count > 0:
            assert count > 0, f"submesh {SURFACE_ORDER[i]} has no faces"
    assert sum(faces_per_slot) > 400, "too few faces for an 800-tri budget"
    print(f"  faces per slot: {dict(zip(slot_names, faces_per_slot))}")

    # --- UVs inside their surface's region unions.
    uv_layer = mesh.uv_layers.active.data
    poly_region_ok = 0
    poly_region_total = 0
    for poly in mesh.polygons:
        surface = SURFACE_ORDER[poly.material_index]
        rects = region_union_for_surface(surface)
        for li in poly.loop_indices:
            poly_region_total += 1
            if in_any_rect(uv_layer[li].uv, rects):
                poly_region_ok += 1
    bad = poly_region_total - poly_region_ok
    assert bad == 0, f"{bad} UV corners outside their surface's atlas regions"
    print(f"  UVs in regions: {poly_region_ok}/{poly_region_total}")

    # --- weights: present, sum to one, valid bone names.
    groups = {g.index: g.name for g in mesh_obj.vertex_groups}
    assert len(mesh.vertices) > 500
    sums = [0.0] * len(mesh.vertices)
    named = set()
    for v in mesh.vertices:
        for g in v.groups:
            sums[v.index] += g.weight
            named.add(groups[g.group])
        assert abs(sums[v.index] - 1.0) < 1e-3, f"vertex {v.index} weights sum {sums[v.index]}"
    unknown = named - {rig.runtime_name(b) for b in rig.bones}
    assert not unknown, f"weights reference bones the skeleton does not have: {unknown}"
    print(f"  weights: all {len(mesh.vertices)} vertices sum to 1; bones used: {len(named)}")

    # --- placement: feet on the ground, facing -Y in Blender (= +Z in Unity).
    mesh_world = mesh_obj.matrix_world
    coords = [mesh_world @ v.co for v in mesh.vertices]
    xs = [c[0] for c in coords]; ys = [c[1] for c in coords]; zs = [c[2] for c in coords]
    height = max(zs) - min(zs)
    assert abs(min(zs)) < 0.01, f"feet not on the ground: min z {min(zs):.4f}"
    # The skeleton's height measures to the skull crown; styled hair may stand
    # above it (the protagonist's spikes do), but nothing else may.
    assert preset.scalars["height"] - 0.02 <= height <= preset.scalars["height"] + 0.09, \
        f"height {height:.3f} vs preset {preset.scalars['height']} (+hair allowance)"
    width = max(xs) - min(xs)
    depth = max(ys) - min(ys)
    print(f"  bounds: height {height:.3f}, width {width:.3f}, depth {depth:.3f}, "
          f"ground {min(zs):+.4f}")

    # --- identity checks per role.
    def slot_tris(name: str) -> list[tuple[int, int, int]]:
        idx = SURFACE_INDEX[name]
        out = []
        for poly in mesh.polygons:
            if poly.material_index == idx:
                loops = list(poly.loop_indices)
                verts = [mesh.loops[l].vertex_index for l in loops]
                for k in range(1, len(verts) - 1):
                    out.append((verts[0], verts[k], verts[k + 1]))
        return out

    if role == "Protagonist":
        bag = slot_tris("Bag")
        assert bag, "no bag submesh"
        # The strap crosses the chest (forward), so judge the bag BODY: the
        # submesh's rearmost edge must reach well behind the figure's centre.
        # Blender y = -unity z, so behind is the POSITIVE y end — the body sits
        # at y ≈ +0.11 while the strap's front loop reaches y ≈ -0.20. Taking
        # -min(y) measured the strap's forward tip and passed for the wrong end.
        ys_bag = [(mesh_world @ mesh.vertices[i].co)[1] for t in bag for i in t]  # blender y = -unity z
        rearmost = max(ys_bag)
        assert rearmost > 0.05, \
            f"bag's rearmost point sits at unity z {-rearmost:.3f} — the body must hang on his back (-Z)"
        strap_front = min(ys_bag)
        assert strap_front < -0.05, \
            f"the strap never reaches the chest (unity z {-strap_front:.3f} — it must cross the front)"
        print(f"  bag: {len(bag)} tris, body rearmost unity z {-rearmost:.3f}, "
              f"strap front unity z {-strap_front:.3f} ✓")

    if role == "N":
        # The cardigan hem test, offline: the lowest Coat vertex skinned to the
        # torso must hang 8+ cm below the hips and stop well above the knee.
        hips = preset.scalars and rig.rest("Hips", preset)[1]
        knee = rig.rest("ShinLeft", preset)[1]
        hip_idx = rig.bones.index("Hips")
        spine_idx = rig.bones.index("Spine")
        groups_by_index = {g.index: g.name for g in mesh_obj.vertex_groups}
        hem = None
        for tri in slot_tris("Coat"):
            for i in tri:
                v = mesh.vertices[i]
                dominant, strongest = None, 0.0
                for g in v.groups:
                    if g.weight > strongest:
                        strongest, dominant = g.weight, groups_by_index[g.group]
                if dominant in ("Hips", "Spine"):
                    y = (mesh_world @ v.co)[2]  # blender z = unity y
                    hem = y if hem is None else min(hem, y)
        assert hem is not None, "no torso-skinned Coat vertices — the hem cannot be read"
        assert hips - hem > 0.08, f"hem at {hem:.3f} is only {hips - hem:.3f} below the hips"
        assert hem > knee - 0.02, f"hem at {hem:.3f} reaches the knee ({knee:.3f})"
        print(f"  cardigan hem: {hem:.3f} (hips {hips:.3f}, knee {knee:.3f}) ✓")

    # Right-arm weights separate from left (a mirrored export would fail here).
    for side, sign in (("Left", -1), ("Right", 1)):
        hand = rig.runtime_name(f"Hand{side}")
        group = mesh_obj.vertex_groups.get(hand)
        assert group is not None, f"missing {hand} vertex group"
        members = [v for v in mesh.vertices
                   if any(g.group == group.index and g.weight > 0.5 for g in v.groups)]
        assert members, f"no verts dominated by {hand}"
        centre_x = sum((mesh_world @ v.co)[0] for v in members) / len(members)
        assert centre_x * sign > 0.05, f"{hand} verts at x={centre_x:.3f} (sign {sign})"
    print("  hand weight sides: left/right separated ✓")

    print(f"model_check {role}: PASS")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--role", required=True,
                        choices=["Protagonist", "Q", "N"])
    args = parser.parse_args(argv)
    check(args.role)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
