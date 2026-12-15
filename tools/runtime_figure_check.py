#!/usr/bin/env python3
"""Offline gate for the runtime character figure assets.

``AuthoredFigureAsset.cs`` reads ``Assets/Resources/Character/Figures/*.bytes``
in Player builds, where no FBX importer and no AssetDatabase exist. This gate
proves, without Unity, that those bytes still describe the three committed FBX
figures:

* header/version/format tag, payload length and CRC32;
* canonical 26-bone names parsed from ``HumanoidRig.cs``;
* a geometry digest recomputed from the FBX itself (not just a stored label);
* the source FBX SHA-256 still matches the file in the repository;
* one UV per vertex, inside the atlas regions reserved for its own surface;
* four normalised bone influences per vertex, all naming real bones;
* triangle indices in range, submeshes in ``CharacterSurface`` order;
* feet on the floor, height inside the proportion table's allowance;
* front-of-head triangles wound the way Unity's clockwise front faces require;
* byte-for-byte reproducibility with ``export_runtime_figures.py --write``.

A ``PASS`` here is a statement about bytes and geometry. It is not a Unity
compile, a Player build, or a judgement that the figures look good.
"""
from __future__ import annotations

import argparse
import hashlib
import math
import re
import struct
import sys
import zlib
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools" / "character_pipeline"))

import export_runtime_figures as exporter  # noqa: E402
import rig_source  # noqa: E402

ATLAS_FILE = ROOT / "Assets" / "Scripts" / "Character" / "CharacterUvAtlas.cs"
REGION_PATTERN = re.compile(
    r"new\s+CharacterUvRegion\(\s*CharacterUvRegions\.(\w+)\s*,\s*"
    r"CharacterSurface\.(\w+)\s*,\s*CharacterUvBand\.\w+\s*,\s*"
    r"(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)"
)
CONST_PATTERN = {
    "SheetTexels": re.compile(r"public const int SheetTexels\s*=\s*(\d+)"),
    "Cells": re.compile(r"public const int Cells\s*=\s*(\d+)"),
    "BleedTexels": re.compile(r"public const int BleedTexels\s*=\s*(\d+)"),
}
SURFACE_ORDER = exporter.SURFACE_ORDER
UV_TOLERANCE = 0.002


class CheckError(ValueError):
    pass


@dataclass(frozen=True)
class ParsedAsset:
    role: str
    version: int
    role_code: int
    surface_count: int
    bone_count: int
    vertex_count: int
    index_count: int
    surface_counts: tuple[int, ...]
    fbx_sha256: bytes
    geometry_digest: bytes
    payload_length: int
    payload_crc: int
    bone_names: tuple[str, ...]
    vertices: tuple[tuple[float, float, float], ...]
    normals: tuple[tuple[float, float, float], ...]
    uvs: tuple[tuple[float, float], ...]
    weights: tuple[tuple[tuple[int, float], ...], ...]
    indices: tuple[int, ...]


def _atlas_regions() -> dict[int, list[tuple[float, float, float, float]]]:
    text = ATLAS_FILE.read_text(encoding="utf-8")
    values: dict[str, int] = {}
    for name, pattern in CONST_PATTERN.items():
        match = pattern.search(text)
        if match is None:
            raise CheckError(f"CharacterUvAtlas.cs does not declare {name}.")
        values[name] = int(match.group(1))
    sheet = values["SheetTexels"]
    cells = values["Cells"]
    bleed = values["BleedTexels"]
    pad = bleed / sheet
    regions: dict[int, list[tuple[float, float, float, float]]] = {i: [] for i in range(len(SURFACE_ORDER))}
    for match in REGION_PATTERN.finditer(text):
        _region, surface, cell_x, cell_y, cell_w, cell_h = match.groups()
        if surface not in SURFACE_ORDER:
            raise CheckError(f"CharacterUvAtlas.cs names unknown surface {surface}.")
        index = SURFACE_ORDER.index(surface)
        rect = (
            int(cell_x) / cells + pad,
            int(cell_y) / cells + pad,
            int(cell_w) / cells - 2 * pad,
            int(cell_h) / cells - 2 * pad,
        )
        regions[index].append(rect)
    for surface, rects in regions.items():
        if not rects:
            raise CheckError(f"CharacterUvAtlas.cs has no regions for {SURFACE_ORDER[surface]}.")
    return regions


