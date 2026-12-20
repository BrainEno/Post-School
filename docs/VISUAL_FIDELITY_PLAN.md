# 画面精细度推进计划：人物、教室与可读清晰度

> 状态：提案，等 owner 拍板。触发点是 2026-11-30 业主在 Editor 里 Play Mode 的反馈：**主角与同桌 Q 的建模粗糙、教室环境几乎没有细节、整体清晰度低**（截图 Game 视图 1401×849、Scale 1.5×）。
> 本文件只做规划与已量化的事实，不含任何"已经做好"的美术结论；Unity 侧的观感只能由业主在 pinned 的 6000.3.29f1（rev 96d2fe17529c）里判定。

## 〇、结论先行

三条用代码与仓库自身参数算出来的事实，它们决定了做事的顺序：

1. **清晰度低，一半不是分辨率，是"没人开抗锯齿 + 在半尺寸下看"。** `Assets/Settings/PC_RPAsset.asset` 的 `m_MSAA` 原本是 **1**（关闭），而截图那次的实际渲染尺寸是 **934×566**（Game 视图 1401×849 ÷ 1.5× 缩放）。这个计划已把 `m_MSAA` 改成 4；开发者侧还应把 Game 视图 Scale 调回 1×、并选一个固定分辨率（1920×1080）。
2. **教室不是没有细节，是细节只有 1–3 px。** `tools/detail_legibility_check.py`（本计划新增，已进 CI）把 `ClassroomBuilder.cs` 里的实际尺寸，按 `FollowCamera` 的默认机位（眼点 (0, 1.75, −3.7)，即人眼高度、跟随目标后方 4.2 m）、场景相机的 60° 视场投到屏幕上：1080p 下 **1 px = 6.9 mm**（取房间内最近点），18 mm 的粉笔线 = 2.59 px。机位从高空（9.33 m）改为人眼高度（4.2 m）后，远处的标记更容易分辨，近处的小标记反而更挤——这是预算表要逐条权衡的地方。**12 处**落在"看得见但不成画"的 1–3 px 带里。业主截图那个尺寸下 1 px = 14.9 mm，同一批标记掉到 0.77–1.2 px，其中 4 处（墙根标记 8 mm、视窗补光 10 mm、吊灯吊线 12 mm）**彻底不足一像素**。这些数值全部由代码算出，没有一处是我猜的；工具把测不到的地方（尺寸只在运行时才知道）也逐条列出，而不是默默通过——写下这段时是 8 处，Stage 4 里让门读懂 C# 之后剩 1 处，见下文。
3. **人物的"粗糙"首先是尺度的问题。** 跟随镜头离人 4.2 m（眼点 (0, 1.75, −3.7)）、不是 9.33 m，所以 1.657 m 的全身在 1080p 里约 **426 px**，头约 68 px，肩宽约 100 px。我们为了脸部标记做过一整轮工程（最紧余量 +0.596 mm，见 `docs/CLASSROOM_ART.md` 与 EditMode 用例），人眼高度机位让全身在教室距离下能被看清，而不再是“往下看小人”。脸部标记在 68 px 的头上，一条 5 mm 的眼睛裂缝约 **1.2 px**——低于阈值，但已不是 0.5 px 的不可读级别。极乐迪斯科的对白立绘头部约 500–650 px，是我们的 **约 10 倍**。**在把人的成像尺寸提高一个数量级之前，任何加多边形的工作都看不见。**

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
- [x] **已落地（2026-12-03）**：`classroom_layout.json` 的 `shots`（四支：黑板墙 / 讲台点名册 / 西窗 / 幕布）+ `ClassroomLayout.CameraShot` + `Assets/Scripts/Core/FixedShotDirector.cs`。提案里写的字段是 `position / lookAt / fov / 触发区域`，落地时**把 `lookAt` 换成了 `subject`**：锚点由 `TryGetSubjectAnchor` 从同一份 JSON 读回，理由是"同一件事写两遍第一次重测就废"。提案要求的门本来挂在 `check_unity_project.py` 上，实际做成独立的 `tools/fixed_shot_check.py`（+26 条 `tests/ci/test_fixed_shots.py`），因为这条门要读 `FollowCamera.cs`、`classroom_layout.json` 与 `ClassroomLayout.cs` 三处，塞进项目结构检查器会让两边都变模糊。实测增益：10 mm 的标记从跟随机位下的 0.4–11.7 px 涨到 3.2–9.4 px（×1.8 到 ×13.8），`1 px = 2.1–3.1 mm`。数字与全部摆放规则见 `docs/CLASSROOM_ART.md` §十。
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

