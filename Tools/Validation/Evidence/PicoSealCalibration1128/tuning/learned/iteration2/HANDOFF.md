# 第二轮五印学习实验交接

本轮交一个可批处理的学习候选。用冻结开发白名单上的两人前两轮实训，以旧学习模型、旧优化规则、单层线性头和类中心距离为对照。正式游戏由调度选择，固定回归的抽题及结果由独立 QA 管理。开发诊断、论文查询、训练及签收没有调用外部推理代理或上传真人关节、图像。

## 接件入口

以本次独立提交的 submission.json 及其 SHA-256 为准。其 anonymousCli 给出项目根目录下的确切启动命令。给该进程一条物理尝试的匿名 UTF-8 JSONL，然后关闭 stdin。空尝试合法。Python 3.11 和 NumPy 可做推理。输入严格沿用 v1 的 time、left、right，每手含原始新鲜观测位、version、同钟 observedAt、26 个 jointValid 及 joints[].position.xyz。time、observedAt 同减尝试开始秒。多人、重试、提示、相机数据和文件 ID 不进入推理。每流新建状态。内嵌入口为 candidate.run(lines, model, emit)。

输出每帧给六分数、reason、candidate、active 及带相对毫秒的 events。顺序固定为 NO_SEAL、律、规、衡、矩、准。pass/no-seal/unobserved/outside-support/ambiguous 与 v1 同义。进入用印名，解除用空串，整次还输出 recognized、labTransitions，skillGate 为 unavailable。无印类别源于标注的自然姿态或显式提示代理，绳印缺少样本，可能触发拒识也可能混入已知类。没有规则后备。尝试开始时重置，提示阶段变化不会重置。

发布目录在 Library/SealCalibration1128/LearnedExperiment/Iteration2 下。选定快照目录内含 submission.json、submission.sha256、qa-model.json、model.onnx、development-report.md、各模型的开发成绩和逐帧案例。历史实验与复跑目录单独保留。为避免误取旧权重，CLI 必须显式传 --model。

~~~powershell
$src = 'Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned/iteration2'
# $packetPath 指向调度收到的 submission.json
$packet = Get-Content -Raw -Encoding utf8 -LiteralPath $packetPath | ConvertFrom-Json
(Get-FileHash -LiteralPath $packetPath).Hash
$model = ($packet.artifacts | Where-Object { $_.roles -contains 'weights' -and $_.path.EndsWith('/qa-model.json') }).path
python -B "$src/../fixtures.py" normal | python -B -u "$src/candidate.py" --model $model
$folder = Split-Path -Parent $packetPath
& "$src/replay.ps1" -Snapshot (Split-Path -Leaf $folder)
~~~

复跑从已冻结且校验过的 v1 开发几何缓存、索引和对应版本的人审副本读取，写到 Iteration2/reproduced。原件投影由已锁 prepare_dev.py 定义。逐件核对 v1 折、重新提取已核形漏认可分别用 experiment.py baseline、cases.py。复跑 V2 时使用已归档的人审 manifest，避免更新人审时悄然改变分母。真实命令基于本机 Python 3.11.9、torch 2.6.0+cu124 CPU 单线程、numpy 2.4.6、ONNX 1.17.0、onnxruntime 1.22.1。

## 来源与选择

