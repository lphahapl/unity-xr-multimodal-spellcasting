# PICO 实验记录与导出

更新：2026-11-28。实现版本 `pico-experiments-v1`。这套记录器只观察已有系统，不改识印、技能、画符或敌人行为。

## 先选对记录方式

| 本次做什么 | 使用什么 | 是否需要本轮新游戏包 |
|---|---|---|
| 采衡、律、规原始骨骼 | 已有独立 `com.narutovr.pico.sealcapture` 采集包 | 不需要新游戏包；采集协议版本由采集负责人决定 |
| PC Unity / PICO 串流测试游戏 | 本文实验窗口＋既有 skill-casts | 刷新 PICO 工程脚本 |
| 原生 APK 测游戏中画符、通路、敌人、施法 | 本轮观察器＋设备自己的计划 | 需要将本轮源码构建进游戏 APK；旧包不会凭空拥有观察器 |

采集包的 `session.json / events.jsonl / hands-*.jsonl / *.features.jsonl` 原样保存。通用记录器不再开第二套60Hz骨骼采集。没有打开现有骨骼录制时只记追踪状态和评分，不伪造原始骨骼文件。

矩印更新与准印新增沿用规范印名。此次用户亲录模板时设置 `dataRole=template-fitting`；后续另开试次录制才可标 `evaluation-candidate`。导出还支持 `--data-role` 补充用途说明，但永远不会自动证明独立性。已经参与拟合的同一段，即使换文件名或换批次，也不能算独立真人测试；使用原session/attempt及SHA-256追溯，旧来源缺失保持unknown。

三位匿名佩戴者P01/P02/P03的外置对应清单、冻结模板、逐次/重试/录像关联见[匿名采集对应与验收](PICO_PARTICIPANT_MAPPING_ZH.md)。不需要新增App，当前三人均未采集。

## PC：从开始到导出

1. 打开 **NarutoVR → 诊断 → 更新实验版本指纹**，再打开 **PICO 实验日志**。前者记录当前源码、配置、场景指纹；不是对已安装包的证明。
2. 填同批次编号，如 `PICO-1128-A`；点击“保存自由观察计划”。这只写本机 `Application.persistentDataPath/experiment-plan.json`。若要自动倒计时，改用 [计划示例](../../Tools/Experiments/experiment-plan.example.json)，将 `enabled` 改为 `true`；该示例与原生33试次标定协议无关。
3. 连接好串流再 Play。窗口显示唯一实验ID、状态和输出路径。普通无头显 Play 也能记录，但不会因此被认作 PICO 串流实测。
4. **自由观察计划 `trials: []`**：填预期操作、事件类型、对象ID，点开始人工试次，再戴头显操作。结束后可批注；确实做过动作但未触发时才勾“操作者确认动作做过但未触发”。自动计划则跟随头显下方的轻量文字提示，准备期不计入测试窗口。
5. 点“结束实验并写摘要”。原始目录为 `persistentDataPath/Diagnostics/experiments/<唯一ID>/`。需要重试时点“读取计划并开始新实验”，保留上一轮完整记录。
6. 停止实验后导出。以下命令在 PICO 工程根目录执行，路径按窗口实际显示填写：

```powershell
python Tools/Experiments/export_experiment.py "<本机实验目录>" "D:/UnityProjects/NarutoVR-PICO/Tools/Validation/Evidence/本次导出" --allow-root "D:/UnityProjects/NarutoVR-PICO/Logs"
```

导出目录必须不存在，避免覆盖证据。`--allow-root` 只授权读取现有日志，不在来源目录写入。先结束实验再导出；导出活动文件只是当时的快照，尾部未写完整的行会保留并标为恢复警告。

## 原生游戏 APK：交采集负责人执行

本会话不占 ADB 或前台头显。以下为操作契约，必须由唯一设备操作会话确认设备序列号、当前安装包和构建版本后执行。**不能用这段操作替换正在录制的独立采集会话。**

构建游戏时 `ExperimentBuildStamp` 自动写工作树指纹进 Resources；运行记录还带 `Application.buildGUID`、应用版本、包名和 Unity 版本。发布时另保存 APK SHA-256。该指纹覆盖脚本、ScriptableObjects、Scene、ProjectSettings、Packages 中不大于32MB的文件，不是所有美术资产哈希。

1. 安装包含本轮代码的游戏包，正常授权并退出；确认 `Application.identifier`（当前预期 `com.narutovr.pico.dev`，以实际包为准）。
2. 将示例另存为此次专用计划，`enabled=true`，同一批次沿用PC的 batchId；只留下当前场景确实可做的试次。设备显示的“现在测试”才是计时开始。
3. 将计划推到设备本机目录，然后启动应用。示例：

