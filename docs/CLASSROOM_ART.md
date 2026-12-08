# 开场教室与主角：美术与技术说明

本文件记录本次「开场教室场景 + 主角建模」的实现依据、构图规则和尚未验证的部分。中文为主，规格数字与代码/JSON 中的值一致，改代码时请同步改这里。

范围：分支 `arena/17fb699e-post-school`。作者授权本项目在视觉上比 Where Is School **更大胆**，两个项目为互不相干的平行项目，因此只借鉴"低饱和色块、硬边低多边形、尺度失衡的超现实感"这一**视觉气质**，不共用世界观、不导入任何参考模型/贴图/文案，也不复用其角色造型。

## 一、唯一真源：`Assets/Resources/World/classroom_layout.json`

教室的每一个位置都在这个 JSON 里，运行时构建器（C#）和离线平面打样（JS）读同一份数据。手改坐标后两边会一起变，不会出现"代码里一套、图上另一套"。

坐标约定（写进 JSON 的 `note`）：

- `+z` 指向黑板墙，`-z` 指向出口墙；`+x` 为东，`y` 向上；单位米。
- 房间 `12.4 × 16.0 × 3.5`，`centerZ 3.5`（所以 z 从 −4.5 到 11.5），墙厚 0.26。
- 只有两个键、写成 `{ "x": …, "y": … }` 的对象是 C# 的 `Vector2`（`teacher.entryPath`、`teacher.stand`）：那里的 `y` **就是世界 z**。`JsonUtility` 按字段名填结构体，一个 `z` 键不会被读、也不会报错——点会默默落在 z = 0 上，平面图照样画对，只有 Editor 里的验证会说她在教室里横穿。`tools/check_unity_project.py` 因此拒绝写 `z` 的点，`tools/teacher_n_proof.py` 与 Unity 读同一个键。
- 门窗用**沿墙距离** `centerAlong` 表示：前/后墙从 `minX` 起往 `+x` 量；西/东墙从 `minZ` 起往 `+z` 量。这条约定只写在 `ClassroomLayout.WallAlongOrigin` 一处。

硬性清单（CI 会逐条查）：

| 项目 | 值 |
|---|---|
| 座位 | 6 列 × 4 排 = **24**，列 `[-4.9,-3.5,-2.1,2.1,3.5,4.9]`，排 `[2.9,4.5,6.1,7.7]` |
| 黑板 | 5.6 × 1.45，sill 1.0，粉笔槽 0.16 |
| 讲桌 | (0, 9.9)，1.7 × 0.8 × 1.02，配一把转过去的教师椅 |
| 窗户 | **2 扇**，都在西墙（沿墙 11.0 / 7.0，宽 2.3，sill 0.95，高 1.9）；`treatment` 分别为 `dusk`（裸窗）与 `curtain`（被幕布遮住） |
| 门 | **2 扇**：后墙员工门（沿墙 1.7，1.05 × 2.2）+ 前墙出口（沿墙 2.2，1.35 × 2.35） |
| 醒来桌 | (0, 0.5)，2.2 × 1.6 × 0.82，椅背朝后拖开并转过 34° |
| 吊灯 | 4 盏；第 4 盏倾斜 4.5° 且降到 3.05 m |
| 地面粉笔圆 | 圆心 (0, 0.5)，r = 1.45，16 段——与醒来桌同心，是刻意的梦境处理 |
| 前墙 | **不存在**。`frontWall.exists = false`，整面由一幅 12.4 m 宽（正好等于房间面宽，两角不留天光缝）、3.42 m 高、垂到地面的幕布代替 |
| 门外 | 街道在教室地面下 **4.2 m**；集装箱盖比教室地面低 **5.7 m**，蓝色，12 × 6 m，高 2.0 m |
| 晾衣绳 | `lineY = 1.0`（世界高度），跨 x −9…9，8 件衣服，在集装箱上方 |

两扇门为什么这样放：后墙门若不与黑板错开，验证会报"门开在黑板里"；前墙门若不避开醒来桌，会报"门开在主角桌上"。这类检查在 `ClassroomLayout.Validate`（C#）和 `tools/check_unity_project.py::check_classroom_layout`（CI）里**各写一遍**，因为 CI 里没有 Editor，C# 规则跑不起来。

## 二、后现代／超现实怎么落地

不从"堆装饰"入手，而是从**构图规则**入手。每条规则都能在代码里找到对应实现：

1. **尺度失衡**：16 m 进深对 24 个小桌，前区留出大片空场，主角度假想机位永远能看见"人很小、房间很大"。醒来桌被孤零零放在前区正中，与自己的粉笔圆同心——像平面图上的一处标注，而不是一件家具。
2. **错位的秩序**：24 张桌严格整齐，但第 07 张悬空 0.24 m、第 18 张椅子沉进地面 0.20 m。只破坏两处，秩序感才站得住。
3. **手绘线压过实体**：粉笔圆、黑板上的圆圈/箭头/四道竖线、墙上三行看不清的字、四角的短刻线，全部用薄片几何体画出来，不做贴图。真实感来自"这些是有人画上去的"，而不是材质精度。
4. **悬空的非照明物**：四盏吊灯里有一盏倾斜 4.5° 并下垂到 3.05 m；另有两条吊绳从天花板垂下来，却什么也没挂。
5. **门是墙上的洞，不是贴纸**：每面墙按开口切成若干块实体板（`WallSegment`），门洞是真的空腔，门框、观察窗、把手都是独立构件。窗外与观察窗后面用同一块"纸白"发光面，暗示外面有光但没有具体景象。
6. **低饱和固定色块**：整套颜色收在 `ClassroomArtPalette`，灰玫瑰砖红、雾蓝、鼠尾草绿、米白、深藏青、赭石，全部低饱和，**只有主角身上的袖标是饱和红**——从任何角度看，人都是画面里唯一"不属于这里"的色点。

## 二·五、缺掉的那面墙：幕布、黄昏、六米

这一节记录本轮新增的构图决定，因为它是整个开场里唯一一个**把房间打开**的动作。

**为什么缺的是前墙（−z / 出口侧）。** 需求里"身后没有墙也没有窗户"的"前"有歧义。取"前墙 = 出口侧"这一解释，理由有三：出口门本来就在这面墙上，门洞天然是"人容易从那里掉下去"的位置；两扇窗都在西墙，于是"被帘子遮住的窗"和"被幕布代替的墙"可以共用同一套布料语言，遮住的窗成为缺失墙的伏笔；平面图上，一面虚线加一块布比在实墙上开一个六米高的洞更好读。**若作者不同意这个解释，只需要改 `windows[i].treatment` 两个字符串，墙体本身不用动。**

**构图规则（都能在代码里指到）**

1. **房间是暖的，外面是冷的。** 室内全部沿用既有低饱和色（米白墙、鼠尾草、赭石）；室外只用平涂色块，天空是**六条几何色带**（`DuskSkyHigh` → `DuskLow`），没有渐变 shader、没有贴图——这样离线校样图能读到同一份颜色。
2. **全场景唯一的饱和色是集装箱。** `ContainerBlue #2F6E8C` 只出现在它身上，用来在"一片灰紫的城中村"里一眼指出落脚点。主角袖标的 `#B8442F` 是室内唯一饱和色，两个色点在同一画面里互相指认。
3. **晾衣绳是"有人在住"的唯一证据。** 八件衣物是薄片加轻微扭转（`LaundryLine.garments`），不做布料模拟；读的是剪影，不是褶皱。
4. **幕布用两种颜色做出折痕。** 26 折，交替 `Curtain #B8AE9A` / `CurtainFold #9C9280`，卷帘轨道与下摆各一条，门口留一道黑缝——那道缝是"后面不是墙"的唯一暗示。
5. **被遮的窗用同一块布，同样垂到地。** `window_west_south` 的幕布与前一模一样，读者第二次看到它才会意识到前墙那块是同一件东西。
6. **落差是量出来的，不是写死的。** `fall.roomFloorAboveStreet = 4.2`，`groundY = -4.2`，`DropMetres() = room.height - (groundY + containerHeight) = 5.7 m`。早期版本把 `groundY` 写成 0，落差算出来只有 0.9 m——**这张校样图第一次跑就把它抓出来了**。

**判定规则（`CurtainFallRules`，纯函数，可离线测）**

| 选择 | 检定 | 阈值 |
|---|---|---|
| 先掀开看 | 感知 | ≥ 2 才看清落脚点 |
| 不看就走出去 | 体魄 | ≥ 4 |
| 看过再走出去 | 体魄 | ≥ 3（看得见盖子，目标变低） |
| 观察的代价 | 腿软概率 | `8% + (感知−1)×10%` → 8/18/28/38/48% |

腿软仍会落在盖子上，但是以"摔"的姿态（`FallOutcome.CrashedOnContainer`）；体魄没过同理。**体魄是这个体系里唯一能接住下落的属性**——五个属性里没有敏捷，这一点写进了常量注释。随机只出现在"腿软"一处，且用注入的 `rollPercent` 委托，便于测试。

**坠落是两套系统分开做工。** 姿态（`HumanoidPose.CrashOnContainer` / `LandingBrace`）只管身体，`CurtainScene` 的协程只管位移（`HumanoidAnimator.PlaceAt` 逐帧推），剪片本身**不含世界位移**。第一版让剪片的根偏移同时承担位移，两套系统都在动，落点会双倍——这条写进了 `HumanoidClip.FallFromTheCurtain` 的文档注释。

## 三、代码结构

| 文件 | 职责 |
|---|---|
| `World/CurtainFallRules.cs` | 幕布场景的全部数值与判定（纯函数，无 Unity 依赖除 `Mathf`） |
| `World/DuskCityBuilder.cs` | 窗外世界：天空色带、落日、街、五栋楼、晾衣绳、蓝集装箱 |
| `Prototype/CurtainScene.cs` | 幕布交互：三选项、抬幕布、坠落协程、结果卡 |
| `Assets/Scripts/World/ClassroomLayout.cs` | JSON → 强类型模型 + `Validate()`：24 座、门窗不穿墙角、门不撞黑板/主角桌、主角桌前留 0.70 m 站位 |
| `Assets/Scripts/World/ClassroomBuilder.cs` | 纯几何装配：墙体与开口、门/窗构件、黑板与粉笔痕、讲桌、24 套桌椅、醒来桌、吊灯、地面与墙面标记、碰撞盒 |
| `Assets/Scripts/World/ClassroomArtPalette.cs` | 唯一调色板（结构色 + 三处点缀色 + 主角专属色） |
| `Assets/Scripts/World/WorldSurfaceLibrary.cs` | 唯一材质所有者，实现 `IClassroomSurfaceProvider`；负责释放 |
| `Assets/Scripts/Character/HumanoidRig.cs` | 19 骨骼骨架 + 两套比例表（主角 / Q），带 `Validate()` |
| `Assets/Scripts/Character/ProceduralSkeleton.cs` | 骨架数据、绑定姿势、线性混合蒙皮（LBS）与权重校验 |
| `Assets/Scripts/Character/SkinnedMeshBuilder.cs` | 环形拓扑管体 / 椭球 / 四边形 / 盒体，按骨架权重写入顶点 |
| `Assets/Scripts/Character/SkinnedFigureFactory.cs` | 造型本体：把比例表变成一张带 4 个材质子网格的蒙皮网格 |
| `Assets/Scripts/Character/HumanoidPose.cs` | 姿势表（骨骼 → 局部旋转）+ 根高度偏移；全部关键姿势在这里 |
| `Assets/Scripts/Character/HumanoidClip.cs` | 手写关键帧片段：`WakeFromDesk` / `StandingIdle` / `ClassmateIdle` / `ClassmateWalk` |
| `Assets/Scripts/Character/HumanoidAnimator.cs` | 播放器：采样、crossfade、`Time.unscaledDeltaTime`（对话暂停时也能演） |
| `Assets/Scripts/Character/CharacterSkin.cs` | 六槽材质（body/hair/coat/shirt/accent/bag：bag 可空，空则退回 coat，绝不退回 body）+ 四角色色板 |
| `Assets/Scripts/Character/ProceduralStudentModelFactory.cs` | **LEGACY**，只给 `VisualCalibrationSceneBuilder` 当对照，游戏内不再调用 |
| `Assets/Resources/Dialogue/classroom_teacher_n.json` / `_revisit.json` | N 的两段对白（第一节课 / 之后的短对话），`status: owner_authored_excerpt`，待作者审定 |
| `tools/teacher_n_proof.py` | 她的证明图：蒙皮复算 + 排版，出 `docs/images/teacher-n-proof.png` |

`PrototypeSceneBootstrap` 的改动：删掉旧的硬编码灰盒教室（4 张桌 A–D、占位黑板）、旧 14 槽 `MaterialAt` 调色板、旧 `BuildProtagonistPoseRig`；改为读布局 → 建教室 → `SkinnedCharacterBuilder.Create` 生成主角与 Q → `HumanoidAnimator.Play(WakeFromDesk)` → 起身结束接 `StandingIdle`。序章不再手写"转五个枢轴"的协程，改为等片段的**自己的时钟**（`while (_protagonistAnimator.IsPlaying ...)`），所以改关键帧时间不会和剧情脱节。Q 的走近动画只驱动根节点位移，腿部动作交给 `WalkCycle` 片段——这是蒙皮角色的正确分工（片段管姿势，代码管位移）。未命名同学、出口两个占位交互物**重摆了位置**，全部挪到前区空场，不再和 24 套桌椅或讲桌重叠。书包与三角尺不再是占位：前者是主角背上的一层布（见第八节），后者立在讲台的横梁前，`PrototypeSceneBootstrap` 只留一个跟着几何走的触发框——它的摆位由 `ClassroomBuilder.SetSquareRestPosition(_layout)` 算出来，所以搬动讲台不会让 Q 看向别处。

