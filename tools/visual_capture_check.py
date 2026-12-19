#!/usr/bin/env python3
"""Validate the artifacts of a real Windows Player capture run.

This gate does NOT judge visual quality and it does NOT replace a Game View screenshot. It proves that
a Windows Standalone Player produced non-trivial PNG files at the three requested 16:9 resolutions,
that every expected stage is present, that the PNG IHDR dimensions match the manifest, and that the
manifest itself declares ScreenCapture as its source. JSON is read as utf-8-sig, so a BOM written by
Windows does not masquerade as an unreadable manifest. A human still has to look at the frames.

It also enforces the driver's three-frame acceptance checks (开场醒来后 / 与Q对话期 / 自由行走初始位):
the manifest must contain them, they must all have passed, and their numbers are quoted in the failure
line. A capture run whose frames are UI panels floating on pure black fails here even when every PNG
is structurally perfect — that is the whole point of the check.

Run: python3 tools/visual_capture_check.py --dir VisualCaptures
"""

from __future__ import annotations

import argparse
import json
import struct
import sys
from pathlib import Path

EXPECTED_RESOLUTIONS = [(1920, 1080), (1600, 900), (1280, 720)]
EXPECTED_STAGES = [
    "main_menu",
    "settings",
    "records",
    "character_sheet",
    "character_sheet_allocated",
    "q_dialogue",
    "q_dialogue_choice",
    "imagination_choice",
    "imagination_check",
    "classroom_exploration",
    "pause_menu",
]
OPENING_FRAMES = 6
MIN_PNG_BYTES = 2048

# The three frames the owner's acceptance is written against: 开场醒来后 (last opening frame),
# 与Q对话期 (q_dialogue) and 自由行走初始位 (classroom_exploration).
REQUIRED_CHECK_STAGES = ("q_dialogue", "classroom_exploration")  # plus any opening_*


def png_size(path: Path) -> tuple[int, int] | None:
    with path.open("rb") as handle:
        header = handle.read(24)
    if len(header) < 24 or header[:8] != b"\x89PNG\r\n\x1a\n" or header[12:16] != b"IHDR":
        return None
    return struct.unpack(">II", header[16:24])


def check(root: Path) -> list[str]:
    problems: list[str] = []
    if not root.is_dir():
        return [f"capture directory {root} does not exist"]

    build_info = root / "capture_build_info.json"
    if not build_info.exists():
        problems.append("capture_build_info.json is missing; the Player build was not recorded")
    else:
        try:
            data = json.loads(build_info.read_text(encoding="utf-8-sig"))
            if "Unity Standalone Player build" not in data.get("source", ""):
                problems.append("capture_build_info.json does not describe a Unity Player build")
            if len(data.get("scenes", [])) < 2:
                problems.append("capture_build_info.json does not list the Boot and Prototype scenes")
        except (OSError, json.JSONDecodeError) as error:
            problems.append(f"capture_build_info.json is unreadable: {error}")

    for width, height in EXPECTED_RESOLUTIONS:
        label = f"{width}x{height}"
        manifest_path = root / f"capture_manifest_{label}.json"
        if not manifest_path.exists():
            problems.append(f"{label}: capture manifest is missing")
            continue
        try:
            manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
        except (OSError, json.JSONDecodeError) as error:
            problems.append(f"{label}: capture manifest is unreadable: {error}")
            continue

        if "ScreenCapture" not in manifest.get("source", ""):
            problems.append(f"{label}: manifest source is not a real ScreenCapture capture")
        if manifest.get("width") != width or manifest.get("height") != height:
            problems.append(f"{label}: manifest resolution is {manifest.get('width')}x{manifest.get('height')}")
        if not str(manifest.get("unityVersion", "")).startswith("6000.3"):
            problems.append(f"{label}: manifest Unity version is not the pinned 6000.3 Editor")

        frames = manifest.get("frames") or []
        stages = {frame.get("stage") for frame in frames if isinstance(frame, dict)}
        expected = set(EXPECTED_STAGES) | {f"opening_{i:02d}" for i in range(OPENING_FRAMES)}
        missing = sorted(expected - stages)
        if missing:
            problems.append(f"{label}: missing capture stages {', '.join(missing)}")

        for frame in frames:
            if not isinstance(frame, dict):
                problems.append(f"{label}: a manifest frame is not an object")
                continue
            name = frame.get("file") or ""
            path = root / name
            if not path.exists():
                problems.append(f"{label}: manifest frame {name} is missing")
                continue
            size = path.stat().st_size
            if size < MIN_PNG_BYTES:
                problems.append(f"{label}: {name} is only {size} bytes; not a usable Player frame")
            dimensions = png_size(path)
            if dimensions != (width, height):
                problems.append(f"{label}: {name} PNG dimensions are {dimensions}, expected {width}x{height}")
            if frame.get("width") != width or frame.get("height") != height:
                problems.append(f"{label}: {name} manifest dimensions are wrong")
            if not frame.get("scene"):
                problems.append(f"{label}: {name} has no scene name")

        checks = manifest.get("checks") or []
        if not checks:
            problems.append(
                f"{label}: manifest has no frame checks; the three-frame pixel/bounds assertions did not run"
            )
        else:
            check_stages = {c.get("stage") for c in checks if isinstance(c, dict)}
            if not any(str(s).startswith("opening_") for s in check_stages):
                problems.append(f"{label}: no frame check on an opening (开场醒来后) frame")
            for required in REQUIRED_CHECK_STAGES:
                if required not in check_stages:
                    problems.append(f"{label}: no frame check on stage '{required}'")
            for check in checks:
                if not isinstance(check, dict):
                    problems.append(f"{label}: a frame check is not an object")
                    continue
                if not check.get("passed"):
                    problems.append(
                        f"{label}: frame check FAILED [{check.get('stage')}] {check.get('name')}: "
                        f"{check.get('actual')} (limit {check.get('limit')})"
                    )

    return problems


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--dir", type=Path, default=Path("VisualCaptures"))
    args = parser.parse_args(argv)
    problems = check(args.dir)
    for problem in problems:
        print("FAIL " + problem)
    if problems:
        print(f"\nvisual capture gate: FAIL; {len(problems)} problem(s). These are real Player artifacts, not offline proofs.")
        return 1
    total = len(EXPECTED_RESOLUTIONS) * (len(EXPECTED_STAGES) + OPENING_FRAMES)
    print(f"visual capture gate: PASS; {total} real Player PNG frames at "
          + ", ".join(f"{w}x{h}" for w, h in EXPECTED_RESOLUTIONS)
          + ", plus the three-frame pixel/bounds assertions on every resolution."
          + " Human visual review is still required.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
