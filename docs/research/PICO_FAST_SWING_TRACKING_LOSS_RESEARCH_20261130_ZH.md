# PICO 裸手快速挥动丢追（雷光剑）与解密转身丢追：业界方案调研与工程落地方案

- **日期**：2026-11-30
- **目标工程**：`D:\UnityProjects\NarutoVR-PICO`（PICO 4 Ultra / PICO Unity OpenXR SDK 1.4.1 / Unity XR Hands 1.7.2）
- **调研范围**：代码现状诊断 + 2026-11-30 实机日志证据 + 业界（Meta Quest 3 / Interaction SDK、PICO OpenXR、Apple Vision Pro、裸手近战代表作）最佳实践 + 分级（P0 / P1 / P2）精确改造方案。

---

## 一、核心结论摘要

光学裸手追踪（无手柄 IMU）在**高速挥臂（运动模糊 + 自遮挡）**与**快速转身（手部瞬时滑出四目相机视锥 FOV）**时必然出现 50–400ms 的追踪中断或关节退化。这是传感器物理上限，不可能单靠调高帧率彻底消除。

当前工程体验差的核心原因，并非仅仅是 PICO 硬件丢追，而是**上层代码对 1–5 帧的短暂丢追采取了“零容忍 / 立刻重置 / 立刻隐身 / 施加冷却惩罚”的硬断开策略**，形成了“为了出波越甩越快 → 越快越丢追 → 丢追清空采样并加 0.25s 死区 → 玩家甩得更猛”的恶性循环。

**最立竿见影的 P0 破局路径**：
1. **状态解耦**：将雷光剑的**“持握/存在态”**（长宽限 0.45s + 惯性外推，挥砍中绝不闪灭）与**“挥砍冲量/出波判定”**彻底分离。
2. **打通丢追期的挥砍识别与恢复**：允许 `estimated`（仅腕骨）参与挥动识别，并新增**短丢追阻尼外推（≤120ms）+ 跨断帧弦长判定（Bridge Swing）**，把原本被 `gap` 直接吞掉的高速挥砍救回来；同时修复 `PicoHandDisplay.Lost()` 零延迟瞬隐导致的剑身闪烁。
3. **新增“转身 / 视锥边缘保护（Turn & FOV-Exit Grace）”**：监测 HMD Yaw 角速度与手部相对视锥边界，解密后快速转身时自动延长持握宽限（0.35s → 1.0s）、锁住道具不掉落、手/剑平滑停靠腰侧而非闪灭。

---

## 二、当前代码与实机日志深度诊断

### 2.1 雷光剑快速挥动丢追的 6 重级联失效链

