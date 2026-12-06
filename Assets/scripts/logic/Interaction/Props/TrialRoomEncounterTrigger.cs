using NarutoVR.SealCombat.Events;
using UnityEngine;

namespace NarutoVR.SealCombat.Rpg
{
    /// <summary>
    /// 试炼屋残机偶单次入房交互触发器（继承 InteractableBase）：
    /// 玩家进入触发碰撞盒时调用非虚模板方法 OnInteract，
    /// 并重写交互门控 CanInteract 严格限制全局仅触发一次，重入试炼屋绝不再次刷出或唤醒残机偶。
    /// </summary>
    [DisallowMultipleComponent]
    public class TrialRoomEncounterTrigger : InteractableBase
    {
        [Header("四、试炼屋遭遇单次触发绑定")]
        [InspectorName("关联试炼遭遇")] public CombatRoomEncounter encounter;
        [InspectorName("触发碰撞盒")] public BoxCollider triggerCollider;
        [InspectorName("Zone 0 试炼控制器（可选）")] public ThreeJinZone0TrialController trialController;
        [InspectorName("离开房间后收口单次遭遇")] public bool closeEncounterOnExit = true;
        [InspectorName("离开判定额外余量（米）"), Min(0f)] public float exitMargin = 0.6f;
        [InspectorName("已触发后静默阻断反馈")] public bool suppressBlockedFeedbackAfterTrigger = true;
        [SerializeField, InspectorName("是否已触发过（运行时）")] bool hasTriggered;

        int triggerCount;
        bool wasPlayerInside;

        public bool HasTriggered => hasTriggered || IsCompletedInFlow(ResolvePlayer((LinearRpgController)null));
        public int TriggerCount => triggerCount;

        protected override string InteractionVerb => WorldTriggerVerbs.Entered;

        void Reset()
        {
            registerWithHandPickup = false;
            triggerCollider = GetComponent<BoxCollider>();
            hoverPrompt = "试炼屋触发区";
            successFeedback = string.Empty;
            failureFeedback = string.Empty;
        }

        void Awake()
        {
            registerWithHandPickup = false;
            if (!triggerCollider)
                triggerCollider = GetComponent<BoxCollider>();
            if (triggerCollider)
                triggerCollider.isTrigger = true;
        }

        protected override void OnEnable()
        {
            registerWithHandPickup = false;
            base.OnEnable();
            SyncTriggeredStateFromFlow();
        }

        protected override void OnDisable()
        {
            wasPlayerInside = false;
            base.OnDisable();
        }

        /// <summary>
        /// 重写交互门控 CanInteract：在基类启用/忙碌/流程前置校验之上，
        /// 结合单次标记与流程完成节点严格确保试炼屋残机偶只能触发一次。
        /// </summary>
        public override bool CanInteract(in InteractionContext context, out string reason)
        {
            if (!base.CanInteract(context, out reason))
                return false;

            if (hasTriggered)
            {
                reason = "试炼屋残机偶已触发过，不可重复触发";
                return false;
            }

            var player = ResolvePlayer(context);
            if (IsCompletedInFlow(player))
            {
                hasTriggered = true;
                reason = "试炼屋残机偶已完成，不可重复触发";
                return false;
            }

            if (!encounter)
            {
                reason = "未绑定试炼屋遭遇组件";
                return false;
            }

            if (encounter.IsComplete)
            {
                hasTriggered = true;
                reason = "试炼屋遭遇已结束";
                return false;
            }

            reason = null;
            return true;
        }

        public override bool TryInteract(in InteractionContext context)
        {
            if (hasTriggered || !encounter)
                return false;

            hasTriggered = true;
            triggerCount++;

            var player = ResolvePlayer(context);
            if (player && !encounter.rpg)
                encounter.rpg = player;

            if (!encounter.enabled)
                encounter.enabled = true;

            encounter.TickEncounter();

            if (trialController)
                trialController.NotifyRoom2EncounterTriggeredByTrigger();

            return true;
        }

        protected override void OnInteractionFeedback(in InteractionContext context, bool succeeded, string message)
        {
            // 重入被单次门控拦截时静默处理，避免每次走回试炼屋都弹出失败提示或播放错误音效
            if (!succeeded && suppressBlockedFeedbackAfterTrigger && HasTriggered)
                return;

            // 区域入房成功触发时若未配置文案，避免弹出空白 Toast
            if (succeeded && string.IsNullOrWhiteSpace(message))
                return;

            base.OnInteractionFeedback(context, succeeded, message);
        }

        void OnTriggerEnter(Collider other)
        {
            HandleTriggerEnter(other);
        }

        void OnTriggerExit(Collider other)
        {
            HandleTriggerExit(other);
        }

