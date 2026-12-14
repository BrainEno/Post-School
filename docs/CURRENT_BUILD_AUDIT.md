# 当前版本系统审查（2026-12-14）

## 范围和结论

审查当前分支 `arena/e25621da-post-school` 的 Unity 项目文件、运行时代码、角色资源、场景与已有自动化检查。项目采用 Unity 6000.3.29f1 / URP；此沙箱没有 Unity Editor，故不能声称完成 Unity 导入、C# 编译、场景运行或视觉验收。静态审查也不能代替游戏内实际体验。

当前成果是具备多系统原型代码和经 Blender 离线制作的角色资产，但并非已验证的完整可发布游戏。最急迫的发布级风险是：**Player 构建中不使用已提交的角色 FBX，而改用程序化替代网格**。这会造成编辑器预览与实际构建角色美术不一致。其次是没有 Unity 端编译/播放验证，因而所有场景、动画和 UI 的运行时结论都应标为待验证。

## 分项审查

### 加点系统与界面

- 创建属性模型在 `CharacterBuild`，UI 在 `CharacterSheetView`；数值规则和 UI 职责已分离，`TryAdjust` 统一执行单点调整限制。
- 创建页已有基础值/上限、剩余点数和交互；`CharacterDossierView` 是开场后角色成长档案，使用独立的草稿确认/撤销流程。
- 近期已发现并由另一个未合并 PR #45 处理的创建页问题：原先无法单独减回一点，键盘与 README 操作说明不一致。本分支没有包含 PR #45 的提交，不能据此宣称当前分支已修复。
- UI 布局、可读性、键鼠操作和输入冲突仍未通过 Unity 实机验证；文档亦明确记录没有截图和 Editor 验收。技能规则与多项描述仍为待作者审核占位，不应作为作者最终文本发布。
- 结论：逻辑结构有基础，完善度未达到“已验收”；创建页逐点减配是明确的已知缺口（现有 PR #45 正在处理）。

### 人物模型、骨骼和动画

- 三个角色都有 Blender 源文件和 FBX：主角、Q、N；离线角色流水线、骨骼表、比例、蒙皮权重、材质槽、UV 与 FBX 导入修正均有代码/测试覆盖。资源是具有三维网格和蒙皮骨骼的模型，并非全为 2D 立绘。
- 代码使用 26 骨骼程序骨架，并有 `HumanoidAnimator`、步态配置及脸部动画相关实现；已有 EditMode 测试关注骨架、网格权重、动画片段和步态行为。
- **严重：角色 FBX 只通过 `#if UNITY_EDITOR` 的 AssetDatabase 路径加载。Player 构建回退到程序化网格。** `docs/CHARACTER_PIPELINE.md` 明确记录此行为，`SkinnedCharacterBuilder.Create` 的实际条件编译也确认这一点。程序替代体仍可蒙皮，但它不是已审阅的角色资产；运行构建不能代表当前 FBX 角色外观。
- 现有动画片段由代码生成/驱动，不等价于经 Unity Humanoid Avatar 验证的生产动画。骨骼绑定具备静态测试，但 Unity importer 对 FBX 的骨骼映射、播放时变形、脚底滑动、穿插及表情表现均未在 Editor 或真实构建中验证。因此不能宣称全部动画正确、绑定无问题。
- 建议优先解决正式构建加载已审阅模型的资源路径（如生成并纳入 Resources 的 Unity 运行时资产或显式构建资产清单），再加入 Player 构建回归验证；不要把 Editor-only FBX 导入误当成最终交付方案。

### 环境与关卡美术

- 项目是 Unity 3D URP 场景，教室、校园外壳和城市/窗外由 Unity 网格/材质构建器组成；有校准、固定镜头、纸面材质、轮廓和可读性相关离线检查。
- 美术方向文件明确要求拼贴、材质层级、具体校园物件和有意构图，而非泛化恐怖或随机装饰。现有文档同时把校园外壳标为原型数据/未审阅；关于场景是否符合要求不能只凭离线图或静态几何测试定论。
- 自动化证明覆盖投影/离线模型视图的约束，不覆盖 Unity 实时照明、材质、镜头运动、空间可导航性、碰撞、交互识别和目标硬件性能。必须在 Unity 中实际打开场景走查。
- 结论：资产与风格方向有基础，但环境是否达到视觉目标尚未验收；不是“已完成的最终美术”。