```powershell
$serial = '<由采集会话确认的序列号>'
$package = 'com.narutovr.pico.dev'
adb -s $serial shell mkdir -p "/sdcard/Android/data/$package/files"
adb -s $serial push '<本次启用的experiment-plan.json>' "/sdcard/Android/data/$package/files/experiment-plan.json"
```

4. 做完自动计划后提示“实验已结束”。中途进入后台或退出会保存 `interrupted`；恢复应用不会悄悄续接原试次，重新启动应用形成新ID。权限弹窗导致暂停时先完成授权，再重启做正式实验。
5. 按实际包名拉回整个 files，可保留骨骼及施法引用；目标目录放本工程下：

```powershell
adb -s $serial pull "/sdcard/Android/data/$package/files" 'D:/UnityProjects/NarutoVR-PICO/Library/ExperimentPull1128/files'
python Tools/Experiments/export_experiment.py 'Library/ExperimentPull1128/files/Diagnostics/experiments/<ID>' 'Tools/Validation/Evidence/<新的导出目录>' --persistent-root 'Library/ExperimentPull1128/files'
```

不再需要诊断时将同路径计划改成 `enabled=false` 并推回。主机和头显各写自己的 persistentDataPath，不依赖网络转发，不共用时钟。

## 现有独立采集：无需新游戏包即可关联

当前权威字段见 [采集契约](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/export-contract.json)。按 `sessionId（原目录名）+ round + trial + attempt` 区分重试；导出器读取 session 声明的试次、`protocolVersion`、事件的 `trialKind/phase`，没有写死30或33。

- 旧版30试次照常读，缺失的协议/来源字段保留 unknown。
- v2 的33试次、147阶段窗、第三轮11次由采集会话声明；新增 `heng-covered-entry` 的 `PreCover/CoveredEnter/CoveredHold` 等阶段直接保留，不当成未知错误，也不改写为旧标准阶段。
- 原始帧与特征帧在同一尝试内按 `time + left/right.version` 对应。`observedAt`、`fresh` 可区分陈旧骨骼；UTC用于定位，时间差使用该应用的单调时钟。不同应用的 realtime 数字不可相减。
- cue 只证明给过提示；`trial-complete` 证明采集流程结束，**不证明玩家动作执行正确或游戏识别通过**。`rows=0` 单列 capture-no-samples，`aborted-*` 单列 interrupted。
- 原始完整性继续用采集会话的 `verify_capture.py` 验证，通用导出器不代替该检查，不重复推断左右手关节有效率。

把原 `native-...` 目录名完整拉回后，可单独生成实验索引：

```powershell
python Tools/Experiments/export_experiment.py 'Library/SealCalibration1128/Received/<原session目录>' 'Tools/Validation/Evidence/<新的采集索引>' --batch-id 'PICO-1128-A'
```

若已有通用游戏实验，导出时追加 `--capture-session '<原session目录>'`（可多次）关联同批数据。原生记录不会被改写成游戏中的成功施法事件。

视频优先利用已有可见提示，不要求更换采集包。在录像上找到某一次“现在摆出/保持/松开”，记视频秒数与 `events.jsonl` 对应的**原始行号**，写锚点JSON数组：

```json
[{"sessionId":"native-原目录名","eventLine":12,"videoSeconds":35.4,"video":"本次录像.mp4"}]
```

导出时加 `--video-anchors '<锚点.json>'`。事件ID为 `sessionId:events:原始行号`；`videoTimeline` 给出各事件的预计视频位置。此为人工对齐，不是帧级同步；显示刷新、掉帧、剪辑和录像时钟漂移会有误差，长视频宜分段建立锚点。录像本体不自动复制。

## 看什么文件、如何解释

| 文件/字段 | 用途 |
|---|---|
| manifest.json | 初始场景、计划、运行端证据、版本、配置关联；PC启动时XR尚未有效不代表后续没有串流 |
| timeline.jsonl | seq、trial、UTC、本进程 time/receivedAt、输入/门控/事件及来源key；`xr-provenance`记录后来设备变化 |
| trials.jsonl / summary.md | 原始逐次结论、预期、观察样本数、匹配数、提示后首个事件耗时 |
| snapshots/ | 内容SHA-256去重的技能/效果/印配置；编辑器现有画符拒识快照有更新时保存一份 |
| links.jsonl | 已有 skill-casts、骨骼、配置引用；不会伪造不存在的文件 |
| closed.json | 正常提交的终止原因。缺少它表示未封口，可能仍在运行或异常退出 |
| 导出 README.md / trials.csv / export.json | 可直接读的摘要、逐次表、来源/缺失/采集尝试/可选视频定位 |
| capture-trials.csv | 独立采集包逐轮/试次/重试、阶段、样本计数与中断结果；不等于识别评估 |
| sha256.json | 本次实际拷出的字节哈希；保留原始文件，不修补原始尾部 |

