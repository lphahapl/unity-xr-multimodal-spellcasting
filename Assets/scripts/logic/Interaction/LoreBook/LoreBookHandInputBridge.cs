using System;
using NarutoVR.SealCombat.Rpg;
using NarutoVR.SealLab;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using SealLabComponent = NarutoVR.SealLab.SealLab;

namespace NarutoVR.LoreBook
{
    public struct LoreBookHandSample
    {
        public bool isLeft;
        public bool handValid;
        public bool rayValid;
        public Ray ray;
        public bool tipValid;
        public Vector3 tipWorld;
        public bool pinchPressed;
        public bool pinchJustPressed;
        public bool pinchJustReleased;
        public float pinchDistance;
        public bool systemPinch;
        public bool systemPressed;
        public string raySource;
        public string pinchSource;
        public string label;
    }

    /// <summary>
    /// 统一手部与桌面输入桥接器：
    /// 1) 测试注入覆盖（自动化验收）；
    /// 2) LinearRpgController（如接入战斗场景）；
    /// 3) SealLab / SealXRHandsSource（独立 OpenXR / Quest / PICO 实验场景）；
    /// 4) 无 VR 追踪时的桌面鼠标左键回退，方便 PC 调试。
    /// 内置捏合迟滞防抖、瞬时失追宽限与射线平滑滤波，并绘制当前指向激光与落点光点。
    /// </summary>
    public sealed class LoreBookHandInputBridge : MonoBehaviour
    {
        [Header("一、追踪来源（可自动查找）")]
        public LinearRpgController rpgController;
        public SealLabComponent sealLab;
        public Transform headTransform;

        [Header("二、指针视觉")]
        public bool showRayVisuals = true;
        public bool allowDesktopMouseFallback = true;

        private sealed class HandFilterState
        {
            public bool engaged;
            public int downConfirmCount;
            public float releaseGraceTimer;
            public float trackingLossTimer;
            public bool hasSmoothedRay;
            public Vector3 smoothedOrigin;
            public Vector3 smoothedDirection;
            public LoreBookHandSample latest;
        }

        private readonly HandFilterState leftState = new HandFilterState();
        private readonly HandFilterState rightState = new HandFilterState();

        private bool hasTestOverride;
        private PlayerHandObservation overrideLeftObs;
        private PlayerHandObservation overrideRightObs;
        private bool desktopModeActive;

        private LineRenderer rayLine;
        private Transform reticleVisual;
        private Material rayMat;
        private Material reticleMat;

        public LoreBookHandSample LeftSample => leftState.latest;
        public LoreBookHandSample RightSample => rightState.latest;
        public bool DesktopMouseActive => desktopModeActive;

        public void SetTestOverride(PlayerHandObservation left, PlayerHandObservation right)
        {
            hasTestOverride = true;
            overrideLeftObs = left;
            overrideRightObs = right;
        }

        public void ClearTestOverride()
        {
            hasTestOverride = false;
            overrideLeftObs = default;
            overrideRightObs = default;
        }

        private void Awake()
        {
            AutoResolveSources();
            EnsurePointerVisuals();
        }

        private void OnDestroy()
        {
            if (rayLine && rayLine.gameObject) Destroy(rayLine.gameObject);
            if (reticleVisual && reticleVisual.gameObject) Destroy(reticleVisual.gameObject);
            if (rayMat) Destroy(rayMat);
            if (reticleMat) Destroy(reticleMat);
        }

        public void AutoResolveSources()
        {
            if (!rpgController) rpgController = FindFirstObjectByType<LinearRpgController>();
            if (!sealLab) sealLab = FindFirstObjectByType<SealLabComponent>();
            if (!headTransform && rpgController && rpgController.locomotion && rpgController.locomotion.head)
            {
                headTransform = rpgController.locomotion.head;
            }
            if (!headTransform && Camera.main)
            {
                headTransform = Camera.main.transform;
            }
        }

