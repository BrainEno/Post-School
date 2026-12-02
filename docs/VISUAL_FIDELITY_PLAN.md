# 画面精细度推进计划：人物、教室与可读清晰度

> 状态：提案，等 owner 拍板。触发点是 2026-11-30 业主在 Editor 里 Play Mode 的反馈：**主角与同桌 Q 的建模粗糙、教室环境几乎没有细节、整体清晰度低**（截图 Game 视图 1401×849、Scale 1.5×）。
> 本文件只做规划与已量化的事实，不含任何"已经做好"的美术结论；Unity 侧的观感只能由业主在 pinned 的 6000.3.29f1（rev 96d2fe17529c）里判定。

## 〇、结论先行

三条用代码与仓库自身参数算出来的事实，它们决定了做事的顺序：

1. **清晰度低，一半不是分辨率，是"没人开抗锯齿 + 在半尺寸下看"。** `Assets/Settings/PC_RPAsset.asset` 的 `m_MSAA` 原本是 **1**（关闭），而截图那次的实际渲染尺寸是 **934×566**（Game 视图 1401×849 ÷ 1.5× 缩放）。这个计划已把 `m_MSAA` 改成 4；开发者侧还应把 Game 视图 Scale 调回 1×、并选一个固定分辨率（1920×1080）。
2. **教室不是没有细节，是细节只有 1–3 px。** `tools/detail_legibility_check.py`（本计划新增，已进 CI）把 `ClassroomBuilder.cs` 里 **69 处** `Box(...)/Part(...)` 的实际尺寸，按 `FollowCamera` 的默认机位（眼点 (0, 6, −7.5)，俯仰看向 (0, 1.2, 0)）、场景相机的 60° 视场投到屏幕上：1080p 下 **1 px = 7.8 mm**（取房间内最近点），于是 18 mm 的粉笔线 = 2.30 px、18 mm 的时针 = 2.30 px、20 mm 的粉笔头 = 2.55 px；**12 处**落在"看得见但不成画"的 1–3 px 带里。业主截图那个尺寸下 1 px = 14.9 mm，同一批标记掉到 0.77–1.2 px，其中 4 处（墙根标记 8 mm、视窗补光 10 mm、吊灯吊线 12 mm）**彻底不足一像素**。这些数值全部由代码算出，没有一处是我猜的；工具把测不到的 8 处（尺寸只在运行时才知道）也逐条列出，而不是默默通过。
3. **人物的"粗糙"首先是尺度的问题。** 跟随镜头离人 9.33 m，所以 1.657 m 的全身在 1080p 里只有 **166 px**，头 22 px，肩宽 37 px。我们为了脸部标记做过一整轮工程（最紧余量 +0.596 mm，见 `docs/CLASSROOM_ART.md` 与 EditMode 用例），可在 22 px 的头上，一条 5 mm 的眼睛裂缝只有 **0.5 px**。极乐迪斯科的对白立绘头部约 500–650 px，是我们的 **20 倍以上**。**在把人的成像尺寸提高一个数量级之前，任何加多边形的工作都看不见。**

## 一、极乐迪斯科是怎么做到的（检索结果，不是猜测）

