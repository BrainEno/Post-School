#!/usr/bin/env python3
"""Geometry library for the Post School character pipeline (Blender / bpy headless).

Builds skinned character meshes that honour the Unity runtime contract:

  * bones at exactly the rest positions parsed from ``HumanoidRig.cs``
    (see ``rig_source``) — the mesh is authored around the same skeleton
    ``HumanoidRig.Create`` builds at runtime;
  * submeshes in ``CharacterSurface`` order (Skin, Hair, Coat, Shirt[, Bag])
    so ``CharacterSkin.ToMaterials`` maps them by index;
  * UVs inside the ``CharacterUvAtlas`` region rectangles the forged sheets
    are laid out for (the table ported once, with the bleed inset);
  * analytic bone weights (up to four influences, summing to one) assigned the
    way ``SkinnedMeshBuilder`` assigns them — tubes blend across joints, hard
    shapes carry one weight — so the EditMode deformation tests hold.

All coordinates in this file are Unity figure space (+Y up, +Z forward,
feet at y = 0, character's right at +X); conversion to Blender space happens
once at mesh emission. The wrap seam of a tube reuses side 0's u = 0 exactly
as the C# builder does — the paper sheets do not notice one squeezed column.

Run as part of ``build_protagonist.py`` / ``build_q.py`` / ``build_n.py``.
"""
from __future__ import annotations

import math
from dataclasses import dataclass

import bpy
from mathutils import Euler, Vector

import rig_source

# --------------------------------------------------------------------------- surfaces & regions

# CharacterSurface enum order (CharacterSkin.cs).
SURFACE_ORDER = ["Skin", "Hair", "Coat", "Shirt", "Bag"]
SURFACE_INDEX = {name: i for i, name in enumerate(SURFACE_ORDER)}

# CharacterUvAtlas._regions: name -> (surface, cell_x, cell_y, cell_w, cell_h).
# Cells are 8x8 on a 512 px sheet; BleedTexels = 2 (CharacterUvAtlas.cs).
UV_REGIONS: dict[str, tuple[str, int, int, int, int]] = {
    "Head":        ("Skin", 0, 0, 6, 8),
    "Hands":       ("Skin", 6, 4, 2, 4),
    "UnderBody":   ("Skin", 6, 2, 2, 2),
    "Boots":       ("Skin", 6, 0, 2, 2),
    "HairMass":    ("Hair", 0, 0, 6, 8),
    "HairStrands": ("Hair", 6, 4, 2, 4),
    "Bun":         ("Hair", 6, 2, 2, 2),
    "HairTie":     ("Hair", 6, 0, 2, 2),
    "CoatTorso":   ("Coat", 0, 2, 4, 6),
    "Bag":         ("Bag", 0, 0, 4, 2),
    "Sleeves":     ("Coat", 4, 4, 2, 4),
    "Trousers":    ("Coat", 6, 4, 2, 4),
    "Skirt":       ("Coat", 4, 0, 2, 4),
    "Lapels":      ("Coat", 6, 2, 2, 2),
    "Cuffs":       ("Coat", 6, 0, 2, 2),
    "FaceMarks":   ("Shirt", 0, 0, 6, 8),
    "ShirtFront":  ("Shirt", 6, 4, 2, 4),
    "CollarTabs":  ("Shirt", 6, 2, 2, 2),
    "Buttons":     ("Shirt", 6, 0, 2, 2),
}

SHEET_CELLS = 8
BLEED = 2 / 512.0


def region_sample_rect(name: str) -> tuple[float, float, float, float]:
    """The sub-rectangle a part samples, bleed inset — CharacterUvRegion.SampleRect."""
    _, cx, cy, cw, ch = UV_REGIONS[name]
    return (cx / SHEET_CELLS + BLEED,
            cy / SHEET_CELLS + BLEED,
            cw / SHEET_CELLS - 2 * BLEED,
            ch / SHEET_CELLS - 2 * BLEED)


def region_surface(name: str) -> str:
    return UV_REGIONS[name][0]


# --------------------------------------------------------------------------- weights

Weight = dict[str, float]


def single(bone: str) -> Weight:
    return {bone: 1.0}


def blend(dominant: str, secondary: str, dominant_weight: float) -> Weight:
    return {dominant: dominant_weight, secondary: 1.0 - dominant_weight}


def normalize(weights: Weight) -> Weight:
    total = sum(weights.values())
    if total <= 0:
        raise ValueError("weight sum must be positive")
    out = {k: v / total for k, v in weights.items() if v > 0}
    if len(out) > 4:
        top = sorted(out.items(), key=lambda kv: -kv[1])[:4]
        out = dict(top)
        total = sum(out.values())
        out = {k: v / total for k, v in out.items()}
    return out


# --------------------------------------------------------------------------- mesh accumulator

