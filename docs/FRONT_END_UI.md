# 正式游戏外壳：加载页、主菜单、记录与设置

本轮把「直接打开教室原型」改成一条完整的游戏外壳流程。结构参照文学 RPG 常见的窄竖菜单、深色绘画底图与右侧档案卡，但**没有复制《极乐迪斯科》的资产、字体、排版、截图或文案**：底图是本仓库用文字提示新生成的一张空教室绘画，色彩来自 `CharacterSheetPalette` 的近黑／旧象牙／赭金／oxblood，右侧卡片做成「课室登记簿」，菜单文案全部标为界面占位稿、等待作者审定。

## 场景与流程

| 顺序 | 场景 | 作用 |
|---|---|---|
| 0 | `Assets/Scenes/PostSchool_Boot.unity` | Player 启动场景。挂一个 `FrontEndShell`，`DontDestroyOnLoad`，先显示加载页，异步载入底图与随包字体，翻看本机记录，再进入主菜单。 |
| 1 | `Assets/Scenes/PostSchool_Prototype.unity` | 原教室场景，名称不变，仍列入构建设置。**2026-12-14 返工**：`PrototypeSceneBootstrap.Awake` 在没有真实启动请求时把自己禁用并重新加载 Boot 场景，因此在 Editor 里直接打开原型场景按 Play 也先看到主菜单；PlayMode 测试按名称直接加载前先调用 `GameLaunchRequest.BeginNewGame(1)` 模拟玩家按下开始。 |

`ProjectSettings/EditorBuildSettings.asset` 现在按「Boot → Prototype」排列。`FrontEndShell` 在进入教室后仍存活，所以 `Esc` 可以打开游戏内菜单；返回主菜单时重新加载 Boot 场景，重复实例在 `Awake` 自行销毁。

流程：

```
Boot 加载页 → 主菜单（三主项）
                 ├─ 开始游戏 → 三个记录位（新游戏 / 覆盖二次确认）→ 加载页 → 教室（新角色）
                 ├─ 加载游戏 → 三个记录位（实时存档摘要，空位禁用）→ 加载页 → 教室（恢复快照）
                 ├─ 设置 → 七项即时保存并应用
                 ├─ 继续（次要）→ 最近一条可读记录 → 加载页 → 教室
                 └─ 退出游戏（次要；Player 中调用 Application.Quit）

教室 Esc → 暂停页
             ├─ 继续游戏
             ├─ 保存游戏 → 三个记录位（覆盖需二次确认）
             ├─ 读取记录 → 重新加载教室并恢复快照
             ├─ 设置
             └─ 返回主菜单（未保存进度需二次确认）
```

## 每个设置都有真实消费者

| 设置 | 消费者 | 落盘位置 |
|---|---|---|
| 对白字号 20–34 px | `DialoguePresenter` 初始化、A−/A+、设置页 `GamePreferences.Changed` 事件 | `Application.persistentDataPath/front-end-settings.json` |
| 主音量 | `AudioListener.volume` | 同上 |
| 画质 | `QualitySettings.SetQualityLevel` | 同上 |
| 全屏 / 分辨率 | Player 中 `Screen.fullScreen`、`Screen.SetResolution`；Editor 内不改动 Game 视图尺寸 | 同上 |
| 固定机位切换 | `PrototypeSceneBootstrap.ApplyGamePreferences()` 读写 `FixedShotDirector.AllowCuts`，对白／幕布／开场期间不抢镜头 | 同上 |
| 加载页提示 | `LoadingScreenView.SetHintsVisible` | 同上 |

设置文件与三个角色存档完全分开：改设置不会重写存档，读存档也不会偷偷改变字号或显示模式。`GamePreferences.Normalize` 会把损坏或越界的字段夹回合法范围；文件写坏时读取器回退默认值而不是让游戏打不开。`DialoguePresenter` 的 20–34 字号常量改为引用 `GamePreferences`；`tools/dialogue_panel_check.py` 已同步支持解析这个跨文件常量，避免门去量一个 UI 已经到不了的范围。

## 三个记录位与旧存档

`GameSaveCatalog` 在 `Application.persistentDataPath/Saves/slot-01.json` 至 `slot-03.json` 上包装既有 `PrototypeSaveStore`。**存档格式仍是 schema 2**，本轮没有制造第二套角色／故事状态；`TrySave` / `TryLoad` 仍走原来的原子临时文件写入和「先校验整个快照、再写活对象」路径。记录卡只读 `PrototypeSaveData` 的字段做摘要，不把摘要反序列化成可玩状态。

