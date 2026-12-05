using System;
using System.Collections.Generic;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using Unity.XR.OpenXR.Features.PICOSupport;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace NarutoVR.SealCombat.Diagnostics
{
    /// <summary>
    /// Standalone PICO locomotion data collection controller.
    /// Runs 8 guided sequential trials (hands-free auto-advance + retry/skip/pause controls)
    /// and writes 60-90Hz JSONL records using the exact OfficialHandPoseDetector stack.
    /// </summary>
    [DefaultExecutionOrder(250)]
    public sealed class LocomotionCaptureSession : MonoBehaviour
    {
        [Header("追踪与手形配置")]
        public SealXRHandsSource xrHandsSource;
        public Transform recordingOrigin;
        public Transform headTransform;
        public BasicHandPoseSettings handPoseSettings;

        [Header("采集频率与采样")]
        [Range(30, 120)] public int targetSampleRate = 90;
        [Range(0.04f, 0.5f)] public float staleAfterSeconds = NarutoVR.SealLab.SealLab.DefaultStaleAfterSeconds;
        public bool autoStartOnBegin = true;
        public bool forcePicoEvidence;

        [Header("试次定义")]
        public LocomotionTrialDefinition[] trials;

        LocomotionCaptureEvaluator evaluator;
        LocomotionCaptureLogger logger;
        readonly SealFeatureExtractor extractor = new();
        readonly List<SealFeature> features = new(64);

        int trialCursor;
        int attemptNumber = 1;
        LocomotionCapturePhase phase = LocomotionCapturePhase.Idle;
        double phaseDeadline;
        double pausedRemaining;
        double nextSampleAt;
        double rateWindowStart;
        int rateWindowFrames;

        public bool IsPaused { get; private set; }
        public LocomotionCapturePhase Phase => phase;
        public int CurrentTrialNumber => trials != null && trialCursor >= 0 && trialCursor < trials.Length ? trials[trialCursor].index : 0;
        public int TotalTrials => trials?.Length ?? 0;
        public int CurrentAttempt => attemptNumber;
        public LocomotionTrialDefinition CurrentTrial => trials != null && trialCursor >= 0 && trialCursor < trials.Length ? trials[trialCursor] : null;
        public double RemainingSeconds => IsPaused ? Math.Max(0, pausedRemaining) : Math.Max(0, phaseDeadline - Now);
        public int RecordedFrames => logger?.WrittenCount ?? 0;
        public string SavedRelativePath => logger?.RelativePath ?? "";
        public string SavedFullPath => logger?.FilePath ?? "";
        public string LoggerError => logger?.LastError ?? "";
        public float MeasuredHz { get; private set; }
        public LocomotionCaptureRecord LatestRecord { get; private set; }
        public bool LeftRayValid => evaluator != null && evaluator.LeftRayValid;
        public Vector3 LeftRayOrigin => evaluator != null ? evaluator.LeftRayOrigin : Vector3.zero;
        public Vector3 LeftRayDirection => evaluator != null ? evaluator.LeftRayDirection : Vector3.forward;
        public bool RightRayValid => evaluator != null && evaluator.RightRayValid;
        public Vector3 RightRayOrigin => evaluator != null ? evaluator.RightRayOrigin : Vector3.zero;
        public Vector3 RightRayDirection => evaluator != null ? evaluator.RightRayDirection : Vector3.forward;

        public Func<double> ClockOverride { get; set; }
        double Now => ClockOverride != null ? ClockOverride() : Time.realtimeSinceStartupAsDouble;

        public void EnsureInitialized()
        {
            if (trials == null || trials.Length == 0)
                trials = LocomotionCaptureTrials.CreateDefault();
            if (evaluator == null && handPoseSettings)
                evaluator = new LocomotionCaptureEvaluator(handPoseSettings);
            if (!headTransform && Camera.main)
                headTransform = Camera.main.transform;
        }

        void Start()
        {
            Application.targetFrameRate = 90;
            EnsureInitialized();
            if (autoStartOnBegin)
                BeginSession(Application.persistentDataPath);
        }

        public bool BeginSession(string persistentDataRoot)
        {
            EnsureInitialized();
            if (evaluator == null)
            {
                Debug.LogError("[LocomotionCapture] Missing BasicHandPoseSettings.");
                return false;
            }
            logger?.Dispose();
            logger = new LocomotionCaptureLogger(LocomotionCaptureLogger.DefaultFlushIntervalFrames);
            if (!logger.Start(persistentDataRoot))
            {
                Debug.LogError("[LocomotionCapture] Failed to open capture file: " + logger.LastError);
                return false;
            }
            evaluator.Reset();
            trialCursor = 0;
            attemptNumber = 1;
            IsPaused = false;
            nextSampleAt = 0;
            rateWindowStart = Now;
            rateWindowFrames = 0;
            MeasuredHz = 0f;
            StartPrep(Now);
            Debug.Log("[LocomotionCapture] Session started: " + logger.FilePath);
            return true;
        }

        void StartPrep(double now)
        {
            if (trials == null || trialCursor >= trials.Length)
            {
                CompleteSession();
                return;
            }
            phase = LocomotionCapturePhase.Prep;
            phaseDeadline = now + Math.Max(0.5, trials[trialCursor].prepSeconds);
        }

        void StartRecord(double now)
        {
            if (trials == null || trialCursor >= trials.Length)
            {
                CompleteSession();
                return;
            }
            phase = LocomotionCapturePhase.Record;
            phaseDeadline = now + Math.Max(0.5, trials[trialCursor].recordSeconds);
        }

        void CompleteSession()
        {
            phase = LocomotionCapturePhase.Completed;
            IsPaused = false;
            logger?.Flush();
        }

        public void TogglePause()
        {
            if (phase != LocomotionCapturePhase.Prep && phase != LocomotionCapturePhase.Record) return;
            double now = Now;
            if (!IsPaused)
            {
                pausedRemaining = Math.Max(0, phaseDeadline - now);
                IsPaused = true;
                logger?.Flush();
            }
            else
            {
                phaseDeadline = now + pausedRemaining;
                IsPaused = false;
            }
        }

        public void RetryCurrentTrial()
        {
            if (trials == null || trials.Length == 0) return;
            if (phase == LocomotionCapturePhase.Completed)
                trialCursor = Math.Max(0, trials.Length - 1);
            attemptNumber++;
            IsPaused = false;
            logger?.Flush();
            StartPrep(Now);
        }

        public void SkipCurrentTrial()
        {
            if (trials == null || trials.Length == 0 || phase == LocomotionCapturePhase.Completed) return;
            logger?.Flush();
            trialCursor++;
            attemptNumber = 1;
            IsPaused = false;
            if (trialCursor >= trials.Length) CompleteSession();
            else StartPrep(Now);
        }

        public void RestartAllTrials()
        {
            BeginSession(Application.persistentDataPath);
        }

        void LateUpdate()
        {
            double now = Now;
            HandleDebugHotkeys();
            if (evaluator == null) return;

            double period = 1.0 / Mathf.Clamp(targetSampleRate, 30, 120);
            if (!NarutoVR.SealLab.SealLab.ShouldSampleAt(now, nextSampleAt, period, Time.unscaledDeltaTime))
                return;
            nextSampleAt = NarutoVR.SealLab.SealLab.AdvanceNextSample(now, nextSampleAt, period);

            AdvanceStateMachine(now);

            bool picoMode = forcePicoEvidence ||
                (xrHandsSource && Application.platform == RuntimePlatform.Android &&
                 OpenXRSettings.Instance?.GetFeature<PICOFeature>()?.enabled == true);

            SealFrame frame = CaptureLiveFrame(now, out float leftPinch, out float rightPinch);
            if (frame != null)
                extractor.Extract(frame, features, picoMode);
            else
                features.Clear();

            Vector3 headPos = headTransform ? headTransform.position : Vector3.zero;
            Vector3 headFwd = headTransform ? headTransform.forward : Vector3.forward;

            var record = evaluator.Evaluate(frame, features, recordingOrigin, headPos, headFwd,
                leftPinch, rightPinch, picoMode, now);

            var current = CurrentTrial;
            record.trialIndex = current != null ? current.index : 0;
            record.attempt = attemptNumber;
            record.label = current != null ? current.label : "completed";
            record.trialPhase = phase == LocomotionCapturePhase.Record ? "record" : "prep";
            record.phaseRemainingSeconds = RemainingSeconds;
            LatestRecord = record;

            if (!IsPaused && (phase == LocomotionCapturePhase.Prep || phase == LocomotionCapturePhase.Record) && logger != null && logger.IsOpen)
            {
                logger.Write(record);
                rateWindowFrames++;
                double elapsed = now - rateWindowStart;
                if (elapsed >= 0.5)
                {
                    MeasuredHz = (float)(rateWindowFrames / elapsed);
                    rateWindowStart = now;
                    rateWindowFrames = 0;
                }
            }
        }

        public void AdvanceStateMachine(double now)
        {
            if (IsPaused || trials == null || phase == LocomotionCapturePhase.Idle || phase == LocomotionCapturePhase.Completed)
                return;

            if (now < phaseDeadline) return;

            if (phase == LocomotionCapturePhase.Prep)
            {
                StartRecord(now);
            }
            else if (phase == LocomotionCapturePhase.Record)
            {
                logger?.Flush();
                trialCursor++;
                attemptNumber = 1;
                if (trialCursor >= trials.Length) CompleteSession();
                else StartPrep(now);
            }
        }

        SealFrame CaptureLiveFrame(double now, out float leftPinch, out float rightPinch)
        {
            leftPinch = rightPinch = 0f;
            if (!xrHandsSource || !xrHandsSource.IsConfigured) return null;

            HandSnapshot left = xrHandsSource.Capture(true, recordingOrigin, now, staleAfterSeconds);
            HandSnapshot right = xrHandsSource.Capture(false, recordingOrigin, now, staleAfterSeconds);
            leftPinch = ReadPinchStrength(true, xrHandsSource.leftHand, left.observedAt);
            rightPinch = ReadPinchStrength(false, xrHandsSource.rightHand, right.observedAt);

            return new SealFrame
            {
                time = now,
                label = CurrentTrial?.label ?? "",
                source = "OpenXR / XR Hands / " + xrHandsSource.RuntimeName,
                left = left,
                right = right
            };
        }

        float ReadPinchStrength(bool isLeft, Oculus.Interaction.Input.Hand hand, double observedAt)
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is HandInteractionProfile.HandInteraction ext && ext.enabled &&
                    ext.usages.Contains(isLeft ? CommonUsages.LeftHand : CommonUsages.RightHand) &&
                    Math.Abs(ext.lastUpdateTime - observedAt) <= staleAfterSeconds &&
                    ext.pinchReady.isPressed)
                {
                    float val = ext.pinchValue.ReadValue();
                    if (float.IsFinite(val) && val >= 0f && val <= 1f) return val;
                }
            }
            if (hand != null && hand.IsConnected && hand.IsTrackedDataValid)
            {
                float s = hand.GetFingerPinchStrength(HandFinger.Index);
                if (float.IsFinite(s) && s > 0f) return Mathf.Clamp01(s);
            }
            return 0f;
        }

        void HandleDebugHotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.spaceKey.wasPressedThisFrame || kb.nKey.wasPressedThisFrame) SkipCurrentTrial();
            else if (kb.rKey.wasPressedThisFrame) RetryCurrentTrial();
            else if (kb.pKey.wasPressedThisFrame) TogglePause();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) logger?.Flush();
        }

        void OnDisable() => logger?.Flush();

        public void EndSession()
        {
            logger?.Dispose();
            logger = null;
        }

        void OnDestroy() => EndSession();
    }
}
