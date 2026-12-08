"""Pins tools/texture_forge.py, the forge and the gate for the paper-world sheets.

Stage 2 of docs/VISUAL_FIDELITY_PLAN.md puts painted surfaces in the room, generated here rather than
downloaded, which makes this file the only place where three promises can be checked at all: the sheets
stay inside the palette they multiply, they stay hard-edged because the art direction is a collage and
not an airbrush, and the binding the C# uses is the binding the forge reasons about.

Byte-for-byte reproducibility is deliberately *not* asserted against the committed files. The recipes
avoid PRNGs and transcendentals, but the last rounding still goes through numpy's float64, and a hosted
runner on another numpy patch could disagree with the sandbox that painted them. A CI job that fails on
a libm difference teaches nobody anything; the properties below are what the art contract actually cares
about, and they hold regardless.

The one test that matters most is the failure case: a gate that cannot fail is decoration.

Run: python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
"""

from __future__ import annotations

import re
import subprocess
import os
os.environ["PYTHONIOENCODING"] = "utf-8"
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools" / "texture_forge.py"
ART = ROOT / "Assets" / "Resources" / "Art"

sys.path.insert(0, str(ROOT / "tools"))

try:
    import texture_forge as forge
except Exception as error:  # pragma: no cover - the tool needs numpy, which CI installs for this
    forge = None
    _import_error = error
else:
    _import_error = None


def audit(out: Path, size: int = 512) -> subprocess.CompletedProcess:
    return subprocess.run(
        [sys.executable, str(SCRIPT), "--audit", "--out", str(out), "--size", str(size)],
        capture_output=True, text=True, encoding="utf-8",
    )


