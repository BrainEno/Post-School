#!/usr/bin/env python3
"""Shared body construction for the three Post School figures.

Everything here is parameterised by the parsed proportion preset and a small
per-role style record, so the protagonist's gaunt long face, Q's round one and
N's soft tired one are three configurations of one sculpt — and all three wear
the same 26-bone rest pose the Unity skeleton builds at runtime.

The face is sculpted as one continuous skin surface (brow ridge, eye sockets,
nose with a real profile, lips, chin — the anti-"attached parts" rule from
Where Is School's CHARACTER_MODEL_STANDARD), while the *ink* of the face
(eyes, brows, mouth line) stays drawn flat quads placed by the Unity loader
against this very surface: the house style is drawn faces, and a mark that is
not checked against the real triangles is a mark that gets swallowed by the
nose it was measured against.
"""
from __future__ import annotations

import math
from dataclasses import dataclass

from mathutils import Vector

from build_lib import PartBuilder, Weight, blend, single


@dataclass
class HeadStyle:
    """Knobs that turn one sculpt into one person (angles in head-length units)."""

    eye_dy: float = 0.06          # eye line above skull centre (P/Q 0.06, N 0.02)
    brow_dy: float = 0.145
    nose_base_dy: float = -0.185
    mouth_dy: float = -0.24
    nose_reach: float = 0.018     # how far the tip leaves the face plane (m)
    nose_width: float = 0.011
    brow_ridge: float = 0.005
    socket_depth: float = 0.007
    cheekbone: float = 0.004      # + = prominent, hollow beneath
    temple_hollow: float = 0.005
    cheek_full: float = 0.0       # round faces fill, gaunt faces flatten
    chin_bump: float = 0.006
    jaw_taper: float = 0.78       # x scale at the chin line (round = wider)
    jaw_forward: float = 0.006    # chin shelf forward push
    double_chin: float = 0.0      # under-jaw fullness (Q)
    occiput: float = 0.004


@dataclass
class BodyStyle:
    neck_radius: float = 0.045
    torso_depth_scale: float = 1.0
    torso_width_scale: float = 1.0
    arm_upper: float = 0.046
    arm_elbow: float = 0.038
    arm_wrist: float = 0.030
    thigh: float = 0.075
    knee: float = 0.052
    ankle: float = 0.036
    belly: float = 0.0            # extra forward depth at the waist (Q)


def landmarks(rig, preset) -> dict[str, tuple[float, float, float]]:
    return {bone: rig.rest(bone, preset) for bone in rig.bones}


def skull_center(rig, preset) -> tuple[float, float, float]:
    head = rig.rest("Head", preset)
    length = preset.scalars["headLength"]
    return (head[0], head[1] + length * 0.52, head[2] + 0.004)


# --------------------------------------------------------------------------- head

def _smoothstep(edge0: float, edge1: float, x: float) -> float:
    if edge0 == edge1:
        return 0.0
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3 - 2 * t)


def _gauss2(dx: float, dy: float, sigma_x: float, sigma_y: float) -> float:
    return math.exp(-0.5 * ((dx / sigma_x) ** 2 + (dy / sigma_y) ** 2))


