# 局部时间缩放系统架构设计（`ITimeScalable` + `TimeManager`）

> **文档状态**：已实现核心架构并完成首批接入（`2026-12-06` 已通过编辑模式自动化校验）  
> **创建日期**：`2026-12-06`  
> **适用仓库**：`NarutoVR-PICO`（后续按需同步至 Quest 仓库）  
> **已实现落盘**：
> - 核心契约与仲裁器：[TimeScaleContracts.cs](../../Assets/scripts/logic/TimeScale/TimeScaleContracts.cs)、[TimeManager.cs](../../Assets/scripts/logic/TimeScale/TimeManager.cs)
> - 闪避与敌人迁移：[EnemyDodgeEffects.cs](../../Assets/scripts/logic/Enemies/EnemyDodgeEffects.cs)、[EnemyController.Dodge.cs](../../Assets/scripts/logic/Enemies/EnemyController.Dodge.cs)、[EnemyController.cs](../../Assets/scripts/logic/Enemies/EnemyController.cs)、[EnemyObj.cs](../../Assets/scripts/logic/Enemies/EnemyObj.cs)
> - 首批消费者与画符心境：[EnemyFireCore.cs](../../Assets/scripts/logic/Enemies/EnemyFireCore.cs)、[SkillProjectile.cs](../../Assets/scripts/logic/Skills/Effects/SkillProjectile.cs)、[WaterwheelRotator.cs](../../Assets/scripts/logic/Environment/WaterwheelRotator.cs)、[PlumbPendulumInteractable.cs](../../Assets/scripts/logic/Interaction/Props/PlumbPendulumInteractable.cs)、[GlyphPenController.cs](../../Assets/scripts/logic/Rpg/Glyphs/GlyphPenController.cs)
> - 自动化回归：[TimeScaleChecks.cs](../../Assets/scripts/logic/Editor/TimeScaleChecks.cs)（`7/7 PASS`）及相关 `7` 套 EditMode 回归套件全部通过。

---

## 一、 设计目标与 VR 约束

1. **绝不修改全局 `Time.timeScale`**：在 VR（PICO / Quest）下直接缩放全局时间会干扰手部追踪采样、物理抓取、UI 交互与部分技能计时器，并增加晕动症风险。本系统仅对非豁免物体施加**局部时间倍率（`TimeFix`）**，玩家手部追踪、墨规笔采样、头显位移、字幕与 UI 始终保持 `1.0` 原速。
2. **典型场景全覆盖**：
   - **墨规画符「神意心境」**：玩家拔笔进入画符状态时，对**除玩家外的所有可缩放物体**（敌人、Boss、投射物、机关、掉落砝码等）施加 `0.1` 倍速；收笔或被打断后立即恢复。
   - **极限闪避子弹时间**：对敌人与敌方投射物施加短暂减速（如 `0.25` 倍速，持续 `1.5s`）。
   - **受击顿帧（HitStop） / 环境减速 / 系统暂停**：统一纳入同一套优先级仲裁体系，避免多系统互踩速度。
3. **支持新生成物体自动继承**：画符慢放期间新刷出的敌人、Boss 发射的新投射物、或从对象池取出的场景物体，启用瞬间即自动获得当前生效倍率，不出现 1.0 原速穿帮。

---

## 二、 核心架构决策：注册制 vs 纯事件广播

| 对比维度 | 纯 `EventCenter` 广播 | `TimeManager` 注册制 + 活跃请求表（**推荐**） |
|---|---|---|
| 画符期间新生成怪/投射物 | 漏接旧事件，以 `1.0` 原速穿帮 | `OnEnable` 注册时立刻拉取/下发当前生效快照 |
| 高优先级结束后回退 | 物体若只存单一倍率，结束时容易误还原为 `1.0` 而吞掉未过期的低优先级减速 | `TimeManager` 维护所有活跃请求，取消高优先级时自动回退至次高优先级 |
| 接口实现复杂度 | 每个怪物/机关都要重复写抢占、超时与回退逻辑 | 仲裁集中在 `TimeManager`，实现类只管接快照、存 `TimeFix` 与同步组件速度 |

---

## 三、 核心类型与接口契约（草案）

### 1. 物体类别掩码（`TimeScaleTargetMask`）

使用 `[Flags]` 位掩码，支持按单一类别或组合类别下发（例如 `AllExceptPlayer` 对应“画符时除玩家外全部 0.1 倍速”）：

