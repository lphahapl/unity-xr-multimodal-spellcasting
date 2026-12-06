# 考工律度 · PICO 独立版（KaoGongLvDu_PICO）

**Unity XR 多模态施法与沉浸交互原型：裸手骨骼识别 × 离线中文口令 × 先秦考工三进关卡（PICO OpenXR 独立一体机版）。**

当前 PICO 主交付场景围绕先秦“山间校院”三进官署重制关卡展开：玩家从木构试炼室（Zone 0）苏醒，在申屠师傅的引导下学习准望匣腕饰、腕部射线移动与火球/飞炎/护盾/闪避，随后踏入一进、二进、三进庭院，体验悬锤、杠杆天平、同心合矩双盘解谜、流水齿轮、高台观景及东侧巡逻机偶战斗；第二章《断衡悬道》同步推进 V8.1 白盒拓展场景与【太仪·负衡偶】首领资产集成。[打开首章三进重制场景](Assets/Scene/Chapter01_ThreeJinWhitebox.unity) · [打开第二章 V8.1 白盒拓展](Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity) · [PICO 三进构建与验收指南](docs/guides/PICO_THREEJIN_BUILD_AND_TEST_ZH.md) · [三进白盒视觉说明](docs/visuals/20261202_ch01_threejin_whitebox/README.md) · [文档总索引](docs/README.md)

> **当前状态（2026-12-07）**：本地分支 `codex/pico-port`（`origin` 最新同步提交 `88a78b5e`）已完整纳管 `Assets/`（含全部 `Assets/Art/` 美术与首领资产）、`Packages/`、`ProjectSettings/`、`Tools/`、`docs/` 与 `SharedWorkSpace/Models/`，编译产物与运行日志（`Builds/`、`Logs/`、`Library/`、`Temp/`）保留本地忽略。
> PICO OpenXR（`com.unity.xr.openxr.picoxr`）独立 Android 一体机打包链路（包名 `com.narutovr.pico.threejin`，V3 最新导出包 `Builds/Pico/NarutoVR-PICO-ThreeJin.apk`、`404,752,260` 字节）已打通 60 Hz 裸手追踪、Android ARM64 端侧 `sherpa-onnx` 离线中文口令与三进重制完整流程。编辑模式自动化回归不等同于全流程头显真人舒适度、识别准确率与长期性能验收（V3 包待重新连接 PICO 头显通过 ADB 安装复测）。
> 六工矩印中，规印、矩印、律印已有标定规则，准印、绳印、衡印为空模板；衡印只采左手，标定后用于左手护盾。

---

## 功能概览

