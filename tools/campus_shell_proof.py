#!/usr/bin/env python3
"""Offline proof sheet for the campus shell. NOT a Unity render.

Reads Assets/Resources/World/campus_shell.json --- the same file a runtime builder would consume ---
and draws one sheet: a plan to check against the owner's zone map, and four views projected from the
camera descriptions in that file.

Every view comes from the same massing. The cameras are not chosen to flatter it: the eye-level view
is at 1.65 m from the ground, inside the courtyard, where a player would stand, and the classroom view
is from behind the west window at seated height. If a view is unreadable, the massing is unreadable,
not the drawing.

Nothing here is shaded. Faces are flat colour picked by which way they point, in the manner of a
nineteen-sixties competition plate: it keeps the sheet honest about the geometry, and it is the closest
a two-tone drawing gets to the reference images' cold concrete without a renderer.

Usage: python3 tools/campus_shell_proof.py [out.png]
Dependencies (not committed): matplotlib, numpy
"""

from __future__ import annotations

import json
import sys
from dataclasses import dataclass
from pathlib import Path

import matplotlib

matplotlib.use("Agg")

import matplotlib.patches as patches  # noqa: E402
import matplotlib.pyplot as plt  # noqa: E402
import numpy as np  # noqa: E402
from matplotlib.collections import PolyCollection  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
LAYOUT = ROOT / "Assets/Resources/World/campus_shell.json"
sys.path.insert(0, str(Path(__file__).resolve().parent))

import shell_model as massing  # noqa: E402  the shell's geometry, shared with the legibility gate


def choose_font() -> bool:
    """Use a CJK face if one is installed, and say so if not.

    matplotlib's default DejaVu has no Chinese in it: every label would come out as a row of boxes,
    which looks like a broken drawing rather than a missing font. The sheet is bilingual, so if no CJK
    face is present the labels fall back to English rather than to tofu.
    """
    from matplotlib import font_manager

    preference = ("Noto Sans CJK SC", "Noto Sans CJK JP", "Source Han Sans SC",
                  "WenQuanYi Zen Hei", "Microsoft YaHei", "SimHei", "PingFang SC")
    installed = {f.name for f in font_manager.fontManager.ttflist}
    for name in preference:
        if name in installed:
            matplotlib.rcParams["font.family"] = [name, "DejaVu Sans"]
            return True
    mathtext_safe = [n for n in matplotlib.rcParams["font.family"]]
    matplotlib.rcParams["font.family"] = mathtext_safe
    return False


HAS_CJK = choose_font()


def zh(chinese: str, english: str) -> str:
    """One label, in whichever script can actually be drawn here."""
    return chinese if HAS_CJK else english

PAPER = "#EDEAE1"
INK = "#1B1F21"
MUTED = "#5E6669"


# =============================================================================================
# Data

def load() -> dict:
    return json.loads(LAYOUT.read_text(encoding="utf-8"))


def hexc(name: str, data: dict) -> str:
    return "#" + data["materials"][name]


# =============================================================================================
# Geometry. Nothing is computed here: the marks come from tools/shell_model.py, the same reader
# tools/shell_legibility_check.py uses, so the sheet cannot show a shell that the builder does not build
# (and the gate cannot credit a mark the drawing never paints). `Box` used to be a local dataclass with the
# massing re-derived in Python -- two copies of one arithmetic, and the copies had already started to
# differ: the C# reads `layout.windows.reveal` while the drawing wrote `0.02` and `0.10` by hand.

def scene_boxes(data: dict) -> list[massing.Mark]:
    """Everything with faces to shade: storeys, roofs, the gate's piers and lintel, bands, fins, the slab.

    The ground grid and the mat are drawn as a pen line and a flat quad, and the objects as their own
    marks, so they are added by their own painters below rather than pretending to be solids here.
    """
    return [m for m in massing.marks(data) if m.family not in ("grid line", "mat", "object")]


