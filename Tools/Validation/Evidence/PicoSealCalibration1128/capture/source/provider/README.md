# 采集包的 XR Hands 关节状态

两份候选分别对应正式 PICO 的 `Assets/scripts/data/SealLab/HandSnapshot.cs` 和 `Assets/scripts/logic/SealLab/SealXRHandsSource.cs`。只交给原生标定采集包的构建人。既有观测门槛、关节姿态转换、玩法判定和置信计算沿用。原生设备本轮实际报告哪些位，须读取新 APK 的数据后确认。

| 文件 | 正式基线 SHA-256 | 候选 SHA-256 |
|---|---|---|
| HandSnapshot.cs | 83338c20c6dd61f3b67fe7d438a6ae2bb8946d4c975e11015a6814bca89e11e7 | 7869bb67b96daa764aacfe4026d2d241924b014ca01d25370bced2803958321d |
| SealXRHandsSource.cs | 575418251da123043a0cd94e6e51946daa85d4b1fbac13dc3912d7e29bb333da | b81d809e085801dfa4688ebb5be16262b679259cbc7f61d06b4d77375fdf2f12 |

## 帧协议

每只手独立记录。下表掩码为 26 位无符号意义的 C# int，第 i 位对应记录数组 `joints[i]`，掌心为 0，腕为 1，食指尖为 10，小指尖为 25。访问 layout 时先用 XR 的原索引查，再转换到记录索引。

| 字段 | 读取方法 |
|---|---|
| `xrProviderSampleState` | 0 尚无观测。1 存在未过期的关节观测。2 最近关节观测已过期、仅供复盘。3 已有观测后失追、断开，或收到了明确的 trackingLost。0、3 时不使用时间、版本或掩码来推测关节。旧格式完全缺字段，按采集协议版本区分。 |
| `version`、`observedAt` | 数据与本侧同一 Dynamic 手关节回调中递增的版本和单调秒数关联。重复导出“新鲜”的同版本仅算一次原始观测。仅发生根姿更新时不续时；过期时保留该原版时间。 |
| `xrJointTrackingState` | 状态 1、2 时为 26 个 Int32，逐项直存 XRHandJoint.trackingState。状态 0、3 为空数组。新鲜观测的原始 0 表示提供方报告 None。 |
| `xrJointPoseValidMask` | 原始 Pose 位存在，且同一次关节读取的 TryGetPose 成功，项目 FinitePose 检查通过（位置及四元数有限、四元数平方长度大于 0.0001）。它可与 SDK 后处理后的 jointValid 不同。 |
| `xrJointLayoutKnownMask`、`xrJointInLayoutMask` | 第一个掩码为 1 表示对应 layout 表项存在。该位为 1 时，第二个掩码的同一位表示支持或不支持。未知 layout、明确不支持、支持但本次报告 None 可分别分析；原始 flags 独立保留。 |

本机 XR Hands 1.7.2 的 flags 为 None 0、Radius 1、Pose 2、LinearVelocity 4、AngularVelocity 8、WillNeverBeValid 16、HighFidelityPose 32。完整整数保留组合及其他位。置信来源仍以原字段说明为准；这里没有新增推测的置信分或直接读取相机图像。核对源码为本机包 `Runtime/Enums.cs:9`、`XRHandJoint.cs:41`、`XRHandJoint.cs:106` 及 `XRHandSubsystem.cs:156`。

读取沿用原 Dynamic 回调、当前手对应的成功标志和一次 TryGetPose，不另行向 XR 子系统轮询。每手使用已有 valid 数组、一个可复用 flags 数组、三个掩码。每个含观测的输出快照复制一份 26 个整数，掩码按值带出，以免下一次回调改写旧帧。现有 SDK 姿态维持原记录路径；新增状态反映提供方的回调，不承担 SDK 后处理姿态的计时证明。

## 验证

在 [fixture/check.ps1](fixture/check.ps1) 中用本机 Unity 6000.3.10f1 随附 Roslyn、PICO 工程的真实 Oculus.Interaction、XR Hands 和 OpenXR 程序集编译两份候选，用 Mono 运行候选中实际的观测状态代码。13 项通过，覆盖未采样、失追、恢复、支持但原始 flags=0、不支持、未知 layout、有 Pose 位却未通过有限性检查、原始 34 组合位、过期保留和跨帧不可变性。夹具提供的输入为合成数据，未启动 Unity 或 XR；新包的原生实际标志留给佩戴采样确认。[逐项结果](fixture/results.txt)