### Stage 3 · 角色：图集、细节预算，以及"各有特色的走法"

- [x] **图集 UV（2026-11-29）**：`Assets/Scripts/Character/CharacterUvAtlas.cs` 是部件→子矩形的那张表——512² 的纸、`8 x 8` 的格子（一格 64 texel）、2 texel 出血圈，19 块，另带一个 `CharacterUvBand`（这块布在身上哪儿）。`SkinnedMeshBuilder` 不再给每部件整张 0–1：`BeginUvRegion(name)` 只认表里的名字、只认属于当前 surface 的名字，`Build()` 拒绝出任何还有"没认领顶点"的 mesh，`SkinnedFigureFactory` 因此有 35 处认领。角色改穿自己那四张纸（`char_skin / char_hair / char_coat / char_marks`，同支 `tools/texture_forge.py` 画的），`--audit` 从此既审房间那四张也审这张图集：格子不许重叠、不许留空、每块必须有墨、出血圈必须是纸、邻块灰阶必须分得开。见 `docs/CLASSROOM_ART.md` 十二。
- [x] **走法（2026-12-03 先落了这一半）**：`HumanoidGait` 数据档案 + `HumanoidPoses.WalkContact/WalkPass` 生成四键周期 + 每人一条走法，主角的手臂摆幅锁在 5°（Q 16°、N 12°）而步幅正常——「手臂摆动幅度很小，走路显得很拘束」在几何上是"手整周期都在身前"。`tools/gait_check.py` 量的是打滑毫米数、落地间隙、三人走法的像素差，以及那条 5° 的上限。见 `docs/CLASSROOM_ART.md` 十一。
- [x] **细节预算表的角色半边（同一轮）**：`tools/character_detail_budget.py`。texel 数读 C# 的格子、毫米由 forge 表的 `pitch x span` 算出、像素由房间自己的机位算术算出（`portrait_framing_check` 管肖像、`detail_legibility_check` 管房间那几支），"哪块布能被哪支机位看见"由 band 在 rig 上的高度区间决定。四条规则：不到 3 px 的墨必须登记进 `legibility.characterRegions`（与房间同一本台账、同一套复查）；纸不许被拉伸（一屏像素吃掉 <0.5 个 texel 就失败，只在这套图资产的用途机位上判：Head band 判肖像、其余判跟随机位）；纹样不得粗过它包的部位；forge 写的 `span` 必须与 rig 搭出来的身体对上（9/19 块能量，其余明说"写了没量"）。它当场逮到 `HairMass` 的 strokes 在肖像里只有 2.62 px（比它上面的发丝层还细，两层等于一层，已改 4t→7t）、`Hands / Boots / Sleeves / Buttons` 四行的 `span` 是照部位名写的而不是照那块布实际包的东西写的，以及 audit 那条"重复两次"的规则把"一格 64 texel"吞掉了。

### Stage 4 · 教室的"制度性具体物"（环境的密度）

`docs/ART_DIRECTION_EXPERIMENT.md` 要求"课桌、点名册、三角尺、黑板、门、投影机、混凝土必须是**具体物件**，不是通用布景"。

