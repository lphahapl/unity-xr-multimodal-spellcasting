# PICO 骨骼五印学习候选

交付版本 `learned-mlp32-open-set-v1`。纯骨骼、单帧分类、因果成印状态机。本机开发冻结，可送独立 QA 同输入比较。正式游戏、Unity 编辑器、头显和留出评估均由调度另行负责。

## 开发结果

开发名单为 P01、P02 的前两轮，60 个逻辑试次、63 次物理尝试，共 25,783 帧。每折把同人的整个逻辑试次、重做及其全部帧放在同侧。按人留出用于选结构和门槛，按轮留出为同一开发人群的补充诊断。两种结果都有开发集选型影响。最终交付权重使用全部开发样本重新训练。

| 模型与开发拆分 | 普通正例严格首入 | 正例提前进入 | 动作窗非目标进入 | 动作窗目标再入 | 张拳提示窗有错入的首试 | 人工窗等权识别率 | 弱标签等权识别率 |
|---|---:|---:|---:|---:|---:|---:|---:|
| MLP 留一人 | 6/40 | 16/40 | 11 次 | 9 次 | 0/16 | 46.2% | 46.4% |
| 线性对照留一人 | 7/40 | 15/40 | 12 次 | 10 次 | 0/16 | 46.2% | 46.6% |
| MLP 留一整轮 | 10/40 | 27/40 | 7 次 | 6 次 | 2/16 | 96.2% | 92.1% |

普通正例每人每印 4 个标准逻辑项，取第一次到达 Enter 的尝试，提示前有任意进入即失去严格首入资格。错入、再入按 Enter 至 Cover 或 Exit 的代理窗计，特殊遮挡项另存逐次记录。留一人时，P01 严格首入 4/20、窗内错入 0、目标再入 7 次；P02 分别为 2/20、11、2 次。留整轮时，两人严格首入为 4/20、6/20。等权识别率先在每次尝试的有标类别内平均，再合并逻辑试次，最后等权平均有标签的人。表内人工窗只覆盖 P01。

- 1,449 帧有人工证据，3,367 帧仅有低权提示代理，其余 20,967 帧无匹配真值。P01 七个核实自然负例窗共 447 帧。留一人时全部识为无印。人工窗总体 640 帧命中、809 帧没有已确认的可评分结果。律印 333 帧、规印 243 帧全落入弃判／尚未成印列。衡印没有核实正窗。P02 的单张粗判均保留未知。
- 留一人时，弱标签窗命中 1,662/3,367 帧，1,196 帧在弃判／尚未成印列。律印弱标中 352 帧被判为衡印。自然张拳 17 次物理尝试在包含准备及退出的全长内有 3 次出现印，各一次进入；这些提示试次的全长不具有连续人工真值。留整轮时为 9/17，共 11 次进入。
- 取白名单顺序中首个有足够核实帧的律、准片段，按正序与反序拼接并独立重置。最终重训模型分别输出律→解除→准、准→解除→律。把同一 121 帧全部设为双手缺失后有 121 帧观测不足，零进入。该组合故障试验使用了最终重训集中的片段。是否错误施术须由真实配方状态机判断。
- 这次开发结果没有显示 MLP 相对线性模型有稳定优势。留人和留轮差距很大，两个佩戴者不足以确定泛化。横评请同时列弃判、提前进入和全时段误触。开发方没有打开留出轨迹、冻结规则的预测输出或任何真人图像。

## 为什么采用小型项目分类头

