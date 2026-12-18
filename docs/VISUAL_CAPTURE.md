# 真实 Player 画面捕获与验证（2026-12-14）

本文说明本轮新增的 **Windows Standalone Player 真实画面捕获**，以及它和既有离线门、Game View 截图、Scene View、概念图之间的边界。目标不是用自动化名词掩盖人工视觉验收，而是让 CI 至少能产出可复查、带来源和分辨率信息的连续帧。

## 1. 为什么另建捕获作业

既有的 `screenshot-verification` 作业名字容易误导：它只在 1080/900/720 三个高度运行 `tools/fixed_shot_check.py`，检查的是 `classroom_layout.json` 的镜头几何、触发地板和细节像素预算；**它不打开 Unity、不渲染、不产出 PNG**。因此它不能当作三分辨率 Game View/Player 截图。

本轮新增 `visual-capture` 作业：

1. 用固定 `6000.3.29f1` Editor 以 `-batchmode -nographics -buildTarget StandaloneWindows64 -executeMethod PostSchool.Tools.VisualCapture.VisualCaptureBuilder.Build` 构建正式 `PostSchool_Boot` + `PostSchool_Prototype` 场景的 Windows Player；
2. 以 `-screen-fullscreen 0 -screen-width W -screen-height H` 分别启动 Player 三次（1920×1080、1600×900、1280×720）；
3. Player 命令行附加 `-ps-capture-dir` / `-ps-capture-label` / `-ps-capture-width` / `-ps-capture-height`，`VisualCaptureDriver` 才启用；正常玩家启动完全不受影响；
4. 驱动真实 UI 与真实 `DialoguePresenter`，用 `ScreenCapture.CaptureScreenshot` 写出 PNG 和 `capture_manifest_*.json`；
5. `tools/visual_capture_check.py` 检查 PNG 头、分辨率、文件大小、清单中的阶段、Unity 版本和来源；
6. `actions/upload-artifact` 上传 PNG、清单、Player log 和构建日志。

这是 **Windows Standalone Player 的真实屏幕帧**，不是 Unity Editor Game View 截图；也不是离线复算图。Game View 截图仍可由业主在 Editor 中人工补拍，本作业不声称替代它。

## 2. 捕获的阶段

每个分辨率捕获同一组真实状态：

| 阶段 | 来源 | 说明 |
| --- | --- | --- |
| `main_menu` | Boot 场景 | 加载页结束后，主菜单真实可见 |
| `settings` | Boot 场景 | 通过主菜单「设置」按钮打开 |
| `records` | Boot 场景 | 通过主菜单「读取记录」打开三个记录位 |
| `character_sheet` | Prototype 场景 | 新游戏、选择记录位 01 后的第一屏 |
| `character_sheet_allocated` | Prototype 场景 | 通过五个属性按钮真实分配 7 点后 |
| `opening_00` … `opening_05` | Prototype 场景 | 确认档案后，唤醒动画／教师入场／Q 靠近的 6 张连续帧 |
| `q_dialogue` | Prototype 场景 | Q 序章真实对白面板 |
| `q_dialogue_choice` | Prototype 场景 | Q 序章第一个玩家选项 |
| `imagination_choice` | Prototype 场景 | Q 序章结束后自动接上的主观想象检定选项 |
| `imagination_check` | Prototype 场景 | 选择带属性检定的答案后，状态行显示结果 |
| `classroom_exploration` | Prototype 场景 | 结束想象场景、玩家重新控制教室后的画面 |
| `pause_menu` | Prototype 场景 | 通过真实 `FrontEndShell` 暂停原因打开暂停页 |

驱动只调用真实按钮 `onClick`、`CharacterSheetView.Confirm()` 路径、`DialoguePresenter.Choose/AdvanceOrClose`、`FrontEndShell` 的暂停/继续消息；不直接改剧情 flag、不替换对白脚本、不伪造画面。存档捕获未单独截图，因为存档 UI 的 `records` 阶段已经出现，恢复行为由 `Assets/Tests/PlayMode/VerticalSliceFlowTests.cs` 验证。

## 3. 三分辨率与清单

文件名示例：`main_menu_1920x1080.png`、`opening_03_1600x900.png`、`pause_menu_1280x720.png`。

`capture_manifest_<W>x<H>.json` 记录：

- `source`: `Windows Standalone Player / ScreenCapture.CaptureScreenshot`
- `unityVersion`: 固定 Editor 版本
- `width` / `height`: Player 实际 `Screen.width` / `Screen.height`
- `frames`: 每张 PNG 的文件名、Unity 场景、阶段、分辨率、版本、UTC 时间

`capture_build_info.json` 记录构建用的两个正式场景和 Player 可执行文件名，随捕获产物一并上传。

## 4. 验证门能证明什么、不能证明什么

`tools/visual_capture_check.py` 能证明：

- 三份清单和 `capture_build_info.json` 存在；
- 每个分辨率都有 11 个关键阶段 + 6 张连续帧；
- 每个 PNG 有合法 PNG 签名与 IHDR，尺寸与清单/命令行分辨率一致；
- 文件不是 0 字节或明显无效的小文件；
- 清单声明来源是真实 `ScreenCapture`，Unity 版本为固定 6000.3。

它**不能**证明：

- 画面好看、构图符合预期、没有遮挡/裁切/缺字；
- 灯光、材质、角色表现达到最终美术标准；
- Game View 与 Player 完全一致；
- 视频播放流畅或 60 FPS。

