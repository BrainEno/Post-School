# 当前版本系统审查与运行时角色资产推进（2026-12-14）

本文记录本分支对 `Post-School` 当前代码的审查，以及针对发布阻断项所做的实际代码推进。审查对象是 `main` 的 `d02d944`、三个已提交角色 FBX、运行时 C#、数据、UI、离线检查器和 Unity 项目设置。沙箱没有 Unity Editor 6000.3.29f1，也没有 dotnet/csc/Blender；因此本文只把静态检查、离线重算和代码阅读当作证据，不把任何离线 `PASS` 写成 Unity 编译、Play Mode、Player Build 或观感验收通过。

## 1. 审查结论

项目已经不是「纯代码胶囊体」原型：主角、Q、N 有原创的 3D FBX/BLEND、26 骨骼、按 `CharacterSurface` 分 submesh 的蒙皮网格、解析式权重、UV 图集与脸部墨线；教室、校园外壳、城市由 3D 几何/材质/纸面贴图构建；加点、成长、检定、存档和档案页也有分层模型。但这些系统**尚未在目标 Unity Editor 中编译、运行或目视验收**。本轮发现两项发布阻断级缺陷：

1. **Player 构建看不到已审阅的角色 FBX。** `SkinnedCharacterBuilder.Create` 原来只在 `#if UNITY_EDITOR` 下用 `AssetDatabase` 读取 FBX；非 Editor 分支静默记录一条 warning 后回退到程序化替代体。编辑器与发布版人物外观不同，动画与蒙皮验证也无法代表玩家实际所见。
2. **URP/Lit 有被 Player 构建剥离的风险。** 所有材质都由 `WorldSurfaceLibrary` 在运行时 `Shader.Find("Universal Render Pipeline/Lit")` 创建；仓库没有任何 `.mat` 引用该 shader，而 URP 全局设置启用了 `m_StripUnusedVariants`。一旦 shader 未进入构建，启动场景会在构造材质时抛异常。该风险需以真实 Player Build 最终确认。

此外发现一处损坏存档可凭空生成创建点数：`CharacterBuild.TryRestoreValues` 只拒绝「创建总点数 > 12」，不拒绝 `earnedPoints > total - 5`；因为 `RemainingPoints` 会把 earnedPoints 加回去，负数创建支出会变成额外可用点数。本轮已补齐上下界与回归用例。

### 分项审查

| 维度 | 现状与证据 | 结论 |
|---|---|---|
| 加点系统/界面 | `CharacterBuild` 拥有 5 项基础值、7 点预算、上限 5 与 `TryAdjust`；`CharacterProgression` 用经验推导等级、技能点由等级推导、来源幂等；`SkillAllocationDraft` 支持未确认加点的撤销/确认；`CharacterSheetView` 是首屏，`CharacterDossierView` 有键盘导航和草稿。技能描述/检视文案仍标 `placeholder_pending_owner_text`，对白 JSON 尚无 `checkId`，imagination 检定无消费者。开放 PR #45 处理创建页单点减配；本分支未包含该未合并改动。 | 逻辑分层较完整，但内容未审定、界面未经 Unity 验收；当前分支创建页仍不能只撤回一点。 |
| 人物模型/骨骼 | 三份二进制 FBX 各含 1 个 3D Mesh、1 个 Armature、26 根运行时命名骨骼、逐顶点权重、UV 与 Skin/Hair/Coat/Shirt[/Bag] 材质；`HumanoidRig` 在 C# 构建同名骨架，权重按骨骼名映射到该骨架。B 是想象中的老师，明确保持程序化角色，不是第四份已审阅 FBX。仓库无角色 Prefab、无 Animator Controller、无 Unity Humanoid Avatar 资产。 | 已审阅的三人都是 3D 蒙皮模型；骨骼数据可离线验证，但 Unity importer 映射、播放变形、脚底滑动、穿插和表情仍待 Editor/Play Mode 验收。不能宣称所有动画与绑定已正确。 |
| 动画 | `HumanoidPose`/`HumanoidClip`/`HumanoidAnimator`/`GaitPlayer` 用代码关键帧写骨骼，支持交叉淡入、非循环完成事件和按地面速度缩放步频；离线步态门校验步幅/步频/速度。动画不是 FBX 内烘焙 clip，也不经过 Unity Mecanim Avatar。 | 动作逻辑有单一所有权和离线算术门；逻辑是否「符合人物」与实际变形观感仍必须业主在 Unity 中看。 |
| 环境美术 | 教室/校园/窗外均为 3D URP 几何；四面纸面贴图、角色图集、四支固定镜头、肖像机位、可读性/细节预算、校园 213 块模型有离线门。`classroom_layout.json` 标 `prototype_layout_pending_visual_review`，校园外壳与角色资产在 `docs/ASSET_PROVENANCE.md` 标 NOT CLEARED；离线证明图是 matplotlib 投影，不是 Unity 渲染。 | 具备明确美术方向和数据基础，但不是最终美术；实时照明、材质、构图、碰撞/可导航性、性能和作者观感均未验收。 |
| 质量门 | `tools/check_unity_project.py`、334 项 Python unittest（本轮新增 10 项）、九条画面/字体/可读性门和新的运行时角色资产门；PR #47 的 self-hosted Windows Unity CI 已通过静态、EditMode、PlayMode、三分辨率固定镜头作业。 | 本机沙箱不能运行 C# 编译、EditMode/PlayMode、Player Build 或手工检查；CI 的 Unity 测试通过不等于 Player Build、真实画面截图或业主观感验收。 |

