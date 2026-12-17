"""CI regressions for the Player's runtime URP/Lit shader reference.

A Windows Player once built successfully but threw in PrototypeSceneBootstrap.Start because
Shader.Find("Universal Render Pipeline/Lit") returned null. The authoritative fix is a committed
Material under Assets/Resources that directly references the URP/Lit shader. These tests keep that
serialized reference and its consumer wired together; they do not claim to render anything.
"""

from __future__ import annotations

import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MATERIAL = ROOT / "Assets/Resources/Shaders/RuntimeLit.mat"
MATERIAL_META = ROOT / "Assets/Resources/Shaders/RuntimeLit.mat.meta"
FOLDER_META = ROOT / "Assets/Resources/Shaders.meta"
LIBRARY = ROOT / "Assets/Scripts/World/WorldSurfaceLibrary.cs"
GRAPHICS = ROOT / "ProjectSettings/GraphicsSettings.asset"
URP_LIT_GUID = "933532a4fcc9baf4fa0491de14d08ed7"


class RuntimeShaderReferenceTests(unittest.TestCase):
    def test_serialized_material_references_urp_lit(self):
        self.assertTrue(MATERIAL.is_file(), f"missing {MATERIAL}")
        text = MATERIAL.read_text(encoding="utf-8")
        self.assertIn(f"guid: {URP_LIT_GUID}", text)
        self.assertIn("m_Shader:", text)
        self.assertTrue(MATERIAL_META.is_file(), f"missing {MATERIAL_META}")
        self.assertTrue(FOLDER_META.is_file(), f"missing {FOLDER_META}")
        meta = MATERIAL_META.read_text(encoding="utf-8")
        self.assertRegex(meta, r"(?m)^guid:\s*[0-9a-f]{32}\s*$")
        self.assertIn("mainObjectFileID: 2100000", meta)

    def test_world_surface_library_loads_the_material_before_name_lookup(self):
        text = LIBRARY.read_text(encoding="utf-8")
        self.assertIn('Resources.Load<Material>(LitShaderResource)', text)
        self.assertIn('runtimeLit.shader', text)
        self.assertIn('Shader.Find("Universal Render Pipeline/Lit")', text)
        self.assertIn('Shader.Find("Standard")', text)
        load = text.index('Resources.Load<Material>(LitShaderResource)')
        first_find = text.index('Shader.Find("Universal Render Pipeline/Lit")')
        self.assertLess(load, first_find, "Shader.Find must not be the primary Player path")

    def test_graphics_settings_keeps_an_uncommented_always_included_entry(self):
        text = GRAPHICS.read_text(encoding="utf-8")
        self.assertIn(URP_LIT_GUID, text)
        commented = [line for line in text.splitlines() if line.lstrip().startswith("#")]
        self.assertEqual([], commented, "Unity serialized assets should not carry inline comments")


if __name__ == "__main__":
    unittest.main()