def parse_asset(role: str, data: bytes) -> ParsedAsset:
    if len(data) < exporter.HEADER_SIZE:
        raise CheckError("asset is shorter than its 160-byte header.")
    header = data[:exporter.HEADER_SIZE]
    if header[:4] != exporter.ASSET_MAGIC:
        raise CheckError("bad magic; expected PSFG.")
    version = struct.unpack_from("<I", header, 4)[0]
    if version != exporter.ASSET_VERSION:
        raise CheckError(f"unsupported asset version {version}; expected {exporter.ASSET_VERSION}.")
    if header[112:128] != exporter.FORMAT_TAG:
        raise CheckError("format tag is not PS-FIGURE-RT1.")
    if any(header[128:]):
        raise CheckError("reserved header bytes are not zero.")

    role_code = header[8]
    surface_count = header[9]
    bone_count = struct.unpack_from("<H", header, 10)[0]
    vertex_count = struct.unpack_from("<I", header, 12)[0]
    index_count = struct.unpack_from("<I", header, 16)[0]
    surface_counts = tuple(struct.unpack_from("<I", header, 20 + 4 * i)[0] for i in range(surface_count))
    fbx_sha256 = header[40:72]
    geometry_digest = header[72:104]
    payload_length = struct.unpack_from("<I", header, 104)[0]
    payload_crc = struct.unpack_from("<I", header, 108)[0]
    payload = data[exporter.HEADER_SIZE:]

    if len(payload) != payload_length:
        raise CheckError(f"header declares {payload_length} payload bytes, file has {len(payload)}.")
    if zlib.crc32(payload) & 0xFFFFFFFF != payload_crc:
        raise CheckError("payload CRC32 mismatch; the asset is truncated or corrupt.")
    if role_code != exporter.ROLES[role]["code"]:
        raise CheckError(f"asset carries role code {role_code}, expected {exporter.ROLES[role]['code']}.")
    if not (1 <= surface_count <= exporter.MAX_SURFACES):
        raise CheckError(f"surface count {surface_count} is outside 1..{exporter.MAX_SURFACES}.")
    if surface_count != exporter.ROLES[role]["surfaces"]:
        raise CheckError(f"role {role} should have {exporter.ROLES[role]['surfaces']} surfaces, asset has {surface_count}.")
    if sum(surface_counts) != index_count:
        raise CheckError("per-surface index counts do not add up to the header's index count.")
    if any(count == 0 or count % 3 for count in surface_counts):
        raise CheckError(f"a submesh is empty or not triangulated: {surface_counts}.")
    if bone_count != 26 or vertex_count < 500 or index_count < 2400:
        raise CheckError("implausible bone/vertex/triangle counts for an authored figure.")

    expected_length = (
        vertex_count * 12  # positions
        + vertex_count * 12  # normals
        + vertex_count * 8  # uv
        + vertex_count * 24  # four (ushort, float) influences
        + index_count * 4
    )
    offset = 0
    bone_names: list[str] = []
    for _ in range(bone_count):
        if offset + 2 > len(payload):
            raise CheckError("payload ends inside the bone-name table.")
        length = struct.unpack_from("<H", payload, offset)[0]
        offset += 2
        if offset + length > len(payload):
            raise CheckError("payload ends inside a bone name.")
        bone_names.append(payload[offset:offset + length].decode("utf-8"))
        offset += length
    bone_table_length = offset
    if len(payload) - bone_table_length != expected_length:
        raise CheckError(
            f"fixed-size payload is {len(payload) - bone_table_length} bytes, expected {expected_length}."
        )

    def floats(count: int, components: int) -> tuple[tuple[float, ...], ...]:
        nonlocal offset
        size = count * components * 4
        if offset + size > len(payload):
            raise CheckError("payload ends inside a float array.")
        flat = struct.unpack_from(f"<{count * components}f", payload, offset)
        offset += size
        return tuple(tuple(flat[i * components:(i + 1) * components]) for i in range(count))

    vertices = tuple((v[0], v[1], v[2]) for v in floats(vertex_count, 3))
    normals = tuple((n[0], n[1], n[2]) for n in floats(vertex_count, 3))
    uvs = tuple((uv[0], uv[1]) for uv in floats(vertex_count, 2))

    weights: list[tuple[tuple[int, float], ...]] = []
    for _ in range(vertex_count):
        if offset + 24 > len(payload):
            raise CheckError("payload ends inside the bone-weight table.")
        entries = []
        for _slot in range(4):
            bone, weight = struct.unpack_from("<Hf", payload, offset)
            offset += 6
            entries.append((bone, weight))
        weights.append(tuple(entries))

    if offset + index_count * 4 > len(payload):
        raise CheckError("payload ends inside the triangle index table.")
    indices = struct.unpack_from(f"<{index_count}I", payload, offset)
    offset += index_count * 4
    if offset != len(payload):
        raise CheckError(f"{len(payload) - offset} unaccounted payload bytes remain.")

    return ParsedAsset(
        role=role, version=version, role_code=role_code, surface_count=surface_count,
        bone_count=bone_count, vertex_count=vertex_count, index_count=index_count,
        surface_counts=surface_counts, fbx_sha256=fbx_sha256, geometry_digest=geometry_digest,
        payload_length=payload_length, payload_crc=payload_crc, bone_names=tuple(bone_names),
        vertices=vertices, normals=normals, uvs=uvs, weights=tuple(weights), indices=indices,
    )