@dataclass
class _Face:
    verts: list[int]
    uvs: list[tuple[float, float]]  # per corner, unit space
    surface: str
    region: str


class PartBuilder:
    """Accumulates one figure's geometry: vertices, faces, per-vertex weights.

    Every primitive writes unit-space UVs and maps them into its region's
    rectangle at emission, mirroring ``SkinnedMeshBuilder.MapUv`` — nothing
    lands outside a claimed rectangle, and a part under the wrong surface is
    refused the way ``BeginUvRegion`` refuses it.
    """

    def __init__(self) -> None:
        self.verts: list[tuple[float, float, float]] = []
        self.uvs: list[tuple[float, float]] = []
        self.weights: list[Weight] = []
        self.faces: list[_Face] = []
        self.claims: list[tuple[str, str]] = []  # (region, surface) in write order
        self._current_surface = "Skin"

    # ---- bookkeeping

    def begin_surface(self, surface: str) -> None:
        if surface not in SURFACE_INDEX:
            raise ValueError(f"unknown surface {surface}")
        self._current_surface = surface

    def _vert(self, unity: tuple[float, float, float], unit_uv: tuple[float, float],
              region: str, weights: Weight) -> int:
        if region_surface(region) != self._current_surface:
            raise ValueError(
                f"region {region} belongs to {region_surface(region)} but the builder is "
                f"writing {self._current_surface}")
        rect = region_sample_rect(region)
        self.verts.append(unity)
        self.uvs.append((rect[0] + unit_uv[0] * rect[2], rect[1] + unit_uv[1] * rect[3]))
        self.weights.append(normalize(weights))
        if not self.claims or self.claims[-1] != (region, self._current_surface):
            self.claims.append((region, self._current_surface))
        return len(self.verts) - 1

    def _face(self, indices: list[int], uvs: list[tuple[float, float]],
              region: str) -> None:
        self.faces.append(_Face(indices, uvs, self._current_surface, region))

    # ---- primitives (Unity figure space)

    def add_tube(self, spine: list[tuple[float, float, float]], radii: list[float],
                 ring_weights: list[Weight], sides: int, region: str,
                 cap_start: bool = True, cap_end: bool = True,
                 squash: tuple[float, float] = (1.0, 1.0)) -> None:
        """A tapered tube with ring topology; rings blend across joints."""
        if not (len(spine) == len(radii) == len(ring_weights)):
            raise ValueError("spine, radii and ring_weights must align")
        if sides < 4:
            raise ValueError("a tube needs at least four sides")
        surface = self._current_surface
        base = len(self.verts)
        sx, sz = squash

        def ring_dir(i: int) -> Vector:
            if i == 0:
                a, b = Vector(spine[0]), Vector(spine[1])
            elif i == len(spine) - 1:
                a, b = Vector(spine[-2]), Vector(spine[-1])
            else:
                a, b = Vector(spine[i - 1]), Vector(spine[i + 1])
            return (b - a).normalized()

        for i, (point, radius) in enumerate(zip(spine, radii)):
            forward = ring_dir(i)
            up = Vector((0, 0, 1)) if abs(forward.dot(Vector((0, 1, 0)))) > 0.95 else Vector((0, 1, 0))
            right = forward.cross(up).normalized()
            up = right.cross(forward).normalized()
            p = Vector(point)
            for side in range(sides):
                angle = side / sides * 2 * math.pi
                offset = (right * (math.cos(angle) * sx) + up * (math.sin(angle) * sz)) * radius
                pos = p + offset
                self._vert((pos.x, pos.y, pos.z),
                           (side / sides, i / (len(spine) - 1)), region, ring_weights[i])

        for i in range(len(spine) - 1):
            for side in range(sides):
                nxt = (side + 1) % sides
                a = base + i * sides + side
                b = base + i * sides + nxt
                c = base + (i + 1) * sides + side
                d = base + (i + 1) * sides + nxt
                u0, u1 = side / sides, (side + 1) / sides
                v0, v1 = i / (len(spine) - 1), (i + 1) / (len(spine) - 1)
                self._face([a, c, d, b], [(u0, v0), (u0, v1), (u1, v1), (u1, v0)], region)

        if cap_start:
            self._cap(spine[0], ring_dir(0), radii[0], sides, ring_weights[0], region, flip=True)
        if cap_end:
            self._cap(spine[-1], ring_dir(len(spine) - 1), radii[-1], sides,
                      ring_weights[-1], region, flip=False)

    def _cap(self, point, direction: Vector, radius: float, sides: int,
             weights: Weight, region: str, flip: bool) -> None:
        p = Vector(point)
        d = direction.normalized() * (-radius * 0.1 if flip else radius * 0.1)
        centre = p + d
        centre_idx = self._vert((centre.x, centre.y, centre.z), (0.5, 0.5), region, weights)
        axis = d.normalized()
        up = Vector((0, 0, 1)) if abs(axis.dot(Vector((0, 1, 0)))) > 0.95 else Vector((0, 1, 0))
        right = axis.cross(up).normalized()
        up2 = right.cross(axis).normalized()
        ring_start = len(self.verts)
        for side in range(sides):
            angle = side / sides * 2 * math.pi
            offset = (right * math.cos(angle) + up2 * math.sin(angle)) * radius
            pos = p + offset
            self._vert((pos.x, pos.y, pos.z),
                       (0.5 + 0.5 * math.cos(angle), 0.5 + 0.5 * math.sin(angle)),
                       region, weights)
        for side in range(sides):
            nxt = (side + 1) % sides
            a, b = ring_start + side, ring_start + nxt
            if flip:
                self._face([centre_idx, b, a], [(0.5, 0.5)] * 3, region)
            else:
                self._face([centre_idx, a, b], [(0.5, 0.5)] * 3, region)

    def add_ellipsoid(self, center: tuple[float, float, float],
                      radii: tuple[float, float, float], segs: int, rings: int,
                      weights: Weight, region: str) -> None:
        cx, cy, cz = center
        rx, ry, rz = radii
        top = self._vert((cx, cy + ry, cz), (0.5, 1.0), region, weights)
        body: list[list[int]] = []
        for r in range(1, rings):
            phi = math.pi * r / rings
            y = math.cos(phi)
            ring_scale = math.sin(phi)
            row = []
            for s in range(segs):
                theta = 2 * math.pi * s / segs
                pos = (cx + math.cos(theta) * ring_scale * rx,
                       cy + y * ry,
                       cz + math.sin(theta) * ring_scale * rz)
                row.append(self._vert(pos, (s / segs, 1.0 - r / rings), region, weights))
            body.append(row)
        bottom = self._vert((cx, cy - ry, cz), (0.5, 0.0), region, weights)

        for s in range(segs):
            nxt = (s + 1) % segs
            self._face([top, body[0][s], body[0][nxt]],
                       [(0.5, 1.0), self.uvs[body[0][s]], self.uvs[body[0][nxt]]], region)
        for r in range(len(body) - 1):
            for s in range(segs):
                nxt = (s + 1) % segs
                a, b = body[r][s], body[r][nxt]
                c, d = body[r + 1][s], body[r + 1][nxt]
                self._face([a, c, d, b],
                           [self.uvs[a], self.uvs[c], self.uvs[d], self.uvs[b]], region)
        for s in range(segs):
            nxt = (s + 1) % segs
            self._face([bottom, body[-1][nxt], body[-1][s]],
                       [(0.5, 0.0), self.uvs[body[-1][nxt]], self.uvs[body[-1][s]]], region)

    def add_box(self, center: tuple[float, float, float],
                half_extents: tuple[float, float, float],
                rotation: tuple[float, float, float], weights: Weight, region: str) -> None:
        """An oriented box — one weight for every corner, unit uv per corner."""
        rot = Euler(rotation, "XYZ").to_matrix()
        corners: list[int] = []
        uvs: list[tuple[float, float]] = []
        for i in range(8):
            corner = Vector((
                -half_extents[0] if (i & 1) == 0 else half_extents[0],
                -half_extents[1] if (i & 2) == 0 else half_extents[1],
                -half_extents[2] if (i & 4) == 0 else half_extents[2],
            ))
            pos = Vector(center) + rot @ corner
            uv = (0.0 if (i & 1) == 0 else 1.0, 0.0 if (i & 2) == 0 else 1.0)
            corners.append(self._vert((pos.x, pos.y, pos.z), uv, region, weights))
            uvs.append(uv)
        for quad in [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4),
                     (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]:
            self._face([corners[i] for i in quad], [uvs[i] for i in quad], region)

    def add_quad(self, center: tuple[float, float, float],
                 right: tuple[float, float, float], up: tuple[float, float, float],
                 half_width: float, half_height: float, weights: Weight, region: str,
                 lift: float = 0.0) -> None:
        """A flat quad (hair slab, cut line, fringe) — four corners, one plane."""
        r = Vector(right).normalized()
        u = Vector(up).normalized()
        c = Vector(center) + Vector((0, 0, lift))
        positions = [
            c - r * half_width - u * half_height,
            c + r * half_width - u * half_height,
            c + r * half_width + u * half_height,
            c - r * half_width + u * half_height,
        ]
        uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
        idx = [self._vert((p.x, p.y, p.z), uv, region, weights)
               for p, uv in zip(positions, uvs)]
        self._face(idx, uvs, region)

    # ---- assembly

    def surfaces_used(self) -> list[str]:
        used = {f.surface for f in self.faces}
        return [s for s in SURFACE_ORDER if s in used]

    def to_blender_mesh(self, name: str, armature: bpy.types.Object) -> bpy.types.Object:
        """Create one mesh object with material slots, UVs and vertex groups."""
        mesh = bpy.data.meshes.new(name)
        blender_verts = [(v[0], -v[2], v[1]) for v in self.verts]  # Unity -> Blender
        mesh.from_pydata(blender_verts, [], [f.verts for f in self.faces])
        mesh.update()

        uv_layer = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            face = self.faces[poly.index]
            for k in range(poly.loop_total):
                loop = poly.loop_start + k
                # UVs are per vertex (unit space already mapped at emission).
                uv_layer.data[loop].uv = self.uvs[mesh.loops[loop].vertex_index]
            poly.material_index = SURFACE_INDEX[face.surface]
            poly.use_smooth = True

        # Material slots in SURFACE_ORDER index positions; a gap (never produced
        # today) gets a placeholder so poly.material_index stays index-aligned.
        used = self.surfaces_used()
        top = max(SURFACE_INDEX[s] for s in used)
        for i in range(top + 1):
            if SURFACE_ORDER[i] in used:
                mat = bpy.data.materials.new(SURFACE_ORDER[i])
                mat.use_nodes = True
                bsdf = mat.node_tree.nodes.get("Principled BSDF")
                if bsdf:
                    bsdf.inputs["Roughness"].default_value = 1.0
                    for key in ("Specular IOR Level", "Specular"):
                        if key in bsdf.inputs:
                            bsdf.inputs[key].default_value = 0.0
                            break
            else:
                mat = bpy.data.materials.new(SURFACE_ORDER[i] + "_unused")
            mesh.materials.append(mat)

        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = armature
        # The FBX exporter takes skin clusters from the armature MODIFIER, not
        # from parenting — without this the file ships with bones and no weights.
        mod = obj.modifiers.new(name="Armature", type="ARMATURE")
        mod.object = armature

        # Weight keys are HumanoidBones identifiers; Unity builds bones under
        # the const values (UpperArmLeft -> UpperArm_L), so the groups that the
        # FBX ships — and that the loader maps by name — must be the values.
        groups: dict[str, bpy.types.VertexGroup] = {}
        for i, weights in enumerate(self.weights):
            for bone, amount in weights.items():
                vg = groups.get(bone)
                if vg is None:
                    vg = obj.vertex_groups.new(name=rig_source.runtime_name(bone))
                    groups[bone] = vg
                vg.add([i], amount, "REPLACE")
        return obj


