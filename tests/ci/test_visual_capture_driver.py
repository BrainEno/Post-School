"""CI regressions for the real Player capture driver.

The fourth CI run proved the Windows Player could render and write PNGs, but the driver waited for
the imagination script's first choice without advancing through its nine opening line nodes. These
source-level checks keep the real advance-button path wired to that authored structure; they do not
claim to review the resulting images.
"""

from __future__ import annotations

import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRIVER = ROOT / "Assets/Scripts/VisualCapture/VisualCaptureDriver.cs"
IMAGINATION = ROOT / "Assets/Resources/Dialogue/imagination_biology_teacher.json"


class VisualCaptureDriverTests(unittest.TestCase):
    def test_imagination_choice_is_reached_by_advancing_real_dialogue(self):
        text = DRIVER.read_text(encoding="utf-8")
        self.assertIn("private IEnumerator AdvanceToChoice(", text)
        self.assertIn('yield return AdvanceToChoice(presenter, "imagination_choice"', text)
        helper_start = text.index("private IEnumerator AdvanceToChoice(")
        helper_end = text.index("private IEnumerator Capture(", helper_start)
        self.assertIn("presenter.AdvanceOrClose();", text[helper_start:helper_end])
        self.assertNotIn(
            'CaptureWhen(() => presenter.IsAwaitingChoice, "imagination_choice"', text,
            "a bare wait times out on the imagination script's line nodes",
        )
        call = text.index('yield return AdvanceToChoice(presenter, "imagination_choice"')
        checked = text.index("int checkedIndex = CheckedChoiceIndex(presenter);")
        self.assertLess(call, checked, "the choice must be reached before reading its answers")

    def test_manifest_is_written_without_utf8_bom(self):
        text = DRIVER.read_text(encoding="utf-8")
        self.assertIn("new System.Text.UTF8Encoding(false)", text)
        self.assertNotIn(
            "File.WriteAllText(path, JsonUtility.ToJson(manifest, true), System.Text.Encoding.UTF8)",
            text,
            "Encoding.UTF8 emits a BOM that the strict JSON gate rejects",
        )

    def test_authored_imagination_script_still_opens_with_lines(self):
        import json

        script = json.loads(IMAGINATION.read_text(encoding="utf-8"))
        nodes = {node["id"]: node for node in script["nodes"]}
        current = nodes[script["startNode"]]
        line_count = 0
        while current["kind"] == "line" and line_count < 30:
            line_count += 1
            current = nodes[current["next"]]
        self.assertEqual("choice", current["kind"])
        self.assertGreater(line_count, 0, "the regression guard assumes a non-empty line preamble")
        choices = current["choices"]
        self.assertTrue(any(choice.get("checkAttribute") for choice in choices))


if __name__ == "__main__":
    unittest.main()
