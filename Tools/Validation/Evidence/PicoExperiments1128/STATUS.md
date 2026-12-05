# PICO 实验日志交付状态

任务：PICO-EXPERIMENT-LOGGING-1128。实现版本 `pico-experiments-v1`。唯一写入工程 `D:/UnityProjects/NarutoVR-PICO`；未操作ADB、前台头显或Quest工程。

## 给总调度的采前结论

已核现路径的采集 `export-contract.json`（v2）及 `SealCalibrationSession.cs`。保留原session目录作为sessionId，round/trial/attempt作为尝试键；原始帧与特征帧按同一尝试的time、左右version对应；UTC与单调时钟各保留。没有发现必须在录制前补上的不可逆原始字段缺口。

新33试次、147窗与旧30试次均动态读，不强依赖固定阶段列表。视频复用现有可见提示，以 `sessionId:events:原始行号` 加人工视频秒数作锚点。无需为通用日志更换独立采集包。

用户现在录矩印模板与准印模板时属于 template-fitting，不能当独立评估。后续另开采集才标evaluation-candidate；原session、attempt和文件SHA-256永久追溯，导出不会证明独立性或把unknown升级为实测成功。

## 已实现与验证

- 新增独立观察器、日志写盘层、无交互提示、PC入口、构建指纹；未修改既有识印、施法、剧情或敌人业务代码。
- 默认关闭；本机persistentDataPath写入；自动/人工试次、批注、门控原因、配置快照、动态XR证据、逐次摘要；暂停/退出/上限保留中断。
- 复用skill-casts与骨骼原件；读取现有编辑器画符拒识快照；原生缺少该拒识器时如实只记录状态，不伪装有完整原始笔迹。
- 当前Runtime源码的Android与Editor条件分支编译通过，新增编辑器入口编译通过。此前缓存依赖过期导致的编译失败由测试工具先重编Core/Persistence解决，未修改其他人的业务代码。
- Unity隔离21项通过；Python导出8组通过。见 `contracts/unity-contract-results.txt`、`export-tests.txt`、编译txt和 `implementation.json`。
- 两份可读示例见 `implementation.json` 的 examples；明确标为合成契约，非真人、非APK、非串流。真实桌面游戏实录、包内验证、真正佩戴均未在本任务执行。

## 总调度验收与接续

1. 复核 `docs/guides/PICO_EXPERIMENT_LOGGING_ZH.md` 的PC和APK流程。通用游戏观察器须随下一游戏包构建，不能用于声称旧安装包已有日志功能。
2. 当前独立采集包数据拉回后，直接运行 `export_experiment.py <session目录> <新导出目录> --batch-id <本批次>`，可追加 `--data-role template-fitting` 或 `evaluation-candidate`。先跑采集端的原始完整性校验。
3. 游戏真机阶段由唯一采集会话按指南安排ADB推计划、拉files与录像；本实现不占设备。PC、设备日志各记本机路径，不依赖网络日志服务器。
4. Windows Unity长路径仍受运行时限制：本轮在269字符测试路径复现失败并确认记录器安全停止，改用短隔离路径后21项通过。正式实验使用本机默认persistentDataPath；若改成很长路径，先验证，不隐瞒I/O失败。

本任务按已读 multi-agent-router 的子任务规则独立完成，未再次委派或调用其他账号。


## 三人关联增量（2026-11-29T00:05:16.864856+08:00）

唯一现场入口为采集方wearer_session.py bind/finish。participant_manifest.py derive自动读取回执并加入冻结模板/导出哈希；不要重复绑人。P01/P02/P03当前全体未录；7组合成映射检查、8组导出回归通过，require-collected正确返回2。说明见docs/guides/PICO_PARTICIPANT_MAPPING_ZH.md；本次文件指纹见participant-delivery.json。未操作设备、App或模板资产。


## 负例接收与正式版本衔接（2026-11-29T00:41:18.056511+08:00）

PICO-NEGATIVE-INGEST-1129完成。只从选定Index/reviewed与批注SHA接收eligibleInterval，输出negative-eligible-intervals.csv；原目录不能作误报分母。7+7+8组检查通过，1.8秒示例明确合成。正式后处理复用采集方六候选templates-baba58dc，五印提示不等于只有五个识别候选；采集APK身份独立。未接设备、未改App。交付与限制见negative-ingest-acceptance.json、negative-ingest-delivery.json。采前占位仍三人未录；现场只绑定一次，采后derive读取原回执。