碰撞：地板、天花板、四面墙各一组盒体，**两个门洞都留空**，玩家可以走进任何一个门；门楣上方有盒体挡住越顶。**24 套桌椅现在都有实体碰撞**（每张桌一个盒体、每把椅子一个盒体，覆盖座面到椅背），醒来桌与讲桌同样是障碍。碰撞体挂在摆放组上而不是每个零件上，物体数量不涨。代价是玩家会被椅子挡住，这是作者要的"真的能撞到东西"。

角色碰撞：主角用 `CharacterController`（2 m 胶囊，中心在原点，脚在 −1 m）；Q 的交互触发器是一个 `CapsuleCollider`（`isTrigger`），挂在 Q 根节点下，不参与物理推挤。

## 四、角色：真骨骼 + 手写关键帧（本轮重写）

旧的"部件堆叠"模型（约 40 个胶囊/盒子挂在 5 个枢轴上）已被删除。现在两个角色共用一套 **19 骨骼蒙皮骨架**，造型是程序化生成的**单张网格**：

| 项 | 值 |
|---|---|
| 骨骼 | `Hips, Spine, Chest, Neck, Head, Shoulder_L/R, UpperArm_L/R, Forearm_L/R, Hand_L/R, Thigh_L/R, Shin_L/R, Foot_L/R` |
| 每顶点影响 | 最多 4 个，关节处按距离混合 |
| 网格 | 一个 `SkinnedMeshRenderer`，4 个子网格 = 皮肤 / 头发 / 外套 / 衬衫（脸部画线与领口在最后一格） |
| 片段 | `WakeFromDesk` 3.40 s · `StandingIdle` 6.00 s 循环 · `ClassmateIdle` 7.05 s 循环 · `WalkCycle` 1.10 s 循环 |
| 时间源 | `Time.unscaledDeltaTime`，对话把 `timeScale` 压到 0 时动画照常 |

为什么这么做：参考项目里的人只是整体剪切平移，没有骨骼；真蒙皮让肘、膝、腰在弯折时是**曲面**而不是两个圆柱互穿，也让"同一个片段在两个人身上跑"成为可能——差异全部来自比例表，不来自第二套动画。

## 五、主角：年龄"卡在中间"怎么做出来

设定是"成年之后因为说不清的原因回到学校，并迷失其中"。所以造型上**不能**给出任何一个能让人一眼定年龄的特征。做法是让两套比例互相打架：

| 部位 | 选择 | 为什么 |
|---|---|---|
| 总高 | 1.72 m，**7 头身** | 儿童约 6 头身，成人约 7.5；7 正好落在两边之间 |
| 肩 | 肩点间距 0.426 m，窄 | 少年感 |
| 胸廓 | 深 0.235 m，成年体积 | 与窄肩冲突 |
| 前臂与手 | 相对更长、指节有画线 | 成年人的骨架 |
| 服装 | 长外套（成人行为）配学校衬衫领（学生制度） | 一件衣服里放两个人 |
| 脸 | 长椭圆脸 + 成年下颌 + 少年颧骨；**无**胡茬、**无**婴儿肥、**无**妆容 | 抹掉所有年龄线索 |
| 面部裂缝 | 从头顶裂到脸颊的一条铅笔线，旁边还有一条**对不上的**第二条线，左眼是一条画的缝、右眼是一个空洞 | 两张不同年龄的脸共用一个头；这是"迷失"的视觉锚点 |
| 头发 | 两侧短、头顶长且往错的方向翘，硬边几何片 | 不是校规发型，也不是职场发型 |
| 袖标 | 右臂一道饱和红袖标，没有编号 | 像学校发的，但哪个学校都没发过 |
| 待机 | 一次性 6 s 循环：呼吸、左右看、重心偏移永不落定；起身后先"没站稳"再进入待机 | 人是"被放在这里"的，不是"站在这里"的 |
| 骨架 | 与 Q 完全相同（19 骨），差异只来自比例表 | 一套片段两个人用，人物差异是**身体**的而不是动画的 |

性别与族裔刻意不编码：没有可读的第二性征，没有发型/肤色/服饰的文化标记。玩家看到的是一个"学生/成年人"的模糊体。

### Q：同桌

Q 和主角共用骨架与片段，但比例表换成 `HumanoidProportions.Classmate()`：更矮（1.615 m）、头骨更小（6.87 头身）、肩更窄、颈更长。造型层再补三点：

- **脸几乎是空的**：两条水平的眼线 + 一条完全水平的嘴，没有裂缝、没有瞳孔。
- **头发太整齐**：平贴的一片，没有翘起的方向——Q 身上唯一"符合规矩"的地方。
- **待机不对**：`ClassmateIdle` 里没有呼吸，头是**阶梯式**转动（0.15 s 内几乎瞬移 22°），身体其余部分不动。主角的待机每帧都在飘，Q 的待机在大部分时间里完全静止，然后突然换一个方向。

骨骼标尺（米，地面为 0；`HumanoidProportions` 里的值，`Validate()` 会核对脚踝与头顶）：

```
主角 Proportions.Protagonist()
  踝 0.070   膝 0.460   髋关节 0.870   骨盆(hips) 0.940
  肩 1.370   颈 1.420   头骨 1.480     头顶 1.725（申报 1.72）
  1.72 m / 7.02 头身

Q Proportions.Classmate()
  踝 0.065   膝 0.425   髋关节 0.800   骨盆(hips) 0.860
  肩 1.260   头顶 1.615
  1.615 m / 6.87 头身
```

每个骨骼是"自己那一段的起点关节"：`Thigh` 是髋关节（不是髋的高度），`Shin` 是膝盖，`Foot` 是脚踝，脚底在踝下 `ankleHeight`。这条约定让"转髋"和"抬腿"是两件事——早期版本把 `Thigh` 放在膝盖高度，抬腿会从膝盖开始折，`Validate()` 现在会拦住这种错误（关节顺序 ankle < knee < hip）。

## 六、离线验收：`docs/images/classroom-plan-proof.js`

```bash
cd /tmp && npm i @napi-rs/canvas      # 依赖不入库
NODE_PATH=/tmp/node_modules node docs/images/classroom-plan-proof.js \
  Assets/Resources/World/classroom_layout.json docs/images
```

产出 `docs/images/classroom-plan-proof.png`：俯视平面（+z 朝上、不镜像）+ 正立面（朝向黑板，含 0.5 m 高度刻度与 1.72 m 主角剪影）。脚本同时重算所有布局约束，有问题会写进图里并以退出码 1 结束。

**这不是 Unity 渲染。** 它只证明坐标、开口、间距、遮挡关系自洽；材质、光照、相机实际观感、中文字体都不在其中。图中圆点代表主角醒来的位置，红色是"被破坏/不可能"的标注（悬空桌、下沉椅、倾斜吊灯）。

### 幕布场景的离线校样：`tools/curtain_scene_proof.py`

```bash
python3 tools/curtain_scene_proof.py           # → docs/images/curtain-scene-proof.png
# 中文字体：CURTAIN_PROOF_FONT=/path/to/NotoSansSC-Regular.ttf
# （沙箱里用 npm pack @expo-google-fonts/noto-sans-sc，取 400Regular 的整字 TTF）
```

六格：**A 幕布垂着 / B 掀开后 / C 平面 / D 裸窗 / E 被遮的窗 / F 规则清单**。和平面打样一样，它读 `classroom_layout.json`，颜色从 `ClassroomArtPalette` 抄一份（改色时两边一起改）。

它存在的理由只有一个：这个沙箱没有 Unity，而"幕布是不是真的到地、门外是不是真的没墙、落差是不是真的六米"是**可以被数值验伪**的。第一次运行就证明了这一点——落差当时算成 0.9 m，图上的人物落在与教室地面几乎齐平的集装箱上，一眼就不对；`fall.roomFloorAboveStreet` 因此才被加进布局并写进 `Validate` / CI。

**同一张图也撒过一次谎，值得记下来。** A 格原本把 26 折均摊在 `room.width` 上，压根没读 `frontWall.curtainWidth` 与 `curtainCenterAlong`——于是 `curtainWidth` 是 10.6 m（12.4 m 的房间两头各空 0.9 m）的那几轮，图上是满幅的布，Unity 里却是两条漏光的缝，而 `ClassroomLayout.ValidateFrontWall` 正为这件事抛异常（`CurtainFallTests` 两项在 Unity 里红，静态检查却全绿，因为它只查 `curtainWidth >= 0.7 × width`）。现在 A 格的褶皱按 `Mathf.Min(curtainWidth, room.width)` 与 `MinX + curtainCenterAlong − span/2` 摆，与 `ClassroomBuilder.BuildFrontCurtain` 一一对应；布不够宽时**把缺口本身画成天光并标出米数**，而不是写在标题里。`tools/check_unity_project.py` 也补上同一条"两端必须盖到角"的规则（`tests/ci/test_check_unity_project.py::test_a_wide_curtain_pulled_off_one_corner_is_rejected`），因为"够宽"和"盖住"是两件事：9 m 是 12.4 m 的 73%，能过宽窄规则，两头仍然各漏 1.7 m。

**它仍然不是截图。** 图里没有 Unity 的光照、没有字体解析、没有摄像机、不能证明任何一行 C# 能编译。要判断"好不好看"，只能在 Editor 里看。

## 七、N：代课老师

她是第三个角色，也是第一个**成年人**。她进场的整条链路（造型 → 骨骼姿势 → 片段 → 走位 → 交互 → 对白）都是数据驱动的，没有任何一处为她写第二套骨架或第二套动画。

| 项 | 值 | 在哪 |
|---|---|---|
| 身高 | 1.650 m，**7.37 头身**（主角 7.02、Q 6.87） | `HumanoidRig.TeacherN()` |
| 肩宽 | 0.320 m（主角 0.41），头因此显小 | 同上 |
| 头长 / 半径 | 0.224 / 0.079 m | 同上 |
| 胸深 | 0.106 m | 同上 |
| 骨架 | **同一套 19 骨**，同一 LBS 权重场 | `ProceduralSkeleton` |
| 造型 | 单张网格第 4 个 `FigureRole`：齐耳短发（bob）、开衫、衬衫 | `SkinnedFigureFactory` 的 `role == FigureRole.TeacherN` 分支 |
| 姿势 | `TeacherAtPodium()` 原地站着、双手撑讲台 | `HumanoidPose` |
| 片段 | `TeacherAtPodiumIdle()`，3.6 s 循环，三拍 | `HumanoidClip` |
| 走位 | 后墙员工门 → 沿黑板墙 → 讲台后 | `classroom_layout.json` 的 `teacher` |

**为什么她值一个 `FigureRole` 而不是"改一改 Q"。** 三个角色共用骨架与片段，差异全部来自比例表；但"成年人"不能靠缩放得到。她的肩宽 0.320 m 比主角的 0.406 m 窄 0.086 m、头身比 7.37 比主角的 7.02 高出 0.35；手臂却是按成年人给的——前臂 0.265 m、手 0.235 m，而她的身高只有主角的 0.959，所以手臂相对她自己的身体是**偏长**的，这正是她能不弯腰就把手腕搭到 0.44 m 外讲台上的原因。这些数字合起来才是"她比学生更像一个已经定型的人"。造型层再叠三件事：齐耳短发（壳比颅骨宽、从眉线后退、下颌处切平，加两片侧板把耳朵露出来）、开衫下摆落在大腿中段且**不到膝**（`SkinnedCharacterTests.TheTeachersCardiganHangsBelowHerHipsAndStopsAboveHerKnee`）、以及脸上唯一有完整五官的一张脸（眉、下眼睑、低于鼻底的嘴、嘴角向下 2 mm、鼻翼两条软纹）。

**色阶是她的辨识度。** 三个角色是三个明度键：主角深（外套灰值 0.430）、Q 中（0.475）、N 亮而冷（开衫 0.645）。她的头发也刻意不是最深的（0.300，主角 0.160、Q 0.227）——深色 bob 会和两个学生的后脑勺在远处合成同一个剪影。这条规则写成 EditMode 测试（`HumanoidRigTests.TeacherIsTheBrightColdValueKeyOfTheCast`）。

**片段的三拍，以及那一段"没有事发生"。** 0.7 s 点头（颈 18°、头 14°、根下沉 20 mm）、2.0 s 右手离开讲台翻名册（上臂 −62°、前臂 −78°、颈转头 14°）、3.4 s 抬头看教室。**1.0–1.5 s 与 2.5–2.9 s 是回到基准姿势的空拍**：整条循环里她不动的时间比动的时间长，因为"手势加不成掌控"正是这个角色的演法。她的肩膀全程不随呼吸起伏（主角的待机会），这一条也写进了片段注释。

**走位不写在代码里。** `teacher.entryPath` 三个点从员工门沿黑板墙到讲台后，`stand` 是她的标记点，`standYaw = 180`。玩家看见的是 `PrototypeSceneBootstrap.AnimateTeacherEntry()` 按路径长度与 `entrySeconds` 推根节点、由 `WalkCycle` 片段管腿；停下后 0.45 s 转身，再切到 `TeacherAtPodiumIdle()`，并 `CaptureBaseHeight()`（讲台姿势会抬髋 12 mm，基准高度要在切片段之后取，否则她在原地上下跳）。到达后才置 `Objective: teacher_arrived`，`RefreshTeacherPresence()` 据此开关交互体——所以读档回到"她已经到了"的房间，人也站在那里。

