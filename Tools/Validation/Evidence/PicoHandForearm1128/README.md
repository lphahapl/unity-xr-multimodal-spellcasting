# PICO 腕部显示回归

复核 APK 6ae6c092d125… 的庭院录屏。00:45.8–00:46.0 双手张开，十指可见，掌根和准望匣之间有明显空段。00:44 和 02:08 前后可见端盖。剑柄可见而手掌不清的帧缺少同步原生关节和渲染状态，无法由录像确定遮挡还是整手失追。

- [原始 PICO 录屏](D:/Temp/PicoGameplayReview1128/02.19.40.mp4)及[约 46 秒局部](pico-46s.png)
- [同姿态前后投影](同帧腕部修复对照.png)使用 Unity BakeMesh 实际蒙皮网格和统一比例。夹具来自 Quest 串流观测，图为桌面几何投影。
- [几何回归](forearm-geometry.txt)显示里端从腕后 18.73 mm 延至 150.73 mm。每手仍有 1616 顶点、2702 三角面、26 骨，几何焊接后无边界边或非流形边。两边采样均由原版到不了腕后 90 mm，变为新版经过 105 mm。
- [三章节 Play](desktop.txt)在 Unity 6000.3.10f1 隔离工程进行，零活动 XR。实际装载两网格。初始仅有腕点时保持隐藏，掌根有效、单指缺点时仍显示。人为遮掉中指远节十帧，骨段维持在 26.79 mm，独立食指位移 40.26 mm，丢点复现后约 60 ms 混回。单侧整手过期只隐藏该侧，原玩法组件仍启用。
- [正式工程读回 SHA-256](display-sha256.txt)记录从已验副本写入的七个文件。

手掌接口 PicoHandDisplay.TryGetPalmPose 使用显示更新相位的世界位姿。正向沿腕到指根，法向从食指与小指根计算。显示源过期或被隐藏时返回 false。用于可见握点对齐，剑击结算由武器负责人验证。腕匣触达、手模与真实手部的贴合及画面中剑手相对时序等 PICO 佩戴复测。

## Android 联合诊断包

2026-11-28T05:17:47+08:00，Unity 6000.3.10f1 Development，Android ARM64，包名 com.narutovr.pico.dev。成品 NarutoVR-PICO-UnityHands-R2-Combined-2cf8e66.apk，447946927 字节，SHA-256 55847db8852a1a666957d87ed4c30df9defc99227db190012a4db3335545db80。签名与上一支联合包一致，高频手追 manifest 值为 1。旧包指纹仍一致。

正式基线 2cf8e668a3f53cb1cd8e66391d50b969beea1993。隔离副本叠加七个前臂修复文件与经放行的十四个玩法文件，快照共逐项复核 55 路。正式玩法文件留在原工作树。Windows 的 Steam Link 配置只涉及 Standalone，Android 配置区单独比对一致。

- [55 路打包输入](combined-input-sha256.txt)、[14 项玩法清单](frozen-gameplay-manifest.json)、[玩法补丁](pico-combat.patch)
- [三章 Play 与 Unity 打包清单](combined-build-readback.txt)、[成品元数据与验签](combined-apk-readback.txt)、[衡印 Addressables 包内指向](combined-addressables.txt)
- [玩法验证记录](gameplay-play.txt)、[玩法交接及佩戴测试字段](玩法交接.md)

雷光剑显示在同一帧跟随掌位，命中由玩法样本结算。握拳、右腕闪避和两种衡印口令按原玩法会话的 Play 证据。单词与带停顿样本通过，连说无停顿的合成三词样本漏最后的「取消施法」。新 APK 尚待佩戴验证，Steam Link 实录属 PC 路线。
