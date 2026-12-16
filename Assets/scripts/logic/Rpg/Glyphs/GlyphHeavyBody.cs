using System;
using NarutoVR.Audio;
using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class GlyphHeavyBody : ChapterFlowObject
    {
        [InspectorName("允许施力的局部轴"), Tooltip("零向量允许自由推拉；非零向量限制符力方向，保留刚体的重力和碰撞。")]
        public Vector3 localAxis;

        [Header("位移触发解锁（可选，未配流程节点时不启用）")]
        [InspectorName("RPG 总控")] public LinearRpgController player;
        [InspectorName("移开后写入的流程节点（可选）")] public FlowNodeSO clearedFlowNode;
        [InspectorName("解锁水平位移（米）"), Min(0.15f)] public float unlockDistance = 0.95f;
        [InspectorName("须经千钧符施力")] public bool requireGlyphImpulse = true;
        [InspectorName("已解锁静置偏移（米）")] public Vector3 clearedOffset = new Vector3(1.55f, 0f, -0.35f);
        [InspectorName("解锁提示文案")] public string unlockFeedbackMessage = "重物已移开";

        [Header("状态光环与音效反馈（可选）")]
        [InspectorName("状态标识环渲染器")] public Renderer statusRingRenderer;
        [InspectorName("未解锁标识材质")] public Material lockedRingMaterial;
        [InspectorName("已解锁标识材质")] public Material unlockedRingMaterial;
        [InspectorName("解锁音效配置（可选）")] public InteractableAudioProfile audioProfile;
        [InspectorName("反馈声源（可选）")] public AudioSource feedbackAudioSource;

        readonly InteractionAudioCuePlayer audioCuePlayer = new();
        Rigidbody body;
        LinearRpgController subscribedPlayer;
        Vector3 restPosition;
        Quaternion restRotation = Quaternion.identity;
        bool restPoseCaptured;
        bool movedByGlyph;

        // 旧场景保留 player / clearedFlowNode，新场景可直接用基类字段。
        FlowNodeSO DisplacementNode => clearedFlowNode ? clearedFlowNode : completionFlowNode;
        public Rigidbody Body => body ? body : body = GetComponent<Rigidbody>();
        public bool CanManipulate => Body && !Body.isKinematic && CanTriggerFlow(player, out _);
        public bool IsDisplacementUnlocked { get; private set; }
        public bool MovedByGlyph => movedByGlyph;
        public float HorizontalDisplacement => restPoseCaptured
            ? Vector3.ProjectOnPlane(transform.position - restPosition, Vector3.up).magnitude
            : 0f;

        /// <summary>仅在千钧符确实向刚体施加非零冲量时通知当前道具。</summary>
        public event Action<Vector3> GlyphImpulseApplied;
        public event Action DisplacementUnlocked;

        void Awake()
        {
            if (!DisplacementNode) return;
            CaptureRestPose();
            ApplyRingMaterial();
        }

        void OnEnable()
        {
            if (!DisplacementNode) return;
            CaptureRestPose();
            SubscribeCheckpoint();
            SyncDisplacementFromFlow();
        }

        void OnDisable()
        {
            UnsubscribeCheckpoint();
        }

        void OnDestroy()
        {
            UnsubscribeCheckpoint();
            audioCuePlayer.Dispose();
        }

        void FixedUpdate()
        {
            if (!DisplacementNode || IsDisplacementUnlocked)
                return;
            EvaluateDisplacementTrigger();
        }

        public void ApplyGlyphImpulse(Vector3 impulse)
        {
            if (!CanManipulate || impulse == Vector3.zero) return;
            if (localAxis.sqrMagnitude > 0.000001f)
                impulse = Vector3.Project(impulse, transform.TransformDirection(localAxis));
            if (impulse == Vector3.zero) return;
            movedByGlyph = true;
            Body.AddForce(impulse, ForceMode.Impulse);
            GlyphImpulseApplied?.Invoke(impulse);
        }

        /// <summary>校验重物是否已被千钧符移开至解锁阈值；未配置流程节点时直接返回 false。</summary>
        public bool EvaluateDisplacementTrigger()
        {
            if (!DisplacementNode)
                return false;
            if (IsDisplacementUnlocked)
                return true;

            CaptureRestPose();
            if (requireGlyphImpulse && !movedByGlyph)
                return false;
            if (HorizontalDisplacement < unlockDistance)
                return false;

            if (!CanTriggerFlow(player, out _)) return false;
            UnlockDisplacement(notifyPlayer: true);
            return true;
        }

        /// <summary>根据存档或运行期流程节点恢复重物已移开状态。</summary>
        public void SyncDisplacementFromFlow()
        {
            var owner = ResolveFlowPlayer(player);
            if (!owner || !DisplacementNode || !owner.IsFlowDone(DisplacementNode))
                return;

            CaptureRestPose();
            if (Body && !Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(restPosition + clearedOffset, restRotation);
            movedByGlyph = true;
            UnlockDisplacement(notifyPlayer: false);
        }

        void CaptureRestPose()
        {
            if (restPoseCaptured) return;
            restPosition = transform.position;
            restRotation = transform.rotation;
            restPoseCaptured = true;
        }

        void SubscribeCheckpoint()
        {
            var owner = ResolveFlowPlayer(player);
            if (!owner || subscribedPlayer == owner) return;
            UnsubscribeCheckpoint();
            subscribedPlayer = owner;
            subscribedPlayer.CheckpointRestored += SyncDisplacementFromFlow;
        }

        void UnsubscribeCheckpoint()
        {
            if (!subscribedPlayer) return;
            subscribedPlayer.CheckpointRestored -= SyncDisplacementFromFlow;
            subscribedPlayer = null;
        }

        void UnlockDisplacement(bool notifyPlayer)
        {
            if (IsDisplacementUnlocked) return;
            IsDisplacementUnlocked = true;
            ApplyRingMaterial();

            if (notifyPlayer)
            {
                bool audioHandled = audioProfile && audioCuePlayer.PlayFromProfile(
                    audioProfile, true, feedbackAudioSource, transform);
                var owner = ResolveFlowPlayer(player);
                CommitFlowNotification(owner, DisplacementNode, WorldTriggerVerbs.Cleared);
                if (owner && !string.IsNullOrWhiteSpace(unlockFeedbackMessage))
                    owner.PublishInteractionFeedback(true, unlockFeedbackMessage, audioHandled);
            }

            DisplacementUnlocked?.Invoke();
        }

        void ApplyRingMaterial()
        {
            if (!statusRingRenderer) return;
            Material target = IsDisplacementUnlocked ? unlockedRingMaterial : lockedRingMaterial;
            if (target)
                statusRingRenderer.sharedMaterial = target;
        }
    }
}