**她能被交互到。** 根节点上一个 `isTrigger` 的 `CapsuleCollider`（中心 0.82 m、半径 0.45 m、高 1.64 m）+ `Inspectable`，走上去按 E 就进对话，和 Q 的入口是同一套。**注意 `_conversationTarget` 没有改成她**：Q 的对白入口不变，N 走的是自己的两个 `DialogueRunner`。

**对白路由。** 序章结束前任何交互都还是序章（Q）；序章之后 `ResolveScene()` 看 `Recollection: n_first_class_heard`：没有就给 `classroom_teacher_n`（她的第一节课，一次），有就给 `classroom_teacher_n_revisit`（之后每次都是同一段短对话）。两份 JSON 的 `status` 都是 `owner_authored_excerpt`——**这是我按作者此前的中文语气续写的排演稿，尚未经作者逐句审定**，与序章那份从 Where Is School 逐字导入的摘录不同。她的第一节课有一个五选一的提问节点（B 老师去哪了 / 课本还没发 / 生态系统 / 受精卵 / 什么都不问），每个分支都会回到同一条"自习"收尾，其中"课本还没发"会置 `Objective: textbook_missing`。

**她的证明图：`docs/images/teacher-n-proof.png`**（脚本 `tools/teacher_n_proof.py`）。七格：A 三人同一比例尺（含 1.72 / 1.61 / 1.65 m 与 7.02 / 6.87 / 7.37 头）、B 讲台循环四个关键帧（正面视角看不见的点头与手向前，用同一套 FK 算出的毫米数标在下面）、C 她的脸放大 3 倍叠上标准的脸部比例带（眼线 0.47–0.53、鼻底 0.30–0.36）、D 三套色阶与灰阶条、E 平面走位、F 参数表、G 开场时间线。

```bash
python3 tools/teacher_n_proof.py docs/images/teacher-n-proof.png
# 依赖 matplotlib + numpy（只在生成时安装，不入库）；无中文字体依赖，图内文字全英文
```

**这张图是蒙皮画出来的，不是拼贴。** 脚本为每个角色建一套与 `ProceduralSkeleton` 同构的骨骼表，把静默态网格点按最近两根骨骼做线性混合蒙皮（混合带 0.06 m），再用正交投影画轮廓——所以 B 格里弯腰时的袖子、下摆会跟着弯，而不是几个圆柱互穿。**它有一处诚实的缺陷**：正交投影没有深度排序，只能按材质手动定画序（裤/靴 → 开衫 → 皮肤 → 头发 → 衬衫），并且视角固定在正面 0°。绕 y 轴转 35° 试过，轮廓在袖口与下摆处会撕开，已回退；代价是**点头和手向前在图上根本看不见**（这两种位移主要在 z 轴），所以 B 格改用文字标注实测位移（点头 头 −5.7 mm；翻名册 手 +138 mm 向上、31 mm 向内；抬头 头 +2.6 mm）。这些数字由画图同一个 FK 现算现写，不是手抄的。

## 七·二、造型细化（本轮新增）

### N 的开衫门襟：从"两条竖线"改成真正的 V 领

原来门襟是**两条平行的竖条**（x = ±0.026，各 11 × 115 mm），盖在开衫表面 1 mm 处。平行竖条在视觉上读作**大衣的门襟（placket）**，不是开衫——开衫的定义性特征就是领口敞开、露出里面的衬衫。

改成 V 领的过程里，**画图抓出了两个用代码审阅发现不了的错误**：

1. **倾角符号反了。** 第一版 `leanSign = +1`，结果是两条边在**领口收拢、在腰部张开**——一个倒过来的 V，读作燕尾服下摆。`docs/images/cardigan-v-proof.png` 第一格就是这个错版。
2. **门襟条超出顶点，两条边在腰部以下交叉。** 第二版把条长给成 115 mm、中心给在 20 mm 高度，算出来的内下角在 **−29 mm 处穿过中线**，形成一个明显的 X。第二格是这一版。
3. **衬衫只补了一部分缝隙。** 单块 60 mm 的方格放进从 77 mm 收到 0 的缝里，上面留边、下面戳穿——读作"打了一块补丁"。第三格是修正版：**三段叠起来的衬衫**，每段宽度按**它自己下边缘处的缝宽**取，所以永远窄于它所在的位置。

最终参数是**解出来的**，不是调出来的：门襟半长 86.2 mm、中心在脊椎上方 (28.2, 53.0) mm，使每条门襟的**内下角恰好落在 (0, −29 mm)**（两条边的交点，也是开衫重新合拢的高度），外上角落在领口 135 mm。**因为两条内边都收敛到同一点并在那里结束，它们不可能交叉。** 缝隙宽度：领口 **77 mm**、胸 24 mm、腰 0。

`tests/ci/test_cardigan_opening.py` 把这三条不变式钉死：**向上变宽**、**在腰部汇合且不交叉**、**每段衬衫既不戳穿也不覆盖不足**。第三条在写作时就抓到了我自己的一个 5 mm 溢出。

**必须说明的：** 这张图是从 `SkinnedFigureFactory.cs` **直接读常量**画的（正则读 `const float`，读不到就退出并报错），所以它不会在代码改动后还继续"正确"。但它**仍然不是 Unity 渲染**，开衫的 `squashZ` 压缩、光照、材质都没在图上体现。

## 七·五、序章演出层（本轮新增）

序章的 19 个节点文本**一个字都没动**。新增的是"演出"——谁在看谁、什么时候转开——而不是台词。

**为什么要加。** 序章原本只有对话框在动：房间里三个人都站着，姿势由 `ClassmateIdle` 一个循环撑完全程。最刺眼的是 `q_who_look` 这一行——作者写的舞台提示是"（Q 看向讲台上的三角尺）"，**却没有任何东西真的让 Q 去看**。一句话描写一个动作，不等于把动作做出来。

**接线方式。** `DialoguePresenter` 新增 `NodeShown` 事件，在 `Begin()` / `Advance()` / `Choose()` 之后各报一次当前节点 id（同一节点不重复报）。`PrototypeSceneBootstrap.BeginDialogue()` 订阅它，用一张 `switch` 表把 **节点 id** 映射到一个**一次性片段**：

| 节点 | 节拍 | 片段 |
|---|---|---|
| `q_1` | 他开始搭话，人已经转过来 | `ClassmateTurnBeat` |
| `q_who_look` | 看向讲台上的三角尺 | `ClassmateGlanceBeat(θ)` |
| `q_zero` / `q_blank_1` / `q_absent_1` | 视线离开主角、转到黑板方向（这几句他是在背书，不是在说话） | `ClassmateAwayBeat` |
| `q_exam_end` | 审问结束，收回普通学生的站姿 | `ClassmateIdle` |

**为什么是查表而不是逻辑。** 节点 id 若被改写或删除，对应的节拍**静默消失**——少一个手势，绝不会卡住对话。这是刻意选的失败方式。

**`q_who_look` 的转角是算出来的，不是调出来的。** Q 走到 `(-1.9, 0, -0.1)` 停下，`AnimateQApproach` 结束时让他**面向主角**（世界朝向 108.9°），而三角尺在 `(2.1, 0, 2.9)`（朝向 53.1°），所以需要转 **−55.8°**。这里踩过一个坑：我第一版拿他**创建时**的 128° 当基准，算出来 −74.9°，**差 19°**，视觉上就是"看着那东西旁边"。转角由两个物体坐标算，且把整条骨链（髋→脊椎→胸→颈→头）按 28/24/16/17/15 分摊——只转脖子要么够不着，要么像猫头鹰。

**原型之外没有改的：** N 在走廊入场、主角的头（属于玩家，任何节拍都不夺取控制权）。

**这一层完全没有跑过。** 没有 Unity，`NodeShown` 的触发时机、`ClipFinished` 交还 idle 的衔接、转角的观感全部只在纸面上推过。见第八节。

## 八、验证状态（诚实清单）

已运行并通过：

- `python3 tools/check_unity_project.py --check`：**265 个文件（186 个在 `Assets/`）通过**，含"前墙缺失"十一条规则与 N 的走位检查。
- `python3 tools/check_case_labels.py`：**PASS**，86 个 `case 类型.成员` 标签全部指向已声明类型。**这个检查是本轮补的，因为它逮到了一个真的编译错误**（见下）。
- `python3 tools/cardigan_v_proof.py`：从 `SkinnedFigureFactory.cs` 读常量出图 `docs/images/cardigan-v-proof.png`。**它抓出三个真实缺陷**（倾角反向、门襟交叉、衬衫盖不满），见第七·二节。
- `python3 -m pytest tests/ci -q`：**58 passed**（其中 `test_cardigan_opening.py` 3 项是新增的门襟不变式，`test_check_case_labels.py` 3 项是新增的类型存在性检查）。其中 `MissingFrontWallTests` 11 项（前墙存在、幕布只垂一半、幕布太窄、出口门挪走、集装箱不在门下方、集装箱在室内、街道只有一栋楼、晾衣绳低于盖顶、两扇窗都被遮、未知 `treatment`），`TeacherBlockingTests` 10 项（路径穿桌、标记点在讲台里/座位上/房间外、未知门、走太短/太久、只有一个点、没有 `teacher` 段、线段裁剪不是包围盒）。
- `python3 tools/skinned_figure_preview.py`：把 `HumanoidRig` / `HumanoidPose` / `HumanoidClips` / `SkinnedFigureFactory` 的数学**逐条移植到 Python** 后出图 `docs/images/skinned-figure-preview.png`（九宫格：绑定姿势、起身四个关键帧、走路四个相位、Q、比例对照）。这份图暴露并修掉了三个真实错误：髋骨被放到膝盖高度、趴桌时双腿甩到桌外、走路时脚离地 3 cm。
- 姿势的接地是**解出来的不是调出来的**：每个关键帧的根高度都由 FK 反解到"最低踝 = ankleHeight"，并写成 EditMode 测试（`EveryWakeKeyKeepsTheSolesOnTheFloor` / `EveryWalkKeyKeepsAtLeastOneSoleOnTheFloor`）。
- 本轮的排版校样 `docs/images/curtain-scene-proof.png`（脚本 `tools/curtain_scene_proof.py`，读同一份 JSON）：A 幕布垂着 / B 掀开后 / C 平面 / D 裸窗 / E 被遮的窗。**它第一次跑就抓出了真实缺陷：落差曾被算成 0.9 m。**修完是 5.7 m。
- 平面打样脚本自检：24 座 / 2 窗 / 2 门 / 4 灯，0 problem。
- N 的证明图 `docs/images/teacher-n-proof.png`（`tools/teacher_n_proof.py`）已重渲染多轮并逐格目视复核；它抓出的真实缺陷有三条：发壳纵向半径 0.44 头长时**盖不住颅顶**（顶 0.106 m < 颅顶 0.112 m，画出来是秃的，已改 0.47 并写进注释）、平面投影没有深度排序会把脸画在头发上（改为按材质定画序）、A 格里用横条表示讲台会被读成"第三条手臂"（改为手部圆点 + 高度标注）。

### 本轮必须点名的一件事：`QuizScene` 从来没被定义过

`PrototypeSceneBootstrap.cs` 里有 **14 处** `QuizScene.…`（`_activeScene` 字段、`TitleFor`、`ResolveScene`、`RunnerFor`、`BeginDialogue`、两个 `case` 分支、`q_who_look` 的过滤条件），而**全仓库没有任何地方声明 `enum QuizScene`**（`git grep` 在 HEAD 与全部 ref 上都查不到）。

也就是说：**在我动手之前，这个工程就编不过。** 之前每一轮"CI 全绿"都不代表能编译——`check_unity_project.py` 查的是 GUID/.meta/命名/JSON/布局，`pytest tests/ci` 查的是几何与走位，两者都**不对 C# 的类型存在性发表任何意见**。这个缺陷一路穿过所有检查。

本轮补齐了 `Assets/Scripts/Prototype/QuizScene.cs`（三个成员：`ClassroomOpening` / `TeacherFirstClass` / `TeacherRevisit`，与既有用法一一对应）与它的 `.meta`，并加了 `tools/check_case_labels.py`：所有 `case 类型.成员` 的限定名必须是 `Assets/Scripts/` 里声明过的类型。这个规则零误报（`case` 标签只能写枚举成员），且带负向自测（`tests/ci/test_check_case_labels.py` 用一个只含非法标签的临时目录验证它会 FAIL）。

**但这仍然只是一个静态推断**：三个成员是**按调用点反推**的，没有 Unity 能确认没有第四个成员被别处用到。

**没有**运行：Unity 导入与 C# 编译、EditMode/PlayMode 测试、Play Mode 观感、光照与后处理参数、中文字体解析。新增的 EditMode 断言（骨架完整性、权重归一、LBS 形变方向、片段校验、循环首尾一致、接地、`CurtainFallTests` 11 项，以及 N 的 `TheTeacherIsNotACloneOfTheClassmate` / `TheTeachersCardiganHangsBelowHerHipsAndStopsAboveHerKnee` / `TheTeachersPodiumLoopHasThreeBeatsAndAPause` / `TheTeachersHandsSitAtPodiumHeightNotAtHerSides`；全仓 115 处 `[Test]`/`[TestCase]`）在 Unity 里从未执行过；`skinned-figure-preview.png` 与 `curtain-scene-proof.png` 都只是同一套数据的**离线复算**，不是渲染。本沙箱没有 Unity 6000.3.29f1。

**本轮新增代码一次都没编译过。** 沙箱里没有 `dotnet`、`mcs`、Unity，所以下面这些只能靠人工核对与 CI 的静态检查（`check_unity_project.py` 查 GUID/命名/JSON/布局，不查 C# 语义）：

