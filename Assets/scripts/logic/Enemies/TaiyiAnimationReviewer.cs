using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace NarutoVR.SealCombat.Enemies
{
    /// <summary>
    /// 【太仪·负衡偶】审阅场景专用动画轮播与失衡天平演示组件。
    /// 使用 PlayableGraph 直接驱动 9 组动作，支持自动循环轮播、按键切换与鼠标环绕观察。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaiyiAnimationReviewer : MonoBehaviour
    {
        [Serializable]
        public sealed class ReviewEntry
        {
            public string label;
            public AnimationClip clip;
            [Min(1f)] public float minDisplaySeconds = 3.5f;
            public float beamTiltDegrees;
        }

        [Header("动作列表")]
        public ReviewEntry[] entries = Array.Empty<ReviewEntry>();

        [Header("天平联动（可选）")]
        public Transform balanceBeam;
        public Transform scalePanLeft;
        public Transform scalePanRight;

        [Header("轮播控制")]
        public bool autoCycle = true;
        [Range(0.25f, 2f)] public float playbackSpeed = 1f;
        [Range(0.05f, 0.5f)] public float blendSeconds = 0.2f;

        [Header("审阅相机环绕")]
        public Camera reviewCamera;
        public float orbitYaw = 20f;
        public float orbitPitch = 14f;
        public float orbitDistance = 7.2f;
        public float targetHeight = 2.35f;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] clipPlayables;

        int currentIndex;
        int previousIndex = -1;
        float clipTimer;
        float blendElapsed;
        bool paused;
        float currentBeamTilt;
        Quaternion beamBaseLocalRot;
        Quaternion panLBaseLocalRot;
        Quaternion panRBaseLocalRot;
        bool cachedBaseRot;

        void Start()
        {
            if (!reviewCamera) reviewCamera = Camera.main;
            CacheAttachmentBaseRotations();
            BuildGraph();
            if (entries.Length > 0) PlayIndex(0, immediate: true);
        }

        void CacheAttachmentBaseRotations()
        {
            if (cachedBaseRot) return;
            if (!balanceBeam) balanceBeam = FindChildRecursive(transform, "Taiyi_BalanceBeam");
            if (!scalePanLeft) scalePanLeft = FindChildRecursive(transform, "Taiyi_ScalePan_L");
            if (!scalePanRight) scalePanRight = FindChildRecursive(transform, "Taiyi_ScalePan_R");
            if (balanceBeam) beamBaseLocalRot = balanceBeam.localRotation;
            if (scalePanLeft) panLBaseLocalRot = scalePanLeft.localRotation;
            if (scalePanRight) panRBaseLocalRot = scalePanRight.localRotation;
            cachedBaseRot = true;
        }

        static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (!root) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child.name == targetName) return child;
                var found = FindChildRecursive(child, targetName);
                if (found) return found;
            }
            return null;
        }

        void BuildGraph()
        {
            var animator = GetComponent<Animator>();
            if (!animator || entries == null || entries.Length == 0) return;

            graph = PlayableGraph.Create("TaiyiAnimationReviewer");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "TaiyiAnim", animator);
            mixer = AnimationMixerPlayable.Create(graph, entries.Length);
            output.SetSourcePlayable(mixer);

            clipPlayables = new AnimationClipPlayable[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var clip = entries[i]?.clip;
                if (!clip) continue;
                var cp = AnimationClipPlayable.Create(graph, clip);
                cp.SetApplyFootIK(true);
                graph.Connect(cp, 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                clipPlayables[i] = cp;
            }
            graph.Play();
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        void Update()
        {
            HandleKeyboardAndCamera();
            if (!graph.IsValid() || entries == null || entries.Length == 0) return;

            float dt = paused ? 0f : Time.deltaTime * playbackSpeed;
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            graph.Evaluate(dt);

            UpdateBlend(Time.deltaTime);

            var cur = entries[currentIndex];
            float clipLen = cur?.clip ? Mathf.Max(0.5f, cur.clip.length) : 2f;
            float holdDuration = Mathf.Max(clipLen, cur != null ? cur.minDisplaySeconds : 3.5f);

            if (!paused)
            {
                clipTimer += dt;
                // Keep non-looping clips repeating cleanly while within minDisplaySeconds
                if (cur?.clip && !cur.clip.isLooping && clipPlayables[currentIndex].IsValid())
                {
                    double t = clipPlayables[currentIndex].GetTime();
                    if (t >= clipLen && clipTimer < holdDuration - 0.15f)
                        clipPlayables[currentIndex].SetTime(0d);
                }

                if (autoCycle && clipTimer >= holdDuration)
                    PlayIndex((currentIndex + 1) % entries.Length, immediate: false);
            }
        }

        void LateUpdate()
        {
            if (!cachedBaseRot || entries == null || entries.Length == 0) return;
            float targetTilt = entries[currentIndex] != null ? entries[currentIndex].beamTiltDegrees : 0f;
            currentBeamTilt = Mathf.Lerp(currentBeamTilt, targetTilt, 1f - Mathf.Exp(-6f * Time.deltaTime));

            if (balanceBeam)
                balanceBeam.localRotation = beamBaseLocalRot * Quaternion.Euler(0f, 0f, currentBeamTilt);
            if (scalePanLeft)
                scalePanLeft.localRotation = panLBaseLocalRot * Quaternion.Euler(0f, 0f, -currentBeamTilt);
            if (scalePanRight)
                scalePanRight.localRotation = panRBaseLocalRot * Quaternion.Euler(0f, 0f, -currentBeamTilt);
        }

        void UpdateBlend(float dt)
        {
            if (previousIndex < 0 || previousIndex == currentIndex) return;
            blendElapsed += dt;
            float w = blendSeconds > 0.001f ? Mathf.Clamp01(blendElapsed / blendSeconds) : 1f;
            mixer.SetInputWeight(currentIndex, w);
            mixer.SetInputWeight(previousIndex, 1f - w);
            if (w >= 1f) previousIndex = -1;
        }

        public void PlayIndex(int index, bool immediate)
        {
            if (entries == null || entries.Length == 0) return;
            index = ((index % entries.Length) + entries.Length) % entries.Length;
            previousIndex = immediate ? -1 : currentIndex;
            currentIndex = index;
            clipTimer = 0f;
            blendElapsed = 0f;

            if (clipPlayables != null && clipPlayables[currentIndex].IsValid())
            {
                clipPlayables[currentIndex].SetTime(0d);
                clipPlayables[currentIndex].SetTime(0d);
            }

            if (immediate && mixer.IsValid())
            {
                for (int i = 0; i < entries.Length; i++)
                    mixer.SetInputWeight(i, i == currentIndex ? 1f : 0f);
            }
            else if (mixer.IsValid())
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    if (i != currentIndex && i != previousIndex)
                        mixer.SetInputWeight(i, 0f);
                }
            }
        }

        void HandleKeyboardAndCamera()
        {
            if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
            if (Input.GetKeyDown(KeyCode.A)) autoCycle = !autoCycle;
            if (Input.GetKeyDown(KeyCode.RightArrow)) PlayIndex(currentIndex + 1, immediate: false);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) PlayIndex(currentIndex - 1, immediate: false);
            for (int k = 0; k < 9; k++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + k) && k < entries.Length)
                    PlayIndex(k, immediate: false);
            }

            if (reviewCamera)
            {
                if (Input.GetMouseButton(1) || Input.GetMouseButton(0))
                {
                    orbitYaw += Input.GetAxis("Mouse X") * 4.5f;
                    orbitPitch = Mathf.Clamp(orbitPitch - Input.GetAxis("Mouse Y") * 3.5f, -5f, 55f);
                }
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(scroll) > 0.0001f)
                    orbitDistance = Mathf.Clamp(orbitDistance - scroll * 4f, 3.2f, 14f);

                var pivot = transform.position + Vector3.up * targetHeight;
                var rot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
                reviewCamera.transform.position = pivot + rot * (Vector3.back * orbitDistance);
                reviewCamera.transform.LookAt(pivot);
            }
        }

        void OnGUI()
        {
            if (entries == null || entries.Length == 0) return;
            var cur = entries[currentIndex];
            string title = cur != null ? cur.label : $"Clip {currentIndex + 1}";

            var boxRect = new Rect(18, 18, 420, 178);
            GUI.Box(boxRect, "");
            var titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            var subStyle = new GUIStyle(GUI.skin.label) { fontSize = 13 };

            GUI.Label(new Rect(32, 28, 392, 30), $"【太仪·负衡偶】动画审阅 ({currentIndex + 1}/{entries.Length})", titleStyle);
            GUI.Label(new Rect(32, 62, 392, 24), $"当前动作：{title}", subStyle);
            GUI.Label(new Rect(32, 86, 392, 22), $"模式：{(autoCycle ? "自动循环轮播" : "单动作循环")}   |   状态：{(paused ? "已暂停" : "播放中")}   |   天平倾角：{currentBeamTilt:0.0}°", subStyle);
            GUI.Label(new Rect(32, 112, 392, 22), "快捷键：[←/→] 切换  [1-9] 直跳  [Space] 暂停  [A] 轮播开关", subStyle);
            GUI.Label(new Rect(32, 134, 392, 22), "镜头：鼠标左/右键拖拽环绕，滚轮缩放", subStyle);

            if (GUI.Button(new Rect(32, 160, 88, 26), "上一个")) PlayIndex(currentIndex - 1, false);
            if (GUI.Button(new Rect(128, 160, 88, 26), paused ? "继续" : "暂停")) paused = !paused;
            if (GUI.Button(new Rect(224, 160, 88, 26), "下一个")) PlayIndex(currentIndex + 1, false);
            if (GUI.Button(new Rect(320, 160, 104, 26), autoCycle ? "关轮播" : "开轮播")) autoCycle = !autoCycle;
        }
    }
}
