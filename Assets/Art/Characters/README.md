# Character art

Each of the three characters has a folder tree under `Assets/Art/Characters/<Role>/`
(`Concept`, `Blender`, `Models`, `Materials`, `Textures`, `Prefabs`) and is produced by the
pipeline in `tools/character_pipeline/` — see **`docs/CHARACTER_PIPELINE.md`** for the process,
dimensions, rig, materials, import settings and the future-character workflow, and
`docs/ASSET_PROVENANCE.md` for clearance status.

## What is in use

Figures are still **built at runtime** by `Assets/Scripts/Character/`:

- `HumanoidRig.cs` — the frozen 26-bone skeleton and the four proportion presets. The build
  scripts parse this file; never hand-copy numbers out of it.
- `SkinnedFigureFactory.cs` / `SkinnedMeshBuilder.cs` — assembly, face ink for the procedural
  path, and the seam where the authored mesh is swapped in.
- `AuthoredFigureMesh.cs` (editor-only) — loads `Models/<Role>.fbx`, rebinds weights by bone
  name onto the runtime skeleton, and draws the face marks against the imported skin triangles.
  Player builds keep the procedural body with one warning.
- `HumanoidPose.cs` / `HumanoidClip.cs` / `HumanoidAnimator.cs` — hand-authored keyframes, no
  imported animation. `HumanoidFaceDriver.cs` drives Jaw/Eye/Lid from dialogue.
- `WorldSurfaceLibrary.CreateCharacterSkin` — materials: `CharacterSkinPalette` hue ×
  `Resources/Art/char_*` grey weave, one per `CharacterSurface` slot.

Per character today:

| Role | Dossier | 立绘 + views | Model | Submeshes | Notes |
|---|---|---|---|---|---|
| Protagonist | `Concept/design_dossier.md` | `Concept/*.png` | `Models/Protagonist.fbx` (5 slots) | Skin/Hair/Coat/Shirt/Bag | sculpted gaunt face, spike hair, coat skirt, messenger bag |
| Q | same layout | same layout | `Models/Q.fbx` (4 slots) | Skin/Hair/Coat/Shirt | round face + double chin, buzz cut, half-zip jacket, carries nothing |
| N | same layout | same layout | `Models/N.fbx` (4 slots) | Skin/Hair/Coat/Shirt | narrow shoulders, cardigan hem (EditMode-pinned), cropped bob, carries nothing |

Proof renders of the six acceptance views per character live in
`docs/images/character_rebuild/` (Cycles offline — **not** Unity renders).

## What is legacy

`ProceduralStudentModelFactory.cs` is a primitive-composed placeholder factory kept only for the
visual-calibration scene. Nothing in gameplay calls it.

The procedural skinned path (`BuildBody`) is no longer dead code: it is the **fallback** for
player builds and for any role without an authored FBX. Keep it working — the EditMode suites
run against whichever mesh `Create` produces.

## Status

Original designs. The dossiers, models and concept sheets are pending owner review; nothing here
is production-cleared yet (see the provenance ledger). No reference image, mesh, texture or name
from Where Is School is present in this project — only the written design principles were
consulted.
