# Post-School 视觉身份与可玩垂直切片：阶段一项目审计

审计日期：2026-12-14（UTC）
审计基线：`main` = `25c3c2e`（PR #51 合并提交），当前工作分支 `arena/e43559bc-post-school` 已同步到该提交。
Unity：`6000.3.29f1`，URP。本文是修改代码前的真实项目状态记录，不把设计愿望写成既成事实。

## 0. 已检索范围与结论边界

已读必读文档：`AGENTS.md`、`docs/AGENT_PROTOCOL.md`、`docs/PROJECT_RELATIONSHIP.md`、`docs/PORTING_MATRIX.md`、`docs/UNITY_TECHNICAL_BASELINE.md`、`docs/CORE_GAMEPLAY.md`、`docs/ART_DIRECTION_EXPERIMENT.md`、`docs/VISUAL_TECHNICAL_DIRECTION.md`、`docs/ASSET_PROVENANCE.md`。

已检索当前 `main`、最近 20 次提交、开放 Issue #3/#10/#48/#49/#50、PR #51、已合并 UI PR 列表、Where Is School PR #196/#200 的正文和变更文件名；已盘点 `Assets/Scenes`、`Assets/Scripts`、`Assets/Art`、`Assets/Resources`、`Assets/Tests`、UI 工厂、调色板、字体、相机、材质和自动化测试位置。PR #196/#200 只提取「固定构图 / 封闭教室 / 硬边色块与墨线 / 投影设备 / 程序化纸张 / 分层剪纸」等原则，不复制 Godot 代码、shader、场景或资产。

当前沙箱只有 Python 与 Git/GitHub 工具，未发现本机 Unity Editor、Player、Blender、Computer Use；因此本审计的代码事实来自仓库读取和离线检查，不等于本机实机画面验收。Windows 自托管 Unity CI 能编译脚本并执行 EditMode/PlayMode 测试；真实 Game View/Player 画面仍需额外的可信捕获流程，不能拿离线几何门冒充。

## 1. 系统真实状态（避免重复实现）

