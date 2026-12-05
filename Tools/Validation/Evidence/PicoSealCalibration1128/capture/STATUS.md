# PICO 结印采集状态

**第三位 P03 的正式场已导入并整体封存。** 9,306 件原始文件已从头显逐项核回，45 项完成、零重试。较早的一次准备页开启为独立未绑定目录。此次仅核验文件与时钟。受试者经历和冻结前记录见 [P03 收件](../../../../../Library/SealCalibration1128/ThreeWearers/P03Review/README.md)。

### P02 导入时记录

**第二位 P02 已完成并导入。** 11 月 29 日 02:19:47（北京时间）结束，45 项全部完成，9,712 个文件与设备逐份匹配。P01、P02 分开登记。P03 尚未分配。两次自动重试及时间覆盖见 [P02 收件](../../../../../Library/SealCalibration1128/ThreeWearers/P02Review/README.md)。

### R4 短测记录

**R4 前置彩色相机与真实双手的 12 秒同录已在 A9210 通过。** 正式五印配置已核回，短测时有 121 帧落在动作窗口。上一位 P01 已完成 45 项。P01 的短测已保存并退出。下一位可在头显应用库离线打开「PICO 结印采集」，看到 1 / 45 后准备双手入镜。[实机验证与文件位置](evidence/R4/README.md) · [P01 正式收件](../../../../../Library/SealCalibration1128/ThreeWearers/P01Review/README.md)

### R3 历史记录

**带图版 R3 已于 11 月 29 日 01:06（北京时间）装入 PICO A9210。第一位可以打开「PICO 结印采集」继续。** 头显回读 1.2.0（3），APK 摘要与签包一致。P01 原场前三项完成，第 4 项第一次尝试中途暂停。升级前后十个原始文件逐个摘要相同。打开后按原计划从第 4 项的第二次尝试续录。第 4 项是自然张手，第 5 项是律印。当前进度见[现场监督](../../../../../Library/SealCalibration1128/ThreeWearers/Supervisor/state.json)。[设备回执](evidence/R3/installed.json) · [界面截图](evidence/R3/visual/README.md) · [现场操作单](plans/三人五印现场操作.md)

### R2 历史记录

**R2 已安装并核回，真人采集待现场开始。** 2026-11-28 23:47（北京时间），PICO A9210 上的独立采集器已由 1.0.0 升至 1.1.0 (2)。安装前后头显均处于休眠，应用没有启动。设备 base.apk 和本地 APK 的 SHA-256 均为 `6b7353f788eadb481bbd7528127b4221dfe1c5bbe0c165cd94141926c89daaca`。[机内版本和摘要](evidence/R2/installed.json) · [签名与包内核验](evidence/R2/apk-readback.json)

三人评测使用同一份[五印现场配置](plans/五印三人.json)，每人独立开一场。采集器在每个新进程启动时读取活动配置，现场人员先读本场 session.json 核对五印，再确认首个试次显示 1 / 45。2026-11-29 00:22（北京时间）已在休眠的 A9210 上部署五印，机内活动配置 SHA-256 为 `61d6692665c2d61a328391daaab1f0dab96a8598ab4cd50b410f0c78134db87e`，已逐项读回五个印名。矩准初标已通过；已通知 P01 佩戴后先保持单手在视野外。收件程序等待实际 WAIT 的 sessionId。[设备五印回执](evidence/R2/five-plan-device.json)[三人现场操作单](plans/三人五印现场操作.md)

三印默认每场 33 次、147 段；单独补矩准为 24 次。此前 23:34 的 ADB 空列表是安装前的设备状态。[当时设备查询](evidence/R2/device-state.json) · [三印写盘](evidence/R2/disk-smoke-summary.json) · [矩准补测](evidence/R2/optional-plan.json)

五印活动配置的机内 SHA、R2 实装 SHA 与正式离线回放模板 SHA 已分别固定。[回放版本](evidence/R2/five-replay-version.json)

三人换人监督已在后台就绪。每场 45 次完成且结束日志写入后等待 30 秒，再启动下一场；P03 结束后停止。图库图示已经写入设备并登记到 MediaStore。[三人操作及图示](plans/三人五印现场操作.md) · [设备图库](evidence/R2/on-device-guide.json)

11 月 29 日 00:44（北京时间）现场快照：A9210 已从 ADB 列表消失，P01 尚无 WAIT；监督及归档进程保留待机。接回 USB 调试后以[实时监督状态](../../../../../Library/SealCalibration1128/ThreeWearers/Supervisor/state.json)和[现场事件](../../../../../Library/SealCalibration1128/ThreeWearers/Supervisor/events.jsonl)为准。

## 旧版安装记录

以下是 v1 的历史现场记录。当时的佩戴提示已撤回。

23:02（北京时间）独立原生包已签名并安装到 PICO A9210，设备读回 SHA-256 为 `235bcb3acb41d835593105441b4241d1e9215dc0b845b6a57d8b1b7af2d953a6`，和本地 APK 完全一致。包名 `com.narutovr.pico.sealcapture`。原游戏 R4.1 独立保留。两次启动请求被 PICO 系统暂缓，23:04 系统日志记录 `checkAppSwitchAllowed … allowed : false`，前台列有 `com.pvr.seethrough.setting`。已通知佩戴者唤醒头显，系统提示时完成空间确认，再进入「PICO 结印采集」。当前尚未收到采集应用 WAIT 或真人关节数据。

玩家在旧游戏中无需先做动作。现场开始信号为独立应用显示“现在摆出”，结束为“三轮采集已保存”。[安装、起动与回收命令](README.md) · [设备回读](evidence/adb-before.json) · [旧包内场景与诊断](evidence/R41-capability.json)