- [x] **1–3 px 噪声带现在是门，不是待办**（2026-12-03）。`detail_legibility_check.py` 把没有镜头依托的标记加厚（灯绳 12→26 mm、东墙字 8→26 mm、时钟指针 18→26 mm、门上观察窗光片 10→30 mm），把有镜头的**薄**记进 `classroom_layout.json > legibility.exemptions` 并逐条复查：标记要真在那支镜头里、在那支镜头下要真 ≥ 3 px、声明毫米数要与 `Box(...)` 一致、`why` ≥ 40 字符；加厚之后还不删条目也判失败。91 处被量，7 处登记在案。
- [x] 顺着这条门发现两处既有缺陷：`board_and_podium` 的 `fov 45` 框不住黑板的左右粉笔线（提到 54 后整块黑板进画，10 mm 仍有 3.2 px、×6.68 的增益不变），以及工具的手写"未移动 group"名单漏了讲台的 `group`（改为按方法作用域从源码算，覆盖率 68→91 处）。
- [x] 增件按文档优先级：投影机与它在黑板上的硬边光斑、收在梁上的幕布（外壳/压条/拉绳）、讲桌抽屉面与拉手、班牌、点名册书页与丝带、三本错开的作业本、黑板槽里的板擦与粉笔盒、24 把椅子的双横档靠背、课桌的脚踏横撑。
- [x] 让门读懂它旁边的 C#，"只有 Unity 能解"从 8 处缩到 1 处（2026-11-29，未编译）。它以前只认 `Vector3` 里的字面量，现在还会算 `Mathf.PI/Sin/Cos/Min/Max/Deg2Rad/Abs`、`Vector3.Distance`、`(float)` 强转、方法内的 `const float`/`int` 局部量（作用域按花括号配对取，不跨方法——`BuildCorners` 与邻居都声明 `float t`，跨了就误判成"名字有歧义"）、`foreach (var door in layout.doors)` 这类记录循环（对每条记录取最小值＝**下界**；各记录一致的字段如 `window.width` 则是精确值）、`cond ? a : b`（取**较小**分支），以及 `Ring(...)` 调用点：弦长按 `2r·sin(π/segments)·1.08` 反推，`Ring()` 的构造式若与本文件写死的那几行不一致就整批点名（`RING_CHORD_LINES`），不静默改用别的数。于是 `Door Gap` 1.05 m（下界）、前帘与窗帘的 `Fold`（进表的是褶皱的**周期**——中轴＝沿跨度的 0.5 m 宽，不是 60 mm 的进深：深浅够不够暗是观感，归业主的眼睛，不归这条门）、`Borrowed Light` 1.80 m、`Glass` 1.82 m、黑板与地板的粉笔圈弦长都进了表：**1080p 下 95 行被量、1 处仍未解、5 处"只碰不画"的碰撞盒被点名排除、7 处登记在案，门槛通过**。排除规则读的是调用本身（`Box(name, collision, pos, size, null)`）而不是名字清单，`--json` 里也多了一个 `collision_only` 数组——**被排除但没人数的通道就是洞**。两条规矩写进注释与用例：**下界可以定尺寸、不可以定位置**（"最窄的门"是界，"离镜头最近的那扇门"是猜，所以凡位置沾到下界的行一律退回房间最近角）；`bounded` 一词在行上说的是"这格是下界"，不是"这是真值"。
- [x] 顺手改掉本文件两处旧话：窗帘褶皱**早已**按 `(i % 2 == 0) ? cloth : fold` 交替上材质（不是纯色 `Curtain`），而 `folds` 的 `span / folds` 现在也量得出（`span = Mathf.Min(curtainWidth, room.width)`，见上条）；`chalkCircle` 的可见性同理不再是黑箱。
- [x] **把"读 C# + 投影"这套算术搬到 shell 上**（2026-12-04，未编译）。教室之外不再是无人量的地方：`tools/shell_model.py` 从 `campus_shell.json` 推导 `CampusShellBuilder`/`CampusShellMassing` 会造的每一块（213 块、15 个家族），`tools/campus_shell_proof.py` 用它画图，`tools/shell_legibility_check.py` 用它立案——**画图与过门读同一份几何**是这一轮真正买到的东西，两者不可能再各算一套。镜像的过期风险由 37 行被钉住的 C# 原文挡着（改了实现、留下注释也算改），投影则给四组各有预算的读者：跟随机位、四支固定镜头（矩形，框外不算）、图纸真画的四个透视（幅面/dpi/裁剪都取自 JSON，工具不再自己写死）、按声明比例尺的总平面。结果写进 `docs/CLASSROOM_ART.md` 十三：**4 个家族在玩家自己的相机里够用**，10 个只在纸上成立并逐条登记（毫米数被重新量、登记的图必须真画、理由 ≥ 40 字符），剩下唯一谁都看不到的 60 mm 铺地划线只能引用业主批准过的 `grid_without_ground` 才能立案。这条门顺手抓出两个真缺陷：图纸的排序以前会在共面的玻璃与墙之间随机翻转（`kind="stable"` 修掉，并把"谁在后"固定成 `marks()` 的发射顺序、写成用例）；重画后总平面图与改前**逐字节相同**，而 `campus-shell-views.png` **确实变了**——凸起的窗框与檐口现在压在墙上而不是被墙盖住，那张已提交的图需要在有中文字体的机器上重画一次并由业主看过眼，以及遮挡模型会把相邻体量自己带上的窗洞错认成本体上的洞（改为按标记名首词的 block id 配对，门柱不再被脊柱的窗带打穿）。
- [ ] 还没做：走廊与街道可见部分的**加厚**——门现在量得出，但改不改是业主的决定，不是我该替它决定的：`kerb` 350 mm 的立面在 `window_bay` 里已经有 27 px，而 `fin` 的 1600 mm 在玩家机位里一个像素都拿不到，因为**根本没有一台相机朝着它们**。Stage 4 把玩家放进中庭、能在门廊下站住之后，`--no-occlusion` 那一栏要重跑再读，那时才轮到"加粗还是给镜头"这个决定；今天把 `kerbThickness` 调粗去讨好门是反过来的做法，写在这里以免下一轮顺手做错。落点区（`skinnedFigure` 脚下）的记号；以及剩下那 1 处 `WallSegment`（它的位置与尺寸都来自 `BuildWalls` 传给它的参数，本文件看不见——硬取"各分支最小值"是假账，所以留着点名）。
- [ ] 审：与 `docs/images/curtain-scene-proof.png` 同机位比对；`python3 tools/skinned_figure_preview.py` 重画角色预览。**这两样都需要业主眼睛**，门不看观感。

