# PICO 原生结印采集

三人五印评测每人完成 45 项。当前使用带图版 R3，P01 从原来的第 4 项继续，P02 和 P03 各从第 1 项开始。头显中的印图随动作切换；自然张手、握拳以及先遮再摆衡印的准备阶段按文字做。已安装 1.2.0（3）。[三人现场操作单](plans/三人五印现场操作.md) · [R3 实装回执](evidence/R3/installed.json) · [五印与跨阶段实拍](evidence/R3/visual/README.md)

本轮首次补录 PICO 律印，复查衡印，规印作对照。R2 默认三轮，每轮 11 次。普通试次包含律、规、衡各两次，自然张手和握拳各两次。普通衡印的第二次会在成印后轻挡指尖、移开右手，再改为左食指指地。每轮最后另有一次「先遮再摆」。

R2 合计 33 次、147 个提示阶段。前两轮用于调参，第三轮整轮 11 次留作盲测。按提示和就绪时间计算约 5 分 47 秒，短暂失追或暂停会延长用时。旧版的 30 次、129 段数据仍可读取。**现场开始时间由调度统一通知。**

## 头显内怎么做

进入独立的结印采集应用，空手把两手放到摄像头可见的位置。屏幕显示“等待左右手追踪”时不计时。首次和每轮开始需让双手连续可见三秒。看到“现在摆出”再做动作，看到“保持”维持姿势，看到“现在松开”才退回自然手位。提示音只表示换步骤。保持衡印时可按自己的实际习惯放右手。应用不会根据当前识别分数延长、缩短或改写动作标签。

「先遮再摆」按六步显示。先自然放松左手，再用右手轻挡左食指根附近，左手继续放松。听到一低一高两声音、看到「现在开始摆左手衡印」时才起形。接下来按提示保持、移开右手、最后松开。两手自然交叠即可，能看到部分手指也有采样价值。

看到“三轮采集已保存”可以摘下头显。中途进入系统界面会保留已写帧，回来后重新从本次的中立位开始。重新启动应用会另建会话目录，既有录制仍保留。看不到双手时先处理追踪，再继续摆印。

## 给持有 ADB 的测试员

本轮现场已完成保留数据的升级。P01 的续场由一次性凭据关联原场与新场的独立时钟。下方保留 R2 首装命令供旧版复核；现场 R3 的安装、保护快照和机内摘要见[升级记录](evidence/R3/README.md)。原游戏使用独立包名 `com.narutovr.pico.dev`。[安装状态](STATUS.md)

```powershell
$adb = 'D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$repo = 'D:/UnityProjects/NarutoVR-PICO'
$pkg = 'com.narutovr.pico.sealcapture'
$serial = 'PA9410MGK9080075G'
$apk = "$repo/Builds/Pico/PicoSealCalibration1128-R2.apk"
& $adb -s $serial install -r $apk
if ($LASTEXITCODE -ne 0) { throw '安装未成功' }
$pkgPath = (& $adb -s $serial shell pm path $pkg | Select-Object -First 1).Trim() -replace '^package:', ''
$onDevice = (& $adb -s $serial shell sha256sum $pkgPath).Split(' ')[0]
if ($onDevice -ne (Get-FileHash $apk).Hash) { throw '实装 APK 摘要不符' }
```

调度方确认可以开始采集后再执行以下启动命令。

```powershell
& $adb -s $serial shell am start -n "$pkg/com.unity3d.player.UnityPlayerGameActivity"
& $adb -s $serial logcat -d -s Unity | Select-String 'PICO_SEAL_CAPTURE_(WAIT|TRIAL|COMPLETE|ERROR)'
```

WAIT 表示采集界面和文件已建立。第一个 TRIAL 表示双手就绪且首个试次已开始。COMPLETE 表示三轮结束并关闭文件。实际人体动作仍以当事人所做为准，协议保存的是当时屏幕发出的独立意图提示。

```powershell
$files = "/sdcard/Android/data/$pkg/files/SealRecordings"
$local = "$repo/Library/SealCalibration1128/Received"
New-Item -ItemType Directory -Force -Path $local | Out-Null
& $adb -s $serial shell ls -al $files
& $adb -s $serial pull "$files/." $local
python -B "$repo/Tools/Validation/Evidence/PicoSealCalibration1128/capture/verify_capture.py" $local --json "$repo/Library/SealCalibration1128/received-check.json"
```

每次启动各有一个 `native-日期时间-随机ID` 目录。先查 `session.json` 的平台、设备、build、随机顺序及留出轮，再查 `events.jsonl` 的提示时间和完成状态。每次尝试的 `hands-*.jsonl` 保存双手逐关节位置、旋转、有效位、观测时间和跟踪来源。同名前缀的 `.features.jsonl` 保存同一时间和双手数据版本对应的提取特征。退出、中立、首次进入和天然负例各有独立标签。缺测、被打断或尚未完成的尝试保留原始记录。

只验一次时把命令中的 `$local` 换成具体的 `native-…` 目录。旧空会话可以原样保留。按原目录名保留 sessionId，同一试次按 round、trial、attempt 和每帧 time、左右手版本对齐。已有印的多版模板可用相同意图、同一组原始关节离线重放。可选配置 `files/seal-capture-plan.json` 的 `seals` 数组支持规、矩、准、绳、衡、律六个已有意图名，拒绝重复和陌生名字。新动作或同名异形要有独立意图标签才能单独验证。[通用日志接收字段约定](export-contract.json) · [字段审计](字段审计.md) · [双版本接收器自测](selftest/result.json)

## 矩印与准印的独立补测

用户自录的矩印和准印属于已有动作，可以另开一次采集。双印一起选时，每轮分别做矩、准、自然张手、自然握拳各两次，共 24 次、96 段，约 3 分 50 秒；最后一轮 8 次留出。单选矩或单选准时，各是 18 次、72 段。已在 R2 的实际编译程序集上各跑 64 种顺序。文件只作为后续补测配置保存；初始三印测试沿用应用默认配置。[矩准补测配置](plans/矩准补测.json) · [可选方案离线验收](evidence/R2/optional-plan.json)

## 现有游戏包的能力

R4.1 的三个章节都将 SealLab 置于测试模式并关闭自动录制，技能控制器初始化时再次执行这两项设置。实验室的手动采集入口位于 Editor 程序集中。R4.1 的开发开关 `pico-heng-trace.enable` 可记衡印匹配明细，没写逐帧关节与独立意图。现场负责人已只读核过该版本设备上七份事件日志及缺失的 SealRecordings 目录。Steam Link 编辑器可导出完整 JSONL，用作独立的串流对照。

本机已找到 11 月 28 日两段 PICO 4 Ultra Enterprise 串流衡印（110、196 帧）；SteamVR 服务日志中的连接时间覆盖两次采集。当天的规印（197 帧）可追溯到 SteamVR，现存同刻日志无法单独确认是哪台头显。11 月 27 日 210 帧样本可关联到 Quest 3，原始标签为空。七份 PICO 原生事件日志中记录了 171 行衡印诊断。用户对 PICO 既有专录的确认与本机留存文件能证明的来源分别保留。[逐项盘点](inventory/README.md) · [原设备基线与迁移校验](prior/transfer.json) · [本次安装前设备回读](evidence/adb-before.json)
