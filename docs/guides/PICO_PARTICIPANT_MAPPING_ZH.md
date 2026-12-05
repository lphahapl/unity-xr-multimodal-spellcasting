# P01 / P02 / P03：采集、模板版本与录像对应

2026-11-29更新。不改采集App；沿用现有日志、导出器和原始trial key。**当前三位全体未录，不能填造session ID或宣称验证了三人的识别效果。**

- [采前占位清单](../../Tools/Validation/Evidence/PicoExperiments1128/participants/participants.json)：P01/P02/P03均为not-recorded，session列表为空；已引用采集方正式六候选冻结版本（五印提示＋绳印竞争候选）。采后自动派生新清单，不在此手工再绑人。
- [格式示例](../../Tools/Experiments/participants.example.json)：example=true，明确不是已采集数据。
- [总日志与导出流程](PICO_EXPERIMENT_LOGGING_ZH.md)：原始完整性先使用采集负责人提供的verify_capture.py，本页只增加人的对应关系和文件版本校验。

**唯一现场登记入口是 [wearer_session.py bind/finish](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/plans/wearer_session.py)**。其Index回执决定人和session；本工具只派生模板/导出/录像对应，并检查是否一致。不要在两个地方手工登记佩戴者。

## 开始采集前

1. 现场负责人给每位分配P01/P02/P03，不写真实姓名。不默认正在录模板的人就是P01。
2. 完成矩印、准印的模板录制和保存后再冻结评估模板。每次改权重、阈值或模板内容都生成新版本；别用文件名“最终版”代替内容指纹。
3. 后续需要另冻版本时，在工程根目录执行下列示例；本次已冻结的正式版本见下节，不必重复冻结：

```powershell
python Tools/Experiments/participant_manifest.py freeze Tools/Validation/Evidence/PicoExperiments1128/participants/templates-T01 --template 衡印 'Assets/ScriptableObjects/手印识别配置/衡印.asset' --template 律印 'Assets/ScriptableObjects/手印识别配置/律印.asset' --template 规印 'Assets/ScriptableObjects/手印识别配置/规印.asset' --template 矩印 'Assets/ScriptableObjects/手印识别配置/矩印.asset' --template 准印 'Assets/ScriptableObjects/手印识别配置/准印.asset' --template 绳印 'Assets/ScriptableObjects/手印识别配置/绳印.asset'
```

工具复制SO和现有meta，生成基于内容的 `templateVersionId`、`templates.json` 及其SHA-256。后面的derive只需接收这份templates.json，自动登记版本。目标目录已存在会拒绝覆盖，重录/改参后用T02等新目录。文件冻结不等于证明设备包内用了这些参数。

独立原生采集包主要记录原始骨骼，不能说它现场用某模板“识别通过”。后处理采用冻结模板时用 `templateUse=offline-replay`。参与拟合的模板录制源用 `fitting-source`＋`dataRole=template-fitting`；后续另采数据才能声明 `evaluation-candidate`，其独立性仍需审阅拟合数据来源。

### 已发布的五印版本与采集包分别记账

采集方已发布[六候选 templates.json](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R2/replay-templates/templates.json)，正式后处理直接复用它：提示五印，识别比较还包含绳印，版本 `templates-baba58dc…`。我们已逐项核对十二个资产/meta及[发布关联回执](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R2/five-replay-version.json)中的publication SHA；矩印 `1255b870…`、准印 `a8d4ab5f…` 一致。早先的[published-five快照](../../Tools/Validation/Evidence/PicoExperiments1128/participants/published-five-1129/templates.json)永久保留作历史文件证据，不用于冒充六候选比较。以上均不是佩戴测试结果。

采集方现有六候选manifest未内嵌publication字段，通用逐试次报告仍会将该字段记为unknown，不能从文件名猜。已核实的发布关联以原回执及[本次入口验收](../../Tools/Validation/Evidence/PicoExperiments1128/negative-ingest-acceptance.json)为证；模板逐文件SHA照常写入每次报告。

之后冻结正式发布版时，在freeze命令追加 `--publication '<正式publication.json>'`，若SO或相关meta与发布摘要不符会拒绝成版。运行报告的 `templateIdentity` 保存发布清单和各印SHA；`captureIdentity` 单独记录原session的包名、appVersion、build、平台。APK的安装摘要应查[采集方装机回执](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R2/installed.json)，不能把模板SHA填作APK SHA。session本身不含APK字节摘要时，报告明确保留unknown，不从初标发布记录推断APK已重建。

## 每个人都这样做

1. 按采集方[三人五印现场操作](../../Tools/Validation/Evidence/PicoSealCalibration1128/capture/plans/三人五印现场操作.md)从本次真实WAIT取得sessionId，执行一次 `wearer_session.py bind P01 five <id>`。一次session只允许一人；换人按原流程重新启动。保留原native目录名。补充反例用原入口的negative角色，不改标签。
2. 唯一设备操作会话拉回原目录并执行 `wearer_session.py finish <原目录>`。回执位于 `Library/SealCalibration1128/ThreeWearers/Index/receipts/<id>.json`。然后用已有导出器生成新目录：

```powershell
python Tools/Experiments/export_experiment.py 'Library/SealCalibration1128/Received/<原session目录>' 'Tools/Validation/Evidence/PicoExperiments1128/participants/P01-export-01' --batch-id PICO-PARTICIPANTS-1128 --data-role evaluation-candidate
```

3. 以回执自动派生清单。下面是**命令格式示例，尚无真实id**：

```powershell
python Tools/Experiments/participant_manifest.py derive Tools/Validation/Evidence/PicoExperiments1128/participants/derived-01 --receipt 'Library/SealCalibration1128/ThreeWearers/Index/receipts/<id>.json' --export 'Tools/Validation/Evidence/PicoExperiments1128/participants/P01-export-01/export.json' --templates 'Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R2/replay-templates/templates.json'
```