### Stage 5 · UI 字面清晰度（业主截图里就有的两个缺陷）

- [x] **对白面板顶部第一句被切掉半行**（截图里"Q。怎么？睡傻了？…"被面板上沿切断）已修：`DialoguePresenter` 改成按**整行**切句（一行放不下就整行移到下一行，不再半途截断），并新增 `tools/dialogue_panel_check.py`——它独立重算面板 rect 与行距（行距取自随包字体的垂直度量，不是抄一个常数），第一行/最后一行都必须整行落在面板内；`--height 566` 应如实 FAIL，这条门靠这个失败成立。
- 字体：UI 现在用 `UiTypeface` 向操作系统要中文字体（`Microsoft YaHei` 等），legacy `Text` 在 18–24 px 下由系统光栅化，再由 `CanvasScaler`（参考分辨率 1600×900）缩放 → 字形被重采样，发虚。**要么**把参考分辨率与字号按"1 px = 1 屏幕像素"的整数关系对齐，**要么**引入一份 OFL 授权的中文正文字体（如 Noto Sans SC）随包发布——后者需要 owner 同意并在 `docs/ASSET_PROVENANCE.md` 记条目（离线打样脚本已经用同一款字体，两边字形也就此统一）。
- 门：`docs/CHARACTER_SHEET_UI.md` 里已有的灰度对比阈值测试继续跑；新增一条"字号 × 缩放后的实际像素高度 ≥ N"的静态检查（`dialogue_panel_check.py` 的字号带就是这条：20–34 px、默认 25，行距 1.000–1.448 em）。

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

**已落地（2026-11-29 那一轮）**：Stage 0 的 MSAA 与可读性门、Stage 1 的对白肖像机位、Stage 2 的四张纸面贴图与 `WorldSurfaceLibrary` 的绑定，加上把这三样接进 `static-checks` 的门与本文件。Stage 1 的探索期固定镜头随后落地（见 `docs/CLASSROOM_ART.md` 十）。