Google MediaPipe Gesture Recognizer 官方整包接图像、输出每手 21 个点和通用手势。其预置七类包括开掌和握拳；支持增加自定义分类头。DD-Net 直接用骨骼序列，作者列出的 SHREC 模型约有 15 万或 182 万参数。已核查的两份公开材料都没有本项目五印权重。这里利用头显已经输出的关节，保留双手之间的几何关系，并独立处理追踪缺失与绳印风险。[MediaPipe](https://developers.google.com/edge/mediapipe/solutions/vision/gesture_recognizer) · [DD-Net](https://github.com/fandulu/DD-Net)

## QA 黑箱

在 PICO 工程根目录运行。Python 3.11 和 NumPy 即可推理。一次进程处理一次物理尝试。长批次可在同一 Python 进程内多次调用 `runtime.run(lines, model, emit)`，每次新建状态。输出时钟保留每次尝试起点，提示时保持连续。外层评分器独立保存 ID、提示和原始时钟的映射。

~~~powershell
$src = 'Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned'
$out = 'Library/SealCalibration1128/LearnedExperiment'
$env:PYTHONUTF8 = '1'
$env:OPENBLAS_NUM_THREADS = '1'
python -B "$src/fixtures.py" normal | python -B -u "$src/runtime.py" --model "$out/model.json"
python -B "$src/fixtures.py" missing | python -B -u "$src/runtime.py" --model "$out/model.json"
python -B "$src/fixtures.py" left-only | python -B -u "$src/runtime.py" --model "$out/model.json"
python -B "$src/fixtures.py" empty | python -B -u "$src/runtime.py" --model "$out/model.json"
~~~

`fixtures.py` 仅生成数学构造的 26 点坐标。接真实输入时，QA 先按物理尝试的半开时间窗截取，然后投影为 UTF-8 JSONL。输入字段严格校验。输入中不应出现空白记录。空尝试发送零行并关闭 stdin。

| 输入 | 约定 |
|---|---|
| time | 当前采集秒减本次物理 start，保持非降序 |
| left、right | 两个对象都存在，缺手的观测位和有效位照实填写 |
| connected、tracked、fresh | 原始布尔量 |
| version、observedAt | 原始整数版本和观测秒减同一个 start。保留版本关系、观测年龄、偏斜、断档。observedAt 可为负 |
| jointValid | 原生 OpenXR 顺序 26 个布尔值 |
| joints | 同序 26 个对象，每项仅有 position，其 x、y、z 为同一追踪坐标系中的米数。未观测关节可用任意有限占位数且将有效位设为假。采集端若保存 rotation，在匿名投影时去掉 |

每行帧输出含 `type="frame"`、`milliseconds`、`scores`、`reason`、`candidate`、`active`、`events`。六个 softmax 分数顺序为 **NO_SEAL、律印、规印、衡印、矩印、准印**。它们未经独立概率校准。即便全部观测无效也会有六个有限的诊断分数；使用时须检查门控结果。

| reason | 当前帧含义 |
|---|---|
| pass | 最高正类过证据门槛，candidate 有印名，active 可能仍在等待确认 |
| no-seal | 最高类别为 NO_SEAL，观测、支持域、置信度和竞争分差都达标 |
| unobserved | 赢家所需的手、几何或同步证据不足 |
| outside-support | 赢家偏离训练类内几何支持范围 |
| ambiguous | softmax 最高分或头两类分差不足 |

`active` 表示时序状态。空串表示当前没有已成立的印。弃判、已判无印、候选等待由 `reason` 与 `candidate` 区分。在可观测的退出滞回阶段，当前理由可能已改变，旧印仍短暂保持。每次实际进入/解除在 `events` 中按序输出 `{key,milliseconds}`。非空键为进入，空键为解除。末行 `type="attempt"` 含 `frames,labTransitions,recognized,skillGate="unavailable"`。零帧也返回此行。轨迹在最后实帧结束，不补造收尾解除时间。

接口没有 `matched` 布尔值。可评分的新进入取 `recognized`；玩法 confirmed、skills、误施均为未测。没有规则后备。绳印缺少训练样本，冻结规则的对应 profile 也未校准。本路线只输出训练过的六类，距离和竞争门可挡住部分未知动作；绳印若落入已知类支持区，仍可能错入。没有绳印召回率或拒识率可报告。

## 几何、网络与时序

- 每只手 44 维。以腕、食指近节与小指近节构造掌坐标轴，以两近节间距归一。输入包含五指根到尖的局部位移、近节局部指向、指尖到腕的距离、与拇指尖的距离和各指跨度。双手另有 30 维，包含右相对左的腕、掌、五指尖位移，以及两个掌基之间的 3×3 相对朝向。缺关节或退化轴使对应特征失效。
- 118 维几何与 118 维有效掩码送入网络。折内按权重计算均值与方差，标准差下限 .12，标准化后截在 ±5，缺值居中为零。236→32→6，ReLU 后接线性层和 softmax。只做当前帧推理。所有类的训练样本各有 15% 权重用于模拟缺右手。原始绝对坐标、时间、身份、提示、标签和未来帧均不进入网络。
- 每类用训练折中心和类内加权第 98 百分位距离估计支持域，半径下限 .25。仅在有效维上算 RMS，比例超过 1.25 时弃判。单手需连接、跟踪、fresh、年龄 0–120 ms；观测回退或版本/时间变化不一致时先屏蔽该手。有效掌基且至少两个指尖可用才具备该手成印几何。双手印另需偏斜 ≤60 ms。缺右手时仅衡印有资格进入，仍须赢过其他类并满足全部门槛。没有把第二名强行递补为衡印。
- 进入概率 ≥.65、保持阈值 ≥.49、第一与第二名至少相差 .18。持续有相应手的新观测达 120 ms 才进入，连续计时以所需手中较早的观测为准。重复观测不累加确认时长。失去候选 100 ms 后退出；所需手失效、时钟断档超过 120 ms 在下一实际输入帧解除。版本只用来核实观测推进。输出时间为当前输入帧相对毫秒，保留一位小数。
- 训练使用 seed 1128、CPU 单线程、AdamW、110 个全批次 epoch、学习率 .008、weight decay .02、标签平滑 .04。重复尝试平分一个逻辑项的基础权重，再按人和逻辑项加权；人工窗权重 1，提示稳定窗 .20；随后按类别总权重的平方根倒数平衡。训练只用必要手有效的新观测。各折的 scaler、类别权重和支持域都只用该折训练侧。稳定代理窗为 Hold+0.30 至 min(Hold+2.10, Cover)，人工标签优先。不能核实的注释窗及标出的单帧保留未知。未标片段仅在提示代理窗内有弱标签。
- 线性对照和宽 16/32 的 MLP 都做了留人验证。进入概率 .65/.82、进入持续 .12/.22 秒做开发网格搜索，退出概率与进入门槛相差 .16。先最少化核实自然负例中受影响尝试数和提示窗负例错误首试数，再比较人工、弱标等权识别率和重复。完整候选、排序与各折混淆矩阵见 dev-results.json。线性作为独立对照保留，交付对象为候选 MLP。

## 导出、复跑与冻结

`model.json` 是 CLI 轻量权重和门槛的完整表示。`model.onnx` 是 opset 13 的数值图，输入为同一 `geometry()` 产生的原始几何（缺值填 0）和 float32 有效掩码，均为 [N,118]，返回 [N,6] 的 scores、supportRatio。图内包含标准化、掩码拼接、网络及类内距离；图外使用同一 ClockFilter、geometry、Tracker。学习参数 7,782 个，float32 为 31,128 字节；包含常量与拒识距离的 ONNX 为 37,321 字节。

PyTorch 2.6.0+cu124 以 CPU 训练，Python 3.11.9、NumPy 2.4.6、ONNX 1.17.0、ONNX Runtime 1.22.1 CPU。导出校验对 63 次尝试共 25,783 帧和四种合成输入逐帧核对。开发集 softmax 最大绝对差为 PyTorch 对 ONNX 4.77e-7、PyTorch 对逐帧 CLI 内核 1.14e-6。ONNX 支持距离比最大差 9.54e-7。172 次原始状态转换完全一致。另以实际 CLI 子进程验证四种合成输入和拒收元数据。

桌面 i5-12450H，NumPy 单线程、批量 1，含匿名帧解码、几何、网络和仲裁，排除 JSON 解析和文件 I/O。预热 100 帧后测 25,683 帧，P50 0.82 ms、P95 1.59 ms。另一次单独启动空尝试进程总计约 381 ms，含 Python 启动和退出。桌面时间仅供复现；PICO／Quest 真机延时、热量、不同后端及游戏帧预算余量均未测。

从项目根运行下列命令。QA 使用调度独立收到的完整 SHA 核验锁。检查锁只读两处授权的代码和归档文件。复训从原始开发白名单重新生成，写入 LearnedExperiment/replay，模型锁不会被覆盖。本机导出工具依赖已在 LearnedExperiment/export-deps；新机器可向该目录安装 onnx 1.17.0、onnxruntime 1.22.1、protobuf 5.29.5、flatbuffers 25.2.10。

~~~powershell
python -B "$src/freeze.py" verify --expected <调度提供的64位SHA256>
python -B "$src/prepare_dev.py" --replay
python -B "$src/train.py" --replay
python -B "$src/export_check.py" --replay
python -B "$src/diagnostics.py" --replay
python -B "$src/qa_smoke.py" --replay
Get-FileHash "$out/model.onnx","$out/replay/model.onnx","$out/model.json","$out/replay/model.json"
~~~

## 工程交接

PICO-LEARNED-1129-DEV，2026-11-29T03:26:47+08:00，GPT-6，Codex 桌面训练专线。状态为本地开发验证与冻结。按调度限定的写入范围，本记录置于 learned 内；全局协作日志由有相应写权限的调度汇总。没有另调外部子代理，真人数据的训练、故障试验与验收均在本机执行。

| 位置 | 本次文件及用途 |
|---|---|
| 本目录 | runtime.py 匿名识印入口；prepare_dev.py 钉住四个索引/标签摘要并逐件投影；train.py 折内训练、线性对照、选型与重训；export_check.py 导出 ONNX 并验证逐帧和事件；diagnostics.py 开发误触、混淆和倒序测试；fixtures.py 合成输入；qa_smoke.py 真实 CLI 测试；freeze.py 建锁和独立验锁；README.md 接口、复现与交接 |
| LearnedExperiment | model.json、model.onnx、reference-state.pt 分别存轻量运行模型、数值图与原训练状态；development-inputs.json 含 4 个索引/标签与 63 个开发原件的 SHA；attempts.json 为开发计分元数据；features.npz 为私有开发派生缓存 |
| LearnedExperiment | dev-results.json 汇总开发折、各人、线性及网格；oof-attempts.json 含逐折逐次边沿及混淆；diagnostics.json 含全段负例与合成错序；environment.json、export-check.json、cli-smoke.json 分别存版本、数值/状态核验和 CLI 验证；model.lock.json、model.lock.sha256 对应冻结锁及校验值 |
| LearnedExperiment/replay、export-deps | 独立复跑产物和本机导出依赖；真人原件不随模型交给外部服务 |

调度提供的规则锁为 `fa6ea2742b414e0b2a1fa4b2f4fe5e25a0272452d9b9dc7570ecf2c7a3bd7bc7`，共同协议实核摘要为 `935222771f44bcf86b46b114b8038cc0ed407430137acbda0c438b2e4c89a02c`。未解决项为独立三方放行、相同上游定义的盲比、生产 SkillMatchEngine 对接及头显真机性能。
