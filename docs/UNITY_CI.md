# Unity CI

工作流：`.github/workflows/unity-ci.yml`。项目结构规则由 `tools/check_unity_project.py` 检查，规则自身的回归测试位于 `tests/ci/`。画面有九条独立的门，都不需要 Unity：`tools/detail_legibility_check.py` 把教室里每处 `Box(...)/Part(...)` 标记的真实尺寸，按 `FollowCamera` 的默认机位与 `PostSchool_Prototype.unity` 的视场投到目标分辨率上，低于 1 px 判失败——细节白画是这一类问题里唯一能被离线算出来的；`tools/texture_forge.py --audit` 重新读回 `Assets/Resources/Art/*.png` 的像素，检查贴图仍是硬边色块、仍是"只乘不染色"（色相仍归 `ClassroomArtPalette` 管），并核对 `WorldSurfaceLibrary.SheetResource` 与生成器两边的绑定表一致；`tools/portrait_framing_check.py` 用 `HumanoidRig` 里 Q 真实的头骨尺寸去验对白肖像机位的承诺（头 ≥ 300 px、1 px ≤ 1 mm、机位不出墙）；`tools/fixed_shot_check.py` 查 `classroom_layout.json` 的 `shots`（探索期固定镜头）：机位在房间内并留墙距、不站进课桌、地面触发区玩家踩得到且不与别的镜头或家具抢同一块、`subject` 能从同一份 JSON 解出锚点、JSON 的键在 C# 里真是字段，最后是这支镜头在它拍的平面上**是否比跟随机位多拍到像素**；`tools/gait_check.py` 读 `HumanoidGait.cs` 的走法表，用 `HumanoidRig` 里各人真实的腿长与臂长反算步幅、步频与地面速度——三者不一致就是脚底打滑，直接失败，另外它还查支撑脚落地、三个人的走法在像素上分得开、以及主角手臂摆幅是否仍锁在业主给的契约里；`tools/character_detail_budget.py` 是同一套预算搬到角色身上，逐块读 `CharacterUvAtlas.cs` 的格子矩形，把 forge 表里的 `pitch x span` 换算成毫米、再把毫米投成"看得见这块布的机位"上的像素；`tools/shell_legibility_check.py` 是同一套预算搬到教室之外：`CampusShellBuilder` 会造的每一块都由 `tools/shell_model.py` 从 `campus_shell.json` 推出来（213 块、15 个家族），画 `docs/images/campus-shell-*.png` 那两张图的命令读的也是同一个模块，所以图纸和门不可能各算一套几何；被钉住的 37 行 C# 原文每次先核对，镜像的公式一改就 FAIL。标记的“中軸”投给四组读者——跟随机位、四支固定镜头（镜头是矩形，框外不算）、图纸上真画出来的四个透视（像素预算取自它自己声明的幅面与 dpi，并按它确实裁剪打折）、按声明比例尺的总平面——只有 3 px 在玩家机位里够用的家族才免登记，只在纸上够用的要写进 `campus_shell.json` 的 `legibility.exemptions`，谁都不够的那个家族必须引用一条业主已批准的“不可能”（`notForResolution` → `grid_without_ground`），两条台账每次都被重新验算；`tools/dialogue_panel_check.py` 独立重算对白面板的 rect 与行距（行距取自随包字体的垂直度量），判第一行是否被面板上沿切到；`tools/font_provenance_check.py` 守那份唯一随包分发的第三方素材——OFL 中文字体，比对 sha256、许可文件、`fsType` 与 CJK 覆盖，且不需要 fontTools。

本轮新增 `tools/q_binding_ik_check.py`：它把 Q 的 26 骨绑定、权重镜像、解剖链顺序、FK 静止段对齐、clips 骨骼名与「IK 求解器是否存在」分开检查。用户已把「I A」澄清为 IK；当前运行时是作者手写 FK clips，门会输出 `IK solver: 0 found`，不把脚底落地检查冒充 IK 验收。详见 `docs/Q_BINDING_IK_AUDIT.md`。

## 两层检查

