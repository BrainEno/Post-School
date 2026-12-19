"""CI regressions for the real-Player capture artifact gate."""

import json
import struct
import subprocess
import sys
import tempfile
import unittest
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "visual_capture_check.py"
RESOLUTIONS = [(1920, 1080), (1600, 900), (1280, 720)]
STAGES = [
    "main_menu", "settings", "records", "character_sheet", "character_sheet_allocated",
    "q_dialogue", "q_dialogue_choice", "imagination_choice", "imagination_check",
    "classroom_exploration", "pause_menu",
]


def png_bytes(width: int, height: int) -> bytes:
    def chunk(kind: bytes, payload: bytes) -> bytes:
        return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload) & 0xffffffff)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    raw = b"\x00" + b"\x00" * (width * 3)  # one valid scanline; the rest is padding bytes
    idat = zlib.compress(raw * 2)
    # Pad IDAT so the fixture is larger than the gate's "usable frame" floor.
    idat += b"\x00" * 4096
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")


def write_valid_tree(root: Path) -> None:
    (root / "capture_build_info.json").write_text(json.dumps({
        "source": "Unity Standalone Player build",
        "unityVersion": "6000.3.29f1",
        "scenes": ["Assets/Scenes/PostSchool_Boot.unity", "Assets/Scenes/PostSchool_Prototype.unity"],
        "executable": "PostSchool.exe",
    }), encoding="utf-8")
    for width, height in RESOLUTIONS:
        label = f"{width}x{height}"
        frames = []
        stages = STAGES + [f"opening_{i:02d}" for i in range(6)]
        for stage in stages:
            name = f"{stage}_{label}.png"
            (root / name).write_bytes(png_bytes(width, height))
            frames.append({
                "file": name,
                "scene": "PostSchool_Boot" if stage in ("main_menu", "settings", "records") else "PostSchool_Prototype",
                "stage": stage,
                "width": width,
                "height": height,
                "unityVersion": "6000.3.29f1",
                "capturedAtUtc": "2026-12-14T00:00:00Z",
            })
        # The three-frame pixel/bounds assertions the owner's D6 acceptance is written against:
        # one opening frame, the Q portrait and the free-roam start, all passing.
        checks = [
            {
                "stage": "opening_05", "name": "non-UI sample is not大面积纯黑",
                "actual": "3.1% near-black / 91.2% lit of 1842 px", "limit": "near-black < 40%",
                "passed": True,
            },
            {
                "stage": "opening_05", "name": "character bounds centre inside frame",
                "actual": "centre=(0.50,0.44) rect=(0.43,0.16)-(0.57,0.72)",
                "limit": "centre in (0.05,0.95)^2", "passed": True,
            },
            {
                "stage": "q_dialogue", "name": "Q head size in frame (340px@1080 = 0.315)",
                "actual": "0.318 of frame height at head (-1.90,1.61,-0.10)",
                "limit": "0.18 - 0.45", "passed": True,
            },
            {
                "stage": "classroom_exploration", "name": "character coverage of frame",
                "actual": "2.4% of the screen", "limit": ">= 1%", "passed": True,
            },
        ]
        (root / f"capture_manifest_{label}.json").write_text(json.dumps({
            "source": "Windows Standalone Player / ScreenCapture.CaptureScreenshot",
            "unityVersion": "6000.3.29f1",
            "label": label,
            "width": width,
            "height": height,
            "frames": frames,
            "checks": checks,
            "diagnostics": [
                "stage=q_dialogue cam=(-0.53,1.66,-0.12) euler=(0.0,271.4,0.0) fov=34.0 "
                "rayCenter='Skinned Q' rayLeft='West Wainscot'",
            ],
        }), encoding="utf-8")


def run_gate(root: Path):
    return subprocess.run(
        [sys.executable, str(TOOL), "--dir", str(root)],
        cwd=ROOT, text=True, capture_output=True, check=False,
    )


class VisualCaptureCheckTests(unittest.TestCase):
    def test_complete_real_player_tree_passes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            result = run_gate(root)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn("visual capture gate: PASS", result.stdout)

    def test_missing_stage_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            (root / "pause_menu_1920x1080.png").unlink()
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("manifest frame pause_menu_1920x1080.png is missing", result.stdout)

    def test_wrong_png_dimensions_fail(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            (root / "main_menu_1600x900.png").write_bytes(png_bytes(1280, 720))
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("PNG dimensions are (1280, 720), expected 1600x900", result.stdout)

    def test_missing_build_info_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            (root / "capture_build_info.json").unlink()
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("capture_build_info.json is missing", result.stdout)

    def test_missing_frame_checks_fail(self):
        # A manifest without the three-frame assertions is the D6 regression: UI-only black
        # frames used to pass this gate because nothing measured the picture.
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            for width, height in RESOLUTIONS:
                label = f"{width}x{height}"
                path = root / f"capture_manifest_{label}.json"
                manifest = json.loads(path.read_text(encoding="utf-8"))
                manifest.pop("checks", None)
                path.write_text(json.dumps(manifest), encoding="utf-8")
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("manifest has no frame checks", result.stdout)

    def test_failed_frame_check_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            path = root / "capture_manifest_1920x1080.json"
            manifest = json.loads(path.read_text(encoding="utf-8"))
            manifest["checks"][2]["passed"] = False
            path.write_text(json.dumps(manifest), encoding="utf-8")
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("frame check FAILED [q_dialogue] Q head size in frame", result.stdout)
            self.assertIn("0.318", result.stdout)

    def test_missing_check_stage_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            path = root / "capture_manifest_1600x900.json"
            manifest = json.loads(path.read_text(encoding="utf-8"))
            manifest["checks"] = [c for c in manifest["checks"] if c["stage"] != "classroom_exploration"]
            path.write_text(json.dumps(manifest), encoding="utf-8")
            result = run_gate(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("no frame check on stage 'classroom_exploration'", result.stdout)

    def test_bom_encoded_manifest_passes(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            write_valid_tree(root)
            for width, height in RESOLUTIONS:
                label = f"{width}x{height}"
                path = root / f"capture_manifest_{label}.json"
                path.write_text(path.read_text(encoding="utf-8"), encoding="utf-8-sig")
            result = run_gate(root)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn("visual capture gate: PASS", result.stdout)


if __name__ == "__main__":
    unittest.main()
