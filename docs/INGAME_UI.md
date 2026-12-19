# In-Game UI (status rail, scene ticket, dialogue caption)

Status: implemented on `arena/75a2d73b-post-school` (issue #48, round two: the exploration-state
interface). The character sheet and dossier keep their own history in
`docs/CHARACTER_SHEET_UI.md`; this document covers everything that sits on the classroom screen
*while the player is actually in the room*.

This gate-free document describes shipped source. Real Game View evidence comes from the CI
`visual-capture` job (see `docs/VISUAL_CAPTURE.md`); the offline proof at the bottom of this file
proves rect math and text fit only, never a rendered Unity frame.

## 1. What exists

| Surface | Source | When it is on screen |
| --- | --- | --- |
| **Status rail** (right edge) | `Assets/Scripts/UI/ClassroomHudView.cs` + `ClassroomHudRules.cs` | Only when the classroom itself owns the view: build confirmed, and no opening / dialogue / sheet / dossier / curtain is active (`ClassroomHudRules.IsOwed` mirrors `PrototypeSceneBootstrap.IsFrontEndBlocked`). |
| **Scene ticket** (lower-left) | `PrototypeSceneBootstrap.CreateInteractionPrompt` | Whenever there is a line to read; it hides itself with the line. Scene-owned screens clear it (`SetPrompt(string.Empty)`), so a stale "press E" can never sit under the dialogue column. |
| **Dialogue caption** (under the stream) | `DialoguePresenter` (`Dialogue Speaker` / `Dialogue Layer` / `Caption Rule`) | While the dialogue column is open, in the free band between the viewport bottom (0.315) and the choice rows (top 0.245). |
| **Vessel glyphs** | `Assets/Scripts/UI/AttributeSigil.cs` | One silhouette per core attribute on the rail, the allocation sheet's rows and the dossier's tabs — the same mark means the same attribute on every screen. |

The rail is a **table of contents, not a second character sheet**: each row is a real button
(`Open Dossier {attribute}`) that opens the growth dossier on that attribute
(`CharacterDossierView.OpenAttribute`). It shows values; it never edits them.

## 2. Design system, as used in-game

All colours are `VisualIdentity` tokens (no ad-hoc `new Color(` in any shipped UI file — enforced
by `tools/visual_identity_check.py`). Type uses the shared Noto Sans SC / Noto Serif SC faces at
`VisualIdentity.TypeRole` sizes (11–56); there is no synthetic bold anywhere
(`tools/font_provenance_check.py`).