| 序号 | 位置（文件与符号） | 现状行为 | 高速挥砍时的实际后果 |
|---|---|---|---|
| **1** | `ThunderSwordCast.cs:183-195, 240-247` (`Tick`, `ResetSamples`) | 一旦整手/腕骨丢追（`!fullGrip && !estimated`），哪怕仅丢 1–3 帧，立刻调用 `ResetSamples()`：`previousTime = NaN`、`strike = null`、`melee.ResetTracking()`、`bladeTrail?.Clear()`；超过 `trackingHideDelay (0.18s)` 后 `sword.SetActive(false)`。 | 挥砍中段刚达到最高速度时只要模糊 1 帧，前面累积的挥砍位移、近战打击窗口、刃轨全部归零。 |
| **2** | `ThunderSwordCast.cs:122-132` (`RenderGrip`) + `PicoHandDisplay.cs:124-127, 330-338, 595-601` (`Lost`, `Hide`, `TryGetPalmPose`) | `XRHandSubsystem.trackingLost` 触发时，`PicoHandDisplay.Lost()` **零延迟直接调用 `Hide()`**（关闭 `skin.enabled` 且清空 `lastWrist`）。`RenderGrip()` 读取 `displayHand.TryGetPalmPose()` 立即返回 `false`，随即将所有 `swordRenderers` 置为 `forceRenderingOff = true`。 | **渲染层比逻辑层死得更快**：即便逻辑层配了 `trackingHideDelay = 0.18s`，丢追第 1 帧手和雷光剑就会在眼前瞬间闪灭（实机录屏 `ScreenRecording_2026.11.30-03.27.12.mp4` 在 `00:42–00:51` 雷光剑战斗中已直接复现：`00:48` 快速挥砍/转身时双手瞬间消失，`00:51` 右手才突兀闪回）。此外 `DisplayHand` 的 `SmoothTauSeconds = 0.030s` 和 `MaxJumpAngleDegrees = 45°`（391–397行）在高速挥砍时会拖慢视觉剑身并削角。 |
| **3** | `ThunderSwordCast.cs:296, 313-317` (`Sample`) | 当手指模糊但腕骨仍有效时进入 `estimated = true`（`picoGripGrace = 0.09s`），但第 296 行写死 `else if (!estimated && Recognize(...))`，第 315 行写死 `if (estimated) melee.ResetTracking()`。 | 高速挥砍最常见的退化态是“手指丢、手腕在”，结果恰恰在挥砍峰值帧禁用了出波识别和近战扫掠。 |
| **4** | `ThunderSwordCast.cs:280-295` (`Sample` 的 `gap` 分支) + `雷光剑效果.asset` | 丢追 60–150ms 后在挥砍终点重获追踪时，因 `dt > sampleGap (0.12s)` 或单帧位移超过 `wristJump (0.26m)` / `tipJump (0.50m)`，必然命中 `gap = true`：清空本次挥砍并重置 `anchor`，且丢追超过 `picoGripGrace (0.09s)` 后会施加 **`armedAt = now + rearmDelay (0.25s)` 冷却死区**。 | 玩家甩完一刀不仅没出波，连紧接着的反手回斩也会被 `0.25s` 死区吞掉。实机日志 `Logs\PicoLive1130\skill-casts\20261129-192458-...jsonl` 中，两次成功命中（`thunder-sword:...:1` 与 `:2`）分别在 `182.436s` 和 `187.655s`，间隔高达 **5.22 秒**（远高于 `waveInterval = 0.85s`）。 |
| **5** | `雷光剑效果.asset:28-30` | 触发阈值偏高：`swingDistance = 0.40m`、`minSwingSpeed = 1.8 m/s`、`minimumHandTravel = 0.16m`。 | 迫使玩家用 >2.0–3.5 m/s 的高线速度猛甩手臂，直接撞上光学摄像头运动模糊极限。 |
| **6** | `SealXRHandsSource.cs:70-74` (`Read`) | `if (!jointsUpdated) return;` 直接丢弃 OpenXR 仅更新 `RootPose` 而未更新 26 关节的帧；且 `XR_EXT_hand_interaction` 的 `devicePose (gripPose)` 未作降级回退。 | 丢弃了本可维持腕部连续轨迹的根姿态数据，加快了样本在 `staleAfterSeconds (0.12s)` 后过期。 |

### 2.2 解密完快速转身时的丢追问题

- **物理机制**：玩家在 `OpeningLeafPuzzle`（解开圆盘、捏起铜叶、插入卡槽）后常做 90°–180° 快速转身（HMD Yaw 角速度瞬时可达 180°–360°/s）。此时头显 IMU 立即更新朝向，但双手因惯性滞后于头显相机视锥（FOV Exit），或相对相机产生高速横向运动模糊，导致 150–500ms 的追踪中断。
- **代码表现**：
  1. **`PicoHandDisplay.cs:124-127`**：`Lost()` 零延迟隐身，转身瞬间双手闪灭，转正后突兀闪现。
  2. **`OpeningLeafPuzzle.cs:29, 165-195`**：虽然已有 `leafTrackingGrace = 0.35s`，但大幅转身常超过 0.35s，触发第 174 行 `DropTracking()` 并在 2s 后 `Recall()` 把铜叶弹回原处；且转身刚恢复时第 189–194 行要求 `reconfirmGrip`（必须立刻测到 `PinchDown(pinchClose)`），视野边缘手指半遮挡时极易导致捏合失败而意外脱手。
  3. **`ThunderSwordCast.cs:282`**：持剑转身若触发 `rigJump > 25°` 或丢追 > `0.18s`，剑身隐藏并在恢复后叠加 `rearmDelay = 0.25s`，转身面对敌人第一刀容易挥空。
  4. **系统性缺失**：全工程输入层没有检测 **HMD Yaw 角速度** 或 **手部是否处于相机视锥边缘**，因此无法区分“玩家主动松手/放下”与“转身出框导致的暂时丢追”。

### 2.3 SDK 与 OpenXR 配置核查结果

