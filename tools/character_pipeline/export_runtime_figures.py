#!/usr/bin/env python3
"""Export the committed character FBX files into runtime-loadable figure assets.

Unity cannot read FBX in a Player build. The previous loader was wrapped in
``#if UNITY_EDITOR`` and used ``AssetDatabase``, so every built game silently
fell back to a different, procedural body. This tool closes that seam:

1. read each ``Assets/Art/Characters/<Role>/Models/<Role>.fbx`` with the
   repository's own binary FBX reader (no bpy, no Unity, no network);
2. re-derive the exact mesh the Editor loader produced: Blender-space vertices
   rotated into Unity figure space, per-vertex normals/UVs, analytic skin
   weights mapped onto ``HumanoidBones.All`` by name, and triangles grouped in
   ``CharacterSurface`` order;
3. write a versioned ``.bytes`` TextAsset under ``Assets/Resources/Character/Figures``
   with the source FBX hash, a canonical geometry hash, a payload CRC and all
   arrays in little-endian form;
4. write the matching ``.meta`` files so Unity GUIDs are stable.

The C# side (``AuthoredFigureAsset``) reads this format in both Editor and
Player builds and appends the same drawn face ink the Editor loader uses.

Commands::

    python3 tools/character_pipeline/export_runtime_figures.py --write
    python3 tools/character_pipeline/export_runtime_figures.py --check
    python3 tools/character_pipeline/export_runtime_figures.py --role Q --write

Re-running ``--write`` is deterministic: the same FBX bytes always produce the
same asset bytes. A changed FBX is detected by ``tools/runtime_figure_check.py``
and by ``--check``; neither silently serves a stale body.
"""
from __future__ import annotations

import argparse
import hashlib
import math
import struct
import sys
import zlib
from dataclasses import dataclass
from pathlib import Path
from typing import Any

PIPELINE_DIR = Path(__file__).resolve().parent
ROOT = PIPELINE_DIR.parents[1]
sys.path.insert(0, str(PIPELINE_DIR))

import fbx_binary  # noqa: E402
import rig_source  # noqa: E402

ASSET_ROOT = ROOT / "Assets" / "Resources" / "Character" / "Figures"
FBX_ROOT = ROOT / "Assets" / "Art" / "Characters"
SURFACE_ORDER = ("Skin", "Hair", "Coat", "Shirt", "Bag")
GEOMETRY_MAGIC = b"PSFG-GEOMETRY-1"
FORMAT_TAG = b"PS-FIGURE-RT1\x00\x00\x00"
HEADER_SIZE = 160
ASSET_MAGIC = b"PSFG"
ASSET_VERSION = 1
MAX_SURFACES = 5

# Role code is stored in the asset header, not inferred from the file name.
ROLES: dict[str, dict[str, Any]] = {
    "Protagonist": {"code": 0, "folder": "Protagonist", "surfaces": 5},
    "Q": {"code": 1, "folder": "Q", "surfaces": 4},
    "N": {"code": 2, "folder": "N", "surfaces": 4},
}


class ExportError(ValueError):
    """Raised when an FBX cannot be turned into a trustworthy runtime asset."""


@dataclass(frozen=True)
class FigureData:
    role: str
    role_code: int
    fbx_path: Path
    fbx_sha256: bytes
    bone_names: tuple[str, ...]
    vertices: tuple[tuple[float, float, float], ...]
    normals: tuple[tuple[float, float, float], ...]
    uvs: tuple[tuple[float, float], ...]
    # Four (bone index, weight) influences per vertex. Indices are canonical
    # HumanoidBones.All positions; unused slots are (0, 0.0).
    weights: tuple[tuple[tuple[int, float], ...], ...]
    surface_counts: tuple[int, ...]  # index counts, one per surface
    indices: tuple[int, ...]  # concatenated in surface order
    geometry_digest: bytes

    @property
    def vertex_count(self) -> int:
        return len(self.vertices)

    @property
    def index_count(self) -> int:
        return len(self.indices)