| 系统 | 真实状态 | 关键代码 / 数据 | 本轮策略 |
| --- | --- | --- | --- |
| 启动与前端 | 已实现：加载页、主菜单、三记录位、设置、暂停、返回主菜单、统一暂停原因、偏好文件 | `Assets/Scenes/PostSchool_Boot.unity`；`Assets/Scripts/UI/Menu/FrontEndShell.cs`、`MainMenuView.cs`、`LoadingScreenView.cs`、`SaveSlotView.cs`、`SettingsView.cs`、`PauseMenuView.cs`、`GamePreferences.cs`、`GameSaveCatalog.cs`、`GameLaunchRequest.cs`、`GamePauseController.cs` | 增量重构视觉与动效，不另建第二套存档/启动状态 |
| 场景入口 | Boot 第一、Prototype 第二；大量测试按 `PostSchool_Prototype` 名称加载 | `ProjectSettings/EditorBuildSettings.asset`；`Assets/Scenes/PostSchool_Prototype.unity` | 保留场景名和 build entry |
| 教室 | 已实现 24 座、四面结构（前墙为幕布）、黑板、讲台、投影仪、幕布、窗外街区、粉笔圈、4 个固定镜头；几何由 JSON 驱动 | `Assets/Scripts/World/ClassroomBuilder.cs`、`ClassroomArtPalette.cs`、`WorldSurfaceLibrary.cs`、`CampusShellBuilder.cs`；`Assets/Resources/World/classroom_layout.json` | 增量增强材质家族、构图层次、灯光与关键物件，不新建无关场景 |
| 角色 | 已整合主角/Q/N/B 的运行时 `.bytes` 网格、脸部墨线、26 骨骼蒙皮、动画、脸部驱动、步态与固定对白镜头；Q 无 IK 求解器 | `Assets/Scripts/Character/*`、`Assets/Resources/Character/Figures/*`、`tools/runtime_figure_check.py`、`tools/q_binding_ik_check.py`、`docs/Q_BINDING_IK_AUDIT.md` | 不重做角色、不静默回退旧 Q、不降贴图质量；仅检查运行时整合与镜头，必要时才讨论 IK |
| 五属性 | `CharacterBuild` 是唯一点数状态；基础值 1、上限 5、7 点自由分配；`TryAdjust` 只接受 ±1；确定性阈值检定 | `Assets/Scripts/Character/CharacterBuild.cs`、`SkillCheck.cs`、`CharacterRules.cs` | 不建第二套属性状态；让 UI 即时反馈、说明、禁用态更清楚 |
| 角色创建 | 已实现纸质档案、五行、右侧说明卡、点数预算、键盘 1–5/Tab/±/R/Enter/Esc、确认后才进入序章 | `Assets/Scripts/UI/CharacterSheetView.cs`、`SheetWidgets.cs`、`CharacterSheetText.cs`、`CharacterSheetRules.cs` | 复用并升级设计系统、每项独立识别、分配反馈、占位文案标注 |
| 对话 | 右侧长栏、可滚动连续流、A−/A+、四类文本区分、选项、属性/技能检定结果、作者正式对白 JSON、内心声占位提示、对话镜头 | `Assets/Scripts/Prototype/DialoguePresenter.cs`；`Assets/Resources/Dialogue/*.json` | 保留右侧方向、作者文本和滚动算术；统一视觉语法、状态反馈、字号设置与真实运行验证 |
| 存档 | schema 2 原子读写，保存属性、故事 flag、经验/技能/insight；不含对白节点、历史、位置、UI 设置 | `Assets/Scripts/Persistence/PrototypeSaveStore.cs`、`Assets/Scripts/UI/Menu/GameSaveCatalog.cs` | 不伪造剧情进度；在本轮测试里诚实覆盖「角色与故事状态恢复」，把未保存的对白位置列为限制 |
| 设置 | 字号、音量、画质、全屏、分辨率、固定镜头、加载提示都有真实消费者；Editor 中刻意不改 Game View 尺寸 | `GamePreferences.cs`、`SettingsView.cs`、`PrototypeSceneBootstrap.ApplyGamePreferences()` | 保留真实行为；统一暂停/设置视觉与状态，并在报告区分 Editor/Player 生效边界 |
| 镜头 | `FollowCamera`、`DialogueShotCamera`、`FixedShotDirector` 共用主相机；4 个 JSON 固定镜头有构图注释和离线像素门 | `Assets/Scripts/Core/*`；`tools/fixed_shot_check.py` | 不为了「动」频繁移动；检查 Q/课桌/物件/对白镜头的构图目的 |
| 自动化 | 静态 Python 门 342 项、Unity EditMode/PlayMode、固定镜头三分辨率算术门、字体/角色资产/材质审计 | `tools/*`、`tests/ci/*`、`Assets/Tests/EditMode/*`、`Assets/Tests/PlayMode/*`、`.github/workflows/unity-ci.yml` | 新增设计系统、交互、垂直切片、实机捕获回归；不把离线门说成画面验收 |

开放 Issue 与任务对应：#3 教室视觉基准、#10 五属性与对话规则、#48 UI/UX 全面升级、#49 角色整合、#50 垂直切片；PR #51 已提供正式外壳与 Q 绑定/IK 审计。本轮目标是整合与产品化，不重复做已合并功能。

## 2. 当前问题清单（按优先级）

### P0：视觉规范分散，无法形成统一身份