```csharp
[Flags]
public enum TimeScaleTargetMask
{
    None            = 0,
    Player          = 1 << 0,
    Enemy           = 1 << 1,
    Boss            = 1 << 2,
    Projectile      = 1 << 3,
    SceneObject     = 1 << 4,
    Vfx             = 1 << 5,
    AllExceptPlayer = ~Player,
    All             = ~0
}
```

### 2. 时间缩放类别与优先级（`TimeScaleCategory`）

枚举数值直接表示**抢占优先级**（值越大优先级越高）：

```csharp
public enum TimeScaleCategory
{
    None        = 0,
    Environment = 10, // 环境/机关领域减速
    DodgeSlow   = 20, // 极限闪避慢放
    GlyphFocus  = 30, // 墨规画符神意心境（如 0.1）
    HitStop     = 40, // 受击顿帧
    SystemPause = 100 // 系统暂停
}
```

### 3. 生效快照（`TimeScaleSnapshot`）

包含最终倍率、生效类别与缩放来源（便于调试、UI/音画联动与按来源追踪）：

```csharp
public readonly struct TimeScaleSnapshot
{
    public readonly float Scale;
    public readonly TimeScaleCategory Category;
    public readonly object Source;

    public static readonly TimeScaleSnapshot Normal = new(1f, TimeScaleCategory.None, null);

    public TimeScaleSnapshot(float scale, TimeScaleCategory category, object source)
    {
        Scale = scale;
        Category = category;
        Source = source;
    }
}
```

### 4. 可缩放接口（`ITimeScalable`）

```csharp
public interface ITimeScalable
{
    /// <summary>1. 暴露自身物体类别（玩家、敌人、Boss、投射物、场景物体等）。</summary>
    TimeScaleTargetMask TimeTargetCategory { get; }

    /// <summary>当前生效的额外时间缩放倍率；所有业务 deltaTime 必须乘以此值。</summary>
    float TimeFix { get; }

    /// <summary>当前生效的时间缩放类别。</summary>
    TimeScaleCategory ActiveTimeCategory { get; }

    /// <summary>当前生效的时间缩放来源（如画符控制器、闪避控制器等）。</summary>
    object ActiveTimeSource { get; }

    /// <summary>2. 接收 TimeManager 仲裁后的最终缩放状态并同步自身组件速度。</summary>
    void ApplyTimeScale(in TimeScaleSnapshot snapshot);

    /// <summary>3. 向 TimeManager 注册 / 注销自身（通常在 OnEnable / OnDisable 调用）。</summary>
    void RegisterToTimeManager();
    void UnregisterFromTimeManager();
}
```

---

## 四、 `TimeManager` 单例职责与仲裁规则

### 1. 请求结构（`TimeScaleRequest`）与抢占策略

每条活跃请求由 `TimeManager` 统一持有，且**允许在发送请求时直接携带抢占规则**，由 `TimeManager` 在遍历已注册目标下发时统一判定：
- `object Source`：缩放来源（唯一取消键，同一来源重复提交则原地刷新参数）；
- `Scene Scene`：生效场景（避免多场景加载或测试隔离场景串台）；
- `TimeScaleTargetMask Targets`：作用目标掩码；
- `TimeScaleCategory Category`：缩放类别（决定默认优先级）；
- `float Scale`：目标倍率（如 `0.1f`）；
- `TimeScalePreemptionPolicy PreemptionPolicy`：本次请求的抢占策略（默认 `ByCategoryPriority`）：
  - `ByCategoryPriority`：按 `Category` 优先级抢占，同优先级取最小 `Scale`；
  - `TakeMinScale`：忽略类别高低，与目标当前有效请求取更慢倍率；
  - `IgnoreIfScaled`：若目标当前已处于非 `1.0` 缩放状态则不抢占；
  - `ForceOverride`：强制覆盖（如系统暂停、剧情定身）；
- `double ExpiresAtUnscaled`：可选过期时间（基于 `Time.unscaledTimeAsDouble`；传 `<= 0` 或 `PositiveInfinity` 表示持续到主动 `CancelRequest`）。

### 2. 对外接口