### 项目可运行性与质量门

- 当前主场景为 `Assets/Scenes/PostSchool_Prototype.unity`；自动化检查包含校园模型、角色离线证明、步态、材质和资源索引等。
- Unity Editor 不在本环境，不能完成 pinned Editor 下 C# 语义编译、Unity 资源导入、EditMode/PlayMode、Player 构建或现场游玩。
- Python CI 测试：`PYTHONPATH=/tmp/post-school-audit-deps python3 -m unittest discover -s tests/ci -p 'test_*.py' -v`，324 项通过、1 项跳过（缺少 matplotlib）。依赖只安装到临时目录。`python3 tools/check_unity_project.py --check` 通过（549 个跟踪文件，400 个 Assets 文件）。
- 这组结果只证明对应 Python 检查通过，不证明 Unity 游戏端通过。

## 严重度与建议次序

| 优先级 | 风险 | 证据 / 影响 | 建议处理 |
|---|---|---|---|
| P0 发布阻断 | Player 不加载提交的角色 FBX | `SkinnedCharacterBuilder.Create` 在非 Editor 分支只走程序网格；玩家看到的不是编辑器角色模型 | 独立任务建立运行时可加载资产路径，并以 Player Build 验证三角色网格、材质、绑定和动画 |
| P1 验收阻断 | Unity 端从未编译、运行和视觉检查 | 无法排除导入错误、场景破坏、动画实际异常及 UI 不可用 | 在 Unity 6000.3.29f1 执行导入/编译、EditMode/PlayMode、Player 构建及逐项手测 |
| P1 体验 | 创建属性加点原先不可逐点撤回 | 当前分支之外的开放 PR #45 对应修复 | 合并后确认单点减配边界、预算、键鼠路径与视觉反馈 |
| P2 内容/视觉 | 占位技能文案、未经审阅的校园/角色视觉 | 文档将其标记为草稿或未审阅 | 作者审定文本与视觉基准，未审定前保留占位标识 |

## 已检索与复用

- `git status --short --branch && git log -1 --oneline`：工作树初始干净，当前分支处于指定活动分支。
- `gh pr list --state open --json number,title,headRefName,body`：发现 PR #45（创建页单点减配）；其分支与本工作分支不同，未擅自修改/合并。
- `rg -n "class CharacterBuild|TryAdjust|class .*Animator|SkinnedMeshRenderer|AnimationClip|FBX|EditorOnly|CharacterDossier" Assets/Scripts Assets/Tests Assets/Resources`：命中现有属性模型/UI、角色蒙皮构建、动画器和专项测试；无需另建平行点数或动画系统。
- `find Assets -type f \( -iname '*.fbx' -o -iname '*.blend' -o -iname '*.anim' -o -iname '*.controller' -o -iname '*.prefab' -o -iname '*.unity' \)`：发现三角色 Blender/FBX 及单个原型场景；没有动画控制器或角色 Prefab 资产。
- 阅读 `AGENTS.md`、`docs/AGENT_PROTOCOL.md`、`docs/PROJECT_RELATIONSHIP.md`、`docs/PORTING_MATRIX.md`、`docs/UNITY_TECHNICAL_BASELINE.md`、角色流水线、成长和 UI 文档、美术方向文档；遵循 Unity 版本、作者文本与资源权利约束。

## 限制与下一步

该审查提交的是问题登记与优先级，不把静态判断包装成 Unity 运行结果。首要工程任务建议为 Player 角色资产路径，但它需要 Unity Editor/Player Build 作为关键验收条件；在缺少 Editor 的沙箱里贸然生成并声称完成该修复会制造未经验证的交付。下一步应在可用的 Unity 6000.3.29f1 环境推进此 P0 项，并按本报告的验证条件证明其效果。
