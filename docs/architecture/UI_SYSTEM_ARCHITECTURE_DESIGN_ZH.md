# 《考工律度》全套 VR UI 系统架构与 UI 基类设计方案

> **文档状态**：核心已实现 / 桌面自动化已验（2026-12-10；PICO 真机手部交互实测待进行）  
> **适用仓库**：`NarutoVR-PICO`（后续按需同步至 Quest 主仓 `NarutoVR`）  
> **关联交接**：[需求变更交接 · UI-SYSTEM-BASE-IMPL-20261210-REQ](../模型交火/需求变更交接.md#ui-system-base-impl-20261210-req)  
> **前置基线**：[VR 游戏 UI 设计理念调研与全套 UI 重做总案（Quest 仓）](../../../NarutoVR/docs/research/VR_UI_DESIGN_AND_REDESIGN_20261125_ZH.md) · [局部时间缩放系统架构设计](TIME_SCALE_SYSTEM_DESIGN_ZH.md) · [腕饰菜单与独立教学卡指南](../guides/WRIST_MENU_INTERACTION_DESIGN_ZH.md)

---

## 1. 文档定位、目标范围与视觉人因基线

### 1.1 目标范围

本方案为《考工律度》（`NarutoVR-PICO`）补齐从冷启动到退出游戏的**全链路 VR UI 系统**，并建立一套**基于统一 UI 基类与栈式路由器**的工程框架，解决当前工程仅有局内准望匣（`WristMenuView`）、加载蒙版（`SceneLoadingOverlay`）和调试面板（`RpgDesktopPanel`），而缺少**主菜单、多档案槽读档、系统设置、局内暂停与安全退出**的闭环缺口。

覆盖链路：
1. **独立 VR 主菜单场景**（`Assets/Scene/MainMenu.unity`）：继续游戏 / 开始新游戏 / 读取存档与章节选择 / 系统设置 / 退出游戏。
2. **场景加载过渡**（`SceneTransitionService` + `AsyncSceneLoader` + `SceneLoadingOverlay`）。
3. **局内准望匣系统**（`WristMenuController` + `WristMenuView`）：保留物理双尺、朱砂扣、掌心快览与教学卡，并新增「系统 / 暂停」入口。
4. **局内暂停系统**（`GamePauseService` + `PauseMenuPanel`）：基于 `TimeManager.SystemPause` 局部冻结世界，保持玩家双手追踪与 UI 1.0 原速交互。
5. **通用二次确认与模态弹窗**（`KaogongModalPanelBase<TResult>` + `ConfirmDialogPanel`）：覆档、删档、恢复检查点、返回主界面、退出游戏前强制二次确认与未落盘检测。

### 1.2 视觉与 VR 人因硬性约束

严格沿用工程现行「天工金石 UI 设计系统」与 [KaogongUISprites.cs](../../Assets/scripts/ui/Rpg/KaogongUISprites.cs)：

- **护眼金石色板（`KaogongTheme`）**：
  - 主底板：`LacquerDark`（`#141918` / Alpha 0.96，玄漆底）
  - 次级衬底：`SlatePanel`（`#1D2927` / Alpha 0.96，墨松石青）
  - 浅色留白：`JadeWarm`（`#E3DDD0`，汉白温玉面，禁用 `#FFFFFF` 眩光）
  - 辅助文本：`SilkMuted`（`#AFA692`，素缣灰金）
  - 青铜主框：`BronzeAged`（`#B8924C`）与鎏金高光 `GoldInlay`（`#E5BC63`）
  - 确认/危险：`Cinnabar`（`#D94E22`，朱砂）；灵息/就绪：`JadeAccent`（`#45B897`，青玉）
  - 禁用纯白 `#FFFFFF` 大底与纯黑 `#000000`（防止透镜 Bloom 与自发光屏拖影）。
- **合批图集与字体**：
  - 复用 `Resources/KaogongUI/KaogongUIAtlas` 九宫格精灵（`Frame_Bronze_Main`、`Frame_Jade_Plaque`、`Button_Normal`、`Button_Hover`、`Gauge_Track`、`Gauge_Fill_Inner`、`Divider_Gold`、`Ring_Astrolabe`、`Reticle_Fangyuan`、`Subtitle_Smoke_Scrim`）；新控件有缺失切片时按需扩充该图集而非另建零散贴图。
  - 统一绑定随包中文字体 [NotoSansCJKsc-Regular.otf](../../Assets/SealLab/Resources/Fonts/NotoSansCJKsc-Regular.otf)。
  - 所有 World-Space `Canvas` 强制挂载 `CanvasScaler`，`dynamicPixelsPerUnit = 2.5f`，`referencePixelsPerUnit = 100f`。
- **空间人因与 SPI 约束**：
  - 严禁头部死锁的 2D 全屏纯黑面板；中远距主菜单/暂停/设置面板放在距头 `0.85 m ~ 1.35 m`、视线下方 `6° ~ 12°` 世界空间，交互采用「右手射线 + 轻捏」；近腕面板 `<= 0.55 m` 允许食指直触（Poke）与射线轻捏并存。
  - 所有 UI 与特效材质兼容 URP 17.3 Single Pass Instanced（SPI / Multiview），禁止在交互/加载 UI 中引入全屏模糊或额外后处理 Pass。

---

## 2. 核心架构：UI 基类体系与栈式路由器

### 2.1 程序集与目录规划

严格遵循当前工程 4 个 `.asmdef`（`NarutoVR.Game.Core`、`NarutoVR.Game.Persistence`、`NarutoVR.Game.Runtime`、`NarutoVR.Game.Editor`）的依赖方向，避免循环引用：

| 程序集 | `noEngineReferences` | 规划目录 | 核心职责 |
|---|---|---|---|
| `NarutoVR.Game.Core` | `true` | `Assets/scripts/Core/UI/` | 纯 C# 枚举与数据传输模型：`UILayer`、`UIAnchorMode`、`UIInputMode`、`UIModalResult`、`GameSettingsData`、`SaveSlotSummary`、`CampaignChapterEntry` |
| `NarutoVR.Game.Persistence` | `true` | `Assets/scripts/Persistence/` | `SaveSlotCatalog`（多槽索引、读写、兼容探测）、`ISettingsStorage`；复用 `RpgSaveStore`（v2 校验与 `.tmp`/`.bak` 原子写盘） |
| `NarutoVR.Game.Runtime` | `false` | `Assets/scripts/ui/Framework/` | `KaogongUIPanelBase`、`KaogongModalPanelBase<TResult>`、`KaogongUIWidgetFactory`、`KaogongUIPointerInteractor`、`UIRouter` |
| `NarutoVR.Game.Runtime` | `false` | `Assets/scripts/ui/Services/` | `GameSettingsService`、`GamePauseService`、`ActiveSaveSlotContext`、`SceneTransitionService`、`CampaignSceneRegistry` |
| `NarutoVR.Game.Runtime` | `false` | `Assets/scripts/ui/Panels/` | 业务面板：`MainMenuPanel`、`SaveSlotPanel`、`SettingsPanel`、`PauseMenuPanel`、`ConfirmDialogPanel` |
| `NarutoVR.Game.Editor` | `false`（Editor） | `Assets/scripts/logic/Editor/UI/` | 主菜单场景搭建器与全套 EditMode/PlayMode 自动化回归 |

### 2.2 类图与页面流转状态机

#### 类图（基类继承与服务依赖）

```mermaid
classDiagram
    class KaogongUIPanelBase {
        <<abstract MonoBehaviour>>
        +string PanelId*
        +UILayer Layer*
        +UIAnchorMode AnchorMode*
        +bool PausesWorld
        +bool BlocksLowerLayers
        +bool AllowBackDismiss
        +bool CloseOnSceneChange
        +IReadOnlyList~WristUiTarget~ Targets
        +EnsureBuilt()
        +Open(object args)
        +Close()
        +SetFocus(bool focused)
        #OnBuild(KaogongUIWidgetFactory factory)*
        #OnOpen(object args)
        #OnFocus()
        #OnBlur()
        #OnTick(float unscaledDt)
        #OnTargetHovered(string id, float progress)
        #OnTargetActivated(string id)
        #OnBackRequested()
        #OnClose()
        #OnRelease()
        #RegisterTarget(string id, RectTransform rect, UIInputMode mode)
        #SetTargetInteractable(string id, bool enabled)
    }

    class KaogongModalPanelBase~TResult~ {
        <<abstract>>
        +OpenModal(object args, Action~TResult~ onCompleted)
        +OpenModalAsync(object args) Task~TResult~
        #SubmitResult(TResult result)
        #CancelModal()
    }

    class MainMenuPanel
    class SaveSlotPanel
    class SettingsPanel
    class PauseMenuPanel
    class ConfirmDialogPanel

    KaogongUIPanelBase <|-- MainMenuPanel
    KaogongUIPanelBase <|-- SaveSlotPanel
    KaogongUIPanelBase <|-- SettingsPanel
    KaogongUIPanelBase <|-- PauseMenuPanel
    KaogongUIPanelBase <|-- KaogongModalPanelBase
    KaogongModalPanelBase <|-- ConfirmDialogPanel

    class UIRouter {
        +bool OwnsInput
        +bool AnyWorldPauseRequested
        +KaogongUIPanelBase TopPanel
        +Register(KaogongUIPanelBase panel)
        +Open(string panelId, object args)
        +Close(string panelId)
        +Back()
        +CloseAllForSceneChange()
    }

    class KaogongUIPointerInteractor {
        +Step(PlayerHandObservation hand, UIRouter router, double now)
    }

    class KaogongUIWidgetFactory {
        +CreateWorldCanvas(...)
        +AddPlate(...)
        +AddButton(...)
        +AddToggle(...)
        +AddStepper(...)
        +AddTab(...)
        +AddSlotCard(...)
    }

    class GamePauseService {
        +bool IsMenuPaused
        +AcquirePause(object source, Scene scene)
        +ReleasePause(object source)
        +ReleaseForTransition()
    }

    class GameSettingsService {
        +GameSettingsData Current
        +ApplyAndSave(...)
        +ResetDefaults()
    }

    class SaveSlotCatalog {
        +ListSlots()
        +LoadSlotSnapshot(...)
        +DeleteSlot(...)
    }

    UIRouter o-- KaogongUIPanelBase : "管理栈与层级"
    UIRouter --> KaogongUIPointerInteractor : "驱动当前焦点层"
    UIRouter --> GamePauseService : "依据 PausesWorld 申请/释放暂停"
    KaogongUIPanelBase ..> KaogongUIWidgetFactory : "OnBuild 使用"
    SaveSlotPanel --> SaveSlotCatalog
    SettingsPanel --> GameSettingsService
    PauseMenuPanel --> GamePauseService
```

#### 全生命周期与界面跳转流转图

```mermaid
flowchart TD
    Boot["应用启动 MainMenu.unity"] --> MainMenu["MainMenuPanel (主菜单)"]

    MainMenu -->|继续游戏| CheckRecent["读取最近有效槽位"]
    CheckRecent --> LoadScene["SceneTransitionService + SceneLoadingOverlay"]

    MainMenu -->|开始新游戏| NewSlot["SaveSlotPanel (NewGame 选槽)"]
    NewSlot -->|空槽直接创建 / 满槽经 ConfirmDialog 确认覆盖| LoadScene

    MainMenu -->|读取存档 / 章节| LoadSlot["SaveSlotPanel (Load 读档 / 章节直达)"]
    LoadSlot --> LoadScene

    MainMenu -->|系统设置| MainSettings["SettingsPanel (设置)"]
    MainSettings -->|返回| MainMenu

    MainMenu -->|退出游戏| ExitMainConfirm["ConfirmDialogPanel (退出确认)"]
    ExitMainConfirm -->|确认| AppQuit["Application.Quit"]
    ExitMainConfirm -->|取消| MainMenu

    LoadScene --> Gameplay["正式关卡运行 (LinearRpgController)"]
    Gameplay -->|抬腕按朱砂扣| Wrist["准望匣启动器 (WristMenuController)"]
    Wrist -->|系统 / 暂停按钮| EnterPause["GamePauseService.AcquirePause + 打开 PauseMenuPanel"]
    Gameplay -->|桌面调试快捷键 ESC| EnterPause

    EnterPause -->|继续游戏 / Back| ResumeGame["释放 TimeManager SystemPause 返回战斗/探索"]
    EnterPause -->|恢复最近检查点| RestoreConfirm["ConfirmDialogPanel"]
    RestoreConfirm -->|确认| ReleaseAndRestore["ReleaseForTransition -> RestoreCheckpoint"]

    EnterPause -->|读取存档| PauseLoad["SaveSlotPanel (栈顶覆盖 PauseMenu)"]
    PauseLoad -->|选择槽位经 ConfirmDialog| ReleaseAndLoad["ReleaseForTransition -> 切场/恢复快照"]
    PauseLoad -->|返回| EnterPause

    EnterPause -->|系统设置| PauseSettings["SettingsPanel (栈顶覆盖 PauseMenu)"]
    PauseSettings -->|返回| EnterPause

    EnterPause -->|返回主界面| ToMainConfirm["CheckPendingSave -> ConfirmDialogPanel"]
    ToMainConfirm -->|确认| ReleaseToMain["ReleaseForTransition -> 加载 MainMenu.unity"]

    EnterPause -->|退出游戏| QuitGameConfirm["CheckPendingSave -> ConfirmDialogPanel"]
    QuitGameConfirm -->|确认| PersistAndQuit["尝试刷盘 -> Application.Quit"]
```

### 2.3 `KaogongUIPanelBase` 契约设计

`KaogongUIPanelBase` 为所有业务面板提供统一的能力骨架，消除各模块重复编写世界空间 `Canvas` 创建、字体/图集解析、`CanvasGroup` 淡入淡出、射线/直触目标注册以及失焦屏蔽代码。

1. **枚举与声明式属性（子类只读覆写）**：
   - `UILayer`（决定 `Canvas.sortingOrder` 基准与栈排序）：
     - `WorldHud = 10`（血条、导引标）
     - `WristLauncher = 20`（准望匣主入口）
     - `WristSubPanel = 30`（教学卡、术法状态卡）
     - `SystemMenu = 40`（主菜单、暂停、读档、设置）
     - `ModalDialog = 50`（二次确认、错误警示弹窗）
     - `LoadingOverlay = 100`（场景加载过渡）
   - `UIAnchorMode`：
     - `WorldPinned`：打开时在玩家正前方舒适距定锚，期间世界固定（允许玩家微转头阅读）；支持顶部拖动条时可拖拽重放。
     - `FrontOfHead`：仅初始化/重定位时按头部水平朝向与视下倾角放置（不每帧锁头）。
     - `AttachedAnchor`：挂接在给定锚点（如左腕挂点）。
     - `LazyFollowHead`：水平偏航死区（`±18°~22°`）外平滑惰性跟随，用于可选随行提示。
   - **行为开关**：
     - `bool PausesWorld`：面板在栈中存活期间，通知 `UIRouter` 向 `GamePauseService` 申请局部暂停令牌（`PauseMenuPanel` 及其子页 `SettingsPanel`/`SaveSlotPanel` 在局内打开时保持暂停不中断）。
     - `bool BlocksLowerLayers`：打开时使下层面板进入 `SetFocus(false)`（`CanvasGroup.interactable = false`，视觉微压暗）。
     - `bool SupportsNearPoke` / `bool SupportsDragHandle` / `bool AllowBackDismiss` / `bool CloseOnSceneChange`。

2. **模板方法生命周期（`final` 调度 + `protected virtual/abstract` 钩子）**：
   - `EnsureBuilt()`：惰性构建 `WorldSpace Canvas`、`CanvasScaler(dynamicPixelsPerUnit = 2.5f)`、`CanvasGroup`，并调用 `OnBuild(KaogongUIWidgetFactory)`；销毁或域重载时通过 `OnRelease()` 清理运行期自建资源。
   - `Open(object args)`：`EnsureBuilt()` → 放置位姿 → 激活物体并执行 `0.14s` 基于 `Time.unscaledDeltaTime` 的渐显 → `OnOpen(args)` → `OnFocus()`。
   - `SetFocus(bool focused)`：切换 `CanvasGroup.interactable` 与可点击目标有效性，触发 `OnFocus()` / `OnBlur()`（下层被模态弹窗遮挡时自动冻结按钮悬停态，防止误穿刺点击）。
   - `Tick(float unscaledDt)`：基类处理淡入淡出、拖动条跟随与目标悬停计时，随后回调 `OnTick(unscaledDt)`。
   - `NotifyTargetHover(string id, float progress)` / `NotifyTargetActivate(string id)`：统一播放悬停动效与 `KaogongTheme` 确认/拒绝音效，分发至 `OnTargetHovered` / `OnTargetActivated`。
   - `RequestBack()`：若 `AllowBackDismiss` 为真，调用 `OnBackRequested()`（默认退回上一栈顶面板或关闭自身）。
   - `Close()`：清理悬停状态，触发 `OnClose()`，基于 unscaled 时间淡出后失活。

3. **动态目标注册（解决 `TargetCount = 16` 硬编码脆弱点）**：
   - `RegisterTarget(string id, RectTransform rect, UIInputMode mode = UIInputMode.RayOrPoke)`
   - `SetTargetInteractable(string id, bool interactable)`
   - `ClearTargets()`
   - `UIRouter` 与 `KaogongUIPointerInteractor` 仅对**当前处于栈顶且未失焦面板的 `Interactable` 目标**执行 `TryPoke` / `TryRay` 命中测试，底层沿用 [WristMenuController.cs](../../Assets/scripts/logic/Rpg/WristMenuController.cs) 已验证的 `WristRayPinchState` 与 `WristPointerState` 数学判定及遮挡检测。

4. **泛型模态基类 `KaogongModalPanelBase<TResult>`**：
   - 继承 `KaogongUIPanelBase`，固定 `Layer = UILayer.ModalDialog`、`BlocksLowerLayers = true`。
   - 提供 `OpenModal(object args, Action<TResult> callback)` 与 `OpenModalAsync(object args)`（基于 `TaskCompletionSource<TResult>`），保证弹窗关闭时（无论确认、取消还是切场中断）均严格触发一次结果回调，杜绝回调悬挂。

---

## 3. 六大业务模块详细设计

### 3.1 独立 VR 主菜单场景（`Assets/Scene/MainMenu.unity`）

- **构建顺序**：接入 `ProjectSettings/EditorBuildSettings.asset` 首位（Build Index `0`），作为打包后的启动首景。
- **最小化装配（无战斗负担）**：
  - 仅挂载轻量化 XR Rig（`Camera` + 双手追踪数据源 `MainMenuHandInputProvider`，实现与 `LinearRpgController` 相同的 `PlayerHandObservation` 输出接口），不加载 `SkillCatalog`、敌人池与关卡脚本，保障冷启动秒开与低功耗。
  - **场景空间设计（「方圆界 · 天仪静枢」序庭）**：
    - 地面铺设低对比玄石圆台与微亮青铜方圆界刻度环（提供稳定的水平地平线与重力参考，避免黑空眩晕）。
    - 背景环绕缓转（`4°/s`）的极简低面青铜天仪环组与远景青灰薄云天空（`< 5000` 面、`< 10` Draw Calls）。
    - 主角位置：出生点固定于圆台中心，正前方 `1.35 m`、高度低于眼平线 `6°`（约 `-0.14 m`）呈现 `MainMenuPanel`。
- **`MainMenuPanel` 布局与功能**（宽 `1.05 m`，高 `0.78 m`）：
  - **顶部匾额**：温玉篆印《考工律度》＋ 副题「先秦考工 · 律度量衡」。
  - **主操作列（左/中主柱）**：
    1. **继续游戏**：读取 `SaveSlotCatalog.FindMostRecent()`。有有效档案时高亮鎏金边框并附副文（如 `槽一 · 第二章 断衡悬道 · 检查点 CH02_HUB`）；无有效档案时置灰不可交互。
    2. **开始新游戏**：打开 `SaveSlotPanel(NewGameSelect)` 选槽（若 3 槽均空可直接指定槽一或由玩家确认槽一开局）。
    3. **读取存档 / 章节**：打开 `SaveSlotPanel(LoadAndChapter)`。
    4. **系统设置**：打开 `SettingsPanel`。
    5. **退出游戏**：弹出 `ConfirmDialogPanel` 确认后退出。
  - **右翼「律度概览牌」**：展示当前选中或最近档案的五正度铜叶收集剪影（规、矩、律、准、绳）与已习得术数，强化金石仪轨感。

### 3.2 多档案槽与章节选择系统（`SaveSlotCatalog` + `SaveSlotPanel`）

#### 磁盘结构与 v2 兼容性

严格复用 [RpgSaveStore.cs](../../Assets/scripts/Persistence/RpgSaveStore.cs) 的 `CurrentVersion == 2` JSON 信封、`profileId = "linear-rpg-player"` 校验及 `.tmp` 复读校验 + `File.Replace(..., .bak)` 原子写入机制，扩展**多档案槽目录隔离**：

```text
Application.persistentDataPath/
├── kaogong-chapter01-v2.json          # 遗留单槽旧档（只读兼容探测，不静默覆盖）
├── chapter02-suspended-path.json      # 遗留单槽旧档（只读兼容探测，不静默覆盖）
└── Saves/
    ├── slot-1/
    │   ├── slot-meta.json             # 轻量槽位摘要（最近章节、检查点显示名、铜叶数、气血/度力、更新时间）
    │   ├── kaogong-chapter01-v2.json  # 槽一：第一章 v2 存档（含 .bak）
    │   └── chapter02-suspended-path.json # 槽一：第二章 v2 存档（含 .bak）
    ├── slot-2/ ...
    └── slot-3/ ...
```

- **旧档迁移策略**：主菜单或读档面板检测到根目录存在遗留 v2 存档且 `Saves/` 全空时，展示一条独立的「历史本地档案（只读导入）」提示项，点击后经用户确认复制导入至选定档案槽，绝不静默删改根目录文件；既有开发者在编辑器直接 Play 首/二章（无 `ActiveSaveSlotContext` 注入）时，仍可保持原有 `saveFileName` 行为，避免破坏已有编辑模式回归。

#### 跨场景槽位路由（`ActiveSaveSlotContext` + `CampaignSceneRegistry`）

- `ActiveSaveSlotContext`（静态运行态会话上下文，标注 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` 清理）：
  - `int SlotIndex`（`1..3`，`0` 表示编辑器直开默认兼容路径）
  - `SlotLaunchMode Mode`（`ContinueSnapshot` / `NewGameFresh` / `ChapterJump`）
  - `string TargetScenePath`
  - `RpgProgressData PreloadedSnapshot`
- 整合 [LinearRpgController.SaveRouting.cs](../../Assets/scripts/logic/Rpg/LinearRpgController.SaveRouting.cs)：
  - 当 `Mode == NewGameFresh` 时，先清空目标槽位对应旧文件（在确认覆盖弹窗后执行），进场时向 `PrepareSaveEntry` 明确传出 `requestLoad = false`，彻底杜绝「开始新游戏却把旧检查点读出来」的问题。
  - 将 `LinearRpgController` 中 `SavePath` 解析改为：若 `SlotIndex in 1..3`，落盘至 `Path.Combine(Application.persistentDataPath, $"Saves/slot-{SlotIndex}", saveFileName)`；并同步更新 `slot-meta.json`。
  - 使用 `CampaignSceneRegistry`（`ScriptableObject` 配置资产）替代硬编码的 `AwakeningScene` / `CourtyardScene` / `SuspendedScene` 字符串判断，把首章三进与二章正式/白盒场景统一映射至对应章节槽位。

#### `SaveSlotPanel` 交互设计

- **顶部分栏页签**：`档案槽位（1–3）` ｜ `章节直达（按已解锁进度）`
- **档案卡片内容**：槽位号、当前章节名、检查点位置名、气血/度力、已解术法数 / 铜叶数、最近保存本地时间（`yyyy-MM-dd HH:mm`）；若 `.bak` 生效或文件损坏则以朱砂字标出状态。
- **操作流**：
  - **读档模式**：点击有档槽位 → 直接载入（主菜单）或弹 `ConfirmDialogPanel`「载入此档案将放弃当前未保存进度」（局内暂停时）；点击「删除存档」小按钮 → 弹 `ConfirmDialogPanel` 二次确认。
  - **新档模式**：点击空槽 → 直接新建并载入首章；点击已有档案槽 → 弹 `ConfirmDialogPanel`「槽位已有进度，确认覆盖并重新开始？」。
  - **章节直达页签**：列出第一章、第二章入口（可配置「仅显示已到达章节」或「测试模式下全开放」），允许玩家或测试人员选择以当前槽进度跨章进入或全新入章。

### 3.3 统一设置系统（`GameSettingsService` + `SettingsPanel`）

#### 与既有 `PlayerPrefs` 的 100% 向后兼容

通过代码审计确认当前工程已有 **5 个分散的 `PlayerPrefs` 偏好键**，且已被自动化测试（如 `WristTapChecks`、`GlyphPlayChecks`）直接断言。`GameSettingsService` 必须**原样读写这 5 个键**，实现准望匣与统一设置面板的双向实时同步：

| 设置项 | `PlayerPrefs` 键名 | 类型与默认值 | 现有真实归属 |
|---|---|---|---|
| 探索移动方式 | `NarutoVR.ExplorationMovement` | `int`（`ExplorationMovement`，默认沿用控制器配置） | [RpgLocomotionController.Exploration.cs](../../Assets/scripts/logic/Locomotion/RpgLocomotionController.Exploration.cs#L20) |
| 战斗移动方式 | `NarutoVR.CombatMovement` | `int`（`CombatMovement`，默认沿用控制器配置） | [RpgLocomotionController.Exploration.cs](../../Assets/scripts/logic/Locomotion/RpgLocomotionController.Exploration.cs#L21) |
| 轻辅助瞄准 | `NarutoVR.SkillAim.AssistEnabled` | `int`（`0/1`，默认 `1`） | [SkillAimProfile.cs](../../Assets/scripts/data/Skills/Core/SkillAimProfile.cs#L22) |
| 抬右手术法快览 | `NarutoVR.SkillStatus.RightHandEnabled` | `int`（`0/1`，默认 `1`） | [WristMenuController.cs](../../Assets/scripts/logic/Rpg/WristMenuController.cs#L53) |
| 结印候选提示卡 | `NarutoVR.SkillHints.Enabled` | `int`（`0/1`，默认 `1`） | [SkillInputController.cs](../../Assets/scripts/logic/Skills/SkillInputController.cs#L66) |

#### 新增系统设置键（`NarutoVR.Settings.*`）与运行期消费者

| 分类 | 设置项 | `PlayerPrefs` 键名 | 取值范围 / 选项 | 运行期生效目标 |
|---|---|---|---|---|
| **音画与字幕** | 主音量 | `NarutoVR.Settings.MasterVolume` | `0.0 ~ 1.0`（10 档游标，默认 `1.0`） | `AudioListener.volume`（不用于静音暂停，仅用户音量） |
| | 音乐音量 | `NarutoVR.Settings.MusicVolume` | `0.0 ~ 1.0`（10 档，默认 `0.8`） | `P1AudioManager` 探索/战斗 BGM 乘数 |
| | 音效与环境音量 | `NarutoVR.Settings.SfxVolume` | `0.0 ~ 1.0`（10 档，默认 `1.0`） | `P1AudioManager` 环境/空间声道、`SkillAudioPlayer`、`WristMenuView` |
| | 旁白语音音量 | `NarutoVR.Settings.VoiceVolume` | `0.0 ~ 1.0`（10 档，默认 `1.0`） | `NarrationController.VoiceSource` |
| | 字幕显示 | `NarutoVR.Settings.SubtitlesEnabled` | `bool`（默认 `true`） | `OpeningSubtitlePresenter` |
| | 字幕字号 | `NarutoVR.Settings.SubtitleSize` | `0=标准 / 1=大字` | `OpeningSubtitlePresenter`（`28pt / 34pt`） |
| | 字幕跟随 | `NarutoVR.Settings.SubtitleFollow` | `0=惰性随动 / 1=固定前下` | `OpeningSubtitlePresenter` |
| **移动与舒适** | 防晕定目帘强度 | `NarutoVR.Settings.ComfortVignette` | `0=关 / 1=轻 / 2=强` | 驱动探索快跑/滑步/吊篮期间的视野边缘定目帘（复用/扩展 `PlayerHitVignette` / `OpticalVistaCurtain` SPI 渲染管线） |
| | 受击视野提示 | `NarutoVR.Settings.HitVignette` | `bool`（默认 `true`） | `PlayerHitVignette` |
| | 站/坐姿高度补偿 | `NarutoVR.Settings.HeightOffset` | `-0.30 ~ +0.30 m`（步进 `0.05 m`，默认 `0`） | `RpgLocomotionController.rigFloorOffset` 叠加偏移 |
| **术法与辅助** | 离线语音口令识别 | `NarutoVR.Settings.VoiceCastEnabled` | `bool`（默认 `true`） | `SkillVoiceReceiver` 开关 + 局内提供「重试麦克风」按钮 |
| | 准望匣入口方式 | `NarutoVR.Settings.WristActivation` | `0=朱砂扣/点腕 / 1=旧版握拳` | `WristMenuSettings.activation` |

#### `SettingsPanel` 界面结构

- 左侧 4 枚竖向页签圭牌：**「移动与舒适」「音画与字幕」「术法与辅助」「设备与校准」**。
- 右侧滚动/分页条目区（单页最多 5 行，确保字号 `>= 26pt`、距头 `0.95 m` 视角舒适）：
  - **开关行**：温玉双态滑扣（开=青玉/鎏金，关=玄石暗铜）。
  - **分档游标行**：`「－」按钮 ＋ 10 格/多档 Gauge_Track ＋ 数值读数 ＋「＋」按钮`（VR 射线轻捏点按左右步进键比空气拖滑条准确得多，彻底规避追踪抖动误调）。
  - **校准页动作**：提供「重置正前方视角（XR Recenter）」及「麦克风权限检测 / 重试」按钮。
- 底部操作栏：**「恢复本页默认」（经二次确认）** ｜ **「返回」**（修改即时生效，`0.25s` 防抖写入 `PlayerPrefs`）。

### 3.4 准望匣集成与演进策略（`WristMenuController` / `WristMenuView`）

1. **物理器物与现有体验零退化**：
   - 保留 [ZhunwangWristDisplay.cs](../../Assets/scripts/ui/Rpg/ZhunwangWristDisplay.cs) 实例化 20 格气血/度力刻尺、`ZhunwangPressButton` 朱砂扣按压穿越检测、`WristTapSwitch`、右手掌心快览 `_rightGlance` 及 `TeachingSealPhoto.shader` 四点各向异性手印图版。
2. **新增「系统 / 暂停」入口**：
   - 在 `WristMenuView` 启动器（`_launcher`）顶部标题栏右侧或底部功能区增加一枚朱砂错金图标按钮 **`"pause"`（系统 / 暂停）**。
   - 玩家点击 `"pause"` 后，`WristMenuController` 执行：
     1. 自动收起准望匣启动器（`State` 退出并释放腕部输入所有权）；
     2. 调用 `UIRouter.Open("PauseMenu")` 弹出世界空间暂停面板。
3. **两阶段平滑演进**：
   - **Phase 1–3（桥接共存）**：`WristMenuView` 维持现有接口不变，仅通过适配器向 `UIRouter` 汇报 `WristOwnsInput` 并响应 `"pause"` 命令，**确保现行 8 套腕匣/点按/生命周期回归测试（`WristMenuChecks` 等）零破坏**。
   - **Phase 4（可选重构）**：在全套回归稳定后，将 `WristMenuView` 的 `_launcher` 与 `_panel` 拆分迁移为继承 `KaogongUIPanelBase` 的 `WristLauncherPanel` 与 `WristTeachingPanel`，彻底移除 `TargetCount = 16` 硬编码。

### 3.5 局内暂停系统（`GamePauseService` + `PauseMenuPanel`）

#### 核心铁律：绝不修改全局 `Time.timeScale = 0`

遵循 [TIME_SCALE_SYSTEM_DESIGN_ZH.md](TIME_SCALE_SYSTEM_DESIGN_ZH.md) 第 1 节：直接置 `Time.timeScale = 0` 会冻结物理同步、手部追踪与基于 `Time` 的交互计时并加剧 VR 眩晕。本系统采用 **「`TimeManager.SystemPause` 局部冻结 + `LinearRpgController` 逻辑暂停」** 双层机制：

1. **第一层：`TimeManager` 局部时间冻结**：
   - 触发暂停时，`GamePauseService` 调用：
     `TimeManager.Instance.PushRequest(activeScene, pauseSource, TimeScaleTargetMask.AllExceptPlayer, TimeScaleCategory.SystemPause, 0f, -1f, TimeScalePreemptionPolicy.ForceOverride);`
   - `SystemPause = 100` 为最高优先级，立即抢占 `GlyphFocus (30)`、`DodgeSlow (20)`、`HitStop (40)`，将场景内全部已注册敌人、Boss、投射物、吊篮与机关冻结为 `0f`；取消暂停时 `CancelRequest(pauseSource)`，若玩家此前正处于画符心境或闪避慢放中，`TimeManager` 会**自动无缝回退到该次高优先级倍率**。
2. **第二层：玩家输入与非 `ITimeScalable` 模块暂停协调**：
   - 拆分 `LinearRpgController` 原有的单一 `paused` 标志为：
     - `OsAppPaused`（仅由 `OnApplicationPause(true/false)` 控制，系统切后台/摘头显休眠时仍清理施法并置暂停）；
     - `MenuPaused`（由 `GamePauseService.IsMenuPaused` 驱动）。
   - `MenuPaused == true` 期间：
     - **冻结**：`GameTime` 累加、`Player.Tick`、玩家移动（`RpgLocomotionController`）、结印/语音施法（`SkillInputController`）、墨规笔画符（`GlyphPenController` 暂停采笔而不销毁已画进度）、物理抓取；
     - **音频与旁白**：`P1AudioManager` 切入暂停压低（BGM 降至 `-14 dB` 或暂停推进，保留 UI 交互确认音正常发声）；`NarrationController` 挂起当前句播放（`VoiceSource.Pause()`）并冻结句间等待剩余时长；
     - **保持 1.0 原速**：`Input.SampleHands(Time.unscaledTimeAsDouble)`、`KaogongUIPointerInteractor`（右手射线轻捏）、头显六自由度渲染与 `KaogongUIPanelBase.OnTick(Time.unscaledDeltaTime)` 保持流畅 90Hz 响应。
3. **解除「暂停时不可读档/恢复检查点」的死锁**：
   - 当前 [LinearRpgController.cs](../../Assets/scripts/logic/Rpg/LinearRpgController.cs#L818) 与 [LinearRpgController.SaveRouting.cs](../../Assets/scripts/logic/Rpg/LinearRpgController.SaveRouting.cs#L207) 显式检查 `if (paused || Time.timeScale <= 0) return Reject(...)`。
   - 因此，当玩家从 `PauseMenuPanel` 点击「恢复检查点」或「读取存档」并二次确认后，必须按固定时序执行：
     `UIRouter.CloseAll()` → `GamePauseService.ReleaseForTransition()`（先解除 `MenuPaused` 与 `SystemPause` 请求）→ 再调用 `RestoreCheckpoint()` 或 `LoadSelectedSave(...)` / `SceneTransitionService`。

#### `PauseMenuPanel` 布局设计

- **空间定位**：打开瞬间在玩家正前方 `0.85 m`、低于视平线 `8°` 处以 `WorldPinned` 定锚展开（支持轻拉顶部铜梁移动），背景仅使用面板自身的玄漆衬框，**不遮暗四周三维古建环境**，保持 VR 空间方向感。
- **信息头**：显示「暂停 · 当前章节名 · 检查点名称」、当前槽位号及「最近已保存 / 有待落盘进度」状态徽标。
- **按钮列**：
  1. **继续游戏**（主按钮，鎏金边框；亦可用关闭/返回键触发）
  2. **恢复最近检查点**（弹出 `ConfirmDialogPanel`：「将回到本阶段检查点，未保存目标将重置」）
  3. **读取存档 / 切换章节**（压栈打开 `SaveSlotPanel`，叠于暂停菜单之上）
  4. **系统设置**（压栈打开 `SettingsPanel`）
  5. **返回主界面**（触发未落盘检测 → `ConfirmDialogPanel` → 切回 `MainMenu.unity`）
  6. **退出游戏**（触发未落盘检测 → `ConfirmDialogPanel` → 结束应用）

### 3.6 场景加载与安全退出闭环（`SceneTransitionService` + `ConfirmDialogPanel`）

- **`SceneTransitionService`**：
  - 统一对外入口：`LoadMainMenu()`、`StartNewGame(slotIndex, chapterId)`、`LoadSave(slotSummary)`、`JumpToChapter(slotIndex, chapterId)`。
  - 在发起 `AsyncSceneLoader.TryLoad` 前，依次执行：`UIRouter.CloseAllForSceneChange()` → `GamePauseService.ReleaseForTransition()` → 向 `SceneLoadingOverlay` 注入目标章节标题与天工箴言。
- **未保存进度保护与退出流程**：
  - 点击「返回主界面」或「退出游戏」时，先检查 `LinearRpgController.CheckpointSavePending`：
    - 若存在待写快照，优先执行一次 `PersistCheckpoint(true)`；
    - 若仍处于 `CheckpointSavePending` 或 `WritesBlocked`（磁盘写入受阻），在 `ConfirmDialogPanel` 正文中以**朱砂红警示**提示「当前检查点尚未写入磁盘，强行退出将丢失最近阶段进度」，由玩家明确二次确认后再执行切场或 `Application.Quit()`（编辑器 Play 模式下执行 `EditorApplication.isPlaying = false`）。

---

## 4. 现行工程核查出的 6 个耦合点与风险护栏

通过对 `NarutoVR-PICO` 源码逐行核查，落地编码前须先解决或规避以下 6 个真实耦合点：

| # | 核查位置与现状 | 风险说明 | 架构对策 |
|---|---|---|---|
| 1 | [LinearRpgController.cs](../../Assets/scripts/logic/Rpg/LinearRpgController.cs#L221)<br>`bool paused;` 单一标志同时服务于 `OnApplicationPause` 与主循环暂停 | 若直接复用 `paused` 驱动菜单暂停，会导致切后台恢复时误解开菜单暂停，或触发 `OnApplicationPause` 清空手持/重置状态；且第 536 行会把 `hardBlocked = true` 传给腕匣。 | 拆分为 `osAppPaused` 与 `menuPaused`，提供 `IsPaused => osAppPaused || menuPaused`；`menuPaused` 时仅冻结游戏逻辑与世界 `TimeManager`，保持手部输入供 `UIRouter` 交互。 |
| 2 | [LinearRpgController.SaveRouting.cs](../../Assets/scripts/logic/Rpg/LinearRpgController.SaveRouting.cs#L20-L58)<br>硬编码 3 个场景路径且 `saveFileName` 直接拼在 `persistentDataPath` 根目录 | 无法识别 `Chapter01_ThreeJinWhitebox.unity` / `Chapter02_SuspendedPath_V3Whitebox.unity`，且多档案槽需要 `Saves/slot-{n}/` 子目录隔离。 | 新增 `CampaignSceneRegistry` 映射资产与 `ActiveSaveSlotContext`；当 `SlotIndex == 0`（编辑器直跑）保留兼容，当 `SlotIndex in 1..3` 自动路由至对应槽目录。 |
| 3 | [CombatRoomEncounter.cs](../../Assets/scripts/logic/Rpg/CombatRoomEncounter.cs) 与 [NarrationController.cs](../../Assets/scripts/logic/Voice/NarrationController.cs#L124) | [TIME_SCALE_SYSTEM_DESIGN_ZH.md](TIME_SCALE_SYSTEM_DESIGN_ZH.md#L173) 已指出 `CombatRoomEncounter` 定时刷怪尚未接入 `ITimeScalable`；`NarrationController` 的 `RemainingDelay` 使用 `Time.timeAsDouble`，`SystemPause` 不会停住这两处计时。 | 在 `GamePauseService` 中显式订阅/通知 `CombatRoomEncounter`（暂停刷怪协程/计时）与 `NarrationController`（增加 `SetPaused(bool)` 暂停音轨并顺延 `DelayUntil`）；其余已接入 `ITimeScalable` 的敌人/投射物/机关由 `TimeManager` 自动冻结。 |
| 4 | [WristMenuView.cs](../../Assets/scripts/ui/Rpg/WristMenuView.cs#L66)<br>`private const int TargetCount = 16;` | 在 `WristMenuView` 直接增减按钮若忘记同步修改 `TargetCount`，会触发 `EnsureBuilt()` 每帧反复重建销毁 UI（`_targets.Count != TargetCount`）。 | Phase 1–3 在 `WristMenuView` 增加 `"pause"` 按钮时同步更新目标数量或改为动态计数校验；新面板全部基于 `KaogongUIPanelBase` 动态注册，彻底根除硬编码常量。 |
| 5 | [SceneLoadingOverlay.cs](../../Assets/scripts/logic/Environment/SceneLoadingOverlay.cs#L49)<br>当前使用 `RenderMode.ScreenSpaceCamera`（`planeDistance = 1.5f`） | 虽然已套用天工金石玉牌与浑仪环，但仍随相机跟随；若直接大改，需注意不破坏已有 `SceneLoadingOverlay` 自动化检查。 | 先由 `SceneTransitionService` 复用现有 `SceneLoadingOverlay` 契约并注入章节/箴言文案；后续按需将其底衬升级为开场对齐地平线的 World-Space 静枢穹室。 |
| 6 | 独立主菜单场景无 `LinearRpgController` | 当前手部追踪与 `PlayerHandObservation` 采集封装在 `RpgInputCoordinator` / `SealLab` 中，主菜单若直接挂 `LinearRpgController` 会引入整套关卡/技能校验报错。 | 抽取轻量化 `MainMenuHandInputProvider`（仅驱动 `SealLab` / OpenXR Hands 生成 `PlayerHandObservation`），喂给通用的 `KaogongUIPointerInteractor`。 |

---

## 5. 分阶段实施路线图与验收标准

### Phase 1：UI 基类框架与核心服务（预计可独立先行验收）
- **交付物**：
  - `Core/UI/*` 枚举与模型、`KaogongUIPanelBase`、`KaogongModalPanelBase<TResult>`、`KaogongUIWidgetFactory`、`KaogongUIPointerInteractor`、`UIRouter`、`ConfirmDialogPanel`、`GamePauseService`。
- **验收标准**：
  - `dotnet build`（Runtime / Editor）0 错误；
  - 新增 EditMode 单元测试覆盖：栈式推入/弹出与 `OnBlur`/`OnFocus` 互斥、`KaogongModalPanelBase` 异步/回调结果幂等性、`TimeManager.SystemPause` 抢占与自动回退 `GlyphFocus`/`DodgeSlow`。

### Phase 2：多档案槽存档系统 + 独立主菜单 + 统一设置
- **交付物**：
  - `SaveSlotCatalog`、`ActiveSaveSlotContext`、`CampaignSceneRegistry`、`GameSettingsService`、`SceneTransitionService`、`SaveSlotPanel`、`SettingsPanel`、`MainMenuPanel`、`Assets/Scene/MainMenu.unity`（并写入 `EditorBuildSettings` 首位）。
- **验收标准**：
  - 多槽 v2 读写/原子替换/`.bak` 恢复/旧档只读探测 EditMode 测试全过；
  - 5 个既有 `PlayerPrefs` 偏好键双向兼容回归全过；
  - 主菜单 D3D11 / SPI 渲染静态截图与按键点击跳转首章自动验证通过。

### Phase 3：局内准望匣集成与暂停闭环
- **交付物**：
  - `WristMenuView` / `WristMenuController` 接入 `"pause"` 按钮与 `UIRouter` 桥接；
  - `LinearRpgController` 拆分 `menuPaused` 与槽位路径路由；
  - `PauseMenuPanel`、音频与 `NarrationController` 暂停联动。
- **验收标准**：
  - 既有 8 套腕匣/点腕/生命周期检查及 `TimeScaleChecks` 全量保持 PASS；
  - PlayMode 模拟「战斗中开准望匣 → 点暂停 → 调设置 → 恢复检查点 → 返回主界面 → 继续游戏」全链路 PASS；
  - PICO 真机打包安装验证主菜单启动、裸手射线轻捏、暂停冻结与帧率无回退。

### Phase 4（可选）：`WristMenuView` 基类化迁移与 Quest 同步
- 将 `WristMenuView` 重构为 `KaogongUIPanelBase` 子类统一归口 `UIRouter`，并按需同步至 `d:\UnityProjects\NarutoVR` 主仓。

---

## 6. 已确认决策与本次实际落地对照（2026-12-10）

原提案中的 4 项待拍板点已由用户确认，并已完成代码与场景落地：

1. **目标场景映射**：
   - 「开始新游戏」默认进入 [Chapter01_ThreeJinWhitebox.unity](../../Assets/Scene/Chapter01_ThreeJinWhitebox.unity)；
   - 章节直达第二章进入 [Chapter02_SuspendedPath_V3Whitebox.unity](../../Assets/Scene/Chapter02_SuspendedPath_V3Whitebox.unity)；
   - 已在 `EditorBuildSettings.asset` 按 `[0] MainMenu.unity` → `[1] Chapter01_ThreeJinWhitebox.unity` → `[2] Chapter02_SuspendedPath_V3Whitebox.unity` 完成排布。
2. **纯裸手交互边界**：
   - 不接入任何 PICO 手柄 Menu 键；局内通过左腕准望匣底部「暂停菜单」按钮（以及 PC 调试 `ESC` 键）呼出暂停。
3. **准望匣减负收拢**：
   - 准望匣启动器底部原有的「探索移动」「战斗移动」「轻辅助瞄准」已全部收拢至 [SettingsPanel.cs](../../Assets/scripts/ui/Panels/SettingsPanel.cs)，准望匣底部改为「系统设置（`settings`）」与「暂停菜单（`pause`）」（总目标数由 16 收敛至 15）。
4. **统一基类落地命名与继承关系**：
   - 拉取并基于 `D:\UnityProjects\Campus_Monopoly` 的 `UIBase` / `UIManager` 完成本地化改造，实际落盘为 [UIBase.cs](../../Assets/scripts/ui/Core/UIBase.cs)、[UIModalBase.cs](../../Assets/scripts/ui/Core/UIModalBase.cs) 与 [UIManager.cs](../../Assets/scripts/ui/Core/UIManager.cs)；
   - [WristMenuView.cs](../../Assets/scripts/ui/Rpg/WristMenuView.cs) 与 [MainMenuPanel.cs](../../Assets/scripts/ui/Panels/MainMenuPanel.cs)、[SaveSlotPanel.cs](../../Assets/scripts/ui/Panels/SaveSlotPanel.cs)、[SettingsPanel.cs](../../Assets/scripts/ui/Panels/SettingsPanel.cs)、[PauseMenuPanel.cs](../../Assets/scripts/ui/Panels/PauseMenuPanel.cs)、[ConfirmDialogPanel.cs](../../Assets/scripts/ui/Panels/ConfirmDialogPanel.cs) 已全部直接继承 `UIBase` / `UIModalBase<bool>`。

### 本次自动化验证结果（硬件实测 `hardwareTested=false`）
- `dotnet build`（`Core` / `Persistence` / `Runtime` / `Editor` 四个工程）：`0` 错误（UI 新增与修改代码 `0` 警告）；
- `KaogongUISystemChecks.RunBatch`：`EXIT=0`，`PASS TOTAL=86`（覆盖 `UIBase`/`UIManager` 栈式焦点与模态回调、`WristMenuView` 继承 `UIBase` 及 15 目标、`SaveSlotCatalog` 多槽 v2 与旧档导入、`GameSettingsService` 5 个旧 `PlayerPrefs` 兼容、`GamePauseService` 局部暂停与 `TimeManager.SystemPause` 回退、`NarrationController.SetMenuPaused` 与 `MainMenu.unity` 着色器审计）；
- `KaogongUIRedesignChecks.RunBatch`：`EXIT=0`，`atlas=16, wristMenu=54, wristTap=28, wristLifecycle=7, wristEase=22, uiChecks=176`；
- `TimeScaleChecks.RunBatch`：`EXIT=0`，`PASS TOTAL=7`（`Logs/time-scale-checks.txt`）。


---

## 7. 缺陷审阅修复与交互/音效增强落地（2026-12-10）

围绕实机可用性与交互打磨，对初版 UI 系统完成以下加固（详见审阅记录 [UI-SYSTEM-AUDIT-FIX-20261210-CODE](../模型交火/代码审阅交接.md#ui-system-audit-fix-20261210-code-ui-系统缺陷审阅手腕射线校正与音效解谜反馈核查) 与需求记录 [UI-SYSTEM-AUDIT-FIX-20261210-REQ](../模型交火/需求变更交接.md#ui-system-audit-fix-20261210-req-ui-缺陷修复主菜单手腕射线校正与视觉交互音效优化)）：

1. **手腕射线与主菜单 6DoF 修复**：
   - [MainMenuHandInputProvider.cs](../../Assets/scripts/ui/Services/MainMenuHandInputProvider.cs) 与 [KaogongUIPointerInteractor.cs](../../Assets/scripts/ui/Core/KaogongUIPointerInteractor.cs) 强制以右手手腕坐标为唯一射线起点，采用腕掌骨加权主轴及 `0.28s` 捏合锁向平滑，避免食指捏合引起的射线陡降偏移，并在主菜单增加轻量级 URP 腕部定位环与捏合光点，射线准星前移 `5mm` 消除 Z-fighting。
   - [MainMenuSceneBuilder.cs](../../Assets/scripts/logic/Editor/UI/MainMenuSceneBuilder.cs) 为 `Main Camera` 装配 `UnityEngine.InputSystem.XR.TrackedPoseDriver`，并将 [KaogongUIAudioBank.asset](../../Assets/Resources/KaogongUI/KaogongUIAudioBank.asset) 绑定至 `Assets/Audio/KaogongOpenAudio/03_UI_准望匣与墨规画符/` 的 4 枚真实国风 UI 音效。
2. **帧序竞争消除与栈式视觉隔离**：
   - 彻底解耦 [UIManager.cs](../../Assets/scripts/ui/Core/UIManager.cs) 桌面鼠标通道（`StepDesktopMouseOnly`），不再以空观测覆盖 `LateUpdate` 手部捏合态；引入 `0.15s` 开/关防穿透保护窗口、`RecenterTopPanel()` 一键置中、按栈索引递增动态 `Canvas.sortingOrder`、同层 `SystemMenu` 压栈自动隐藏下层画布、以及 `ModalDialog` 打开时紧邻下层 `0.42` 透明度降暗聚焦。
   - 修复 [UIBase.cs](../../Assets/scripts/ui/Core/UIBase.cs) 未构建活跃宿主的 `IsOpen` 误判、[SaveSlotPanel.cs](../../Assets/scripts/ui/Panels/SaveSlotPanel.cs) 三槽全满导入旧档静默覆盖、[PauseMenuPanel.cs](../../Assets/scripts/ui/Panels/PauseMenuPanel.cs) 离开刷盘条件，以及 [AsyncSceneLoader.cs](../../Assets/scripts/logic/Environment/AsyncSceneLoader.cs) / [SceneTransitionService.cs](../../Assets/scripts/ui/Services/SceneTransitionService.cs) 同场景档案重载能力。
3. **验证状态**：`dotnet build` 四工程 `0` 错误，`KaogongUISystemChecks`（`PASS TOTAL=101`）、`KaogongUIRedesignChecks`（`passed=true, uiChecks=176`）、`TimeScaleChecks`（`PASS TOTAL=7`）全部通过（`hardwareTested=false`）。