- **Paper family**: rail plate `PaperShade` at 0.94 alpha over the 3D room, `Rule` hairlines,
  one `Oxblood` column edge (the same edge mark the main menu's column wears).
- **Ink family**: `Ink` for values and names, `MutedInk` for secondary lines, `DimInk` for the
  record-slot footer. Experience sentence uses `MutedInk` at 0.9.
- **Pencil accents**: one `VisualIdentity.Accent(CoreAttribute)` per attribute — the numeral, the
  notch ladder and the vessel fill all share it, so the row reads as one statement.
- **Ochre** carries state that is *owed*: unspent creation points, the experience fill, the
  scene-ticket overline. **Oxblood** carries structure (column edge), never interaction.
- **Hard edges only**: frames are `DesignWidgets.AddFrame` (near-square paper) or the new
  `DesignWidgets.AddPixelFrame` (wide, short controls — dialogue buttons) — a fixed number of
  canvas units on every side, so a 677×43 choice row does not get 34 px side bars. No gradients,
  no glows, no drop shadows, no rounded-corner-only styling.
- **Motion**: `DesignWidgets.AddMotion` (UiPanelMotion, unscaled time, 480 ms fade + 8 px drift)
  on the rail plate and the dialogue column. Nothing bounces.

### Type scale on the classroom screen

| Role | Size | Where |
| --- | --- | --- |
| Display | 36 | attribute numerals on the rail (serif) |
| Title | 24 | dialogue column title |
| Body-large | 20 | protagonist name (serif), scene-ticket lines, dialogue speaker caption, 继续 |
| Body | 16–18 | attribute names, level line, footer counters, dialogue choices |
| Caption | 11–12 | overlines (tracked via `SheetWidgets.SpaceOut`), experience sentence, record slot, dialogue layer label |

### Layout contract

- Reference resolution 1600×900, `CanvasScaler.ScreenMatchMode.Expand`, letterboxed by
  `UiSafeStage` in both scenes.
- Every rect is authored as normalised **edge pairs** (`SheetWidgets.Area(minX, minY, maxX,
  maxY)`) — never Unity width/height `Rect`s. `tools/ui_safe_layout_check.py` scans the rail, the
  sheet *and* the scene ticket for literals outside 0..1 and for any `new Rect(` regression.
- Rail plate: `Area(0.836, 0.340, 0.976, 0.915)` — right edge, clear of the ticket, hidden
  entirely while the dialogue column (0.515–0.975) would fight it for the same edge. That
  mutual exclusion is a rule (`IsOwed`), not an overlap workaround.
- Scene ticket: `Area(0.018, 0.030, 0.400, 0.170)` with a printed overline (`现场提示`) and an
  oxblood column edge; it grows to three lines before it starts wrapping.
- Dialogue caption band: rule at y 0.3115–0.3128, speaker `0.045–0.62`, layer `0.64–0.955`,
  all inside 0.248–0.310 — measured by `tools/dialogue_panel_check.py` (containment, no
  widget–viewport overlap, ≥20 px glyphs at 720p).

## 3. Narrative-layer caption (dialogue)

The caption answers *who* and *at which layer*, without touching the authored line:

- Speaker: `DisplaySpeaker(speaker)` verbatim from the script (plus the existing `q → Q`,
  `teacher_b → B` id mapping), or `旁白` when the node has no speaker, or `你的选择` on a choice
  node.
- Layer label + colour: `对白` / `叙述` / `主观回忆` / `主观想象` / `选择` / `属性检定` /
  `技能检定`, coloured with the matching `VisualIdentity` role token so the caption and the
  stream's role colour always agree.

Nothing here rewrites, reorders or reinterprets owner-authored text; it only labels the
presentation the script already declares (`DialoguePresentations`).

## 4. Business-logic boundary

Views read models; they never write them:

- `ClassroomHudRules` (pure, EditMode-tested) owns every string and mapping the rail prints:
  `IsOwed`, `UnspentLine`, `SkillAndInsightLine`, `SlotLine`, `NotchFilled`, `LevelFraction`.
- `CharacterBuild`, `SkillAllocationDraft`, `CharacterProgression`, `InsightLedger` and the
  resolvers are untouched by this round — the rail reads `RemainingPoints`,
  `UnspentSkillPoints`, `InsightFor`, `Level`/`Experience`, and `CharacterDossierRules` formats
  the level/experience lines so the rail and the dossier cannot drift apart.
- The dossier's row action goes through `OpenAttribute` → `Open()` → `CanOpenDossier()`, i.e.
  the same guard the C key uses.

## 5. Placeholder copy (pending author review)

New interface strings are interface copy, not narrative, and follow the repo's draft convention
(`【界面占位文案 · 待作者审定】`, see `MainMenuView`). Marked pending-author in the PR:

- Rail overline `在校状态`, section overline `五项属性`, footer `记录 {NN} · 界面占位稿`
- Scene-ticket overline `现场提示`
- Dialogue layer labels (`对白` / `叙述` / `主观想象` / …) and speaker fallbacks (`旁白`,
  `你的选择`)

Shipped narration/dialogue/character text is untouched.

## 6. Verification

**Verified in this workspace** (source-level, run locally):

- `python3 tools/ui_safe_layout_check.py` — edge-pair areas on sheet + rail + ticket, no
  width/height `Rect`, metas present.
- `python3 tools/visual_identity_check.py` — token colours only, no synthetic bold, three
  material families.
- `python3 tools/dialogue_panel_check.py` — caption band containment, stream replay, copy fit,
  ≥20 px glyphs.
- `python3 -m unittest discover -s tests/ci` — full offline suite (361 tests).
- EditMode: `ClassroomHudRulesTests`, `AttributeSigilTests`. PlayMode: `ClassroomHudTests`
  (real scene, real buttons, authored opening + imagination played to their genuine end, HUD
  readouts compared against the live build, row click opens the dossier on that attribute).
  These run in CI (no Unity in this sandbox).

**Offline layout proof** (not a Unity render):

```bash
npm i @napi-rs/canvas @expo-google-fonts/noto-sans-sc @expo-google-fonts/noto-serif-sc
node docs/images/ingame-ui-layout-proof.js docs/images
```

Renders the classroom state (ticket + rail) and the dialogue state at 1600×900 and 1280×720,
mirroring the shipped rects, and exits non-zero on any wrapped line or out-of-page edge:
`ingame-ui-proof-{classroom,dialogue}-{1600x900,1280x720}.png`.

**Not verified here** (requires Unity — CI is the source of truth): actual Game View pixels,
screenshot captures at the three capture resolutions, PlayMode/EditMode execution. See
`docs/UNITY_CI.md` for the jobs that produce them.

## 7. Known leftovers

- The protagonist placeholder name (`【占位】未命名的学生`, 13 full-width glyphs) wraps to two
  lines in the rail name slot at font 20; it fits (vertical overflow is on), but the real name
  should be shorter. Flagged for the author, not worked around.
- The rail and the dialogue column still occupy the same right edge by design; the exclusion is
  enforced by `IsOwed`, so any future screen that wants that edge must join
  `IsFrontEndBlocked` or the two will stack.
- The scene ticket's three-line growth (scene-end `经验 +N` notice) is verified offline; its
  in-game timing window (3.5 s, unscaled) is only observable at runtime.
