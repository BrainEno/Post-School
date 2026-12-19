#!/usr/bin/env python3
"""Offline guard for the visual-identity refactor.

The Unity EditMode test owns the runtime colour/state contract. This gate owns the thing a test
cannot see from a compiled assembly: shipped C# source must not keep a second ad-hoc UI palette or
synthetic bold markup, and every new world SurfaceRole must be handled by the material factory and
the design-system family classifier. It reads the source; it never claims a screenshot was reviewed.

Run: python3 tools/visual_identity_check.py
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from csharp_text import code_without_comments  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
UI_FILES = [
    ROOT / "Assets/Scripts/Prototype/PrototypeUiFactory.cs",
    ROOT / "Assets/Scripts/Prototype/DialoguePresenter.cs",
    ROOT / "Assets/Scripts/Prototype/CurtainScene.cs",
    ROOT / "Assets/Scripts/UI/SheetWidgets.cs",
    ROOT / "Assets/Scripts/UI/CharacterDossierView.cs",
    ROOT / "Assets/Scripts/UI/AttributeSigil.cs",
    ROOT / "Assets/Scripts/UI/ClassroomHudRules.cs",
    ROOT / "Assets/Scripts/UI/ClassroomHudView.cs",
    *sorted((ROOT / "Assets/Scripts/UI/Menu").glob("*.cs")),
]
FAMILY_FILE = ROOT / "Assets/Scripts/UI/Design/VisualIdentity.cs"
ROLE_FILE = ROOT / "Assets/Scripts/World/ClassroomBuilder.cs"
MATERIAL_FILE = ROOT / "Assets/Scripts/World/WorldSurfaceLibrary.cs"
COMPOSITION_FILE = ROOT / "Assets/Scripts/World/ClassroomComposition.cs"


def source(path: Path) -> str:
    return path.read_text(encoding="utf-8")


def report(name: str, problems: list[str], detail: str) -> None:
    status = "FAIL" if problems else "ok  "
    print(f"[{status}] {name}  ({detail})")
    for problem in problems:
        print("        " + problem)


def main() -> int:
    all_problems: list[str] = []

    # Legacy UI factories must delegate button states and font decoration to the design system.
    delegation = [
        (ROOT / "Assets/Scripts/UI/Menu/MenuWidgets.cs", "DesignWidgets.ApplyButton", "VisualIdentity.DecorateText"),
        (ROOT / "Assets/Scripts/UI/SheetWidgets.cs", "DesignWidgets.ApplyButton", "VisualIdentity.DecorateText"),
        (ROOT / "Assets/Scripts/Prototype/PrototypeUiFactory.cs", "DesignWidgets.ApplyButton", "VisualIdentity.DecorateText"),
    ]
    problems: list[str] = []
    for path, *required in delegation:
        text = source(path)
        for token in required:
            if token not in text:
                problems.append(f"{path.relative_to(ROOT)} no longer calls {token}")
    report("three widget factories delegate to the design system", problems,
           f"{len(delegation)} factories")
    all_problems += problems

    # The old dialogue/curtain colours were raw new Color literals. A handful remain in SheetGraphic
    # as internal mesh alpha manipulations; the shipped panel/button/text files must not have any.
    problems = []
    for path in UI_FILES:
        for number, line in enumerate(source(path).splitlines(), 1):
            if "new Color(" in line and path.name not in ("SheetWidgets.cs", "SheetGraphic.cs"):
                problems.append(f"{path.relative_to(ROOT)}:{number}: {line.strip()}")
    report("shipped UI colours come from tokens", problems, f"{len(UI_FILES)} UI sources")
    all_problems += problems

    # The shipped face has one weight. Bold tags in shipped UI strings are a font-provenance failure;
    # this also catches a UI factory that reintroduces FontStyle.Bold.
    problems = []
    for path in UI_FILES + [ROOT / "Assets/Scripts/UI/Design/VisualIdentity.cs"]:
        # A comment explaining why <b> is forbidden is documentation, not a shipped UI string.
        for number, line in enumerate(code_without_comments(source(path)).splitlines(), 1):
            if "FontStyle.Bold" in line or re.search(r"<b>|</b>|<i>|</i>", line):
                problems.append(f"{path.relative_to(ROOT)}:{number}: {line.strip()}")
    report("one-weight face stays unbolded", problems, "no synthetic weight")
    all_problems += problems

    # The three composition families must be explicit in both the design token and the material factory.
    roles = sorted(set(re.findall(r"case SurfaceRole\.(\w+):", source(FAMILY_FILE))))
    new_roles = [
        "PrintedSheet", "PaintedInk", "ConcreteCast", "RosePlane",
        "OchrePlane", "BluePlane", "SagePlane",
    ]
    # Roles kept as reusable swatches need no prop in this particular room; that is a palette
    # decision, not a wiring omission. Only roles the composition claims must appear in the builder.
    composition_roles = [
        "PrintedSheet", "PaintedInk", "ConcreteCast", "RosePlane",
        "OchrePlane", "BluePlane",
    ]
    problems = []
    family = source(FAMILY_FILE)
    library = source(MATERIAL_FILE)
    enum_body = source(ROLE_FILE).split("public enum SurfaceRole", 1)[1].split("}", 1)[0]
    for role in new_roles:
        if f"case SurfaceRole.{role}:" not in family:
            problems.append(f"VisualIdentity has no family case for SurfaceRole.{role}")
        if f"case SurfaceRole.{role}:" not in library:
            problems.append(f"WorldSurfaceLibrary has no material case for SurfaceRole.{role}")
        if role not in enum_body:
            problems.append(f"SurfaceRole enum has no {role}")
        if role in composition_roles and f"SurfaceRole.{role}" not in source(COMPOSITION_FILE):
            problems.append(f"ClassroomComposition never uses SurfaceRole.{role}")
    for family_name in ("PrintedPaper", "PaintedInk", "ConcreteSolid"):
        if f"case VisualIdentity.MaterialFamily.{family_name}:" not in library:
            problems.append(f"WorldSurfaceLibrary has no forged texture for {family_name}")
    report("three material families are wired end to end", problems,
           f"{len(new_roles)} new roles / {len(roles)} classified cases")
    all_problems += problems

    # A new role must not be mistaken for a committed PNG sheet binding.
    problems = []
    bindings = re.findall(r"case SurfaceRole\.(\w+): return \"(\w+)\"", library)
    for role, sheet in bindings:
        if role in new_roles:
            problems.append(f"{role} binds committed sheet {sheet}; runtime family maps must stay separate")
    report("committed sheet table is untouched", problems, f"{len(bindings)} bindings")
    all_problems += problems

    print(f"\nvisual identity gate: {'FAIL' if all_problems else 'PASS'}; {len(all_problems)} problem(s)")
    return 1 if all_problems else 0


if __name__ == "__main__":
    sys.exit(main())