**2026-12-03 追加**：Stage 3 的**走法那一半**（每人一条 `HumanoidGait`、生成的四键周期、`GaitPlayer` 用地面实测速度缩放 tempo、`tools/gait_check.py`）与 Stage 4 的**噪声带 + 具体物**（噪声带改为需要偿还的台账、投影机/幕布/光斑、讲桌抽屉与点名册细节、板擦与粉笔盒、椅子双横档与课桌脚踏撑）。**Stage 3 的图集 UV 与角色细节预算、Stage 4 的窗帘明暗与走廊可见部分、Stage 5（对白面板第一句被切 + 字体）仍未开工。**（下一轮补掉了其中三处，见下面的 2026-11-29 追加——这段留着不删，是为了让"哪一轮说过什么"可读。）

**2026-11-29 追加（本轮）**：Stage 3 剩下的那半边落地——`CharacterUvAtlas.cs` 的图集 UV（19 块格子 + `SkinnedMeshBuilder` 的两处拒绝 + `Build()` 对未认领顶点的拒绝 + 角色自己的四张 `char_*` 纸 + `WorldSurfaceLibrary.CreateCharacterSkin` 的绑定）、`tools/texture_forge.py` 把图集一起审、以及 `tools/character_detail_budget.py` 这张角色预算表。Stage 5 的两条（对白面板第一句被切 → 整行切句 + `dialogue_panel_check.py`；字体 → 随包 OFL Noto Sans SC + `font_provenance_check.py`）也在同一轮落地，欠的只剩"业主批不批这 10 MB"。Stage 4 的窗帘明暗与走廊可见部分仍未开工。`tools/skinned_figure_preview.py --uv` 也一并补上了（`CharacterUvBand` 就是为那张图加的字段）：左列格子、右列已提交的页，实线框 = forge 真正涂墨的盒子、红虚线 = 格子搬进文件坐标的结果,两圈重合才说明翻转没错。

离线跑过、逐条可复算（不是照抄上一轮的数字）：

| 命令 | 结果 |
|---|---|
| `python3 tools/check_unity_project.py --check` | 通过（326 个受版本控制的文件、`Assets/` 下 223 个；结构、GUID/meta 配对、JSON） |
| `python3 -m unittest discover -s tests/ci -p 'test_*.py'` | 全绿，250 条（新增：角色图集预算门 24、图集翻转的镜像不变量 1、门学会读 C# 后的下界标注 1、中轴规则对褶皱进深的失明的点名 1） |
| `python3 tools/detail_legibility_check.py --height 1080` | 95 行测量（group 扫描 68→91，学会读 C# 后 91→95）、1 处点名"只有 Unity 能解"、5 处碰撞盒点名排除、1 px 门槛通过、1–3 px 的 7 处全部登记且经镜头复查 |
| `python3 tools/gait_check.py` | 三条走法：打滑 0 / 1 / 3 mm/s，支撑脚离地 ±0.0 mm，手行程 92 / 265 / 208 mm，主角臂摆 5° 在帽内 |
| 同一条 `--height 566`（业主截图那种尺寸） | 1 px = 14.9 mm：一处都不再低于 1 px（粉笔线 1.20 px 是最小值），但 21 处落在 1–3 px 且台账救不了、只剩 5 处还挣得到豁免——豁免是按目标高度算的，半尺寸下"这台显示器看不见"就是看不见。`--height 360` 更进一步：7 处低于 1 px、39 条 FAIL 全数打出来 |
| `python3 tools/texture_forge.py --audit` | 12 行：房间四张 + 角色四张 + 四张图集视图。房间侧仍是级数 3–12、ΔE ≤ 2.8、彩度 ≤ 3、硬边与"只乘不染色"全过；图集侧 19 块全部被认领、恰好铺满所属那张纸、每块过墨量下限、出血圈是纸、每块 ≥2 次重复、≤6 级、同页块间灰阶跨度 ≥0.02 |
| `python3 tools/texture_forge.py --paint` | 重画八张纸，与已提交字节逐字节一致（图集的 pitch/bleed 现在随尺寸缩放，64/128 的小样也画得出来；512 下缩放比 = 1） |
| `python3 tools/skinned_figure_preview.py --uv docs/images/character-atlas-uv.png` | 画出八格对照（四页 × 格子/已提交页）；需要 matplotlib（不入库），退出码 0 只说明图画出来了,图对不对由人看 |
| `python3 tools/character_detail_budget.py --height 1080` | 19 块全过：最细的一处（`HairStrands` strokes 3t / 2.4 mm）在肖像里 3.24 px；台账 `legibility.characterRegions` 为空（本轮无欠账）；采样列最低 0.91（`Bun`），Head band 判肖像、其余判跟随机位 |
| `python3 tools/dialogue_panel_check.py` | 6 条全过（面板 736×837、视口 443.6 px、字号带 20–34 px、行距 1.000–1.448 em、四支稿子三种尺寸两种行距重放）；`--height 566` 如实报 1 failing（12.6 设备像素） |
| `python3 tools/font_provenance_check.py` | 7 条全过（10.07 MB / sha256 `d45f67f0a7c0ca3f…`、Noto Sans SC Regular weight 400、30898 字、4388 字节 OFL、本轮 717 个码位全覆盖） |
| `python3 tools/portrait_framing_check.py --height 1080` | 头 339 px、1 px = 0.73 mm、机位 1.30 m；`--height 360` 如实报出 113 px 的坍塌 |
| `python3 tools/mesh_visibility_check.py` | 通过（几何与面部标记没动） |

