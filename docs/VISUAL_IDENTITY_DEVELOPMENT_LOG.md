# Post-School 视觉身份与可玩垂直切片：持续开发记录

> 本文件是跨阶段上下文，不替代最终 PR/报告。每完成一个阶段或一次重要验证，立即更新「当前状态」「已完成」「未完成」「技术决策」「验证结果」「下一阶段」。

最后更新：2026-12-14（UTC）
分支：`arena/e43559bc-post-school`（active）
基线：`main` / `origin/main` = `25c3c2e`；本轮从该提交开始。
Unity：`6000.3.29f1` / URP，固定不升级。

## 当前状态

阶段一审计与阶段二～五的主要代码实施已完成；已创建中文 PR #52。首轮 EditMode 单测、第二轮 `-executeMethod` FQN、第三轮 Player 内 URP/Lit shader 被剥离、第四轮想象场景前置对白未推进、第五轮 manifest BOM 的问题已依次修复；第六轮 CI `49759530901` 五作业全绿，`visual-capture` 产出三分辨率 51 张真实 Player PNG、59 个 artifact 文件 / 10,446,860 bytes，并通过 `visual_capture_check.py`：`visual capture gate: PASS; 51 real Player PNG frames at 1920x1080, 1600x900, 1280x720. Human visual review is still required.`。已写阶段一中文审计报告、持续开发记录、统一 Design System、前端/档案/对话/暂停视觉增量、教室三材质家族与灯光、垂直切片 PlayMode 测试、真实 Player 捕获驱动与 CI 作业。**自动产物门已通过，但业主仍未目视审阅 PNG；不能把 CI PASS 当作美术验收或发行清权。**

## 已完成

- [x] 读完全部 9 份必读文档。
- [x] 检查当前 `main`、最近 20 次提交、开放 Issue #3/#10/#48/#49/#50、PR #51、已合并 UI PR 列表、Where Is School PR #196/#200 正文与变更文件名。
- [x] 盘点 `Assets/Scenes`、`Assets/Scripts`、`Assets/Art`、`Assets/Resources`、`Assets/Tests` 及 UI 工厂、调色板、字体、相机、材质、测试位置。
- [x] 形成 `docs/VISUAL_IDENTITY_AUDIT.md`：含问题、代码位置、复用方案、优先级、预计范围和验证边界。
- [x] 阶段二：`Assets/Scripts/UI/Design/` 新增 `VisualIdentity`、`DesignWidgets`、`DesignButtonState`、`UiPanelMotion`；`CharacterSheetPalette` / `MenuPalette` 改为委托别名；`MenuWidgets` / `SheetWidgets` / `PrototypeUiFactory` 共用令牌、字体装饰和按钮状态。
- [x] 阶段二：主菜单、设置、暂停、记录位、加载页、角色档案、成长档案、对白、幕布、HUD 提示增量接入统一硬边框、拼贴纸条、焦点态、入场动效与共享颜色；保留所有原公共 API、按钮名和 PlayMode 查找路径。
- [x] 阶段三：`SurfaceRole` 新增 7 个运行时材质角色；`WorldSurfaceLibrary` 按三家族生成 128² 确定性值图，保持已提交 PNG sheet 绑定表不变；`ClassroomComposition` 在现有 24 座教室上叠加硬边色块、印刷纸、混凝土基准线和墨线；`CinematicLightingRig` 统一主光、窗光、黑板焦点、人物轮廓与环境雾。
- [x] 阶段三：新增 `tools/visual_identity_check.py` 与 3 个 CI 回归，防止 UI 工厂退回硬编码颜色/合成粗体，或新材质角色漏接工厂/分类；注册到 `static-checks`。
- [x] 阶段四/五：新增 `Assets/Tests/PlayMode/VerticalSliceFlowTests.cs`，一条真实链路覆盖 Boot→记录位→档案确认→Q 序章→想象场景→保存→读取，另有同一作者检定在 Imagination 1 / 5 两种配置下进入不同分支；`Assets/Tests/EditMode/VisualIdentityDesignSystemTests.cs` 覆盖调色板别名、五属性色、单字重、按钮状态、三材质家族和运行时值图。
- [x] 阶段六：新增 `VisualCaptureDriver`、`VisualCaptureBuilder`、`tools/visual_capture_check.py` 与 4 个回归；`.github/workflows/unity-ci.yml` 新增 `visual-capture` 作业，构建 Windows Player 并在 1920×1080 / 1600×900 / 1280×720 捕获 11 个关键阶段 + 6 张连续开场帧；上传 PNG、清单、Player log 与构建日志。
- [x] 文档：`docs/VISUAL_CAPTURE.md`、审计报告、本记录、`docs/ASSET_PROVENANCE.md` 新增来源与未清权状态；`.gitignore` 排除 `/VisualCaptures/`。