通过检查 `Assets\Resources\PICOProjectSetting.asset`、`Assets\XR\Settings\OpenXR Package Settings.asset` 以及 `PICO Unity OpenXR SDK 1.4.1` 源码，确认现状如下：
1. **60Hz 高频手追已勾选**：`PICOProjectSetting.asset` 中 `isHandTracking: 1`、`highFrequencyHand: 1`（打包时由 `PICOModifyAndroidManifest.cs:248` 写入 `Hand_Tracking_HighFrequency="1"`）。
   - **但实机日志存在异常信号**：`20261129-192458-...jsonl` 的 `gates` 字段显示多帧 `骨骼间隔 0.028s ~ 0.032s`（约 31–35Hz，而非 60Hz 的 16.7ms），同时 `logcat` 捕获到 `UnityMain` RT Watchdog 软超时（`03:22:28.723`, `51 ticks`）。需在打包验证时确认最终 APK 的 `AndroidManifest.xml` 是否确实包含 `Hand_Tracking_HighFrequency="1"`，并排查是否因主线程卡顿或 `SealXRHandsSource` 仅订阅 `UpdateType.Dynamic` 导致 PICO CV 线程降频/脱步。
2. **手追支持模式仍是混合模式**：`PICOProjectSetting.asset:27` 中 `handTrackingSupportType: 0`（即 `HandTrackingSupport.ControllersAndHands`）。PICO 官方建议纯手势应用优先设为 `HandsOnly`，以避免附近手柄微动触发手追/手柄切换干扰。
3. **`XR_EXT_hand_interaction` 已启用但未用于武器/腕部回退**：`OpenXR Package Settings.asset:626-635` 已开启 `HandInteractionProfile Android`，`WristHandChannels.cs:36-50` 仅用它读取 `pointer`（射线）和 `pinchValue`（捏合），尚未读取 `hand.devicePose`（OpenXR `gripPose`）作为 26 关节退化时的备用握姿通道；`PalmPoseInteraction Android`（`XR_EXT_palm_pose`）当前为关闭状态。

---

## 三、业界最佳实践调研（Meta / PICO / Vision Pro / 裸手近战）

### 3.1 光学丢追物理恢复：阻尼惯性外推 + 临界阻尼回拉
- **Meta Hand Tracking 2.1+ / Fast Motion Mode & Wide Motion Mode (WMM)** 与 **裸手物理引擎（如 Hand Physics Lab）** 的通用做法：
  - **禁止“丢追即归零/瞬隐”**：维护最近 3–5 帧（约 50–80ms）的手腕/剑柄环形历史，计算平滑线速度 $\mathbf{v}_0$ 与角速度 $\boldsymbol{\omega}_0$。
  - **短窗阻尼惯性外推（Exponentially Damped Ballistic Extrapolation，80–150ms）**：丢追瞬间用指数衰减速度继续推进姿态，既避免“手/剑突然冻住”，又防止无限飞出视野：
    $$\mathbf{p}(t) = \mathbf{p}_0 + \mathbf{v}_0 \cdot \frac{1 - e^{-\lambda t}}{\lambda}, \quad \lambda \in [8, 14]\,\text{s}^{-1}$$
    旋转同理沿 $\boldsymbol{\omega}_0$ 做指数衰减四元数积分。
  - **重获追踪平滑回拉（Re-acquisition Blending，40–60ms）**：追踪恢复后，不瞬间跳变，而是将外推姿态在 40–60ms 内指数插值/临界阻尼弹簧融合回实测姿态，彻底消除视觉“闪现”。

### 3.2 裸手近战武器设计范式（雷光剑核心参考）
在无 IMU 的光学手追平台（Quest 裸手、PICO 裸手、Apple Vision Pro）做挥砍类武器，业界共识是**“绝不能把 1:1 刚性高频采样当作唯一攻击触发源”**：
1. **分离“持握/存在态”与“挥砍冲量态”**：
   - 武器召唤/持握态给予 **350–500ms 长宽限**（高速运动期甚至可到 600ms），保证挥砍途中**剑绝不消失、绝不自动收剑**。
2. **Committed Swing（过门槛即提交）+ 跨断帧桥接（Bridge Swing）**：
   - 一次快速挥砍可分为三段：**起手加速期（清晰追踪）→ 峰值高速期（易模糊丢追 50–150ms）→ 制动收尾期（恢复清晰追踪）**。
   - 只要起手阶段速度方向明确，或**丢追前最后有效点 → 丢追恢复后首个有效点**的跨越弦长与平均速度满足挥砍特征（且耗时 ≤ 250ms），即判定为一次有效挥砍并立即发射剑波 + 补算一条从丢追前剑刃到恢复后剑刃的扫掠胶囊体（Swept Capsule）或扇形近战判定！