| 模块 | 当前实现 |
|---|---|
| 手部接入 | PICO OpenXR（`com.unity.xr.openxr.picoxr`）+ OpenXR / XR Hands（60 Hz 裸手追踪），兼保留 Meta OVR 兼容路径与 PC Steam Link → SteamVR 调试路线 |
| 手势识别 | 骨骼快照、逐关节有效性与过期检查、手指/双手特征、模板加权评分、覆盖率、稳定保持与竞争姿态消歧 |
| 离线中文口令 | 编辑器使用 Python + `sherpa-onnx` UDP 回环服务；PICO / Quest Android 一体机使用 ARM64 原生 `sherpa-onnx 2.0.1` C API 与设备麦克风（模型位于 `Assets/StreamingAssets/SkillVoice`） |
| 多模态配方与技能 | 纯手势、纯口令及双手势+口令时空窗口组合；ScriptableObject 技能目录（`火球术`、`飞炎术`、`护盾`、`雷光剑`、`吐纳` 等）与运行态 `RuntimeSkillCatalog` 隔离；`飞炎术`（`breath.burst`，`[律印, 规印]`）支持先结印再念咒、单印 `buff.zi` 不误消多印语音证据及 PICO 换印 `0.15s` 容错，并配备腕饰/浮空 `律印`/`规印` 教学图解 |
| 三进庭院交互 | `PlumbPendulumInteractable` + `PlumbRopeChainDriver`（矮于杠杆空白区置放悬锤与 7 骨骼柔体绳链）；`LeverScaleBalanceController` / `LeverScaleWeightInteractable`（`1:2:3` 等比例砝码、等臂连续质量调平与防堆叠圆柱落盘吸附）；`ConcentricDiscPuzzleInteractable`（`65°/20°` 错位初角、中心手腕旋拧 + 腕部射线旋转与后缘平齐铰链 `匣盖_A1_Lid_HingePivot` 掀开）；`OpticalVistaController`（抬升至 `2.43m` 铜鉴望远镜、世界空间目镜交互提示与观景头显操作指引 HUD）；`GB11_TianyiDoubleTierDais`（`0.55x` 降阶与 `13.9°–16.4°` 平滑坡道含东侧通桥石阶）、`WaterwheelRotator`、`MouthConsumeZone` / `ChapterPineInkSupply` |
| 移动、腕匣与战斗 | 全部 VR 世界抓取、UI、书卷、吊篮、画符及选点传送射线统一锚定 **`HandWristRoot` 手腕根节点**（掌心核心轴向 + 捏合瞬时锁向防抖）；选点传送支持跨高差台阶落地（`teleportMaxVerticalDelta = 2.6f`）并点亮青色落点环与金色蓄力环；Zone 0 `OpeningDefenseDrill` 支持单次闪避通过，新增继承 `InteractableBase` 的 `TrialRoomEncounterTrigger` 严格单次 `CanInteract` 门控防止试炼屋重入刷怪；东台 A/B 独立烘焙 `NavMeshSurface` 巡逻战斗（`CombatRoomEncounter`） |
| 第二章白盒与首领资产 | 保持正式场景 `Chapter02_SuspendedPath.unity` 零改动，由 `Chapter02V3WhiteboxBuilder.BuildAndCapture` 生成 V8.1 白盒拓展场景 `Chapter02_SuspendedPath_V3Whitebox.unity`：含加长瘦颈 25% 的 `78m` 漏斗广场（`13.2–15.2m` 颈宽）、2 处天然崖岩包裹探索岩洞（含北侧【封印符】摹本石龛）、1:1 对齐概念图的八角冰蓝刻度【太仪考场大坪】、2K PBR 绑定 `6.0m` 首领 `TaiyiFuhengOu_Rigged.fbx`（含 9 组动作）、中层 `1` 精英指挥召唤者 + `2` 屋顶（`F1 · 锻造房` / `F2 · 炭棚`）远程掷火残机、下层瘦颈 `1` 近战 + `1` 远程编队，以及 [第二章_白盒场景与三层动线图.docx](docs/architecture/第二章_断衡悬道/第二章_白盒场景与三层动线图.docx) |
| 旁白动态调度 | `NarrationScheduler` + `ChapterNarrationRouter` + 17 处 `OptionalNarrationTrigger`（共享复用底层 `旁白播放器` / `NarrationController`，支持优先级队列、同级抢占 `>=`、超时清理及解谜门禁） |
| 数据、画符与日志 | 采样录制与回放（`SealLab`）、墨规笔试验场（`GlyphLab.unity`）、v2 检查点存档（`RpgSaveStore`）与 PICO 实验本地日志采集（[操作与验证边界](docs/guides/PICO_EXPERIMENT_LOGGING_ZH.md)） |

手势采用**特征与规则评分**；语音采用**关键词检测（KWS）**。本仓库不训练通用手势分类模型，也不把关键词命中当作整句语义理解。

---

## 技术架构

```mermaid
flowchart TD
    XR["PICO OpenXR / XR Hands / Meta OVR"] --> H["Hand / IHand 适配与新鲜度校验"]
    H --> LAB["SealLab：骨骼快照、特征与模板评分"]
    MIC["PC 麦克风 -> Python sherpa-onnx UDP"] --> VOICE["SkillVoiceReceiver"]
    AMIC["PICO / Quest 麦克风 -> ARM64 sherpa-onnx C API"] --> VOICE
    LAB --> CTRL["SkillTestController / LinearRpgController"]
    VOICE --> CTRL
    CTRL --> MATCH["SkillMatchEngine（手印 + 口令窗口匹配）"]
    MATCH --> EFFECTS["SkillEffects（火球、护盾、雷光剑等）"]
    EFFECTS <--> RPG["LinearRpgController + FlowNodeSO 流程门禁"]
    TRIG["Zone 0 试炼 / 17 处空间触发盒 / ChapterNarrationRouter"] --> SCHED["NarrationScheduler（队列 / 抢占调度）"]
    SCHED --> NCTRL["旁白播放器（NarrationController）+ 字幕 HUD"]
```

