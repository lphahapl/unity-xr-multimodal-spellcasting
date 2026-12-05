# PICO 五印学习候选 · C# 交付回执

**调度可接件。** 玩家结印时，这个候选读取两手关节，在同一条时间线上给出候选印、活动印、进入和松开。独立 QA 使用已冻结的匿名入口做盲比。本次补交 C# CPU 实现及开发侧等价性证据，供调度决定是否接入游戏。此处全部数字来自合成或开发输入。

## 可运行入口

交付 DLL 在 `Library/SealCalibration1128/LearnedExperiment/UnityCpu/NarutoVR.LearnedCandidate.dll`，46,080 字节，SHA-256 为 `aa5d35671652ec0770f6fab58ca7213c07dd6dd8c5041a576d76ee81a684c6da`。已将固定 float32 数组与六个原精度 double 门槛作为 34,980 字节资源嵌入 DLL。通过程序集元数据核对，引用为 UnityEngine.CoreModule、mscorlib、System。运行不依赖 Python、ONNX Runtime、神经网络插件或模型下载。

从 PICO 工程根目录执行。第一条编译 DLL 和真实项目调用样例，第二条额外生成测试输入并运行完整核对。默认使用本机项目版本 Unity 6000.3.10f1 的 Mono 编译器和运行时。其他本机安装位置可传 `-UnityData`。

~~~powershell
$src = 'Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned/unity-cpu'
& "$src/build.ps1"
& "$src/build.ps1" -Check
~~~

调用者持有一个 `SealStream`；每一物理尝试开始时调用 `Reset()`。在同一尝试内连续调用 `ProjectAdapter.Step`。它直接引用两个现有 HandSnapshot 的 Pose[]、有效位和观测元数据，用同一个 start 把三个时间投影到尝试相对秒。它只读取 position。调用方可在游戏侧编译 ProjectAdapter.cs，推理 DLL 自身没有对游戏程序集的反向依赖。本次在隔离控制台程序中编译并运行了这一调用。

~~~csharp
var stream = new NarutoVR.LearnedCandidate.SealStream();
// 在本次物理尝试的首帧之前执行一次，保存对应的捕获单调秒起点 attemptStart。
stream.Reset();
// 对该次尝试每条原始 Dynamic 帧执行。
var result = NarutoVR.LearnedExample.ProjectAdapter.Step(
    stream, captureTime, attemptStart, leftHandSnapshot, rightHandSnapshot);
~~~

`SealKey` 顺序为 None、Lv、Gui、Heng、Ju、Zhun，对应六个分数的无印、律、规、衡、矩、准。用 `Reason` 区分已判无印、观测不足、超支持域、竞争不明和过阈。用 `EventCount` 决定是否读取 FirstEvent、SecondEvent；事件键 None 表示解除。事件沿用当前帧相对毫秒。Scores 和 SupportRatio 引用下一次 Step 会复用的数组，需跨帧保存时由调用方复制。每个并行流各有自己的实例。此入口只交付上游成印事件。

## 对齐与成本

- 开始与结束均用原 SHA `8dd94c32c2f71db3d5e6d1a46581192599b430f82e92cb5bd029e70044a1f3a1` 校验 21 个冻结项。提取权重前另核 model.json SHA `30eb09fe5b18a85dfaa168e5e4247180ce7ab9abd4122fa24ef122acb74a3d81`。原 QA 锁未增加 C# 文件。所有新增代码与证据均在独立子目录内。
- 同输入比较包含 6 条合成流（含空流、缺手、重复、退序、双手偏斜、断档及舍入边界）115 帧，以及 P01/P02 开发白名单全部 63 次物理尝试 25,783 帧。逐帧比较六类分数、六个支持域距离、拒识原因、候选、活动印、事件个数、事件键次序和舍入后的时间。
- C# 对 Python 的最大分数绝对差为 1.17×10⁻⁶，支持距离比为 1.34×10⁻⁶；对 ONNX 分别为 8.35×10⁻⁷、1.64×10⁻⁶。数值门槛为 10⁻⁵。全部离散输出及事件时刻有 0 处差异。开发集实际进入与解除共 172 条。开发原件按已冻结的逐文件 SHA 核验，合成与开发参考数据仅供本机校验。
- 首次测量环境为 Windows i5-12450H，Unity Mono 6.13.0 x86 JIT，Release 优化，批量大小 1，单线程。冷加载内嵌权重与工作缓冲 10.97 ms，首次 Step（双手未追踪，含首次 JIT）3.35 ms，均不含进程启动。另预热 512 次并跑完合成流，随后计时全部 25,783 个开发帧。当前项目手快照 → 几何 → 网络 → 拒识 → 滞回事件的 P50 **0.0238 ms**、P95 **0.0701 ms**、P99 0.1038 ms、最长 0.7504 ms。线程分配计数器在开发 Step 调用区间累计读到 24 字节。计时排除捕获、文件读取、绘制和玩法消费。首轮原始收据为 verification.txt，复跑写 last-run.txt。
- 已实际加载项目的 NarutoVR.Game.Runtime.dll 与 UnityEngine.CoreModule.dll。以上为桌面 Mono 数据。PICO、Quest、ARM64/IL2CPP、游戏帧预算和功耗都没有真机实测；此交付未构建 APK。

## 一项建议：补跨人的律、规与相似姿态对照

已有留一人开发折中，P01 的律印、规印各 4 次有人工核实的尝试，律印 333 帧、规印 243 帧均未形成正确的已确认印，全部在弃判／尚未成印列。P02 的规印提示稳定窗 319 帧也全在该列；律印提示稳定窗 358 帧中有 352 帧进入了衡印。后者是提示代理，缺少能确认玩家实际手形的依据。这里能确定的是跨人与单印分辨上的困难，具体哪种姿态变化导致失效还未被验证。

优先补一批**新佩戴者的成对、人工核实片段**：同一人做律、规、衡，再做外观相近的半成印和自然释放，保留原始缺手位；由独立审阅者圈出能确认的成形、相近错姿及松开窗，其余保留未知。这样同一次采集能区分模型误认、玩家提前摆好以及提示与实做不符，也能提供律与衡之间的难负例。只有两人开发数据，尚没有证据表明迁移更大的骨骼网络能解决这个问题。本次没有新增训练或选择另一候选。

## 交接记录

PICO-LEARNED-CPU-1129，GPT-6 / Codex 桌面训练专线，首次验证记录于 2026-11-29（Asia/Shanghai），带时区签收时间见同批 receipt.json。项目写入边界要求本交接留在学习专线。父调度负责公布盲比和决定上线。真人骨骼只在本机处理，本执行专线没有再委派外部代理。

| 位置 | 文件与变化 |
|---|---|
| 本目录 | SealCpu.cs 实现冻结推理和因果时序；ProjectAdapter.cs 接现有手快照；pack.py 核验原锁并提取权重；vectors.py 生成合成和白名单本地参考；Verify.cs 在 Mono 内核对参考并计时；build.ps1 编译和复跑；HANDOFF.md 记录入口、证据与下一步 |
| LearnedExperiment/UnityCpu | NarutoVR.LearnedCandidate.dll 为运行件；FrozenSealWeights.bin 为构建输入；Verify.exe 为验证工具；private-vectors.bin 为本机私有对照数据；verification.txt 为首测、last-run.txt 为可覆盖复跑结果；receipt.json 固定此次交付身份与证据摘要 |

未解决项为独立 QA 的盲比、生产配方链的等价接入及头显实测。本次只读引用现有项目手快照类型与程序集，未访问真实留出或写入正式 Assets。
