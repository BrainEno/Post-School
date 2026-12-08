#!/usr/bin/env python3
"""Offline proof renders of a built figure — the Unity-side look, approximated headless.

Renders the same geometry the build scripts author (plus the drawn face ink,
placed here by the exact rule the Unity loader uses: front-most skin across the
footprint, one plane, a paper-thickness clear of the triangles) from the six
views the acceptance asks for: front, side, back, three-quarter, head close-up
and the game camera distance.

Colour comes from the committed sheet PNGs (``Assets/Resources/Art/char_*.png``)
sampled at each region's rectangle centre, so the render wears the palette the
game wears — including the protagonist's brick sleeve band, which lives in the
coat sheet's Cuffs cell, not in any flat hex.

    python3 tools/character_pipeline/render_sheet.py --role Protagonist
"""
from __future__ import annotations

import argparse
import importlib
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import rig_source  # noqa: E402
from build_lib import UV_REGIONS, region_sample_rect  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
SHEETS = ROOT / "Assets" / "Resources" / "Art"
OUT_DIR = ROOT / "docs" / "images" / "character_rebuild"

BUILD_MODULES = {
    "Protagonist": "build_protagonist",
    "Q": "build_q",
    "N": "build_n",
}

# Flat fallbacks (CharacterSkin.cs) when a sheet cell cannot be sampled.
FALLBACK = {
    "Skin": (0.79, 0.64, 0.53),
    "Hair": (0.16, 0.15, 0.19),
    "Coat": (0.49, 0.42, 0.33),
    "Shirt": (0.94, 0.91, 0.84),
    "Bag": (0.15, 0.20, 0.31),
}
INK = (0.16, 0.15, 0.19)


