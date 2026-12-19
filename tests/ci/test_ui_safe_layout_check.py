"""CI regressions for the offline front-end / character-sheet layout gate."""

import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "ui_safe_layout_check.py"

COPIED = [
    "tools/ui_safe_layout_check.py",
    "tools/csharp_text.py",
    "Assets/Scripts/UI/CharacterSheetView.cs",
    "Assets/Scripts/UI/SheetWidgets.cs",
    "Assets/Scripts/UI/Menu/MenuWidgets.cs",
    "Assets/Scripts/UI/Menu/MainMenuView.cs",
    "Assets/Scripts/UI/Menu/FrontEndShell.cs",
    "Assets/Scripts/UI/Menu/GameLaunchRequest.cs",
    "Assets/Scripts/Prototype/PrototypeUiFactory.cs",
    "Assets/Scripts/Prototype/PrototypeSceneBootstrap.cs",
    "Assets/Scripts/UI/Design/UiSafeStage.cs",
    "Assets/Scripts/UI/Design/UiStageScrim.cs",
    "Assets/Scripts/UI/Design/MenuKeyboardNavigation.cs",
    "Assets/Tests/EditMode/UiSafeStageTests.cs",
    "Assets/Scripts/UI/AttributeSigil.cs",
    "Assets/Scripts/UI/ClassroomHudRules.cs",
    "Assets/Scripts/UI/ClassroomHudView.cs",
]
META = [
    "Assets/Scripts/UI/Design/UiSafeStage.cs.meta",
    "Assets/Scripts/UI/Design/UiStageScrim.cs.meta",
    "Assets/Scripts/UI/Design/MenuKeyboardNavigation.cs.meta",
    "Assets/Tests/EditMode/UiSafeStageTests.cs.meta",
    "Assets/Scripts/UI/AttributeSigil.cs.meta",
    "Assets/Scripts/UI/ClassroomHudRules.cs.meta",
    "Assets/Scripts/UI/ClassroomHudView.cs.meta",
]


def run_tool(root: Path, tool: Path = TOOL):
    return subprocess.run(
        [sys.executable, str(tool)], cwd=root, text=True, capture_output=True, check=False
    )


def run_tool_with_root(root: Path):
    tool = root / "tools" / "ui_safe_layout_check.py"
    text = tool.read_text(encoding="utf-8")
    text = text.replace(
        "ROOT = Path(__file__).resolve().parents[1]",
        f"ROOT = Path({str(root)!r})",
        1,
    )
    tool.write_text(text, encoding="utf-8")
    return run_tool(root, tool)


def copy_sources(root: Path):
    for relative in COPIED + META:
        destination = root / relative
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / relative, destination)


class UiSafeLayoutCheckTests(unittest.TestCase):
    def test_repository_passes(self):
        result = run_tool(ROOT)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertIn("ui safe layout gate: PASS", result.stdout)

    def test_width_height_rect_regression_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            copy_sources(root)
            sheet = root / "Assets/Scripts/UI/CharacterSheetView.cs"
            sheet.write_text(
                sheet.read_text(encoding="utf-8")
                + "\n// regression probe\nRect bad = new Rect(0.1f, 0.2f, 0.9f, 0.95f);\n",
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("edge-pair areas", result.stdout)

    def test_out_of_bounds_area_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            copy_sources(root)
            sheet = root / "Assets/Scripts/UI/CharacterSheetView.cs"
            text = sheet.read_text(encoding="utf-8")
            self.assertIn("SheetWidgets.Area(0.03f, 0.62f, 0.16f, 0.72f)", text)
            sheet.write_text(
                text.replace("SheetWidgets.Area(0.03f, 0.62f, 0.16f, 0.72f)",
                             "SheetWidgets.Area(0.03f, 0.62f, 0.16f, 1.24f)", 1),
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("leaves the 0..1 page", result.stdout)

    def test_missing_expand_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            copy_sources(root)
            widgets = root / "Assets/Scripts/UI/Menu/MenuWidgets.cs"
            widgets.write_text(
                widgets.read_text(encoding="utf-8").replace(
                    "CanvasScaler.ScreenMatchMode.Expand", "CanvasScaler.ScreenMatchMode.MatchWidthOrHeight", 1
                ),
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("no longer sets ScreenMatchMode.Expand", result.stdout)

    def test_missing_entry_guard_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            copy_sources(root)
            bootstrap = root / "Assets/Scripts/Prototype/PrototypeSceneBootstrap.cs"
            bootstrap.write_text(
                bootstrap.read_text(encoding="utf-8").replace(
                    "GameLaunchRequest.HasPendingRequest", "true", 1
                ),
                encoding="utf-8",
            )
            result = run_tool_with_root(root)
            self.assertEqual(1, result.returncode)
            self.assertIn("entry guard does not check", result.stdout)


if __name__ == "__main__":
    unittest.main()
