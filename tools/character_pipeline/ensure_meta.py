#!/usr/bin/env python3
"""Create Unity .meta files for new assets and folders, idempotently.

Every file and folder under Assets/ that this pipeline generates needs a tracked
.meta with a stable GUID (tools/check_unity_project.py refuses the alternative:
Unity creating one on import and churning the GUID). Re-running never rewrites an
existing meta, so regenerated models and re-rendered sheets keep their GUIDs.

    python3 tools/character_pipeline/ensure_meta.py <path> [<path> ...]
    python3 tools/character_pipeline/ensure_meta.py --tree Assets/Art/Characters
"""
from __future__ import annotations

import argparse
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

FOLDER_META = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

TEXT_META = """fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

# Minimal importers: Unity fills the rest with defaults on first import while the
# GUID line above it is already read and preserved.
PNG_META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 2
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
  textureType: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""

FBX_META = """fileFormatVersion: 2
guid: {guid}
ModelImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  materials:
    materialImportMode: 0
  animationType: 3
  userData:
  assetBundleName:
  assetBundleVariant:
"""

BLEND_META = """fileFormatVersion: 2
guid: {guid}
DefaultImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

TEXT_SUFFIXES = {".md", ".txt", ".json", ".py", ".csv"}
IMAGE_SUFFIXES = {".png", ".jpg", ".jpeg"}
MODEL_SUFFIXES = {".fbx", ".obj"}


def template_for(path: Path) -> str:
    if path.is_dir():
        return FOLDER_META
    suffix = path.suffix.lower()
    if suffix in IMAGE_SUFFIXES:
        return PNG_META
    if suffix in MODEL_SUFFIXES:
        return FBX_META
    if suffix == ".blend":
        return BLEND_META
    if suffix in TEXT_SUFFIXES or suffix == ".meta":
        return TEXT_META
    # Unknown binary (glb, wav, ...): DefaultImporter is what Unity would pick.
    return BLEND_META


def ensure(path: Path) -> bool:
    """Write a missing .meta for one asset. Returns True when one was created."""
    meta = Path(str(path) + ".meta")
    if meta.exists():
        return False
    meta.write_text(template_for(path).format(guid=uuid.uuid4().hex), encoding="utf-8")
    return True


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("paths", nargs="*", type=Path)
    parser.add_argument("--tree", type=Path, help="ensure metas for a folder and everything under it")
    args = parser.parse_args(argv)

    targets: list[Path] = list(args.paths)
    if args.tree is not None:
        root = args.tree if args.tree.is_absolute() else ROOT / args.tree
        targets.append(root)
        targets.extend(sorted(p for p in root.rglob("*") if not p.name.endswith(".meta")))

    created = 0
    for target in targets:
        path = target if target.is_absolute() else ROOT / target
        if not path.exists():
            print(f"ensure_meta: missing, skipped: {path}", file=sys.stderr)
            continue
        if ensure(path):
            created += 1
            print(f"created {path}.meta")
    print(f"ensure_meta: {created} created")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
