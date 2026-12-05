# RGB 帧写盘与中断恢复

运行端只需 [SealRgbFrameWriter.cs](SealRgbFrameWriter.cs)。带落盘通知、异步暂停和异步关闭的冻结 SHA-256 为 `97cbaba51fc884e3f663a4247b8166a97cd019f64fe58aaf36b260b34be62b13`。输入为相机回调提供的真实像素。JPEG 为有损颜色编码，逐帧可解码，尺寸和行序与相机缓冲一致。

## 调用

`new SealRgbFrameWriter(sessionFolder, targetHz: 10, queueCapacity: 4, jpegQuality: 78)`。将相机缓冲作为 `byte[]` 或 `IntPtr` 传入 `TrySubmit(pixels, byteCount, width, height, rowStride, format, stamp)`，支持 RGB24、BGR24、RGBA32、BGRA32。stride 按字节，允许行尾填充。返回后即可复用调用者的缓冲。主线程不做 JPEG 编码和文件 I/O；接收的帧在返回前完成一次有界内存复制，首次使用每个槽时分配缓冲。

每种 streamId 分别按单调时间限频，并剔除相同源帧 ID 或相同有效采集时间戳。四个槽合计包括正在复制、排队和正在编码的帧；满时立即拒收。后台去除 padding，按明确的输入格式转为 RGB 颜色，并补偿 Unity 编码器对扫描行的反转。原始图的左右、上下与相机标注的坐标约定另由 `stamp.rowOrigin` 记录。

`WrittenCount` 为已提交帧数，`DroppedCount` 包括队满、无效输入及最终写失败。限频、已知重复和暂停期间拒收另列。`FrameWritten(SealFrameStamp)` 在后台工作线程上发布，每次通知都能读取同次原子提交的 JPEG 和索引，其帧数已经累加。订阅者宜立即记录或转交 stamp，工作线程会等各订阅者返回后继续。一个订阅者抛错时其他订阅者仍会收到同一帧。

`Pause()`、`Resume()`、`Stop()`、`Dispose()` 在主线程仅发信号。暂停后旧队列和暂停状态由后台写完，若在写完前已请求恢复，就延后重新开放入队。调用关闭后，该 writer 永久停止接收，后台排完尾帧并原子发布状态后 `IsClosed` 才转真。`LifecycleState` 可区分 recording、pausing、paused、closing、closed、pause-failed、close-failed。`PendingCount` 含复制中、等待和处理中的槽，处理中的槽也可能正在通知订阅者。调用方可用 `LastError` 和 `RunDirectory` 定位失败。创建 writer 时会同步建立目录并写入初始标头。

## 数据与空间

每次打开都在本 session 的 `rgb/run-<UTC>-<guid>/` 建立新的采集段。`frames/00000001/frame.jpg` 和同级 `index.json` 先在同卷私有目录分别写入并 flush，再原子改名为帧目录。JPEG 和索引作为一对发布。暂时 I/O 错误重试一次；已提交目录不会被覆盖。意外退场后可能保留 `.pending-*`，恢复工具不把它们计入已提交帧。`status-open.json`、`status-pause-*.json`、`status-final.json` 各自独立、原子提交。

逐帧索引内含源序号、尺寸、格式、stride、JPEG质量/字节数及提交前冻结的 `stamp`。保留 Unity 单调取得前后界、原始 XrTime 及其单位/语义、clock conversion 有效位、转换到的单调纳秒/估计 session 秒、锚点半宽。试次、尝试次数、阶段、cue ID、图示状态、左右手观测版本、关节文件和关节采样时间由同一次提交传入。是否完成时钟转换和是否有活动关节样本分别看 `convertedTimeValid` 与 `jointActive`；取得时间前后界仅描述主机调用。

每秒 JPEG 空间近似为当前每帧平均字节数 × 实际 FPS。以一场 458 秒、10 Hz 算，若现场实测平均每张 100 KiB，JPEG 约占 447 MiB；若为 250 KiB，约占 1.09 GiB。另外预留 JSON、文件系统分配以及原关节数据的空间。可从开始阶段的 `fileBytes` 用真实房间画面重估。合成色块压缩率不能用来预估实际环境画面。

## 核验

新版在独立 Unity 6000.3.10f1 桌面夹具中持有真实的 staged JPEG 文件流，在只写入一字节时冻结后台 I/O。暂停与早到的恢复调用合计 0.267 ms，关闭、Dispose 及重入恢复合计 0.111 ms。350 ms 冻结窗口中没有提前发布完成状态或落盘通知。两个成功帧各通知一次。一次队满和一帧连续两次 I/O 失败均未产生通知。第一订阅者主动抛错时，第二订阅者在回调当场读回完整 JPEG、索引和计数。[14 项慢盘与通知断言](evidence/notify-slow-results.txt) · [复现夹具](tests/SealCommittedSlowFixture.cs.fixture)

[recover_frames.py](recover_frames.py) 接受某个 session 或单个 run，逐项检查索引、文件长度及 JPEG 首尾标记。加 `--decode` 时用 Pillow 解码并核对尺寸、RGB模式、重复像素和全黑图。加 `--index 新路径.jsonl` 时仅新建连续索引。没有结尾状态时仍可取回已提交的完整帧对；损坏帧逐项列出，其余完整帧照常输出。

独立的 Windows Unity 6000.3.10f1，无活动 XR display。10秒动态色块输入覆盖四种像素格式、行尾填充、managed/IntPtr、提示和关节时间引用。第一次直接把源行送入 Unity 编码器时，Pillow 解码显示上下倒置；冻结版已逐图核对四象限，与输入行序一致。带异步收尾的冻结版实收 100 张、100 个不同像素内容，零黑帧、零容量或写入丢帧。另一次容量 1 的快速压测保留 1 张，拒收 39 张。中断恢复时能跳过半写目录、识别尾部截断，保留先前图。该结果来自合成像素，不包含头显相机画面或设备存储测速。[异步版完整结果](evidence/synthetic-async-report.json) · [初版基准](evidence/synthetic-report.json) · [Unity 检验夹具](tests/SealRgbOfflineFixture.cs) · [条件与恢复检验](tests/check_recovery.py)