def _decode(value: Any) -> str:
    return fbx_binary.as_text(value)


def _assert_mapping(node: fbx_binary.Node, layer: str, mapping: str, reference: str) -> None:
    mapping_value = _decode(node.child("MappingInformationType").prop(0)) if node.child("MappingInformationType") else ""
    reference_value = _decode(node.child("ReferenceInformationType").prop(0)) if node.child("ReferenceInformationType") else ""
    if mapping_value != mapping or reference_value != reference:
        raise ExportError(
            f"{layer} expects MappingInformationType={mapping} and "
            f"ReferenceInformationType={reference}, got {mapping_value!r}/{reference_value!r}."
        )


def _polygons(raw: list[int]) -> list[list[int]]:
    faces: list[list[int]] = []
    current: list[int] = []
    for value in raw:
        if value < 0:
            current.append(~value)
            faces.append(current)
            current = []
        else:
            current.append(value)
    if current:
        raise ExportError("FBX PolygonVertexIndex ends with an unterminated polygon.")
    return faces


def _canonical_bones() -> tuple[tuple[str, ...], dict[str, int]]:
    rig = rig_source.Rig()
    names = tuple(rig.runtime_name(bone) for bone in rig.bones)
    if len(names) != 26 or len(set(names)) != len(names):
        raise ExportError("HumanoidBones.All did not parse into 26 unique runtime bone names.")
    return names, {name: index for index, name in enumerate(names)}


