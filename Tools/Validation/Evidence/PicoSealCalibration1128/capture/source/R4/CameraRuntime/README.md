# PICO RGB 相机运行时

R4 的 Android 显示功能沿用 Unity OpenXR 已有的实例和会话。帧来自运行时枚举出的朝外彩色相机，依次尝试左侧、右侧，要求相机同时支持 RAW_BUFFER 和 RGBA_8888。返回的实际分辨率、行距和相机 ID 均由运行时提供。构建与离线验收已完成，头显是否开放相机扩展、相机权限、实际帧率、画面方向及手部可见范围仍需现场记录。[PICO 相机扩展规范](https://lf3-static.bytednsdoc.com/obj/eden-cn/sliheh7phbozbps/NativeSDK/3.0.0/NativeSdkSpec.html#XR_PICO_camera_image)

## 构建接件

- 将 `PicoRgbFeature.cs` 纳入运行时脚本，并在 Android OpenXR 设置启用 `narutovr.openxr.pico.rgb-capture`。将 `Plugins/Android/arm64-v8a/libpico_rgb_capture.so` 作为 Android ARM64 原生插件打入同包。应用声明并在获取授权后使用 `android.permission.CAMERA`。[PICO 用户设备相机文档](https://developer.picoxr.com/document/unity/camera-image-data-management/)
- `TryStart(out status)` 返回 true 表示打开请求已接受或相机已运行。之后以目标采集频率调用 `TryGetFrame(out frame, out status)`。两次异步创建各持有一个 future，每次调用最多轮询一次，等待超过 15 秒时在下次轮询取消。状态字符串开头分别表示等待、可读、当前不可用或失败，使用 `waiting:`、`running:`、`unavailable:`、`failed:`。处理一个终止错误后，可在恢复条件满足时用 `StopCapture()` 清理再启动。
- `frame.bytes` 是独立的托管缓存，返回前已释放 SDK 图像。消费者在下次 `TryGetFrame` 前完成使用或复制。每个像素四字节，行距按 `rowStride` 读取。`imageId` 是该次取得图像时的有效 ID，释放后数值允许重用，连续帧依据原始 `captureTime` 区分。
- `captureTime` 为图像捕获时的 OpenXR 时间，单位为纳秒。可选扩展和转换函数均可用时，`convertedTimeValid` 才能为真，此时 `captureMonotonicNs` 对应设备的 CLOCK_MONOTONIC。在缺少转换或单次失败时仍可取得图像和原始时间。配对手部时需另外保留采样时钟和误差界。
- 会话结束、销毁、撤权或调用 `StopCapture` 均清理本模块持有的相机资源。无匹配相机或所需函数时，功能返回相应原因，既有 Unity XR Hands 可继续运行。

## 可复核的构建与验证

- PICO 的扩展类型和函数指针直接来自固定提交中的头文件。C++ 通过 Unity 给出的 `xrGetInstanceProcAddr` 解析 12 个相机函数与 2 个 future 函数。可选时间转换使用同一套平台头文件，函数清单可在 `Native~/pico_rgb_capture.cpp` 的 `CAMERA_FUNCTIONS` 处核对。[官方 openxr.h](https://github.com/Pico-Developer/PICO-Unreal-Integration-SDK/blob/85ad9be50bc822eb789d967bd24a7326457b5010/UE_5.7/Plugins/PICOOpenXR/Source/ThirdParty/PICOOpenXRLoader/include/openxr/openxr.h) [官方 openxr_platform.h](https://github.com/Pico-Developer/PICO-Unreal-Integration-SDK/blob/85ad9be50bc822eb789d967bd24a7326457b5010/UE_5.7/Plugins/PICOOpenXR/Source/ThirdParty/PICOOpenXRLoader/include/openxr/openxr_platform.h)
- 用 Unity 6000.3.10f1 自带 NDK r27c、Android API 29 编译，重建得到相同 SHA256。运行 `Native~/build-native.ps1 -OutFile Tests~/rebuild.so` 复核。ELF 为 AArch64，LOAD 对齐 16384，依赖 libc、libdl、libm。
- `Tests~/host-check.cmd` 针对同一份生产 C++ 执行 11 组模拟运行时测试，包括左右筛选、部分创建、取消、超时、无新帧、行填充、ID 重用、可选转换、畸形布局、运行时撤权和释放失败。回执在 `Tests~/host-check.txt`。
- `Tests~/check-managed.ps1` 以项目真实 Unity 程序集分别编译 Android 和 Editor 分支，反射验证最终托管描述符 72 字节、12 个字段偏移与 ARM64 对齐。回执在 `Tests~/managed-check.txt`。