| 作业 | 运行环境 | 内容 | 失败时 |
|---|---|---|---|
| `static-checks` | GitHub-hosted Ubuntu | 安装 numpy；检查 Unity 项目结构、资源与版本钉住；运行全部 unittest CI 测试；审计纸面贴图与角色图集（需要 numpy）；跑肖像机位承诺门、固定镜头门、走法门、角色细节预算门、细节可读性门、面板矩形门、字体来源门、运行时角色资产门、Q 绑定/IK 门与统一视觉身份接线门（除贴图审计外都是纯标准库，`--height 1080`）；细节可读性门会自己读 `Mathf`、`foreach` 绑定与三元式，量不出的一律点名而不猜 | 阻止后续 EditMode 作业 |
| `editmode-tests` | owner 的 Windows self-hosted runner，Unity 6000.3.29f1 | 使用该机器已激活的 Unity Personal 许可证，启动 Unity batchmode，编译全部脚本并运行 EditMode 测试，上传 XML 与 Editor log | Job 失败；编译错误、测试失败或没有结果 XML 都会失败 |

## 哪些事件会运行 EditMode

- 推送到 `main`：运行。
- 手动 `workflow_dispatch`：运行。
- 同仓库分支发起的 Pull Request：运行，因为这些分支来自有仓库写权限的可信协作者。
- 外部 fork Pull Request：只运行 GitHub-hosted 静态检查，EditMode 会跳过。不要让公开仓库的 fork 代码在 owner 的自托管电脑上执行。

EditMode 依赖 `static-checks`。静态检查失败时，Unity 作业不会启动；因此必须先确保静态检查真正通过，而不能把 skipped 当作通过。

## 工作流文件本身

`.github/workflows/unity-ci.yml` 由 `tools/check_unity_project.py` 用文本方式检查（它只盯 `unityVersion` 的钉法，不解析 YAML），所以"这份文件是不是合法 YAML"此前没有记录。2026-11-29 用 `python3 -c "import yaml; yaml.safe_load(open(...))"` 解析过一次（本机需 `pip install --break-system-packages pyyaml`，CI 里没有这个依赖，故这一条**不在 CI 里**）；2026-12-14 本轮加入 `visual-capture` 后重新解析通过：

- 29,061 字节，`sha256` 前缀 `914061b2125c868a`；顶层键 `name` / `on` / `permissions` / `concurrency` / `jobs`。
- `on`：`push` 限 `main`、`pull_request`（不限分支）、`workflow_dispatch`。
- `permissions: contents: read`；`concurrency: unity-ci-${{ github.ref }}` 且 `cancel-in-progress: true`。
- 五个作业：`static-checks`（含新增 `visual_identity_check.py` 步骤，`timeout-minutes: 10`）、`editmode-tests`（`timeout-minutes: 90`，`needs: static-checks`）、`playmode-tests`、`screenshot-verification` 与 `visual-capture`；后四个依赖 self-hosted Windows Unity。此前的「13 步 / 只有两个作业」记录已过期，工作流里还包含 PlayMode、三分辨率固定镜头几何门与真实 Windows Player 画面捕获作业。
- 两个第三方 action 都钉在完整 commit SHA 上（`actions/checkout@d23441a4…`、`actions/upload-artifact@ea165f8d…`），没有 `@vN` 浮标。
- `static-checks` 唯一的第三方依赖是 `python3 -m pip install --disable-pip-version-check numpy`，其余门都只吃标准库。

`safe_load` 证明的是这份 YAML 语法与键名可解析；矩阵展开、`if` 表达式求值、runner 标签能不能匹配上，只有 GitHub 知道。作业是否真跑过，看 `gh pr checks`（见仓库规则：没有跑过就不写"通过"）。

## 版本与 Runner

- Editor 版本固定为 `6000.3.29f1`，并与 `ProjectSettings/ProjectVersion.txt` 比对。
- Windows Runner 需要标签：`self-hosted`、`windows`、`x64`、`post-school-unity`。
- Runner 必须在线，且机器上必须安装注册表可定位的同一 Unity Editor 版本。
- Unity 许可证由 Windows 机器上已登录并激活的 Unity Personal 提供；此工作流不读取仓库中的许可证密钥。
- 当前 Windows 主机通过 Task Scheduler 登录触发任务启动 Runner；Runner 在该用户完成交互式登录后上线。这是登录启动任务，不是 Windows 服务。

## 本地静态检查

```bash
python3 tools/check_unity_project.py --check
python3 -m unittest discover -s tests/ci -p 'test_*.py' -v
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
```

Windows PowerShell 可使用：