def colour_of(mark: massing.Mark, data: dict) -> str:
    """The palette colour for a mark's role. The model carries the role, not the hex, so it stays renderable
    without matplotlib and the sheet stays the thing that knows what concrete looks like."""
    return hexc(mark.role, data)


def faces(mark: massing.Mark):
    """The mark's six faces as numpy quads, in the winding the shading expects."""
    for corners, normal in mark.face_corners():
        yield [np.array(c, dtype=float) for c in corners], np.array(normal, dtype=float)


def ground_lines(data: dict) -> list[tuple[np.ndarray, np.ndarray]]:
    """The grid bars' centre lines, read off the bars themselves: a line drawn at a different height than
    the box the builder lifts off the street is the kind of disagreement two copies of a formula make."""
    out = []
    for mark in massing.marks(data):
        if mark.family != "grid line":
            continue
        a, b = mark.centre_line()
        out.append((np.array(a, dtype=float), np.array(b, dtype=float)))
    return out


def mat_top(data: dict) -> np.ndarray | None:
    """The mat's top face as four corners, or None when the layout declares no mat."""
    for mark in massing.marks(data):
        if mark.family == "mat":
            return np.array([c for c in mark.face_corners()[4][0]], dtype=float)
    return None


# =============================================================================================
# Camera

class Camera:
    def __init__(self, eye, target, fov_degrees: float, aspect: float,
                 near: float = 0.4, far: float = 400.0):
        self.near = near
        self.far = far
        self.eye = np.asarray(eye, dtype=float)
        forward = np.asarray(target, dtype=float) - self.eye
        self.forward = forward / np.linalg.norm(forward)
        up_world = np.array([0.0, 1.0, 0.0])
        right = np.cross(self.forward, up_world)
        if np.linalg.norm(right) < 1e-6:
            right = np.array([1.0, 0.0, 0.0])
        self.right = right / np.linalg.norm(right)
        self.up = np.cross(self.right, self.forward)
        self.f = 1.0 / np.tan(np.radians(fov_degrees) * 0.5)
        self.aspect = aspect

    def project(self, points: np.ndarray):
        """Returns (ndc_xy, depth). depth is the distance along the view axis, positive in front."""
        rel = points - self.eye
        depth = rel @ self.forward
        x = (rel @ self.right) / np.where(np.abs(depth) < 1e-9, 1e-9, depth)
        y = (rel @ self.up) / np.where(np.abs(depth) < 1e-9, 1e-9, depth)
        return np.column_stack([x * self.f / self.aspect, y * self.f]), depth


def clip_near(poly: np.ndarray, depth: np.ndarray, near: float = 0.35):
    """Sutherland-Hodgman against the near plane. Without this a face crossing the eye inverts."""
    out_poly, out_depth = [], []
    n = len(poly)
    for i in range(n):
        cur, nxt = poly[i], poly[(i + 1) % n]
        dc, dn = depth[i], depth[(i + 1) % n]
        cur_in, nxt_in = dc >= near, dn >= near
        if cur_in:
            out_poly.append(cur)
            out_depth.append(dc)
        if cur_in != nxt_in:
            t = (near - dc) / (dn - dc)
            out_poly.append(cur + (nxt - cur) * t)
            out_depth.append(near)
    return out_poly, out_depth


def shade(colour: str, normal: np.ndarray, sun: np.ndarray) -> str:
    """Flat tonal step by facing. No gradients: four tones, so the drawing stays a drawing."""
    lambert = float(np.clip(normal @ sun, -1.0, 1.0))
    base = np.array(matplotlib.colors.to_rgb(colour))
    if normal[1] > 0.7:
        factor = 1.22
    elif normal[1] < -0.7:
        factor = 0.55
    else:
        factor = 0.80 + 0.42 * (lambert * 0.5 + 0.5)
    return matplotlib.colors.to_hex(np.clip(base * factor, 0.0, 1.0))


