"""CI regression tests for the offline runtime-figure asset gate.

These tests run on a stock GitHub-hosted runner with no Unity, no bpy and no
numpy. They check both the committed assets and the gate's ability to *fail*:
a check that only ever prints PASS is not a gate.
"""
from __future__ import annotations

import dataclasses
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
sys.path.insert(0, str(ROOT / "tools" / "character_pipeline"))

import export_runtime_figures as exporter  # noqa: E402
import fbx_binary  # noqa: E402
import rig_source  # noqa: E402
import runtime_figure_check as gate  # noqa: E402


class RuntimeFigureAssetTests(unittest.TestCase):

    def test_committed_assets_pass_every_offline_check(self):
        self.assertEqual(gate.check_all(), [])

    def test_exporter_reproduces_the_committed_bytes(self):
        self.assertEqual(exporter.check_all(sorted(exporter.ROLES)), [])

    def test_atlas_regions_are_parsed_for_every_surface(self):
        regions = gate._atlas_regions()
        self.assertEqual(len(regions), len(exporter.SURFACE_ORDER))
        self.assertTrue(all(rects for rects in regions.values()))
        self.assertEqual(sum(len(rects) for rects in regions.values()), 19)

    def test_fbx_reader_rejects_non_binary_input(self):
        with self.assertRaises(fbx_binary.FbxError):
            fbx_binary.parse_bytes(b"; FBX 7.4.0 project file\n")

    def test_fbx_reader_reads_all_three_committed_files(self):
        for role, spec in exporter.ROLES.items():
            path = ROOT / "Assets" / "Art" / "Characters" / spec["folder"] / "Models" / f"{spec['folder']}.fbx"
            document = fbx_binary.parse_file(path)
            self.assertEqual(document.version, 7400, role)
            self.assertIsNotNone(document.root.child("Objects"), role)
            self.assertGreater(len(document.objects.children), 30, role)

    def test_bad_magic_is_rejected(self):
        data = bytearray(exporter.asset_path("Q").read_bytes())
        data[0:4] = b"NOPE"
        with self.assertRaises(gate.CheckError):
            gate.parse_asset("Q", bytes(data))

    def test_payload_crc_mismatch_is_rejected(self):
        data = bytearray(exporter.asset_path("Q").read_bytes())
        data[exporter.HEADER_SIZE + 64] ^= 0x01
        with self.assertRaises(gate.CheckError) as caught:
            gate.parse_asset("Q", bytes(data))
        self.assertIn("CRC32", str(caught.exception))

    def test_header_geometry_digest_tampering_is_rejected(self):
        data = bytearray(exporter.asset_path("Q").read_bytes())
        data[72] ^= 0x01  # geometry digest lives at header offset 72
        with tempfile.TemporaryDirectory() as directory:
            stale = Path(directory) / "Q.bytes"
            stale.write_bytes(bytes(data))
            with mock.patch.object(exporter, "asset_path", return_value=stale):
                problems = gate.check_role("Q")
        self.assertTrue(any("digest" in problem or "stale" in problem for problem in problems), problems)

    def test_flipped_winding_is_rejected_by_the_winding_gate(self):
        asset = gate.parse_asset("Q", exporter.asset_path("Q").read_bytes())
        flipped = list(asset.indices)
        for offset in range(0, len(flipped), 3):
            flipped[offset], flipped[offset + 1] = flipped[offset + 1], flipped[offset]
        flipped_asset = dataclasses.replace(asset, indices=tuple(flipped))
        preset = rig_source.Rig().preset_for_role("Q")
        problems = gate.check_winding("Q", flipped_asset, preset)
        self.assertTrue(problems, "a mirrored mesh must not pass the winding gate")
        self.assertIn("flipped", problems[0])

    def test_role_code_mismatch_is_rejected(self):
        data = bytearray(exporter.asset_path("N").read_bytes())
        data[8] = exporter.ROLES["Q"]["code"]
        with self.assertRaises(gate.CheckError) as caught:
            gate.parse_asset("N", bytes(data))
        self.assertIn("role code", str(caught.exception))


if __name__ == "__main__":
    unittest.main()