- `CurtainScene` 与 `PrototypeSceneBootstrap` 的接线（触发体位置、`Initialize` 参数、角色控制器的开关时机）从未运行。
- `HumanoidClips.FallFromTheCurtain(drop)` / `CrashLanding(drop)` 的落地键时刻按落差缩放，**没有在动画上看过**。
- `HumanoidAnimator.PlaceAt` 是新增 API，父空间换算与 `BasePosition` 的语义只在纸面上推过。
- N 的接线同样从未运行：`AnimateTeacherEntry()` 的三段路径插值、0.45 s 转身 Slerp、`CaptureBaseHeight()` 的时机、`Inspectable` 触发体与玩家胶囊的重合。
- **本轮新增的面部几何与演出层同样没编译过。** 具体是：`AddFaceMark` / `TryFaceSurface` / `HeadShells` 三个 helper 与 17 处调用点；`AddCap(..., rimFirst)` 与 `AddBoxFans()` 的绕序修正；`ClassmateTurnsToYou` / `ClassmateTurnsAway` / `ClassmateGlance` 三个姿势与三个一次性片段；`DialoguePresenter.NodeShown` 事件与 `AnnounceNode()`；`PrototypeSceneBootstrap` 的节拍表、`SetSquareYawFromQ()`、`HandleQBeatFinished`。全部只经过人工核对、离线几何复算（`tools/mesh_visibility_check.py`）与静态检查。五官贴面与绕序有**离线数值证据**（见第六节），演出层**没有任何证据**——它只能靠 Editor 里按 Play。
- 新增的 EditMode 断言 `EveryDrawnFaceMarkSitsInFrontOfTheSkinItIsDrawnOn` 与 `PrologueStagingTests`（4 项）也从未执行。前者最初的版本用 ±1.5 mm / ±4 mm 的**取样窗**去比对同一高度上的皮肤 z——那是拿皮肤网格线与贴片网格线两套不相干的采样对撞：主角只有 3 个采样点、Q 一个都没有、N 有 47 个，断言于是"谁排在列表最前谁就输"，与几何对不对无关。现在它按 `AddQuad` 的三角形签名把标记本身找出来（四边形、四角共面），再用覆盖该角的那块皮肤三角形插值出**正后方**的 z，逐角判定，不再取样。离线复算（`tools/mesh_visibility_check.py` + 一套镜像 `SkinnedMeshBuilder` 的临时脚本）给出四张脸 4 / 3 / 9 / 11 处标记、每个角都被覆盖、最紧的一处余量 +0.60 mm（N 的下眼皮）；它仍然是**离线复算过的结论**，不是 Editor 里跑过的结论。
- **`VisualCalibrationSceneBuilder` 没有加 N。** 标定场景里只有主角、Q 和趴桌姿态的主角；N 的造型只在游戏场景里出现。这是有意的（标定场景是为了对照"手工角色 vs 纸片学生"，加第三个人会糊掉这个对照），但如果要审她的造型，需要在 Editor 里手动 `SkinnedCharacterBuilder.Create(..., FigureRole.TeacherN, ...)` 或临时加一行。
- 第一次在 Editor 里按 Play 时最可能出问题的地方，按风险排序：① 幕布触发体的尺寸/位置与玩家胶囊不重合，交互拾取不到；② 坠落协程把角色控制器关掉后，落地时重新启用导致 `CharacterController` 弹开；③ 抬幕布是整体上移 `Curtain` 组，门缝黑片会跟着上去，视觉上像"门也升起来了"。这三处都需要在 Editor 里实际看一眼再定。

## 想象中的生物老师 B（本轮，2026-11-26）

`docs/images/biology-teacher-proof.png` 由 `tools/biology_teacher_proof.py` 生成，**离线绘制，不是 Unity 渲染**。形体参数按作者原文逐条落进 `HumanoidRig.TeacherB()`，一条未改：1.64 m、稍驼背、肩膀高、鹰钩鼻、眼小而集中、带帽檐眼镜、白发盘髻。

量出来的结果（面板 F 逐条打印，与 `SkinnedFigureFactory.cs` 的常量一一对应）：

| 作者说法 | 模型测得 |
|---|---|
| 个子小 | 冠顶 1.640 m，7.4 头身（N 1.65 / 主角 1.72） |
| 稍驼背 | Chest 在 Hips 之上 310 mm，而脊柱前倾 16 mm |
| 肩膀高、脖子前探，像站在电线上的鸟 | 头在肩之前 14 mm；肩宽 276 mm（N 320 / 主角 406） |
| 鹰钩鼻 | 鼻尖之下再垂 11.5 mm，前伸 20 mm |
| 眼小而集中 | 两眼相距 46 mm，单眼宽 24 mm |
| 带帽檐眼镜 | 镜圈 46 mm，帽檐遮光板悬在镜面前 12 mm、前倾 24° |
| 白发盘髻 | 发髻与发针在**颅后**，正面看不见——所以面板 C 不画，只在 F 里说明 |

想象里她可以扭曲：`CreateImaginedTeacherB()` 给她 `localScale (0.94, 1.04, 1.02)`、yaw 偏离主角 18°，并另建一份 0.90×0.97 的**重影**（偏移 −0.48 / −0.30 m、yaw −7°），**不给 animator**。面板 D 画的就是这两层。

### 这一轮证明图抓出的两个真实缺陷

1. **脖子从来没被画过。** `tools/teacher_n_proof.py` 的共用部件表里没有脖子，`SkinnedFigureFactory.BuildHeadSkin` 却是有的。结果此前所有离线图（主角、Q、N）都把头颅画成悬在衣领之上，中间一道空隙。这一轮补上了 `Chest → Neck → Head` 的锥形管。
2. **面板 C 的镜框、镜桥、眉宽三处数值与 C# 不符**：帧位置用了 `+π/8` 偏移（C# 用 `seg * π/4` 无偏移）、镜桥宽度按 `0.03·hr` 画（C# 是 `eyeX − 0.28·hr = 0.02·hr`）、眉半宽 `0.16` 画成 `0.17`。已逐项对齐。教训与上一轮相同：**校验器的数值必须从被检查的代码里读**，手抄一遍就等于在验证自己。

### 仍未验证的部分

沙箱里没有 Unity、没有 dotnet：**本轮全部 C# 未编译、未运行**。想象场景的接线（`SetImaginedTeacherVisible`、序章结束自动进想象、结束发点）、`InsightLedger` 的存档往返、`insight:` 效果在 `DialogueRunner` 里的分支，都只经过人工核对与静态检查。面板 D 里的 4% 纵向拉伸在真机上读起来是"不安"还是"失误"，只能在 Editor 里按 Play 才知道。

## 校园外壳：教学楼、北门、两段连廊（本轮，2026-11-26）

按作者给的区划草图扩建。**只做外壳与屋顶**：没有室内、没有楼梯、没有门厅的实现、没有碰撞与导航，没有任何可以走进去的地方。数据在 `Assets/Resources/World/campus_shell.json`，两张图由 `tools/campus_shell_proof.py` 生成，**离线绘制，不是 Unity 渲染**。

### 尺寸怎么来的

一切都在教室自己的坐标系里：+x 向东，+z 向北，教室地面 y = 0，街道在 −4.2 m。教室是 12.4 × 16.0，直接就是 `classroom_layout.json` 的 `room`，没有改。楼层高 4.15 m（顶棚仍是 3.5 m，结构厚度另算），共三层，教室在中层。教学楼是两条臂合成的 L：北翼沿 z = 11.5–21.0 向东伸 20.6 m，南翼沿 x = −6.2–3.4 向南伸 21 m，教室嵌在南翼的东端。

### 五处故意做错的地方

1. **楼板悬空** —— 一块 32 × 22 m 的楼板停在 9.4 m，和楼下同一层高、同一厚度、同一柱网，下面什么都没有。
2. **翼片比墙长** —— 南立面 34 片、北立面 26 片，都伸出墙体两端；北面是奇数，最后只剩半跨。
3. **连廊通向无物** —— 东侧连廊从南翼出去，停在离地 4.2 m 的中庭上空，另一头没有楼。
4. **没有地面的网格** —— 整片场地只是一层线，没有面，线跑过建筑脚下再跑出去。
5. **窗户对不上层** —— 两翼窗带用了不同间距，转角处永远对不齐。

这五条在 JSON 的 `impossibilities` 里逐条写了理由，`tests/ci/test_campus_shell.py` 里每条都有断言守着——有人把它们"修好"了，CI 会直接失败。

### 这一轮证明图抓出的三个缺陷

1. **近平面裁剪写在了屏幕空间**：先把点投影再裁剪，会让一端在相机背后的线段投出一条贯穿整张图的直线。第一版的网格把画面彻底毁掉了。必须先在相机空间裁剪，再除深度。
2. **画面取景被地面网格主导**：网格一直跑到地平线，让它决定裁剪框，建筑就缩成一个点。取景只看实体。
3. **视点不是构图问题**：一开始凭感觉写的五个视点，数值一算 FOV 全在 105°–176°。改成先用脚本反解"框住这栋楼需要多大 FOV"，再写回 JSON，现在全部落在 32°–62°。

### 还没验证的部分

沙箱里没有 Unity、没有 dotnet：**本轮没有写任何 C#**，所以没有可编译的东西，也没有可运行的东西。这不是完成品，是没有落成几何的体块研究。要变成几何，下一步才是 `CampusShellBuilder.cs` 去读这份 JSON——而且那时第一个要解决的问题是**三层楼的外壳怎么和现有教室的墙接上**，因为教室的南墙是那块不存在的墙（幕布），外壳不能把它补上。

## 校园外壳落地成几何（同一轮的后半）

`campus_shell.json` 现在不只是给证明图看的数据了：`CampusShellBuilder.cs` 读它，在运行时把外壳建出来。`PrototypeSceneBootstrap` 在教室建好之后调用一次；**外壳缺失不致命**，只在 Console 里 warn，教室照常起来——一个因为场景文件缺失就拒绝启动的原型，比一个天上有个洞的原型更糟。

### 两条不许破的规矩

1. **一根碰撞体都没有。** 外壳是看的东西，不是走的东西。碰撞会变成"谁都没决定要建的墙"横在中庭里，而教室自己的碰撞由 `ClassroomBuilder` 负责。`tests/ci/test_campus_shell.py` 里有一条断言盯着 `AddComponent<BoxCollider>` 之类的东西不许出现。
2. **教室那一列永远是空的。** 教室在中层，所以它**上下一层的同一位置**都不建——这是 JSON 里 `voids` 声明的，不是靠"取中间楼层"猜的。一开始漏了这条，外壳会直接穿进教室的地板和天花板。

### 构建器不重复写数字

所有尺寸、层高、翼片数、板厚都从 JSON 读。测试会检查构建器里不许出现 `12.4f`、`9.4f` 这类应当只存在于数据里的常量——同一个数字出现在两处，早晚会分叉。

### 离线图也改了

加入 `voids` 之后，证明图的中庭视角里，教室那一列明显凹进去了，从窗户看出去能看到建筑本身。这不是修图，是几何变了之后的真实投影。总平面图里那一列现在标着"上下两层留空"。

## 校园外壳第二轮：把「校园」修成能站的校园

上一轮把外壳建出来了，但建出来之后有四处是**错的**，不是风格问题。这一轮先修，再谈环境。

### 四处真错，都是离线的证明图先看出来的

1. **整个 L 形悬在街面上方 4.2 m。** 旧公式 `FloorBase(f) = f * floorHeight` 把 0 层放在教室地面（y = 0），可街道在 −4.2。于是 0 层不是地面层，是悬空层，整套建筑没有一层站在地上。现在基准面是街道：`FloorBase(f) = streetY + f * floorHeight`，且 `floorHeight` 由 4.15 改为 **4.2**，这样 1 层正好落在教室地面 y = 0（有一致性测试盯着这条）。
2. **教室那一层被整层删掉了。** 旧代码判断「这一层和教室重叠」就 `continue`，南翼第 1 层因此整层消失——证明图里那个大洞就是它。现在 `voids` 改成**矩形切口**：`CampusShellMassing.Carve()` 用块的边和空洞的边切网格，去掉落在空洞里的格子，再合并相邻格子。教室所在层现在是「楼梯东边还有 2.8 m 楼板」的一层，教室被砌进去，而不是被抠掉。
3. **屋顶类型是死数据。** JSON 里写着 `canopy` / `open` / `flat`，构建器却一律给「板 + 过高的女儿墙」。现在 `roofs` 表把三种做法写进数据（板厚 0.28 / 挑檐 1.2 与压顶 0.45 / 栏板 0.35），构建器只读不算。北门因此有了真正挑出墙外的雨篷，两段连廊有了「只有栏板没有顶」的桥面。
4. **北门的两根墩子浮在 1.2 m 高处。** 墩高按「从 0 起算」写成常量，可从街道算才 4.2 m。现在墩子从 `streetY` 长到 1 层，并且高度、宽度比例、门楣厚度都进了 `porch`。

### 教室的窗户现在看得见东西

上一轮留下的设计冲突（"教室西窗对着外壳内表面"）这一轮改掉了，但不是在外壳上开洞，而是**把教室放进楼里**：

- 南翼从 `-6.2..3.4` 加宽到 `-6.2..9.0`，教室占据了它西侧的全部进深，**教室西墙就是这栋楼的西立面**。窗户朝西，外面是学院中庭，不是混凝土。
- 北翼 `9.0..24.0`，在教室的东北角接上，L 形转角在 `x = 9.0`。
- 两段连廊都接到东西：北连廊 `-13.0..9.0`（从器材室屋顶到北翼西立面），东连廊 `9.0..14.24`（离开南翼，停在中庭上空——这是那条"连廊通向无物"）。