```powershell
py -3 tools/check_unity_project.py --check
py -3 -m unittest discover -s tests/ci -p 'test_*.py' -v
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

贴图门的读法：`PASS` 只说明committed 的 PNG 满足约束、且绑定表两边一致；它**不**判断"这张贴图好不好看"。要重看画面，跑 `python3 tools/texture_forge.py --preview docs/images/paper-world-sheets.png`（左列是一张贴图，右列是它 2×2 铺开后的样子），Unity 里的实际观感仍必须业主在 Editor 里判。

肖像门的读法：它比的是"贴图/机位的数据"与"骨架真的建出来的那颗头"，所以把 `headPixels` 调大只是把承诺写得更响，机位会随之推近；真正失败的是"承诺 300 px 而实际只有 113 px"这类漂移。

固定镜头门的读法：`PASS` 说的是"这四支镜头在算术上站得住"，**不是**"这四个角度好看"。它比的是同一处标记在固定镜头下与在跟随机位下的像素数，等于或少于就 FAIL——一个只重新构图、不把距离买回来的镜头，是美术主张而不是可验事实。`--map` 画出平面图（`#` 课桌椅、`W` 主角桌、`P` 讲台、字母是镜头的地面、大写字母是机位），机位落在自己触发区里时会直接显示在图上；`curtain_drop` 是唯一故意站在玩家头顶的那支。

角色预算门的读法：表里每一行的数都不是这张表自己写的——texel 数来自 C# 的格子、毫米来自 forge 的 `pitch x span`、像素来自房间那几支机位自己的算术。所以 `PASS` 说的是"这块布上的墨在它够得着的最近机位下有 ≥3 px、并且没被拉伸成一屏几个 texel 的方块"。它**不**说"512² 在教室里读起来像布"——那要一张 Unity 截图。`--markdown` 打印 `docs/CLASSROOM_ART.md` 十二 里那张表（表本身由门检查是否写了每个块，所以它不会悄悄过期）。

外壳门的读法：`PASS` 的那句话自己数了它量了多少——"4 of 15 families resolve in a camera the player owns; 10 … on the sheet …; 1 filed"——三个桶加起来必须等于家族总数，所以它不是一句"看起来还行"。真正被这条门管住的是那 10 个只在纸上看得见的家族：它们现在每一个都在 `campus_shell.json` 里写着毫米数与它靠哪张图，改粗了却不删登记会 FAIL，图纸不再画它也 FAIL；剩下那一个（60 mm 的铺地划线）不能靠"反正看不见"过关，只能引用业主写下的那条不可能。`--no-occlusion` 是给人看的第二栏：同一批标记在没有墙挡着的假设下有多大，用来分清"被挡住"和"本来就小"。今天那些只在纸上成立的家族，绝大多数不是画得太细，而是玩家现在根本没有对着它们的机位——门廊、顶棚、女儿墙都在四支镜头的画面之外，或在中庭那一侧被教室自己的体量挡住，那是**机位**的问题而不是几何的问题，Stage 4 把玩家放进中庭以后这一栏要重跑一次再读。它**不**说校园好看，也不说 Unity 编译过。

面板门的读法：`PASS` 只说明第一行与最后一行都在面板 rect 内、行距与字体度量一致；字形在这个字号下糊不糊，是 Unity 的光栅器的事。把 `--height` 换成 566（业主截图那个小窗）应当**如实 FAIL**，这条门是靠这个失败才成为门的。

字体门的读法：它验的是"仓库里这份还是上游发布的那份"，不是"这份字体好看"。许可状态与尺寸是否可接受由业主判（见 `docs/ASSET_PROVENANCE.md`），10.5 MB 这件事不会被任何 `PASS` 消解。

运行时角色资产门的读法：`python3 tools/runtime_figure_check.py` 不调用 Unity、bpy 或 numpy；它用仓库自己的二进制 FBX 读取器从三份已提交 FBX 重新推导 `Assets/Resources/Character/Figures/*.bytes`，比对源 SHA-256、几何摘要、CRC、骨骼顺序、权重和 UV、脚底高度与正面 winding，并验证逐字节可复现。`PASS` 说明 Player 构建要加载的资源与当前 FBX 一致，**不**说明 Unity 已导入、C# 已编译、Player 已构建或角色在屏幕上好看。FBX 改动后必须重跑 `python3 tools/character_pipeline/export_runtime_figures.py --write` 并提交生成的 `.bytes`；`tests/ci/test_runtime_figure_assets.py` 还会故意篡改 magic/CRC/摘要/角色码和翻转 winding，确认门会失败。

