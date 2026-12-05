using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Items
{
    /// <summary>
    /// 醒神松墨锭：支持推滑墨鞘与横向弯折掰断一截以恢复度力，并可随检查点恢复余量。
    /// </summary>
    public sealed class PineInkItem : GameItemBase
    {
        [Header("松墨组件")]
        [InspectorName("工具带交互")]
        public ToolBeltInteraction interaction;
        [InspectorName("推滑墨鞘")]
        public Transform sleeve;
        [InspectorName("可掰断墨段（由内向外）")]
        public Transform[] segments;
        [InspectorName("恢复度力效果")]
        public RestoreDuLiItemEffectSO recovery;

        [Header("手势参数")]
        [Min(.005f), InspectorName("墨鞘行程（米）")]
        public float slideTravel = 0.031f;
        [Range(10f, 70f), InspectorName("折断触发角度（度）")]
        public float breakAngle = 32f;
        [Min(1), InspectorName("最大墨段数")]
        public int maxSegments = 3;

        public event Action<int> RemainingChanged;

        public bool SleeveOpen { get; private set; }
        public int MaxSegments => segments != null && segments.Length > 0
            ? Mathf.Min(Mathf.Max(1, maxSegments), segments.Length)
            : Mathf.Max(1, maxSegments);

        public int Remaining
        {
            get
            {
                if (!remainingInitialized)
                {
                    remaining = MaxSegments;
                    remainingInitialized = true;
                }
                return remaining;
            }
            private set
            {
                remaining = value;
                remainingInitialized = true;
            }
        }

        int remaining;
        bool remainingInitialized;
        bool sleeveRestCaptured;
        Vector3 sleeveClosed, startPinch, startLocal, hinge;
        Pose segmentRest;
        Quaternion handRest;
        Transform movingSegment;
        bool armed, dragging, pullingPiece;

        protected override void Awake()
        {
            base.Awake();
            EnsureSleeveRestCaptured();
            if (!remainingInitialized)
            {
                Remaining = MaxSegments;
                SyncSegmentVisuals();
            }
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (!interaction || !interaction.player || !interaction.OwnsHeldItem(this))
            {
                ResetGesture();
                if (SleeveOpen) SetSleeve(false);
                return;
            }

            var hand = TravelRationInteraction.ObserveHand(
                interaction.player, !interaction.HeldInLeftHand, Time.realtimeSinceStartupAsDouble);
            StepGrip(hand, interaction.player.Player);
        }

        /// <summary>设置墨鞘开合状态。</summary>
        public void SetSleeve(bool open)
        {
            EnsureSleeveRestCaptured();
            SleeveOpen = open;
            if (sleeve)
                sleeve.localPosition = sleeveClosed + Vector3.up * (open ? slideTravel : 0f);
        }

        /// <summary>掰断一截松墨；若配有度力恢复效果且玩家可恢复，则同步补充度力。</summary>
        public bool BreakOne(RpgPlayerState player)
        {
            if (Remaining <= 0 || player == null || !player.Alive || player.CastInProgress)
                return false;

            Remaining = Remaining - 1;
            SyncSegmentVisuals();

            if (recovery && recovery.CanApply(player))
                recovery.Apply(player);

            RemainingChanged?.Invoke(Remaining);
            return true;
        }

        /// <summary>按检查点或读档余量恢复松墨段数与视觉状态。</summary>
        public void RestoreRemaining(int count)
        {
            int clamped = Mathf.Clamp(count, 0, MaxSegments);
            Remaining = clamped;
            SyncSegmentVisuals();
            RemainingChanged?.Invoke(Remaining);
        }

        internal void StepGrip(TravelRationInteraction.PinchSample sample, RpgPlayerState player)
        {
            if (!IsHeld || !sample.Valid || player == null || !player.Alive || player.CastInProgress)
            {
                ResetGesture();
                return;
            }

            if (sample.Span >= .045f)
            {
                ResetGesture();
                armed = true;
                return;
            }

            EnsureSleeveRestCaptured();
            var local = transform.InverseTransformPoint(sample.Position);
            if (!dragging)
            {
                if (!armed || sample.Span > .03f) return;
                armed = false;

                Transform tipSegment = SleeveOpen && Remaining > 0 && segments != null && Remaining - 1 < segments.Length
                    ? segments[Remaining - 1]
                    : null;
                pullingPiece = tipSegment && Vector3.Distance(sample.Position, tipSegment.position) <= .016f;
                if (!pullingPiece && (!sleeve || Vector3.Distance(sample.Position, sleeve.position) > .019f))
                    return;

                startPinch = local;
                startLocal = sleeve ? sleeve.localPosition : Vector3.zero;
                if (pullingPiece)
                {
                    movingSegment = tipSegment;
                    segmentRest = new Pose(movingSegment.localPosition, movingSegment.localRotation);
                    hinge = segmentRest.position - segmentRest.rotation * Vector3.up * (movingSegment.localScale.y * .5f);
                    handRest = Quaternion.Inverse(transform.rotation) * sample.Rotation;
                }
                dragging = true;
            }

            if (pullingPiece)
            {
                if (!movingSegment)
                {
                    ResetGesture();
                    return;
                }

                // 仅测量相对墨棒轴线的横向弯折；沿轴直拉或绕轴空转不会折断。
                var movement = local - startPinch;
                var axial = segmentRest.rotation * Vector3.up;
                var side = Vector3.ProjectOnPlane(movement, axial);
                var wristDelta = Quaternion.Inverse(transform.rotation) * sample.Rotation * Quaternion.Inverse(handRest);
                var direction = wristDelta * axial;
                float wristAngle = Vector3.Angle(axial, direction);
                float lever = Mathf.Max(.01f, Vector3.Distance(startPinch, hinge));
                float angle = Mathf.Atan2(side.magnitude, lever) * Mathf.Rad2Deg;
                var axis = Vector3.Cross(axial, side);
                if (wristAngle > angle)
                {
                    angle = wristAngle;
                    axis = Vector3.Cross(axial, direction);
                }
                if (axis.sqrMagnitude > 1e-8f)
                {
                    var bend = Quaternion.AngleAxis(Mathf.Min(angle, breakAngle), axis.normalized);
                    movingSegment.SetLocalPositionAndRotation(
                        hinge + bend * (segmentRest.position - hinge),
                        bend * segmentRest.rotation);
                }
                if (angle >= breakAngle)
                {
                    bool broken = BreakOne(player);
                    if (broken) movingSegment = null;
                    ResetGesture();
                }
                return;
            }

            if (!sleeve) return;
            float distance = Mathf.Clamp(startLocal.y - sleeveClosed.y + local.y - startPinch.y, 0f, slideTravel);
            sleeve.localPosition = sleeveClosed + Vector3.up * distance;
            SleeveOpen = distance >= slideTravel * .93f;
        }

        void EnsureSleeveRestCaptured()
        {
            if (sleeveRestCaptured || !sleeve) return;
            sleeveClosed = sleeve.localPosition;
            sleeveRestCaptured = true;
        }

        void SyncSegmentVisuals()
        {
            if (segments == null) return;
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i])
                    segments[i].gameObject.SetActive(i < Remaining);
            }
        }

        void ResetGesture()
        {
            if (movingSegment) movingSegment.SetLocalPositionAndRotation(segmentRest.position, segmentRest.rotation);
            movingSegment = null;
            dragging = false;
            pullingPiece = false;
            armed = false;
        }
    }
}