3. **降低物理甩速门槛 + 风格化视听掩护**：
   - 裸手战斗鼓励“清晰、连贯的中速大幅挥砍”而非“拼命甩手”（如 *Hand Physics Lab* / Vision Pro 空间交互准则）。将最低剑尖速度从极端高值适度下调，同时结合**加宽刃轨（Blade Trail）、延迟保留挥砍弧光（Slash VFX）、30–50ms 命中顿帧（Hit Stop）与提前触发的挥风音效**，人脑会自然脑补连续挥砍，完全察觉不到中间 2–3 帧的光学外推。

### 3.3 快速转身与视锥边缘保护（Head-Turn & FOV-Exit Grace）
Meta Interaction SDK 与 Apple Vision Pro 空间交互指南均强调：**必须针对相机视锥（Tracking Volume）边界设计宽限状态机**：
1. **感知转身与出框**：
   - 计算 HMD 水平角速度 $|\omega_{\text{yaw}}|$（如 `> 90°/s` 视为快速转头/转身，持续到角速度回落 `< 40°/s` 后再给 0.25s 缓冲）。
   - 计算手腕在 HMD 局部空间中的视锥偏角（如水平 `|azimuth| > 48°` 或俯角 `< -45°` 视为进入相机盲区边缘）。
2. **保护策略**：
   - **锁住持握态**：转身/边缘保护期间，道具（如铜叶）和武器（雷光剑）进入**防误掉锁定态**，将丢失宽限从 `0.35s` 延长至 **`0.9–1.2s`**，且恢复追踪时放宽手势重确认（不再因边缘半遮挡的瞬时手指张开误判为松手）。
   - **腰侧/边缘软停靠（Peripheral Park）**：手部出框丢追后，前 100ms 阻尼惯性外推，超过 100ms 后不再僵死在原地或瞬间消失，而是将手和持握物平滑过渡到**相对头显/身体的腰侧安全停靠位**（或 150ms 平滑淡出 Alpha），转正手回视野后 60–80ms 平滑接回，既不穿模挡脸也不闪灭。

### 3.4 多级追踪降级金字塔
不要把追踪做成“26 关节全齐 = 100% 有效，否则 = 0% 丢追”的二元开关，而是 4 级平滑降级：
1. **L0（全量实测）**：26 关节有效，直接驱动手部与掌心握姿。
2. **L1（腕骨 + 缓存掌偏置）**：手指模糊但 Wrist 有效，用缓存 `localPalm` 推导剑姿，**保持完整挥砍识别与近战扫掠**。
3. **L2（RootPose / `XR_EXT_hand_interaction` GripPose 回退）**：`RightHandJoints` 丢帧但 `RightHandRootPose` 或 `HandInteraction.devicePose` 仍有效时，接管腕部位置与朝向。
4. **L3（阻尼惯性外推 / 转身软停靠）**：全部光学信号短暂中断时，0–120ms 按 $\mathbf{v}_0, \boldsymbol{\omega}_0$ 阻尼外推；若处于转身/出框保护期，则维持存在态与腰侧软停靠至最长 1.0s。

---

## 四、针对本项目的具体工程改造方案（P0 / P1 / P2）

> 说明：以下所有修改建议均基于当前 `D:\UnityProjects\NarutoVR-PICO` 精确代码结构设计，标注了具体文件、符号与参数建议。

### P0（立竿见影、解决 80% 痛点，建议本轮立即落地）

#### P0-1：`ThunderSwordCast.cs` + `雷光剑效果.asset` — 打通高速挥砍丢追的“外推 + 跨断帧桥接 + 去死区”
- **涉及文件**：
  - `Assets/scripts/logic/Skills/Effects/ThunderSwordCast.cs`
  - `Assets/scripts/data/Skills/Effects/ThunderSwordEffectDefinition.cs`
  - `Assets/ScriptableObjects/雷光剑配置/雷光剑效果.asset`
