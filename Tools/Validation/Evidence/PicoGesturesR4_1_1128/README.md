# PICO R4.1 干粮增补联合包

2026-11-28T15:30:27+08:00，Unity 6000.3.10f1 Development，com.narutovr.pico.dev，Android ARM64，60 Hz。成品 NarutoVR-PICO-Gestures-R4.1-Combined-2cf8e66.apk，447953135 字节，SHA-256 194a62afd5468e3322dbff52a75f6cf65fadb44a71c2f3b67769bcde0bd5f9a0。R4 基线 APK 指纹 f52d93b9df66fdbd72e24ce973c36c2781feb901a5b4b27eb48b84bc092ab84e，验签一致。第一次原生编译从 Unity 缓存继承旧路径，在 R4 临时导出目录生成两份调试符号。已隔离 R4.1 的原生与打包中间件缓存后重编，R4 七十项源码及成品指纹一致。

PICO 已明确取出的一块干粮由拿饼手独立完成进食。仅持袋手的短时遮挡不再取消嘴部停留，仍需稳定的新鲜拿饼观测与同一通道。取新饼依旧要求袋手可用，明确放袋及吃饼手失追时会阻止结算。Quest 保留原双手条件。

- [R4 旧版实物红测](干粮旧红.txt)、[R4.1 合包前独立复验](干粮合包前复验.txt)与[复验脚本](RationPickupChecks.cs)。
- [单文件补丁](pico-R4-to-R4.1-ration.patch)、[前后 SHA-256](apply-manifest.json)及[前后源码归档](r41-source-replay.zip)及[归档重放回读](source-replay-check.txt)。合并后完整工程在 D:/Temp/PicoGesturesFull1128/R41Build/Project。
- [七十项打包输入](r41-input-sha256.txt)、[三章回归与打包资产](r41-build-readback.txt)、[成品验签和增量标识](r41-apk-readback.txt)和[R4 的 A+B 共同证据](../PicoGesturesR4_1128/README.md)。

监督会话写入的正式供给脚本与 R4.1 源码指纹一致。 合包会话只写证据和 APK。测试输入在禁 XR 的同章副本回放。未安装新包，实际佩戴与头显追踪待统一验收。
