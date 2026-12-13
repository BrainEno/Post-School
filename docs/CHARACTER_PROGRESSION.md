# 角色成长：经验、等级、技能与技能检定

> 状态：**代码已写，尚未在 Unity Editor 中编译、运行或截图。** 沙箱没有 Unity 6000.3.29f1，也没有 C# 编译器。
> 目前只通过 tree-sitter-c-sharp 做了语法检查（42 个相关文件，0 个语法错误），语义、类型和 EditMode 测试都未运行。

## 1. 数据来源

| 文件 | 内容 | 状态 |
| --- | --- | --- |
| `Assets/Resources/Character/character_rules.json` | 等级经验表、技能点规则、检定公式、30 个技能、4 个检定、3 个检视规则 | `placeholder_pending_owner_text`，全部名称与说明是占位草案，**不是作者审定内容**，也不是用户提供的建议列表 |
| `Assets/Resources/CharacterSheet/character_sheet_text_placeholder.json` | 五属性的叙述文字 | 既有占位，保持不变 |

30 个技能是我起草的占位（每项属性 6 个），名称、用途和检定标签都需要作者确认。

## 2. 数据结构

- `CharacterRules`（只读）：解析并校验 JSON。`Progression`、`Formula`、`Skills`、`Checks`、`Inspections`。
- `ProgressionRules`：`levelExperience`、`startingSkillPoints`、`skillPointsPerLevel`、`xpPerScene`、`xpPerInspection`、`xpPerPassedCheck`。
- `SkillDefinition`：`Id`（唯一）、`Attribute`、`Name`、`Description`、`Usage`、`CheckTags`、`MaxLevel`、`CostOfLevel(n)`、`TotalCostToReach(n)`。
- `SkillCheckDefinition`：`Id`、`SkillId`、`Difficulty`、`Label`。
- `InspectionRule`：`PropId` → `CheckId`，通过后写入 `RevealNamespace`/`RevealFlag`，失败只给普通描述。

## 3. 经验、等级与技能点

- 经验是唯一存储的成长量，等级由经验阈值推导，不单独存。
- 每个经验来源（场景、检视、通过的检定）只记一次，id 写在 `awardedExperienceSources` 中。零经验的来源也会记录，防止重复领取。
- 已获得技能点 = `startingSkillPoints + skillPointsPerLevel × (等级 − 1)`。
- 已花费点数 = 所有技能已确认等级的累计成本之和。
- 已确认的技能等级不能降低。`TryApplySkillLevels` 先在副本上校验，再写入真实数据。

## 4. 待定分配（草稿）

`SkillAllocationDraft` 在打开档案时复制一份待定等级。`TryIncrease`/`TryDecrease` 只改草稿，并实时计算剩余点数。
- `Revert()` 丢弃草稿，真实数据不变。
- `TryConfirm()` 把草稿一次性写入 `CharacterProgression`。
- 关闭档案等同于撤销。

## 5. 技能检定

- 公式：`rating = attributeWeight × 属性值 + skillWeight × 技能等级`；`rating ≥ difficulty` 即通过。权重来自 JSON。
- 确定性，没有骰子。
- 对白选项可写 `checkId`：通过走 `next`，失败走 `failureNext`。同一选项同时写 `checkId` 和 `checkAttribute` 会在加载时报错。`checkId` 选项不允许 `minimumValue`。
- 检视：`ShowInspection` 在 `PrototypeSceneBootstrap` 中运行检定。通过写入揭示标志，失败只显示普通描述，内容不会被锁死。

## 6. 存档

存档 schema 从 1 升到 **2**（`PrototypeSaveStore.CurrentSchemaVersion = 2`，最低可读版本 1）。新增字段：
`experience`、`awardedExperienceSources`、`skillIds`、`skillLevels`、`insightValues`。

**v1 → v2 迁移规则**
- 读取 v1 时，经验为 0、等级为 1、没有技能等级、洞察为 0。
- `earnedPoints` 按原值读取。v1 没有经验派生的点数，因此不需要重算。
- 加载分两步：先在副本上完成校验，只有全部通过才写入真实的 `CharacterBuild`、`StoryState`、`CharacterProgression`、`InsightLedger`。

## 7. UI

- `CharacterDossierView`：按 **C** 打开、**Esc** 或 **C** 关闭。`1`–`5`/`Tab` 切换属性；`↑↓`/`W S` 移动技能光标；`+ −`、`←→`、`A D`、`=` 调整；`Enter` 确认；`Backspace` 撤销。
- 打开条件：角色创建已完成，没有对白或窗帘场景占用输入。
- 它与原有的 `CharacterSheetView`（创建页）并存。创建页没有改动，仍然是直接分配。
- 首屏顺序：新建存档进入原型场景时，**先显示创建页（加点界面）**，玩家确认五项属性之后才播放教室开场（醒来动画、Q 走近、N 入场与开场对白），开场对白结束后交还控制权。读档且创建已完成时跳过创建页，沿用原开场流程（`PrototypeSceneBootstrap.Start` / `CompleteCharacterBuild`）。
- 视觉：近黑墨面、象牙字、金线与琥珀数字（复用 `CharacterSheetPalette`、`SheetWidgets`），风格原则取自 Disco Elysium；仍然没有使用它的素材、字体、文案或具体版式。

**尚未完成**
- 没有截图。Unity 中没有运行过，视觉效果没有确认。
- 没有在任何场景或启动器中验证 `CharacterDossierView` 的实际布局。

## 8. 尚未接入

- 对白 JSON 中还没有任何 `checkId` 选项。现有对白内容属于作者，不能改写。新增的占位选项必须登记为待作者审定。
- `character_rules.json` 中的 `imagination` 类检定还没有对应的场景消费者。
- 原有的 `CharacterSheetView` 仍然是直接分配，没有待定层。

## 9. 测试

- `Assets/Tests/EditMode/CharacterProgressionTests.cs`：等级阈值、来源只记一次、升级点数与花费上限、草稿撤销、确认。
- `Assets/Tests/EditMode/CharacterRulesTests.cs`：占位状态、技能 id 唯一且每个属性都有技能、检视引用的检定存在、公式确定性。
- `Assets/Tests/EditMode/PrototypeSaveStoreTests.cs`：v2 往返、v1 迁移、拒绝不支持的版本、非法快照不改变任何状态、缺失文件。

**以上测试都没有在 Unity 中运行过。** 它们只说明预期行为。