- **具体改造点**：
  1. **增加 4 帧速度环形缓冲（`VelocityRing`）与阻尼惯性外推（`ExtrapolateGrip`）**：
     - 在 `ThunderSwordCast` 中记录最近 4 个有效逻辑采样点的世界空间 `grip` 位置、旋转、时间戳，计算平滑线速度 `smoothedGripVel`（上限夹紧至 `4.5 m/s`）与角速度 `smoothedGripAngVel`（上限夹紧至 `720°/s`）。
     - 在 `Tick(now)` 中，当 `!fullGrip && !estimated` 时：
       - 若 `now - unavailableSince <= settings.ballisticHoldSeconds`（建议默认 **`0.14s`**），**不调用 `ResetSamples()`**，而是用阻尼外推公式（`damping = 10f`）生成外推 `Pose`，继续驱动 `sword.transform`、`bladeTrail` 与 `melee.Sample()`！
       - 将 `trackingHideDelay` 从 `0.18s` 提高到 **`0.45s`**（且处于转身保护态时延长至 `1.0s`），确保挥砍途中雷光剑绝不消失。
  2. **允许 `estimated`（仅腕骨）参与 `Recognize()` 与 `melee.Sample()`**：
     - 修改 `ThunderSwordCast.cs:296`：去掉 `!estimated &&` 限制（改为 `if (Recognize(...))`），因为 `FromWrist(wrist)` 已基于刚性手腕 + 缓存掌偏置重建了完整剑姿，高速挥动时完全可靠。
     - 修改 `ThunderSwordCast.cs:315`：不再在 `estimated` 时调用 `melee.ResetTracking()`，保留近战连续扫掠。
  3. **新增“跨断帧桥接挥砍判定（Bridge Swing）”并消除短丢追的 `rearmDelay` 惩罚**：
     - 修改 `ThunderSwordCast.cs:280-295` 的 `gap` 逻辑：
       - 当 `dt <= 0.25s` 且丢追前已积累有效速度（`smoothedGripVel.magnitude >= 0.8f`）且 `(tip - anchor)` / `(hand - anchorHand)` 满足 `swingDistance` 与 `minSwingSpeed` 时，**直接视为有效挥砍触发出波与弧光（`fired = true`）**，而不是丢弃！
       - 放宽高速挥砍时的单帧跳变门槛：`sampleGap` `0.12s → 0.18s`，`wristJump` `0.26m → 0.45m`，`tipJump` `0.50m → 0.90m`。
       - **区分“初次拔剑”与“挥砍中短暂丢追恢复”**：仅在首次激活或丢追 > `0.40s` 后施加 `rearmDelay`；短暂丢追（≤ `0.40s`）恢复时 **`rearmDelay = 0`**，彻底消灭“挥完一刀卡 0.25s”的顿挫感。
  4. **调整 `雷光剑效果.asset` 挥砍手感参数（面向裸手优化）**：
     - `minSwingSpeed`：`1.8 m/s → 1.35 m/s`（显著减少玩家为触发出波而拼命猛甩的冲动）
     - `swingDistance`：`0.40 m → 0.32 m`
     - `minimumHandTravel`：`0.16 m → 0.12 m`
     - `picoGripGrace`：`0.09 s → 0.15 s`（并放宽 `ThunderSwordEffectDefinition.cs:37, 98` 的 `[Range(0, .15f)]` 上限至 `0.30f`）
     - `trackingHideDelay`：`0.18 s → 0.45 s`
     - `rearmDelay`：`0.25 s → 0.12 s`（仅用于初拔剑和长丢追恢复）

#### P0-2：`PicoHandDisplay.cs` + `ThunderSwordCast.RenderGrip()` — 消除丢追第 1 帧的视觉闪灭与高速拖影滞后
- **涉及文件**：
  - `Assets/scripts/logic/Rpg/PicoHandDisplay.cs`
  - `Assets/scripts/logic/Skills/Effects/ThunderSwordCast.cs`