- 首次运行会把旧的 `prototype-save.json` **复制**到空着的 01 号位，原文件保留，不是破坏性迁移。
- F5 / F9 仍可用，但现在写入／读取当前记录位，不再是单一旧文件。
- 覆盖非空记录位、或返回主菜单丢弃未保存进度，都需要二次确认。
- 读档只恢复角色、经验、技能、洞察、客观／回忆标记；不恢复对白节点、滚动历史、角色坐标或镜头。主菜单读档通过重新加载教室实现，保证动作与故事状态一起从头对齐。

`GameLaunchRequest` 是启动页留给 `PrototypeSceneBootstrap` 的一次性消息：`NewGame` 或 `LoadGame` + 记录位编号。Bootstrap 在 `Start` 里消费一次；恢复的存档会跳过「从课桌醒来」的开场片段，并根据已有标记／经验决定是否把 Q 的序章视为已经看过。

**2026-12-14 返工后**，`HasPendingRequest` 同时是入口闸：业主在 Editor 直接打开 `PostSchool_Prototype` 按 Play 时完全没有 Boot 场景，旧实现因此首屏就是加点页。现在没有请求就在 `Awake` 重定向到 Boot，先显示三主项菜单；只有玩家真的点了「开始游戏」并选了记录位（或点「加载游戏」）才会带着请求进入教室。

## 三主项菜单、安全舞台与键盘导航（2026-12-14）

`MainMenuView` 原来是五项并列。现在「开始游戏 / 加载游戏 / 设置」是三个大主项，「继续」「退出游戏」降为次要按钮；右侧「课室登记簿」逐条写出三个主项包含的真实子内容（三个记录位、实时存档摘要、七项真实设置消费者），再显示本机最近记录。三个主项都不是假按钮：分别打开 `SaveSlotView(NewGame)`、`SaveSlotView(LoadGame)`、`SettingsView`；`GameObject.Find` 用的 `Main Menu/Menu Column/{New Game,Records,Settings,Continue,Quit}` 名称保持不变，PlayMode 测试与 `VisualCaptureDriver` 继续按真实层级点击。

新增 `MenuKeyboardNavigation`：五个菜单按钮设为 `Navigation.Mode.None`，由该组件独占 ↑↓ / W S 顺序；Enter / Space 交给 EventSystem 的 Submit 动作调用同一个真实 `Button.onClick`（不重复触发）；指针悬停会经 EventSystem 同步选中项。所有按钮仍由 `DesignWidgets.ApplyButton` 提供悬停 / 焦点 / 按下 / 禁用态。

两个画布都改为 `CanvasScaler.ScreenMatchMode.Expand`（参考分辨率仍 1600×900），并由 `UiSafeStage.Install` 把已建好的全部页面移入居中 16:9 安全舞台：超宽 / 竖屏窗口留黑边，不再拉伸归一化锚点。`UiStageScrim` 只在所属画布确有可见页面时启用，避免排序更高且 `DontDestroyOnLoad` 的前端画布在教室里把画面盖黑。静态门 `tools/ui_safe_layout_check.py` 锁住这些接线，EditMode `UiSafeStageTests` 用纯数学验证六种分辨率。

## 暂停不互相抢 `Time.timeScale`

`GamePauseController` 用命名原因持有暂停：对白持 `dialogue`，游戏内菜单持 `menu`。只有所有原因都释放后才把 `Time.timeScale` 恢复为 1。这样「对白中打开设置 → 关闭设置」不会误把对白暂停解除；场景加载时静态状态会清空，避免上一个场景留下的暂停冻结新场景。

## 验证与限制

离线可复跑：

```bash
python3 tools/check_unity_project.py --check --github
PYTHONPATH=/tmp/post-school-deps python3 -m unittest discover -s tests/ci -p 'test_*.py' -q
python3 tools/q_binding_ik_check.py
python3 tools/runtime_figure_check.py --role Q
python3 tools/gait_check.py
```

Unity 侧新增 EditMode 测试覆盖设置归一化／落盘、暂停原因、启动请求、三记录位存读／迁移、构建场景顺序与脚本 GUID；新增 PlayMode 测试覆盖 Boot 加载页先于主菜单、设置页持久化字号、从空记录位开始新游戏后进入 `PostSchool_Prototype`。

**未宣称通过：** 本机没有 Unity / Blender，不能在这里编译 C#、运行 EditMode/PlayMode、生成 Player Build 或截图；中文排版、底图在 Game 视图里的观感、鼠标 hover/键盘导航手感、全屏切换在具体 Windows 显示器上的表现，都仍需作者在 Unity Editor / Player 中目视验收。底图与所有菜单文案是占位稿，资产清权见 `docs/ASSET_PROVENANCE.md`。
