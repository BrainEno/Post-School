#!/usr/bin/env python3
"""Offline guard for the front-end / character-sheet rework.

The owner's Game view showed a sheet that looked like one oversized image: right-hand text cut off,
no visible buttons, giant tape bars and pencil orbits. Two source defects caused it, and neither a
PNG dimension check nor a "capture manifest complete" check can see them:

1. ``new Rect(minX, minY, maxX, maxY)`` was used where Unity expects ``(x, y, width, height)``.
   Every intended right edge became a width, so a 0.36..0.62 tape became a 0.36..0.98 bar and a
   0.71..0.76 rung ring became a 0.71..1.47 orbit.
2. Both canvases used ``ScaleWithScreenSize`` with ``matchWidthOrHeight = 0.5``, which shears a
   normalised 16:9 layout on a 2.05:1 Game view. ``ScreenMatchMode.Expand`` now overrides that match
   with one uniform logical scale, and ``UiSafeStage`` letterboxes the surplus.

This gate reads shipped source. It does not claim any screenshot was reviewed and it does not
substitute for a real Game View / Player capture.

Run: python3 tools/ui_safe_layout_check.py
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from csharp_text import code_without_comments  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
SHEET = ROOT / "Assets/Scripts/UI/CharacterSheetView.cs"
HUD = ROOT / "Assets/Scripts/UI/ClassroomHudView.cs"
WIDGETS = ROOT / "Assets/Scripts/UI/SheetWidgets.cs"
MENU_WIDGETS = ROOT / "Assets/Scripts/UI/Menu/MenuWidgets.cs"
MENU_VIEW = ROOT / "Assets/Scripts/UI/Menu/MainMenuView.cs"
FRONT_END = ROOT / "Assets/Scripts/UI/Menu/FrontEndShell.cs"
LAUNCH_REQUEST = ROOT / "Assets/Scripts/UI/Menu/GameLaunchRequest.cs"
PROTO_WIDGETS = ROOT / "Assets/Scripts/Prototype/PrototypeUiFactory.cs"
PROTO_BOOTSTRAP = ROOT / "Assets/Scripts/Prototype/PrototypeSceneBootstrap.cs"
SAFE_STAGE = ROOT / "Assets/Scripts/UI/Design/UiSafeStage.cs"
KEYBOARD_NAV = ROOT / "Assets/Scripts/UI/Design/MenuKeyboardNavigation.cs"

NEW_SOURCES = [
    ROOT / "Assets/Scripts/UI/Design/UiSafeStage.cs",
    ROOT / "Assets/Scripts/UI/Design/UiStageScrim.cs",
    ROOT / "Assets/Scripts/UI/Design/MenuKeyboardNavigation.cs",
    ROOT / "Assets/Tests/EditMode/UiSafeStageTests.cs",
    ROOT / "Assets/Scripts/UI/AttributeSigil.cs",
    ROOT / "Assets/Scripts/UI/ClassroomHudRules.cs",
    ROOT / "Assets/Scripts/UI/ClassroomHudView.cs",
]

NUMBER = re.compile(r"^-?\d+(?:\.\d+)?f?$")
AREA = re.compile(r"SheetWidgets\.Area\(([^()]*)\)")


def source(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def report(name: str, problems: list[str], detail: str) -> None:
    status = "FAIL" if problems else "ok  "
    print(f"[{status}] {name}  ({detail})")
    for problem in problems:
        print("        " + problem)


def anchors_for(width: float, height: float) -> tuple[float, float, float, float]:
    """Mirror of UiSafeStage.AnchorsFor, so the gate can reason about real resolutions."""
    if width <= 0 or height <= 0:
        return (0.0, 0.0, 1.0, 1.0)
    aspect = width / height
    design = 1600.0 / 900.0
    if aspect > design:
        half = (design / aspect) * 0.5
        return (0.5 - half, 0.0, 0.5 + half, 1.0)
    half = (aspect / design) * 0.5
    return (0.0, 0.5 - half, 1.0, 0.5 + half)


def literal_area_bounds(text: str) -> tuple[list[str], int]:
    problems: list[str] = []
    checked = 0
    for match in AREA.finditer(code_without_comments(text)):
        args = [part.strip() for part in match.group(1).split(",")]
        if len(args) != 4 or not all(NUMBER.match(arg) for arg in args):
            continue
        values = [float(arg.rstrip("f")) for arg in args]
        checked += 1
        label = f"SheetWidgets.Area({', '.join(args)})"
        for value in values:
            if value < 0.0 or value > 1.0:
                problems.append(f"{label}: normalised edge {value} leaves the 0..1 page")
        if values[0] >= values[2]:
            problems.append(f"{label}: minX {values[0]} is not left of maxX {values[2]}")
        if values[1] >= values[3]:
            problems.append(f"{label}: minY {values[1]} is not below maxY {values[3]}")
    return problems, checked


def main() -> int:
    all_problems: list[str] = []

    # 1. The Rect semantic bug must never come back.
    problems: list[str] = []
    sheet_code = code_without_comments(source(SHEET))
    hud_code = code_without_comments(source(HUD))
    for label, code in (("CharacterSheetView.cs", sheet_code), ("ClassroomHudView.cs", hud_code)):
        if "new Rect(" in code:
            problems.append(f"{label} still calls new Rect(); use SheetWidgets.Area(minX, minY, maxX, maxY)")
    if "public static Rect Area(float minX, float minY, float maxX, float maxY)" not in source(WIDGETS):
        problems.append("SheetWidgets.Area(minX, minY, maxX, maxY) is missing")
    area_count = len(AREA.findall(sheet_code)) + len(AREA.findall(hud_code))
    if area_count < 40:
        problems.append(f"only {area_count} SheetWidgets.Area calls; the sheet layout appears to have been replaced")
    report("sheet and status rail use edge-pair areas, never Unity width/height rects", problems,
           f"{area_count} area calls")
    all_problems += problems

    # 2. Every literal edge stays on the paper, with positive width and height. The status rail and
    # the scene ticket are built from the same Area contract as the sheet, so they are scanned too.
    problems, checked = literal_area_bounds(source(SHEET))
    rail_problems, rail_checked = literal_area_bounds(source(HUD))
    ticket_problems, ticket_checked = literal_area_bounds(source(PROTO_BOOTSTRAP))
    problems += rail_problems + ticket_problems
    checked += rail_checked + ticket_checked
    report("sheet, rail and scene-ticket areas stay inside the 0..1 page", problems,
           f"{checked} literal areas checked")
    all_problems += problems

    if "FontStyle.Bold" in sheet_code:
        problems = ["CharacterSheetView.cs requests a synthetic bold on the one-weight Noto face"]
    else:
        problems = []
    report("sheet numerals stay one-weight", problems, "no FontStyle.Bold")
    all_problems += problems

    # 3. Both canvases must keep a uniform logical scale; the stage owns the letterbox.
    problems = []
    for path in (MENU_WIDGETS, PROTO_WIDGETS):
        text = source(path)
        code = code_without_comments(text)
        if "scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;" not in code:
            problems.append(f"{path.relative_to(ROOT)} no longer sets ScreenMatchMode.Expand")
        if "new Vector2(1600f, 900f)" not in code and "VisualIdentity.ReferenceResolution" not in code:
            problems.append(f"{path.relative_to(ROOT)} no longer uses the shared 1600x900 reference resolution")
    report("both canvases use Expand at the shared reference resolution", problems, "2 canvases")
    all_problems += problems

    # 4. The 16:9 stage must be installed in both scenes.
    problems = []
    if "public static Vector4 AnchorsFor(float width, float height)" not in source(SAFE_STAGE):
        problems.append("UiSafeStage.AnchorsFor is missing")
    if "public static UiSafeStage Install(Canvas canvas, Color scrimColor)" not in source(SAFE_STAGE):
        problems.append("UiSafeStage.Install is missing")
    for path in (FRONT_END, PROTO_BOOTSTRAP):
        if "UiSafeStage.Install(" not in source(path):
            problems.append(f"{path.relative_to(ROOT)} does not install the safe stage")
    resolutions = [(1920, 1080), (1600, 900), (1280, 720), (2560, 1248), (3440, 1440), (1080, 1920)]
    for width, height in resolutions:
        a, b, c, d = anchors_for(width, height)
        if not (0.0 <= a < c <= 1.0 and 0.0 <= b < d <= 1.0):
            problems.append(f"stage leaves the canvas at {width}x{height}: {(a, b, c, d)}")
        if abs(((c - a) * width) / ((d - b) * height) - 16.0 / 9.0) > 0.0001:
            problems.append(f"stage is not 16:9 at {width}x{height}")
    report("16:9 safe stage is installed and stays on screen", problems,
           f"{len(resolutions)} resolutions")
    all_problems += problems

    # 5. The classroom can never be the first screen.
    problems = []
    bootstrap = source(PROTO_BOOTSTRAP)
    if "private void Awake()" not in bootstrap:
        problems.append("PrototypeSceneBootstrap has no Awake entry guard")
    if "GameLaunchRequest.HasPendingRequest" not in bootstrap:
        problems.append("the entry guard does not check for a real start/load request")
    if "SceneManager.LoadScene(FrontEndShell.BootSceneName)" not in bootstrap:
        problems.append("the entry guard does not hand control to the Boot scene")
    if "public static bool HasPendingRequest" not in source(LAUNCH_REQUEST):
        problems.append("GameLaunchRequest.HasPendingRequest is missing")
    report("direct Prototype Play redirects to the main menu", problems, "entry gate")
    all_problems += problems

    # 6. Three real primary actions plus two secondary ones, with keyboard ownership.
    problems = []
    menu = source(MENU_VIEW)
    for label in ("开始游戏", "加载游戏", "设置"):
        if f'"{label}"' not in menu:
            problems.append(f"MainMenuView is missing the primary label {label}")
    for name in ("New Game", "Records", "Settings", "Continue", "Quit"):
        if f'"{name}"' not in menu:
            problems.append(f"MainMenuView is missing the stable button object name {name}")
    if menu.count("MenuWidgets.Button(") != 5:
        problems.append(f"expected 5 real menu buttons, found {menu.count('MenuWidgets.Button(')}")
    if "MenuKeyboardNavigation" not in menu or "Navigation.Mode.None" not in menu:
        problems.append("main menu keyboard navigation is not wired")
    if "开始新游戏" in code_without_comments(menu):
        problems.append("the old five-item '开始新游戏' primary label is still present")
    report("main menu has three primary actions and real keyboard navigation", problems,
           "3 primary / 2 secondary")
    all_problems += problems

    # 7. New runtime/test scripts must be Unity-importable (tracked .meta with a GUID).
    problems = []
    for path in NEW_SOURCES:
        if not path.exists():
            problems.append(f"{path.relative_to(ROOT)} is missing")
            continue
        meta = Path(str(path) + ".meta")
        if not meta.exists() or "guid:" not in meta.read_text(encoding="utf-8"):
            problems.append(f"{path.relative_to(ROOT)} has no tracked .meta with a guid")
    if not KEYBOARD_NAV.exists():
        problems.append("MenuKeyboardNavigation.cs is missing")
    report("new UI scripts have Unity meta files", problems, f"{len(NEW_SOURCES)} scripts")
    all_problems += problems

    print(f"\nui safe layout gate: {'FAIL' if all_problems else 'PASS'}; {len(all_problems)} problem(s)")
    return 1 if all_problems else 0


if __name__ == "__main__":
    sys.exit(main())
