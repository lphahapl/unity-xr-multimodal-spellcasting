# PICO R3 握拳转跑联合包

2026-11-28T05:45:17+08:00，Unity 6000.3.10f1 Development。包名 com.narutovr.pico.dev，Android ARM64，60 Hz。成品 NarutoVR-PICO-UnityHands-R3-Combined-2cf8e66.apk，452767802 字节，SHA-256 c84cee254fe22f01d9d0bc10b64d3f819e17fa59fb188bd91c0131059f58de88。R3 与已装机 R2 同签名，R2 原始包指纹 55847db8852a1a666957d87ed4c30df9defc99227db190012a4db3335545db80。

R3 复用 R2 隔离快照，在原有十四个玩法文件和前臂手模之上应用两个经过确认的文件。PICO 左手由食指行走转握拳的窗口为 450 ms，腕部追踪时限独立。收指时等待闭拳确认。原地握拳、追踪丢失、放腕、张手、结印保护、腕匣占用与前方阻挡均按原规则停止或不产生位移。

- [旧版红测](sprint-r2-red.txt)和[R3 快照回归](r3-build-readback.txt)。同样 240 ms 收指过渡，确认握拳后 100 ms 位移由 0 至 0.2250 m。R3 同时重跑既有导航闪避和三章显示检查。
- [两文件增补](pico-sprint-addendum.patch)、[逐文件合入指纹](frozen-r3-sprint-manifest.json)和[56 个打包输入](r3-input-sha256.txt)。
- [APK 验签与包内驱动](r3-apk-readback.txt)、[衡印资源在 Android 包内的关联](r3-addressables.txt)和[R2 的保留功能证据](../PicoHandForearm1128/README.md)。
- [玩法交接](玩法交接.md)和[桌面回归脚本](PicoSprintTransitionCheck.cs)。本次由设备负责人统一进行原生佩戴验证，调试开关 pico-sprint-trace.enable 控制 JSONL 的 pico_sprint_probe。

正式 PICO 工作树中的探索、玩家源代码和场景均只读。短停顿单词已在 R2 验证，上一份语音报告中的无停顿三词限制继续保留。