1. **三套调色板并存且语义冲突。** `Assets/Scripts/UI/CharacterSheetPalette.cs` 是暖近黑纸面 / 象牙字 / 五金色；`Assets/Scripts/UI/Menu/MenuPalette.cs` 虽借用前者的 `Hex` 但重新定义了一组更冷、更暗的菜单色；`Assets/Scripts/World/ClassroomArtPalette.cs` 是低饱和教室色 + 黄昏色。主菜单、角色表、对话、教室各像不同项目。
2. **三套 UI 构件并存。** `PrototypeUiFactory`（对话和游戏 HUD，深灰半透明面板 + 默认 Button 配色）、`SheetWidgets`（印刷纸面、手绘 `SheetGraphic`）、`MenuWidgets`（前端卡片）。它们分别硬编码 `new Color(...)`、字号、间距、按钮颜色，且对 hover/pressed/selected/disabled 的实现不一致。
3. **字体层级只有事实、没有系统。** `Assets/Scripts/UI/UiTypeface.cs` 正确加载了 OFL 的 Noto Sans SC 单字重，但各处直接写 10–56 px；`font_provenance_check.py` 明确禁止单字重脸使用 `<b>`，所以字重不能承担层级，必须由字号、留白、字距、色彩和版式承担。
4. **默认 Unity 模板感仍在对话与游戏 HUD。** `PrototypeUiFactory.CreateButton()` 用未命名 `new Color(0.24f,...)` 和 Unity 默认 `ColorBlock`，`DialoguePresenter` 的标题/状态/按钮也直接写死颜色；右侧长栏虽有阅读工程，但视觉语言没有和纸面档案/主菜单统一。
5. **材质家族只在数据层隐含。** `WorldSurfaceLibrary` 按 `SurfaceRole` 给颜色和 smoothness，已有 `grid_paper`/`hatch_ramp`/`slate_board`/`char_*` 四类程序化纸面，却没有可复用的「纸张印刷品 / 绘画平面墨线 / 混凝土实体」三家族 API；教室大面仍是平涂几何，容易被误认为灰盒。
6. **主菜单已有背景与记录卡，但仍是通用竖直列表。** `MainMenuView` 的标题、菜单、登记簿是分栏堆叠；缺独立构图记号、层级节奏、边缘语言、焦点态和进出场动效。继续/新游戏/读取/设置/退出均真实，不可为了改版破坏逻辑。
7. **暂停和设置虽真有效，但视觉仍是临时面板。** `PauseMenuView`、`SettingsView` 与 `MainMenuView` 共用 `MenuPalette` 但不同布局密度；设置行按钮、返回按钮、状态文本字号/间距不一致。

### P0：可玩链路需要端到端证明，而不是各模块单独存在

8. 现有 PlayMode 测试覆盖前端、属性、对话图、Q→N 的若干节点，但缺「Boot→新游戏→档案确认→教室→Q 完整对白→N/检定分支→保存→重新读取→角色与剧情状态恢复」的单条自动测试；尤其缺不同属性配置在同一检定上产生可验证不同结果。
9. `PrototypeSceneBootstrap.Start()` 是大型接线器，已承载教室、角色、UI、动画、存档、暂停、偏好。继续把所有功能塞进去会加重单一 MonoBehaviour；新增功能应优先落到独立组件/测试驱动，不推倒重写现有接线。
10. 存档明确不保存对白节点、历史、位置、UI 设置。垂直切片必须如实说明「读档恢复角色与故事状态」，不能声称恢复当前对话位置。
11. 当前截图/视频交付缺可信流程：离线三分辨率门是几何算术，不是 Game View 画面；此前 CI 不上传真实 Player/Game View 截图。必须新增真实运行捕获路径，若运行环境不允许则明确说明，绝不伪造。

### P1：教室、灯光、镜头与角色表现

12. `PostSchool_Prototype.unity` 只有 4 个场景对象：Main Camera、Directional Light、Global Volume、Prototype Bootstrap。教室几何全部运行时生成，单盏白色方向光 intensity 2 没有统一灯光体系；人物轮廓、材质区别、视觉焦点、阴影方向和色彩关系未在系统层定义。
13. `ClassroomBuilder` 的黑板、投影仪、幕布、课桌、粉笔、登记簿、时钟、窗帘已相当丰富；问题不是「缺装饰」，而是大面墙体/地面平涂、构图缺少明暗块面与材质家族层次。应优先构图、比例、灯光、材质，不靠堆模型。
14. `FixedShotDirector` 的 4 个镜头有明确构图注释，但只有离线 `fixed_shot_check.py` 检查相对大小和像素预算；需新增代码层测试，验证 Q/课桌/重要物件/对话镜头切换不会互相抢相机，且切换有目的。
15. Q 当前是 FK clips、脚滑门 PASS、无 IK solver。用户澄清「I A」= IK；只有在脚掌贴地/手部接触/视线约束出现真实失败证据时才评估 Unity 原生 Animation Rigging，不能为声称支持 IK 盲目加依赖。

## 3. 复用方案与实施边界

