# 五属性与沉浸式对话纵切片实现说明

## 范围与依据

对应 GitHub Issue #10：五属性角色构建、焦点对话、长文本流和一次属性检定。本地分支起点为 `c62f73b`，实现依据为已合并 PR #11（commit `cd4ad6fdc68a3e82d55eed9cbeefd6596ff20a65`）中的 `docs/CORE_GAMEPLAY.md`。设计约束：每项基础值 1、7 点自由分配、初始上限 5；新增的序章开场台词取自作者在 Where Is School 中的现行 `q_wake` 对话并逐字保留，未覆盖的序章文本仍是待审占位内容；检定失败有可继续的结果；主观想象不作为客观事实。

此分支还承接 Issue #3 的视觉校准任务：将 PR #5 的校准场景构建器纳入当前分支，并在共享角色工厂中增加两名原创程序化 3D 学生。人物只借鉴用户 Drive 参考中的低饱和色块、柔和比例与剪纸环境感，不导入/照搬参考模型、贴图、角色姓名或具体造型；校准场景仍需在 Unity Editor 中生成和视觉验收。

## 架构

- `PostSchool.Character.CharacterBuild` 独立拥有五属性、点数预算、基础值和上限规则；UI 不能直接改内部数值。
- `AttributeCheckResolver` 实施可重复的阈值判定（属性值大于等于目标即达成），不掷随机骰。规则明确、可单测；它是原型规则，不宣称为最终数值设计。
- 现有 `DialogueScript` / `DialogueRunner` / `StoryState` 继续分别拥有 JSON 数据、图运行与客观/回忆标记。选择项可声明 `checkAttribute`、`minimumValue` 和 `failureNext`；`next` 是达成分支。旧无检定构造函数及普通对话图保持兼容。
- `CharacterSheetView`（取代上一轮的 `CharacterCreationView`）和 `DialoguePresenter` 是独立的 UGUI 呈现组件；属性面板的设计与验收说明见 `docs/CHARACTER_SHEET_UI.md`。对白、选项和叙述以单一可滚动长文本流呈现在屏幕右侧，不使用气泡；字号可调。`PrototypeSceneBootstrap` 负责序章接线、存档快捷键、暂停/恢复 `Time.timeScale` 与已有移动/交互组件。
- 属性面板的全部文案、叙述与声音标题都在 `Assets/Resources/CharacterSheet/character_sheet_text_placeholder.json`，标为待作者审定；面板中的纸、胶带、铅笔圈等图形由 `SheetGraphic` 程序化生成，未引入贴图或字体文件。
- `Assets/Resources/Dialogue/classroom_opening.json` 收录经作者明确要求复用的 `q_wake` 开场摘录；台词与选项逐字保留，原 Godot 旗标和镜头效果未移植。其余序章新增对白仍待作者编写。
- 开场先让带头部、双臂和双腿枢轴的临时主角灰盒趴在新建课桌上，再以程序化变换动画逐步起身；Q 从教室过道走到桌边，带轻微摆臂、起伏与偏摆，停下后才开始首句对白。这是原型 Transform rig/动作，不是骨骼蒙皮或最终 Humanoid rig。
- `PostSchool_Prototype.unity` 挂载启动组件。教室由 Bootstrap 构建；主角与 Q 是 `SkinnedCharacterBuilder` 生成的**真骨骼蒙皮角色**（19 骨、手写关键帧、无导入资源），不是最终美术。
- `PostSchool.Persistence.PrototypeSaveStore` 提供离线 JSON 存档；当前写入 schema 2（五项属性、成长、技能、洞察、客观 flag 与回忆 flag），仍兼容读取 schema 1，通过临时文件替换正式文件。**本轮正式游戏外壳落地后**，F5/F9 与主菜单／暂停页的三个记录位都改为写 `Application.persistentDataPath/Saves/slot-01.json` 至 `slot-03.json`；旧 `prototype-save.json` 首次运行时非破坏性复制到 01 号位。场景内仍可用 F5 保存、F9 读取；拒绝不兼容版本/非法数据且先验证整个快照。读档后面板通过 `RefreshFromModel()` 重建显示、通过 `SetFeedback()` 复用页脚提示；设置另存 `front-end-settings.json`。对白节点、对白历史、场景位置和角色坐标不在存档范围内，详见 `docs/FRONT_END_UI.md`。

## 已检索与复用

实际搜索/检查命令：