SUN = np.array([-0.55, 0.62, 0.56])
SUN = SUN / np.linalg.norm(SUN)


def visible_poly(camera: Camera, corners, near: float | None = None):
    """Project one face and keep it only if it survives the near and far planes.

    The far plane matters more than it sounds: the ground grid is 72 m across and some of it sits
    behind the camera, and a segment that crosses the eye projects to a line through the whole picture.
    """
    near = camera.near if near is None else near
    poly, depth = camera.project(np.array(corners, dtype=float))
    poly, depth = clip_near(poly, depth, near)
    if len(poly) < 3:
        return None
    if max(depth) > camera.far:
        return None
    return np.asarray(poly, dtype=float)


def draw_scene(ax, data, camera: Camera, *, line_width: float = 0.35):
    boxes = scene_boxes(data)

    # The plan is a rectangle of the world; without a far plane the street grid behind the camera
    # would be drawn across the picture as a straight line. Keep only what is in front, and near.
    far = camera.far
    boxes = [b for b in boxes if (np.hypot((b.x0 + b.x1) * 0.5 - camera.eye[0],
                                           (b.z0 + b.z1) * 0.5 - camera.eye[2])) < far]

    polys, depths, colours, edges = [], [], [], []
    kept_depths = []

    for box in boxes:
        for corners, normal in faces(box):
            poly = visible_poly(camera, corners)
            if poly is None:
                continue
            centre = np.mean(np.array(corners, dtype=float), axis=0)
            depth = float(np.linalg.norm(centre - camera.eye))
            polys.append(poly)
            depths.append(depth)
            kept_depths.append(depth)
            colours.append(shade(colour_of(box, data), normal, SUN))
            # Only the silhouette and the roof planes get a line: a wireframe reads as a model, and a
            # model is not what this sheet is for.
            edges.append(INK if abs(normal[1]) > 0.7 else "none")

    # Stable, because two of this shell's surfaces are exactly coplanar with each other -- a pane of glass
    # set flush into a wall face -- and an unstable sort makes which one paints on top a property of
    # numpy's quicksort. The list above is in mass-then-fins-then-glass order so the openings win, and
    # "so the openings win" has to be a guarantee, not a coincidence of tie-breaking.
    order = np.argsort(-np.array(depths), kind="stable")
    collection = PolyCollection([polys[i] for i in order],
                                facecolors=[colours[i] for i in order],
                                edgecolors=[edges[i] for i in order],
                                linewidths=line_width, antialiased=True, zorder=2)
    ax.add_collection(collection)

    # Ground: grid lines only, no surface under them.
    #
    # Each segment is clipped in camera space, before any division by depth. Clipping in screen space
    # after projecting is the wrong order: a segment with one end behind the eye still produces a
    # finite endpoint, and the projected line then runs across the whole sheet. That artefact is what
    # made the first draft of this sheet unreadable.
    grid = ground_lines(data)
    from matplotlib.collections import LineCollection
    segments = []
    for a, b in grid:
        a = np.asarray(a, dtype=float)
        b = np.asarray(b, dtype=float)
        da = float((a - camera.eye) @ camera.forward)
        db = float((b - camera.eye) @ camera.forward)
        near = camera.near
        if da < near and db < near:
            continue
        if da < near:
            a = a + (b - a) * ((near - da) / (db - da))
            da = near
        elif db < near:
            b = b + (a - b) * ((near - db) / (da - db))
            db = near
        if max(da, db) > camera.far:
            continue
        pa, _ = camera.project(a[None, :])
        pb, _ = camera.project(b[None, :])
        segments.append([pa[0], pb[0]])

    ax.add_collection(LineCollection(segments, colors=hexc("grid", data), linewidths=0.26,
                                     alpha=0.8, zorder=1))

    # The red mat: the one saturated thing, laid where the grid runs out.
    c = mat_top(data)
    poly = visible_poly(camera, c) if c is not None else None
    if poly is not None:
        ax.add_patch(patches.Polygon(poly, closed=True, facecolor=hexc("red", data),
                                     edgecolor="none", alpha=0.92, zorder=1.5))

    # The objects on the mat: flat marks, small enough to be furniture and not props to inspect.
    for obj in data["objects"]:
        draw_object(ax, camera, obj, data)

    # The crop follows the solids, not the grid. A ground plane runs to the horizon in every view;
    # letting it set the frame shrinks the building to a speck and puts the vanishing point in the
    # middle of the sheet.
    ax.set_aspect("equal")
    if polys:
        # Crop to the shapes whose centres are actually in front of the camera. A face clipped at the near
        # plane can project a kilometre off to the side, and one of those is enough to shrink the building
        # to a speck in the corner of its own sheet.
        keep = [p for p, d in zip(polys, kept_depths) if d <= camera.far]
        if keep:
            allx = np.concatenate([p[:, 0] for p in keep])
            ally = np.concatenate([p[:, 1] for p in keep])
            mid_x, mid_y = (allx.min() + allx.max()) * 0.5, (ally.min() + ally.max()) * 0.5
            half = max(allx.max() - allx.min(), ally.max() - ally.min()) * 0.5 * 1.10
            half = max(half, 1.0)
            ax.set_xlim(mid_x - half, mid_x + half)
            ax.set_ylim(mid_y - half, mid_y + half)


