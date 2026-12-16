#!/usr/bin/env python3
"""Measure the dialogue panel's own layout, offline, against the copy the game actually ships.

docs/VISUAL_FIDELITY_PLAN.md stage 5 opens with a defect the owner saw in a screenshot: the top line of
the dialogue column arrives cut in half by the panel's upper edge. "这是缺陷而非风格" -- a layout
overflow, not an art direction -- and the plan names the gate: 一条 EditMode 量测（文本块 rect 必须落在
面板 rect 内）. This is that measurement, done in the one place it can be checked before anyone opens
Unity: the panel's rects are anchor fractions in C#, the copy is JSON in ``Assets/Resources/Dialogue``,
and the face that sets it is the file the repository now ships. So every number below comes from those
three, and none of them is typed in.

What is measured:

* **containment** -- the scroll viewport inside the panel, the panel inside the canvas, and no
  overlap between the stream and the title, the status line, the four choice rows or the continue
  button;
* **the first line's box inside the viewport**, at every size the A−/A+ control can reach, using the
  shipped face's own vertical metrics (the face disagrees with itself between ``hhea`` and ``OS/2``, so
  the widest plausible line box is the one that has to fit);
* **the scroll policy's outcome** -- ``ScrollToLastWholeLine`` is read back out of the source (its
  divisor and multiplier must be the same measured pitch, and that pitch must come from
  ``preferredHeight``), then replayed over the longest path of every shipped script: the top edge must
  land on a line boundary for every pitch in the face's band, the newest line must stay visible, and
  the clamp must stay inactive -- which is what the trailing blank line pays for. The bottom pin this
  replaced is measured in the same pass and reported as the cut it caused;
* **the fixed widgets' own copy** -- title, status (built through the real ``string.Format``), every
  authored choice label, and both continue-button labels -- wrapped at their rect's inner width and
  checked against its height, because legacy ``Text`` with ``VerticalWrap.Overflow`` spills rather than
  clips, so an over-long label escapes the button instead of being refused;
* **legibility at the device**, ``fontSize x scaleFactor >= --min-glyph-px``, with the scale factor
  computed the way ``CanvasScaler`` does it for a 16:9 window.

Run:  python3 tools/dialogue_panel_check.py [--height 1080] [--json]
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FACTOR_FILE = ROOT / "Assets" / "Scripts" / "Prototype" / "PrototypeUiFactory.cs"
PRESENTER_FILE = ROOT / "Assets" / "Scripts" / "Prototype" / "DialoguePresenter.cs"
DIALOGUE_DIR = ROOT / "Assets" / "Resources" / "Dialogue"
FONT_DIR = ROOT / "Assets" / "Resources" / "Fonts"

sys.path.insert(0, str(Path(__file__).resolve().parent))

from csharp_text import code_without_comments  # noqa: E402
try:
    from ttf_read import Font as TtfFont
except ImportError:  # a stripped checkout still gets the layout half of this gate
    TtfFont = None

# Rich text this model has to undo before measuring: the presenter wraps entries in tags of its own.
TAG = re.compile(r"<[^<>]+>")
# A CJK ideograph or full-width mark may break anywhere; Latin may not. Both halves matter: an
# unbreakable roman word longer than the column is the other way out of a rect.
BREAK_AFTER = re.compile(r"[\u3000-\u303f\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uff00-\uffef]")
TOKENS = re.compile(r"[0-9A-Za-z'’.\-]+|\s+|.")

MIN_GLYPH_PX = 20.0          # a Chinese glyph below this stops being a glyph and starts being a smudge
FALLBACK_PITCH = (1.16 + 0.288, 1.0 + 0.0)   # only used when no face is in the tree, and said out loud


class Failure(Exception):
    """The source moved somewhere this gate reads, and the gate refuses to keep measuring the old
    layout in silence."""


def shown(path: Path) -> str:
    try:
        return str(path.relative_to(ROOT))
    except ValueError:
        return path.name


def method_body(text: str, signature: str) -> str:
    start = text.find(signature)
    if start < 0:
        raise Failure(f"{signature!r} is not in the file; the gate's model has to follow the code, "
                      "not remember what it used to be")
    depth = 0
    i = text.index("{", start)
    for j in range(i, len(text)):
        if text[j] == "{":
            depth += 1
        elif text[j] == "}":
            depth -= 1
            if depth == 0:
                return text[i:j + 1]
    raise Failure(f"unbalanced braces after {signature!r}")


def consts(text: str) -> dict[str, float]:
    out: dict[str, float] = {}
    for name, value in re.findall(r"private\s+const\s+(?:float|int)\s+(\w+)\s*=\s*(-?[\d.]+)f?\s*;", text):
        out[name] = float(value)
    return out


PREFERENCES_FILE = ROOT / "Assets" / "Scripts" / "UI" / "Menu" / "GamePreferences.cs"


def external_consts(text: str) -> dict[str, float]:
    """Resolve `private const int X = GamePreferences.Y;` from the settings source.

    The dialogue panel and the front-end settings page must walk the same 20..34 range, so the
    presenter references the settings constants rather than copying the numbers. This gate has to
    read that reference instead of assuming a number, or a change in the settings page would make
    it measure a range the panel can no longer reach.
    """
    out: dict[str, float] = {}
    if not PREFERENCES_FILE.exists():
        return out
    preference_text = PREFERENCES_FILE.read_text(encoding="utf-8")
    preference_values = {
        name: float(value)
        for name, value in re.findall(
            r"public\s+const\s+(?:float|int)\s+(\w+)\s*=\s*(-?[\d.]+)f?\s*;",
            preference_text,
        )
    }
    for name, expression in re.findall(
            r"private\s+const\s+(?:float|int)\s+(\w+)\s*=\s*([A-Za-z_]\w*\.[A-Za-z_]\w*)\s*;", text):
        owner, field = expression.split(".", 1)
        if owner != "GamePreferences" or field not in preference_values:
            raise Failure(f"{name} refers to {expression}, which this gate cannot resolve")
        out[name] = preference_values[field]
    return out


def vec2(source: str) -> tuple[float, float]:
    match = re.search(r"new\s+Vector2\(\s*(-?[\d.]+)f?\s*,\s*(-?[\d.]+)f?\s*\)", source)
    if not match:
        raise Failure(f"no `new Vector2(x, y)` in {source!r}")
    return float(match.group(1)), float(match.group(2))


# --- the layout, as authored ----------------------------------------------------------------------


def read_canvas(factory: Path) -> dict:
    text = factory.read_text(encoding="utf-8")
    body = method_body(text, "public static Canvas CreateCanvas") if "CreateCanvas" in text else text
    scale = re.search(r"referenceResolution\s*=\s*new Vector2\(\s*([\d.]+)f?\s*,\s*([\d.]+)f?\s*\)", body)
    if not scale:
        raise Failure(f"{shown(factory)}: no CanvasScaler referenceResolution to lay the panel out in")
    match = re.search(r"matchWidthOrHeight\s*=\s*([\d.]+)f?\s*;", body)
    mode = re.search(r"uiScaleMode\s*=\s*CanvasScaler\.ScaleMode\.(\w+)", body)
    text_insets = re.search(r"rect\.offsetMin\s*=\s*new Vector2\(\s*([\d.]+)f?\s*,\s*([\d.]+)f?\s*\)\s*;"
                            r"\s*rect\.offsetMax\s*=\s*new Vector2\(\s*-([\d.]+)f?\s*,\s*-([\d.]+)f?\s*\)",
                            method_body(text, "public static Text CreateText"))
    wrap = method_body(text, "public static Text CreateText")
    return {
        "reference": (float(scale.group(1)), float(scale.group(2))),
        "match": float(match.group(1)) if match else 0.5,
        "mode": mode.group(1) if mode else "unknown",
        "insets": tuple(float(v) for v in text_insets.groups()) if text_insets else (0.0, 0.0, 0.0, 0.0),
        "horizontalOverflow": re.search(r"horizontalOverflow\s*=\s*HorizontalWrapMode\.(\w+)", wrap),
        "verticalOverflow": re.search(r"verticalOverflow\s*=\s*VerticalWrapMode\.(\w+)", wrap),
    }


def advance_labels(presenter_text: str) -> list[str]:
    """The continue button's two labels, from the assignment that picks between them.

    They are literals in a ternary rather than arguments to a factory call, so they are read where they
    are set: 继续 and 结束对话 are different lengths, and only the longer one can prove the row fits.
    """
    assignment = re.search(r"_advanceLabel\.text\s*=\s*([^;]+);", presenter_text)
    if not assignment:
        raise Failure("no `_advanceLabel.text = ...;` to read the continue button's copy from")
    return sorted({found for found in re.findall(r'"([^"]+)"', assignment.group(1))})


def read_panel(presenter: Path) -> dict:
    text = presenter.read_text(encoding="utf-8")
    values = consts(text)
    values.update(external_consts(text))
    initialize = method_body(text, "public void Initialize(Transform canvas")
    scroll = method_body(text, "private static ScrollRect CreateScrollView")

    panel_match = re.search(r"CreatePanel\((.*?)\);", initialize, re.S)
    if not panel_match:
        raise Failure(f"{shown(presenter)}: no CreatePanel(...) call in Initialize to measure")
    anchors = re.findall(r"new Vector2\([^)]*\)", panel_match.group(1))
    if len(anchors) < 2:
        raise Failure("CreatePanel's anchor pair is not two `new Vector2(...)` literals")
    panel = (vec2(anchors[0]), vec2(anchors[1]))

    widgets: dict[str, dict] = {}
    for name, a, b, size in re.findall(
            r'CreateText\(\s*root,\s*"([^"]+)",\s*(new Vector2\([^)]*\)),\s*(new Vector2\([^)]*\)),'
            r'[^,]+,\s*(\d+)', initialize):
        widgets[name] = {"anchorMin": vec2(a), "anchorMax": vec2(b), "fontSize": float(size)}

    for name, a, b, literal, size in re.findall(
            r'CreateText\(\s*root,\s*"([^"]+)",\s*(new Vector2\([^)]*\)),\s*(new Vector2\([^)]*\)),'
            r'\s*(?:"([^"]*)"|string\.Empty)\s*,\s*(\d+)', initialize):
        widgets[name].update({"text": literal, "fontSize": float(size)})

    rows = re.search(r"for\s*\(int i = 0;\s*i\s*<\s*(\d+);\s*i\+\+\)", initialize)
    top = re.search(r"float\s+maxY\s*=\s*([\d.]+)f\s*-\s*i\s*\*\s*([\d.]+)f\s*;", initialize)
    gap = re.search(r"float\s+minY\s*=\s*maxY\s*-\s*([\d.]+)f\s*;", initialize)
    choice_anchors = re.search(r'"Dialogue Choice " \+ i,\s*new Vector2\(0?\.(\d+)f?,\s*minY\),'
                              r"\s*new Vector2\(0?\.(\d+)f?,\s*maxY\)", initialize)
    choice_size = re.search(r'"Dialogue Choice " \+ i,.*?(\d+)\);', initialize, re.S)
    if rows and top and gap and choice_anchors:
        widgets["choices"] = {
            "count": int(rows.group(1)),
            "top": float(top.group(1)), "pitch": float(top.group(2)), "height": float(gap.group(1)),
            "minX": float(f"0.{choice_anchors.group(1)}"), "maxX": float(f"0.{choice_anchors.group(2)}"),
            "fontSize": float(choice_size.group(1)) if choice_size else 18.0,
        }

    vp = re.search(r"viewportRect\.anchorMin\s*=\s*(new Vector2\([^)]*\))\s*;\s*"
                   r"viewportRect\.anchorMax\s*=\s*(new Vector2\([^)]*\))", scroll)
    if not vp:
        raise Failure(f"{shown(presenter)}: CreateScrollView no longer anchors its viewport with two "
                      "Vector2 literals, so there is nothing to contain the first line")
    content = re.search(r"contentRect\.offsetMin\s*=\s*new Vector2\(([^,]+),\s*0f\)\s*;\s*"
                        r"contentRect\.offsetMax\s*=\s*new Vector2\(([^,]+),\s*([^)]+)\)", scroll)
    if not content:
        raise Failure("the stream content's insets are not expressed as offsetMin/offsetMax anymore; "
                      "the padding the first line rests on has to be read, not assumed")

    def value(token: str) -> float:
        token = token.strip().rstrip("f")
        negate = token.startswith("-")
        token = token.lstrip("-")
        number = values.get(token)
        if number is None:
            try:
                number = float(token)
            except ValueError:
                raise Failure(f"offset uses {token!r}, which is neither a literal nor a const this "
                              "gate can read")
        return -number if negate else number

    stream_flags = {"lineSpacing": None}
    spacing = re.search(r"stream\.lineSpacing\s*=\s*([\w.]+)\s*;", scroll)
    if spacing:
        raw = spacing.group(1)
        line_spacing = values.get(raw.rstrip("f"), None)
        if line_spacing is None:
            try:
                line_spacing = float(raw.rstrip("f"))
            except ValueError:
                line_spacing = None
        stream_flags["lineSpacing"] = line_spacing

    font_size_default = re.search(r"stream\.fontSize\s*=\s*(\d+)", scroll)
    size_min = values.get("MinimumFontSize")
    size_max = values.get("MaximumFontSize")
    # Both buttons go through the same step, or the range this gate walks is not the range the panel
    # can reach: A- and A+ are one number with two signs, and an asymmetric pair is a layout bug in the
    # making, so it is read here rather than assumed.
    steps = {abs(float(found)) for found in re.findall(r"ChangeFontSize\((-?\d+)\)", initialize)}
    if not steps:
        raise Failure("no ChangeFontSize(...) call to read the size step from")
    if len(steps) > 1:
        raise Failure(f"A- and A+ step by {sorted(steps)}: the two controls must move by the same "
                      "amount, or the sizes the panel can reach are not the sizes measured here")
    step = steps.pop()

    # The slack the snap is bought with. Read as a line count rather than trusted, so deleting the
    # trailing blank line in the C# moves the measurement and the stream check starts failing -- which
    # is the only way this gate can tell a snap that holds from a snap that is clamped away.
    def pad_lines(name: str) -> int:
        found = re.search(rf"private\s+const\s+string\s+{name}\s*=\s*([^;]+);", text)
        return len(re.findall(r"\\n", found.group(1))) if found else 0

    return {
        "headLines": pad_lines("StreamHead"),
        "tailLines": pad_lines("StreamTail"),
        "panel": panel,
        "viewport": (vec2(vp.group(1)), vec2(vp.group(2))),
        "contentInsets": (value(content.group(1)), value(content.group(2)), value(content.group(3))),
        "widgets": widgets,
        "lineSpacing": stream_flags["lineSpacing"],
        "defaultSize": float(font_size_default.group(1)) if font_size_default else 25.0,
        "sizeRange": (size_min, size_max, step),
        "constValues": values,
        "advanceLabels": advance_labels(text),
    }


def read_scroll_policy(presenter: Path) -> dict:
    """The snap, read back as an expression so the gate measures the code that ships.

    A gate that only checked "the file mentions a snap" would pass while the presenter still pinned the
    bottom. So the method is parsed for the shape that has to be true -- one pitch variable used as both
    divisor and multiplier, the pitch measured rather than assumed, the snap taken against the text
    height rather than the scrollable height, and no stray bottom pin left in Render.
    """
    text = code_without_comments(presenter.read_text(encoding="utf-8"))
    body = method_body(text, "private void ScrollToLastWholeLine")
    snap = re.search(r"Mathf\.Ceil\(\s*(\w+)\s*/\s*(\w+)\s*\)\s*\*\s*(\w+)", body)
    if not snap:
        raise Failure("ScrollToLastWholeLine no longer rounds a pixel offset up to a whole line, so "
                      "this gate cannot claim the top of the column lands on a boundary")
    needed, divisor, multiplier = snap.group(1), snap.group(2), snap.group(3)
    problems: list[str] = []
    if divisor != multiplier:
        problems.append(f"the snap divides by {divisor} but multiplies by {multiplier}: rounding is not "
                        "a whole number of lines unless both are the same pitch")
    if "preferredHeight" not in body and "preferredHeight" not in method_body(
            text, "private void MeasureLinePitch"):
        problems.append("the line pitch is not read from preferredHeight, so it is an assumption about "
                        "the face's vertical metrics and not a measurement")
    if "textHeight" not in body:
        problems.append("the snap is not taken against the text height, so the trailing blank line "
                        "is not doing its job and the clamp will undo the rounding")
    if re.search(r"verticalNormalizedPosition\s*=\s*0f", text):
        problems.append("a bare `verticalNormalizedPosition = 0f` is still in the presenter: that is the "
                        "bottom pin that cut the first line in half")
    return {"body": body, "problems": problems, "needed": needed}


def authored_scripts(dialogue_dir: Path) -> list[dict]:
    out = []
    for path in sorted(dialogue_dir.glob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        nodes = {node["id"]: node for node in data.get("nodes", [])}
        start = data.get("startNode")
        if start not in nodes:
            raise Failure(f"{shown(path)}: startNode {start!r} is not one of its nodes")
        out.append({"path": path, "nodes": nodes, "start": start})
    return out


def longest_path(script: dict) -> list[dict]:
    """The deepest route through a script, which is where the column is longest and the cut is worst."""
    nodes = script["nodes"]
    best: list[dict] = []

    def walk(node_id: str, seen: frozenset[str], acc: list[dict]) -> None:
        nonlocal best
        node = nodes.get(node_id)
        if node is None or node_id in seen:
            if len(acc) > len(best):
                best = list(acc)
            return
        acc = acc + [node]
        seen = seen | {node_id}
        kids: list[str] = []
        if node.get("next"):
            kids.append(node["next"])
        for choice in node.get("choices") or []:
            for key in ("next", "failureNext"):
                if choice.get(key):
                    kids.append(choice[key])
        if not kids:
            if len(acc) > len(best):
                best = list(acc)
            return
        for kid in kids:
            walk(kid, seen, acc)

    walk(script["start"], frozenset(), [])
    return best


def stream_entries(path: list[dict]) -> list[str]:
    """The lines the panel will hold, in the order ``AppendEntry`` writes them, tags already stripped.

    A blank line between entries is what the presenter appends, and it is a line: the wrap model counts
    it, because so does the column.
    """
    out: list[str] = []
    for node in path:
        presentation = node.get("presentation") or "speech"
        text = TAG.sub("", node.get("text") or "")
        if presentation == "speech" and node.get("speaker"):
            out.append("")          # the speaker line, then the blank its "\n" leaves after the body
        for line in text.split("\n"):
            out.append(line)
        out.append("")
        for choice in node.get("choices") or []:
            out.append("› " + TAG.sub("", choice.get("text") or ""))
            out.append("")
    return out


# --- the metrics ----------------------------------------------------------------------------------


def face_metrics(font_dir: Path) -> tuple[list[float], dict[int, float] | None, dict]:
    if TtfFont is None or not any(font_dir.glob("*.ttf")):
        band = sorted(set(FALLBACK_PITCH))
        return band, None, {"source": "no face in the tree: 1 em CJK advance and a %.3f..%.3f em pitch band"
                                     % (band[0], band[1])}
    handle = TtfFont.load(next(iter(sorted(font_dir.glob("*.ttf")))))
    metrics = handle.vertical_metrics()
    pitches = [value for key, value in metrics.items() if key in ("hhea", "typo", "win")]
    advances = handle.advance_widths()
    return sorted(set(pitches)), advances, {
        "source": handle.names().get(1, "?"),
        "pitches": {key: round(value, 3) for key, value in metrics.items() if key in ("hhea", "typo", "win")},
    }


def wrap(text: str, width: float, size: float, advances: dict[int, float] | None) -> tuple[int, float]:
    """Greedy line breaking at ``width``. Returns the line count and the widest unbreakable run."""
    def advance(ch: str) -> float:
        code = ord(ch)
        if advances is not None:
            got = advances.get(code)
            if got is not None:
                return got
            return 1.0                     # unmapped: assume the widest plausible box, say so in docs
        return 1.0 if BREAK_AFTER.match(ch) else 0.6

    lines = 1
    used = 0.0
    run_width = 0.0
    for token in TOKENS.findall(text):
        if token.isspace():
            run_width = max(run_width, used)
            used += advance(" ") * size
            continue
        atomic = len(token) > 1 or bool(BREAK_AFTER.match(token))
        if atomic:
            need = sum(advance(ch) for ch in token) * size
            if used + need > width and used > 0.0:
                lines += 1
                used = need
            else:
                used += need
            run_width = max(run_width, need)
            continue
        for ch in token:                    # breakable character by character
            need = advance(ch) * size
            if used + need > width and used > 0.0:
                lines += 1
                used = need
            else:
                used += need
            run_width = max(run_width, need)
    return lines, run_width


# --- the checks -----------------------------------------------------------------------------------


def rects(layout: dict, canvas: tuple[float, float]) -> dict:
    """Anchor fractions to pixels, in the two frames the panel actually uses.

    The panel is anchored to the canvas; its title, status line, choice rows and scroll viewport are
    anchored to the panel. Reading both levels as fractions of the canvas multiplies the panel's own
    pixels into every child anchor, which is how a 444 px column comes out "399249 px tall" and every
    containment check fails on the tool rather than on the layout.
    """
    cw, ch = canvas

    def place(pair, parent):
        px0, py0, px1, py1 = parent
        return (px0 + pair[0][0] * (px1 - px0), py0 + pair[0][1] * (py1 - py0),
                px0 + pair[1][0] * (px1 - px0), py0 + pair[1][1] * (py1 - py0))

    canvas_rect = (0.0, 0.0, cw, ch)
    panel = place(layout["panel"], canvas_rect)
    out = {"canvas": canvas_rect, "panel": panel, "viewport": place(layout["viewport"], panel)}
    widgets = {}
    for name, spec in layout["widgets"].items():
        if name == "choices":
            rows = []
            for i in range(int(spec["count"])):
                max_y = spec["top"] - i * spec["pitch"]
                min_y = max_y - spec["height"]
                rows.append(place(((spec["minX"], min_y), (spec["maxX"], max_y)), panel))
            widgets["choices"] = rows
            continue
        widgets[name] = place((spec["anchorMin"], spec["anchorMax"]), panel)
    out["widgets"] = widgets
    return out


def overlap(a: tuple[float, float, float, float], b: tuple[float, float, float, float]) -> float:
    return max(0.0, min(a[2], b[2]) - max(a[0], b[0])) * max(0.0, min(a[3], b[3]) - max(a[1], b[1]))


def inside(inner, outer, tolerance=0.01) -> bool:
    return (inner[0] >= outer[0] - tolerance and inner[1] >= outer[1] - tolerance
            and inner[2] <= outer[2] + tolerance and inner[3] <= outer[3] + tolerance)


def check_containment(layout: dict, canvas: tuple[float, float], report: list) -> dict:
    boxes = rects(layout, canvas)
    problems = []
    panel, viewport = boxes["panel"], boxes["viewport"]
    if not inside(panel, boxes["canvas"]):
        problems.append("the dialogue panel leaves the canvas rect, so part of it is never drawn")
    if not inside(viewport, panel):
        problems.append("the stream's viewport is not inside the panel: the mask clips against a rect "
                        "the panel does not own")
    for name, box in boxes["widgets"].items():
        rows = box if isinstance(box, list) else [box]
        for i, row in enumerate(rows):
            label = f"{name}[{i}]" if isinstance(box, list) else name
            if not inside(row, panel):
                problems.append(f"{label} sits outside the panel rect")
            if overlap(row, viewport) > 0.01:
                problems.append(f"{label} overlaps the stream viewport by "
                                f"{overlap(row, viewport):.1f} px2, so text draws under the buttons")
    report.append(("containment", problems, {
        "panel": [round(v, 1) for v in panel],
        "viewport": [round(v, 1) for v in viewport],
        "viewportH": round(viewport[3] - viewport[1], 1),
    }))
    return boxes


def check_first_line(layout: dict, boxes: dict, pitches: list[float], report: list) -> None:
    """The first line of copy has to have its whole box inside the mask, at every size the panel offers.

    Measured in lines rather than pixels, because that is how the padding is authored: the copy starts one
    line below the content's top edge, so the box that must fit is two line pitches tall -- the padding
    line plus the first line of text -- against the viewport's height. A pixel padding could not be checked
    this way at all, since Unity's line pitch is the face's own business.
    """
    problems = []
    viewport_h = boxes["viewport"][3] - boxes["viewport"][1]
    low, high, step = layout["sizeRange"]
    sizes = []
    size = low
    while size <= high + 1e-6:
        sizes.append(size)
        size += step
    head = layout["headLines"]
    if head < 1:
        problems.append("the stream has no line of padding above the copy, so the first line's box starts "
                        "on the mask's edge: nothing holds it inside the panel")
    for size in sizes or [layout["defaultSize"]]:
        tallest = max(pitches) * size
        if (head + 1) * tallest > viewport_h:
            problems.append(f"at {size:g} px, {head + 1} line boxes of {tallest:.1f} px do not fit the "
                            f"{viewport_h:.1f} px viewport")
    report.append(("first line inside the viewport", problems,
                   {"sizes": sizes, "tallestLineBoxPx": round(max(pitches) * max(sizes or [0]), 1),
                    "paddingLines": head, "viewportH": round(viewport_h, 1)}))


def check_stream(layout: dict, boxes: dict, pitches: list[float], scripts: list[dict],
                 advances, report: list) -> None:
    """Replay the presenter's snap over the shipped copy, in whole lines.

    The column is measured as a count of lines, because that is the only unit in which the arrangement can
    be stated: the pitch comes from the face at runtime (the hhea and OS/2 records of this one disagree by
    45 %, and which one Unity honours is engine behaviour), so any check written in pixels would be a
    guess about the engine. In line units the rule is exact and size-independent --

        lines above the copy    = headLines
        lines of copy           = the wrapped history
        lines below the copy    = tailLines
        scroll, in lines        = ceil(lastLineOfCopy - viewportInLines), floored at zero

    and three things have to hold: the scroll is a whole number of lines (that is the fix -- a fraction is
    the half-line the owner screenshotted), the snap stays inside the scrollable range (the tail line is
    what keeps it there, so removing it must fail here), and the last line of copy is on screen.
    """
    problems = []
    viewport = boxes["viewport"]
    side = abs(layout["contentInsets"][0])
    inner_w = (viewport[2] - viewport[0]) - 2 * side
    inner_h = viewport[3] - viewport[1]
    low, high, _step = layout["sizeRange"]
    head, tail = layout["headLines"], layout["tailLines"]
    worst_old = None
    rows: dict[str, dict] = {}

    for script in scripts:
        path = longest_path(script)
        entries = stream_entries(path)
        key = shown(script["path"])
        rows[key] = {"script": key, "nodes": len(path), "copyLines": 0, "worstCutPx": 0.0}
        for size in (low, layout["defaultSize"], high):
            for ratio in (min(pitches), max(pitches)):
                pitch = ratio * size
                copy = sum(wrap(text, inner_w, size, advances)[0] for text in entries)
                text_end = head + copy                      # last line of copy, in line units
                total = text_end + tail
                viewport_lines = inner_h / pitch
                scrollable = total - viewport_lines
                needed = text_end - viewport_lines
                scrolled = math.ceil(needed / 1.0) if needed > 0 else 0.0
                if scrollable > 0 and scrolled > scrollable + 1e-6:
                    problems.append(f"{key} at {size:g} px / {ratio:.3f} em: the snap wants "
                                    f"{scrolled:.2f} lines but only {scrollable:.2f} are scrollable, so "
                                    "the newest line is pushed below the fold -- the tail line is what pays "
                                    "for the rounding, and it is missing or too short")
                if scrollable > 0 and needed > 0 and abs(scrolled - round(scrolled)) > 1e-6:
                    problems.append(f"{key} at {size:g} px: the snapped offset is {scrolled:.3f} lines, "
                                    "not a whole line, so the mask still cuts the top row")
                if scrollable > 0 and needed > 0 and scrolled + viewport_lines < text_end - 1e-6:
                    problems.append(f"{key} at {size:g} px: the newest line of copy ends at "
                                    f"{text_end:.1f} lines and the view stops at "
                                    f"{scrolled + viewport_lines:.1f}")
                # What the bottom pin this replaced did, in pixels, so the number in the screenshot is a
                # measured quantity and not a description.
                old_cut = (needed if needed > 0 else 0.0) % 1.0 * pitch
                rows[key]["copyLines"] = max(rows[key]["copyLines"], copy)
                rows[key]["worstCutPx"] = round(max(rows[key]["worstCutPx"], old_cut), 1)
                if worst_old is None or old_cut > worst_old[0]:
                    worst_old = (old_cut, key, size, pitch)

    rows_list = list(rows.values())
    over = [r["script"] for r in rows_list if r["worstCutPx"] > 1e-6]
    report.append(("stream over the shipped scripts", problems, {
        "innerWidth": round(inner_w, 1), "paddingLines": [head, tail],
        "scripts": rows_list,
        "bottomPinWouldCut": [round(worst_old[0], 1), worst_old[1], worst_old[2], round(worst_old[3], 1)]
        if worst_old else None,
        "scriptsTheOldPinCut": len(over)}))


def check_widgets(layout: dict, boxes: dict, pitches: list[float], scripts: list[dict],
                  advances, factory: dict, report: list) -> None:
    problems = []
    if factory["horizontalOverflow"] and factory["horizontalOverflow"].group(1) != "Wrap":
        problems.append(f"CreateText wraps with {factory['horizontalOverflow'].group(1)}, but this model "
                        "counts lines assuming Wrap -- update the model with the code, not around it")
    left, bottom, right, top = factory["insets"]
    labels = set(layout["advanceLabels"])
    for script in scripts:
        for node in script["nodes"].values():
            for choice in node.get("choices") or []:
                text = TAG.sub("", choice.get("text") or "").strip()
                if text:
                    labels.add(text)
    specs = layout["widgets"]
    for name, box in boxes["widgets"].items():
        if name == "choices":
            spec = specs["choices"]
            rows = box
            for i, row in enumerate(rows):
                w = (row[2] - row[0]) - left - right
                h = (row[3] - row[1]) - top - bottom
                for text in sorted(labels):
                    lines, run = wrap(text, w, spec["fontSize"], advances)
                    if lines * max(pitches) * spec["fontSize"] > h + 1e-6:
                        problems.append(f"choice row {i} at {spec['fontSize']:g} px needs {lines} lines "
                                        f"({lines * max(pitches) * spec['fontSize']:.1f} px) and has "
                                        f"{h:.1f} px: {text[:28]}…")
                    if run > w + 1e-6:
                        problems.append(f"a run {run:.1f} px wide does not fit the {w:.1f} px choice row")
            continue
        spec = specs[name]
        w = (box[2] - box[0]) - left - right
        h = (box[3] - box[1]) - top - bottom
        literal = spec.get("text")
        if not literal:
            continue
        lines, run = wrap(literal, w, spec["fontSize"], advances)
        if lines * max(pitches) * spec["fontSize"] > h + 1e-6:
            problems.append(f"{name}'s own text needs {lines} lines at {spec['fontSize']:g} px "
                            f"({lines * max(pitches) * spec['fontSize']:.1f} px) and its rect is "
                            f"{h:.1f} px tall")
        if run > w + 1e-6:
            problems.append(f"{name} holds an unbreakable run {run:.1f} px wide in a {w:.1f} px rect")
    report.append(("fixed widgets", problems, {"labels": len(labels)}))


def check_device_height(canvas: tuple[float, float], layout: dict, height: float, report: list) -> None:
    problems = []
    low, high, _step = layout["sizeRange"]
    # CanvasScaler.ScaleWithScreenSize with match 0.5 on a 16:9 window: the two ratios agree, so the
    # scale factor is simply height / referenceHeight.
    scale = height / canvas[1]
    smallest = min(low, high) * scale
    if smallest < MIN_GLYPH_PX - 1e-9:
        problems.append(f"the smallest size the A- control can reach is {low:g} canvas px, which is "
                        f"{smallest:.1f} device px at {height:g} px tall -- under the "
                        f"{MIN_GLYPH_PX:g} px floor a Chinese glyph needs to still be a glyph")
    report.append(("legibility at the device", problems,
                   {"scale": round(scale, 3), "smallestPx": round(smallest, 1),
                    "defaultPx": round(layout["defaultSize"] * scale, 1),
                    "largestPx": round(high * scale, 1)})
                  )


def audit(height: float, factory_file: Path, presenter_file: Path, dialogue_dir: Path,
          font_dir: Path) -> tuple[list, dict]:
    report: list = []
    canvas_factory = read_canvas(factory_file)
    layout = read_panel(presenter_file)
    policy = read_scroll_policy(presenter_file)
    pitches, advances, meta = face_metrics(font_dir)
    scripts = authored_scripts(dialogue_dir)

    boxes = check_containment(layout, canvas_factory["reference"], report)
    check_first_line(layout, boxes, pitches, report)
    check_stream(layout, boxes, pitches, scripts, advances, report)
    check_widgets(layout, boxes, pitches, scripts, advances, canvas_factory, report)
    check_device_height(canvas_factory["reference"], layout, height, report)

    summary = {
        "canvas": canvas_factory["reference"], "scaler": canvas_factory["mode"],
        "match": canvas_factory["match"], "face": meta, "pitches": [round(p, 3) for p in pitches],
        "scripts": [shown(s["path"]) for s in scripts], "policy": policy["problems"],
    }
    report.append(("the presenter's scroll policy", policy["problems"], {}))
    return report, summary


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--height", type=float, default=1080.0, help="play window height in device px")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--factory", type=Path, default=FACTOR_FILE)
    parser.add_argument("--presenter", type=Path, default=PRESENTER_FILE)
    parser.add_argument("--dialogue", type=Path, default=DIALOGUE_DIR)
    parser.add_argument("--fonts", type=Path, default=FONT_DIR)
    args = parser.parse_args(argv)

    try:
        rows, summary = audit(args.height, args.factory, args.presenter, args.dialogue, args.fonts)
    except Failure as failure:
        print(f"dialogue panel gate: cannot measure the layout -- {failure}", file=sys.stderr)
        return 1

    failures = [row for row in rows if row[1]]
    if args.json:
        print(json.dumps({"summary": summary, "checks": [
            {"check": name, "problems": problems, "detail": detail} for name, problems, detail in rows
        ]}, ensure_ascii=False, indent=1))
    else:
        for name, problems, detail in rows:
            extra = ""
            if name == "containment":
                extra = "  (panel %.0fx%.0f, viewport %.1f px tall)" % (
                    detail["panel"][2] - detail["panel"][0], detail["panel"][3] - detail["panel"][1],
                    detail["viewportH"])
            elif name == "first line inside the viewport":
                extra = "  (%d..%g px, tallest line box %.1f px against a %.1f px viewport, %d pad " \
                        "line%s above the copy)" % (
                            min(detail["sizes"]), max(detail["sizes"]), detail["tallestLineBoxPx"],
                            detail["viewportH"], detail["paddingLines"], "" if detail["paddingLines"] == 1 else "s")
            elif name == "stream over the shipped scripts":
                cut = detail["bottomPinWouldCut"]
                extra = "  (%d scripts replayed at %d sizes and two pitches; %d of them were cut by the " \
                        "old bottom pin, worst %.1f px of a %.1f px line)" % (
                            len(detail["scripts"]), 3, detail["scriptsTheOldPinCut"],
                            cut[0], cut[3]) if cut else "  (%d scripts replayed)" % len(detail["scripts"])
            elif name == "fixed widgets":
                extra = "  (%d authored labels in the panel's fixed rows)" % detail["labels"]
            elif name == "legibility at the device":
                extra = "  (x%.3f, %.1f..%.1f device px)" % (
                    detail["scale"], detail["smallestPx"], detail["largestPx"])
            elif name == "the presenter's scroll policy":
                extra = "  (read out of ScrollToLastWholeLine)"
            print(f"[{'ok  ' if not problems else 'FAIL'}] {name}{extra}")
            for problem in problems:
                print(f"        - {problem}")
        print(f"panel gate: {len(rows)} checks, {len(failures)} failing")
        print(f"  face: {summary['face']['source']}, line pitch "
              f"{summary['pitches'][0]:.3f}..{summary['pitches'][-1]:.3f} em", file=sys.stderr)

    if failures:
        print("What only Unity can answer, and does not need to for this gate to bind: whether "
              "TextGenerator wraps exactly where this model says (the model uses the face's own advance "
              "widths, and one extra line only ever makes a fit check stricter), and how the face "
              "rasterizes at those device heights.", file=sys.stderr)
    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