### 配置与运行态分离

| 资产 / 模块 | 职责 |
|---|---|
| `SealProfile` | 手势特征范围、权重、覆盖率与保持时间 |
| `SkillDefinition` / `SkillCatalog` | 技能 ID、输入模式、手印、口令、窗口、冷却与可用目录 |
| `FlowNodeSO` | 流程状态里程碑节点（如 `Flow_ThreeJin_DiscPuzzleSolved`、`Flow_ThreeJin_ScaleCalibrated`） |
| `NarrationScriptSO` / `NarrationScheduler` | 审核版旁白台本资产与运行时队列/抢占调度 |
| `EnemyCatalog` / `CombatRoomEncounter` | 敌人目录（`canjiou`、`zhihuocanji`）与房间/庭院异步刷怪租赁 |
| `RpgChapterFlow` / `ObjectiveChapterFlow` | 章节抽象入口与阶段目标/引路路线、试用术法承载 |
| `RpgProgressData` / `RpgSaveStore` | 纯进度 DTO、v2 检查点存档与失败重试 |

---

## 开发环境与锁版本

| 依赖 | 工程锁定版本 |
|---|---|
| Unity | `6000.3.10f1` |
| Universal RP | `17.3.0` |
| OpenXR Plugin | `1.15.1` |
| PICO Unity OpenXR SDK | `com.unity.xr.openxr.picoxr`（`#3aa3e62b`） |
| XR Hands | `1.7.2` |
| Input System | `1.18.0` |
| AI Navigation | `2.0.10` |
| Addressables | `2.9.0` |
| Meta XR Core / Interaction / Interaction OVR | `207.0.1` |
| PC 离线语音（可选调试） | Python、`sherpa-onnx==2.0.1`、`sounddevice==0.5.6`、`numpy==2.4.4` |
| PICO / Quest 原生口令 | `sherpa-onnx 2.0.1` C API、Android ARM64 运行库、随包 KWS 模型（`Assets/StreamingAssets/SkillVoice`） |

版本以 [manifest.json](Packages/manifest.json)、[ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) 和 [requirements.txt](Tools/SkillVoice/requirements.txt) 为准。

---

## 快速开始

### 1. 获取工程

```bash
git clone https://github.com/lphahapl/KaoGongLvDu_PICO.git
```

使用 Unity Hub（**Unity `6000.3.10f1`**）打开克隆目录并等待 Package Manager 还原依赖。工程代码命名空间与菜单前缀保留历史名称 **`NarutoVR`**，以保持场景、Prefab 与 ScriptableObject 序列化兼容。

### 2. PICO 一体机构建与装机（主流程）

详细步骤与真机验收清单见 [PICO 三进构建与验收指南](docs/guides/PICO_THREEJIN_BUILD_AND_TEST_ZH.md)。

- **Unity 编辑器菜单构建**：确认 Build Target 已切到 Android 且启用了 PICO OpenXR Feature 后，执行 **Tools → NarutoVR → PICO → Build Three-Jin Scene APK**。
- **命令行重建场景并导出 APK**（需先关闭同一工程的 Unity Editor 窗口，并使用 ASCII `-logFile` 路径）：

