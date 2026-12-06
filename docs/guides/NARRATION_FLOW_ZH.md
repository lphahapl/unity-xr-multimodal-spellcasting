# 线性旁白流程

`NarrationController` 按 `lines` 顺序播放。作者在每句填写稳定的 `lineId`，首章沿用 `FT01` 等台词编号。调整顺序后保留同一编号。`Step.DisplayNumber` 用于显示第几句，`Step.Index` 从 0 开始。绑定运行中操作用 `CurrentStep`，停止和整段结束后它为 null。

音频放在 `Resources/Narration`。在 Inspector 展开每句，填写音频文件名、说话者、多行台词正文、推进方式和句间隔。游戏代码可在本句开始时从 `CurrentLine.text` 读取当前正文，停止后 `CurrentLine` 为空。Unity 在同一物体上补齐所需的 AudioSource。

## 一句怎么推进

| 推进方式 | 条件 |
|---|---|
| 自动继续（音频播完） | 音频结束，忽略操作通知。新导入行默认使用此模式。 |
| 等待操作 | 操作完成即通过条件，仍在播放的本句音频会停止；允许不填音频。 |
| 音频和操作都完成 | 音频结束且操作条件成立才继续。一次性操作可提前完成，持续条件在推进时再次读取。 |

当前步骤记录音频完成和操作完成。操作通知先设置 `OperationDone`，`Update` 判断条件；条件通过后触发 `onAdvanced`，再等待本句配置的间隔进入下一句。重复通知不会重复启动间隔或连续推进。“提前完成”指本句已经开始、音频还没播完时完成操作，不记录尚未进入的后续步骤。

## 操作成功后怎么通知

章节绑定层在 `StepStarted` 捕获当时的步骤。对话物体、轮次及本次绑定均由该实例标识。下例中的 `Bind` 和 `Unbind` 属于章节绑定层，提交事实前重新读取目标。监听已挂好时，机关可能已经解开或房间已经清空。

```csharp
System.Action<ChapterObjective> report;
void Bind(NarrationController.Step captured)
{
    report = source =>
    {
        if (source == goal)
            narration.RefreshOperationState(captured);
    };
    goal.StateChanged += report;
    goal.Begin(player);
    narration.BindOperationState(captured, () => goal.IsRunning && goal.IsComplete);
}
void Unbind()
{
    goal.StateChanged -= report;
    goal.End();
    report = null;
}
```

`StepEnded` 释放本句监听，触发时旧实例已经失效。异步操作需在启动时捕获步骤并将该实例交回 `NarrationEvents.PublishOperation(captured)` 或 `CompleteOperation(captured)`。同一控制器重新开始后，即使作者 ID 和列表位置相同，旧实例仍会被拒绝。写入背包、固定铜叶等业务操作也要在核验身份后执行。

一次性操作记住成功结果。例中的实时状态绑定会在推进前再读一次。如果要求人在区域内，玩家在音频结束前又离开，就会继续等到重新入区。进入条件只管开播，试炼间的警告已经启动后，退回门外不会重新播放整段。

Inspector 的 `PublishCurrentOperation()` 和 `CompleteCurrentOperation()` 适用于点击时即可确定本句的即时输入。延迟动画、排队消息和跨帧操作使用上面的捕获方式。完成信号可以重复到达，每句只接受一次。

## 开始、结束与回调顺序

`StartDialogue()` 从首句开始，运行中重复调用无效；`RestartDialogue()` 停止后重播；`StopDialogue()` 停止且不触发全部完成。禁用组件会停止，重新启用不会自动播放。

首章音频正常时，腕匣的“重听当前引导”播放这一句的提示音，先调用 `RefreshOperationBinding()` 解绑旧监听并给同一句换一个步骤实例，保留已有音频与一次性操作进度。它沿用当前轮次、作者 ID 和显示序号。完整重启才开新一轮。读档从保存的阶段入口重新判断可否开始，期间旧步骤都已过期。

正式首章的主声源加载失败、被禁用或播放中的剪辑被替换时，目标栏会显示具体失败句。恢复资源或启用声源后，在腕匣选择“重听当前引导”。章节用原 `Step` 调用 `RetryPlayback` 重播本句音轨。首次播放前失败的操作在音频准备好后绑定一次，已绑定的清房或机关操作保留已有结果。组合句仍要等音频和操作均完成才能推进。主动停止、切段或读档后，旧步骤会失效。

每轮顺序：准备第 0 句 → 整段开始事件 → 本句开始事件 → 等待推进条件 → 本句条件通过事件 → 等待句间隔 → 下一句。最后一句没有下一句，忽略句间隔，条件通过后直接触发整段完成事件。

| Inspector 事件 | 作用 |
|---|---|
| 对话开始 | 每轮一次，首句状态已经可读。 |
| 本句开始 | 每句一次，可打开提示或绑定本步骤操作。 |
| 本句音频自然播完（`onCompleted`） | 音频自然结束时一次；停止、提前打断和无音频句不触发。 |
| 本句条件通过（`onAdvanced`） | 开始句间等待前一次，仍可读取刚完成的步骤。 |
| 对话全部完成 | 最后一句通过后一次；主动停止不触发。 |

