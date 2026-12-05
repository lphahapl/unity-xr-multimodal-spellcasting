# PICO R4 手势联合包

2026-11-28T14:55:49+08:00，Unity 6000.3.10f1 Development。应用 com.narutovr.pico.dev，Android ARM64，60 Hz。成品 NarutoVR-PICO-Gestures-R4-Combined-2cf8e66.apk，447950015 字节，SHA-256 f52d93b9df66fdbd72e24ce973c36c2781feb901a5b4b27eb48b84bc092ab84e。与 R3 同签名。R3 的 APK 指纹为 c84cee254fe22f01d9d0bc10b64d3f819e17fa59fb188bd91c0131059f58de88。

R4 从已安装的 R3 构建快照复制。A 与 B 的二十个文件无路径重叠，在 R4 隔离副本实际使用合并补丁，逐字节读取候选，并做逆向补丁检查。可运行的合并源码位置为 D:/Temp/PicoGesturesFull1128/R4/Project。构建清单包含七十路输入。合包会话写入证据、交接记录与 APK。监督会话已单独合入正式 PICO 源码，并回读 70 项构建输入。Android 编译重置了携带旧绝对路径的隔离 IL2CPP 缓存，已重新确认 R3 的 56 路源码和成品指纹。

## 重放和审查

- [A+B 合并补丁](pico-gestures-R3-to-R4-A-B.patch)、[A 补丁](pico-gestures-R3-to-R4-A.patch)、[B 补丁](pico-gestures-R3-to-R4-B.patch)、[目标文件前后 SHA-256](apply-manifest.json)和[源码归档重放回读](source-replay-check.txt)。
- [前后源码与补丁归档](r4-source-replay.zip)包含相同二十路径的 R3 和 R4 原文件。Windows 重放时使用 git -c core.autocrlf=false -c core.whitespace=cr-at-eol apply --whitespace=nowarn，再核对清单指纹。补丁只需基线列表中的文件，完整项目可在 R3 快照复制后使用同一命令。
- [A 施法与导航审查](施法与导航审查.md)和[合并后 A 实测结果](merged-A-checks.txt)。包括部分掌指证据、飞炎段间/龙火靠嘴短遮挡、PICO 轨迹、Quest 对照及原效果。
- [B 交互审查](交互审查.md)、[墨规笔旧红](取笔旧红.txt)、[合并后取笔](merged-B-play/pico-gap.txt)、[干粮](merged-B-play/ration.txt)、[腕卡、通路、主榫和拉杆](merged-B-play/consumers.txt)、[铜叶双盘](merged-B-play/leaf.txt)及[原腕部检查](merged-B-play/wrist-edit.txt)。
- [七十项打包输入](r4-input-sha256.txt)、[R3 快跑及三章手模的构建复核](r4-build-readback.txt)、[成品包内代码及签名](r4-apk-readback.txt)、[衡印语音资源](r4-addressables.txt)。

所有回归在禁用桌面 XR 的副本中运行。Play 用实际章节、碰撞与原资源，输入由夹具回放。未安装 R4。PICO 的实际 EXT ready 张开帧、掌剑对位、遮挡手感、持续施法以及从新档到关卡终点仍待统一佩戴。