- `git status --short --branch`、`git log --oneline -12`：工作树干净，分支基于 `c62f73b`。
- `gh issue list --state open --limit 100`、`gh pr list --state open --limit 100`：Issue #10 与 #3 开放；Issue #3 已有开放 Draft PR #5；Issue #10 无开放 PR。
- `gh pr view 11 --json ...` 与 `gh api repos/BrainEno/Post-School/contents/docs/CORE_GAMEPLAY.md?ref=main`：PR #11 已合入远端 main，读取了其核心玩法依据；当前 checkout 的旧基线尚未包含这份文档。
- `find Assets -maxdepth 5 -type f | sort`、`rg -n "class (DialogueRunner|DialogueScript|StoryState|PlayerMovement|PlayerInteractor)|Attribute|Stat|Choice|Condition|Effect|InputAction" Assets/Scripts Assets/Tests Assets/Data Assets/Scenes docs`：找到现有 `DialogueRunner`、`DialogueScript`、`StoryState`、`PlayerMovement`、`PlayerInteractor`、`Inspectable`、`FollowCamera` 及其 EditMode 测试；此前未找到属性/UI/存档实现。
- 本次新增存档前执行 `grep -RInE 'persistentDataPath|JsonUtility|File\.Write|File\.Read|TryRestore|CopyValues' Assets/Scripts Assets/Tests docs --exclude='*.meta'`、`find Assets/Tests -maxdepth 4 -type f -print | sort`：命中现有 `JsonUtility` 仅用于对白 JSON、现有核心类型和 EditMode 测试；未命中 `persistentDataPath`、文件存档或恢复 API。
- 阅读 `AGENTS.md`、`docs/AGENT_PROTOCOL.md`、`docs/PROJECT_RELATIONSHIP.md`、`docs/PORTING_MATRIX.md`、`docs/UNITY_TECHNICAL_BASELINE.md`、`docs/PROTOTYPE_ROUND1.md`、产品/叙事/视觉参考，以及现有场景、Input System actions、asmdef 和 CI 检查器。

复用决定：存档复用现有 `CharacterBuild`、`StoryState` 作为状态所有者，借用项目已有 Unity `JsonUtility`、`Application.persistentDataPath` 与 Input System；新增单一 `PrototypeSaveStore` 是因为此前无存档 API。不另建角色/故事状态副本，不增加包依赖，也不将对白执行位置/历史误认为已持久化。

## 验证状态

- 静态 Unity 项目树检查：`python3 tools/check_unity_project.py --check`。
- 检查器自身的 Python 判定测试：`python3 tests/ci/test_check_unity_project.py -q`；涵盖对白节点图的引用与结构检查。
- EditMode 测试已更新以验证 `q_wake` 摘录、原文关键句、三种醒来回应及分支可达性；本轮环境没有 Unity 6000.3.29f1，因此 C# 导入/编译、EditMode、Play Mode 均未运行。
- 需要在锁定版本 Unity Editor 人工确认：主角趴桌/起身动作、Q 走近的路径和步态、对话开始时序、右侧连续滚动文本、中文字体、布局/点击、暂停恢复和原有交互范围。没有提交未经运行的截图或视觉通过声明。

## 开场教室与主角（本次追加）

教室不再由 `PrototypeSceneBootstrap` 硬编码生成：布局唯一真源是 `Assets/Resources/World/classroom_layout.json`，运行时由 `Assets/Scripts/World/ClassroomBuilder.cs` 装配（24 套桌椅、黑板、讲桌、2 窗 2 门、4 盏吊灯、地面粉笔圆、悬空桌与下沉椅、粉笔与墙面手绘线），颜色收在 `ClassroomArtPalette`，材质统一由 `WorldSurfaceLibrary` 创建与释放。主角与 Q 换成 `SkinnedCharacterBuilder` 的蒙皮造型（共用 19 骨骨架、7 头身、窄肩成年胸廓、外套配校衫、脸部错位裂缝、红袖标），序章起身由 `HumanoidClips.WakeFromDesk` 驱动、站立待机由 `StandingIdle` 循环接管，Q 走路用 `WalkCycle`。原来的五个枢轴协程与 `ProtagonistIdleMotion` 已删除。原来的 14 槽 `MaterialAt` 调色板、`BuildProtagonistPoseRig` 与 `CreateDesk` 已删除。

新增静态验收：`tools/check_unity_project.py` 增加 `check_classroom_layout`，把 `ClassroomLayout.Validate` 的规则（24 座、2 窗、2 门、开口不出墙不入角、门不撞黑板与主角桌、主角桌前 0.70 m 站位）在 CI 里复算一遍；`docs/images/classroom-plan-proof.js` 从同一 JSON 画平面与正立面，供人眼复核。完整说明见 `docs/CLASSROOM_ART.md`。

## 幕布、缺失的前墙与门外六米（本次追加）

