# PICO 手印模板识别与端侧深度学习

核查日期为 2026-11-28。范围是规印、律印、衡印等裸手手印，以及识印后的技能匹配。场景中的墨规笔轨迹由独立识别器处理。[墨规笔画符调研](../../../NarutoVR/docs/research/游戏画符识别_20261122.md)

## 现行识别与装机版本

游戏手印使用几何特征和加权模板评分。`SealXRHandsSource` 在 XR Hands 的 Dynamic 更新采关节位姿，`SealFeatureExtractor` 提取手指卷曲、腕距、掌角和双手相对关系，`SealScorer` 按区间、容差、权重和可用覆盖率算分。由录制生成模板时，持续可用的特征取第 10 和第 90 百分位作为范围。`SealRecognizer` 与 `SkillMatchEngine` 还检查所需手的新鲜度、竞争印分差、保持时间和技能序列。PICO 模式已有局部证据、缺失时采用实测替代特征和短时续持。这条链的现有优化都是规则。工程自带的 sherpa-onnx 用于离线口令。PICO 运行时内部如何估计骨骼，以厂商公开接口为限。[关节输入](../../Assets/scripts/logic/SealLab/SealXRHandsSource.cs#L64) · [录制转模板](../../Assets/scripts/logic/SealLab/SealTemplateFromRecording.cs#L26) · [模板评分](../../Assets/scripts/data/SealLab/SealProfile.cs#L157) · [技能质量门](../../Assets/scripts/logic/Skills/Core/SkillMatchEngine.cs#L1232) · [语音模型清单](../../Assets/StreamingAssets/SkillVoice/model-manifest.json)

通过 ADB 只读计算当前 PICO 设备已安装 `com.narutovr.pico.dev` 的 `base.apk` SHA-256，为 `194a62afd5468e3322dbff52a75f6cf65fadb44a71c2f3b67769bcde0bd5f9a0`。这与 R4.1 的发布指纹一致。R4.1 构建冻结清单和当前 PICO 工程的三项手印资产不同。[R4.1 发布回执](../../Tools/Validation/Evidence/PicoGesturesR4_1_1128/README.md) · [R4.1 构建输入 SHA-256](../../Tools/Validation/Evidence/PicoGesturesR4_1_1128/r41-input-sha256.txt)

| 手印 | 头显 R4.1 构建输入 SHA-256 前缀 | 当前 PICO 工程 SHA-256 前缀 |
| --- | --- | --- |
| 规印 | `416060f8` | `fc24841b` |
| 律印 | `8196f5d1` | `47fe5a5d` |
| 衡印 | `607d1410` | `f9aca983` |

## 同样本复现

使用 Unity 6000.3.10f1 隔离工程的 `SealTune1128.VerifyCurrent`，以 `-batchmode -nographics -quit -noUpm` 执行。匹配引擎和主要评分脚本取自对应版本。R4.1 的规则、模板重新取自归档构建工程，并与清单中列出的对应条目逐项比对。输入由同一段 48 帧历史律印、197 帧规印和两段 196、110 帧的衡印录制组成。将语音已接收事件分别置于四种模拟延迟，检查实际技能匹配器的激活结果。

| 使用 PICO 评分分支的场景 | 头显 R4.1 规则、模板 | 当前 PICO 工程规则、模板 |
| --- | --- | --- |
| 规印单段 | 最高 19.0 分，未确认规印 | 确认规印，未激活飞炎 |
| 历史律印接规印，使用 0、0.24、0.37、0.65 秒口令延迟 | 律印已确认，四次均未激活飞炎 | 四种延迟均确认律印和规印，各激活一次飞炎 |
| 两段衡印 | 两段均未确认衡印 | 两段均确认衡印，未激活飞炎 |
| 规印先做、律印后做，随后无规印 | 未激活飞炎 | 未激活飞炎 |

第三组保留 R4.1 评分与匹配源码，只换当前工程的规印、律印、衡印三个资产。单段规印最高分从 19.0 变为 100.0，四个组合与两段衡印均通过。这个对照证明模板版本足以解释本批录制中的差异。[仅替换模板的回放](D:/Temp/PicoSealMlAudit1128ProfilesOnly/current-engine-results.txt)

本轮当前工程的常规与 PICO 评分分支共 16 项均通过。四种口令延迟复用同一动作录制，规印样本曾参与校准。这些结果用于定位版本差异和复现漏判。现场成功率与主要遮挡仍需 PICO 原生逐次标注。旧原生日志的 578 条律印门控快照中有 107 条同时过分数、质量、时效和消歧，其中混有空闲和其他动作。[本轮 R4.1 回放](D:/Temp/PicoSealMlAudit1128R41/current-engine-results.txt) · [本轮现行源码回放](D:/Temp/PicoSealMlAudit1128/current-engine-results.txt) · [旧原生采样口径](../../Logs/PicoSealOcclusion1127/pico-gate-counts.json)

## 候选算法与适用条件

| 方案 | 用在何处 | 已知依据 |
| --- | --- | --- |
| PICO 多样本模板和逻辑回归 | 先覆盖不同手掌尺寸、观察角度和握紧程度。保留现行判定，作为比较模型收益的基线。 | 当前项目调整带来的同数据回放差异已可复现。上线收益要另测。 |
| 小型两隐层 MLP | 有关键观测、规印和律印仍容易打平时，用关节几何、缺失标记及模板分对候选重新排序，另设无印类别。 | 公开骨骼手势研究已使用骨骼几何与时间特征。该路线的训练与验证需要本游戏自己的印形和负例。[De Smedt 等骨骼手势研究](https://openaccess.thecvf.com/content_cvpr_2016_workshops/w21/html/De_Smedt_Skeleton-Based_Dynamic_Hand_CVPR_2016_paper.html) |
| 因果一维卷积 | 如果原生录像证实合手前看得见、合手后短暂遮挡是主要漏判来源，再比较最近约 120–200 ms 的滚动窗口。保留真实时间与缺失掩码，利用已见到的成印过程。 | DD-Net 说明骨骼时序网络能做得较小。SHREC 2022 在混有非手势动作的连续序列评测检出、误报与延迟。动作、设备和测试协议都与 PICO 本工程有差异。[DD-Net 原论文](https://arxiv.org/abs/1907.09658) · [SHREC 2022 原始评测](https://arxiv.org/abs/2207.06706) |

模型使用腕部局部坐标、按掌尺度归一的骨段与几何量，同时保留左右手标识、双手相对方向与距离。持续看不到区分印形的关节时输出拒识。Unity XR Hands 将位姿可用和高保真追踪分开表达，OpenXR 也区分可用与跟踪标志。现行 PICO 桥接主要以 Pose、`TryGetPose` 和有限数值校验判断关节可用。可先记录 `HighFidelityPose`、关键点新鲜度及两手时差，确认此 PICO provider 实际提供的信号，再决定是否给模型使用。现有语音、技能顺序、输入占用和去重门控应继续约束效果触发。[Unity XR Hands 状态位](https://docs.unity3d.com/Packages/com.unity.xr.hands@1.7/api/UnityEngine.XR.Hands.XRHandJointTrackingState.html) · [Khronos OpenXR 状态位](https://registry.khronos.org/OpenXR/specs/1.1/man/html/XrSpaceLocationFlagBits.html)

端侧先比较小模型在 Android ARM64 CPU 上的成本。Unity Inference Engine 支持导入 ONNX，固定输入形状的 MLP 可优先选择 `Gemm`、`Relu` 等支持明确的算子。按新鲜 Dynamic 样本和有效候选调度，实际测预热、逐次推理、内存分配和 P95 游戏帧耗时。GPU 路线需要把调度和回读耗时一起计入。论文中报告的硬件吞吐及准确率均不外推为本项目表现。[Unity Inference Engine](https://docs.unity3d.com/Packages/com.unity.ai.inference@2.2/manual/index.html) · [ONNX 支持算子](https://docs.unity3d.com/Packages/com.unity.ai.inference@2.2/manual/supported-operators.html)

## 原生 PICO 验证顺序

1. 以现行 PICO 源码和三份模板产出一个可核验哈希的原生测试包。用与 R4.1 相同的设备、场景和动作做对照，先估计已经完成的规则和校准改动能消掉多少漏判。
2. 每次尝试标记预期印、成印时刻、实际印、口令接收和激活。失败归因为关键观测缺失、分数不足、两印难区分、保持或时序不够、口令或技能条件未通过。采规、律、衡，同步采握拳、自然合手、近远抓、切换印和空闲。首轮可用 8–12 人试采，在不同场次重复，按人或场次做训练、校准及测试隔离。相邻帧不跨集合。
3. 在同一份保留测试上比较发版规则、按设备多样本模板和候选模型。第一轮让模型在后台同时出分，由正式规则执行游戏结果。筛选条件是首试成功率提高，同时错印率、自然动作每分钟误触数和 P95 判定延迟能过同一基线。报告逐人逐印分子与分母、混淆表和设备帧耗时。分类概率如用于决策，可在独立验证集做校准。[Guo 等，模型置信度校准](https://proceedings.mlr.press/v70/guo17a.html)

## 规印高分仍被拒绝的情况

复核连接的 PICO A9210，设备内 APK 的 SHA-256 与上文 R4.1 相同。当前工程的规印已启用双手四指并拢检查，保持 70 ms；原始加权分、关键关节可用、形状通过和最终确认是不同的读数。已有隔离回放对同一段 197 帧规印模拟丢失一处末端关节，在 PICO 评分模式下最高加权分仍为 1.000，成印帧数为零。这是可复现的失败条件，现场是否常见仍需逐次记录。可以优先试验已确认后对短缺帧的续持；首次确认应看得到足以区分形状的证据，手指可见且真正张开时仍应退出。[规印配置](../../Assets/ScriptableObjects/手印识别配置/规印.asset) · [现行评分](../../Assets/scripts/data/SealLab/SealProfile.cs#L170) · [规印缺关节对照](D:/Temp/PicoGuiFourFingerGate1128/unity-replay-results.txt)

现成视觉模型可借鉴其在骨骼之后单独做手势分类的结构。Google MediaPipe Gesture Recognizer 接收图像，内置握拳、张掌、指向等七种常见手势，自定义印形需要额外训练。项目已经能从 OpenXR 读双手关节，实验可直接使用这些数据和有效性标记，并保留两手的相对位置。在留出的测试者上同时比较首试识别率、每分钟误触和确认延迟，再决定是否让模型参与游戏判定。[Google 官方 Gesture Recognizer](https://ai.google.dev/edge/mediapipe/solutions/vision/gesture_recognizer) · [SHREC 连续手势评测](https://arxiv.org/abs/2207.06706)