def _cross(a: tuple[float, float, float], b: tuple[float, float, float],
           c: tuple[float, float, float]) -> tuple[float, float, float]:
    u = (b[0] - a[0], b[1] - a[1], b[2] - a[2])
    v = (c[0] - a[0], c[1] - a[1], c[2] - a[2])
    return (
        u[1] * v[2] - u[2] * v[1],
        u[2] * v[0] - u[0] * v[2],
        u[0] * v[1] - u[1] * v[0],
    )


def check_winding(role: str, asset: ParsedAsset, preset: rig_source.Preset) -> list[str]:
    """Front-of-head triangles must be wound for Unity's clockwise front faces.

    Unity culls the side opposite a triangle's right-handed cross-product
    normal, so on the front of a head (+Z) that normal has to point -Z. A
    mirrored export still has valid vertices, UVs and weights; only this check
    notices that the whole cast would render inside-out.
    """
    skull_y = rig_source.Rig().rest("Head", preset)[1] + preset.scalars["headLength"] * 0.52
    band = preset.scalars["headLength"] * 0.55
    radius = preset.scalars["headRadius"]
    skin_triangles = asset.indices[:asset.surface_counts[0]]
    inward = outward = 0
    for offset in range(0, len(skin_triangles), 3):
        a = asset.vertices[skin_triangles[offset]]
        b = asset.vertices[skin_triangles[offset + 1]]
        c = asset.vertices[skin_triangles[offset + 2]]
        centre = ((a[0] + b[0] + c[0]) / 3, (a[1] + b[1] + c[1]) / 3, (a[2] + b[2] + c[2]) / 3)
        if abs(centre[1] - skull_y) > band or centre[2] < 0.02 or abs(centre[0]) > radius * 1.5:
            continue
        normal_z = _cross(a, b, c)[2]
        if normal_z < -1e-9:
            inward += 1
        elif normal_z > 1e-9:
            outward += 1
    if inward == 0 or outward > inward // 4:
        return [
            f"{role}: front-of-head winding looks flipped (inward={inward}, outward={outward})"
        ]
    return []