        /// <summary>
        /// 碰撞盒进入统一入口：验证进入者为玩家碰撞体后调用基类 OnInteract（由 CanInteract 门控限触发一次）。
        /// 公开以便单元测试与自动化校验确定性驱动。
        /// </summary>
        public bool HandleTriggerEnter(Collider other)
        {
            if (!isActiveAndEnabled || !other)
                return false;

            var player = ResolvePlayerFromCollider(other);
            if (!player)
                return false;

            wasPlayerInside = true;
            Vector3 origin = other.bounds.center;
            var context = InteractionContext.Scripted(player, origin);
            return OnInteract(context);
        }

        /// <summary>碰撞盒离开统一入口：玩家彻底离开房间后收口单次遭遇，防止重入唤醒残机偶。</summary>
        public void HandleTriggerExit(Collider other)
        {
            if (!isActiveAndEnabled || !other)
                return;

            var player = ResolvePlayerFromCollider(other);
            if (!player)
                return;

            if (player.locomotion && IsPointInsideTrigger(player.locomotion.PlayerFloorPosition, exitMargin))
                return;

            OnPlayerExitedRoom();
        }

        void Update()
        {
            var player = ResolvePlayer((LinearRpgController)null);
            if (!player || !player.CanAct || !player.locomotion || !triggerCollider)
                return;

            Vector3 floor = player.locomotion.PlayerFloorPosition;
            if (!wasPlayerInside)
            {
                if (IsPointInsideTrigger(floor, 0f))
                {
                    wasPlayerInside = true;
                    var context = InteractionContext.Scripted(player, floor);
                    OnInteract(context);
                }
            }
            else if (!IsPointInsideTrigger(floor, exitMargin))
            {
                OnPlayerExitedRoom();
            }
        }

        /// <summary>供试炼流程离室收口调用：标记已消耗并关闭残机偶遭遇，确保从外庭折返重入绝不再触发。</summary>
        public void MarkConsumedAndCloseEncounter()
        {
            hasTriggered = true;
            wasPlayerInside = false;

            var player = ResolvePlayer((LinearRpgController)null);
            if (completionFlowNode && player)
                player.MarkFlowCompleted(completionFlowNode);

            if (encounter)
                encounter.CloseAsOneShotCleared();
        }

        void OnPlayerExitedRoom()
        {
            wasPlayerInside = false;
            if (hasTriggered && closeEncounterOnExit && encounter && (encounter.enabled || !encounter.IsComplete))
                encounter.CloseAsOneShotCleared();
        }

        void SyncTriggeredStateFromFlow()
        {
            var player = ResolvePlayer((LinearRpgController)null);
            if (IsCompletedInFlow(player))
            {
                hasTriggered = true;
                if (encounter && encounter.enabled && !encounter.HasStarted)
                    encounter.CloseAsOneShotCleared();
            }
        }

        bool IsCompletedInFlow(LinearRpgController player)
        {
            if (!player)
                return false;
            if (completionFlowNode && player.IsFlowDone(completionFlowNode))
                return true;
            if (encounter && encounter.clearedFlowNode && player.IsFlowDone(encounter.clearedFlowNode))
                return true;
            return false;
        }

        LinearRpgController ResolvePlayerFromCollider(Collider other)
        {
            if (!other)
                return null;

            var direct = other.GetComponentInParent<LinearRpgController>();
            if (direct)
                return direct;

            var receiver = other.GetComponentInParent<RpgDamageReceiver>();
            if (receiver)
            {
                var owner = receiver.GetComponent<LinearRpgController>();
                if (owner)
                    return owner;
            }

            var player = ResolvePlayer((LinearRpgController)null);
            if (!player)
                return null;

            Transform tf = other.transform;
            if (tf == player.transform || tf.IsChildOf(player.transform))
                return player;

            if (player.locomotion)
            {
                if (player.locomotion.rigRoot && (tf == player.locomotion.rigRoot || tf.IsChildOf(player.locomotion.rigRoot)))
                    return player;
                if (player.locomotion.head && (tf == player.locomotion.head || tf.IsChildOf(player.locomotion.head)))
                    return player;
            }

            if (other is CharacterController || other.CompareTag("Player"))
                return player;

            return null;
        }

        bool IsPointInsideTrigger(Vector3 worldPos, float margin)
        {
            if (!triggerCollider || !triggerCollider.enabled)
                return false;
            if (!float.IsFinite(worldPos.x) || !float.IsFinite(worldPos.y) || !float.IsFinite(worldPos.z))
                return false;

            Vector3 local = triggerCollider.transform.InverseTransformPoint(worldPos) - triggerCollider.center;
            Vector3 half = triggerCollider.size * 0.5f;
            if (margin > 0f)
            {
                Vector3 scale = triggerCollider.transform.lossyScale;
                half += new Vector3(
                    margin / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                    margin / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                    margin / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
            }
            return Mathf.Abs(local.x) <= half.x &&
                   Mathf.Abs(local.y) <= half.y &&
                   Mathf.Abs(local.z) <= half.z;
        }
    }
}
