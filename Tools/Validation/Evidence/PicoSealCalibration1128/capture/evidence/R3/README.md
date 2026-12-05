# PICO 五印采集器 R3

11 月 29 日 01:06（北京时间），PICO A9210 已安装 `com.narutovr.pico.sealcapture` 1.2.0（3）。从头显读回的 base.apk 与签发文件 SHA-256 相同，均为 `41119c9606d92168232accc7a9ef6ac63a2346efc65846fadb82bb5feb5c3b4a`。[安全升级与原始文件回读](installed.json) · [签名](signature.txt) · [构建输入](build-summary.json)

| 现场问题 | 核验与证据 |
| --- | --- |
| 怎样看着图跟做？ | 正印起形和保持时，文字旁出现该印手形。准备时标明“下一动作”。先遮再摆要等到起形才显示衡印；自然张手、握拳、指地和松开清图。五印和跨试次共 19 张实际 Unity 相机截图。[画面与投影检查](visual/README.md) · [照片和骨骼图来源](../../plans/现场手形/来源.md) |
| P01 已经做了哪些？ | R2 原场 `native-20261128-164535-f1f2c1f6` 的 1～3 项完整，三项分别有 352、396、321 行原始采样。第 4 项第一次尝试暂停，30 行保留。升级前后 10 个原文件逐一相同，共 28,756,407 字节。原试次完成事件的有效数沿用最后一个 Exit 窗口的计数；整次有效数要逐窗或用原始行计算。[保护快照](p01-baseline.json) · [安装回执与新旧链接键](installed.json) |
| 怎样续场、换人？ | 同一个 P01 保留原来的计划、顺序和留出轮。新段独立起钟并生成 sessionId，首项 4/45、attempt 2。真实物理 ID 在打开应用时产生。两段的 45 个原序号全部闭合且结束事件已落盘后，监督等待 30 秒，发起 P02；P03 完成即截止。[监督现场状态](../../../../../../../Library/SealCalibration1128/ThreeWearers/Supervisor/state.json) · [跨场回归](split-host-check.json) |
| 如何回放？ | 段内 `events.jsonl` 的 cue 与 phase-end 记录 `guideVisible`、`guideKey`，按各物理段自己的单调时钟对齐。P01 的 `segment.json` 关联父会话与其 SHA。最终封存在工程 `Library/SealCalibration1128/ThreeWearers/Five/<sessionId>`；逻辑收据是 `Index/receipts/<父sessionId>.json`，以 `parts` 记录两段和原试次号。佩戴者是否当时看见图片需另行观察。 |

隔离 Unity Play 跑完五印 45 次和 195 个提示窗，第三轮 15 次留出。另起进程以模拟旧版三项完结的样本验证续场。设备实装只证明头显已收到同一 APK；真实的双眼可读性和三位佩戴者的结果按现场记录登记。[全程写盘](disk-smoke-summary.json) · [分段续录](continuation.json) · [六种观察状态](provider-wire.json) · [现场操作](../../plans/三人五印现场操作.md)