def _unity_vector(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Blender (x, -z, y) -> Unity figure space (x, z, -y)."""
    return (x, z, -y)


def _normalized(vector: tuple[float, float, float]) -> tuple[float, float, float]:
    length = math.sqrt(sum(component * component for component in vector))
    if length < 1e-8:
        return (0.0, 1.0, 0.0)
    return (vector[0] / length, vector[1] / length, vector[2] / length)


def extract_figure(role: str) -> FigureData:
    if role not in ROLES:
        raise ExportError(f"Unknown role '{role}'. Expected one of {sorted(ROLES)}.")
    spec = ROLES[role]
    folder = spec["folder"]
    fbx_path = FBX_ROOT / folder / "Models" / f"{folder}.fbx"
    if not fbx_path.is_file():
        raise ExportError(f"Missing authored FBX for {role}: {fbx_path}")
    fbx_bytes = fbx_path.read_bytes()
    fbx_sha256 = hashlib.sha256(fbx_bytes).digest()
    document = fbx_binary.parse_bytes(fbx_bytes)

    bone_names, bone_index = _canonical_bones()
    objects = document.objects
    pairs = fbx_binary.connection_pairs(document)

    mesh_model = None
    for node in objects.children:
        if node.name == "Model" and len(node.props) > 2 and _decode(node.props[2]) == "Mesh":
            mesh_model = node
            break
    if mesh_model is None:
        raise ExportError(f"{role}: the FBX has no Mesh model.")
    mesh_id = mesh_model.props[0]

    geometry_id = None
    for kind, child, parent, _prop in pairs:
        if kind == "OO" and parent == mesh_id:
            candidate = document.object_by_id(child)
            if candidate is not None and candidate.name == "Geometry":
                geometry_id = child
                break
    if geometry_id is None:
        raise ExportError(f"{role}: no Geometry is connected to the Mesh model.")
    geometry = document.object_by_id(geometry_id)
    assert geometry is not None

    material_names: list[str] = []
    for kind, child, parent, _prop in pairs:
        if kind != "OO" or parent != mesh_id:
            continue
        candidate = document.object_by_id(child)
        if candidate is not None and candidate.name == "Material":
            material_names.append(fbx_binary.fbx_name(candidate.props[1]))
    if not material_names:
        raise ExportError(f"{role}: no materials are connected to the Mesh model.")
    try:
        material_surfaces = [SURFACE_ORDER.index(name) for name in material_names]
    except ValueError as error:
        raise ExportError(f"{role}: unexpected material names {material_names}; expected {SURFACE_ORDER}.") from error
    if material_surfaces != list(range(len(material_surfaces))):
        raise ExportError(f"{role}: FBX material slots are not in CharacterSurface order: {material_names}.")

    raw_vertices = fbx_binary.numeric_array(geometry, "Vertices")
    if len(raw_vertices) % 3:
        raise ExportError(f"{role}: Vertices array length {len(raw_vertices)} is not a multiple of three.")
    vertex_count = len(raw_vertices) // 3
    vertices = tuple(
        _unity_vector(raw_vertices[3 * i], raw_vertices[3 * i + 1], raw_vertices[3 * i + 2])
        for i in range(vertex_count)
    )

    faces = _polygons(fbx_binary.numeric_array(geometry, "PolygonVertexIndex"))
    for face in faces:
        if len(face) < 3:
            raise ExportError(f"{role}: an FBX polygon has fewer than three corners.")
        for index in face:
            if index < 0 or index >= vertex_count:
                raise ExportError(f"{role}: polygon references vertex {index}, but there are {vertex_count} vertices.")

    material_layer = geometry.child("LayerElementMaterial")
    if material_layer is None:
        raise ExportError(f"{role}: the FBX has no LayerElementMaterial.")
    _assert_mapping(material_layer, "LayerElementMaterial", "ByPolygon", "IndexToDirect")
    face_materials = fbx_binary.numeric_array(material_layer, "Materials")
    if len(face_materials) != len(faces):
        raise ExportError(f"{role}: {len(faces)} polygons but {len(face_materials)} material indices.")

    uv_layer = geometry.child("LayerElementUV")
    if uv_layer is None:
        raise ExportError(f"{role}: the FBX has no LayerElementUV.")
    _assert_mapping(uv_layer, "LayerElementUV", "ByPolygonVertex", "IndexToDirect")
    uv_values = fbx_binary.numeric_array(uv_layer, "UV")
    uv_indices = fbx_binary.numeric_array(uv_layer, "UVIndex")
    corner_count = sum(len(face) for face in faces)
    if len(uv_values) % 2 or len(uv_indices) != corner_count:
        raise ExportError(f"{role}: UV array has {len(uv_values)} floats and {len(uv_indices)} indices for {corner_count} corners.")
    uv_by_vertex: dict[int, tuple[float, float]] = {}
    cursor = 0
    for face in faces:
        for vertex in face:
            uv_index = int(uv_indices[cursor])
            cursor += 1
            pair = (float(uv_values[2 * uv_index]), float(uv_values[2 * uv_index + 1]))
            previous = uv_by_vertex.get(vertex)
            if previous is None:
                uv_by_vertex[vertex] = pair
            elif abs(previous[0] - pair[0]) > 1e-5 or abs(previous[1] - pair[1]) > 1e-5:
                raise ExportError(
                    f"{role}: vertex {vertex} carries two different UVs ({previous} vs {pair}); "
                    "the runtime format stores one UV per vertex."
                )
    if len(uv_by_vertex) != vertex_count:
        raise ExportError(f"{role}: only {len(uv_by_vertex)} of {vertex_count} vertices have a UV.")
    uvs = tuple(uv_by_vertex[i] for i in range(vertex_count))

    normal_layer = geometry.child("LayerElementNormal")
    if normal_layer is None:
        raise ExportError(f"{role}: the FBX has no LayerElementNormal.")
    _assert_mapping(normal_layer, "LayerElementNormal", "ByVertice", "IndexToDirect")
    normal_values = fbx_binary.numeric_array(normal_layer, "Normals")
    normal_indices = fbx_binary.numeric_array(normal_layer, "NormalsIndex")
    if len(normal_values) % 3 or len(normal_indices) != vertex_count:
        raise ExportError(
            f"{role}: Normals has {len(normal_values)} floats and {len(normal_indices)} indices "
            f"for {vertex_count} vertices."
        )
    normals = tuple(
        _normalized(_unity_vector(
            normal_values[3 * int(normal_indices[i])],
            normal_values[3 * int(normal_indices[i]) + 1],
            normal_values[3 * int(normal_indices[i]) + 2],
        ))
        for i in range(vertex_count)
    )

    surface_triangles: list[list[int]] = [[] for _ in range(len(material_names))]
    for face, material_index in zip(faces, face_materials):
        slot = int(material_index)
        if slot < 0 or slot >= len(surface_triangles):
            raise ExportError(f"{role}: polygon names unknown material slot {slot}.")
        for corner in range(1, len(face) - 1):
            surface_triangles[slot].extend((face[0], face[corner], face[corner + 1]))
    surface_counts = tuple(len(triangles) for triangles in surface_triangles)
    indices = tuple(index for triangles in surface_triangles for index in triangles)
    if any(count == 0 or count % 3 for count in surface_counts):
        raise ExportError(f"{role}: empty or non-triangular submeshes: {surface_counts}.")
    if len(surface_counts) != spec["surfaces"]:
        raise ExportError(f"{role}: expected {spec['surfaces']} surfaces, FBX has {len(surface_counts)}.")

    influences: list[list[tuple[int, float]]] = [[] for _ in range(vertex_count)]
    used_clusters = 0
    for node in objects.children:
        if node.name != "Deformer" or len(node.props) < 3 or _decode(node.props[2]) != "Cluster":
            continue
        cluster_name = fbx_binary.fbx_name(node.props[1])
        if cluster_name not in bone_index:
            raise ExportError(f"{role}: skin cluster '{cluster_name}' is not a HumanoidBones runtime name.")
        index_node = node.child("Indexes")
        weight_node = node.child("Weights")
        if index_node is None or weight_node is None:
            continue  # bones with no weighted vertex still appear as empty clusters
        indexes = index_node.props[0] if index_node.props and isinstance(index_node.props[0], list) else []
        weights = weight_node.props[0] if weight_node.props and isinstance(weight_node.props[0], list) else []
        if len(indexes) != len(weights):
            raise ExportError(f"{role}: cluster '{cluster_name}' has {len(indexes)} indexes but {len(weights)} weights.")
        canonical = bone_index[cluster_name]
        for vertex, weight in zip(indexes, weights):
            vertex = int(vertex)
            if vertex < 0 or vertex >= vertex_count:
                raise ExportError(f"{role}: cluster '{cluster_name}' references vertex {vertex}.")
            if weight > 0:
                influences[vertex].append((canonical, float(weight)))
        used_clusters += 1
    if used_clusters < 10:
        raise ExportError(f"{role}: only {used_clusters} weighted skin clusters; the FBX looks unbound.")

    packed_weights: list[tuple[tuple[int, float], ...]] = []
    for vertex, entries in enumerate(influences):
        if not entries:
            raise ExportError(f"{role}: vertex {vertex} has no bone weight.")
        ordered = sorted(entries, key=lambda item: -item[1])[:4]
        total = sum(weight for _bone, weight in ordered)
        if total <= 0 or abs(total - 1.0) > 5e-3:
            raise ExportError(f"{role}: vertex {vertex} weights sum to {total:.6f}, not 1.")
        normalized = tuple((bone, weight / total) for bone, weight in ordered)
        padded = normalized + tuple((0, 0.0) for _ in range(4 - len(normalized)))
        packed_weights.append(padded)
    weights = tuple(packed_weights)

    preset = rig_source.Rig().preset_for_role(folder)
    height = preset.scalars.get("height")
    if height is None:
        raise ExportError(f"{role}: the {folder} preset has no height scalar.")
    min_y = min(vertex[1] for vertex in vertices)
    max_y = max(vertex[1] for vertex in vertices)
    if min_y < -0.03 or not (height - 0.02 <= max_y <= height + 0.10):
        raise ExportError(
            f"{role}: transformed bounds y=[{min_y:.4f}, {max_y:.4f}] do not fit height {height:.3f}."
        )
    if vertex_count < 500 or len(indices) // 3 < 800:
        raise ExportError(f"{role}: implausibly small authored figure ({vertex_count} vertices, {len(indices) // 3} triangles).")

    digest = _geometry_digest(
        role_code=spec["code"], bone_names=bone_names, vertices=vertices, normals=normals,
        uvs=uvs, weights=weights, surface_counts=surface_counts, indices=indices,
    )
    return FigureData(
        role=role, role_code=spec["code"], fbx_path=fbx_path, fbx_sha256=fbx_sha256,
        bone_names=bone_names, vertices=vertices, normals=normals, uvs=uvs, weights=weights,
        surface_counts=surface_counts, indices=indices, geometry_digest=digest,
    )


def _geometry_digest(
    role_code: int,
    bone_names: tuple[str, ...],
    vertices: tuple[tuple[float, float, float], ...],
    normals: tuple[tuple[float, float, float], ...],
    uvs: tuple[tuple[float, float], ...],
    weights: tuple[tuple[tuple[int, float], ...], ...],
    surface_counts: tuple[int, ...],
    indices: tuple[int, ...],
) -> bytes:
    """Hash the exact float32 payload the C# loader will see, not the source FBX bytes."""
    digest = hashlib.sha256()
    digest.update(GEOMETRY_MAGIC)
    digest.update(struct.pack("<B", role_code))
    digest.update(struct.pack(
        "<6I", len(vertices), len(normals), len(uvs), len(weights), len(indices), len(bone_names),
    ))
    for name in bone_names:
        encoded = name.encode("utf-8")
        digest.update(struct.pack("<H", len(encoded)))
        digest.update(encoded)
    for vector in vertices:
        digest.update(struct.pack("<3f", *vector))
    for vector in normals:
        digest.update(struct.pack("<3f", *vector))
    for pair in uvs:
        digest.update(struct.pack("<2f", *pair))
    for influences in weights:
        for bone, weight in influences:
            digest.update(struct.pack("<H", bone))
            digest.update(struct.pack("<f", weight))
    for count in surface_counts:
        digest.update(struct.pack("<I", count))
    digest.update(struct.pack(f"<{len(indices)}I", *indices))
    return digest.digest()


def build_asset(data: FigureData) -> bytes:
    payload = bytearray()
    for name in data.bone_names:
        encoded = name.encode("utf-8")
        if len(encoded) > 0xFFFF:
            raise ExportError(f"{data.role}: bone name is too long for the runtime format.")
        payload.extend(struct.pack("<H", len(encoded)))
        payload.extend(encoded)
    for vector in data.vertices:
        payload.extend(struct.pack("<3f", *vector))
    for vector in data.normals:
        payload.extend(struct.pack("<3f", *vector))
    for pair in data.uvs:
        payload.extend(struct.pack("<2f", *pair))
    for influences in data.weights:
        if len(influences) != 4:
            raise ExportError(f"{data.role}: every vertex needs exactly four weight slots.")
        for bone, weight in influences:
            payload.extend(struct.pack("<Hf", bone, weight))
    for index in data.indices:
        payload.extend(struct.pack("<I", index))

    header = bytearray(HEADER_SIZE)
    header[0:4] = ASSET_MAGIC
    struct.pack_into("<I", header, 4, ASSET_VERSION)
    header[8] = data.role_code
    header[9] = len(data.surface_counts)
    struct.pack_into("<H", header, 10, len(data.bone_names))
    struct.pack_into("<I", header, 12, data.vertex_count)
    struct.pack_into("<I", header, 16, data.index_count)
    for slot, count in enumerate(data.surface_counts):
        if slot >= MAX_SURFACES:
            raise ExportError(f"{data.role}: more than {MAX_SURFACES} surfaces.")
        struct.pack_into("<I", header, 20 + 4 * slot, count)
    header[40:72] = data.fbx_sha256
    header[72:104] = data.geometry_digest
    struct.pack_into("<I", header, 104, len(payload))
    struct.pack_into("<I", header, 108, zlib.crc32(payload) & 0xFFFFFFFF)
    header[112:128] = FORMAT_TAG
    return bytes(header) + bytes(payload)


def asset_path(role: str) -> Path:
    return ASSET_ROOT / f"{ROLES[role]['folder']}.bytes"


def _guid_for(relative_path: str) -> str:
    return hashlib.sha256(relative_path.encode("utf-8")).hexdigest()[:32]


def _display_path(path: Path) -> str:
    """A readable path in reports; tolerates temporary paths outside the repository."""
    try:
        return path.relative_to(ROOT).as_posix()
    except ValueError:
        return path.as_posix()


def _write_if_changed(path: Path, content: str) -> bool:
    if path.is_file() and path.read_text(encoding="utf-8") == content:
        return False
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(content, encoding="utf-8", newline="\n")
    return True


def ensure_meta(asset: Path, importer: str = "TextScriptImporter", folder: bool = False) -> bool:
    relative = asset.relative_to(ROOT).as_posix()
    guid = _guid_for(relative)
    lines = ["fileFormatVersion: 2", f"guid: {guid}"]
    if folder:
        lines.append("folderAsset: yes")
    lines.extend([
        f"{importer}:",
        "  externalObjects: {}",
        "  userData:",
        "  assetBundleName:",
        "  assetBundleVariant:",
    ])
    return _write_if_changed(Path(str(asset) + ".meta"), "\n".join(lines) + "\n")


def write_all(roles: list[str]) -> list[str]:
    ASSET_ROOT.mkdir(parents=True, exist_ok=True)
    ensure_meta(ASSET_ROOT, "DefaultImporter", folder=True)
    report: list[str] = []
    for role in roles:
        data = extract_figure(role)
        expected = build_asset(data)
        path = asset_path(role)
        changed = not path.is_file() or path.read_bytes() != expected
        if changed:
            path.write_bytes(expected)
        meta_changed = ensure_meta(path)
        report.append(
            f"{role}: {data.vertex_count} verts, {data.index_count // 3} tris, "
            f"{len(data.surface_counts)} surfaces, {len(expected)} bytes "
            f"({'written' if changed else 'unchanged'}, meta {'written' if meta_changed else 'unchanged'}) "
            f"fbx={data.fbx_sha256.hex()[:12]} geometry={data.geometry_digest.hex()[:12]}"
        )
    return report


def check_all(roles: list[str]) -> list[str]:
    problems: list[str] = []
    for role in roles:
        data = extract_figure(role)
        expected = build_asset(data)
        path = asset_path(role)
        if not path.is_file():
            problems.append(f"{role}: missing {_display_path(path)}")
            continue
        actual = path.read_bytes()
        if actual != expected:
            problems.append(f"{role}: {_display_path(path)} is stale; run export_runtime_figures.py --write")
        meta = Path(str(path) + ".meta")
        if not meta.is_file() or f"guid: {_guid_for(_display_path(path))}" not in meta.read_text(encoding="utf-8"):
            problems.append(f"{role}: {_display_path(meta)} is missing or has the wrong GUID")
    return problems


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--write", action="store_true", help="write or refresh the runtime .bytes assets and their .meta files")
    mode.add_argument("--check", action="store_true", help="verify committed assets are byte-for-byte reproducible")
    parser.add_argument("--role", choices=sorted(ROLES), help="limit the run to one role")
    args = parser.parse_args()
    roles = [args.role] if args.role else sorted(ROLES)
    try:
        if args.write:
            for line in write_all(roles):
                print(line)
            return 0
        problems = check_all(roles)
        if problems:
            for problem in problems:
                print("FAIL " + problem)
            return 1
        for role in roles:
            print(f"PASS {role}: runtime figure asset matches its FBX source")
        return 0
    except (ExportError, fbx_binary.FbxError) as error:
        print(f"FAIL {error}")
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