- **具体改造点**：
  1. **修复 `PicoHandDisplay.Lost()` 零延迟闪灭（关键 Bug 级体验问题）**：
     - 当前 `Lost(XRHand hand)`（124–127行）直接调用 `Hide()`，导致丢追第 1 帧手和剑同时消失。
     - 改为：记录 `trackingLostAt = now`，**在 `LostGraceSeconds`（建议 `0.14s`，转身保护态下 `0.35s`）内保持 `skin.enabled = true`**，并用过去 3 帧计算的腕部线速度/角速度做轻量阻尼外推更新 `bones[Wrist]`，同时在 `0.14s → 0.30s` 之间淡出（或直接交给上层武器逻辑接管）。
     - `StaleSeconds` 从 `0.12s` 提升到与 `LostGraceSeconds` 匹配（`0.18s`），避免 `Expire()` 提前隐藏。
  2. **重获追踪 50ms 平滑回拉**：
     - 在 `DisplayHand.Apply()` 中，若刚从 `trackingLostAt` 恢复，用 `ReacquireSeconds = 0.05f` 将外推腕姿插值回实测腕姿，避免手掌瞬间闪现。
  3. **自适应速度平滑（消除高速挥砍时的手/剑滞后）**：
     - 当前 `DisplayHand.Apply()`（391–397行）对腕部固定使用 `SmoothTauSeconds = 0.030f` 且 `MaxJumpAngleDegrees = 45f`。
     - 改为**速度自适应平滑（类似 One-Euro Filter 思想）**：腕部线速度 `< 0.3 m/s` 时保持 `tau = 0.030f` 滤除静止微抖；线速度 `> 0.8 m/s` 时线性降低至 `tau = 0.005f` 并放开单帧角限幅至 `110°`，让高速挥剑跟手无滞后。
  4. **`ThunderSwordCast.RenderGrip()` 回退到逻辑外推姿态**：
     - 修改 `ThunderSwordCast.cs:122-132`：当 `displayHand.TryGetPalmPose(false, out palm)` 返回 `false` 但逻辑层仍在 `ballisticHoldSeconds` / `trackingHideDelay` 宽限期内（`sword.activeSelf` 为真）时，**不要把 `renderer.forceRenderingOff` 置为 `true`**，而是继续显示逻辑外推的 `sword.transform` 姿态，彻底消除剑身闪烁。

---

### P1（解决解密后快速转身丢追 + 系统级降级回退）

#### P1-1：新增共享“转身与视锥边缘宽限监视器”（`HeadTurnAndFovGuard`）
- **建议位置**：新建轻量工具类（如 `Assets/scripts/logic/Rpg/HeadTurnAndFovGuard.cs`），由 `PlayerInputController` 或 `LinearRpgController` 每帧更新并暴露只读状态。
- **判定逻辑**：
  - **快速转身检测**：读取 HMD 水平前向向量 `headForwardXZ`，计算平滑 Yaw 角速度 `headYawSpeedDegPerSec`。当 `> 90°/s` 时置 `IsFastTurning = true`，角速度回落 `< 40°/s` 后保持 `0.25s` 拖尾缓冲（`turnGraceUntil`）。
  - **视锥边缘检测**：将手腕最后有效位置转换到 HMD 局部空间，若水平偏角 `> 48°` 或俯角 `< -45°` 或深度 `< 0.15m`，置 `IsHandNearFovEdge = true`。
  - 汇总属性：`bool IsTurnOrEdgeProtected => IsFastTurning || IsHandNearFovEdge;`
- **联动接入点**：
  1. **`OpeningLeafPuzzle.cs:165-195`（解密铜叶/圆盘）**：
     - 当 `IsTurnOrEdgeProtected` 为真时，将 `leafTrackingGrace` 动态延长至 **`Mathf.Max(leafTrackingGrace, 1.0f)`**（即 1.0 秒），保证玩家解完机关拿铜叶做 180° 转身时绝不脱手、不触发 `Recall()`。
     - 恢复追踪时，若刚经历的是转身/出框保护恢复且手处于视野边缘，放宽 `reconfirmGrip`（仅当明确检测到清晰张手 `pinchDistance > pinchOpen * 1.25f` 持续 0.08s 才判定松手，避免边缘半遮挡误脱手）。
  2. **`ThunderSwordCast.cs:282`（持剑转身）**：
     - 转身保护期内，将 `trackingHideDelay` 临时延长至 `1.0s`，并将雷光剑视觉柔和停靠在头显局部空间的右腰侧安全位（`headPos + headRight * 0.28f - Vector3.up * 0.30f + headForwardXZ * 0.25f`），转正手回视野后 60ms 平滑接回，且恢复时不加 `rearmDelay`。
  3. **`PicoHandDisplay.cs`（双手视觉）**：
     - 转身保护期内，手部出框丢追时延长保持/淡出窗口至 `0.35s`，避免转身一瞬间双手“啪”地消失。

#### P1-2：`SealXRHandsSource.cs` + `SkillController.ThunderSword.cs` — 开启 RootPose 与 `XR_EXT_hand_interaction` GripPose 降级通道
- **涉及文件**：
  - `Assets/scripts/logic/SealLab/SealXRHandsSource.cs`
  - `Assets/scripts/logic/Skills/Effects/SkillController.ThunderSword.cs`
