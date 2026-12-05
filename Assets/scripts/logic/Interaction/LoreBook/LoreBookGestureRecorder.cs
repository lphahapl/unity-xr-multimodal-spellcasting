using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NarutoVR.LoreBook
{
    [Serializable]
    public struct LoreBookGestureSampleFrame
    {
        public float timeSec;
        public string handSide;
        public string raySource;
        public string pinchSource;
        public float pinchDistanceMm;
        public bool systemPinch;
        public bool systemPressed;
        public bool isGrabbing;
        public string grabMode;
        public string turnSide;
        public float turnAngleDeg;
        public bool snapArmed;
        public string eventTag;
    }

    [Serializable]
    public sealed class LoreBookGestureSessionReport
    {
        public string sessionUtc;
        public string presetName;
        public float configuredPinchCloseMm;
        public float configuredPinchOpenMm;
        public float configuredSnapAngleDeg;
        public int totalGrabs;
        public int committedTurns;
        public int fallbackDrops;
        public int shortDropsUnder250ms;
        public float pinchMinMm;
        public float pinchMedianMm;
        public float pinchMaxMm;
        public float recommendedCloseMm;
        public float recommendedOpenMm;
        public List<LoreBookGestureSampleFrame> frames = new List<LoreBookGestureSampleFrame>();
    }

    /// <summary>
    /// 典籍翻页手势采样记录器：在真机测试中收集捏合距离、射线来源、翻页圆心角与意外短促松手次数，
    /// 导出 JSON 并给出推荐的捏合滞回阈值。
    /// </summary>
    public sealed class LoreBookGestureRecorder : MonoBehaviour
    {
        public bool IsRecording { get; private set; }
        public int SampleCount => report != null ? report.frames.Count : 0;
        public string LastSavedPath { get; private set; } = "";
        public string LastRecommendationSummary { get; private set; } = "未采样";

        private LoreBookGestureSessionReport report;
        private readonly List<float> grabPinchDistancesMm = new List<float>();
        private float startTime;
        private float nextSampleTime;
        private float sampleInterval = 1f / 30f;
        private float activeGrabStartedAt = -1f;

        public void StartRecording(LoreBookGestureConfigSO cfg)
        {
            startTime = Time.realtimeSinceStartup;
            nextSampleTime = 0f;
            float hz = cfg ? Mathf.Clamp(cfg.telemetrySampleRateHz, 10f, 90f) : 30f;
            sampleInterval = 1f / hz;
            grabPinchDistancesMm.Clear();
            activeGrabStartedAt = -1f;

            report = new LoreBookGestureSessionReport
            {
                sessionUtc = DateTime.UtcNow.ToString("o"),
                presetName = cfg ? cfg.activePreset.ToString() : "Default",
                configuredPinchCloseMm = cfg ? cfg.pinchCloseDistance * 1000f : 28f,
                configuredPinchOpenMm = cfg ? cfg.pinchOpenDistance * 1000f : 48f,
                configuredSnapAngleDeg = cfg ? cfg.snapTriggerAngleDeg : 90f
            };
            IsRecording = true;
        }

        public void RecordFrame(
            bool force,
            string eventTag,
            string handSide,
            string raySource,
            string pinchSource,
            float pinchDistanceMeters,
            bool systemPinch,
            bool systemPressed,
            bool isGrabbing,
            string grabMode,
            string turnSide,
            float turnAngleDeg,
            bool snapArmed)
        {
            if (!IsRecording || report == null)
            {
                return;
            }

            float elapsed = Time.realtimeSinceStartup - startTime;
            if (!force && elapsed < nextSampleTime)
            {
                return;
            }
            if (!force)
            {
                nextSampleTime = elapsed + sampleInterval;
            }

            float mm = float.IsFinite(pinchDistanceMeters) && pinchDistanceMeters > 0f
                ? pinchDistanceMeters * 1000f
                : -1f;

            if (isGrabbing && mm > 0f)
            {
                grabPinchDistancesMm.Add(mm);
            }

            if (eventTag == "GrabStart")
            {
                report.totalGrabs++;
                activeGrabStartedAt = elapsed;
            }
            else if (eventTag == "TurnCommit")
            {
                report.committedTurns++;
                activeGrabStartedAt = -1f;
            }
            else if (eventTag == "DropFallback")
            {
                report.fallbackDrops++;
                if (activeGrabStartedAt >= 0f && elapsed - activeGrabStartedAt < 0.25f)
                {
                    report.shortDropsUnder250ms++;
                }
                activeGrabStartedAt = -1f;
            }

            report.frames.Add(new LoreBookGestureSampleFrame
            {
                timeSec = Mathf.Round(elapsed * 1000f) * 0.001f,
                handSide = handSide ?? "",
                raySource = raySource ?? "",
                pinchSource = pinchSource ?? "",
                pinchDistanceMm = Mathf.Round(mm * 10f) * 0.1f,
                systemPinch = systemPinch,
                systemPressed = systemPressed,
                isGrabbing = isGrabbing,
                grabMode = grabMode ?? "",
                turnSide = turnSide ?? "",
                turnAngleDeg = Mathf.Round(turnAngleDeg * 10f) * 0.1f,
                snapArmed = snapArmed,
                eventTag = eventTag ?? ""
            });
        }

        public string StopAndSave()
        {
            if (!IsRecording || report == null)
            {
                return LastSavedPath;
            }

            IsRecording = false;
            ComputeRecommendations();

            string dir = Path.Combine(Application.persistentDataPath, "LoreBookTelemetry");
            Directory.CreateDirectory(dir);
            string file = $"lorebook_gesture_{DateTime.Now:yyyyMMdd_HHmmss}.json";
            string fullPath = Path.Combine(dir, file);
            File.WriteAllText(fullPath, JsonUtility.ToJson(report, true));
            LastSavedPath = fullPath;
            return fullPath;
        }

        private void ComputeRecommendations()
        {
            if (grabPinchDistancesMm.Count == 0)
            {
                report.pinchMinMm = 0f;
                report.pinchMedianMm = 0f;
                report.pinchMaxMm = 0f;
                report.recommendedCloseMm = report.configuredPinchCloseMm;
                report.recommendedOpenMm = report.configuredPinchOpenMm;
                LastRecommendationSummary =
                    $"已采 {report.frames.Count} 帧（系统捏合/无关节距样本），维持 {report.recommendedCloseMm:F0}/{report.recommendedOpenMm:F0} mm";
                return;
            }

            grabPinchDistancesMm.Sort();
            int n = grabPinchDistancesMm.Count;
            report.pinchMinMm = grabPinchDistancesMm[0];
            report.pinchMedianMm = grabPinchDistancesMm[n / 2];
            report.pinchMaxMm = grabPinchDistancesMm[n - 1];

            float p85 = grabPinchDistancesMm[Mathf.Clamp(Mathf.FloorToInt(n * 0.85f), 0, n - 1)];
            report.recommendedCloseMm = Mathf.Clamp(Mathf.Max(22f, p85 + 6f), 20f, 38f);
            report.recommendedOpenMm = Mathf.Clamp(report.recommendedCloseMm + 18f, 38f, 62f);

            LastRecommendationSummary =
                $"已采 {report.frames.Count} 帧 · 中位捏距 {report.pinchMedianMm:F1}mm · 意外短松 {report.shortDropsUnder250ms} 次 · 建议 {report.recommendedCloseMm:F0}/{report.recommendedOpenMm:F0}mm";
        }
    }
}