def build_head(b: PartBuilder, rig, preset, style: HeadStyle, body: BodyStyle,
               jaw_blend: bool = True) -> None:
    """One sculpted skin head: skull, brow, sockets, nose, lips, chin, ears, neck."""
    b.begin_surface("Skin")
    length = preset.scalars["headLength"]
    radius = preset.scalars["headRadius"]
    cx, cy, cz = skull_center(rig, preset)
    head_bone = rig.rest("Head", preset)
    eye_y = cy + style.eye_dy * length

    y_brow = style.brow_dy * length
    y_eye = style.eye_dy * length
    y_nose = style.nose_base_dy * length
    y_mouth = style.mouth_dy * length
    y_chin_line = -0.56 * length  # chin sits at head bone - 0.04 * length

    segs, rings = 40, 30
    rx, ry, rz = radius * 0.97, 0.5 * length, radius * 1.02

    def surface_point(u: float, v: float) -> tuple[float, float, float]:
        """u = azimuth (0 = +X), v = 1 crown .. 0 chin pole."""
        theta = u * 2 * math.pi
        phi = (1.0 - v) * math.pi
        x = math.sin(phi) * math.cos(theta) * rx
        y = math.cos(phi) * ry
        z = math.sin(phi) * math.sin(theta) * rz

        # Jaw taper: below the mouth the face narrows toward the chin.
        if y < 0.0:
            t = _smoothstep(y_mouth + 0.02 * length, y_chin_line, y)
            x *= 1.0 - (1.0 - style.jaw_taper) * t
            if z > 0:
                z += style.jaw_forward * t * _gauss2(x, 0.0, radius * 0.7, 0.05 * length)
            if style.double_chin > 0 and y < y_chin_line + 0.10 * length:
                dc = _smoothstep(y_chin_line + 0.10 * length, y_chin_line - 0.02 * length, y)
                y -= style.double_chin * dc * 0.5
                if z > -0.2 * radius:
                    z += style.double_chin * dc * 0.6
                x *= 1.0 + 0.25 * dc

        # Occiput keeps a real curve at the back of the skull.
        if z < 0:
            z -= style.occiput * _gauss2(x, y + 0.05 * length, radius * 0.9, 0.22 * length)

        front = _smoothstep(0.25 * radius, 0.75 * radius, z) if z > 0 else 0.0
        if front > 0:
            # Brow ridge across the whole brow line.
            z += style.brow_ridge * _gauss2(y - y_brow, 0.0, 0.9 * radius, 0.030 * length) * front
            # Eye sockets.
            eye_x = radius * 0.36
            for sign in (-1, 1):
                dent = _gauss2(x - sign * eye_x, y - y_eye, 0.055 * radius, 0.035 * length)
                z -= style.socket_depth * dent * front
            # Cheekbones with the gaunt hollow beneath them.
            for sign in (-1, 1):
                cb = _gauss2(x - sign * radius * 0.62, y - (y_eye - 0.10 * length),
                             0.16 * radius, 0.07 * length)
                x += sign * style.cheekbone * cb
                z += style.cheekbone * 0.7 * cb
                if style.cheekbone > 0:
                    hollow = _gauss2(x - sign * radius * 0.52, y - (y_eye - 0.22 * length),
                                     0.14 * radius, 0.08 * length)
                    x -= sign * style.cheekbone * 0.6 * hollow
                    z -= style.cheekbone * 0.5 * hollow
            # Temple hollows.
            for sign in (-1, 1):
                th = _gauss2(x - sign * radius * 0.92, y - (y_eye + 0.08 * length),
                             0.10 * radius, 0.09 * length)
                x -= sign * style.temple_hollow * th
            # Nose: ridge from the brow to the base, tip, nostril wings.
            nose_sigma_x = style.nose_width
            ridge = _smoothstep(y_brow, y_nose + 0.03 * length, y)
            if y < y_nose:
                ridge = ridge * (_smoothstep(y_nose - 0.05 * length, y_nose, y) * 0.4 + 0.6)
            nose_z = style.nose_reach * ridge * _gauss2(x, 0.0, nose_sigma_x, 0.5 * length)
            nose_z += style.nose_reach * 0.55 * _gauss2(x, y - y_nose, nose_sigma_x * 0.8, 0.030 * length)
            for sign in (-1, 1):
                wing = _gauss2(x - sign * nose_sigma_x * 1.15, y - y_nose + 0.012 * length,
                               nose_sigma_x * 0.55, 0.020 * length)
                z += style.nose_reach * 0.42 * wing
                x += sign * style.nose_reach * 0.30 * wing
            z += nose_z * front
            # Lip mound and the crease under it.
            z += 0.003 * _gauss2(y - (y_mouth + 0.018 * length), 0.0,
                                 0.6 * radius, 0.020 * length) * front
            z -= 0.0025 * _gauss2(y - y_mouth, 0.0, 0.7 * radius, 0.010 * length) * front
            # Chin.
            z += style.chin_bump * _gauss2(x, y - (y_chin_line + 0.05 * length),
                                           0.45 * radius, 0.055 * length) * front

        # Cheek fullness for round faces (applies past the front mask too).
        if style.cheek_full > 0:
            for sign in (-1, 1):
                cf = _gauss2(x - sign * radius * 0.55, y - (y_eye - 0.16 * length),
                             0.18 * radius, 0.10 * length)
                x += sign * style.cheek_full * cf
                z += style.cheek_full * 0.5 * cf

        return (cx + x, cy + y, cz + z)

    head_only = single("Head")
    grid: list[list[int]] = []
    for r in range(1, rings):
        v = 1.0 - r / rings
        row = []
        for s in range(segs):
            u = s / segs
            pos = surface_point(u, v)
            local_y = pos[1] - cy
            if jaw_blend and local_y < y_mouth:
                t = _smoothstep(y_mouth, y_chin_line * 0.9, local_y)
                weights = blend("Jaw", "Head", 0.40 * t)
            else:
                weights = head_only
            row.append(b._vert(pos, (u, v), "Head", weights))
        grid.append(row)
    top = b._vert((cx, cy + ry, cz), (0.5, 1.0), "Head", head_only)
    bottom_pos = surface_point(0.5, 0.0)
    bottom = b._vert(bottom_pos, (0.5, 0.0), "Head",
                     blend("Jaw", "Head", 0.40) if jaw_blend else head_only)

    for s in range(segs):
        nxt = (s + 1) % segs
        b._face([top, grid[0][s], grid[0][nxt]],
                [(0.5, 1.0), b.uvs[grid[0][s]], b.uvs[grid[0][nxt]]], "Head")
    for r in range(len(grid) - 1):
        for s in range(segs):
            nxt = (s + 1) % segs
            a, b1 = grid[r][s], grid[r][nxt]
            c, d = grid[r + 1][s], grid[r + 1][nxt]
            b._face([a, c, d, b1], [b.uvs[a], b.uvs[c], b.uvs[d], b.uvs[b1]], "Head")
    for s in range(segs):
        nxt = (s + 1) % segs
        b._face([bottom, grid[-1][nxt], grid[-1][s]],
                [(0.5, 0.0), b.uvs[grid[-1][nxt]], b.uvs[grid[-1][s]]], "Head")

    # Ears.
    for sign in (-1, 1):
        b.add_ellipsoid((cx + sign * rx * 0.97, eye_y - 0.012, cz - 0.015),
                        (0.010, 0.030, 0.019), 12, 8, head_only, "Head")

    # Neck: under the jaw down into the chest.
    neck_top = (cx, head_bone[1] - 0.01, cz - 0.004)
    neck_bottom = (cx, rig.rest("Chest", preset)[1] + 0.03, cz - 0.010)
    b.add_tube(
        [neck_top,
         ((neck_top[0] + neck_bottom[0]) / 2,
          (neck_top[1] + neck_bottom[1]) / 2,
          (neck_top[2] + neck_bottom[2]) / 2),
         neck_bottom],
        [body.neck_radius * 0.92, body.neck_radius, body.neck_radius * 1.15],
        [blend("Head", "Neck", 0.6), single("Neck"), blend("Neck", "Chest", 0.55)],
        14, "Head", cap_start=False, cap_end=False)


