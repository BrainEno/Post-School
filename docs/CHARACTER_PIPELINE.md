# Character art pipeline

How Post School's three characters are designed, modelled, imported and replaced — and how the
fourth one gets made. This is the living document the task's "production spec" maps to; when a
step here disagrees with a script, the script is the immediate truth and this file must be
updated in the same change.

Unity is pinned at **6000.3.29f1**. Nothing in this pipeline upgrades it.

---

## 1. The shape of the pipeline

```
design dossier  →  立绘 / view sheets  →  Blender model (.blend + .fbx)  →  Unity load  →  evidence
 (Concept/)         (Concept/*.png)        (Blender/, Models/)            (editor)      (renders, PR CI)
```

Everything is re-runnable. The Blender side never copies a number out of C#: it **parses**
`HumanoidRig.cs` (`tools/character_pipeline/rig_source.py`) and the `CharacterUvAtlas` region
table (`build_lib.UV_REGIONS`, ported once next to the C# it mirrors), so a rig or atlas change
shows up as a build failure instead of a silent drift.

| Step | Tool | Output |
|---|---|---|
| Dossier | hand-written per role | `Assets/Art/Characters/<Role>/Concept/design_dossier.md` |
| 立绘 + views | image generation, prompted from the dossier; QA by `concept_check.py` | `Concept/lihui_front.png`, `Concept/view_*.png` |
| Model | `build_protagonist.py` / `build_q.py` / `build_n.py` (bpy, headless) | `Blender/<Role>.blend`, `Models/<Role>.fbx` |
| Offline verify | `model_check.py --role <Role>` | pass/fail on skeleton, submeshes, UVs, weights, identity |
| Proof renders | `render_sheet.py --role <Role>` | `docs/images/character_rebuild/<role>_<view>.png` |
| Unity | `AuthoredFigureMesh` (editor) inside `SkinnedCharacterBuilder.Create` | runtime figure |
| CI | static gates + EditMode job | PR checks |

The environment for every bpy command:

```bash
LD_LIBRARY_PATH=$HOME/.local/stublibs:$HOME/.local/lib/python3.11/site-packages/bpy/5.0/python/lib/python3.11/site-packages/MaterialX \
  python3 tools/character_pipeline/build_protagonist.py
```

(apt is unavailable in the sandbox; `bpy` comes from pip and its missing system libraries are
satisfied by the stub `.so` files in `~/.local/stublibs`.)

---

## 2. Directory layout

```
Assets/Art/Characters/
  <Protagonist|Q|N>/
    Concept/    design_dossier.md, lihui_front.png, view_{side,back,three_quarter,head_closeup,detail}.png
    Blender/    <Role>.blend          — editable source, committed
    Models/     <Role>.fbx            — the imported deliverable, committed with .meta
    Materials/  reserved (materials are runtime objects today; see §5)
    Textures/   reserved (sheets live in Resources/Art; see §5)
    Prefabs/    reserved (figures are built by code; see §6)
```

Every file ships with a hand-generated `.meta` (`tools/character_pipeline/ensure_meta.py`), so
GUIDs are stable from the first commit and `check_unity_project.py` passes before Unity has ever
opened the project. `*.blend1` (Blender's backup) is git-ignored.

---

## 3. Rig and dimensions

- **One skeleton, four presets.** 26 bones, names and parents frozen in `HumanoidBones`; rest
  positions come from `HumanoidProportions.<Preset>()` — Protagonist 1.72 m, Classmate 1.615 m,
  TeacherN 1.65 m, TeacherB 1.64 m. `rig_source.py` parses all of it; the build places bones at
  those exact rest positions (Blender space: `unity (x, y, z) → (x, -z, y)`).
  **Bone names cross into the FBX as the const values, not the identifiers**: `HumanoidBones.All`
  lists `UpperArmLeft` but the skeleton builds `UpperArm_L`, so `rig_source.runtime_name` renames
  every armature bone and vertex group at emission, and `model_check.py` fails any export that
  still carries an identifier name — an identifier-named FBX binds no side-suffixed weight at
  runtime (the loader's remap throws instead of deforming wrong).
- **Meshes are authored in Unity figure space** (+Y up, +Z forward, feet at y = 0, character's
  right at +X) and converted once at emission. `model_check.py` re-imports the FBX and asserts
  every bone head within 5 mm of the parsed rest, feet on the ground, and height inside
  `[height − 0.02, height + 0.09]` (the allowance is styled hair; nothing else may stand taller
  than the crown).
- **Weights are analytic**, assigned like `SkinnedMeshBuilder` does: one weight for hard shapes,
  two-weight blends across elbows/knees/waist, at most four influences, summing to 1. Vertex
  groups are named exactly like skeleton bones; the build refuses any weight that names a bone
  outside `HumanoidBones.All`.
- **The face is sculpted, the ink is drawn.** Brow ridge, eye sockets, nose with a real profile,
  lips and chin are one continuous skin surface; eyes/brows/mouth are flat quads appended by the
  loader against the imported skin triangles (§5). The EditMode guard
  `EveryDrawnFaceMarkSitsInFrontOfTheSkinItIsDrawnOn` is the contract.

## 4. Surfaces, UVs and materials

- Submeshes follow `CharacterSurface` order — Skin, Hair, Coat, Shirt, Bag (Bag only on the
  protagonist; Q and N carry nothing, by the script). Slot order is what
  `CharacterSkin.ToMaterials(subMeshCount)` maps by index.
- Every vertex's UV lands inside the `CharacterUvAtlas` sample rectangle of **one region of its
  own surface** — the same table the forged sheets are laid out for. `model_check.py` and the
  EditMode test `EverySubmeshSamplesOnlyItsOwnSurfaceRegions` both enforce it.
- Runtime materials are unchanged: `WorldSurfaceLibrary.CreateCharacterSkin(role)` mints the
  palette tint (`CharacterSkinPalette` hexes) and binds the grey weave sheet
  (`char_skin`/`char_hair`/`char_coat`/`char_marks`; Bag reads `char_coat`). **Palette owns hue,
  sheet owns value** — offline proof renders reproduce the same multiplication, which is why the
  cast's value keys (P 118 < Q 142 < N 165 in the render statistics) survive outside Unity.
- There is no accent-bound submesh: the atlas has no Accent regions on purpose
  (`CharacterSkin` documents this), so the protagonist's sleeve band is Coat-surface geometry in
  the Cuffs cell.

## 5. Import settings and the loader

- FBX: Blender's standard Unity recipe (`axis_forward=-Z`, `axis_up=Y`, `add_leaf_bones=False`,
  no baked animation), one armature + one skinned mesh. Unity's importer needs no special
  overrides; the `.meta` files are default ModelImporter and Unity fills the details on first
  import (GUIDs already fixed).
- `AuthoredFigureMesh.cs` (editor-only) runs inside `SkinnedCharacterBuilder.Create`:
  1. loads `Assets/Art/Characters/<Role>/Models/<Role>.fbx` (throws with the build command if the
     file is missing — a broken export fails loudly, never silently falls back in the editor);
  2. clones the mesh (tests may `DestroyImmediate` without eating the asset);
  3. re-indexes `boneWeights` onto the runtime skeleton. Each bindpose slot is paired with the
     imported bone whose bind matrix equals it (`PairBindposesToBones`), and only that bone's
     **name** is trusted — array position is not: an FBX import does not always honour the
     documented `bones[i] <-> bindposes[i]` order, and the observed failure bound the right
     wrist to `Hand_L` while every name looked valid. Unpaired slots that carry weight throw.
     The importer's bind poses are then discarded, `skeleton.BindPoses()` is written instead;
  4. canonicalises submesh order by the imported material's name onto `CharacterSurface`
     (Skin, Hair, Coat, Shirt, Bag) — Unity may expose the FBX materials in any order, and a
     scrambled order shows the shirt's UVs under the coat's region;
  5. converts the mesh into the authored skeleton's space: `(x, y, z) -> (-x, z, -y)`.
     The `(z, -y)` half is the z-up to y-up axis conversion. The `x` negation undoes a
     handedness reflection Unity's FBX import applies to vertex positions only — proven by the
     bag strap, which sits at file `x=+0.042` with a `{Chest, Shoulder_R}` blend and arrives in
     the imported mesh at `x=-0.042` with y/z untouched. Bones and bindposes are not reflected,
     so without the flip the mirrored geometry is skinned against unmirrored bind poses (right
     wrist on `Hand_L`, elbow bend moving nothing, animation stretching limbs across the body).
     The weights themselves are correct and are never rewritten here;
  6. appends the drawn face ink: per-role mark tables transcribed from `BuildHeadFace` /
     `BuildTeacherFace`, each quad placed at `max(front z across the footprint) + 0.4 mm` on one
     shared plane, triangles `(n, n+2, n+1), (n, n+3, n+2)` — the exact pattern the EditMode
     discovery test looks for;
  7. recalculates bounds and hands the mesh to the existing assembly path unchanged
     (`renderer.sharedMaterials`, `bones`, `rootBone`, `CaptureBindPose` all as before).
- **Player builds**: `#if UNITY_EDITOR` means a built game keeps the procedural body and logs
  one warning. Asset-database loading does not exist there; shipping authored meshes in builds is
  a documented follow-up (Resources/Addressables path), not a silent behaviour change.
- `figure.Weights` is always derived from the mesh that is actually displayed, so
  `Weights.Length == vertexCount` holds for both paths.

## 6. What "prefab replacement" means here

This project has no character prefab assets: figures are constructed by
`SkinnedCharacterBuilder.Create` at bootstrap time (root name `Skinned <name>`, Q at
(−2.9, 0, 1.1), N on the entry path, imagined B as the ghost). Replacement therefore happens at
the one seam that exists — the mesh — and nothing else moves:

- object names, hierarchy, `FigureRole`, bootstrap positions/yaws: untouched;
- Animator/`HumanoidAnimator`, clips, `HumanoidFaceDriver`, dialogue `Resources.Load` paths,
  interaction triggers: untouched, and every existing EditMode suite still runs against them;
- materials still come from `CreateCharacterSkin`, so palette and sheets keep working.

The `Prefabs/` folder exists for a future owner-driven prefab workflow; nothing loads it today.

## 7. Verification gates

| Gate | Where | What it proves |
|---|---|---|
| `check_unity_project.py --check` | CI static | metas, GUIDs, no CR, editor pin |
| `tests/ci` (320 tests) | CI static | forge/atlas/shot/gait/dialogue math |
| `texture_forge --audit`, `portrait_framing`, `fixed_shot`, `character_detail_budget`, `character_anatomy_check`, `detail_legibility`, `shell_legibility`, `dialogue_panel`, `font_provenance` | CI static | the art contracts around the figures |
| `concept_check.py --role` | local (add to CI with the sheet set) | 立绘 actually wears the role's garment hue |
| `model_check.py --role` | local, pre-push | FBX round-trip: skeleton, submeshes, UVs, weights, identity |
| EditMode suite (all of `SkinnedCharacterTests` + `AuthoredFigureMeshTests`) | CI, Windows runner | the runtime contract on the imported mesh: >500 verts, weight sums, 26 bones, forearm/knee deformation, face-mark clearance, cardigan hem band, Q/N distinctness, bag orientation, UV containment |
| `render_sheet.py` + `docs/images/character_rebuild/` | local | visual evidence per view |

In-game screenshot acceptance (front / 45° / side / game camera / group) is the owner-side step:
open the project in the pinned Editor, enter Play Mode, capture the five views per character,
and attach them to the PR. The offline renders are **not** a substitute; they are the early
warning system.

## 8. Adding a fourth character

1. **Preset**: add a `HumanoidProportions.<Name>()` table and a `FigureRole` entry (the runtime
   fails loudly for a role without a palette — `CharacterSkinPalette.ForRole`).
2. **Palette**: one line per colour in `CharacterSkinPalette`; no bag colour means no bag slot.
3. **Dossier**: copy a sibling `design_dossier.md`, restate the narrative function, then the
   verbatim tables (proportions parsed from the C#, marks transcribed from the builder).
4. **立绘 + views**: generate from the dossier, run `concept_check.py --role` (extend its hue
   family table), commit with metas.
5. **Build script**: copy `build_q.py`; set `ROLE`, `HEAD`/`BODY` style dataclasses, the
   garment/hair functions. Reuse `common.py` parts; add regions only if the atlas gains them.
6. **Verify**: `build_<role>.py` → `model_check.py --role` → `render_sheet.py --role` →
   fix, repeat. The script asserts surfaces, triangle budget and weight sums before export.
7. **Loader**: add the path to `AuthoredFigureMesh.AssetPath` and the mark table to `MarksFor`
   (transcribed from the builder — one copy per writer, each judged by its own surface).
8. **Tests**: extend `AuthoredFigureMeshTests.AuthoredRoles`; add any role-specific identity
   check to `model_check.py` (as N's cardigan hem has).
9. Run the local gates in §7, open a PR, let the EditMode job compile and run.

## 9. Known limits / follow-ups

- 9 of 18 concept view images (Q ×4, N ×5) are pending the image quota of the session that
  generated the rest; the set completes on the next pass.
- Player-build loading of authored meshes (Resources/Addressables) — documented in §5, not built.
- `Materials/`, `Textures/`, `Prefabs/` are reserved and empty (`.gitkeep`); populate them when
  a workflow needs real assets there.
- In-game screenshot evidence outstanding (owner-side, §7).