因此 `campus_shell.json` 里有 `windowFace` 字段：南翼 `west`、北翼 `south`，其余块没有窗带。窗带按切好的每一片楼板各自铺，**被切回来的那片不长窗**，否则教室那一层会在屋里长出玻璃。

### 玻璃幕墙放在教室看得到的那一侧

悬空楼板从「中庭北侧 32 × 22 m」挪到**教室窗户正对面的西侧**（`x −24..−8, z 2..12`，`y 10.6`），红色地垫与地上的八件东西也一起挪到那一块中庭里。理由很简单：这三样是外壳里唯一的饱和色和唯一的"人待过"的痕迹，它们得在主角睁眼能看见的那扇窗外面，而不是在建筑背面。

`tests/ci/test_campus_shell.py` 里加了一条：地垫必须在教室西墙以西。

### 这一轮真正的新东西

| 项 | 位置 | 说明 |
|---|---|---|
| 通用切割 | `Assets/Scripts/World/CampusShellMassing.cs`（新） | 纯几何，无 Unity 对象：`BlockPieces` / `Carve` / `RoofPieces` / `WindowPieces`，C# 与离线脚本**各写一遍同一算法**，测试对比两者答案 |
| 外壳材质所有权 | `CampusShellBuilder.ShellMaterials`（新） | 复制出来的材质不再泄漏：`Build(..., out materials)`，`PrototypeSceneBootstrap.OnDestroy` 里 `Dispose()` |
| 屋顶表 | `campus_shell.json` → `roofs` | `flat` / `canopy` / `open`，各带厚度与挑檐 |
| 门廊 | `campus_shell.json` → `porch` | 门楣 0.6、墩宽比例 0.18、最小净距 0.4 |
| 窗带 | `campus_shell.json` → `windows` + 块的 `windowFace` | sill 1.15 / 高 1.75 / 边距 0.6 / 玻璃占 0.62 / 凹进 0.04 / 玻璃厚 0.10 |
| 空格 | `campus_shell.json` → `voids` | `classroom_opening`（教室那一层）、`fall_slot`（门前 0..1 层，一直通到街面） |

`fall_slot` 是这一轮唯一新增的**环境规则**：南翼 0 层和 1 层在教室门前那一块（`z −9.5..−4.24`）不建，因为那里已经是 `DuskCityBuilder` 的街道与蓝集装箱。填上会得到一个"跳进墙里"的坠落。

### 仍然没验证

**仍然没有 Unity，`CampusShellMassing.cs` 与改过的 `CampusShellBuilder.cs` 从未编译、从未运行。** 已做的只有：括号/引号平衡、API 名称对着仓库里既有代码核过、数据和离线几何一致（`python3 tools/campus_shell_proof.py` 出图成功）、112 项 CI 全绿。第一次在 Editor 里按 Play 时最可能出问题的三处，按风险排序：

1. `Carve()` 的 `Rectangle` 合并与浮点比较——离线镜像用的是同一套容差（1e-4），但 C# 侧没跑过。
2. `new Material(material)` 复制 + `_BaseColor`：若 URP/Lit 属性名不符，外壳会全灰（不会污染教室材质，因为复制的是副本）。
3. 网格线仍是几十根 0.06 m 的细 Cube，加上 60 片翼片，Draw call 数量偏多。

## 九、纸面贴图与肖像机位（精细度计划 Stage 1–2，2026-11-29）

业主把画面精细度这一轮定成"垂直切片 + 本仓库离线自绘 + 接受肖像机位"。文档在 `docs/VISUAL_FIDELITY_PLAN.md`，这里只记教室里真的变了什么。

### 贴图：四张纸面，不是四层脏旧

`tools/texture_forge.py` 从 `ClassroomArtPalette` 的十六进制值出发，用整数/有理数运算画 PNG（没有 PRNG、没有超越函数、没有外部素材），产物落在 `Assets/Resources/Art/`：

| 贴图 | 贴在哪个 `SurfaceRole` | 画的是什么 |
|---|---|---|
| `grid_paper.png` | `Paper` | 方格纸：16 格一张，每两格一道重线 |
| `hatch_ramp.png` | `Wainscot`、`Curtain` | 排线明暗阶：顶部白纸，底部交叉排线，八档硬阶 |
| `slate_board.png` | `Blackboard` | 板面整体压暗，橡皮扫过的三道留在原色；顶部一道框影 |
| `cut_paper.png` | （Stage 4 的拼贴平面用） | 硬边剪下来的纸，剪切边在 alpha 里，里面一条 1 px 墨线 |

三条约束是被 CI 检查的性质，不是口味说明：

1. **贴图只能乘、不能染色**。材质上的 `_BaseColor` 仍是色板色，贴图是 0–1 的明暗图，通道均值被卡在 `[mean_min, mean_max]` 里；合成结果相对色板的 ΔE ≤ 8、彩度偏移 ≤ 3。所以"这面墙是什么颜色"仍然只有 `ClassroomArtPalette.cs` 一处答案，EditMode 的色板门继续量到玩家真的看到的颜色。
2. **硬边**。一张纸的色层数被限制在少数几个平色级（`levels ≤ 24`，前 8 级覆盖 ≥ 85% 像素）。喷枪式渐变、磨旧与"程序噪声脏迹"会被这条直接判失败——`docs/VISUAL_CALIBRATION.md` 的纸面化规则明写「拼贴式、硬边色块」，而 `ART_DIRECTION_EXPERIMENT.md` 的 guardrail 反对把磨损当质量代理。
3. **一贴一面，不平铺**。Unity 基元的每面 UV 是 0–1，而平铺倍数 `ST` 是**材质**属性；同一张 `Paper` 材质要贴 0.28 m 的本子和 0.30 m 的纸，一平铺就有的过大有的过小。所以每张图正好铺满一面，尺度跟着物件呼吸。代价写在这儿：将来给墙或地面贴图时必须改成按米平铺 + 逐尺寸材质（或世界投影 UV），那时这条决定要重开。

重画对照图（左列一张贴图，右列它 2×2 铺开的样子，都乘上各自色板的颜色）：

```bash
python3 tools/texture_forge.py --paint     # 重写 Assets/Resources/Art/*.png
python3 tools/texture_forge.py --audit     # CI 的门
python3 tools/texture_forge.py --preview docs/images/paper-world-sheets.png
```

### 镜头：对白期切肖像，其余照旧

`classroom_layout.json` 多了一个 `dialogueShot` 块：`fov / headMetres / headPixels / frameHeight / lateral / raise`。**机位距离不是填出来的**——先定"头在 1080 高的画面里要占 340 px"，再由 `DialogueShot.FrameMetres`（画面竖直通到 0.794 m）与 `fov 34°` 反算出 1.30 m。这条链由 `tools/portrait_framing_check.py` 量：它用 `HumanoidProportions.Classmate()` 的 `headLength` 加 `SkinnedFigureFactory.HeadShells` 的同一套椭球公式算出"骨架真的建出来的头"有多大，再验它落在屏幕上是不是还有 300 px、1 px 是不是还 ≤ 1 mm、机位加侧移是不是还在房间里。

`Assets/Scripts/Core/DialogueShotCamera.cs` 只做两次写：面板打开时把相机摆到肖像位、把 `fov` 换掉，并**关掉 `FollowCamera`**；面板关闭时原样交还。没有补间，因为 `PauseWorldForDialogue` 把 `Time.timeScale` 设成 0，`FollowCamera.LateUpdate` 的阻尼会停但 `LookAt` 不会停——只把它的优先级压低而不禁用，下一帧构图就被拽回去了。肖像只拍 Q：纸面化规则写着「主角不做正脸特写」，所以机位由"看谁的头"定义，而不是由"谁在说话"定义。

### 仍然没验证

- **Unity 一次都没跑过**（沙箱里没有 Editor / dotnet / mono）。`TryBindSheet` 的 URP `_BaseMap` 绑定、`Standard` 回退的 `_MainTex` 路径、`DialogueShotCamera` 的实际构图、`Assets/Resources/Art/*.png.meta`（手写的稀疏 TextureImporter 元数据，Editor 可能会按默认值重写它们——重写后要核对 GUID 没变）全部只经过人工读码。
- 贴图在 3D 光线下的观感未审：`--preview` 那张对照图是**平面合成**，不是渲染图；它只回答"色层对不对、尺度对不对"，不回答"在墙上好不好看"。
- 法线/凹凸贴图刻意没做：仓库没有可核验的 importer 语义，UE 里 `_BumpMap` 需要贴图被标成 normal map 才能正确解码，这一步无法离线证明，等业主在 Editor 里确认过导入设置再说。
- 每张图 512²、2–4 KB（纯色层压得动）；mipmap 由 importer 默认给（`enableMipMap: 1`），各向异性没在代码里改（那是导入设置，运行期改会脏到共享资产），要调就在 Editor 里改 `.meta`。

## 十、探索期的四支固定镜头（精细度计划 Stage 1 的剩下那一半，2026-12-03）

Stage 1 的前一半把相机推到人脸前 1.30 m；这一半把它推到**房间**前。跟随机位在黑板墙那条视线上是 **19.48 m**，18 mm 的粉笔线在那儿是 1 px——贴图与标记上一轮已经画了，缺的从来是能把它们看清的距离。所以 `classroom_layout.json` 末尾多了一个 `shots` 数组：每支镜头写 `id / subject / fov / camera{x,y,z} / volume{minX,maxX,minZ,maxZ} / note`，`volume` 是"玩家踩到这块地板上，房间就归这个机位看"的地面矩形。

| Shot | Camera (x, y, z) | Subject distance | FOV | mm per px | Minimum subject detail | Same detail on follow camera |
|---|---:|---:|---:|---:|---:|---:|
| board_and_podium | (0.00, 1.62, 8.20) | 3.30 m | 54 deg | 3.12 mm | 18 mm chalk frame: **5.8 px** | 1.1 px (x5.22) |
| podium_register | (1.45, 1.42, 10.35) | 1.57 m | 40 deg | 1.06 mm | 26 mm registration marks: **24.6 px** | 1.8 px (x13.76) |
| window_bay | (-2.60, 1.50, 1.20) | 3.97 m | 45 deg | 3.05 mm | 50 mm dado rail: **16.4 px** | 5.3 px (x3.11) |
| curtain_drop | (0.00, 2.35, -1.90) | 2.68 m | 46 deg | 0.64 mm | 10 mm fold cord: **15.7 px** | 11.7 px (x1.34) |

<sup>※</sup> 这一行后来被改过：`fov` 从 45° 提到 54°，因为 45° 时那圈 18 mm 粉笔框的左右两条**落在画面外**，而 `legibility` 台账豁免它们的理由正是"这支镜头框住了它们"。见第十一节。
The multi-resolution CI gate uses each shot's actual minimum visible feature, stored in CameraShot.markMillimetres, rather than pretending all four subjects contain the same 10 mm mark. It checks 1920x1080, 1600x900 and 1280x720, and requires at least 3 px at every target height. The blackboard budget is grounded in its 18 mm chalk frame; the podium in its 26 mm registration marks; the west window in the 50 mm dado rail; and the curtain in its 50 mm alternating folds.

四支镜头各自拍的东西：黑板墙（含擦痕与粉笔槽）、讲台桌面（点名册是这支存在的理由）、西面那扇挂帘的窗与墙裙的斜线带、以及那面没有墙的前墙（幕布绳结）。四块触发地面分别是 6.0 / 3.0 / 2.88 / 3.6 m²，都落在课桌列之间的过道上（最紧的一块离椅子后沿 5 cm），一块都不与另一块重叠。

三条规矩让它不至于退化成装饰：

1. **机位不写上对象的坐标。** `subject` 只能是 `blackboard / podium / wakeDesk / curtain / window:<id>`，锚点由 `ClassroomLayout.TryGetSubjectAnchor` 从**同一份 JSON** 里读回来（窗户走 `ClassroomBuilder.WallPlane`——所以瞄的是窗真被建出来的那面墙，比房间内表面还外半个墙厚，2026-12-03 之前 `main` 上的 `entryPath` 教过我们：同一件事写两遍，第一次重测就废）。黑板挪 20 cm，拍它的镜头自己跟过去。
2. **`note` 必填且不少于 40 字符**，门的原话是"没人能为一支镜头说出理由，下一个觉得它别扭的人就会删掉它"。
3. **不赚像素的镜头不许存在。** `tools/fixed_shot_check.py` 把每支镜头在它拍的平面上量到的像素，与跟随机位在**同一处**量到的像素对比；等于或少于就 FAIL。"重新构图"是摄影主张，离线证不了；"更近"是算术。

剩下的都是摆放算术（同一支门里）：机位要在房间内并留 0.40 m 墙距、要在 0.90–2.90 m 这个手持高度带里、不能站进任何课桌/椅子/讲台的 footprint（留 0.15 m）、与其他机位至少隔 0.30 m；地面矩形要 1–14 m²、不出墙、不与家具或其他镜头抢同一块，也**不得盖住主角那张桌**（否则开场动画的第一帧就被没人选的机位接管）；机位若落在自己的触发区里，就必须抬到 1.90 m 以上，不然它就是插在玩家的胶囊里——`curtain_drop` 是四条里唯一这样处理的，抬高写进它的 `note`。`python3 tools/fixed_shot_check.py --map` 会把平面图直接打在终端上（`#` 课桌椅、`W` 主角桌、`P` 讲台、小写字母是镜头的地面、大写是机位）。

运行时是 `Assets/Scripts/Core/FixedShotDirector.cs`，与 `DialogueShotCamera` 同一套交接：切进来时存下 `fov`、摆好位置与朝向、**关掉 `FollowCamera`**，切出去时原样还回去。四个决定值得记下：