@unittest.skipIf(forge is None, f"the tool does not import: {_import_error}")
class PngRoundTrip(unittest.TestCase):
    def test_writing_and_reading_is_exact(self) -> None:
        """The audit reads committed bytes back through this reader, so a reader that quietly shifts a
        value would grade the wrong image and still call it art."""
        for name in forge.SHEETS:
            sheet = forge.SHEETS[name]["fn"](64)
            with tempfile.TemporaryDirectory() as tmp:
                path = Path(tmp) / f"{name}.png"
                forge.write_png(path, sheet.data)
                back = forge.read_png(path)
                self.assertEqual(back.shape, sheet.data.shape, name)
                self.assertTrue(np.array_equal(back, np.rint(sheet.data * 255.0) / 255.0), name)

    def test_a_truncated_file_is_an_error_not_a_verdict(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "cut.png"
            sheet = forge.cut_paper(64)
            forge.write_png(path, sheet.data)
            path.write_bytes(path.read_bytes()[: len(path.read_bytes()) // 2])
            with self.assertRaises(Exception):
                forge.read_png(path)

    def test_palette_hex_is_read_from_the_repo(self) -> None:
        palette = forge.palette_from_repo()
        self.assertEqual(palette["Chalk"], (0xE9 / 255, 0xE6 / 255, 0xDA / 255))
        self.assertIn("Wainscot", palette)


@unittest.skipIf(forge is None, f"the tool does not import: {_import_error}")
class Determinism(unittest.TestCase):
    def test_the_same_recipe_paints_the_same_pixels(self) -> None:
        for name, spec in forge.SHEETS.items():
            first = spec["fn"](128).data
            second = spec["fn"](128).data
            self.assertTrue(np.array_equal(first, second), f"{name} is not a pure function")

    def test_tiles_divide_the_sheet(self) -> None:
        """A pattern that ends mid-cell is a seam waiting to be graded as one."""
        for size in (64, 128, 512):
            for want in (3, 16, 32, 96, size):
                cell = forge._divisor_tile(size, want)
                self.assertEqual(size % cell, 0, f"_divisor_tile({size}, {want}) -> {cell}")
                self.assertLessEqual(cell, max(min(want, size), 1))


@unittest.skipIf(forge is None, f"the tool does not import: {_import_error}")
class BindingsAgree(unittest.TestCase):
    def test_the_csharp_table_and_the_forge_agree(self) -> None:
        code = forge.csharp_bindings()
        self.assertEqual(code, forge.surface_roles(),
                         "WorldSurfaceLibrary.SheetResource and texture_forge.surface_roles() disagree")

    def test_only_real_surface_roles_are_bound(self) -> None:
        builder = (ROOT / "Assets" / "Scripts" / "World" / "ClassroomBuilder.cs").read_text(encoding="utf-8")
        block = builder[builder.index("public enum SurfaceRole"):]
        block = block[: block.index("\n    }")]
        names = set(re.findall(r"^\s*([A-Za-z]+),", block, re.MULTILINE))
        self.assertGreaterEqual(len(names), 20, "the role enum was not parsed; the check would pass on nothing")
        for role in forge.surface_roles():
            self.assertIn(role, names, f"{role} is bound to a sheet but is not a SurfaceRole")

    def test_the_painted_box_is_the_mirror_of_the_atlas_row(self) -> None:
        """``region_box`` has to flip the row axis, and nothing else in this repository can tell.

        The audit reads the committed bytes *through the same function the painter wrote them with*, so a
        flip that went missing would move the art and the check together: every block would still be inked,
        tiled, bled and distinct, and the sheet would ship upside down -- eyes sampling the shirt's ruling.
        The mesh samples fine either way, which is what makes this an assertion about the file rather than a
        look at a picture.

        Read the identities as the two things the flip is made of: ``top`` is measured from the far end of
        the grid, and ``bottom`` carries the bleed the geometry is not allowed to sample.
        """
        atlas = forge.atlas_regions()
        size, cells, bleed = atlas["sheetTexels"], atlas["cells"], atlas["bleed"]
        cell = size / cells
        self.assertGreaterEqual(len(atlas["regions"]), 19, "the atlas rows were not parsed; the check "
                                                           "would pass on nothing")
        for region in atlas["regions"]:
            x0, top, _x1, bottom = forge.region_box(size, cells, region, bleed)
            self.assertEqual((region["y"] + region["h"]) * cell, size - top,
                             f"{region['name']}: the painted row is not the atlas row mirrored, which is "
                             "how a sheet ships upside down and every gate still passes")
            self.assertEqual(region["y"] * cell, size - bottom - bleed,
                             f"{region['name']}: the bottom edge lost or gained its bleed")
            self.assertEqual(region["x"] * cell + bleed, x0, f"{region['name']}: the left edge moved")

    def test_every_bound_role_has_a_palette_colour(self) -> None:
        palette = forge.palette_from_repo()
        for role in forge.surface_roles():
            self.assertIn(role, palette, f"no ClassroomArtPalette.{role} to composite the sheet against")


@unittest.skipIf(forge is None, f"the tool does not import: {_import_error}")
class CommittedSheets(unittest.TestCase):
    def test_the_repo_passes_its_own_audit(self) -> None:
        result = audit(ART)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("PASS", result.stdout)

    def test_a_forged_sheet_is_the_committed_sheet(self) -> None:
        """Re-paint in memory and compare decoded pixels, not zlib-compressed PNG bytes.

        Different zlib builds may encode the same PNG pixels differently. The committed asset's
        appearance is the contract; compression stream identity is not.
        """
        for name, spec in forge.SHEETS.items():
            with tempfile.TemporaryDirectory() as tmp:
                path = Path(tmp) / f"{name}.png"
                forge.write_png(path, spec["fn"](512).data)
                generated_pixels = forge.read_png(path)
                committed_pixels = forge.read_png(ART / f"{name}.png")
                np.testing.assert_array_equal(
                    generated_pixels,
                    committed_pixels,
                    err_msg=f"{name} on disk is not what this recipe paints",
                )

    def test_every_sheet_is_small_enough_to_be_free(self) -> None:
        for name in forge.SHEETS:
            size = (ART / f"{name}.png").stat().st_size
            self.assertLess(size, 96 * 1024, f"{name}.png is {size} bytes; a prototype repo is not an art bucket")


@unittest.skipIf(forge is None, f"the tool does not import: {_import_error}")
class TheGateCanFail(unittest.TestCase):
    """Each case writes a damaged sheet into a copy of Art/ and expects the audit to name the damage.

    Without these the audit is a decoration: it would pass on a blank PNG, which is exactly the failure
    mode flat-colour-with-extra-steps is.
    """

    def audit_copy(self, name: str, mutate) -> str:
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            for sheet in forge.SHEETS:
                (out / f"{sheet}.png").write_bytes((ART / f"{sheet}.png").read_bytes())
                meta = out / f"{sheet}.png.meta"
                if (ART / f"{sheet}.png.meta").exists():
                    meta.write_bytes((ART / f"{sheet}.png.meta").read_bytes())
            path = out / f"{name}.png"
            path.write_bytes(forge.to_png_bytes(mutate(forge.read_png(path))))
            result = audit(out)
            self.assertNotEqual(result.returncode, 0, f"a damaged {name} passed the audit:\n{result.stdout}")
            return result.stdout

    def test_an_airbrushed_sheet_fails_the_hard_edge_rule(self) -> None:
        def blur(arr: np.ndarray) -> np.ndarray:
            """A soft light gradient across the sheet, which is the airbrushing the rules reject.

            Averaging neighbours instead would be a weak test: blending two quantized levels yields a
            handful of new ones, so the sheet would stay coarse-grained and pass on level count. A ramp
            keeps the mean exactly where it was -- so only the hard-edge rules can catch it -- and turns
            four levels into thousands.
            """
            ramp = 0.9 + 0.2 * (np.arange(arr.shape[1])[None, :, None] / max(arr.shape[1] - 1, 1))
            return np.clip(arr * ramp, 0.0, 1.0)

        out = self.audit_copy("grid_paper", blur)
        self.assertIn("levels", out)

    def test_a_darkened_sheet_fails_the_palette_job_rule(self) -> None:
        """A sheet with a mean of 0.6 does not shade the surface, it repaints it: the palette swatch in
        ClassroomArtPalette stops describing anything on screen."""
        self.assertIn("the palette's job", self.audit_copy("hatch_ramp", lambda a: a * 0.6))

    def test_a_blank_sheet_fails_the_ink_floor(self) -> None:
        self.assertIn("flat colour with extra steps",
                      self.audit_copy("grid_paper", lambda a: np.ones_like(a) * 0.999))

    def test_a_feathered_cut_fails_the_scissor_rule(self) -> None:
        def feather(arr: np.ndarray) -> np.ndarray:
            out = arr.copy()
            edge = (out[..., 3] > 0.5)
            out[..., 3] = np.where(edge, 0.5, out[..., 3])
            return out

        self.assertIn("feathered", self.audit_copy("cut_paper", feather))

    def test_the_seam_rule_fires_on_a_sheared_tile_and_not_on_a_grid(self) -> None:
        """Half a cell of horizontal shift is invisible in a still frame and a hard line on every repeat.
        Exercised directly, because every sheet here is per-face and would never reach the rule: a tile
        rule nobody can fail is decoration."""
        grid = np.ones((32, 32, 3))
        rows, cols = np.mgrid[0:32, 0:32]
        grid[(cols % 8 == 0) | (rows % 8 == 0)] = 0.8
        self.assertIsNone(forge.tile_seam_issue(grid))

        sheared = grid.copy()
        sheared[:16, :2] = 0.3          # a dark lip only on the wrap edge
        issue = forge.tile_seam_issue(sheared)
        self.assertIsNotNone(issue)
        self.assertIn("does not repeat", issue)


if __name__ == "__main__":
    unittest.main()