结果含义：

- `observed`：预期事件出现，可能仅成印，不是技能最终伤害成功。
- `unknown-not-observed`：有观察采样，但窗口内没有观察到预期事件；不等于玩家确实执行而失败。
- `no-samples`：试次没有观察心跳样本。追踪帧缺失另看 `hand-validity=no-frame` 或 tracked/fresh，不能将心跳样本数当骨骼帧数。
- `operator-not-triggered`：操作者明确确认未触发，保留批注。
- `interrupted`：暂停、退出、上限或恢复时未找到已提交结果；未知耗时不填0冒充完成。

`firstMatchLatency` 从试次提示算起，包含人反应和保持时间；它不是算法推理耗时。迟到事件保留原time和接收时间，历史事件或自动试次截止后的事件不命中当前试次。中途开启实验从现有施法文件的当前末尾接入，避免重放旧日志；`trace-attached`记录跳过字节数，原件仍完整关联。日志生产者还未Flush的最后一段可能来不及进入自动结果；原skill-casts导出后可复核，所以不把自动缺失升级为失败。

## 建议预期事件与范围

| 目的 | expectedKind | expectedId | 同看哪些证据 |
|---|---|---|---|
| 衡、律、规成印 | seal-confirmed | 完整印名 | seal-score / seal-state / hand-validity，含分数、覆盖率和拒绝原因 |
| 技能被接受 | activation_accepted | skillId；不知道先留空 | skill-gates＋既有施法链路；接受不等于命中 |
| 剧情画符 | glyph-success-visible | 空（任一板） | glyph-state、glyph-pen、lastScore/status；轮询可能漏掉很短的成功显示 |
| 通路生长 | passage-grown | 空 | passage-state进度；不将道路生长推断为玩家已走过 |
| 二章接敌 | enemy-first-detected | 空 | enemy-state含探测原因/目标/行为 |
| 遇障 | 自由观察或批注 | 空 | nav path状态、pending、remaining、speed、desired、位置；静止不直接判定卡死 |

没有独立画符精确完成事件时使用观察状态，**不替玩法添加成功回调**。目前低频状态观察无法证明每一次短暂接触、每帧骨骼或所有导航碰撞。

## 运行端证据与性能

Android真实平台加设备model中的PICO信息记 pico-native；无法证明品牌则 android-native-unverified。PC报告有效PICO头显时记 pc-pico-xr；型号未知记 pc-xr-unverified。没有有效XR观测的编辑器记 desktop-play-no-xr-observed，后续变化在时间线中保留。**这些都不能证明用户佩戴。**

传输默认 unknown。`declaredTransport` 和 `provenanceEvidence` 是操作者说明，独立保存；不会把 SteamVR/OpenXR 名称或一个桌面进程当作USB/无线串流已建立的证明。原生本地运行可标 local-native。

默认不开启。开启后默认2Hz采样，最高5Hz，最多30分钟（可配1–120）、8MB（1–64MB）、256试次、256快照、8192个来源事件key、32个施法文件尾读器；单次每个尾读最多128KB，定期Flush。达到上限写中断原因后停止，不阻断玩法。实验根目录超过512MB或20000文件拒绝新实验，要求先导出并由人清理，不自动删除旧证据。骨骼/施法原件维持原系统容量策略；导出默认总复制上限512MB，跳过项明确列出。

## 本轮验证边界

- 全部当前Runtime源码：Android条件与Unity Editor条件编译通过；独立编辑器入口编译通过。既有其他模块警告记录在证据中，本任务未改它们。
- Unity 6000.3.10f1 隔离项目实际运行日志写盘/去重/截止边界/重试/中断/容量/I/O/增量尾读21项检查；PC和Android目录是**模拟契约**，不是设备执行。
- Python导出8组检查：恢复、去重、路径映射、容量、unknown、原生尝试、旧/新协议动态读取、视频锚点。
- 与采集会话生成的真实文件结构联调：其旧30与新33试次**合成输入**数据均可索引，原件哈希保留，无导出缺失警告；这些仍不是真人数据。
- 本轮未控制头显，未安装游戏APK，未做真实串流佩戴；这些由采集会话统一安排。示例日志的 evidenceLevel 明确写 contract-simulation-in-unity-editor，不能拿去统计准确率。

复现：`python Tools/Experiments/compile_checks.py`、`python Tools/Experiments/run_contract_checks.py`、`python Tools/Experiments/test_export.py`。编译脚本依赖本工程已有Unity Bee引用缓存；隔离Unity只在本工程Library内生成文件。