- **不做补间**，硬切（`docs/VISUAL_CALIBRATION.md` 纸面化规则：硬切）。同一支相机被两个组件同时写是这层最容易出的 bug，"只写两次"是这两个组件共同的自保方式。
- **谁存的 `fov` 谁来还。** `PauseWorldForDialogue` 里先 `_fixedShots.End()` 再 `_shotCamera.Begin(...)`；顺序反过来，肖像打开的是 34°，而固定镜头交还时会把 45° 盖回去——脸上那片"糊"就是这么来的。
- **切镜用位置包含轮询，不用 `OnTriggerEnter`。** `PlayerInteractor` 早就是轮询 `Physics.OverlapSphere` 的路子，而 trigger 回调要不要配 Rigidbody 这件事在沙箱里没法验，就不把镜头押在它上面。退出留 0.35 m 余量，否则贴着边界走一步就是一帧一切。
- **`AllowCuts` 由世界的所有者开关**：开场序列、属性面板、对白面板、幕布坠落期间一律为假（坠落那段特别要紧——是动画在搬玩家的身体，机位不该跟着那趟漂移）。

### 这一轮仍然没验证

- **Unity 照旧一次都没跑过**（沙箱没有 Editor / dotnet / mono）。`FixedShotDirector` 的编译、`ClassroomLayout.CameraShot`/`ShotRect` 被 `JsonUtility` 读成什么、切换时机位是否真的没和 `FollowCamera` 抢帧，只有 PR 上的 EditMode 作业（`Assets/Tests/EditMode/ExplorationShotTests.cs` 八条）能验——那条作业在上一轮排队 24 小时后超时，仍然没跑过。
- 四支镜头的**角度本身没有被任何人看过**：门只保证它们比跟随机位近、拍得到东西。构图、俯仰是不是别扭、切进去会不会挡住交互提示，全部要业主在 Editor 里走一遍才知道。
- 镜头切换与 `docs/VISUAL_TECHNICAL_DIRECTION.md` 2.5 那条红线（"固定镜头不得牺牲导航可读性"）的关系未审：四块地面都没有压在门或落点上，但"玩家会不会觉得自己被相机困住"不是能算的东西。


## 十一、这一轮：走法即表演，具体物即密度（2026-12-03）

业主的要求是「人物模型应该是3D的，绑定骨骼，要有各有特色的行走动画，比如说主角的行走特征，应该是手臂的摆动幅度很小，就是走路显得很拘束」，加上「教室整体环境的美术风格」。两半都在这一节，因为它们受同一条约束支配：**在 9 m 处还能被看见的东西才算存在**。跟随机位下整只人头 36 px、整个人 166 px——脸上的标记早就过了这一关，走法没有：主角上一轮的"行走动画"是 `StandingIdle`，身体在动而人站着。

### 走法：数据，不是四张手调姿势

`Assets/Scripts/Character/HumanoidGait.cs` 是一个人的走法档案：14 个振幅 + 一条必填 `note`，而**步幅距离、地面速度、骨盆下沉量都是派生的**（`StepMetres` / `GroundSpeed` / `DipMetres`），因为可派生的数一旦被人手填第二遍，它就是等着被抓的谎。`HumanoidPoses.WalkContact / WalkPass` 从档案生成四键周期，`HumanoidClips.Walk(gait, proportions)` 把它接到那个人真实的腿长上。骨骼（19 根）与蒙皮一点没动——那半句要求本来就已成立，这一轮不许退步。

| 走法 | `cycle` | 腿长 | 步幅 | 地面速度（反算／自称／打滑） | 支撑脚离地 | 手峰谷行程 | 手臂摆幅 |
|---|---|---|---|---|---|---|---|
| `protagonist` | 0.865 s | 0.800 m | 0.519 m | 1.200 / 1.20 / 0 mm/s | −0.0 mm | 92 mm（≈12 px） | **5°** |
| `classmate_q` | 1.100 s | 0.735 m | 0.549 m | 0.999 / 1.00 / 1 mm/s | +0.0 mm | 265 mm（≈34 px） | 16° |
| `teacher_n` | 0.800 s | 0.758 m | 0.529 m | 1.323 / 1.32 / 3 mm/s | +0.0 mm | 208 mm（≈27 px） | 12° |

主角的"拘束"是**上面紧、下面正常**：步幅 24° 与全班一样（人穿过教室就是 normally 走路），但手峰谷只有 12 px——比 Q 少 22 px；膝弯 24°、脚尖只抬 5°（拖着走），肩胛不上抬（这骨骼没这根），改由 `armForwardHoldDegrees = 12` 把两手**扣在身前**：`armSwing 5 / hold 12` 时右臂的摆动区间是身前 7°–17°，**整周期没有一秒落在身体后方**，这就是那句「手臂摆动幅度很小」在几何上的意思。`asymmetry = 0.45` 让左臂只摆 2.75°——那是挂书包的肩。N 的不对称（0.55）更大，但理由是相反的：她一只手夹着点名册。Q 什么都不藏，所以 1.10 s 的长周期里只有头和骨盆是平的。

符号写死在姿势里、不放进数据：这副骨骼上"前"在大腿与上臂是**负** pitch、在脊柱是**正** pitch（骨头一根向下、一根向上），所以档案只给大小。这一条被机检了两次：把 `armForwardHoldDegrees` 从"减"改成"加"——数值表一个都不变、走法却从拘束变成挺胸——`tools/gait_check.py` 直接失败。

运行时：`PlayerMovement` 的 3 m/s 撤掉，改由 bootstrap 从主角档案拿 `speedMetresPerSecond`；`GaitPlayer` 读 `PlayerMovement.GroundSpeed`（实测的地面速度），把 `HumanoidAnimator.TimeScale` 设成 `实测 / 档案速度`，所以走到讲台前放慢、跑回座位都快，脚都落在身体真正经过的地面上。`TimeScale` 只缩放 clip 时间，**不缩放 blend**（否则越快姿势越闪）。谁禁用了 `PlayerMovement`（开场、对白、坠落），`GaitPlayer` 就退手且不播 idle——与 `FixedShotDirector` 交还相机的规矩同一套。

### 环境：12 处噪声带，现在是要还的账

`tools/detail_legibility_check.py` 原先只把 1–3 px 的标记**列出来**。列出来没有用（上一轮列了 12 处，一处没改）。现在它是门：薄必须登记，登记必须兑现——

- `classroom_layout.json` 新增 `legibility.exemptions`（Unity 不读这块，JsonUtility 忽略未知键；它是作者与工具之间的账）。每条写 `name / sizeMillimetres / shot / why`，工具逐条复查：**标记要真在那支镜头的画面里**、在那支镜头下真要 ≥ 3 px、声明毫米数要与 `Box(...)` 里的数一致、`why` ≥ 40 字符；已经加厚到 ≥3 px 的还不删条目也判失败。
- 于是这一轮把**没有镜头可依托**的标记直接加厚：天花板灯绳 12→26 mm、东墙那三行字 8→26 mm、时钟指针 18→26 mm、门上的观察窗光片 10→30 mm（跟随机位是它们唯一的镜头，1 px = 7.8 mm）。
- **有镜头的保持薄，并写进台账**：黑板那圈 18 mm 粉笔框、整支与断成半截的粉笔（22/20 mm）、点名册的丝带（16 mm）。它们分别在看板镜头下 4.5–5.9 px、在讲台镜头下 19 px——把粉笔加粗到 24 mm 只是把"一道粉笔线"画成"一条边框"，那才是错的修法。
- 台账顺带查出一件**上一轮就错着的事**：`board_and_podium` 在 `fov 45` 时**根本没框住黑板的左右两条粉笔线**（3.2 m 处半宽只有 2.33 m，而那两条在 ±2.78 m）。它 `note` 里写着"拍黑板、拍它的粉笔线"，实际把框裁掉了。视场改到 54°：整块 5.6 m 宽黑板进画，10 mm 标记仍有 3.2 px（对跟随机位 ×6.68，`fixed_shot_check` 的门槛照样过），四条豁免从"装饰"变成"可核"。
- 另一处是**覆盖率**：工具的"这组 transform 没被挪动过"名单是手写的，漏了讲台的 `group`，于是讲台上的每一处标记都是从**房间最远的角**量出来的假数；改成从源码按方法作用域算出来之后，被量的框从 68 涨到 91，点名册丝带的镜头尺寸从"4.7 px 的下界"变成"19.4 px 的测量"。台账的 `why` 里把这个数为什么变了写了一句——**悄悄变好的断言，下次没人敢信**。

增件按 `docs/ART_DIRECTION_EXPERIMENT.md` 那份"具体物件"清单排，不按口味排：天花板的**投影机**（机身/吊架/90 mm 镜头盘/灯）与它在黑板空白右半投下的**硬边光斑**（这渲染器里 glow 是不透明的，所以光斑必须躲开圆、箭头、 tally，否则它把自己要照的东西擦了）；**幕布收在梁上**（外壳+压条+拉绳——幕布放下来就盖住黑板，而这间教室要读的就是黑板）；讲桌的**抽屉面与拉手、班牌、点名册书页与丝带、三本错开 6 mm 的作业本**；粉笔槽里的**板擦（带毛面）与粉笔盒**；24 把椅子的实心靠背改成**两根横档**（一排椅子读成一排，而不是读成一堵木墙），每张课桌补上脚踏高度那根**连腿横撑**。

### 仍然没验证

- **Unity 依然一次都没跑过**（沙箱没有 Editor / dotnet / mono）。`HumanoidGait.cs`、`GaitPlayer.cs`、`ClassroomBuilder` 的新增段落是否编译，只有 PR 上的作业能验；`Assets/Tests/EditMode/GaitProfileTests.cs`（10 条）与 `ClassroomInstitutionalObjectsTests.cs`（5 条）写好了，`EditMode` 作业从 #28 起就没人认领，照旧是排队超时的状态。
- **没有任何一条门能说"这看起来像拘束"**。门量的是算术：步幅×步频与自称速度差多少毫米、支撑脚离地几毫米、两个人的手在像素上差多少。走法读不读得出性格，必须业主在 Play Mode 里三个距离各看一遍（对白 2.2 m、房间 4.5 m、走位 8 m），另外还得看 `GaitPlayer` 在原地半速走时脚有没有滑。
- 性能照旧没有结论：椅子从一块变四块、桌子加两根横撑，物件数上升了约 150 个 Cube；场景本来极小，但**我没测过帧时间**，不声称"没有代价"。
- 光影是"一块白的四边形"，不是渐晕。加了真实投影机的光斑会不会显成一张贴纸，是审美判断，本轮不替业主判。

## 十二、这一轮：图集 UV，与角色这半边的预算表（2026-11-29）

业主的原话是「先解决 Stage 3 的**图集 UV** 仍未动（四张贴图在角色身上还是每部件 0–1 平铺）」。那半句"仍未动"是精确的：`tools/texture_forge.py` 上一轮已经把四张角色用纸上到 `Assets/Resources/Art`，`WorldSurfaceLibrary` 也认得它们，但 `SkinnedMeshBuilder` 给每个部件的都是整张 0–1——袖子穿的是脸的排线，裤子穿的是同一张。"布有织纹、脸有交叉线"在任何一张角色身上都还不成立。

### 一张表，三处读

`Assets/Scripts/Character/CharacterUvAtlas.cs` 是部件→子矩形的唯一一张表：19 行，每行写在一个 `8 x 8` 的格子上（512² 的纸，一格 64 texel），四周留 `BleedTexels = 2` 的出血圈，几何采样的是 `SampleRect`（每条边内缩那 2 texel）。三个决定是有理由的：

- **格子，不是小数。** 不重叠、不出界、最小尺寸、"每个格子都有人认领"这三件事在 0.175 这种数上是浮点比较,在整数格子上是算术。`--audit` 现在就是照格子查的。
- **区域名是 C# 常量**（`CharacterUvRegions.Head`…）。它挡掉的不是拼错，拼错编译不过；它挡的是**少写一行**：`BeginUvRegion` 之前就有顶点写进 mesh，那批顶点会拿到上一块布的矩形——渲染正常、尺寸正常、穿的是别人的衣料，而仓库里每一条几何门都照过。所以 `SkinnedMeshBuilder.Build()` 现在只要看见没认领的顶点就拒绝出 mesh，`BeginUvRegion` 只要看见不认识的名字、或这块布不属于当前 `BeginSurface`，也直接抛。
- **出血圈必须是纸。** 采样缩进 2 texel，`--audit` 就把那一圈当作必须为纸的区域来查：邻居的墨一旦画进出血圈，mip 一层就会被拖到隔壁的 garment 上,而这张图在 Unity 里"看着没问题"。

`SkinnedFigureFactory` 里现在有 35 处 `builder.BeginUvRegion(...)`：整个 `Build*` 方法一处（腿→Boots、骨盆→UnderBody、手臂→Hands、头→Head、外套→CoatTorso/Sleeves/Trousers/Skirt/Cuffs/Lapels/Bag…），方法内部再按部件切（头发分 HairMass / HairStrands / Bun / HairTie，衬衫细节分 CollarTabs / ShirtFront / Buttons）。唯一没有区域的是 `AddFaceMark`——它画在已经认领过 `FaceMarks` 的脸上，`--audit` 判它的方式是"每个调用者都得先认领"，不是"它自己得认领"。

`CharacterUvBand`（Head / Chest / Arms / Hips / Legs）是这张表的第三个字段，也只被离线读：一处 UV 之外的事没人能在 Unity 外面问"这块布在身上哪儿",而预算表要回答"哪些机位看得见它"就必须知道。它是**声明**，但被验着：工厂自己写下的 `HumanoidBones.X` 权重（12/19 块能读到）必须落在声明的 band 里,否则预算门失败——一块挪到大腿却仍写着 Head 的布,正是这块字段唯一会撒谎的方式。