def check_role(role: str) -> list[str]:
    problems: list[str] = []
    path = exporter.asset_path(role)
    if not path.is_file():
        return [f"{role}: missing {exporter._display_path(path)}"]
    data = path.read_bytes()
    try:
        asset = parse_asset(role, data)
    except (CheckError, struct.error, UnicodeDecodeError) as error:
        return [f"{role}: {error}"]

    spec = exporter.ROLES[role]
    canonical_bones, _index = exporter._canonical_bones()
    if asset.bone_names != canonical_bones:
        problems.append(f"{role}: bone-name table does not match HumanoidBones.All order")
    if asset.surface_counts != tuple(asset.surface_counts):
        problems.append(f"{role}: surface counts are inconsistent")

    fbx_path = ROOT / "Assets" / "Art" / "Characters" / spec["folder"] / "Models" / f"{spec['folder']}.fbx"
    if not fbx_path.is_file():
        problems.append(f"{role}: source FBX is missing at {fbx_path.relative_to(ROOT)}")
    elif hashlib.sha256(fbx_path.read_bytes()).digest() != asset.fbx_sha256:
        problems.append(f"{role}: stored FBX SHA-256 no longer matches the committed FBX")

    try:
        source = exporter.extract_figure(role)
    except Exception as error:  # noqa: BLE001 - re-derivation must never pass silently
        problems.append(f"{role}: could not re-derive geometry from FBX: {error}")
        source = None
    if source is not None:
        if source.geometry_digest != asset.geometry_digest:
            problems.append(f"{role}: geometry digest does not match the FBX-derived mesh")
        if source.vertex_count != asset.vertex_count or source.index_count != asset.index_count:
            problems.append(f"{role}: vertex/triangle counts do not match the FBX")
        if source.surface_counts != asset.surface_counts:
            problems.append(f"{role}: submesh sizes do not match the FBX")

    regions = _atlas_regions()
    cursor = 0
    for surface, count in enumerate(asset.surface_counts):
        rects = regions.get(surface, [])
        for index in asset.indices[cursor:cursor + count]:
            if index >= asset.vertex_count:
                problems.append(f"{role}: triangle index {index} is outside {asset.vertex_count} vertices")
                continue
            u, v = asset.uvs[index]
            if not any(
                rect[0] - UV_TOLERANCE <= u <= rect[0] + rect[2] + UV_TOLERANCE
                and rect[1] - UV_TOLERANCE <= v <= rect[1] + rect[3] + UV_TOLERANCE
                for rect in rects
            ):
                problems.append(
                    f"{role}: {SURFACE_ORDER[surface]} UV ({u:.4f}, {v:.4f}) is outside every atlas region"
                )
                break
        cursor += count

    for vertex, influences in enumerate(asset.weights):
        total = sum(weight for _bone, weight in influences)
        if abs(total - 1.0) > 1e-3:
            problems.append(f"{role}: vertex {vertex} weights sum to {total:.6f}")
            break
        for bone, weight in influences:
            if weight > 0 and bone >= asset.bone_count:
                problems.append(f"{role}: vertex {vertex} names bone index {bone}")
                break
    for vertex, normal in enumerate(asset.normals):
        length = math.sqrt(sum(component * component for component in normal))
        if abs(length - 1.0) > 0.02:
            problems.append(f"{role}: vertex {vertex} normal length is {length:.4f}")
            break

    min_y = min(vertex[1] for vertex in asset.vertices)
    max_y = max(vertex[1] for vertex in asset.vertices)
    rig = rig_source.Rig()
    preset = rig.preset_for_role(spec["folder"])
    height = preset.scalars["height"]
    if min_y < -0.03 or not (height - 0.02 <= max_y <= height + 0.10):
        problems.append(
            f"{role}: bounds y=[{min_y:.4f}, {max_y:.4f}] do not fit height {height:.3f}"
        )

    problems.extend(check_winding(role, asset, preset))
    problems.extend(exporter.check_all([role]))
    return problems


def check_all(roles: Iterable[str] | None = None) -> list[str]:
    problems: list[str] = []
    for role in roles or sorted(exporter.ROLES):
        problems.extend(check_role(role))
    return problems


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--role", choices=sorted(exporter.ROLES), help="check one role only")
    args = parser.parse_args()
    roles = [args.role] if args.role else sorted(exporter.ROLES)
    try:
        problems = check_all(roles)
    except CheckError as error:
        print(f"FAIL {error}")
        return 1
    if problems:
        for problem in problems:
            print("FAIL " + problem)
        return 1
    for role in roles:
        asset = parse_asset(role, exporter.asset_path(role).read_bytes())
        print(
            f"PASS {role}: {asset.vertex_count} verts / {asset.index_count // 3} tris / "
            f"{asset.surface_count} surfaces / {len(asset.bone_names)} bones; "
            f"fbx={asset.fbx_sha256.hex()[:12]} geometry={asset.geometry_digest.hex()[:12]}"
        )
    print("PASS runtime figure assets are derived from the committed FBX files")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