Q 绑定/IK 门的读法：`python3 tools/q_binding_ik_check.py` 只证明 Q 的 committed `.bytes` 权重与 `HumanoidRig.cs`、FK clips 在同一套 26 骨契约上自洽；`IK solver: 0 found` 是**当前没有实现 IK**的如实结论。`--require-ik` 会因此失败，可用于将来真正实现求解器后升级成硬门。`PASS` 不证明 Unity 编译、Player Build、蒙皮变形观感或 IK 正确。

可读性门的读法：`PASS` 只说明没有标记小于 1 px；输出里 1–3 px 的"噪声带"清单是**待办**，不是通过。把 `--height` 换成实际游玩尺寸（例如 `566`）能看到开发时在 Game 视图小窗里的真相。

## 本地 EditMode 检查

在关闭同一项目的其他 Unity Editor 实例后，从仓库根目录运行（Unity 路径按本机安装位置调整）：

```powershell
& 'E:\Programs\Unity\Editors\6000.3.29f1\Editor\Unity.exe' `
  -batchmode -nographics -projectPath (Get-Location).Path `
  -runTests -testPlatform EditMode `
  -testResults "$env:TEMP\PostSchool-EditMode-results.xml" `
  -logFile "$env:TEMP\PostSchool-EditMode.log"
```

只有 Unity 进程退出码为 0、结果 XML 存在且 `/test-run` 显示 `Passed`，才可报告 EditMode 通过。Unity 没有生成 XML（例如 C# 编译失败）也必须视为失败。

## 当前不覆盖

- 工作流包含静态项目检查、EditMode、PlayMode、三分辨率固定镜头几何验证，以及 `visual-capture` 真实 Windows Player 构建/画面捕获。`screenshot-verification` 仍是几何/可读性检查，**不生成或评判真实游戏截图**；真实 PNG 由 `visual-capture` 上传，`tools/visual_capture_check.py` 只验来源/尺寸/清单/阶段完整性。业主对构图、材质、缺字与观感的目视验收仍不在自动化里，详见 [VISUAL_CAPTURE.md](VISUAL_CAPTURE.md)。若自托管 runner 无法启动图形 Player，`visual-capture` 会失败并上传日志，不能把离线门冒充实机画面。
- 静态检查不能证明 C# 可以编译；Unity EditMode 作业负责真实的脚本编译门槛。
- PR 上 EditMode 为 skipped 时，先检查 PR 来源是否为外部 fork；外部 fork 的跳过是安全策略，不是测试通过。
- `tools/runtime_figure_check.py` 只证明 Player 构建要读取的 `.bytes` 与 FBX 一致；`tools/q_binding_ik_check.py` 只证明 Q 的绑定数据与 FK 骨架/clips 自洽并报告无 IK 求解器；两者都不能代替 Player Build、蒙皮变形或角色在 Game 视图里的观感检查。


### Fixed-shot multi-resolution verification

The fixed-shot job is a geometry/readability check, not a screenshot generator. It reads each CameraShot.markMillimetres value and verifies that the smallest meaningful feature for that subject remains at least 3 px at 1920x1080, 1600x900 and 1280x720, while still outperforming the follow camera. The values are tied to authored geometry: 18 mm chalk frame, 26 mm podium registration marks, 50 mm west-wall dado rail and 10 mm curtain fold cord. A 10 mm mark substituted for the blackboard's actual feature must fail at 720p.

### Real Windows Player capture (`visual-capture`)

This job is the first one that produces actual game images. It builds a Windows Standalone Player from the committed Boot + Prototype scenes using `-executeMethod PostSchool.Tools.VisualCapture.VisualCaptureBuilder.Build` (the namespace includes `VisualCapture`; the shorter `PostSchool.Tools.VisualCaptureBuilder.Build` was a real CI failure), launches it three times at 1920x1080 / 1600x900 / 1280x720, and enables `VisualCaptureDriver` only through `-ps-capture-dir`. The driver drives real buttons and the real `DialoguePresenter`, then writes PNGs with `ScreenCapture.CaptureScreenshot` plus a JSON manifest. `tools/visual_capture_check.py` verifies PNG headers, dimensions, file sizes, manifests and the Player build record; `actions/upload-artifact` uploads the frames and logs. See [VISUAL_CAPTURE.md](VISUAL_CAPTURE.md).