### 角色穿自己的四张纸

`char_skin / char_hair / char_coat / char_marks`（512²，2.5–4.8 KB）。不是复用房间那四张：房间的 `--audit` 要求**一张纸一个图案**（房间表面就该到处一样），而角色纸正确的时候恰恰是**它的每个块彼此不同**——同一份档案没法同时是两种合同。`WorldSurfaceLibrary.CreateCharacterSkin` 先建五个 surface 的材质,再对 Skin/Hair/Coat/Shirt 调 `BindCharacterSheet`；缺纸只**警告一次**（一次编译几百个材质，刷屏会把真正的问题埋掉），accent 材质继续走平色；绑图那段与房间的 `TryBindSheet` 共用抽出来的 `BindBaseMap`（`_BaseMap` 优先,退回 `_MainTex`）。

### 预算表：角色半边

计划里那张"哪里 3 px、哪里 40 px"的表,角色半边写着"等图集 UV 之后才有意义"——现在有意义了：`tools/character_detail_budget.py`。每行一个块,每个数都来自别处：texel 数来自 C# 的格子,纹样与 `span`（这块布拉在多少米身体上）来自 forge 的表,毫米数由 `pitch x span / block` 算出,像素数由房间自己的相机算术算出（`portrait_framing_check.framing` 管肖像,`detail_legibility_check` 的投影管房间里那几支镜头）。

| 部位 | band | block (texel) | 身体跨度 | 纹样 | 特征尺寸 | 看得最清的取景 | 特征 px | 采样 texel/px | 台账登记 |
|---|---|---|---|---|---|---|---|---|---|
| `Head` | Head | 508x380 | 260 mm | `ruling` 12t | 6.1 mm | dialoguePortrait | 8.34 px | 1.44 |  |
| `Hands` | Arms | 252x124 | 675 mm | `crosshatch` 8t | 21.4 mm | podium_register | 21.17 px | 4.87 |  |
| `UnderBody` | Hips | 124x124 | 160 mm | `crosshatch` 10t | 12.9 mm | window_bay | 9.49 px | 10.1 |  |
| `Boots` | Legs | 124x124 | 800 mm | `crosshatch` 5t | 32.3 mm | curtain_drop | 7.83 px | 2.02 |  |
| `HairMass` | Head | 508x380 | 245 mm | `strokes` 7t | 3.4 mm | dialoguePortrait | 4.59 px | 1.52 |  |
| `HairStrands` | Head | 252x124 | 200 mm | `strokes` 3t | 2.4 mm | dialoguePortrait | 3.24 px | 0.93 |  |
| `Bun` | Head | 124x124 | 100 mm | `crosshatch` 6t | 4.8 mm | dialoguePortrait | 6.58 px | 0.91 |  |
| `HairTie` | Head | 124x124 | 50 mm | `knot` 12t | 4.8 mm | dialoguePortrait | 6.58 px | 1.82 |  |
| `CoatTorso` | Chest | 380x252 | 486 mm | `weave` 12t | 15.3 mm | dialoguePortrait | 20.87 px | 10.19 |  |
| `Bag` | Hips | 124x124 | 170 mm | `weave` 9t | 12.3 mm | window_bay | 9.08 px | 9.51 |  |
| `Sleeves` | Arms | 252x124 | 675 mm | `weave` 7t | 18.8 mm | podium_register | 18.53 px | 4.87 |  |
| `Trousers` | Legs | 252x124 | 800 mm | `strokes` 12t | 38.1 mm | curtain_drop | 9.25 px | 4.11 |  |
| `Skirt` | Legs | 252x124 | 300 mm | `strokes` 22t | 26.2 mm | curtain_drop | 6.36 px | 10.95 |  |
| `Lapels` | Chest | 124x124 | 120 mm | `crosshatch` 5t | 4.8 mm | dialoguePortrait | 6.58 px | 13.47 |  |
| `Cuffs` | Arms | 124x124 | 60 mm | `stitch` 8t | 3.9 mm | podium_register | 3.82 px | 26.93 |  |
| `FaceMarks` | Head | 508x380 | 260 mm | `ruling` 24t | 12.3 mm | dialoguePortrait | 16.69 px | 1.44 |  |
| `ShirtFront` | Chest | 252x124 | 300 mm | `ruling` 14t | 16.7 mm | dialoguePortrait | 22.67 px | 10.95 |  |
| `CollarTabs` | Chest | 124x124 | 70 mm | `crosshatch` 9t | 5.1 mm | dialoguePortrait | 6.91 px | 23.09 |  |
| `Buttons` | Chest | 124x124 | 330 mm | `knot` 14t | 37.3 mm | dialoguePortrait | 50.67 px | 4.9 |  |

规则四条,都能失败：

1. **看得最清的取景也不到 3 px 的墨,不叫细节,叫灰。** 要么把 `pitch` 调粗,要么把它登记进 `classroom_layout.json > legibility.characterRegions`——就是环境那半边用的同一本台账:登记的取景必须**真看得见那块布**（band 的中点落在画面里）、声明的毫米数必须与纹样算出来的一致、`why` 至少 40 字、加厚之后还不删条目就判失败。现在这本账是**空的**:19 块布里最细的 `HairStrands` 在肖像里 3.24 px,过线,所以这轮没有欠账要登记。
2. **纸要被采样,不能被拉伸。** 采样列是"一屏像素吃掉几个 sheet texel",下限 0.5。它只在**图资产生用途的那支机位**上判:Head band 判肖像（Atlas 就是为它切的）,其余判跟随机位——把 torso 拿去和 1.30 m 的肖像比,结论必然是"纸太小",而 Stage 3 故意发的是 512²,把 1024 留给一张 Unity 截图去证明需要（计划里那句原话）。两个头发块 0.91 / 0.93 就在这条线的边上,真要加纸,先加它们。
3. **纹样不得粗过它包的部位**（一条线不叫织纹）。
4. **forge 写的 `span` 与 rig 搭出来的身体必须对上**（容差 50 mm）。9 块能量到（`headLength`、`spine+chest+neck`、`shin+foot`…都是把 rig 那几根骨头加起来),10 块只有作者写的数,报告里明说哪几块是"写了没量"。`HairStrands` 故意留在"没量"那批里:它的布从颅顶搭到后颈,而 rig 没有"后颈"这根骨头——编一条公式去确认美术写下的数,是这条门最不该变成做的事。

这一轮它当场逮到三件写歪的事,都已改：**`HairMass` 的 strokes 是 4 texel 间距,在肖像里 2.62 px**——比一笔 hair 该有的还细,而且盖在 `HairStrands`(3t) 上面,两层其实是同一层;改成 7t(4.59 px),质量层粗、发丝层细,才分得开。**`Hands` / `Boots` / `Sleeves` 的 `span` 是照着"手""鞋"写的,而那三块布实际包的是整条手臂与整条小腿**——0.11 m 应为 0.675 m、0.145 m 应为 0.80 m,毫米数一旦从错跨度推,整行像素都是猜的；`Buttons` 同理,它包的是整条门襟(0.33 m)而不是一颗纽扣。**`pitch` 的单位**：audit 原先拿"格子数 x pitch"去比 `2 x sheetTexels`,把"每格 64 texel"这一层吞掉了,数出来的是假失败/假通过；现在是 `block texels / pitch >= 2`,与 painter 同一个单位（painter 一直按 texel 画）。同一轮里 `paint_character_sheet` 学会了**按尺寸缩放 pitch/bleed**——房间那几张一直如此（`_divisor_tile`）,而图集原先只在 512 上成立,`tests/ci` 用 64/128 复现时当场炸；512 下缩放比是 1,所以已提交的字节一字未动（`sha1sum` 前后相同）。

### 仍然没验证

- **512² 在教室距离读起来是布还是糊,只有 Unity 能答。** 上表证的是"每个块采样到的是彼此不同的区域、尺寸对得上",不是"它好看"。要看的是三件事:袖子在跟随机位下 `weave 7t` 有没有读成织纹、`FaceMarks` 那圈近纸的排线会不会把脸弄脏、以及 `HairStrands` 0.93 会不会显出 texel 方块。
- **`char_*.png.meta` 与 `CharacterUvAtlas.cs.meta` 是手写的**（照 `grid_paper.png.meta` 抄格式、填新 GUID）。Editor 第一次导入会不会改写它们、会不会给这四张图生成 mipmap 之外的别的默认（Read/Write、SRGB、compression),都要看一次 diff。
- **`_BaseMap` 还是 `_MainTex`**:退回逻辑写了,但这仓库到底装的哪个 shader 只有 Unity 知道。
- **UV 视图有了,但它是像素而不是渲染。**`python3 tools/skinned_figure_preview.py --uv docs/images/character-atlas-uv.png` 画四对图:左列是 `CharacterUvAtlas.cs` 说的格子(UV 空间,v 向上),右列是**已提交的那页 PNG**(文件第 0 行在上),上面套两圈框——实线是 forge 真正涂墨的盒子(直接调 painter 用的同一个 `region_box`),红虚线是把格子里"应当落墨的地方"搬进文件坐标的结果。两圈重合 = 翻转对得上;哪天有人把 `region_box` 的镜像改掉,实线框(跟着墨走)就会从红虚线(跟着表走)里滑出去——而 mesh 照采样、其余图集检查照过,因为审计是拿同一个函数读回自己写的字节。**这条已经有机检**,不必只看图:`tests/ci/test_texture_forge.py` 的 `test_the_painted_box_is_the_mirror_of_the_atlas_row` 逐块断言 `(y+h)·cell == size − top`。所以这张图回答的是"这块布在不在对的地方",**不**回答"在角色身上像不像布"。band 上色顺带给了第二个用处:一眼看见 `Skirt` 与 `Trousers` 同属一条腿、`Hands` 与 `Sleeves` 同属一条手臂。

## 十三、这一轮：教室以外也需要有人量一遍（校园外壳的像素门，2026-12-04）

门都写在 `docs/UNITY_CI.md` 里的那九条中，这一轮加的是第九条：`tools/shell_legibility_check.py`。写它的理由很窄：教室里的每一处标记从 2026-11 起就有自己的像素门，而**教室之外**的东西——翼片、窗带、女儿墙、悬空楼板、门廊、铺地划线——从来只有一张图作证据。图不能回答"这有几个像素",因为它不知道谁在看。

### 一份几何,两个读者

`tools/shell_model.py` 现在推导 `CampusShellBuilder`/`CampusShellMassing` 会造的每一块（213 块、15 个家族），画图的那条命令和这道门都读它。这是这一轮真正买到的东西：**画出来的和被判的不可能是同一批盒子**。镜像的代价是它可能悄悄过期,所以文件里钉着 37 行 C# 原文,每次运行先核对——`float step = (run.along.max - run.along.min) / (count - 1)` 这类式子一旦在 C# 里被改动或只剩注释,门就 FAIL 并说出是哪一行,而不是继续量一栋已经不存在的楼。

### 四组读者,每组都有自己的像素预算

跟随机位与四支固定镜头是玩家**真正拥有**的相机;图纸上真画出来的四个透视与总平面是这份设计**真正拥有**的纸。四组都不是无限的:透视的预算来自图纸自己声明的幅面、dpi 与格子间距(再乘 `cropCredit`,因为 axes 确实裁剪),总平面的预算是 `set_aspect('equal')` 之后两向比例中较小的那个。固定镜头是矩形:站在机位旁边而不在画面里的标记,不算被这支镜头挣到(加这条之前,`curtain_drop` 很乐意替它脚下的铺地说话)。

### 结果:十一个家族的问题不是几何,是机位

下表由 `python3 tools/shell_legibility_check.py --markdown` 生成,不要手改——门每次运行都会检查它有没有写下每个家族。

| 家族 | 件数 | 中軸（判定用） | 玩家机位 | 纸面 | 判定 |
|---|---|---|---|---|---|
| `canopy` | 1 | 5300 mm | 0.00 px（nothing） | 82.30 px（plan） | 只在纸上（登记在案），`exemptions` |
| `fascia` | 1 | 5300 mm | 0.00 px（nothing） | 82.30 px（plan） | 只在纸上（登记在案），`exemptions` |
| `fin` | 60 | 1600 mm | 0.00 px（nothing） | 36.49 px（plan） | 只在纸上（登记在案），`exemptions` |
| `grid line` | 51 | 60 mm | 0.00 px（nothing） | 0.93 px（plan） | 哪儿都不到 3 px，`notForResolution` |
| `lintel` | 1 | 2900 mm | 0.00 px（nothing） | 45.03 px（plan） | 只在纸上（登记在案），`exemptions` |
| `mat` | 1 | 6000 mm | 0.00 px（nothing） | 93.17 px（plan） | 只在纸上（登记在案），`exemptions` |
| `object` | 8 | 440 mm | 0.00 px（nothing） | 16.30 px（plan） | 只在纸上（登记在案），`exemptions` |
| `parapet` | 3 | 3000 mm | 0.00 px（nothing） | 236.02 px（plan） | 只在纸上（登记在案），`exemptions` |
| `pier` | 2 | 2900 mm | 0.00 px（nothing） | 45.03 px（plan） | 只在纸上（登记在案），`exemptions` |
| `roof` | 3 | 3000 mm | 0.00 px（nothing） | 236.02 px（plan） | 只在纸上（登记在案），`exemptions` |
| `slab` | 1 | 10000 mm | 0.00 px（nothing） | 155.28 px（plan） | 只在纸上（登记在案），`exemptions` |
| `kerb` | 8 | 350 mm | 27.48 px（shot:window_bay） | 5.43 px（plan） | 跟随机位或固定镜头看得见 |
| `glass` | 30 | 1333 mm | 198.00 px（play） | 25.03 px（plan） | 跟随机位或固定镜头看得见 |
| `reveal` | 30 | 1333 mm | 199.35 px（play） | 25.03 px（plan） | 跟随机位或固定镜头看得见 |
| `storey` | 13 | 3880 mm | 305.44 px（shot:window_bay） | 236.02 px（plan） | 跟随机位或固定镜头看得见 |