音频完成回调和条件通过回调不同。例如组合模式音频先结束时，会发音频完成事件但继续等待操作。回调里停止或重启会终止原来的推进；回调里的重新开始留到下一帧，避免递归触发开始事件。

## 每句到下一句的间隔

在该句的“到下一句的间隔（秒）”填写时间即可，字段名 `delayAfter`，默认 0。例如第一句选“自动继续”，间隔填 2：第一句音频播完 → 触发本句条件通过 → 等 2 秒 → 播放第二句。每句可以填不同的值，不用绑定 Begin，也不用另挂脚本。

实现是控制器内一个 `ContinueAfterDelay` 协程，用 `WaitForSeconds` 等待。使用游戏时间，`Time.timeScale = 0` 时暂停、恢复后继续；单独暂停 AudioListener 不会暂停已开始的句间等待。停止、重启或禁用控制器会取消等待，不会稍后启动旧下一句。等待期间 `CurrentStep` 仍是刚通过的句子，重复操作通知不再生效。

间隔在推进条件满足后才开始，不会代替玩家操作，也不是失败超时。组合模式先等音频和操作都完成，再等间隔；最后一句的间隔忽略。Inspector 限制非负，代码传入负数或非有限值按 0 处理。原 `NarrationOperationTimer` 及其 `.meta` 已删除，原 Begin/Cancel 绑定不再使用；本次删除前未发现已保存场景/Prefab 的引用。

## 导入、调试和验证

CSV/XLSX 支持以下四列，Excel 读取第一张工作表，CSV 使用 UTF-8。具名列可调换顺序。

| audioFileName | speaker | delayAfter | text |
|---|---|---|---|
| Chapter01/WK01.wav | 申屠（老考工官） | 0.8 | 沈商，醒醒。听听你左腕上的声音。是我，师傅申屠。 |
| Chapter01/PZ01.wav | 申屠（老考工官） | 0.5 | 你看，台上的盘错了位。瞧瞧左边的石刻，再用右手捏住铜耳，转一转。 |

`audioFileName`、`speaker` 必填；`delayAfter` 为到下一句的间隔秒数，可以填 0 或非负小数，小数使用英文句点。负数、非数字、NaN、Infinity 或重复表头会拒绝导入并显示错误。所有行通过校验后才更新配置，不会因后面某行错误而改掉前面的旧间隔。

重导入按音频文件名、说话者和出现顺序复用旧句，保留推进方式和句事件。表中带 `delayAfter` 时按单元格更新间隔，空白按 0。带 `text` 时按单元格写入完整正文，空白可以清除该句正文。缺省列保留同一句的已有值。新句没有间隔时取 0。纯操作句可在 Inspector 直接添加。

无表头旧数据按“音频文件名、说话者、可选间隔秒数”固定顺序识别，各行使用相同的列数。添加正文请用具名表头。CSV 中含半角逗号、双引号或换行的字段要用双引号包裹，字段内的双引号写成两个连续双引号。可直接导入[苏醒组两句示例](../architecture/开场教学与首枚铜叶/ImportGroups/ROOM_WAKE.csv)或[首章主线导入表](../architecture/开场教学与首枚铜叶/03_Unity旁白导入.csv)。

要复验导入器，Unity 批处理命令的 `-executeMethod` 可填 `NarutoVR.SealCombat.Editor.NarrationTableChecks.Run`。该检查覆盖新旧 CSV、正文转义、重复音频、事件保留及错误行回滚。

2026-11-07 的桌面示例为 `对话导入示例.csv` 与 `对话导入示例.xlsx`。选任一份导入即可。Excel 第一页是导入数据，第二页是填写说明。三个音频文件名是占位，试播前请换成实际录音。

以“请把铜叶装入导轨”为例，选择“音频和操作都完成”。用本句绑定捕获的步骤监听整条吸附完成，验证物品与当前步骤后再登记入匣。玩家可以在提示音播放期间动手。等提示音播完、铜叶滑到最后一点后，才开始计表中的句间隔。

## Inspector 从零配置

1. 新建空物体“教学对话”，挂 `NarrationController`，Unity 自动补上 AudioSource。无需额外挂发布器或计时器。
2. 把音频放在 `Assets/Resources/Narration/`，例如 `intro_01.wav`。若尚无目录先创建。表格中的音频名必须与资源对应。
3. 点击“从 CSV / Excel 导入旁白”，选择示例或自己的表格。展开“逐句配置”，可查看每句的音频名、说话者、正文与间隔。新句默认自动继续。
4. 按需求设置每句推进方式：自动继续、等待操作、音频和操作都完成。间隔可在 Inspector 临时调整，下次带 delayAfter 列重导入会以表格为准。
5. 即时按钮可绑定 `PublishCurrentOperation()`。目标、动画或异步来源按上面的例子捕获本句步骤，给首章的操作项填写对应的作者 ID。
6. 在触发区域、按钮等事件中绑定 `StartDialogue()` 启动；也可进入 Play 后用 Inspector 的“开始旁白”测试。最后保存场景或 Prefab。

