# 二章工坊与谷底验收

2026-12-16 · PICO · V3 白盒 · [17 个文件读回指纹](published.json) · [桌面回归摘录](checks.txt)

## 交互

主榫采用 [D 版轻滑合扣](../20261215_field_audio/D_主榫入槽_轻滑合扣.wav)。原声是 48 kHz 单声道 PCM16，在第 18,354 个采样后切开。两段首尾拼接与原始采样完全相同。轻滑随吸附开始，中断即停。对正和下滑合计 400 毫秒，坐实事件才播放尾段，因此正常插入时两段间留约 18 毫秒。音量系数暂取 0.79，声源定位在插口，保留原旁白调度。读档恢复不补播。

[太仪砝码 E · 沉座归锁](../20261215_field_audio/E_太仪砝码_沉座归锁.wav) 已通过并接入 PICO V3 三座配重台。手持砝码吸附成功时由对应台顶播放一次。900 毫秒原声未改，音量系数暂取 0.8，沿用全局音效设置。掉落、占台失败、非手持直接放置和检查点恢复不发声。复位停尾音，再吸附可重新播放。

Unity 6000.3.10f1 隔离桌面 Play 用临时档和模拟手锚，调用正式拾取、自动选台、落锁、保存及恢复入口。[29 项专项和回归摘录](weight-checks.txt)包括三台交叉归位、复位后重新落座和音量设为 0 时照常推进，另有太仪 13 项、谷底旁白 55 项通过。[接入文件哈希](weight-sha256.json)及[检查脚本](WeightQA1216.cs.txt)供复核。桌面未启动 XR，未验证头显听感或全章读档。

[升降梯启动 F3](../20261215_field_audio/F3_升降梯启动_缓起轻索短版.wav) 已通过并接入 PICO 二章 V3，时长 1.7 秒。沿用 F2 响度，播放系数 1，受全局音效设置控制。站稳两秒且取得乘梯控制后，从实际乘坐的吊篮播放一次。中途离篮取消倒计时，不发启动声。

[隔离 Play 专项 32 项](lift-checks.txt)涵盖 A、B 两篮的物理站位、离篮取消、乘梯被占用、重复触发、声源位置、到站和检查点恢复。[脚本](LiftQA1216.cs.txt)在独立存档模拟阶段结算、站位和时间推进，核对播放调用，不代表真人乘梯或头显听感。首次仅写阶段完成标记，遗漏奖励回执导致模拟档无效。测试改用 ClaimStage 后恢复成功。原有太仪 13 项和谷底 55 项回归通过。桌面 XR 未初始化，加载场景时另有一条导航代理离导航网格过远提示。未重建整章。[五个文件读回指纹](lift-sha256.json)。

[升降梯停靠 G2 · 低沉缓落](../20261215_field_audio/G2_升降梯停靠_低沉缓落.wav) 已通过并接入 PICO 二章 V3，1.4 秒。A、B 篮停稳前约 0.68 秒从乘员所在篮开始收索，落座后轻扣。停靠与启动音量分开设置。[初版 G](../20261215_field_audio/G_升降梯停靠_收索稳座.wav) 仅供比较。

[隔离 Play 专项 46 项](dock-checks.txt)通过，包括起停时机、离篮取消、占用、重复呼叫、静音、读档与禁用。太仪 13 项和谷底旁白 55 项通过。[测试脚本](DockQA1216.cs.txt)在 V3 场景副本使用临时档，模拟阶段、时间和玩家站位，核查实际播放请求。未测头显听感，桌面仍有 XR 初始化和导航网格提示。[接入文件指纹](dock-sha256.json)。

衡印起盾现用 [K3 气流](../../../Assets/Audio/HengShieldRise.wav)，[旧 H · 青铜轻鸣](../20261215_field_audio/H_衡印起盾_青铜轻鸣.wav) 留档。每次成功开盾播放一次，时长 0.88 秒。左手衡印开盾，保留规印发射飞炎。旧盾资产在 `Assets/弃用/护盾`，旧档仅发现的技能不会变成已解锁。见 [桌面回归](../20261216_tenon/shield-checks.txt) 和 [文件清单](../20261216_tenon/shield-files.json)。

