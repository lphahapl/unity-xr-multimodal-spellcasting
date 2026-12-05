using UnityEngine;
using UnityEngine.UI;

namespace NarutoVR.LoreBook
{
    /// <summary>
    /// 实验场景壁挂观测板：实时显示左右半部分页数、单页厚度、当前翻页圆心角、
    /// >90° 吸附激活态、手势捏合距与采样调优结论。
    /// </summary>
    public sealed class LoreBookTelemetryBoard : MonoBehaviour
    {
        public LoreBookController book;
        public LoreBookReadingSession session;
        public LoreBookHandInputBridge inputBridge;
        public LoreBookGestureRecorder recorder;
        public Text bodyText;

        private void LateUpdate()
        {
            if (!bodyText || !book || !session) return;

            LoreBookGestureConfigSO cfg = book.ActiveConfig;
            float leftMm = book.LeftSheetCount * book.PageThickness * 1000f;
            float rightMm = book.RightSheetCount * book.PageThickness * 1000f;
            string angleLine = book.IsTurning
                ? $"{book.CurrentTurnAngleDeg:F1}°（自 {book.ActiveTurnSide} 侧 | {(book.IsSnapArmed ? "已过 90° -> 吸附已激活" : "未过 90° -> 松手自然回落")}）"
                : "待机（0°）";

            LoreBookHandSample r = inputBridge ? inputBridge.RightSample : default;
            LoreBookHandSample l = inputBridge ? inputBridge.LeftSample : default;
            LoreBookHandSample active = r.handValid ? r : l;

            string handInfo = active.handValid
                ? $"{active.label}手 | 射线={active.raySource} | 捏合={active.pinchSource} ({(active.pinchDistance > 0f ? (active.pinchDistance * 1000f).ToString("F1") + "mm" : "系统态")})"
                : "未检出追踪手部（桌面可用鼠标左键拖拽，右键转视角）";

            string recInfo = recorder && recorder.IsRecording
                ? $"采样录制中：第 {recorder.SampleCount} 帧"
                : (recorder ? recorder.LastRecommendationSummary : "未采样");

            string modeInfo = (session.State == LoreBookReadingState.ReadingAttached || session.State == LoreBookReadingState.AttachingToPlayer)
                ? $"手持跟读（{cfg.readingDistance:F2}m）"
                : "书案直读（不拿起也可直接翻页）";
            string tiltInfo = $"{session.CurrentBookPitchTiltDeg:F1}°（限位 {Mathf.Min(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg):F0}°~{Mathf.Max(cfg.minBookPitchTiltDeg, cfg.maxBookPitchTiltDeg):F0}° | {(cfg.enableGazeAdaptiveTilt ? "随目:开" : "随目:关")}）";

            bodyText.text =
                $"《{(book.bookData ? book.bookData.bookTitle : "考工图录")}》物理翻页试验台\n" +
                $"状态：{session.State}（{modeInfo}）  |  书本倾角：{tiltInfo}\n" +
                $"左叠：{book.LeftSheetCount} 张（厚 {leftMm:F1}mm）  |  右叠：{book.RightSheetCount} 张（厚 {rightMm:F1}mm）  |  单张：{book.PageThickness * 1000f:F1}mm\n" +
                $"翻页圆心角：{angleLine}\n" +
                $"手势阈值：{cfg.activePreset}（捏 {cfg.pinchCloseDistance * 1000f:F0}mm / 松 {cfg.pinchOpenDistance * 1000f:F0}mm） | 点击翻页回退：{(cfg.enableTapToTurnFallback ? "开" : "关")}\n" +
                $"输入：{handInfo}\n" +
                $"采样：{recInfo}\n" +
                $"操作提示：可直接凑近/远距捏取书页翻阅，拿起阅读为可选项（注视 {cfg.gazeTriggerSeconds:F1}s 出现「拿近看」或按 E） · 过 90° 吸附，90° 前松手回落 · R 放回 · F9 采样";
        }
    }
}