def draw_object(ax, camera: Camera, obj: dict, data: dict):
    x, z, yaw = obj["x"], obj["z"], np.radians(obj["yaw"])
    base = data["frame"]["streetY"]
    h = obj["height"]
    w = obj.get("length", 0.5)
    drop = np.array([np.cos(yaw) * w * 0.5, 0.0, np.sin(yaw) * w * 0.5])
    centre = np.array([x, base, z])
    a = centre - drop
    b = centre + drop
    top_a = a + np.array([0, h, 0])
    top_b = b + np.array([0, h, 0])
    quad = np.array([a, b, top_b, top_a])
    poly = visible_poly(camera, quad)
    if poly is not None:
        ax.add_patch(patches.Polygon(poly, closed=True, facecolor=hexc("steelDark", data),
                                     edgecolor="none", zorder=1.8))


# =============================================================================================
# Plan

def draw_plan(ax, data):
    ax.set_facecolor(PAPER)

    # The grid, in plan: the giveaway that the ground is drawn and not built. Drawn from the bars the
    # builder lifts off the street, so the plan's hairlines and the scene's boxes are the same geometry.
    for mark in massing.marks(data):
        if mark.family != "grid line":
            continue
        a, b = mark.centre_line()
        ax.plot([a[0], b[0]], [a[2], b[2]], color=hexc("grid", data), lw=0.3, alpha=0.55, zorder=1)

    for mark in massing.marks(data):
        if mark.family != "mat":
            continue
        ax.add_patch(patches.Rectangle((mark.x0, mark.z0), mark.x1 - mark.x0, mark.z1 - mark.z0,
                                       facecolor=hexc("red", data), edgecolor="none", alpha=0.85, zorder=2))

    for index, block in enumerate(data["blocks"], start=1):
        ax.add_patch(patches.Rectangle((block["minX"], block["minZ"]),
                                       block["maxX"] - block["minX"], block["maxZ"] - block["minZ"],
                                       facecolor=hexc("concrete", data),
                                       edgecolor=INK, lw=0.6, zorder=3))
        if len(block["floors"]) == 1:
            # One storey: washed out, so the sheet shows which masses are full height.
            ax.add_patch(patches.Rectangle((block["minX"], block["minZ"]),
                                           block["maxX"] - block["minX"], block["maxZ"] - block["minZ"],
                                           facecolor=PAPER, edgecolor=INK, lw=0.5, alpha=0.42, zorder=3.1))
        # A key number, haloed, at the block's middle: names in the plan collide on 3 m wide slabs.
        cx, cz = (block["minX"] + block["maxX"]) * 0.5, (block["minZ"] + block["maxZ"]) * 0.5
        ax.text(cx, cz, str(index), ha="center", va="center", fontsize=7.0, color=INK,
                zorder=6, fontweight="bold",
                bbox=dict(boxstyle="circle,pad=0.22", facecolor=PAPER, edgecolor=INK, lw=0.6))

    # The openings, drawn as what they are: rectangles the shell leaves empty on the storeys they name.
    # Their labels come from the file, so a renamed void cannot leave a stale annotation on the plan.
    void_labels = {
        "classroom_opening": (zh("教室：这一层从楼板里切出来", "the classroom: cut out of this storey"),
                              (0.5, 0.72)),
        "fall_slot": (zh("门前的空档：一直通到街面", "the slot in front of the room, down to the street"),
                      (0.5, 0.28)),
    }
    for gap in data.get("voids", []):
        ax.add_patch(patches.Rectangle((gap["minX"], gap["minZ"]),
                                       gap["maxX"] - gap["minX"], gap["maxZ"] - gap["minZ"],
                                       facecolor=PAPER, edgecolor=MUTED, lw=0.5,
                                       ls=(0, (2, 2)), alpha=0.9, zorder=3.4))
        text, (fx, fz) = void_labels.get(gap["id"], (gap.get("label", gap["id"]), (0.5, 0.5)))
        ax.text(gap["minX"] + (gap["maxX"] - gap["minX"]) * fx,
                gap["minZ"] + (gap["maxZ"] - gap["minZ"]) * fz,
                text, ha="center", va="center", fontsize=5.6, color=MUTED, zorder=6)

    # The classroom, so the sheet can be read against the room it belongs to.
    room = data["classroomFootprint"]
    ax.add_patch(patches.Rectangle((room["minX"], room["minZ"]),
                                   room["maxX"] - room["minX"], room["maxZ"] - room["minZ"],
                                   facecolor="none", edgecolor=hexc("red", data), lw=0.9,
                                   ls=(0, (4, 2)), zorder=4))
    ax.annotate(zh("教室（主角在此醒来）", "classroom (the room you wake in)"),
                xy=((room["minX"] + room["maxX"]) * 0.5, room["maxZ"]),
                xytext=((room["minX"] + room["maxX"]) * 0.5 - 5.0, room["maxZ"] + 4.4),
                fontsize=6.0, color=hexc("red", data), ha="center",
                arrowprops=dict(arrowstyle="->", color=hexc("red", data), lw=0.7), zorder=6)

    for slab in data.get("liftedSlabs", []):
        ax.add_patch(patches.Rectangle((slab["minX"], slab["minZ"]),
                                       slab["maxX"] - slab["minX"], slab["maxZ"] - slab["minZ"],
                                       facecolor=hexc("concretePale", data), edgecolor=INK,
                                       lw=0.8, ls=(0, (3, 1.6)), alpha=0.55, zorder=4.2))
        ax.text((slab["minX"] + slab["maxX"]) * 0.5, slab["minZ"] + 1.2,
                zh(f"悬空楼板（{slab['y']:.1f} m）", f"lifted slab, {slab['y']:.1f} m"), ha="center", va="bottom",
                fontsize=6.2, color=INK, zorder=5)

    # The fins, seen from above: 34 lines where a wall would be, each one the centre line of the blade the
    # builder stands off the wall face. Counted from the model, so a run that changes count or projection
    # moves here without anybody editing this loop.
    for mark in massing.marks(data):
        if mark.family != "fin":
            continue
        a, b = mark.centre_line()
        ax.plot([a[0], b[0]], [a[2], b[2]], color=hexc("steelDark", data), lw=0.45, zorder=4.4)

    # The crop (buildings and mat, not the whole grid) is declared in the layout, because the legibility
    # gate needs the same rectangle to turn metres into sheet pixels. See sheet_plan().
    ax.set_aspect("equal")
    ax.axis("off")