- `PushRequest(Scene scene, object source, TimeScaleTargetMask targets, TimeScaleCategory category, float scale, float durationSeconds = -1f, TimeScalePreemptionPolicy preemption = TimeScalePreemptionPolicy.ByCategoryPriority)`
- `CancelRequest(object source)`
- `Register(ITimeScalable target)`：加入注册表，并**立即**对其执行一次仲裁与 `ApplyTimeScale`；
- `Unregister(ITimeScalable target)`：移出注册表（对象失活/回池时自动归位，防止引用泄漏）。

### 3. 遍历下发与抢占回退规则

`TimeManager` 在收到 `PushRequest` / `CancelRequest` 或定时请求到期时，遍历受影响的已注册物体 `target`：
1. 筛选同 `Scene` 且 `(request.Targets & target.TimeTargetCategory) != 0` 的所有活跃请求；
2. 若无命中请求，下发 `TimeScaleSnapshot.Normal`（`Scale = 1f, Category = None, Source = null`）；
3. 若有命中请求，按各请求携带的 `PreemptionPolicy` 在遍历中直接裁决胜出项（`ForceOverride` 最优先，其次按 `ByCategoryPriority` / `TakeMinScale` / `IgnoreIfScaled` 归约）；
4. 若计算结果与 `target` 当前 `(TimeFix, ActiveTimeCategory, ActiveTimeSource)` 不一致，才调用 `target.ApplyTimeScale(resolved)`。

> **示例**：玩家触发极限闪避（`DodgeSlow = 20, Scale = 0.25, 1.5s`）后 0.3 秒拔笔进入画符（`GlyphFocus = 30, Scale = 0.1`），敌人立即被抢占为 `0.1`；0.5 秒后收笔取消 `GlyphFocus`，此时极限闪避仍剩 0.7 秒，`TimeManager` 自动将敌人平滑回退到 `0.25`；再过 0.7 秒闪避到期，自动恢复 `1.0`。

---

## 五、 各类实现接入规范与注意事项

1. **逻辑时钟**：所有实现 `ITimeScalable` 的脚本中，业务计时、位移、状态机推进统一使用 `float dt = Time.deltaTime * TimeFix;`（严禁混用未缩放的 `Time.deltaTime`）。
2. **动画与寻路基速保护**：沿用现有 [EnemyController.Dodge.cs](../../Assets/scripts/logic/Enemies/EnemyController.Dodge.cs) 的 `PlaybackSpeed` 思路，记录原始 `Animator.speed` 与 `NavMeshAgent.speed` 再乘 `TimeFix`，避免将原本配置为非 `1.0` 的速度错误还原为 `1.0`。
3. **物理刚体（如第二章掉落砝码）**：`Rigidbody` 不直接受 `Update` 的 `TimeFix` 控制。若使用刚体，需在 `ApplyTimeScale` 中按 `newScale / oldScale` 缩放 `linearVelocity` 与 `angularVelocity`，并在 `FixedUpdate` 补偿重力；更推荐掉落动画/机关运动采用受 `TimeFix` 驱动的自定义积分，稳定性更高。
4. **旧系统兼容迁移**：后续落地时，将 [EnemyDodgeEffects.cs](../../Assets/scripts/logic/Enemies/EnemyDodgeEffects.cs) 内部转发或替换为 `TimeManager.Instance.PushRequest(..., TimeScaleCategory.DodgeSlow, ...)`，保证现有极限闪避回归测试全量兼容。

---

## 六、 待确认与后续增强项

- [x] 画符心境（`GlyphFocus`）期间，**玩家自己发射的在飞火球**已支持通过 `SkillProjectile.timeTargetCategory` 在 Inspector 自由选择（默认 `Projectile`，随世界一起 0.1 倍慢放；改为 `Player` 即保持 1.0 原速，且均不受 `DodgeSlow` 影响）。
- [ ] 画符心境的 `0.1` 倍速是否需要 `0.1s~0.15s` 的进出平滑过渡（Lerp），还是瞬间切换更干脆？（当前为即时切换，后续可在请求侧或 `TimeManager` 平滑插值）
- [ ] 进入 `GlyphFocus` 时，是否同步通知音效/音乐系统做低通滤波（Low-Pass）与镜头轻微定目帘/色偏反馈？（`TimeManager.ActiveRequestsChanged` 事件已预留供音画订阅）
- [ ] 将 `CombatRoomEncounter` 定时刷怪间隔与第二章 Boss/掉落砝码接入 `ITimeScalable`（随第二章 Boss 状态机实现一并落地）。