# --------------------------------------------------------------------------- skin body

def build_torso_skin(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    b.begin_surface("Skin")
    hips = rig.rest("Hips", preset)
    spine = rig.rest("Spine", preset)
    chest = rig.rest("Chest", preset)
    neck = rig.rest("Neck", preset)
    depth = preset.scalars["chestDepth"] * body.torso_depth_scale
    half_w = (preset.vectors["shoulder"][0] + preset.vectors["upperArm"][0] * 0.55) \
        * body.torso_width_scale
    b.add_tube(
        [(0, hips[1] - 0.10, 0),
         (0, hips[1] + 0.02, 0),
         (0, spine[1], 0),
         (0, chest[1], 0),
         (0, neck[1] + 0.02, 0)],
        [half_w * 0.72, half_w * 0.78, half_w * 0.74, half_w * 0.86, body.neck_radius * 1.3],
        [blend("Hips", "Spine", 0.7),
         blend("Hips", "Spine", 0.55),
         blend("Spine", "Chest", 0.55),
         blend("Chest", "Neck", 0.7),
         single("Neck")],
        16, "UnderBody", cap_start=True, cap_end=False,
        squash=(1.0, depth / max(half_w, 1e-4)))


def build_arms_skin(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    b.begin_surface("Skin")
    for suffix in ("Left", "Right"):
        upper = rig.rest("UpperArm" + suffix, preset)
        elbow = rig.rest("Forearm" + suffix, preset)
        wrist = rig.rest("Hand" + suffix, preset)
        mid_upper = tuple([upper[i] + (elbow[i] - upper[i]) * 0.5 for i in range(3)])
        mid_fore = tuple([elbow[i] + (wrist[i] - elbow[i]) * 0.5 for i in range(3)])
        b.add_tube(
            [(upper[0], upper[1] + 0.02, upper[2]),
             mid_upper,
             elbow,
             mid_fore,
             (wrist[0], wrist[1] + 0.01, wrist[2])],
            [body.arm_upper * 1.10, body.arm_upper, body.arm_elbow,
             body.arm_elbow * 0.86, body.arm_wrist],
            [blend("UpperArm" + suffix, "Shoulder" + suffix, 0.75),
             single("UpperArm" + suffix),
             blend("UpperArm" + suffix, "Forearm" + suffix, 0.5),
             blend("Forearm" + suffix, "UpperArm" + suffix, 0.7),
             blend("Forearm" + suffix, "Hand" + suffix, 0.75)],
            12, "Hands", cap_start=True, cap_end=False)


def build_hands(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Palm + four fingers + thumb; the finger row rides Fingers, the palm Hand."""
    b.begin_surface("Skin")
    for suffix in ("Left", "Right"):
        sign = 1 if suffix == "_R" else -1
        wrist = rig.rest("Hand" + suffix, preset)
        palm_center = (wrist[0], wrist[1] - 0.035, wrist[2] + 0.004)
        b.add_box(palm_center, (0.020, 0.040, 0.012), (0, 0, sign * 4),
                  single("Hand" + suffix), "Hands")
        finger_len = 0.062
        for i in range(4):
            fan = (i - 1.5) * 11.0
            base = (wrist[0] + sign * (i - 1.5) * 0.0105,
                    wrist[1] - 0.072,
                    wrist[2] + 0.010)
            b.add_box(
                (base[0], base[1] - finger_len * 0.32, base[2] + finger_len * 0.28),
                (0.0052, finger_len * 0.42, 0.0044),
                (math.radians(-24), math.radians(fan * sign), 0),
                single("Fingers" + suffix), "Hands")
        b.add_box(
            (wrist[0] - sign * 0.016, wrist[1] - 0.040, wrist[2] + 0.020),
            (0.0058, 0.026, 0.0050),
            (math.radians(-30), 0, math.radians(sign * 38)),
            single("Fingers" + suffix), "Hands")


def build_legs_skin(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    b.begin_surface("Skin")
    for suffix in ("Left", "Right"):
        hip = rig.rest("Thigh" + suffix, preset)
        knee = rig.rest("Shin" + suffix, preset)
        ankle = rig.rest("Foot" + suffix, preset)
        mid_thigh = tuple([hip[i] + (knee[i] - hip[i]) * 0.5 for i in range(3)])
        mid_shin = tuple([knee[i] + (ankle[i] - knee[i]) * 0.5 for i in range(3)])
        b.add_tube(
            [(hip[0], hip[1] + 0.03, hip[2]),
             mid_thigh,
             knee,
             mid_shin,
             (ankle[0], ankle[1] + 0.015, ankle[2])],
            [body.thigh * 1.06, body.thigh, body.knee, body.knee * 0.84, body.ankle],
            [blend("Thigh" + suffix, "Hips", 0.8),
             single("Thigh" + suffix),
             blend("Thigh" + suffix, "Shin" + suffix, 0.5),
             blend("Shin" + suffix, "Thigh" + suffix, 0.7),
             blend("Shin" + suffix, "Foot" + suffix, 0.75)],
            12, "Boots", cap_start=True, cap_end=False)


def build_feet(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    """Shoes as skin-surface geometry in the Boots region — how the cast wears them."""
    b.begin_surface("Skin")
    sole = preset.scalars["ankleHeight"]
    for suffix in ("Left", "Right"):
        ankle = rig.rest("Foot" + suffix, preset)
        shoe_c = (ankle[0], sole * 0.5, ankle[2] + 0.045)
        b.add_box(shoe_c, (0.036, sole * 0.5, 0.075),
                  (0, 0, 0), single("Foot" + suffix), "Boots")
        b.add_box((shoe_c[0], sole * 0.31, shoe_c[2] + 0.055),
                  (0.034, sole * 0.34, 0.030),
                  (0, 0, 0), single("Foot" + suffix), "Boots")


# --------------------------------------------------------------------------- garments

def build_trousers(b: PartBuilder, rig, preset, body: BodyStyle) -> None:
    b.begin_surface("Coat")
    for suffix in ("Left", "Right"):
        hip = rig.rest("Thigh" + suffix, preset)
        knee = rig.rest("Shin" + suffix, preset)
        ankle = rig.rest("Foot" + suffix, preset)
        mid_thigh = tuple([hip[i] + (knee[i] - hip[i]) * 0.5 for i in range(3)])
        mid_shin = tuple([knee[i] + (ankle[i] - knee[i]) * 0.55 for i in range(3)])
        b.add_tube(
            [(hip[0], hip[1] + 0.05, hip[2]),
             mid_thigh,
             (knee[0], knee[1], knee[2]),
             mid_shin,
             (ankle[0], ankle[1] + 0.055, ankle[2])],
            [body.thigh + 0.016, body.thigh + 0.014, body.knee + 0.013,
             body.knee + 0.012, body.ankle + 0.014],
            [blend("Thigh" + suffix, "Hips", 0.75),
             single("Thigh" + suffix),
             blend("Thigh" + suffix, "Shin" + suffix, 0.5),
             blend("Shin" + suffix, "Thigh" + suffix, 0.7),
             blend("Shin" + suffix, "Foot" + suffix, 0.6)],
            14, "Trousers", cap_start=False, cap_end=False)


def build_arm_tube(b: PartBuilder, rig, preset, body: BodyStyle, *,
                   region: str, radius_scale: float = 1.0,
                   end: str = "wrist", surface: str = "Coat") -> None:
    """A sleeve along one arm: shoulder -> elbow -> wrist (or stop at the elbow)."""
    b.begin_surface(surface)
    for suffix in ("Left", "Right"):
        upper = rig.rest("UpperArm" + suffix, preset)
        elbow = rig.rest("Forearm" + suffix, preset)
        wrist = rig.rest("Hand" + suffix, preset)
        mid_upper = tuple([upper[i] + (elbow[i] - upper[i]) * 0.5 for i in range(3)])
        mid_fore = tuple([elbow[i] + (wrist[i] - elbow[i]) * 0.5 for i in range(3)])
        pts = [(upper[0], upper[1] + 0.035, upper[2]), mid_upper, elbow]
        radii = [body.arm_upper * 1.35 * radius_scale,
                 body.arm_upper * 1.30 * radius_scale,
                 body.arm_elbow * 1.35 * radius_scale]
        weights = [blend("UpperArm" + suffix, "Shoulder" + suffix, 0.7),
                   single("UpperArm" + suffix),
                   blend("UpperArm" + suffix, "Forearm" + suffix, 0.5)]
        if end == "wrist":
            pts += [mid_fore, (wrist[0], wrist[1] + 0.015, wrist[2])]
            radii += [body.arm_elbow * 1.20 * radius_scale,
                      body.arm_wrist * 1.35 * radius_scale]
            weights += [blend("Forearm" + suffix, "UpperArm" + suffix, 0.7),
                        blend("Forearm" + suffix, "Hand" + suffix, 0.6)]
        b.add_tube(pts, radii, weights, 14, region,
                   cap_start=True, cap_end=(end != "wrist"), squash=(1.0, 1.05))


def torso_rings(b: PartBuilder, rig, preset, body: BodyStyle, *,
                rings: list[tuple[float, float, float, float, Weight]],
                region: str, sides: int = 18, surface: str = "Coat",
                cap_start: bool = True, cap_end: bool = True) -> None:
    """Loft a garment body from (y, half_width, depth, z_offset, weight) rings."""
    b.begin_surface(surface)
    spine = [(0.0, y, z_off) for (y, _w, _d, z_off, _wt) in rings]
    radii = [w for (_y, w, _d, _z, _wt) in rings]
    mean_squash = sum(d / max(_w, 1e-4) for (_y, _w, d, _z, _wt) in rings) / len(rings)
    weights = [wt for (_y, _w, _d, _z, wt) in rings]
    b.add_tube(spine, radii, weights, sides, region,
               cap_start=cap_start, cap_end=cap_end, squash=(1.0, mean_squash))
