# Q 导入隔离测试（Assets/_QTest）

本目录是第二阶段 Q 资产在 Post School 内的隔离验证资源，**不是正式角色资源**，
不进入正式场景。内容：

- `q_rigged.fbx` + `q_rigged.fbm/`：Blender 侧绑定的 Q（29 骨、4 个 blend shape，
  含 FBX 内置 Q_* 动作），纹理以 .fbm 形式随附。
- `QPlayTestRunner.cs`：PlayMode 测试运行器（逐帧播放现有 HumanoidAnimator 动作并截图）。

适配层本体在 `Assets/Scripts/Character/ImportedCharacterFactory.cs`，
通过 canonical 包装枢轴把导入骨骼接入现有 `HumanoidAnimator`/`HumanoidFaceDriver`，
未修改现有动画系统。眼睑/眉毛/嘴型由网格 blend shape 驱动（`ImportedFaceDriver`），
因为导入模型没有眼睑骨（适配层会创建 Lid 空枢轴以满足面部绑定的存在性要求）。

## 如何运行

编辑模式数值检查：

```bash
Unity.exe -batchmode -quit -projectPath . -executeMethod QImportTest.Run
```

PlayMode 实际播放与截图（进入 PlayMode 后由运行器逐帧驱动，完成后日志写入
`QTestOutput/unity_playmode_log.txt`，截图在同一目录）：

```bash
Unity.exe -batchmode -projectPath . -executeMethod QImportTest.RunPlay
# 注意：不要加 -quit，否则编辑器会在进入 PlayMode 时退出；
# 运行器停止 PlayMode 后请手动终止该批处理进程。
```

也可打开 `Assets/Editor/QImportTest.cs` 中的 `QImportTest.Run` / `RunPlay`
通过菜单手动执行同样的逻辑（批处理为推荐方式）。

输出目录为项目根下的 `QTestOutput/`（相对 `Application.dataPath`），无机器专属绝对路径。

注意：编辑模式测试 `QImportTest.Run` 会在 `Assets/_QTest/` 下生成 `QTestScene.unity`
（约 212 MB，含 FBX 网格副本），该文件是测试过程产物，**不纳入版本管理**，运行后请勿提交；
PlayMode 测试（`RunPlay`）在内存中建场景、不写场景文件。

## 材质边界（重要）

当前验证覆盖：骨架映射、蒙皮权重、现有动画系统驱动、面部 blend shape、创建/销毁生命周期。
FBX 自带 PBR 材质的测试渲染高光偏强，**不代表正式美术效果**；是否把导入模型转入
Post School 的 `CharacterSkin` 材质体系（或拆分材质槽）是后续独立决策，本目录不做此处理。