- **具体改造点**：
  1. **`SealXRHandsSource.cs:64-87`**：
     - 不要直接丢弃 `!jointsUpdated` 的帧！当 `hand.isTracked` 为真且 `(flags & RightHandRootPose) != 0`（或 `LeftHandRootPose`）时，单独记录 `rootPose` 与 `rootObserved`（不污染用于结印识别的 26 关节 `observed` 时间戳，避免影响结印准确率），对外提供 `TryGetRootPose(bool isLeft, out Pose rootPose, out double observed)`。
  2. **`SkillController.ThunderSword.cs:22-63` (`TryGetSwordGrip`)**：
     - 当 26 关节腕骨失效但 `SealXRHandsSource.TryGetRootPose()` 有效时，允许回退到 `RootPose` + 缓存 `localPalm`。
     - 次级回退：遍历 `InputSystem.devices` 中的 `HandInteractionProfile.HandInteraction`（`XR_EXT_hand_interaction`，项目已启用），读取 `hand.devicePose`（OpenXR `gripPose`）在 `isTracked` 时的世界位姿作为 L2 应急剑柄位姿。

---

### P2（SDK 配置核查、实机频率排查与体感进阶打磨）

1. **排查实机手追实际频率为何显示 ~33Hz（0.028–0.032s）而非 60Hz**：
   - 检查打包生成的最终 `AndroidManifest.xml` 中是否确实存在 `<meta-data android:name="Hand_Tracking_HighFrequency" android:value="1" />`。
   - 检查 `SealXRHandsSource.Updated()` 订阅的是 `UpdateType.Dynamic`，对比 `UpdateType.BeforeRender`（`PicoHandDisplay` 订阅的阶段）的实际回调间隔，确认是 PICO Runtime 降频还是 `SealLab.maximumSampleRate = 60` + `Dynamic` 采样对齐造成的跳帧。
2. **评估将 `PICOProjectSetting.handTrackingSupportType` 切为 `HandsOnly`**：
   - 当前为 `0`（`ControllersAndHands`）。若最终发布形态为纯裸手，切换为 `HandsOnly` 可消除手柄待机微动触发的隐式模式切换丢追。
3. **雷光剑近战与视听补强**：
   - 在 `MeleeHitDetector.cs:54` 中，当前 `if (intervals > 128) return;` 会把大跨帧挥砍判定为“非扫掠”而直接忽略；配合 P0-1 的跨断帧桥接挥砍，在 `activeSwing != null` 且确认为有效高速挥砍恢复时，将 `intervals` 上限放宽或做扇形分段采样，避免近战穿模漏判。
   - 增加 35–45ms 轻量命中顿帧（仅作用在受击特效/音效节奏上，不冻结头显渲染）与稍微加长的 `bladeTrailLifetime`（`0.14s → 0.18s`），进一步从视觉上抹平 2–3 帧的光学外推。

---

## 五、推荐实施与实机验证顺序

1. **第一步（P0-1 + P0-2）**：落地 `ThunderSwordCast` 速度外推 + `estimated` 放开识别 + 跨断帧桥接挥砍 + 去除短丢追 `rearmDelay` + 修复 `PicoHandDisplay.Lost()` 零延迟瞬隐与高速滞后 + 微调 `雷光剑效果.asset` 阈值。
   - **验收标准**：PICO 4 Ultra 真机连续快速横斩/竖斩 10 次，雷光剑无闪灭、出波成功率 ≥ 90%，连斩间隔贴近 `waveInterval (0.85s)`，不再出现 5 秒卡死。
2. **第二步（P1-1）**：落地 `HeadTurnAndFovGuard` 并接入 `OpeningLeafPuzzle`、`ThunderSwordCast` 与 `PicoHandDisplay`。
   - **验收标准**：解开铜叶机关后捏住铜叶快速 180° 转身 5 次，铜叶 0 意外掉落、0 触发 `Recall()`；持雷光剑快速转身 180° 后立刻挥斩，剑身不闪灭且第一刀即刻出波。
3. **第三步（P1-2 + P2）**：接入 `RootPose` / `XR_EXT_hand_interaction` `devicePose` 降级通道，并排查 33Hz vs 60Hz 实机手追回调间隔与 `HandsOnly` 配置。