# --------------------------------------------------------------------------- armature

def build_armature(name: str, rig, preset) -> bpy.types.Object:
    """The 26-bone skeleton at HumanoidRig rest positions (Blender space)."""
    arm_data = bpy.data.armatures.new(name + "Armature")
    arm_obj = bpy.data.objects.new(name, arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")

    edit_bones: dict[str, object] = {}
    try:
        for bone_name in rig.bones:
            rest = rig.rest(bone_name, preset)  # Unity space
            head = Vector((rest[0], -rest[2], rest[1]))  # Unity -> Blender
            parent = rig.parents[bone_name]
            # Ship the runtime value (UpperArm_L), not the identifier: this is
            # the name Unity's skeleton and the loader's weight remap look up.
            eb = arm_data.edit_bones.new(rig.runtime_name(bone_name))
            eb.head = head
            # Tail: toward the first child, else a short drop. Never zero length.
            children = [b for b, p in rig.parents.items() if p == bone_name]
            if children:
                child_rest = rig.rest(children[0], preset)
                tail = Vector((child_rest[0], -child_rest[2], child_rest[1]))
                if (tail - head).length < 1e-4:
                    tail = head + Vector((0, 0, -0.02))
            else:
                tail = head + Vector((0, 0, -0.02))
            eb.tail = tail
            eb.roll = 0.0
            if parent:
                eb.parent = edit_bones[parent]
                eb.use_connect = False
            edit_bones[bone_name] = eb
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")
    return arm_obj


# --------------------------------------------------------------------------- export

def export_fbx(filepath: str, objects: list[bpy.types.Object]) -> None:
    """FBX with the standard Blender -> Unity axis recipe and no dummy leaves."""
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
        use_armature_deform_only=False,
        axis_forward="-Z",
        axis_up="Y",
    )


def save_blend(filepath: str) -> None:
    bpy.ops.wm.save_as_mainfile(filepath=filepath, copy=True)


def validate_bone_names(builder: PartBuilder, rig) -> None:
    """Every weight must name a bone the Unity skeleton actually builds."""
    used = {k for weights in builder.weights for k in weights}
    unknown = used - set(rig.bones)
    if unknown:
        raise ValueError(f"weights reference bones outside HumanoidBones.All: {sorted(unknown)}")