三人的回执收齐后，在同一条命令重复添加三组 `--receipt` 和 `--export`，使用新的输出目录。程序只从回执读取wearer/sessionId，自动匹配导出并填哈希，无需再输入P01/P02/P03。反例回执也可一并传入；保留其场外动作意图和实际动作未知状态，只进入negative-analysis，不混入正例正确率。

派生文件位于输出目录的participants.json，含bind、finish、session/events及导出内容的哈希校验关系。后续只补videos等元数据，不手工改participantId/sessionId；一旦与回执冲突会拒绝。人员归属仍是现场声明，日志不能猜人。若一个session实际换过人，不硬拆分冒充可靠归属，由负责人标记混合来源并另录。

## 补充负例：只接收已复核的有效区间

negative目录、finish结构收件以及屏显目标都**不能作为误报分母**。按采集方操作单做观察批注，并运行其 `wearer_session.py review`。然后派生时显式追加：

```powershell
--reviewed 'Library/SealCalibration1128/ThreeWearers/Index/reviewed/<原id>-<批注SHA>.json' --observations '<该SHA对应的批注原件.json>'
```

仍同时提供原Index/receipts回执；reviewed不能替代原收件。一个session只选一个批注版本，不自动取最新，也不叠加多个修订。检查文件路径、reviewed摘要、其指定批注SHA、原保持窗与cue/phase-end后，仅允许 `eligibleNegative=true` 的 `eligibleInterval`。范围必须和批注区间一致且位于原保持窗内。标准准印正例、other、unknown、未批注和旧版口令全部不计入。

验收输出的 `negative-eligible-intervals.csv` 是误报统计唯一候选区间表，每行保留原session/round/trial/attempt、模板版本、用途、批注SHA及精确start/end。没有复核或没有有效片段时只有表头；不得用整个negative目录或通用capture-trials.csv的时长替代。按人、模板版本、用途和合成标记分组，不混用拟合、开发和独立候选数据。当前工具仅给出合格暴露区间，不生成误报率；分子还需同一冻结识别器在这些区间内的事件。报告有校验错误时清空可用区间，合成示例永不标为可用于真人统计。

统计采用原session单调时钟的半开区间 `[start,end)`（`time >= start && time < end`），防止相邻区间边界重复计事件；不同session的时间不可混为一个时间轴。

同一人在同session内重试仍保留 `sessionId + round + trial + attempt`。重启应用后是新session，在同一人的sessions清单追加一项，不替换旧session。导出器保留失败、中断、无样本与未知；本工具只在原key前附加participantId和模板版本，不重排试次、不合并“同一个印”的所有尝试。

采前清单已登记[三人验收方案](../../Tools/Validation/Evidence/PicoSealCalibration1128/三人手印验收.md)的留出规则：P01/P02末轮及P03整场封存。派生报告使用finish的sealedRounds，并分开保留原事件 `sourceSplit` 与外置 `evaluationPartition`，不会把P03前两轮原有development标签改写掉。完整五印计划按session声明读取；收件是否已完成以采集方all45Closed为准。若查看封存结果再改参数，重新派生时用 `--data-role development`，保留旧清单，不继续声称数据独立。

## 录像如何关联

录像是可选项。沿用日志指南的锚点JSON，仍用原 `sessionId/eventLine/videoSeconds`。有文件才在对应session的 `videos` 添加以下**格式示例**：

```json
{
  "path": "<录像文件>",
  "sha256": "<录像SHA-256>",
  "anchorsPath": "<原视频锚点JSON>",
  "anchorsSha256": "<锚点JSON的SHA-256>"
}
```

校验会把事件行还原为原round/trial/attempt，不让重试2的录像锚点挂到重试1。某个尝试没有自己的锚点时写 `no-anchor-for-this-attempt`，没有录像时写 `not-provided`；不会因为本session有一段录像就宣称全部尝试都有视频证据。要按一次锚点估算其他事件的视频位置，继续用已有导出器的 `--video-anchors`，那是有误差的相对对齐。

录像路径相对派生participants.json所在目录（也可用绝对路径）。SHA-256可用 `(Get-FileHash -Algorithm SHA256 '<文件>').Hash.ToLowerInvariant()` 获取。

## 离线验收

```powershell
python Tools/Experiments/participant_manifest.py validate Tools/Validation/Evidence/PicoExperiments1128/participants/derived-01/participants.json Tools/Validation/Evidence/PicoExperiments1128/participants/check-01 --require-collected
```

输出目录必须是新目录。结果包括：

- `mapping-input.json`：本次对应清单原件。
- `mapping-report.json`：清单哈希、未录人员、逐尝试模板/用途/视频锚点及错误。
- `participant-trials.csv`：可直接查看每人每个原trial key的对应表。
- `negative-eligible-intervals.csv`：只有指定SHA复核认可的负例区间；空表不能报告“误报率0”。

退出码：0表示映射文件检查通过；1表示文件/版本/对应关系错误；指定 `--require-collected` 时，尚未录齐或仅示例返回2。**即使返回0，也不等于认可佩戴者真实身份、动作做对或识别准确率。**

拒绝的情况包括：同一session重复分人、同一原始骨骼文件换名后分给另一人、模板/原始文件/录像哈希不符、拟合源改标独立评估、录像锚点引用另一session或不存在的事件。原始数据来源不确定时保留unknown，不从匿名清单补造设备或传输证据。

本轮只执行合成数据检查和三人未录清单校验；没有人员真实录音、骨骼或录像。未动App、ADB、SO或场景。
