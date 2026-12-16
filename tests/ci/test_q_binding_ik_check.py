"""Verdict tests for tools/q_binding_ik_check.py.

The Q gate has to refuse a tampered skin, and it has to say plainly that no IK
solver exists rather than quietly passing FK clips as if they were IK.
"""

from __future__ import annotations

import struct
import subprocess
import sys
import tempfile
import unittest
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "q_binding_ik_check.py"
ASSET = ROOT / "Assets" / "Resources" / "Character" / "Figures" / "Q.bytes"
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "tools" / "character_pipeline"))

import export_runtime_figures as exporter  # noqa: E402
import runtime_figure_check as figure_check  # noqa: E402


def run_tool(*arguments: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        [sys.executable, str(TOOL), *arguments],
        cwd=str(ROOT), capture_output=True, text=True, encoding="utf-8", check=False,
    )


class QBindingIkCheckTests(unittest.TestCase):
    def test_committed_q_asset_passes_and_reports_no_ik_solver(self):
        result = run_tool()
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("PASS Q binding", result.stdout)
        self.assertIn("IK solver: 0 found", result.stdout)
        self.assertIn("'I A' = IK", result.stdout)
        self.assertIn("NOT IMPLEMENTED", result.stdout)

    def test_require_ik_fails_while_the_runtime_is_fk_only(self):
        result = run_tool("--require-ik")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("no IK solver", result.stderr)

    def test_a_tampered_weight_is_refused_even_with_a_fixed_crc(self):
        data = bytearray(ASSET.read_bytes())
        parsed = figure_check.parse_asset("Q", bytes(data))
        bone_table_length = sum(2 + len(name.encode("utf-8")) for name in parsed.bone_names)
        weights_start = (
            exporter.HEADER_SIZE
            + bone_table_length
            + parsed.vertex_count * 12   # positions
            + parsed.vertex_count * 12   # normals
            + parsed.vertex_count * 8    # UVs
        )
        # First influence of vertex 0: ushort bone index + float weight.
        struct.pack_into("<f", data, weights_start + 2, 9.0)
        struct.pack_into("<I", data, 108, zlib.crc32(data[exporter.HEADER_SIZE:]) & 0xFFFFFFFF)

        with tempfile.TemporaryDirectory(prefix="post-school-q-binding-") as directory:
            tampered = Path(directory) / "Q.bytes"
            tampered.write_bytes(data)
            result = run_tool("--asset", str(tampered))
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("weights summing", result.stderr)

    def test_missing_asset_is_an_actionable_failure(self):
        with tempfile.TemporaryDirectory(prefix="post-school-q-binding-") as directory:
            missing = Path(directory) / "missing-Q.bytes"
            result = run_tool("--asset", str(missing))
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("missing", result.stderr.lower())


if __name__ == "__main__":
    unittest.main()
