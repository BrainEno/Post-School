#!/usr/bin/env python3
"""Group proof render: all three figures in one frame, the acceptance's "group" view.

    LD_LIBRARY_PATH=... python3 tools/character_pipeline/render_group.py

Positions echo the bootstrap's staging (protagonist centre, Q to his left and
slightly back, N to his right) at a spacing the classroom shot uses, so the
sheet shows how the three value keys read together — which is the question the
palette was chosen to answer (P dark, Q mid, N bright, two green-greys kept
apart).
"""
from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import render_sheet as rs

OUT = rs.ROOT / "docs" / "images" / "character_rebuild" / "group.png"

# (role, blender x, blender y) — figure space: -Y is the way they face.
BLOCKING = [
    ("Q", -1.15, 0.55),
    ("Protagonist", 0.0, 0.0),
    ("N", 1.15, 0.35),
]


def main() -> int:
    rs.clear_scene()
    for role, x, y in BLOCKING:
        obj, arm, rig, preset, marks = rs.build_scene(role)
        arm.location = (x, y, 0.0)
        print(f"{role}: placed at ({x}, {y}) with {marks} ink marks")

    # Each build_scene brings its own lights; keep one key/fill set for the shot.
    for obj in list(bpy.context.scene.objects):
        if obj.type == "LIGHT":
            bpy.data.objects.remove(obj, do_unlink=True)
    key_data = bpy.data.lights.new("Key", type="SUN")
    key_data.energy = 2.6
    key_data.angle = 0.31
    key = bpy.data.objects.new("Key", key_data)
    bpy.context.collection.objects.link(key)
    key.rotation_euler = (1.01, -0.24, -0.56)
    fill_data = bpy.data.lights.new("Fill", type="SUN")
    fill_data.energy = 0.9
    fill = bpy.data.objects.new("Fill", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.rotation_euler = (1.13, 0.35, 2.58)

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True

    cam_data = bpy.data.cameras.new("Cam_group")
    cam_data.lens = 58
    cam = bpy.data.objects.new("Cam_group", cam_data)
    bpy.context.collection.objects.link(cam)
    pos, target = (0.4, -5.4, 1.55), (0.0, 0.2, 0.95)
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    cam.location = pos
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = 1400, 760
    scene.render.filepath = str(OUT)
    bpy.ops.render.render(write_still=True)
    print(f"rendered {OUT.relative_to(rs.ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