def parse_palette() -> dict[str, tuple[float, float, float]]:
    """CharacterSkin.cs hexes — the colour source of truth (sheets are grey weave)."""
    import re
    src = (ROOT / "Assets" / "Scripts" / "Character" / "CharacterSkin.cs").read_text(encoding="utf-8")
    out = {}
    for name, hexval in re.findall(r"public static readonly Color (\w+) = Hex\(\"([0-9A-Fa-f]{6})\"\)", src):
        out[name] = tuple(int(hexval[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    return out


# role -> (skin field, hair field, coat field, shirt field, bag field or None)
ROLE_PALETTE = {
    "Protagonist": ("ProtagonistSkin", "ProtagonistHair", "ProtagonistCoat",
                    "ProtagonistShirt", "ProtagonistBag"),
    "Q": ("ClassmateSkin", "ClassmateHair", "ClassmateCoat", "ClassmateShirt", None),
    "N": ("TeacherSkin", "TeacherHair", "TeacherCardigan", "TeacherShirt", None),
}


SHEET_FOR_SURFACE = {"Bag": "char_coat", "Coat": "char_coat", "Shirt": "char_marks"}


def region_luminance(surface: str, region: str) -> float:
    """Mean grey of one atlas cell — the runtime's 'sheet owns value' half."""
    from PIL import Image
    name = SHEET_FOR_SURFACE.get(surface, f"char_{surface.lower()}")
    path = SHEETS / f"{name}.png"
    if not path.exists():
        return 1.0
    im = Image.open(path).convert("L")
    x0, y0, w, h = region_sample_rect(region)
    box = (int(x0 * im.width), int((1 - (y0 + h)) * im.height),
           int((x0 + w) * im.width), int((1 - y0) * im.height))
    patch = im.crop(box)
    pixels = list(patch.getdata())
    return (sum(pixels) / len(pixels)) / 255.0


def surface_tints(role: str) -> dict[str, tuple[float, float, float]]:
    palette = parse_palette()
    fields = ROLE_PALETTE[role]
    names = ["Skin", "Hair", "Coat", "Shirt", "Bag"]
    return {name: palette[field] for name, field in zip(names, fields) if field}


# --------------------------------------------------------------------------- face ink

def face_marks_for(role: str, rig, preset) -> list[tuple]:
    """(x, dy, halfWidth, halfHeight, bone) — ported from SkinnedFigureFactory."""
    L = preset.scalars["headLength"]
    R = preset.scalars["headRadius"]
    if role == "Protagonist":
        eye_y = L * 0.06
        return [
            (0.004, -L * 0.02, 0.0035, L * 0.33, "Head"),
            (0.021, -L * 0.17, 0.0028, L * 0.13, "Head"),
            (0.002, -L * 0.24, 0.019, 0.003, "Jaw"),
            (-0.032, eye_y, 0.022, 0.004, "EyeLeft"),
            (-0.032, eye_y + L * 0.031, 0.025, 0.0022, "LidLeft"),
            (0.034, eye_y + L * 0.031, 0.025, 0.0022, "LidRight"),
        ]
    if role == "Q":
        eye_y = L * 0.06
        return [
            (-0.03, eye_y, 0.018, 0.003, "EyeLeft"),
            (0.03, eye_y, 0.018, 0.003, "EyeRight"),
            (0.0, -L * 0.2, 0.017, 0.0025, "Jaw"),
            (-0.03, eye_y + L * 0.030, 0.022, 0.0022, "LidLeft"),
            (0.03, eye_y + L * 0.030, 0.022, 0.0022, "LidRight"),
        ]
    if role == "N":
        eye_y = L * 0.02
        eye_x = R * 0.365
        ew = R * 0.20
        return [
            (-eye_x, L * 0.145, ew * 0.95, 0.0026, "Head"),
            (eye_x - 0.0015, L * 0.146, ew * 0.9, 0.0026, "Head"),
            (-eye_x, eye_y - L * 0.031, ew * 0.92, 0.0014, "Head"),
            (eye_x, eye_y - L * 0.031, ew * 0.92, 0.0014, "Head"),
            (0.002, -L * 0.185, R * 0.115, 0.0022, "Head"),
            (0.0, -L * 0.26, R * 0.20, 0.0028, "Head"),
            (R * 0.20, -L * 0.268, 0.0022, 0.0045, "Head"),
            (-R * 0.22, -L * 0.225, 0.0012, L * 0.055, "Head"),
            (R * 0.22, -L * 0.225, 0.0012, L * 0.055, "Head"),
        ]
    raise ValueError(role)


def try_front_skin_z(tris, verts_unity, x, y, skull_cy, band):
    """The test's rule: largest interpolated z among head-band triangles covering (x, y)."""
    best = None
    for a, b, c in tris:
        pa, pb, pc = verts_unity[a], verts_unity[b], verts_unity[c]
        if abs(pa[1] - skull_cy) > band or abs(pb[1] - skull_cy) > band or abs(pc[1] - skull_cy) > band:
            continue
        v0x, v0y = pc[0] - pa[0], pc[1] - pa[1]
        v1x, v1y = pb[0] - pa[0], pb[1] - pa[1]
        v2x, v2y = x - pa[0], y - pa[1]
        d00 = v0x * v0x + v0y * v0y
        d01 = v0x * v1x + v0y * v1y
        d02 = v0x * v2x + v0y * v2y
        d11 = v1x * v1x + v1y * v1y
        d12 = v1x * v2x + v1y * v2y
        den = d00 * d11 - d01 * d01
        if abs(den) < 1e-12:
            continue
        wc = (d11 * d02 - d01 * d12) / den
        wb = (d00 * d12 - d01 * d02) / den
        wa = 1.0 - wb - wc
        if wa < -1e-6 or wb < -1e-6 or wc < -1e-6:
            continue
        z = wa * pa[2] + wb * pb[2] + wc * pc[2]
        if best is None or z > best:
            best = z
    return best


def place_marks(builder, rig, preset, role):
    """Returns (unity quads) laid on the mesh's own skin, one plane each."""
    # Skin triangles in unity space (builder stores unity verts).
    skin_idx = [i for i, f in enumerate(builder.faces) if f.surface == "Skin"]
    verts_unity = builder.verts
    tris = []
    for fi in skin_idx:
        f = builder.faces[fi]
        for k in range(1, len(f.verts) - 1):
            tris.append((f.verts[0], f.verts[k], f.verts[k + 1]))
    head = rig.rest("Head", preset)
    skull_cy = head[1] + preset.scalars["headLength"] * 0.52
    band = preset.scalars["headLength"] * 0.55

    quads = []
    for (x, dy, hw, hh, _bone) in face_marks_for(role, rig, preset):
        y = skull_cy + dy
        pts = [(x, y), (x - hw, y - hh), (x + hw, y - hh),
               (x + hw, y + hh), (x - hw, y + hh)]
        zs = [try_front_skin_z(tris, verts_unity, px, py, skull_cy, band)
              for px, py in pts]
        found = [z for z in zs if z is not None]
        if not found:
            continue
        z = max(found) + 0.0004
        quads.append((x, y, z, hw, hh))
    return quads


# --------------------------------------------------------------------------- scene

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def build_scene(role: str):
    module = importlib.import_module(BUILD_MODULES[role])
    builder, rig, preset = module.construct()

    armature = module.build_armature(role, rig, preset) if hasattr(module, "build_armature") \
        else _build_armature(role, rig, preset)
    obj = builder.to_blender_mesh(role, armature)

    # Per-region materials: CharacterSkin tint (hue) x atlas cell grey (value),
    # which is exactly how the runtime shader composes the two halves.
    tints = surface_tints(role)
    used_regions: list[tuple[str, str]] = []
    for f in builder.faces:
        if (f.surface, f.region) not in used_regions:
            used_regions.append((f.surface, f.region))
    mat_index: dict[tuple[str, str], int] = {}
    for surface, region in used_regions:
        tint = tints[surface]
        lum = region_luminance(surface, region)
        color = tuple(min(1.0, c * lum) for c in tint)
        mat = bpy.data.materials.new(f"{surface}_{region}")
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Roughness"].default_value = 1.0
        for key in ("Specular IOR Level", "Specular"):
            if key in bsdf.inputs:
                bsdf.inputs[key].default_value = 0.0
                break
        obj.data.materials.append(mat)
        mat_index[(surface, region)] = len(obj.data.materials) - 1
    for poly in obj.data.polygons:
        face = builder.faces[poly.index]
        poly.material_index = mat_index[(face.surface, face.region)]

    # The drawn ink: same rule as the Unity loader, its own dark material.
    quads = place_marks(builder, rig, preset, role)
    if quads:
        ink_mesh = bpy.data.meshes.new(role + "_Ink")
        iverts, ifaces = [], []
        for (x, y, z, hw, hh) in quads:
            n = len(iverts)
            # unity corners (CCW) -> blender
            for ux, uy in ((x - hw, y - hh), (x + hw, y - hh),
                           (x + hw, y + hh), (x - hw, y + hh)):
                iverts.append((ux, -z, uy))
            ifaces.append((n, n + 2, n + 1))
            ifaces.append((n, n + 3, n + 2))
        ink_mesh.from_pydata(iverts, [], ifaces)
        ink_mesh.update()
        ink_mat = bpy.data.materials.new("Ink")
        ink_mat.use_nodes = True
        b = ink_mat.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = (*INK, 1.0)
        b.inputs["Roughness"].default_value = 1.0
        ink_mesh.materials.append(ink_mat)
        for poly in ink_mesh.polygons:
            poly.use_smooth = False
        ink_obj = bpy.data.objects.new(role + "_Ink", ink_mesh)
        bpy.context.collection.objects.link(ink_obj)
        ink_obj.parent = armature
        mod = ink_obj.modifiers.new(name="Armature", type="ARMATURE")
        mod.object = armature
        # Static proof renders keep the ink on the skull; Unity carries each
        # mark's own bone weight (Jaw/Eye/Lid) when the loader places it.
        vg = ink_obj.vertex_groups.new(name="Head")
        vg.add(list(range(len(iverts))), 1.0, "REPLACE")

    # Lighting: a soft key + ambient paper bounce, no specular anywhere.
    world = bpy.data.worlds.new("Paper")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.44, 0.44, 0.38, 1.0)  # warm grey-green paper
    bg.inputs[1].default_value = 0.75
    bpy.context.scene.world = world

    sun_data = bpy.data.lights.new("Key", type="SUN")
    sun_data.energy = 2.6
    sun_data.angle = math.radians(18)
    sun = bpy.data.objects.new("Key", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(58), math.radians(-14), math.radians(-32))

    fill_data = bpy.data.lights.new("Fill", type="SUN")
    fill_data.energy = 0.9
    fill = bpy.data.objects.new("Fill", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(65), math.radians(20), math.radians(148))
    return obj, armature, rig, preset, len(quads)


def _build_armature(role, rig, preset):
    from build_lib import build_armature
    return build_armature(role, rig, preset)


VIEWS = {
    # name: (camera blender position, look-at, lens mm, resolution)
    "front":            ((0.0, -4.4, 1.05), (0.0, 0.0, 0.92), 70, (760, 1040)),
    "side":             ((4.4, 0.35, 1.05), (0.0, 0.0, 0.92), 70, (760, 1040)),
    "back":             ((0.0, 4.4, 1.05), (0.0, 0.0, 0.92), 70, (760, 1040)),
    "three_quarter":    ((3.1, -3.1, 1.15), (0.0, 0.0, 0.92), 70, (760, 1040)),
    "head_closeup":     ((0.55, -1.15, 1.62), (0.0, 0.0, 1.54), 85, (860, 860)),
    "game_distance":    ((0.0, -3.6, 1.42), (0.0, 0.0, 1.02), 50, (1100, 720)),
}


def render(role: str, views: list[str]) -> None:
    clear_scene()
    _obj, _arm, rig, preset, mark_count = build_scene(role)
    print(f"{role}: built for render ({mark_count} ink marks placed)")

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.film_transparent = False

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    for view in views:
        pos, target, lens, res = VIEWS[view]
        cam_data = bpy.data.cameras.new(f"Cam_{view}")
        cam_data.lens = lens
        cam = bpy.data.objects.new(f"Cam_{view}", cam_data)
        bpy.context.collection.objects.link(cam)
        direction = Vector(target) - Vector(pos)
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        cam.location = pos
        scene.camera = cam
        scene.render.resolution_x, scene.render.resolution_y = res
        out = OUT_DIR / f"{role.lower()}_{view}.png"
        scene.render.filepath = str(out)
        bpy.ops.render.render(write_still=True)
        print(f"  rendered {out.relative_to(ROOT)}")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--role", required=True, choices=sorted(BUILD_MODULES))
    parser.add_argument("--views", nargs="*", default=list(VIEWS),
                        choices=list(VIEWS))
    args = parser.parse_args(argv)
    render(args.role, args.views)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