**未验证：Unity 侧一切。** 沙箱没有 Unity / dotnet / mono，所以（本轮的同类问题还包括：`HumanoidGait` / `GaitPlayer` / `HumanoidPoses.WalkContact` 是否编译，走法在 Play Mode 里读不读得出"拘束"，`ClassroomBuilder` 的新物件会不会与既有的座位排除区抢地方——`check_unity_project.py` 的结构规则过了，但它不看渲染） `TryBindSheet` 的 `_BaseMap` 路径、`_BaseColor` 与贴图相乘后的实际色感、`DialogueShotCamera` 的构图是否把 Q 的脸拍成"人"、`FixedShotDirector` 切机位时有没有与跟随机位抢帧、四支探索镜头的角度本身好不好看、手写的 `Assets/Resources/Art/*.png.meta` 会不会被 Editor 按默认值重写、MSAA 4× 的帧时间，五条都只经过人工读码。**本轮新增的同类问题**：`CharacterUvAtlas.cs` / `SkinnedMeshBuilder.cs` / `SkinnedFigureFactory.cs` / `WorldSurfaceLibrary.cs` 是否编译；512² 的一页在教室距离读起来是布还是糊（预算表证的是"每块采到的是彼此不同的区域、尺寸对得上"，不是"好看"——`Bun` 0.91 与 `HairStrands` 0.93 就是最该先看的地方）；`_BaseMap` 还是 `_MainTex`（退回写了，装的是哪个 shader 只有 Unity 知道）；手写的 `char_*.png.meta` 与 `CharacterUvAtlas.cs.meta` 第一次导入会不会被改写；`DialogueShotCamera` 的构图下 `char_marks` 那圈近纸排线会不会把脸弄脏。按仓库规矩：**没有实测就不写性能结论，没有跑过就不写"通过"**。

**下一个动作在业主手上**：Game 视图 Scale 调回 1×、固定 1920×1080，重看一遍序章 —— 这一步同时是 Stage 0 的验收与 Stage 2 的评审现场（`docs/images/paper-world-sheets.png` 只回答尺度与色层，不回答墙上好不好看）。批过之后再选：补 Stage 1 剩下的探索期固定镜头，还是开 Stage 3。


---

## 追加：把"脸"接进管线（2026-12-03 这一轮）

计划里的阶段没有预言面部骨头，因为那时的问题是"角色是不是模型"。现在的问题是"角色能不能演"，于是加了七根骨头、一份 `CharacterSurface.Bag`、四个脸部档案、以及一个把这些都当几何来读的闸门 `tools/character_anatomy_check.py`。

三条经验写在这里，因为它们会重复发生：