控制器的“对话开始”用于整段初始化，“对话全部完成”用于后续流程；每句“本句开始”用于提示与开启操作监听，“本句音频自然播完”只在自然播完时触发，“本句条件通过”用于结束本步骤交互，之后才等待间隔。没有绑定事件也可以自动逐句播放。

运行时不再读桌面表格，而是读取已保存的 `lines`。每句通过 `Resources.Load<AudioClip>` 加载音频，再交给 AudioSource 播放。

运行时 Inspector 显示当前句、作者 ID、播放轮次、音频与操作状态以及句间隔，并提供开始、重启、停止和调试完成操作按钮。首章接收 `PlaybackFailed`，保留原句与故障原因供恢复播放。独立使用的旁白组件和未接管该事件的章节遇到播放故障时停止并输出错误。

最新导入验证记录放在 `Logs/narration-import-20261105`，此前句间隔验证位于 `Logs/narration-gap-20261105`。`Logs/narration-linear-20261105` 与 `Logs/narration-gates-20261105` 是更早版本的历史测试。主场景教学事件仍需按具体玩法绑定；隔离测试不代表头显或关卡实测。

2026-11-05 使用 Unity 6000.3.10f1 独立播放测试，97 项通过，退出码 0；包括三模式、各句独立间隔、重复通知、停止/重启/禁用、回调重入、末句忽略间隔、游戏时间暂停、非法数值及重导入保留间隔。5 份源码与主工程一致，主工程刷新编译完成。现有 UPM 错误和隔离工程 UnityEditor.Search 索引异常仍在，不表示整个 Console 无错误。

随后增加间隔列导入，独立回归 162 项通过（原核心 97 项、新导入 65 项），实际进程退出码 0。验证 CSV、inline/shared XLSX、中文/德文地区下的小数解析、非法值拒绝与整表失败不污染原配置、Undo 恢复，以及直接读取桌面两份示例得到三行和 0.5/2/0 秒；说明页未被导入。示例仅验证数据导入，未生成占位文件名对应的语音。



## 三进场景的动态调度架构（NarrationScheduler / ChapterNarrationRouter）

在首章三进重制场景（[Chapter01_ThreeJinWhitebox.unity](../../Assets/Scene/Chapter01_ThreeJinWhitebox.unity)）中，全场景共用一个底层播放器对象（`RPG 会话与玩家/旁白播放器` 上的 `NarrationController`），上层改为由调度器与路由器按优先级统一喂句：

1. **为什么编辑态下 `旁白播放器` 显示 `Lines = 0`、`Script Asset = None`**：
   - `ThreeJinNarrationInstaller.SetupSchedulerAndRouter`（见 [ThreeJinNarrationInstaller.cs](../../Assets/scripts/logic/Editor/Chapter01/ThreeJinNarrationInstaller.cs)）有意将 `旁白播放器` 设为纯粹的**无状态复用执行器**，交由 `NarrationScheduler.controller` 托管。
   - 真正的审核版台本资产 [首章三进重制旁白台本.asset](../../Assets/ScriptableObjects/旁白台本配置/首章三进重制旁白台本.asset)（源自 [01_三进首章旁白总表_审核版.csv](../architecture/首章三进重制旁白/01_三进首章旁白总表_审核版.csv)）与各 `sectionId` 分别配置在上层触发源：
     - **`ChapterNarrationRouter`**：按 `FlowNodeSO`（如 `Flow_ThreeJin_ScaleCalibrated`、`Flow_ThreeJin_DiscPuzzleSolved`、`Flow_ThreeJin_VistaOverview`）与物体打开事件路由支线/里程碑旁白；
     - **`11 · 三进旁白触发区`（17 个 `OptionalNarrationTrigger`）**：按空间盒触发各进主/支线语音（其中 `Trigger_J2_GateCheck` 与 `Trigger_J3_*` 绑定了 `Flow_ThreeJin_DiscPuzzleSolved` 前置门禁）；
     - **Zone 0 控制器**：`ThreeJinWakeIntroController` 与 `ThreeJinZone0TrialController` 直接按阶段提交对应段落。
2. **当前调度与防吞句规则（[NarrationScheduler.cs](../../Assets/scripts/logic/Voice/NarrationScheduler.cs)）**：
   - **同级抢占**：`NarrationConflictPolicy.Preempt` 在 `!externalBusy` 时判定 `request.Priority >= busyPriority`（同级主线可打断旧主线，避免高呼新主线被静默丢弃）；
   - **排队超时**：`NarrationRequest.QueueTimeoutSeconds` 默认 `20f`，`maxQueueSize = 4`；
   - **Zone 0 教学连续播报**：`ThreeJinZone0TrialController`（`Move` / `Fire1` / `Fire2` / `Rest` / `Shield` / `Dodge`）统一采用 `NarrationConflictPolicy.Queue` 依次排队播报，并在 `ROOM_FIRE` / `ROOM_SHIELD` 时同步打开腕匣教学图解（`"fireball"` / `"buff.zi"`）。