## 未完成

- [x] 推送修复并取得第六轮 `static-checks` / EditMode / PlayMode / fixed-shot / `visual-capture` 全绿；`visual-capture` 已产出三分辨率 51 张真实 PNG 并通过 `visual_capture_check.py`。
- [ ] 业主在上传的真实 Player PNG 上目视验收主菜单、档案、教室、Q 对白、检定、暂停；确认或退回视觉方向。
- [ ] 若后续 CI 因环境或代码变化失败，按日志修复并重新推送；不得把离线门、构建日志或几何门说成真实画面通过。
- [x] 自托管 runner 已证明能构建 Windows Player、以 RTX 5080 / D3D12 启动并写出真实 PNG；此前四轮失败均为代码/配置问题，不是无交互桌面/GPU。
- [ ] IK 仍按既有审计保持「未实现」；只有在真实脚掌/接触失败证据出现时才评估 Animation Rigging。
- [ ] 最终中文报告与 PR 合并由业主决定；本轮不自行合并。

## 技术决策（已定）

1. 保留 `PostSchool_Boot` 第一、`PostSchool_Prototype` 第二及场景名称；不破坏既有 PlayMode 查找。
2. 不重建已有前端、属性、对话、存档、角色系统；采用增量委托/别名统一视觉参数，保护既有公共 API 和测试 GameObject 名称。
3. `VisualIdentity` 为集中设计令牌；`ClassroomArtPalette` 继续保留 `Hex("RRGGBB")` 常量供 `texture_forge.py --audit` 解析，避免破坏程序化纸面契约。
4. 教室材质用现有 URP/Lit 与运行时确定性程序纹理，不引入外部资产、不升级 Unity、不替换管线；`tools/texture_forge.py` 的 committed sheet 表未改动。
5. 作者正式对白/叙述不改；新增界面占位文案明确标注；捕获驱动只驱动真实按钮和对白，不写假剧情 flag。
6. 真实画面必须来自 Unity Game View 或运行中的 Player；本轮选择 Windows Standalone Player + `ScreenCapture`，三分辨率、来源清单、连续帧和日志齐全。离线几何门、Scene View、概念图、Figma 均不计入。
7. 存档不含对白节点/历史/位置/UI 设置；垂直切片读档验收只覆盖角色与故事状态恢复，不能虚报「恢复到同一句对白」。
8. 单字重 Noto Sans SC 不能用 `<b>`；视觉层级由字号、字距、留白、颜色、硬边规则承担。
9. PR 中文、commit 英文 conventional，目标 `main`，不直接推 main，不自行合并。

## CI 结果（本轮）