开放 PR #46 是另一分支的审查登记，与本分支不同；本分支没有把未合并分支的文档或修复当作当前分支已有结果。本文与那份登记对 P0 的判断一致，但本分支进一步交付了可复现的运行时资产路径和离线门，而不是只登记风险。

## 2. 本轮选择的推进方向：让 Player 使用同一份已审阅角色

选此方向是因为它是发布阻断项：在它解决前，任何 Unity 动画、材质或画面验收都可能验到与玩家构建不同的身体。实现如下：

- `tools/character_pipeline/fbx_binary.py`：一个只服务于本仓库 FBX 7.4 二进制格式的严格解析器。支持节点树、标量/数组属性、zlib 压缩数组和 7500+ 宽偏移；不依赖 bpy/Unity/网络，遇到未知类型或截断立即失败。
- `tools/character_pipeline/export_runtime_figures.py`：从三个 FBX 重新推导顶点、法线、UV、按名称映射的 26 骨骼权重、材质 submesh 和三角面，转换到 Unity figure space，生成版本化的 `Assets/Resources/Character/Figures/*.bytes`。头部记录源 FBX SHA-256、几何摘要、payload 长度、CRC32 和格式标签；导出是确定性的，`.meta` 与 GUID 也由脚本维护。
- `tools/runtime_figure_check.py`：离线门重新读取 `.bytes` 并再次从 FBX 推导几何，核对摘要、骨骼顺序、权重归一、索引范围、UV 所属 atlas 区域、脚底高度、正面 winding、CRC 和逐字节可复现性；同时确认角色色板所需的 atlas 区域表仍能解析。
- `Assets/Scripts/Character/AuthoredFigureAsset.cs`：Editor/Player 共用的运行时加载器。严格校验 magic/version/role/CRC/bone names/weights/indices/UV，构造 `Mesh`，再把权重和 bindpose 交给既有 26 骨骼 `ProceduralSkeleton`。任何损坏或缺失资源都抛出可执行错误，**不再静默回退程序化身体**。
- `Assets/Scripts/Character/AuthoredFaceInk.cs`：把原来埋在 `#if UNITY_EDITOR` 里的脸部墨迹逻辑抽成运行时可用的单一实现，Editor FBX 校验路径和 Player 资源路径都调用它，避免两个加载器画出不同的脸。
- `Assets/Scripts/Character/SkinnedFigureFactory.cs`：删除 `#if UNITY_EDITOR` 分支和 Player fallback warning；Editor 与 Player 都通过 `AuthoredFigureAsset` 加载。B 仍明确走程序化网格。
- `Assets/Editor/AuthoredFigureAssetVerifier.cs`：Editor 菜单与 FBX 导入后检查，用 Unity 自己的 importer 载入 FBX，和 Resources 资产比较顶点/submesh/bounds/脸部墨迹，并核对 FBX SHA-256；这是给 Unity 端的交叉验证，不是游戏显示路径。
- `Assets/Tests/EditMode/AuthoredFigureAssetTests.cs`：覆盖资源存在性、26 骨骼顺序、身高、Builder 在 EditMode 也使用资源、脸部墨迹、CRC 损坏、角色错配、B 无资源等路径。
- `tests/ci/test_runtime_figure_assets.py`：让静态 CI 不仅检查通过路径，也检查 magic/CRC/摘要/角色码篡改和翻转 winding 会被拒绝。
- `.github/workflows/unity-ci.yml`：新增无需 Unity/numpy 的 `tools/runtime_figure_check.py` 静态步骤。
- `ProjectSettings/GraphicsSettings.asset`：把 URP/Lit 加入 `m_AlwaysIncludedShaders`；后来在 Unity 6000.3.29f1 的 Windows Player 实测中，这个条目仍不足以保证 `Shader.Find` 能找到 URP/Lit。最终修复另见 `Assets/Resources/Shaders/RuntimeLit.mat` 与 `WorldSurfaceLibrary`：运行时从序列化的 `.mat` 取得 shader，Always Included 条目只保留为额外保险。
- `Assets/Scripts/Character/CharacterBuild.cs` 与两个 EditMode 测试文件：补齐存档 `earnedPoints` 上下界，防止伪造字段凭空生成创建点数。