```powershell
# 1) 重建首章三进重制场景并烘焙东台 A/B NavMesh
Start-Process -Wait -PassThru -FilePath "D:\unity_hub\6000.3.10f1\Editor\Unity.exe" -ArgumentList @(
  "-batchmode", "-quit", "-projectPath", "D:\UnityProjects\NarutoVR-PICO",
  "-executeMethod", "NarutoVR.Editor.Chapter01ThreeJinWhiteboxBuilder.BuildAndCapture",
  "-logFile", "D:\UnityProjects\NarutoVR-PICO\Logs\unity_build_scene.log"
)

# 2) 构建 PICO Three-Jin 体验包（Builds/Pico/NarutoVR-PICO-ThreeJin.apk）
Start-Process -Wait -PassThru -FilePath "D:\unity_hub\6000.3.10f1\Editor\Unity.exe" -ArgumentList @(
  "-batchmode", "-quit", "-projectPath", "D:\UnityProjects\NarutoVR-PICO",
  "-executeMethod", "NarutoVR.Editor.PicoThreeJinBuild.BuildFromCommandLine",
  "-logFile", "D:\UnityProjects\NarutoVR-PICO\Logs\unity_build_apk.log"
)

# 3) 通过 ADB 安装到已连接的 PICO 头显
adb install -r "D:\UnityProjects\NarutoVR-PICO\Builds\Pico\NarutoVR-PICO-ThreeJin.apk"

# 4) 如需一键重生成第二章 V8.1 白盒拓展场景与三层俯视截图
Start-Process -Wait -PassThru -FilePath "D:\unity_hub\6000.3.10f1\Editor\Unity.exe" -ArgumentList @(
  "-batchmode", "-quit", "-projectPath", "D:\UnityProjects\NarutoVR-PICO",
  "-executeMethod", "NarutoVR.Editor.Chapter02V3WhiteboxBuilder.BuildAndCapture",
  "-logFile", "D:\UnityProjects\NarutoVR-PICO\Logs\ch02_v3_whitebox.log"
)
```

### 3. 关键场景一览

| 场景 | 路径 | 用途 |
|---|---|---|
| **首章三进重制（当前 PICO 主包）** | [Chapter01_ThreeJinWhitebox.unity](Assets/Scene/Chapter01_ThreeJinWhitebox.unity) | Zone 0 试炼室 + 一/二/三进山间校院完整玩法与东台巡逻战斗 |
| **首章美术自由编辑副本** | [Chapter01_ThreeJin_ArtEdit.unity](Assets/Scene/Chapter01_ThreeJin_ArtEdit.unity) | 由首章三进现役场景复制的独立副本，供美术自由调灯/摆景/改材质（不被白盒脚本覆盖，不影响打包基线） |
| 首章早期开场原型 | [Chapter01_Awakening.unity](Assets/Scene/Chapter01_Awakening.unity) | 旧版试炼室与方圆规印首谜入口 |
| 第二章《断衡悬道》 | [Chapter02_SuspendedPath.unity](Assets/Scene/Chapter02_SuspendedPath.unity) | 第二章正式关卡工程场景（白盒构建流程严格零修改） |
| **第二章 V8.1 白盒拓展（三层与考场验证）** | [Chapter02_SuspendedPath_V3Whitebox.unity](Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity) | 上/中探索拓展、`78m` 瘦颈漏斗与双岩洞、八角概念图考场及 `TaiyiFuhengOu` 实模占位 |
| **第二章美术自由编辑副本** | [Chapter02_SuspendedPath_ArtEdit.unity](Assets/Scene/Chapter02_SuspendedPath_ArtEdit.unity) | 由第二章 V8.1 现役白盒场景复制的独立副本，供美术自由地编美化（不被一键白盒工具重建覆盖） |
| 手部实验台 | [SealLabSteamLink.unity](Assets/Scene/SealLabSteamLink.unity) | 原始手部追踪、采样录制、特征与模板评分 |
| PICO 新交互沙盒 | [PicoNewInteractionsTest.unity](Assets/Scene/PicoNewInteractionsTest.unity) | 三进新增交互道具、旁白/字幕与手部隔离测试 |
| 线性 RPG 基准夹具 | [LinearRpgTest.unity](Assets/Scene/LinearRpgTest.unity) | 玩家状态、导航、闪避、成长与 v2 存档回归 |

### 4. PC Steam Link 与桌面离线语音（可选调试）

电脑编辑器使用 Steam Link / SteamVR + Python `sherpa-onnx` UDP 回环服务时，可按 [Steam Link 开发指南](docs/guides/STEAM_LINK_DEVELOPMENT_ZH.md) 与 [语音接入说明](docs/guides/SKILL_VOICE_SETUP_ZH.md) 启动本地服务：

```powershell
& './Tools/SkillVoice/Setup.ps1' -Python 'python'
& './Tools/SkillVoice/Start.ps1'
& './Tools/SkillVoice/Stop.ps1'
```