读法:**4 个家族在玩家自己的相机里就够用**,其余 10 个此刻只在纸上成立。10 个之所以不算失败,是因为它们**登记在案**:每条写着毫米数(门会用模型重新量一遍)、写着靠哪张图(必须是图纸真的画的那张)、写着为什么。唯一谁都看不清楚的家族是 60 mm 的铺地划线——它不能靠"反正看不见"过关,只能引用业主早已批准的那条不可能(`grid_without_ground`),而引用错了对象(`corridor_to_nowhere`)、或把这条划线改粗到 3 px 以上却不删登记,都会 FAIL。

- **这条门把一件一直存在的事写成了数**:被挡住的 10 个家族里,`canopy`/`fascia`/`mat`/`parapet`/`pier`/`slab` 是被 `teaching_block_wing` 的体量挡在跟随机位之外,`fin`/`roof`/`lintel` 同理或落在画面外。这不是"画得太细",是**玩家现在没有一台对着它们的相机**。Stage 4 把人放进中庭、能在门廊下面站住之后,`--no-occlusion` 那一栏要重跑一次再读;真要留这些标记,代价是给它们一支镜头,而不是把 `kerbThickness` 调粗去讨好门。
- **反过来也成立**:把 `ground.gridThickness` 从 0.06 调到 0.5,总平面上它就是一条 7.76 px 的实心带,那条"看不见"的立案当场失效(两条:毫米数对不上,以及它已经 resolved 了不该再躺着)。门不替业主决定要不要看得到,只要求"看不到"这句话是有人签过的。

### 仍然没验证

- 这一切都在教室外面。**Unity 是否编译、这些盒子在编辑器里长什么样,依旧没人看过**:没有 Unity、没有 dotnet,`Assets/` 里的 C# 一行都没重编过。
- `legibility` 是 `campus_shell.json` 里唯一一个运行时不读的顶层键(`JsonUtility` 忽略没有字段的键),`viewpoints` 是另一个既有先例。这条写在 `tests/ci/test_campus_shell.py` 的"工具专用键"里,免得以后有人往顶层加一个只有 Python 认的游戏数值。
- 两张 `docs/images/campus-shell-*.png` 本轮**没有**重新生成:这台机器没有中文字体,重画会把每个标签变成方框。要重画请在中文字体齐的机器上跑 `python3 tools/campus_shell_proof.py docs/images`。
- **但那两张图里的透视那张已经过期了**,这点必须写清楚:图纸的着色顺序由 `shell_model.marks()` 的发射顺序决定(共面的玻璃与墙只能靠稳定排序的先后分胜负),而这一轮把发射顺序固定成了"体量 → 窗洞 → 门廊 → 屋顶"。在装了中文字体的机器上重画,`campus-shell-views.png` 会多出窗框的凸起、檐口与女儿墙的顶面——**那不是新画了东西,是本来就该压在墙上面的那些面不再被墙盖住**。平面图则逐字节未变,这正是"只改语义之外的东西没被改到"的证据。谁重画谁负责看一次那张图,门不看观感。
- 这条门量的是"标记在读者那里有多大",因此它对**美不美**完全无感:15 个家族里 10 个只在纸上成立,门判它通过,业主可能判它无聊。真正的下一步仍是 Stage 4 那句话——把玩家放到中庭里,让那些机位存在。


## 十一、脸、手，和背上那块布（本轮：主角与 Q 按成熟游戏标准重做）

Owner 的要求写得很具体：以《极乐迪斯科》的标准判断这两个角色到底是不是建模、够不够细，然后优化建模、绑骨骼、每人一套动画；书包、高高的讲台、三角尺要照剧本做出来；教室美术风格向后现代优化。这一节的每一句话都对应仓库里一段能跑的代码或一个能失败的闸门——没有任何一条是 Unity 里看过之后写的，因为这个沙箱没有 Unity。

### 判断：他们已经是被蒙皮的模型，缺的不是"3D"

`SkinnedMeshBuilder` 造的是有环拓扑的管子（不是首尾相接的胶囊串），每个顶点带 4 根骨骼的权重，UV 走 `CharacterUvAtlas` 的区块表，`Build()` 会拒绝任何有顶点没进区块的网格。动画是 `HumanoidClip` + `HumanoidAnimator`（crossfade、`Time.unscaledDeltaTime`、故意不建 Unity Animator 资产）。所以"角色不是 3D 的"这个判断是错的，写在这里以免下一轮又从头证明一次。

按同一把尺子量，真正缺的是三样，本轮都补了：

1. **脸和手没有骨头**。极乐迪斯科那套东西九成靠脸的静止与动起来，而这副骨骼当时只有 19 根：脖子以上是一整块。现在 26 根——`Jaw`、`Eye_L/R`、`Lid_L/R`、`Fingers_L/R`——`HumanoidBones.Facial` 是"姿势可以不管的脸部骨头"名单，走路片段因此不会被眨眼污染。
2. **脸是画上去的，画上去的东西不能动**。`AddFaceMark` 把墨投到颅骨表面上，这套做法保留（它是这个美术风格的根），但 marks 现在分别挂在 `Eye_L`/`Eye_R`/`Lid_L`/`Lid_R`/`Jaw` 上：眼皮是盖在眼睛上的一条、比眼球宽 4 mm（正好包住的眼皮会在唯一需要看见它的时刻消失），嘴唇线挂在下颌上。所以"说话"是一个骨头转 7°，不是又一张贴图。
3. **手是没有的**。手套状的一段管子。现在每只手三片手指加一根拇指，挂在 `Fingers_L/R` 上，权重 0.68 归手指、0.32 归手掌——只绑自己的骨头会在手腕转弯时留在原地，那是"手腕处断开的手"这个经典毛病的成因。

### 每人一套动画

`HumanoidFaceClip`（+ `HumanoidFaceDriver`，与 `HumanoidAnimator` 同一条 `LateUpdate` 规矩：脸部骨头是颈骨的子节点，跑在身体之前就会用上一帧的头去量视线）驱动这 7 根骨头。四份档案不是同一份改数字：

| 档案 | 平均眨眼间隔 | 闭眼时长 | 两眼不对称 | 漂移周期 | 扫视间隔 | 每秒音节 | 手 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 主角 | 4.1 s | 0.14 s | 0.26 | 9.7 s | 2.6 s | 3.1 | 半握着书包带（0.22） |
| Q | 2.7 s | 0.10 s | 0.10 | 5.3 s | 1.4 s | 4.6 | 在桌上敲（2.2 Hz，幅度 0.42） |
| N | 5.4 s | 0.11 s | 0.06 | 11.1 s | 3.4 s | 2.6 | 摊着（0.62） |
| B（想象中的） | 6.8 s | 0.24 s | 0.30 | 13.7 s | 5.1 s | 1.9 | 几乎不张开（0.05） |

随机用的是档案自带的 xorshift 种子（不是 `UnityEngine.Random`）：一份种子＝一条眨眼时间表，所以两个角色同时眨眼在结构上不可能发生，而截图与测试可以复现同一张脸。说话的人动嘴、听话的人把眼睛转向他并少眨（`listeningYawDegrees` 是**偏开**的：一直直视在参考作品里是通缉照，不是倾听）。

台词归谁，读的是脚本里的 `speaker` 字段，不是节点 id：`classroom_opening.json` 有一句主角的话 id 以 `q_` 开头，而 `imagination_biology_teacher.json` 里 Q 的话挂在 `n_` 下——按 id 前缀分配嘴，会把台词安错人。`tools/character_anatomy_check.py` 会把四个档案的 `speakerKey` 与所有已发行脚本里的说话人对账：多出一个没人有脸的说话人，闸门就红。

### 深蓝帆布书包：一层布，不是一个立方体

以前是 `builder.AddBox` 加两片 quad、挂髋骨，注释写着"书包是场景里的另一个物体"，而场景里那个是 `PrototypeSceneBootstrap` 手摆的 `PrimitiveType.Cube`，显示名叫「书包（占位）」。现在：

* 它是**一个新的材质面** `CharacterSurface.Bag`（`Accent` 挪到 5，submesh 顺序仍等于枚举顺序）。必须是一个面，因为贴图是**乘**上去的、不是染上去的——"深蓝"只能是一种材质色；`char_coat` 那张纸继续共用，因为纸是纸、染是染（`texture_forge.py` 的铺满检查因此从"按材质分组"改成"按纸分组"，一张纸两块染是省下的一行像素，不是一个洞）。色值 `#27344F` 存在 `CharacterSkinPalette.ProtagonistBag`，只有主角拿得到：别的角色 `palette.Bag == default` → 不生成材质 → 不生成几何。
* 几何是** taper 的两只箱 + 一根封顶的管子当袋口 + 悬空的翻盖（离布面几毫米，这个缝隙就是"盖在开口上"与"粘上的盖子"的全部区别）+ 前袋与它的缝线 + 底部 + 提手 + 两根压在肩上的背带**。背带是 `Chest`/`Shoulder_*` 混合权重：绑髋的包在躯干转动时不动，看起来像带子被锯断。
* 提手的高度由 `SkinnedFigureFactory.BagHandleRestPosition(p)` 给出，几何与检查都读这一行；`tools/character_anatomy_check.py` 用 `gait_check` 的同一套手臂长度算出"不弯腰能碰到"的包络（0.55 × 臂长），四个身形逐一量过：主角 0.215 m 对 0.292 m。
* 交互物 `schoolbag` 不再是场景里的方块，而是一个**跟着玩家走的触发框**，位置从同一行 `BagHandleRestPosition` 推出来（角色挂在胶囊中心下方 1 m，这个偏移写在 `BagVolumeLocalPosition()` 里）。手写数字第一次就偏了 12 cm——比整个包还宽。

### 高高的讲台，与立在它上面的三角尺

`ClassroomBuilder.BuildPodium` 原本只有 `Body` + `Top` + 一本书。`podium.height`（1.02 m）继续是**台面**的唯一数字（所有镜头与可读性闸门量的都是它），"高"改由立在它上面的东西给：横梁、立柱、粉笔槽、两根**什么都不承重的壁柱**、底座阴影缝、以及一级 160 mm 的台基。

三角尺是真的 30-60-90：斜边 300 mm，短边正好是斜边的一半，长边写为 `hypotenuse * 0.8660254f`。它由三条**够厚的边条**构成——一个三角尺看得见的部分本来就是外缘与内孔之间那一圈，三条厚边条留下的正是这个，既不是实心三角也不是铁框——加上长边上五道 3 mm 刻度（没有刻度它只是"一个三角形"）。它按 `SetSquareLeanDegrees = 12°` 向后仰着靠在横梁上：6 mm 厚的板直立在斜台面上，是玩家脑子里会倒的东西。`SetSquareSize`/`SetSquareRestPosition` 是唯一的出处：Q 的转头角度（`SetSquareYawFromQ`）与 inspect 触发框都从它们算，剧本那句「Q看向讲台上的三角尺」第一次有了几何。

### 后现代那几笔

不做整个房间的翻新（那需要一个风格决定，是 Owner 的），只在这个角落放三个可检查的手法：

1. **不承重的装饰**：壁柱凸出 14 mm、上下都不到顶，纯粹给正面一个竖向节奏——扁平着色里"家具"和"立面"的差别就是有没有可分解的竖线。
2. **错位的材料**：台基的踏步铺 `SurfaceRole.Paper`，也就是课桌上练习本用的方格纸。把一种材料从它的语境里搬到另一处、而它的意义还在——这个房间本来就是它画在上面的那张纸。
3. **把版式露出来**：横梁上角是套准十字与色条（`Chalk`），横梁底下一条裁切线。印刷品才有这些东西，教室没有；讲台于是被当作"排过版的版面"而不是"打好的家具"展示。

`Set Square Tick` 从 1.5 mm 改到 3 mm、色条从 6 mm 改到 26 mm，都是被 `tools/detail_legibility_check.py` 逼的：它有一条比"三像素"更狠的规则——**在房间里任何机位都到不了 1 px 的几何是白花的三角形**。看不见的细节不是克制。

### 这一轮的闸门

`tools/character_anatomy_check.py`（+ `tests/ci/test_character_anatomy.py`，12 条）静态重放 `BeginSurface`/`BeginUvRegion` 的顺序。它抓到两个我本来会提交的东西：`Bag` 区块写在 `Coat` 面之下（`BeginUvRegion` 在运行时会抛，症状却是"袖子长了张脸"），以及 `Buttons` 其实是 `Shirt` 面的区块、所以带扣不能自成一个 accent 面。它也钉住：脸部骨头的静止位置必须用 `headLength`/`headRadius`（手指用 `hand`）表达、不能用米；`BuildBag` 不许再退回髋骨；四份脸谱必须真的互不相同（12 个字段里相同多于 3 个就失败）；讲台上的三角尺与触发框必须同源。

`tools/texture_forge.py --audit` 现在按**纸**而不是按材质检查铺满，`char_coat` 从 6 块变 7 块；`tools/character_detail_budget.py` 与九个视觉闸门全绿，`python3 -m unittest discover -s tests/ci` 在写这一节时是 320 条通过。仍然没有任何一条是 Unity 里看过的：蒙皮权重、翻页式平面、以及"这样好不好看"，都还是 Owner 的判定。
