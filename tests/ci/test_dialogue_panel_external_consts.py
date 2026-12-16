"""Regression tests for the dialogue panel gate reading shared settings constants.

The presenter no longer copies 20/34 as local literals: it references
GamePreferences.MinimumDialogueFontSize / MaximumDialogueFontSize so A−/A+
and the settings page cannot drift apart. The panel gate must resolve those
references, not silently measure a range the UI can no longer reach.
"""

from __future__ import annotations

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

import dialogue_panel_check  # noqa: E402


class DialoguePanelExternalConstTests(unittest.TestCase):
    def test_external_consts_resolve_the_settings_range(self):
        text = """
        private const int MinimumFontSize = GamePreferences.MinimumDialogueFontSize;
        private const int MaximumFontSize = GamePreferences.MaximumDialogueFontSize;
        """
        values = dialogue_panel_check.external_consts(text)
        self.assertEqual(values["MinimumFontSize"], 20.0)
        self.assertEqual(values["MaximumFontSize"], 34.0)

    def test_unknown_external_owner_is_refused(self):
        text = "private const int MinimumFontSize = MysteryClass.UnknownValue;"
        with self.assertRaises(dialogue_panel_check.Failure):
            dialogue_panel_check.external_consts(text)

    def test_committed_sources_still_pass_the_panel_gate(self):
        result = subprocess.run(
            [sys.executable, str(ROOT / "tools" / "dialogue_panel_check.py")],
            cwd=str(ROOT), capture_output=True, text=True, encoding="utf-8", check=False,
        )
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn("20..34 px", result.stdout)

    def test_a_changed_settings_range_is_not_silently_ignored(self):
        original = dialogue_panel_check.PREFERENCES_FILE
        with tempfile.TemporaryDirectory(prefix="post-school-dialogue-consts-") as directory:
            fake = Path(directory) / "GamePreferences.cs"
            fake.write_text(
                "public const int MinimumDialogueFontSize = 18;\n"
                "public const int MaximumDialogueFontSize = 36;\n",
                encoding="utf-8",
            )
            dialogue_panel_check.PREFERENCES_FILE = fake
            try:
                values = dialogue_panel_check.external_consts(
                    "private const int MinimumFontSize = GamePreferences.MinimumDialogueFontSize;"
                )
                self.assertEqual(values["MinimumFontSize"], 18.0)
            finally:
                dialogue_panel_check.PREFERENCES_FILE = original


if __name__ == "__main__":
    unittest.main()