PICO / Quest 独立 Android 包直接使用设备端原生 `sherpa-onnx`，无需启动电脑端 Python 服务；首次进入应用需授予麦克风权限。

---

## 目录结构

```text
Assets/
├── scripts/                 # 核心游戏代码（约 527 个 C# 文件，命名空间 NarutoVR.*）
│   ├── Core/ · Persistence/ # 纯玩家/章节规则与 v2 存档 DTO
│   ├── ui/                  # 视图、面板、反馈与 UI 编辑器
│   ├── logic/               # 技能、敌人、移动、交互、旁白调度与 Editor 构建/回归检查
│   └── data/                # SO 类型、配置、敌人目录与数据编辑器
├── Scene/
│   ├── Chapter01_ThreeJinWhitebox.unity
│   ├── Chapter01_ThreeJin_NavMesh/   # 东台 A/B 独立烘焙 NavMeshData
│   └── ...                  # 其余章节、试验场与隔离测试场景
├── ScriptableObjects/       # 按中文“××配置”分类的 SO 资产（约 103 份）
├── Audio/ · Art/ · Materials/ · Prefabs/ · Shaders/
├── StreamingAssets/SkillVoice/       # Android 随包离线 KWS 模型
├── Plugins/ · XR/           # Android 原生 sherpa-onnx、PICO OpenXR 与 XR Loader 设置
Tools/
├── SkillVoice/              # PC 离线 KWS 服务与词表契约测试
└── Validation/              # 自动化校验脚本与历史证据归档
Packages/                    # UPM 依赖清单与锁文件
ProjectSettings/             # Unity 工程设置（6000.3.10f1）
docs/                        # guides / architecture / research / world / visuals / 模型交火
```

---

## 自动化验证与已知边界

截至 `2026-12-07`（`codex/pico-port` 最新提交 `88a78b5e`），PICO 首章三进重制场景与核心交互已完成以下 **9 套编辑模式批处理校验（共 75 项断言全部通过，`EXIT=0`）**，并完成全库 `14,368` 份 `.meta` GUID 零重复审计，详见 [验证入口与证据边界](docs/guides/VALIDATION_ZH.md)：

| 检查套件入口（`-executeMethod`） | 覆盖内容 | 最近结果 |
|---|---|---|
| `NarutoVR.SealCombat.Editor.ThreeJinWiringChecks.RunBatch` | 悬锤 7 骨绳/天平/水车/东侧通桥坡道/望远镜高度（`2.43m`）+ 东台 A/B `NavMeshSurface`、`SamplePosition` 与 `GB11` 阶梯爬升实步探测 | `8/8 PASS` |
| `NarutoVR.SealCombat.Editor.DualDiscModularChecks.RunBatch` | 同心合矩双盘独立模块、铜叶解锁、中心手腕旋拧与腕部射线旋转、平齐后缘合页、缩放真实半径与断帧恢复 | `9/9 PASS` |
| `NarutoVR.SealCombat.Editor.ThreeJinInteractionsChecks.RunBatch` | 矮置垂锤 7 骨 Verlet 驱动、连续质量杠杆天平、望远镜、水车齿轮与松墨/干粮补给 | `9/9 PASS` |
| `NarutoVR.SealCombat.Editor.ThreeJinNarrationChecks.RunBatch` | 三进台本映射、`FlowNodeSO` 门禁、试炼屋 `TrialRoomEncounterTrigger` 单次 `CanInteract`/`OnInteract`、防重播与 Zone 0 状态机 | `7/7 PASS` |
| `NarutoVR.SealCombat.Editor.OpticalVistaChecks.RunBatch` | 折光观景 SO 配置、`0.25s` 幕帘转场、Z 形三镜光路、目镜世界提示及观景模式头显 HUD | `6/6 PASS` |
| `NarutoVR.SealCombat.Editor.SkillsDecouplingChecks.RunBatch` | 技能目录/特效解耦、`飞炎术`（`[律印, 规印]`）先结印迟到口令、PICO 换印宽限与 `buff.zi` 防误消 | `6/6 PASS` |
| `NarutoVR.SealCombat.Editor.InteractionAndFlowRefactorChecks.RunBatch` | `WorldTriggerEvents`、`NarrationScheduler` 队列与同级 `Preempt` 调度 | `10/10 PASS` |
| `NarutoVR.SealCombat.Editor.PicoLocomotionChecks.RunBatch` | PICO 手腕锚定射线、捏合锁向防抖、跨台阶选点传送（`2.6m`）、手腕落差 `0.90f`、低头容错与遇敌移动闪避 | `15/15 PASS` |
| `NarutoVR.SealCombat.Editor.LocomotionCaptureChecks.RunBatch` | 手腕射线离线采集与移动特征评估器回归 | `5/5 PASS` |