        /// <summary>采集本帧左右手（或桌面鼠标）状态并应用手势特调滤波。</summary>
        public void SampleInputs(LoreBookGestureConfigSO cfg, float dt)
        {
            AutoResolveSources();

            PlayerHandObservation leftObs;
            PlayerHandObservation rightObs;

            if (hasTestOverride)
            {
                leftObs = overrideLeftObs;
                rightObs = overrideRightObs;
                desktopModeActive = false;
            }
            else if (rpgController && rpgController.IsReady)
            {
                leftObs = rpgController.Input.LeftPickupHand;
                rightObs = rpgController.Input.LatestHand;
                desktopModeActive = false;
            }
            else if (sealLab && sealLab.Frame != null)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                leftObs = BuildFromSealFrame(sealLab, true, headTransform, now);
                rightObs = BuildFromSealFrame(sealLab, false, headTransform, now);
                desktopModeActive = false;
            }
            else
            {
                leftObs = default;
                rightObs = default;
                desktopModeActive = false;
            }

            if (allowDesktopMouseFallback && !hasTestOverride && !leftObs.rightValid && !rightObs.rightValid)
            {
                var mouse = Mouse.current;
                if (mouse != null && headTransform && Camera.main)
                {
                    desktopModeActive = true;
                    Vector2 screenPos = mouse.position.ReadValue();
                    Ray mouseRay = Camera.main.ScreenPointToRay(screenPos);
                    rightObs = new PlayerHandObservation
                    {
                        rightValid = true,
                        pinchValid = true,
                        systemPinch = true,
                        systemPressed = mouse.leftButton.isPressed,
                        rayValid = true,
                        rayOrigin = mouseRay.origin,
                        rayDirection = mouseRay.direction,
                        raySource = "桌面鼠标射线",
                        pinchSource = "桌面鼠标左键",
                        headPosition = headTransform.position,
                        headForward = headTransform.forward,
                        tipUnavailable = true
                    };
                }
            }

            UpdateHandState(leftState, leftObs, true, cfg, dt);
            UpdateHandState(rightState, rightObs, false, cfg, dt);
        }

        public void UpdateRayVisual(bool show, Vector3 origin, Vector3 endPoint, bool hasHit, bool isGrabbing, bool isSnapArmed)
        {
            if (!showRayVisuals || !show)
            {
                if (rayLine) rayLine.enabled = false;
                if (reticleVisual) reticleVisual.gameObject.SetActive(false);
                return;
            }

            EnsurePointerVisuals();
            rayLine.enabled = true;
            rayLine.SetPosition(0, origin);
            rayLine.SetPosition(1, endPoint);

            Color lineCol = isGrabbing
                ? (isSnapArmed ? new Color(0.271f, 0.850f, 0.660f, 0.95f) : new Color(0.898f, 0.737f, 0.388f, 0.95f))
                : (hasHit ? new Color(0.851f, 0.650f, 0.320f, 0.78f) : new Color(0.686f, 0.651f, 0.573f, 0.42f));

            if (rayMat && rayMat.HasProperty("_BaseColor"))
            {
                rayMat.SetColor("_BaseColor", lineCol);
            }

            if (hasHit)
            {
                reticleVisual.gameObject.SetActive(true);
                reticleVisual.position = endPoint;
                reticleVisual.localScale = Vector3.one * (isGrabbing ? 0.015f : 0.011f);
                if (reticleMat && reticleMat.HasProperty("_BaseColor"))
                {
                    reticleMat.SetColor("_BaseColor", lineCol);
                }
            }
            else
            {
                reticleVisual.gameObject.SetActive(false);
            }
        }

