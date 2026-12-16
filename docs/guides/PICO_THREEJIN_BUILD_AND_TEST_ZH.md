# PICO 首章三进构建、回归与真机验收指南

本指南面向 `KaoGongLvDu_PICO` 的主交付目标——**首章三进重制场景（[Chapter01_ThreeJinWhitebox.unity](../../Assets/Scene/Chapter01_ThreeJinWhitebox.unity)）**在 **PICO OpenXR Android 一体机**上的场景重建、自动化回归、APK 打包与真机核验流程。

---

## 一、构建目标与产物信息

| 项目 | 当前配置 | 来源 |
|---|---|---|
| Unity 版本 | `6000.3.10f1` | [ProjectVersion.txt](../../ProjectSettings/ProjectVersion.txt) |
| 目标平台与 XR | Android + PICO OpenXR (`com.unity.xr.openxr.picoxr`) | [PicoThreeJinBuild.cs](../../Assets/scripts/logic/Editor/Environment/PicoThreeJinBuild.cs) |
| 应用包名 (`AppId`) | `com.narutovr.pico.threejin` | `PicoThreeJinBuild.AppId` |
| 主场景 | `Assets/Scene/Chapter01_ThreeJinWhitebox.unity` | `PicoThreeJinBuild.ScenePath` |
| 输出 APK 路径 | `Builds/Pico/NarutoVR-PICO-ThreeJin.apk`（不入 Git） | `PicoThreeJinBuild.OutputPath` |
| 东台烘焙 NavMesh 资产 | `Assets/Scene/Chapter01_ThreeJin_NavMesh/Empty3_EastA_NavMesh.asset`、`Empty5_EastB_NavMesh.asset` | [Chapter01ThreeJinWhiteboxBuilder.cs](../../Assets/scripts/logic/Editor/Chapter01/Chapter01ThreeJinWhiteboxBuilder.cs) |

> **重要**：启动任何 `-batchmode` 命令前，请确认当前电脑没有已打开同一工程的 Unity Editor 窗口，否则会导致项目锁冲突或静默失败；`-logFile` 建议使用不含中文字符的工程内路径（如 `Logs\unity_*.log`），用完后清理临时日志。

---

## 二、命令行重建场景与打 APK

### 1. 重建三进场景并烘焙东台 NavMesh

```powershell
$unity = "D:\unity_hub\6000.3.10f1\Editor\Unity.exe"
$proj  = "D:\UnityProjects\NarutoVR-PICO"

Start-Process -Wait -PassThru -FilePath $unity -ArgumentList @(
  "-batchmode", "-quit", "-projectPath", $proj,
  "-executeMethod", "NarutoVR.Editor.Chapter01ThreeJinWhiteboxBuilder.BuildAndCapture",
  "-logFile", "$proj\Logs\unity_build_scene.log"
)
```

该步骤会：
1. 重建 Zone 0 试炼室与一进/二进/三进白盒与美化场景；
2. 刷新 `Chapter01_ThreeJin_NavMesh/Empty3_EastA_NavMesh.asset` 与 `Empty5_EastB_NavMesh.asset`（不动 Zone 0 战斗房的 `P1RoomNavMesh.asset`）；
3. 重新装配旁白台本、17 处触发盒、`FlowNodeSO` 门禁、光点引路路线与试用术法；
4. 输出 21+ 视角截图与审计指标到 `docs/visuals/20261202_ch01_threejin_whitebox/whitebox_metrics.txt`。

### 2. 构建 Three-Jin PICO APK

```powershell
Start-Process -Wait -PassThru -FilePath $unity -ArgumentList @(
  "-batchmode", "-quit", "-projectPath", $proj,
  "-executeMethod", "NarutoVR.Editor.PicoThreeJinBuild.BuildFromCommandLine",
  "-logFile", "$proj\Logs\unity_build_apk.log"
)
```

也可在 Unity 编辑器内切换 Android Build Target 并确认 PICO OpenXR 已开启后，直接点击菜单 **Tools → NarutoVR → PICO → Build Three-Jin Scene APK**。

---

## 三、编辑模式批量回归入口（6 套）

以下全部为零参静态批处理入口，可用上述 `-batchmode -quit -executeMethod <Entry>` 依次执行（期望退出码均为 `0`）：