第二章 V8.1 白盒构建（`Chapter02V3WhiteboxBuilder.BuildAndCapture`，`EXIT=0`）同步通过全场景 Shader 审计（`V3_Whitebox_Only` `729/740`、`Whole_Scene` `1010/1297`，均 `0` 错误材质）、`21/21` 路径点（含两处岩洞）着地探测及 `bossArenaOverlaps=0` 检查。

当前已知边界与待完成项：

- **头显实机待复测与安装**：最新 V3 包 `Builds/Pico/NarutoVR-PICO-ThreeJin.apk`（`404,752,260` 字节）已于 `2026-12-07 02:22` 构建通过；构建结束时设备 `PA9410MGK9080075G` 未连接 USB（头显内仍为 `00:30` V2 版本），连线后需执行 `adb install -r` 覆盖安装并完成飞炎术、试炼屋单次触发及三进目镜实机复测。
- **远端仓库分支差异**：`origin`（`codex/pico-port`）已同步至最新提交 `88a78b5e`；`pico` 远端（`KaoGongLvDu_PICO.git` `main`）保留早期独立分批导入历史（无共同 merge-base），未执行强制推送，需人工决定合并或镜像同步策略。
- **手势与语音识别边界**：手势评分为特征相似度而非概率；KWS 仅做关键词命中（不支持否定语义，且对口音/背景噪声敏感）。
- **流程与未实现范围**：第一章三进由 `ThreeJinZone0TrialController` 与 `FlowNodeSO` / `ChapterNarrationRouter` 驱动核心流程；第二章【太仪·负衡偶】机制战运行时 AI 状态机及多端联机/同房多人仍在后续迭代范围内。
- **真机回归责任**：编辑模式批处理与离线出图无法替代佩戴 PICO 头显实测（含真人语音误报/漏报、遮挡恢复、72 Hz 帧率与眩晕舒适度）。

---

## 文档导航与协作规范

- [文档总索引](docs/README.md)：按主题查找开发指南、架构设计、世界观与调研报告
- [第二章_白盒场景与三层动线图.docx](docs/architecture/第二章_断衡悬道/第二章_白盒场景与三层动线图.docx) · [第二章首领【太仪·负衡偶】机制设计](docs/architecture/第二章_断衡悬道/06_首领_太仪负衡偶机制设计.md)
- [PICO 三进构建与验收指南](docs/guides/PICO_THREEJIN_BUILD_AND_TEST_ZH.md) · [验证入口与证据边界](docs/guides/VALIDATION_ZH.md)
- [线性旁白与动态调度](docs/guides/NARRATION_FLOW_ZH.md) · [战斗与探索移动](docs/guides/ENCOUNTER_LOCOMOTION_ZH.md) · [腕饰与教学卡](docs/guides/WRIST_MENU_INTERACTION_DESIGN_ZH.md)
- [模型交火规则](docs/模型交火/README.md)：所有代码审阅、需求调整、世界观变更与文档修改必须遵循末尾追加记录规范（[需求变更交接](docs/模型交火/需求变更交接.md)）
- 第三方许可与故障排查：中文字体遵循 [Noto NOTICE](Assets/SealLab/Resources/Fonts/NOTICE.txt) 与 [OFL](Assets/SealLab/Resources/Fonts/OFL.txt)；追踪/语音/施法排障见 [排障指南](docs/guides/TRACKING_TROUBLESHOOTING_ZH.md) 与 [施法调试链条](docs/guides/SKILL_CAST_TRACE_ZH.md)。
