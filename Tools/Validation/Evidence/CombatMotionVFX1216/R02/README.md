# 火术 R02 复审与复核

[同帧对比 12.6 秒](http://127.0.0.1:4190/assets/combat-r02/R01-R02.mp4) · [龙火单目观察](http://127.0.0.1:4190/assets/combat-r02/eye.mp4) · [分项批注](../../../../../docs/visuals/20261216_combat_motion_vfx/README.md#r02-火术返修) · [候选源码](Fire-R02.zip) · [SHA256 清单](manifest.json)

## 修改依据

2026-12-16，工作台 H03 的两条退修指出材质显塑料、运动线性、缺乏翻腾和力量，H04 要求余焰也翻腾，H02 要求参考真实火焰消散。四条意见都没有绑定特定帧。[记录](published.json)保留原文与版本指纹。V02 同步同一段视频，原版批注、概念和其他条目均保留。

观察 Ed6767 的 [Jester fire breathing in slow motion](https://commons.wikimedia.org/wiki/File:Jester_fire_breathing_in_slow_motion.webm)（[CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)），29.37 至 31.59 秒由细窄火束扩成火团，31.96 至 33.07 秒外缘分股，33.07 至 34.55 秒近端断开，远端上移后逐渐失亮。时间指慢动作视频本身。仅参考运动次序，画面与声音未入包或上架，全部特效由 Unity 运行时渲染。

## 实现与限制

- 龙火保留原喷口、2.1 米射程及 0.2 秒伤害间隔。轴芯高速前送，18 个曲面火团独立变速、外翻，12 片回焰沿接触面折返，首次确认时亮起一盏无阴影暖色局部灯。停喷后截止新生，已在途的余焰减速和上浮，0.34 秒内回收。原四层粒子缩小近眼尺寸并延迟显形。网格 4,352 三角形，旧版 3,120。实际帧耗与立体视觉仍需 PICO 验证。
- 飞炎保留命中逻辑、原速度、碰撞和寿命。打空收尾沿用 0.36 秒，核心先降温，外层沿世界上方卷起、错峰熄灭。调整时去掉早期试拍中长折刺和单簇竖直收束。H01 保留原入口。
- 侧面和单目演示由隔离副本的 Unity 编辑器按固定时间步渲染，演示中的命中时点为输入样例。侧面射流距目标 1.50 米，单目视角按玩家嘴部偏移反推固定观察点，飞炎前段为跟拍。参与者头显、实际关卡和设备帧率不在本次测量内。
- [帧测量](frame-metrics.json)仅用于比较同机位的画面。龙火 21 至 58 帧之间，横坐标 326 至 687 区域的火色面积变异系数由 0.042 增至 0.155。飞炎第 31 至 35 帧，亮色像素由 1,768 降至 0，仍保留 6,585 个火色像素。筛选条件见包内 metrics.py，火色含反射和粒子，不能据此计算真实速度、温度或代替审美确认。

## 回归与恢复

[Unity 日志](checks.txt) · [接触与停喷](frames.csv) · [取帧与影片指纹](media.json) · [浏览器回读](live-qa.json) · [临时库批注测试](note-test.json)

Unity 6000.3.10f1，Windows D3D11，Android 目标，关闭 XR 自动初始化，编辑与 Play 态活动显示数均为 0。太仪 13/13、残机 23、玩家特效 20 项通过。龙火 8 个定步确认仅首次强亮，停喷后有 10 帧独立余焰。另以 Play 模拟双手验证实际命中、遮挡、松印、超距、耗尽与清理。飞炎实际碰撞只触发一次，取消无爆冠，21 点收束及到期回收通过。原速与慢速对照片采用同一角度、同号帧，不插值生成额外运动。四片已经逐帧解码。Chrome 核过 9 个实录入口，4 个新版本可回看旧版及意见。批注写入仅测试临时库。

复现基于同一 PICO 工程，先按清单检查 picoBaseline，避免覆盖其他修改。在隔离副本按路径叠入 Fire-R02.zip 中 Assets 和 Verification/Assets，保留未变资源和原元数据。Verification/Library 中的辅助程序按目录放在 PICO 工程下，副本路径为 Library/PicoRelease1213/Snapshot。另行生成前后对比需保留 R01 的 JetProof 和 FeiyanProof 分别到 Library/Taiyi1216/R2/old-JetProof 与 old-FeiyanProof。审查证据无需重复发布，也无需将脚本放入正式编辑器。

```powershell
& Library/Taiyi1216/R2/run.ps1 recheck 'tests,JetProof1216.RecordEye,FeiyanProof1216.Record,FeiyanProof1216.VerifyContact,play'
```

实际接入等待用户终审。未覆盖正式游戏 Assets、章节、APK、Quest 或原 R01 证据。