这些仍需业主在上传的 PNG 上人工目视验收，或在本地 Editor/Player 中复现。若自托管 Windows runner 没有可交互桌面/GPU，Player 构建或窗口启动会失败，CI 会如实失败并上传日志；此时不得把离线门或设计文档冒充实机截图。

第三轮 CI 还暴露过一个 Player-only 阻断：Player 构建成功、RTX 5080 的 D3D12 设备初始化成功，但 `WorldSurfaceLibrary` 的 `Shader.Find("Universal Render Pipeline/Lit")` 在 Player 中返回 null，`PrototypeSceneBootstrap.Start` 抛异常，驱动随后超时等不到角色档案。修复不是放宽离线门，而是新增 `Assets/Resources/Shaders/RuntimeLit.mat` 作为 URP/Lit 的序列化引用，让 `WorldSurfaceLibrary` 优先从该材质取 shader；`Shader.Find` 只保留为 Editor/test fallback。`ProjectSettings/GraphicsSettings.asset` 的 Always Included Shaders 条目保留为额外保险，内联注释已移除，避免干扰 Unity 的序列化 YAML 解析。

第四轮 CI 则证明修复后的 Player 已能真实渲染并写 PNG：1920×1080 的前 13 个阶段成功上传。剩下的失败在捕获驱动本身——Q 序章结束后想象脚本从 9 句 line 节点开始，驱动原先只等待 `IsAwaitingChoice`，没有调用真实「继续阅读」按钮，于是超时并误报「没有属性检定答案」。现在 `AdvanceToChoice()` 会调用真实 `DialoguePresenter.AdvanceOrClose()` 逐句推进到第一个 choice 后再截图；`tests/ci/test_visual_capture_driver.py` 同时守住作者脚本的 line 前置结构与驱动调用顺序。

第五轮 CI 三个分辨率的 17 个阶段全部捕获成功，59 个文件 / 10.4 MB 的 artifact 已上传，但 `visual_capture_check.py` 因 `capture_manifest_*.json` 带 UTF-8 BOM 而失败：驱动用 `Encoding.UTF8` 在 Windows 写出带 BOM 的 JSON，离线门原本按严格 `utf-8` 读取。现在驱动改用 `new System.Text.UTF8Encoding(false)` 写无 BOM JSON，离线门也用 `utf-8-sig` 兼容 BOM；`tests/ci/test_visual_capture_check.py` 增加 BOM manifest 通过用例，`tests/ci/test_visual_capture_driver.py` 增加无 BOM 写入回归。BOM 不是画面缺陷，也不改变 PNG 来源或分辨率。

第六轮 CI `49759530901` 五作业全绿，`visual-capture` 的 Verify 输出 `visual capture gate: PASS; 51 real Player PNG frames at 1920x1080, 1600x900, 1280x720. Human visual review is still required.`；artifact `visual-captures` 共 59 个文件 / 10,446,860 bytes，ID `16980718338`：[下载](https://github.com/BrainEno/Post-School/actions/runs/49759530901/artifacts/16980718338)。自动门只验证 PNG 签名、IHDR 尺寸、文件大小、来源、Unity 版本、清单与阶段完整性；业主仍需亲自看构图、材质、缺字与观感，PR 合并也由业主决定。

## 5. 本地复现（Windows）

```powershell
# 1) 构建 Player
& 'C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe' `
  -batchmode -nographics -projectPath (Get-Location).Path `
  -buildTarget StandaloneWindows64 `
  -executeMethod PostSchool.Tools.VisualCapture.VisualCaptureBuilder.Build `
  -ps-capture-build (Join-Path (Get-Location).Path 'Builds\VisualCapture') `
  -quit -logFile (Join-Path $env:TEMP 'PostSchool-VisualCapture-Build.log')

# 2) 运行一次捕获（另外两个高度把 1080 换成 900 / 720）
& '.\Builds\VisualCapture\PostSchool.exe' `
  -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 `
  -ps-capture-width 1920 -ps-capture-height 1080 `
  -ps-capture-dir (Join-Path (Get-Location).Path 'VisualCaptures') `
  -ps-capture-label 1920x1080 `
  -logFile (Join-Path (Get-Location).Path 'VisualCaptures\player-1920x1080.log')

# 3) 三份都完成后检查
py tools/visual_capture_check.py --dir VisualCaptures
```

`Builds/` 与 `VisualCaptures/` 是本地/CI 产物，不应提交进 Git；仓库 `.gitignore` 已排除构建目录。捕获驱动只在显式命令行参数下启用，普通玩家启动不会写文件、不会自动退出。

## 2026-12-14 返工后的边界补充

业主在真实 Unity 6 Game View（`Free Aspect`、`Scale 1.5x`、`Screen 2560x1248`）里看到加点页超屏、按钮不可见，原图存于 `docs/images/owner-game-view-before-2026-12-14.png`。本轮确认 `visual_capture_check.py` 只验证 PNG 来源 / 尺寸 / 清单 / 阶段完整性，**完全不读像素内容**，所以 51 张 PNG 与五作业全绿不能证明页面可读、不遮挡、按钮可见。

本轮之后，三分辨率捕获仍走同一个 `VisualCaptureDriver` 与同样的 17 个阶段，但画面里的前端与教室 UI 都位于 `UiSafeStage` 的 16:9 安全舞台内；`main_menu` 阶段现在是三主项菜单，`character_sheet` 阶段是边对语义修正后的加点页。CI 产出的新 PNG artifact 只能作为「修复后真实 Player 画面」供人工审阅，**不能自动判定为视觉验收通过**。请业主把 `docs/images/owner-game-view-before-2026-12-14.png` 与本轮 CI artifact 里的 `main_menu` / `character_sheet` 帧并排比较。