# =============================================================================================

def sheet_plan(data, out: Path) -> None:
    """The plan on its own, big enough to read against the owner's zone map."""
    plan = data["legibility"]["sheet"]["plan"]
    figure = plt.figure(figsize=(plan["figureWidthIn"], plan["figureHeightIn"]), dpi=plan["dpi"])
    figure.patch.set_facecolor(PAPER)
    ax = figure.add_axes(plan["axes"])
    ax.set_xlim(plan["limitX"][0], plan["limitX"][1])
    ax.set_ylim(plan["limitY"][0], plan["limitY"][1])
    draw_plan(ax, data)

    figure.text(0.04, 0.958, zh("总平面：校园外壳", "Site plan: the campus shell"),
                fontsize=15, color=INK, fontweight="bold")
    figure.text(0.04, 0.914,
                zh("同一份 campus_shell.json 的俯视图，用来和作者给的区划草图对照。只做外壳与屋顶：没有室内、没有楼梯、没有可走的路。",
                   "The same campus_shell.json, seen from above, to compare against the zone map. Shell and roof "
                   "only: no rooms, no stairs, nothing walkable."),
                fontsize=7.6, color=MUTED, va="top")

    slab = data["liftedSlabs"][0]
    counts = {louvre["id"]: louvre["count"] for louvre in data["louvres"]}
    notes = (
        f"1  楼板悬空 —— 一块 {slab['maxX'] - slab['minX']:.0f} × {slab['maxZ'] - slab['minZ']:.0f} m 的楼板停在 "
        f"{slab['y']:.1f} m，和楼下同一厚度、同一柱网，下面什么都没有。\n"
        f"2  翼片比墙长 —— 中庭立面 {counts.get('louvre_fin_court', 0)} 片、北立面 "
        f"{counts.get('louvre_fin_north', 0)} 片，两组都伸出墙体两端。\n"
        "3  连廊通向无物 —— 东侧那段连廊从南翼出去，停在离地 4.2 m 的中庭上空，另一头没有楼。\n"
        "4  没有地面的网格 —— 整片场地只是一层线，没有面；线铺在街面上，跑过建筑脚下，再跑出去。\n"
        "5  窗户对不上层 —— 两翼的窗带用了不同的间距，转角处永远对不齐。"
    )
    notes_en = (
        f"1  A floor in the air - {slab['maxX'] - slab['minX']:.0f} x {slab['maxZ'] - slab['minZ']:.0f} m of slab at "
        f"{slab['y']:.1f} m, the block's own thickness and bay, with nothing underneath it.\n"
        f"2  Fins that outlast the wall - {counts.get('louvre_fin_court', 0)} on the courtyard face, "
        f"{counts.get('louvre_fin_north', 0)} on the north, both running past the wall's ends.\n"
        "3  A corridor to nothing - the east link leaves the south arm and stops 4.2 m above the courtyard.\n"
        "4  A grid with no ground - lines only, no surface, on the street and out past the buildings.\n"
        "5  Windows that never line up - the two arms use different spacings, so the corner never matches."
    )
    labels = [b.get("label", b["id"]) for b in data["blocks"]]
    labels_en = [b.get("labelEn", b["id"]) for b in data["blocks"]]
    key = "   ".join(f"{i} {name}" for i, name in enumerate(labels, start=1))
    key_en = "   ".join(f"{i} {name}" for i, name in enumerate(labels_en, start=1))
    figure.text(0.04, 0.186, zh(key, key_en), fontsize=7.6, color=INK, va="top")
    figure.text(0.04, 0.128, zh("这张图里故意做错的五件事\n\n", "The five things this plan gets wrong on purpose\n\n")
                + zh(notes, notes_en), fontsize=7.0, color=MUTED, va="top", linespacing=1.75)

    out.parent.mkdir(parents=True, exist_ok=True)
    figure.savefig(out, facecolor=PAPER)
    plt.close(figure)
    print(f"wrote {out}")