[太仪平扫波 I · 离臂掠风](../20261215_field_audio/I_太仪平扫波_离臂掠风.wav) 已通过并接入。前摇静音，实际发射时在起点播一次离臂声，风声随飞行实体移动。格挡由 K3 接续，实际损血由 L 接续。其余命中、撞墙、到达射程或重置时停声。[回归记录](../20261216_tenon/shield-sweep-checks.txt) · [指纹](../20261216_tenon/sweep-files.json)

[太仪破衡 J2 · 单环绷断](../20261215_field_audio/J2_太仪破衡_单环绷断.wav) 已通过并接入。断链在悬点响一次，砝码实际触地后在落点响一次。三处落差不同，J2 的预混仅示范第一枚。归位仍使用 E。[分轨](../20261215_field_audio/J2分轨.zip) · [旧 J](../20261215_field_audio/J_太仪破衡_断链落衡.wav) · [回归](../20261216_tenon/chain-checks.txt) · [清单](../20261216_tenon/chain-files.json)

[K3 · 平扫、起盾、格挡连听](../20261215_field_audio/K3_平扫波格挡_顺风化开_连听.wav) 已通过并接入。试听在 1.08 秒开盾，1.32 秒接风。游戏跟随实际操作，在平扫波触发衡印格挡时保留同一掠风声，155 毫秒内渐弱，在接触点播一次 0.72 秒卸风。普通扣盾与其他来弹不触发这条声音。[试听源](../20261215_field_audio/K3试听源.zip) · [回归](../20261216_tenon/k3-checks.txt) · [指纹](../20261216_tenon/k3-files.json)

[L · 平扫波受击 · 气浪及身](../20261215_field_audio/L_平扫波受击_气浪及身.wav) 已通过并接入。实际扣血时在接触点播放一次 0.80 秒气浪，保留 80 毫秒渐弱的原来风，替换本次通用受击声。全额扣盾保留普通护盾音效，破盾后扣血使用 L，闪避和重复命中不播。[来袭连听](../20261215_field_audio/L_平扫波受击_来袭连听.wav) 为十米处的离线预混，约 1.43 秒接触。[试听源](../20261215_field_audio/L试听源.zip) · [桌面测试](../20261216_tenon/sweep-l-checks.txt) · [交付指纹](../20261216_tenon/sweep-l-files.json)

当前复验请将 [HitQA1216](HitQA1216.cs.txt) 和 [ShieldAudioParry1216](ShieldAudioParry1216.cs.txt) 恢复为 .cs 放至隔离副本 Assets/scripts/logic/Editor。Unity 6000.3.10f1 执行 -batchmode -force-d3d11 -buildTarget Android -executeMethod HitQA1216.Run。覆盖 K3 与 L，闪避窗由测试注入。头显定位和实机混音待复测。

复验 K3 时用 [GuardQA1216](GuardQA1216.cs.txt) 取代早期平扫测试，配合 [ShieldAudioParry1216](ShieldAudioParry1216.cs.txt) 恢复为 .cs 放至独立副本 Assets/scripts/logic/Editor。使用 Unity 6000.3.10f1 和参数 -batchmode -force-d3d11 -buildTarget Android -executeMethod GuardQA1216.Run。旧用例要求格挡立即停风，仅适用于 I。

复验 J2 时把 [ChainQA1216.cs.txt](ChainQA1216.cs.txt) 存为隔离工程 Assets/scripts/logic/Editor/WorkshopTenon/ChainQA1216.cs。Unity 6000.3.10f1 使用 `-batchmode -force-d3d11 -buildTarget Android -executeMethod ChainQA1216.Run`。测试复制 V3 并创建独立存档。首枚用蓄力期弱点命中，后两枚调用考场破衡入口。人工按 60 Hz 步进，核对真实状态和音源，未测试实机听感。载入时仍有旧导航网格距离警告，未验收寻路。[K 试听源](../20261215_field_audio/K试听源.zip)