| 套件 | `-executeMethod` | 验证焦点 |
|---|---|---|
| 场景接线与东台 NavMesh | `NarutoVR.SealCombat.Editor.ThreeJinWiringChecks.RunBatch` | 垂锤、天平、水车、望远镜、`FlowNodeSO`、东台 A（`canjiou`）与东台 B（`zhihuocanji`）`NavMeshSurface` 持久化、`SamplePosition` 与 `CalculatePath == PathComplete` |
| 同心合矩双盘与铜叶 | `NarutoVR.SealCombat.Editor.DualDiscModularChecks.RunBatch` | 外圆盘/内方盘联动、独立铜叶拾取解锁、左右手独立通道捏合/握拳抓外环、实际 `A1_Outer`/`A1_Inner` 缩放半径判断与断帧恢复 |
| 三进物理与补给交互 | `NarutoVR.SealCombat.Editor.ThreeJinInteractionsChecks.RunBatch` | 垂锤摆动阻尼、天平连续质量角平衡、松墨补给、水车传动与干粮进食 |
| 三进旁白与 Zone 0 流程 | `NarutoVR.SealCombat.Editor.ThreeJinNarrationChecks.RunBatch` | `首章三进重制旁白台本.asset` 映射、17 处触发区、`Flow_ThreeJin_DiscPuzzleSolved` 门禁及 Zone 0 `Wrist -> Move -> Fire1 -> ...` 推进 |
| 流程节点与调度器 | `NarutoVR.SealCombat.Editor.InteractionAndFlowRefactorChecks.RunBatch` | `WorldTriggerEvents` 过滤、`NarrationScheduler` 队列超时（20s）与同优先级 `Preempt`（`>=`）行为 |
| PICO 移动与闪避 | `NarutoVR.SealCombat.Editor.PicoLocomotionChecks.RunBatch` | PICO 手腕高度落差（`0.90f`）、低头俯视移动容错、战斗传送与快推后撤 |

---

## 四、ADB 装机与真机复测清单

```powershell
$adb = "D:\unity_hub\6000.3.10f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
& $adb devices
& $adb install -r "D:\UnityProjects\NarutoVR-PICO\Builds\Pico\NarutoVR-PICO-ThreeJin.apk"
```

戴机实测重点核验以下链路：

1. **Zone 0 试炼室语音与教学卡**：
   - 苏醒后 `ROOM_WRIST` → `ROOM_MOVE` → `ROOM_FIRE` → `ROOM_FIRE2` → `ROOM_REST` → `ROOM_SHIELD` → `ROOM_DODGE` 按序完整播报，不被同优先级 `Preempt` 或短超时静默吞掉；
   - `ROOM_SHIELD` 阶段左腕正确弹出 `"buff.zi"` 护盾教学卡图解；进入 `Fight` 阶段时菜单自动收起。
2. **一进庭院（垂锤、杠杆天平、阅读台、东台 A）**：
   - 走近书架阅读台时仅在命中书页时显示交互射线，其余时间无常驻白射线；
   - 垂锤摆球可抓拉与自由回摆；砝码按连续质量影响天平倾斜方向，定衡后触发 `J1_PLUMB_SCALE_DONE` 旁白；
   - 东台 A（`Empty3_EastPlatformA_Pad`）开局/接近时刷出巡逻 **残机偶（`canjiou`）** 并沿巡逻点移动；击杀后宝箱仅底部碰撞体阻挡，可正常开启拾取干粮并靠近嘴部食用。
3. **二进庭院（双盘规矩仪、工坊、水车、东台 B）**：
   - 二进同心合矩双盘可分别用**左手或右手**以捏合或握拳旋转**外圆盘**，未对齐前不会提前触发二进门禁及三进主线语音（`Flow_ThreeJin_DiscPuzzleSolved` 门禁生效）；
   - 工坊搜索箱无无法拾取的占位物件；东侧水车与 `GB08` 齿轮有石嘴跌水与水池；
   - 东台 B（`Empty5_EastPlatformB_Pad`）刷出远程 **掷火残机（`zhihuocanji`）** 且能顺畅寻路巡逻，可拾取松墨补给。
4. **三进天仪高台**：
   - 天仪阁建筑与石台基严密落座无明显浮空，三镜折光望远镜可正常旋转瞄准并触发观景与终章节点。

---

### 火球术跨章与衡印教学复测

1. 新档进入三进首章试炼室。只唤出火球、未命中指定靶时仍为试用。火球击中当前教学靶后，读回检查点应仍已学会。按正常流程跨入二章，再次念出火球术并施放，读档后复测一次。
2. 用另一新档直接拉闸跳过教学。进入二章后应未解锁火球术。旧档分别检查已有解锁和只有教学完成记录两类，保持原解锁状态。
3. 到护盾课时核对 SH01 声音、字幕、图示和腕匣。左手结衡印可直接开盾。单独规印不开盾，飞炎术仍由律印蓄火、规印发射。

## 五、常见场景结构误区说明

- **为什么 `旁白播放器` 在 Inspector 里显示 `Lines = 0`、`Script Asset = None`？**
  这是正常的复用架构。`旁白播放器` 上的 `NarrationController` 仅作运行时执行器，台本与段落真正配置在上层的 `ChapterNarrationRouter`、`11 · 三进旁白触发区`（`OptionalNarrationTrigger`）以及 `ThreeJinWakeIntroController` / `ThreeJinZone0TrialController`。详见 [线性旁白流程](NARRATION_FLOW_ZH.md)。
- **为什么 `ObjectiveChapterFlow.stages` 在第一章只有 1 个阶段？**
  当前第一章主流程由 `ThreeJinZone0TrialController`、`FlowNodeSO` 和 `ChapterNarrationRouter` 驱动；`ObjectiveChapterFlow.stages[0]` 目前主要负责给第一章挂载光点引路路线（`QuestGuideRoute`）与初始/试用术法授权，而非整章通关判定。