def sheet_views(data, out: Path) -> None:
    """Four large views: the shell as you would actually meet it."""
    import matplotlib.gridspec as gridspec

    sheet = data["legibility"]["sheet"]["views"]
    figure_w, figure_h = sheet["figureWidthIn"], sheet["figureHeightIn"]
    figure = plt.figure(figsize=(figure_w, figure_h), dpi=sheet["dpi"])
    figure.patch.set_facecolor(PAPER)
    grid = gridspec.GridSpec(sheet["rows"], sheet["columns"], figure=figure,
                             left=sheet["left"], right=sheet["right"], top=sheet["top"],
                             bottom=sheet["bottom"], wspace=sheet["wspace"], hspace=sheet["hspace"])

    views = {v["id"]: v for v in data["viewpoints"]}
    # Which viewpoints reach the sheet, and in which cell, is the layout's decision and not this file's:
    # tools/shell_legibility_check.py only lets a thin mark be excused by a view that is drawn here.
    drawn = sheet["drawn"]
    cells = {view_id: grid[i // sheet["columns"], i % sheet["columns"]] for i, view_id in enumerate(drawn)}

    for view_id, cell in cells.items():
        ax = figure.add_subplot(cell)
        ax.set_facecolor(PAPER)
        view = views[view_id]
        box = ax.get_position()
        camera = Camera(view["eye"], view["target"], view["fovDegrees"],
                        aspect=(box.width * figure_w) / (box.height * figure_h),
                        near=view["near"], far=view["far"])
        draw_scene(ax, data, camera)
        ax.axis("off")
        ax.set_title(zh(view["label"], view["labelEn"]), fontsize=9.4, color=INK, loc="left", pad=6)
        ax.text(0.0, -0.045, zh(view["note"], view["noteEn"]), transform=ax.transAxes,
                fontsize=6.6, color=MUTED, va="top", wrap=True)

    figure.text(0.012, 0.962,
                zh("校园外壳：从四个位置看", "The campus shell, from four positions"),
                fontsize=15, color=INK, fontweight="bold")
    figure.text(0.012, 0.938,
                zh("四个视点的位置写在 campus_shell.json 里，投影是算出来的，不是画出来的。"
                   "离线绘制，不是 Unity 渲染。总平面另见 campus-shell-plan.png。",
                   "The four camera positions live in campus_shell.json and the projections are computed, not "
                   "drawn by hand. Offline drawing, not a Unity render. The plan is in campus-shell-plan.png.")
                if HAS_CJK else
                "The four camera positions live in campus_shell.json and the projections are computed, not drawn "
                "by hand. Offline drawing, not a Unity render. The plan is in campus-shell-plan.png.",
                fontsize=7.8, color=MUTED, va="top")

    figure.text(0.012, 0.112,
                zh("为什么是这五件：第二张参考图把整栋楼立在海浪里，第四张把一块楼板挂在空中，第一张本身就是一整面翼片墙。"
                   "它们共同的动作是——把一个本来有道理的结构，放在一个它撑不住的位置上。",
                   "Why these five: the second reference stands a building in the surf, the fourth hangs a slab in "
                   "the sky, the first is already a wall of fins. The shared move is to take a structure that is "
                   "perfectly reasonable and put it where it cannot hold."),
                fontsize=7.2, color=INK, va="top")

    out.parent.mkdir(parents=True, exist_ok=True)
    figure.savefig(out, facecolor=PAPER)
    plt.close(figure)
    print(f"wrote {out}")


def main() -> int:
    out_dir = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "docs/images"
    data = load()
    sheet_plan(data, out_dir / "campus-shell-plan.png")
    sheet_views(data, out_dir / "campus-shell-views.png")
    return 0


if __name__ == "__main__":
    sys.exit(main())