        private static void UpdateHandState(
            HandFilterState state,
            PlayerHandObservation obs,
            bool isLeft,
            LoreBookGestureConfigSO cfg,
            float dt)
        {
            bool prevPressed = state.engaged;
            bool valid = obs.rightValid;

            if (!valid)
            {
                state.trackingLossTimer += dt;
                if (state.engaged && state.trackingLossTimer <= cfg.trackingLossGraceSeconds)
                {
                    // 瞬时遮挡/失追宽限内保持手势锁定与上次稳定射线，避免半途错判定松手
                    state.latest.handValid = false;
                    state.latest.pinchPressed = true;
                    state.latest.pinchJustPressed = false;
                    state.latest.pinchJustReleased = false;
                    return;
                }

                state.engaged = false;
                state.downConfirmCount = 0;
                state.releaseGraceTimer = 0f;
                state.hasSmoothedRay = false;
                state.latest = new LoreBookHandSample
                {
                    isLeft = isLeft,
                    label = isLeft ? "Left" : "Right",
                    handValid = false,
                    pinchJustReleased = prevPressed
                };
                return;
            }

            state.trackingLossTimer = 0f;

            bool rawPinchDown = obs.PinchDown(cfg.pinchCloseDistance);
            bool rawPinchUp = obs.PinchUp(cfg.pinchOpenDistance);

            if (!state.engaged)
            {
                if (rawPinchDown)
                {
                    state.downConfirmCount++;
                    if (state.downConfirmCount >= Mathf.Max(1, cfg.pinchEngageConfirmFrames))
                    {
                        state.engaged = true;
                        state.downConfirmCount = 0;
                        state.releaseGraceTimer = 0f;
                    }
                }
                else
                {
                    state.downConfirmCount = 0;
                }
            }
            else
            {
                if (rawPinchUp)
                {
                    state.releaseGraceTimer += dt;
                    if (state.releaseGraceTimer >= cfg.pinchReleaseGraceSeconds)
                    {
                        state.engaged = false;
                        state.releaseGraceTimer = 0f;
                    }
                }
                else
                {
                    state.releaseGraceTimer = 0f;
                }
            }

            Vector3 rawOrigin = obs.rayValid && PlayerHandObservation.Finite(obs.rayOrigin)
                ? obs.rayOrigin
                : obs.rightWrist;
            Vector3 rawDir = obs.rayValid && obs.rayDirection.sqrMagnitude > 0.001f
                ? obs.rayDirection.normalized
                : (obs.headPosition != Vector3.zero && (rawOrigin - obs.headPosition).sqrMagnitude > 0.01f
                    ? (rawOrigin - obs.headPosition).normalized
                    : Vector3.forward);

            bool rayValid = obs.rayValid || (obs.rightValid && PlayerHandObservation.Finite(rawOrigin));
            if (rayValid)
            {
                if (!state.hasSmoothedRay)
                {
                    state.smoothedOrigin = rawOrigin;
                    state.smoothedDirection = rawDir;
                    state.hasSmoothedRay = true;
                }
                else if (!state.engaged && !rawPinchUp && Vector3.Distance(state.smoothedOrigin, rawOrigin) <= 0.045f &&
                         Vector3.Angle(state.smoothedDirection, rawDir) <= 15f)
                {
                    // Pinch-onset stabilization: keep wrist ray locked while index finger curls to confirm.
                    state.smoothedOrigin = Vector3.Lerp(state.smoothedOrigin, rawOrigin, 0.25f);
                }
                else
                {
                    float alpha = Mathf.Clamp(cfg.raySmoothingAlpha, 0.05f, 1f);
                    state.smoothedOrigin = Vector3.Lerp(state.smoothedOrigin, rawOrigin, alpha);
                    state.smoothedDirection = Vector3.Slerp(state.smoothedDirection, rawDir, alpha).normalized;
                }
            }

            state.latest = new LoreBookHandSample
            {
                isLeft = isLeft,
                label = isLeft ? "Left" : "Right",
                handValid = true,
                rayValid = rayValid && state.hasSmoothedRay,
                ray = state.hasSmoothedRay ? new Ray(state.smoothedOrigin, state.smoothedDirection) : default,
                tipValid = !obs.tipUnavailable && PlayerHandObservation.Finite(obs.rightTip),
                tipWorld = obs.rightTip,
                pinchPressed = state.engaged,
                pinchJustPressed = state.engaged && !prevPressed,
                pinchJustReleased = !state.engaged && prevPressed,
                pinchDistance = obs.pinchDistance,
                systemPinch = obs.systemPinch,
                systemPressed = obs.systemPressed,
                raySource = obs.raySource ?? "",
                pinchSource = obs.pinchSource ?? ""
            };
        }

