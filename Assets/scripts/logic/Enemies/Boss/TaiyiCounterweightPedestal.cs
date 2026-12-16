using System;
using NarutoVR.SealCombat.Rpg;
using UnityEngine;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【太仪·负衡偶】考场前景 3 座梯形冰蓝配重台之一。
    /// 负责检测携带掌中微缩砝码的玩家靠近并自动吸附归位，切换冰蓝落锁视觉并通知考场总控。
    /// </summary>
    public sealed class TaiyiCounterweightPedestal : MonoBehaviour
    {
        [Header("一、配重台标识与吸附配置")]
        [InspectorName("配重台编号（0=左前 1=正前 2=右前）"), Min(0)] public int pedestalIndex;
        [InspectorName("落座锚点（空则使用台顶偏移）")] public Transform seatAnchor;
        [InspectorName("自动吸附半径（米）"), Min(0.3f)] public float autoSnapRadius = 1.9f;
        [InspectorName("默认锚点局部高度（米）")] public float fallbackAnchorHeight = 1.56f;

        [Header("二、视觉反馈（可选）")]
        [InspectorName("冰蓝光环渲染器")] public Renderer glowRingRenderer;
        [InspectorName("台顶光源")] public Light pedestalLight;
        [InspectorName("落座爆发粒子（可选）")] public ParticleSystem seatBurstParticles;
        [InspectorName("空置光强"), Min(0f)] public float idleLightIntensity = 1.6f;
        [InspectorName("落座光强"), Min(0f)] public float seatedLightIntensity = 4.2f;

        [Header("三、归位音效")]
        [InspectorName("砝码落锁音")] public AudioClip latchClip;
        [InspectorName("落锁音量"), Range(0f, 1f)] public float latchVolume = .8f;

        readonly InteractionAudioCuePlayer latchAudio = new();
        AudioSource latchSource;

        public TaiyiBalanceWeightInteractable SeatedWeight { get; private set; }
        public bool IsOccupied => SeatedWeight != null;
        public Vector3 SeatWorldPosition => seatAnchor ? seatAnchor.position : transform.TransformPoint(new Vector3(0f, fallbackAnchorHeight, 0f));
        public Quaternion SeatWorldRotation => seatAnchor ? seatAnchor.rotation : transform.rotation;

        public event Action<TaiyiCounterweightPedestal, TaiyiBalanceWeightInteractable> WeightSeated;

        void Awake() => RefreshVisuals();

        public bool IsWithinSnapRange(Vector3 worldPosition)
        {
            if (IsOccupied) return false;
            Vector3 delta = worldPosition - SeatWorldPosition;
            delta.y *= 0.5f;
            return delta.sqrMagnitude <= autoSnapRadius * autoSnapRadius;
        }

        public bool TrySeatWeight(TaiyiBalanceWeightInteractable weight)
        {
            if (IsOccupied || !weight) return false;
            SeatedWeight = weight;
            RefreshVisuals();
            if (seatBurstParticles) seatBurstParticles.Play(true);
            // Only a carried weight snapping into place should sound. Silent for state reconstruction.
            if (Application.isPlaying && isActiveAndEnabled && weight.State == TaiyiWeightState.HeldMiniature &&
                latchClip && latchVolume > 0f)
            {
                var anchor = seatAnchor ? seatAnchor : transform;
                latchSource = latchAudio.EnsureSource(null, anchor);
                latchSource.dopplerLevel = 0f;
                latchAudio.PlayClip(latchClip, latchVolume, latchSource, anchor);
            }
            WeightSeated?.Invoke(this, weight);
            return true;
        }

        void OnDisable()
        {
            latchAudio.Dispose();
            latchSource = null;
        }

        public void ResetPedestal()
        {
            if (latchSource) latchSource.Stop();
            SeatedWeight = null;
            RefreshVisuals();
        }

        void RefreshVisuals()
        {
            if (pedestalLight)
                pedestalLight.intensity = IsOccupied ? seatedLightIntensity : idleLightIntensity;
            if (glowRingRenderer && glowRingRenderer.sharedMaterial)
            {
                var block = new MaterialPropertyBlock();
                glowRingRenderer.GetPropertyBlock(block);
                Color col = IsOccupied ? new Color(0.35f, 0.96f, 1.0f, 1f) : new Color(0.18f, 0.55f, 0.72f, 1f);
                block.SetColor("_EmissionColor", col * (IsOccupied ? 2.4f : 0.9f));
                glowRingRenderer.SetPropertyBlock(block);
            }
        }
    }
}