复验平扫波时，将 [SweepQA1216.cs.txt](SweepQA1216.cs.txt) 恢复为副本 Assets/scripts/logic/Editor/SweepQA1216.cs，使用 Unity 6000.3.10f1 执行 `-batchmode -force-d3d11 -buildTarget Android -executeMethod SweepQA1216.Run`。V3 实际读取首领配置，隔离空场用正式首领预制体和模拟玩家验证。试听 I 的 2.36 秒代表 10 米处的预混。游戏使用原分轨并还原预混整体增益，0.72 秒离臂、4.70 秒飞行，覆盖 28 米射程。音源播放进度和位置在编辑器验证，最终方向和混音待头显复听。

复验时将 [主检查](ShieldQA1216.cs.txt) 和 [起盾检查](ShieldAudioParry1216.cs.txt) 恢复为同名 .cs，放在独立副本的 Assets/scripts/logic/Editor 下。用 ShieldQA1216.Run 运行，保留 Tools 下桌面词表。播放阶段使用模拟输入，四次 30 点伤害穿透共 20 点。未修改正式二章或 V3 场景。另一个会话重建了 V3，回归版和交付时的 4,029 个对象中有 115 个本地编号变化，逐对象重映射后所有字段及引用一致。

## 同机位画面

| 部位 | 修改前 | 修改后 |
|---|---|---|
| 修械房门前 | ![门前旧景](workBefore.png) | ![门前新景](workAfter.png) |
| 修械房柜架 | ![柜架旧景](inBefore.png) | ![柜架新景](inAfter.png) |
| 谷底通路 | ![旧石框](roadBefore.png) | ![错缝铺石](roadAfter.png) |
| 太仪考场 | ![旧刻度](arenaBefore.png) | ![哑光刻度](arenaAfter.png) |

F3 用两侧窗墙替代封住整屋的实体盒。正门净开口 2 米，地板碰撞顶高 0.22 米。量具箱落在零件柜上，角规架移回室内。谷底 5 处改铺错缝石，复用首章灰色院石，隐藏矩形深框。考场 154 个刻度等装饰改用独立材质，保留配重台、符与解谜提示。两洞 6 处岩壁缩细贴图。未改旧二章源场景。

## 验收边界

在 PICO 隔离副本用 Unity 6000.3.10f1、Android 构建目标执行 `-batchmode -force-d3d11 -executeMethod TenonQA1216.Run`。复验需准备旧 V3 的副本 `Assets/Scene/TenonBeforeQA.unity`，把 [主检查](TenonQA1216.cs.txt) 和 [背石检查](M05BurdenChecks.cs.txt) 恢复成同名 .cs 放入副本的 WorkshopTenon 编辑器目录。测试工具仅用于隔离工程，输出路径按本机副本布局。单跑了场景重建中的新增整理方法，未运行完整重建。

- 桌面编辑器 7 项主榫、55 项谷底旁白、102 项上层探索、4 项墨家机关检查通过。Play 用独立场景副本及临时档，模拟清场和手部输入，驱动原吸附器并核对声源和播放计数。恢复检查用完成标记调用恢复入口。未量测头显扬声器输出。
- 调用玩家 SmoothFloor 和 TryWalkStep，门外 3.4 米处以每步 5 厘米验证进出，左右偏移 2.4 米的对照均在窗墙前受阻。仅覆盖该门，未覆盖从正院绕行、F2 或整章。
- 背石用两档模型共 192 个姿态样本，实体网格交叉为 0，代理盒最大侵入 2.112 毫米。故意错位的两档对照都检出交叉。此项不覆盖吊车悬石及 A 篮护栏。
- 首轮退出 Play 时太仪与三件砝码注销时间管理器出现 4 次空引用。增加退出保护后第二轮未复现。桌面 OpenXR 初始化失败，ADB 无在线设备。头显需复测正门回程、主榫手感和混音、远处石缝闪烁与战斗预警辨识。音乐仍暂缓。