### 二进制格式约定

每个 `.bytes` 文件包含 160 字节固定头和小端 payload。头中有 `PSFG`、版本、角色码、surface/bone/vertex/index 计数、每个 submesh 的索引数、源 FBX SHA-256、几何摘要、payload 长度与 CRC32、`PS-FIGURE-RT1` 标签。payload 依次是长度前缀的 26 个骨骼名、每顶点 3 个 float 位置、3 个 float 法线、2 个 float UV、4 组 `(ushort bone, float weight)`、每个 submesh 的 uint32 三角索引。脸部墨迹不写进资源，由运行时按真实 skin 三角形位置追加，和 Editor FBX 路径共用一份实现。

### 有效代码量

按「排除空行、整行注释、doc 注释」统计，本轮新增的离线导出/校验/CI 测试、运行时 C# 加载器、Editor 验证器和 EditMode 测试合计 **2,216 行有效代码**；即使不把从 editor-only 文件抽出的 241 行 `AuthoredFaceInk.cs` 算作新增，也还有 **1,975 行**。这不含三份二进制资源、文档和空白/注释行；不是靠复制粘贴或拉长注释充数。

## 3. 已执行验证

- `python3 tools/character_pipeline/export_runtime_figures.py --write`：三角色资源写入；再次 `--check`：逐字节一致。
- `python3 tools/runtime_figure_check.py`：N/Protagonist/Q 的 FBX 摘要、CRC、UV、权重、高度、winding、可复现性均通过。
- `PYTHONPATH=/tmp/post-school-deps python3 -m unittest discover -s tests/ci -p 'test_*.py' -v`：334 项（本轮新增 10 项资源测试），333 项通过、1 项因缺少 matplotlib 跳过；本机临时安装 numpy 到 `/tmp/post-school-deps`，未提交依赖。
- `python3 tools/check_unity_project.py --check`：Unity 资源/.meta/GUID、版本与结构检查通过。
- `python3 tools/texture_forge.py --audit`、`portrait_framing_check.py --height 1080`、`fixed_shot_check.py --height 1080`、`gait_check.py`、`character_detail_budget.py --height 1080`、`character_anatomy_check.py --verbose`、`detail_legibility_check.py --height 1080`、`shell_legibility_check.py --height 1080`、`dialogue_panel_check.py`、`font_provenance_check.py`：均通过。
- 用 tree-sitter C# 语法解析器检查全部 95 个 `Assets/**/*.cs`：无语法 ERROR/MISSING 节点。**这只是文本语法检查，不是 C# 语义编译。**
- `git diff --check`：通过。
- PR #47 的 GitHub Actions run `49296353849` 随后在自托管 Windows Unity 6000.3.29f1 上完成四项检查，结论均为 `success`：`Project structure and checker verdicts`（49s）、`EditMode tests`（1m37s）、`PlayMode tests`（1m48s）、`Fixed-shot verification at three resolutions`（21s）。这证明该 CI 作业完成了脚本编译并运行了 EditMode/PlayMode 测试；**不**证明本机沙箱运行过 Unity，也不证明 Player Build、真实画面截图或业主观感验收完成。三分辨率作业是固定镜头几何/可读性验证，不是截图生成器。

## 4. 仍需人工、Player Build 与业主验收，不能由本轮代替

1. PR #47 的 CI 已在 6000.3.29f1 执行并通过 EditMode（含 `AuthoredFigureAssetTests`）与 PlayMode；仍需在 Editor 中人工打开项目确认交互、Console 和 Game 视图，本机沙箱本身没有 Unity。
2. 用 `Post School > Characters > Verify Runtime Figure Assets` 核对 Unity FBX importer 与 Resources 资产一致；重点看三角色正面/侧面 winding、脸部墨迹、主角书包在身后、N 开衫下摆、腕部权重随肘部弯曲。
3. 做一个 Windows Player Build，确认 `Universal Render Pipeline/Lit` 未被剥离，三角色显示的是 authored 3D 网格而不是程序化身体，且启动无 `Authored figure` 相关异常。
4. CI 的三分辨率固定镜头作业只验几何/可读性；仍需在 1920×1080 / 1600×900 / 1280×720 手工走查首屏加点、C 档案页、Q/N 对白、检视检定、存档/读档、四支固定镜头与教室/校园实时照明；观察脚底滑动、穿插、材质、中文排版和相机切换。
5. 作者仍需审定占位技能/检视文案、N/B 对白、校园外壳体块、角色概念与最终环境美术；现有 NOT CLEARED 状态不因本轮代码推进而解除。

