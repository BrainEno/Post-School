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
- **The game loads a runtime Resources asset, not FBX.** `tools/character_pipeline/export_runtime_figures.py`
  reads the committed binary FBX with `fbx_binary.py`, re-derives vertices/normals/UVs, four analytic
  bone weights per vertex and `CharacterSurface` submeshes, then writes
  `Assets/Resources/Character/Figures/{Protagonist,Q,N}.bytes` and stable `.meta` files. The source
  FBX SHA-256, geometry digest, payload length and CRC32 are stored in the header.
  `AuthoredFigureAsset.cs` validates those bytes and builds a `Mesh` in both Editor and Player builds;
  `SkinnedCharacterBuilder.Create` reuses the existing `renderer.sharedMaterials`, `bones`, `rootBone`
  and `CaptureBindPose` assembly path. A missing or corrupt asset throws with the export command.
  **There is no `#if UNITY_EDITOR` display branch and no silent procedural fallback for these three roles.**
- `AuthoredFaceInk.cs` is runtime-safe and shared by both loaders. Its per-role mark tables are
  transcribed from `BuildHeadFace` / `BuildTeacherFace`; each quad is placed at
  `max(front z across the footprint) + 0.4 mm` on one shared plane, with triangles
  `(n, n+2, n+1), (n, n+3, n+2)` — the exact pattern the EditMode discovery test looks for.
- `AuthoredFigureMesh.cs` remains editor-only, but its job is now **verification**, not display.
  `Assets/Editor/AuthoredFigureAssetVerifier.cs` uses Unity's own FBX importer to load
  `Assets/Art/Characters/<Role>/Models/<Role>.fbx`, clone the mesh, pair bindpose slots to imported
  bones by matrix and name, canonicalise submeshes, convert `(x, y, z) -> (-x, z, -y)` into authored
  skeleton space, append the shared ink, and compare vertex/submesh/bounds counts with the Resources
  asset. The `x` negation undoes the handedness reflection Unity applies to vertex positions only;
  without it the bag strap's `{Chest, Shoulder_R}` blend and the right wrist would sit on the wrong side.
- `tools/runtime_figure_check.py` re-derives every byte from the FBX in CI without Unity/bpy/numpy. It
  checks the digest, CRC, canonical bone names, normalised weights, index range, atlas UV regions,
  height, front-of-head winding and byte-for-byte reproducibility. `tests/ci/test_runtime_figure_assets.py`
  also proves the gate rejects tampered magic/CRC/digest/role codes and flipped winding.
- **Player builds**: `Resources.Load<TextAsset>` is available there, so the built game displays the same
  authored 3D meshes as the Editor. A Windows Player Build is still the final acceptance check: this
  offline gate cannot prove Unity's shader import, skinning or on-screen appearance.
- `FigureRole.TeacherB` is the imagined teacher, not a person in the room; she is the one role that
  intentionally stays procedural.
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
| `tests/ci` (342 tests after the later Q binding and shared-constant gate; 1 matplotlib-dependent test skips) | CI static | forge/atlas/shot/gait/dialogue math, runtime-figure asset failure paths, Q binding/IK verdict regressions and the dialogue panel gate reading shared settings constants |
| `runtime_figure_check.py` | CI static | FBX-derived `.bytes` assets: source hash, geometry digest, CRC, 26 bones, weights, UVs, height, winding, byte reproducibility |
| `q_binding_ik_check.py` | CI static | Q's normalised/mirrored/ordered 26-bone weights, FK rest-segment alignment, clip bone names, and the explicit `IK solver: 0 found` verdict |
| `texture_forge --audit`, `portrait_framing`, `fixed_shot`, `character_detail_budget`, `character_anatomy_check`, `detail_legibility`, `shell_legibility`, `dialogue_panel`, `font_provenance` | CI static | the art contracts around the figures |
| `concept_check.py --role` | local (add to CI with the sheet set) | 立绘 actually wears the role's garment hue |
| `model_check.py --role` | local, pre-push, requires Blender | FBX round-trip: skeleton, submeshes, UVs, weights, identity |
| EditMode suite (all of `SkinnedCharacterTests` + `AuthoredFigureMeshTests` + `AuthoredFigureAssetTests`) | CI, Windows runner | the runtime contract on the imported mesh and Resources asset: >500 verts, weight sums, 26 bones, forearm/knee deformation, face-mark clearance, cardigan hem band, Q/N distinctness, bag orientation, UV containment |
| `Post School > Characters > Verify Runtime Figure Assets` | local Unity Editor | compare Unity's FBX importer against the generated Resources asset, including source SHA-256 and face-ink counts |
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
7. **Runtime asset**: add a `ROLES` entry to `export_runtime_figures.py`, a `ResourcePath` case and
   expected role code/surface count to `AuthoredFigureAsset.cs`, and the mark table to
   `AuthoredFaceInk.MarksFor` (transcribed from the builder — one shared copy, not one per loader).
   Re-run `export_runtime_figures.py --write` and commit the new `.bytes` + `.meta`.
8. **Tests**: extend `AuthoredFigureMeshTests.AuthoredRoles`, `AuthoredFigureAssetTests.AuthoredRoles`
   and `tools/runtime_figure_check.py`'s role table; add any role-specific identity check to
   `model_check.py` (as N's cardigan hem has).
9. Run the local gates in §7, open a PR, let the EditMode job compile and run.

## 9. Known limits / follow-ups

- The old "9 of 18 concept view images pending" note was stale: all 18 concept PNGs are committed
  (PR #43); this line is kept only to explain older references to a missing set.
- Player-build loading is now implemented through generated Resources TextAssets (§5). A Windows
  Player Build in Unity 6000.3.29f1 is still required to prove shader import, skinning and appearance.
- `Materials/`, `Textures/`, `Prefabs/` are reserved and empty (`.gitkeep`); populate them when
  a workflow needs real assets there.
- In-game screenshot evidence outstanding (owner-side, §7).