- PR #52：`https://github.com/BrainEno/Post-School/pull/52`，head 随本分支每次修复提交更新（以 `git rev-parse --short HEAD` / `gh pr view 52` 为准）。
- 首轮 run `49742462058`：`static-checks` PASS（58s，含新增 `visual_identity_check.py`）；EditMode 编译成功但 1 个测试失败：`VisualIdentityDesignSystemTests.TypeRoles_AreFiniteAndNeverRequestSyntheticBold -- Overline is not stable Expected: 12 But was: 11`。原因是 `NormalizeFontSize(12)` 先按 ±1 容差命中 `Micro=11`，把 12 px overline 误归一到 11 px。已改为「精确令牌优先，容差其次」，本地离线门复跑 PASS。PlayMode / fixed-shot / visual-capture 因依赖 EditMode 未执行，不能记为通过。
- 第二轮 run `49743461595`（head `f5fd9ff`）：`static-checks` PASS（52s）、EditMode PASS（1m30s）、PlayMode PASS（1m58s）、Fixed-shot verification PASS（19s）；`visual-capture` 在「Build the Windows Player used for real captures」失败（1m29s），Capture/Verify 步骤未执行。完整 job log 显示 Unity 已成功导入并编译，随后报 `executeMethod class 'VisualCaptureBuilder' could not be found. Argument was -executeMethod PostSchool.Tools.VisualCaptureBuilder.Build`，退出码 1。原因：`VisualCaptureBuilder` 的实际命名空间是 `PostSchool.Tools.VisualCapture`，workflow 与本地文档漏写了 `.VisualCapture` 一段。已改为 `PostSchool.Tools.VisualCapture.VisualCaptureBuilder.Build` 并同步文档。
- 第三轮 run `49745819095`（head `e51cd68`）：`static-checks` PASS（1m6s）、EditMode PASS（1m47s）、PlayMode PASS（2m0s）、Fixed-shot verification PASS（19s）；`visual-capture` 的「Build the Windows Player used for real captures」PASS（1m46s），但「Capture real Player frames at three resolutions」FAIL（38s），Verify 步骤 skipped。完整 job log 显示 Player 以 RTX 5080 / D3D12 正常启动，随后 `WorldSurfaceLibrary..ctor` 抛 `InvalidOperationException: Neither URP/Lit nor the built-in Standard shader is available in this project.`，`PrototypeSceneBootstrap.Start` 因此中断；驱动最终报 `Visual capture 1920x1080: Timed out waiting for 'character_sheet'.`，Player 退出码 1。这不是无交互桌面/GPU 失败，而是 Unity 6000.3.29f1 Player 把 URP/Lit 剥离后名称查找返回 null；`m_AlwaysIncludedShaders` 条目未能阻止。修复：新增 `Assets/Resources/Shaders/RuntimeLit.mat` 作为序列化 URP/Lit 引用，`WorldSurfaceLibrary` 改为 `Resources.Load<Material>(...).shader` 优先、`Shader.Find` 仅作 fallback；移除 `GraphicsSettings.asset` 内联注释，保留 Always Included 条目为次级保险；新增 `tests/ci/test_runtime_shader_reference.py` 3 个回归。artifact `visual-captures` 仍只有 7 个日志/清单文件，无 PNG。
- 第四轮 run `49751717476`（head `3c6bdd9`）：`static-checks` PASS（52s）、EditMode PASS（1m33s）、PlayMode PASS（1m58s）、Fixed-shot verification PASS（18s）；`visual-capture` 的 Build PASS（1m49s），Capture 步骤 FAIL（34s），Verify skipped。序列化 URP/Lit 引用生效：Player 正常初始化、不再抛 shader 异常，真实 `ScreenCapture` 写出 13 张 1920×1080 PNG（主菜单、设置、记录位、角色档案、分配后档案、6 张连续开场帧、Q 对白、Q 选项），artifact `visual-captures` 共 17 个文件 / 2,494,798 bytes。剩余失败是捕获驱动逻辑：Q 序章 hand-off 后想象脚本从 `n_q_1` 开始，先有 9 句 line 才到第一个 choice；驱动只用 `CaptureWhen(() => presenter.IsAwaitingChoice, "imagination_choice", ...)` 等待，没有调用真实 `AdvanceOrClose()`，于是日志报 `Timed out waiting for 'imagination_choice'.` 与 `The imagination choice node has no attribute-checked answer.`。已新增 `AdvanceToChoice()` 按真实推进按钮走完前置对白再截图，并新增 `tests/ci/test_visual_capture_driver.py` 2 个回归。
- 第五轮 run `49755924827`（head `82c32ce`）：`static-checks` PASS（56s）、EditMode PASS（2m1s）、PlayMode PASS（2m19s）、Fixed-shot verification PASS（23s）；`visual-capture` 的 Build PASS（2m5s）、Capture **PASS**（40s，三次 Player 均退出码 0），但 Verify **FAIL**（1s）。三分辨率 17 个阶段共 51 张 PNG、3 份 `capture_manifest_*.json`、3 份 Player log、构建记录与构建日志共 59 个文件 / 10,439,805 bytes 已上传：[artifact 16980305148](https://github.com/BrainEno/Post-School/actions/runs/49755924827/artifacts/16980305148)。失败原因不是画面缺失：`FAIL 1920x1080 / 1600x900 / 1280x720: capture manifest is unreadable: Unexpected UTF-8 BOM (decode using utf-8-sig)`。`VisualCaptureDriver.WriteManifest()` 用 `Encoding.UTF8` 在 Windows 写出带 BOM 的 JSON，而 `tools/visual_capture_check.py` 以严格 `utf-8` 读取。修复：驱动改 `new System.Text.UTF8Encoding(false)`，产物门改 `utf-8-sig` 兼容 BOM，新增 2 个回归（`tests/ci/test_visual_capture_check.py` 的 BOM manifest 通过、`tests/ci/test_visual_capture_driver.py` 的无 BOM 写入）。
- 第六轮 run `49759530901`（head `9644f60`）：**五作业全绿**。`static-checks` PASS（57s）、EditMode PASS（1m47s）、PlayMode PASS（2m12s）、Fixed-shot verification PASS（19s）、`visual-capture` PASS（3m30s；Build / Capture / Verify / Upload 四步全绿）。Verify 输出 `visual capture gate: PASS; 51 real Player PNG frames at 1920x1080, 1600x900, 1280x720. Human visual review is still required.`；artifact `visual-captures` 共 59 个文件 / 10,446,860 bytes，ID `16980718338`：[下载](https://github.com/BrainEno/Post-School/actions/runs/49759530901/artifacts/16980718338)。本机沙箱多次尝试下载该 artifact 仍 EOF，未在本地目视检查 PNG。**CI PASS 只证明来源/尺寸/清单/阶段完整性，不证明美观、遮挡、缺字或最终构图；业主目视验收与 PR 合并仍由业主决定。**

## 验证结果（本轮离线）

- `git diff --cached --check`：PASS（先修掉两份新文档的行尾空格）。
- `tools/check_unity_project.py --check`：PASS，`650 tracked files / 482 under Assets/`（含新 `.mat`、目录/材质 `.meta` 与回归）。
- tree-sitter C# 语法：`parsed 123 C# files; syntax failures 0`。
- `python3 -m unittest discover -s tests/ci -p 'test_*.py' -q`：`Ran 356 tests ... OK (skipped=1)`（含新增 3 个 visual-identity、5 个 visual-capture、3 个 runtime-shader-reference 与 3 个 visual-capture-driver 回归）。
- `tools/visual_identity_check.py`：PASS，5 项 0 problem。
- `tools/dialogue_panel_check.py`：`panel gate: 6 checks, 0 failing`。
- `tools/font_provenance_check.py`：`font gate: 7 checks, 0 failing`。
- `tools/texture_forge.py --audit`：PASS，12 rows，committed sheets 与角色 atlas 契约未变。
- `tools/fixed_shot_check.py --height 1080 / 900 / 720`：三分辨率均 PASS；这仍是几何算术，不是截图。
- `python3 -m py_compile` 新工具/测试：PASS；`yaml.safe_load(.github/workflows/unity-ci.yml)`：PASS，5 个作业 `static-checks, editmode-tests, playmode-tests, screenshot-verification, visual-capture`。
- 本机未发现 Unity Editor / Player / Blender / Computer Use；上述均为离线检查，未运行 Unity 编译、EditMode、PlayMode 或真实 Player。

## 问题与风险

- 第三轮证明自托管 runner 能构建 Windows Player、以 RTX 5080 / D3D12 启动并写回日志；第四轮证明 `ScreenCapture` 能写出真实 1920×1080 PNG；第五轮证明三分辨率 51 张 PNG 可完整产出；第六轮证明无 BOM manifest 与 `utf-8-sig` 产物门可让五作业全绿。此前五轮失败分别是 EditMode 字号归一、executeMethod FQN、Player 内 URP/Lit shader 名称查找被剥离、捕获驱动没按真实推进按钮走完想象脚本前置对白、manifest UTF-8 BOM，都不是无交互桌面/GPU。自动门不判断美观，业主目视验收仍缺。
- `GamePreferences.Apply()` 在 Editor 中刻意不改动 Game View 尺寸；本轮捕获改用 Player 命令行 `-screen-width/-screen-height` 与驱动 `Screen.SetResolution`，不触碰 Editor Game View。
- `VisualCaptureDriver` 用反射读取当前对白节点以找属性检定答案；这是捕获专用读取，不改变作者脚本或检定规则。若 `DialoguePresenter._runner` 字段重命名，捕获会失败并上传日志。
- `tools/visual_capture_check.py` 只验证真实 PNG 的来源、尺寸、清单和阶段完整性；不能自动判断美观、遮挡、缺字或最终构图，仍需业主目视。
- 统一灯光使用 3 个标准 URP 点/聚光加原有方向光；未使用 Bloom/Vignette/Chromatic Aberration。具体强度、色温与阴影方向仍待 Player 画面审阅。
- 新运行时材质值图不写入仓库；`texture_forge.py --audit` 继续只管已提交 PNG，三家族由 `visual_identity_check.py` 与 EditMode 测试守。

## 下一阶段

第六轮 CI 已全绿，真实 PNG artifact 链接已写入本记录与 PR 说明。下一步只剩业主在 [artifact 16980718338](https://github.com/BrainEno/Post-School/actions/runs/49759530901/artifacts/16980718338) 上目视审阅三分辨率 51 张画面，确认或退回视觉方向，并决定是否合并 PR #52。最终中文报告应明确「已自动验证来源/分辨率/清单/阶段完整性，待业主目视验收」；不得把 CI PASS 说成美术验收或发行清权，本轮不自行合并。

---

# 第七轮（2026-12-14）：业主真实 Game View 退回后的首页 / 加点页返工

> 本轮优先级高于上一轮的收尾记录。PR #52 已合并到 `main=26da767`、五个 CI 作业全绿、51 张真实 Player PNG 通过产物门，**但业主随后在真实 Unity Game View 里退回了加点页**：超屏、像一张贴图、按钮看不见、不像可互动界面，并要求进入游戏先有「开始游戏 / 加载游戏 / 设置」三主项菜单，点开始后才进加点页。全绿 CI 与 51 张 PNG 不能当修复后视觉验收；业主的负面截图是人工视觉反馈，也不是修复后验收。

## 真审计 → 立即实施

实际检索命令与命中（均为本轮执行）：

```bash
git status --short; git branch --show-current; git log --oneline -20
gh issue list --state open --limit 20; gh pr view 52 --json state,mergeCommit
rg -n "new Rect\(|ApplyRect" Assets/Scripts/UI/CharacterSheetView.cs Assets/Scripts/UI/SheetWidgets.cs
rg -n "referenceResolution|matchWidthOrHeight|screenMatchMode" Assets/Scripts/UI/Menu/MenuWidgets.cs Assets/Scripts/Prototype/PrototypeUiFactory.cs
rg -n "SetVisible\(!_buildComplete\)|TryConsume|CreateCanvas\(" Assets/Scripts/Prototype/PrototypeSceneBootstrap.cs
rg -n "MainMenuView\(|MenuWidgets.Button\(left" Assets/Scripts/UI/Menu/FrontEndShell.cs Assets/Scripts/UI/Menu/MainMenuView.cs
rg -n "GameObject.Find|TryClick" Assets/Scripts/VisualCapture/VisualCaptureDriver.cs Assets/Tests/PlayMode/*.cs
rg -n "太阳|Sunburst|Orbit|Ellipse|Rays" Assets/Scripts --glob '*.cs'
sed -n '1,80p' docs/images/character-sheet-layout-proof.js
```

关键命中：`CharacterSheetView.cs` 有 53 处 `new Rect(`；`SheetWidgets.ApplyRect` 读 `Rect.xMax/yMax`；离线打样 JS 用 `frame(x0,y0,x1,y1)` 边对语义；两处 `CanvasScaler` 为 `matchWidthOrHeight = 0.5f`；`PrototypeSceneBootstrap` 直接 `SetVisible(!_buildComplete)`；`MainMenuView` 五项按钮；`VisualCaptureDriver` 与 PlayMode 测试按 `Main Menu/Menu Column/...` 等固定路径点击。结论：**版式坐标语义错误 + 非 16:9 拉伸 + 直接打开原型场景绕过菜单**是三个叠加根因。

## 修改范围与复用决策

- 复用：保留 `CharacterBuild` / `CharacterSheetRules` / `CharacterSheetText` / `GameSaveCatalog` / `GameLaunchRequest` / `FrontEndShell` / `SaveSlotView` / `SettingsView` / `VisualIdentity` / `DesignButtonState` / `UiPanelMotion` / `VisualCaptureDriver` 与全部 `GameObject.Find` 路径；不推倒重写、不引入大型依赖、不升级 Unity / URP、不新增外部资产、不改作者正式对白。
- 新增：`SheetWidgets.Area`（边对 → Unity Rect 的唯一入口）、`UiSafeStage` / `UiStageScrim`（居中 16:9 舞台与按需启用的遮罩）、`MenuKeyboardNavigation`（三主项键盘导航）、`tools/ui_safe_layout_check.py` + 5 个 checker 回归、`Assets/Tests/EditMode/UiSafeStageTests.cs`（6 分辨率纯数学）、`.github/workflows/unity-ci.yml` 的 `static-checks` 新步骤、4 个 `.meta`、文档与业主提供的修复前截图。
- 修改：`CharacterSheetView.cs`（53 处坐标、越界夹回、选中行焦点、真实行 `Selectable` 状态、更大加减按钮与硬边框、键盘图例、去掉合成粗体、首行键盘焦点）；`SheetWidgets.cs` / `DesignWidgets.cs`（`ApplyRowHit`、按钮硬边框）；`MainMenuView.cs`（三主项 + 两要项 + 右侧真实子内容登记簿 + 键盘导航）；`FrontEndShell.cs` / `PrototypeSceneBootstrap.cs`（安装安全舞台、入口闸重定向 Boot）；两个 Canvas 工厂（Expand）；`GameLaunchRequest.cs`（`HasPendingRequest`）；5 个直接加载原型的 PlayMode 测试（先武装真实 `BeginNewGame` 请求）；`docs/images/character-sheet-layout-proof.js`（与 C# 夹紧值同步）。
- 未改：作者文本、存档 schema、Q 的 FK clips / 无 IK、教室几何与材质、三分辨率 17 阶段捕获清单。

## 已实现 / 已自动测试 / 已在 Unity 实际运行 / 人工视觉验收 / 尚未验证

| 类别 | 本轮状态 |
|---|---|
| 已实现 | 上述源码、静态门、EditMode 数学测试、PlayMode 测试同步、三主项菜单与真实子内容、入口闸、16:9 安全舞台、加点页交互与键盘状态、文档。 |
| 已自动测试（本机离线） | `tools/ui_safe_layout_check.py` PASS；`tools/visual_identity_check.py` PASS；`tools/dialogue_panel_check.py` 6/0；`python3 -m unittest discover -s tests/ci -p 'test_*.py' -q` 361 tests OK(skipped=1)；tree-sitter 解析 127 个 C# 文件 0 语法错误；`tools/check_unity_project.py --check` 见下方提交后复跑结果。 |
| 已在 Unity 实际运行验证 | 以本轮新 PR 的 `editmode-tests` / `playmode-tests` / `visual-capture` 三个 CI 作业结果为准；本机没有 Unity，未在本地 Editor / Player 运行。 |
| 已进行人工视觉验收 | **仅业主提供的修复前负面反馈**（`docs/images/owner-game-view-before-2026-12-14.png`）。修复后画面**没有**人工目视验收。 |
| 尚未验证 | 修复后的菜单 / 加点页在真实 Editor Game View（尤其 `Free Aspect` + `Scale 1.5x` + 2560×1248）下的观感；三分辨率 Player PNG 的美观、遮挡、缺字、按钮可读性；原截图里太阳形笔触的确切来源（当前分支源码无对应图元，可能来自业主本地另一版本）；最终发行清权。 |

## CI 与 PR

- 分支：`arena/e43559bc-post-school`（来自 `d02d944...`），目标 `origin/main`，新 PR 不复用已合并的 #52，不直推 `main`，不自行合并。
- CI run / 五项作业结果 / 真实 Player PNG artifact 链接：见下方「第七轮 CI 结果」补记与 PR 正文。

## 第七轮 CI 结果（2026-12-17 10:43 UTC 实际查询）

- 分支 `arena/e43559bc-post-school` 推到 `7b4f050`，新 PR [#53](https://github.com/BrainEno/Post-School/pull/53)（base `main`，未自行合并）。
- CI run [`50034070652`](https://github.com/BrainEno/Post-School/actions/runs/50034070652)：`static-checks` / Project structure and checker verdicts **success，1m11s**；其中新增 `Check the front end and character sheet stay inside the safe stage` 步骤成功。全部 21 个静态步骤都成功。
- `editmode-tests` 自 `10:43:10Z` 起 `queued`；`playmode-tests` / `screenshot-verification` / `visual-capture` 因前置作业未完成尚未创建。`main` 上 PR #52 合并触发的旧 run [`50010641598`](https://github.com/BrainEno/Post-School/actions/runs/50010641598) 自 `08:32:09Z` 起同样排队；本 PR 先前的 run `50029955165` 已被同步推送按 concurrency 规则取消（不是失败）。两者说明标签 `self-hosted / windows / x64 / post-school-unity` 的 runner 当前未接单。**四项 Unity 作业、真实 Player PNG artifact 与修复后人工视觉验收均未产出。**
- 因此本轮**没有**「五个 CI 作业全绿」；只有一个 GitHub-hosted 静态作业通过。待业主启动自托管 Windows runner 后需等待 / 重跑 PR #53，再补记四项结果、artifact 链接与人工审阅结论。本机无 Unity 且无 runner 控制权限，不虚构通过。
- 旧 `main=26da767` 的 PR #52 五作业全绿与 51 张 PNG 是修复前证据，不能替代本轮验收。