## 5. 严重度与后续次序

| 优先级 | 问题 | 本轮处理 |
|---|---|---|
| P0 | Player 静默回退程序化角色 | 已实现 Editor/Player 共用 Resources 资产路径、离线导出/门、Unity 端交叉验证；待 Player Build 最终确认 |
| P0 | 运行时 `Shader.Find("URP/Lit")` 可能因无材质引用被剥离 | 已加入 Always Included Shaders；待 Player Build 确认 |
| P1 | 未合并 PR #45：创建页不能单点减配 | 未在本分支重复实现；建议 #45 合并后做键鼠与视觉回归 |
| P1 | 本机无法做 Unity 编译/Play Mode/观感验收 | PR #47 的 pinned Unity CI 已通过 EditMode、PlayMode 与三分辨率固定镜头作业；Player Build、人工交互/画面/性能验收仍待完成 |
| P2 | 伪造 `earnedPoints` 存档可生成创建点数 | 已补上下界与 EditMode 回归；存档 schema 未变 |
| P2 | 占位文案与 NOT CLEARED 美术 | 需作者审定，代码无法代替 |

## 6. 已检索与复用

- `rg -n "class CharacterBuild|TryAdjust|RemainingPoints|class CharacterProgression|SkillAllocationDraft|CharacterSheetView|CharacterDossierView" Assets/Scripts Assets/Tests`：找到唯一创建预算模型、成长模型、技能草稿和两种 UI；未新建平行状态。
- `rg -n "AuthoredFigureMesh|SkinnedCharacterBuilder|UNITY_EDITOR|AssetDatabase|Resources.Load|#if" Assets/Scripts/Character Assets/Tests`：确认原 FBX 加载是 editor-only，并复用既有 `ProceduralSkeleton`、`CharacterUvAtlas`、`CharacterSurface` 与 `SkinnedCharacterBuilder.Create`。
- `rg -n "class AuthoredFaceInk|AppendFaceInk|MarksFor|FaceMarks" Assets/Scripts/Character Assets/Tests`：把既有脸部墨迹规则移到运行时共享文件，而不是复制一份标记表。
- `rg -n "Universal Render Pipeline/Lit|Shader.Find|m_AlwaysIncludedShaders|m_StripUnusedVariants" Assets ProjectSettings`：当时确认没有 `.mat` 引用 URP/Lit，且 shader 变体剥离开启；改的是项目级 shader 保留表。后来真实 Player 证明仅改该表不够，现已新增 `Assets/Resources/Shaders/RuntimeLit.mat` 作为序列化引用。
- `find Assets -type f \( -name '*.fbx' -o -name '*.blend' -o -name '*.prefab' -o -name '*.controller' -o -name '*.mat' \)`：确认三份角色 FBX/BLEND、无角色 Prefab/Animator Controller/Material 资产。
- `gh pr list --state open --json number,title,headRefName,body` 与 `gh pr view 45/46`：核对开放 PR #45、#46 的范围，避免把未合并改动当作当前分支状态，也避免覆盖另一分支的同名审查文件。
- `python3 tools/character_pipeline/fbx_binary.py Assets/Art/Characters/Q/Models/Q.fbx`：解析 7400 版 FBX 的节点树、3050 顶点、26 根骨骼 cluster、四材质与 UV/Normal 层，作为导出格式设计的依据。

## 7. 后续推进：Q 绑定/IK 与正式游戏外壳（同一活跃分支）

本轮在 PR #47 已合并的基线上继续开发，没有重开或重复合并该 PR：

- 用户把原词「I A」明确澄清为 IK。`tools/q_binding_ik_check.py` 与 `docs/Q_BINDING_IK_AUDIT.md` 记录：Q 的 26 骨蒙皮权重、镜像、解剖链与 FK clips 离线核验通过；运行时**没有 IK 求解器**，因此不能宣称 IK 正确。脚底落地是 `tools/gait_check.py` 对作者手写 FK 步态的算术检查，不是 IK 约束。
- `docs/FRONT_END_UI.md` 记录新增的 Boot 加载页、主菜单、三个记录位、设置与暂停页。Player 构建的第一个场景改为 `PostSchool_Boot.unity`；`PostSchool_Prototype.unity` 原名保留，PlayMode 测试仍可直接按名称加载。
- 新增的 AI 生成主菜单底图与全部界面文案都登记在 `docs/ASSET_PROVENANCE.md`；底图标为 `NOT CLEARED for release`，界面文案标为占位稿。Unity Editor / Player 中的真实观感、中文排版与 Windows 全屏切换仍需作者验收。