        private static PlayerHandObservation BuildFromSealFrame(
            SealLabComponent lab,
            bool forLeft,
            Transform head,
            double now)
        {
            SealFrame frame = lab.Frame;
            if (frame == null) return default;

            HandSnapshot hand = forLeft ? frame.left : frame.right;
            int wrist = (int)HandJointId.HandWristRoot;
            int index = (int)HandJointId.HandIndex1;
            int middle = (int)HandJointId.HandMiddle1;
            int tip = (int)HandJointId.HandIndexTip;
            int thumb = (int)HandJointId.HandThumbTip;

            float maxAge = Mathf.Max(0.15f, lab.staleAfterSeconds);
            var obs = new PlayerHandObservation
            {
                source = frame.source,
                rightObserved = hand.observedAt,
                headPosition = head ? head.position : Vector3.zero,
                headForward = head ? head.forward : Vector3.forward,
                tipUnavailable = true
            };

            obs.rightValid = hand != null && hand.connected && hand.tracked && hand.fresh &&
                             hand.jointValid[wrist] &&
                             PlayerHandObservation.Fresh(true, hand.observedAt, now, maxAge);
            if (!obs.rightValid) return obs;

            Vector3 World(Vector3 localPos) => lab.recordingOrigin ? lab.recordingOrigin.TransformPoint(localPos) : localPos;

            Vector3 wristWorld = World(hand.joints[wrist].position);
            if (!PlayerHandObservation.Finite(wristWorld))
            {
                obs.rightValid = false;
                return obs;
            }
            obs.rightWrist = wristWorld;

            if (hand.jointValid[tip])
            {
                obs.rightTip = World(hand.joints[tip].position);
                obs.tipUnavailable = !PlayerHandObservation.Finite(obs.rightTip);
            }

            bool hasIndex = hand.jointValid[index];
            bool hasMiddle = hand.jointValid[middle];
            if (hasIndex || hasMiddle)
            {
                Vector3 baseLocal = hasIndex && hasMiddle
                    ? (hand.joints[index].position + hand.joints[middle].position) * 0.5f
                    : hand.joints[hasIndex ? index : middle].position;
                Vector3 axis = World(baseLocal) - wristWorld;
                if (PlayerHandObservation.Finite(axis) && axis.magnitude >= 0.02f && axis.magnitude <= 0.16f)
                {
                    obs.rayOrigin = wristWorld;
                    obs.rayDirection = axis.normalized;
                    obs.rayValid = true;
                    obs.raySource = "骨骼·腕到指根";
                }
            }

            if (!obs.tipUnavailable && hand.jointValid[thumb])
            {
                obs.pinchDistance = Vector3.Distance(obs.rightTip, World(hand.joints[thumb].position));
                obs.pinchValid = float.IsFinite(obs.pinchDistance);
                if (obs.pinchValid) obs.pinchSource = "骨骼·拇食指距离";
            }

            WristHandChannels.Apply(
                ref obs,
                lab.recordingOrigin,
                wristWorld,
                maxAge,
                lab.xrHandsSource,
                (forLeft ? lab.leftTrackedHand : lab.rightTrackedHand) as IHand,
                forLeft);

            obs.rayAnchorValid = obs.rayValid;
            return obs;
        }

        private void EnsurePointerVisuals()
        {
            if (rayLine && reticleVisual) return;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            rayMat = new Material(unlit);
            reticleMat = new Material(unlit);

            var lineGo = new GameObject("LoreBook_HandRay");
            lineGo.transform.SetParent(transform, false);
            rayLine = lineGo.AddComponent<LineRenderer>();
            rayLine.useWorldSpace = true;
            rayLine.positionCount = 2;
            rayLine.startWidth = 0.0032f;
            rayLine.endWidth = 0.0018f;
            rayLine.sharedMaterial = rayMat;
            rayLine.enabled = false;

            var sphereGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphereGo.name = "LoreBook_RayReticle";
            sphereGo.transform.SetParent(transform, false);
            var col = sphereGo.GetComponent<Collider>();
            if (col)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            sphereGo.GetComponent<MeshRenderer>().sharedMaterial = reticleMat;
            reticleVisual = sphereGo.transform;
            reticleVisual.gameObject.SetActive(false);
        }
    }
}