A third CI run exposed a separate Player-only failure: the build and D3D12 startup succeeded, but `Shader.Find("Universal Render Pipeline/Lit")` returned null in the Player and `PrototypeSceneBootstrap.Start` threw before the character sheet appeared. `Assets/Resources/Shaders/RuntimeLit.mat` now serializes a direct URP/Lit reference, and `WorldSurfaceLibrary` reads `Resources.Load<Material>(...).shader` before falling back to `Shader.Find`. `ProjectSettings/GraphicsSettings.asset` keeps the Always Included Shaders entry as a secondary safeguard and no longer contains inline comments that could confuse Unity's YAML parser. `tests/ci/test_runtime_shader_reference.py` guards this wiring.

The fourth run produced the first real 1920x1080 PNGs, then failed later in the driver: the imagination script opens with nine line nodes, but `VisualCaptureDriver` waited for `IsAwaitingChoice` without pressing the real advance button. `AdvanceToChoice()` now calls `DialoguePresenter.AdvanceOrClose()` until the authored choice appears, and `tests/ci/test_visual_capture_driver.py` guards both the script structure and the call order. That partial artifact is evidence that `ScreenCapture` works, not a complete three-resolution approval.

The fifth run captured all 17 stages at all three resolutions (51 PNGs, 59 artifact files, 10.4 MB), but `visual_capture_check.py` rejected the manifests because `Encoding.UTF8` wrote a Windows UTF-8 BOM. The driver now writes JSON with `new System.Text.UTF8Encoding(false)`, and the gate reads JSON as `utf-8-sig`; two regressions cover the BOM tolerance and the no-BOM writer. The PNGs themselves were never the problem.

The sixth run (`49759530901`) passed all five jobs. `visual-capture` reported `visual capture gate: PASS; 51 real Player PNG frames at 1920x1080, 1600x900, 1280x720. Human visual review is still required.` and uploaded 59 files / 10,446,860 bytes as artifact `16980718338`. This is an automated provenance/completeness gate, not an aesthetic approval; the owner still has to review the frames and decide whether to merge PR #52.

This is **not** a Game View screenshot, a Scene View render, a concept image, or the fixed-shot arithmetic job. If the self-hosted runner has no interactive graphics session, the Player launch or capture will fail and the job will upload its log; that failure must be reported as such. The gate cannot judge composition, legibility, material quality or whether the owner likes the result — those remain human review items.

## 2026-12-14 返工：前端 / 加点页安全舞台静态门

`static-checks` 新增一步 `python3 tools/ui_safe_layout_check.py`，回归测试在 `tests/ci/test_ui_safe_layout_check.py`（5 个用例）。它读的是已提交的 C# 源码，**不渲染、不判断美观**：

- 禁止 `CharacterSheetView.cs` 再出现 `new Rect(`（Unity 的 `Rect` 是 `x,y,width,height`，本项目的版式是归一化边对），要求所有版式经 `SheetWidgets.Area(minX,minY,maxX,maxY)`；逐个检查 41 处字面量边都在 `0..1` 内且不是反矩形。
- 两个 `CanvasScaler` 必须设置 `ScreenMatchMode.Expand` 并保留 1600×900 参考分辨率；`UiSafeStage.Install` 必须在 `FrontEndShell` 与 `PrototypeSceneBootstrap` 都被调用；用 Python 镜像的 `AnchorsFor` 复核 1920×1080 / 1600×900 / 1280×720 / 2560×1248 / 3440×1440 / 1080×1920 六种分辨率下舞台仍为 16:9 且完全在画布内。
- `PrototypeSceneBootstrap.Awake` 的入口闸（`GameLaunchRequest.HasPendingRequest` → `SceneManager.LoadScene(PostSchool_Boot)`）与 `MainMenuView` 的三主项 / 五按钮 / 键盘导航接线不得丢失。
- 新增 4 个 C# 脚本必须有带 `guid:` 的 `.meta`，供 `check_unity_project.py` 的资产配对检查。

这一步是 PR #52 全绿之后业主真实 Game View 退回的直接结果：此前五个作业全绿、51 张真实 Player PNG 与 `visual_capture_check.py` PASS 都没有检查「版式坐标是否被 Unity 当成宽高」或「非 16:9 是否被拉伸」，因此全绿 CI 不能当人工视觉验收。