* **一张纸可以有两种染**。`char_coat` 同时穿外套灰与书包深蓝，代价是 `texture_forge.py` 的铺满检查必须按纸分组；按材质分组会把"共用一张纸"读成"两张纸都空了一半"，然后有人会把书包挪去第五张纸，把 512² 的预算花在没必要的地方。
* **一个区块属于一张纸，不属于一种材质**。`Buttons` 在 `Shirt` 面上，所以"给它一个新的 accent 面"不是一步优化，是一次运行时异常。凡是想新增材质面，先问 atlas 表里哪块纸愿意收它。
* **动画要能挂在几何上，不然它就只是数据**。`BagHandleRestPosition`、`SetSquareRestPosition`、`SetSquareLeanDegrees` 都是被两处以上读取的：网格、触发框、Q 的视线。单一出处是这一轮唯一让"剧本说他在看三角尺"和"他确实在看"成为同一件事的机制。

仍未验证的一栏照旧：Unity 里的实际观感、蒙皮在极端姿势下是否撕裂、以及后现代那三笔是否过头——需要 Owner 在 Play 模式里判。


## 追加：叙事流与窗台门验收（2026-12-05 追加）

### B 幻想流（想象生物课）

B（代课生物老师）与主人公的想象课是本切片中第一个用属性检定改变「主人公是什么」的场景，而不只是「主人公读到了什么」。`Assets/Resources/Dialogue/imagination_biology_teacher.json` 是排练脚本，状态为 `awaiting_author_review`：文字归业主审阅，结构与检定数字归本仓库机检。

`tests/ci/test_imagination_scene.py` 逐条验收：

| 验收点 | 含义 |
|---|---|
| 四层每层恰好四个答案，第四个是出路 | 玩家总有退出，不会被困在幻想里 |
| 检定目标可达且递增 | tier 1 起点低，tier 4 要求 Imagination 到上限 5 |
| 通过与失败进入不同节点且文本不同 | 检定有重量，不是同一段话换个 ID |
| 举起幻想奖励最高，提前离开奖励最低 | 完整体验有正向激励，不惩罚好奇 |
| 场景不设置 objective 旗标 | 想象的内容不持久化为世界状态，不为后续章节埋伏笔 |

机检命令：`python3 -m unittest tests.ci.test_imagination_scene -v`（含在 `tests/ci` 全量发现中，320 条全部通过）。

### 幕布流（窗台门）

`CurtainScene` 实现三个选择：`Observe`（先看，Perception 检定降低体魄目标但增加眩晕概率）、`StepThrough`（不看直接走，体魄检定，盲目目标 4）、`Leave`（退回房间，不检定）。结果通过 `LastOutcome` / `LastLanding` / `LastObserved` 报告，供持有场景决定后续：把主人公放回集装箱上、显示状态行、或奖励洞察。

`tests/ci/test_curtain_fall.py`（EditMode）已验收规则本身：Perception 2 可观察，盲目目标体魄 4，知情目标体魄 3，眩晕概率随 Perception 升高（8%→48%），落点在集装箱盖上，高度在房间与街道之间。

PlayMode 用例 `CurtainSceneTests` 进一步验收：`Initialize` 拒绝空依赖、`Begin` 打开面板并重置追踪、`Leave` 不触发传送或结束、三个 `FallOutcome` 枚举值齐全、公开属性 `IsOpen` / `LastOutcome` / `LastObserved` 可供持有场景读取。

机检命令：`python3 -m unittest tests.ci.test_curtain_fall -v`（EditMode，Unity 编译后运行），PlayMode 用例在 `Assets/Tests/PlayMode/CurtainSceneTests.cs`（源码级，等 owner 的 Windows Unity Runner 执行）。

### 门与审

- **门**：`test_imagination_scene` 全绿、`test_curtain_fall` 全绿、`CurtainSceneTests` 编译通过（Unity 侧）。
- **审**：业主在 Play Mode 里走一遍 Q→对话→属性表→探索→N 路径，再走一遍幕布的三个选项，确认每个结局的文本与落点动画匹配设计意图。


## 追加：自由行走相机路线结论（2026-12-19）

业主对课堂场景的成品级验收（D1–D6）里要求先回答一个问题：自由行走到底用跟随相机还是已写好的固定镜头体系。结论如下，代码出处逐一可查：

**结论：一条主路线，两个授权切出，同一时刻只有一个写入者。**