1. 新建 `Assets/Scripts/UI/Design/VisualIdentity.cs` 作为唯一设计令牌入口：颜色、字号角色、留白、边框、状态色、动效时长、三材质家族分类、五属性色。既有 `CharacterSheetPalette`、`MenuPalette`、`ClassroomArtPalette` 保留公共 API，但改为委托/别名，避免测试、Python 门和旧调用失效；`texture_forge.py` 继续从 `ClassroomArtPalette` 读取世界色常量。
2. 新建 `DesignWidgets` 与 `DesignButtonState`，把 hover/focus/selected/disabled、边框/纸面、按钮动效集中到一处；`MenuWidgets`、`SheetWidgets`、`PrototypeUiFactory` 改为消费统一 `VisualIdentity.ButtonColors()` / 色彩令牌 / 字号角色，但保留现有方法签名和 GameObject 名称，保护 PlayMode 测试中的查找路径。
3. 主菜单、设置、暂停、角色档案、对话共用同一暗纸 / 象牙墨 / 赭石焦点 / 五属性铅笔色 / 硬边墨线语法；右侧对白长栏保留，世界画面不被 UI 占满。进出场使用短促硬切 + 位移/透明度动效，不使用 Bloom/Vignette/Chromatic Aberration 掩盖问题。
4. 教室材质升级走 `WorldSurfaceLibrary` 的三家族：`PrintedPaper`（纸、印刷格线）、`PaintedInk`（硬边墨线与绘画平面）、`ConcreteSolid`（混凝土/实体块面）。新增材质由现有 URP/Lit 和运行时确定性程序纹理生成，不引入大型依赖、不升级 Unity、不替换管线；三家族有可查询的分类、smoothness 与可测试纹理差异。
5. 统一灯光由独立 `CinematicLightingRig` 在运行时配置：主方向光、补光、黑板/投影焦点、色温与阴影方向来自设计令牌；修改现有 Directional Light 的运行时参数，不新增大量光源，不靠后处理。
6. 垂直切片用现有 `GameLaunchRequest`、`CharacterBuild`、`DialogueRunner`、`GameSaveCatalog`、`PrototypeSceneBootstrap`；新增测试驱动/捕获驱动只调用公开真实动作（按钮 `onClick`、档案 `Confirm`、Inspectable `Inspect`、保存/读取 API），不硬编码假剧情状态，不手改 Inspector 数据。
7. 作者已确认正式对白/叙述不改；界面新增未审定文字必须带「【界面占位 · 待作者审定】」或明确写在文档里；资产来源写入 `docs/ASSET_PROVENANCE.md`。

## 4. 预计范围与验收门槛

- **P0 必做**：统一设计系统；主菜单/角色创建/对话/暂停设置视觉升级；教室三材质家族与统一灯光；垂直切片 PlayMode 测试；设计系统/交互/存档读取回归；真实 Player/Game View 捕获 CI 与截图或连续帧；中文开发记录与中文 PR。
- **P1 尽量做**：固定镜头构图回归、Q/N/主角镜头与导入整合检查、三分辨率真实画面检查、连续帧/视频、长文本和中文裁切检查。
- **明确边界**：不修改 Godot 仓库；不复制 PR #196/#200 实现/资产；不改正式剧情文本；不升级 Unity/URP；不引入大型依赖；不静默回退 Q；不为 IK 炫技加系统；不伪造截图/测试结果；不自行合并 PR。
- **画面成功标准**：打开游戏后的主菜单、角色档案、教室、Q 对白、检定、暂停画面必须能并排看出同一视觉身份和明显非默认 Unity 模板的升级；教室不再是灰盒观感，人物仍以现有源资产和面部细节呈现。若只能交付代码和报告而画面无变化，视为未达主要成功标准。

## 5. 阶段一结论

系统比「纯 UI 原型」完整得多：前端、存档、五属性、对话图、检定、教室、角色、固定镜头、字体与离线门均真实存在。主要缺口不是再造功能，而是统一视觉语法、把已有系统产品化、补端到端与真实运行证据。依据用户要求，本审计完成后立即进入实施，不停下等待批准；实施过程持续更新 `docs/VISUAL_IDENTITY_DEVELOPMENT_LOG.md`。
