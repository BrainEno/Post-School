# Unity CI

工作流：`.github/workflows/unity-ci.yml`。项目结构规则由 `tools/check_unity_project.py` 检查，规则自身的回归测试位于 `tests/ci/`。画面有五条独立的门，都不需要 Unity：`tools/detail_legibility_check.py` 把教室里每处 `Box(...)/Part(...)` 标记的真实尺寸，按 `FollowCamera` 的默认机位与 `PostSchool_Prototype.unity` 的视场投到目标分辨率上，低于 1 px 判失败——细节白画是这一类问题里唯一能被离线算出来的；`tools/texture_forge.py --audit` 重新读回 `Assets/Resources/Art/*.png` 的像素，检查贴图仍是硬边色块、仍是"只乘不染色"（色相仍归 `ClassroomArtPalette` 管），并核对 `WorldSurfaceLibrary.SheetResource` 与生成器两边的绑定表一致；`tools/portrait_framing_check.py` 用 `HumanoidRig` 里 Q 真实的头骨尺寸去验对白肖像机位的承诺（头 ≥ 300 px、1 px ≤ 1 mm、机位不出墙）；`tools/fixed_shot_check.py` 查 `classroom_layout.json` 的 `shots`（探索期固定镜头）：机位在房间内并留墙距、不站进课桌、地面触发区玩家踩得到且不与别的镜头或家具抢同一块、`subject` 能从同一份 JSON 解出锚点、JSON 的键在 C# 里真是字段，最后是这支镜头在它拍的平面上**是否比跟随机位多拍到像素**；`tools/gait_check.py` 读 `HumanoidGait.cs` 的走法表，用 `HumanoidRig` 里各人真实的腿长与臂长反算步幅、步频与地面速度——三者不一致就是脚底打滑，直接失败，另外它还查支撑脚落地、三个人的走法在像素上分得开、以及主角手臂摆幅是否仍锁在业主给的契约里。

## 两层检查

| 作业 | 运行环境 | 内容 | 失败时 |
|---|---|---|---|
| `static-checks` | GitHub-hosted Ubuntu | 安装 numpy；检查 Unity 项目结构、资源与版本钉住；运行全部 unittest CI 测试；审计纸面贴图（需要 numpy）；跑肖像机位承诺门、固定镜头门与细节可读性门（都是纯标准库，`--height 1080`） | 阻止后续 EditMode 作业 |
| `editmode-tests` | owner 的 Windows self-hosted runner，Unity 6000.3.29f1 | 使用该机器已激活的 Unity Personal 许可证，启动 Unity batchmode，编译全部脚本并运行 EditMode 测试，上传 XML 与 Editor log | Job 失败；编译错误、测试失败或没有结果 XML 都会失败 |

## 哪些事件会运行 EditMode

- 推送到 `main`：运行。
- 手动 `workflow_dispatch`：运行。
- 同仓库分支发起的 Pull Request：运行，因为这些分支来自有仓库写权限的可信协作者。
- 外部 fork Pull Request：只运行 GitHub-hosted 静态检查，EditMode 会跳过。不要让公开仓库的 fork 代码在 owner 的自托管电脑上执行。

EditMode 依赖 `static-checks`。静态检查失败时，Unity 作业不会启动；因此必须先确保静态检查真正通过，而不能把 skipped 当作通过。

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
python3 tools/gait_check.py
```

Windows PowerShell 可使用：

```powershell
py -3 tools/check_unity_project.py --check
py -3 -m unittest discover -s tests/ci -p 'test_*.py' -v
py -3 tools/texture_forge.py --audit
py -3 tools/portrait_framing_check.py --height 1080
py -3 tools/fixed_shot_check.py --height 1080
py -3 tools/detail_legibility_check.py --height 1080
py -3 tools/gait_check.py
```

贴图门的读法：`PASS` 只说明committed 的 PNG 满足约束、且绑定表两边一致；它**不**判断"这张贴图好不好看"。要重看画面，跑 `python3 tools/texture_forge.py --preview docs/images/paper-world-sheets.png`（左列是一张贴图，右列是它 2×2 铺开后的样子），Unity 里的实际观感仍必须业主在 Editor 里判。

肖像门的读法：它比的是"贴图/机位的数据"与"骨架真的建出来的那颗头"，所以把 `headPixels` 调大只是把承诺写得更响，机位会随之推近；真正失败的是"承诺 300 px 而实际只有 113 px"这类漂移。

固定镜头门的读法：`PASS` 说的是"这四支镜头在算术上站得住"，**不是**"这四个角度好看"。它比的是同一处标记在固定镜头下与在跟随机位下的像素数，等于或少于就 FAIL——一个只重新构图、不把距离买回来的镜头，是美术主张而不是可验事实。`--map` 画出平面图（`#` 课桌椅、`W` 主角桌、`P` 讲台、字母是镜头的地面、大写字母是机位），机位落在自己触发区里时会直接显示在图上；`curtain_drop` 是唯一故意站在玩家头顶的那支。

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

- 目前覆盖静态项目检查和 EditMode；PlayMode、Windows Build、实际画面捕获尚未加入这个工作流。
- 静态检查不能证明 C# 可以编译；Unity EditMode 作业负责真实的脚本编译门槛。
- PR 上 EditMode 为 skipped 时，先检查 PR 来源是否为外部 fork；外部 fork 的跳过是安全策略，不是测试通过。
