using System;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 第一章三进场景的 Zone 0 苏醒序幕控制器：
    /// 开局以单通道立体帘黑与低位起身视角进入 Zone 0 试炼室，
    /// 自动播报 ROOM_WAKE（WK01/WK02）并在结束后衔接移动教学（MV01），引导玩家出北门进入一进外庭。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThreeJinWakeUpPrelude : MonoBehaviour
    {
        [Header("一、核心引用")]
        [InspectorName("RPG 总控")] public LinearRpgController rpg;
        [InspectorName("旁白调度器")] public NarrationScheduler scheduler;
        [InspectorName("三进台本资产")] public NarrationScriptSO scriptAsset;
        [InspectorName("视野帘黑组件")] public OpticalVistaCurtain curtain;
        [InspectorName("帘黑覆盖材质")] public Material curtainOverlayMaterial;
        [InspectorName("Zone 0 试炼流程控制器（可选）")] public ThreeJinZone0TrialController trialController;

        [Header("二、台本段落与流程节点")]
        [InspectorName("苏醒旁白段落 ID")] public string wakeSectionId = "ROOM_WAKE";
        [InspectorName("起身移动教学段落 ID")] public string moveHintSectionId = "ZONE0_WAKE_MOVE";
        [InspectorName("苏醒完成流程节点（可选）")] public FlowNodeSO wakeCompletedFlowNode;
        [InspectorName("Zone 0 北门出界 Z 阈值")] public float zone0ExitZ = 33.7f;

        [Header("三、苏醒帘黑与起身曲线")]
        [InspectorName("初始低位高度偏移（米）")] public float initialWakingFloorOffset = -0.36f;
        [InspectorName("满黑保持时长（秒）"), Min(0f)] public float blackoutHoldSeconds = 0.85f;
        [InspectorName("帘黑淡出时长（秒）"), Min(0.1f)] public float curtainFadeSeconds = 2.40f;
        [InspectorName("起身抬高时长（秒）"), Min(0.1f)] public float standUpDurationSeconds = 3.40f;

        bool started;
        bool completed;
        bool curtainFinished;
        bool standUpFinished;
        bool exitedZone0;
        bool cameraSpaceCaptured;
        Transform trackingSpaceTarget;
        Vector3 baseTrackingSpaceLocalPos;
        float baseRigFloorOffset;
        float elapsed;
        Material runtimeFallbackMaterial;

        public bool HasStarted => started;
        public bool IsComplete => completed && curtainFinished && standUpFinished;

        void OnEnable()
        {
            if (rpg) rpg.CheckpointRestored += OnCheckpointRestored;
            if (!completed)
                BindCurtainCamera(1f);
        }

        void OnDisable()
        {
            if (rpg) rpg.CheckpointRestored -= OnCheckpointRestored;
            RestoreCameraOffset();
            if (curtain && (!rpg || !rpg.Input.PassengerTransitActive))
                curtain.Clear();
        }

        void OnDestroy()
        {
            if (runtimeFallbackMaterial)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackMaterial);
                else DestroyImmediate(runtimeFallbackMaterial);
                runtimeFallbackMaterial = null;
            }
        }

        void Update()
        {
            if (!rpg) return;
            if (!rpg.CanAct)
            {
                if (!started && !completed)
                    BindCurtainCamera(1f);
                return;
            }

            if (!started)
            {
                if (wakeCompletedFlowNode && rpg.IsFlowDone(wakeCompletedFlowNode))
                {
                    FinishImmediately();
                    return;
                }

                started = true;
                elapsed = 0f;
                ApplyWakingOffset(initialWakingFloorOffset);
                TriggerWakeNarration();
            }

            if (rpg.locomotion && rpg.locomotion.PlayerFloorPosition.z >= zone0ExitZ)
                exitedZone0 = true;

            elapsed += Time.deltaTime;

            if (!curtainFinished)
            {
                if (rpg.Input.PassengerTransitActive)
                {
                    curtainFinished = true;
                }
                else
                {
                    float fadeT = Mathf.Clamp01((elapsed - blackoutHoldSeconds) / Mathf.Max(0.1f, curtainFadeSeconds));
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, fadeT);
                    BindCurtainCamera(alpha);
                    if (fadeT >= 1f)
                    {
                        curtain?.Clear();
                        curtainFinished = true;
                    }
                }
            }

            if (!standUpFinished)
            {
                float riseT = Mathf.Clamp01((elapsed - blackoutHoldSeconds) / Mathf.Max(0.1f, standUpDurationSeconds));
                float offset = Mathf.Lerp(initialWakingFloorOffset, 0f, Mathf.SmoothStep(0f, 1f, riseT));
                ApplyWakingOffset(offset);
                if (riseT >= 1f)
                {
                    RestoreCameraOffset();
                    standUpFinished = true;
                }
            }

            if (curtainFinished && standUpFinished)
                completed = true;
        }

        void OnCheckpointRestored()
        {
            if (wakeCompletedFlowNode && rpg && rpg.IsFlowDone(wakeCompletedFlowNode))
                FinishImmediately();
        }

        void FinishImmediately()
        {
            started = true;
            completed = true;
            curtainFinished = true;
            standUpFinished = true;
            RestoreCameraOffset();
            if (curtain && (!rpg || !rpg.Input.PassengerTransitActive))
                curtain.Clear();
        }

        void CaptureCameraBase()
        {
            if (cameraSpaceCaptured || !rpg || !rpg.locomotion) return;
            var loco = rpg.locomotion;
            baseRigFloorOffset = loco.rigFloorOffset;
            if (loco.head && loco.rigRoot && loco.head.parent && loco.head.parent != loco.rigRoot &&
                loco.head.parent.IsChildOf(loco.rigRoot))
            {
                trackingSpaceTarget = loco.head.parent;
                baseTrackingSpaceLocalPos = trackingSpaceTarget.localPosition;
            }
            cameraSpaceCaptured = true;
        }

        void ApplyWakingOffset(float offsetMeters)
        {
            CaptureCameraBase();
            if (!cameraSpaceCaptured || !rpg || !rpg.locomotion) return;
            if (trackingSpaceTarget)
            {
                trackingSpaceTarget.localPosition = baseTrackingSpaceLocalPos + Vector3.up * offsetMeters;
                return;
            }
            float safeOffset = Mathf.Max(offsetMeters, -(rpg.locomotion.maximumFloorStep * 0.75f));
            rpg.locomotion.rigFloorOffset = baseRigFloorOffset + safeOffset;
        }

        void RestoreCameraOffset()
        {
            if (!cameraSpaceCaptured) return;
            if (trackingSpaceTarget)
                trackingSpaceTarget.localPosition = baseTrackingSpaceLocalPos;
            else if (rpg && rpg.locomotion)
                rpg.locomotion.rigFloorOffset = baseRigFloorOffset;
        }

        void BindCurtainCamera(float alpha)
        {
            if (!rpg || rpg.Input.PassengerTransitActive) return;

            Camera headCam = rpg.locomotion && rpg.locomotion.head
                ? rpg.locomotion.head.GetComponent<Camera>()
                : null;
            if (!headCam) return;

            if (!curtain)
                curtain = rpg.GetComponent<OpticalVistaCurtain>() ?? rpg.gameObject.AddComponent<OpticalVistaCurtain>();

            Material mat = ResolveCurtainMaterial();
            if (mat)
                curtain.BindCamera(headCam, mat);
            curtain.SetWeights(alpha, 0f);
        }

        Material ResolveCurtainMaterial()
        {
            if (curtainOverlayMaterial) return curtainOverlayMaterial;
            if (runtimeFallbackMaterial) return runtimeFallbackMaterial;
            Shader shader = Shader.Find("NarutoVR/OpticalVistaOverlay");
            if (!shader) return null;
            runtimeFallbackMaterial = new Material(shader) { name = "ThreeJinWakeUpCurtain_Runtime" };
            return runtimeFallbackMaterial;
        }

        void TriggerWakeNarration()
        {
            if (!scheduler || !scriptAsset || string.IsNullOrWhiteSpace(wakeSectionId)) return;
            var section = scriptAsset.FindSection(wakeSectionId);
            if (section == null) return;
            var lines = scriptAsset.BuildLines(wakeSectionId);
            if (lines.Count == 0) return;

            var request = new NarrationRequest
            {
                RequestId = $"{scriptAsset.scriptId}:{section.sectionId}",
                Lines = lines,
                Priority = NarrationPriority.Main,
                Policy = NarrationConflictPolicy.Preempt,
                CompletedFlowNode = wakeCompletedFlowNode,
                OnFinished = OnWakeNarrationFinished
            };
            scheduler.Submit(request);
        }

        void OnWakeNarrationFinished()
        {
            if (!this || !isActiveAndEnabled || exitedZone0 || !rpg || !rpg.CanAct) return;
            if (trialController && trialController.isActiveAndEnabled)
            {
                trialController.BeginTrialAfterWake();
                return;
            }
            if (!scheduler || !scriptAsset || string.IsNullOrWhiteSpace(moveHintSectionId)) return;

            scheduler.PlayScript(
                scriptAsset,
                moveHintSectionId,
                NarrationPriority.Side,
                NarrationConflictPolicy.Queue);
        }
    }
}
