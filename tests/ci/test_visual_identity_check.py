"""CI regressions for the offline visual-identity gate."""

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "visual_identity_check.py"


def run_tool(root: Path, tool: Path = TOOL):
    return subprocess.run(
        [sys.executable, str(tool)], cwd=root, text=True, capture_output=True, check=False
    )


class VisualIdentityCheckTests(unittest.TestCase):
    def test_repository_passes(self):
        result = run_tool(ROOT)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("visual identity gate: PASS", result.stdout)

    def test_bold_ui_string_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.copy_sources(root)
            dialogue = root / "Assets/Scripts/Prototype/DialoguePresenter.cs"
            dialogue.write_text(
                dialogue.read_text(encoding="utf-8") + '\n// source-level test\nstring bad = "<b>";\n',
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("one-weight face stays unbolded", result.stdout)

    def test_missing_material_family_case_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self.copy_sources(root)
            family = root / "Assets/Scripts/UI/Design/VisualIdentity.cs"
            family.write_text(
                family.read_text(encoding="utf-8").replace(
                    "case SurfaceRole.SagePlane:", "case SurfaceRole.Glass:", 1
                ),
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("no family case for SurfaceRole.SagePlane", result.stdout)

    @staticmethod
    def copy_sources(root: Path):
        import shutil

        for relative in [
            "tools/visual_identity_check.py",
            "tools/csharp_text.py",
            "Assets/Scripts/Prototype/PrototypeUiFactory.cs",
            "Assets/Scripts/Prototype/DialoguePresenter.cs",
            "Assets/Scripts/Prototype/CurtainScene.cs",
            "Assets/Scripts/UI/SheetWidgets.cs",
            "Assets/Scripts/UI/CharacterDossierView.cs",
            "Assets/Scripts/UI/AttributeSigil.cs",
            "Assets/Scripts/UI/ClassroomHudRules.cs",
            "Assets/Scripts/UI/ClassroomHudView.cs",
            "Assets/Scripts/UI/Design/VisualIdentity.cs",
            "Assets/Scripts/World/ClassroomBuilder.cs",
            "Assets/Scripts/World/WorldSurfaceLibrary.cs",
            "Assets/Scripts/World/ClassroomComposition.cs",
        ]:
            destination = root / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(ROOT / relative, destination)
        menu = root / "Assets/Scripts/UI/Menu"
        menu.mkdir(parents=True, exist_ok=True)
        for path in (ROOT / "Assets/Scripts/UI/Menu").glob("*.cs"):
            shutil.copy2(path, menu / path.name)


def run_tool_with_root(root: Path):
    """Patch the copied tool's ROOT so it reads the temporary fixture tree."""
    tool = root / "tools" / "visual_identity_check.py"
    text = tool.read_text(encoding="utf-8")
    text = text.replace(
        "ROOT = Path(__file__).resolve().parents[1]",
        f"ROOT = Path({str(root)!r})",
        1,
    )
    tool.write_text(text, encoding="utf-8")
    return run_tool(root, tool)


if __name__ == "__main__":
    unittest.main()