- 旧 v1 锁 8dd94c32c2f71db3d5e6d1a46581192599b430f82e92cb5bd029e70044a1f3a1。重建其两个人外留折后，逐尝试全部旧输出与既有归档完全一致。本文比较所用折外概率由该次复现产生。规则比较只读其开发锁覆盖的 dev-P01/P02 指定变体边沿，未把规则输出作为训练标签；该规则已利用两人的开发资料选型。
- 新模型把掌尺度归一的指尖到腕、指间距、跨度、手指直度、指向及双腕、掌、同名指尖相对几何压缩为 53 维，加 53 个缺失位。因果候选按左右手及同步配对观测时标处理当前与过去几何，观测未推进时不累积新证据。标准化及类支持域只在训练侧拟合。显式保存参与拟合的物理 ID 和每项行数。
- 外层留一人，内层轮流留出训练侧的一个完整轮次，整逻辑项及重做不拆开。两个结构各试三组预设门槛。每人、逻辑项和尝试按层加权，类权重为有效质量权重总量的平方根倒数。核实窗权重 1，未核验的 Hold 稳定代理 .15。人工明确可判窗覆盖弱标；局部、未知区间排除于训练。局部释放仅说明某个印不再成立，不能成为六类之一的精标。真实负例中误占优先，其次是提示自然动作误入、人工与弱标覆盖，再看错序和重复。首版旧标签实验的代理仅统计窗内新进入；有 P02 连续人审的实验把提示时带入也计入内层选型。首阶段按人首份回执为 Iteration2/first-result.json。
- 24 单元隐藏层、100 个全批次 epoch、加权交叉熵、标签平滑 .055、AdamW 学习率 .009、权重衰减 .04。训练时在有效标准化通道加轻微高斯噪声，12% 样本权重用于缺右手视图。三个固定种子 1128、2411、7301 的比较保持同一拆分、标签和折内策略。最终沿用 1128。超参数及最终模型类型由训练侧内层结果选择。随后 capacity.py 用同一内层正反两轮把单层线性头也纳入容量选择。qa-model.json 是三种结构中实际提交的一种，model.json 单独保留第一阶段最佳非线性网络。
- 精标、提示代理、未知各有分母。真实形状曾成立不等于知道玩家开始成形的瞬间；提示后解除不等于真实松手后的时延。开发报告及 release-review.json 单列有证据的时间边界。P01/P02 第三轮和整位 P03 均不进入本实验。全程未安装游戏。
- 首次两个人的历史开发错误已经用于提出新的几何表示。人外留是分组开发验证。两个人不足以量化新人群泛化，不能把数千个相邻帧折算成同样多的独立样本。

## 文件与职责

candidate.py 提供匿名推理，experiment.py 做分割、折内拟合、选型和最终拟合，visual.py 校验和复制开发人审版本。evaluate.py 统一计分，robust.py 做多种子、线性/模板/门槛消融和管线自检，cases.py 提取两例逐帧证据，release.py 判读真实松手边界，export.py 导出并核数值，intake_check.py 核对正式开发名单和真实 CLI，report.py 生成报告，submission.py 生成学习组签收文件，replay.ps1 复跑核验。独立 QA 的单方法接件函数只检查权重、源码散列与开发拆分。抽题和五路线联合运行仍归 QA。

PICO-LEARNED-V2-1129，GPT-6，Codex Desktop 学习专线。受限写入范围内的交接随该目录及该次提交保存。实际证据版本、散列与时间见提交及实验报告。V1 的独立锁和游戏工程保持原状态。

## 最终标注签收与实际退出

GPT-6 / Codex Desktop，2026-11-29T04:29:07+08:00。按总调度签定的 final-development-20261129-r1 三份分片共 116 条复跑，manifest SHA-256 为 `bd1c36d239b7c0b2909f65c626eac5d9a5cc06d926d5429c5214b72c2ba7037c`。最终运行在 Iteration2/visual-bd1c36d239b7。capacity.py 记录三个结构的整轮内层比较，最终用全部开发组拟合因果 65 ms 几何滤波加线性六类头。label_ablation.py 用相同人审重新拟合旧 MLP，旧锁仍可校验。提交权重 qa-model.json 的 SHA-256 为 `dc4116ac73905236d0b4ee7b9295be9b078400011795ec033d8f001eac620267`。model.onnx 是包含标度及支持域计算的数值部分，运行逐帧协议请使用 candidate.py。

release.py 单独核验已签署的 P01 外拍转折索引，并逐项与同一次的精标姿态及解除后缺失范围对齐。P01 八次有足够可观测时长的实际松开中，提交结构八次仍持原印至少 150 ms。第 6 项规印和第 29 项律印均有成形与松手正反两段，逐帧证据在 case-frames.csv、release-review.json。两人共 12 个核实正窗，仅 P02 的 1 个衡印来自 P02。P02 衡印漏认；准的完整精标为零。建议保留为独立验证候选，下一次检验先看松手误占和自然负例、同时复测形成与稳定。头显成本、真实施术及新人的有效性留待相应会话测量。

```powershell
$packetPath = 'Library/SealCalibration1128/LearnedExperiment/Iteration2/visual-bd1c36d239b7/submission.json'
$src = 'Tools/Validation/Evidence/PicoSealCalibration1128/tuning/learned/iteration2'
$model = Join-Path (Split-Path -Parent $packetPath) 'qa-model.json'
python -B "$src/../fixtures.py" normal | python -B -u "$src/candidate.py" --model $model
& "$src/replay.ps1" -Snapshot visual-bd1c36d239b7
```

逐项变更清单、相对路径、散列以及单方法接件记录分别由 submission.json 与 method-intake-check.json 保存。