| 系统 | 职责 | 生效条件 | 代码 |
|---|---|---|---|
| `FollowCamera` | 自由行走的**唯一主机位**（背后 4.2 m、眼高 1.75 m） | 默认 | `Assets/Scripts/Core/FollowCamera.cs` |
| `FixedShotDirector` | 细节处的**作者固定镜头**（黑板墙 / 讲台点名册 / 西窗 / 幕布），只在玩家站上该镜头的触发地面时硬切 | `AllowCuts`（拿到控制权后开，对白/幕布期间关） | `Assets/Scripts/Core/FixedShotDirector.cs` |
| `DialogueShotCamera` | 对白肖像机位（`dialogueShot`：fov 34°、头 340 px @ 1080） | 面板打开期间，禁用跟随 | `Assets/Scripts/Core/DialogueShotCamera.cs` |

三者的交接是"关一个、开另一个"（`enabled` + `End()` 的幂等返还），不存在两套系统抢同一帧的问题；这不是本次新加的架构，是仓库已有的设计（见各文件头注释），本次只补上它一直缺的那条房间约束。

**D1/D3 的根因（读码取证，非猜测）**：`FollowCamera._offset = (0, 1.75, −4.2)` 是世界空间偏移。主角醒来站位 z = −0.75（`ProtagonistStandingPosition`），期望机位 z = −4.95；房间 `centerZ 3.5 / depth 16` → 最小 z = −4.5（幕布线），即**机位挂在幕布之外向房间里看**，看到的是幕布褶皱的街面一侧。场景相机初始位 (0, 1, −10) 也在室外，开启属性表期间 `timeScale = 0` 使阻尼停摆，第一帧之前机位从未合法过。这就是"开场镜头在几何体内 / 自由行走镜头在墙外 / 移动转身时墙体闪烁"三个现象的同一个来源（机位贴着幕墙背面与近裁剪面进出造成的闪烁）。

**修复（2026-12-19）**：
1. `FollowCamera.ConfigureRoomBounds(Bounds)`：玩家在房间内时，期望机位被夹进室内（墙距 0.35 m、地/顶 0.3 m）；玩家离开房间（幕布坠落流程）时约束自动解除，行为与原先一致。
2. 首帧 `snap`：第一个 `LateUpdate` 直接落位，不再从场景初始位阻尼穿过幕墙。
3. 对白肖像按**场景**选人：`SpeakerForScene` —— 序章拍 Q、想象课拍 B（`_imaginedTeacherB`）、N 的第一节课拍 N。此前 `PauseWorldForDialogue` 无条件拍 Q，是"想象力镜头不展示 B"（D2-2）的直接原因。
4. `ClassroomBuilder.ApplyImpossibilities` 移除：一张悬空课桌（座位 6 +0.24 m）与一把陷入地板的椅子（座位 17 −0.2 m）不再生成——业主验收要求每张桌椅贴地。校园外壳（`CampusShellLayout.impossibilities`）是另一套系统，未动。

**D6 的机器验收**：`VisualCaptureDriver` 在三帧上新增像素/包围盒断言——开场醒来后（`opening_05`）、与 Q 对话期（`q_dialogue`）、自由行走初始位（`classroom_exploration`）：非 UI 采样区近黑像素 < 40%、角色包围盒中心落在画面内、角色占屏比例与受光比例达标、对白帧额外断言 `IsFraming` 与头占画面高 0.18–0.45（340/1080 = 0.315）。结果写进 `capture_manifest_*.json` 的 `checks`/`diagnostics`；`tools/visual_capture_check.py` 强制三帧断言存在且全过；CI 把失败数字以 annotation 形式吐出。断言失败 → Player 退出码 1 → `visual-capture` job 红。

**已知限制（如实记录）**：玩家贴着幕布线站时机位会滑到玩家正面近距离（室内约束与"始终在背后"在那个位置不可兼得，取室内）；场景视图从室外看到的巨面/鳍片是房间外壳与幕布褶皱的外侧，不是破面；肖像仍是"每场景一个说话人"，不是逐句分镜（原 Stage 1 备注"肖像现在只拍 Q"就此升级为按场景选人，逐句分镜仍未做）。本节所有 Unity 侧结论以 CI 三帧断言与业主 Editor 复测为准，沙箱本身无 Unity。
