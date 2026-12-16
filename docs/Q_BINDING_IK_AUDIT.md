# Q 的骨骼绑定与「I A」/ IK 审查

用户本轮把原词 **「I A」明确澄清为 IK（反向动力学）**。本文按这个含义记录结论；其余缩写猜测不作数。

## 结论先行

1. **骨骼绑定：离线数据检查通过。** Q 的运行时 `.bytes` 与 `HumanoidRig.cs` 的 26 骨表一致，权重归一化，左右镜像，头／颈／颌、双臂、双腿的权重质心沿解剖链单调排列，且与 FK 骨骼静止位置的中点相差最多 29.6 mm。 authored FK clips 用到的 19 个骨骼标识符全部存在，Q 的 idle / turn / away / glance / walk 都由 `HumanoidClips` 构造并接到 `HumanoidAnimator`。
2. **IK：当前项目没有实现 IK，不能宣称「IK 正确」。** `Assets/Scripts` 中没有 `OnAnimatorIK`、`SetIKPosition*`、`SetLookAt*`、Animation Rigging 的 `TwoBoneIKConstraint` 或任何 CCD/FABR 求解器。Q 的动作是作者手写关键帧的**正向动力学（FK）**；脚底落地由 `tools/gait_check.py` 用步幅／步频／腿长算术检查，不是运行时 IK 约束求解出来的。若业主要求 Q 必须有 IK，这是一项尚未实现的功能，而不是一个已通过的状态。

## 已复跑的命令与确切结果

```bash
python3 tools/runtime_figure_check.py --role Q
# PASS Q: 3050 verts / 5446 tris / 4 surfaces / 26 bones;
# fbx=d3a9a0898398 geometry=3276f7c2dd4d
# PASS: runtime figure assets are derived from the committed FBX files

python3 tools/q_binding_ik_check.py
# PASS Q binding: 3050 verts / 5446 tris / 26 bones / 22 weighted bones
#   weights: normalised, 8 mirrored pairs, 17 ordered chain links,
#            worst FK rest-segment delta 29.6 mm
#   clips: 19 canonical bone identifiers; Q idle / turn / away / glance / walk are wired to HumanoidAnimator
#   IK solver: 0 found (FK clips only; no IK correctness claim)
#   'I A' = IK (owner clarification): NOT IMPLEMENTED.
#   Foot planting is authored FK, checked by tools/gait_check.py.

python3 tools/gait_check.py
# classmate_q on Classmate: leg 0.735 m, step 0.549 m, cycle 1.100 s,
# carries 1.00 m/s (claims 1.00, slides 1 mm/s), sole +0.0 mm
```

`tools/q_binding_ik_check.py` 是本轮新增的离线门；`tests/ci/test_q_binding_ik_check.py` 的 4 个回归测试故意篡改权重（修好 CRC 后仍应因权重和失败）、要求 IK 时失败、缺失资产时给出可操作错误，并核对提交资源确实报告「无 IK 求解器」。该门已加入 `.github/workflows/unity-ci.yml` 的 `static-checks`。

## 前一次最近顶点探针为什么不是缺陷判定

上一轮只读探针在若干**任意坐标点**上找最近顶点，得到：

| 探针 | 最近顶点的主权重 | 当时的疑问 |
|---|---|---|
| 右前臂附近 `(0.145, 1.01, 0.014)` | `Spine 0.55 / Hips 0.45` | 看起来像前臂绑到躯干 |
| 下颌附近 `(-0.012, 1.283, 0.049)` | `Neck 1.0` | 看起来像下颌没绑到 Jaw |

这两个坐标更接近躯干／颈部网格表面，而不是对应肢体顶点；用「最近顶点」判断局部绑定会把相邻的独立表面混在一起。本轮改成按**每根骨骼自身权重的质量与质心**检查：

- `Forearm_L/R` 权重质心 `y=0.865 m`，静止段中点 `0.8925 m`；`UpperArm → Forearm → Hand → Fingers` 依次降低。
- `Jaw` 有 401 个加权顶点、总权重 102.1，质心 `y=1.397 m`；`Head (1.530) > Jaw > Neck (1.297) > Chest (1.257) > Spine (0.994) > Hips (0.913)`。
- `Hand_L/R` 质心 `(∓0.180, 0.782, 0.001)`；`Foot_L/R` 质心 `(∓0.078, 0.054, 0.047)`；左右 8 对镜像骨骼质量与质心对称。
- `Eye_*` / `Lid_*` 四骨没有蒙皮权重：这是当前设计的脸部件驱动骨，不参与网格变形，离线门把它们列入豁免而不是当作空绑定。

因此上述最近顶点结果不再构成「前臂／下颌绑错」的证据；但它也不是视觉变形验收。

## 范围与仍需人工验收

`PASS` 只说明 committed `Q.bytes`、C# 骨架表、clips 名称与接线在离线数据层面自洽。本环境没有 Unity / Blender，不能运行：

- Unity 编译、EditMode / PlayMode、Windows Player Build；
- 真实 Game 视图截图或连续动作录屏；
- Q 转身、瞥视、行走时的蒙皮挤压／穿插、脚滑、脸部墨迹与材质观感；
- 运行时 IK 约束（因为当前根本没有 IK 求解器）。

作者若确认 Q 需要 IK，下一步应先确定目标（脚掌贴地、手扶课桌、视线约束，还是 Avatar 导入映射），再实现求解器并把 `tools/q_binding_ik_check.py --require-ik` 从诊断命令升级为 CI 硬门。当前 `--require-ik` 会如实失败。