| 它的做法 | 来源 | 对本仓库的含义 |
|---|---|---|
| 场景先把 3D 布景渲染成图，再**逐张手绘覆盖**（paintover）；光照不用叠加光照贴图，因为那会盖掉笔触——最终"只有底图带颜色信息"，引擎里再乘一层 lightfield 决定强度与色温 | [TIGSource 上开发者自己写的流程帖](https://forums.tigsource.com/index.php?topic=52246.0)、[GameBanshee 转载《From Render to Paintover》](https://www.gamebanshee.com/news/121823-disco-elysium-from-render-to-paintover.html) | 对应 `docs/VISUAL_TECHNICAL_DIRECTION.md` 2.2 的"涂绘建筑面"与 5 节"用调色维持色板、不要靠全局效果遮盖"。也就是说：**别做 PBR，做一张会说话的底图** |
| 因为机位固定，水、草、垃圾等动态元素是**画在透明面上的**，配一个让表面"折光"的自定义 shader | 同上（GameBanshee） | 对应文档 2.5"固定作者镜头"与 4 节。我们的**幕布褶皱、窗光、粉笔灰**正是同一手法 |
| 角色是实时 3D，但风格靠**手绘贴图 + 手绘法线**做出笔触；一把枪的贴图重画了三遍，最后"木头不像木头、金属不像金属，而是传达材质感"，并且刻意让某些部位细节夸张、某些直接删掉 | [SAMAGAME 的开发史](https://samagame.com/en/disco-elysium-from-deep-binge-to-rpg-revolution-disco-elysium-development-story/) | 精细度 ≠ 均匀高密度。**要有细节预算表**：哪里 3 px、哪里 40 px（见 Stage 3） |
| 情绪与"画质感"主要来自对白旁的**肖像变化**（"这是一部关于肖像的游戏"，卡车司机的头像是驾照照，酒鬼的画像会化成脏笔触） | [GamesRadar 对 Aleksander Rostov 的访谈](https://www.gamesradar.com/disco-elysium-comes-to-life-once-the-talking-stops-zaum-details-its-approach-to-creating-a-truly-expressive-rpg/) | 我们已经有 `CharacterSheetView` 与 `DialoguePresenter`：**肖像层是性价比最高的一刀**（Stage 1） |

一句总结：极乐迪斯科的"精细"不是模型精细，而是**每一帧的像素都被作者画过一遍**，并且镜头把那些像素送到你眼前。这与本仓库 `docs/ART_DIRECTION_EXPERIMENT.md` 写的"涂绘面 + 墨线 + 剪纸 + 固定镜头"完全同向，不需要换美术方向，只需要把它落到运行时。

## 二、阶段计划

每阶段末尾的"门"是本仓库能自己验的东西（离线工具 / EditMode 用例）；"审"是必须业主在 Editor 里看的东西。**门绿不代表审美通过，审未过不得进入下一阶段。**

### Stage 0 · 清晰度与尺度（不引入任何素材，不改风格）

- [x] `PC_RPAsset.m_MSAA: 1 → 4`（`m_RenderScale` 保持 1；`Mobile_RPAsset` 的 0.8 缩放不参与，当前质量档是 PC）。
- [x] 新增 `tools/detail_legibility_check.py` + `tests/ci/test_detail_legibility.py`，并把它接进 `static-checks`。规则：**每处作者画下的标记，在真实机位与 1080p 目标下 ≥ 1 px**；1–3 px 报告为"噪声带"。它 pin 的不是快照而是三条不变量：投影公式、"平面标记量的是宽不是厚"、以及**覆盖率**（`Box`/`Part` 每个调用点要么被量、要么被点名——静默漏检才是盲点）。
- [x] 已知代价：`docs/VISUAL_CALIBRATION.md` 里"性能未测量"的旧账仍然成立。MSAA 4× 在小场景里开销很小，但**我没有在目标机上测过帧时间**，不声称性能结论。
- [ ] 业主侧一次性动作：Game 视图 Scale 调回 1×、固定 1920×1080，然后重看一次序章。**先看这个再决定要不要动美术**——很可能"清晰度低"这一半就到这儿结束了。

### Stage 1 · 把人的成像尺寸提上来（肖像层 + 作者镜头）

- [x] **已落地（2026-11-29）**：`classroom_layout.json` 的 `dialogueShot` + `DialogueShot`（含 `Validate`）+ `Assets/Scripts/Core/DialogueShotCamera.cs`，在 `PauseWorldForDialogue` / `RestoreWorldState` 两处交接。实际数字：`fov 34°`、头承诺 340 px、画面 1080 → 竖直视域 0.794 m → 机位 1.30 m、1 px = 0.73 mm；5 mm 的眼皮线从 1.8 px（旧跟随机位 9.33 m）涨到 6.8 px，头从 166 px（全身）涨到 339 px（头像）。门：`tools/portrait_framing_check.py` + `tests/ci/test_portrait_framing.py`（14 条）接进 `static-checks`。**没做**：RenderTexture 立绘层、逐说话人分镜——肖像现在只拍 Q。下面原提案保留，作为已实现部分的出处：
- 对白期间加一条**肖像机位**：`DialoguePresenter` 激活时切到一支 2.0–2.5 m 的近机位（或独立的 `RenderTexture` 立绘相机 + UI `RawImage`），目标：头部在屏幕上 **≥ 300 px**。极乐迪斯科靠这个层承担了大量表演。
- [x] **已落地（2026-12-03）**：`classroom_layout.json` 的 `shots`（四支：黑板墙 / 讲台点名册 / 西窗 / 幕布）+ `ClassroomLayout.CameraShot` + `Assets/Scripts/Core/FixedShotDirector.cs`。提案里写的字段是 `position / lookAt / fov / 触发区域`，落地时**把 `lookAt` 换成了 `subject`**：锚点由 `TryGetSubjectAnchor` 从同一份 JSON 读回，理由是"同一件事写两遍第一次重测就废"。提案要求的门本来挂在 `check_unity_project.py` 上，实际做成独立的 `tools/fixed_shot_check.py`（+26 条 `tests/ci/test_fixed_shots.py`），因为这条门要读 `FollowCamera.cs`、`classroom_layout.json` 与 `ClassroomLayout.cs` 三处，塞进项目结构检查器会让两边都变模糊。实测增益：10 mm 的标记从跟随机位下的 0.2–1.8 px 涨到 3.3–9.4 px（×2.7 到 ×18.3），`1 px = 1.06–3.05 mm`。数字与全部摆放规则见 `docs/CLASSROOM_ART.md` §十。
- 门（可机检）：`check_unity_project.py` 新增一条 `shots` 校验——镜头必须在房间内或明确标注的窗外、不得穿过课桌 footprint（复用 `SegmentHitsRect` 那套），并且**每个镜头都算一遍 `detail_legibility_check` 的像素表**，写进 `docs/`。（已由上面的 `fixed_shot_check.py` 兑现，但用的是"地面矩形不与学生桌椅 footprint 相交"而不是射线穿桌检测：四支镜头都是静态点，检测点比方框更直白，也不需要在 Python 里重做一遍 C# 的线段算术。）
- 审：Play Mode 走一遍序章；对话时能否看清 Q 的眼睛裂缝；切换镜头时导航与交互是否仍然可读（文档 2.5 明写的红线）。
- 不做：运镜表演、Timeline 化的过场（AGENTS：原型期不做演出级东西）。

### Stage 2 · 把"平色"变成"画过的面"（纹理由本仓库自己造）

- [x] **已落地（2026-11-29），但与原提案有三处不同，都是被仓库自己的规则逼出来的**：① 图放在 `Assets/Resources/Art/`（不是 `Assets/Art/Textures/`）——`Resources.Load<Texture2D>` 不需要新增 `AssetBundle`/寻址体系，是这仓库现有的数据入口。② **没有法线/凹凸通道**（原提案写了 `_BumpMap`）：贴图必须在 importer 里被标成 normal map 才能正确解码，而这个 `.meta` 语义在沙箱里无法核验，所以先把"画过的明暗"做对，凹凸留待业主在 Editor 里确认导入设置之后。③ **CI 不比 committed PNG 的 SHA-256**，改成审性质（硬边级数、通道均值、ΔE/彩度、墨量、贴图与角色表一致）：同版本重跑确实同字节（`test_a_forged_sheet_is_the_committed_sheet` 在同进程内测），但让 hosted runner 与沙箱去比浮点最后一次舍入的字节，得到的只会是假红。下面原文保留。

现在 `WorldSurfaceLibrary` 的文件注释就是设计宣言："**No texture, no imported asset**"，全部是纯色 + smoothness。要接近手绘感，不需要买素材：

- 新增 `tools/texture_forge.py`：离线用 numpy 生成**涂绘底图**（调色板内的低频明暗 + 笔触噪声 + 画布织纹法线 + 墙根排线压暗），输出 PNG 到 `Assets/Art/Textures/`，并在 `docs/ASSET_PROVENANCE.md` 按"本仓库程序化生成"记录来源/授权/可否商用/再分发（**外部下载或 AI 生图不算清权素材**，`docs/ART_DIRECTION_EXPERIMENT.md` 的 guardrail 原话）。
- `WorldSurfaceLibrary` 增加一条可选通道：有贴图就 `_BaseMap`/`_BumpMap`，没有就维持纯色——保证任何一台机器缺图时游戏仍然能跑（不吞错：缺图时 `Debug.LogWarning` 一次并说明是哪张图、由哪个工具生成）。
- 门：贴图必须是**可复现**的——同版本同参数重跑生成器得到同一 SHA-256；CI 比对 committed PNG 的哈希（这一步能在 Python 侧做死，不靠人眼）。另加像素级检查：贴图色值必须落在 `ClassroomArtPalette` 的色板内（±容差），防止美术漂移成"另一款游戏"。
- 审：业主先看**一面墙 + 地面 + 幕布**三张，再决定要不要铺开（文档 6 节：不要在孤立素材上批资产，要在校准场景里批）。

### Stage 3 · 角色的材质化与细节预算

- 先解决 UV：`SkinnedMeshBuilder` 已经逐基元写了 UV，但都是每个部件的 0–1，无法共用一张人物贴图。加一步**图集打包**（每个部件按面积分配格子），EditMode 测两件事：格子不重叠、覆盖率 ≥ 60%（都是可算的）。
- 按极乐迪斯科的教训做**不均匀的细节**：领口/袖口/下摆/红袖标/眼与眉给足像素（Stage 1 之后它们第一次真的可见），后脑、腋下、裤腿背面**主动删细节**。为此在 `SkinnedFigureFactory` 引入一张"预算表"（部件 → 目标屏幕像素区间），离线工具与 EditMode 共用同一张表，就像现在的 `MARKS` 表。
- 描边与压暗：按文档 2.2 的"墨线"家族，做一次轮廓（反壳法或贴图内描边）+ 两档色阶的阴影带，替代连续的高光衰减。这是把"灰盒"变成"画过"最省力的一招。
- 门：`tools/mesh_visibility_check.py` 继续负责几何真相（基元朝外、标记躲开皮肤），新增一条"预算表覆盖率"检查；人物相关的每条断言仍要能失败——不做恒过用例。
- 审：三个距离（对话 2.2 m / 教室内 4.5 m / 走位 8 m）各一组截图，与 `docs/images/face-marks-proof.png` 对齐。

### Stage 4 · 教室的"制度性具体物"（环境的密度）

`docs/ART_DIRECTION_EXPERIMENT.md` 要求"课桌、点名册、三角尺、黑板、门、投影机、混凝土必须是**具体物件**，不是通用布景"。按 Stage 1 定下的镜头距离，把 36 处 `Box` 的细节重排：

- 把 1–3 px 噪声带里的 12 处**加厚到 ≥ 3 px**（按最终镜头反算毫米数，而不是拍脑袋），并把只在 Unity 里可解析的 8 处补成可静态推断的写法（工具会一直点名它们，直到没有为止）。
- 增件优先级来自文档而非审美：**投影机与幕布光斑、点名册与讲桌抽屉、黑板槽里的粉笔与板擦、长凳脚与椅背横档、窗帘褶皱（已有 folds，需要法线/明暗而非纯色）、走廊与街道的可见部分**。
- 门：新增/加厚的每一件都要过 `check_unity_project.py` 的既有规则（不得穿墙、不得与座位网格冲突、`seating` 24 位不变），以及 `detail_legibility_check.py`。
- 审：与 `docs/images/curtain-scene-proof.png` 同机位比对。

### Stage 5 · UI 字面清晰度（业主截图里就有的两个缺陷）

- **对白面板顶部第一句被切掉半行**（截图里"Q。怎么？睡傻了？…"被面板上沿切断）。这是 `DialoguePresenter`/`PrototypeUiFactory` 的排版越界，属缺陷而非风格，Stage 5 第一件事就是修它并加一条 EditMode 量测（文本块 rect 必须落在面板 rect 内）。
- 字体：UI 现在用 `UiTypeface` 向操作系统要中文字体（`Microsoft YaHei` 等），legacy `Text` 在 18–24 px 下由系统光栅化，再由 `CanvasScaler`（参考分辨率 1600×900）缩放 → 字形被重采样，发虚。**要么**把参考分辨率与字号按"1 px = 1 屏幕像素"的整数关系对齐，**要么**引入一份 OFL 授权的中文正文字体（如 Noto Sans SC）随包发布——后者需要 owner 同意并在 `docs/ASSET_PROVENANCE.md` 记条目（离线打样脚本已经用同一款字体，两边字形也就此统一）。
- 门：`docs/CHARACTER_SHEET_UI.md` 里已有的灰度对比阈值测试继续跑；新增一条"字号 × 缩放后的实际像素高度 ≥ N"的静态检查。

## 三、与仓库既有规则的冲突（必须先解决，不能绕过）

1. **AGENTS.md 写着：第一个原型不做"final production art"。** Stage 2–4 属于 production art。需要业主明确改阶段定性（例如把"原型"更新为"垂直切片"），否则我按现行规则只能做到 Stage 0/1/5 为止。
2. **"灰盒资产必须保持占位"。** Stage 2 引入贴图后，哪些面算最终资产、哪些仍是灰盒，要在 `docs/ASSET_PROVENANCE.md` 与文档里逐条标状态；我不把灰盒说成成品。
3. **不要用素材密度、写实度、后处理堆叠当质量代理**（`ART_DIRECTION_EXPERIMENT.md` guardrails 原话）。所以本计划的第一刀是镜头与像素预算，不是模型面数；后处理只保留已经挂在 `Global Volume` 上的模板档（Bloom/Vignette/Tonemapping/MotionBlur），Stage 2 之后再讨论换成作者化的分级——模板效果本身与"涂绘"方向是冲突的，我倾向于**先摘掉 Bloom 与 MotionBlur**（它们是"糊"的一部分成因）。
4. **不引入未清权素材**：外部下载/AI 生成图一律先记账、先只当参考。
5. **`docs/VISUAL_CALIBRATION.md` 的纸面化规则写着「所有材质都是纯色，不加磨损或脏旧贴图」**，与"Stage 2 自绘贴图"正面冲突。2026-11-29 业主批准离线自绘后，这条按"最小让步"处理：贴图只允许做**纸面语言**（方格纸、排线、擦痕、硬边剪切），明确不做磨损/脏旧/水渍；而且贴图只做明暗（通道均值卡在 1.0 附近），色相仍由 `ClassroomArtPalette` 独占——这样色板门量的还是玩家看到的颜色，规则没有因为贴图进场而失效。约束由 `tools/texture_forge.py --audit` 机检，不写在人心里。`VISUAL_CALIBRATION.md` 已同步这一条。

## 四、业主已拍板的四件事（2026-11-29）

1. **改成垂直切片** → Stage 2–4 允许开工，"灰盒必须保持占位"不再拦住纸面贴图；但每一面都要在 `docs/ASSET_PROVENANCE.md` 记状态，成品与切片的区别写在账上，不写在口气里。
2. **接受** → 对白期肖像机位已落地（Stage 1 的第一半）；教室探索期的固定作者镜头仍待做。
3. **本仓库离线自绘** → Stage 2 已落地：`tools/texture_forge.py` 画四张贴图，`--audit` 是当前唯一能审它们的东西。
4. **允许** OFL 中文字体随包发布 → Stage 5 的第二条路打开；本轮没做（字体是 ~10 MB 二进制入库，且它会改动每个 UI 建字处，值得单独一个 PR）。

## 五、目前为止的真实状态

**已落地（本 PR，分支 `arena/d92a5776-post-school`，2026-11-29）**：Stage 0 的 MSAA 与可读性门、Stage 1 的对白肖像机位、Stage 2 的四张纸面贴图与 `WorldSurfaceLibrary` 的绑定，加上把这三样接进 `static-checks` 的门与本文件。**Stage 1 的探索期固定镜头、Stage 3（角色图集与细节预算）、Stage 4（窗外拼贴平面与制度性具体物）、Stage 5（对白面板第一句被切 + 字体）没有开工。**

离线跑过、逐条可复算（不是照抄上一轮的数字）：

| 命令 | 结果 |
|---|---|
| `python3 tools/check_unity_project.py --check` | 通过（结构、GUID/meta 配对、JSON） |
| `python3 -m unittest discover -s tests/ci -p 'test_*.py'` | 全绿，含新增 40 条（可读性 10、贴图 16、肖像 14） |
| `python3 tools/detail_legibility_check.py --height 1080` | 69 处测量、8 处点名"只有 Unity 能解"、1 px 门槛通过、12 处落在 1–3 px 噪声带 |
| 同一条 `--height 566` | 同一批掉到 0.5–1.5 px，4 处不足 1 px —— 业主截图那种"糊"的一半就是这个 |
| `python3 tools/texture_forge.py --audit` | 4 张贴图：级数 3–12、ΔE ≤ 2.8、彩度 ≤ 3、墨量 6%–69%，硬边与"只乘不染色"全过 |
| `python3 tools/portrait_framing_check.py --height 1080` | 头 339 px、1 px = 0.73 mm、机位 1.30 m；`--height 360` 如实报出 113 px 的坍塌 |
| `python3 tools/mesh_visibility_check.py` | 通过（几何与面部标记没动） |

**未验证：Unity 侧一切。** 沙箱没有 Unity / dotnet / mono，所以 `TryBindSheet` 的 `_BaseMap` 路径、`_BaseColor` 与贴图相乘后的实际色感、`DialogueShotCamera` 的构图是否把 Q 的脸拍成"人"、`FixedShotDirector` 切机位时有没有与跟随机位抢帧、四支探索镜头的角度本身好不好看、手写的 `Assets/Resources/Art/*.png.meta` 会不会被 Editor 按默认值重写、MSAA 4× 的帧时间，五条都只经过人工读码。按仓库规矩：**没有实测就不写性能结论，没有跑过就不写"通过"**。

**下一个动作在业主手上**：Game 视图 Scale 调回 1×、固定 1920×1080，重看一遍序章 —— 这一步同时是 Stage 0 的验收与 Stage 2 的评审现场（`docs/images/paper-world-sheets.png` 只回答尺度与色层，不回答墙上好不好看）。批过之后再选：补 Stage 1 剩下的探索期固定镜头，还是开 Stage 3。
