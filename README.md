# Post School

**Post School** 是《Where Is School》的 Unity 实验版本：一个以探索、环境观察和文学对白为主的叙事游戏原型。它与 [Godot 版本](https://github.com/BrainEno/where-is-school)并行开发，不会替代或破坏原项目。

> **如果你是第一次使用 Unity：从「第一次打开并运行」开始，按步骤操作即可。** 不需要先写代码，也不需要先生成视觉校准场景。

## 项目现在是什么状态？

- **引擎：** Unity Editor `6000.3.29f1`（revision `96d2fe17529c`），使用 Universal Render Pipeline（URP）。请不要自行升级 Unity 版本。
- **当前可运行入口：** `Assets/Scenes/PostSchool_Boot.unity` 是构建设置中的第一个场景：先显示加载页，再进入主菜单；从「开始新游戏 / 读取记录」异步载入 `Assets/Scenes/PostSchool_Prototype.unity`。后者仍按原名列入构建设置，PlayMode 测试与只想直接看教室的人可以单独打开它。本指南先带你在 Editor 里从 Boot 场景运行，不要求先生成独立游戏安装包。
- **正式游戏外壳：** 加载页、主菜单（继续／开始新游戏／读取记录／设置／退出）、三个记录位、游戏内暂停页（继续／保存游戏／读取记录／设置／返回主菜单）、可持久化的字号／音量／画质／全屏／分辨率／固定机位／加载提示，以及旧单文件存档的非破坏性迁移。菜单层级借鉴文学 RPG，但底图、登记簿卡片、色彩、中文占位文案与 UGUI 实现均为本项目原创；详见 `docs/FRONT_END_UI.md`。
- **目前能体验：** 教室原型、主角从课桌醒来的程序化动作、Q 走近主角、序章对白（面板打开时会**硬切到 Q 的肖像机位**，头约占画面 1/3；正文用随包分发的 OFL 中文黑体 `NotoSansSC_400Regular`，面板第一行不再被上沿切半行）、教室内移动与简单互动（走到黑板前、讲台边、西窗与幕布下时会**硬切到四个作者机位**之一）、五项属性分配，以及原型存档/读取。`Paper/Wainscot/Curtain/Blackboard` 四面已乘上本仓库自绘的纸面贴图（`Assets/Resources/Art/`，由 `tools/texture_forge.py` 生成），四个角色的 Skin / Hair / Coat / Shirt 另乘各自的四张图集（`char_skin / char_hair / char_coat / char_marks`，每个身体部位取自己那块格子），其余面仍是色板纯色——这是美术方向要的空，不是漏做。
- **阶段定性：** 2026-11-29 业主把项目从"第一个原型"改判为**垂直切片**（见 `docs/VISUAL_FIDELITY_PLAN.md` §四），因此贴图与镜头这类"最终美术方向上的东西"允许推进；但**教室仍是程序化生成**，主角/Q/N 已有原创 3D FBX 与运行时资产（B 仍是想象中的程序化角色），这些都不是已通过业主观感验收的成品美术，也不是完整游戏。Editor 与 Player 现在共用从 FBX 导出的 `Assets/Resources/Character/Figures/*.bytes`；见 `docs/CHARACTER_PIPELINE.md` 与 `docs/SYSTEM_AUDIT_RUNTIME_FIGURES.md`。序章中只有已获作者授权的 `q_wake` 摘录是作者原文，其余未完成对白或物件说明可能是明确标记的占位文案。
- **验证边界：** 自动化静态检查、Python 检查器测试、Q 绑定/IK 离线门、九条画面门（`--audit` 贴图与角色图集审计 / `portrait_framing_check` 肖像承诺 / `fixed_shot_check` 镜头有没有挣到像素 / `detail_legibility_check` 像素预算与薄标记台账 / `shell_legibility_check` 教室之外那些标记在玩家机位与图纸上的像素 / `gait_check` 走法与速度对不对得上 / `character_detail_budget` 每块图集格子值多少像素 / `dialogue_panel_check` 面板自己的矩形 / `font_provenance_check` 随包字体还是不是上游那份；都是**离线算出来的性质**，不看观感）与 Unity Editor 中的实际游玩是不同层级。报告结果时请说明具体跑了哪一种；没有打开 Unity 实测时，不要说 Unity 编译或游戏运行已通过，也不要说画面观感被接受。

## 第一次打开并运行（推荐）

### 1. 安装 Unity Hub 和指定版本

1. 安装并打开 **Unity Hub**，登录 Unity 账户。
2. 在 Hub 的 **Installs（安装）** 页面安装 **Unity `6000.3.29f1`**。如有模块选择，Windows 开发者可按需要安装 Windows Build Support；仅在 Editor 中游玩时不必先构建 Windows 程序。
3. 不要用其他 Unity 版本打开后保存项目，也不要点击升级/迁移项目的确认按钮。如果 Hub 提示项目版本不匹配，请先停止并确认安装的是上述精确版本。

### 2. 用 Unity Hub 添加仓库根目录

1. 获取本仓库到本机（例如用 GitHub Desktop 克隆，或下载后解压）。
2. 在 Unity Hub 的 **Projects（项目）** 页面选择 **Add / Add project from disk**。
3. 选择仓库最外层的 `Post-School` 文件夹，也就是同时能看到 `Assets`、`Packages`、`ProjectSettings` 和 `README.md` 的那一层。**不要只选 `Assets` 文件夹。**
4. 在项目列表中确认它使用 Unity `6000.3.29f1`，然后打开项目。
5. 首次打开会导入资源、编译脚本并解析包；耗时较久或短暂卡顿可能是正常的。等待 Unity 编辑器完成加载，不要在导入期间强制关闭。

### 3. 打开游戏场景并进入 Play Mode

1. 在 Unity 的 **Project** 窗口中打开：`Assets/Scenes/PostSchool_Boot.unity`（构建设置中的第一个场景）。
2. 点击编辑器中间的 **Game** 标签页，确认 Game 视图可见。推荐使用 `16:9` 或 `Free Aspect`。
3. 点击 Unity 窗口上方中央的 **▶ Play** 按钮。
4. Game 视图先出现「课室登记簿」加载页，随后是主菜单；点「开始新游戏」、选择一个空记录位，再等第二段加载页把教室打开。主角从课桌醒来、Q 走近，数秒后对白界面出现。第一次运行脚本编译或场景加载较慢时请多等一会儿。
5. 结束体验时，再点击一次 **▶ Play** 停止游戏。**停止 Play Mode 会丢弃本次运行中未保存的场景编辑改动**；不要在 Play Mode 中把临时运行状态当作场景编辑结果保存。

> Unity Editor 中的 **Play Mode 就是当前最直接的游戏实测方式**。目前不需要命令行启动，也不需要先创建 `.exe`。若要生成独立构建，请先确认当前构建目标和资源状态；构建流程尚未作为本指南中的已验证步骤。

## 游戏操作：照着走一遍

开始前先用鼠标点一下 **Game** 视图，让它获得键盘焦点。对白和属性面板用鼠标点击；移动和互动用键盘。

| 阶段 | 怎么做 | 预期看到什么 |
|---|---|---|
| 启动 | 点击 Play，先观察加载页；在主菜单点「开始新游戏」并选一个记录位 | 先看到加载进度与项目占位提示，再进入教室开场 |
| 主菜单 | 点「读取记录」可看三个记录位；「设置」可改字号等；「退出游戏」只在 Player 中真正退出 | 记录卡显示真实存档摘要；覆盖非空记录位需要二次确认 |
| 开场 | 进入教室后先观察，不需按键 | 主角从桌上醒来，Q 主动走近，然后开启对白 |
| 阅读对白 | 点击右侧的「继续阅读」；到选项时点击其中一项 | 叙述和对白连续显示在屏幕右侧滚动区域，不是对话气泡 |
| 调整字号 | 对话时点击 `A−` / `A+`；可在右侧对白区域滚动查看 | 文字大小变化；历史内容在同一文本流中滚动 |
| 创建角色 | 对话结束后，在左侧属性面板点击各项的 `+` / `−` | 五项属性：体魄、精神、智性、感知、想象。每项起始为 1，共分配 7 点，每项上限为 5；点数用完后点「开始」 |
| 移动 | 在 Game 视图获得焦点后按 `W A S D` 或方向键 | 主角按摄像机方向移动 |
| 互动 | 走近人物或物件；看到左下角提示后按 `E` | 与 Q 或附近占位物件开始对话/查看；当前互动内容仍有占位项 |
| 调整字号 | 对话时点击 `A−` / `A+`；也可在主菜单或暂停页的「设置」里调整 | 文字大小变化；选择写入本机设置文件，下次启动仍生效 |
| 暂停与设置 | 教室里按 `Esc` | 暂停页可继续、保存、读取、设置或返回主菜单；对白／角色表／幕布开启时 Esc 仍归原界面 |
| 保存 / 读取 | 暂停页选「保存游戏 / 读取记录」，或正常游戏状态下按 `F5` / `F9` | 写入／读取当前记录位；只恢复本版本支持的角色与故事标记，不恢复对白阅读位置/历史或场景位置 |

三个记录位写在 `Application.persistentDataPath/Saves/slot-01.json` 至 `slot-03.json`，设置写在同目录上一层的 `front-end-settings.json`；都不保存在仓库目录。首次运行会把旧的 `prototype-save.json` 复制到 01 号位并保留原文件。首次按 `F9` 前要先有可读取的存档；读取失败时看屏幕提示和 Console。要重新测试整个开场，可停止 Play Mode 后再次点击 Play，或从主菜单再开一局。**不要预期存/读档能恢复当前对白滚动位置、角色坐标或镜头。**

## 怎么测试：建议顺序

请区分「自动化检查」和「人工实测」。新手第一次可以只完成 A、B 两组。

### A. 每次改动后的快速静态检查（无需安装 Unity）

在仓库根目录打开终端：

```bash
python3 tools/check_unity_project.py --check
python3 tests/ci/test_check_unity_project.py -q
python3 tools/texture_forge.py --audit
python3 tools/portrait_framing_check.py --height 1080
python3 tools/fixed_shot_check.py --height 1080
python3 tools/detail_legibility_check.py --height 1080
python3 tools/shell_legibility_check.py --height 1080
python3 tools/gait_check.py
python3 tools/character_detail_budget.py --height 1080
python3 tools/dialogue_panel_check.py
python3 tools/font_provenance_check.py
python3 tools/runtime_figure_check.py
python3 tools/q_binding_ik_check.py
python3 tools/visual_identity_check.py
```

Windows 上如果 `python3` 命令不存在，可尝试：

```powershell
py -3 tools/check_unity_project.py --check
py -3 tests/ci/test_check_unity_project.py -q
py -3 tools/texture_forge.py --audit
py -3 tools/portrait_framing_check.py --height 1080
py -3 tools/fixed_shot_check.py --height 1080
py -3 tools/detail_legibility_check.py --height 1080
py -3 tools/shell_legibility_check.py --height 1080
py -3 tools/gait_check.py
py -3 tools/character_detail_budget.py --height 1080
py -3 tools/dialogue_panel_check.py
py -3 tools/font_provenance_check.py
py -3 tools/runtime_figure_check.py
py -3 tools/q_binding_ik_check.py
py -3 tools/visual_identity_check.py
```

第一条检查 Unity 项目文件/资源结构，第二条测试这个检查器本身，第三条审计 `Assets/Resources/Art/` 里的纸面贴图是否仍在美术约束内（硬边、不改变色相、确实有墨），从这一轮起同一条命令还审计角色图集：`CharacterUvAtlas.cs` 写下的格子必须互不重叠、铺满那四张 `char_*.png`、每块有墨且邻块分得开，第四条算对白肖像机位是否兑现"头 ≥ 300 px"的承诺，第五条查 `classroom_layout.json` 里那四支探索期固定镜头——机位摆得下、地板踩得到、而且**比跟随机位多拍到像素**（`--map` 会把平面图打在终端上），第六条算"教室里手写的标记在真实镜头下有几个像素"：低于 1 px 直接失败，**1–3 px 也直接失败**，除非 `classroom_layout.json` 的 `legibility.exemptions` 台账为那一处写明了它靠哪支镜头挣回可读性——台账会被复查（标记要真在那支镜头的画面里、要真达到 3 px、声明的毫米数要与 `Box` 里的数一致），所以"薄"是一个必须写下理由、且会过期的决定，不是永久身份。这条门还自己读 C#：`Mathf`、`(float)` 强转、方法内的常量局部量、`foreach (var door in layout.doors)` 的每条记录（取最小值＝**下界**）与 `cond ? a : b`（取较小分支）都算，`Ring(...)` 的弦长按构造式反推、构造式一改就整批点名；下界只准定尺寸、不准定位置。目前 95 行被量、1 处（`WallSegment`，尺寸与位置都来自这个方法看不见的参数）仍写明"只有 Unity 能解"、5 处只碰不画的碰撞盒被点名排除。第七条查三个角色的走法：步幅×步频必须真的等于它自称的速度（差值就是脚底打滑的毫米数）、支撑脚必须落地、三个人的走法在跟随机位的最近距离上要差得出像素、主角的手臂摆幅必须锁在契约里（`手臂摆动幅度很小`）。第八条把这套预算搬到角色身上：每块图集格子按 `pitch x span` 换算成毫米，再投到"看得见那块布"的机位上——不到 3 px 的墨必须在 `legibility.characterRegions` 台账里写明它靠哪支镜头挣回可读性（同样会被复查），而贴图不能被拉伸成一屏一个 texel 的方块。第九条量校园外壳——教室以外的全部东西（翼片、窗带、悬空楼板、门廊、铺地划线）第一次有了自己的像素门。`tools/shell_legibility_check.py` 不另算一套几何：`CampusShellBuilder` 会造的每一块都由 `tools/shell_model.py` 从同一份 `campus_shell.json` 推出来（213 块、15 个家族），画那两张 `docs/images/campus-shell-*.png` 的命令读的也是它，所以图与门不可能各算一套；推出来的公式是否还是 C# 里那一条，由文件里 37 行被钉住的原文逐行核对。每块标记的“中軸”被投到四组读者上：跟随机位、四支作者写死的固定镜头（镜头是矩形，站在机位旁边但不在画面里的不算）、图纸上真画出来的四个透视（像素预算取自图纸自己声明的幅面、dpi 与格子间距，再乘上它确实裁剪这一点）、以及按声明比例尺算的总平面。玩家机位看得清的只有 4 个家族；只在纸上看得清的 10 个必须登记在 `campus_shell.json` 的 `legibility.exemptions` 台账里，登记时要写它靠哪张图挣回可读性、毫米数会被重新量一遍；谁都不到 3 px 的那一个家族（60 mm 的铺地划线）只能引用一条业主已经批准过的“不可能”（`grid_without_ground`）才能立案，而台账一过期——标记被加粗、图不再画它、引用的不是这一族的来源——就 FAIL。这条门通过只表示这些性质成立，**不表示** Unity 里的画面被谁看过。第十条量对白面板自己的矩形：第一行与最后一行都必须整个落在面板内，行距取自随包字体的垂直度量——把 `--height` 换成 566 应如实 FAIL，这条门靠这个失败才成为门。第十一条守唯一随包分发的第三方素材：OFL 中文字体的字节必须是上游发布的那份（sha256）、许可文本必须在且未改、`fsType` 必须允许嵌入、本轮台词用到的字必须在覆盖表里。第十二条 `python3 tools/runtime_figure_check.py` 不需要 Unity/bpy/numpy：它从三份已提交 FBX 重新推导 Player 构建要加载的运行时角色资产，核对源 SHA-256、几何摘要、CRC、26 骨骼、权重/UV、高度、正面 winding 与逐字节可复现；FBX 改动后要重跑 `python3 tools/character_pipeline/export_runtime_figures.py --write` 并提交 `.bytes`。第十三条 `python3 tools/q_binding_ik_check.py` 单独核验 Q 的权重镜像、解剖链顺序、FK 静止段对齐与 clips 骨骼名，并如实报告当前没有 IK 求解器（详见 `docs/Q_BINDING_IK_AUDIT.md`）。看到退出状态为成功且十五条都通过，只表示上述检查通过，**不等于** Unity 已经成功编译或运行，更**不等于**画面观感被接受。贴图与镜头的观感必须由业主在 Editor 里看：`python3 tools/texture_forge.py --preview docs/images/paper-world-sheets.png` 可以重画那张对照图；`python3 tools/skinned_figure_preview.py --uv docs/images/character-atlas-uv.png` 重画角色图集那张（左列格子、右列已提交的 PNG，两圈框重合才说明翻转没错，需要 matplotlib）；`python3 tools/campus_shell_proof.py docs/images` 重画校园外壳那两张（总平面与四格透视，需要 matplotlib；这台机器上若没有中文字体，图里的中文标签会变成方框，那是这台机器的问题不是图纸的问题——所以不要在装了字体之外重新生成并提交它们）。第十四条 `python3 tools/q_binding_ik_check.py` 与第十五条 `python3 tools/visual_identity_check.py` 分别守 Q 绑定/IK 的如实结论，以及三套 UI 工厂、单字重字体和教室三材质家族没有退回各自硬编码；后者不检查画面观感。真实 Player 截图另由 CI 的 `visual-capture` 作业产出，`py -3 tools/visual_capture_check.py --dir VisualCaptures` 只在三份捕获产物已存在时验证来源、分辨率与清单，详见 [docs/VISUAL_CAPTURE.md](docs/VISUAL_CAPTURE.md)。这些通过只表示上述检查通过，**不等于** Unity 已经成功编译或运行，更**不等于**画面观感被接受。

### B. 在 Unity 里人工试玩（验证画面和真实操作）

每次完成一个功能或修 bug 后，至少检查与改动相关的路径。新手可按这一整条路径走一次：

1. 打开 `PostSchool_Boot.unity`，确认 Console 没有红色错误；Play 后先看加载页与主菜单。
2. 从主菜单开始新游戏并选空记录位，确认第二段加载页不中断；进入教室后主角起身、Q 走近，右侧对白出现。
3. 继续对白、选择一个选项，确认按钮可点且文字能滚动。
4. 完成属性分配，确认点数归零后能开始；未分配完时不应能开始。
5. 用 WASD 移动，靠近 Q 或一个占位物件，按 E，确认触发相应反馈。
6. 进入可移动状态后按 `Esc` →「保存游戏」，选一个记录位；从暂停页「读取记录」或主菜单「读取记录」核对恢复结果。完整存档会直接进入可移动状态，不会重放从课桌醒来的片段。`F5` / `F9` 仍作用于当前记录位。
7. 回主菜单打开「设置」，改一次对白字号并重新进入教室，确认 A−/A+ 与设置页显示同一个值。
8. 停止 Play Mode，再重新运行，确认开场可重复。

这是**手工检查清单**，不是本项目已经全部通过的证明。遇到问题就记下失败的步骤，并按「遇到问题时怎样排查」收集信息。

### C. Unity EditMode 自动化测试

这些 C# 测试要由指定版本 Unity 运行：

1. 在 Unity 菜单选择 **Window > General > Test Runner**（部分布局可从 Window 菜单搜索 Test Runner）。
2. 在 Test Runner 选择 **EditMode**。
3. 点击 **Run All**，等待全部测试结束；查看失败测试名称、错误和堆栈信息。

也可在 Windows PowerShell 中从仓库根目录运行（把路径换成你电脑上的 Unity 安装位置）：

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe' `
  -batchmode -nographics -projectPath (Get-Location).Path `
  -runTests -testPlatform EditMode `
  -testResults "$env:TEMP\PostSchool-EditMode-results.xml" `
  -logFile "$env:TEMP\PostSchool-EditMode.log"
```

命令行测试需要 Unity 已安装且许可状态正常。打开 XML 和 log 查看结果；只有进程成功退出且结果文件表明测试通过，才可报告 Unity EditMode 测试通过。

### D. GitHub CI 检查

Pull Request 的检查结果位于 GitHub PR 页面 **Checks** 标签。静态检查与 Unity EditMode 是不同作业；Unity 作业是否执行取决于仓库配置和受信任的运行条件。看到 `NOT RUN`、跳过或没有检查，**不能写成通过**。CI 细节见 [docs/UNITY_CI.md](docs/UNITY_CI.md)。

## 遇到问题时怎样排查（不需要会编程）

### 先做这 5 件事

1. **复现一次并记录操作顺序。** 从打开哪个场景开始，到按了什么键、在哪一步出现问题。
2. **区分画面问题和错误信息。** 打开 Unity 的 **Console**（通常是 Window > General > Console），红色项是 Error，黄色项是 Warning；不要因为黄色提示就假设游戏坏了。
3. **先保存证据再清理 Console。** 截取 Game 视图和 Console；点选第一条红色错误，复制完整文字和堆栈。不要只写「报错了」。
4. **记下环境。** Unity 版本（应为 `6000.3.29f1`）、操作系统、场景路径、Play Mode/编辑模式、发生步骤、是否每次都能复现。
5. **只改动明确相关内容，然后重跑检查。** 静态检查、相关 EditMode 测试，以及对应的 Play Mode 手工步骤。不要为了消除提示而盲目删除文件或升级 Unity。

### 常见情况

- **Play 后看不到游戏：** 确认已打开 `PostSchool_Boot.unity`（正式入口）或 `PostSchool_Prototype.unity`（直接看教室），查看的是 Game 而不是 Scene 标签，并再次点击 Play。点 Game 视图使其获得焦点；首次脚本编译/资源导入时等待完成。
- **键盘移动没反应：** 先点 Game 视图，再按 WASD/方向键；对白或角色属性面板开启时，玩家移动会暂停，这是预期行为。
- **按 E 没反应：** 先按屏幕提示走近可互动对象。当前互动距离有限，方向/距离不合适时不会触发；需要贴近人物或物件并再次观察提示。
- **F9 或记录位提示读取失败：** 先用暂停页「保存游戏」或 F5 创建记录。三个记录位保存在本机 Unity 数据目录的 `Saves/` 下，不是项目中的文件；它们不保存对白历史或角色在教室中的位置。
- **Console 有红色编译错误：** 先看第一条错误及文件/行号，不要只看后续连锁错误。确认 Unity 版本正确、Package Manager 完成解析；复制完整错误后再处理。
- **中文缺字或 UI 挤在一起：** 截图并报告分辨率、Game 视图比例和缺字内容。这类显示问题需要作为字体/布局问题处理，不是使用者操作错了。
- **Python 测试无法运行：** 先确认安装 Python 3，并在仓库根目录执行；`pytest` 不是这些快速检查的必要依赖。
- **视觉校准场景不是开场游戏：** `Post School > Visual Calibration > Build Calibration Scene` 会生成/覆盖 `Assets/Scenes/VisualCalibration.unity` 和校准材质；它用于视觉审查，不是当前游玩入口。不了解用途时不要运行此生成菜单。

### 报告 Bug 时复制这个小模板

```text
标题：用一句话说清楚问题
Unity 版本：6000.3.29f1 / 其他（请填写）
系统：Windows / macOS / Linux（请填写）
场景：Assets/Scenes/PostSchool_Prototype.unity / 其他
复现步骤：1. … 2. … 3. …
预期结果：我认为应该发生什么
实际结果：实际发生了什么；是否每次都发生
证据：Game 截图、Console 完整错误/堆栈、测试结果
```

## 项目文档地图

- [docs/CORE_GAMEPLAY_IMPLEMENTATION.md](docs/CORE_GAMEPLAY_IMPLEMENTATION.md) — 当前玩法实现、架构、已验证项和限制。
- [docs/VISUAL_IDENTITY_AUDIT.md](docs/VISUAL_IDENTITY_AUDIT.md) — 2026-12-14 视觉身份与垂直切片阶段一项目审计、问题清单与复用边界。
- [docs/VISUAL_IDENTITY_DEVELOPMENT_LOG.md](docs/VISUAL_IDENTITY_DEVELOPMENT_LOG.md) — 跨阶段持续开发记录、验证结果与未完成事项。
- [docs/VISUAL_CAPTURE.md](docs/VISUAL_CAPTURE.md) — Windows Standalone Player 三分辨率真实画面捕获、连续帧、清单与人工验收边界。
- [docs/SYSTEM_AUDIT_RUNTIME_FIGURES.md](docs/SYSTEM_AUDIT_RUNTIME_FIGURES.md) — 2026-12-14 系统审查、发布阻断项、运行时角色资产推进与待验收清单。
- [docs/FRONT_END_UI.md](docs/FRONT_END_UI.md) — 加载页、主菜单、三个记录位、设置与暂停页的原创结构及验证边界。
- [docs/Q_BINDING_IK_AUDIT.md](docs/Q_BINDING_IK_AUDIT.md) — Q 的 26 骨绑定离线核验，以及用户澄清「I A」= IK 后「当前未实现 IK」的如实结论。
- [docs/CHARACTER_PIPELINE.md](docs/CHARACTER_PIPELINE.md) — 3D 角色 FBX、骨骼/权重/UV 契约与 Editor/Player 共用加载路径。
- [docs/UNITY_TECHNICAL_BASELINE.md](docs/UNITY_TECHNICAL_BASELINE.md) — Unity/URP 技术约定。
- [docs/UNITY_CI.md](docs/UNITY_CI.md) — CI 与自动化测试说明。
- [docs/CLASSROOM_ART.md](docs/CLASSROOM_ART.md) — 开场教室、幕布与角色（主角 / Q / N）的美术与技术说明，含离线证明图的读法。
- [docs/VISUAL_CALIBRATION.md](docs/VISUAL_CALIBRATION.md) — 单独的视觉校准场景及尚未完成的视觉验收。
- [docs/VISUAL_FIDELITY_PLAN.md](docs/VISUAL_FIDELITY_PLAN.md) — 人物/环境精细度与清晰度的分阶段推进计划（含细节像素预算门、自绘贴图路线与业主已拍板事项）。
- [docs/ASSET_PROVENANCE.md](docs/ASSET_PROVENANCE.md) — 美术、代码和对白来源/授权记录。
- [docs/PROJECT_RELATIONSHIP.md](docs/PROJECT_RELATIONSHIP.md)、[docs/PORTING_MATRIX.md](docs/PORTING_MATRIX.md) — 与 Godot 原项目的关系及哪些内容可复用。
- [AGENTS.md](AGENTS.md) — 项目约束与开发流程；[docs/AGENT_PROTOCOL.md](docs/AGENT_PROTOCOL.md) — 协作和 PR 报告规则。

## 文档同步规则（项目继续推进时必须遵守）

每次合并会改变所有者如何打开、体验、操作或验证项目的改动，都要在同一个变更/PR 中更新对应说明，不能等所有者踩坑后再补：

- 新场景或入口改变：更新本文件的场景路径和启动步骤。
- 按键、UI、对白流程、存档规则改变：更新「游戏操作」及「怎么测试」表格。
- 新增/删除测试或 CI 行为改变：更新快速检查、EditMode 和 CI 段落及 `docs/UNITY_CI.md`。
- 新功能、占位内容、已知问题或验证状态改变：更新「项目现在是什么状态」和相关实现文档；写明**实际跑过**的版本、命令/步骤与结果，并保留未验证事项。
- 资产来源/许可改变：更新 `docs/ASSET_PROVENANCE.md`。
- 完成文档更新后，至少执行 `python3 tools/check_unity_project.py --check`、`git diff --check`；人工步骤若可用还应在指定 Unity 版本中照说明走一遍。若没有运行 Unity，要明确写「未运行」，不要假称通过。

## Copyright and assets

本项目没有一份覆盖所有内容的通用开源许可证。原创素材仍归其所有者保留；第三方依赖和资产遵循各自条款。不要因为素材存在于 Godot 仓库就直接导入；先核对来源、授权、商业使用与再分发权，并在 [docs/ASSET_PROVENANCE.md](docs/ASSET_PROVENANCE.md) 登记。
