# R3 采集界面实拍核验

19 张 PNG 均为 Unity 6000.3.10f1 编辑器 Play 中 `Assets/Scene/PicoSealCapture.unity` 主相机的完整画面，分辨率 1600 × 1200，垂直视场角 60°。启动使用五印配置。探针选中要检查的试次和阶段，调用采集组件本身的提示或等待分支，再使用 URP 渲染世界空间 Canvas。XR 自动初始化已关闭，活动 XR 显示数量为 0。头显双眼显示和佩戴时的可读性留待现场验收。

| 画面 | 实际内容 |
|---|---|
| [规](01-gui.png) · [矩](02-ju.png) · [准](03-zhun.png) · [衡](04-heng.png) · [律](05-lv.png) | 五印各自的保持提示、手形图、剩余时间 |
| [常规就绪](06-ready.png) · [中立](07-neutral.png) · [开始摆出](08-enter.png) · [退出](09-exit.png) | 常规就绪时注明“下一动作”，退出时清图 |
| [自然张手](10-open.png) · [握拳](11-fist.png) · [左食指指地](12-nearmiss.png) | 三种对照提示均清空先前的目标图 |
| [保持后遮挡](13-cover.png) · [先遮前](14-precover.png) · [开始起印](15-coveredenter.png) · [遮挡保持](16-coveredhold.png) · [移开右手](17-reveal.png) | 先遮再摆任务到起印才显示左手衡印 |
| [先遮就绪](18-coveredready.png) · [先遮中立](19-coveredneutral.png) | 明示放松左手，图栏空白 |

五印完整计划含 45 次、195 个提示窗，第三轮留出 15 次。针对 19 张画面核对了导入资源和原图的完整字节、可见文字网格的投影边界、图片四种方向的像素相关度。11 张显示图片的画面均与原图同向；五印保持画面正向相关为 0.964～0.999，横向镜像相关为 0.165～0.648。文字与图片的投影交叠均为 0。每帧对应的图片散列、显示文字、边界和得分见[视觉回读](visual-check.json)，原始层级与摄像机信息见[Unity 回读](unity-frames.json)。

复验时需独占既有隔离构建副本 `Library/SealCalibration1128/CaptureProject`，在 PICO 工程根目录运行 [run.ps1](fixture/run.ps1)，再运行 `python -B Tools/Validation/Evidence/PicoSealCalibration1128/capture/evidence/R3/visual/fixture/check_images.py`。编辑器的计划与录制 IO 临时指向项目 Library，完成后恢复原源码字节。