教室的前墙**不再是一面墙**：`frontWall.exists = false`，整面由一幅 12.4 m 宽（正好等于房间面宽，两角不留天光缝）、3.42 m 高、垂到地面的幕布（`ClassroomBuilder.BuildFrontCurtain`，26 折）代替，`BuildCollision` 只给后/西/东三面墙加碰撞。幕布是可交互物品（propId `front_curtain`），由 `CurtainScene` 驱动：**先观察（感知 ≥ 2）**或**直接走出去（体魄 ≥ 4）**；观察过后体魄阈值降到 3，代价是按 `8% + (感知−1)×10%` 的概率腿软，腿软仍落在集装箱上但是摔的。门外是 `DuskCityBuilder` 生成的黄昏街道（六条天空色带、落日、五栋楼、晾衣绳 8 件、蓝色集装箱 6 × 12 × 2 m），教室地面在街面上方 4.2 m，**落差 5.7 m**。

两扇窗按 `treatment` 区分：`window_west_north`（沿墙 11.0）是裸窗，看得到黄昏和别人的晾衣绳；`window_west_south`（沿墙 7.0）被同一块布遮住，同样垂到地面——遮住的窗是缺失墙的伏笔。这条解释（"前"取出口侧）若与作者本意不同，只需改这两个字符串。

判定规则在 `World/CurtainFallRules.cs`（纯函数，注入随机委托），CI 侧新增 11 条前墙/落差/晾衣绳规则；离线校样 `docs/images/curtain-scene-proof.png` 由 `tools/curtain_scene_proof.py` 从同一 JSON 画出，**第一次运行就抓出"落差被算成 0.9 m"的真实缺陷**。仍未运行：Unity 编译、EditMode/PlayMode、实际观感。

## N：代课老师（本次追加）

`FigureRole.TeacherN` 是第三个角色，与主角/Q 共用同一套 19 骨骨架、同一个蒙皮权重场、同一批片段。差异全部在数据里：`HumanoidProportions.TeacherN()` 是 1.650 m / 7.37 头身、肩宽 0.320 m（主角 0.41）、胸深 0.106 m；造型层按 role 分支给出齐耳短发、开衫（下摆过髋不到膝）和本作第一张有完整五官的脸；色阶上她是三人里最亮最冷的一档（开衫灰值 0.645，Q 0.475，主角 0.430），头发则刻意不是最深的（0.300），否则远处三个后脑勺会合成同一个剪影。

姿势与片段：`HumanoidPoses.TeacherAtPodium()` 站定、双手落在讲台台面（1.02 m + 0.07 m 台板）上；`HumanoidClips.TeacherAtPodiumIdle()` 是 3.6 s 循环，点头（0.7 s）→ 右手翻名册（2.0 s）→ 抬头看教室（3.4 s），中间两段空拍比手势本身更长，这就是"手势加不成掌控"的演法。

走位是数据：`classroom_layout.json` 的 `teacher.entryPath`（员工门 → 沿黑板墙 → 讲台后）、`stand`（0, 10.74）、`standYaw = 180`、`entrySeconds = 3.2`（4.51 m，1.41 m/s）。`PrototypeSceneBootstrap.AnimateTeacherEntry()` 只推根节点、腿交给 `WalkCycle`；停下后 0.45 s 转身、切待机片段、`CaptureBaseHeight()`，然后才置 `Objective: teacher_arrived`。交互是根节点上一个 trigger 胶囊 + `Inspectable`，和 Q 同一套入口；`_conversationTarget` 仍是 Q，N 用自己的两个 `DialogueRunner`。

对白路由：序章未结束 → 序章（Q）；之后看 `Recollection: n_first_class_heard` → `classroom_teacher_n`（一次）或 `classroom_teacher_n_revisit`（之后每次）。两份 JSON 的 `status` 都是 `owner_authored_excerpt`，**是排演稿，未经作者逐句审定**。

未运行：她的编译、EditMode 测试、进场协程、触发体、动画观感。证明图 `docs/images/teacher-n-proof.png`（`tools/teacher_n_proof.py`）是同一套数学的离线复算，**不是 Unity 渲染**。

## 已知限制

- 属性上限 5 和确定性阈值比较只是原型；没有随机检定、技能树或属性描述文案。
- 临时课堂通过 scene bootstrap 创建 Unity primitive；不代表完成了 Issue #3 的共享视觉语法、场景美术或静态场景组装验收。
- 存档目前只含五项属性与两类 story flag，不恢复对白节点、对白历史、场景位置或 UI 设置；存档版本不兼容时需由未来迁移实现处理。
- 仍无场景转场、文本速度设置、完整可访问性、本地化字体资产和多轮对话 backlog 持久化。
- 只有本次明确授权的 `q_wake` 开场摘录使用作者原文；未复用部分的新增对白/检视文案仍是占位，不是作者最终文本。
- Unity Editor 未运行，场景导入、脚本编译、真实 Play Mode 和视觉体验都尚未验证。本次新增的教室构建器、主角模型与其材质库因此**只经过静态审查与离线平面打样**，未经过编译或观感确认。
- 24 套桌椅现在都有实体碰撞（每张桌一个盒体、每把椅子一个盒体），代价是玩家会被椅子挡住——这是作者要的"真的能撞到东西"，但走位手感未经实测。
